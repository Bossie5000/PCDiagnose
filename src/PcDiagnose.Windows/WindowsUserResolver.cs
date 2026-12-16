using System.Management;
using System.Runtime.InteropServices;
using System.Security.Principal;
using Microsoft.Win32;
using PcDiagnose.Core.Users;

namespace PcDiagnose.Windows;

/// <summary>Finds the person signed in at the console (owner of explorer.exe), which may differ from the elevated account.</summary>
public static class WindowsUserResolver
{
    [DllImport("kernel32.dll")] static extern uint WTSGetActiveConsoleSessionId();

    public static InteractiveUser Resolve()
    {
        var current = WindowsIdentity.GetCurrent();
        var currentName = ShortName(current.Name);
        var picked = InteractiveUserSelector.Select(ExplorerOwners(), System.Diagnostics.Process.GetCurrentProcess().SessionId, unchecked((int)WTSGetActiveConsoleSessionId()));

        string sid, userName, profile;
        if (picked is not null && ProfilePath(picked.Sid) is string p)
        {
            (sid, userName, profile) = (picked.Sid, picked.UserName, p);
        }
        else
        {
            // No desktop session (e.g. CI) — fall back to the account we run as.
            (sid, userName, profile) = (current.User!.Value, currentName, Environment.GetFolderPath(Environment.SpecialFolder.UserProfile));
        }

        return new InteractiveUser(userName, sid, profile, Path.Combine(profile, "AppData", "Local"), Environment.MachineName)
        {
            ElevatedUserName = string.Equals(currentName, userName, StringComparison.OrdinalIgnoreCase) ? null : currentName,
        };
    }

    static string ShortName(string domainUser) => domainUser.Contains('\\') ? domainUser[(domainUser.LastIndexOf('\\') + 1)..] : domainUser;

    static IEnumerable<ExplorerOwner> ExplorerOwners()
    {
        var list = new List<ExplorerOwner>();
        try
        {
            using var searcher = new ManagementObjectSearcher("SELECT Handle, SessionId FROM Win32_Process WHERE Name = 'explorer.exe'");
            foreach (ManagementObject proc in searcher.Get())
            {
                using (proc)
                {
                    var sidOut = proc.InvokeMethod("GetOwnerSid", null, null);
                    var ownerOut = proc.InvokeMethod("GetOwner", null, null);
                    var sid = sidOut?["Sid"] as string;
                    var user = ownerOut?["User"] as string;
                    if (sid is null || user is null) continue;
                    list.Add(new ExplorerOwner(Convert.ToInt32(proc["SessionId"]), sid, user));
                }
            }
        }
        catch (ManagementException) { }
        return list;
    }

    static string? ProfilePath(string sid)
    {
        using var key = Registry.LocalMachine.OpenSubKey($@"SOFTWARE\Microsoft\Windows NT\CurrentVersion\ProfileList\{sid}");
        return key?.GetValue("ProfileImagePath") is string raw ? Environment.ExpandEnvironmentVariables(raw) : null;
    }
}

public static class UserRegistry
{
    /// <summary>The signed-in user's registry hive (HKEY_USERS\&lt;sid&gt;); never the elevated account's HKCU.</summary>
    public static RegistryKey? OpenCurrentUser(InteractiveUser user) => Registry.Users.OpenSubKey(user.Sid);
}
