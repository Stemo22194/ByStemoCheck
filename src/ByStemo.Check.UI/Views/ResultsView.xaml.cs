using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using ByStemo.Check.Core;
using ByStemo.Check.UI.Browser;
using Path = System.IO.Path;

namespace ByStemo.Check.UI.Views;

public partial class ResultsView : UserControl
{
    private enum Group { Fix, Judge, Passed, Ignored, Resolved, Agreed }
    private const int Tabs = 6;
    private static readonly string[] Reasons = { "È voluto", "Ci pensa il cliente", "Segnalazione sbagliata", "Rimandato" };

    private CheckResult _result = new();
    private FolderSource? _folder;
    private Group _group;
    private string? _page, _selected, _asking;
    private double? _pin;
    private bool _filling;

    /// <summary>Something to be kept, such as an ignored point.</summary>
    public event Action? Changed;

    public ResultsView()
    {
        InitializeComponent();
        Page.Selected += key => Select(key, toggle: false);
        Page.Moved += y => { _pin = y; Join(); };
        SizeChanged += (_, _) => Join();
        Skin.Changed += () => { if (IsVisible) Fill(); };
    }

    public void Show(CheckResult result)
    {
        _result = result;
        (_selected, _asking, _pin) = (null, null, null);
        _group = result.Open(Severity.Fix).Any() || !result.Open(Severity.Judge).Any() ? Group.Fix : Group.Judge;
        _page = result.Pages.FirstOrDefault()?.Id;
        _filling = true;
        ComputerRadio.IsChecked = true;
        AreaBox.Items.Clear();
        AreaBox.Items.Add(new ComboBoxItem { Content = "Tutte le aree" });
        foreach (var area in result.Areas.Order()) AreaBox.Items.Add(new ComboBoxItem { Content = Names.Areas[area], Tag = area });
        AreaBox.SelectedIndex = 0;
        _filling = false;
        Page.Phone = false;
        _folder = null;
        if (result.Kind != SourceKind.Online)
            try { _folder = FolderSource.Open(result.Target, result.Kind == SourceKind.Forge); }
            catch (CheckException ex) { Log.Write("Cartella non più disponibile", ex); }
        Fill();
        ShowPage(false);
        Scroller.ScrollToTop();
    }

    public void Leave() => Page.Forget();
    public void Close() => Page.Close();

    // ---- What is in the list

    private Area? Chosen => (AreaBox.SelectedItem as ComboBoxItem)?.Tag as Area?;
    private IEnumerable<Finding> Of(Group group) => group switch
    {
        Group.Fix => _result.Open(Severity.Fix), Group.Judge => _result.Open(Severity.Judge), Group.Ignored => _result.Set, Group.Resolved => _result.Resolved, _ => Array.Empty<Finding>()
    };

    private void Fill()
    {
        var numbers = _result.Numbered.Select((f, i) => (f.Key, i)).ToDictionary(x => x.Key, x => x.i + 1);
        Counts.Children.Clear();
        Counts.ColumnDefinitions.Clear();
        void Count(Group group, string name, int n, string color)
        {
            var b = new RadioButton { Style = Ui.Style("Count"), GroupName = "Groups", Content = name, Tag = n.ToString(), IsChecked = _group == group };
            b.SetResourceReference(BackgroundProperty, n == 0 ? "color-text" : color);
            AutomationProperties.SetName(b, $"{name}: {n}");
            b.Checked += (_, _) => { _group = group; _selected = _asking = null; Fill(); Scroller.ScrollToTop(); };
            // Room in proportion to the name: equal columns would cut the longest when there are five.
            Counts.ColumnDefinitions.Add(new() { Width = new GridLength(name.Length + 3, GridUnitType.Star) });
            Grid.SetColumn(b, Counts.Children.Count);
            Counts.Children.Add(b);
        }
        Count(Group.Fix, "Da correggere", Of(Group.Fix).Count(), "color-danger");
        Count(Group.Judge, "Da valutare", Of(Group.Judge).Count(), "color-warning");
        Count(Group.Passed, "A posto", _result.Passed.Count, "color-success");
        Count(Group.Ignored, "Ignorati", _result.Set.Count(), "color-text");
        if (_result.Repeated) Count(Group.Resolved, "Risolti", _result.Resolved.Count, "color-success");

        AgreedBar.Visibility = _result.Agreed.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        AgreedRadio.Content = $"Concordato in Scope: {_result.Agreed.Count(a => a.Outcome == AgreedState.Found)} su {_result.Agreed.Count}";
        _filling = true;
        AgreedRadio.IsChecked = _group == Group.Agreed;
        _filling = false;
        var fresh = _result.Findings.Count(f => f.New && !_result.Ignored.ContainsKey(f.Key));
        ChangeText.Text = _result.Repeated ? $"{Ui.Count(_result.Resolved.Count, "risolto", "risolti")}, {Ui.Count(fresh, "nuovo", "nuovi")}" : Home(_result.When);

        List.Children.Clear();
        if (_group == Group.Agreed) foreach (var item in _result.Agreed) List.Children.Add(AgreedItem(item));
        else if (_group == Group.Passed)
        {
            foreach (var rule in _result.Passed.Select(RuleBook.Get).Where(r => Chosen == null || r.Area == Chosen))
                List.Children.Add(new Border { Padding = new Thickness(10, 9, 10, 9), Child = Head("✓", "color-success", rule.Good, Names.Areas[rule.Area]) });
            if (Chosen == null && _result.Notes.Count > 0)
            {
                List.Children.Add(Ui.Label("Da sapere", "Strong", new Thickness(10, 18, 10, 4)));
                foreach (var note in _result.Notes) List.Children.Add(Ui.Label(note, "Muted", new Thickness(10, 3, 10, 3)));
            }
        }
        else foreach (var finding in Of(_group).Where(f => Chosen == null || f.Info.Area == Chosen)) List.Children.Add(Item(finding, numbers.GetValueOrDefault(finding.Key)));

        if (List.Children.Count == 0)
            List.Children.Add(Ui.Label(_group switch
            {
                Group.Fix => "Niente da correggere.", Group.Judge => "Niente da valutare.", Group.Resolved => "Nessun punto risolto dal controllo precedente.",
                Group.Ignored => "Nessun punto ignorato. Per ignorarne uno si sceglie un motivo, che resta anche nei controlli successivi.", _ => "Nessun controllo superato."
            }, "Muted", new Thickness(10, 18, 10, 0)));

        FillPages();
        _ = Page.SetMarks(Marks(numbers), _selected, false);
        Dispatcher.BeginInvoke(Join, System.Windows.Threading.DispatcherPriority.Loaded);
    }

    private void Agreed_Checked(object sender, RoutedEventArgs e)
    {
        if (_filling) return;
        (_group, _selected, _asking) = (Group.Agreed, null, null);
        Fill();
        Scroller.ScrollToTop();
    }

    private UIElement AgreedItem(Agreed a)
    {
        var (mark, color, text) = a.Outcome switch { AgreedState.Found => ("✓", "color-success", "Presente"), AgreedState.Missing => ("✕", "color-danger", "Manca"), _ => ("?", "color-warning", "Da confermare") };
        var all = new StackPanel();
        all.Children.Add(Head(mark, color, a.Name, $"{text}, {a.Priority.ToLowerInvariant()}"));
        all.Children.Add(Ui.Label(a.ByUser != null ? "Lo hai confermato tu." : a.Why, null, new Thickness(30, 3, 0, 0)));
        var actions = new WrapPanel { Margin = new Thickness(30, 6, 0, 0) };
        void Say(string label, bool? value)
        {
            var b = new Button { Content = label, Height = 28, Padding = new Thickness(10, 0, 10, 0), Margin = new Thickness(0, 0, 6, 0) };
            AutomationProperties.SetName(b, $"{label}: {a.Name}");
            b.Click += (_, _) => { a.ByUser = value; Changed?.Invoke(); Fill(); };
            actions.Children.Add(b);
        }
        // Only the answers that would change something.
        if (a.ByUser != null) Say("Torna al risultato di Check", null);
        else
        {
            if (a.State != AgreedState.Found) Say("C'è", true);
            if (a.State != AgreedState.Missing) Say("Manca", false);
        }
        if (a.Page != null && a.Page != _page && _result.Pages.Any(p => p.Id == a.Page))
        {
            var go = new Button { Content = "Mostra la pagina", Height = 28, Padding = new Thickness(10, 0, 10, 0) };
            go.Click += (_, _) => Go(a.Page);
            actions.Children.Add(go);
        }
        all.Children.Add(actions);
        return new Border { Padding = new Thickness(10, 9, 10, 9), Child = all };
    }

    private static string Home(DateTime when) => "Controllo: " + HomeView.When(when).ToLowerInvariant();

    private static Grid Head(string mark, string color, string title, string below, bool fresh = false)
    {
        var grid = new Grid();
        grid.ColumnDefinitions.Add(new() { Width = new GridLength(30) });
        grid.ColumnDefinitions.Add(new());
        var number = new TextBlock { Text = mark, FontWeight = FontWeights.Bold, FontSize = 14, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 0, 6, 0) };
        number.SetResourceReference(TextBlock.ForegroundProperty, color);
        grid.Children.Add(number);
        var text = new StackPanel();
        text.Children.Add(Ui.Label(title, "Strong"));
        var small = new TextBlock { FontSize = 12, TextWrapping = TextWrapping.Wrap, Style = Ui.Style("Muted"), Margin = new Thickness(0, 1, 0, 0) };
        if (fresh)
        {
            var run = new Run("Nuovo") { FontWeight = FontWeights.SemiBold };
            run.SetResourceReference(TextElement.ForegroundProperty, "color-link");
            small.Inlines.Add(run);
            small.Inlines.Add(", ");
        }
        small.Inlines.Add(below);
        text.Children.Add(small);
        Grid.SetColumn(text, 1);
        grid.Children.Add(text);
        return grid;
    }

    private string Label(string page) => _result.Pages.FirstOrDefault(p => p.Id == page)?.Label ?? page;

    private string Pages(Finding f)
    {
        var pages = f.Places.Select(p => p.Page).Distinct().ToList();
        if (pages.Count == 0 || pages.All(p => p == "")) return "Tutto il sito";
        if (pages.Count == _result.Pages.Count && pages.Count > 1) return "Tutte le pagine";
        return pages.Count <= 2 ? string.Join(" e ", pages.Select(Label)) : $"{Label(pages[0])} e altre {pages.Count - 1} pagine";
    }

    private UIElement Item(Finding f, int number)
    {
        var chosen = f.Key == _selected;
        var (mark, color) = _group switch { Group.Resolved => ("✓", "color-success"), Group.Ignored => ("–", "color-text-muted"), _ => (number.ToString(), f.Info.Severity == Severity.Fix ? "color-danger" : "color-warning") };
        var area = f.Info.Area == Area.Search ? Names.Areas[f.Info.Area] : Names.Areas[f.Info.Area].ToLowerInvariant();
        var head = new Button { Style = Ui.Style("ItemButton"), Padding = new Thickness(10, 9, 10, 9), Tag = f.Key, Content = Head(mark, color, f.Info.Title, $"{Pages(f)}{(f.PhoneOnly ? ", solo telefono" : "")}, {area}", f.New && _group != Group.Resolved) };
        AutomationProperties.SetName(head, $"{(number > 0 ? number + ", " : "")}{f.Info.Title}");
        head.Click += (_, _) => Select(f.Key);
        var all = new StackPanel();
        all.Children.Add(head);
        if (chosen) all.Children.Add(Details(f));
        var box = new Border { CornerRadius = new CornerRadius(7), Child = all, Tag = f.Key };
        if (chosen) box.SetResourceReference(Border.BackgroundProperty, "color-panel");
        return box;
    }

    private UIElement Details(Finding f)
    {
        var panel = new StackPanel { Margin = new Thickness(40, 4, 12, 14) };
        panel.Children.Add(Ui.Label(f.Why));
        if (_group == Group.Resolved) return panel;
        if (_group != Group.Ignored)
        {
            panel.Children.Add(Ui.Label("Come si sistema", "Strong", new Thickness(0, 9, 0, 1)));
            panel.Children.Add(Ui.Label(f.Advice ?? f.Info.Advice));
        }
        else panel.Children.Add(Ui.Label("Motivo: " + _result.Ignored[f.Key], "Strong", new Thickness(0, 9, 0, 0)));

        // The places of the page shown come first: they are the ones that can be seen.
        var places = f.Places.OrderBy(p => p.Page == _page ? 0 : 1).ToList();
        foreach (var place in places.Take(5)) panel.Children.Add(PlaceBox(place));
        if (places.Count > 5) panel.Children.Add(Ui.Label($"E altri {places.Count - 5} punti, elencati nel rapporto per te.", "Muted", new Thickness(0, 6, 0, 0)));

        var actions = new WrapPanel { Margin = new Thickness(0, 10, 0, 0) };
        Button Action(string text, Action act, string? style = null)
        {
            var b = new Button { Content = text, Height = 30, Margin = new Thickness(0, 0, 8, 6) };
            if (style != null) b.Style = Ui.Style(style);
            b.Click += (_, _) => act();
            actions.Children.Add(b);
            return b;
        }
        if (_group == Group.Ignored) Action("Rimetti tra i risultati", () => { _result.Ignored.Remove(f.Key); _selected = null; Changed?.Invoke(); Fill(); });
        else if (_asking == f.Key)
        {
            panel.Children.Add(Ui.Label("Perché lo ignori?", "Strong", new Thickness(0, 12, 0, 4)));
            var reasons = new ComboBox { ItemsSource = Reasons, SelectedIndex = 0 };
            AutomationProperties.SetName(reasons, "Motivo");
            panel.Children.Add(reasons);
            Action("Ignora", () => { _result.Ignored[f.Key] = (string)reasons.SelectedItem; _selected = _asking = null; Changed?.Invoke(); Fill(); }, "PrimaryButton");
            Action("Annulla", () => { _asking = null; Fill(); });
            reasons.Loaded += (_, _) => reasons.Focus();
        }
        else
        {
            if (Opening(places) is { } open) Action(open.Text, open.Act);
            if (_result.Kind == SourceKind.Forge) Action("Apri in Forge", () => ForgeProgram.Open(Window.GetWindow(this)!, _result.Target));
            Action("Ignora", () => { _asking = f.Key; Fill(); });
        }
        panel.Children.Add(actions);
        return panel;
    }

    private UIElement PlaceBox(Place place)
    {
        var text = new TextBox { Text = Report.Position(_result, place), IsReadOnly = true, TextWrapping = TextWrapping.Wrap, FontSize = 12, Padding = new Thickness(7, 5, 7, 5), MinHeight = 0, BorderThickness = new Thickness(0), FontFamily = (FontFamily)FindResource("font-code") };
        AutomationProperties.SetName(text, "Posizione");
        return new Border { Margin = new Thickness(0, 8, 0, 0), Child = text };
    }

    // ---- Opening the real thing

    private static readonly string? Editor = new[] { Environment.SpecialFolder.LocalApplicationData, Environment.SpecialFolder.ProgramFiles }
        .Select((f, i) => Path.Combine(Environment.GetFolderPath(f), i == 0 ? "Programs" : "", "Microsoft VS Code", "Code.exe")).FirstOrDefault(File.Exists);

    private (string Text, Action Act)? Opening(List<Place> places)
    {
        if (_result.Kind == SourceKind.Online)
            return (_result.Pages.FirstOrDefault(p => p.Id == places.FirstOrDefault()?.Page) ?? _result.Pages.FirstOrDefault()) is { } page && Addresses.Parse(page.Url) is { } uri ? ("Apri la pagina", () => Start(new(uri.AbsoluteUri) { UseShellExecute = true })) : null;
        if (places.FirstOrDefault(p => p.File != null) is not { File: { } file } place) return null;
        var path = Path.GetFullPath(Path.Combine(_result.Target, file));
        if (!path.StartsWith(Path.GetFullPath(_result.Target), StringComparison.OrdinalIgnoreCase) || !File.Exists(path)) return null;
        return Editor != null ? ("Apri il file", () => Start(new(Editor) { ArgumentList = { "-g", $"{path}:{Math.Max(1, place.Line)}" } })) : ("Mostra il file", () => Ui.ShowInFolder(path));
    }

    private void Start(ProcessStartInfo what)
    {
        try { Process.Start(what)?.Dispose(); }
        catch (Exception ex)
        {
            Log.Write("Apertura non riuscita", ex);
            MessageBox.Show(Window.GetWindow(this)!, "Windows non è riuscito ad aprirlo.", "ByStemo Check", MessageBoxButton.OK, MessageBoxImage.Information);
        }
    }

    // ---- Pages

    private void FillPages()
    {
        PageTabs.Children.Clear();
        var count = _result.Numbered.SelectMany(f => f.Places.Select(p => (p.Page, f.Key, Fix: f.Info.Severity == Severity.Fix))).Distinct().ToLookup(x => x.Page);
        if (_result.Pages.Count > Tabs)
        {
            var box = new ComboBox { Width = 270 };
            AutomationProperties.SetName(box, "Pagina");
            foreach (var page in _result.Pages) box.Items.Add(new ComboBoxItem { Content = count[page.Id].Count() is > 0 and var n ? $"{page.Label} ({n})" : page.Label, Tag = page.Id, ToolTip = page.Id, IsSelected = page.Id == _page });
            box.SelectionChanged += (_, _) => { if ((box.SelectedItem as ComboBoxItem)?.Tag is string id) Go(id); };
            PageTabs.Children.Add(box);
            return;
        }
        foreach (var page in _result.Pages)
        {
            var text = new TextBlock();
            text.Inlines.Add(page.Label);
            if (count[page.Id].Count() is > 0 and var n)
            {
                var run = new Run(" " + n) { FontWeight = FontWeights.SemiBold };
                run.SetResourceReference(TextElement.ForegroundProperty, count[page.Id].Any(x => x.Fix) ? "color-danger" : "color-warning");
                text.Inlines.Add(run);
            }
            var tab = new RadioButton { Style = Ui.Style("Segment"), GroupName = "Pages", Content = text, ToolTip = page.Id, IsChecked = page.Id == _page };
            AutomationProperties.SetName(tab, page.Label);
            tab.Checked += (_, _) => Go(page.Id);
            PageTabs.Children.Add(tab);
        }
    }

    private void Go(string page)
    {
        if (page == _page) return;
        (_page, _selected, _asking) = (page, null, null);
        Fill();
        ShowPage(false);
    }

    private void ShowPage(bool move)
    {
        if (_result.Pages.FirstOrDefault(p => p.Id == _page) is not { } page) return;
        _ = Page.ShowAsync(page.Url, _folder);
        _ = Page.SetMarks(Marks(null), _selected, move);
    }

    private List<Mark> Marks(Dictionary<string, int>? numbers)
    {
        numbers ??= _result.Numbered.Select((f, i) => (f.Key, i)).ToDictionary(x => x.Key, x => x.i + 1);
        var marks = new List<Mark>();
        foreach (var f in _result.Numbered)
            // One number for each problem, on the first place that can be seen.
            if (f.Places.FirstOrDefault(p => p.Page == _page && p.At != null && (PhoneRadio.IsChecked == true || !p.PhoneOnly)) is { At: { } at })
                marks.Add(new(f.Key, numbers[f.Key], f.Info.Severity == Severity.Fix, at, f.Info.Title));
        return marks;
    }

    private void Device_Checked(object sender, RoutedEventArgs e)
    {
        if (_filling || Page == null) return;
        Page.Phone = PhoneRadio.IsChecked == true;
        _ = Page.SetMarks(Marks(null), _selected, true);
    }

    private void Area_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (_filling) return;
        _selected = _asking = null;
        if (_group == Group.Agreed) _group = Group.Fix;
        Fill();
    }

    // ---- Choosing a point, from the list or from the page

    private void Select(string key, bool toggle = true)
    {
        _asking = null;
        if (_selected == key && toggle) { _selected = null; Fill(); return; }
        _selected = key;
        var open = _result.Numbered.FirstOrDefault(f => f.Key == key);
        if (open != null)
        {
            _group = open.Info.Severity == Severity.Fix ? Group.Fix : Group.Judge;
            if (Chosen != null && Chosen != open.Info.Area) { _filling = true; AreaBox.SelectedIndex = 0; _filling = false; }
            var here = open.Places.Where(p => p.Page == _page).ToList();
            if (here.Count == 0 && open.Places.FirstOrDefault(p => p.Page != "") is { } first) { _page = first.Page; here = open.Places.Where(p => p.Page == _page).ToList(); }
            if (here.Count > 0 && here.All(p => p.PhoneOnly) && PhoneRadio.IsChecked != true)
            {
                _filling = true;
                PhoneRadio.IsChecked = true;
                _filling = false;
                Page.Phone = true;
            }
        }
        Fill();
        ShowPage(true);
        Dispatcher.BeginInvoke(() =>
        {
            if (List.Children.OfType<Border>().FirstOrDefault(b => key.Equals(b.Tag)) is not { } box) return;
            box.BringIntoView();
            if (toggle) ((StackPanel)box.Child).Children[0].Focus();
            Join();
        }, System.Windows.Threading.DispatcherPriority.Loaded);
    }

    private void List_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key is not (Key.Down or Key.Up) || Ui.Above<Button>(e.OriginalSource) is not { Tag: string key }) return;
        var keys = List.Children.OfType<Border>().Select(b => b.Tag as string).Where(k => k != null).ToList();
        var next = keys.IndexOf(key) + (e.Key == Key.Down ? 1 : -1);
        if (next < 0 || next >= keys.Count) return;
        e.Handled = true;
        _selected = null;
        Select(keys[next]!);
    }

    // ---- The line from the page to the list

    private void List_Scrolled(object sender, ScrollChangedEventArgs e) => Join();

    private void Join()
    {
        Gutter.Children.Clear();
        if (_pin is not { } y || _selected == null || !IsVisible || List.Children.OfType<Border>().FirstOrDefault(b => _selected.Equals(b.Tag)) is not { } box) return;
        var from = Page.TranslatePoint(new Point(Page.Edge, y), Gutter);
        var to = box.TranslatePoint(new Point(0, 19), Gutter);
        var top = Scroller.TranslatePoint(new Point(0, 0), Gutter).Y;
        if (to.Y < top || to.Y > top + Scroller.ActualHeight) return;
        // Beside a phone there is no page to cross: the line starts from its edge.
        Gutter.ClipToBounds = Page.Edge >= Page.ActualWidth;
        var line = new Polyline { StrokeThickness = 1.5, StrokeLineJoin = PenLineJoin.Round, Points = { new(from.X, from.Y), new(12, from.Y), new(12, to.Y), new(Gutter.ActualWidth, to.Y) } };
        line.SetResourceReference(Shape.StrokeProperty, "color-text");
        Gutter.Children.Add(line);
    }
}
