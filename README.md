# ByStemo Check

Controlla un sito prima della consegna, o com'è adesso online, e dice cosa correggere, dove e come. Terzo programma della suite By Stemo, dopo Scope e Forge.

Check guarda e basta: non modifica i file, non invia form e non prova ad aggirare i blocchi dei siti.

## Uso

1. **Scegli cosa controllare:** un sito online, una cartella o un progetto Forge.
2. **Leggi i risultati:** la pagina a sinistra, i punti numerati a destra. Un clic mostra il punto esatto, da computer o da telefono.
3. **Correggi e premi Ricontrolla:** vedi cosa è risolto e cosa è nuovo.
4. **Prepara il rapporto:** un PDF per il cliente, un confronto prima e dopo o un elenco tecnico per te. Il modello è neutro e si può personalizzare o sostituire con la propria carta intestata.

Se usi Scope, Check verifica anche se nel sito c'è ciò che hai concordato con il cliente.

La guida è in [docs/guida.md](docs/guida.md), le scelte sulle schermate in [docs/schermate.md](docs/schermate.md).

## Struttura

| Cartella | Contenuto |
|---|---|
| `src/ByStemo.Check.Core` | Il motore: regole, analisi, lettura delle cartelle e dei progetti Forge, prova dei link, archivio, rapporto PDF |
| `src/ByStemo.Check.UI` | L'applicazione WPF, .NET 8. In `Browser` ci sono la visita delle pagine e gli script che le leggono |
| `tests` | Test del motore |
| `installer` | Script di Inno Setup |
| `docs` | Guida, schermate e prototipo |

Per aggiungere un controllo: la regola con i suoi testi va in `RuleBook.cs`, il giudizio in `Analyzer.cs` e, se serve un dato nuovo dalla pagina, la lettura in `raccolta.js`.

## Compilare

```powershell
dotnet test tests/ByStemo.Check.Tests
powershell -ExecutionPolicy Bypass -File installer/build-installer.ps1
```

Le pagine si aprono con Microsoft Edge WebView2, già presente in Windows 11.

Impostazioni, controlli e registro degli errori stanno in `%APPDATA%\ByStemo\Check`. La variabile `BYSTEMO_CHECK_DATA` sposta tutto in un'altra cartella, per le prove. `BYSTEMO_FORGE_DATA` e `BYSTEMO_SCOPE_DATA` fanno lo stesso per i dati di Forge e di Scope, che Check legge soltanto.

## Aggiornamenti

All'apertura Check chiede a GitHub se c'è una versione più recente e, se c'è, la propone in una barra in alto. Non invia dati sui clienti o sul lavoro. Senza internet non mostra nulla.

L'avviso compare quando su GitHub c'è una release con:

- un tag più alto della versione installata, per esempio `v1.0`, uguale a `<Version>` nel progetto UI e a `MyAppVersion` nello script dell'installer;
- l'installer `ByStemo.Check-Setup-….exe` allegato;
- "pre-release" non selezionato, dalla 1.0 in poi. Prima della 1.0 valgono anche le pre-release.

## Licenza

Copyright 2026 By Stemo. Il codice è distribuito con licenza [Apache 2.0](LICENSE): si può usare, modificare e vendere, conservando licenza e crediti. Nome, logo e motto By Stemo sono esclusi: le regole sono in [MARCHIO.md](MARCHIO.md). Componenti di altri autori e relative licenze sono in [NOTICE](NOTICE) e nella cartella [licenze](licenze).

### QuestPDF non è open source

I PDF sono creati con [QuestPDF](https://www.questpdf.com/license/), che ha una licenza propria. È gratuita per privati e aziende sotto 1 milione di dollari di ricavi annui e per i progetti open source con licenza riconosciuta; restano esclusi, tra gli altri, enti pubblici e società quotate. Chi riusa il codice deve verificare la propria situazione: vale il testo in [licenze/QuestPDF.md](licenze/QuestPDF.md).
