namespace Dottor.BlazorAI.Web.Components;

using Dottor.BlazorAI.Web.Components.Shared;
using Dottor.BlazorAI.Web.Pipeline;
using Microsoft.AspNetCore.Components;

public partial class PipelineResults
{
    [Parameter] public Guid? DocumentId { get; set; }
    [Parameter] public Guid? JobId { get; set; }
    [Parameter] public string? FileName { get; set; }

    /// <summary>Overrides the outcome computed from <see cref="Updates"/> (Demo 4 shows the SQL status).</summary>
    [Parameter] public string? OutcomeLabel { get; set; }
    [Parameter] public StatusTone OutcomeTone { get; set; }
    [Parameter] public IReadOnlyList<PipelineUpdate> Updates { get; set; } = [];
    [Parameter] public string? Summary { get; set; }
    [Parameter] public string? Category { get; set; }
    [Parameter] public bool ImageAvailable { get; set; }
    [Parameter] public string? ImagePrompt { get; set; }
    [Parameter] public bool ApprovalPending { get; set; }
    [Parameter] public bool ApprovalResponsePending { get; set; }
    [Parameter] public EventCallback<string> OnApprove { get; set; }
    [Parameter] public EventCallback OnReject { get; set; }

    private bool _isEditingPrompt;
    private string? _editedPrompt;
    private string? _previousPrompt;

    protected override void OnParametersSet()
    {
        if (ImagePrompt != _previousPrompt)
        {
            _previousPrompt = ImagePrompt;
            _editedPrompt = ImagePrompt;
            _isEditingPrompt = false;
        }
    }

    private void BeginEditing()
    {
        _editedPrompt = ImagePrompt;
        _isEditingPrompt = true;
    }

    private void CancelEditing() => _isEditingPrompt = false;

    private Task ApproveAsync() => OnApprove.InvokeAsync(ImagePrompt ?? string.Empty);

    private Task ApproveEditedAsync() => OnApprove.InvokeAsync(_editedPrompt ?? string.Empty);

    private Task RejectAsync() => OnReject.InvokeAsync();

    private long ImageVersion => Updates.Count;

    private PipelineUpdate? CurrentStep =>
        Updates.LastOrDefault(x => x.Activity is null &&
            x.Status is PipelineUpdateStatus.Started or PipelineUpdateStatus.WaitingForApproval);

    private (string Label, StatusTone Tone) Outcome =>
        Updates.Any(x => x.Status == PipelineUpdateStatus.Failed) ? ("Errore", StatusTone.Danger) :
        Updates.Any(x => x.Status == PipelineUpdateStatus.Cancelled) ? ("Annullato", StatusTone.Danger) :
        Updates.Any(x => x.Status == PipelineUpdateStatus.Rejected) ? ("Completato senza immagine", StatusTone.Warning) :
        Updates.Any(x => x.Status == PipelineUpdateStatus.WaitingForApproval) ? ("In attesa di approvazione", StatusTone.Warning) :
        Updates.Any(x => x.Step == "Complete" && x.Status == PipelineUpdateStatus.Completed) ? ("Completato", StatusTone.Success) :
        ("In corso", StatusTone.Active);

    private static string Icon(PipelineUpdateStatus status) => status switch
    {
        PipelineUpdateStatus.Completed          => "✓",
        PipelineUpdateStatus.Failed             => "✕",
        PipelineUpdateStatus.Rejected           => "✕",
        PipelineUpdateStatus.Cancelled          => "■",
        PipelineUpdateStatus.WaitingForApproval => "!",
        _                                       => "●"
    };

    private static string StepClass(PipelineUpdateStatus status) => Tone(status) switch
    {
        StatusTone.Success => "step-success",
        StatusTone.Warning => "step-warning",
        StatusTone.Danger  => "step-danger",
        StatusTone.Active  => "step-active",
        _                  => "step-idle"
    };

    private static StatusTone Tone(PipelineUpdateStatus status) => status switch
    {
        PipelineUpdateStatus.Completed          => StatusTone.Success,
        PipelineUpdateStatus.Failed             => StatusTone.Danger,
        PipelineUpdateStatus.Rejected           => StatusTone.Danger,
        PipelineUpdateStatus.Cancelled          => StatusTone.Idle,
        PipelineUpdateStatus.WaitingForApproval => StatusTone.Warning,
        _                                       => StatusTone.Active
    };

    private static string StatusName(PipelineUpdateStatus status) => status switch
    {
        PipelineUpdateStatus.Started            => "In corso",
        PipelineUpdateStatus.Progress           => "In corso",
        PipelineUpdateStatus.Completed          => "Fatto",
        PipelineUpdateStatus.WaitingForApproval => "In attesa di approvazione",
        PipelineUpdateStatus.Rejected           => "Rifiutato",
        PipelineUpdateStatus.Cancelled          => "Annullato",
        PipelineUpdateStatus.Failed             => "Errore",
        _                                       => status.ToString()
    };

    private static string UpdateName(PipelineUpdate update) => update.Activity?.Tool switch
    {
        "SearchToyCatalog" => "Ricerca nel catalogo",
        "CheckToyAvailability" => "Verifica disponibilità",
        _ => StepName(update.Step)
    };

    private static string StepName(string step) => step switch
    {
        "Upload"      => "Lettera ricevuta",
        "ExtractText" => "Lettura",
        "LetterAnalysis" => "Smistamento",
        "ImagePrompt" => "Illustrazione",
        "Approval"    => "Approvazione di Babbo Natale",
        "Image"       => "Immagine",
        "Rejected"    => "Immagine rifiutata",
        "Complete"    => "Pipeline completata",
        _             => step
    };
}
