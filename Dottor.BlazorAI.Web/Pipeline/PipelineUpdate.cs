using Dottor.BlazorAI.Web.Agents;

namespace Dottor.BlazorAI.Web.Pipeline;

public sealed record PipelineUpdate(
    string Step,
    PipelineUpdateStatus Status,
    string? Message = null,
    string? Summary = null,
    string? Category = null,
    bool ImageAvailable = false,
    string? ImagePrompt = null,
    string? RequestId = null,
    AgentActivity? Activity = null,
    GiftRequest[]? RequestedGifts = null)
{
    public static PipelineUpdate ForActivity(AgentActivity activity) => new(
        "LetterAnalysis",
        activity.Result is null ? PipelineUpdateStatus.Progress : PipelineUpdateStatus.Completed,
        Activity: activity);

    public void ApplyTo(List<PipelineUpdate> updates)
    {
        var index = Activity is { } activity
            ? updates.FindIndex(update => update.Activity?.CallId == activity.CallId)
            : updates.FindIndex(update => update.Activity is null && update.Step == Step);
        if (index < 0)
        {
            updates.Add(this);
        }
        else if (Activity is null || updates[index].Activity?.Result is null || Activity.Result is not null)
        {
            updates[index] = this;
        }
    }
}

public sealed record AgentActivity(Guid CallId, string Tool, string? Result);

public sealed record ImageApprovalResponse(bool Approved, string? Prompt = null);

public enum PipelineUpdateStatus
{
    Started,
    Progress,
    Completed,
    WaitingForApproval,
    Rejected,
    Cancelled,
    Failed
}
