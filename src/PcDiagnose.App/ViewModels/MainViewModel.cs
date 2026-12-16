using System.Globalization;
using System.IO;
using System.Windows;
using PcDiagnose.Core.Ai;
using PcDiagnose.Core.Model;
using PcDiagnose.Core.Running;
using PcDiagnose.Core.Storage;
using PcDiagnose.Core.Users;
using PcDiagnose.Windows.Checks;

namespace PcDiagnose.App.ViewModels;

public sealed class MainViewModel : ObservableObject
{
    object _page = null!;

    public MainViewModel(InteractiveUser user)
    {
        User = user;
        Redactor = new Redactor(user);
        Store = new ScanStore(Path.Combine(user.LocalAppData, "PcDiag"));
        GoHome();
    }

    public InteractiveUser User { get; }
    public Redactor Redactor { get; }
    public ScanStore Store { get; }
    public object Page { get => _page; private set => Set(ref _page, value); }

    static string ReplyLanguage =>
        (CultureInfo.CurrentUICulture.IsNeutralCulture ? CultureInfo.CurrentUICulture : CultureInfo.CurrentUICulture.Parent).EnglishName is { Length: > 0 } n && n != "Invariant Language"
            ? n : "English";

    public void GoHome() => Page = new HomePage(this);
    public void ShowResults(ScanResult scan) => Page = new ResultsPage(this, scan);
    public void GoToImport(ScanResult scan) { var p = new ImportPage(this, scan); Page = p; p.CheckClipboard(); }
    public void ShowReview(ScanResult scan, AnalysisReply? reply) => Page = new ReviewPage(this, scan, reply);

    public async void StartScan()
    {
        var page = new ScanningPage();
        Page = page;
        try
        {
            var progress = new Progress<ScanProgress>(page.Report);
            var scan = await AllChecks.CreateRunner().RunAsync(new ScanContext(User), progress, page.Token);
            Store.SaveScan(scan);
            ShowResults(scan);
        }
        catch (OperationCanceledException) { GoHome(); }
        catch (Exception ex)
        {
            MessageBox.Show("The scan failed: " + ex.Message, "PC Diagnose", MessageBoxButton.OK, MessageBoxImage.Error);
            GoHome();
        }
    }

    public void OpenPastScan(string scanId)
    {
        var scan = Store.LoadScan(scanId);
        if (scan is null) { MessageBox.Show("That scan could not be opened.", "PC Diagnose"); return; }
        AnalysisReply? reply = null;
        if (Store.LoadAnalysisRaw(scanId) is string raw)
            reply = ReplyParser.Parse(raw, scan, Redactor) switch
            {
                ParseOutcome.Ok ok => ok.Reply,
                ParseOutcome.WrongScan w => w.Reply,
                _ => null,
            };
        ShowReview(scan, reply);
    }

    public void CopyPromptAndOpen(ScanResult scan, string url)
    {
        if (!Shell.TrySetClipboard(PromptBuilder.Build(scan, Redactor, ReplyLanguage)))
        {
            MessageBox.Show("Couldn't copy to the clipboard — another program is using it. Try again.", "PC Diagnose");
            return;
        }
        Shell.OpenUrl(url);
        GoToImport(scan);
    }

    public void PreviewPrompt(ScanResult scan)
    {
        var box = new System.Windows.Controls.TextBox
        {
            Text = PromptBuilder.Build(scan, Redactor, ReplyLanguage), IsReadOnly = true, TextWrapping = TextWrapping.Wrap,
            VerticalScrollBarVisibility = System.Windows.Controls.ScrollBarVisibility.Auto, FontFamily = new System.Windows.Media.FontFamily("Consolas"), Padding = new Thickness(12),
        };
        new Window { Title = "What will be shared with your AI", Content = box, Width = 760, Height = 640, Owner = Application.Current.MainWindow, WindowStartupLocation = WindowStartupLocation.CenterOwner }.ShowDialog();
    }

    public void Export(string text)
    {
        var dlg = new Microsoft.Win32.SaveFileDialog
        {
            FileName = $"PC Diagnose report {DateTime.Now:yyyy-MM-dd}.txt",
            Filter = "Text file|*.txt",
            InitialDirectory = Path.Combine(User.ProfilePath, "Desktop"),
        };
        if (dlg.ShowDialog() == true) File.WriteAllText(dlg.FileName, text);
    }

    public void OnWindowActivated()
    {
        if (Page is ImportPage import) import.CheckClipboard();
    }
}
