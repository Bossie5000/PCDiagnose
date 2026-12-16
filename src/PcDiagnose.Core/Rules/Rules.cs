using System.Globalization;
using System.Text.Json.Nodes;
using PcDiagnose.Core.Model;
using T = PcDiagnose.Core.Rules.Thresholds;

namespace PcDiagnose.Core.Rules;

public static class Rules
{
    static readonly Dictionary<string, IRule> ById = new IRule[]
    {
        new Rule(CheckIds.SystemInfo, SystemInfo),
        new Rule(CheckIds.DiskSpace, DiskSpace),
        new Rule(CheckIds.DiskType, DiskType),
        new Rule(CheckIds.DiskHealth, DiskHealth),
        new Rule(CheckIds.CleanupTemp, (d, _) => Size(d, s => $"{s} of temporary files", T.TempMediumBytes, T.TempLowBytes)),
        new Rule(CheckIds.CleanupWuCache, (d, _) => Size(d, s => $"{s} of old Windows Update downloads", null, T.WuCacheLowBytes)),
        new Rule(CheckIds.CleanupRecycleBin, (d, _) => Size(d, s => $"{s} in the Recycle Bin", null, T.RecycleBinLowBytes)),
        new Rule(CheckIds.CleanupBrowserCache, (d, _) => Size(d, s => $"{s} of browser cache", null, T.BrowserCacheLowBytes)),
        new Rule(CheckIds.StartupItems, Startup),
        new Rule(CheckIds.PerfCpu, Cpu),
        new Rule(CheckIds.PerfMemory, Memory),
        new Rule(CheckIds.PerfDisk, DiskActivity),
        new Rule(CheckIds.PowerPlan, Power),
        new Rule(CheckIds.UpdatesPending, Updates),
        new Rule(CheckIds.EventsStability, Events),
        new Rule(CheckIds.DriversProblems, Drivers),
        new Rule(CheckIds.SecurityAv, Antivirus),
        new Rule(CheckIds.ServicesThirdParty, Services),
    }.ToDictionary(r => r.CheckId);

    /// <summary>Apply the built-in rule. Unavailable results pass through; unknown checks become Ok; bad data becomes Unavailable.</summary>
    public static CheckResult Apply(CheckResult raw, DateTimeOffset now)
    {
        if (raw.Severity == Severity.Unavailable) return raw;
        if (!ById.TryGetValue(raw.CheckId, out var rule))
            return raw with { Severity = Severity.Ok, Title = string.IsNullOrEmpty(raw.Title) ? raw.CheckId : raw.Title };
        try
        {
            var (sev, title, detail) = rule.Evaluate(raw.Data, now);
            return raw with { Severity = sev, Title = title, Detail = detail, UnavailableReason = null };
        }
        catch (Exception ex) when (ex is NullReferenceException or InvalidOperationException or FormatException or KeyNotFoundException)
        {
            return raw with { Severity = Severity.Unavailable, Title = raw.CheckId, Detail = "", UnavailableReason = "Incomplete data: " + ex.Message };
        }
    }

    sealed record Rule(string CheckId, Func<JsonObject, DateTimeOffset, (Severity, string, string)> Fn) : IRule
    {
        public (Severity Severity, string Title, string Detail) Evaluate(JsonObject data, DateTimeOffset now) => Fn(data, now);
    }

    // ---- helpers ----
    static JsonNode Req(JsonObject d, string key) => d[key] ?? throw new KeyNotFoundException($"missing '{key}'");
    static long L(JsonObject d, string key) => AsLong(Req(d, key));
    static double D(JsonObject d, string key) => AsDouble(Req(d, key));

    /// <summary>Numbers may be backed by int, long, double or JsonElement; read them uniformly.</summary>
    public static long AsLong(JsonNode n) => (long)AsDouble(n);
    public static double AsDouble(JsonNode n) => double.Parse(n.ToJsonString(), NumberStyles.Float, CultureInfo.InvariantCulture);
    static double? OptDouble(JsonNode? n) => n is null ? null : AsDouble(n);
    static bool B(JsonObject d, string key) => Req(d, key).GetValue<bool>();
    static JsonArray A(JsonObject d, string key) => Req(d, key).AsArray();
    static IEnumerable<JsonObject> Objs(JsonObject d, string key) => A(d, key).OfType<JsonObject>();

    public static string FormatBytes(long bytes) => bytes >= T.GB
        ? (bytes / (double)T.GB).ToString("0.#", CultureInfo.InvariantCulture) + " GB"
        : (bytes / (1024.0 * 1024)).ToString("0", CultureInfo.InvariantCulture) + " MB";

    static string Pct(double v) => Math.Floor(v).ToString("0", CultureInfo.InvariantCulture) + "%";

    // ---- rules ----
    static (Severity, string, string) SystemInfo(JsonObject d, DateTimeOffset _)
    {
        var hours = D(d, "uptimeHours");
        var days = (int)(hours / 24);
        return hours > T.UptimeLowHours
            ? (Severity.Low, $"PC hasn't been restarted in {days} days", "A restart clears out memory leaks and finishes pending updates.")
            : (Severity.Ok, "Recently restarted", days switch { 0 => "Up for less than a day.", 1 => "Up for 1 day.", _ => $"Up for {days} days." });
    }

    static (Severity, string, string) DiskSpace(JsonObject d, DateTimeOffset _)
    {
        var sys = Objs(d, "drives").FirstOrDefault(x => x["isSystem"]?.GetValue<bool>() == true)
                  ?? throw new InvalidOperationException("no system drive");
        var letter = sys["letter"]!.GetValue<string>();
        long total = L(sys, "totalBytes"), free = L(sys, "freeBytes");
        var pct = total > 0 ? free * 100.0 / total : 0;
        var detail = $"{FormatBytes(free)} free of {FormatBytes(total)}.";
        if (pct < T.SystemDriveHighFreePercent || free < T.SystemDriveHighFreeBytes)
            return (Severity.High, $"Drive {letter} is almost full ({Pct(pct)} free)", detail);
        if (pct < T.SystemDriveMediumFreePercent)
            return (Severity.Medium, $"Drive {letter} is getting full ({Pct(pct)} free)", detail);
        return (Severity.Ok, $"Drive {letter} has enough free space ({Pct(pct)} free)", detail);
    }

    static (Severity, string, string) DiskType(JsonObject d, DateTimeOffset _)
    {
        var sysHdd = Objs(d, "disks").Any(x => x["hostsSystem"]?.GetValue<bool>() == true && x["mediaType"]?.GetValue<string>() == "HDD");
        return sysHdd
            ? (Severity.Medium, "Windows is on a hard disk (HDD)", "Moving Windows to an SSD is usually the single biggest speed upgrade.")
            : (Severity.Ok, "Windows is on a fast drive", "");
    }

    static (Severity, string, string) DiskHealth(JsonObject d, DateTimeOffset _)
    {
        var sev = Severity.Ok;
        var notes = new List<string>();
        foreach (var disk in Objs(d, "disks"))
        {
            var status = disk["healthStatus"]?.GetValue<string>() ?? "Unknown";
            var wear = OptDouble(disk["wearPercent"]);
            var errs = (long?)OptDouble(disk["readErrorsTotal"]);
            if (status == "Unhealthy" || wear > T.DiskWearHighPercent)
            {
                sev = Severity.High;
                notes.Add($"status {status}" + (wear is not null ? $", wear {wear}%" : ""));
            }
            else if (status == "Warning" || errs >= T.DiskReadErrorsMedium)
            {
                if (sev < Severity.Medium) sev = Severity.Medium;
                notes.Add(status == "Warning" ? "status Warning" : $"{errs} read errors logged");
            }
            else if (errs > 0)
            {
                if (sev < Severity.Low) sev = Severity.Low;
                notes.Add(errs == 1 ? "1 read error logged over the drive's life" : $"{errs} read errors logged over the drive's life");
            }
        }
        return sev switch
        {
            Severity.High => (sev, "A drive is showing signs of failure", "Back up your files soon. " + string.Join("; ", notes)),
            Severity.Medium => (sev, "A drive reports a health warning", string.Join("; ", notes)),
            Severity.Low => (sev, "A drive has logged a few read errors", "A handful over a drive's life is normal; worth keeping an eye on. " + string.Join("; ", notes)),
            _ => (Severity.Ok, "Drives report healthy", ""),
        };
    }

    static (Severity, string, string) Size(JsonObject d, Func<string, string> phrase, long? medium, long low)
    {
        var bytes = L(d, "totalBytes");
        var partial = d["partial"]?.GetValue<bool>() == true;
        var title = phrase((partial ? "at least " : "") + FormatBytes(bytes));
        var note = partial ? " (still counting when the time limit ran out)" : "";
        if (medium is long m && bytes > m) return (Severity.Medium, title, "Safe to clean up." + note);
        if (bytes > low) return (Severity.Low, title, "Safe to clean up." + note);
        return (Severity.Ok, title, note.TrimStart());
    }

    static (Severity, string, string) Startup(JsonObject d, DateTimeOffset _)
    {
        var count = Objs(d, "items").Count(i => i["enabled"]?.GetValue<bool>() == true && i["isMicrosoft"]?.GetValue<bool>() != true);
        return count > T.StartupMediumCount
            ? (Severity.Medium, $"{count} programs start with Windows", "Each one slows down start-up and uses memory in the background.")
            : (Severity.Ok, $"{count} programs start with Windows", "");
    }

    static (Severity, string, string) Cpu(JsonObject d, DateTimeOffset _)
    {
        var avg = D(d, "avgPercent");
        return avg > T.CpuHighPercent
            ? (Severity.High, $"Processor is busy ({Pct(avg)}) even while idle", "Something running in the background is using most of the CPU.")
            : (Severity.Ok, $"Processor load is normal ({Pct(avg)})", "");
    }

    static (Severity, string, string) Memory(JsonObject d, DateTimeOffset _)
    {
        long total = L(d, "totalBytes"), avail = L(d, "availableBytes");
        var pct = total > 0 ? avail * 100.0 / total : 0;
        if (pct < T.MemoryHighAvailablePercent)
            return (Severity.High, $"Memory is almost full ({Pct(pct)} available)", $"{FormatBytes(avail)} of {FormatBytes(total)} available.");
        if (total <= T.MemoryMediumTotalBytes)
            return (Severity.Medium, $"Only {FormatBytes(total)} of memory installed", "Modern Windows runs best with 8 GB or more.");
        return (Severity.Ok, $"Memory is fine ({Pct(pct)} available)", "");
    }

    static (Severity, string, string) DiskActivity(JsonObject d, DateTimeOffset _)
    {
        var a = D(d, "avgActivePercent");
        return a > T.DiskActiveHighPercent
            ? (Severity.High, $"Drive is constantly busy ({Pct(a)})", "Something is reading or writing the drive non-stop.")
            : (Severity.Ok, $"Drive activity is normal ({Pct(a)})", "");
    }

    static (Severity, string, string) Power(JsonObject d, DateTimeOffset _)
    {
        var guid = Req(d, "activeSchemeGuid").GetValue<string>();
        var onAc = B(d, "onAc");
        return onAc && string.Equals(guid, T.PowerSaverGuid, StringComparison.OrdinalIgnoreCase)
            ? (Severity.Medium, "Power saver is on while plugged in", "Power saver deliberately slows the processor.")
            : (Severity.Ok, "Power settings are fine", "");
    }

    static (Severity, string, string) Updates(JsonObject d, DateTimeOffset now)
    {
        var reboot = B(d, "rebootPending");
        var lastStr = d["lastInstallUtc"]?.GetValue<string>();
        DateTimeOffset? last = lastStr is null ? null : DateTimeOffset.Parse(lastStr, CultureInfo.InvariantCulture);
        var days = last is null ? (int?)null : (int)(now - last.Value).TotalDays;
        if (reboot) return (Severity.Medium, "A restart is needed to finish updates", "Updates are half-installed until you restart.");
        if (days > T.UpdatesMediumDays) return (Severity.Medium, $"No updates installed in {days} days", "Check Windows Update.");
        return (Severity.Ok, "Windows Update looks fine", days is null ? "" : $"Last update {days} day(s) ago.");
    }

    static (Severity, string, string) Events(JsonObject d, DateTimeOffset _)
    {
        long bsod = L(d, "bugchecks"), disk = L(d, "diskErrors"), whea = L(d, "whea"),
             shut = L(d, "unexpectedShutdowns"), exh = L(d, "resourceExhaustion");
        var parts = new List<string>();
        if (bsod > 0) parts.Add($"{bsod} blue-screen crash(es)");
        if (disk > 0) parts.Add($"{disk} disk error(s)");
        if (whea > 0) parts.Add($"{whea} hardware error(s)");
        if (shut > 0) parts.Add($"{shut} unexpected shutdown(s)");
        if (exh > 0) parts.Add($"{exh} low-memory warning(s)");
        var detail = parts.Count > 0 ? "Last 14 days: " + string.Join(", ", parts) + "." : "";
        if (bsod > 0 || disk > 0 || whea > 0) return (Severity.High, "Serious errors in the system log", detail);
        if (shut >= T.UnexpectedShutdownsMedium || exh > 0) return (Severity.Medium, "Warnings in the system log", detail);
        return (Severity.Ok, "No serious errors in the system log", detail);
    }

    static (Severity, string, string) Drivers(JsonObject d, DateTimeOffset _)
    {
        var n = A(d, "devices").Count;
        return n > 0
            ? (Severity.Medium, n == 1 ? "1 device has a driver problem" : $"{n} devices have driver problems", "See Device Manager for devices with a warning icon.")
            : (Severity.Ok, "No driver problems found", "");
    }

    static (Severity, string, string) Antivirus(JsonObject d, DateTimeOffset _)
    {
        var active = Objs(d, "products").Count(p => p["realtimeOn"]?.GetValue<bool>() == true);
        if (active == 0) return (Severity.High, "No active antivirus protection", "Turn on Microsoft Defender or another antivirus.");
        if (active > 1) return (Severity.Medium, $"{active} antivirus programs are active at once", "Two real-time scanners fight each other and slow the PC.");
        return (Severity.Ok, "Antivirus is active", "");
    }

    static (Severity, string, string) Services(JsonObject d, DateTimeOffset _)
        => (Severity.Ok, $"{A(d, "services").Count} third-party services start automatically", "");
}
