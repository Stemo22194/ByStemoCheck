using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace ByStemo.Check.Core;

public record ForgeStep(string Text, bool Done);
public record ForgeData(string Name, IReadOnlyDictionary<string, string> Values, IReadOnlyList<ForgeStep> Steps);

/// <summary>A site on disk. It is only read: nothing here writes.</summary>
public class FolderSource
{
    /// <summary>A made-up address, served from the folder. It is never looked up on the internet.</summary>
    public const string Origin = "https://sito.check.test";
    private const int MaxFiles = 20000;
    private static readonly HashSet<string> Skipped = new(StringComparer.OrdinalIgnoreCase) { "node_modules", ".git", ".vs", ".vscode", ".idea" };

    public string Root { get; }
    public bool HasGit { get; }
    /// <summary>Relative paths with "/", as they are written on disk.</summary>
    public IReadOnlyList<string> Files { get; }
    public ForgeData? Forge { get; }
    private readonly Dictionary<string, string> _byName;
    private readonly Dictionary<string, string[]> _lines = new();

    private FolderSource(string root, List<string> files, ForgeData? forge)
    {
        (Root, Files, Forge) = (root, files, forge);
        HasGit = Directory.Exists(Path.Combine(root, ".git"));
        _byName = files.GroupBy(f => f, StringComparer.OrdinalIgnoreCase).ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);
    }

    public static FolderSource Open(string folder, bool forge = false)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(folder) || !Path.IsPathFullyQualified(folder) || !Directory.Exists(folder))
                throw new CheckException("La cartella non esiste più, o il percorso non è completo.");
            var root = Path.TrimEndingDirectorySeparator(Path.GetFullPath(folder));
            var files = new List<string>();
            void Walk(DirectoryInfo at)
            {
                foreach (var entry in at.EnumerateFileSystemInfos().OrderBy(e => e.Name, StringComparer.OrdinalIgnoreCase))
                {
                    // Links may lead outside the folder.
                    if (entry.LinkTarget != null) continue;
                    if (entry is DirectoryInfo inner) { if (!Skipped.Contains(inner.Name)) Walk(inner); }
                    else files.Add(Path.GetRelativePath(root, entry.FullName).Replace('\\', '/'));
                    if (files.Count > MaxFiles) throw new CheckException("La cartella contiene troppi file. Scegli quella del sito, non una che ne contiene molti.");
                }
            }
            Walk(new DirectoryInfo(root));
            var data = File.Exists(Path.Combine(root, "forge.json")) ? ReadForge(root) : null;
            if (forge && data == null) throw new CheckException("Questa cartella non è un progetto creato con Forge: manca forge.json.");
            var source = new FolderSource(root, files, forge ? data : null);
            if (source.Pages.Count == 0)
                throw new CheckException("In questa cartella non ci sono pagine HTML. Se il sito va compilato, scegli la cartella del risultato, di solito dist o build.");
            return source;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            throw new CheckException("Una parte della cartella non è leggibile.", ex);
        }
    }

    /// <summary>The home page first, then the closest to the root.</summary>
    public IReadOnlyList<string> Pages => Files.Where(f => Path.GetExtension(f).ToLowerInvariant() is ".html" or ".htm")
        .OrderBy(f => f.Equals("index.html", StringComparison.OrdinalIgnoreCase) ? 0 : 1).ThenBy(f => f.Count(c => c == '/')).ThenBy(f => f, StringComparer.OrdinalIgnoreCase).ToList();

    public static string UrlOf(string file) => $"{Origin}/{string.Join('/', file.Split('/').Select(Uri.EscapeDataString))}";
    public static bool Owns(Uri uri) => uri.Host == "sito.check.test";

    /// <summary>The file an address asks for, as hosting services find it. Exact is false when only the capital letters differ.</summary>
    public (string File, bool Exact)? Find(Uri uri)
    {
        string path;
        try { path = Uri.UnescapeDataString(uri.AbsolutePath).TrimStart('/').Replace('\\', '/'); }
        catch (UriFormatException) { return null; }
        var trimmed = path.TrimEnd('/');
        foreach (var name in new[] { path, trimmed.Length == 0 ? "index.html" : trimmed + "/index.html", trimmed + ".html" })
            if (name.Length > 0 && _byName.TryGetValue(name, out var file))
                return (file, Files.Contains(name));
        // Not listed, because it is never part of the site's own pages, but a page may use it.
        return path.StartsWith("node_modules/", StringComparison.Ordinal) && !path.Contains("..") && File.Exists(Path.Combine(Root, path)) ? (path, true) : null;
    }

    public byte[] Read(string file) => File.ReadAllBytes(Path.Combine(Root, file));
    public long Size(string file) => new FileInfo(Path.Combine(Root, file)).Length;

    /// <summary>The first line containing one of the texts, tried in order. Zero when none is there.</summary>
    public int LineOf(string file, params string?[] texts)
    {
        if (!_lines.TryGetValue(file, out var lines))
        {
            try { lines = Text(Read(file)).Split('\n'); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { lines = Array.Empty<string>(); }
            _lines[file] = lines;
        }
        // What is seen in the page is in the body: the same words may also be in the title.
        var body = Math.Max(0, Array.FindIndex(lines, l => l.Contains("<body", StringComparison.OrdinalIgnoreCase)));
        foreach (var text in texts)
        {
            if (string.IsNullOrWhiteSpace(text)) continue;
            foreach (var form in new[] { text, System.Net.WebUtility.HtmlEncode(text), text.Replace("&", "&amp;") }.Distinct())
                foreach (var from in new[] { body, 0 }.Distinct())
                    for (var i = from; i < lines.Length; i++)
                        if (lines[i].Contains(form, StringComparison.Ordinal)) return i + 1;
        }
        return 0;
    }

    private static string Text(byte[] bytes)
    {
        try { return new UTF8Encoding(false, true).GetString(bytes); }
        catch (DecoderFallbackException) { return Encoding.Latin1.GetString(bytes); }
    }

    public string ReadText(string file) => Text(Read(file));

    private static readonly Regex Secret = new(@"^(\.env(\..+)?|id_(rsa|ed25519|ecdsa)|.*\.(pem|key|pfx|p12|kdbx|sql|sqlite|bak)|\.htpasswd|wp-config\.php|secrets?\.(json|ya?ml)|credentials(\.json)?)$", RegexOptions.IgnoreCase);
    public IEnumerable<string> Secrets => Files.Where(f => Secret.IsMatch(Path.GetFileName(f)) && !Regex.IsMatch(f, @"\.(example|sample|esempio)$", RegexOptions.IgnoreCase));

    private static readonly HashSet<string> WorkFiles = new(StringComparer.OrdinalIgnoreCase) { "forge.json", "DA-FARE.md", "package.json", "package-lock.json", "Thumbs.db", ".DS_Store" };
    /// <summary>In a Forge project the first two belong there: the export leaves them out.</summary>
    public IEnumerable<string> Leftovers => Files.Where(f => WorkFiles.Contains(Path.GetFileName(f))
        && !(Forge != null && f is ("forge.json" or "DA-FARE.md"))).Concat(HasGit && Forge == null ? new[] { ".git" } : Array.Empty<string>());

    public static ForgeData ReadForge(string root)
    {
        try
        {
            using var json = JsonDocument.Parse(File.ReadAllText(Path.Combine(root, "forge.json")));
            var values = new Dictionary<string, string>();
            if (json.RootElement.TryGetProperty("valori", out var all) && all.ValueKind == JsonValueKind.Object)
                foreach (var value in all.EnumerateObject())
                    if (value.Value.ValueKind == JsonValueKind.String) values[value.Name] = value.Value.GetString()!;
            var page = Path.Combine(root, "DA-FARE.md");
            var ticks = File.Exists(page) ? File.ReadAllLines(page) : Array.Empty<string>();
            var steps = new List<ForgeStep>();
            if (json.RootElement.TryGetProperty("passaggi", out var list) && list.ValueKind == JsonValueKind.Array)
                foreach (var step in list.EnumerateArray())
                {
                    if (step.ValueKind != JsonValueKind.Object) continue;
                    string? text = null;
                    var done = false;
                    foreach (var p in step.EnumerateObject())
                        if (p.Name == "testo") text = p.Value.GetString();
                        else if (p.Name == "fatto") done = p.Value.ValueKind == JsonValueKind.True;
                    if (string.IsNullOrWhiteSpace(text)) continue;
                    // The list is ticked by hand, so what it says counts more.
                    if (ticks.FirstOrDefault(l => Regex.IsMatch(l, @"^[-*] \[[ xX]\] ") && l[6..].StartsWith(text, StringComparison.Ordinal)) is { } line) done = line[3] != ' ';
                    steps.Add(new(text, done));
                }
            var name = values.GetValueOrDefault("NOME_CLIENTE")?.Trim();
            return new(string.IsNullOrEmpty(name) ? Path.GetFileName(root) : name, values, steps);
        }
        catch (Exception ex) when (ex is JsonException or InvalidOperationException)
        {
            throw new CheckException("Il file forge.json di questo progetto contiene un errore.", ex);
        }
    }

    public static string TypeOf(string file) => Path.GetExtension(file).ToLowerInvariant() switch
    {
        ".html" or ".htm" => "text/html; charset=utf-8", ".css" => "text/css; charset=utf-8", ".js" or ".mjs" => "text/javascript; charset=utf-8",
        ".json" or ".map" => "application/json", ".webmanifest" => "application/manifest+json", ".xml" => "application/xml", ".txt" => "text/plain; charset=utf-8",
        ".svg" => "image/svg+xml", ".png" => "image/png", ".jpg" or ".jpeg" => "image/jpeg", ".gif" => "image/gif", ".webp" => "image/webp", ".avif" => "image/avif", ".ico" => "image/x-icon",
        ".woff" => "font/woff", ".woff2" => "font/woff2", ".ttf" => "font/ttf", ".otf" => "font/otf",
        ".mp4" => "video/mp4", ".webm" => "video/webm", ".mp3" => "audio/mpeg", ".pdf" => "application/pdf", ".wasm" => "application/wasm", _ => "application/octet-stream"
    };
}

/// <summary>The projects Forge remembers, read from its own settings.</summary>
public record ForgeProject(string Folder, string Name, int Modules, int Left, DateTime When)
{
    public static List<ForgeProject> List(string forgeData)
    {
        var folders = new Dictionary<string, DateTime>(StringComparer.OrdinalIgnoreCase);
        var hidden = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        try
        {
            var file = Path.Combine(forgeData, "impostazioni.json");
            if (!File.Exists(file)) return new();
            using var json = JsonDocument.Parse(File.ReadAllText(file));
            if (json.RootElement.TryGetProperty("Recent", out var recent) && recent.ValueKind == JsonValueKind.Array)
                foreach (var item in recent.EnumerateArray())
                    if (item.TryGetProperty("Folder", out var folder) && folder.GetString() is { Length: > 0 } path)
                    {
                        path = Path.TrimEndingDirectorySeparator(path);
                        if (item.TryGetProperty("Hidden", out var h) && h.ValueKind == JsonValueKind.True) hidden.Add(path);
                        else folders[path] = item.TryGetProperty("When", out var w) && w.TryGetDateTime(out var when) ? when : default;
                    }
            if (json.RootElement.TryGetProperty("Projects", out var usual) && usual.GetString() is { Length: > 0 } root && Directory.Exists(root))
                foreach (var path in Directory.GetDirectories(root)) if (!hidden.Contains(path)) folders.TryAdd(path, Directory.GetLastWriteTime(path));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or InvalidOperationException or ArgumentException) { }
        var list = new List<ForgeProject>();
        foreach (var (folder, when) in folders)
            try
            {
                var path = Path.Combine(folder, "forge.json");
                if (!File.Exists(path)) continue;
                var data = FolderSource.ReadForge(folder);
                using var json = JsonDocument.Parse(File.ReadAllText(path));
                var modules = json.RootElement.TryGetProperty("moduli", out var m) && m.ValueKind == JsonValueKind.Array ? m.GetArrayLength() : 0;
                list.Add(new(folder, data.Name, modules, data.Steps.Count(s => !s.Done), when));
            }
            catch (Exception ex) when (ex is CheckException or IOException or UnauthorizedAccessException or JsonException) { }
        return list.OrderByDescending(p => p.When).ToList();
    }
}
