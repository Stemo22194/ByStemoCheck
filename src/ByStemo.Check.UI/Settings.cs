using System.IO;
using System.Text.Json;

namespace ByStemo.Check.UI;

public static class AppPaths
{
    private static readonly string? Moved = Environment.GetEnvironmentVariable("BYSTEMO_CHECK_DATA") is { Length: > 0 } folder ? Path.GetFullPath(folder) : null;
    private static string Under(Environment.SpecialFolder root, string name) => Path.Combine(Environment.GetFolderPath(root), "ByStemo", name);

    /// <summary>BYSTEMO_CHECK_DATA moves everything elsewhere, for tests.</summary>
    public static string Data { get; } = Moved ?? Under(Environment.SpecialFolder.ApplicationData, "Check");
    /// <summary>Browser files are bulky and disposable, so they stay out of the roaming folder.</summary>
    public static string Cache { get; } = Moved != null ? Path.Combine(Moved, "cache") : Under(Environment.SpecialFolder.LocalApplicationData, "Check");
    public static string Documents { get; } = Moved != null ? Path.Combine(Moved, "documenti") : Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
    /// <summary>The document models, shared with Scope.</summary>
    public static string Models { get; } = Moved != null ? Path.Combine(Moved, "Modelli") : Under(Environment.SpecialFolder.ApplicationData, "Modelli");
    /// <summary>The archive of Scope. Only read.</summary>
    public static string Scope { get; } = Path.Combine(Environment.GetEnvironmentVariable("BYSTEMO_SCOPE_DATA") is { Length: > 0 } scope ? scope : Under(Environment.SpecialFolder.ApplicationData, "Scope"), "data.db");
    /// <summary>Where Forge keeps its list of projects. Only read.</summary>
    public static string Forge { get; } = Environment.GetEnvironmentVariable("BYSTEMO_FORGE_DATA") is { Length: > 0 } forge ? forge : Under(Environment.SpecialFolder.ApplicationData, "Forge");
}

public static class Log
{
    private static readonly object Gate = new();

    public static void Write(string message, Exception? ex = null)
    {
        try
        {
            lock (Gate)
            {
                Directory.CreateDirectory(AppPaths.Data);
                var file = Path.Combine(AppPaths.Data, "check.log");
                if (File.Exists(file) && new FileInfo(file).Length > 1_000_000) File.Move(file, file + ".old", overwrite: true);
                File.AppendAllText(file, $"{DateTime.Now:yyyy-MM-dd HH:mm:ss} {message}{(ex == null ? "" : Environment.NewLine + ex)}{Environment.NewLine}");
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }
}

public class Settings
{
    public string Palette { get; set; } = "dynamic";
    public bool Dark { get; set; }
    public string Company { get; set; } = "";
    public string Contacts { get; set; } = "";
    public string? Logo { get; set; }
    /// <summary>Id of the document model. Null in settings written before models existed.</summary>
    public string? DocumentModel { get; set; }
    public string ReportPalette { get; set; } = "dynamic";
    public string? ForgeProgram { get; set; }
    public string Reports { get; set; } = Path.Combine(AppPaths.Documents, "ByStemo Check", "Rapporti");
    public string Address { get; set; } = "";
    public string Folder { get; set; } = "";
    public int MaxPages { get; set; } = 40;
    public double Width { get; set; } = 1360;
    public double Height { get; set; } = 860;
    public bool Maximized { get; set; }

    public byte[]? ReadLogo()
    {
        if (string.IsNullOrEmpty(Logo)) return null;
        try { return File.ReadAllBytes(Logo); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { Log.Write("Logo non leggibile", ex); return null; }
    }

    private static string FilePath => Path.Combine(AppPaths.Data, "impostazioni.json");

    public static Settings Load()
    {
        try
        {
            if (File.Exists(FilePath) && JsonSerializer.Deserialize<Settings>(File.ReadAllText(FilePath)) is { } read)
            {
                // Before models existed the report was always that of By Stemo.
                read.DocumentModel ??= Core.ModelLibrary.FirstChoice(read.Company);
                return read;
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException) { Log.Write("Impostazioni non leggibili: uso i valori iniziali", ex); }
        return new();
    }

    // Written aside first, so an interruption cannot leave half a file.
    public void Save()
    {
        try
        {
            Directory.CreateDirectory(AppPaths.Data);
            File.WriteAllText(FilePath + ".tmp", JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true }));
            File.Move(FilePath + ".tmp", FilePath, overwrite: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { Log.Write("Impostazioni non salvate", ex); }
    }
}
