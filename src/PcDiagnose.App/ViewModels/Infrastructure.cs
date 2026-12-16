using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Input;

namespace PcDiagnose.App.ViewModels;

public abstract class ObservableObject : INotifyPropertyChanged
{
    public event PropertyChangedEventHandler? PropertyChanged;

    protected bool Set<T>(ref T field, T value, [CallerMemberName] string? name = null)
    {
        if (EqualityComparer<T>.Default.Equals(field, value)) return false;
        field = value;
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
        return true;
    }

    protected void Raise([CallerMemberName] string? name = null) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}

public sealed class RelayCommand(Action<object?> execute, Func<object?, bool>? canExecute = null) : ICommand
{
    public RelayCommand(Action execute) : this(_ => execute()) { }
    public event EventHandler? CanExecuteChanged { add => CommandManager.RequerySuggested += value; remove => CommandManager.RequerySuggested -= value; }
    public bool CanExecute(object? parameter) => canExecute?.Invoke(parameter) ?? true;
    public void Execute(object? parameter) => execute(parameter);
}

public static class Shell
{
    /// <summary>
    /// Open a web page in the signed-in user's normal, non-elevated browser. Falls back to handing the URL to Explorer,
    /// which normally passes it to the user's shell.
    /// </summary>
    public static void OpenUrl(string url)
    {
        if (PcDiagnose.Windows.UnelevatedLauncher.OpenUrl(url)) return;
        Process.Start(new ProcessStartInfo(System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe"), url) { UseShellExecute = false });
    }

    /// <summary>Clipboard access fails if another app holds it open; retry briefly.</summary>
    public static bool TrySetClipboard(string text)
    {
        for (int i = 0; i < 10; i++)
        {
            try { Clipboard.SetText(text); return true; }
            catch (COMException) { Thread.Sleep(50); }
        }
        return false;
    }

    public static string? TryGetClipboard()
    {
        try { return Clipboard.ContainsText() ? Clipboard.GetText() : null; }
        catch (COMException) { return null; }
    }
}
