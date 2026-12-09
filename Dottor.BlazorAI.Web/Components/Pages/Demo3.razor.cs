namespace Dottor.BlazorAI.Web.Components.Pages;

using Dottor.BlazorAI.Web.Components.Shared;
using Dottor.BlazorAI.Web.Pipeline;
using Dottor.BlazorAI.Web.Services;
using Microsoft.AspNetCore.Components.Forms;

public partial class Demo3
{
    private readonly List<PipelineUpdate> _updates = [];
    private CancellationTokenSource? _cancellation;
    private Guid? _documentId;
    private string? _fileName;
    private string? _summary;
    private string? _category;
    private string? _imagePrompt;
    private string? _error;
    private bool _imageAvailable;
    private bool _approvalPending;
    private bool _approvalResponsePending;
    private bool _isProcessing;

    private string StatusLabel =>
        _isProcessing && _approvalPending ? "In attesa di approvazione" :
        _isProcessing ? "In corso" :
        _error is not null ? "Errore" :
        _updates.Count > 0 ? "Pipeline completata" :
        "Pronto";

    private StatusTone StatusTone =>
        _isProcessing && _approvalPending ? StatusTone.Warning :
        _isProcessing ? StatusTone.Active :
        _error is not null ? StatusTone.Danger :
        _updates.Count > 0 ? StatusTone.Success :
        StatusTone.Idle;

    private async Task ProcessAsync(InputFileChangeEventArgs args)
    {
        Reset();
        _cancellation = new CancellationTokenSource();
        _isProcessing = true;
        _fileName     = args.File.Name;

        try
        {
            await using var stream = args.File.OpenReadStream(DocumentService.MaxPdfSize, _cancellation.Token);
            _documentId = await Documents.SaveUploadAsync(
                args.File.Name,
                args.File.ContentType,
                stream,
                _cancellation.Token);

            // Every workflow event becomes a PipelineUpdate rendered as soon as it arrives.
            await foreach (var update in Pipeline.ProcessAsync(_documentId.Value, _cancellation.Token))
            {
                Apply(update);
                StateHasChanged();
            }
        }
        catch (OperationCanceledException)
        {
            _error = "Elaborazione annullata.";
        }
        catch (Exception ex)
        {
            _error = ex.Message;
            if (_documentId is not null)
            {
                await Documents.MarkFailedAsync(_documentId.Value, ex.Message);
            }
        }
        finally
        {
            _isProcessing = false;
        }
    }

    private void Apply(PipelineUpdate update)
    {
        update.ApplyTo(_updates);
        if (update.Activity is not null)
        {
            return;
        }

        _summary          = update.Summary ?? _summary;
        _category         = update.Category ?? _category;
        _imagePrompt      = update.ImagePrompt ?? _imagePrompt;
        _imageAvailable   |= update.ImageAvailable;

        if (update.Step == "Approval" || update.Status is PipelineUpdateStatus.Failed or PipelineUpdateStatus.Cancelled)
            _approvalPending = update.Status == PipelineUpdateStatus.WaitingForApproval;
        
        if (update.Status == PipelineUpdateStatus.Failed) 
            _error = update.Message;
    }

    private async Task ApproveAsync(string prompt) => await RespondAsync(true, prompt);

    private async Task RejectAsync() => await RespondAsync(false, null);

    private async Task RespondAsync(bool approved, string? prompt)
    {
        if (_documentId is null || _approvalResponsePending) return;

        _approvalResponsePending = true;
        _error                   = null;

        try
        {
            await Pipeline.RespondAsync(_documentId.Value, approved, prompt, _cancellation?.Token ?? default);
        }
        catch (Exception ex)
        {
            _error = ex.Message;
        }
        finally
        {
            _approvalResponsePending = false;
        }
    }

    private void Reset()
    {
        _cancellation?.Cancel();
        _cancellation?.Dispose();
        _updates.Clear();
        _documentId              = null;
        _summary                 = null;
        _category                = null;
        _imagePrompt             = null;
        _error                   = null;
        _imageAvailable          = false;
        _approvalPending         = false;
        _approvalResponsePending = false;
    }

    public ValueTask DisposeAsync()
    {
        _cancellation?.Cancel();
        _cancellation?.Dispose();
        return ValueTask.CompletedTask;
    }
}
