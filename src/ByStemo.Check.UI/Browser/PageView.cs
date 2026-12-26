using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using ByStemo.Check.Core;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.Wpf;

namespace ByStemo.Check.UI.Browser;

public record Mark(string Key, int Number, bool Serious, string At, string Title);

/// <summary>The page with the numbered points. It can be scrolled and tried, but its links lead nowhere.</summary>
public class PageView : Grid
{
    private const double ComputerWidth = 1280, PhoneWidth = 375;
    private readonly WebView2 _web = new() { DefaultBackgroundColor = System.Drawing.Color.White };
    private readonly TextBlock _message = new() { TextWrapping = TextWrapping.Wrap, TextAlignment = TextAlignment.Center, VerticalAlignment = VerticalAlignment.Center, MaxWidth = 380, Margin = new Thickness(20) };
    private Task<bool>? _ready;
    private bool _phone, _loaded;
    private string? _url;
    private FolderSource? _folder;
    private IReadOnlyList<Mark> _marks = Array.Empty<Mark>();
    private string? _selected;

    public event Action<string>? Selected;
    /// <summary>Height of the selected point inside this control, or null when it is out of sight.</summary>
    public event Action<double?>? Moved;

    public PageView()
    {
        ClipToBounds = true;
        _message.SetResourceReference(TextBlock.ForegroundProperty, "color-text-muted");
        Children.Add(_message);
        Children.Add(_web);
        _web.Visibility = Visibility.Hidden;
        SizeChanged += (_, _) => Fit();
    }

    /// <summary>Right edge of the page inside this control: the line to the list starts here.</summary>
    public double Edge => _phone ? (ActualWidth + PhoneWidth) / 2 : ActualWidth;

    public bool Phone
    {
        get => _phone;
        set { if (_phone == value) return; _phone = value; Fit(); }
    }

    private double Zoom => _phone ? 1 : Math.Clamp(ActualWidth / ComputerWidth, .5, 1.5);

    private void Fit()
    {
        _web.Width = _phone ? PhoneWidth : double.NaN;
        _web.HorizontalAlignment = _phone ? HorizontalAlignment.Center : HorizontalAlignment.Stretch;
        if (_web.CoreWebView2 == null || ActualWidth < 2) return;
        _web.ZoomFactor = Zoom;
        _ = Draw(false);
    }

    public async Task ShowAsync(string url, FolderSource? folder)
    {
        _folder = folder;
        if (_url == url && _loaded) { await Draw(false); return; }
        (_url, _loaded) = (url, false);
        Moved?.Invoke(null);
        if (!await (_ready ??= StartAsync()) || _url != url) return;
        Say("Apro la pagina.");
        _web.CoreWebView2.Navigate(url);
    }

    /// <summary>Forgets the page, so that the next time it is read again.</summary>
    public void Forget()
    {
        (_url, _loaded, _marks) = (null, false, Array.Empty<Mark>());
        if (_web.CoreWebView2 != null) _web.CoreWebView2.Navigate("about:blank");
        _web.Visibility = Visibility.Hidden;
    }

    public Task SetMarks(IReadOnlyList<Mark> marks, string? selected, bool move)
    {
        (_marks, _selected) = (marks, selected);
        return Draw(move);
    }

    private async Task Draw(bool move)
    {
        if (!_loaded || _web.CoreWebView2 == null) return;
        var items = _marks.Select(m => new { key = m.Key, number = m.Number, serious = m.Serious, at = m.At, title = m.Title });
        try
        {
            await _web.CoreWebView2.ExecuteScriptAsync($"window.__segni?.set({JsonSerializer.Serialize(items)},{JsonSerializer.Serialize(_selected)},{JsonSerializer.Serialize(1 / Zoom)},{(move ? "true" : "false")})");
        }
        catch (Exception ex) when (ex is InvalidOperationException or ObjectDisposedException or System.Runtime.InteropServices.COMException) { }
    }

    private void Say(string text) => _message.Text = text;

    private async Task<bool> StartAsync()
    {
        try
        {
            var core = await Browsers.StartAsync(_web, "vista");
            Browsers.Serve(core, () => _folder);
            await core.AddScriptToExecuteOnDocumentCreatedAsync(Browsers.Script("segni.js"));
            await core.CallDevToolsProtocolMethodAsync("Emulation.setScrollbarsHidden", "{\"hidden\":true}");
            core.NavigationStarting += (_, e) =>
            {
                // Only what Check asks for, and where that leads: a click must not take the numbers away.
                var asked = e.Uri == "about:blank" || _url != null && Uri.TryCreate(e.Uri, UriKind.Absolute, out var to) && to == new Uri(_url);
                if (!asked && !e.IsRedirected) e.Cancel = true;
            };
            core.NavigationCompleted += async (_, e) =>
            {
                if (_url == null || e.WebErrorStatus == CoreWebView2WebErrorStatus.OperationCanceled) return;
                _loaded = e.IsSuccess;
                _web.Visibility = _loaded ? Visibility.Visible : Visibility.Hidden;
                if (!_loaded) { Say("La pagina ora non si apre. I risultati restano consultabili."); return; }
                _web.ZoomFactor = Zoom;
                await Draw(_selected != null);
            };
            core.WebMessageReceived += OnMessage;
            Fit();
            return true;
        }
        catch (CheckException ex)
        {
            Log.Write("Pagina non disponibile", ex);
            Say(ex.Message);
            _ready = null;
            return false;
        }
    }

    // The page has its own scripts, which could write here too: a key is only looked up, a number only draws a line.
    private void OnMessage(object? sender, CoreWebView2WebMessageReceivedEventArgs e)
    {
        try
        {
            using var json = JsonDocument.Parse(e.WebMessageAsJson);
            if (json.RootElement.ValueKind != JsonValueKind.Object || !json.RootElement.TryGetProperty("tipo", out var kind)) return;
            if (kind.GetString() == "scelto") { if (json.RootElement.GetProperty("key").GetString() is { } key && _marks.Any(m => m.Key == key)) Selected?.Invoke(key); }
            else if (kind.GetString() == "linea") Moved?.Invoke(json.RootElement.GetProperty("y").GetDouble() is var y and >= 0 && _loaded ? Math.Min(y * Zoom, ActualHeight) : null);
        }
        catch (Exception ex) when (ex is JsonException or KeyNotFoundException or InvalidOperationException) { }
    }

    public void Close() => _web.Dispose();
}
