namespace CDiezMusic.Core;

/// <summary>
/// Effective runtime permissions for the optional server features. The strict base allowlist
/// is always active; these flags only unlock the explicitly listed extended endpoints.
/// They are derived from <see cref="AppSettings"/> AND the presence of a signed-in token.
/// All flags default to false; the policy never reads settings directly.
/// </summary>
public sealed class ServerFeatureAccess
{
    public bool ServerSync { get; set; }
    public bool Recommendations { get; set; }
    public bool ListeningActivity { get; set; }

    public bool AnyEnabled => ServerSync || Recommendations || ListeningActivity;

    public static ServerFeatureAccess FromSettings(AppSettings? settings, bool signedIn) => new()
    {
        ServerSync = signedIn && settings?.ServerSyncEnabled == true,
        Recommendations = signedIn && settings?.RecommendationsEnabled == true,
        ListeningActivity = signedIn && settings?.RecommendationsEnabled == true && settings?.ListeningActivityEnabled == true,
    };

    public void ApplyFromSettings(AppSettings? settings, bool signedIn)
    {
        ServerSync = signedIn && settings?.ServerSyncEnabled == true;
        Recommendations = signedIn && settings?.RecommendationsEnabled == true;
        ListeningActivity = signedIn && settings?.RecommendationsEnabled == true && settings?.ListeningActivityEnabled == true;
    }
}
