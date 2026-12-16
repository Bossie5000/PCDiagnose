using System.Management;

namespace PcDiagnose.Windows;

internal static class Wmi
{
    public const string Cimv2 = @"root\cimv2";
    public const string Storage = @"root\Microsoft\Windows\Storage";
    public const string SecurityCenter = @"root\SecurityCenter2";

    public static List<ManagementObject> Query(string scope, string wql)
    {
        using var searcher = new ManagementObjectSearcher(scope, wql);
        return searcher.Get().Cast<ManagementObject>().ToList();
    }

    public static string? Str(ManagementBaseObject o, string prop) => o[prop]?.ToString();
    public static long? Long(ManagementBaseObject o, string prop) => o[prop] is { } v ? Convert.ToInt64(v) : null;
    public static int? Int(ManagementBaseObject o, string prop) => o[prop] is { } v ? Convert.ToInt32(v) : null;
}
