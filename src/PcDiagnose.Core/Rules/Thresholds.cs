namespace PcDiagnose.Core.Rules;

/// <summary>All built-in rule thresholds (spec §7). Sizes in bytes (binary GB).</summary>
public static class Thresholds
{
    public const long GB = 1024L * 1024 * 1024;

    public const double UptimeLowHours = 7 * 24;

    public const double SystemDriveHighFreePercent = 10;
    public const long SystemDriveHighFreeBytes = 15 * GB;
    public const double SystemDriveMediumFreePercent = 20;

    public const long TempMediumBytes = 5 * GB;
    public const long TempLowBytes = 1 * GB;
    public const long WuCacheLowBytes = 3 * GB;
    public const long RecycleBinLowBytes = 5 * GB;
    public const long BrowserCacheLowBytes = 2 * GB;

    public const int StartupMediumCount = 10; // more than this many enabled non-Microsoft items

    public const double CpuHighPercent = 80;
    public const double MemoryHighAvailablePercent = 15;
    public const long MemoryMediumTotalBytes = 4 * GB + GB / 4; // "4 GB" machines report slightly under/over 4 GiB
    public const double DiskActiveHighPercent = 90;

    public const string PowerSaverGuid = "a1841308-3541-4fab-bc81-f71556f20b4a";

    public const int UpdatesMediumDays = 60;

    public const int UnexpectedShutdownsMedium = 3;

    public const double DiskWearHighPercent = 90;
    public const long DiskReadErrorsMedium = 50; // lifetime count; a few are normal on healthy drives
}
