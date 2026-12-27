using System.IO;
using System.Windows;
using ByStemo.Check.Core;

namespace ByStemo.Check.UI;

public partial class App : Application
{
    public static Settings Settings { get; private set; } = null!;
    public static Archive Archive { get; } = new(Path.Combine(AppPaths.Data, "controlli"));

    public static ModelLibrary Models { get; } = new(AppPaths.Models, Log.Write);

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        DispatcherUnhandledException += (_, args) =>
        {
            Log.Write("Errore non gestito", args.Exception);
            MessageBox.Show("Si è verificato un errore imprevisto. I controlli già fatti sono conservati.\n\n" + args.Exception.Message, "ByStemo Check", MessageBoxButton.OK, MessageBoxImage.Warning);
            args.Handled = true;
        };
        try
        {
            Settings = Settings.Load();
            Skin.Apply(Settings.Palette, Settings.Dark);
            MainWindow = new MainWindow();
            MainWindow.Show();
        }
        catch (Exception ex)
        {
            Log.Write("Avvio non riuscito", ex);
            MessageBox.Show("Check non riesce ad avviarsi.\n\n" + ex.Message, "ByStemo Check", MessageBoxButton.OK, MessageBoxImage.Error);
            Shutdown(1);
        }
    }
}
