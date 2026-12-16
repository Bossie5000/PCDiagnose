using System.Text.Json.Nodes;
using PcDiagnose.Core.Model;
using PcDiagnose.Core.Running;

namespace PcDiagnose.Windows.Checks;

public sealed class DiskTypeCheck : ICheck
{
    public string Id => CheckIds.DiskType;

    public Task<JsonObject> CollectAsync(ScanContext ctx, CancellationToken ct)
    {
        var sys = Storage.SystemDiskNumbers();
        var disks = new JsonArray();
        foreach (var d in Storage.PhysicalDisks())
        {
            using (d)
            {
                disks.Add(new JsonObject
                {
                    ["name"] = Wmi.Str(d, "FriendlyName"),
                    ["mediaType"] = Storage.MediaType(Wmi.Long(d, "MediaType")),
                    ["sizeBytes"] = Wmi.Long(d, "Size"),
                    ["hostsSystem"] = Wmi.Str(d, "DeviceId") is string id && sys.Contains(id),
                });
            }
        }
        return Task.FromResult(new JsonObject { ["disks"] = disks });
    }
}
