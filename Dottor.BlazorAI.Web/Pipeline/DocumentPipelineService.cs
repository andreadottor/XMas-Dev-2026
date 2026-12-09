using System.Collections.Concurrent;
using System.Runtime.CompilerServices;
using System.Threading.Channels;
using Dottor.BlazorAI.Web.Agents;
using Dottor.BlazorAI.Web.Services;
using Microsoft.Agents.AI.Workflows;

namespace Dottor.BlazorAI.Web.Pipeline;

public sealed class DocumentPipelineService(
                        DocumentService documents, 
                        DocumentTextExtractor textExtractor, 
                        LetterAnalysisAgent letterAnalysis,
                        IllustratorAgent illustrator,
                        DocumentImageGenerator imageGenerator, 
                        ILogger<DocumentPipelineService> logger)
{
    private readonly ConcurrentDictionary<Guid, PendingApproval> _pendingApprovals = new();

    public async IAsyncEnumerable<PipelineUpdate> ProcessAsync(Guid documentId, [EnumeratorCancellation] CancellationToken ct)
    {
        // Tool activity and workflow lifecycle updates share the same live stream.
        using var lifetime = CancellationTokenSource.CreateLinkedTokenSource(ct);
        var updates        = Channel.CreateUnbounded<PipelineUpdate>();
        var producer       = ProduceUpdatesAsync(documentId, updates.Writer, lifetime.Token);
        try
        {
            await foreach (var update in updates.Reader.ReadAllAsync())
            {
                yield return update;
            }
        }
        finally
        {
            await lifetime.CancelAsync();
            await producer;
        }
    }

    private async Task ProduceUpdatesAsync(Guid documentId, ChannelWriter<PipelineUpdate> writer, CancellationToken ct)
    {
        async Task ReportAsync(AgentActivity activity, CancellationToken token)
        {
            await documents.SaveAgentActivityAsync(documentId, activity, token);
            await writer.WriteAsync(PipelineUpdate.ForActivity(activity), token);
        }

        try
        {
            await foreach (var update in RunWorkflowAsync(documentId, ReportAsync, ct))
            {
                await writer.WriteAsync(update);
            }

            writer.TryComplete();
        }
        catch (Exception ex)
        {
            writer.TryComplete(ex);
        }
    }

    private async IAsyncEnumerable<PipelineUpdate> RunWorkflowAsync(
        Guid documentId,
        Func<AgentActivity, CancellationToken, Task> report,
        [EnumeratorCancellation] CancellationToken ct)
    {
        await documents.MarkProcessingAsync(documentId, ct);
        yield return new("Upload", PipelineUpdateStatus.Completed, "PDF salvato nel database");

        var workflow           = BuildWorkflow(report);
        await using var run    = await InProcessExecution.RunStreamingAsync(workflow, new PipelineState(documentId), cancellationToken: ct);
        await using var events = run.WatchStreamAsync(ct).GetAsyncEnumerator(ct);
        var failureReported = false;

        try
        {
            while (true)
            {
                WorkflowEvent? workflowEvent = null;
                Exception? moveError         = null;
                var hasEvent                 = false;

                try
                {
                    hasEvent = await events.MoveNextAsync();
                    if (hasEvent)
                    {
                        workflowEvent = events.Current;
                    }
                }
                catch (Exception ex)
                {
                    moveError = ex;
                }

                // 1. Cancellazione
                if (ct.IsCancellationRequested || moveError is OperationCanceledException)
                {
                    await documents.MarkCancelledAsync(documentId, CancellationToken.None);
                    logger.LogInformation("Document pipeline cancelled for {DocumentId}", documentId);
                    yield return new("Pipeline", PipelineUpdateStatus.Cancelled, "Elaborazione annullata.");
                    yield break;
                }

                // 2. Errore
                if (moveError is not null)
                {
                    var message = ErrorMessage(moveError);
                    await documents.MarkFailedAsync(documentId, message, CancellationToken.None);
                    logger.LogError(moveError, "Document pipeline failed for {DocumentId}", documentId);
                    if (!failureReported)
                    {
                        yield return new("Pipeline", PipelineUpdateStatus.Failed, message);
                    }
                    yield break;
                }

                if (!hasEvent)
                {
                    yield break;
                }

                // 3. Richiesta di approvazione (human-in-the-loop)
                if (workflowEvent is RequestInfoEvent requestEvent && requestEvent.Request.TryGetDataAs<ImageApprovalRequest>(out var request))
                {
                    if (!_pendingApprovals.TryAdd(documentId, new(run, requestEvent.Request)))
                    {
                        throw new InvalidOperationException("Esiste già una richiesta di approvazione per il documento.");
                    }

                    await documents.SaveImagePromptAsync(documentId, request.Prompt, ct);
                    yield return new(
                        "Approval",
                        PipelineUpdateStatus.WaitingForApproval,
                        "In attesa dell’approvazione di Babbo Natale.",
                        ImagePrompt: request.Prompt,
                        RequestId: requestEvent.Request.RequestId);
                    continue;
                }

                // 4. Evento normale → update
                var update = Map(workflowEvent!);
                if (update is not null)
                {
                    if (update.Status == PipelineUpdateStatus.Failed && failureReported)
                    {
                        continue;
                    }

                    failureReported = update.Status == PipelineUpdateStatus.Failed;
                    yield return update;
                }
            }
        }
        finally
        {
            _pendingApprovals.TryRemove(documentId, out _);
        }
    }

    public async Task RespondAsync(Guid documentId, bool approved, string? prompt, CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();

        if (!_pendingApprovals.TryGetValue(documentId, out var pending))
        {
            throw new InvalidOperationException("Il workflow non è in attesa di approvazione.");
        }

        var effectivePrompt = approved ? prompt?.Trim() : null;
        if (approved && string.IsNullOrWhiteSpace(effectivePrompt))
        {
            throw new InvalidOperationException("Il prompt approvato non può essere vuoto.");
        }

        if (Interlocked.Exchange(ref pending.Responding, 1) != 0)
        {
            throw new InvalidOperationException("La richiesta di approvazione ha già ricevuto una risposta.");
        }

        try
        {
            var response = pending.Request.CreateResponse(new ImageApprovalDecision(documentId, approved, effectivePrompt));
            await pending.Run.SendResponseAsync(response);
        }
        catch
        {
            Volatile.Write(ref pending.Responding, 0);
            throw;
        }

        _pendingApprovals.TryRemove(new KeyValuePair<Guid, PendingApproval>(documentId, pending));
    }

    private Workflow BuildWorkflow(Func<AgentActivity, CancellationToken, Task> report)
    {
        Func<PipelineState, CancellationToken, ValueTask<PipelineState>> extract        = ExtractTextAsync;
        Func<PipelineState, CancellationToken, ValueTask<PipelineState>> analyze        = (state, ct) => AnalyzeLetterAsync(state, report, ct);
        Func<PipelineState, CancellationToken, ValueTask<ImageApprovalRequest>> createPrompt   = GenerateImagePromptAsync;
        Func<ImageApprovalDecision, CancellationToken, ValueTask<PipelineState>> applyApproval = ApplyApprovalAsync;
        Func<PipelineState, CancellationToken, ValueTask<PipelineState>> generateImage = GenerateImageAsync;
        Func<PipelineState, CancellationToken, ValueTask<PipelineState>> reject        = RejectAsync;
        Func<PipelineState, CancellationToken, ValueTask<PipelineState>> complete      = CompleteAsync;

        var extractExecutor       = extract.BindAsExecutor("ExtractText");
        var analysisExecutor      = analyze.BindAsExecutor("LetterAnalysis");
        var promptExecutor        = createPrompt.BindAsExecutor("ImagePrompt");
        var approvalPort          = RequestPort.Create<ImageApprovalRequest, ImageApprovalDecision>("ImageApproval");
        var approvalExecutor      = approvalPort.BindAsExecutor();
        var applyApprovalExecutor = applyApproval.BindAsExecutor("Approval");
        var imageExecutor         = generateImage.BindAsExecutor("Image");
        var rejectExecutor        = reject.BindAsExecutor("Rejected");
        var completeExecutor      = complete.BindAsExecutor("Complete");

        return new WorkflowBuilder(extractExecutor)
            .AddEdge(extractExecutor, analysisExecutor)
            .AddEdge(analysisExecutor, promptExecutor)
            .AddEdge(promptExecutor, approvalExecutor)
            .AddEdge(approvalExecutor, applyApprovalExecutor)
            .AddEdge<PipelineState>(applyApprovalExecutor, imageExecutor, state => state?.IsApproved == true)
            .AddEdge<PipelineState>(applyApprovalExecutor, rejectExecutor, state => state?.IsApproved == false)
            .AddEdge(imageExecutor, completeExecutor)
            .AddEdge(rejectExecutor, completeExecutor)
            .WithOutputFrom(completeExecutor)
            .Build();
    }

    private async ValueTask<PipelineState> ExtractTextAsync(PipelineState state, CancellationToken ct)
    {
        return await RunStepAsync("ExtractText", state.DocumentId, async () =>
        {
            var document = await documents.GetAsync(state.DocumentId, ct)
                ?? throw new InvalidOperationException("Documento non trovato.");
            var text = textExtractor.Extract(document.PdfContent);
            await documents.SaveExtractedTextAsync(state.DocumentId, text, ct);
            return state with { ExtractedText = text };
        });
    }

    private async ValueTask<PipelineState> AnalyzeLetterAsync(PipelineState state,
                                                              Func<AgentActivity, CancellationToken, Task> report,
                                                              CancellationToken ct)
    {
        return await RunStepAsync("LetterAnalysis", state.DocumentId, async () =>
        {
            var analysis = await letterAnalysis.AnalyzeAsync(state.ExtractedText!, report, ct);
            await documents.SaveLetterAnalysisAsync(state.DocumentId, analysis, ct);
            return state with { Analysis = analysis };
        });
    }

    private async ValueTask<ImageApprovalRequest> GenerateImagePromptAsync(PipelineState state, CancellationToken ct)
    {
        return await RunStepAsync("ImagePrompt", state.DocumentId, async () =>
        {
            var prompt = await illustrator.CreatePromptAsync(state.Analysis!, ct);
            return new ImageApprovalRequest(state.DocumentId, prompt);
        });
    }

    private async ValueTask<PipelineState> ApplyApprovalAsync(ImageApprovalDecision decision, CancellationToken ct)
    {
        return await RunStepAsync("Approval", decision.DocumentId, async () =>
        {
            if (!decision.Approved)
            {
                await documents.RejectImagePromptAsync(decision.DocumentId, ct);
                return new PipelineState(decision.DocumentId);
            }

            await documents.ApproveImagePromptAsync(decision.DocumentId, decision.Prompt!, ct);
            return new PipelineState(decision.DocumentId, IsApproved: true, ApprovedImagePrompt: decision.Prompt);
        });
    }

    private async ValueTask<PipelineState> GenerateImageAsync(PipelineState state, CancellationToken ct)
    {
        return await RunStepAsync("Image", state.DocumentId, async () =>
        {
            var image = await imageGenerator.GenerateAsync(state.ApprovedImagePrompt!, ct);
            await documents.SaveImageAsync(state.DocumentId, image.Content, image.ContentType, ct);
            return state;
        });
    }

    private ValueTask<PipelineState> RejectAsync(PipelineState state, CancellationToken ct) 
        => new(RunStepAsync("Rejected", state.DocumentId, () => Task.FromResult(state)));

    private async ValueTask<PipelineState> CompleteAsync(PipelineState state, CancellationToken ct)
    {
        return await RunStepAsync("Complete", state.DocumentId, async () =>
        {
            if (state.IsApproved)
            {
                await documents.MarkCompletedAsync(state.DocumentId, ct);
            }

            return state;
        });
    }

    private async Task<T> RunStepAsync<T>(string step, Guid documentId, Func<Task<T>> action)
    {
        logger.LogInformation("Starting {Step} for document {DocumentId}", step, documentId);
        try
        {
            var result = await action();
            logger.LogInformation("Completed {Step} for document {DocumentId}", step, documentId);
            return result;
        }
        catch (OperationCanceledException)
        {
            logger.LogInformation("Cancelled {Step} for document {DocumentId}", step, documentId);
            await documents.MarkCancelledAsync(documentId, CancellationToken.None);
            throw;
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Failed {Step} for document {DocumentId}", step, documentId);
            await documents.MarkFailedAsync(documentId, ex.Message, CancellationToken.None);
            throw;
        }
    }

    private static PipelineUpdate? Map(WorkflowEvent workflowEvent) => workflowEvent switch
    {
        ExecutorInvokedEvent started when started.ExecutorId != "ImageApproval" 
                                         => new(started.ExecutorId, PipelineUpdateStatus.Started, started.ExecutorId switch
                                         {
                                             "LetterAnalysis" => "Analisi della letterina in corso…",
                                             "ImagePrompt" => "Preparazione dell’illustrazione…",
                                             _ => null
                                         }),
        ExecutorCompletedEvent completed => Completed(completed.ExecutorId, completed.Data),
        ExecutorFailedEvent failed       => new(failed.ExecutorId, PipelineUpdateStatus.Failed, ErrorMessage(failed.Data)),
        WorkflowErrorEvent error         => new("Pipeline", PipelineUpdateStatus.Failed, ErrorMessage(error.Exception)),
        _ => null
    };

    private static PipelineUpdate? Completed(string step, object? data)
    {
        if (step == "ImageApproval")
        {
            return null;
        }

        var state   = data as PipelineState;
        var request = data as ImageApprovalRequest;
        var status  = (step is "Approval" or "Rejected") && state?.IsApproved == false
                        ? PipelineUpdateStatus.Rejected
                        : PipelineUpdateStatus.Completed;

        return new(
            step,
            status,
            DisplayName(step),
            step == "LetterAnalysis" ? state?.Analysis?.Summary : null,
            step == "LetterAnalysis" ? state?.Analysis?.Category : null,
            step == "Image",
            step == "ImagePrompt" ? request?.Prompt : step == "Approval" ? state?.ApprovedImagePrompt : null,
            RequestedGifts: step == "LetterAnalysis" ? state?.Analysis?.RequestedGifts : null);
    }

    private static string DisplayName(string step) => step switch
    {
        "ExtractText"    => "Testo estratto",
        "LetterAnalysis" => "Smistamento completato",
        "ImagePrompt"    => "Prompt immagine generato",
        "Approval"       => "Approvazione ricevuta",
        "Image"          => "Immagine generata",
        "Rejected"       => "Generazione immagine rifiutata",
        "Complete"       => "Elaborazione completata",
        _                => step
    };

    private static string ErrorMessage(object? error) 
        => error switch
            {
                Exception exception => exception.GetBaseException().Message,
                null                => "Pipeline non riuscita",
                _                   => error.ToString() ?? "Pipeline non riuscita"
            };

    private sealed record PipelineState(
        Guid DocumentId,
        string? ExtractedText = null,
        LetterAnalysis? Analysis = null,
        bool IsApproved = false,
        string? ApprovedImagePrompt = null);

    private sealed record ImageApprovalRequest(Guid DocumentId, string Prompt);

    private sealed record ImageApprovalDecision(Guid DocumentId, bool Approved, string? Prompt);

    private sealed record PendingApproval(StreamingRun Run, ExternalRequest Request)
    {
        public int Responding;
    }
}
