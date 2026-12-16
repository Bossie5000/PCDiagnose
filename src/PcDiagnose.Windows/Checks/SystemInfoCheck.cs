using System.Text.Json.Nodes;
using PcDiagnose.Core.Model;
using PcDiagnose.Core.Running;

namespace PcDiagnose.Windows.Checks;

public sealed class SystemInfoCheck : ICheck
{
    public string Id => CheckIds.SystemInfo;

    public Task<JsonObject> CollectAsync(ScanContext ctx, CancellationToken ct)
    {
        var data = new JsonObject { ["uptimeHours"] = Environment.TickCount64 / 3_600_000.0 };
        foreach (var os in Wmi.Query(Wmi.Cimv2, "SELECT Caption, Version, BuildNumber, InstallDate FROM Win32_OperatingSystem"))
        {
            data["os"] = Wmi.Str(os, "Caption");
            data["osVersion"] = Wmi.Str(os, "Version");
            data["osBuild"] = Wmi.Str(os, "BuildNumber");
            if (Wmi.Str(os, "InstallDate") is string inst)
                data["installDate"] = System.Management.ManagementDateTimeConverter.ToDateTime(inst).ToString("yyyy-MM-dd");
        }
        foreach (var cpu in Wmi.Query(Wmi.Cimv2, "SELECT Name, NumberOfCores, NumberOfLogicalProcessors FROM Win32_Processor").Take(1))
        {
            data["cpu"] = Wmi.Str(cpu, "Name")?.Trim();
            data["cpuCores"] = Wmi.Int(cpu, "NumberOfCores");
            data["cpuThreads"] = Wmi.Int(cpu, "NumberOfLogicalProcessors");
        }
        foreach (var cs in Wmi.Query(Wmi.Cimv2, "SELECT Manufacturer, Model, TotalPhysicalMemory FROM Win32_ComputerSystem"))
        {
            data["manufacturer"] = Wmi.Str(cs, "Manufacturer");
            data["model"] = Wmi.Str(cs, "Model");
            data["ramBytes"] = Wmi.Long(cs, "TotalPhysicalMemory");
        }
        var gpus = new JsonArray();
        foreach (var gpu in Wmi.Query(Wmi.Cimv2, "SELECT Name FROM Win32_VideoController"))
            if (Wmi.Str(gpu, "Name") is string n) gpus.Add(n);
        data["gpus"] = gpus;
        return Task.FromResult(data);
    }
}
