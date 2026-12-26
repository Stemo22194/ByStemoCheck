using ByStemo.Check.Core;
using Microsoft.Data.Sqlite;

namespace ByStemo.Check.Tests;

public sealed class ScopeTests : IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory("scope").FullName;
    public void Dispose() => Directory.Delete(_root, true);

    /// <summary>The tables of Scope that Check reads, with invented data.</summary>
    private static string Archive(string folder)
    {
        var file = Path.Combine(folder, "data.db");
        using var conn = new SqliteConnection($"Data Source={file};Pooling=False");
        conn.Open();
        using var c = conn.CreateCommand();
        c.CommandText = """
            CREATE TABLE Clients (Id INTEGER PRIMARY KEY, CompanyName TEXT, WebsiteUrl TEXT);
            CREATE TABLE Projects (Id INTEGER PRIMARY KEY, ClientId INTEGER, Title TEXT, ProjectType TEXT, UpdatedAt TEXT);
            CREATE TABLE Features (Id INTEGER PRIMARY KEY, Name TEXT, SortOrder INTEGER);
            CREATE TABLE ProjectFeatures (Id INTEGER PRIMARY KEY, ProjectId INTEGER, FeatureId INTEGER, Priority TEXT);
            CREATE TABLE Settings (Key TEXT PRIMARY KEY, Value TEXT);
            INSERT INTO Clients VALUES (1, 'Osteria del Pozzo', 'www.pozzo.example'), (2, 'Altro', NULL);
            INSERT INTO Projects VALUES (1, 1, 'Sito nuovo', 'Vetrina', '2026-12-20 10:00:00'), (2, 2, 'Prova', 'Vetrina', '2026-12-21 10:00:00');
            INSERT INTO Features VALUES (1, 'Responsive mobile', 2), (2, 'Form contatto', 4), (3, 'Blog', 6), (4, 'Backup automatici', 7), (5, 'SEO base (meta, sitemap, robots)', 5);
            INSERT INTO ProjectFeatures VALUES (1, 1, 1, 'Must'), (2, 1, 2, 'Must'), (3, 1, 3, 'Wont'), (4, 1, 4, 'Could'), (5, 1, 5, 'Should');
            INSERT INTO Settings VALUES ('AppSettings', '{"CompanyName":"By Stemo","CompanyVat":"00743110157","CompanyEmail":"info@example.com","CompanyLogoPath":"C:\\non-esiste.png","MailflareKey":"segreta"}');
            """;
        c.ExecuteNonQuery();
        return file;
    }

    [Fact]
    public void Consultations_are_read_without_what_was_put_off()
    {
        var file = Archive(_root);
        var all = ScopeSource.Read(file);
        Assert.Equal(new[] { "Altro", "Osteria del Pozzo" }, all.Select(c => c.Client));
        Assert.Equal(new[] { "Responsive mobile", "Form contatto", "SEO base (meta, sitemap, robots)", "Backup automatici" }, all[1].Features.Select(f => f.Name));
        Assert.Equal("Essenziale", all[1].Features[0].Priority);
        Assert.Equal(1, ScopeSource.Match(all, SourceKind.Online, "https://pozzo.example/menu", null)?.Id);
        Assert.Null(ScopeSource.Match(all, SourceKind.Online, "https://altro.example", null));
        Assert.Equal(1, ScopeSource.Match(all, SourceKind.Forge, "", "osteria del pozzo")?.Id);
        if (Environment.GetEnvironmentVariable("CHECK_SCOPE") is { } folder && !File.Exists(Path.Combine(folder, "data.db"))) Archive(folder);
    }

    [Fact]
    public void Company_data_leaves_out_what_is_missing()
    {
        var data = ScopeSource.Company(Archive(_root))!;
        Assert.Equal(("By Stemo", "P. IVA 00743110157, info@example.com", (string?)null), (data.Name, data.Contacts, data.Logo));
    }

    [Fact]
    public void Without_scope_nothing_breaks()
    {
        Assert.Empty(ScopeSource.Read(Path.Combine(_root, "no.db")));
        Assert.Null(ScopeSource.Company(Path.Combine(_root, "no.db")));
        File.WriteAllText(Path.Combine(_root, "rotto.db"), "non è un archivio, è solo testo abbastanza lungo da sembrare qualcosa");
        Assert.Throws<CheckException>(() => ScopeSource.Read(Path.Combine(_root, "rotto.db")));
    }

    private static Agreed Judge(string feature, Action<PageFacts>? change = null, params Resource[] files)
    {
        var site = new SiteFacts { Kind = SourceKind.Online, Pages = { AnalyzerTests.Visit("/", AnalyzerTests.Facts(change), null, files) }, Sitemap = true, RobotsFile = true };
        return Agreements.Judge(site, Analyzer.Run(site, AnalyzerTests.Everything, DateTime.Now), new[] { new ScopeFeature(feature, "") })[0];
    }

    [Fact]
    public void Agreed_features_are_looked_for_in_the_pages()
    {
        Assert.Equal(AgreedState.Found, Judge("Responsive mobile").State);
        Assert.Equal(AgreedState.Missing, Judge("Form contatto").State);
        Assert.Contains("non è collegato", Judge("Form contatto", f => f.Forms.Add(new("form", "", false, false))).Why);
        Assert.Equal(AgreedState.Found, Judge("Form contatto", f => f.Forms.Add(new("form", "/invia", false, false))).State);
        Assert.Equal(AgreedState.Found, Judge("SEO base (meta, sitemap, robots)").State);
        Assert.Contains("descrizioni", Judge("SEO base (meta, sitemap, robots)", f => f.Description = "").Why);
        Assert.Equal(AgreedState.Found, Judge("Multilingua", f => f.Langs.AddRange(new[] { "it", "en" })).State);
        Assert.Equal(AgreedState.Found, Judge("Contatto WhatsApp o chat dal vivo", f => f.Links.Add(new("https://wa.me/39", "https://wa.me/39", "Scrivici", "a"))).State);
        Assert.Equal(AgreedState.Found, Judge("Mappa e sedi", null, new Resource("https://www.google.com/maps/embed?x", 200, 0, "Document")).State);
        Assert.Equal(AgreedState.Missing, Judge("Blog").State);
        Assert.Equal(AgreedState.Missing, Judge("Accessibilità WCAG 2.2 AA", f => f.Lang = "").State);
    }

    [Theory]
    [InlineData("Backup automatici")]
    [InlineData("Analytics (GA4)")]
    [InlineData("Accesso con Google, Microsoft o Apple")]
    [InlineData("Funzione inventata dal cliente")]
    public void What_cannot_be_seen_is_left_to_the_user(string feature) => Assert.Equal(AgreedState.ByHand, Judge(feature).State);

    [Fact]
    public void What_the_user_confirmed_stays_in_the_next_check()
    {
        var (before, after) = (new CheckResult(), new CheckResult());
        before.Agreed.Add(new() { Name = "Backup automatici", State = AgreedState.ByHand, ByUser = true });
        after.Agreed.Add(new() { Name = "Backup automatici", State = AgreedState.ByHand });
        after.Follow(before);
        Assert.Equal(AgreedState.Found, after.Agreed[0].Outcome);
    }

    [Theory]
    [InlineData("Aperti a cena. Chiuso il lunedì.", "lunedì")]
    [InlineData("Domenica: chiuso", "domenica")]
    [InlineData("Chiusi lunedi e martedi", "lunedì,martedì")]
    [InlineData("Lunedì - giorno di riposo", "lunedì")]
    [InlineData("Aperti dal martedì alla domenica", "")]
    public void Closing_days(string text, string days) => Assert.Equal(days, string.Join(",", Closing.Find(text)));

    [Fact]
    public void Different_closing_days_are_noticed()
    {
        PageVisit Page(string id, string day) => AnalyzerTests.Visit(id, AnalyzerTests.Facts(f => { f.Title = id; f.Text += "\nChiuso " + day; }));
        CheckResult Run(string a, string b) => Analyzer.Run(new SiteFacts { Kind = SourceKind.Online, Pages = { Page("/a", a), Page("/b", b) } }, AnalyzerTests.Everything, DateTime.Now);
        Assert.Contains("lunedì", Assert.Single(Run("lunedì", "martedì").Findings).Why);
        Assert.Contains("chiusura", Run("lunedì", "lunedì").Passed);
    }

    [Fact]
    public void The_first_check_is_kept_for_the_comparison()
    {
        var archive = new Archive(Path.Combine(_root, "a"));
        CheckResult At(int day) => new() { Kind = SourceKind.Online, Target = "a.it", When = new DateTime(2026, 1, day) };
        archive.Save(At(1));
        Assert.Null(archive.First(At(1)));
        archive.Save(At(2)); archive.Save(At(3));
        Assert.Equal(1, archive.First(At(3))!.When.Day);
        Assert.Single(archive.List());
        archive.Forget(At(3));
        Assert.Null(archive.First(At(3)));
    }
}
