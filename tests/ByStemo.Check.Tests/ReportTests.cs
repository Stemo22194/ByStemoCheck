using ByStemo.Check.Core;

namespace ByStemo.Check.Tests;

public class ReportTests
{
    private static CheckResult Sample(bool good = false)
    {
        var pc = AnalyzerTests.Facts(f =>
        {
            f.Links.Add(new("menu.pdf", "https://a.example/menu.pdf", "Menu", "a"));
            if (good) return;
            f.Title = ""; f.Text = "";
            for (var i = 0; i < 25; i++) f.Images.Add(new($"foto{i}.jpg", $"https://a.example/foto{i}.jpg", "img", true, true));
            f.Pale.Add(new("p", "Testo molto chiaro", "#B7A58E", "#FBF6EE", 2.2, false));
            f.Forms.Add(new("form", "", false, false));
        });
        var site = new SiteFacts { Kind = SourceKind.Online, Pages = { AnalyzerTests.Visit("/", pc), AnalyzerTests.Visit("/menu", AnalyzerTests.Facts(f => f.Title = "Menu")) }, Links = { ["https://a.example/menu.pdf"] = good ? LinkState.Good : LinkState.Missing }, Connection = new(true, true, DateTime.Now.AddDays(80), true, true) };
        var r = Analyzer.Run(site, AnalyzerTests.Everything, new DateTime(2026, 12, good ? 26 : 3));
        (r.Target, r.Name, r.Client) = ("https://osteriadelpozzo.example/", "osteriadelpozzo.example", "Osteria del Pozzo");
        r.Agreed = Agreements.Judge(site, r, new ScopeFeature[] { new("Responsive mobile", "Essenziale"), new("Form contatto", "Essenziale"), new("Backup automatici", "Importante") });
        if (!good) r.Ignored["titolo|"] = "È voluto";
        return r;
    }

    private static readonly ReportOptions[] Kinds =
    {
        new() { Note = "Il menu in PDF arriva entro venerdì.", Contacts = "P. IVA 00743110157, info@example.com" }, new() { FirstMeeting = true, Palette = "signature", Contacts = "info@example.com" },
        new() { ForClient = false, Ignored = true, Palette = "core" }, new() { Before = Sample(), Palette = "core" }
    };

    [Theory]
    [InlineData(0)] [InlineData(1)] [InlineData(2)] [InlineData(3)]
    public void Every_kind_of_report_can_be_made(int kind)
    {
        var options = Kinds[kind];
        var pages = Report.Pages(Sample(good: options.Before != null), options);
        Assert.NotEmpty(pages);
        if (Environment.GetEnvironmentVariable("CHECK_PAGES") is { } folder)
            for (var i = 0; i < pages.Count; i++) File.WriteAllBytes(Path.Combine(folder, $"r{kind}-{i + 1}.png"), pages[i]);
    }

    [Fact]
    public void The_file_is_a_pdf()
    {
        var file = Path.Combine(Path.GetTempPath(), $"rapporto-{Guid.NewGuid():N}.pdf");
        Report.Save(Sample(), new(), file);
        Assert.StartsWith("%PDF", System.Text.Encoding.Latin1.GetString(File.ReadAllBytes(file), 0, 4));
        File.Delete(file);
    }

    [Fact]
    public void Before_and_after_count_only_what_was_looked_at_twice()
    {
        var (before, after) = (Sample(), Sample(good: true));
        after.Passed.Remove("contrasto"); // Not looked at the second time.
        var x = new Comparison(before, after);
        Assert.Contains(x.Solved, r => r.Id == "link");
        Assert.DoesNotContain(x.Solved, r => r.Id == "contrasto");
        Assert.Empty(x.Still);
    }
}
