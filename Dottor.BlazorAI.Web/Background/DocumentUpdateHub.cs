using System.Runtime.CompilerServices;
using System.Threading.Channels;
using Dottor.BlazorAI.Web.Pipeline;

namespace Dottor.BlazorAI.Web.Background;

/// <summary>Fans out live updates to the pages currently watching a document.</summary>
public sealed class DocumentUpdateHub(ILogger<DocumentUpdateHub> logger)
{
    private readonly object _gate = new();
    private readonly Dictionary<Guid, HashSet<Channel<PipelineUpdate>>> _documents = new();

    public bool HasSubscribers(Guid documentId)
    {
        lock (_gate)
        {
            return _documents.ContainsKey(documentId);
        }
    }

    public async IAsyncEnumerable<PipelineUpdate> SubscribeAsync(
        Guid documentId,
        Func<CancellationToken, Task<bool>> restoreSnapshot,
        [EnumeratorCancellation] CancellationToken ct)
    {
        var channel = Channel.CreateUnbounded<PipelineUpdate>();
        lock (_gate)
        {
            if (!_documents.TryGetValue(documentId, out var subscribers))
            {
                _documents.Add(documentId, subscribers = []);
            }

            subscribers.Add(channel);
        }

        try
        {
            // Updates during the SQL read are buffered, including the approval request.
            if (await restoreSnapshot(ct))
            {
                await foreach (var update in channel.Reader.ReadAllAsync(ct))
                {
                    yield return update;
                }
            }
        }
        finally
        {
            lock (_gate)
            {
                if (_documents.TryGetValue(documentId, out var subscribers) &&
                    subscribers.Remove(channel) && subscribers.Count == 0)
                {
                    _documents.Remove(documentId);
                }
            }
        }
    }

    public Task<int> PublishAsync(Guid documentId, PipelineUpdate update, CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();
        var delivered = 0;
        lock (_gate)
        {
            if (_documents.TryGetValue(documentId, out var subscribers))
            {
                delivered = subscribers.Count(channel => channel.Writer.TryWrite(update));
            }
        }

        logger.LogInformation("Published {Step}/{Status} for document {DocumentId} to {SubscriberCount} subscriber(s)", update.Step, update.Status, documentId, delivered);
        return Task.FromResult(delivered);
    }

    public void Complete(Guid documentId)
    {
        lock (_gate)
        {
            if (_documents.Remove(documentId, out var subscribers))
            {
                foreach (var channel in subscribers)
                {
                    channel.Writer.TryComplete();
                }
            }
        }
    }
}
