using ByStemo.Check.Core;

namespace ByStemo.Check.UI.Models;

/// <summary>An invented check, for the preview of the models.</summary>
public static class SampleResult
{
    public static CheckResult Create()
    {
        var open = new[] { "link", "contrasto", "alt" }.Select(RuleBook.Get).ToList();
        return new()
        {
            Kind = SourceKind.Online, Target = "https://example.com/", Name = "example.com", Client = "Cliente di esempio", When = DateTime.Today, Areas = Enum.GetValues<Area>().ToList(),
            Pages = { new("/", "Home", "https://example.com/"), new("/contatti", "Contatti", "https://example.com/contatti") },
            Findings = open.Select(r => new Finding { Rule = r.Id, Key = r.Id, Why = r.Client, Places = { new("/") } }).ToList(),
            Passed = { "segnaposto", "numero", "immagine", "form", "schermo", "titolo", "descrizione", "piva", "privacy", "https", "http" }
        };
    }
}
