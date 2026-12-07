using System.Text.Json;
using Dottor.BlazorAI.Web.Agents;
using Dottor.BlazorAI.Web.Data;
using Dottor.BlazorAI.Web.Pipeline;
using Dottor.BlazorAI.Web.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace Dottor.BlazorAI.Tests;

public sealed class DocumentPipelineTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task StreamsCatalogActivityBeforeAnalysisEndsAndWaitsForHumanDecision(bool approve)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(15));
        var ct = timeout.Token;
        var options = new DbContextOptionsBuilder<AppDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options;
        var documents = new DocumentService(new PooledDbContextFactory<AppDbContext>(options));
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(
            new Dictionary<string, string?> { ["AI:OpenAI:ApiKey"] = "test-placeholder" }).Build();
        using var chat = new CatalogChatClient();
        using var images = new DocumentImageGenerator(configuration);
        var pipeline = new DocumentPipelineService(documents, new DocumentTextExtractor(),
            new LetterAnalysisAgent(chat, new ToyCatalog(), configuration), new IllustratorAgent(chat),
            images, NullLogger<DocumentPipelineService>.Instance);
        const string fileName = "lettera-sofia-venezia.pdf";
        await using var pdf = File.OpenRead(Path.Combine(AppContext.BaseDirectory, fileName));
        var documentId = await documents.SaveUploadAsync(fileName, "application/pdf", pdf, ct);

        List<AgentActivity> results = [];
        List<PipelineUpdate> timeline = [];
        var approvalReceived = false;
        await foreach (var update in pipeline.ProcessAsync(documentId, ct))
        {
            update.ApplyTo(timeline);
            if (update.Activity is { Result: { } result } activity)
            {
                results.Add(activity);
                if (activity.Tool == "SearchToyCatalog" && result.Contains("Telescopio junior") && results.Count == 1)
                {
                    Assert.False(chat.AllowAvailability.Task.IsCompleted);
                    var inProgress = await documents.GetAsync(documentId, ct);
                    Assert.Null(inProgress!.Summary);
                    Assert.Contains(activity, inProgress.AgentActivities!);
                    chat.AllowAvailability.SetResult();
                }
            }

            if (update.Status == PipelineUpdateStatus.WaitingForApproval)
            {
                approvalReceived = true;
                var snapshot = await documents.GetAsync(documentId, ct);
                Assert.Equal(DocumentStatus.WaitingForApproval, snapshot!.Status);
                Assert.Equal(update.ImagePrompt, snapshot.GeneratedImagePrompt);
                Assert.Null(snapshot.GeneratedImage);
                Assert.Equal("Binocolo astronomico junior", Assert.Single(snapshot.RequestedGifts!).Alternative);
                Assert.Equal(4, snapshot.AgentActivities!.Length);
                await pipeline.RespondAsync(documentId, approve, approve ? "  Prompt modificato  " : null, ct);
            }
        }

        Assert.True(approvalReceived);
        Assert.Contains(results, activity => activity.Result == "Telescopio junior: non disponibile.");
        Assert.Contains(results, activity => activity.Result == "Binocolo astronomico junior: disponibile.");
        var final = await documents.GetAsync(documentId, ct);
        if (approve)
        {
            Assert.Equal("Prompt modificato", final!.ApprovedImagePrompt);
            Assert.Equal(ApprovalStatus.Approved, final.ApprovalStatus);
            // The image executor is reached only here and fails locally without a deployment.
            Assert.Contains(timeline, update => update.Step == "Image" && update.Status == PipelineUpdateStatus.Failed);
        }
        else
        {
            Assert.Equal(DocumentStatus.Rejected, final!.Status);
            Assert.DoesNotContain(timeline, update => update.Step == "Image");
        }
    }

    private sealed class CatalogChatClient : IChatClient
    {
        private int _turn;
        public TaskCompletionSource AllowAvailability { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public async Task<ChatResponse> GetResponseAsync(IEnumerable<ChatMessage> messages, ChatOptions? options = null,
            CancellationToken cancellationToken = default)
        {
            if (options?.Tools is not { Count: > 0 })
            {
                Assert.Contains("Binocolo astronomico junior", messages.Last().Text);
                return new(new ChatMessage(ChatRole.Assistant, "A junior astronomy binocular in snowy Venice."));
            }

            Assert.NotNull(options.ResponseFormat);
            var turn = ++_turn;
            if (turn == 2)
            {
                await AllowAvailability.Task.WaitAsync(cancellationToken);
            }

            return turn switch
            {
                1 => Call(turn, "SearchToyCatalog", "query", "telescopio"),
                2 => Call(turn, "CheckToyAvailability", "toyId", "telescopio-junior"),
                3 => Call(turn, "SearchToyCatalog", "query", "astronomia"),
                4 => Call(turn, "CheckToyAvailability", "toyId", "binocolo-astronomico"),
                _ => new(new ChatMessage(ChatRole.Assistant, JsonSerializer.Serialize(
                    new LetterAnalysis("Una lettera da Venezia.", "Astronomia",
                        [new("Telescopio", null, "Binocolo astronomico junior")]), JsonSerializerOptions.Web)))
            };
        }

        private static ChatResponse Call(int turn, string tool, string argument, string value) =>
            new(new ChatMessage(ChatRole.Assistant,
                [new FunctionCallContent(turn.ToString(), tool, new Dictionary<string, object?> { [argument] = value })]));

        public IAsyncEnumerable<ChatResponseUpdate> GetStreamingResponseAsync(IEnumerable<ChatMessage> messages,
            ChatOptions? options = null, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public object? GetService(Type serviceType, object? serviceKey = null) =>
            serviceKey is null && serviceType.IsInstanceOfType(this) ? this : null;

        public void Dispose() { }
    }
}
