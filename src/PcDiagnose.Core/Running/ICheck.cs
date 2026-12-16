using System.Text.Json.Nodes;
using PcDiagnose.Core.Users;

namespace PcDiagnose.Core.Running;

public sealed record ScanContext(InteractiveUser User);

public sealed record ScanProgress(string CheckId, int Done, int Total);

/// <summary>Collects raw facts for one check. Never assigns severity; throw on failure.</summary>
public interface ICheck
{
    string Id { get; }
    Task<JsonObject> CollectAsync(ScanContext ctx, CancellationToken ct);
}

/// <summary>Measures live activity (CPU, disk). Runs alone, before other checks, so the scan doesn't skew it.</summary>
public interface ISamplingCheck : ICheck { }
