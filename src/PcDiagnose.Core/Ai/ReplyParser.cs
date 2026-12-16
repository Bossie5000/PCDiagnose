using System.Text.Json;
using PcDiagnose.Core.Model;

namespace PcDiagnose.Core.Ai;

/// <summary>Reads whatever the user pasted back from their AI (spec §9.3). Never throws on bad input.</summary>
public static class ReplyParser
{
    public const int MaxSummary = 2000, MaxTitle = 120, MaxText = 1500, MaxFindings = 40, MaxActions = 8;
    static readonly string[] Severities = { "high", "medium", "low", "info" };
    static readonly JsonDocumentOptions DocOptions = new() { AllowTrailingCommas = true, CommentHandling = JsonCommentHandling.Skip };

    public static ParseOutcome Parse(string pasted, ScanResult scan, Redactor? redactor = null)
    {
        if (string.IsNullOrWhiteSpace(pasted))
            return new ParseOutcome.Invalid("Nothing was pasted. Copy the AI's whole reply and paste it here.");

        // Try the text as-is first; smart quotes only get normalised if that fails (they can be legitimate inside strings).
        var root = FindAnalysis(pasted) ?? FindAnalysis(NormaliseQuotes(pasted));
        if (root is null)
        {
            return new ParseOutcome.Invalid(pasted.Contains(PromptBuilder.AnalysisSchema)
                ? "The reply looks cut off or damaged. Copy the AI's whole reply (its Copy button works best) and paste it again — or use 'Copy repair prompt'."
                : "This doesn't look like a PC Diagnose analysis. Copy the AI's whole reply to the scan prompt and paste it here.");
        }

        using (root)
        {
            var reply = Read(root.RootElement, scan, redactor);
            return reply.ScanId == scan.ScanId ? new ParseOutcome.Ok(reply) : new ParseOutcome.WrongScan(reply, reply.ScanId);
        }
    }

    static string NormaliseQuotes(string s) => s.Replace('“', '"').Replace('”', '"').Replace('„', '"').Replace('″', '"');

    /// <summary>True when the text holds a real AI reply (not just our own prompt or its example). Used for the clipboard banner.</summary>
    public static bool LooksLikeReply(string? text)
    {
        if (string.IsNullOrEmpty(text) || !text.Contains(PromptBuilder.AnalysisSchema)) return false;
        using var doc = FindAnalysis(text) ?? FindAnalysis(NormaliseQuotes(text));
        return doc is not null;
    }

    /// <summary>
    /// The LAST balanced {...} block (string-aware) that parses as JSON with our schema id and isn't the prompt's example.
    /// Last, because a pasted whole chat has our prompt (with its example) before the AI's answer.
    /// </summary>
    static JsonDocument? FindAnalysis(string text)
    {
        JsonDocument? found = null;
        for (int start = text.IndexOf('{'); start >= 0; start = text.IndexOf('{', start + 1))
        {
            var end = MatchingBrace(text, start);
            if (end < 0) continue;
            try
            {
                var doc = JsonDocument.Parse(text.AsMemory(start, end - start + 1), DocOptions);
                var r = doc.RootElement;
                if (r.ValueKind == JsonValueKind.Object
                    && r.TryGetProperty("schema", out var s) && s.ValueKind == JsonValueKind.String && s.GetString() == PromptBuilder.AnalysisSchema
                    && !(r.TryGetProperty("summary", out var sum) && sum.ValueKind == JsonValueKind.String && sum.GetString() == PromptBuilder.ExampleSummary))
                {
                    found?.Dispose();
                    found = doc;
                    start = end; // skip blocks nested inside this one
                }
                else doc.Dispose();
            }
            catch (JsonException) { }
        }
        return found;
    }

    static int MatchingBrace(string text, int start)
    {
        int depth = 0; bool inString = false;
        for (int i = start; i < text.Length; i++)
        {
            var c = text[i];
            if (inString)
            {
                if (c == '\\') i++;
                else if (c == '"') inString = false;
                continue;
            }
            if (c == '"') inString = true;
            else if (c == '{') depth++;
            else if (c == '}' && --depth == 0) return i;
        }
        return -1;
    }

    static AnalysisReply Read(JsonElement root, ScanResult scan, Redactor? redactor)
    {
        int ignored = 0;
        var findings = new List<AiFinding>();
        if (root.TryGetProperty("findings", out var arr) && arr.ValueKind == JsonValueKind.Array)
        {
            foreach (var f in arr.EnumerateArray().Where(e => e.ValueKind == JsonValueKind.Object).Take(MaxFindings))
            {
                var actions = new List<AiAction>();
                if (f.TryGetProperty("actions", out var acts) && acts.ValueKind == JsonValueKind.Array)
                {
                    foreach (var a in acts.EnumerateArray())
                    {
                        if (a.ValueKind != JsonValueKind.Object) { ignored++; continue; }
                        var why = Opt(a, "why", MaxText);
                        var fixId = Str(a, "fixId", 200);
                        var manual = Str(a, "manual", MaxText);
                        if (fixId.Length > 0)
                        {
                            if (FixCatalog.TryResolve(fixId, scan, out var def, out var target, redactor is null ? null : redactor.Redact))
                                actions.Add(new AiAction(def!.Id, target, why, null));
                            else ignored++;
                        }
                        else if (manual.Length > 0) actions.Add(new AiAction(null, null, why, manual));
                        else ignored++;
                    }
                }
                if (actions.Count > MaxActions) { ignored += actions.Count - MaxActions; actions = actions.Take(MaxActions).ToList(); }

                var sev = Str(f, "severity", 20).Trim().ToLowerInvariant();
                findings.Add(new AiFinding(
                    Str(f, "checkId", 100),
                    Severities.Contains(sev) ? sev : "low",
                    Str(f, "title", MaxTitle),
                    Str(f, "explanation", MaxText),
                    Str(f, "evidence", MaxText),
                    actions));
            }
        }
        return new AnalysisReply(Str(root, "scanId", 100), Str(root, "summary", MaxSummary), findings, ignored);
    }

    static string Str(JsonElement o, string prop, int max) => Opt(o, prop, max) ?? "";

    static string? Opt(JsonElement o, string prop, int max)
    {
        if (!o.TryGetProperty(prop, out var v) || v.ValueKind != JsonValueKind.String) return null;
        var s = v.GetString()!.Trim();
        return s.Length > max ? s[..max] : s;
    }
}
