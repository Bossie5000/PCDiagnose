namespace PcDiagnose.Core.Parsing;

public static class AvState
{
    /// <summary>SecurityCenter2 productState: real-time protection on when bits 12–15 equal 1.</summary>
    public static bool RealtimeOn(long productState) => ((productState >> 12) & 0xF) == 1;
}

/// <summary>Minimal view of an event-log record. AppName is set for Application Error 1000.</summary>
public sealed record EventInfo(string Provider, int Id, string? AppName);

public sealed record EventTally(
    int UnexpectedShutdowns, int Bugchecks, int DiskErrors, int Whea, int ResourceExhaustion, int AppCrashes,
    IReadOnlyList<(string App, int Count)> TopCrashers)
{
    static bool Is(EventInfo e, string provider, params int[] ids) =>
        string.Equals(e.Provider, provider, StringComparison.OrdinalIgnoreCase) && (ids.Length == 0 || ids.Contains(e.Id));

    public static EventTally From(IEnumerable<EventInfo> events)
    {
        var list = events.ToList();
        var crashes = list.Where(e => Is(e, "Application Error", 1000)).ToList();
        var top = crashes
            .Where(e => !string.IsNullOrWhiteSpace(e.AppName))
            .GroupBy(e => e.AppName!.ToLowerInvariant())
            .Select(g => (App: g.Key, Count: g.Count()))
            .OrderByDescending(x => x.Count).ThenBy(x => x.App, StringComparer.Ordinal)
            .Take(5)
            .ToList();

        return new EventTally(
            UnexpectedShutdowns: list.Count(e => Is(e, "Microsoft-Windows-Kernel-Power", 41)),
            Bugchecks: list.Count(e => Is(e, "Microsoft-Windows-WER-SystemErrorReporting", 1001)),
            DiskErrors: list.Count(e => Is(e, "disk", 7, 51, 153) || Is(e, "Ntfs", 55)),
            Whea: list.Count(e => Is(e, "Microsoft-Windows-WHEA-Logger")),
            ResourceExhaustion: list.Count(e => Is(e, "Microsoft-Windows-Resource-Exhaustion-Detector", 2004)),
            AppCrashes: crashes.Count,
            TopCrashers: top);
    }
}
