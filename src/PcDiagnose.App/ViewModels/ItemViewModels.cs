using System.Globalization;
using System.Windows.Media;
using PcDiagnose.Core.Ai;
using PcDiagnose.Core.Review;
using PcDiagnose.Core.Storage;

namespace PcDiagnose.App.ViewModels;

public sealed class ReviewItemViewModel(ReviewItem item)
{
    public string Area => item.IsOtherObservation ? "Other observation" : ReviewText.FriendlyName(item.CheckId);
    public string Title => item.Title;
    public string Explanation => item.Explanation;
    public string Evidence => item.Evidence;
    public bool HasEvidence => !string.IsNullOrWhiteSpace(item.Evidence);
    public string Severity => ReviewText.DisplaySeverity(item);
    public string SeverityLabel => Severity switch { "unavailable" => "Couldn't check", "ok" or "info" => "OK", var s => CultureInfo.InvariantCulture.TextInfo.ToTitleCase(s) };
    public Brush SeverityBrush => Severity switch
    {
        "high" => Brushes_.High, "medium" => Brushes_.Medium, "low" => Brushes_.Low, "ok" or "info" => Brushes_.Ok, _ => Brushes_.Unavailable,
    };
    public string? SeverityNote => ReviewText.SeverityNote(item);
    public bool HasSeverityNote => SeverityNote is not null;
    public IReadOnlyList<ActionViewModel> Actions { get; } = item.Actions.Select(a => new ActionViewModel(a)).ToList();
    public bool HasActions => Actions.Count > 0;
}

public sealed class ActionViewModel(AiAction action)
{
    readonly FixDef? _def = action.FixId is null ? null : FixCatalog.All.FirstOrDefault(f => f.Id == action.FixId);
    public bool IsFix => _def is not null;
    public bool IsManual => _def is null;
    public string FixLabel => _def is null ? "" : _def.Meaning.Split(" (target")[0] + (action.Target is null ? "" : $": {action.Target}");
    public string FixSteps => _def?.ManualSteps ?? "";
    public string? Why => action.Why;
    public bool HasWhy => !string.IsNullOrWhiteSpace(action.Why);
    public string Manual => action.Manual ?? "";
}

public sealed class ScanSummaryViewModel(ScanSummary s)
{
    public string ScanId => s.ScanId;
    public string When => s.StartedAt.ToLocalTime().ToString("ddd d MMM yyyy, HH:mm", CultureInfo.CurrentCulture);
    public string Counts => s.High + s.Medium == 0 ? "No major issues" : $"{s.High} high · {s.Medium} medium";
    public bool HasAnalysis => s.HasAnalysis;
}

internal static class Brushes_
{
    static SolidColorBrush B(string hex) { var b = (SolidColorBrush)new BrushConverter().ConvertFromString(hex)!; b.Freeze(); return b; }
    public static readonly SolidColorBrush High = B("#C62828"), Medium = B("#B7791F"), Low = B("#5F7380"), Ok = B("#2E7D32"), Unavailable = B("#8A8A8A");
}
