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

    public ReportView()
    {
        InitializeComponent();
        _pause.Tick += (_, _) => { _pause.Stop(); Draw(); };
    }

    public void Show(CheckResult result)
    {
        // A note written for one site must not end up in the report of another.
        if (_target != result.Target) { NoteBox.Text = ""; Saved(null); Sheets.Children.Clear(); }
        (_target, _result) = (result.Target, result);
        Draw();
    }

    private ReportOptions Options()
    {
        byte[]? logo = null;
        if (App.Settings.Logo is { Length: > 0 } file)
            try { logo = File.ReadAllBytes(file); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { Log.Write("Logo non leggibile", ex); }
        return new()
        {
            ForClient = ClientRadio.IsChecked == true, FirstMeeting = MeetingRadio.IsChecked == true, Passed = PassedCheck.IsChecked == true, Ignored = IgnoredCheck.IsChecked == true,
            Note = NoteBox.Text, Company = App.Settings.Company, Contacts = App.Settings.Contacts, Logo = logo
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
            Sheets.Children.Add(Ui.Label("L'anteprima non è riuscita. Se hai scelto un logo, controlla che sia un'immagine PNG o JPG.", "Muted"));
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
        try { Directory.CreateDirectory(folder); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException) { folder = AppPaths.Documents; }
        var name = string.Concat($"{(options.ForClient ? options.FirstMeeting ? "Analisi" : "Controllo" : "Elenco tecnico")} {result.Name} {result.When:yyyy-MM-dd}".Select(c => Path.GetInvalidFileNameChars().Contains(c) ? '-' : c));
        var dialog = new Microsoft.Win32.SaveFileDialog { Filter = "Documento PDF|*.pdf", DefaultExt = ".pdf", FileName = name, InitialDirectory = folder, Title = "Salva il rapporto" };
        if (dialog.ShowDialog(owner) != true) return;
        try
        {
            Report.Save(result, options, dialog.FileName);
            Saved(dialog.FileName);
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
