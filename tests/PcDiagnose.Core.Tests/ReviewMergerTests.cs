using PcDiagnose.Core.Ai;
using PcDiagnose.Core.Model;
using PcDiagnose.Core.Review;
using Xunit;

namespace PcDiagnose.Core.Tests;

public class ReviewMergerTests
{
    static AiFinding F(string checkId, string severity, string title = "AI title") =>
        new(checkId, severity, title, "AI explanation", "AI evidence", new[] { new AiAction("temp.cleanup", null, "why", null) });

    static AnalysisReply Reply(params AiFinding[] f) => new("2026-12-16T08-30-12Z-7f3a", "Summary", f, 0);

    [Fact]
    public void Merge_AiOverridesTextKeepsAppSeverity()
    {
        var items = ReviewMerger.Merge(TestScans.Typical(), Reply(F(CheckIds.CleanupTemp, "high", "Temp folder is huge")));
        var temp = Assert.Single(items, i => i.CheckId == CheckIds.CleanupTemp);
        Assert.Equal("Temp folder is huge", temp.Title);
        Assert.Equal("AI explanation", temp.Explanation);
        Assert.Equal(Severity.Medium, temp.AppSeverity);
        Assert.Equal("high", temp.AiSeverity);
        Assert.Single(temp.Actions);
    }

    [Fact]
    public void Merge_UnknownCheck_IsOtherObservation()
    {
        var items = ReviewMerger.Merge(TestScans.Typical(), Reply(F("gpu.overheating", "high")));
        var other = Assert.Single(items, i => i.IsOtherObservation);
        Assert.Equal("gpu.overheating", other.CheckId);
        Assert.Same(other, items[^1]);
    }

    [Fact]
    public void Merge_NoReply_UsesBuiltIn()
    {
        var scan = TestScans.Typical();
        var items = ReviewMerger.Merge(scan, null);
        Assert.Equal(scan.Checks.Count, items.Count);
        var disk = Assert.Single(items, i => i.CheckId == CheckIds.DiskSpace);
        Assert.Equal("Drive C: is almost full (6% free)", disk.Title);
        Assert.Equal("15 GB free of 256 GB.", disk.Explanation);
        Assert.Null(disk.AiSeverity);
        Assert.Empty(disk.Actions);
    }

    [Fact]
    public void Merge_SortOrder()
    {
        // App: disk.space high, cleanup.temp medium, startup medium, events medium, power ok, system ok, disk.health unavailable.
        // AI raises power.plan to high → it sorts with the highs.
        var items = ReviewMerger.Merge(TestScans.Typical(), Reply(F(CheckIds.PowerPlan, "high")));
        var order = items.Select(i => i.CheckId).ToList();
        Assert.True(order.IndexOf(CheckIds.PowerPlan) < order.IndexOf(CheckIds.CleanupTemp));
        Assert.True(order.IndexOf(CheckIds.DiskSpace) < order.IndexOf(CheckIds.CleanupTemp));
        Assert.True(order.IndexOf(CheckIds.CleanupTemp) < order.IndexOf(CheckIds.SystemInfo));
        Assert.Equal(CheckIds.DiskHealth, order[^1]);
    }

    [Fact]
    public void Merge_AiSaysInfoOnHighCheck_StillSortsHigh()
    {
        var items = ReviewMerger.Merge(TestScans.Typical(), Reply(F(CheckIds.DiskSpace, "info")));
        Assert.Equal(CheckIds.DiskSpace, items[0].CheckId);
    }
}
