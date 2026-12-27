using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace CDiezMusic.Core;

/// <summary>Shared tolerant JSON settings used for every API response and local store.</summary>
public static class YandexJson
{
    /// <summary>Read-oriented options: tolerant strings/ids, string numbers, case-insensitive names.</summary>
    public static JsonSerializerOptions Options { get; } = Create();

    /// <summary>Options for on-disk local stores (same tolerant readers, indented output).</summary>
    public static JsonSerializerOptions WriteOptions { get; } = CreateWrite();

    private static JsonSerializerOptions Create()
    {
        var o = new JsonSerializerOptions
        {
            PropertyNameCaseInsensitive = true,
            NumberHandling = JsonNumberHandling.AllowReadingFromString,
            ReadCommentHandling = JsonCommentHandling.Skip,
            AllowTrailingCommas = true,
            DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
            Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        };
        o.Converters.Add(new TolerantStringConverter());
        o.Converters.Add(new SearchBestConverter());
        o.Converters.Add(new PodcastEntityConverter());
        return o;
    }

    private static JsonSerializerOptions CreateWrite()
    {
        var o = new JsonSerializerOptions
        {
            PropertyNameCaseInsensitive = true,
            NumberHandling = JsonNumberHandling.AllowReadingFromString,
            ReadCommentHandling = JsonCommentHandling.Skip,
            AllowTrailingCommas = true,
            WriteIndented = true,
            DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
            Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        };
        o.Converters.Add(new TolerantStringConverter());
        o.Converters.Add(new SearchBestConverter());
        o.Converters.Add(new PodcastEntityConverter());
        return o;
    }

    /// <summary>Deserialize a JSON string, returning default on failure (tolerant; never throws).</summary>
    public static T? TryDeserialize<T>(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return default;
        try
        {
            return JsonSerializer.Deserialize<T>(json, Options);
        }
        catch (JsonException)
        {
            return default;
        }
    }

    /// <summary>Deserialize a JSON string; throws JsonException on malformed input.</summary>
    public static T? Deserialize<T>(string json) => JsonSerializer.Deserialize<T>(json, Options);

    public static string Serialize<T>(T value, bool indented = false) =>
        JsonSerializer.Serialize(value, indented ? WriteOptions : Options);

    /// <summary>Read the DOM, returning null when the body is not valid JSON.</summary>
    internal static JsonDocument? TryParse(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return null;
        try { return JsonDocument.Parse(json, new JsonDocumentOptions { AllowTrailingCommas = true, CommentHandling = JsonCommentHandling.Skip }); }
        catch (JsonException) { return null; }
    }
}

/// <summary>
/// Tolerant string reader. Handles: string, number, bool, null, arrays of polymorphic
/// <c>{type,text}</c> title segments, and objects carrying title/name/text. This is what
/// makes titles, ids (number or string) and truncated variants safe to bind against.
/// </summary>
public sealed class TolerantStringConverter : JsonConverter<string>
{
    public override string? Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        switch (reader.TokenType)
        {
            case JsonTokenType.String:
                return reader.GetString() ?? string.Empty;
            case JsonTokenType.Number:
                if (reader.TryGetInt64(out var l)) return l.ToString(CultureInfo.InvariantCulture);
                if (reader.TryGetDecimal(out var d)) return d.ToString(CultureInfo.InvariantCulture);
                return reader.GetDouble().ToString(CultureInfo.InvariantCulture);
            case JsonTokenType.True:
                return "true";
            case JsonTokenType.False:
                return "false";
            case JsonTokenType.Null:
                return string.Empty;
            case JsonTokenType.StartArray:
                return ReadArray(ref reader);
            case JsonTokenType.StartObject:
                return ReadObject(ref reader);
            default:
                reader.Skip();
                return string.Empty;
        }
    }

    private static string ReadArray(ref Utf8JsonReader reader)
    {
        var sb = new StringBuilder();
        while (reader.Read())
        {
            if (reader.TokenType == JsonTokenType.EndArray) break;
            switch (reader.TokenType)
            {
                case JsonTokenType.String:
                    sb.Append(reader.GetString());
                    break;
                case JsonTokenType.Number:
                    sb.Append(reader.TryGetInt64(out var n) ? n.ToString(CultureInfo.InvariantCulture) : reader.GetDecimal().ToString(CultureInfo.InvariantCulture));
                    break;
                case JsonTokenType.StartObject:
                    AppendObjectText(ref reader, sb);
                    break;
                case JsonTokenType.StartArray:
                    sb.Append(ReadArray(ref reader));
                    break;
                default:
                    reader.Skip();
                    break;
            }
        }
        return sb.ToString();
    }

    private static string ReadObject(ref Utf8JsonReader reader)
    {
        var sb = new StringBuilder();
        AppendObjectText(ref reader, sb);
        return sb.ToString();
    }

    private static void AppendObjectText(ref Utf8JsonReader reader, StringBuilder sb)
    {
        // Rich-text segments look like {type:"genre", text:"Электроника", name:"electronics"}
        // or {type:"artist", text:"Ария", id:...}. `name`/`value` are metadata, not display
        // text. Prefer a single best field instead of concatenating every string property.
        string? text = null, title = null, name = null, value = null;
        while (reader.Read())
        {
            if (reader.TokenType == JsonTokenType.EndObject) break;
            if (reader.TokenType != JsonTokenType.PropertyName) continue;
            var prop = reader.GetString();
            if (!reader.Read()) break;
            string? s = reader.TokenType switch
            {
                JsonTokenType.String => reader.GetString(),
                JsonTokenType.Number => reader.TryGetInt64(out var n) ? n.ToString(CultureInfo.InvariantCulture) : reader.GetDecimal().ToString(CultureInfo.InvariantCulture),
                JsonTokenType.True => "true",
                JsonTokenType.False => "false",
                _ => null,
            };
            if (reader.TokenType == JsonTokenType.StartObject)
            {
                var nested = new StringBuilder();
                AppendObjectText(ref reader, nested);
                s = nested.ToString();
            }
            else if (reader.TokenType == JsonTokenType.StartArray)
            {
                s = ReadArray(ref reader);
            }
            if (reader.TokenType is JsonTokenType.Null)
                reader.Skip();
            if (s is null) continue;
            switch (prop)
            {
                case "text":
                    text ??= s;
                    break;
                case "title":
                    title ??= s;
                    break;
                case "name":
                    name ??= s;
                    break;
                case "value":
                    value ??= s;
                    break;
            }
        }
        var chosen = text ?? title ?? name ?? value;
        if (!string.IsNullOrEmpty(chosen)) sb.Append(chosen);
    }

    public override void Write(Utf8JsonWriter writer, string value, JsonSerializerOptions options)
        => writer.WriteStringValue(value);
}

/// <summary>Best match can be any of track/album/artist/playlist; parsed by its <c>type</c>.</summary>
public sealed class SearchBestConverter : JsonConverter<SearchBest>
{
    public override SearchBest? Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        using var doc = JsonDocument.ParseValue(ref reader);
        var root = doc.RootElement;
        var best = new SearchBest();
        if (root.ValueKind != JsonValueKind.Object) return best;
        if (root.TryGetProperty("type", out var typeEl)) best.Type = typeEl.ValueKind == JsonValueKind.String ? typeEl.GetString() : null;
        if (root.TryGetProperty("result", out var resultEl) && resultEl.ValueKind == JsonValueKind.Object)
        {
            best.Raw = resultEl.Clone();
            try
            {
                switch (best.Type?.ToLowerInvariant())
                {
                    case "track":
                        best.Track = JsonSerializer.Deserialize<Track>(resultEl.GetRawText(), options);
                        break;
                    case "album":
                        best.Album = JsonSerializer.Deserialize<Album>(resultEl.GetRawText(), options);
                        break;
                    case "artist":
                        best.Artist = JsonSerializer.Deserialize<Artist>(resultEl.GetRawText(), options);
                        break;
                    case "playlist":
                        best.Playlist = JsonSerializer.Deserialize<Playlist>(resultEl.GetRawText(), options);
                        break;
                    case "podcast":
                        best.Podcast = JsonSerializer.Deserialize<Album>(resultEl.GetRawText(), options);
                        break;
                }
            }
            catch (JsonException)
            {
                // Tolerant: keep Raw even when the typed projection fails.
            }
        }
        return best;
    }

    public override void Write(Utf8JsonWriter writer, SearchBest value, JsonSerializerOptions options)
    {
        writer.WriteStartObject();
        if (value.Type != null) { writer.WriteString("type", value.Type); }
        if (value.Raw is { } raw) { writer.WritePropertyName("result"); raw.WriteTo(writer); }
        writer.WriteEndObject();
    }
}

/// <summary>
/// Non-music catalogue entities wrap heterogeneous <c>data</c>: playlist, album,
/// album-chart-item, menu-tab or banner. Parsed into tolerant projections.
/// </summary>
public sealed class PodcastEntityConverter : JsonConverter<PodcastEntity>
{
    public override PodcastEntity? Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        using var doc = JsonDocument.ParseValue(ref reader);
        var root = doc.RootElement;
        var entity = new PodcastEntity();
        if (root.ValueKind != JsonValueKind.Object) return entity;
        if (root.TryGetProperty("id", out var idEl)) entity.Id = idEl.ValueKind == JsonValueKind.String ? idEl.GetString() ?? "" : idEl.GetRawText();
        if (root.TryGetProperty("type", out var typeEl) && typeEl.ValueKind == JsonValueKind.String) entity.Type = typeEl.GetString();
        entity.Raw = root.Clone();
        if (!root.TryGetProperty("data", out var data) || data.ValueKind != JsonValueKind.Object) return entity;

        if (data.TryGetProperty("title", out var titleEl) && titleEl.ValueKind == JsonValueKind.String) entity.Title = titleEl.GetString();
        else if (data.TryGetProperty("text", out var textEl) && textEl.ValueKind == JsonValueKind.String) entity.Title = textEl.GetString();
        if (data.TryGetProperty("url", out var urlEl) && urlEl.ValueKind == JsonValueKind.String) entity.Url = urlEl.GetString();

        var dataType = data.TryGetProperty("type", out var dt) && dt.ValueKind == JsonValueKind.String ? dt.GetString() : null;
        var kind = (entity.Type ?? dataType ?? string.Empty).ToLowerInvariant();
        try
        {
            if (kind == "album-chart-item" && data.TryGetProperty("album", out var albumEl))
            {
                entity.Album = JsonSerializer.Deserialize<Album>(albumEl.GetRawText(), options);
            }
            else if (kind.Contains("playlist") && data.TryGetProperty("owner", out _) && data.TryGetProperty("kind", out _))
            {
                entity.Playlist = JsonSerializer.Deserialize<Playlist>(data.GetRawText(), options);
            }
            else if (kind.Contains("album") && data.TryGetProperty("volumes", out _) ||
                     (kind == "album" && data.TryGetProperty("artists", out _) && data.TryGetProperty("trackCount", out _)))
            {
                entity.Album = JsonSerializer.Deserialize<Album>(data.GetRawText(), options);
            }
            else if (kind == "track" && data.TryGetProperty("durationMs", out _))
            {
                entity.Track = JsonSerializer.Deserialize<Track>(data.GetRawText(), options);
            }
            else if (data.TryGetProperty("owner", out _) && data.TryGetProperty("kind", out _))
            {
                entity.Playlist = JsonSerializer.Deserialize<Playlist>(data.GetRawText(), options);
            }
            else if (data.TryGetProperty("volumes", out _))
            {
                entity.Album = JsonSerializer.Deserialize<Album>(data.GetRawText(), options);
            }
            else if (data.TryGetProperty("durationMs", out _) && data.TryGetProperty("artists", out _))
            {
                entity.Track = JsonSerializer.Deserialize<Track>(data.GetRawText(), options);
            }
        }
        catch (JsonException)
        {
            // Tolerant: an unknown/broken entity never breaks the whole catalogue.
        }
        return entity;
    }

    public override void Write(Utf8JsonWriter writer, PodcastEntity value, JsonSerializerOptions options)
    {
        if (value.Raw is { } raw) raw.WriteTo(writer); else writer.WriteNullValue();
    }
}
