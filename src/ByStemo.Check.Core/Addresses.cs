using System.Net;

namespace ByStemo.Check.Core;

public static class Addresses
{
    /// <summary>Accepts what people write: "www.esempio.it", with or without https. Null when it cannot be a site.</summary>
    public static Uri? Parse(string text)
    {
        text = text.Trim();
        if (text.Length == 0 || text.Any(char.IsWhiteSpace)) return null;
        if (!text.Contains("://")) text = "https://" + text;
        if (!Uri.TryCreate(text, UriKind.Absolute, out var uri) || uri.Scheme is not ("http" or "https") || uri.UserInfo != "") return null;
        return uri.Host.Contains('.') || uri.IsLoopback ? uri : null;
    }

    public static string Host(Uri uri) => uri.IdnHost.StartsWith("www.", StringComparison.OrdinalIgnoreCase) ? uri.IdnHost[4..].ToLowerInvariant() : uri.IdnHost.ToLowerInvariant();
    public static bool SameSite(Uri a, Uri b) => Host(a) == Host(b) && (a.Port == b.Port || a.IsDefaultPort && b.IsDefaultPort);

    /// <summary>One id for the ways a page can be written: with index.html, a final slash, a fragment.</summary>
    public static string Id(Uri uri)
    {
        var path = uri.AbsolutePath;
        var last = path[(path.LastIndexOf('/') + 1)..];
        if (last.ToLowerInvariant() is "index.html" or "index.htm" or "index.php") path = path[..^last.Length];
        path = path.TrimEnd('/');
        return (path.Length == 0 ? "/" : path) + uri.Query;
    }

    public static string Label(string id)
    {
        var path = id.Split('?')[0].Trim('/').Replace('\\', '/');
        if (path.EndsWith("/index.html", StringComparison.OrdinalIgnoreCase)) path = path[..^11];
        if (path.Length == 0 || path.ToLowerInvariant() is "index.html" or "index.htm") return id.Contains('?') ? id : "Home";
        var name = Uri.UnescapeDataString(path[(path.LastIndexOf('/') + 1)..]);
        var dot = name.LastIndexOf('.');
        if (dot > 0) name = name[..dot];
        name = name.Replace('-', ' ').Replace('_', ' ').Trim();
        return name.Length == 0 ? path : char.ToUpper(name[0]) + name[1..];
    }

    private static readonly HashSet<string> PageTypes = new(StringComparer.OrdinalIgnoreCase) { "", ".html", ".htm", ".php", ".asp", ".aspx", ".jsp" };
    /// <summary>Whether a link leads to a page rather than to a picture or a document.</summary>
    public static bool IsPage(Uri uri) => PageTypes.Contains(Path.GetExtension(uri.AbsolutePath));

    /// <summary>A home router or a program on this computer: a page on the internet must not make Check call them.</summary>
    public static bool IsPrivate(Uri uri)
    {
        if (uri.IsLoopback || !uri.Host.Contains('.') && uri.HostNameType == UriHostNameType.Dns || uri.Host.EndsWith(".local", StringComparison.OrdinalIgnoreCase)) return true;
        return IPAddress.TryParse(uri.Host.Trim('[', ']'), out var ip) && IsPrivate(ip);
    }

    public static bool IsPrivate(IPAddress ip)
    {
        if (ip.IsIPv4MappedToIPv6) ip = ip.MapToIPv4();
        if (IPAddress.IsLoopback(ip) || ip.IsIPv6LinkLocal || ip.IsIPv6UniqueLocal || ip.IsIPv6SiteLocal || ip.Equals(IPAddress.IPv6Any)) return true;
        var b = ip.GetAddressBytes();
        return b.Length == 4 && (b[0] is 0 or 10 or 127 || b[0] == 172 && b[1] is >= 16 and <= 31 || b[0] == 192 && b[1] == 168 || b[0] == 169 && b[1] == 254 || b[0] == 100 && b[1] is >= 64 and <= 127);
    }
}

/// <summary>The part of robots.txt that applies to everyone: where Check does not go by itself.</summary>
public class Robots
{
    private readonly List<(string Path, bool Allow)> _rules = new();
    /// <summary>The file says where the map of the site is.</summary>
    public bool Sitemap { get; private set; }

    public static Robots Parse(string text)
    {
        var robots = new Robots();
        bool ours = false, header = false;
        foreach (var raw in text.Split('\n'))
        {
            var line = raw.Split('#')[0].Trim();
            var colon = line.IndexOf(':');
            if (colon < 0) continue;
            var (name, value) = (line[..colon].Trim().ToLowerInvariant(), line[(colon + 1)..].Trim());
            if (name == "sitemap") { robots.Sitemap = true; continue; }
            if (name == "user-agent")
            {
                ours = header && ours || value == "*";
                header = true;
                continue;
            }
            header = false;
            if (ours && value.Length > 0 && name is ("disallow" or "allow")) robots._rules.Add((value, name == "allow"));
        }
        return robots;
    }

    public bool Allows(string path)
    {
        var best = _rules.Where(r => Matches(r.Path, path)).OrderByDescending(r => r.Path.Length).ThenByDescending(r => r.Allow).FirstOrDefault();
        return best.Path == null || best.Allow;
    }

    private static bool Matches(string rule, string path)
    {
        var pattern = "^" + System.Text.RegularExpressions.Regex.Escape(rule).Replace("\\*", ".*");
        if (pattern.EndsWith("\\$")) pattern = pattern[..^2] + "$";
        return System.Text.RegularExpressions.Regex.IsMatch(path, pattern, System.Text.RegularExpressions.RegexOptions.NonBacktracking);
    }
}
