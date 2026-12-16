namespace PcDiagnose.Core.Model;

public sealed record ScanResult(
    string Schema,
    string ScanId,
    DateTimeOffset StartedAt,
    TimeSpan Duration,
    string AppVersion,
    IReadOnlyList<CheckResult> Checks)
{
    public const string SchemaId = "pcdiag-scan/1";
}

public static class ScanId
{
    /// <summary>UTC timestamp plus 4 random hex digits, e.g. 2026-12-16T08-30-12Z-7f3a.</summary>
    public static string New(DateTimeOffset now) =>
        now.UtcDateTime.ToString("yyyy-MM-dd'T'HH-mm-ss'Z'", System.Globalization.CultureInfo.InvariantCulture)
        + "-" + Random.Shared.Next(0, 0x10000).ToString("x4");
}
