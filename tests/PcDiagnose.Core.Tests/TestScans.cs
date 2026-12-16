using System.Text.Json.Nodes;
using PcDiagnose.Core.Model;
using PcDiagnose.Core.Users;

namespace PcDiagnose.Core.Tests;

/// <summary>Scan fixtures built in code so personal data placement is explicit.</summary>
public static class TestScans
{
    public static readonly InteractiveUser User = new("Bossie", "S-1-5-21-1000", @"C:\Users\Bossie", @"C:\Users\Bossie\AppData\Local", "BOSSIE-PC");

    static CheckResult C(string id, Severity s, string title, JsonObject data, string detail = "") => new(id, s, title, detail, data, null);

    public static ScanResult Typical() => new(ScanResult.SchemaId, "2026-12-16T08-30-12Z-7f3a",
        new DateTimeOffset(2026, 12, 16, 8, 30, 12, TimeSpan.Zero), TimeSpan.FromSeconds(41), "0.1.0", new[]
        {
            C(CheckIds.SystemInfo, Severity.Ok, "Recently restarted", new JsonObject { ["uptimeHours"] = 20.5, ["model"] = "Inspiron 15", ["serialNumber"] = "ABC123XYZ", ["os"] = "Windows 11 Home" }),
            C(CheckIds.DiskSpace, Severity.High, "Drive C: is almost full (6% free)", new JsonObject
            {
                ["drives"] = new JsonArray(new JsonObject { ["letter"] = "C:", ["isSystem"] = true, ["totalBytes"] = 256L << 30, ["freeBytes"] = 15L << 30 }),
            }, "15 GB free of 256 GB."),
            C(CheckIds.CleanupTemp, Severity.Medium, "Temporary files use 6.2 GB", new JsonObject
            {
                ["totalBytes"] = 6L << 30,
                ["locations"] = new JsonArray(new JsonObject { ["name"] = @"C:\Users\Bossie\AppData\Local\Temp", ["bytes"] = 6L << 30 }),
            }),
            C(CheckIds.StartupItems, Severity.Medium, "12 programs start with Windows", new JsonObject
            {
                ["items"] = new JsonArray(
                    new JsonObject { ["id"] = "run-hkcu-spotify", ["name"] = "Spotify", ["publisher"] = "Spotify AB", ["isMicrosoft"] = false, ["enabled"] = true, ["source"] = "run-hkcu" },
                    new JsonObject { ["id"] = "startup-user-bossie-s-notes", ["name"] = "Bossie's notes", ["publisher"] = null, ["isMicrosoft"] = false, ["enabled"] = true, ["source"] = "startup-user" },
                    new JsonObject { ["id"] = "run-hkcu-old-tool", ["name"] = "Old tool", ["publisher"] = "X", ["isMicrosoft"] = false, ["enabled"] = false, ["source"] = "run-hkcu" }),
            }),
            C(CheckIds.EventsStability, Severity.Medium, "Warnings in the system log", new JsonObject
            {
                ["unexpectedShutdowns"] = 3, ["bugchecks"] = 0, ["diskErrors"] = 0, ["whea"] = 0, ["resourceExhaustion"] = 0, ["appCrashes"] = 2,
                ["topCrashers"] = new JsonArray(new JsonObject { ["app"] = "bossie-pc-helper.exe", ["count"] = 2 }),
            }, "Seen on BOSSIE-PC at 192.168.1.20 (mac 00-1A-2B-3C-4D-5E)."),
            C(CheckIds.PowerPlan, Severity.Ok, "Power settings are fine", new JsonObject { ["activeSchemeGuid"] = "381b4222-f694-41f0-9685-ff5bb260df2e", ["onAc"] = true }),
            new CheckResult(CheckIds.DiskHealth, Severity.Unavailable, CheckIds.DiskHealth, "", new JsonObject(), "Access denied"),
        });

    /// <summary>Hundreds of startup items, services and processes: must still fit the prompt budget.</summary>
    public static ScanResult Huge()
    {
        var typical = Typical();
        var items = new JsonArray();
        for (int i = 0; i < 300; i++)
            items.Add(new JsonObject { ["id"] = $"run-hklm-app-{i}", ["name"] = $"Application number {i} with a long name", ["publisher"] = "Some Vendor Incorporated", ["isMicrosoft"] = false, ["enabled"] = true, ["source"] = "run-hklm" });
        var services = new JsonArray();
        for (int i = 0; i < 400; i++)
            services.Add(new JsonObject { ["name"] = $"Vendor background service {i}", ["publisher"] = "Vendor Inc", ["running"] = true });
        var cpuTop = new JsonArray();
        var memTop = new JsonArray();
        for (int i = 0; i < 10; i++)
        {
            cpuTop.Add(new JsonObject { ["name"] = $"proc{i}", ["percent"] = 5.5 });
            memTop.Add(new JsonObject { ["name"] = $"proc{i}", ["bytes"] = 1L << 30 });
        }
        var checks = typical.Checks.Where(c => c.CheckId != CheckIds.StartupItems).ToList();
        checks.Add(new CheckResult(CheckIds.StartupItems, Severity.Medium, "300 programs start with Windows", "Each one slows start-up.", new JsonObject { ["items"] = items }, null));
        checks.Add(new CheckResult(CheckIds.ServicesThirdParty, Severity.Ok, "400 third-party services", "", new JsonObject { ["services"] = services }, null));
        checks.Add(new CheckResult(CheckIds.PerfCpu, Severity.Ok, "Processor load is normal", "", new JsonObject { ["avgPercent"] = 12.0, ["top"] = cpuTop }, null));
        checks.Add(new CheckResult(CheckIds.PerfMemory, Severity.Ok, "Memory is fine", "", new JsonObject { ["totalBytes"] = 16L << 30, ["availableBytes"] = 8L << 30, ["top"] = memTop }, null));
        return typical with { Checks = checks };
    }
}
