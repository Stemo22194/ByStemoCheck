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
    /// <summary>What was agreed in Scope, when the check knows it.</summary>
    public bool Agreed { get; set; } = true;
    public CheckResult? Before { get; set; }
    public string Note { get; set; } = "";
    public string Company { get; set; } = "By Stemo";
    public string Contacts { get; set; } = "";
    public byte[]? Logo { get; set; }
    /// <summary>core, dynamic or signature.</summary>
    public string Palette { get; set; } = "dynamic";
}

/// <summary>The report, in the same language as the documents of Scope: dark cover with the diagonal bands, white cards on paper.</summary>
public static class Report
{
    private sealed record Look(string Primary, string Paper, string Accent, string Secondary, string Muted, string Border, string Faint);

    private const string Display = "Manrope", Red = "#B3261E", Amber = "#B26A0B", OnDark = "#C9CBD1", White = "#FFFFFF";
    private const float Side = 42;
    private static readonly CultureInfo Italian = CultureInfo.GetCultureInfo("it-IT");

    private static Look LookFor(string palette) => palette switch
    {
        "core" => new("#17191E", "#F4F4F1", "#4778E8", "#858A96", "#5E6270", "#DCDCD6", "#E9EEFD"),
        "signature" => new("#171D2A", "#F2F0EA", "#C58B63", "#858D9C", "#5B6170", "#DDD7CA", "#F6EAE1"),
        _ => new("#151515", "#F5F5F2", "#B8D96B", "#858585", "#55564F", "#DADAD2", "#F1F6E3")
    };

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

    // ---- Words

    public static string Title(ReportOptions o) => !o.ForClient ? "Elenco tecnico" : o.Before != null ? "Prima e dopo" : o.FirstMeeting ? "Analisi del sito" : "Controllo del sito";

    public static string Intro(CheckResult r, ReportOptions o)
    {
        var some = r.Numbered.Count > 0;
        if (!o.ForClient) return "I punti aperti, con la posizione e la correzione proposta.";
        if (o.Before != null) return "Abbiamo fatto gli stessi controlli sulle due versioni del sito. Ecco cosa è cambiato.";
        if (o.FirstMeeting) return "Abbiamo guardato il sito attuale come farebbe un vostro cliente, da computer e da telefono. " + (some ? "Ecco cosa si può migliorare." : "Nei controlli fatti non sono emersi problemi.");
        return "Abbiamo controllato il sito prima della consegna. " + (some ? "Questi sono i punti ancora aperti." : "Non restano punti aperti.");
    }

    private static string Name(CheckResult r) => string.IsNullOrWhiteSpace(r.Client) ? r.Name : r.Client;

    // ---- Page

    private static Document Build(CheckResult r, ReportOptions o)
    {
        var c = LookFor(o.Palette);
        return Document.Create(document => document.Page(page =>
        {
            page.Size(PageSizes.A4);
            page.PageColor(c.Paper);
            page.DefaultTextStyle(x => x.FontFamily("Inter").FontSize(9.5f).FontColor(c.Primary).LineHeight(1.4f));
            page.Header().Column(header =>
            {
                header.Item().ShowOnce().Element(e => Cover(e, r, o, c));
                header.Item().SkipOnce().Element(e => Running(e, r, o, c));
            });
            page.Content().PaddingHorizontal(Side).PaddingTop(20).PaddingBottom(6).Column(column =>
            {
                column.Spacing(20);
                Content(column, r, o, c);
            });
            page.Footer().PaddingHorizontal(Side).PaddingBottom(22).BorderTop(.75f).BorderColor(c.Border).PaddingTop(8).DefaultTextStyle(x => x.FontSize(8).FontColor(c.Muted)).Row(row =>
            {
                row.RelativeItem().Text(string.Join("  ·  ", new[] { o.Company }.Concat(o.Contacts.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))));
                row.ConstantItem(50).AlignRight().Text(t => { t.CurrentPageNumber().SemiBold().FontColor(c.Primary); t.Span(" / "); t.TotalPages(); });
            });
        })).WithMetadata(new DocumentMetadata { Title = $"{Title(o)}: {Name(r)}", Author = o.Company, Language = "it-IT" });
    }

    private static void Cover(IContainer container, CheckResult r, ReportOptions o, Look c) => container.Background(c.Primary).Layers(layers =>
    {
        // The bands of the design system, kept to the right so the title stays clear.
        layers.Layer().AlignRight().Width(250).Svg(size => FormattableString.Invariant($"""
            <svg xmlns="http://www.w3.org/2000/svg" width="{size.Width}" height="{size.Height}" viewBox="0 0 {size.Width} {size.Height}"><g transform="translate({size.Width - 190} {size.Height - 220})">
            <path d="M200 -80 H252 L-48 220 H-100 Z" fill="{c.Secondary}" fill-opacity="0.24"/><path d="M272 -80 H372 L72 220 H-28 Z" fill="{c.Accent}"/><path d="M392 -80 H412 L112 220 H92 Z" fill="#FFFFFF" fill-opacity="0.9"/></g></svg>
            """));
        layers.PrimaryLayer().PaddingHorizontal(Side).PaddingTop(30).PaddingBottom(26).Column(column =>
        {
            column.Item().Height(38).Row(row =>
            {
                if (o.Logo != null) row.AutoItem().Background(White).CornerRadius(6).Padding(6).Image(o.Logo).FitHeight();
                else
                {
                    row.ConstantItem(42).AlignMiddle().Svg(Monogram(c.Accent, "#FFFFFF")).FitArea();
                    row.RelativeItem().PaddingLeft(10).AlignMiddle().Column(brand =>
                    {
                        brand.Item().Text(o.Company.ToUpper(Italian)).FontFamily(Display).ExtraBold().FontSize(14).LineHeight(1.15f).FontColor(White);
                        if (o.Company.Equals("By Stemo", StringComparison.OrdinalIgnoreCase)) brand.Item().Text("La tecnologia, resa utile.").FontSize(8.5f).FontColor(OnDark);
                    });
                }
            });
            column.Item().PaddingTop(30).Text(Title(o)).SemiBold().FontSize(10.5f).FontColor(c.Accent);
            column.Item().PaddingTop(3).PaddingRight(215).Text(Name(r)).FontFamily(Display).ExtraBold().FontSize(27).LineHeight(1.15f).FontColor(White);
            column.Item().PaddingTop(9).PaddingRight(215).Text(Intro(r, o)).FontSize(10.5f).FontColor(OnDark);
        });
    });

    private static void Running(IContainer container, CheckResult r, ReportOptions o, Look c) => container.PaddingHorizontal(Side).PaddingTop(24).BorderBottom(.75f).BorderColor(c.Border).PaddingBottom(9).Row(row =>
    {
        row.ConstantItem(20).Height(17.9f).Svg(Monogram(c.Accent, c.Primary)).FitArea();
        row.ConstantItem(170).PaddingLeft(7).AlignMiddle().Text(o.Company.ToUpper(Italian)).FontFamily(Display).ExtraBold().FontSize(9);
        row.RelativeItem().AlignMiddle().AlignRight().Text($"{Title(o)}, {Name(r)}").FontSize(8.5f).FontColor(c.Muted).ClampLines(1);
    });

    // ---- Content

    private static void Content(ColumnDescriptor column, CheckResult r, ReportOptions o, Look c)
    {
        var (fix, judge, set) = (r.Open(Severity.Fix).ToList(), r.Open(Severity.Judge).ToList(), r.Set.ToList());
        column.Item().ShowEntire().Element(e => Summary(e, r, o, c, Count(fix), Count(judge)));
        if (o.Note.Trim() != "") column.Item().Row(row =>
        {
            row.ConstantItem(4).Background(c.Accent);
            row.RelativeItem().PaddingLeft(12).PaddingVertical(2).Text(o.Note.Trim()).FontSize(10.5f);
        });
        if (o.Before != null) column.Item().Element(e => Change(e, new(o.Before, r), c));
        column.Item().ShowEntire().Element(e => Areas(e, r, c));
        if (o.Agreed && r.Agreed.Count > 0) column.Item().Element(e => AgreedList(e, r, o, c));

        var number = 0;
        Points("Da correggere", o.ForClient ? "Cose che non funzionano, mancano o creano un rischio." : null, fix, Red);
        Points("Da valutare", o.ForClient ? "Miglioramenti consigliati: si può decidere insieme se farli." : null, judge, Amber);

        if (r.Resolved.Count > 0 && o.Before == null) Ticks("Già risolti", r.Resolved.Select(f => f.Info.Title).GroupBy(t => t).Select(g => g.Count() == 1 ? g.Key : $"{g.Key} ({g.Count()})").ToList());
        if (o.Passed && r.Passed.Count > 0) Ticks("A posto", r.Passed.Select(p => RuleBook.Get(p).Good.Split(" (")[0]).ToList());
        if (o.Ignored && set.Count > 0) Plain("Lasciati così", set.Select(f => (f.Info.Title, r.Ignored[f.Key])));
        if (!o.ForClient && r.Notes.Count > 0) Plain("Da sapere", r.Notes.Select(n => (n, "")));

        column.Item().ShowEntire().Column(last =>
        {
            var text = "Il controllo riguarda ciò che si vede nelle pagine indicate. Non valuta la validità legale dei testi e non è una verifica di sicurezza.";
            if (!o.Ignored && set.Count > 0) text += set.Count == 1 ? " Un punto segnalato è stato escluso da questo rapporto." : $" {set.Count} punti segnalati sono stati esclusi da questo rapporto.";
            last.Item().Text(text).FontSize(8).FontColor(c.Muted);
        });

        // The number must be that of the points listed below.
        int Count(List<Finding> list) => o.ForClient ? list.Select(f => f.Rule).Distinct().Count() : list.Count;

        void Points(string title, string? below, List<Finding> list, string color)
        {
            if (list.Count == 0) return;
            column.Item().Column(all =>
            {
                all.Spacing(6);
                // The title goes with the first point: alone at the foot of a page it would announce nothing.
                Action<IContainer>? first = e => Heading(e, title, below, c);
                void Add(Action<IContainer> point)
                {
                    if (first is not { } head) { all.Item().ShowEntire().Element(point); return; }
                    all.Item().ShowEntire().Column(x => { x.Item().Element(head); x.Item().Element(point); });
                    first = null;
                }
                // Three broken links are one thing for the client, said once with the pages.
                if (o.ForClient) foreach (var group in list.GroupBy(f => f.Rule).Select(g => g.ToList()))
                    Point(Add, ++number, color, group[0].Info.Title, group.Count == 1 ? group[0].Info.Client : $"{group[0].Info.Client} Succede in {group.Count} casi.", Where(r, group.SelectMany(f => f.Places)), Names.Areas[group[0].Info.Area], null);
                else foreach (var f in list)
                    Point(Add, ++number, color, f.Info.Title, f.Why, null, Names.Areas[f.Info.Area], f);
            });
        }

        void Point(Action<Action<IContainer>> add, int n, string color, string title, string text, string? where, string area, Finding? technical) => add(e => e.Background(White).Border(.75f).BorderColor(c.Border).CornerRadius(8).PaddingVertical(11).PaddingHorizontal(14).Row(row =>
        {
            row.ConstantItem(30).Column(x => x.Item().Width(21).Height(21).Background(color).CornerRadius(6).AlignCenter().AlignMiddle().Text(n.ToString()).FontFamily(Display).ExtraBold().FontSize(9.5f).LineHeight(1).FontColor(White));
            row.RelativeItem().Column(x =>
            {
                x.Item().Row(top =>
                {
                    top.RelativeItem().Text(title).FontFamily(Display).Bold().FontSize(11);
                    top.AutoItem().PaddingLeft(10).AlignMiddle().Text(area).FontSize(8).FontColor(c.Muted);
                });
                x.Item().PaddingTop(1).Text(text);
                if (where != null) x.Item().PaddingTop(3).Text(where).FontSize(8.5f).FontColor(c.Muted);
                if (technical == null) return;
                x.Item().PaddingTop(3).Text(t => { t.Span("Correzione: ").SemiBold(); t.Span(technical.Advice ?? technical.Info.Advice); });
                foreach (var place in technical.Places.Take(6)) x.Item().PaddingTop(4).Background(c.Paper).CornerRadius(4).PaddingVertical(4).PaddingHorizontal(7).Text(Position(r, place)).FontSize(8).FontColor(c.Muted);
                if (technical.Places.Count > 6) x.Item().PaddingTop(4).Text($"e altri {technical.Places.Count - 6} punti").FontSize(8).FontColor(c.Muted);
            });
        }));

        void Ticks(string title, List<string> lines) => column.Item().Column(all =>
        {
            all.Item().EnsureSpace(80).Element(e => Heading(e, title, null, c));
            // Two columns read from top to bottom.
            var half = (lines.Count + 1) / 2;
            for (var i = 0; i < half; i++)
            {
                var (left, right) = (lines[i], i + half < lines.Count ? lines[i + half] : null);
                all.Item().ShowEntire().BorderTop(.75f).BorderColor(c.Border).PaddingVertical(5).Row(row =>
                {
                    row.Spacing(18);
                    row.RelativeItem().Element(e => Tick(e, left));
                    row.RelativeItem().Element(e => { if (right != null) Tick(e, right); });
                });
            }
            void Tick(IContainer e, string text) => e.Row(x => { x.ConstantItem(18).PaddingTop(1.5f).Height(10).AlignLeft().Svg(Mark(true, c)).FitArea(); x.RelativeItem().Text(text).FontSize(9); });
        });

        void Plain(string title, IEnumerable<(string Name, string Text)> lines) => column.Item().Column(all =>
        {
            all.Item().EnsureSpace(80).Element(e => Heading(e, title, null, c));
            foreach (var (name, text) in lines) all.Item().ShowEntire().BorderTop(.75f).BorderColor(c.Border).PaddingVertical(5).Text(t => { t.Span(name).SemiBold(); if (text != "") t.Span($"  {text}").FontColor(c.Muted); });
        });
    }

    private static void Summary(IContainer container, CheckResult r, ReportOptions o, Look c, int fix, int judge) => container.Row(row =>
    {
        row.Spacing(14);
        row.RelativeItem(3).Element(e => Card(e, c)).Table(table =>
        {
            table.ColumnsDefinition(x => { x.ConstantColumn(74); x.RelativeColumn(); });
            void Line(string label, string? value)
            {
                if (string.IsNullOrWhiteSpace(value)) return;
                table.Cell().PaddingVertical(3).Text(label).FontColor(c.Muted);
                table.Cell().PaddingVertical(3).Text(value).SemiBold();
            }
            // The path on this computer means nothing to the client.
            Line("Sito", r.Kind == SourceKind.Online || !o.ForClient ? r.Target : r.Name);
            Line("Data", r.When.ToString("d MMMM yyyy", Italian));
            Line("Pagine", r.Pages.Count == 1 ? $"1, {r.Pages[0].Label}" : r.Pages.Count + ": " + string.Join(", ", r.Pages.Take(5).Select(p => p.Label)) + (r.Pages.Count > 5 ? $" e altre {r.Pages.Count - 5}" : ""));
            Line("Provato da", "Computer e telefono");
        });
        // Before and after have their own numbers.
        if (o.Before != null) return;
        row.RelativeItem(2).Background(c.Primary).CornerRadius(12).Padding(18).Column(x =>
        {
            var (big, text) = fix > 0 ? (fix, fix == 1 ? "punto da correggere" : "punti da correggere") : judge > 0 ? (judge, judge == 1 ? "punto da valutare" : "punti da valutare") : (0, "punti aperti");
            x.Item().Text(big.ToString()).FontFamily(Display).ExtraBold().FontSize(42).LineHeight(1).FontColor(c.Accent);
            x.Item().PaddingTop(2).Text(text).SemiBold().FontSize(11).FontColor(White);
            x.Item().PaddingTop(10).Text(t =>
            {
                t.DefaultTextStyle(s => s.FontColor(OnDark));
                if (fix > 0) { t.Span(judge.ToString()).SemiBold().FontColor(White); t.Span(" da valutare   "); }
                t.Span(r.Passed.Count.ToString()).SemiBold().FontColor(White);
                t.Span(" a posto");
                if (r.Resolved.Count > 0) { t.Span("   " + r.Resolved.Count).SemiBold().FontColor(White); t.Span(r.Resolved.Count == 1 ? " risolto" : " risolti"); }
            });
        });
    });

    /// <summary>One bar for each area: how many kinds of check are open, and how many are fine.</summary>
    private static void Areas(IContainer container, CheckResult r, Look c) => container.Column(all =>
    {
        // Copper and amber would look the same in a bar.
        var fine = c.Accent == "#C58B63" ? c.Secondary : c.Accent;
        all.Item().Element(e => Heading(e, "Area per area", null, c));
        all.Item().Element(e => Card(e, c)).Column(card =>
        {
            foreach (var area in r.Areas.Order())
            {
                int Open(Severity s) => r.Open(s).Where(f => f.Info.Area == area).Select(f => f.Rule).Distinct().Count();
                var (fix, judge, good) = (Open(Severity.Fix), Open(Severity.Judge), r.Passed.Count(p => RuleBook.Get(p).Area == area));
                var total = fix + judge + good;
                if (total == 0) continue;
                card.Item().PaddingVertical(4).Row(row =>
                {
                    row.ConstantItem(132).AlignMiddle().Text(Names.Areas[area]).SemiBold();
                    row.RelativeItem().AlignMiddle().Height(8).Row(bar =>
                    {
                        bar.Spacing(2);
                        for (var i = 0; i < total; i++) bar.RelativeItem().Background(i < fix ? Red : i < fix + judge ? Amber : fine).CornerRadius(2);
                    });
                    row.ConstantItem(150).PaddingLeft(14).AlignMiddle().Text(fix + judge == 0 ? "Tutto a posto" : string.Join(", ", new[] { fix > 0 ? $"{fix} da correggere" : "", judge > 0 ? $"{judge} da valutare" : "" }.Where(x => x != ""))).FontSize(8.5f).FontColor(c.Muted);
                });
            }
            card.Item().PaddingTop(8).Row(row =>
            {
                row.Spacing(16);
                void Key(string color, string text) => row.AutoItem().Row(k => { k.AutoItem().PaddingTop(3).Width(7).Height(7).Background(color).CornerRadius(2); k.AutoItem().PaddingLeft(5).Text(text).FontSize(8).FontColor(c.Muted); });
                Key(Red, "Da correggere"); Key(Amber, "Da valutare"); Key(fine, "A posto");
            });
        });
    });

    private static void AgreedList(IContainer container, CheckResult r, ReportOptions o, Look c) => container.Column(all =>
    {
        var there = r.Agreed.Count(a => a.Outcome == AgreedState.Found);
        all.Item().EnsureSpace(110).Element(e => Heading(e, "Quanto concordato", $"{there} su {r.Agreed.Count} verificate nel sito.", c));
        foreach (var a in r.Agreed)
            all.Item().ShowEntire().BorderTop(.75f).BorderColor(c.Border).PaddingVertical(6).Row(row =>
            {
                row.ConstantItem(20).PaddingTop(1.5f).Height(10).AlignLeft().Svg(Mark(a.Outcome == AgreedState.Found, c, a.Outcome == AgreedState.Missing)).FitArea();
                row.RelativeItem().Column(x =>
                {
                    x.Item().Text(a.Name).SemiBold();
                    if (!o.ForClient) x.Item().Text(a.ByUser != null ? "Confermato a mano." : a.Why).FontSize(8.5f).FontColor(c.Muted);
                });
                row.ConstantItem(110).AlignRight().Text(a.Outcome switch { AgreedState.Found => "Presente", AgreedState.Missing => "Da completare", _ => "Da confermare" }).FontSize(8.5f).SemiBold().FontColor(a.Outcome == AgreedState.Missing ? Red : c.Muted);
            });
    });

    private static void Change(IContainer container, Comparison x, Look c) => container.Column(all =>
    {
        var (before, after) = (x.Problems(x.Before), x.Problems(x.After));
        all.Item().ShowEntire().Row(row =>
        {
            row.Spacing(14);
            void Side(string label, CheckResult r, int n, bool now) => row.RelativeItem().Background(now ? c.Accent : White).Border(.75f).BorderColor(now ? c.Accent : c.Border).CornerRadius(12).Padding(16).Row(card =>
            {
                // On the blue the dark text would be hard to read.
                var ink = now && c.Accent == "#4778E8" ? "#FFFFFF" : c.Primary;
                card.AutoItem().Text(n.ToString()).FontFamily(Display).ExtraBold().FontSize(38).LineHeight(1).FontColor(ink);
                card.RelativeItem().PaddingLeft(12).AlignMiddle().Column(t =>
                {
                    t.Item().Text(label).FontFamily(Display).Bold().FontSize(12).FontColor(ink);
                    t.Item().Text($"{(n == 1 ? "tipo di problema" : "tipi di problema")}, {r.When.ToString("d MMMM yyyy", Italian)}").FontSize(8.5f).FontColor(ink);
                });
            });
            Side("Prima", x.Before, before, false);
            Side("Dopo", x.After, after, true);
        });
        if (x.Solved.Count > 0)
        {
            all.Item().PaddingTop(16).EnsureSpace(80).Element(e => Heading(e, "Cosa è migliorato", null, c));
            foreach (var rule in x.Solved) all.Item().ShowEntire().BorderTop(.75f).BorderColor(c.Border).PaddingVertical(5).Row(row =>
            {
                row.ConstantItem(18).PaddingTop(1.5f).Height(10).AlignLeft().Svg(Mark(true, c)).FitArea();
                row.RelativeItem().Text(t => { t.Span(rule.Good.Split(" (")[0]).SemiBold(); t.Span($"  Prima: {char.ToLower(rule.Title[0], Italian)}{rule.Title[1..]}").FontColor(c.Muted); });
            });
        }
    });

    // ---- Pieces

    private static void Heading(IContainer container, string text, string? below, Look c) => container.PaddingBottom(8).Column(x =>
    {
        x.Item().Text(text).FontFamily(Display).ExtraBold().FontSize(14);
        if (below != null) x.Item().Text(below).FontColor(c.Muted);
    });

    private static IContainer Card(IContainer container, Look c) => container.Background(White).Border(.75f).BorderColor(c.Border).CornerRadius(12).Padding(16);

    private static string Mark(bool good, Look c, bool bad = false)
    {
        // The accent is too light for a thin line on paper: a full shape carries it.
        var back = good ? c.Accent : bad ? Red : c.Border;
        var line = good ? (c.Accent == "#4778E8" ? "#FFFFFF" : c.Primary) : bad ? "#FFFFFF" : c.Muted;
        var path = good ? "M4.5 8.4L7 10.8L11.6 5.6" : bad ? "M5.3 5.3L10.7 10.7M10.7 5.3L5.3 10.7" : "M5 8H11";
        return $"""<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 16 16"><rect width="16" height="16" rx="4.5" fill="{back}"/><path d="{path}" fill="none" stroke="{line}" stroke-width="1.9" stroke-linecap="round" stroke-linejoin="round"/></svg>""";
    }

    private static string Monogram(string accent, string primary) => $"""
        <svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 140 125"><g fill-rule="evenodd">
        <path d="M49 53L67 73L91 74L97 78L96 87L79 109L99 109L121 81L121 68L116 61L110 58L85 53Z M30 32L38 42L47 38L58 38L68 40L112 40L99 23L92 19L43 19L39 20Z" fill="{accent}"/>
        <path d="M22 43L13 56L12 63L14 69L51 108L69 109L76 100L61 89L26 51Z" fill="{primary}"/></g></svg>
        """;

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
