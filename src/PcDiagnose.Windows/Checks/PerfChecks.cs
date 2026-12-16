using System.Diagnostics;
using System.Text.Json.Nodes;
using PcDiagnose.Core.Model;
using PcDiagnose.Core.Parsing;
using PcDiagnose.Core.Running;
using static PcDiagnose.Windows.NativeMethods;

namespace PcDiagnose.Windows.Checks;

internal static class Sampling
{
    public static readonly TimeSpan Window = TimeSpan.FromSeconds(10);
}

/// <summary>Average machine CPU over 10 s (excluding this app) and top processes.</summary>
public sealed class CpuCheck : ISamplingCheck
{
    public string Id => CheckIds.PerfCpu;

    public async Task<JsonObject> CollectAsync(ScanContext ctx, CancellationToken ct)
    {
        var self = Process.GetCurrentProcess();
        var before = Snapshot();
        GetSystemTimes(out var i1, out var k1, out var u1);
        var self1 = self.TotalProcessorTime;
        var sw = Stopwatch.StartNew();

        await Task.Delay(Sampling.Window, ct);

        GetSystemTimes(out var i2, out var k2, out var u2);
        self.Refresh();
        var selfDelta = self.TotalProcessorTime - self1;
        var wall = sw.Elapsed;
        var after = Snapshot();

        // kernel time includes idle time.
        double total = (k2.Ticks - k1.Ticks) + (u2.Ticks - u1.Ticks);
        double busy = total - (i2.Ticks - i1.Ticks) - selfDelta.Ticks;
        var avg = total > 0 ? Math.Clamp(busy / total * 100.0, 0, 100) : 0;

        var cores = Environment.ProcessorCount;
        var top = after
            .Where(a => a.Key.Pid != Environment.ProcessId && before.ContainsKey(a.Key))
            .GroupBy(a => a.Key.Name, StringComparer.OrdinalIgnoreCase)
            .Select(g => (Name: g.Key, Pct: CpuMath.Percent(TimeSpan.FromTicks(g.Sum(a => (a.Value - before[a.Key]).Ticks)), wall, cores)))
            .Where(x => x.Pct >= 0.5)
            .OrderByDescending(x => x.Pct)
            .Take(10);

        var arr = new JsonArray();
        foreach (var (name, pct) in top) arr.Add(new JsonObject { ["name"] = name, ["percent"] = Math.Round(pct, 1) });
        return new JsonObject { ["avgPercent"] = Math.Round(avg, 1), ["logicalCores"] = cores, ["top"] = arr };
    }

    static Dictionary<(int Pid, string Name), TimeSpan> Snapshot()
    {
        var d = new Dictionary<(int, string), TimeSpan>();
        foreach (var p in Process.GetProcesses())
        {
            using (p)
            {
                try { d[(p.Id, p.ProcessName)] = p.TotalProcessorTime; }
                catch (Exception e) when (e is System.ComponentModel.Win32Exception or InvalidOperationException) { }
            }
        }
        return d;
    }
}

/// <summary>Busiest physical disk's active time over 10 s, from raw perf data (language-independent WMI class).</summary>
public sealed class DiskActivityCheck : ISamplingCheck
{
    public string Id => CheckIds.PerfDisk;

    public async Task<JsonObject> CollectAsync(ScanContext ctx, CancellationToken ct)
    {
        var s1 = Sample();
        await Task.Delay(Sampling.Window, ct);
        var s2 = Sample();

        double worst = 0;
        foreach (var (name, (idle2, ts2)) in s2)
        {
            if (!s1.TryGetValue(name, out var a) || ts2 <= a.Ts) continue;
            var idlePct = Math.Clamp((idle2 - a.Idle) * 100.0 / (ts2 - a.Ts), 0, 100);
            worst = Math.Max(worst, 100 - idlePct);
        }
        return new JsonObject { ["avgActivePercent"] = Math.Round(worst, 1), ["disks"] = s2.Count };
    }

    static Dictionary<string, (ulong Idle, ulong Ts)> Sample()
    {
        var d = new Dictionary<string, (ulong, ulong)>();
        foreach (var o in Wmi.Query(Wmi.Cimv2, "SELECT Name, PercentIdleTime, Timestamp_Sys100NS FROM Win32_PerfRawData_PerfDisk_PhysicalDisk"))
        {
            using (o)
            {
                var name = Wmi.Str(o, "Name");
                if (name is null || name == "_Total") continue;
                d[name] = (Convert.ToUInt64(o["PercentIdleTime"]), Convert.ToUInt64(o["Timestamp_Sys100NS"]));
            }
        }
        return d;
    }
}

public sealed class MemoryCheck : ICheck
{
    public string Id => CheckIds.PerfMemory;

    public Task<JsonObject> CollectAsync(ScanContext ctx, CancellationToken ct)
    {
        var ms = new MEMORYSTATUSEX { Length = (uint)System.Runtime.InteropServices.Marshal.SizeOf<MEMORYSTATUSEX>() };
        if (!GlobalMemoryStatusEx(ref ms)) throw new InvalidOperationException("GlobalMemoryStatusEx failed");

        var byName = new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase);
        foreach (var p in Process.GetProcesses())
        {
            using (p)
            {
                try { byName[p.ProcessName] = byName.GetValueOrDefault(p.ProcessName) + p.WorkingSet64; }
                catch (InvalidOperationException) { }
            }
        }
        var top = new JsonArray();
        foreach (var (name, bytes) in byName.OrderByDescending(kv => kv.Value).Take(10))
            top.Add(new JsonObject { ["name"] = name, ["bytes"] = bytes });

        return Task.FromResult(new JsonObject
        {
            ["totalBytes"] = (long)ms.TotalPhys,
            ["availableBytes"] = (long)ms.AvailPhys,
            ["commitLimitBytes"] = (long)ms.TotalPageFile,
            ["commitUsedBytes"] = (long)(ms.TotalPageFile - ms.AvailPageFile),
            ["top"] = top,
        });
    }
}

public sealed class PowerPlanCheck : ICheck
{
    public string Id => CheckIds.PowerPlan;

    public async Task<JsonObject> CollectAsync(ScanContext ctx, CancellationToken ct)
    {
        var psi = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "powercfg.exe"), "/getactivescheme")
        {
            RedirectStandardOutput = true, UseShellExecute = false, CreateNoWindow = true,
        };
        using var proc = Process.Start(psi) ?? throw new InvalidOperationException("powercfg did not start");
        var output = await proc.StandardOutput.ReadToEndAsync(ct);
        await proc.WaitForExitAsync(ct);
        var guid = PowerCfg.ParseActiveGuid(output) ?? throw new InvalidOperationException("Could not read the active power plan");

        GetSystemPowerStatus(out var ps);
        return new JsonObject
        {
            ["activeSchemeGuid"] = guid,
            ["onAc"] = ps.ACLineStatus != 0, // 1 = plugged in, 255 = unknown (desktops) → treat as AC
            ["hasBattery"] = ps.BatteryFlag != 128 && ps.BatteryFlag != 255,
            ["batterySaverOn"] = ps.SystemStatusFlag == 1,
        };
    }
}
