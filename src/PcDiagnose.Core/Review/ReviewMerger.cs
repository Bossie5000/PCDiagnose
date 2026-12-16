using PcDiagnose.Core.Ai;
using PcDiagnose.Core.Model;

namespace PcDiagnose.Core.Review;

/// <summary>One list for the Review screen: AI text where it has some, app severity always kept (spec §10).</summary>
public static class ReviewMerger
{
    public static IReadOnlyList<ReviewItem> Merge(ScanResult scan, AnalysisReply? reply)
    {
        var known = scan.Checks.ToDictionary(c => c.CheckId);
        var ai = (reply?.Findings ?? Array.Empty<AiFinding>()).ToLookup(f => f.CheckId);
        var items = new List<ReviewItem>();

        foreach (var c in scan.Checks)
        {
            var findings = ai[c.CheckId].ToList();
            if (findings.Count == 0)
            {
                var explanation = c.Severity == Severity.Unavailable ? c.UnavailableReason ?? "" : c.Detail;
                items.Add(new ReviewItem(c.CheckId, c.Severity, null, c.Title, explanation, "", Array.Empty<AiAction>(), false));
                continue;
            }
            foreach (var f in findings)
                items.Add(new ReviewItem(c.CheckId, c.Severity, f.Severity,
                    f.Title.Length > 0 ? f.Title : c.Title,
                    f.Explanation.Length > 0 ? f.Explanation : c.Detail,
                    f.Evidence, f.Actions, false));
        }

        var others = (reply?.Findings ?? Array.Empty<AiFinding>())
            .Where(f => !known.ContainsKey(f.CheckId))
            .Select(f => new ReviewItem(f.CheckId, Severity.Ok, f.Severity, f.Title, f.Explanation, f.Evidence, f.Actions, true));

        // Stable sort: most severe of (app, AI) first; unavailable last; other observations at the very end.
        return items.Select((item, i) => (item, i)).OrderBy(x => Rank(x.item)).ThenBy(x => x.i).Select(x => x.item)
            .Concat(others).ToList();
    }

    static int Rank(ReviewItem i)
    {
        var app = i.AppSeverity switch { Severity.High => 0, Severity.Medium => 1, Severity.Low => 2, Severity.Ok => 3, _ => 4 };
        var aiRank = i.AiSeverity switch { "high" => 0, "medium" => 1, "low" => 2, "info" => 3, _ => 4 };
        return Math.Min(app, aiRank);
    }
}
