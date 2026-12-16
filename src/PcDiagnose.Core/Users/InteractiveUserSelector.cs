namespace PcDiagnose.Core.Users;

public static class InteractiveUserSelector
{
    /// <summary>Prefer the explorer.exe owner in the active console session; otherwise the first; null if none.</summary>
    public static ExplorerOwner? Select(IEnumerable<ExplorerOwner> explorerOwners, int activeConsoleSession)
    {
        var list = explorerOwners.ToList();
        return list.FirstOrDefault(o => o.SessionId == activeConsoleSession) ?? list.FirstOrDefault();
    }
}
