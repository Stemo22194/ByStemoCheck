# Check: schermate della prima versione

Approvate il 26 dicembre 2026. Il [prototipo](prototipo.html) resta come riferimento: usa un sito inventato, con difetti veri nella pagina.

## Che cos'è

Il terzo programma della suite: Scope definisce il lavoro, Forge lo prepara, Check verifica che sia pronto. Controlla un sito e dice cosa correggere, dove e come. Non modifica mai i file.

## Gli ingressi

| | Sito online | Cartella | Progetto Forge |
|---|---|---|---|
| Si indica | un dominio o una pagina | la cartella del sito | un progetto con `forge.json` |
| Quanto controlla | tutto il sito, fino a un numero di pagine, o solo quella pagina | le pagine nella cartella | le pagine del progetto |
| In più | certificato, HTTPS, servizi caricati prima del consenso | file riservati, posizione per riga | confronto con i dati del cliente e con `DA-FARE.md` |
| "Apri" porta a | pagina nel browser | file nell'editor | file nell'editor o progetto in Forge |

## Le schermate

1. **Inizio.** I tre ingressi, le aree da controllare e i controlli recenti.
2. **Controllo in corso.** Le pagine una per una. Si può interrompere.
3. **Risultati.** La pagina vera a sinistra, con i punti numerati. L'elenco a destra. Una linea unisce il punto scelto alla sua spiegazione.
4. **Ricontrollo.** La stessa schermata, con i punti risolti e quelli nuovi.
5. **Rapporto.** L'anteprima del PDF, per il cliente o tecnico, per una consegna o per un primo incontro.

Se il sito blocca i controlli automatici, Check lo dice e propone la cartella. Non aggira il blocco.

## Le regole

- **Da correggere:** qualcosa non funziona, manca o crea un rischio. **Da valutare:** può essere una scelta, decide chi controlla.
- Niente punteggio: un voto unico nasconderebbe un problema grave dietro tanti controlli superati.
- Per ignorare un punto serve un motivo, che resta visibile. Se i punti ignorati non sono nel rapporto, il rapporto dice quanti sono.
- Un problema che c'è solo sul telefono passa da solo alla vista telefono.
- Sui siti altrui Check visita solo pagine pubbliche, a ritmo lento. Non invia form e non cerca falle.
- La presenza della privacy si può verificare, la sua validità legale no. Il rapporto lo scrive.

## L'aspetto

Stesso design system, caratteri e palette di Scope e Forge, in chiaro e scuro. Check parte dalla palette Dynamic: Scope usa il blu, Forge il rame. Non ha menu laterale né sezioni: si procede da ingresso a risultati a rapporto. L'icona è una spunta su fondo lime.

## Fuori dalla prima versione

- Controlli periodici: sono il compito di Care.

## Differenze dal prototipo

- Degli orari si confronta solo il giorno di chiusura: il resto si scrive in troppi modi.
- I link rotti uguali in più pagine sono un punto solo, con l'elenco delle pagine.
- La velocità c'è, solo per i siti online: segnala le pagine che superano 4 secondi.

## Versione 0.2

- **Scope:** confronto con le funzionalità concordate, indirizzo del cliente, dati dell'azienda per il rapporto. L'archivio è aperto in sola lettura.
- **Rapporto:** stesso linguaggio dei documenti di Scope, con copertina scura, monogramma, bande diagonali e schede bianche. Le tre palette del design system. Una barra per area mostra i controlli aperti e quelli a posto.
- **Prima e dopo:** confronto tra due controlli, anche dello stesso indirizzo dopo il rifacimento.
- **Forge:** apertura diretta del progetto.
