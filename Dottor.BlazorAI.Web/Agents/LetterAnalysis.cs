namespace Dottor.BlazorAI.Web.Agents;

public sealed record LetterAnalysis(string Summary, string Category, GiftRequest[] RequestedGifts);

public sealed record GiftRequest(string RequestedGift, string? AvailableToy, string? Alternative);
