using System.Collections.Concurrent;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Windows.Controls;
using ByStemo.Check.Core;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.Wpf;

namespace ByStemo.Check.UI.Browser;

public record CheckRequest(SourceKind Kind, string Target, IReadOnlyList<Area> Areas, bool WholeSite = true, int MaxPages = 40, Consultation? Agreed = null);

/// <summary>The site answers with a test for humans. Check does not try to pass it.</summary>
public class BlockedException(string host) : CheckException($"{host} ha risposto con una verifica per visitatori umani.");

/// <param name="Done">A step that is over, to be added to the list.</param>
public record Progress(string Now, int Step, int Steps, string? Done = null);

/// <summary>Opens the pages as a visitor would, at the width of a computer and of a phone, and hands what it sees to the analyzer.</summary>
public class Visitor : Grid
{
    private const int ComputerWidth = 1280, PhoneWidth = 375, FolderPages = 200;
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(35);
    private static readonly Regex Wall = new(@"^(just a moment|attention required|un momento|verifica|access denied|are you a robot|ddos-guard|security check)", RegexOptions.IgnoreCase);
    private CoreWebView2 _core = null!;
    private readonly ConcurrentDictionary<string, Resource> _files = new();
    private FolderSource? _folder;

    private record Opened(Uri Url, int Status);

    public async Task<CheckResult> CheckAsync(CheckRequest request, IProgress<Progress> progress, CancellationToken cancel)
    {
        // A new browser each time, one pixel wide: a browser that is not in the window does not draw.
        var web = new WebView2 { Width = 1, Height = 1, Focusable = false };
        Children.Add(web);
        try
        {
            _core = await Browsers.StartAsync(web, "controllo");
            await _core.Profile.ClearBrowsingDataAsync();
            await _core.AddScriptToExecuteOnDocumentCreatedAsync(Browsers.Script("ascolto.js"));
            Browsers.Serve(_core, () => _folder);
            Listen();
            await Protocol("Emulation.setScrollbarsHidden", new { hidden = true });
            // Things that appear while scrolling show at once.
            await Protocol("Emulation.setEmulatedMedia", new { features = new[] { new { name = "prefers-reduced-motion", value = "reduce" } } });
            var (site, name) = request.Kind == SourceKind.Online ? await OnlineAsync(request, progress, cancel) : await FolderAsync(request, progress, cancel);
            var result = await Task.Run(() => Analyzer.Run(site, request.Areas.ToList(), DateTime.Now), cancel);
            (result.Target, result.Name, result.WholeSite, result.MaxPages) = (request.Target, name, request.WholeSite, request.MaxPages);
            if (request.Agreed is { } agreed)
            {
                (result.ScopeId, result.Client) = (agreed.Id, agreed.Client);
                result.Agreed = Agreements.Judge(site, result, agreed.Features);
            }
            return result;
        }
        catch (Exception ex) when (ex is InvalidOperationException or System.Runtime.InteropServices.COMException or ObjectDisposedException)
        {
            cancel.ThrowIfCancellationRequested();
            throw new CheckException("Il browser interno si è interrotto durante il controllo. Riprova.", ex);
        }
        finally
        {
            Children.Remove(web);
            web.Dispose();
            _folder = null;
        }
    }

    // ---- The two kinds of site

    private async Task<(SiteFacts, string)> FolderAsync(CheckRequest request, IProgress<Progress> progress, CancellationToken cancel)
    {
        progress.Report(new("File della cartella", 0, 1));
        var folder = _folder = await Task.Run(() => FolderSource.Open(request.Target, request.Kind == SourceKind.Forge), cancel);
        var pages = folder.Pages.Take(FolderPages).ToList();
        var site = new SiteFacts { Kind = request.Kind, Folder = folder };
        (site.Sitemap, site.RobotsFile) = (folder.Files.Any(f => f.StartsWith("sitemap", StringComparison.OrdinalIgnoreCase) && f.EndsWith(".xml", StringComparison.OrdinalIgnoreCase)), folder.Files.Contains("robots.txt"));
        if (folder.Pages.Count > pages.Count) site.Notes.Add($"La cartella contiene {folder.Pages.Count} pagine: sono state controllate le prime {pages.Count}.");
        var steps = pages.Count + 2;
        progress.Report(new("", 1, steps, folder.Forge != null ? "Dati del progetto e file" : $"{folder.Files.Count} file della cartella"));
        foreach (var (file, i) in pages.Select((p, i) => (p, i)))
        {
            var label = Addresses.Label(file);
            progress.Report(new(label, i + 1, steps));
            if (await OpenAsync(new Uri(FolderSource.UrlOf(file)), cancel) is { Status: < 400 } opened && await LookAsync(file, label, opened, cancel) is { } visit) site.Pages.Add(visit);
            else site.Notes.Add($"{file} non si è aperta, quindi non è stata controllata.");
            progress.Report(new(label, i + 2, steps, label));
        }
        if (site.Pages.Count == 0) throw new CheckException("Nessuna pagina della cartella si è aperta.");
        using var links = new LinkChecker(local: false);
        await FollowAsync(site, links, null, progress, steps, cancel);
        return (site, folder.Forge?.Name ?? System.IO.Path.GetFileName(folder.Root));
    }

    private async Task<(SiteFacts, string)> OnlineAsync(CheckRequest request, IProgress<Progress> progress, CancellationToken cancel)
    {
        var start = Addresses.Parse(request.Target) ?? throw new CheckException("L'indirizzo non è valido.");
        progress.Report(new("Apro " + start.Host, 0, 3));
        var first = await OpenAsync(start, cancel);
        // Old sites may answer in http only.
        if (first == null && start.Scheme == "https" && !request.Target.Contains("://")) first = await OpenAsync(new UriBuilder(start) { Scheme = "http", Port = start.IsDefaultPort ? 80 : start.Port }.Uri, cancel);
        if (first == null) throw new CheckException($"{start.Host} non risponde. Controlla l'indirizzo e la connessione.");
        if (await BlockedAsync(first.Status)) throw new BlockedException(first.Url.Host);
        if (first.Status >= 400) throw new CheckException($"L'indirizzo risponde con un errore ({first.Status}). Controlla che la pagina esista.");

        // The address may lead to another one, such as the version with www.
        var home = first.Url;
        using var links = new LinkChecker(Addresses.IsPrivate(home));
        var connection = await links.ConnectAsync(home, cancel);
        var robots = request.WholeSite ? await links.RobotsAsync(home, cancel) : new();
        var site = new SiteFacts { Kind = SourceKind.Online, Connection = connection, Whole = request.WholeSite };
        progress.Report(new("", 1, 3, "Connessione e certificato"));

        var known = new HashSet<string> { Addresses.Id(home) };
        var queue = new Queue<Uri>();
        int left = 0, kept = 0;
        for (var opened = first; ;)
        {
            var id = Addresses.Id(opened.Url);
            var label = Addresses.Label(id);
            var total = Math.Min(request.WholeSite ? request.MaxPages : 1, site.Pages.Count + 1 + queue.Count);
            progress.Report(new(label, site.Pages.Count + 1, total + 2));
            if (await LookAsync(id, label, opened, cancel) is { } visit)
            {
                site.Pages.Add(visit);
                site.Links[LinkChecker.Key(opened.Url)] = LinkState.Good;
                progress.Report(new(label, site.Pages.Count + 1, total + 2, label));
                if (request.WholeSite)
                    foreach (var link in visit.Desktop.Links)
                        if (Uri.TryCreate(link.Url, UriKind.Absolute, out var next) && next.Scheme is "http" or "https" && Addresses.SameSite(next!, home) && Addresses.IsPage(next!) && known.Add(Addresses.Id(next!)))
                            if (robots.Allows(next!.PathAndQuery)) queue.Enqueue(next); else kept++;
            }
            // The next one that opens. One page at a time, with a pause: the site must not notice.
            Opened? found = null;
            while (found == null && queue.Count > 0)
            {
                if (site.Pages.Count >= request.MaxPages) { left = queue.Count; queue.Clear(); break; }
                var next = queue.Dequeue();
                await Task.Delay(600, cancel);
                progress.Report(new(Addresses.Label(Addresses.Id(next)), site.Pages.Count + 1, site.Pages.Count + queue.Count + 3));
                var answer = await OpenAsync(next, cancel);
                if (answer == null) site.Links[LinkChecker.Key(next)] = LinkState.Silent;
                else if (answer.Status is 404 or 410) site.Links[LinkChecker.Key(next)] = LinkState.Missing;
                else if (await BlockedAsync(answer.Status))
                {
                    site.Notes.Add("Il sito ha smesso di rispondere al controllo dopo alcune pagine: le altre non sono state viste.");
                    queue.Clear();
                }
                else if (answer.Status < 400)
                {
                    site.Links[LinkChecker.Key(next)] = LinkState.Good;
                    // Elsewhere, or on a page already seen under another address.
                    if (Addresses.SameSite(answer.Url, home) && (Addresses.Id(answer.Url) == Addresses.Id(next) || known.Add(Addresses.Id(answer.Url)))) found = answer;
                }
            }
            if (found == null) break;
            opened = found;
        }
        if (site.Pages.Count == 0) throw new CheckException("Questo indirizzo non porta a una pagina web.");
        if (left > 0) site.Notes.Add($"Il sito ha altre pagine: il controllo si è fermato a {request.MaxPages}, il limite scelto.");
        if (kept > 0) site.Notes.Add($"{Ui.Count(kept, "pagina non è stata visitata", "pagine non sono state visitate")}, perché il sito lo chiede in robots.txt.");
        await FollowAsync(site, links, robots, progress, site.Pages.Count + 2, cancel);
        if (request.Agreed != null)
        {
            site.Sitemap = robots.Sitemap || await links.StateAsync(new Uri(home, "/sitemap.xml"), cancel) == LinkState.Good;
            site.RobotsFile = await links.StateAsync(new Uri(home, "/robots.txt"), cancel) == LinkState.Good;
        }
        // Some sites have the icon without saying it in the page.
        if (site.Pages.Any(p => !p.Desktop.Icon) && await links.StateAsync(new Uri(home, "/favicon.ico"), cancel) == LinkState.Good) foreach (var page in site.Pages) page.Desktop.Icon = true;
        return (site, Addresses.Host(home));
    }

    private static async Task FollowAsync(SiteFacts site, LinkChecker checker, Robots? robots, IProgress<Progress> progress, int steps, CancellationToken cancel)
    {
        var links = site.Pages.SelectMany(p => p.Desktop.Links).Select(l => Uri.TryCreate(l.Url, UriKind.Absolute, out var u) ? u : null)
            .Where(u => u?.Scheme is "http" or "https" && !FolderSource.Owns(u) && !site.Links.ContainsKey(LinkChecker.Key(u))).Select(u => u!).DistinctBy(LinkChecker.Key).ToList();
        var home = new Uri(site.Pages[0].Url);
        links.RemoveAll(u => robots != null && Addresses.SameSite(u, home) && !robots.Allows(u.PathAndQuery));
        if (links.Count > LinkChecker.Limit) site.Notes.Add($"I link sono {links.Count}: ne sono stati provati {LinkChecker.Limit}.");
        progress.Report(new("Link", steps - 1, steps));
        foreach (var (link, state) in await checker.CheckAsync(links, (n, all) => progress.Report(new($"Link, {n} di {all}", steps - 1, steps)), cancel)) site.Links[link] = state;
        progress.Report(new("Risultati", steps, steps, Ui.Count(links.Count, "link provato", "link provati")));
    }

    // ---- One page

    /// <summary>Opens an address and waits. Null when nobody answers.</summary>
    private async Task<Opened?> OpenAsync(Uri url, CancellationToken cancel)
    {
        cancel.ThrowIfCancellationRequested();
        await SizeAsync(ComputerWidth, 800);
        _files.Clear();
        var status = 0;
        var end = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var ready = false;
        ulong current = 0;
        void Starting(object? s, CoreWebView2NavigationStartingEventArgs e)
        {
            if (!e.Uri.StartsWith("http", StringComparison.OrdinalIgnoreCase)) e.Cancel = true; else current = e.NavigationId;
        }
        void Loaded(object? s, CoreWebView2DOMContentLoadedEventArgs e) => ready = true;
        void Completed(object? s, CoreWebView2NavigationCompletedEventArgs e)
        {
            // Another navigation took its place: that one counts.
            if (e.NavigationId != current || e.WebErrorStatus == CoreWebView2WebErrorStatus.OperationCanceled && !ready) return;
            status = e.HttpStatusCode;
            end.TrySetResult(e.IsSuccess || e.HttpStatusCode > 0);
        }
        _core.NavigationStarting += Starting;
        _core.DOMContentLoaded += Loaded;
        _core.NavigationCompleted += Completed;
        try
        {
            _core.Navigate(url.AbsoluteUri);
            try { if (!await end.Task.WaitAsync(Patience, cancel)) return null; }
            catch (TimeoutException)
            {
                _core.Stop();
                // Something never ends, such as a chat: what can be seen is enough.
                if (!ready) return null;
                status = 200;
            }
            await Task.Delay(500, cancel);
            return new(new Uri(_core.Source), status);
        }
        finally
        {
            _core.NavigationStarting -= Starting;
            _core.DOMContentLoaded -= Loaded;
            _core.NavigationCompleted -= Completed;
        }
    }

    private async Task<bool> BlockedAsync(int status)
    {
        if (status is 401 or 407) return false;
        var title = JsonSerializer.Deserialize<string>(await _core.ExecuteScriptAsync("document.title")) ?? "";
        return status is 403 or 429 or 503 || Wall.IsMatch(title) && await _core.ExecuteScriptAsync("(document.body?.innerText || '').length < 1500") == "true";
    }

    /// <summary>Null when it is not a web page, or does not answer.</summary>
    private async Task<PageVisit?> LookAsync(string id, string label, Opened opened, CancellationToken cancel)
    {
        if (await _core.ExecuteScriptAsync("document.contentType") is not ("\"text/html\"" or "\"application/xhtml+xml\"")) return null;
        // A page that moves by itself must stay where it is while it is read.
        void Stay(object? s, CoreWebView2NavigationStartingEventArgs e) => e.Cancel = true;
        _core.NavigationStarting += Stay;
        try
        {
            var desktop = await CollectAsync(cancel);
            await SizeAsync(PhoneWidth, 740);
            await Task.Delay(400, cancel);
            var phone = await CollectAsync(cancel);
            var files = _files.Values.ToList();
            files.AddRange(desktop.Frames.Where(f => files.All(x => x.Url != f)).Select(f => new Resource(f, 0, 0, "Document")));
            if (_folder != null)
                files = files.Select(f => Uri.TryCreate(f.Url, UriKind.Absolute, out var uri) && FolderSource.Owns(uri) && _folder.Find(uri) is { } file ? f with { Size = _folder.Size(file.File) } : f).ToList();
            return new() { Id = id, Label = label, Url = opened.Url.AbsoluteUri, Desktop = desktop, Phone = phone, Resources = files };
        }
        catch (Exception ex) when (ex is TimeoutException or JsonException or KeyNotFoundException or CheckException)
        {
            Log.Write("Pagina non letta: " + label, ex);
            return null;
        }
        finally
        {
            _core.NavigationStarting -= Stay;
        }
    }

    private static readonly string Collect = Browsers.Script("raccolta.js");

    private async Task<PageFacts> CollectAsync(CancellationToken cancel)
    {
        var answer = await Protocol("Runtime.evaluate", new { expression = $"({Collect})()", awaitPromise = true, returnByValue = true }).WaitAsync(TimeSpan.FromSeconds(45), cancel);
        using var json = JsonDocument.Parse(answer);
        if (json.RootElement.TryGetProperty("exceptionDetails", out var error)) throw new CheckException("Lettura della pagina non riuscita: " + error);
        return PageFacts.Parse(json.RootElement.GetProperty("result").GetProperty("value").GetString()!);
    }

    private Task SizeAsync(int width, int height) => Protocol("Emulation.setDeviceMetricsOverride", new { width, height, deviceScaleFactor = 1, mobile = false });
    private Task<string> Protocol(string method, object values) => _core.CallDevToolsProtocolMethodAsync(method, JsonSerializer.Serialize(values));

    private void Listen()
    {
        void On(string name, Action<JsonElement> act) => _core.GetDevToolsProtocolEventReceiver(name).DevToolsProtocolEventReceived += (_, e) =>
        {
            try
            {
                using var json = JsonDocument.Parse(e.ParameterObjectAsJson);
                act(json.RootElement);
            }
            catch (Exception ex) when (ex is JsonException or KeyNotFoundException or InvalidOperationException) { }
        };
        On("Network.requestWillBeSent", e =>
        {
            var url = e.GetProperty("request").GetProperty("url").GetString()!;
            if (url.StartsWith("http", StringComparison.OrdinalIgnoreCase)) _files[e.GetProperty("requestId").GetString()!] = new(url, 0, 0, e.TryGetProperty("type", out var t) ? t.GetString()! : "Other");
        });
        On("Network.responseReceived", e =>
        {
            var id = e.GetProperty("requestId").GetString()!;
            var response = e.GetProperty("response");
            long size = 0;
            foreach (var header in response.GetProperty("headers").EnumerateObject())
                if (header.Name.Equals("content-length", StringComparison.OrdinalIgnoreCase)) long.TryParse(header.Value.GetString(), out size);
            _files[id] = new(response.GetProperty("url").GetString()!, response.GetProperty("status").GetInt32(), size, e.GetProperty("type").GetString()!);
        });
        On("Network.loadingFinished", e =>
        {
            var id = e.GetProperty("requestId").GetString()!;
            if (_files.TryGetValue(id, out var file) && file.Size == 0) _files[id] = file with { Size = (long)e.GetProperty("encodedDataLength").GetDouble() };
        });
    }
}
