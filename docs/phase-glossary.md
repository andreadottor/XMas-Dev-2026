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
`lettera-sofia-venezia.pdf`). Ogni scheda della timeline corrisponde a un
`PipelineUpdate.Step` reale (executor id del workflow).

### Fasi (schede della timeline)

| # | Scheda UI | `PipelineUpdate.Step` | Executor / origine |
|---|---|---|---|
| 1 | **Lettera ricevuta** | `Upload` | `yield return` iniziale di `ProcessAsync` |
| 2 | **Lettura** | `ExtractText` | executor `ExtractText` (PdfPig) |
| 3 | **Riassunto** | `Summary` | executor `Summary` (LLM) |
| 4 | **Smistamento** | `Category` | executor `Category` (LLM) |
| 5 | **Proposta immagine** | `ImagePrompt` | executor `ImagePrompt` (LLM) |
| 6 | **Approvazione di Babbo Natale** | `Approval` | `RequestInfoEvent` su `RequestPort` `ImageApproval` → poi executor `Approval` |
| 7a | **Immagine** | `Image` | executor `Image` (solo se approvato) |
| 7b | **Immagine rifiutata** | `Rejected` | executor `Rejected` (solo se rifiutato) |
| 8 | **Pipeline completata** | `Complete` | executor `Complete` |
| – | **Pipeline** (riga di errore/annullamento) | `Pipeline` | `WorkflowErrorEvent` / cancellazione |

### Stato di ogni scheda (`PipelineUpdateStatus`)

| Etichetta UI | Enum | Evento MAF da cui nasce |
|---|---|---|
| **In corso** | `Started` | `ExecutorInvokedEvent` |
| **Fatto** | `Completed` | `ExecutorCompletedEvent` |
| **In attesa di approvazione** | `WaitingForApproval` | `RequestInfoEvent` |
| **Rifiutato** | `Rejected` | `ExecutorCompletedEvent` con `IsApproved == false` |
| **Annullato** | `Cancelled` | `OperationCanceledException` |
| **Errore** | `Failed` | `ExecutorFailedEvent` / `WorkflowErrorEvent` |
| (non usato) | `Progress` | nessun produttore nel codice attuale |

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

Codice da mostrare (eventi della pipeline):
- `Pipeline/DocumentPipelineService.cs` riga 17 `public async IAsyncEnumerable<PipelineUpdate> ProcessAsync(...)`;
  riga 23 `InProcessExecution.RunStreamingAsync`; riga 24 `run.WatchStreamAsync`;
  riga 76 `RequestInfoEvent` (human-in-the-loop); riga 129 `SendResponseAsync`;
  metodo `Map` (`ExecutorInvokedEvent` / `ExecutorCompletedEvent` / `ExecutorFailedEvent` → `PipelineUpdate`);
  `BuildWorkflow` (grafo degli executor).
- `Pipeline/PipelineUpdate.cs` (record + enum `PipelineUpdateStatus`).
- `Components/Pages/Demo3.razor.cs` L54 (risposta approvazione L102) → `ProcessAsync`: `await foreach (var update in Pipeline.ProcessAsync(...))`.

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
- `Background/DocumentUpdateHub.cs` riga 22 `Channel.CreateUnbounded<PipelineUpdate>` (un channel per subscriber),
  riga 33 `await foreach (... channel.Reader.ReadAllAsync(ct))`.
- `Background/DocumentJobService.cs` `StartAsync` / `WatchAsync`.
- `Components/Pages/Demo4.razor.cs` L83 `Jobs.StartAsync`, L112 → `WatchAsync` (`await foreach (var update in Jobs.WatchAsync(...))`)
  e `RestoreFromDatabase`.

### Cosa si recupera uscendo e tornando alla pagina (stesso processo)

Tornando su `/documents/{id}` lo stato viene **ricostruito da SQL Server** (`RestoreFromDatabase`) e, se il
job è ancora attivo (`Uploaded`, `Processing`, `WaitingForApproval`, `Approved`), la pagina si
**riabbona** al `DocumentUpdateHub` e riprende gli aggiornamenti live.

| Stato | Recuperabile tornando alla pagina? |
|---|---|
| In coda (`Uploaded`) | Sì: stato da SQL, poi live updates quando il worker lo prende |
| In elaborazione (`Processing`) | Sì: schede completate da SQL (testo, riassunto, categoria); la fase *In corso* riappare al prossimo evento live |
| In attesa di approvazione | Sì, **e si può approvare/rifiutare**: il `StreamingRun` è tenuto in memoria in `_pendingApprovals` |
| Approvato | Sì: poi live updates fino a Completato |
| Completato / Rifiutato / Annullato / Errore | Sì: tutto da SQL (riassunto, categoria, prompt, immagine) |

Limiti (semantica in-memory voluta):
- Gli eventi live **persi mentre si era fuori** non vengono ripetuti: il channel trasporta solo gli update successivi alla sottoscrizione.
- Il **Job ID** non è persistito: si vede solo nella sessione che ha avviato il job.
- Dopo un **riavvio del processo**: i job `In coda` restano fermi (il `Channel<T>` è perso) e un job
  `In attesa di approvazione` non è più approvabile (il run MAF in memoria è perso).
- Se l'utente non sta guardando, il worker invia un'email (Mailpit) per *approvazione richiesta*, *completato*, *errore*,
  con link a `/documents/{id}`.
