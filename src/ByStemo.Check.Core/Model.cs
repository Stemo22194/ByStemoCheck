using System.Text.Json;
using System.Text.Json.Serialization;

namespace ByStemo.Check.Core;

public class CheckException(string message, Exception? inner = null) : Exception(message, inner);

public enum SourceKind { Online, Folder, Forge }
public enum Area { Contents, Works, Look, Search, Duties, Publish }
public enum Severity { Fix, Judge }

public static class Names
{
    public static readonly IReadOnlyDictionary<Area, string> Areas = new Dictionary<Area, string>
    {
        [Area.Contents] = "Contenuti", [Area.Works] = "Funzionamento", [Area.Look] = "Aspetto",
        [Area.Search] = "Google e condivisione", [Area.Duties] = "Obblighi", [Area.Publish] = "Pubblicazione"
    };
    public static string Of(SourceKind kind) => kind switch { SourceKind.Online => "Sito online", SourceKind.Folder => "Cartella", _ => "Progetto Forge" };
}

// ---- What the browser saw in a page, once for each width. Written by raccolta.js.

public record LinkFact(string Raw, string Url, string Text, string At, bool Handled = false, bool Lost = false);
public record ImageFact(string Raw, string Url, string At, bool Broken, bool Alt);
public record TextFact(string At, string Text, string Fore, string Back, double Ratio, bool Large);
public record SmallFact(string At, string Text, double Size);
public record WideFact(string At, string Name, double Right);
public record FormFact(string At, string Action, bool Handled, bool Search);
public record MarkFact(string At, string Text);

public class PageFacts
{
    public string Url { get; set; } = "";
    public string Title { get; set; } = "";
    public string? Description { get; set; }
    public string? Lang { get; set; }
    public string? Viewport { get; set; }
    public string? Robots { get; set; }
    public string? OgTitle { get; set; }
    public string? OgImage { get; set; }
    public bool Icon { get; set; }
    public string Text { get; set; } = "";
    public double Width { get; set; }
    public double ScrollWidth { get; set; }
    /// <summary>Texts over photos and gradients, whose contrast cannot be computed.</summary>
    public int Covered { get; set; }
    public double LoadMs { get; set; }
    public List<LinkFact> Links { get; set; } = new();
    public List<ImageFact> Images { get; set; } = new();
    public List<TextFact> Pale { get; set; } = new();
    public List<SmallFact> Small { get; set; } = new();
    public List<WideFact> Wide { get; set; } = new();
    public List<FormFact> Forms { get; set; } = new();
    public List<MarkFact> Marks { get; set; } = new();
    public List<string> Errors { get; set; } = new();
    public List<string> Failed { get; set; } = new();
    /// <summary>Other sites shown inside the page, such as maps and videos.</summary>
    public List<string> Frames { get; set; } = new();
    /// <summary>Languages of the other versions of the page.</summary>
    public List<string> Langs { get; set; } = new();
    public bool Password { get; set; }

    public static readonly JsonSerializerOptions Json = new() { PropertyNameCaseInsensitive = true };
    public static PageFacts Parse(string json) => JsonSerializer.Deserialize<PageFacts>(json, Json) ?? throw new CheckException("La pagina non ha risposto al controllo.");
}

/// <summary>A file the page asked for.</summary>
public record Resource(string Url, int Status, long Size, string Type);

public class PageVisit
{
    /// <summary>The address, or the path inside the folder.</summary>
    public required string Id { get; init; }
    public required string Label { get; init; }
    public required string Url { get; init; }
    public required PageFacts Desktop { get; init; }
    public required PageFacts Phone { get; init; }
    public List<Resource> Resources { get; init; } = new();
}

public enum LinkState { Good, Missing, Silent, Unknown }

public record Connection(bool Https, bool Valid, DateTime? Expires, bool? Redirects, bool? NotFoundPage);

/// <summary>Everything collected before judging.</summary>
public class SiteFacts
{
    public required SourceKind Kind { get; init; }
    public List<PageVisit> Pages { get; init; } = new();
    public Dictionary<string, LinkState> Links { get; init; } = new();
    public FolderSource? Folder { get; init; }
    public Connection? Connection { get; init; }
    /// <summary>Whether the whole site was visited, so that something missing is really missing.</summary>
    public bool Whole { get; init; } = true;
    public List<string> Notes { get; init; } = new();
    /// <summary>Null when it was not looked for.</summary>
    public bool? Sitemap { get; set; }
    public bool? RobotsFile { get; set; }
}

// ---- What the user reads

/// <summary>Where a finding is. An empty page means the whole site.</summary>
public record Place(string Page, string? At = null, bool PhoneOnly = false, string Detail = "", string? File = null, int Line = 0);

public class Finding
{
    public string Rule { get; set; } = "";
    /// <summary>The same problem keeps the same key from one check to the next.</summary>
    public string Key { get; set; } = "";
    public string Why { get; set; } = "";
    public string? Advice { get; set; }
    public List<Place> Places { get; set; } = new();
    public bool New { get; set; }

    [JsonIgnore] public Rule Info => RuleBook.Get(Rule);
    [JsonIgnore] public bool PhoneOnly => Places.Count > 0 && Places.All(p => p.PhoneOnly);
}

public record PageRef(string Id, string Label, string Url);

public class CheckResult
{
    public SourceKind Kind { get; set; }
    public string Target { get; set; } = "";
    public string Name { get; set; } = "";
    public DateTime When { get; set; }
    public bool WholeSite { get; set; } = true;
    public int MaxPages { get; set; } = 40;
    public List<Area> Areas { get; set; } = new();
    public List<PageRef> Pages { get; set; } = new();
    public List<Finding> Findings { get; set; } = new();
    /// <summary>Ids of the rules that found nothing.</summary>
    public List<string> Passed { get; set; } = new();
    public List<Finding> Resolved { get; set; } = new();
    public Dictionary<string, string> Ignored { get; set; } = new();
    public List<string> Notes { get; set; } = new();
    public bool Repeated { get; set; }
    /// <summary>The consultation of Scope it is compared with, if any.</summary>
    public int? ScopeId { get; set; }
    public string? Client { get; set; }
    public List<Agreed> Agreed { get; set; } = new();

    public IEnumerable<Finding> Open(Severity severity) => Findings.Where(f => f.Info.Severity == severity && !Ignored.ContainsKey(f.Key));
    [JsonIgnore] public IEnumerable<Finding> Set => Findings.Where(f => Ignored.ContainsKey(f.Key));
    [JsonIgnore] public IReadOnlyList<Finding> Numbered => Open(Severity.Fix).Concat(Open(Severity.Judge)).ToList();

    /// <summary>Compares with the previous check of the same target. Only what was looked at again can be called resolved.</summary>
    public void Follow(CheckResult before)
    {
        Repeated = true;
        var now = Findings.Select(f => f.Key).ToHashSet();
        var known = before.Findings.Select(f => f.Key).ToHashSet();
        var looked = Passed.Concat(Findings.Select(f => f.Rule)).ToHashSet();
        var visited = Pages.Select(p => p.Id).ToHashSet();
        bool Again(Finding f) => looked.Contains(f.Rule) && f.Places.All(p => p.Page == "" || visited.Contains(p.Page));
        foreach (var finding in Findings) finding.New = !known.Contains(finding.Key) && before.Areas.Contains(finding.Info.Area)
            && (before.WholeSite || finding.Places.Any(p => before.Pages.Any(q => q.Id == p.Page)));
        Resolved = before.Resolved.Concat(before.Findings.Where(f => !before.Ignored.ContainsKey(f.Key) && Again(f)))
            .Where(f => !now.Contains(f.Key)).DistinctBy(f => f.Key).ToList();
        // So does what the user has confirmed by looking.
        foreach (var item in Agreed) item.ByUser = before.Agreed.FirstOrDefault(a => a.Name == item.Name)?.ByUser;
        // A reason given once stays, even if the problem goes away and comes back.
        foreach (var (key, reason) in before.Ignored) Ignored.TryAdd(key, reason);
    }
}
