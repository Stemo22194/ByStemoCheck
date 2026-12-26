using System.Windows;
using System.Windows.Controls;
using ByStemo.Check.Core;
using ByStemo.Check.UI.Browser;

namespace ByStemo.Check.UI.Views;

public partial class RunView : UserControl
{
    private double _share;
    public event Action? StopRequested;
    /// <summary>With a kind, the home opens on it.</summary>
    public event Action<SourceKind?>? HomeRequested;

    public RunView()
    {
        InitializeComponent();
        SizeChanged += (_, _) => Fill();
    }

    public void Start(bool again)
    {
        (RunPanel.Visibility, FailPanel.Visibility) = (Visibility.Visible, Visibility.Collapsed);
        TitleText.Text = again ? "Ricontrollo in corso" : "Controllo in corso";
        NowText.Text = "";
        DoneList.Children.Clear();
        _share = 0;
        Fill();
    }

    public void Update(Progress p)
    {
        NowText.Text = p.Now;
        // More pages may turn up on the way: the bar waits rather than going back.
        _share = Math.Max(_share, (double)p.Step / Math.Max(1, p.Steps));
        Fill();
        if (p.Done == null) return;
        var row = new DockPanel { Margin = new Thickness(0, 5, 0, 5) };
        var ok = new Icon { Width = 16, Height = 16, Data = Ui.Glyph("check"), Margin = new Thickness(0, 0, 8, 0) };
        ok.SetResourceReference(Icon.ForegroundProperty, "color-success");
        row.Children.Add(ok);
        row.Children.Add(Ui.Label(p.Done));
        DoneList.Children.Add(row);
        Scroller.ScrollToEnd();
    }

    private void Fill() => Bar.Width = Math.Max(0, ((FrameworkElement)Bar.Parent).ActualWidth * Math.Min(1, _share));

    public void Fail(string title, string text, string? hint, bool offerFolder)
    {
        (RunPanel.Visibility, FailPanel.Visibility) = (Visibility.Collapsed, Visibility.Visible);
        (FailTitle.Text, FailText.Text, FailHint.Text) = (title, text, hint ?? "");
        FailHint.Visibility = hint == null ? Visibility.Collapsed : Visibility.Visible;
        FolderButton.Visibility = offerFolder ? Visibility.Visible : Visibility.Collapsed;
    }

    private void Stop_Click(object sender, RoutedEventArgs e) => StopRequested?.Invoke();
    private void Home_Click(object sender, RoutedEventArgs e) => HomeRequested?.Invoke(null);
    private void Folder_Click(object sender, RoutedEventArgs e) => HomeRequested?.Invoke(SourceKind.Folder);
}
