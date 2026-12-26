using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace ByStemo.Check.Core;

/// <summary>The last check of each target, one file each. Ignored points and their reasons live here.</summary>
public class Archive(string folder)
{
    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true };

    private string FileOf(SourceKind kind, string target) => Path.Combine(folder, Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes($"{kind}|{Normal(kind, target)}")))[..24] + ".json");

    private static string Normal(SourceKind kind, string target) => kind == SourceKind.Online && Addresses.Parse(target) is { } uri
        ? $"{Addresses.Host(uri)}:{uri.Port}{Addresses.Id(uri)}" : target.TrimEnd('\\', '/').ToUpperInvariant();

    public CheckResult? Find(SourceKind kind, string target) => Read(FileOf(kind, target));

    public void Save(CheckResult result)
    {
        try
        {
            Directory.CreateDirectory(folder);
            var file = FileOf(result.Kind, result.Target);
            File.WriteAllText(file + ".tmp", JsonSerializer.Serialize(result, Json));
            File.Move(file + ".tmp", file, overwrite: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            throw new CheckException("Il controllo è riuscito, ma non è stato possibile conservarlo.", ex);
        }
    }

    public void Forget(CheckResult result)
    {
        try { File.Delete(FileOf(result.Kind, result.Target)); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { throw new CheckException("Non è stato possibile togliere il controllo.", ex); }
    }

    public List<CheckResult> List()
    {
        try { return Directory.Exists(folder) ? Directory.GetFiles(folder, "*.json").Select(Read).Where(r => r != null).Select(r => r!).OrderByDescending(r => r.When).ToList() : new(); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return new(); }
    }

    private static CheckResult? Read(string file)
    {
        try
        {
            if (!File.Exists(file) || JsonSerializer.Deserialize<CheckResult>(File.ReadAllText(file), Json) is not { } result) return null;
            // Rules may change between versions.
            result.Findings.RemoveAll(f => !RuleBook.Knows(f.Rule));
            result.Resolved.RemoveAll(f => !RuleBook.Knows(f.Rule));
            result.Passed.RemoveAll(r => !RuleBook.Knows(r));
            return result;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException) { return null; }
    }
}
