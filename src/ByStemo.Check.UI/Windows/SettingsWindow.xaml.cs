using System.ComponentModel;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;

namespace ByStemo.Check.UI.Windows;

public partial class SettingsWindow : Window
{
    private static Settings Settings => App.Settings;

    public SettingsWindow()
    {
        InitializeComponent();
        Ui.TintCaption(this);
        foreach (var palette in Skin.Palettes)
        {
            var dot = new RadioButton { Style = Ui.Style("Swatch"), Background = new SolidColorBrush(Skin.Parse(palette.Accent)), ToolTip = palette.Name, GroupName = "Palette", IsChecked = palette == Skin.Current };
            AutomationProperties.SetName(dot, "Palette " + palette.Name);
            dot.Checked += (_, _) => Look(palette.Id, Skin.Dark);
            PalettePanel.Children.Add(dot);
        }
        DarkCheck.IsChecked = Skin.Dark;
        (CompanyBox.Text, ContactsBox.Text, FolderBox.Text) = (Settings.Company, Settings.Contacts, Settings.Reports);
        ShowLogo();
        Models.Documents = new[] { "Rapporto" };
        Models.Renderer = () =>
        {
            var options = new Core.ReportOptions { Company = CompanyBox.Text.Trim(), Contacts = ContactsBox.Text.Trim(), Logo = Settings.ReadLogo(), Palette = Settings.ReportPalette };
            return (model, _) => { options.Model = model; return Core.Report.Pages(UI.Models.SampleResult.Create(), options)[0]; };
        };
        Models.Show(App.Models, Settings.Company, Settings.DocumentModel);
        Models.Changed += () => Settings.DocumentModel = Models.Selected.Id;
        ScopeButton.Visibility = System.IO.File.Exists(AppPaths.Scope) ? Visibility.Visible : Visibility.Collapsed;
    }

    private void Scope_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            if (Core.ScopeSource.Company(AppPaths.Scope) is not { } data) { MessageBox.Show(this, "In Scope non ci sono ancora dati dell'azienda.", "ByStemo Check", MessageBoxButton.OK, MessageBoxImage.Information); return; }
            if (data.Name != "") CompanyBox.Text = data.Name;
            if (data.Contacts != "") ContactsBox.Text = data.Contacts;
            if (data.Logo != null) { Settings.Logo = data.Logo; ShowLogo(); }
            if (data.Model != null) Models.Show(App.Models, CompanyBox.Text, data.Model);
        }
        catch (Core.CheckException ex) { MessageBox.Show(this, ex.Message, "ByStemo Check", MessageBoxButton.OK, MessageBoxImage.Warning); }
    }

    private static void Look(string palette, bool dark)
    {
        Skin.Apply(palette, dark);
        (Settings.Palette, Settings.Dark) = (palette, dark);
    }

    private void Look_Changed(object sender, RoutedEventArgs e) => Look(Skin.Current.Id, DarkCheck.IsChecked == true);
    private void ShowLogo() => (LogoBox.Text, NoLogoButton.IsEnabled) = (Settings.Logo ?? "", Settings.Logo != null);
    private void NoLogo_Click(object sender, RoutedEventArgs e) { Settings.Logo = null; ShowLogo(); }

    private void Logo_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new Microsoft.Win32.OpenFileDialog { Filter = "Immagini|*.png;*.jpg;*.jpeg;*.svg", Title = "Scegli il logo" };
        if (dialog.ShowDialog(this) == true) { Settings.Logo = dialog.FileName; ShowLogo(); }
    }

    private void Folder_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new Microsoft.Win32.OpenFolderDialog { Title = "Cartella proposta per i PDF" };
        if (dialog.ShowDialog(this) == true) FolderBox.Text = Settings.Reports = dialog.FolderName;
    }

    protected override void OnClosing(CancelEventArgs e)
    {
        base.OnClosing(e);
        Settings.Company = CompanyBox.Text.Trim();
        Settings.Contacts = ContactsBox.Text.Trim();
        Settings.Save();
    }
}
