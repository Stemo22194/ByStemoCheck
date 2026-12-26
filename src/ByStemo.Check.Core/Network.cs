using System.Net;
using System.Net.Security;
using System.Net.Sockets;

namespace ByStemo.Check.Core;

/// <summary>Asks whether addresses answer. It only reads, one address at a time for each site.</summary>
public sealed class LinkChecker : IDisposable
{
    public const int Limit = 150;
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(10);
    private readonly HttpClient _client;
    private readonly bool _local;

    /// <param name="local">The site checked is itself on this computer or network.</param>
    public LinkChecker(bool local)
    {
        _local = local;
        var handler = new SocketsHttpHandler
        {
            AllowAutoRedirect = true, MaxAutomaticRedirections = 8, UseCookies = false, AutomaticDecompression = DecompressionMethods.All, ConnectTimeout = TimeSpan.FromSeconds(8),
            // Looked at after the name is resolved, and again at each redirect: a public name may lead to a private address.
            ConnectCallback = async (context, cancel) =>
            {
                var all = await Dns.GetHostAddressesAsync(context.DnsEndPoint.Host, cancel);
                var allowed = _local ? all : all.Where(ip => !Addresses.IsPrivate(ip)).ToArray();
                if (allowed.Length == 0) throw new HttpRequestException("Indirizzo privato");
                var socket = new Socket(SocketType.Stream, ProtocolType.Tcp) { NoDelay = true };
                try { await socket.ConnectAsync(allowed, context.DnsEndPoint.Port, cancel); return new NetworkStream(socket, ownsSocket: true); }
                catch { socket.Dispose(); throw; }
            }
        };
        _client = NewClient(handler);
    }

    internal static HttpClient NewClient(HttpMessageHandler handler)
    {
        var client = new HttpClient(handler) { Timeout = Patience };
        client.DefaultRequestHeaders.UserAgent.ParseAdd("Mozilla/5.0 (compatible; Check/0.2)");
        client.DefaultRequestHeaders.Accept.ParseAdd("text/html,*/*;q=0.8");
        client.DefaultRequestHeaders.AcceptLanguage.ParseAdd("it,en;q=0.5");
        return client;
    }

    public static string Key(Uri uri) => uri.GetLeftPart(UriPartial.Query);

    public async Task<Dictionary<string, LinkState>> CheckAsync(IEnumerable<Uri> links, Action<int, int>? progress, CancellationToken cancel)
    {
        var todo = links.DistinctBy(Key).Take(Limit).ToList();
        var states = new Dictionary<string, LinkState>();
        var done = 0;
        // At most three at once for each site, fewer than a browser opening a page.
        using var all = new SemaphoreSlim(10);
        await Task.WhenAll(todo.GroupBy(u => u.Host).Select(site => Parallel.ForEachAsync(site, new ParallelOptions { MaxDegreeOfParallelism = 3, CancellationToken = cancel }, async (link, stop) =>
        {
            await all.WaitAsync(stop);
            try
            {
                var state = await StateAsync(link, stop);
                lock (states) { states[Key(link)] = state; progress?.Invoke(++done, todo.Count); }
            }
            finally { all.Release(); }
            await Task.Delay(150, stop);
        })));
        return states;
    }

    /// <summary>A connection may drop by chance: silence counts only the second time.</summary>
    public async Task<LinkState> StateAsync(Uri link, CancellationToken cancel)
    {
        var clock = System.Diagnostics.Stopwatch.StartNew();
        var state = await AskAsync(link, cancel);
        // Who has been waited for already is not asked again.
        if (state != LinkState.Silent || clock.Elapsed > Patience) return state;
        await Task.Delay(800, cancel);
        return await AskAsync(link, cancel);
    }

    private async Task<LinkState> AskAsync(Uri link, CancellationToken cancel)
    {
        if (!_local && Addresses.IsPrivate(link)) return LinkState.Unknown;
        try
        {
            // Several servers do not know HEAD: they answer with all sorts of errors, or never do.
            var status = (HttpStatusCode)0;
            using (var brief = CancellationTokenSource.CreateLinkedTokenSource(cancel))
            {
                brief.CancelAfter(TimeSpan.FromSeconds(5));
                try { status = await StatusAsync(HttpMethod.Head, link, brief.Token); }
                catch (Exception ex) when (!cancel.IsCancellationRequested && !Private(ex) && ex is HttpRequestException or IOException or SocketException or OperationCanceledException) { }
            }
            cancel.ThrowIfCancellationRequested();
            if ((int)status is 0 or >= 400) status = await StatusAsync(HttpMethod.Get, link, cancel);
            return (int)status switch
            {
                404 or 410 => LinkState.Missing,
                < 400 => LinkState.Good,
                502 or 503 or 504 or 500 => LinkState.Silent,
                _ => LinkState.Unknown // The site is there but does not talk to programs: nothing can be said.
            };
        }
        catch (Exception ex) when (ex is HttpRequestException or IOException or SocketException || ex is OperationCanceledException && !cancel.IsCancellationRequested)
        {
            return Private(ex) ? LinkState.Unknown : LinkState.Silent;
        }
    }

    private static bool Private(Exception ex) => ex.Message == "Indirizzo privato" || ex.InnerException?.Message == "Indirizzo privato";

    private async Task<HttpStatusCode> StatusAsync(HttpMethod method, Uri link, CancellationToken cancel)
    {
        using var request = new HttpRequestMessage(method, link);
        using var answer = await _client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancel);
        return answer.StatusCode;
    }

    public async Task<Robots> RobotsAsync(Uri site, CancellationToken cancel)
    {
        try
        {
            using var answer = await _client.GetAsync(new Uri(site, "/robots.txt"), HttpCompletionOption.ResponseHeadersRead, cancel);
            if (!answer.IsSuccessStatusCode || answer.Content.Headers.ContentType?.MediaType == "text/html") return new();
            using var reader = new StreamReader(await answer.Content.ReadAsStreamAsync(cancel));
            var text = new char[200_000];
            return Robots.Parse(new string(text, 0, await reader.ReadBlockAsync(text, cancel)));
        }
        catch (Exception ex) when (ex is HttpRequestException or IOException || ex is OperationCanceledException && !cancel.IsCancellationRequested) { return new(); }
    }

    /// <summary>Certificate, passage from http and error page.</summary>
    public async Task<Connection> ConnectAsync(Uri site, CancellationToken cancel)
    {
        var https = site.Scheme == "https";
        DateTime? expires = null;
        var valid = false;
        if (https)
            try
            {
                using var tcp = new TcpClient();
                await tcp.ConnectAsync(site.IdnHost, site.Port, cancel).AsTask().WaitAsync(TimeSpan.FromSeconds(15), cancel);
                using var ssl = new SslStream(tcp.GetStream(), false, (_, certificate, _, errors) =>
                {
                    valid = errors == SslPolicyErrors.None;
                    if (certificate != null && DateTime.TryParse(certificate.GetExpirationDateString(), out var end)) expires = end;
                    return true; // Nothing is sent: only the certificate is read.
                });
                await ssl.AuthenticateAsClientAsync(new SslClientAuthenticationOptions { TargetHost = site.IdnHost }, cancel).WaitAsync(TimeSpan.FromSeconds(15), cancel);
            }
            catch (Exception ex) when (ex is IOException or SocketException or System.Security.Authentication.AuthenticationException or TimeoutException) { }

        bool? redirects = null, notFound = null;
        if (https && site.IsDefaultPort)
            try
            {
                using var answer = await _client.GetAsync(new UriBuilder(site) { Scheme = "http", Port = 80, Path = "/", Query = "" }.Uri, HttpCompletionOption.ResponseHeadersRead, cancel);
                // The client does not follow a passage from https to http, but does the opposite one.
                if ((int)answer.StatusCode < 400) redirects = answer.RequestMessage?.RequestUri?.Scheme == "https";
            }
            catch (Exception ex) when (ex is HttpRequestException or IOException || ex is OperationCanceledException && !cancel.IsCancellationRequested) { }
        try
        {
            var status = (int)await StatusAsync(HttpMethod.Get, new Uri(site, "/pagina-che-non-esiste-" + Guid.NewGuid().ToString("N")[..8]), cancel);
            notFound = status is 404 or 410 ? true : status < 300 ? false : null;
        }
        catch (Exception ex) when (ex is HttpRequestException or IOException || ex is OperationCanceledException && !cancel.IsCancellationRequested) { }
        return new(https, valid, expires, redirects, notFound);
    }

    public void Dispose() => _client.Dispose();
}
