using System.Text.Json.Nodes;
using PcDiagnose.Core.Running;

namespace PcDiagnose.Windows.Checks;

/// <summary>Base for "how big is this cache" checks: emits totalBytes and locations[]{name,bytes}.</summary>
public abstract class SizeCheck : ICheck
{
    public abstract string Id { get; }

    /// <summary>Friendly location names (no paths, they'd leak usernames) with the folders they cover.</summary>
    protected abstract IEnumerable<(string Name, IReadOnlyList<string> Roots)> Locations(ScanContext ctx);

    /// <summary>Stay under the runner's 20 s timeout: report a partial total rather than nothing.</summary>
    static readonly TimeSpan Budget = TimeSpan.FromSeconds(15);

    public Task<JsonObject> CollectAsync(ScanContext ctx, CancellationToken ct)
    {
        long total = 0;
        var partial = false;
        var sw = System.Diagnostics.Stopwatch.StartNew();
        var locations = new JsonArray();
        foreach (var (name, roots) in Locations(ctx))
        {
            var left = Budget - sw.Elapsed;
            var (bytes, complete) = FolderSize.SumWithin(roots, left > TimeSpan.Zero ? left : TimeSpan.Zero, ct);
            partial |= !complete;
            total += bytes;
            locations.Add(new JsonObject { ["name"] = name, ["bytes"] = bytes, ["partial"] = !complete });
        }
        return Task.FromResult(new JsonObject { ["totalBytes"] = total, ["partial"] = partial, ["locations"] = locations });
    }

    protected static string WindowsDir => Environment.GetFolderPath(Environment.SpecialFolder.Windows);

    protected static IReadOnlyList<string> Subdirs(string parent, params string[] relative)
    {
        if (!Directory.Exists(parent)) return Array.Empty<string>();
        try
        {
            return Directory.EnumerateDirectories(parent)
                .SelectMany(p => relative.Select(r => Path.Combine(p, r)))
                .ToList();
        }
        catch (UnauthorizedAccessException) { return Array.Empty<string>(); }
    }
}

public sealed class TempCheck : SizeCheck
{
    public override string Id => Core.Model.CheckIds.CleanupTemp;
    protected override IEnumerable<(string, IReadOnlyList<string>)> Locations(ScanContext ctx)
    {
        yield return ("Your temp folder", new[] { Path.Combine(ctx.User.LocalAppData, "Temp") });
        yield return ("Windows temp folder", new[] { Path.Combine(WindowsDir, "Temp") });
    }
}

public sealed class WuCacheCheck : SizeCheck
{
    public override string Id => Core.Model.CheckIds.CleanupWuCache;
    protected override IEnumerable<(string, IReadOnlyList<string>)> Locations(ScanContext ctx)
    {
        yield return ("Windows Update downloads", new[] { Path.Combine(WindowsDir, "SoftwareDistribution", "Download") });
    }
}

public sealed class RecycleBinCheck : SizeCheck
{
    public override string Id => Core.Model.CheckIds.CleanupRecycleBin;
    protected override IEnumerable<(string, IReadOnlyList<string>)> Locations(ScanContext ctx)
    {
        foreach (var d in Storage.FixedDrives())
            yield return ($"Recycle Bin on {d.Name.TrimEnd('\\')}", new[] { Path.Combine(d.Name, "$Recycle.Bin", ctx.User.Sid) });
    }
}

public sealed class BrowserCacheCheck : SizeCheck
{
    public override string Id => Core.Model.CheckIds.CleanupBrowserCache;
    protected override IEnumerable<(string, IReadOnlyList<string>)> Locations(ScanContext ctx)
    {
        var local = ctx.User.LocalAppData;
        yield return ("Chrome", Subdirs(Path.Combine(local, "Google", "Chrome", "User Data"), "Cache", "Code Cache"));
        yield return ("Edge", Subdirs(Path.Combine(local, "Microsoft", "Edge", "User Data"), "Cache", "Code Cache"));
        yield return ("Firefox", Subdirs(Path.Combine(local, "Mozilla", "Firefox", "Profiles"), "cache2"));
    }
}
