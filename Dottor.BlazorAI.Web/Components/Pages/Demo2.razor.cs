namespace Dottor.BlazorAI.Web.Components.Pages;

using Dottor.BlazorAI.Web.Components.Shared;
using Markdig;
using Markdown.ColorCode;

public partial class Demo2
{
    private string _prompt = DemoPrompts.DeliveryPlan;
    private string _answer = string.Empty;
    private string? _error;
    private bool _isStreaming;
    private bool _wasCancelled;
    private CancellationTokenSource? _cancellation;

    private static readonly MarkdownPipeline _markdownPipeline = new MarkdownPipelineBuilder()
        .UseAdvancedExtensions()
        .UseColorCode()
        .Build();

    private string StatusLabel =>
        _isStreaming ? "In diretta" :
        _wasCancelled ? "Interrotto" :
        _error is not null ? "Errore" :
        _answer.Length > 0 ? "Piano pronto" :
        "Pronto";

    private StatusTone StatusTone =>
        _isStreaming ? StatusTone.Active :
        _wasCancelled ? StatusTone.Warning :
        _error is not null ? StatusTone.Danger :
        _answer.Length > 0 ? StatusTone.Success :
        StatusTone.Idle;

    private async Task AskAsync()
    {
        _cancellation?.Dispose();
        _cancellation = new CancellationTokenSource();
        _answer = string.Empty;
        _error = null;
        _wasCancelled = false;
        _isStreaming = true;

        try
        {
            // IAsyncEnumerable<T>: every chunk is rendered as soon as it arrives.
            await foreach (var text in Chat.AskStreamingAsync(_prompt, _cancellation.Token))
            {
                _answer += text;
#pragma warning disable BL0012 // Needed: re-render after each chunk, not only at the end.
                StateHasChanged();
#pragma warning restore BL0012
            }
        }
        catch (OperationCanceledException)
        {
            _wasCancelled = true;
            _error = "Generazione interrotta.";
        }
        catch (Exception ex)
        {
            _error = ex.Message;
        }
        finally
        {
            _isStreaming = false;
        }
    }

    private void Stop() => _cancellation?.Cancel();

    public ValueTask DisposeAsync()
    {
        _cancellation?.Cancel();
        _cancellation?.Dispose();
        return ValueTask.CompletedTask;
    }
}
