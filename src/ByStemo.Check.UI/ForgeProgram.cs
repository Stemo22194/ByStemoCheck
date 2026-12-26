using System.Diagnostics;
using System.IO;
using System.Windows;

namespace ByStemo.Check.UI;

/// <summary>Opens a project in ByStemo Forge.</summary>
public static class ForgeProgram
{
    private static string? Find() => new[] { App.Settings.ForgeProgram, Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", "ByStemo Forge", "ByStemo.Forge.exe") }.FirstOrDefault(File.Exists);

    public static void Open(Window owner, string project)
    {
        // Two windows of Forge would write the same draft.
        if (Process.GetProcessesByName("ByStemo.Forge").Length > 0)
        {
            MessageBox.Show(owner, "Forge è già aperto. Trovi il progetto nella sua Home, tra quelli recenti.", "ByStemo Check", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }
        if (Find() is not { } program)
        {
            var dialog = new Microsoft.Win32.OpenFileDialog { Title = "Dov'è ByStemo.Forge.exe?", Filter = "ByStemo Forge|ByStemo.Forge.exe" };
            if (dialog.ShowDialog(owner) != true) return;
            App.Settings.ForgeProgram = program = dialog.FileName;
            App.Settings.Save();
        }
        try { Process.Start(new ProcessStartInfo(program) { ArgumentList = { project } })?.Dispose(); }
        catch (Exception ex)
        {
            Log.Write("Forge non avviato", ex);
            MessageBox.Show(owner, "Forge non si è avviato.", "ByStemo Check", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }
}
