# Centrale operativa di Babbo Natale

Demo Blazor della sessione XmasDev 2026
**"Non lasciare Babbo Natale davanti a uno spinner: Blazor, streaming e agenti AI"**.

| # | Route | Pagina | Concetto |
|---|---|---|---|
| 1 | `/demo1` | Piano completo | `Task<T>`: spinner, poi risposta completa |
| 2 | `/demo2` | Piano in diretta | `IAsyncEnumerable<T>` + `await foreach` |
| 3 | `/demo3` | Pipeline dello smistamento | eventi Microsoft Agent Framework + approvazione di Babbo Natale |
| 4 | `/demo4` | Turno di notte | `Channel<T>` + `BackgroundService` |
| – | `/documents` | Registro consegne | stato persistito in SQL Server, ritorno al job |

Le parole delle fasi (usate anche nelle slide) e i punti del codice da mostrare dal vivo
sono in [`docs/phase-glossary.md`](docs/phase-glossary.md).

## Configurazione

Servono l'SDK .NET 11 (tutti i progetti sono `net11.0`), Aspire 17 (AppHost su `Microsoft.NET.Sdk` + pacchetti `Aspire.Hosting.*` 17.0.1; la CLI Aspire 17
fornisce dashboard e DCP), Docker (SQL Server e Mailpit sono avviati da Aspire) e i secret sull'AppHost,
non salvati nel repository:

```powershell
dotnet user-secrets set "Parameters:sql-password" "<password>" --project Dottor.BlazorAI.AppHost
dotnet user-secrets set "AI:OpenAI:Model" "<deployment-name>" --project Dottor.BlazorAI.AppHost
dotnet user-secrets set "AI:OpenAI:Endpoint" "<foundry-openai-v1-endpoint>" --project Dottor.BlazorAI.AppHost
dotnet user-secrets set "AI:OpenAI:ApiKey" "<api-key>" --project Dottor.BlazorAI.AppHost
dotnet user-secrets set "AI:OpenAI:ImageModel" "<image-deployment-name>" --project Dottor.BlazorAI.AppHost
```

Il modello chat è usato per piano, streaming, riassunto e smistamento; `ImageModel` è un
deployment separato della MAI Images API di Foundry, sulla stessa risorsa di `AI:OpenAI:Endpoint`.

## Avvio

```powershell
dotnet run --project Dottor.BlazorAI.AppHost
# oppure: aspire run
```

Da Visual Studio avvia `Dottor.BlazorAI.AppHost` con il profilo `https`. La dashboard è su
https://dottor_blazorai.dev.localhost:18172 e la web app su https://localhost:7032.

Se il browser mostra `ERR_CONNECTION_REFUSED` sulla dashboard, la porta potrebbe essere in un
intervallo riservato da Windows (Hyper-V/WinNAT): il log DCP riporta `bind: An attempt was made
to access a socket in a way forbidden by its access permissions`. Verifica con
`netsh int ipv4 show excludedportrange protocol=tcp` e, se serve, cambia la porta in
`Dottor.BlazorAI.AppHost/Properties/launchSettings.json`.

## Copione delle demo

- **Demo 1 e 2** hanno lo stesso prompt precompilato e lo stesso spazio per il risultato:
  premi "Prepara il piano" in entrambe per mostrare la differenza.
- **Demo 3 e 4** hanno due lettere di esempio (link "Esempi pronti"), con mittente, desiderio e
  ambientazione diversi, così riassunto, smistamento e immagine generata cambiano in modo evidente:
  - `Dottor.BlazorAI.Web/wwwroot/samples/lettera-logistica-polo-nord.pdf`: l'Ufficio logistica
    chiede la slitta sopra Tokyo innevata;
  - `Dottor.BlazorAI.Web/wwwroot/samples/lettera-sofia-venezia.pdf`: la letterina di Sofia, 8 anni,
    da Venezia (telescopio, gondole, acqua alta).
- **Demo 4 – vedere "In coda"**: il worker elabora un job alla volta e un job in attesa di
  approvazione blocca la coda. Avvia due richieste: la seconda resta "In coda" finché la prima
  non viene approvata o rifiutata.
- **Demo 4 – uscire e tornare**: apri "Registro consegne" durante l'elaborazione, poi "Apri"
  (o "Approva") sulla riga. Lo stato viene ricostruito dal database e l'approvazione resta
  rispondibile.

## Limiti voluti della Demo 4

La coda è in-memory (`Channel<T>`):
- i job non sopravvivono al riavvio del processo;
- gli eventi live persi mentre si è fuori pagina non vengono riprodotti (si rilegge lo stato da SQL);
- il Job ID è visibile solo nella sessione che ha avviato il job;
- se nessuno è in ascolto quando serve l'approvazione, viene inviata una email (visibile in Mailpit).
