namespace PcDiagnose.Core.Users;

/// <summary>The person signed in at the PC — not necessarily the elevated account the app runs as.</summary>
public sealed record InteractiveUser(string UserName, string Sid, string ProfilePath, string LocalAppData, string ComputerName)
{
    /// <summary>Name of the account the process actually runs as, when it differs (standard user elevated by an admin).</summary>
    public string? ElevatedUserName { get; init; }
}

public sealed record ExplorerOwner(int SessionId, string Sid, string UserName);
