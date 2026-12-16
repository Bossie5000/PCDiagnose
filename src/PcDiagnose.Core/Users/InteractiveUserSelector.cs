namespace PcDiagnose.Core.Users;

public static class InteractiveUserSelector
{
    /// <summary>
    /// The explorer.exe owner in our own session (an elevated process stays in the launching user's session, RDP included);
    /// else the active console session; else the first; null if none.
    /// </summary>
    public static ExplorerOwner? Select(IEnumerable<ExplorerOwner> explorerOwners, int ownSession, int activeConsoleSession)
    {
        var list = explorerOwners.ToList();
        return list.FirstOrDefault(o => o.SessionId == ownSession)
            ?? list.FirstOrDefault(o => o.SessionId == activeConsoleSession)
            ?? list.FirstOrDefault();
    }
}
