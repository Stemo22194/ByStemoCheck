using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using ByStemo.Check.Core;
using ByStemo.Check.UI.Browser;

namespace ByStemo.Check.UI.Views;

public partial class HomeView : UserControl
{
    private const int Shown = 12;
    private SourceKind _kind;
    private readonly Dictionary<Area, CheckBox> _areas = new();

    private List<Consultation> _scope = new();
    private bool _chosen, _filling;

    public event Action<CheckRequest>? StartRequested;
    public event Action<CheckResult>? OpenRequested;

    public HomeView()
    {
        InitializeComponent();
        foreach (var (area, name) in Names.Areas)
        {
            _areas[area] = new CheckBox { Content = name, IsChecked = true, Margin = new Thickness(0, 0, 20, 8) };
            AreaPanel.Children.Add(_areas[area]);
        }
        (AddressBox.Text, FolderBox.Text, MaxBox.Text) = (App.Settings.Address, App.Settings.Folder, App.Settings.MaxPages.ToString());
        AddressBox.TextChanged += (_, _) => Suggest();
        ProjectList.SelectionChanged += (_, _) => Suggest();
        OnlineTab.IsChecked = true;
    }

    public void Choose(SourceKind kind) => (kind switch { SourceKind.Online => OnlineTab, SourceKind.Folder => FolderTab, _ => ForgeTab }).IsChecked = true;

    public void Remember()
    {
        (App.Settings.Address, App.Settings.Folder) = (AddressBox.Text.Trim(), FolderBox.Text.Trim());
        if (int.TryParse(MaxBox.Text, out var max) && max is >= 1 and <= 500) App.Settings.MaxPages = max;
    }

    private void Source_Checked(object sender, RoutedEventArgs e)
    {
        _kind = (SourceKind)int.Parse((string)((RadioButton)sender).Tag);
        OnlinePanel.Visibility = _kind == SourceKind.Online ? Visibility.Visible : Visibility.Collapsed;
        FolderPanel.Visibility = _kind == SourceKind.Folder ? Visibility.Visible : Visibility.Collapsed;
        ForgePanel.Visibility = _kind == SourceKind.Forge ? Visibility.Visible : Visibility.Collapsed;
        ErrorText.Text = "";
        if (_kind == SourceKind.Forge) LoadProjects();
        Suggest();
    }

    private void LoadScope()
    {
        try { _scope = ScopeSource.Read(AppPaths.Scope); }
        catch (CheckException ex) { Log.Write("Archivio di Scope non letto", ex); _scope = new(); }
        ScopePanel.Visibility = _scope.Count == 0 ? Visibility.Collapsed : Visibility.Visible;
        var id = (ScopeBox.SelectedItem as ComboBoxItem)?.Tag as int?;
        _filling = true;
        ScopeBox.Items.Clear();
        ScopeBox.Items.Add(new ComboBoxItem { Content = "Nessuna", IsSelected = true });
        foreach (var c in _scope) ScopeBox.Items.Add(new ComboBoxItem { Content = c.Client == "" ? c.Title : $"{c.Client}, {c.Title}", Tag = c.Id, IsSelected = c.Id == id });
        _filling = false;
        Suggest();
    }

    private Consultation? Agreed => (ScopeBox.SelectedItem as ComboBoxItem)?.Tag is int id ? _scope.FirstOrDefault(c => c.Id == id) : null;

    // The consultation of the same client is proposed, until the user chooses one.
    private void Suggest()
    {
        if (_chosen || _scope.Count == 0) return;
        var match = _kind switch
        {
            SourceKind.Online => ScopeSource.Match(_scope, _kind, AddressBox.Text, null),
            SourceKind.Forge => ScopeSource.Match(_scope, _kind, "", ProjectList.SelectedItem is ListBoxItem item ? AutomationProperties.GetName(item) : null),
            _ => null
        };
        _filling = true;
        foreach (ComboBoxItem item in ScopeBox.Items) if (Equals(item.Tag as int?, match?.Id)) item.IsSelected = true;
        _filling = false;
    }

    private void Scope_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (_filling) return;
        _chosen = true;
        // Starting from the client: the address is already in Scope.
        if (_kind == SourceKind.Online && AddressBox.Text.Trim() == "" && Agreed?.Website is { } site) AddressBox.Text = site;
    }

    private void LoadProjects()
    {
        var chosen = (ProjectList.SelectedItem as ListBoxItem)?.Tag as string;
        ProjectList.Items.Clear();
        foreach (var project in ForgeProject.List(AppPaths.Forge))
        {
            var row = new DockPanel { Margin = new Thickness(12, 8, 12, 8) };
            var left = Ui.Label(project.Left == 0 ? "Completato" : Ui.Count(project.Left, "cosa da fare", "cose da fare"), "Muted");
            left.VerticalAlignment = VerticalAlignment.Center;
            DockPanel.SetDock(left, Dock.Right);
            row.Children.Add(left);
            var text = new StackPanel();
            text.Children.Add(Ui.Label(project.Name, "Strong"));
            text.Children.Add(Ui.Label($"{Path.GetFileName(project.Folder)}, {(project.Modules == 0 ? "senza moduli" : Ui.Count(project.Modules, "modulo", "moduli"))}", "Muted"));
            row.Children.Add(text);
            var item = new ListBoxItem { Content = row, Tag = project.Folder, ToolTip = project.Folder };
            AutomationProperties.SetName(item, project.Name);
            ProjectList.Items.Add(item);
            if (project.Folder == chosen) ProjectList.SelectedItem = item;
        }
        if (ProjectList.SelectedItem == null && ProjectList.Items.Count > 0) ProjectList.SelectedIndex = 0;
        var none = ProjectList.Items.Count == 0;
        ProjectList.Visibility = ForgeStart.Visibility = none ? Visibility.Collapsed : Visibility.Visible;
        NoProjects.Visibility = none ? Visibility.Visible : Visibility.Collapsed;
    }

    public void Refresh()
    {
        _chosen = false;
        LoadScope();
        if (_kind == SourceKind.Forge) LoadProjects();
        RecentList.Children.Clear();
        var recent = App.Archive.List();
        RecentPanel.Visibility = recent.Count == 0 ? Visibility.Collapsed : Visibility.Visible;
        foreach (var result in recent.Take(Shown)) RecentList.Children.Add(Row(result));
    }

    private UIElement Row(CheckResult result)
    {
        var grid = new Grid { MinHeight = 24 };
        foreach (var width in new[] { new GridLength(1.3, GridUnitType.Star), new(130), new(150), new(1, GridUnitType.Star) }) grid.ColumnDefinitions.Add(new() { Width = width });
        void Put(TextBlock text, int column) { text.VerticalAlignment = VerticalAlignment.Center; text.TextWrapping = TextWrapping.NoWrap; text.TextTrimming = TextTrimming.CharacterEllipsis; Grid.SetColumn(text, column); grid.Children.Add(text); }
        Put(Ui.Label(result.Name, "Strong"), 0);
        Put(Ui.Label(Names.Of(result.Kind)), 1);
        Put(Ui.Label(When(result.When)), 2);
        var (fix, judge) = (result.Open(Severity.Fix).Count(), result.Open(Severity.Judge).Count());
        var outcome = new TextBlock();
        void Part(string text, string color) { var run = new System.Windows.Documents.Run(text) { FontWeight = FontWeights.SemiBold }; run.SetResourceReference(System.Windows.Documents.TextElement.ForegroundProperty, color); outcome.Inlines.Add(run); }
        if (fix > 0) Part($"{fix} da correggere", "color-danger");
        if (fix > 0 && judge > 0) outcome.Inlines.Add(", ");
        if (judge > 0) Part($"{judge} da valutare", "color-warning");
        if (fix + judge == 0) Part("Tutto a posto", "color-success");
        Put(outcome, 3);

        var open = new Button { Style = Ui.Style("ItemButton"), Padding = new Thickness(10, 9, 10, 9), Content = grid, ToolTip = result.Target };
        AutomationProperties.SetName(open, $"Apri il controllo di {result.Name}, {Names.Of(result.Kind)}");
        open.Click += (_, _) => OpenRequested?.Invoke(result);
        var forget = new Button { Style = Ui.Style("IconButton"), ToolTip = "Togli dall'elenco", VerticalAlignment = VerticalAlignment.Center };
        Ui.SetIcon(forget, Ui.Glyph("close"));
        AutomationProperties.SetName(forget, $"Togli {result.Name} dall'elenco");
        forget.Click += (_, _) =>
        {
            if (MessageBox.Show(Window.GetWindow(this)!, $"Togliere il controllo di \"{result.Name}\"?\n\nSi perdono i risultati e i motivi dei punti ignorati. Il sito non viene toccato.", "ByStemo Check", MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) != MessageBoxResult.Yes) return;
            try { App.Archive.Forget(result); } catch (CheckException ex) { ErrorText.Text = ex.Message; }
            Refresh();
        };
        var line = new DockPanel();
        DockPanel.SetDock(forget, Dock.Right);
        line.Children.Add(forget);
        line.Children.Add(open);
        var border = new Border { BorderThickness = new Thickness(0, 1, 0, 0), Padding = new Thickness(0, 2, 0, 2), Child = line };
        border.SetResourceReference(Border.BorderBrushProperty, "color-border");
        return border;
    }

    public static string When(DateTime when)
    {
        var italian = CultureInfo.GetCultureInfo("it-IT");
        return when.Date == DateTime.Today ? when.ToString("'Oggi,' HH:mm") : when.Date == DateTime.Today.AddDays(-1) ? when.ToString("'Ieri,' HH:mm") : when.ToString(when.Year == DateTime.Today.Year ? "d MMMM" : "d MMM yyyy", italian);
    }

    private void Start_Click(object sender, RoutedEventArgs e) => Start();
    private void Box_KeyDown(object sender, KeyEventArgs e) { if (e.Key == Key.Enter) Start(); }
    private void Project_DoubleClick(object sender, MouseButtonEventArgs e) { if (Ui.Above<ListBoxItem>(e.OriginalSource) != null) Start(); }

    private void Start()
    {
        ErrorText.Text = "";
        var areas = _areas.Where(a => a.Value.IsChecked == true).Select(a => a.Key).ToList();
        var max = App.Settings.MaxPages;
        var whole = WholeRadio.IsChecked == true;
        string? target = null;
        switch (_kind)
        {
            case SourceKind.Online:
                if (Addresses.Parse(AddressBox.Text) == null) ErrorText.Text = "Scrivi un dominio o l'indirizzo di una pagina, per esempio www.esempio.it.";
                else if (whole && !(int.TryParse(MaxBox.Text, out max) && max is >= 1 and <= 500)) ErrorText.Text = "Il numero di pagine va da 1 a 500.";
                else target = AddressBox.Text.Trim();
                break;
            case SourceKind.Folder:
                target = FolderBox.Text.Trim().Trim('"');
                if (!Path.IsPathFullyQualified(target) || !Directory.Exists(target)) (target, ErrorText.Text) = (null, "Scegli una cartella che esiste, con il percorso completo.");
                break;
            default:
                target = (ProjectList.SelectedItem as ListBoxItem)?.Tag as string;
                if (target == null) ErrorText.Text = "Scegli un progetto.";
                break;
        }
        if (target == null) return;
        if (areas.Count == 0) { ErrorText.Text = "Scegli almeno un'area da controllare."; return; }
        Remember();
        App.Settings.Save();
        StartRequested?.Invoke(new(_kind, target, areas, _kind != SourceKind.Online || whole, max, Agreed));
    }

    private void Browse_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new Microsoft.Win32.OpenFolderDialog { Title = _kind == SourceKind.Forge ? "Scegli la cartella del progetto Forge" : "Scegli la cartella del sito" };
        if (_kind == SourceKind.Folder && Path.IsPathFullyQualified(FolderBox.Text) && Directory.Exists(FolderBox.Text)) dialog.InitialDirectory = Path.GetFullPath(FolderBox.Text);
        if (dialog.ShowDialog(Window.GetWindow(this)) == true) Take(dialog.FolderName);
    }

    private void Take(string folder)
    {
        if (_kind != SourceKind.Forge) { Choose(SourceKind.Folder); FolderBox.Text = folder; ErrorText.Text = ""; return; }
        if (!File.Exists(Path.Combine(folder, "forge.json"))) { ErrorText.Text = "Questa cartella non è un progetto creato con Forge: manca forge.json."; return; }
        StartRequested?.Invoke(new(SourceKind.Forge, folder, _areas.Where(a => a.Value.IsChecked == true).Select(a => a.Key).DefaultIfEmpty(Area.Contents).ToList(), Agreed: Agreed));
    }

    private static string? Dropped(DragEventArgs e) => e.Data.GetData(DataFormats.FileDrop) is string[] { Length: 1 } files && Directory.Exists(files[0]) ? files[0] : null;
    private void Panel_DragOver(object sender, DragEventArgs e) { e.Effects = Dropped(e) != null ? DragDropEffects.Link : DragDropEffects.None; e.Handled = true; }
    private void Panel_Drop(object sender, DragEventArgs e) { if (Dropped(e) is { } folder) Take(folder); }
}
