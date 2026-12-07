using Dottor.BlazorAI.Web.Background;
using Dottor.BlazorAI.Web.Pipeline;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace Dottor.BlazorAI.Tests;

public sealed class PipelineUpdateTests
{
    [Fact]
    public void CompletedActivitiesSurviveReplayOfOlderUpdates()
    {
        List<PipelineUpdate> timeline = [];
        var call = new AgentActivity(Guid.NewGuid(), "SearchToyCatalog", null);
        var secondCall = call with { CallId = Guid.NewGuid() };
        var firstResult = call with { Result = "Trovati: Telescopio junior." };

        new PipelineUpdate("LetterAnalysis", PipelineUpdateStatus.Started).ApplyTo(timeline);
        PipelineUpdate.ForActivity(firstResult).ApplyTo(timeline);
        PipelineUpdate.ForActivity(call).ApplyTo(timeline);
        PipelineUpdate.ForActivity(secondCall).ApplyTo(timeline);
        new PipelineUpdate("LetterAnalysis", PipelineUpdateStatus.Completed).ApplyTo(timeline);

        Assert.Collection(timeline,
            update => Assert.Equal(PipelineUpdateStatus.Completed, update.Status),
            update => Assert.Equal(firstResult, update.Activity),
            update => Assert.Equal(secondCall, update.Activity));
    }

    [Fact]
    public async Task SubscriptionBuffersApprovalWhileSnapshotIsLoading()
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        var hub = new DocumentUpdateHub(NullLogger<DocumentUpdateHub>.Instance);
        var documentId = Guid.NewGuid();
        var loading = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var loaded = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var approval = new PipelineUpdate("Approval", PipelineUpdateStatus.WaitingForApproval);

        await using var updates = hub.SubscribeAsync(documentId, async ct =>
        {
            loading.SetResult();
            await loaded.Task.WaitAsync(ct);
            return true;
        }, timeout.Token).GetAsyncEnumerator();

        var next = updates.MoveNextAsync().AsTask();
        await loading.Task.WaitAsync(timeout.Token);
        Assert.Equal(1, await hub.PublishAsync(documentId, approval, timeout.Token));
        hub.Complete(documentId);
        loaded.SetResult();

        Assert.True(await next);
        Assert.Equal(approval, updates.Current);
        Assert.False(await updates.MoveNextAsync());
        Assert.False(hub.HasSubscribers(documentId));
    }
}
