using PcDiagnose.Core.Storage;
using Xunit;

namespace PcDiagnose.Core.Tests;

public class ScanStoreTests : IDisposable
{
    readonly string _root = Directory.CreateTempSubdirectory("pcdiag-store-").FullName;
    public void Dispose() => Directory.Delete(_root, true);

    [Fact]
    public void Save_Load_RoundTrip()
    {
        var store = new ScanStore(_root);
        var scan = TestScans.Typical();
        store.SaveScan(scan);
        var back = store.LoadScan(scan.ScanId)!;
        Assert.Equal(scan.ScanId, back.ScanId);
        Assert.Equal(scan.Checks.Count, back.Checks.Count);
        Assert.True(File.Exists(Path.Combine(_root, "scans", scan.ScanId + ".json")));
    }

    [Fact] public void Load_Missing_IsNull() => Assert.Null(new ScanStore(_root).LoadScan("nope"));

    [Fact]
    public void Load_PathTraversalId_IsNull()
    {
        Directory.CreateDirectory(Path.Combine(_root, "scans"));
        File.WriteAllText(Path.Combine(_root, "secret.json"), "{}");
        Assert.Null(new ScanStore(_root).LoadScan("../secret"));
    }

    [Fact]
    public void List_NewestFirst_SkipsCorrupt()
    {
        var store = new ScanStore(_root);
        var older = TestScans.Typical() with { ScanId = "2026-12-01T08-00-00Z-aaaa", StartedAt = new DateTimeOffset(2026, 12, 1, 8, 0, 0, TimeSpan.Zero) };
        var newer = TestScans.Typical() with { ScanId = "2026-12-15T08-00-00Z-bbbb", StartedAt = new DateTimeOffset(2026, 12, 15, 8, 0, 0, TimeSpan.Zero) };
        store.SaveScan(older);
        store.SaveScan(newer);
        File.WriteAllText(Path.Combine(_root, "scans", "2026-12-16T00-00-00Z-cccc.json"), "{ not json");

        var list = store.List();

        Assert.Equal(new[] { newer.ScanId, older.ScanId }, list.Select(s => s.ScanId).ToArray());
        Assert.Equal(1, list[0].High);   // Typical: disk.space high
        Assert.Equal(3, list[0].Medium); // temp, startup, events
        Assert.False(list[0].HasAnalysis);
    }

    [Fact]
    public void Analysis_RoundTrip()
    {
        var store = new ScanStore(_root);
        var scan = TestScans.Typical();
        store.SaveScan(scan);
        store.SaveAnalysis(scan.ScanId, "raw reply text ```json {}```");
        Assert.Equal("raw reply text ```json {}```", store.LoadAnalysisRaw(scan.ScanId));
        Assert.True(store.List()[0].HasAnalysis);
    }

    [Fact]
    public void Save_LeavesNoTempFiles()
    {
        var store = new ScanStore(_root);
        store.SaveScan(TestScans.Typical());
        Assert.Empty(Directory.GetFiles(Path.Combine(_root, "scans"), "*.tmp"));
    }
}
