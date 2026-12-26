# ByStemo Check

Controlla un sito prima della consegna, o com'è adesso online, e dice cosa correggere, dove e come. Terzo programma della suite By Stemo, dopo Scope e Forge.

Check guarda e basta: non modifica i file, non invia form e non prova ad aggirare i blocchi dei siti.

## Uso

1. **Scegli cosa controllare:** un sito online, una cartella o un progetto Forge.
2. **Leggi i risultati:** la pagina a sinistra, i punti numerati a destra. Un clic mostra il punto esatto, da computer o da telefono.
3. **Correggi e premi Ricontrolla:** vedi cosa è risolto e cosa è nuovo.
4. **Prepara il rapporto:** un PDF per il cliente, un confronto prima e dopo o un elenco tecnico per te.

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
