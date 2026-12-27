using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using ByStemo.Check.Core;

namespace ByStemo.Check.UI.Views;

public partial class ReportView : UserControl
{
    private readonly DispatcherTimer _pause = new() { Interval = TimeSpan.FromMilliseconds(350) };
    private CheckResult? _result;
    private string? _saved, _target;
    private int _turn;
    private bool _filling;

    public ReportView()
    {
        InitializeComponent();
        _pause.Tick += (_, _) => { _pause.Stop(); Draw(); };
        foreach (var palette in Skin.Palettes)
        {
            var dot = new RadioButton { Style = Ui.Style("Swatch"), Background = new SolidColorBrush(Skin.Parse(palette.Accent)), ToolTip = palette.Name, GroupName = "ReportPalette", IsChecked = palette.Id == App.Settings.ReportPalette };
            System.Windows.Automation.AutomationProperties.SetName(dot, "Palette del rapporto " + palette.Name);
            dot.Checked += (_, _) => { App.Settings.ReportPalette = palette.Id; App.Settings.Save(); Draw(); };
            PalettePanel.Children.Add(dot);
        }
    }

    public void Show(CheckResult result)
    {
        // A note written for one site must not end up in the report of another.
        if (_target != result.Target) { NoteBox.Text = ""; Saved(null); Sheets.Children.Clear(); }
        (_target, _result) = (result.Target, result);
        AgreedCheck.Visibility = result.Agreed.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        FillBefore(result);
        FillModels();
        Draw();
    }

    private void FillModels()
    {
        _filling = true;
        ModelBox.Items.Clear();
        foreach (var model in App.Models.List(App.Settings.Company, App.Settings.DocumentModel))
            ModelBox.Items.Add(new ComboBoxItem { Content = model.Name, Tag = model, IsSelected = model.Id == App.Settings.DocumentModel });
        if (ModelBox.SelectedItem == null) ModelBox.SelectedIndex = 0;
        PaletteArea.Visibility = Model.FollowsPalette ? Visibility.Visible : Visibility.Collapsed;
        _filling = false;
    }

    private DocumentModel Model => (ModelBox.SelectedItem as ComboBoxItem)?.Tag as DocumentModel ?? DocumentModel.Standard();

    private void Model_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (_filling) return;
        App.Settings.DocumentModel = Model.Id;
        App.Settings.Save();
        PaletteArea.Visibility = Model.FollowsPalette ? Visibility.Visible : Visibility.Collapsed;
        Draw();
    }

    private void FillBefore(CheckResult result)
    {
        var chosen = Before is { } b ? (b.Target, b.When) : default;
        _filling = true;
        BeforeBox.Items.Clear();
        BeforeBox.Items.Add(new ComboBoxItem { Content = "Nessun confronto", IsSelected = true });
        void Add(string text, CheckResult r) => BeforeBox.Items.Add(new ComboBoxItem { Content = text, Tag = r, IsSelected = (r.Target, r.When) == chosen });
        if (App.Archive.First(result) is { } first && first.When < result.When) Add("Questo sito, " + HomeView.When(first.When).ToLowerInvariant(), first);
        foreach (var other in App.Archive.List().Where(o => (o.Kind, o.Target) != (result.Kind, result.Target))) Add($"{other.Name}, {Names.Of(other.Kind).ToLowerInvariant()}, {HomeView.When(other.When).ToLowerInvariant()}", other);
        _filling = false;
    }

    private CheckResult? Before => (BeforeBox.SelectedItem as ComboBoxItem)?.Tag as CheckResult;
    private void Before_Changed(object sender, SelectionChangedEventArgs e) { if (!_filling && IsInitialized) Draw(); }

    private ReportOptions Options()
    {
        return new()
        {
            ForClient = ClientRadio.IsChecked == true, FirstMeeting = MeetingRadio.IsChecked == true, Passed = PassedCheck.IsChecked == true, Ignored = IgnoredCheck.IsChecked == true,
            Agreed = AgreedCheck.IsChecked == true, Before = ClientRadio.IsChecked == true ? Before : null, Palette = App.Settings.ReportPalette,
            Note = NoteBox.Text, Company = App.Settings.Company, Contacts = App.Settings.Contacts, Logo = App.Settings.ReadLogo(), Model = Model
        };
    }

    private async void Draw()
    {
        if (_result is not { } result) return;
        var turn = ++_turn;
        var options = Options();
        List<byte[]> pages;
        try { pages = await Task.Run(() => Report.Pages(result, options)); }
        catch (Exception ex)
        {
            Log.Write("Anteprima del rapporto non riuscita", ex);
            if (turn != _turn) return;
            Sheets.Children.Clear();
            Sheets.Children.Add(Ui.Label("L'anteprima non è riuscita. Se hai scelto un logo, controlla che sia un'immagine PNG, JPG o SVG.", "Muted"));
            return;
        }
        if (turn != _turn) return;
        Sheets.Children.Clear();
        foreach (var page in pages)
        {
            var image = new BitmapImage();
            image.BeginInit();
            image.CacheOption = BitmapCacheOption.OnLoad;
            image.StreamSource = new MemoryStream(page);
            image.EndInit();
            var sheet = new Image { Source = image, Stretch = Stretch.Uniform, Margin = new Thickness(0, 0, 0, 20) };
            RenderOptions.SetBitmapScalingMode(sheet, BitmapScalingMode.HighQuality);
            Sheets.Children.Add(sheet);
        }
    }

    private void Option_Changed(object sender, RoutedEventArgs e)
    {
        if (!IsInitialized) return;
        PurposePanel.Visibility = ClientRadio.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
        Draw();
    }

    private void Note_Changed(object sender, TextChangedEventArgs e) { _pause.Stop(); _pause.Start(); }

    public void Save(Window owner)
    {
        if (_result is not { } result) return;
        var options = Options();
        var folder = App.Settings.Reports;
        try { folder = Path.GetFullPath(folder); Directory.CreateDirectory(folder); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException) { folder = AppPaths.Documents; }
        var name = string.Concat($"{(options.ForClient ? options.Before != null ? "Prima e dopo" : options.FirstMeeting ? "Analisi" : "Controllo" : "Elenco tecnico")} {(string.IsNullOrWhiteSpace(result.Client) ? result.Name : result.Client)} {result.When:yyyy-MM-dd}".Select(c => Path.GetInvalidFileNameChars().Contains(c) ? '-' : c));
        var dialog = new Microsoft.Win32.SaveFileDialog { Filter = "Documento PDF|*.pdf", DefaultExt = ".pdf", FileName = name, InitialDirectory = folder, Title = "Salva il rapporto" };
        if (dialog.ShowDialog(owner) != true) return;
        try
        {
            var file = dialog.FileName;
            // Windows takes what follows a dot for an extension: "Sito v1.2" would not open as a PDF.
            if (!file.EndsWith(".pdf", StringComparison.OrdinalIgnoreCase))
            {
                file += ".pdf";
                if (File.Exists(file) && MessageBox.Show(owner, $"{Path.GetFileName(file)} esiste già. Sostituirlo?", "ByStemo Check", MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) != MessageBoxResult.Yes) return;
            }
            Report.Save(result, options, file);
            Saved(file);
        }
        catch (Exception ex)
        {
            Log.Write("Rapporto non salvato", ex);
            MessageBox.Show(owner, ex is CheckException ? ex.Message : "Il rapporto non è riuscito. I dettagli sono in check.log.", "ByStemo Check", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private void Saved(string? path)
    {
        _saved = path;
        SavedText.Text = path == null ? "" : $"Salvato in {Path.GetFileName(path)}.";
        SavedText.Visibility = OpenButton.Visibility = path == null ? Visibility.Collapsed : Visibility.Visible;
    }

    private void Open_Click(object sender, RoutedEventArgs e)
    {
        try { if (_saved != null) Process.Start(new ProcessStartInfo(_saved) { UseShellExecute = true })?.Dispose(); }
        catch (Exception ex) { Log.Write("PDF non aperto", ex); Ui.ShowInFolder(_saved!); }
    }
}
