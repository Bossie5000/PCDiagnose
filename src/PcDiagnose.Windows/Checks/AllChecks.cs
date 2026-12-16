using PcDiagnose.Core.Running;

namespace PcDiagnose.Windows.Checks;

public static class AllChecks
{
    public static readonly TimeSpan PerCheckTimeout = TimeSpan.FromSeconds(20);

    public static IReadOnlyList<ICheck> Create() => new ICheck[]
    {
        new SystemInfoCheck(),
        new DiskSpaceCheck(),
        new DiskTypeCheck(),
        new DiskHealthCheck(),
        new TempCheck(),
        new WuCacheCheck(),
        new RecycleBinCheck(),
        new BrowserCacheCheck(),
        new StartupItemsCheck(),
        new CpuCheck(),
        new MemoryCheck(),
        new DiskActivityCheck(),
        new PowerPlanCheck(),
        new UpdatesCheck(),
        new EventsCheck(),
        new DriversCheck(),
        new SecurityCheck(),
        new ServicesCheck(),
    };

    public static CheckRunner CreateRunner() => new(Create(), PerCheckTimeout);
}
