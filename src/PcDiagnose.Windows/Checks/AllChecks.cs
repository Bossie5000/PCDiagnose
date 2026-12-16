using PcDiagnose.Core.Running;

namespace PcDiagnose.Windows.Checks;

public static class AllChecks
{
    public static readonly TimeSpan PerCheckTimeout = TimeSpan.FromSeconds(20);

    public static IReadOnlyList<ICheck> Create() => new ICheck[]
    {
    };

    public static CheckRunner CreateRunner() => new(Create(), PerCheckTimeout);
}
