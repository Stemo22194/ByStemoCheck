using ByStemo.Check.Core;

namespace ByStemo.Check.Tests;

public class AnalyzerTests
{
    public static readonly Area[] Everything = Enum.GetValues<Area>();

    public static PageFacts Facts(Action<PageFacts>? change = null)
    {
        var f = new PageFacts { Title = "Osteria", Description = "d", Lang = "it", Viewport = "width=device-width", OgTitle = "t", OgImage = "i", Icon = true, Width = 375, ScrollWidth = 375, Text = "Osteria P. IVA 00743110157" };
        f.Links.Add(new("privacy.html", "https://a.example/privacy.html", "Privacy", "a"));
        change?.Invoke(f);
        return f;
    }

    public static PageVisit Visit(string id, PageFacts? pc = null, PageFacts? phone = null, params Resource[] files)
        => new() { Id = id, Label = id, Url = "https://a.example" + id, Desktop = pc ?? Facts(), Phone = phone ?? Facts(), Resources = files.ToList() };

    private static CheckResult Run(params PageVisit[] pages) => Run(pages, null);
    private static CheckResult Run(PageVisit[] pages, Dictionary<string, LinkState>? links, Connection? connection = null, Area[]? areas = null)
        => Analyzer.Run(new SiteFacts { Kind = SourceKind.Online, Pages = pages.ToList(), Links = links ?? new(), Connection = connection }, areas ?? Everything, DateTime.Now);

    private static string[] Rules(CheckResult r) => r.Findings.Select(f => f.Rule).Distinct().ToArray();

    [Fact]
    public void A_clean_page_has_no_findings()
    {
        var r = Run(Visit("/"));
        Assert.Empty(r.Findings);
        Assert.Contains("piva", r.Passed);
        Assert.Contains("contrasto", r.Passed);
        Assert.DoesNotContain("riservati", r.Passed); // Never looked at online.
        Assert.DoesNotContain("scadenza", r.Passed);
    }

    [Fact]
    public void The_same_broken_link_in_every_page_is_one_finding()
    {
        var link = new LinkFact("x.pdf", "https://a.example/x.pdf", "Menu", "a.x");
        var r = Run(new[] { Visit("/", Facts(f => f.Links.Add(link))), Visit("/b", Facts(f => { f.Links.Add(link); f.Title = "B"; })) }, new() { ["https://a.example/x.pdf"] = LinkState.Missing });
        var one = Assert.Single(r.Findings);
        Assert.Equal("link", one.Rule);
        Assert.Equal(2, one.Places.Count);
    }

    [Theory]
    [InlineData(LinkState.Unknown, 0)]
    [InlineData(LinkState.Good, 0)]
    [InlineData(LinkState.Silent, 1)]
    public void Only_what_is_known_is_reported(LinkState state, int count)
        => Assert.Equal(count, Run(new[] { Visit("/", Facts(f => f.Links.Add(new("https://b.example/", "https://b.example/", "B", "a")))) }, new() { ["https://b.example/"] = state }).Findings.Count);

    [Fact]
    public void Every_rule_about_a_page_fires()
    {
        var pc = Facts(f =>
        {
            f.Title = ""; f.Description = null; f.Lang = ""; f.Viewport = null; f.OgImage = null; f.Icon = false; f.Robots = "noindex"; f.Text = "niente"; f.LoadMs = 5000; f.Links.Clear();
            f.Marks.Add(new("h1", "__TELEFONO__"));
            f.Links.Add(new("tel:+39026666666", "tel:+39026666666", "02 5550148", "a"));
            f.Links.Add(new("#", "https://a.example/#", "Instagram", "a"));
            f.Links.Add(new("#via", "https://a.example/#via", "Dove", "a", Lost: true));
            f.Images.Add(new("s.jpg", "https://a.example/s.jpg", "img", true, true));
            f.Images.Add(new("t.jpg", "https://a.example/t.jpg", "img", false, false));
            f.Forms.Add(new("form", "", false, false));
            f.Errors.Add("x is not defined");
            f.Pale.Add(new("p", "ciao", "#B7A58E", "#FBF6EE", 2.2, false));
        });
        var tel = Facts(f => { f.ScrollWidth = 500; f.Wide.Add(new("table", "table.listino", 500)); f.Small.Add(new("p", "piccolo", 9)); });
        var r = Run(Visit("/", pc, tel, new("https://a.example/a.css", 404, 0, "Stylesheet"), new("https://a.example/t.jpg", 200, 4_400_000, "Image"),
            new("https://www.google-analytics.com/g/collect", 204, 0, "Fetch"), new("https://fonts.googleapis.com/css2", 200, 0, "Stylesheet"), new("http://a.example/v.js", 200, 0, "Script")));
        foreach (var rule in new[] { "segnaposto", "numero", "immagine", "file", "link-vuoto", "ancora", "form", "script", "schermo", "viewport", "contrasto", "piccolo", "alt", "titolo", "descrizione", "sociale", "icona", "lingua", "nascosta", "piva", "privacy", "consenso", "esterni", "misti", "peso", "lenta" })
            Assert.True(Rules(r).Contains(rule), rule);
        Assert.Contains("4,2 MB", r.Findings.Single(f => f.Rule == "peso").Why);
        Assert.True(r.Findings.Single(f => f.Rule == "schermo").PhoneOnly);
        // The first ones are those to fix.
        Assert.Equal(r.Findings.Select(f => f.Info.Severity).Order(), r.Findings.Select(f => f.Info.Severity));
    }

    [Fact]
    public void Small_texts_are_one_finding_with_the_smallest_size()
    {
        var r = Run(Visit("/", null, Facts(f => { f.Small.Add(new("p", "a", 11)); f.Small.Add(new("i", "b", 9.5)); })));
        var one = Assert.Single(r.Findings);
        Assert.Contains("9,5", one.Why);
        Assert.Equal(2, one.Places.Count);
    }

    [Theory]
    [InlineData("", true, false)]   // a script takes care of it
    [InlineData("/invia", false, false)]
    [InlineData("", false, true)]   // a search box
    public void Forms_that_work_are_left_alone(string action, bool handled, bool search)
        => Assert.DoesNotContain("form", Rules(Run(Visit("/", Facts(f => f.Forms.Add(new("form", action, handled, search)))))));

    [Fact]
    public void Areas_left_out_are_neither_found_nor_passed()
    {
        var r = Run(new[] { Visit("/", Facts(f => { f.Text = ""; f.Title = ""; })) }, null, null, new[] { Area.Search });
        Assert.Equal(new[] { "titolo" }, Rules(r));
        Assert.All(r.Passed, p => Assert.Equal(Area.Search, RuleBook.Get(p).Area));
    }

    [Fact]
    public void Connection_problems()
    {
        var soon = Run(new[] { Visit("/") }, null, new(true, true, DateTime.Now.AddDays(9.5), false, false));
        Assert.Equal(new[] { "scadenza", "http", "404" }, Rules(soon));
        Assert.Contains("9 giorni", soon.Findings[0].Why);
        Assert.Equal(new[] { "https" }, Rules(Run(new[] { Visit("/") }, null, new(true, false, null, null, null))));
        Assert.Empty(Run(new[] { Visit("/") }, null, new(true, true, DateTime.Now.AddDays(80), true, true)).Findings);
    }

    [Fact]
    public void A_wrong_vat_number_is_not_also_missing_nor_fine()
    {
        var r = Run(Visit("/", Facts(f => f.Text = "Partita IVA: IT 00743110158")));
        Assert.Equal(new[] { "piva-errata" }, Rules(r));
        Assert.DoesNotContain("piva", r.Passed);
    }

    [Theory]
    [InlineData("P.IVA 00743110157", 1)]
    [InlineData("P. IVA: IT00743110157", 1)]
    [InlineData("C.F. e Partita Iva n. 00743110157", 1)]
    [InlineData("Tel 00743110157", 0)]
    public void Vat_is_found_as_people_write_it(string text, int count) => Assert.Equal(count, Vat.Find(text).Count());

    [Theory]
    [InlineData("+39 02 555 0148", "025550148")]
    [InlineData("0039025550148", "025550148")]
    [InlineData("tel. 02/5550148", "025550148")]
    [InlineData("dal 1974 al 2024", null)]
    public void Phones_match_however_written(string text, string? clean) => Assert.Equal(clean, Phones.In(text));

    [Fact]
    public void The_suggested_colour_can_be_read()
    {
        foreach (var (fore, back) in new[] { ("#B7A58E", "#FBF6EE"), ("#555555", "#222222"), ("#FF0000", "#FF0000") })
            Assert.True(Colors.Ratio(Colors.Readable(fore, back, 4.5), back) >= 4.5);
    }

    [Theory]
    [InlineData("https://www.google.com/maps/embed", "Google Maps", false)]
    [InlineData("https://maps.google.it/x", "Google Maps", false)]
    [InlineData("https://www.facebook.com/tr/?id=1", "il pixel di Meta", true)]
    [InlineData("https://notgoogle-analytics.com/", null, false)]
    public void Services_are_recognised(string url, string? name, bool tracks)
    {
        var s = Services.Find(new Uri(url));
        Assert.Equal(name, s?.Name);
        if (s != null) Assert.Equal(tracks, s.Tracks);
    }

    [Fact]
    public void Checking_again_tells_solved_new_and_ignored()
    {
        var first = Run(Visit("/", Facts(f => { f.Title = ""; f.Lang = ""; f.Description = ""; })));
        first.Ignored["lingua|"] = "È voluto";
        var second = Run(Visit("/", Facts(f => { f.Title = ""; f.Lang = ""; f.Icon = false; })));
        second.Follow(first);
        Assert.Equal("descrizione", Assert.Single(second.Resolved).Rule);
        Assert.Equal("icona", Assert.Single(second.Findings, f => f.New).Rule);
        Assert.Equal("lingua", Assert.Single(second.Set).Rule);
        var third = Run(Visit("/", Facts(f => f.Description = "")));
        third.Follow(second);
        Assert.DoesNotContain(third.Resolved, f => f.Rule == "descrizione"); // It came back.
        Assert.Contains(third.Resolved, f => f.Rule == "titolo");
    }

    [Fact]
    public void What_was_not_looked_at_again_is_not_solved()
    {
        var first = Run(Visit("/", Facts(f => f.Title = "")), Visit("/b", Facts(f => f.Marks.Add(new("p", "lorem ipsum")))));
        var onlySearch = Run(new[] { Visit("/") }, null, null, new[] { Area.Search });
        onlySearch.Follow(first);
        Assert.Equal("titolo", Assert.Single(onlySearch.Resolved).Rule);
        var onlyHome = Run(Visit("/"));
        onlyHome.Follow(first);
        Assert.DoesNotContain(onlyHome.Resolved, f => f.Rule == "segnaposto");
    }
}
