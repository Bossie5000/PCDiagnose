using System.Text.Json.Nodes;

namespace PcDiagnose.Core.Model;

/// <summary>Outcome of one check: raw facts in <see cref="Data"/> plus the built-in rating.</summary>
public sealed record CheckResult(
    string CheckId,
    Severity Severity,
    string Title,
    string Detail,
    JsonObject Data,
    string? UnavailableReason);
