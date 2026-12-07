namespace Dottor.BlazorAI.Web.Components.Pages;

using Dottor.BlazorAI.Web.Components.Shared;
using Markdig;
using Markdown.ColorCode;

public partial class Demo1
{
    private string _prompt = DemoPrompts.DeliveryPlan;
    private string? _answer;
    private string? _error;
    private bool _isLoading;

    private static readonly MarkdownPipeline _markdownPipeline = new MarkdownPipelineBuilder()
        .UseAdvancedExtensions()
        .UseColorCode()
        .Build();

    private string StatusLabel =>
        _isLoading ? "Preparazione del piano…" :
        _error is not null ? "Errore" :
        _answer is not null ? "Piano pronto" :
        "Pronto";

    private StatusTone StatusTone =>
        _isLoading ? StatusTone.Active :
        _error is not null ? StatusTone.Danger :
        _answer is not null ? StatusTone.Success :
        StatusTone.Idle;

    private async Task AskAsync()
    {
        _isLoading = true;
        _answer = null;
        _error = null;

        try
        {
            // Task<T>: the UI can only show a spinner until the whole answer is ready.
            _answer = await Chat.AskAsync(_prompt, CancellationToken.None);
        }
        catch (Exception ex)
        {
            _error = ex.Message;
        }
        finally
        {
            _isLoading = false;
        }
    }
}
