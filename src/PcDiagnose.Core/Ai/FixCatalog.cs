using PcDiagnose.Core.Model;

namespace PcDiagnose.Core.Ai;

/// <param name="ManualSteps">Our own do-it-yourself text, shown in v1 instead of a working button.</param>
public sealed record FixDef(string Id, string Meaning, string ManualSteps, bool TakesTarget);

/// <summary>The only actions the AI may recommend (spec §8). v1 executes none of them.</summary>
public static class FixCatalog
{
    public static readonly IReadOnlyList<FixDef> All = new FixDef[]
    {
        new("temp.cleanup", "Delete temporary files", "Settings › System › Storage › Temporary files → tick 'Temporary files' → Remove files.", false),
        new("wucache.cleanup", "Delete old Windows Update downloads", "Settings › System › Storage › Temporary files → tick 'Windows Update Cleanup' → Remove files.", false),
        new("recyclebin.empty", "Empty the Recycle Bin", "Right-click the Recycle Bin on the desktop → Empty Recycle Bin. Check nothing you need is in it first.", false),
        new("browsercache.cleanup", "Clear browser caches", "In your browser press Ctrl+Shift+Delete, choose 'Cached images and files' only, and clear.", false),
        new("startup.disable", "Stop a program starting with Windows (target: startup item id)", "Open Task Manager (Ctrl+Shift+Esc) › Startup apps → right-click the program → Disable.", true),
        new("power.set", "Switch power mode (target: balanced or high)", "Settings › System › Power & battery › Power mode → choose 'Balanced' or 'Best performance'.", true),
        new("storagesense.enable", "Turn on Storage Sense (automatic cleanup)", "Settings › System › Storage → turn on Storage Sense.", false),
        new("system.restart", "Restart the PC", "Save your work, then Start › Power › Restart (not Shut down).", false),
        new("updates.open", "Open Windows Update", "Settings › Windows Update → Check for updates, then restart if asked.", false),
        new("diskcleanup.open", "Open Disk Cleanup", "Start → type 'Disk Cleanup' → open it → 'Clean up system files' → tick the big items → OK.", false),
    };

    static readonly string[] PowerTargets = { "balanced", "high" };

    /// <summary>
    /// Validate an AI-supplied fix id like "startup.disable:run-hkcu-spotify".
    /// <paramref name="redact"/> lets ids that the prompt showed in redacted form map back to the real item.
    /// </summary>
    public static bool TryResolve(string fixId, ScanResult scan, out FixDef? def, out string? target, Func<string, string>? redact = null)
    {
        def = null; target = null;
        if (string.IsNullOrWhiteSpace(fixId)) return false;
        var colon = fixId.IndexOf(':');
        var id = (colon < 0 ? fixId : fixId[..colon]).Trim();
        var arg = colon < 0 ? null : fixId[(colon + 1)..].Trim();

        var found = All.FirstOrDefault(f => f.Id == id);
        if (found is null) return false;
        if (!found.TakesTarget) { if (!string.IsNullOrEmpty(arg)) return false; def = found; return true; }
        if (string.IsNullOrEmpty(arg)) return false;

        string? resolved = found.Id switch
        {
            "power.set" => PowerTargets.FirstOrDefault(t => t == arg.ToLowerInvariant()),
            "startup.disable" => StartupIds(scan).FirstOrDefault(real => real == arg || (redact is not null && redact(real) == arg)),
            _ => null,
        };
        if (resolved is null) return false;
        def = found; target = resolved;
        return true;
    }

    static IEnumerable<string> StartupIds(ScanResult scan) =>
        scan.Checks.Where(c => c.CheckId == CheckIds.StartupItems)
            .SelectMany(c => c.Data["items"]?.AsArray() ?? new System.Text.Json.Nodes.JsonArray())
            .Select(i => i?["id"]?.GetValue<string>())
            .OfType<string>();
}
