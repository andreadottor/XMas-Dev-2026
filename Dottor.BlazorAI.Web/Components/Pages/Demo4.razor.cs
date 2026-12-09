namespace Dottor.BlazorAI.Web.Components.Pages;

using Dottor.BlazorAI.Web.Components.Shared;
using Dottor.BlazorAI.Web.Data;
using Dottor.BlazorAI.Web.Pipeline;
using Dottor.BlazorAI.Web.Services;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Forms;

public partial class Demo4
{
    [Parameter] public Guid? Id { get; set; }

    private readonly List<PipelineUpdate> _updates = [];
    private CancellationTokenSource? _watchCancellation;
    private Guid? _loadedId;
    private Guid? _documentId;
    private Guid? _jobId;
    private string? _fileName;
    private string? _summary;
    private string? _category;
    private string? _imagePrompt;
    private string? _error;
    private DocumentStatus? _persistentStatus;
    private bool _imageAvailable;
    private bool _approvalPending;
    private bool _approvalResponsePending;
    private bool _isListening;
    private bool _isStarting;
    private bool _subscribeAfterRender;

    protected override async Task OnParametersSetAsync()
    {
        if (Id is null)
        {
            if (_loadedId is not null)
            {
                Reset();
            }

            return;
        }

        if (Id == _loadedId)
        {
            return;
        }

        StopWatching();
        _loadedId = Id;
        var document = await Documents.GetAsync(Id.Value);
        if (document is null)
        {
            _error = "Documento non trovato.";
            return;
        }

        RestoreFromDatabase(document);
        _subscribeAfterRender = IsActiveStatus(document.Status);
    }

    protected override Task OnAfterRenderAsync(bool firstRender)
    {
        if (_subscribeAfterRender && _documentId is not null)
        {
            _subscribeAfterRender = false;
            StartWatching(_documentId.Value);
        }

        return Task.CompletedTask;
    }

    private async Task StartAsync(InputFileChangeEventArgs args)
    {
        Reset();
        _isStarting = true;
        _fileName   = args.File.Name;

        try
        {
            await using var stream = args.File.OpenReadStream(DocumentService.MaxPdfSize);
            
            _documentId = await Documents.SaveUploadAsync(args.File.Name, args.File.ContentType, stream);
            _jobId      = await Jobs.StartAsync(_documentId.Value);

            Navigation.NavigateTo($"/documents/{_documentId}", replace: true);
        }
        catch (Exception ex)
        {
            _error = ex.Message;
            if (_documentId is not null && _jobId is null)
            {
                await Documents.MarkFailedAsync(_documentId.Value, ex.Message);
            }
        }
        finally
        {
            _isStarting = false;
        }
    }

    private void StartWatching(Guid id)
    {
        _watchCancellation = new CancellationTokenSource();
        _isListening       = true;

        _ = WatchAsync(id, _watchCancellation.Token);
        
        StateHasChanged();
    }

    private async Task WatchAsync(Guid id, CancellationToken cancellationToken)
    {
        try
        {
            async Task<bool> RestoreAfterSubscribeAsync(CancellationToken ct)
            {
                var snapshot = await Documents.GetAsync(id, ct);
                if (snapshot is null || ct.IsCancellationRequested)
                {
                    return false;
                }

                await InvokeAsync(() => RestoreFromDatabase(snapshot));
                return IsActiveStatus(snapshot.Status);
            }

            await foreach (var update in Jobs.WatchAsync(id, RestoreAfterSubscribeAsync, cancellationToken))
            {
                await InvokeAsync(() =>
                {
                    if (!cancellationToken.IsCancellationRequested)
                    {
                        Apply(update);
                        StateHasChanged();
                    }
                });
            }

            await RestoreAfterSubscribeAsync(cancellationToken);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            // Cancelling the subscription never cancels the BackgroundService job.
        }
        catch (Exception ex)
        {
            if (!cancellationToken.IsCancellationRequested)
                await InvokeAsync(() => _error = ex.Message);
        }
        finally
        {
            await InvokeAsync(() =>
            {
                if (!cancellationToken.IsCancellationRequested)
                {
                    _isListening = false;
                    StateHasChanged();
                }
            });
        }
    }

    private void RestoreFromDatabase(Document document)
    {
        _updates.Clear();
        _documentId       = document.Id;
        _fileName         = document.FileName;
        _persistentStatus = document.Status;
        _summary          = document.Summary;
        _category         = document.Category;
        _imagePrompt      = document.ApprovedImagePrompt ?? document.GeneratedImagePrompt;
        _imageAvailable   = document.GeneratedImage is not null;
        _approvalPending  = document.Status == DocumentStatus.WaitingForApproval;
        _error            = document.ErrorMessage;

        AddRestored("Upload", PipelineUpdateStatus.Completed, "PDF salvato nel database");

        if (document.ExtractedText is not null) 
            AddRestored("ExtractText", PipelineUpdateStatus.Completed);

        if (document.Summary is not null || document.Category is not null)
        {
            _updates.Add(new("LetterAnalysis", PipelineUpdateStatus.Completed,
                Summary: document.Summary, Category: document.Category, RequestedGifts: document.RequestedGifts));
        }

        foreach (var activity in document.AgentActivities ?? [])
        {
            _updates.Add(PipelineUpdate.ForActivity(activity));
        }
        
        if (document.GeneratedImagePrompt is not null)
            AddRestored("ImagePrompt", PipelineUpdateStatus.Completed, imagePrompt: document.GeneratedImagePrompt);

        if (_approvalPending)
            AddRestored("Approval", PipelineUpdateStatus.WaitingForApproval, imagePrompt: document.GeneratedImagePrompt);
        else if (document.ApprovalStatus == ApprovalStatus.Approved)
            AddRestored("Approval", PipelineUpdateStatus.Completed, imagePrompt: document.ApprovedImagePrompt);
        else if (document.ApprovalStatus == ApprovalStatus.Rejected)
            AddRestored("Approval", PipelineUpdateStatus.Rejected);

        if (document.GeneratedImage is not null)
            AddRestored("Image", PipelineUpdateStatus.Completed, imageAvailable: true);
        
        if (document.Status == DocumentStatus.Completed)
            AddRestored("Complete", PipelineUpdateStatus.Completed);
        else if (document.Status == DocumentStatus.Rejected)
            AddRestored("Rejected", PipelineUpdateStatus.Rejected);
        else if (document.Status == DocumentStatus.Cancelled)
            AddRestored("Pipeline", PipelineUpdateStatus.Cancelled, "Elaborazione annullata.");
        else if (document.Status == DocumentStatus.Failed)
            AddRestored("Pipeline", PipelineUpdateStatus.Failed, document.ErrorMessage);

        StateHasChanged();
    }

    private void AddRestored(string step,
                             PipelineUpdateStatus status,
                             string? message = null,
                             string? summary = null,
                             string? category = null,
                             bool imageAvailable = false,
                             string? imagePrompt = null)
    {
        _updates.Add(new(step, status, message, summary, category, imageAvailable, imagePrompt));
    }

    private void Apply(PipelineUpdate update)
    {
        update.ApplyTo(_updates);
        if (update.Activity is not null)
        {
            return;
        }

        _summary         = update.Summary ?? _summary;
        _category        = update.Category ?? _category;
        _imagePrompt     = update.ImagePrompt ?? _imagePrompt;
        _imageAvailable |= update.ImageAvailable;
        if (update.Step == "Approval" || update.Status is PipelineUpdateStatus.Failed or PipelineUpdateStatus.Cancelled)
            _approvalPending = update.Status == PipelineUpdateStatus.WaitingForApproval;

        _persistentStatus = update switch
        {
            { Status: PipelineUpdateStatus.WaitingForApproval } => DocumentStatus.WaitingForApproval,
            { Step: "Approval", Status: PipelineUpdateStatus.Completed } => DocumentStatus.Approved,
            { Status: PipelineUpdateStatus.Rejected } => DocumentStatus.Rejected,
            { Step: "Complete", Status: PipelineUpdateStatus.Completed }
                when _persistentStatus != DocumentStatus.Rejected => DocumentStatus.Completed,
            { Status: PipelineUpdateStatus.Failed } => DocumentStatus.Failed,
            { Status: PipelineUpdateStatus.Cancelled } => DocumentStatus.Cancelled,
            _ => _persistentStatus is DocumentStatus.Uploaded ? DocumentStatus.Processing : _persistentStatus
        };

        if (update.Status == PipelineUpdateStatus.Failed) _error = update.Message;
    }

    private Task ApproveAsync(string prompt) => RespondAsync(true, prompt);

    private Task RejectAsync() => RespondAsync(false, null);

    private async Task RespondAsync(bool approved, string? prompt)
    {
        if (_documentId is null || _approvalResponsePending) return;

        _approvalResponsePending = true;
        _error = null;
        try
        {
            await Jobs.RespondAsync(_documentId.Value, approved, prompt, CancellationToken.None);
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
        StopWatching();
        _updates.Clear();
        _loadedId                = null;
        _documentId              = null;
        _jobId                   = null;
        _fileName                = null;
        _summary                 = null;
        _category                = null;
        _imagePrompt             = null;
        _error                   = null;
        _persistentStatus        = null;
        _imageAvailable          = false;
        _approvalPending         = false;
        _approvalResponsePending = false;
        _subscribeAfterRender    = false;
    }

    private void StopWatching()
    {
        _watchCancellation?.Cancel();
        _watchCancellation?.Dispose();
        _watchCancellation = null;
        _isListening       = false;
    }

    private static bool IsActiveStatus(DocumentStatus? status) =>
        status is DocumentStatus.Uploaded or DocumentStatus.Processing or
            DocumentStatus.WaitingForApproval or DocumentStatus.Approved;

    private static string? StatusName(DocumentStatus? status) => status switch
    {
        DocumentStatus.Uploaded           => "In coda",
        DocumentStatus.Processing         => "In elaborazione",
        DocumentStatus.WaitingForApproval => "In attesa di approvazione",
        DocumentStatus.Approved           => "Approvato",
        DocumentStatus.Completed          => "Completato",
        DocumentStatus.Rejected           => "Rifiutato",
        DocumentStatus.Cancelled          => "Annullato",
        DocumentStatus.Failed             => "Errore",
        _ => null
    };

    private static StatusTone ToneOf(DocumentStatus? status) => status switch
    {
        DocumentStatus.Uploaded or DocumentStatus.Processing or DocumentStatus.Approved => StatusTone.Active,
        DocumentStatus.WaitingForApproval => StatusTone.Warning,
        DocumentStatus.Completed => StatusTone.Success,
        DocumentStatus.Rejected or DocumentStatus.Cancelled or DocumentStatus.Failed => StatusTone.Danger,
        _ => StatusTone.Idle
    };

    public ValueTask DisposeAsync()
    {
        StopWatching();
        return ValueTask.CompletedTask;
    }
}
