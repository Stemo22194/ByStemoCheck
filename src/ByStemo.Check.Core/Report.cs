using System.Globalization;
using QuestPDF.Drawing;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;

namespace ByStemo.Check.Core;

public class ReportOptions
{
    public bool ForClient { get; set; } = true;
    /// <summary>True for the site of someone who is not a client yet.</summary>
    public bool FirstMeeting { get; set; }
    public bool Passed { get; set; } = true;
    public bool Ignored { get; set; }
    public string Note { get; set; } = "";
    public string Company { get; set; } = "By Stemo";
    public string Contacts { get; set; } = "";
    public byte[]? Logo { get; set; }
}

public static class Report
{
    private const string Ink = "#17191E", Soft = "#555A64", Line = "#DCDCD6", Red = "#B3261E", Amber = "#8F4A06", Green = "#2F6B2F";
    private static readonly CultureInfo Italian = CultureInfo.GetCultureInfo("it-IT");

    static Report()
    {
        QuestPDF.Settings.License = LicenseType.Community;
        // QuestPDF ends its list of fonts with Lato, a file that a single executable does not have. Inter and Manrope are always there.
        QuestPDF.Settings.ThrowOnMissingFontFamilies = false;
        var assembly = typeof(Report).Assembly;
        foreach (var name in assembly.GetManifestResourceNames().Where(n => n.StartsWith("Fonts.")))
            FontManager.RegisterFontFromEmbeddedResource(assembly, name);
    }

    public static void Save(CheckResult result, ReportOptions options, string path)
    {
        var bytes = Build(result, options).GeneratePdf();
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllBytes(path, bytes);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            throw new CheckException("Non è stato possibile salvare il rapporto. Forse il file è aperto in un altro programma.", ex);
        }
    }

    /// <summary>The same pages as pictures, for the preview.</summary>
    public static List<byte[]> Pages(CheckResult result, ReportOptions options)
        => Build(result, options).GenerateImages(new ImageGenerationSettings { RasterDpi = 144, ImageFormat = ImageFormat.Png }).ToList();

    public static string Intro(CheckResult r, ReportOptions o)
    {
        var some = r.Findings.Any(f => !r.Ignored.ContainsKey(f.Key));
        if (!o.ForClient) return "I punti aperti, con la posizione e la correzione proposta.";
        if (o.FirstMeeting) return some ? "Abbiamo guardato il sito attuale come farebbe un vostro cliente, da computer e da telefono. Ecco cosa si può migliorare." : "Abbiamo guardato il sito attuale come farebbe un vostro cliente, da computer e da telefono. Nei controlli fatti non sono emersi problemi.";
        return some ? "Abbiamo controllato il sito prima della consegna. Questi sono i punti ancora aperti." : "Abbiamo controllato il sito prima della consegna. Non restano punti aperti.";
    }

    private static Document Build(CheckResult r, ReportOptions o) => Document.Create(document => document.Page(page =>
    {
        page.Size(PageSizes.A4);
        page.MarginHorizontal(50);
        page.MarginVertical(42);
        page.DefaultTextStyle(x => x.FontFamily("Inter").FontSize(10).FontColor(Ink).LineHeight(1.45f));
        page.Header().ShowOnce().PaddingBottom(28).Row(row =>
        {
            if (o.Logo != null) row.RelativeItem().Height(34).AlignLeft().Image(o.Logo).FitArea();
            else row.RelativeItem().AlignMiddle().Text(o.Company).FontFamily("Manrope").Bold().FontSize(13);
            row.ConstantItem(170).AlignMiddle().AlignRight().Text(r.When.ToString("d MMMM yyyy", Italian)).FontColor(Soft);
        });
        page.Footer().PaddingTop(12).Row(row =>
        {
            row.RelativeItem().Text(o.Contacts.Trim() == "" ? o.Company : $"{o.Company}, {o.Contacts.Trim()}").FontSize(8.5f).FontColor(Soft);
            row.ConstantItem(60).AlignRight().Text(t => { t.DefaultTextStyle(x => x.FontSize(8.5f).FontColor(Soft)); t.CurrentPageNumber(); t.Span(" di "); t.TotalPages(); });
        });
        page.Content().Column(c => Content(c, r, o));
    }));

    private static void Content(ColumnDescriptor c, CheckResult r, ReportOptions o)
    {
        var (fix, judge, set) = (r.Open(Severity.Fix).ToList(), r.Open(Severity.Judge).ToList(), r.Set.ToList());
        c.Item().Text(!o.ForClient ? "Elenco tecnico" : o.FirstMeeting ? "Analisi del sito attuale" : "Controllo del sito").FontFamily("Manrope").Bold().FontSize(23);
        c.Item().PaddingTop(8).MaxWidth(420).Text(Intro(r, o)).FontSize(11.5f);
        if (o.Note.Trim() != "") c.Item().PaddingTop(8).MaxWidth(420).Text(o.Note.Trim()).FontSize(11.5f);
        c.Item().PaddingTop(12).Text(t =>
        {
            t.Span(o.ForClient && r.Kind != SourceKind.Online ? r.Name : r.Target).SemiBold();
            t.Line("");
            t.Span($"{(r.Pages.Count == 1 ? "1 pagina controllata" : r.Pages.Count + " pagine controllate")}, da computer e da telefono").FontColor(Soft);
        });
        c.Item().PaddingTop(18).Row(row =>
        {
            void Number(int n, string text, string color) => row.AutoItem().PaddingRight(30).Column(x => { x.Item().Text(n.ToString()).FontFamily("Manrope").Bold().FontSize(22).FontColor(color); x.Item().Text(text); });
            Number(fix.Count, "da correggere", fix.Count > 0 ? Red : Ink);
            Number(judge.Count, "da valutare", judge.Count > 0 ? Amber : Ink);
            Number(r.Passed.Count, "a posto", Green);
            if (r.Resolved.Count > 0) Number(r.Resolved.Count, r.Resolved.Count == 1 ? "risolto" : "risolti", Green);
        });

        List("Da correggere", fix);
        List("Da valutare", judge);
        if (r.Resolved.Count > 0) Lines("Risolti dal primo controllo", Distinct(r.Resolved.Select(f => f.Info.Title)));
        if (o.Passed && r.Passed.Count > 0) Lines("A posto", r.Passed.Select(p => RuleBook.Get(p).Good.Split(" (")[0]));
        if (o.Ignored && set.Count > 0) Lines("Lasciati così", set.Select(f => $"{f.Info.Title}: {char.ToLower(r.Ignored[f.Key][0])}{r.Ignored[f.Key][1..]}"));
        if (!o.ForClient && r.Notes.Count > 0) Lines("Da sapere", r.Notes);

        var last = "Il controllo riguarda ciò che si vede nelle pagine indicate. Non valuta la validità legale dei testi e non è una verifica di sicurezza.";
        if (!o.Ignored && set.Count > 0) last += set.Count == 1 ? " Un punto segnalato è stato escluso da questo rapporto." : $" {set.Count} punti segnalati sono stati esclusi da questo rapporto.";
        c.Item().PaddingTop(24).Text(last).FontSize(8.5f).FontColor(Soft);

        void Title(string text) => c.Item().EnsureSpace(70).PaddingTop(24).PaddingBottom(2).Text(text).FontFamily("Manrope").Bold().FontSize(14);
        void Lines(string title, IEnumerable<string> lines)
        {
            Title(title);
            foreach (var line in lines) c.Item().BorderBottom(.6f).BorderColor(Line).PaddingVertical(5).Text(line);
        }
        void List(string title, List<Finding> list)
        {
            if (list.Count == 0) return;
            Title(title);
            if (o.ForClient)
                // Three broken links are one thing for the client, said once with the pages.
                foreach (var group in list.GroupBy(f => f.Rule))
                    Item(group.First().Info.Title, Client(group.ToList()), Where(r, group.SelectMany(f => f.Places)), null);
            else foreach (var f in list)
                Item(f.Info.Title, $"{f.Why} {f.Advice ?? f.Info.Advice}", null, f.Places.Take(6).Select(p => Position(r, p)).Concat(f.Places.Count > 6 ? new[] { $"e altri {f.Places.Count - 6} punti" } : Array.Empty<string>()));
        }
        void Item(string title, string text, string? where, IEnumerable<string>? code) => c.Item().ShowEntire().BorderBottom(.6f).BorderColor(Line).PaddingVertical(8).Column(x =>
        {
            x.Item().Text(title).SemiBold();
            x.Item().Text(text).FontColor("#33363D");
            if (where != null) x.Item().Text(where).FontSize(9).FontColor(Soft);
            foreach (var line in code ?? Array.Empty<string>()) x.Item().PaddingTop(2).Text(line).FontSize(8.5f).FontColor(Soft);
        });
    }

    private static IEnumerable<string> Distinct(IEnumerable<string> lines) => lines.GroupBy(l => l).Select(g => g.Count() == 1 ? g.Key : $"{g.Key} ({g.Count()})");
    private static string Client(List<Finding> group) => group.Count == 1 ? group[0].Info.Client : $"{group[0].Info.Client} Succede in {group.Count} casi.";

    private static string? Where(CheckResult r, IEnumerable<Place> places)
    {
        var labels = places.Where(p => p.Page != "").Select(p => r.Pages.FirstOrDefault(q => q.Id == p.Page)?.Label ?? p.Page).Distinct().ToList();
        if (labels.Count == 0) return null;
        if (r.Pages.Count > 1 && labels.Count == r.Pages.Count) return "In tutte le pagine controllate";
        return (labels.Count == 1 ? "Pagina: " : "Pagine: ") + string.Join(", ", labels.Take(6)) + (labels.Count > 6 ? $" e altre {labels.Count - 6}" : "");
    }

    /// <summary>File and line for a folder, address for a site.</summary>
    public static string Position(CheckResult r, Place p)
    {
        var at = p.File != null ? p.File + (p.Line > 0 ? $", riga {p.Line}" : "") : r.Pages.FirstOrDefault(q => q.Id == p.Page)?.Url ?? "Tutto il sito";
        return p.Detail == "" || p.Detail == p.File || p.Detail == at ? at : $"{at}\n{p.Detail}";
    }
}
