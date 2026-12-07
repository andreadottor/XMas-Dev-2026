# Glossario delle fasi — Centrale operativa di Babbo Natale

Fonte unica per le parole usate nelle demo Blazor **e** nelle slide.
Filo conduttore: **il piano delle consegne della notte di Natale**.
API, tipi e codice restano in inglese; le etichette UI sono in italiano.

## Etichette comuni (barra di stato di ogni demo)

| Etichetta UI | Significato |
|---|---|
| **Pronto** | Nessuna richiesta in corso |
| **Errore** | Eccezione o configurazione mancante (messaggio mostrato in chiaro) |

---

## Demo 1 — `/demo1` — "Piano completo" (`Task<T>`)

Titolo pagina: **Demo 1 · Piano completo**

| Fase UI | Stato C# (code-behind `Demo1.razor.cs`) |
|---|---|
| Pronto | `_isLoading == false`, nessun `_answer` |
| **Preparazione del piano…** (spinner) | `_isLoading == true` durante `await Chat.AskAsync(...)` |
| **Piano pronto** | `_answer` valorizzato |
| Errore | `_error` valorizzato |

Codice da mostrare: `Services/ChatService.cs` → `AskAsync` (riga 28, `GetResponseAsync`);
`Components/Pages/Demo1.razor.cs` L40 → `AskAsync` (`await Chat.AskAsync`).

## Demo 2 — `/demo2` — "Piano in diretta" (`IAsyncEnumerable<T>`)

Titolo pagina: **Demo 2 · Piano in diretta**
Stesso prompt precompilato, stesso layout e stesso riquadro risultato della Demo 1.

| Fase UI | Stato C# (code-behind `Demo2.razor.cs`) |
|---|---|
| Pronto | `_isStreaming == false`, nessun testo |
| **In diretta** (testo che cresce + cursore) | `_isStreaming == true` dentro `await foreach` |
| **Piano pronto** | stream terminato |
| **Interrotto** | `OperationCanceledException` dopo il pulsante **Stop** |
| Errore | `_error` valorizzato |

Codice da mostrare (IAsyncEnumerable / await foreach):
- `Services/ChatService.cs` righe 42–52: `public async IAsyncEnumerable<string> AskStreamingAsync(...)`,
  `await foreach (var update in chatClient.GetStreamingResponseAsync(...))`, `yield return update.Text;`
- `Components/Pages/Demo2.razor.cs` L47 → `AskAsync`: `await foreach (var text in Chat.AskStreamingAsync(...))` + `StateHasChanged()`.

## Demo 3 — `/demo3` — "Pipeline dello smistamento" (Microsoft Agent Framework)

Titolo pagina: **Demo 3 · Pipeline dello smistamento**
Input: un PDF = **lettera** per Babbo Natale (esempi: `lettera-logistica-polo-nord.pdf`,
`lettera-sofia-venezia.pdf`). Le schede delle fasi seguono `PipelineUpdate.Step`. Le schede delle
chiamate al catalogo usano l'ID di `PipelineUpdate.Activity`, per mostrare anche ricerche ripetute.

### Fasi (schede della timeline)

| # | Scheda UI | `PipelineUpdate.Step` | Executor / origine |
|---|---|---|---|
| 1 | **Lettera ricevuta** | `Upload` | `yield return` iniziale di `ProcessAsync` |
| 2 | **Lettura** | `ExtractText` | executor `ExtractText` (PdfPig) |
| 3 | **Smistamento** | `LetterAnalysis` | `LetterAnalysisAgent` produce riassunto, categoria e regali |
| 3a | **Ricerca nel catalogo** | `LetterAnalysis` + attività | `SearchToyCatalog`, una scheda per chiamata |
| 3b | **Verifica disponibilità** | `LetterAnalysis` + attività | `CheckToyAvailability`, una scheda per chiamata |
| 4 | **Illustrazione** | `ImagePrompt` | `IllustratorAgent` propone il prompt a partire dallo smistamento |
| 5 | **Approvazione di Babbo Natale** | `Approval` | `RequestInfoEvent` su `RequestPort` `ImageApproval` → poi executor `Approval` |
| 6a | **Immagine** | `Image` | executor `Image` (solo se approvato) |
| 6b | **Immagine rifiutata** | `Rejected` | executor `Rejected` (solo se rifiutato) |
| 7 | **Pipeline completata** | `Complete` | executor `Complete` |
| – | **Pipeline** (riga di errore/annullamento) | `Pipeline` | `WorkflowErrorEvent` / cancellazione |

### Stato di ogni scheda (`PipelineUpdateStatus`)

| Etichetta UI | Enum | Origine |
|---|---|---|
| **In corso** | `Started` | `ExecutorInvokedEvent` |
| **Fatto** | `Completed` | `ExecutorCompletedEvent` o risultato del tool |
| **In attesa di approvazione** | `WaitingForApproval` | `RequestInfoEvent` |
| **Rifiutato** | `Rejected` | `ExecutorCompletedEvent` con `IsApproved == false` |
| **Annullato** | `Cancelled` | `OperationCanceledException` |
| **Errore** | `Failed` | `ExecutorFailedEvent` / `WorkflowErrorEvent` |
| **In corso** | `Progress` | ingresso nella funzione del tool |

### Stato finale della pipeline (riquadro "Esito")

| Esito UI | Condizione |
|---|---|
| **In corso** | nessuna condizione finale |
| **In attesa di approvazione** | ultimo update `WaitingForApproval` |
| **Completato** | `Complete` + `Completed` |
| **Completato senza immagine** | presente un update `Rejected` |
| **Annullato** / **Errore** | `Cancelled` / `Failed` |

### Approvazione umana (scheda dedicata, comandi espliciti)

Scheda **"Approvazione di Babbo Natale"** con la proposta di prompt e tre comandi:
**Approva** · **Modifica** (→ **Approva modifiche** / **Annulla modifica**) · **Rifiuta**.

Il workflow precedente usava chiamate separate a `ChatService` per riassunto, categoria e prompt.
Gli agenti ora svolgono questi compiti nel grafo di Microsoft Agent Framework. Il grafo definisce
l'ordine dei passi e il ramo dopo l'approvazione. Lo smistatore decide l'ordine e gli argomenti
delle chiamate, usando gli esiti per valutare eventuali alternative.

File e metodi da mostrare

- `Agents/LetterAnalysisAgent.cs` · `AnalyzeAsync` collega i tool con `AIFunctionFactory.Create`
  e usa `RunAsync<LetterAnalysis>`. Mostrare dove ogni tool pubblica l'attività effettiva.
- `Agents/IllustratorAgent.cs` · `CreatePromptAsync` passa il risultato tipizzato all'illustratore.
- `Pipeline/DocumentPipelineService.cs` · `BuildWorkflow` definisce gli archi,
  `RunWorkflowAsync` intercetta `RequestInfoEvent` e `RespondAsync` invia la decisione.
  `ProduceUpdatesAsync` pubblica gli esiti dei tool mentre l'executor è ancora attivo.
- `Components/Pages/Demo3.razor.cs` · `ProcessAsync` aggiorna la timeline con `await foreach`.

Dal vivo, caricare la lettera di Sofia, attendere l'esito del telescopio e osservare la ricerca
di un'alternativa. Aprire la proposta dell'illustratore, modificare il prompt e approvare.
Il [diagramma nel README](../README.md#come-funziona-lo-smistamento) mostra entrambi i rami.

## Demo 4 — `/demo4` e `/documents/{id}` — "Turno di notte" (background con `Channel<T>`)

Titolo pagina: **Demo 4 · Turno di notte**
Il job gira in un `BackgroundService`; la pagina può essere chiusa e riaperta.

### Stati del job (barra a gradini)

| Gradino UI | `DocumentStatus` | Quando |
|---|---|---|
| **Richiesta** | (nessuno: azione UI) | upload del PDF + `Jobs.StartAsync` → `_queue.Writer.WriteAsync` |
| **In coda** | `Uploaded` | job scritto nel `Channel<DocumentProcessingRequest>`, il worker non l'ha ancora letto |
| **In elaborazione** | `Processing` | il worker ha letto dal channel (`MarkProcessingAsync`) |
| **In attesa di approvazione** | `WaitingForApproval` | `RequestInfoEvent` del workflow |
| **Approvato** | `Approved` | approvazione ricevuta, generazione immagine in corso |
| **Completato** | `Completed` | fine pipeline con immagine |

Stati terminali alternativi: **Rifiutato** (`Rejected`), **Annullato** (`Cancelled`), **Errore** (`Failed`).
Indicatore connessione: **Aggiornamenti live attivi** / **In ascolto…** (sottoscrizione al `DocumentUpdateHub`).
Registro dei job: `/documents` → **Registro consegne**.

Codice da mostrare (Channel<T>):
- `Background/DocumentProcessingQueue.cs` riga 22 `Channel.CreateUnbounded<DocumentProcessingRequest>()`,
  riga 26 `Writer.WriteAsync`, riga 30 `Reader.ReadAllAsync`.
- `Background/DocumentProcessingWorker.cs` riga 12 `: BackgroundService`, riga 19
  `await foreach (var request in queue.ReadAllAsync(stoppingToken))`, riga 64 `await foreach` sulla pipeline.
- `Background/DocumentUpdateHub.cs` · `SubscribeAsync` registra il channel prima di leggere SQL,
  così gli eventi emessi durante la lettura vengono accodati.
- `Background/DocumentJobService.cs` `StartAsync` / `WatchAsync`.
- `Components/Pages/Demo4.razor.cs` · `WatchAsync` e `RestoreFromDatabase` mostrano il rientro
  dal Registro consegne o dal link in Mailpit.

### Cosa si recupera uscendo e tornando alla pagina (stesso processo)

Tornando su `/documents/{id}` lo stato viene **ricostruito da SQL Server** (`RestoreFromDatabase`) e, se il
job è ancora attivo (`Uploaded`, `Processing`, `WaitingForApproval`, `Approved`), la pagina si
**riabbona** al `DocumentUpdateHub` e riprende gli aggiornamenti live.

| Stato | Recuperabile tornando alla pagina? |
|---|---|
| In coda (`Uploaded`) | Sì: stato da SQL, poi live updates quando il worker lo prende |
| In elaborazione (`Processing`) | Sì: schede completate da SQL (testo, smistamento e attività del catalogo); la fase *In corso* si aggiorna con i prossimi eventi live |
| In attesa di approvazione | Sì, **e si può approvare/rifiutare**: il `StreamingRun` è tenuto in memoria in `_pendingApprovals` |
| Approvato | Sì: poi live updates fino a Completato |
| Completato / Rifiutato / Annullato / Errore | Sì: tutto da SQL (riassunto, categoria, prompt, immagine) |

Limiti (semantica in-memory voluta):
- Le attività dei tool e i risultati si rileggono da SQL. Il channel trasporta gli eventi prodotti
  a partire dalla nuova sottoscrizione.
- Il **Job ID** non è persistito: si vede solo nella sessione che ha avviato il job.
- Dopo un **riavvio del processo**: i job `In coda` restano fermi (il `Channel<T>` è perso) e un job
  `In attesa di approvazione` non è più approvabile (il run MAF in memoria è perso).
- Se l'utente non sta guardando, il worker invia un'email (Mailpit) per *approvazione richiesta*, *completato*, *errore*,
  con link a `/documents/{id}`.
