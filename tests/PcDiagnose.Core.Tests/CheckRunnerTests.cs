using System.Text.Json.Nodes;
using PcDiagnose.Core.Model;
using PcDiagnose.Core.Running;
using PcDiagnose.Core.Users;
using Xunit;

namespace PcDiagnose.Core.Tests;

public class CheckRunnerTests
{
    static readonly ScanContext Ctx = new(new InteractiveUser("bossie", "S-1-5-21-1", @"C:\Users\bossie", @"C:\Users\bossie\AppData\Local", "DESKTOP-1"));

    sealed class FakeCheck(string id, Func<CancellationToken, Task<JsonObject>> fn) : ICheck
    {
        public string Id => id;
        public Task<JsonObject> CollectAsync(ScanContext ctx, CancellationToken ct) => fn(ct);
    }

    static ICheck Ok(string id, JsonObject data) => new FakeCheck(id, _ => Task.FromResult(data));

    [Fact]
    public async Task Runner_ThrowingCheck_IsUnavailableAndOthersComplete()
    {
        var runner = new CheckRunner(new[]
        {
            new FakeCheck(CheckIds.DiskType, _ => throw new InvalidOperationException("WMI class missing")),
            Ok(CheckIds.DriversProblems, new JsonObject { ["devices"] = new JsonArray() }),
        }, TimeSpan.FromSeconds(5));

        var scan = await runner.RunAsync(Ctx, null, CancellationToken.None);

        Assert.Equal(2, scan.Checks.Count);
        var bad = Assert.Single(scan.Checks, c => c.CheckId == CheckIds.DiskType);
        Assert.Equal(Severity.Unavailable, bad.Severity);
        Assert.Contains("WMI class missing", bad.UnavailableReason);
        Assert.Equal(Severity.Ok, scan.Checks.Single(c => c.CheckId == CheckIds.DriversProblems).Severity);
        Assert.Equal(ScanResult.SchemaId, scan.Schema);
        Assert.Matches(@"^\d{4}-\d\d-\d\dT\d\d-\d\d-\d\dZ-[0-9a-f]{4}$", scan.ScanId);
    }

    [Fact]
    public async Task Runner_SlowCheck_TimesOut()
    {
        var runner = new CheckRunner(new ICheck[]
        {
            new FakeCheck(CheckIds.PerfCpu, async ct => { await Task.Delay(TimeSpan.FromSeconds(30), ct); return new JsonObject(); }),
        }, TimeSpan.FromMilliseconds(100));

        var scan = await runner.RunAsync(Ctx, null, CancellationToken.None);

        var r = Assert.Single(scan.Checks);
        Assert.Equal(Severity.Unavailable, r.Severity);
        Assert.StartsWith("Timed out", r.UnavailableReason);
    }

    [Fact]
    public async Task Runner_CheckIgnoringCancellation_StillTimesOut()
    {
        var runner = new CheckRunner(new ICheck[]
        {
            new FakeCheck(CheckIds.PerfCpu, async _ => { await Task.Delay(TimeSpan.FromSeconds(3)); return new JsonObject(); }),
        }, TimeSpan.FromMilliseconds(100));

        var sw = System.Diagnostics.Stopwatch.StartNew();
        var scan = await runner.RunAsync(Ctx, null, CancellationToken.None);

        Assert.True(sw.Elapsed < TimeSpan.FromSeconds(2), "runner waited for a check that ignored cancellation");
        Assert.Equal(Severity.Unavailable, Assert.Single(scan.Checks).Severity);
    }

    [Fact]
    public async Task Runner_AccessDenied_ReasonIsAccessDenied()
    {
        var runner = new CheckRunner(new ICheck[]
        {
            new FakeCheck(CheckIds.CleanupTemp, _ => throw new UnauthorizedAccessException("Access to the path is denied.")),
        }, TimeSpan.FromSeconds(5));

        var r = Assert.Single((await runner.RunAsync(Ctx, null, CancellationToken.None)).Checks);
        Assert.Equal("Access denied", r.UnavailableReason);
    }

    [Fact]
    public async Task Runner_AppliesRules()
    {
        var runner = new CheckRunner(new[]
        {
            Ok(CheckIds.CleanupTemp, new JsonObject { ["totalBytes"] = 6L * 1024 * 1024 * 1024, ["locations"] = new JsonArray() }),
        }, TimeSpan.FromSeconds(5));

        var r = Assert.Single((await runner.RunAsync(Ctx, null, CancellationToken.None)).Checks);
        Assert.Equal(Severity.Medium, r.Severity);
    }

    [Fact]
    public async Task Runner_ReportsProgressForEveryCheck()
    {
        var seen = new List<string>();
        var progress = new SyncProgress(p => { lock (seen) seen.Add(p.CheckId); });
        var runner = new CheckRunner(new[]
        {
            Ok(CheckIds.DriversProblems, new JsonObject { ["devices"] = new JsonArray() }),
            Ok(CheckIds.ServicesThirdParty, new JsonObject { ["services"] = new JsonArray() }),
        }, TimeSpan.FromSeconds(5));

        await runner.RunAsync(Ctx, progress, CancellationToken.None);

        Assert.Equal(2, seen.Count);
    }

    [Fact]
    public async Task Runner_ResultsInRegistrationOrder()
    {
        var runner = new CheckRunner(new[]
        {
            new FakeCheck(CheckIds.DriversProblems, async ct => { await Task.Delay(200, ct); return new JsonObject { ["devices"] = new JsonArray() }; }),
            Ok(CheckIds.ServicesThirdParty, new JsonObject { ["services"] = new JsonArray() }),
        }, TimeSpan.FromSeconds(5));

        var scan = await runner.RunAsync(Ctx, null, CancellationToken.None);
        Assert.Equal(new[] { CheckIds.DriversProblems, CheckIds.ServicesThirdParty }, scan.Checks.Select(c => c.CheckId).ToArray());
    }

    [Fact]
    public async Task Runner_NoChecks_ProducesValidEmptyScan()
    {
        var scan = await new CheckRunner(Array.Empty<ICheck>(), TimeSpan.FromSeconds(1)).RunAsync(Ctx, null, CancellationToken.None);
        Assert.Empty(scan.Checks);
        Assert.Equal(ScanResult.SchemaId, scan.Schema);
    }

    sealed class Sampler(string id, List<string> log) : ISamplingCheck
    {
        public string Id => id;
        public async Task<JsonObject> CollectAsync(ScanContext ctx, CancellationToken ct)
        {
            lock (log) log.Add("start:" + id);
            await Task.Delay(150, ct);
            lock (log) log.Add("end:" + id);
            return new JsonObject { ["avgPercent"] = 1.0, ["top"] = new JsonArray() };
        }
    }

    [Fact]
    public async Task Runner_SamplingChecksFinishBeforeOthersStart()
    {
        var log = new List<string>();
        var other = new FakeCheck(CheckIds.ServicesThirdParty, _ => { lock (log) log.Add("start:other"); return Task.FromResult(new JsonObject { ["services"] = new JsonArray() }); });
        var runner = new CheckRunner(new ICheck[] { other, new Sampler(CheckIds.PerfCpu, log) }, TimeSpan.FromSeconds(5));

        var scan = await runner.RunAsync(Ctx, null, CancellationToken.None);

        Assert.True(log.IndexOf("end:" + CheckIds.PerfCpu) < log.IndexOf("start:other"), string.Join(",", log));
        Assert.Equal(new[] { CheckIds.ServicesThirdParty, CheckIds.PerfCpu }, scan.Checks.Select(c => c.CheckId).ToArray());
    }

    sealed class SyncProgress(Action<ScanProgress> a) : IProgress<ScanProgress> { public void Report(ScanProgress v) => a(v); }
}
