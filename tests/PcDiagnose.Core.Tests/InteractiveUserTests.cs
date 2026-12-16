using PcDiagnose.Core.Users;
using Xunit;

namespace PcDiagnose.Core.Tests;

public class InteractiveUserTests
{
    [Fact]
    public void Selector_PrefersActiveConsoleSession()
    {
        var owners = new[]
        {
            new ExplorerOwner(SessionId: 2, Sid: "S-1-5-21-ADMIN", UserName: "admin"),
            new ExplorerOwner(SessionId: 1, Sid: "S-1-5-21-KID", UserName: "kid"),
        };
        var picked = InteractiveUserSelector.Select(owners, activeConsoleSession: 1);
        Assert.Equal("S-1-5-21-KID", picked!.Sid);
    }

    [Fact]
    public void Selector_NoMatchInConsoleSession_TakesFirst()
    {
        var owners = new[] { new ExplorerOwner(3, "S-1", "a"), new ExplorerOwner(4, "S-2", "b") };
        Assert.Equal("S-1", InteractiveUserSelector.Select(owners, activeConsoleSession: 1)!.Sid);
    }

    [Fact]
    public void Selector_NoExplorer_ReturnsNull()
        => Assert.Null(InteractiveUserSelector.Select(Array.Empty<ExplorerOwner>(), activeConsoleSession: 1));
}
