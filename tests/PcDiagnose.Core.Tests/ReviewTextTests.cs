using PcDiagnose.Core.Ai;
using PcDiagnose.Core.Model;
using PcDiagnose.Core.Review;
using Xunit;

namespace PcDiagnose.Core.Tests;

public class ReviewTextTests
{
    static ReviewItem Item(Severity app, string? ai) => new("cleanup.temp", app, ai, "T", "E", "", Array.Empty<AiAction>(), false);

    [Fact] public void SeverityNote_Differs_ShowsBoth() => Assert.Equal("App: medium · AI: high", ReviewText.SeverityNote(Item(Severity.Medium, "high")));
    [Fact] public void SeverityNote_Same_IsNull() => Assert.Null(ReviewText.SeverityNote(Item(Severity.High, "high")));
    [Fact] public void SeverityNote_NoAi_IsNull() => Assert.Null(ReviewText.SeverityNote(Item(Severity.High, null)));
    [Fact] public void SeverityNote_OkVsInfo_IsNull() => Assert.Null(ReviewText.SeverityNote(Item(Severity.Ok, "info")));

    [Fact] public void DisplaySeverity_UsesMoreSevere() => Assert.Equal("high", ReviewText.DisplaySeverity(Item(Severity.Medium, "high")));
    [Fact] public void DisplaySeverity_AppWinsWhenWorse() => Assert.Equal("high", ReviewText.DisplaySeverity(Item(Severity.High, "info")));
    [Fact] public void DisplaySeverity_Unavailable() => Assert.Equal("unavailable", ReviewText.DisplaySeverity(Item(Severity.Unavailable, null)));

    [Fact] public void FriendlyName_Known() => Assert.Equal("Startup programs", ReviewText.FriendlyName(CheckIds.StartupItems));
    [Fact] public void FriendlyName_EveryCheckHasOne() => Assert.All(CheckIds.All, id => Assert.NotEqual(id, ReviewText.FriendlyName(id)));
    [Fact] public void FriendlyName_Unknown_IsId() => Assert.Equal("gpu.thing", ReviewText.FriendlyName("gpu.thing"));

    [Fact]
    public void Export_ContainsSummaryItemsAndManualSteps()
    {
        var scan = TestScans.Typical();
        var reply = new AnalysisReply(scan.ScanId, "Free up disk space first.", new[]
        {
            new AiFinding(CheckIds.CleanupTemp, "high", "Temp is huge", "Explained", "6 GB",
                new[] { new AiAction("temp.cleanup", null, "Frees 6 GB", null), new AiAction(null, null, null, "Uninstall the toolbar.") }),
        }, 0);
        var text = ReviewText.Export(scan, reply, ReviewMerger.Merge(scan, reply));

        Assert.Contains("Free up disk space first.", text);
        Assert.Contains("Temp is huge", text);
        Assert.Contains("Settings › System › Storage", text); // our own manual steps for temp.cleanup
        Assert.Contains("Uninstall the toolbar.", text);
        Assert.Contains("[HIGH]", text);
    }
}
