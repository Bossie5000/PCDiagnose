using PcDiagnose.Core.Parsing;
using Xunit;

namespace PcDiagnose.Core.Tests;

public class WindowsParsersTests
{
    [Fact] public void StartupApproved_EvenFirstByte_IsEnabled() => Assert.True(StartupApproved.IsEnabled(new byte[] { 0x02, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0 }));
    [Fact] public void StartupApproved_OddFirstByte_IsDisabled() => Assert.False(StartupApproved.IsEnabled(new byte[] { 0x03, 0x00, 0x01 }));
    [Fact] public void StartupApproved_Missing_IsEnabled() => Assert.True(StartupApproved.IsEnabled(null));
    [Fact] public void StartupApproved_Empty_IsEnabled() => Assert.True(StartupApproved.IsEnabled(Array.Empty<byte>()));

    [Fact]
    public void StartupId_IsStableAndUnique()
    {
        var input = new[] { ("run-hkcu", "Discord"), ("startup-folder", "Discord"), ("run-hkcu", "Discord"), ("task", "Adobe GC Invoker (1.0)") };
        var ids = StartupIds.Assign(input);
        Assert.Equal(new[] { "run-hkcu-discord", "startup-folder-discord", "run-hkcu-discord-2", "task-adobe-gc-invoker-1-0" }, ids.ToArray());
        Assert.Equal(ids.ToArray(), StartupIds.Assign(input).ToArray());
        Assert.All(ids, id => Assert.Matches("^[a-z0-9-]+$", id));
    }

    [Fact]
    public void StartupId_NonAsciiName_StillValid()
    {
        var id = Assert.Single(StartupIds.Assign(new[] { ("run-hklm", "Überwachung ✓") }));
        Assert.Matches("^[a-z0-9-]+$", id);
        Assert.StartsWith("run-hklm-", id);
    }

    [Fact]
    public void PowerCfgParser_ExtractsGuid_English()
        => Assert.Equal("381b4222-f694-41f0-9685-ff5bb260df2e",
            PowerCfg.ParseActiveGuid("Power Scheme GUID: 381b4222-f694-41f0-9685-ff5bb260df2e  (Balanced)\r\n"));

    [Fact]
    public void PowerCfgParser_ExtractsGuid_German()
        => Assert.Equal("a1841308-3541-4fab-bc81-f71556f20b4a",
            PowerCfg.ParseActiveGuid("GUID des Energieschemas: A1841308-3541-4FAB-BC81-F71556F20B4A  (Energiesparmodus)"));

    [Fact] public void PowerCfgParser_Garbage_IsNull() => Assert.Null(PowerCfg.ParseActiveGuid("Access denied."));

    [Fact]
    public void CpuDelta_ComputesPercentAcrossCores()
        => Assert.Equal(25.0, CpuMath.Percent(TimeSpan.FromSeconds(10), TimeSpan.FromSeconds(10), logicalCores: 4), 3);

    [Fact]
    public void CpuDelta_ZeroWall_IsZero()
        => Assert.Equal(0.0, CpuMath.Percent(TimeSpan.FromSeconds(1), TimeSpan.Zero, logicalCores: 4), 3);
}
