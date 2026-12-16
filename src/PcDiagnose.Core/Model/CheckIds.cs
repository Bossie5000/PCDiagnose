namespace PcDiagnose.Core.Model;

/// <summary>Stable check IDs from spec §7.</summary>
public static class CheckIds
{
    public const string SystemInfo = "system.info";
    public const string DiskSpace = "disk.space";
    public const string DiskType = "disk.type";
    public const string DiskHealth = "disk.health";
    public const string CleanupTemp = "cleanup.temp";
    public const string CleanupWuCache = "cleanup.wucache";
    public const string CleanupRecycleBin = "cleanup.recyclebin";
    public const string CleanupBrowserCache = "cleanup.browsercache";
    public const string StartupItems = "startup.items";
    public const string PerfCpu = "perf.cpu";
    public const string PerfMemory = "perf.memory";
    public const string PerfDisk = "perf.disk";
    public const string PowerPlan = "power.plan";
    public const string UpdatesPending = "updates.pending";
    public const string EventsStability = "events.stability";
    public const string DriversProblems = "drivers.problems";
    public const string SecurityAv = "security.av";
    public const string ServicesThirdParty = "services.thirdparty";

    public static readonly IReadOnlyList<string> All = new[]
    {
        SystemInfo, DiskSpace, DiskType, DiskHealth, CleanupTemp, CleanupWuCache, CleanupRecycleBin,
        CleanupBrowserCache, StartupItems, PerfCpu, PerfMemory, PerfDisk, PowerPlan, UpdatesPending,
        EventsStability, DriversProblems, SecurityAv, ServicesThirdParty,
    };
}
