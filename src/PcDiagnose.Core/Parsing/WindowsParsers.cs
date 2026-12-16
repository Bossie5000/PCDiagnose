using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace PcDiagnose.Core.Parsing;

/// <summary>Task Manager's enable/disable flag under Explorer\StartupApproved: even first byte = enabled.</summary>
public static class StartupApproved
{
    public static bool IsEnabled(byte[]? value) => value is null || value.Length == 0 || value[0] % 2 == 0;
}

public static class StartupIds
{
    /// <summary>Stable ids "&lt;source&gt;-&lt;slug&gt;", deduplicated with -2, -3… in input order.</summary>
    public static IReadOnlyList<string> Assign(IEnumerable<(string Source, string Name)> items)
    {
        var seen = new Dictionary<string, int>();
        var result = new List<string>();
        foreach (var (source, name) in items)
        {
            var baseId = Slug(source) + "-" + (Slug(name) is { Length: > 0 } s ? s : "item");
            seen[baseId] = seen.TryGetValue(baseId, out var n) ? n + 1 : 1;
            result.Add(seen[baseId] == 1 ? baseId : $"{baseId}-{seen[baseId]}");
        }
        return result;
    }

    public static string Slug(string s)
    {
        var folded = s.Normalize(NormalizationForm.FormD);
        var sb = new StringBuilder();
        foreach (var c in folded)
        {
            if (CharUnicodeInfo.GetUnicodeCategory(c) == UnicodeCategory.NonSpacingMark) continue;
            var lc = char.ToLowerInvariant(c);
            sb.Append(lc is >= 'a' and <= 'z' or >= '0' and <= '9' ? lc : '-');
        }
        return Regex.Replace(sb.ToString(), "-+", "-").Trim('-');
    }
}

public static partial class PowerCfg
{
    [GeneratedRegex("[0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12}")]
    private static partial Regex GuidRegex();

    /// <summary>First GUID in `powercfg /getactivescheme` output (language-independent), lower-case.</summary>
    public static string? ParseActiveGuid(string output) =>
        GuidRegex().Match(output) is { Success: true } m ? m.Value.ToLowerInvariant() : null;
}

public static class CpuMath
{
    /// <summary>Share of total machine CPU used, 0–100.</summary>
    public static double Percent(TimeSpan cpuDelta, TimeSpan wallDelta, int logicalCores) =>
        wallDelta <= TimeSpan.Zero || logicalCores <= 0 ? 0 : cpuDelta.TotalMilliseconds / (wallDelta.TotalMilliseconds * logicalCores) * 100.0;
}
