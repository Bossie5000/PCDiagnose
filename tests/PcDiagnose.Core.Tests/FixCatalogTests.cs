using PcDiagnose.Core.Ai;
using Xunit;

namespace PcDiagnose.Core.Tests;

public class FixCatalogTests
{
    static readonly string[] SpecIds =
    {
        "temp.cleanup", "wucache.cleanup", "recyclebin.empty", "browsercache.cleanup", "startup.disable",
        "power.set", "storagesense.enable", "system.restart", "updates.open", "diskcleanup.open",
    };

    [Fact] public void Catalog_HasExactlySpecIds() => Assert.Equal(SpecIds.OrderBy(x => x).ToArray(), FixCatalog.All.Select(f => f.Id).OrderBy(x => x).ToArray());

    [Fact] public void Catalog_EveryFixHasManualSteps() => Assert.All(FixCatalog.All, f => Assert.False(string.IsNullOrWhiteSpace(f.ManualSteps)));

    [Fact]
    public void Catalog_StartupDisableKnownItem_Resolves()
    {
        Assert.True(FixCatalog.TryResolve("startup.disable:run-hkcu-spotify", TestScans.Typical(), out var def, out var target));
        Assert.Equal("startup.disable", def!.Id);
        Assert.Equal("run-hkcu-spotify", target);
    }

    [Fact]
    public void Catalog_StartupDisableRedactedId_ResolvesToRealId()
    {
        var red = new Redactor(TestScans.User);
        Assert.True(FixCatalog.TryResolve("startup.disable:startup-user-<user>-s-notes", TestScans.Typical(), out _, out var target, red.Redact));
        Assert.Equal("startup-user-bossie-s-notes", target);
    }

    [Fact] public void Catalog_StartupDisableUnknownItem_Rejected() => Assert.False(FixCatalog.TryResolve("startup.disable:run-hkcu-made-up", TestScans.Typical(), out _, out _));
    [Fact] public void Catalog_StartupDisableWithoutTarget_Rejected() => Assert.False(FixCatalog.TryResolve("startup.disable", TestScans.Typical(), out _, out _));
    [Fact] public void Catalog_PowerSetPowersaver_Rejected() => Assert.False(FixCatalog.TryResolve("power.set:powersaver", TestScans.Typical(), out _, out _));
    [Fact] public void Catalog_PowerSetBalanced_Resolves() => Assert.True(FixCatalog.TryResolve("power.set:balanced", TestScans.Typical(), out _, out _));
    [Fact] public void Catalog_UnknownId_Rejected() => Assert.False(FixCatalog.TryResolve("registry.clean", TestScans.Typical(), out _, out _));
    [Fact] public void Catalog_TargetOnPlainFix_Rejected() => Assert.False(FixCatalog.TryResolve("temp.cleanup:C:\\Windows", TestScans.Typical(), out _, out _));
    [Fact] public void Catalog_PlainFix_Resolves() => Assert.True(FixCatalog.TryResolve("temp.cleanup", TestScans.Typical(), out _, out var t) && t is null);
}
