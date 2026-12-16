namespace PcDiagnose.Core.Running;

public static class FolderSize
{
    static readonly EnumerationOptions Options = new()
    {
        RecurseSubdirectories = true,
        IgnoreInaccessible = true,
        AttributesToSkip = FileAttributes.ReparsePoint, // never follow links/junctions out of the folder
        ReturnSpecialDirectories = false,
    };

    /// <summary>Total size in bytes of all files under the roots. Missing roots count as 0.</summary>
    public static long Sum(IEnumerable<string> roots, CancellationToken ct) => SumWithin(roots, Timeout.InfiniteTimeSpan, ct).Bytes;

    /// <summary>Like <see cref="Sum"/>, but stops when the time budget runs out and reports what it counted so far.</summary>
    public static (long Bytes, bool Complete) SumWithin(IEnumerable<string> roots, TimeSpan budget, CancellationToken ct)
    {
        var sw = System.Diagnostics.Stopwatch.StartNew();
        bool OutOfTime() => budget != Timeout.InfiniteTimeSpan && sw.Elapsed >= budget;
        long total = 0;
        foreach (var root in roots)
        {
            ct.ThrowIfCancellationRequested();
            if (!Directory.Exists(root)) continue;
            foreach (var file in new DirectoryInfo(root).EnumerateFiles("*", Options))
            {
                ct.ThrowIfCancellationRequested();
                if (OutOfTime()) return (total, false);
                try { total += file.Length; } catch (IOException) { } // file vanished mid-scan
            }
        }
        return (total, true);
    }
}
