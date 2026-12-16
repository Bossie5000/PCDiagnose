using System.Globalization;
using System.Text;
using PcDiagnose.Core.Ai;
using PcDiagnose.Core.Model;

namespace PcDiagnose.Core.Review;

/// <summary>Display strings for the Review screen and the text export.</summary>
public static class ReviewText
{
    static readonly Dictionary<string, string> Names = new()
    {
        [CheckIds.SystemInfo] = "System & uptime",
        [CheckIds.DiskSpace] = "Free disk space",
        [CheckIds.DiskType] = "Drive type",
        [CheckIds.DiskHealth] = "Drive health",
        [CheckIds.CleanupTemp] = "Temporary files",
        [CheckIds.CleanupWuCache] = "Windows Update cache",
        [CheckIds.CleanupRecycleBin] = "Recycle Bin",
        [CheckIds.CleanupBrowserCache] = "Browser caches",
        [CheckIds.StartupItems] = "Startup programs",
        [CheckIds.PerfCpu] = "Processor load",
        [CheckIds.PerfMemory] = "Memory",
        [CheckIds.PerfDisk] = "Drive activity",
        [CheckIds.PowerPlan] = "Power settings",
        [CheckIds.UpdatesPending] = "Windows Update",
        [CheckIds.EventsStability] = "Crashes & errors",
        [CheckIds.DriversProblems] = "Drivers",
        [CheckIds.SecurityAv] = "Antivirus",
        [CheckIds.ServicesThirdParty] = "Background services",
    };

    public static string FriendlyName(string checkId) => Names.GetValueOrDefault(checkId, checkId);

    static int Rank(string s) => s switch { "high" => 0, "medium" => 1, "low" => 2, "ok" or "info" => 3, _ => 4 };
    static string AppName(Severity s) => s.ToString().ToLowerInvariant();

    /// <summary>The more severe of app and AI rating: high | medium | low | ok | info | unavailable.</summary>
    public static string DisplaySeverity(ReviewItem i)
    {
        var app = AppName(i.AppSeverity);
        if (i.AiSeverity is null) return app;
        return Rank(i.AiSeverity) < Rank(app) ? i.AiSeverity : app;
    }

    /// <summary>"App: medium · AI: high" when they genuinely disagree; null otherwise.</summary>
    public static string? SeverityNote(ReviewItem i)
    {
        if (i.AiSeverity is null || i.IsOtherObservation) return null;
        var app = AppName(i.AppSeverity);
        return Rank(app) == Rank(i.AiSeverity) ? null : $"App: {app} · AI: {i.AiSeverity}";
    }

    public static string Export(ScanResult scan, AnalysisReply? reply, IReadOnlyList<ReviewItem> items)
    {
        var sb = new StringBuilder();
        sb.AppendLine("PC Diagnose report");
        sb.AppendLine("Scan: " + scan.StartedAt.ToLocalTime().ToString("d MMMM yyyy HH:mm", CultureInfo.InvariantCulture));
        if (!string.IsNullOrWhiteSpace(reply?.Summary)) { sb.AppendLine(); sb.AppendLine(reply!.Summary); }
        foreach (var i in items)
        {
            sb.AppendLine();
            sb.AppendLine($"[{DisplaySeverity(i).ToUpperInvariant()}] {FriendlyName(i.CheckId)}: {i.Title}");
            if (!string.IsNullOrWhiteSpace(i.Explanation)) sb.AppendLine("  " + i.Explanation);
            if (!string.IsNullOrWhiteSpace(i.Evidence)) sb.AppendLine("  Evidence: " + i.Evidence);
            foreach (var a in i.Actions)
            {
                if (a.FixId is not null && FixCatalog.All.FirstOrDefault(f => f.Id == a.FixId) is { } def)
                    sb.AppendLine($"  - {def.Meaning}{(a.Target is null ? "" : $" ({a.Target})")}: {def.ManualSteps}" + (a.Why is null ? "" : $" — {a.Why}"));
                else if (a.Manual is not null)
                    sb.AppendLine($"  - (AI advice) {a.Manual}");
            }
        }
        return sb.ToString();
    }
}
