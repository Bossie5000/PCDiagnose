using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using PcDiagnose.Core.Users;
using Parsing = PcDiagnose.Core.Parsing;

namespace PcDiagnose.Core.Ai;

/// <summary>Removes identifying details before anything leaves the PC (spec §9.4).</summary>
public sealed class Redactor
{
    readonly List<(Regex Pattern, string Replacement)> _rules = new();

    static readonly string[] KeepProfiles = { "Public", "Default", "Default User", "All Users", "<user>" };

    public Redactor(InteractiveUser user)
    {
        // Order matters: computer names often contain the username ("BOSSIE-PC").
        AddWord(user.ComputerName, "<pc>", minLength: 2);

        // Any profile folder in a path, whoever it belongs to.
        _rules.Add((new Regex(@"(?i)(\\Users\\)(?!(?:" + string.Join("|", KeepProfiles.Select(Regex.Escape)) + @")(?:\\|$))[^\\/""\r\n]+", RegexOptions.Compiled), "$1<user>"));

        // Account SIDs identify the machine and user as surely as a serial number.
        _rules.Add((new Regex(@"S-1-5-21(?:-\d+){3,4}", RegexOptions.Compiled), "<sid>"));

        foreach (var name in new[] { user.UserName, user.ElevatedUserName }.OfType<string>().Distinct(StringComparer.OrdinalIgnoreCase))
        {
            AddWord(name, "<user>", minLength: 3);
            // Startup ids embed names in slug form ("john.smith" → "john-smith").
            var slug = Parsing.StartupIds.Slug(name);
            if (!slug.Equals(name, StringComparison.OrdinalIgnoreCase)) AddWord(slug, "<user>", minLength: 3);
        }

        // MAC before IPv6: a colon-separated MAC also looks like IPv6.
        _rules.Add((new Regex(@"(?i)(?<![0-9a-f:-])(?:[0-9a-f]{2}[:-]){5}[0-9a-f]{2}(?![0-9a-f:-])", RegexOptions.Compiled), "<mac>"));
        const string Octet = @"(?:25[0-5]|2[0-4]\d|1\d\d|[1-9]?\d)";
        _rules.Add((new Regex($@"(?<![\d.]){Octet}(?:\.{Octet}){{3}}(?![\d.])", RegexOptions.Compiled), "<ip>"));
        // IPv6: four or more groups, or any compressed form with "::" — leaves times like 08:30:12 alone.
        _rules.Add((new Regex(@"(?i)(?<![\w:])(?:(?:[0-9a-f]{1,4}:){3,7}[0-9a-f]{1,4}|(?:[0-9a-f]{1,4}:){1,7}:(?:[0-9a-f]{1,4}(?::[0-9a-f]{1,4}){0,6})?)(?![\w:])", RegexOptions.Compiled), "<ip>"));
    }

    void AddWord(string? word, string replacement, int minLength)
    {
        if (string.IsNullOrWhiteSpace(word) || word.Length < minLength) return;
        _rules.Add((new Regex(@"(?i)(?<![\p{L}\p{N}])" + Regex.Escape(word) + @"(?![\p{L}\p{N}])", RegexOptions.Compiled), replacement));
    }

    public string Redact(string text)
    {
        foreach (var (pattern, replacement) in _rules) text = pattern.Replace(text, replacement);
        return text;
    }

    /// <summary>Deep copy with every string redacted and serial-number fields removed.</summary>
    public JsonNode? Redact(JsonNode? node) => node switch
    {
        null => null,
        JsonObject o => new JsonObject(o
            .Where(kv => !kv.Key.Contains("serial", StringComparison.OrdinalIgnoreCase))
            .Select(kv => KeyValuePair.Create(kv.Key, Redact(kv.Value)))),
        JsonArray a => new JsonArray(a.Select(Redact).ToArray()),
        JsonValue v when v.TryGetValue<string>(out var s) => JsonValue.Create(Redact(s)),
        _ => node.DeepClone(),
    };
}
