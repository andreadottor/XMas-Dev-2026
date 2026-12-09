using Dottor.BlazorAI.Web.Pipeline;

namespace Dottor.BlazorAI.Web.Background;

/// <summary>
/// Facade used by the UI to start a background document processing job and to observe its progress.
/// It coordinates the <see cref="DocumentProcessingQueue"/> (work handoff) and the
/// <see cref="DocumentUpdateHub"/> (ephemeral live updates).
/// </summary>
/// <remarks>
/// Data flow reference: injected in <b>Demo 4</b> (<c>/demo4</c>). The page calls <see cref="StartAsync"/>
/// right after uploading the PDF and then consumes <see cref="WatchAsync"/> to render live progress.
/// </remarks>
public sealed class DocumentJobService(DocumentProcessingQueue queue,
                                       DocumentUpdateHub updates,
                                       DocumentPipelineService pipeline)
{
    /// <summary>
    /// Creates a new job and enqueues the document for background processing.
    /// </summary>
    /// <param name="documentId">Identifier of the document to process.</param>
    /// <param name="ct">Token used to cancel the enqueue operation.</param>
    /// <returns>The identifier of the created job, used to watch its progress.</returns>
    public async Task<Guid> StartAsync(Guid documentId, CancellationToken ct = default)
    {
        var jobId = Guid.NewGuid();
        await queue.EnqueueAsync(new(jobId, documentId), ct);
        return jobId;
    }

    /// <summary>
    /// Registers for updates before loading a fresh snapshot of the document.
    /// </summary>
    public IAsyncEnumerable<PipelineUpdate> WatchAsync(Guid documentId,
                                                       Func<CancellationToken, Task<bool>> restoreSnapshot,
                                                       CancellationToken ct)
    {
        return updates.SubscribeAsync(documentId, restoreSnapshot, ct);
    }

    /// <summary>
    /// Forwards a human response to the same workflow run used by the background worker.
    /// </summary>
    public Task RespondAsync(Guid documentId,
                             bool approved,
                             string? prompt,
                             CancellationToken ct = default)
    {
        return pipeline.RespondAsync(documentId, approved, prompt, ct);
    }
}
