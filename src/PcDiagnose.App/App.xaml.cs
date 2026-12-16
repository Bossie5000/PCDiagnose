using System.IO;
using System.Security.Principal;
using System.Windows;
using System.Windows.Controls;

namespace PcDiagnose.App;

public partial class App : Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        var scanAt = Array.IndexOf(e.Args, "--scan");
        if (scanAt >= 0 && scanAt + 1 < e.Args.Length)
        {
            var outPath = Path.GetFullPath(e.Args[scanAt + 1]);
            // Run off the UI thread: blocking the dispatcher while awaiting on it deadlocks.
            var code = Task.Run(() => HeadlessScan.RunAsync(outPath)).GetAwaiter().GetResult();
            Shutdown(code);
            return;
        }
        var isAdmin = new WindowsPrincipal(WindowsIdentity.GetCurrent()).IsInRole(WindowsBuiltInRole.Administrator);
        var window = new Window
        {
            Title = "PC Diagnose",
            Width = 480,
            Height = 200,
            WindowStartupLocation = WindowStartupLocation.CenterScreen,
            Content = new TextBlock
            {
                Text = $"Hello — running as admin: {isAdmin}",
                Margin = new Thickness(24),
                FontSize = 16,
            },
        };
        MainWindow = window;
        window.Show();
    }
}
