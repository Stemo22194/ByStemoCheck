using System.Globalization;
using System.Text.Json;
using Microsoft.Data.Sqlite;

namespace ByStemo.Check.Core;

public record ScopeFeature(string Name, string Priority);
public record Consultation(int Id, string Title, string Client, string Type, string? Website, DateTime Updated, IReadOnlyList<ScopeFeature> Features);
/// <summary>The model is an id of the library that the two programs share. Null when that Scope has none.</summary>
public record CompanyData(string Name, string Contacts, string? Logo, string? Model = null);

/// <summary>Reads the archive of ByStemo Scope. It is opened read only: Check never writes there.</summary>
public static class ScopeSource
{
    private static readonly Dictionary<string, string> Priorities = new(StringComparer.OrdinalIgnoreCase) { ["Must"] = "Essenziale", ["Should"] = "Importante", ["Could"] = "Opzionale" };

    /// <summary>Latest first. Empty when Scope is not there: it is not an error, only a program not used.</summary>
    public static List<Consultation> Read(string file) => Query(file, new List<Consultation>(), conn =>
    {
        var features = new Dictionary<long, List<ScopeFeature>>();
        // What was put off with the client was not agreed.
        using (var rows = Rows(conn, @"SELECT pf.ProjectId, f.Name, pf.Priority FROM ProjectFeatures pf JOIN Features f ON f.Id = pf.FeatureId
                WHERE lower(pf.Priority) <> 'wont' ORDER BY CASE lower(pf.Priority) WHEN 'must' THEN 0 WHEN 'should' THEN 1 ELSE 2 END, f.SortOrder, f.Name"))
            while (rows.Read())
            {
                if (!features.TryGetValue(rows.GetInt64(0), out var list)) features[rows.GetInt64(0)] = list = new();
                if (list.All(f => f.Name != Text(rows, 1))) list.Add(new(Text(rows, 1), Priorities.GetValueOrDefault(Text(rows, 2), Text(rows, 2))));
            }
        var found = new List<Consultation>();
        using var projects = Rows(conn, "SELECT p.Id, p.Title, c.CompanyName, p.ProjectType, c.WebsiteUrl, p.UpdatedAt FROM Projects p LEFT JOIN Clients c ON c.Id = p.ClientId ORDER BY p.UpdatedAt DESC, p.Id DESC");
        while (projects.Read())
            found.Add(new(projects.GetInt32(0), Text(projects, 1), Text(projects, 2), Text(projects, 3), Text(projects, 4).Trim() is { Length: > 0 } site ? site : null,
                DateTime.TryParse(Text(projects, 5), CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var date) ? date : default, features.GetValueOrDefault(projects.GetInt64(0)) ?? new()));
        return found;
    });

    /// <summary>Name, contacts and logo written in Scope. The other settings, such as the mail key, are not looked at.</summary>
    public static CompanyData? Company(string file) => Query<CompanyData?>(file, null, conn =>
    {
        using var rows = Rows(conn, "SELECT Value FROM Settings WHERE Key = 'AppSettings'");
        if (!rows.Read()) return null;
        using var json = JsonDocument.Parse(Text(rows, 0));
        string Of(string name) => json.RootElement.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString()!.Trim() : "";
        var vat = Of("CompanyVat");
        var contacts = new[] { Of("CompanyAddress"), vat == "" ? "" : "P. IVA " + vat, Of("CompanyEmail"), Of("CompanyPhone"), Of("CompanyWebsite") }.Where(x => x != "");
        return new(Of("CompanyName"), string.Join(", ", contacts), Of("CompanyLogoPath") is { Length: > 0 } logo && File.Exists(logo) ? logo : null, Of("DocumentModel") is { Length: > 0 } model ? model : null);
    });

    /// <summary>The consultation of the same client, when there is no doubt.</summary>
    public static Consultation? Match(IEnumerable<Consultation> all, SourceKind kind, string target, string? name)
    {
        var list = all.ToList();
        if (kind == SourceKind.Online)
            return Addresses.Parse(target) is { } site ? list.FirstOrDefault(c => c.Website != null && Addresses.Parse(c.Website) is { } w && Addresses.SameSite(w, site)) : null;
        return string.IsNullOrWhiteSpace(name) ? null : list.FirstOrDefault(c => c.Client.Trim().Equals(name.Trim(), StringComparison.OrdinalIgnoreCase));
    }

    private static T Query<T>(string file, T none, Func<SqliteConnection, T> read)
    {
        if (!File.Exists(file)) return none;
        try
        {
            using var conn = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = file, Mode = SqliteOpenMode.ReadOnly, Pooling = false }.ToString());
            conn.Open();
            return read(conn);
        }
        catch (Exception ex) when (ex is SqliteException or JsonException)
        {
            throw new CheckException("L'archivio di ByStemo Scope non è leggibile. Apri Scope una volta, così lo aggiorna, e riprova.", ex);
        }
    }

    private static SqliteDataReader Rows(SqliteConnection conn, string sql)
    {
        // Not disposed here: that would close the reader too. The connection takes care of it.
        var command = conn.CreateCommand();
        command.CommandText = sql;
        return command.ExecuteReader();
    }

    private static string Text(SqliteDataReader row, int column) => row.IsDBNull(column) ? "" : row.GetString(column);
}
