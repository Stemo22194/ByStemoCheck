using System.Net;
using System.Text;
using ByStemo.Check.Core;

namespace ByStemo.Check.Tests;

public class AddressTests
{
    [Theory]
    [InlineData("www.esempio.it", "https://www.esempio.it/")]
    [InlineData(" http://esempio.it/menu ", "http://esempio.it/menu")]
    [InlineData("ciao", null)]
    [InlineData("file:///c:/x", null)]
    [InlineData("https://a@b.it", null)]
    [InlineData("due parole.it", null)]
    [InlineData("http://localhost:5000", "http://localhost:5000/")]
    public void People_write_addresses_in_many_ways(string text, string? url) => Assert.Equal(url, Addresses.Parse(text)?.AbsoluteUri);

    [Theory]
    [InlineData("https://a.it/index.html", "/")]
    [InlineData("https://a.it", "/")]
    [InlineData("https://a.it/menu/#dolci", "/menu")]
    [InlineData("https://a.it/?p=2", "/?p=2")]
    public void The_same_page_has_one_id(string url, string id) => Assert.Equal(id, Addresses.Id(new Uri(url)));

    [Theory]
    [InlineData("/", "Home")]
    [InlineData("index.html", "Home")]
    [InlineData("chi-sono.html", "Chi sono")]
    [InlineData("/servizi/siti", "Siti")]
    public void Pages_have_a_readable_name(string id, string label) => Assert.Equal(label, Addresses.Label(id));

    [Theory]
    [InlineData("http://192.168.1.1/", true)]
    [InlineData("http://127.0.0.1/", true)]
    [InlineData("http://[::1]/", true)]
    [InlineData("http://router/", true)]
    [InlineData("https://esempio.it/", false)]
    [InlineData("http://8.8.8.8/", false)]
    public void Private_addresses(string url, bool priv) => Assert.Equal(priv, Addresses.IsPrivate(new Uri(url)));

    [Fact]
    public void Robots_are_respected()
    {
        var r = Robots.Parse("User-agent: Altro\nDisallow: /\n\nUser-agent: *\nDisallow: /admin\nAllow: /admin/aiuto\nDisallow: /*.php$\n");
        Assert.True(r.Allows("/menu"));
        Assert.False(r.Allows("/admin/x"));
        Assert.True(r.Allows("/admin/aiuto"));
        Assert.False(r.Allows("/a.php"));
        Assert.True(Robots.Parse("User-agent: *\nDisallow:").Allows("/"));
        Assert.False(Robots.Parse("User-agent: Altro\nUser-agent: *\nDisallow: /x").Allows("/x"));
    }
}

public sealed class FolderTests : IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory("check").FullName;
    public void Dispose() => Directory.Delete(_root, true);
    private void Put(string file, string text = "x") { var p = Path.Combine(_root, file); Directory.CreateDirectory(Path.GetDirectoryName(p)!); File.WriteAllText(p, text); }

    [Fact]
    public void Files_are_found_as_a_hosting_does()
    {
        Put("index.html"); Put("chi-sono.html"); Put("blog/index.html"); Put("img/Sala.jpg"); Put("node_modules/a/b.js"); Put("node_modules/a/c.html");
        var f = FolderSource.Open(_root);
        (string, bool)? Find(string p) => f.Find(new Uri(FolderSource.Origin + p));
        Assert.Equal(("index.html", true), Find("/"));
        Assert.Equal(("chi-sono.html", true), Find("/chi-sono"));
        Assert.Equal(("blog/index.html", true), Find("/blog/"));
        Assert.Equal(("img/Sala.jpg", false), Find("/img/sala.jpg"));
        Assert.Equal(("node_modules/a/b.js", true), Find("/node_modules/a/b.js"));
        Assert.Null(Find("/no.html"));
        Assert.Null(Find("/%2e%2e/%2e%2e/windows/win.ini"));
        Assert.Null(Find("/node_modules/%2e%2e%2f%2e%2e%2fx"));
        Assert.Equal(new[] { "index.html", "chi-sono.html", "blog/index.html" }, f.Pages);
    }

    [Fact]
    public void Private_and_work_files_are_noticed()
    {
        Put("index.html"); Put(".env"); Put(".env.example"); Put("dati/copia.sql"); Put("package.json"); Put(".git/HEAD");
        var f = FolderSource.Open(_root);
        Assert.Equal(new[] { ".env", "dati/copia.sql" }, f.Secrets);
        Assert.Equal(new[] { "package.json", ".git" }, f.Leftovers);
    }

    [Fact]
    public void Lines_are_found_even_when_encoded()
    {
        Put("index.html", "<html>\n<body>\n<a href=\"a?b=1&amp;c=2\">Pane &amp; vino</a>");
        var f = FolderSource.Open(_root);
        Assert.Equal(3, f.LineOf("index.html", "a?b=1&c=2"));
        Assert.Equal(2, f.LineOf("index.html", "manca", "<body"));
        Assert.Equal(0, f.LineOf("index.html", "manca", null, ""));
    }

    [Fact]
    public void Words_of_the_page_are_looked_for_in_the_body_first()
    {
        Put("index.html", "<title>Le Roi</title>\n<link rel=x>\n<body>\n<h1>Le Roi</h1>");
        var f = FolderSource.Open(_root);
        Assert.Equal(4, f.LineOf("index.html", "Le Roi"));
        Assert.Equal(2, f.LineOf("index.html", "<link rel=x>"));
    }

    [Fact]
    public void Wrong_folders_say_why()
    {
        Assert.Throws<CheckException>(() => FolderSource.Open(Path.Combine(_root, "no")));
        Put("package.json");
        Assert.Contains("dist", Assert.Throws<CheckException>(() => FolderSource.Open(_root)).Message);
        Put("index.html");
        Assert.Contains("forge.json", Assert.Throws<CheckException>(() => FolderSource.Open(_root, forge: true)).Message);
        Put("forge.json", "{ rotto");
        Assert.Throws<CheckException>(() => FolderSource.Open(_root, forge: true));
    }

    [Fact]
    public void A_forge_project_is_compared_with_its_data()
    {
        Put("index.html", "<a href=\"tel:020000000\">02 0000000</a>");
        Put("forge.json", """{"formato":1,"base":{"id":"v","versione":1},"moduli":[],"valori":{"NOME_CLIENTE":"Osteria del Pozzo","TELEFONO":"+39 02 5550148","EMAIL":"info@osteria.example","INDIRIZZO":"Via Roma 1, Milano"},"passaggi":[{"modello":"v","testo":"Collega il form.","fatto":false},{"modello":"v","testo":"Aggiungi le foto.","fatto":false}]}""");
        Put("DA-FARE.md", "# Da completare\n\n- [ ] Collega il form. (v)\n- [x] Aggiungi le foto. (v)\n");
        var folder = FolderSource.Open(_root, forge: true);
        Assert.Equal("Osteria del Pozzo", folder.Forge!.Name);
        var page = AnalyzerTests.Visit("index.html", AnalyzerTests.Facts(f =>
        {
            f.Text = "OSTERIA  del Pozzo, Via Roma 1 Milano P. IVA 00743110157";
            f.Links.Add(new("tel:020000000", "tel:020000000", "02 0000000", "a"));
            f.Links.Add(new("mailto:info@osteria.example", "mailto:info@osteria.example", "Scrivici", "a"));
        }));
        var r = Analyzer.Run(new SiteFacts { Kind = SourceKind.Forge, Folder = folder, Pages = { page } }, AnalyzerTests.Everything, DateTime.Now);
        var data = Assert.Single(r.Findings, f => f.Rule == "dati");
        Assert.Contains("5550148", data.Why);
        Assert.Equal(1, data.Places[0].Line);
        Assert.Equal("Collega il form.", Assert.Single(Assert.Single(r.Findings, f => f.Rule == "da-fare").Places).Detail);
        Assert.DoesNotContain(r.Findings, f => f.Rule == "lavoro");
    }

    [Fact]
    public void The_archive_keeps_the_last_check_and_the_reasons()
    {
        var archive = new Archive(Path.Combine(_root, "a"));
        var r = new CheckResult { Kind = SourceKind.Online, Target = "https://www.a.it/", Name = "A", When = DateTime.Now, Ignored = { ["x"] = "È voluto" } };
        r.Findings.Add(new() { Rule = "titolo", Key = "titolo|" });
        r.Findings.Add(new() { Rule = "regola-tolta", Key = "y" });
        archive.Save(r);
        var back = archive.Find(SourceKind.Online, "a.it")!;
        Assert.Equal("È voluto", back.Ignored["x"]);
        Assert.Single(back.Findings);
        File.WriteAllText(Path.Combine(_root, "a", "rotto.json"), "{");
        Assert.Single(archive.List());
        archive.Forget(back);
        Assert.Empty(archive.List());
    }

    [Fact]
    public void Forge_projects_are_listed_without_the_hidden_ones()
    {
        Put("p1/forge.json", """{"valori":{"NOME_CLIENTE":"Uno"},"moduli":[{},{}],"passaggi":[{"testo":"a","fatto":false}]}"""); Put("p2/forge.json", "{}"); Put("p3/altro.txt");
        string J(string s) => System.Text.Json.JsonSerializer.Serialize(Path.Combine(_root, s));
        Put("forge/impostazioni.json", $$"""{"Projects":{{J("")}},"Recent":[{"Folder":{{J("p1")}},"When":"2026-12-25T10:00:00"},{"Folder":{{J("p2")}},"When":"2026-12-24T10:00:00","Hidden":true}]}""");
        var one = Assert.Single(ForgeProject.List(Path.Combine(_root, "forge")));
        Assert.Equal(("Uno", 2, 1), (one.Name, one.Modules, one.Left));
    }
}

public sealed class NetworkTests : IDisposable
{
    private readonly HttpListener _server;
    private readonly string _site;
    public NetworkTests()
    {
        // Windows keeps some ports for itself: another one is tried.
        for (var attempt = 0; ; attempt++)
        {
            _site = $"http://localhost:{Random.Shared.Next(20000, 60000)}/";
            _server = new();
            _server.Prefixes.Add(_site);
            try { _server.Start(); break; }
            catch (HttpListenerException) when (attempt < 20) { }
        }
        _ = Task.Run(async () =>
        {
            while (_server.IsListening)
            {
                HttpListenerContext c;
                try { c = await _server.GetContextAsync(); } catch { return; }
                var path = c.Request.Url!.AbsolutePath;
                if (path == "/muto-a-head" && c.Request.HttpMethod == "HEAD") continue;
                c.Response.StatusCode = path switch { "/ok" or "/muto-a-head" => 200, "/solo-get" => c.Request.HttpMethod == "HEAD" ? 405 : 200, "/chiuso" => 403, "/guasto" => 503, "/robots.txt" => 200, _ => 404 };
                if (path == "/robots.txt") { c.Response.ContentType = "text/plain"; c.Response.OutputStream.Write(Encoding.UTF8.GetBytes("User-agent: *\nDisallow: /x")); }
                c.Response.Close();
            }
        });
    }
    public void Dispose() => _server.Close();

    [Theory]
    [InlineData("ok", LinkState.Good)]
    [InlineData("solo-get", LinkState.Good)]
    [InlineData("muto-a-head", LinkState.Good)]
    [InlineData("chiuso", LinkState.Unknown)]
    [InlineData("guasto", LinkState.Silent)]
    [InlineData("manca", LinkState.Missing)]
    public async Task Links_are_asked(string path, LinkState state)
    {
        using var checker = new LinkChecker(local: true);
        Assert.Equal(state, await checker.StateAsync(new Uri(_site + path), default));
    }

    [Fact]
    public async Task A_site_on_the_internet_cannot_send_check_to_the_local_network()
    {
        using var checker = new LinkChecker(local: false);
        Assert.Equal(LinkState.Unknown, await checker.StateAsync(new Uri(_site + "manca"), default));
    }

    [Fact]
    public async Task Robots_and_error_page()
    {
        using var checker = new LinkChecker(local: true);
        Assert.False((await checker.RobotsAsync(new Uri(_site), default)).Allows("/x"));
        var c = await checker.ConnectAsync(new Uri(_site), default);
        Assert.False(c.Https);
        Assert.True(c.NotFoundPage);
    }
}
