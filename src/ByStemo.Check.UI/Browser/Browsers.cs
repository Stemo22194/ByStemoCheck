using System.IO;
using System.Reflection;
using ByStemo.Check.Core;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.Wpf;

namespace ByStemo.Check.UI.Browser;

/// <summary>What the browser that visits and the one that shows have in common: no traces, no permissions, no downloads.</summary>
public static class Browsers
{
    private static Task<CoreWebView2Environment>? _environment;

    /// <param name="profile">Each use has its own cookies: accepting a banner while looking must not change the next check.</param>
    public static async Task<CoreWebView2> StartAsync(WebView2 web, string profile)
    {
        try
        {
            _environment ??= CoreWebView2Environment.CreateAsync(null, Path.Combine(AppPaths.Cache, "WebView2"));
            var environment = await _environment;
            var options = environment.CreateCoreWebView2ControllerOptions();
            (options.IsInPrivateModeEnabled, options.ProfileName) = (true, profile);
            await web.EnsureCoreWebView2Async(environment, options);
        }
        catch (Exception ex)
        {
            _environment = null;
            throw new CheckException(ex is WebView2RuntimeNotFoundException
                ? "Per aprire le pagine serve Microsoft Edge WebView2, gratuito sul sito di Microsoft."
                : "Il browser interno non si è avviato. Chiudi e riapri Check.", ex);
        }
        var core = web.CoreWebView2;
        core.Profile.PreferredColorScheme = CoreWebView2PreferredColorScheme.Light;
        var s = core.Settings;
        s.AreDefaultContextMenusEnabled = s.AreDevToolsEnabled = s.AreBrowserAcceleratorKeysEnabled = s.IsStatusBarEnabled = false;
        s.IsZoomControlEnabled = s.IsPinchZoomEnabled = s.IsGeneralAutofillEnabled = s.IsPasswordAutosaveEnabled = s.AreDefaultScriptDialogsEnabled = false;
        core.NewWindowRequested += (_, e) => e.Handled = true;
        core.DownloadStarting += (_, e) => e.Cancel = true;
        core.PermissionRequested += (_, e) => e.State = CoreWebView2PermissionState.Deny;
        core.LaunchingExternalUriScheme += (_, e) => e.Cancel = true;
        core.BasicAuthenticationRequested += (_, e) => e.Cancel = true;
        // The page is only read, without any account: a bad certificate is reported, and must not hide everything else.
        core.ServerCertificateErrorDetected += (_, e) => e.Action = CoreWebView2ServerCertificateErrorAction.AlwaysAllow;
        await core.CallDevToolsProtocolMethodAsync("Network.enable", "{}");
        await core.CallDevToolsProtocolMethodAsync("Network.setCacheDisabled", "{\"cacheDisabled\":true}");
        return core;
    }

    /// <summary>Answers for the made-up address with the files of the folder.</summary>
    public static void Serve(CoreWebView2 core, Func<FolderSource?> folder)
    {
        core.AddWebResourceRequestedFilter(FolderSource.Origin + "/*", CoreWebView2WebResourceContext.All);
        core.WebResourceRequested += (_, e) =>
        {
            if (!Uri.TryCreate(e.Request.Uri, UriKind.Absolute, out var uri) || !FolderSource.Owns(uri)) return;
            var environment = core.Environment;
            try
            {
                if (folder() is { } source && source.Find(uri) is { } file)
                    e.Response = environment.CreateWebResourceResponse(new MemoryStream(source.Read(file.File)), 200, "OK", $"Content-Type: {FolderSource.TypeOf(file.File)}\nAccess-Control-Allow-Origin: *\nCache-Control: no-store");
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { Log.Write("File non leggibile: " + uri.AbsolutePath, ex); }
            e.Response ??= environment.CreateWebResourceResponse(new MemoryStream("Non trovato"u8.ToArray()), 404, "Not Found", "Content-Type: text/plain");
        };
    }

    public static string Script(string name)
    {
        using var reader = new StreamReader(Assembly.GetExecutingAssembly().GetManifestResourceStream(name)!);
        return reader.ReadToEnd();
    }
}
