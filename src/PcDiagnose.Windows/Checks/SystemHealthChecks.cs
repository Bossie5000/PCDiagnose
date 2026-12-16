using System.Diagnostics;
using System.Diagnostics.Eventing.Reader;
using System.Runtime.InteropServices;
using System.Text.Json.Nodes;
using Microsoft.Win32;
using PcDiagnose.Core.Model;
using PcDiagnose.Core.Parsing;
using PcDiagnose.Core.Running;

namespace PcDiagnose.Windows.Checks;

public sealed class UpdatesCheck : ICheck
{
    public string Id => CheckIds.UpdatesPending;

    public Task<JsonObject> CollectAsync(ScanContext ctx, CancellationToken ct)
    {
        using var hklm = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64);
        bool KeyExists(string path) { using var k = hklm.OpenSubKey(path); return k is not null; }
        using var sm = hklm.OpenSubKey(@"SYSTEM\CurrentControlSet\Control\Session Manager");

        var reboot = KeyExists(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Component Based Servicing\RebootPending")
                  || KeyExists(@"SOFTWARE\Microsoft\Windows\CurrentVersion\WindowsUpdate\Auto Update\RebootRequired")
                  || sm?.GetValue("PendingFileRenameOperations") is string[] { Length: > 0 };

        var data = new JsonObject { ["rebootPending"] = reboot };
        if (LastSuccessfulInstall() is DateTime last)
            data["lastInstallUtc"] = new DateTimeOffset(DateTime.SpecifyKind(last, DateTimeKind.Utc)).ToString("O");
        return Task.FromResult(data);
    }

    static DateTime? LastSuccessfulInstall()
    {
        try
        {
            var type = Type.GetTypeFromProgID("Microsoft.Update.Session");
            if (type is null) return null;
            dynamic session = Activator.CreateInstance(type)!;
            dynamic searcher = session.CreateUpdateSearcher();
            int count = searcher.GetTotalHistoryCount();
            if (count == 0) return null;
            DateTime? best = null;
            foreach (var entry in searcher.QueryHistory(0, Math.Min(count, 200)))
            {
                if ((int)entry.ResultCode != 2) continue; // 2 = succeeded
                // Defender definition/platform updates arrive almost daily and would hide a stuck Windows Update.
                string title = entry.Title ?? "";
                if (title.Contains("KB2267602") || title.Contains("KB4052623") || title.Contains("KB915597")) continue;
                DateTime d = entry.Date;
                if (best is null || d > best) best = d;
            }
            return best;
        }
        catch (COMException) { return null; }
    }
}

public sealed class EventsCheck : ICheck
{
    public string Id => CheckIds.EventsStability;
    const long WindowMs = 14L * 24 * 60 * 60 * 1000;

    static readonly (string Log, string Provider, int[] Ids)[] Queries =
    {
        ("System", "Microsoft-Windows-Kernel-Power", new[] { 41 }),
        ("System", "Microsoft-Windows-WER-SystemErrorReporting", new[] { 1001 }),
        ("System", "disk", new[] { 7, 51, 153 }),
        ("System", "Ntfs", new[] { 55 }),
        ("System", "Microsoft-Windows-Ntfs", new[] { 55 }),
        ("System", "Microsoft-Windows-WHEA-Logger", Array.Empty<int>()),
        ("System", "Microsoft-Windows-Resource-Exhaustion-Detector", new[] { 2004 }),
        ("Application", "Application Error", new[] { 1000 }),
    };

    public Task<JsonObject> CollectAsync(ScanContext ctx, CancellationToken ct)
    {
        var events = new List<EventInfo>();
        foreach (var (log, provider, ids) in Queries)
        {
            ct.ThrowIfCancellationRequested();
            var idFilter = ids.Length == 0 ? "" : " and (" + string.Join(" or ", ids.Select(i => $"EventID={i}")) + ")";
            var xpath = $"*[System[Provider[@Name='{provider}']{idFilter} and TimeCreated[timediff(@SystemTime) <= {WindowMs}]]]";
            try
            {
                using var reader = new EventLogReader(new EventLogQuery(log, PathType.LogName, xpath));
                for (var rec = reader.ReadEvent(); rec is not null; rec = reader.ReadEvent())
                {
                    using (rec)
                    {
                        // Normalise "Microsoft-Windows-Ntfs" to "Ntfs" so the tally counts both.
                        var prov = provider == "Microsoft-Windows-Ntfs" ? "Ntfs" : provider;
                        var app = prov == "Application Error" && rec.Properties.Count > 0 ? rec.Properties[0].Value?.ToString() : null;
                        events.Add(new EventInfo(prov, rec.Id, app));
                    }
                }
            }
            catch (EventLogNotFoundException) { }
            catch (EventLogException) { }
        }

        var t = EventTally.From(events);
        var top = new JsonArray();
        foreach (var (app, count) in t.TopCrashers) top.Add(new JsonObject { ["app"] = app, ["count"] = count });
        return Task.FromResult(new JsonObject
        {
            ["days"] = 14,
            ["unexpectedShutdowns"] = t.UnexpectedShutdowns,
            ["bugchecks"] = t.Bugchecks,
            ["diskErrors"] = t.DiskErrors,
            ["whea"] = t.Whea,
            ["resourceExhaustion"] = t.ResourceExhaustion,
            ["appCrashes"] = t.AppCrashes,
            ["topCrashers"] = top,
        });
    }
}

public sealed class DriversCheck : ICheck
{
    public string Id => CheckIds.DriversProblems;

    public Task<JsonObject> CollectAsync(ScanContext ctx, CancellationToken ct)
    {
        var devices = new JsonArray();
        // 22 = disabled on purpose, 45 = not plugged in right now; neither is a fault.
        foreach (var d in Wmi.Query(Wmi.Cimv2, "SELECT Name, ConfigManagerErrorCode FROM Win32_PnPEntity WHERE ConfigManagerErrorCode <> 0 AND ConfigManagerErrorCode <> 22 AND ConfigManagerErrorCode <> 45"))
        {
            using (d)
                devices.Add(new JsonObject { ["name"] = Wmi.Str(d, "Name") ?? "Unknown device", ["errorCode"] = Wmi.Int(d, "ConfigManagerErrorCode") });
        }
        return Task.FromResult(new JsonObject { ["devices"] = devices });
    }
}

public sealed class SecurityCheck : ICheck
{
    public string Id => CheckIds.SecurityAv;

    public Task<JsonObject> CollectAsync(ScanContext ctx, CancellationToken ct)
    {
        var products = new JsonArray();
        try
        {
            foreach (var p in Wmi.Query(Wmi.SecurityCenter, "SELECT displayName, productState FROM AntiVirusProduct"))
            {
                using (p)
                {
                    var state = Wmi.Long(p, "productState") ?? 0;
                    products.Add(new JsonObject { ["name"] = Wmi.Str(p, "displayName"), ["realtimeOn"] = AvState.RealtimeOn(state) });
                }
            }
        }
        catch (System.Management.ManagementException) { }

        // Security Center can be empty or missing (Windows Server, broken WMI). Ask Defender directly before reporting "none".
        if (products.Count == 0)
        {
            try
            {
                foreach (var d in Wmi.Query(@"root\Microsoft\Windows\Defender", "SELECT RealTimeProtectionEnabled FROM MSFT_MpComputerStatus"))
                    using (d)
                        products.Add(new JsonObject { ["name"] = "Microsoft Defender Antivirus", ["realtimeOn"] = d["RealTimeProtectionEnabled"] is true });
            }
            catch (System.Management.ManagementException) { }
        }
        return Task.FromResult(new JsonObject { ["products"] = products });
    }
}

public sealed class ServicesCheck : ICheck
{
    public string Id => CheckIds.ServicesThirdParty;

    public Task<JsonObject> CollectAsync(ScanContext ctx, CancellationToken ct)
    {
        var windows = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
        var services = new JsonArray();
        foreach (var s in Wmi.Query(Wmi.Cimv2, "SELECT DisplayName, PathName, State FROM Win32_Service WHERE StartMode = 'Auto'"))
        {
            using (s)
            {
                var exe = StartupItemsCheck.ExeFromCommand(Wmi.Str(s, "PathName"));
                if (exe is null || exe.StartsWith(windows, StringComparison.OrdinalIgnoreCase)) continue;
                string? company = null;
                try { if (File.Exists(exe)) company = FileVersionInfo.GetVersionInfo(exe).CompanyName; } catch (FileNotFoundException) { }
                if (company?.StartsWith("Microsoft", StringComparison.OrdinalIgnoreCase) == true) continue;
                services.Add(new JsonObject
                {
                    ["name"] = Wmi.Str(s, "DisplayName"),
                    ["publisher"] = company?.Trim(),
                    ["running"] = Wmi.Str(s, "State") == "Running",
                });
            }
        }
        return Task.FromResult(new JsonObject { ["services"] = services });
    }
}
