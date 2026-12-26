namespace ByStemo.Check.Core;

/// <param name="Good">What to say when nothing was found.</param>
/// <param name="Client">The same problem for someone who does not write code.</param>
public record Rule(string Id, Area Area, Severity Severity, string Title, string Good, string Client, string Advice);

public static class RuleBook
{
    private const Severity Fix = Severity.Fix, Judge = Severity.Judge;

    public static readonly IReadOnlyList<Rule> All = new Rule[]
    {
        new("segnaposto", Area.Contents, Fix, "Testo provvisorio rimasto", "Nessun testo provvisorio rimasto", "Nel sito è rimasto un testo provvisorio, al posto di quello vero.", "Sostituiscilo con il contenuto definitivo."),
        new("numero", Area.Contents, Fix, "Il link chiama un altro numero", "I link di chiamata usano il numero mostrato", "Toccando il numero di telefono ne parte uno diverso da quello scritto.", "Usa lo stesso numero nel testo e nel link."),
        new("dati", Area.Contents, Fix, "Dato diverso da quello del progetto", "Recapiti uguali ai dati del progetto", "Un recapito sul sito non corrisponde a quello comunicato.", "Correggi la pagina, oppure aggiorna il dato in Forge."),
        new("chiusura", Area.Contents, Judge, "Giorno di chiusura diverso tra le pagine", "Il giorno di chiusura è lo stesso in tutte le pagine", "Il giorno di chiusura cambia da una pagina all'altra.", "Chiedi al cliente quale sia quello giusto e correggi le altre pagine."),
        new("da-fare", Area.Contents, Judge, "Cose da fare ancora aperte", "Nessuna cosa da fare rimasta in Forge", "Restano alcune lavorazioni da completare.", "Completa le voci e spuntale in Forge o in DA-FARE.md."),

        new("immagine", Area.Works, Fix, "Immagine non trovata", "Tutte le immagini si caricano", "Una foto non viene caricata e lascia uno spazio vuoto.", "Aggiungi il file o correggi il suo indirizzo."),
        new("file", Area.Works, Fix, "File della pagina non trovato", "Stili, script e caratteri si caricano", "Manca un file della pagina: qualcosa può non vedersi o non funzionare.", "Aggiungi il file o togli il riferimento."),
        new("link", Area.Works, Fix, "Link rotto", "I link portano a pagine esistenti", "Un link porta a una pagina che non esiste.", "Correggi l'indirizzo o togli il link."),
        new("link-muto", Area.Works, Judge, "Link che non risponde", "I link esterni rispondono", "Un link porta a un sito che non ha risposto durante il controllo.", "Aprilo a mano: il sito potrebbe essere solo momentaneamente fermo."),
        new("link-vuoto", Area.Works, Judge, "Link senza destinazione", "Nessun link vuoto", "Un link non porta da nessuna parte.", "Inserisci l'indirizzo, o togli il link."),
        new("ancora", Area.Works, Judge, "Link a una sezione che non c'è", "I link interni alla pagina trovano la loro sezione", "Una voce punta a una parte della pagina che non esiste.", "Controlla il nome dopo il cancelletto."),
        new("maiuscole", Area.Works, Fix, "Maiuscole diverse nel nome del file", "I nomi dei file corrispondono alle maiuscole", "Un file si vede sul computer di lavoro ma può sparire una volta online.", "Scrivi il nome esattamente come quello del file: molti hosting distinguono le maiuscole."),
        new("form", Area.Works, Fix, "Il form non è collegato", "I form hanno una destinazione", "I messaggi inviati dal modulo contatti non arrivano a nessuno.", "Collega il form al servizio che riceve i messaggi, poi fai una prova a mano."),
        new("script", Area.Works, Judge, "Errore in uno script", "Nessun errore negli script delle pagine", "Una parte interattiva della pagina segnala un errore.", "Apri gli strumenti per sviluppatori del browser per vedere da dove arriva."),

        new("schermo", Area.Look, Fix, "Qualcosa esce dallo schermo del telefono", "Le pagine stanno nello schermo del telefono", "Dal telefono una parte della pagina resta fuori dallo schermo.", "Togli le larghezze fisse e lascia andare a capo i testi."),
        new("viewport", Area.Look, Fix, "Pagina non preparata per il telefono", "Le pagine sono preparate per il telefono", "Dal telefono la pagina si vede rimpicciolita.", "Aggiungi <meta name=\"viewport\" content=\"width=device-width, initial-scale=1\">."),
        new("contrasto", Area.Look, Judge, "Testo poco leggibile", "I testi hanno un contrasto sufficiente", "Un testo ha un colore troppo simile allo sfondo e si legge a fatica.", "Aumenta la differenza tra testo e sfondo."),
        new("piccolo", Area.Look, Judge, "Testo molto piccolo sul telefono", "Sul telefono i testi sono di almeno 12 pixel", "Dal telefono un testo è troppo piccolo.", "Portalo almeno a 12 pixel, meglio 14."),
        new("alt", Area.Look, Judge, "Foto senza descrizione", "Le foto hanno una descrizione", "Alcune foto non hanno la descrizione che serve a chi non può vederle.", "Aggiungi alt con una breve descrizione, o alt=\"\" se la foto è solo decorativa."),

        new("titolo", Area.Search, Fix, "Manca il titolo della pagina", "Ogni pagina ha un titolo", "Una pagina non ha un titolo per Google e per la scheda del browser.", "Scrivi in <title> il nome e l'argomento della pagina."),
        new("titolo-doppio", Area.Search, Judge, "Stesso titolo su più pagine", "Ogni pagina ha un titolo suo", "Più pagine compaiono su Google con lo stesso titolo.", "Dai a ogni pagina un titolo che dica cosa contiene."),
        new("descrizione", Area.Search, Judge, "Manca la descrizione per Google", "Ogni pagina ha la descrizione per Google", "Nei risultati di Google il sito compare senza una descrizione curata.", "Scrivi in <meta name=\"description\"> una o due frasi su cosa si trova nella pagina."),
        new("sociale", Area.Search, Judge, "Manca l'anteprima per i social", "L'anteprima per i social è presente", "Condividendo il link su WhatsApp o sui social non compare una foto.", "Aggiungi og:title e og:image con l'indirizzo completo di un'immagine."),
        new("icona", Area.Search, Judge, "Manca l'icona del sito", "L'icona del sito è presente", "Nella scheda del browser manca l'icona del sito.", "Aggiungi una favicon."),
        new("lingua", Area.Search, Judge, "Lingua della pagina non indicata", "La lingua delle pagine è indicata", "La pagina non dichiara in che lingua è scritta.", "Scrivi <html lang=\"it\">."),
        new("nascosta", Area.Search, Fix, "La pagina chiede a Google di ignorarla", "Le pagine possono comparire su Google", "Una pagina chiede ai motori di ricerca di non mostrarla.", "Se deve comparire su Google, togli noindex."),

        new("piva", Area.Duties, Fix, "Partita IVA non trovata", "Partita IVA presente e formalmente corretta", "Sul sito non è indicata la partita IVA dell'attività.", "Aggiungila nel piè di pagina. Se il sito non è di un'attività, ignora questo punto."),
        new("piva-errata", Area.Duties, Fix, "Partita IVA non valida", "", "La partita IVA scritta sul sito contiene un errore.", "Confronta le 11 cifre con quelle fornite dal cliente."),
        new("privacy", Area.Duties, Fix, "Link alla privacy non trovato", "Link alla privacy presente (il testo va letto da te)", "Manca il collegamento all'informativa sulla privacy.", "Aggiungi il link in tutte le pagine, di solito nel piè di pagina."),
        new("consenso", Area.Duties, Fix, "Tracciamento prima del consenso", "Nessun tracciamento noto prima del consenso", "Il sito contatta un servizio di statistiche o pubblicità prima che il visitatore scelga sui cookie.", "Fai partire il servizio solo dopo il consenso."),
        new("esterni", Area.Duties, Judge, "Servizio esterno all'apertura", "Nessuna mappa, video o carattere caricato da altri siti all'apertura", "La pagina contatta un servizio esterno appena si apre.", "Valuta se caricarlo dopo il consenso, o tenere i file nel sito."),

        new("https", Area.Publish, Fix, "Connessione non sicura", "Connessione sicura e certificato valido", "Il browser avvisa i visitatori che il sito non è sicuro.", "Attiva un certificato valido dal pannello dell'hosting."),
        new("scadenza", Area.Publish, Fix, "Il certificato sta per scadere", "Il certificato non è vicino alla scadenza", "Il certificato di sicurezza sta per scadere: dopo, i visitatori vedrebbero un avviso al posto del sito.", "Controlla che il rinnovo automatico sia attivo."),
        new("http", Area.Publish, Fix, "L'indirizzo http non porta a https", "Il vecchio indirizzo http porta a https", "Chi scrive l'indirizzo senza https resta su una versione non protetta.", "Attiva il reindirizzamento a https nell'hosting."),
        new("misti", Area.Publish, Judge, "File richiesti senza https", "Tutti i file arrivano in https", "Una parte della pagina usa una connessione non protetta.", "Cambia http in https nell'indirizzo del file."),
        new("404", Area.Publish, Judge, "Gli indirizzi sbagliati sembrano validi", "Gli indirizzi sbagliati danno errore 404", "Chi sbaglia indirizzo non viene avvisato che la pagina non esiste.", "Fai rispondere alla pagina di errore con lo stato 404."),
        new("peso", Area.Publish, Judge, "Immagine pesante", "Nessuna immagine oltre 500 KB", "Una foto molto pesante rallenta la pagina, soprattutto dal telefono.", "Riducila alla dimensione a cui si vede e salvala in WebP o JPG compresso."),
        new("lenta", Area.Publish, Judge, "Pagina lenta ad aprirsi", "Le pagine si aprono in meno di 4 secondi", "Una pagina impiega troppo tempo ad aprirsi.", "Alleggerisci immagini e script. Il tempo dipende anche dalla tua connessione."),
        new("riservati", Area.Publish, Fix, "File riservato nella cartella", "Nessun file riservato nella cartella", "Tra i file del sito ce n'è uno riservato, da non pubblicare.", "Non pubblicarlo. Se è già stato online, cambia le password o le chiavi che contiene."),
        new("lavoro", Area.Publish, Judge, "File di lavoro nella cartella", "Nessun file di lavoro nella cartella", "Tra i file del sito ce n'è uno che serve solo per lavorarci.", "Toglilo dalla copia che pubblichi.")
    };

    private static readonly Dictionary<string, Rule> ById = All.ToDictionary(r => r.Id);
    public static Rule Get(string id) => ById[id];
    public static bool Knows(string id) => ById.ContainsKey(id);
}
