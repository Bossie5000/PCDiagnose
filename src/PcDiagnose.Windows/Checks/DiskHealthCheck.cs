using System.Text.Json.Nodes;
using PcDiagnose.Core.Model;
using PcDiagnose.Core.Running;

namespace PcDiagnose.Windows.Checks;

public sealed class DiskHealthCheck : ICheck
{
    public string Id => CheckIds.DiskHealth;

    public Task<JsonObject> CollectAsync(ScanContext ctx, CancellationToken ct)
    {
        var disks = new JsonArray();
        foreach (var d in Storage.PhysicalDisks())
        {
            using (d)
            {
                var o = new JsonObject
                {
                    ["name"] = Wmi.Str(d, "FriendlyName"),
                    ["healthStatus"] = Storage.Health(Wmi.Long(d, "HealthStatus")),
                };
                if (Storage.Reliability(d) is JsonObject rel)
                    foreach (var (k, v) in rel.ToList())
                        if (v is not null) o[k] = v.DeepClone();
                disks.Add(o);
            }
        }
        return Task.FromResult(new JsonObject { ["disks"] = disks });
    }
}
