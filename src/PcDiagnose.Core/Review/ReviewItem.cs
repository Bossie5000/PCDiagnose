using PcDiagnose.Core.Ai;
using PcDiagnose.Core.Model;

namespace PcDiagnose.Core.Review;

/// <param name="AiSeverity">The AI's rating when it covered this check; null otherwise.</param>
/// <param name="IsOtherObservation">AI finding about a check the app doesn't know.</param>
public sealed record ReviewItem(
    string CheckId, Severity AppSeverity, string? AiSeverity, string Title, string Explanation, string Evidence,
    IReadOnlyList<AiAction> Actions, bool IsOtherObservation);
