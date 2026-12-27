using System.Security.Cryptography;

namespace CDiezMusic.Core;

// OAuth 2.0 Device Flow (RFC 8628) against https://oauth.yandex.ru.
// Endpoints: POST /device/code and POST /token — the only non-GET paths besides /tracks.
public sealed partial class YandexMusicClient
{
    private async Task<(int Status, string Body)> PostOAuthRawAsync(string path, IEnumerable<KeyValuePair<string, string>> form, CancellationToken ct)
    {
        var pairs = form.ToList();
        var url = OAuthBase + path;
        return await SendCoreAsync(HttpMethod.Post, url, () => new FormUrlEncodedContent(pairs), null, "application/json", ApiTimeout, ct, ensureSuccess: false).ConfigureAwait(false);
    }

    private static (string? Error, string? Description) ParseOAuthError(string body)
    {
        using var doc = YandexJson.TryParse(body);
        if (doc == null) return (null, null);
        var root = doc.RootElement;
        if (root.ValueKind != System.Text.Json.JsonValueKind.Object) return (null, null);
        string? err = root.TryGetProperty("error", out var e) && e.ValueKind == System.Text.Json.JsonValueKind.String ? e.GetString() : null;
        string? desc = root.TryGetProperty("error_description", out var d) && d.ValueKind == System.Text.Json.JsonValueKind.String ? d.GetString() : null;
        if (desc != null && desc.Length > 300) desc = desc[..300];
        return (err, desc);
    }

    private static string RandomDeviceId(int length = 10)
    {
        const string alphabet = OAuthCredentials.DeviceIdAlphabet;
        var chars = new char[length];
        for (var i = 0; i < length; i++)
            chars[i] = alphabet[RandomNumberGenerator.GetInt32(alphabet.Length)];
        return new string(chars);
    }

    /// <summary>
    /// Step 1 of Device Flow: POST /device/code. Returns a user code + verification URL.
    /// The device_code/user_code are secret-ish; <see cref="DeviceCodeResponse.ToString"/> redacts them.
    /// Uses the public client credentials (env override YM_OAUTH_CLIENT_ID / YM_OAUTH_CLIENT_SECRET).
    /// </summary>
    public async Task<DeviceCodeResponse> RequestDeviceCodeAsync(CancellationToken ct = default)
    {
        var form = new List<KeyValuePair<string, string>>
        {
            new("client_id", OAuthCredentials.ClientId),
            // Random per-attempt id; never a hardware id / machine GUID.
            new("device_id", RandomDeviceId()),
            new("device_name", OAuthCredentials.DeviceName),
        };

        var (status, body) = await PostOAuthRawAsync("/device/code", form, ct).ConfigureAwait(false);
        if (status < 200 || status >= 300)
        {
            var (err, desc) = ParseOAuthError(body);
            var msg = "OAuth device-code request failed";
            if (!string.IsNullOrEmpty(err)) msg += $": {err}";
            if (!string.IsNullOrEmpty(desc)) msg += " - " + desc;
            throw new YandexAuthException(msg, err, desc, status);
        }

        DeviceCodeResponse? code;
        try { code = YandexJson.Deserialize<DeviceCodeResponse>(body); }
        catch (System.Text.Json.JsonException ex) { throw new YandexAuthException("OAuth device-code response was not valid JSON.", inner: ex, statusCode: status); }
        if (code == null || string.IsNullOrWhiteSpace(code.DeviceCode) || string.IsNullOrWhiteSpace(code.UserCode) || string.IsNullOrWhiteSpace(code.VerificationUrl))
            throw new YandexAuthException("OAuth device-code response was missing required fields.", statusCode: status);

        if (code.ExpiresIn <= 0) code.ExpiresIn = 300;
        if (code.Interval <= 0) code.Interval = 5;
        return code;
    }

    /// <summary>
    /// Step 2 of Device Flow: a single POST /token poll.
    /// Returns null while the user has not confirmed (<c>authorization_pending</c>); returns and
    /// installs the token on success (<see cref="Token"/> is set). Any other OAuth error throws
    /// <see cref="YandexAuthException"/> — callers should stop polling.
    /// </summary>
    public async Task<OAuthToken?> PollDeviceTokenAsync(string deviceCode, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(deviceCode)) throw new ArgumentException("deviceCode is required.", nameof(deviceCode));
        var form = new List<KeyValuePair<string, string>>
        {
            new("grant_type", "device_code"),
            new("code", deviceCode),
            new("client_id", OAuthCredentials.ClientId),
            new("client_secret", OAuthCredentials.ClientSecret),
        };

        var (status, body) = await PostOAuthRawAsync("/token", form, ct).ConfigureAwait(false);

        if (status >= 200 && status < 300)
        {
            OAuthToken? token;
            try { token = System.Text.Json.JsonSerializer.Deserialize<OAuthToken>(body, YandexJson.Options); }
            catch (System.Text.Json.JsonException ex) { throw new YandexAuthException("OAuth token response was not valid JSON.", inner: ex, statusCode: status); }
            if (token == null || string.IsNullOrWhiteSpace(token.AccessToken))
                throw new YandexAuthException("OAuth token response did not contain access_token.", statusCode: status);
            token.AccessToken = token.AccessToken.Trim();
            token.ObtainedAt = DateTimeOffset.UtcNow;
            Token = token.AccessToken;
            return token;
        }

        var (err, desc) = ParseOAuthError(body);
        if (string.Equals(err, "authorization_pending", StringComparison.OrdinalIgnoreCase))
            return null;

        var message = "OAuth device authorization failed";
        if (!string.IsNullOrEmpty(err)) message += $": {err}";
        if (!string.IsNullOrEmpty(desc)) message += " - " + desc;
        throw new YandexAuthException(message, err, desc, status);
    }

    /// <summary>
    /// Convenience loop: polls every <see cref="DeviceCodeResponse.Interval"/> seconds (honouring
    /// ExpiresIn and cancellation) until the token is issued. Throws <see cref="YandexAuthException"/>
    /// on terminal OAuth errors or expiry. UI should run this off the UI thread after showing UserCode.
    /// </summary>
    public async Task<OAuthToken> WaitForDeviceTokenAsync(DeviceCodeResponse code, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(code);
        if (string.IsNullOrWhiteSpace(code.DeviceCode)) throw new ArgumentException("DeviceCode is required.", nameof(code));
        var interval = Math.Max(1, code.Interval);
        var deadline = DateTimeOffset.UtcNow.AddSeconds(Math.Max(1, code.ExpiresIn));

        while (true)
        {
            var remaining = deadline - DateTimeOffset.UtcNow;
            if (remaining <= TimeSpan.Zero)
                throw new YandexAuthException("The device code expired before sign-in was confirmed.", "expired_token");

            var delay = remaining < TimeSpan.FromSeconds(interval) ? remaining : TimeSpan.FromSeconds(interval);
            await Task.Delay(delay, ct).ConfigureAwait(false);

            var token = await PollDeviceTokenAsync(code.DeviceCode, ct).ConfigureAwait(false);
            if (token != null) return token;
        }
    }
}
