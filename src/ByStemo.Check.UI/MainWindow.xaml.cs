using System.ComponentModel;
using System.Windows;
using System.Windows.Input;
using ByStemo.Check.Core;
using ByStemo.Check.UI.Browser;

namespace ByStemo.Check.UI;

public partial class MainWindow : Window
{
    private enum Screen { Home, Run, Results, Report }

    private Screen _screen;
    private CheckResult? _result;
    private CancellationTokenSource? _running;
    private bool _closing;

    public MainWindow()
    {
        InitializeComponent();
        Ui.TintCaption(this);
        (Width, Height) = (Math.Max(MinWidth, App.Settings.Width), Math.Max(MinHeight, App.Settings.Height));
        if (App.Settings.Maximized) WindowState = WindowState.Maximized;
        Home.StartRequested += request => _ = CheckAsync(request);
        Home.OpenRequested += Open;
        Run.StopRequested += () => _running?.Cancel();
        Run.HomeRequested += kind => { if (kind != null) Home.Choose(kind.Value); Show(Screen.Home); };
        Results.Changed += Keep;
        Show(Screen.Home);
    }

    private void Show(Screen screen)
    {
        _screen = screen;
        Home.Visibility = Is(Screen.Home);
        Run.Visibility = Is(Screen.Run);
        // The page keeps living behind the report, ready to come back.
        Results.Visibility = Is(Screen.Results);
        Reports.Visibility = Is(Screen.Report);
        ResultActions.Visibility = Is(Screen.Results);
        ReportActions.Visibility = Is(Screen.Report);
        TargetBar.Visibility = screen == Screen.Home ? Visibility.Collapsed : Visibility.Visible;
        if (screen == Screen.Home) Home.Refresh();
        Title = screen != Screen.Home && _result != null ? $"{_result.Name} - ByStemo Check" : "ByStemo Check";
        Visibility Is(Screen s) => s == screen ? Visibility.Visible : Visibility.Collapsed;
    }

    private void Describe(SourceKind kind, string target, string? name = null)
        => (KindText.Text, TargetText.Text, TargetText.ToolTip) = (Names.Of(kind), kind == SourceKind.Forge && name != null ? name : target, target);

    private async Task CheckAsync(CheckRequest request)
    {
        if (_running != null) return;
        var before = App.Archive.Find(request.Kind, request.Target);
        Describe(request.Kind, request.Target, before?.Name);
        Run.Start(before != null);
        Show(Screen.Run);
        Results.Leave();
        using var running = _running = new CancellationTokenSource();
        try
        {
            var result = await Visitor.CheckAsync(request, new Progress<Progress>(p => { if (!running.IsCancellationRequested) Run.Update(p); }), running.Token);
            if (before != null) result.Follow(before);
            _result = result;
            Keep();
            _running = null;
            Open(result);
            if (!IsActive) Ui.Flash(this);
        }
        catch (OperationCanceledException) { if (!_closing) Show(Screen.Home); }
        catch (BlockedException ex) { Run.Fail("Il sito non permette il controllo", ex.Message + " Check non prova ad aggirarla, quindi non c'è nessun risultato.", "Se il sito è tuo o di un tuo cliente, puoi controllare la sua cartella.", offerFolder: true); }
        catch (CheckException ex)
        {
            Log.Write("Controllo non riuscito: " + request.Target, ex);
            Run.Fail("Il controllo non è riuscito", ex.Message, null, offerFolder: false);
        }
        catch (Exception ex) when (!_closing)
        {
            Log.Write("Errore durante il controllo: " + request.Target, ex);
            Run.Fail("Il controllo non è riuscito", "Si è verificato un errore imprevisto. I dettagli sono in check.log.", null, offerFolder: false);
        }
        finally { _running = null; }
    }

    private void Open(CheckResult result)
    {
        _result = result;
        Describe(result.Kind, result.Target, result.Name);
        Show(Screen.Results);
        Results.Show(result);
    }

    private void Keep()
    {
        if (_result == null) return;
        try { App.Archive.Save(_result); }
        catch (CheckException ex) { Log.Write("Controllo non conservato", ex); MessageBox.Show(this, ex.Message, "ByStemo Check", MessageBoxButton.OK, MessageBoxImage.Warning); }
    }

    private void Home_Click(object sender, RoutedEventArgs e)
    {
        if (_running != null) { _running.Cancel(); return; }
        Results.Leave();
        Show(Screen.Home);
    }

    private void Again_Click(object sender, RoutedEventArgs e) => Again();
    private void Again()
    {
        if (_result is { } r) _ = CheckAsync(new(r.Kind, r.Target, r.Areas, r.WholeSite, r.MaxPages, Consultation(r)));
    }

    /// <summary>As it is now in Scope: something may have been added in the meantime. Without Scope, as it was.</summary>
    private static Consultation? Consultation(CheckResult r)
    {
        if (r.ScopeId is not { } id) return null;
        try { if (ScopeSource.Read(AppPaths.Scope).FirstOrDefault(c => c.Id == id) is { } now) return now; }
        catch (CheckException ex) { Log.Write("Archivio di Scope non letto", ex); }
        return new(id, "", r.Client ?? "", "", null, default, r.Agreed.Select(a => new ScopeFeature(a.Name, a.Priority)).ToList());
    }

    private void Report_Click(object sender, RoutedEventArgs e)
    {
        if (_result == null) return;
        Show(Screen.Report);
        Reports.Show(_result);
    }

    private void Results_Click(object sender, RoutedEventArgs e) => Show(Screen.Results);
    private void Save_Click(object sender, RoutedEventArgs e) => Reports.Save(this);

    private void Settings_Click(object sender, RoutedEventArgs e)
    {
        new Windows.SettingsWindow { Owner = this }.ShowDialog();
        if (_screen == Screen.Report && _result != null) Reports.Show(_result);
    }

    protected override void OnPreviewKeyDown(KeyEventArgs e)
    {
        base.OnPreviewKeyDown(e);
        if (e.Key == Key.F5 && _screen == Screen.Results) { Again(); e.Handled = true; }
        else if (e.Key == Key.S && Keyboard.Modifiers == ModifierKeys.Control && _screen == Screen.Report) { Reports.Save(this); e.Handled = true; }
    }

    protected override void OnClosing(CancelEventArgs e)
    {
        base.OnClosing(e);
        if (e.Cancel) return;
        _closing = true;
        _running?.Cancel();
        Home.Remember();
        App.Settings.Maximized = WindowState == WindowState.Maximized;
        if (RestoreBounds is { IsEmpty: false } bounds) (App.Settings.Width, App.Settings.Height) = (bounds.Width, bounds.Height);
        App.Settings.Save();
        Results.Close();
    }
}
