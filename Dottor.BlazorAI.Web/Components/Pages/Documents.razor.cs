namespace Dottor.BlazorAI.Web.Components.Pages;

using Dottor.BlazorAI.Web.Components.Shared;
using Dottor.BlazorAI.Web.Data;
using Dottor.BlazorAI.Web.Services;

public partial class Documents
{
    private List<DocumentListItem> _documents = [];
    private string? _error;
    private bool _isLoading;

    private int ProcessingCount => _documents.Count(x => x.Status is DocumentStatus.Uploaded or DocumentStatus.Processing or DocumentStatus.Approved);

    private int WaitingForApprovalCount => _documents.Count(x => x.Status == DocumentStatus.WaitingForApproval);

    protected override Task OnInitializedAsync() => LoadAsync();

    private async Task LoadAsync()
    {
        if (_isLoading)
        {
            return;
        }

        _isLoading = true;
        _error = null;

        try
        {
            _documents = await DocumentService.GetDocumentsAsync();
        }
        catch
        {
            _error = "Impossibile caricare il registro. Verifica che il database sia disponibile e riprova.";
        }
        finally
        {
            _isLoading = false;
        }
    }

    private static string StatusLabel(DocumentStatus status) => status switch
    {
        DocumentStatus.Uploaded           => "In coda",
        DocumentStatus.Processing         => "In elaborazione",
        DocumentStatus.WaitingForApproval => "In attesa di approvazione",
        DocumentStatus.Approved           => "Approvato",
        DocumentStatus.Completed          => "Completato",
        DocumentStatus.Failed             => "Errore",
        DocumentStatus.Rejected           => "Rifiutato",
        DocumentStatus.Cancelled          => "Annullato",
        _                                 => status.ToString()
    };

    private static StatusTone ToneOf(DocumentStatus status) => status switch
    {
        DocumentStatus.Uploaded or DocumentStatus.Processing or DocumentStatus.Approved => StatusTone.Active,
        DocumentStatus.WaitingForApproval => StatusTone.Warning,
        DocumentStatus.Completed          => StatusTone.Success,
        _                                 => StatusTone.Danger
    };

    private static string ApprovalLabel(ApprovalStatus status) => status switch
    {
        ApprovalStatus.Pending  => "In attesa",
        ApprovalStatus.Approved => "Approvato",
        ApprovalStatus.Rejected => "Rifiutato",
        _                       => status.ToString()
    };

    private static StatusTone ApprovalTone(ApprovalStatus status) => status switch
    {
        ApprovalStatus.Pending  => StatusTone.Warning,
        ApprovalStatus.Approved => StatusTone.Success,
        _                       => StatusTone.Danger
    };

    private static string FormatDate(DateTimeOffset value) =>
        value.ToLocalTime().ToString("dd/MM/yyyy HH:mm");
}
