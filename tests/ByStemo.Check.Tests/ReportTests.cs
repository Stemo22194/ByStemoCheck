using ByStemo.Check.Core;

namespace ByStemo.Check.Tests;

public class ReportTests
{
    public static CheckResult Sample()
    {
        var pc = AnalyzerTests.Facts(f =>
        {
            f.Title = ""; f.Text = "";
            for (var i = 0; i < 25; i++) f.Images.Add(new($"foto{i}.jpg", $"https://a.example/foto{i}.jpg", "img", true, true));
            f.Pale.Add(new("p", "Testo molto chiaro", "#B7A58E", "#FBF6EE", 2.2, false));
        });
        var r = Analyzer.Run(new SiteFacts { Kind = SourceKind.Online, Pages = { AnalyzerTests.Visit("/", pc) } }, AnalyzerTests.Everything, new DateTime(2026, 12, 26));
        (r.Target, r.Name) = ("https://a.example/", "a.example");
        r.Ignored["titolo|"] = "È voluto";
        return r;
    }

    [Theory]
    [InlineData(true, false)]
    [InlineData(true, true)]
    [InlineData(false, false)]
    public void A_report_can_be_made(bool client, bool meeting)
    {
        var file = Path.Combine(Path.GetTempPath(), $"rapporto-{Guid.NewGuid():N}.pdf");
        Report.Save(Sample(), new() { ForClient = client, FirstMeeting = meeting, Ignored = true, Note = "Una nota" }, file);
        Assert.StartsWith("%PDF", System.Text.Encoding.Latin1.GetString(File.ReadAllBytes(file), 0, 4));
        File.Delete(file);
    }

    [Fact]
    public void Preview_has_the_pages()
    {
        var pages = Report.Pages(Sample(), new() { ForClient = false });
        Assert.True(pages.Count >= 2);
        if (Environment.GetEnvironmentVariable("CHECK_PAGES") is { } folder)
            foreach (var (options, name) in new[] { (new ReportOptions(), "cliente"), (new ReportOptions { ForClient = false }, "tecnico") })
                File.WriteAllBytes(Path.Combine(folder, name + ".png"), Report.Pages(Sample(), options)[0]);
    }
}
