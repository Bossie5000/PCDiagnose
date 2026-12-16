using PcDiagnose.Core.Parsing;
using Xunit;

namespace PcDiagnose.Core.Tests;

public class EventsAndAvTests
{
    [Fact] public void AvProductState_397568_IsRealtimeOn() => Assert.True(AvState.RealtimeOn(397568));
    [Fact] public void AvProductState_393472_IsRealtimeOff() => Assert.False(AvState.RealtimeOn(393472));
    [Fact] public void AvProductState_266240_IsRealtimeOn() => Assert.True(AvState.RealtimeOn(266240)); // third-party, 0x041000

    [Fact]
    public void EventCounts_FromRecords()
    {
        var records = new[]
        {
            new EventInfo("Microsoft-Windows-Kernel-Power", 41, null),
            new EventInfo("Microsoft-Windows-Kernel-Power", 41, null),
            new EventInfo("Microsoft-Windows-Kernel-Power", 42, null),          // sleep, not counted
            new EventInfo("Microsoft-Windows-WER-SystemErrorReporting", 1001, null),
            new EventInfo("disk", 7, null),
            new EventInfo("disk", 153, null),
            new EventInfo("Ntfs", 55, null),
            new EventInfo("Microsoft-Windows-WHEA-Logger", 17, null),
            new EventInfo("Microsoft-Windows-Resource-Exhaustion-Detector", 2004, null),
            new EventInfo("Application Error", 1000, "chrome.exe"),
            new EventInfo("Application Error", 1000, "Chrome.exe"),
            new EventInfo("Application Error", 1000, "game.exe"),
            new EventInfo("Application Error", 1000, "chrome.exe"),
        };

        var t = EventTally.From(records);

        Assert.Equal(2, t.UnexpectedShutdowns);
        Assert.Equal(1, t.Bugchecks);
        Assert.Equal(3, t.DiskErrors);
        Assert.Equal(1, t.Whea);
        Assert.Equal(1, t.ResourceExhaustion);
        Assert.Equal(4, t.AppCrashes);
        Assert.Equal(new[] { ("chrome.exe", 3), ("game.exe", 1) }, t.TopCrashers.ToArray());
    }

    [Fact]
    public void EventCounts_TopCrashersLimitedToFive()
    {
        var records = Enumerable.Range(0, 8).Select(i => new EventInfo("Application Error", 1000, $"app{i}.exe"));
        Assert.Equal(5, EventTally.From(records).TopCrashers.Count);
    }
}
