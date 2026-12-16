using System.Security.Principal;
using System.Windows;
using System.Windows.Controls;

namespace PcDiagnose.App;

public partial class App : Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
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
