namespace PcDiagnose.Core.Ai;

public sealed record AnalysisReply(string ScanId, string Summary, IReadOnlyList<AiFinding> Findings, int IgnoredSuggestions);

/// <param name="Severity">high | medium | low | info (normalised).</param>
public sealed record AiFinding(string CheckId, string Severity, string Title, string Explanation, string Evidence, IReadOnlyList<AiAction> Actions);

/// <summary>Either a validated catalogue fix (FixId + optional Target) or plain manual advice. Never executable text.</summary>
public sealed record AiAction(string? FixId, string? Target, string? Why, string? Manual);

public abstract record ParseOutcome
{
    public sealed record Ok(AnalysisReply Reply) : ParseOutcome;
    public sealed record WrongScan(AnalysisReply Reply, string ReplyScanId) : ParseOutcome;
    public sealed record Invalid(string FriendlyMessage) : ParseOutcome;
}
