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
    public static long Sum(IEnumerable<string> roots, CancellationToken ct)
    {
        long total = 0;
        foreach (var root in roots)
        {
            ct.ThrowIfCancellationRequested();
            if (!Directory.Exists(root)) continue;
            foreach (var file in new DirectoryInfo(root).EnumerateFiles("*", Options))
            {
                ct.ThrowIfCancellationRequested();
                try { total += file.Length; } catch (IOException) { } // file vanished mid-scan
            }
        }
        return total;
    }
}
