using System.Text.Json.Nodes;
using PcDiagnose.Core.Model;
using PcDiagnose.Core.Running;

namespace PcDiagnose.Windows.Checks;

public sealed class DiskSpaceCheck : ICheck
{
    public string Id => CheckIds.DiskSpace;

    public Task<JsonObject> CollectAsync(ScanContext ctx, CancellationToken ct)
    {
        var systemRoot = Path.GetPathRoot(Environment.SystemDirectory) ?? @"C:\";
        var drives = new JsonArray();
        foreach (var d in Storage.FixedDrives())
        {
            drives.Add(new JsonObject
            {
                ["letter"] = d.Name.TrimEnd('\\'),
                ["isSystem"] = string.Equals(d.Name, systemRoot, StringComparison.OrdinalIgnoreCase),
                ["totalBytes"] = d.TotalSize,
                ["freeBytes"] = d.AvailableFreeSpace,
            });
        }
        return Task.FromResult(new JsonObject { ["drives"] = drives });
    }
}
