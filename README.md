# Centrale operativa di Babbo Natale

Demo Blazor della sessione XmasDev 2026
**"Non lasciare Babbo Natale davanti a uno spinner: Blazor, streaming e agenti AI"**.

| # | Route | Pagina | Concetto |
|---|---|---|---|
| 1 | `/demo1` | Piano completo | `Task<T>`: spinner, poi risposta completa |
| 2 | `/demo2` | Piano in diretta | `IAsyncEnumerable<T>` + `await foreach` |
| 3 | `/demo3` | Pipeline dello smistamento | Agenti, tool calling in diretta e approvazione umana |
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

Il deployment chat deve supportare function calling e output strutturato. `ImageModel` è un
deployment separato della MAI Images API di Foundry sulla stessa risorsa di `AI:OpenAI:Endpoint`.

## Avvio

```powershell
dotnet run --project Dottor.BlazorAI.AppHost
# oppure: aspire run
```


