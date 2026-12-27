using System.Security.Cryptography;
using System.Text;
using System.Xml;
using System.Xml.Linq;

namespace CDiezMusic.Core;

/// <summary>Parsed body of the signed <c>downloadInfoUrl</c> XML document.</summary>
public sealed class DownloadInfoXml
{
    public string Host { get; set; } = "";
    public string Path { get; set; } = "";
    public string Ts { get; set; } = "";
    public string S { get; set; } = "";
}

/// <summary>
/// Pure implementation of the reference stream-URL derivation:
/// <code>
/// md5 = MD5("XGRlBW9FXlekgbPrRHuSiA" + path[1:] + s)   // lowercase hex
/// url = "https://" + host + "/get-mp3/" + md5 + "/" + ts + path
/// </code>
/// Pure so it can be unit-tested with a fixed vector. The produced URL is signed and
/// short-lived: callers must never log or persist it.
/// </summary>
public static class StreamUrlDeriver
{
    public const string Salt = "XGRlBW9FXlekgbPrRHuSiA";

    public static string DeriveMd5(string path, string s)
    {
        if (path == null) throw new ArgumentNullException(nameof(path));
        if (s == null) throw new ArgumentNullException(nameof(s));
        var trimmed = path.StartsWith("/", StringComparison.Ordinal) ? path[1..] : path;
        var bytes = Encoding.UTF8.GetBytes(Salt + trimmed + s);
        return Convert.ToHexString(MD5.HashData(bytes)).ToLowerInvariant();
    }

    public static string BuildDirectUrl(string host, string path, string ts, string s)
    {
        if (string.IsNullOrWhiteSpace(host)) throw new ArgumentException("host is required", nameof(host));
        if (string.IsNullOrWhiteSpace(ts)) throw new ArgumentException("ts is required", nameof(ts));
        if (path == null) throw new ArgumentNullException(nameof(path));
        if (s == null) throw new ArgumentNullException(nameof(s));
        host = host.Trim();
        if (host.StartsWith("https://", StringComparison.OrdinalIgnoreCase)) host = host[8..];
        else if (host.StartsWith("http://", StringComparison.OrdinalIgnoreCase)) host = host[7..];
        host = host.TrimEnd('/');
        if (host.Contains('/')) throw new ArgumentException("host must not contain a path", nameof(host));
        var p = path.StartsWith("/", StringComparison.Ordinal) ? path : "/" + path;
        var md5 = DeriveMd5(p, s);
        return "https://" + host + "/get-mp3/" + md5 + "/" + ts + p;
    }

    /// <summary>Parse the download-info XML defensively (DTD prohibited, external resolver disabled).</summary>
    public static DownloadInfoXml ParseXml(string xml)
    {
        if (string.IsNullOrWhiteSpace(xml)) throw new StreamUnavailableException("download-info XML was empty.");
        XDocument doc;
        try
        {
            var settings = new XmlReaderSettings
            {
                DtdProcessing = DtdProcessing.Prohibit,
                XmlResolver = null,
                IgnoreComments = true,
                IgnoreWhitespace = true,
            };
            using var sr = new StringReader(xml);
            using var reader = XmlReader.Create(sr, settings);
            doc = XDocument.Load(reader, LoadOptions.None);
        }
        catch (Exception ex) when (ex is XmlException or InvalidOperationException)
        {
            throw new StreamUnavailableException("download-info XML was malformed.", ex);
        }

        var root = doc.Root ?? throw new StreamUnavailableException("download-info XML had no root element.");
        string? Find(string name) => root.Descendants().FirstOrDefault(e => string.Equals(e.Name.LocalName, name, StringComparison.OrdinalIgnoreCase))?.Value?.Trim();
        var result = new DownloadInfoXml
        {
            Host = Find("host") ?? "",
            Path = Find("path") ?? "",
            Ts = Find("ts") ?? "",
            S = Find("s") ?? "",
        };
        if (result.Host.Length == 0 || result.Path.Length == 0 || result.Ts.Length == 0 || result.S.Length == 0)
            throw new StreamUnavailableException("download-info XML was missing host/path/ts/s.");
        return result;
    }
}
