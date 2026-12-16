using System.Windows;
using PcDiagnose.App.ViewModels;

namespace PcDiagnose.App;

public partial class MainWindow : Window
{
    public MainWindow(MainViewModel vm)
    {
        InitializeComponent();
        DataContext = vm;
        Activated += (_, _) => vm.OnWindowActivated();
    }
}
