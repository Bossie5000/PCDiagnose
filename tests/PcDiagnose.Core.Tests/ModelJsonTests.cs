using System.Text.Json;
using System.Text.Json.Nodes;
using PcDiagnose.Core.Json;
using PcDiagnose.Core.Model;
using Xunit;

namespace PcDiagnose.Core.Tests;

public class ModelJsonTests
{
    [Fact]
    public void ScanResult_RoundTrips()
    {
        var scan = new ScanResult(
            ScanResult.SchemaId,
            "2026-12-16T08-30-12Z-7f3a",
            new DateTimeOffset(2026, 12, 16, 8, 30, 12, TimeSpan.Zero),
            TimeSpan.FromSeconds(42),
            "0.1.0",
            new[]
            {
                new CheckResult(CheckIds.DiskSpace, Severity.Medium, "Drive C: is getting full", "18% free",
                    new JsonObject { ["freeBytes"] = 123 }, null),
            });

        var json = JsonSerializer.Serialize(scan, JsonDefaults.Options);
        var back = JsonSerializer.Deserialize<ScanResult>(json, JsonDefaults.Options)!;

        Assert.Contains("\"severity\":\"medium\"", json);
        Assert.Contains("\"schema\":\"pcdiag-scan/1\"", json);
        Assert.Equal(scan.ScanId, back.ScanId);
        Assert.Equal(scan.StartedAt, back.StartedAt);
        Assert.Equal(scan.Duration, back.Duration);
        Assert.Equal(Severity.Medium, back.Checks[0].Severity);
        Assert.Equal(123, back.Checks[0].Data["freeBytes"]!.GetValue<int>());
    }

    [Fact]
    public void ScanId_HasExpectedShape()
    {
        var id = ScanId.New(new DateTimeOffset(2026, 12, 16, 10, 30, 12, TimeSpan.FromHours(2)));
        Assert.Matches(@"^\d{4}-\d\d-\d\dT\d\d-\d\d-\d\dZ-[0-9a-f]{4}$", id);
        Assert.StartsWith("2026-12-16T08-30-12Z-", id);
    }
}
