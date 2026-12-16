using System.Diagnostics;
using System.Text.Json.Nodes;
using Microsoft.Win32;
using PcDiagnose.Core.Model;
using PcDiagnose.Core.Parsing;
using PcDiagnose.Core.Running;

namespace PcDiagnose.Windows.Checks;

/// <summary>Programs that start at sign-in: Run keys, Startup folders and logon scheduled tasks, with Task Manager's enabled state.</summary>
public sealed class StartupItemsCheck : ICheck
{
    public string Id => CheckIds.StartupItems;

    const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    const string ApprovedKey = @"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\";

    sealed record Raw(string Source, string Name, string? Exe, bool Enabled);

    public Task<JsonObject> CollectAsync(ScanContext ctx, CancellationToken ct)
    {
        var raw = new List<Raw>();
        using var userHive = UserRegistry.OpenCurrentUser(ctx.User);
        using var hklm64 = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64);
        using var hklm32 = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry32);

        if (userHive is not null) raw.AddRange(RunEntries("run-hkcu", userHive, userHive, "Run"));
        raw.AddRange(RunEntries("run-hklm", hklm64, hklm64, "Run"));
        raw.AddRange(RunEntries("run-hklm32", hklm32, hklm64, "Run32"));

        var userStartup = Path.Combine(ctx.User.ProfilePath, @"AppData\Roaming\Microsoft\Windows\Start Menu\Programs\Startup");
        var commonStartup = Environment.GetFolderPath(Environment.SpecialFolder.CommonStartup);
        if (userHive is not null) raw.AddRange(FolderEntries("startup-user", userStartup, userHive));
        raw.AddRange(FolderEntries("startup-common", commonStartup, hklm64));
        raw.AddRange(LogonTasks(ct));

        var ids = StartupIds.Assign(raw.Select(r => (r.Source, r.Name)));
        var items = new JsonArray();
        for (int i = 0; i < raw.Count; i++)
        {
            var publisher = Publisher(raw[i].Exe);
            items.Add(new JsonObject
            {
                ["id"] = ids[i],
                ["name"] = raw[i].Name,
                ["publisher"] = publisher,
                ["isMicrosoft"] = publisher?.StartsWith("Microsoft", StringComparison.OrdinalIgnoreCase) == true,
                ["enabled"] = raw[i].Enabled,
                ["source"] = raw[i].Source,
            });
        }
        return Task.FromResult(new JsonObject { ["items"] = items });
    }

    static IEnumerable<Raw> RunEntries(string source, RegistryKey root, RegistryKey approvedRoot, string approvedName)
    {
        using var run = root.OpenSubKey(RunKey);
        if (run is null) yield break;
        using var approved = approvedRoot.OpenSubKey(ApprovedKey + approvedName);
        foreach (var name in run.GetValueNames())
        {
            if (string.IsNullOrEmpty(name)) continue;
            var cmd = run.GetValue(name)?.ToString();
            yield return new Raw(source, name, ExeFromCommand(cmd), StartupApproved.IsEnabled(approved?.GetValue(name) as byte[]));
        }
    }

    static IEnumerable<Raw> FolderEntries(string source, string folder, RegistryKey approvedRoot)
    {
        if (!Directory.Exists(folder)) yield break;
        using var approved = approvedRoot.OpenSubKey(ApprovedKey + "StartupFolder");
        foreach (var file in Directory.EnumerateFiles(folder))
        {
            var fileName = Path.GetFileName(file);
            if (fileName.Equals("desktop.ini", StringComparison.OrdinalIgnoreCase)) continue;
            var exe = file.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase) ? ShortcutTarget(file) : file;
            yield return new Raw(source, Path.GetFileNameWithoutExtension(file), exe, StartupApproved.IsEnabled(approved?.GetValue(fileName) as byte[]));
        }
    }

    /// <summary>Scheduled tasks with a logon trigger, outside \Microsoft\.</summary>
    static List<Raw> LogonTasks(CancellationToken ct)
    {
        var list = new List<Raw>();
        var type = Type.GetTypeFromProgID("Schedule.Service");
        if (type is null) return list;
        dynamic service = Activator.CreateInstance(type)!;
        service.Connect();
        var stack = new Stack<dynamic>();
        stack.Push(service.GetFolder("\\"));
        while (stack.Count > 0)
        {
            ct.ThrowIfCancellationRequested();
            var folder = stack.Pop();
            string path = folder.Path;
            if (path.StartsWith("\\Microsoft", StringComparison.OrdinalIgnoreCase)) continue;
            foreach (var sub in folder.GetFolders(0)) stack.Push(sub);
            foreach (var task in folder.GetTasks(1)) // 1 = include hidden
            {
                try
                {
                    var def = task.Definition;
                    var logon = false;
                    foreach (var trig in def.Triggers) if ((int)trig.Type == 9) { logon = true; break; } // TASK_TRIGGER_LOGON
                    if (!logon) continue;
                    string? exe = null;
                    foreach (var action in def.Actions) if ((int)action.Type == 0) { exe = Environment.ExpandEnvironmentVariables((string)action.Path).Trim('"'); break; }
                    list.Add(new Raw("task", (string)task.Name, exe, (bool)task.Enabled));
                }
                catch (System.Runtime.InteropServices.COMException) { }
            }
        }
        return list;
    }

    static string? ShortcutTarget(string lnk)
    {
        try
        {
            var type = Type.GetTypeFromProgID("WScript.Shell");
            if (type is null) return null;
            dynamic shell = Activator.CreateInstance(type)!;
            return (string)shell.CreateShortcut(lnk).TargetPath;
        }
        catch (System.Runtime.InteropServices.COMException) { return null; }
    }

    internal static string? ExeFromCommand(string? cmd)
    {
        if (string.IsNullOrWhiteSpace(cmd)) return null;
        cmd = Environment.ExpandEnvironmentVariables(cmd.Trim());
        if (cmd.StartsWith('"')) { var end = cmd.IndexOf('"', 1); return end > 1 ? cmd[1..end] : null; }
        var exeAt = cmd.IndexOf(".exe", StringComparison.OrdinalIgnoreCase);
        return exeAt > 0 ? cmd[..(exeAt + 4)] : cmd.Split(' ')[0];
    }

    static string? Publisher(string? exe)
    {
        if (exe is null || !File.Exists(exe)) return null;
        try { return FileVersionInfo.GetVersionInfo(exe).CompanyName?.Trim() is { Length: > 0 } c ? c : null; }
        catch (FileNotFoundException) { return null; }
    }
}
