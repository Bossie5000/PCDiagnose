using System.IO;
using System.Windows;
using PcDiagnose.App.ViewModels;
using PcDiagnose.Windows;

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

        DispatcherUnhandledException += (_, args) =>
        {
            MessageBox.Show("Something went wrong: " + args.Exception.Message, "PC Diagnose", MessageBoxButton.OK, MessageBoxImage.Error);
            args.Handled = true;
        };

        var window = new MainWindow(new MainViewModel(WindowsUserResolver.Resolve()));
        MainWindow = window;
        window.Show();
    }
}
