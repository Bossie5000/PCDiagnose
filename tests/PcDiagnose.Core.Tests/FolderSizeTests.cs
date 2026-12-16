using PcDiagnose.Core.Running;
using Xunit;

namespace PcDiagnose.Core.Tests;

public class FolderSizeTests : IDisposable
{
    readonly string _root = Directory.CreateTempSubdirectory("pcdiag-").FullName;
    public void Dispose() => Directory.Delete(_root, true);

    void File(string rel, int bytes)
    {
        var p = Path.Combine(_root, rel);
        Directory.CreateDirectory(Path.GetDirectoryName(p)!);
        System.IO.File.WriteAllBytes(p, new byte[bytes]);
    }

    [Fact]
    public void FolderSize_SumsNestedFiles()
    {
        File("a.tmp", 100);
        File("sub/b.tmp", 250);
        File("sub/deeper/c.tmp", 50);
        Assert.Equal(400L, FolderSize.Sum(new[] { _root }, CancellationToken.None));
    }

    [Fact]
    public void FolderSize_SkipsMissingAndSymlinks()
    {
        File("real/a.bin", 1000);
        var outside = Directory.CreateTempSubdirectory("pcdiag-outside-").FullName;
        try
        {
            System.IO.File.WriteAllBytes(Path.Combine(outside, "big.bin"), new byte[5000]);
            Directory.CreateSymbolicLink(Path.Combine(_root, "link"), outside);
            var total = FolderSize.Sum(new[] { _root, Path.Combine(_root, "does-not-exist") }, CancellationToken.None);
            Assert.Equal(1000L, total);
        }
        finally { Directory.Delete(outside, true); }
    }

    [Fact]
    public void FolderSize_BudgetExceeded_ReturnsPartial()
    {
        File("a.tmp", 10);
        File("b.tmp", 10);
        var (bytes, complete) = FolderSize.SumWithin(new[] { _root }, TimeSpan.Zero, CancellationToken.None);
        Assert.False(complete);
        Assert.InRange(bytes, 0L, 20L);
    }

    [Fact]
    public void FolderSize_WithinBudget_IsComplete()
    {
        File("a.tmp", 10);
        Assert.Equal((10L, true), FolderSize.SumWithin(new[] { _root }, TimeSpan.FromSeconds(30), CancellationToken.None));
    }

    [Fact]
    public void FolderSize_HonoursCancellation()
    {
        File("a.tmp", 10);
        using var cts = new CancellationTokenSource();
        cts.Cancel();
        Assert.Throws<OperationCanceledException>(() => FolderSize.Sum(new[] { _root }, cts.Token));
    }
}
