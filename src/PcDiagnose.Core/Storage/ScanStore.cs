using System.Text.Json;
using System.Text.RegularExpressions;
using PcDiagnose.Core.Json;
using PcDiagnose.Core.Model;

namespace PcDiagnose.Core.Storage;

public sealed record ScanSummary(string ScanId, DateTimeOffset StartedAt, int High, int Medium, bool HasAnalysis);

/// <summary>Scans and raw AI replies under %LOCALAPPDATA%\PcDiag of the signed-in user. Raw replies are re-parsed on load.</summary>
public sealed partial class ScanStore(string root)
{
    [GeneratedRegex(@"^[0-9A-Za-z\-]{1,64}$")] private static partial Regex SafeId();

    string ScansDir => Path.Combine(root, "scans");
    string AnalysesDir => Path.Combine(root, "analyses");
    string? ScanPath(string id) => SafeId().IsMatch(id) ? Path.Combine(ScansDir, id + ".json") : null;
    string? AnalysisPath(string id) => SafeId().IsMatch(id) ? Path.Combine(AnalysesDir, id + ".txt") : null;

    public void SaveScan(ScanResult scan) =>
        WriteAtomic(ScanPath(scan.ScanId) ?? throw new ArgumentException("Invalid scan id"), JsonSerializer.Serialize(scan, JsonDefaults.Options));

    public ScanResult? LoadScan(string scanId)
    {
        var path = ScanPath(scanId);
        if (path is null || !File.Exists(path)) return null;
        try { return JsonSerializer.Deserialize<ScanResult>(File.ReadAllText(path), JsonDefaults.Options); }
        catch (JsonException) { return null; }
    }

    public void SaveAnalysis(string scanId, string rawReply) =>
        WriteAtomic(AnalysisPath(scanId) ?? throw new ArgumentException("Invalid scan id"), rawReply);

    public string? LoadAnalysisRaw(string scanId) =>
        AnalysisPath(scanId) is string p && File.Exists(p) ? File.ReadAllText(p) : null;

    public IReadOnlyList<ScanSummary> List()
    {
        if (!Directory.Exists(ScansDir)) return Array.Empty<ScanSummary>();
        var list = new List<ScanSummary>();
        foreach (var file in Directory.EnumerateFiles(ScansDir, "*.json"))
        {
            var scan = LoadScan(Path.GetFileNameWithoutExtension(file));
            if (scan?.Checks is null) continue;
            list.Add(new ScanSummary(scan.ScanId, scan.StartedAt,
                scan.Checks.Count(c => c.Severity == Severity.High),
                scan.Checks.Count(c => c.Severity == Severity.Medium),
                LoadAnalysisRaw(scan.ScanId) is not null));
        }
        return list.OrderByDescending(s => s.StartedAt).ToList();
    }

    static void WriteAtomic(string path, string content)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var tmp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        File.WriteAllText(tmp, content);
        File.Move(tmp, path, overwrite: true);
    }
}
