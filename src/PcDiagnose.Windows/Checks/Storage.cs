using System.Management;
using System.Text.Json.Nodes;

namespace PcDiagnose.Windows.Checks;

/// <summary>Shared helpers for disk checks.</summary>
internal static class Storage
{
    public static IEnumerable<DriveInfo> FixedDrives() =>
        DriveInfo.GetDrives().Where(d => d.DriveType == DriveType.Fixed && d.IsReady);

    public static string MediaType(long? code) => code switch { 3 => "HDD", 4 => "SSD", 5 => "SSD", _ => "Unknown" };

    public static string Health(long? code) => code switch { 0 => "Healthy", 1 => "Warning", 2 => "Unhealthy", _ => "Unknown" };

    /// <summary>Physical disk numbers holding the Windows partition.</summary>
    public static HashSet<string> SystemDiskNumbers()
    {
        var letter = char.ToUpperInvariant((Path.GetPathRoot(Environment.SystemDirectory) ?? "C")[0]);
        var set = new HashSet<string>();
        foreach (var p in Wmi.Query(Wmi.Storage, "SELECT DiskNumber, DriveLetter FROM MSFT_Partition"))
        {
            if (p["DriveLetter"] is { } dl && char.ToUpperInvariant(Convert.ToChar(dl)) == letter && Wmi.Str(p, "DiskNumber") is string n)
                set.Add(n);
        }
        return set;
    }

    public static List<ManagementObject> PhysicalDisks() =>
        Wmi.Query(Wmi.Storage, "SELECT * FROM MSFT_PhysicalDisk");

    /// <summary>Reliability counters (wear, read errors, temperature); null when the drive or driver doesn't expose them.</summary>
    public static JsonObject? Reliability(ManagementObject disk)
    {
        try
        {
            foreach (ManagementObject rc in disk.GetRelated("MSFT_StorageReliabilityCounter"))
            {
                using (rc)
                {
                    return new JsonObject
                    {
                        ["wearPercent"] = Wmi.Long(rc, "Wear"),
                        ["readErrorsTotal"] = Wmi.Long(rc, "ReadErrorsTotal"),
                        ["temperatureC"] = Wmi.Long(rc, "Temperature"),
                        ["powerOnHours"] = Wmi.Long(rc, "PowerOnHours"),
                    };
                }
            }
        }
        catch (ManagementException) { }
        catch (UnauthorizedAccessException) { }
        return null;
    }
}
