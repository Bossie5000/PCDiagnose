using System.Text.Json.Nodes;
using PcDiagnose.Core.Model;
using PcDiagnose.Core.Rules;
using Xunit;

namespace PcDiagnose.Core.Tests;

public class RulesTests
{
    const long GB = 1024L * 1024 * 1024;
    const long MB = 1024L * 1024;
    static readonly DateTimeOffset Now = new(2026, 12, 16, 8, 0, 0, TimeSpan.Zero);

    static CheckResult Raw(string id, JsonObject data) => new(id, Severity.Ok, "", "", data, null);
    static CheckResult Eval(string id, JsonObject data) => Rules.Rules.Apply(Raw(id, data), Now);

    static JsonObject SystemDrive(long total, long free) => new()
    {
        ["drives"] = new JsonArray(new JsonObject { ["letter"] = "C:", ["isSystem"] = true, ["totalBytes"] = total, ["freeBytes"] = free }),
    };

    [Fact] public void DiskSpace_SystemDrive9PercentFree_IsHigh()
    {
        var r = Eval(CheckIds.DiskSpace, SystemDrive(1000 * GB, 90 * GB));
        Assert.Equal(Severity.High, r.Severity);
        Assert.Contains("C:", r.Title);
        Assert.Contains("9%", r.Title);
    }
    [Fact] public void DiskSpace_14GBFree_IsHigh() => Assert.Equal(Severity.High, Eval(CheckIds.DiskSpace, SystemDrive(50 * GB, 14 * GB)).Severity);
    [Fact] public void DiskSpace_19PercentFree_IsMedium() => Assert.Equal(Severity.Medium, Eval(CheckIds.DiskSpace, SystemDrive(1000 * GB, 190 * GB)).Severity);
    [Fact] public void DiskSpace_40PercentFree_IsOk() => Assert.Equal(Severity.Ok, Eval(CheckIds.DiskSpace, SystemDrive(1000 * GB, 400 * GB)).Severity);
    [Fact] public void DiskSpace_FullNonSystemDrive_IsOk()
    {
        var data = SystemDrive(1000 * GB, 400 * GB);
        data["drives"]!.AsArray().Add(new JsonObject { ["letter"] = "D:", ["isSystem"] = false, ["totalBytes"] = 1000 * GB, ["freeBytes"] = 1 * GB });
        Assert.Equal(Severity.Ok, Eval(CheckIds.DiskSpace, data).Severity);
    }

    static JsonObject Size(long bytes) => new() { ["totalBytes"] = bytes, ["locations"] = new JsonArray() };
    [Fact] public void Temp_6GB_IsMedium() => Assert.Equal(Severity.Medium, Eval(CheckIds.CleanupTemp, Size(6 * GB)).Severity);
    [Fact] public void Temp_2GB_IsLow() => Assert.Equal(Severity.Low, Eval(CheckIds.CleanupTemp, Size(2 * GB)).Severity);
    [Fact] public void Temp_500MB_IsOk() => Assert.Equal(Severity.Ok, Eval(CheckIds.CleanupTemp, Size(500 * MB)).Severity);
    [Fact]
    public void Temp_PartialOverThreshold_SaysAtLeast()
    {
        var d = Size(6 * GB); d["partial"] = true;
        var r = Eval(CheckIds.CleanupTemp, d);
        Assert.Equal(Severity.Medium, r.Severity);
        Assert.Contains("at least", r.Title);
    }
    [Fact] public void WuCache_4GB_IsLow() => Assert.Equal(Severity.Low, Eval(CheckIds.CleanupWuCache, Size(4 * GB)).Severity);
    [Fact] public void WuCache_2GB_IsOk() => Assert.Equal(Severity.Ok, Eval(CheckIds.CleanupWuCache, Size(2 * GB)).Severity);
    [Fact] public void RecycleBin_6GB_IsLow() => Assert.Equal(Severity.Low, Eval(CheckIds.CleanupRecycleBin, Size(6 * GB)).Severity);
    [Fact] public void RecycleBin_TitleReadsNaturally() => Assert.Equal("6 GB in the Recycle Bin", Eval(CheckIds.CleanupRecycleBin, Size(6 * GB)).Title);
    [Fact] public void Temp_TitleReadsNaturally() => Assert.Equal("6 GB of temporary files", Eval(CheckIds.CleanupTemp, Size(6 * GB)).Title);
    [Fact] public void BrowserCache_3GB_IsLow() => Assert.Equal(Severity.Low, Eval(CheckIds.CleanupBrowserCache, Size(3 * GB)).Severity);

    static JsonObject Startup(int nonMsEnabled, int nonMsDisabled, int msEnabled)
    {
        var items = new JsonArray();
        int n = 0;
        void Add(bool ms, bool enabled) => items.Add(new JsonObject
        {
            ["id"] = $"run-hkcu-app{n}", ["name"] = $"App{n++}", ["publisher"] = ms ? "Microsoft Corporation" : "Vendor",
            ["isMicrosoft"] = ms, ["enabled"] = enabled, ["source"] = "run-hkcu",
        });
        for (int i = 0; i < nonMsEnabled; i++) Add(false, true);
        for (int i = 0; i < nonMsDisabled; i++) Add(false, false);
        for (int i = 0; i < msEnabled; i++) Add(true, true);
        return new JsonObject { ["items"] = items };
    }
    [Fact] public void Startup_11NonMicrosoftEnabled_IsMedium() => Assert.Equal(Severity.Medium, Eval(CheckIds.StartupItems, Startup(11, 0, 0)).Severity);
    [Fact] public void Startup_DisabledAndMicrosoftNotCounted()
        => Assert.Equal(Severity.Ok, Eval(CheckIds.StartupItems, Startup(10, 5, 5)).Severity);

    static JsonObject Mem(long total, long avail) => new() { ["totalBytes"] = total, ["availableBytes"] = avail, ["top"] = new JsonArray() };
    [Fact] public void Memory_4GBTotal_IsMedium() => Assert.Equal(Severity.Medium, Eval(CheckIds.PerfMemory, Mem(4 * GB - 200 * MB, 2 * GB)).Severity);
    [Fact] public void Memory_10PercentAvailable_IsHigh() => Assert.Equal(Severity.High, Eval(CheckIds.PerfMemory, Mem(16 * GB, 16 * GB / 10)).Severity);
    [Fact] public void Memory_16GBHalfFree_IsOk() => Assert.Equal(Severity.Ok, Eval(CheckIds.PerfMemory, Mem(16 * GB, 8 * GB)).Severity);

    [Fact] public void Cpu_85Percent_IsHigh() => Assert.Equal(Severity.High, Eval(CheckIds.PerfCpu, new JsonObject { ["avgPercent"] = 85.0, ["top"] = new JsonArray() }).Severity);
    [Fact] public void Cpu_20Percent_IsOk() => Assert.Equal(Severity.Ok, Eval(CheckIds.PerfCpu, new JsonObject { ["avgPercent"] = 20.0, ["top"] = new JsonArray() }).Severity);
    [Fact] public void DiskActivity_95Percent_IsHigh() => Assert.Equal(Severity.High, Eval(CheckIds.PerfDisk, new JsonObject { ["avgActivePercent"] = 95.0 }).Severity);

    const string PowerSaver = "a1841308-3541-4fab-bc81-f71556f20b4a";
    const string Balanced = "381b4222-f694-41f0-9685-ff5bb260df2e";
    [Fact] public void Power_PowerSaverOnAc_IsMedium() => Assert.Equal(Severity.Medium, Eval(CheckIds.PowerPlan, new JsonObject { ["activeSchemeGuid"] = PowerSaver, ["onAc"] = true }).Severity);
    [Fact] public void Power_PowerSaverOnBattery_IsOk() => Assert.Equal(Severity.Ok, Eval(CheckIds.PowerPlan, new JsonObject { ["activeSchemeGuid"] = PowerSaver, ["onAc"] = false }).Severity);
    [Fact] public void Power_PowerSaverGuidUpperCase_IsMedium() => Assert.Equal(Severity.Medium, Eval(CheckIds.PowerPlan, new JsonObject { ["activeSchemeGuid"] = PowerSaver.ToUpperInvariant(), ["onAc"] = true }).Severity);
    [Fact] public void Power_Balanced_IsOk() => Assert.Equal(Severity.Ok, Eval(CheckIds.PowerPlan, new JsonObject { ["activeSchemeGuid"] = Balanced, ["onAc"] = true }).Severity);

    [Fact] public void Updates_RebootPending_IsMedium() => Assert.Equal(Severity.Medium, Eval(CheckIds.UpdatesPending, new JsonObject { ["rebootPending"] = true, ["lastInstallUtc"] = Now.AddDays(-3).ToString("O") }).Severity);
    [Fact] public void Updates_61DaysOld_IsMedium() => Assert.Equal(Severity.Medium, Eval(CheckIds.UpdatesPending, new JsonObject { ["rebootPending"] = false, ["lastInstallUtc"] = Now.AddDays(-61).ToString("O") }).Severity);
    [Fact] public void Updates_Recent_IsOk() => Assert.Equal(Severity.Ok, Eval(CheckIds.UpdatesPending, new JsonObject { ["rebootPending"] = false, ["lastInstallUtc"] = Now.AddDays(-10).ToString("O") }).Severity);

    static JsonObject Events(int shutdowns = 0, int bugchecks = 0, int disk = 0, int whea = 0, int exhaustion = 0) => new()
    {
        ["unexpectedShutdowns"] = shutdowns, ["bugchecks"] = bugchecks, ["diskErrors"] = disk, ["whea"] = whea,
        ["resourceExhaustion"] = exhaustion, ["appCrashes"] = 0, ["topCrashers"] = new JsonArray(),
    };
    [Fact] public void Events_OneBugcheck_IsHigh() => Assert.Equal(Severity.High, Eval(CheckIds.EventsStability, Events(bugchecks: 1)).Severity);
    [Fact] public void Events_DiskError_IsHigh() => Assert.Equal(Severity.High, Eval(CheckIds.EventsStability, Events(disk: 1)).Severity);
    [Fact] public void Events_Whea_IsHigh() => Assert.Equal(Severity.High, Eval(CheckIds.EventsStability, Events(whea: 2)).Severity);
    [Fact] public void Events_3UnexpectedShutdowns_IsMedium() => Assert.Equal(Severity.Medium, Eval(CheckIds.EventsStability, Events(shutdowns: 3)).Severity);
    [Fact] public void Events_2UnexpectedShutdowns_IsOk() => Assert.Equal(Severity.Ok, Eval(CheckIds.EventsStability, Events(shutdowns: 2)).Severity);
    [Fact] public void Events_ResourceExhaustion_IsMedium() => Assert.Equal(Severity.Medium, Eval(CheckIds.EventsStability, Events(exhaustion: 1)).Severity);

    static JsonObject Av(params bool[] realtime)
    {
        var arr = new JsonArray();
        foreach (var r in realtime) arr.Add(new JsonObject { ["name"] = "AV", ["realtimeOn"] = r });
        return new JsonObject { ["products"] = arr };
    }
    [Fact] public void Av_TwoRealtime_IsMedium() => Assert.Equal(Severity.Medium, Eval(CheckIds.SecurityAv, Av(true, true)).Severity);
    [Fact] public void Av_None_IsHigh() => Assert.Equal(Severity.High, Eval(CheckIds.SecurityAv, Av()).Severity);
    [Fact] public void Av_OnlyInactive_IsHigh() => Assert.Equal(Severity.High, Eval(CheckIds.SecurityAv, Av(false)).Severity);
    [Fact] public void Av_OneRealtimeOneOff_IsOk() => Assert.Equal(Severity.Ok, Eval(CheckIds.SecurityAv, Av(true, false)).Severity);

    [Fact] public void Uptime_8Days_IsLow() => Assert.Equal(Severity.Low, Eval(CheckIds.SystemInfo, new JsonObject { ["uptimeHours"] = 8 * 24.0 }).Severity);
    [Fact] public void Uptime_UnderADay_ReadsNaturally() => Assert.Equal("Up for less than a day.", Eval(CheckIds.SystemInfo, new JsonObject { ["uptimeHours"] = 5.0 }).Detail);
    [Fact] public void Drivers_OneProblem_SingularWording() => Assert.Equal("1 device has a driver problem", Eval(CheckIds.DriversProblems, new JsonObject
    {
        ["devices"] = new JsonArray(new JsonObject { ["name"] = "X", ["errorCode"] = 28 }),
    }).Title);
    [Fact] public void Uptime_2Days_IsOk() => Assert.Equal(Severity.Ok, Eval(CheckIds.SystemInfo, new JsonObject { ["uptimeHours"] = 48.0 }).Severity);

    [Fact] public void DiskType_SystemOnHdd_IsMedium() => Assert.Equal(Severity.Medium, Eval(CheckIds.DiskType, new JsonObject
    {
        ["disks"] = new JsonArray(new JsonObject { ["mediaType"] = "HDD", ["hostsSystem"] = true }, new JsonObject { ["mediaType"] = "SSD", ["hostsSystem"] = false }),
    }).Severity);
    [Fact] public void DiskType_DataHddOnly_IsOk() => Assert.Equal(Severity.Ok, Eval(CheckIds.DiskType, new JsonObject
    {
        ["disks"] = new JsonArray(new JsonObject { ["mediaType"] = "SSD", ["hostsSystem"] = true }, new JsonObject { ["mediaType"] = "HDD", ["hostsSystem"] = false }),
    }).Severity);

    static JsonObject Health(string status, double? wear = null, long? readErrors = null)
    {
        var d = new JsonObject { ["healthStatus"] = status };
        if (wear is not null) d["wearPercent"] = wear;
        if (readErrors is not null) d["readErrorsTotal"] = readErrors;
        return new JsonObject { ["disks"] = new JsonArray(d) };
    }
    [Fact] public void DiskHealth_Wear91_IsHigh() => Assert.Equal(Severity.High, Eval(CheckIds.DiskHealth, Health("Healthy", wear: 91)).Severity);
    [Fact] public void DiskHealth_Unhealthy_IsHigh() => Assert.Equal(Severity.High, Eval(CheckIds.DiskHealth, Health("Unhealthy")).Severity);
    // From a real user scan: healthy SSD, 0% wear, 1 lifetime read error in 12,332 h — not a failing drive.
    [Fact] public void DiskHealth_OneLifetimeReadError_IsLowNotAlarm() => Assert.Equal(Severity.Low, Eval(CheckIds.DiskHealth, Health("Healthy", wear: 0, readErrors: 1)).Severity);
    [Fact] public void DiskHealth_ManyReadErrors_IsMedium() => Assert.Equal(Severity.Medium, Eval(CheckIds.DiskHealth, Health("Healthy", readErrors: 50)).Severity);
    [Fact] public void DiskHealth_Warning_IsMedium() => Assert.Equal(Severity.Medium, Eval(CheckIds.DiskHealth, Health("Warning")).Severity);
    [Fact] public void DiskHealth_HealthyNoCounters_IsOk() => Assert.Equal(Severity.Ok, Eval(CheckIds.DiskHealth, Health("Healthy")).Severity);

    [Fact] public void Drivers_OneProblem_IsMedium() => Assert.Equal(Severity.Medium, Eval(CheckIds.DriversProblems, new JsonObject
    {
        ["devices"] = new JsonArray(new JsonObject { ["name"] = "Unknown device", ["errorCode"] = 28 }),
    }).Severity);
    [Fact] public void Drivers_None_IsOk() => Assert.Equal(Severity.Ok, Eval(CheckIds.DriversProblems, new JsonObject { ["devices"] = new JsonArray() }).Severity);

    [Fact] public void Services_AlwaysOk() => Assert.Equal(Severity.Ok, Eval(CheckIds.ServicesThirdParty, new JsonObject { ["services"] = new JsonArray("a", "b") }).Severity);

    [Fact] public void Unavailable_Passthrough()
    {
        var raw = new CheckResult(CheckIds.DiskHealth, Severity.Unavailable, "", "", new JsonObject(), "Access denied");
        var r = Rules.Rules.Apply(raw, Now);
        Assert.Equal(Severity.Unavailable, r.Severity);
        Assert.Equal("Access denied", r.UnavailableReason);
    }

    [Fact] public void MissingKeys_IsUnavailableNotCrash()
    {
        var r = Eval(CheckIds.DiskSpace, new JsonObject());
        Assert.Equal(Severity.Unavailable, r.Severity);
        Assert.NotNull(r.UnavailableReason);
    }

    [Fact] public void EveryRatedResult_HasTitle()
    {
        var r = Eval(CheckIds.CleanupTemp, Size(500 * MB));
        Assert.False(string.IsNullOrWhiteSpace(r.Title));
    }
}
