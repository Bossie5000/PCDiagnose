using System.Collections.ObjectModel;
using System.Windows;
using System.Windows.Input;
using PcDiagnose.Core.Ai;
using PcDiagnose.Core.Model;
using PcDiagnose.Core.Review;
using PcDiagnose.Core.Running;

namespace PcDiagnose.App.ViewModels;

public sealed class HomePage(MainViewModel main) : ObservableObject
{
    public ObservableCollection<ScanSummaryViewModel> PastScans { get; } = new(main.Store.List().Select(s => new ScanSummaryViewModel(s)));
    public bool HasPastScans => PastScans.Count > 0;
    public ICommand ScanCommand { get; } = new RelayCommand(() => main.StartScan());
    public ICommand OpenCommand { get; } = new RelayCommand(p => { if (p is ScanSummaryViewModel s) main.OpenPastScan(s.ScanId); });
}

public sealed class ScanningPage : ObservableObject
{
    readonly CancellationTokenSource _cts = new();
    double _percent;
    string _current = "Measuring how busy your PC is (about 10 seconds)…";

    public CancellationToken Token => _cts.Token;
    public double Percent { get => _percent; private set => Set(ref _percent, value); }
    public string Current { get => _current; private set => Set(ref _current, value); }
    public ICommand CancelCommand { get; }

    public ScanningPage() => CancelCommand = new RelayCommand(() => _cts.Cancel());

    public void Report(ScanProgress p)
    {
        Percent = p.Done * 100.0 / Math.Max(1, p.Total);
        Current = $"Checked {ReviewText.FriendlyName(p.CheckId).ToLowerInvariant()} ({p.Done} of {p.Total})";
    }
}

public sealed class ResultsPage(MainViewModel main, ScanResult scan) : ObservableObject
{
    public string Heading { get; } = $"{scan.Checks.Count(c => c.Severity == Severity.High)} serious and {scan.Checks.Count(c => c.Severity == Severity.Medium)} moderate issues found";
    public IReadOnlyList<ReviewItemViewModel> Items { get; } = ReviewMerger.Merge(scan, null).Select(i => new ReviewItemViewModel(i)).ToList();
    public ICommand CopyClaudeCommand { get; } = new RelayCommand(() => main.CopyPromptAndOpen(scan, "https://claude.ai/new"));
    public ICommand CopyChatGptCommand { get; } = new RelayCommand(() => main.CopyPromptAndOpen(scan, "https://chatgpt.com/"));
    public ICommand PreviewCommand { get; } = new RelayCommand(() => main.PreviewPrompt(scan));
    public ICommand PasteCommand { get; } = new RelayCommand(() => main.GoToImport(scan));
    public ICommand SkipCommand { get; } = new RelayCommand(() => main.ShowReview(scan, null));
    public ICommand HomeCommand { get; } = new RelayCommand(() => main.GoHome());
}

public sealed class ImportPage : ObservableObject
{
    readonly MainViewModel _main;
    readonly ScanResult _scan;
    string _text = "";
    string? _error;
    bool _clipboardHasReply;

    public ImportPage(MainViewModel main, ScanResult scan)
    {
        _main = main; _scan = scan;
        ImportCommand = new RelayCommand(() => Import(Text), _ => !string.IsNullOrWhiteSpace(Text));
        UseClipboardCommand = new RelayCommand(() => { if (Shell.TryGetClipboard() is string t) { Text = t; Import(t); } });
        RepairCommand = new RelayCommand(() => { Shell.TrySetClipboard(PromptBuilder.BuildRepair(_scan.ScanId)); RepairCopied = true; Raise(nameof(RepairCopied)); });
        CopyClaudeCommand = new RelayCommand(() => main.CopyPromptAndOpen(scan, "https://claude.ai/new"));
        CopyChatGptCommand = new RelayCommand(() => main.CopyPromptAndOpen(scan, "https://chatgpt.com/"));
        BackCommand = new RelayCommand(() => main.ShowResults(scan));
    }

    public string Text { get => _text; set => Set(ref _text, value); }
    public string? Error { get => _error; private set { Set(ref _error, value); Raise(nameof(HasError)); } }
    public bool HasError => Error is not null;
    public bool RepairCopied { get; private set; }
    public bool ClipboardHasReply { get => _clipboardHasReply; set => Set(ref _clipboardHasReply, value); }

    public ICommand ImportCommand { get; }
    public ICommand UseClipboardCommand { get; }
    public ICommand RepairCommand { get; }
    public ICommand CopyClaudeCommand { get; }
    public ICommand CopyChatGptCommand { get; }
    public ICommand BackCommand { get; }

    public void CheckClipboard() => ClipboardHasReply = Shell.TryGetClipboard()?.Contains(PromptBuilder.AnalysisSchema) == true && string.IsNullOrWhiteSpace(Text);

    void Import(string text)
    {
        switch (ReplyParser.Parse(text, _scan, _main.Redactor))
        {
            case ParseOutcome.Ok ok:
                _main.Store.SaveAnalysis(_scan.ScanId, text);
                _main.ShowReview(_scan, ok.Reply);
                break;
            case ParseOutcome.WrongScan wrong:
                var answer = MessageBox.Show("This reply seems to be for a different scan. Import it anyway?", "PC Diagnose", MessageBoxButton.YesNo, MessageBoxImage.Question);
                if (answer == MessageBoxResult.Yes)
                {
                    _main.Store.SaveAnalysis(_scan.ScanId, text);
                    _main.ShowReview(_scan, wrong.Reply);
                }
                break;
            case ParseOutcome.Invalid invalid:
                Error = invalid.FriendlyMessage;
                break;
        }
    }
}

public sealed class ReviewPage(MainViewModel main, ScanResult scan, AnalysisReply? reply) : ObservableObject
{
    public string Summary { get; } = reply?.Summary is { Length: > 0 } s ? s : "Built-in results only — the AI analysis hasn't been added for this scan.";
    public bool HasAi { get; } = reply is not null;
    public IReadOnlyList<ReviewItemViewModel> Items { get; } = ReviewMerger.Merge(scan, reply).Select(i => new ReviewItemViewModel(i)).ToList();
    public string? IgnoredNote { get; } = reply?.IgnoredSuggestions > 0 ? $"{reply.IgnoredSuggestions} AI suggestion(s) were ignored because the app can't verify them." : null;
    public bool HasIgnoredNote => IgnoredNote is not null;

    public ICommand ExportCommand { get; } = new RelayCommand(() => main.Export(ReviewText.Export(scan, reply, ReviewMerger.Merge(scan, reply))));
    public ICommand PasteNewCommand { get; } = new RelayCommand(() => main.GoToImport(scan));
    public ICommand HomeCommand { get; } = new RelayCommand(() => main.GoHome());
}
