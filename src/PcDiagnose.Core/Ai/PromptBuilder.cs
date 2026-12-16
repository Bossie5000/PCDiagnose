using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using PcDiagnose.Core.Json;
using PcDiagnose.Core.Model;

namespace PcDiagnose.Core.Ai;

/// <summary>Builds the text the user pastes into Claude or ChatGPT (spec §9.1).</summary>
public static class PromptBuilder
{
    public const int MaxBytes = 25_000;

    public static string Build(ScanResult scan, Redactor redactor, string replyLanguage)
    {
        var checks = scan.Checks.Select(c => (JsonObject)redactor.Redact(ToJson(c))!).ToList();
        string prompt = Compose(scan.ScanId, checks, replyLanguage);
        foreach (var trim in Trims)
        {
            if (Encoding.UTF8.GetByteCount(prompt) <= MaxBytes) break;
            foreach (var c in checks) trim(c);
            prompt = Compose(scan.ScanId, checks, replyLanguage);
        }
        return prompt;
    }

    public static string BuildRepair(string scanId) => $$"""
        I couldn't read your last reply in the PC Diagnose app. Please send the same analysis again as ONE ```json code block and nothing else.
        It must be valid JSON with "schema": "{{AnalysisSchema}}" and "scanId": "{{scanId}}", following the format I gave you earlier:
        {{SchemaExample(scanId)}}
        """;

    public const string AnalysisSchema = "pcdiag-analysis/1";

    /// <summary>The example's summary; the parser ignores any object carrying it so the prompt never imports as a reply.</summary>
    public const string ExampleSummary = "EXAMPLE ONLY - replace with your own summary";

    static JsonObject ToJson(CheckResult c)
    {
        var o = new JsonObject
        {
            ["checkId"] = c.CheckId,
            ["severity"] = JsonNamingPolicy.CamelCase.ConvertName(c.Severity.ToString()),
            ["title"] = c.Title,
        };
        if (!string.IsNullOrEmpty(c.Detail)) o["detail"] = c.Detail;
        if (c.UnavailableReason is not null) o["unavailableReason"] = c.UnavailableReason;
        if (c.Data.Count > 0) o["data"] = c.Data.DeepClone();
        return o;
    }

    // Applied in order until the prompt fits. Earlier = less valuable information.
    static readonly Action<JsonObject>[] Trims =
    {
        c => { if (Id(c) is CheckIds.PerfCpu or CheckIds.PerfMemory) Cap(Data(c)?["top"], 5); },
        c => { if (Id(c) == CheckIds.ServicesThirdParty) Cap(Data(c)?["services"], 20); },
        c => { if (Id(c) == CheckIds.EventsStability) Cap(Data(c)?["topCrashers"], 3); },
        c =>
        {
            if (Id(c) != CheckIds.StartupItems || Data(c)?["items"] is not JsonArray items) return;
            foreach (var off in items.Where(i => i?["enabled"]?.GetValue<bool>() == false).ToList()) items.Remove(off);
        },
        c => c.Remove("detail"),
        c => { if ((string?)c["severity"] == "ok") c.Remove("data"); },
        c => { if (Data(c) is JsonObject d) foreach (var (_, v) in d.ToList()) Cap(v, 40); },
        c => { if (Data(c) is JsonObject d) foreach (var (_, v) in d.ToList()) Cap(v, 15); },
    };

    static string? Id(JsonObject c) => (string?)c["checkId"];
    static JsonObject? Data(JsonObject c) => c["data"] as JsonObject;

    static void Cap(JsonNode? node, int max)
    {
        if (node is not JsonArray a || a.Count <= max) return;
        var dropped = a.Count - max;
        while (a.Count > max) a.RemoveAt(a.Count - 1);
        a.Add(JsonValue.Create($"…and {dropped} more"));
    }

    static string SchemaExample(string scanId) => $$"""
        ```json
        {
          "schema": "{{AnalysisSchema}}",
          "scanId": "{{scanId}}",
          "summary": "{{ExampleSummary}}",
          "findings": [
            {
              "checkId": "startup.items",
              "severity": "medium",
              "title": "14 programs start with Windows",
              "explanation": "Why this matters, in plain language.",
              "evidence": "Spotify, Steam, Teams",
              "actions": [
                { "fixId": "startup.disable:run-hkcu-spotify", "why": "Not needed at start-up" },
                { "manual": "Open Steam settings and untick 'Run when my computer starts'." }
              ]
            }
          ]
        }
        ```
        """;

    static string Compose(string scanId, List<JsonObject> checks, string language)
    {
        var sb = new StringBuilder();
        sb.AppendLine("You are helping me find out what is slowing down my Windows PC. Below is a scan made by the PC Diagnose app. Analyse it and tell me what to fix first.");
        sb.AppendLine();
        sb.AppendLine("Rules:");
        sb.AppendLine("1. Reply with ONE ```json code block and nothing else — no text before or after it. The app reads your reply automatically.");
        sb.AppendLine($"2. Use exactly this format, with \"schema\": \"{AnalysisSchema}\" and \"scanId\": \"{scanId}\".");
        sb.AppendLine("3. \"checkId\" must be one of the checkId values in the scan. Put the most important findings first. Skip checks that are fine unless they explain something.");
        sb.AppendLine("4. \"severity\" is one of: high, medium, low, info. Be honest — don't exaggerate.");
        sb.AppendLine("5. For actions, use a \"fixId\" ONLY from the list below (with a target where shown). Never invent fixIds, commands or scripts. For anything else, give a short \"manual\" step a non-technical person can follow.");
        sb.AppendLine($"6. Write \"summary\", \"title\", \"explanation\", \"evidence\", \"why\" and \"manual\" in {language}. Keep the JSON keys and ids in English.");
        sb.AppendLine("7. Values like <user>, <pc> and <ip> were hidden for privacy; leave them as they are.");
        sb.AppendLine();
        sb.AppendLine("Format:");
        sb.AppendLine(SchemaExample(scanId));
        sb.AppendLine();
        sb.AppendLine("Allowed fixIds:");
        foreach (var f in FixCatalog.All)
            sb.AppendLine(f.Id switch
            {
                "startup.disable" => $"- startup.disable:<id> — {f.Meaning}; <id> is an \"id\" from startup.items",
                "power.set" => "- power.set:balanced or power.set:high — switch power mode",
                _ => $"- {f.Id} — {f.Meaning}",
            });
        sb.AppendLine();
        sb.AppendLine("Scan:");
        sb.AppendLine("```json");
        sb.AppendLine(new JsonObject { ["scanId"] = scanId, ["checks"] = new JsonArray(checks.Select(c => (JsonNode)c.DeepClone()).ToArray()) }
            .ToJsonString(JsonDefaults.Options));
        sb.AppendLine("```");
        return sb.ToString();
    }
}
