using System.Globalization;
using System.Text.RegularExpressions;

namespace ByStemo.Check.Core;

/// <summary>Turns what was seen into findings. It opens nothing, so it can be tried without a browser.</summary>
public class Analyzer
{
    public const long HeavyImage = 500 * 1024;
    private const double SlowMs = 4000;

    private readonly SiteFacts _site;
    private readonly HashSet<Area> _areas;
    private readonly HashSet<string> _looked = new();
    private readonly double _smallest;
    private readonly Dictionary<string, Finding> _found = new();

    private Analyzer(SiteFacts site, IEnumerable<Area> areas) => (_site, _areas, _smallest) = (site, areas.ToHashSet(), site.Pages.SelectMany(p => p.Phone.Small).Select(s => s.Size).DefaultIfEmpty().Min());

    public static CheckResult Run(SiteFacts site, IReadOnlyCollection<Area> areas, DateTime when)
    {
        var a = new Analyzer(site, areas);
        foreach (var page in site.Pages) a.Page(page);
        a.Site();
        var fired = a._found.Values.Select(f => f.Rule).ToHashSet();
        var order = RuleBook.All.Select((r, i) => (r.Id, i)).ToDictionary(x => x.Id, x => x.i);
        var result = new CheckResult
        {
            Kind = site.Kind, When = when, Areas = areas.ToList(), Notes = site.Notes.ToList(),
            Pages = site.Pages.Select(p => new PageRef(p.Id, p.Label, p.Url)).ToList(),
            Findings = a._found.Values.OrderBy(f => f.Info.Severity).ThenBy(f => order[f.Rule]).ToList(),
            Passed = RuleBook.All.Where(r => a._looked.Contains(r.Id) && !fired.Contains(r.Id) && r.Good != "").Select(r => r.Id).ToList()
        };
        // A wrong number and a missing one are the same subject: only one of the two can be fine.
        if (fired.Contains("piva-errata")) result.Passed.Remove("piva");
        var covered = site.Pages.Sum(p => p.Desktop.Covered);
        if (covered > 0 && areas.Contains(Area.Look))
            result.Notes.Add(covered == 1 ? "Un testo sta sopra una foto o una sfumatura: la leggibilità va guardata a occhio." : $"{covered} testi stanno sopra foto o sfumature: la leggibilità va guardata a occhio.");
        return result;
    }

    private void Look(string rule) { if (_areas.Contains(RuleBook.Get(rule).Area)) _looked.Add(rule); }

    /// <param name="subject">What tells this problem from others of the same kind. The page is not part of it: a link broken in every page is one problem.</param>
    private void Add(string rule, string subject, string why, Place place, string? advice = null)
    {
        if (!_areas.Contains(RuleBook.Get(rule).Area)) return;
        Look(rule);
        var key = $"{rule}|{subject}";
        if (!_found.TryGetValue(key, out var finding)) _found[key] = finding = new Finding { Rule = rule, Key = key, Why = why, Advice = advice };
        var same = finding.Places.FindIndex(p => p.Page == place.Page && p.At == place.At);
        if (same < 0) finding.Places.Add(place);
        else if (finding.Places[same].PhoneOnly && !place.PhoneOnly) finding.Places[same] = place;
    }

    private Place At(PageVisit page, string? at, string detail, bool phone = false, params string?[] find)
        => new(page.Id, at, phone, Short(detail, 300), _site.Folder != null ? page.Id : null, _site.Folder?.LineOf(page.Id, find.Length > 0 ? find : new[] { detail }) ?? 0);

    private static string Short(string text, int max = 60)
    {
        text = Regex.Replace(text, @"\s+", " ").Trim();
        return text.Length <= max ? text : text[..(max - 1)].TrimEnd() + "…";
    }

    private static string N(double value, string format = "0.#") => value.ToString(format, CultureInfo.GetCultureInfo("it-IT"));

    // ---- One page

    private void Page(PageVisit page)
    {
        var (pc, tel) = (page.Desktop, page.Phone);
        var uri = new Uri(page.Url);
        foreach (var rule in new[] { "segnaposto", "numero", "immagine", "file", "link-vuoto", "ancora", "form", "script", "schermo", "viewport", "contrasto", "piccolo", "alt", "titolo", "sociale", "lingua", "descrizione", "nascosta", "icona", "consenso", "esterni" }) Look(rule);

        foreach (var (mark, phone) in pc.Marks.Select(m => (m, false)).Concat(tel.Marks.Select(m => (m, true))))
            Add("segnaposto", mark.Text.ToLowerInvariant(), $"Chi visita il sito trova \"{Short(mark.Text)}\".", At(page, mark.At, mark.Text, phone));

        foreach (var link in pc.Links.Where(l => l.Raw.StartsWith("tel:", StringComparison.OrdinalIgnoreCase)))
            if (Phones.In(link.Text) is { } shown && Phones.Clean(Uri.UnescapeDataString(link.Raw[4..])) is { Length: > 5 } called && shown != called)
                Add("numero", shown + ">" + called, $"C'è scritto {Short(link.Text)}, ma il link chiama {link.Raw[4..]}.", At(page, link.At, $"href=\"{link.Raw}\"", false, link.Raw));

        var broken = new HashSet<string>();
        foreach (var (image, phone) in pc.Images.Select(i => (i, false)).Concat(tel.Images.Select(i => (i, true))).Where(x => x.i.Broken))
        {
            broken.Add(image.Url);
            Add("immagine", image.Url, "A questo indirizzo non c'è un'immagine leggibile, e la pagina mostra uno spazio vuoto.", At(page, image.At, image.Raw, phone));
        }
        foreach (var file in page.Resources.Where(r => r.Status >= 400 && r.Type is "Stylesheet" or "Script" or "Font" or "Image").Select(r => r.Url).Concat(pc.Failed).Distinct())
            if (!broken.Contains(file) && Uri.TryCreate(file, UriKind.Absolute, out var missing) && !missing.AbsolutePath.EndsWith("/favicon.ico", StringComparison.OrdinalIgnoreCase))
                Add("file", file, "La pagina chiede questo file ma non lo riceve.", At(page, null, Nice(file), false, Path.GetFileName(missing.AbsolutePath)));

        foreach (var link in pc.Links)
        {
            if (link.Lost) Add("ancora", link.Raw, $"\"{Short(link.Text)}\" punta a {link.Raw}, che nella pagina non esiste.", At(page, link.At, $"href=\"{link.Raw}\"", false, $"\"{link.Raw}\"", link.Raw));
            else if (link.Raw.Trim() is "" or "#" && !link.Handled)
                Add("link-vuoto", link.Text.Trim(), link.Text.Trim() == "" ? "Un link senza testo non ha un indirizzo." : $"\"{Short(link.Text)}\" non ha un indirizzo.", At(page, link.At, $"href=\"{link.Raw}\"", false, link.Text.Trim() == "" ? "href=\"#\"" : ">" + link.Text.Trim(), "href=\"#\""));
        }

        foreach (var form in pc.Forms.Where(f => !f.Handled && !f.Search && f.Action.Trim() is "" or "#"))
            Add("form", page.Id + form.At, "Il form non ha una destinazione e nessuno script lo gestisce. Check lo capisce dal codice, senza inviarlo.", At(page, form.At, "<form> senza destinazione", false, "<form"));

        foreach (var error in pc.Errors.Concat(tel.Errors).Distinct())
            Add("script", error, "Il browser ha segnalato questo errore aprendo la pagina.", At(page, null, error, false, ""));

        if (string.IsNullOrWhiteSpace(pc.Viewport)) Add("viewport", "", "Senza questa indicazione il telefono mostra la pagina come sul computer, rimpicciolita.", At(page, null, "<meta name=\"viewport\">", false, "<head>", "<title"));
        if (tel.ScrollWidth > tel.Width + 2)
        {
            if (tel.Wide.Count == 0) Add("schermo", page.Id, $"La pagina è larga {N(tel.ScrollWidth, "0")} pixel, lo schermo provato {N(tel.Width, "0")}.", At(page, null, "pagina intera", true, ""));
            foreach (var wide in tel.Wide)
                Add("schermo", wide.Name, $"Arriva a {N(wide.Right, "0")} pixel, lo schermo provato è largo {N(tel.Width, "0")}.", At(page, wide.At, wide.Name, true, ClassOf(wide.Name), "<" + wide.Name.Split('.', '#')[0]));
        }
        foreach (var (pale, phone) in pc.Pale.Select(p => (p, false)).Concat(tel.Pale.Select(p => (p, true))))
        {
            var need = pale.Large ? 3 : 4.5;
            var better = Colors.Readable(pale.Fore, pale.Back, need);
            Add("contrasto", $"{pale.Fore} {pale.Back}", $"Il contrasto è {N(Math.Floor(pale.Ratio * 10) / 10, "0.0")} a 1, ne serve almeno {N(need)}.", At(page, pale.At, $"\"{Short(pale.Text)}\", {pale.Fore} su {pale.Back}", phone, pale.Text),
                $"Cambia il colore del testo: con {better} il contrasto è {N(Math.Floor(Colors.Ratio(better, pale.Back) * 10) / 10, "0.0")} a 1.");
        }
        foreach (var small in tel.Small)
            Add("piccolo", "", $"Il più piccolo è alto {N(_smallest)} pixel.", At(page, small.At, $"{N(small.Size)} pixel, \"{Short(small.Text)}\"", true, small.Text));
        foreach (var image in pc.Images.Where(i => !i.Alt && !i.Broken))
            Add("alt", "", "Chi usa un lettore di schermo non sa cosa mostrano, e nemmeno Google.", At(page, image.At, image.Raw));

        if (string.IsNullOrWhiteSpace(pc.Title)) Add("titolo", "", "Google e la scheda del browser mostreranno l'indirizzo.", At(page, null, "<title>", false, "<head>", "<title"));
        if (string.IsNullOrWhiteSpace(pc.Description)) Add("descrizione", "", "Google sceglierà da solo un pezzo di testo da mostrare nei risultati.", At(page, null, "<meta name=\"description\">", false, "<head>", "<title"));
        if (string.IsNullOrWhiteSpace(pc.OgImage) || string.IsNullOrWhiteSpace(pc.OgTitle))
            Add("sociale", "", "Senza og:title e og:image il link condiviso appare come semplice testo.", At(page, null, string.IsNullOrWhiteSpace(pc.OgImage) ? "og:image" : "og:title", false, "<head>", "<title"));
        if (!pc.Icon) Add("icona", "", "La scheda del browser mostra un simbolo generico.", At(page, null, "<link rel=\"icon\">", false, "<head>", "<title"));
        if (string.IsNullOrWhiteSpace(pc.Lang)) Add("lingua", "", "Traduttori e lettori di schermo devono indovinarla.", At(page, null, "<html lang>", false, "<html"));
        if (pc.Robots?.Contains("noindex", StringComparison.OrdinalIgnoreCase) == true && !Regex.IsMatch(page.Id, "404|privacy|cookie|grazie|thank", RegexOptions.IgnoreCase))
            Add("nascosta", page.Id, "Contiene l'indicazione noindex.", At(page, null, $"robots: {pc.Robots}", false, "noindex"));

        foreach (var host in page.Resources.Where(r => r.Status < 400).Select(r => Uri.TryCreate(r.Url, UriKind.Absolute, out var u) ? u : null).Where(u => u != null && !Addresses.SameSite(u!, uri)).Select(u => u!).DistinctBy(u => u.Host + u.AbsolutePath))
            if (Services.Find(host) is { } service)
                Add(service.Tracks ? "consenso" : "esterni", service.Name, service.Tracks ? $"La pagina contatta {service.Name} appena si apre, prima di una scelta sui cookie." : $"La pagina contatta {service.Name} appena si apre, e il servizio riceve l'indirizzo IP di chi visita.", At(page, null, host.Host, false, host.Host));

        Weights(page, uri);
        if (_site.Kind == SourceKind.Online)
        {
            Look("misti"); Look("lenta");
            if (uri.Scheme == "https")
                foreach (var file in page.Resources.Where(r => r.Url.StartsWith("http://", StringComparison.OrdinalIgnoreCase)))
                    Add("misti", file.Url, "Il file è richiesto con http: il browser può bloccarlo.", At(page, null, file.Url));
            if (pc.LoadMs > SlowMs) Add("lenta", page.Id, $"Dal tuo computer si è aperta in {N(pc.LoadMs / 1000)} secondi.", At(page, null, page.Url));
        }
    }

    private static string? ClassOf(string name) => name.IndexOf('.') is > 0 and var dot ? name[(dot + 1)..].Split('.')[0] : null;
    private static string Nice(string url) => url.StartsWith(FolderSource.Origin) ? Uri.UnescapeDataString(url[(FolderSource.Origin.Length + 1)..]) : url;

    private void Weights(PageVisit page, Uri uri)
    {
        Look("peso");
        foreach (var image in page.Resources.Where(r => r.Status < 400 && r.Type == "Image" && r.Size > HeavyImage))
        {
            var at = page.Desktop.Images.Concat(page.Phone.Images).FirstOrDefault(i => i.Url == image.Url);
            Add("peso", image.Url, $"Pesa {(image.Size >= 1024 * 1024 ? N(image.Size / 1048576d) + " MB" : N(image.Size / 1024d, "0") + " KB")}.", At(page, at?.At, Nice(image.Url), false, at?.Raw, Path.GetFileName(new Uri(image.Url).AbsolutePath)));
        }
    }

    // ---- The site as a whole

    private void Site()
    {
        if (_site.Pages.Count == 0) return;
        Links();
        var home = _site.Pages[0];
        if (_site.Pages.Count > 1)
        {
            Look("titolo-doppio");
            foreach (var twins in _site.Pages.Where(p => !string.IsNullOrWhiteSpace(p.Desktop.Title)).GroupBy(p => p.Desktop.Title.Trim()).Where(g => g.Count() > 1))
                foreach (var page in twins) Add("titolo-doppio", twins.Key, $"{twins.Count()} pagine si chiamano \"{Short(twins.Key)}\".", At(page, null, "<title>", false, "<title"));
        }

        var days = _site.Pages.Select(p => (Page: p, Days: Closing.Find(p.Desktop.Text))).Where(x => x.Days.Count > 0).ToList();
        if (days.Count > 1)
        {
            Look("chiusura");
            if (days.Select(x => string.Join(" e ", x.Days)).Distinct().Count() > 1)
                foreach (var (page, list) in days) Add("chiusura", "", string.Join(", ", days.Select(x => $"{x.Page.Label}: {string.Join(" e ", x.Days)}").Take(4)) + ".", At(page, null, "chiuso " + string.Join(" e ", list), false, "chius", "Chius"));
        }

        // Without a whole visit the footer of the page looked at still says a lot.
        Look("piva"); Look("privacy");
        var numbers = _site.Pages.SelectMany(p => Vat.Find(p.Desktop.Text).Select(n => (Page: p, Number: n))).ToList();
        if (numbers.Count == 0) Add("piva", "", _site.Whole && _site.Pages.Count > 1 ? "Non compare in nessuna delle pagine controllate. Per un'attività va indicata sul sito." : "Non compare nella pagina controllata. Per un'attività va indicata sul sito.", new Place(""));
        foreach (var (page, number) in numbers.Where(n => !Vat.IsValid(n.Number)))
            Add("piva-errata", number, "Le cifre non rispettano il controllo previsto per le partite IVA italiane: probabilmente ce n'è una sbagliata.", At(page, null, number, false, number));
        var policy = new Regex(@"privacy|riservatezza|dati personali|gdpr|iubenda", RegexOptions.IgnoreCase);
        var without = _site.Pages.Where(p => !policy.IsMatch(p.Id) && !p.Desktop.Links.Any(l => policy.IsMatch(l.Text) || policy.IsMatch(l.Raw))).ToList();
        foreach (var page in without) Add("privacy", "", "Nella pagina non c'è un link che parli di privacy.", At(page, null, "link alla privacy", false, "<footer"));

        if (_site.Folder is { } folder) Folder(folder);
        if (_site.Connection is { } connection) Connected(connection);
    }

    private void Links()
    {
        Look("link");
        if (_site.Kind == SourceKind.Online || _site.Links.Count > 0) Look("link-muto");
        if (_site.Folder != null) Look("maiuscole");
        foreach (var page in _site.Pages)
        {
            foreach (var link in page.Desktop.Links.Where(l => l.Url.StartsWith("http", StringComparison.OrdinalIgnoreCase) && !l.Raw.StartsWith('#')))
            {
                if (!Uri.TryCreate(link.Url, UriKind.Absolute, out var uri)) continue;
                Place Here() => At(page, link.At, $"href=\"{link.Raw}\"", false, $"\"{link.Raw}\"", link.Raw);
                var name = link.Text.Trim() == "" ? "Un link" : $"\"{Short(link.Text)}\"";
                if (_site.Folder != null && FolderSource.Owns(uri))
                {
                    if (_site.Folder.Find(uri) is not { } file) Add("link", uri.AbsolutePath, $"{name} porta a un file che non c'è.", Here());
                    else if (!file.Exact) Add("maiuscole", file.File, $"Il file si chiama {file.File}.", Here());
                    continue;
                }
                switch (_site.Links.GetValueOrDefault(LinkChecker.Key(uri), LinkState.Unknown))
                {
                    case LinkState.Missing: Add("link", LinkChecker.Key(uri), $"{name} porta a una pagina che non esiste.", Here()); break;
                    case LinkState.Silent: Add("link-muto", uri.Host, $"{uri.Host} non ha risposto.", Here()); break;
                }
            }
            if (_site.Folder == null) continue;
            foreach (var image in page.Desktop.Images.Where(i => !i.Broken))
                if (Uri.TryCreate(image.Url, UriKind.Absolute, out var uri) && FolderSource.Owns(uri) && _site.Folder.Find(uri) is { Exact: false } file)
                    Add("maiuscole", file.File, $"Il file si chiama {file.File}.", At(page, image.At, image.Raw));
        }
    }

    private void Folder(FolderSource folder)
    {
        Look("riservati"); Look("lavoro");
        foreach (var file in folder.Secrets) Add("riservati", file, "Di solito contiene password, chiavi o copie di dati. Se finisce online, chiunque potrebbe leggerlo.", new Place("", null, false, file, file));
        foreach (var file in folder.Leftovers) Add("lavoro", file, file == ".git" ? "Contiene tutta la storia del progetto, comprese le versioni vecchie dei file." : "Non serve a chi visita il sito.", new Place("", null, false, file, file));
        if (folder.Forge is not { } forge) return;

        Look("dati"); Look("da-fare");
        foreach (var step in forge.Steps.Where(s => !s.Done)) Add("da-fare", "", "In Forge restano voci senza spunta.", new Place("", step.Text, false, step.Text, "DA-FARE.md"));
        var text = string.Join('\n', _site.Pages.Select(p => p.Desktop.Text));
        var home = _site.Pages[0];
        if (forge.Values.GetValueOrDefault("TELEFONO") is { } phone && Phones.Clean(phone) is { Length: > 5 } wanted)
        {
            var links = _site.Pages.SelectMany(p => p.Desktop.Links.Where(l => l.Raw.StartsWith("tel:")).Select(l => (Page: p, Link: l))).ToList();
            var found = links.Where(l => Phones.Clean(Uri.UnescapeDataString(l.Link.Raw[4..])) != wanted).ToList();
            if (found.Count > 0) foreach (var (page, link) in found)
                Add("dati", "TELEFONO", $"Nel progetto il telefono è {phone}, il link chiama {link.Raw[4..]}.", At(page, link.At, $"href=\"{link.Raw}\"", false, link.Raw));
            else if (links.Count == 0 && !Phones.All(text).Contains(wanted))
                Add("dati", "TELEFONO", $"Nel progetto il telefono è {phone}, ma nelle pagine non compare.", At(home, null, phone, false, ""));
        }
        foreach (var (key, name) in new[] { ("EMAIL", "l'email"), ("INDIRIZZO", "l'indirizzo"), ("NOME_CLIENTE", "il nome") })
            if (forge.Values.GetValueOrDefault(key)?.Trim() is { Length: > 2 } value && !Plain(text).Contains(Plain(value))
                && !_site.Pages.Any(p => p.Desktop.Links.Any(l => Plain(Uri.UnescapeDataString(l.Raw)).Contains(Plain(value)))))
                Add("dati", key, $"Nel progetto {name} è \"{Short(value)}\", ma nelle pagine non compare.", At(home, null, value, false, ""));
    }

    private static string Plain(string text) => Regex.Replace(text, @"[\s,]+", " ").Trim().ToLowerInvariant();

    private void Connected(Connection c)
    {
        Look("https");
        var site = new Place("");
        if (!c.Https) Add("https", "", "Il sito risponde solo in http.", site);
        else if (!c.Valid) Add("https", "", "Il certificato non è valido per questo indirizzo, oppure è scaduto.", site);
        if (c.Https && c.Valid && c.Expires is { } expires)
        {
            Look("scadenza");
            // Automatic certificates are renewed about a month before the end: fewer days mean the renewal is not working.
            var days = (int)(expires - DateTime.Now).TotalDays;
            if (days < 14) Add("scadenza", "", days <= 0 ? "Scade oggi." : $"Scade tra {(days == 1 ? "un giorno" : days + " giorni")}, il {expires.ToString("d MMMM yyyy", CultureInfo.GetCultureInfo("it-IT"))}.", site);
        }
        if (c.Redirects is { } redirects) { Look("http"); if (!redirects) Add("http", "", "La versione http resta aperta invece di passare a quella protetta.", site); }
        if (c.NotFoundPage is { } notFound) { Look("404"); if (!notFound) Add("404", "", "Un indirizzo inventato ha ricevuto una risposta normale. Google può registrare pagine che non esistono.", site); }
    }
}

public static class Phones
{
    private static readonly Regex Number = new(@"(?<![\d/.,-])(?:\+|00)?\d(?:[\s./()-]{0,2}\d){5,14}(?!\d)");
    /// <summary>Digits only, without the Italian prefix, so that two ways of writing the same number match.</summary>
    public static string Clean(string text)
    {
        var digits = new string(text.Where(char.IsAsciiDigit).ToArray());
        if (digits.StartsWith("0039")) return digits[4..];
        return text.TrimStart().StartsWith("+39") || digits.Length == 12 && digits.StartsWith("39") ? digits[2..] : digits;
    }
    public static IEnumerable<string> All(string text) => Number.Matches(text).Select(m => Clean(m.Value));
    public static string? In(string text) => Number.Match(text) is { Success: true } m ? Clean(m.Value) : null;
}

/// <summary>The weekly closing day, when it is written with the word. Opening hours take too many forms to be compared.</summary>
public static class Closing
{
    private static readonly string[] Days = { "lunedì", "martedì", "mercoledì", "giovedì", "venerdì", "sabato", "domenica" };
    private const string Day = "(luned|marted|mercoled|gioved|venerd|sabat|domenic)(?:ì|i'?|í|o|a)";
    private static readonly Regex After = new(@"\bchius[oaie]\s*(?:il|la|di|:|tutti i|tutte le)?\s*" + Day + @"\b(?:\s*(?:e|,)\s*(?:il |la )?" + Day + @"\b)?", RegexOptions.IgnoreCase);
    private static readonly Regex Before = new(@"\b" + Day + @"\s*[:\-–]?\s*(?:giorno di )?(?:chiuso|chiusura|riposo)\b", RegexOptions.IgnoreCase);

    public static List<string> Find(string text) => After.Matches(text).Concat(Before.Matches(text)).SelectMany(m => m.Groups.Values.Skip(1)).Where(g => g.Success)
        .Select(g => Days.First(d => d.StartsWith(g.Value.ToLowerInvariant()))).Distinct().OrderBy(d => Array.IndexOf(Days, d)).ToList();
}

public static class Vat
{
    private static readonly Regex Written = new(@"(?:p\.?\s*i\.?\s*v\.?\s*a\.?|partita\s+iva|\bp\.\s*i\.|\bvat\b)[^\d\n]{0,25}(\d{11})(?!\d)", RegexOptions.IgnoreCase);
    public static IEnumerable<string> Find(string text) => Written.Matches(text).Select(m => m.Groups[1].Value).Distinct();
    public static bool IsValid(string number)
    {
        if (number.Length != 11 || number.Any(c => !char.IsAsciiDigit(c)) || number.All(c => c == '0')) return false;
        var sum = 0;
        for (var i = 0; i < 10; i++)
        {
            var d = number[i] - '0';
            if (i % 2 == 1 && (d *= 2) > 9) d -= 9;
            sum += d;
        }
        return (10 - sum % 10) % 10 == number[10] - '0';
    }
}

public static class Colors
{
    private static double[] Parts(string hex) => new[] { 1, 3, 5 }.Select(i => Convert.ToInt32(hex.Substring(i, 2), 16) / 255d).ToArray();
    private static double Light(double[] rgb)
    {
        var c = rgb.Select(v => v <= .04045 ? v / 12.92 : Math.Pow((v + .055) / 1.055, 2.4)).ToArray();
        return .2126 * c[0] + .7152 * c[1] + .0722 * c[2];
    }
    public static double Ratio(string a, string b)
    {
        var (x, y) = (Light(Parts(a)), Light(Parts(b)));
        return (Math.Max(x, y) + .05) / (Math.Min(x, y) + .05);
    }

    /// <summary>The closest colour that can be read, going towards black or white as the background asks.</summary>
    public static string Readable(string fore, string back, double need)
    {
        var from = Parts(fore);
        var to = Ratio("#000000", back) >= Ratio("#FFFFFF", back) ? 0d : 1d;
        for (var step = 0; step <= 50; step++)
        {
            var hex = "#" + string.Concat(from.Select(v => ((int)Math.Round((v + (to - v) * step / 50) * 255)).ToString("X2")));
            if (Ratio(hex, back) >= need) return hex;
        }
        return to == 0 ? "#000000" : "#FFFFFF";
    }
}

public record Service(string Name, bool Tracks);

public static class Services
{
    private static readonly (string Match, Service Service)[] Known =
    {
        ("google-analytics.com", new("Google Analytics", true)), ("analytics.google.com", new("Google Analytics", true)),
        ("doubleclick.net", new("la pubblicità di Google", true)), ("googleadservices.com", new("la pubblicità di Google", true)), ("googlesyndication.com", new("la pubblicità di Google", true)),
        ("connect.facebook.net", new("il pixel di Meta", true)), ("facebook.com/tr", new("il pixel di Meta", true)), ("hotjar.com", new("Hotjar", true)), ("clarity.ms", new("Microsoft Clarity", true)),
        ("analytics.tiktok.com", new("TikTok", true)), ("snap.licdn.com", new("LinkedIn", true)), ("bat.bing.com", new("la pubblicità di Microsoft", true)),
        ("googletagmanager.com", new("Google Tag Manager", false)), ("maps.google", new("Google Maps", false)), ("maps.googleapis.com", new("Google Maps", false)), ("google.com/maps", new("Google Maps", false)),
        ("youtube.com", new("YouTube", false)), ("ytimg.com", new("YouTube", false)), ("vimeo.com", new("Vimeo", false)), ("fonts.googleapis.com", new("Google Fonts", false)), ("fonts.gstatic.com", new("Google Fonts", false)),
        ("instagram.com", new("Instagram", false)), ("facebook.com", new("Facebook", false))
    };

    public static Service? Find(Uri uri)
    {
        var host = uri.Host.ToLowerInvariant();
        foreach (var (match, service) in Known)
        {
            var slash = match.IndexOf('/');
            var name = slash < 0 ? match : match[..slash];
            var right = host == name || host.EndsWith("." + name) || match == "maps.google" && host.StartsWith("maps.google.");
            if (right && (slash < 0 || uri.AbsolutePath.StartsWith(match[slash..]))) return service;
        }
        return null;
    }
}
