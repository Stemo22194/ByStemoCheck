using System.Text.RegularExpressions;

namespace ByStemo.Check.Core;

public enum AgreedState { Found, Missing, ByHand }

/// <summary>Something agreed with the client, and whether it can be seen in the site.</summary>
public class Agreed
{
    public string Name { get; set; } = "";
    public string Priority { get; set; } = "";
    public AgreedState State { get; set; }
    public string Why { get; set; } = "";
    public string? Page { get; set; }
    /// <summary>What the user says after looking. It counts more than what Check sees.</summary>
    public bool? ByUser { get; set; }

    [System.Text.Json.Serialization.JsonIgnore]
    public AgreedState Outcome => ByUser switch { true => AgreedState.Found, false => AgreedState.Missing, _ => State };
}

/// <summary>Looks in the pages for what was agreed in Scope. When the pages cannot tell, it says so instead of guessing.</summary>
public static class Agreements
{
    private static readonly RegexOptions Any = RegexOptions.IgnoreCase | RegexOptions.CultureInvariant;
    private const string Unseen = "Non si può vedere dalle pagine: va provato a mano.";

    public static List<Agreed> Judge(SiteFacts site, CheckResult result, IEnumerable<ScopeFeature> features) => features.Select(f =>
    {
        var (state, why, page) = Look(f.Name, site, result);
        return new Agreed { Name = f.Name, Priority = f.Priority, State = state, Why = why, Page = page };
    }).ToList();

    private static (AgreedState, string, string?) Look(string feature, SiteFacts site, CheckResult result)
    {
        bool Is(string pattern) => Regex.IsMatch(feature, pattern, Any);
        (AgreedState, string, string?) Yes(string why, PageVisit? page = null) => (AgreedState.Found, why, page?.Id);
        (AgreedState, string, string?) No(string why) => (AgreedState.Missing, why, null);
        (AgreedState, string, string?) Hand(string why = Unseen) => (AgreedState.ByHand, why, null);

        PageVisit? Link(string pattern) => site.Pages.FirstOrDefault(p => p.Desktop.Links.Any(l => Regex.IsMatch(l.Text, pattern, Any) || Regex.IsMatch(l.Raw, pattern, Any)));
        PageVisit? Said(string pattern) => site.Pages.FirstOrDefault(p => Regex.IsMatch(p.Desktop.Text, pattern, Any));
        PageVisit? Asked(string pattern) => site.Pages.FirstOrDefault(p => p.Resources.Any(r => Regex.IsMatch(r.Url, pattern, Any)) || p.Desktop.Frames.Any(f => Regex.IsMatch(f, pattern, Any)));
        (AgreedState, string, string?) Sees(PageVisit? page, string what) => page != null ? Yes($"{what}, nella pagina {page.Label}.", page) : No($"Non trovato nelle pagine controllate.");

        if (Is(@"responsive|smartphone|adatt.*(mobile|telefon)"))
            return site.Pages.Any(p => string.IsNullOrWhiteSpace(p.Desktop.Viewport) || p.Phone.ScrollWidth > p.Phone.Width + 2) ? No("Sul telefono qualche pagina esce dallo schermo.") : Yes("Le pagine stanno nello schermo del telefono.");
        if (Is(@"newsletter")) return Sees(Said("newsletter"), "Iscrizione alla newsletter");
        if (Is(@"\bform\b|modulo (di )?contatt"))
        {
            var forms = site.Pages.SelectMany(p => p.Desktop.Forms.Where(f => !f.Search).Select(f => (Page: p, Form: f))).ToList();
            var good = forms.FirstOrDefault(f => f.Form.Handled || f.Form.Action.Trim() is not ("" or "#"));
            return good.Page != null ? Yes($"Form collegato, nella pagina {good.Page.Label}. Fai comunque una prova di invio.", good.Page) : No(forms.Count > 0 ? "C'è un form, ma non è collegato." : "Non c'è un form nelle pagine controllate.");
        }
        if (Is(@"seo locale")) return Hand("Profilo Google e pagine per zona vanno guardati a mano.");
        if (Is(@"\bseo\b"))
        {
            var missing = new List<string>();
            if (site.Pages.Any(p => string.IsNullOrWhiteSpace(p.Desktop.Title))) missing.Add("titoli");
            if (site.Pages.Any(p => string.IsNullOrWhiteSpace(p.Desktop.Description))) missing.Add("descrizioni");
            if (site.Sitemap == false) missing.Add("sitemap.xml");
            if (site.RobotsFile == false) missing.Add("robots.txt");
            return missing.Count == 0 ? Yes("Titoli, descrizioni, sitemap e robots presenti.") : No($"Mancano: {string.Join(", ", missing)}.");
        }
        if (Is(@"\bblog\b|\bnews\b")) return Sees(Link(@"\bblog\b|\bnews\b|articoli"), "Blog o notizie");
        if (Is(@"multilingua|lingue|traduzion"))
        {
            var page = site.Pages.FirstOrDefault(p => p.Desktop.Langs.Select(l => l.Split('-')[0].ToLowerInvariant()).Distinct().Count() > 1) ?? Link(@"^(en|english|de|deutsch|fr|français|es|español)$|^/?(en|de|fr|es)/");
            return Sees(page, "Altra versione linguistica");
        }
        if (Is(@"google, microsoft|due passaggi|biometric")) return Hand();
        if (Is(@"area riservata|autenticazione|accesso|login")) return site.Pages.FirstOrDefault(p => p.Desktop.Password) is { } login ? Yes($"Accesso con password, nella pagina {login.Label}.", login) : Sees(Link(@"area riservata|\baccedi\b|\blogin\b|area clienti"), "Link all'accesso");
        if (Is(@"analytics|statistiche")) return Asked(@"google-analytics|googletagmanager|matomo|plausible") is { } stats ? Yes($"Servizio di statistiche attivo, nella pagina {stats.Label}.", stats) : Hand("Non parte all'apertura. Se aspetta il consenso è giusto così: accetta i cookie e verifica.");
        if (Is(@"cookie|consens"))
            return Asked(@"iubenda|cookiebot|cookieyes|onetrust|complianz|usercentrics|cookie-?(consent|law|banner|notice)") is { } banner ? Yes($"Banner dei cookie, nella pagina {banner.Label}.", banner)
                : Sees(site.Pages.FirstOrDefault(p => Regex.IsMatch(p.Desktop.Text, "cookie", Any) && Regex.IsMatch(p.Desktop.Text, @"\b(accett[ao]|rifiut[ao]|consenti)\b", Any)), "Scelta sui cookie");
        if (Is(@"whatsapp|chat dal vivo")) return Sees(Link(@"wa\.me|whatsapp") ?? Asked(@"tawk\.to|crisp\.chat|intercom|tidio|livechat"), "Contatto WhatsApp o chat");
        if (Is(@"\bmapp[ae]\b.*sed|\bmappa\b|\bsedi\b")) return Sees(Asked(@"google\.[a-z.]+/maps|maps\.google|openstreetmap|mapbox") ?? Link(@"maps\.(google|app)|goo\.gl/maps|google\.[a-z.]+/maps|openstreetmap"), "Mappa o indicazioni");
        if (Is(@"prenotazion|appuntament")) return Sees(Link(@"prenot|appuntament|booking|calendly|thefork"), "Prenotazione");
        if (Is(@"recension")) return Sees(Said(@"recension[ei]"), "Recensioni");
        if (Is(@"galleria|portfolio")) return Sees(Link(@"galler[iy]|portfolio|progetti|lavori") ?? Said(@"\b(galleria|portfolio)\b"), "Galleria o portfolio");
        if (Is(@"calendario eventi|\beventi\b")) return Sees(Link(@"\beventi?\b") ?? Said(@"\b(prossimi )?eventi\b"), "Eventi");
        if (Is(@"preventivatore|preventivo online")) return Sees(Link(@"preventiv"), "Preventivo");
        if (Is(@"carrello|checkout")) return Sees(Link(@"carrello|\bcart\b|checkout"), "Carrello");
        if (Is(@"catalogo|listino")) return Sees(Link(@"catalogo|prodotti|\bshop\b|negozio|listino"), "Catalogo");
        if (Is(@"wishlist|preferiti")) return Sees(Link(@"wishlist|preferiti|lista dei desideri"), "Lista dei preferiti");
        if (Is(@"ricerca")) return Sees(site.Pages.FirstOrDefault(p => p.Desktop.Forms.Any(f => f.Search)), "Ricerca");
        if (Is(@"accessibilit"))
        {
            var open = result.Findings.Where(f => f.Rule is "contrasto" or "alt" or "lingua" or "piccolo").Select(f => f.Info.Title.ToLowerInvariant()).Distinct().ToList();
            return open.Count > 0 ? No($"Ci sono punti aperti: {string.Join(", ", open)}.") : Hand("Contrasti e descrizioni sono a posto. Tastiera e lettori di schermo vanno provati a mano.");
        }
        if (Is(@"prestazion")) return result.Findings.Any(f => f.Rule is "peso" or "lenta") ? No("Ci sono immagini pesanti o pagine lente.") : Hand("Nessuna immagine pesante. I Core Web Vitals vanno misurati con PageSpeed Insights.");
        return Hand();
    }
}

/// <summary>Two checks side by side, such as the old site and the new one.</summary>
public class Comparison
{
    public CheckResult Before { get; }
    public CheckResult After { get; }
    /// <summary>Rules that found something before and nothing now.</summary>
    public IReadOnlyList<Rule> Solved { get; }
    public IReadOnlyList<Rule> Still { get; }

    public Comparison(CheckResult before, CheckResult after)
    {
        (Before, After) = (before, after);
        var then = Rules(before);
        var now = Rules(after);
        // Only what was looked at both times: a folder has no certificate to compare.
        Solved = then.Where(r => after.Passed.Contains(r.Id)).ToList();
        Still = then.Where(r => now.Any(n => n.Id == r.Id)).ToList();
    }

    // What was ignored later had been left as it was on purpose before too.
    private List<Rule> Rules(CheckResult r) => r.Numbered.Where(f => !After.Ignored.ContainsKey(f.Key)).Select(f => f.Info).DistinctBy(x => x.Id).ToList();
    public int Problems(CheckResult r) => Rules(r).Count;
}
