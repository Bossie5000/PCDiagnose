using System.Text.Json.Nodes;
using PcDiagnose.Core.Ai;
using PcDiagnose.Core.Users;
using Xunit;

namespace PcDiagnose.Core.Tests;

public class RedactorTests
{
    static Redactor R(string user = "Bossie", string? elevated = null, string pc = "BOSSIE-PC") =>
        new(new InteractiveUser(user, "S-1", $@"C:\Users\{user}", $@"C:\Users\{user}\AppData\Local", pc) { ElevatedUserName = elevated });

    [Fact]
    public void Redact_UserPathAnyCase()
    {
        var r = R();
        Assert.Equal(@"C:\Users\<user>\AppData\Local\Temp", r.Redact(@"c:\users\BOSSIE\AppData\Local\Temp").Replace(@"c:\users", @"C:\Users"));
        Assert.DoesNotContain("bossie", r.Redact("Owner: bossie, folder bossie's stuff"), StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Redact_ElevatedAdminNameToo()
    {
        var text = R(elevated: "ITAdmin").Redact(@"Run by ITAdmin from C:\Users\ITAdmin\Desktop");
        Assert.DoesNotContain("ITAdmin", text);
    }

    [Fact]
    public void Redact_ShortNameOnlyInPaths()
    {
        var r = R(user: "Al", pc: "PC1");
        Assert.Equal("Always allow", r.Redact("Always allow"));
        Assert.Equal("Al", r.Redact("Al"));
        Assert.Equal(@"C:\Users\<user>\x", r.Redact(@"C:\Users\Al\x"));
    }

    [Fact]
    public void Redact_OtherProfilesInPathsToo() => Assert.Equal(@"C:\Users\<user>\x", R().Redact(@"C:\Users\SomeoneElse\x"));

    [Fact]
    public void Redact_PublicProfileKept() => Assert.Equal(@"C:\Users\Public\Desktop", R().Redact(@"C:\Users\Public\Desktop"));

    [Fact]
    public void Redact_WholeWordsOnly() => Assert.Equal("Bossiemania", R().Redact("Bossiemania"));

    [Fact]
    public void Redact_IpMacSerial()
    {
        var r = R();
        var text = r.Redact("ip 192.168.1.20 v6 fe80::1c2b:3a4d:5e6f:7a8b mac 00-1A-2B-3C-4D-5E and 00:1a:2b:3c:4d:5e");
        Assert.DoesNotContain("192.168", text);
        Assert.DoesNotContain("fe80", text);
        Assert.DoesNotContain("00-1A", text);
        Assert.DoesNotContain("00:1a", text);

        var node = r.Redact(JsonNode.Parse("""{"model":"Inspiron","serialNumber":"ABC123","nested":{"SerialNo":"Z9"}}""")!)!;
        Assert.DoesNotContain("ABC123", node.ToJsonString());
        Assert.DoesNotContain("Z9", node.ToJsonString());
        Assert.Contains("Inspiron", node.ToJsonString());
    }

    [Fact]
    public void Redact_Sid() => Assert.Equal("GoogleUpdateTaskUser<sid>Core", R().Redact("GoogleUpdateTaskUserS-1-5-21-3623811015-3361044348-30300820-1013Core"));

    [Fact]
    public void Redact_SluggedUsernameInIds()
    {
        var text = R(user: "John.Smith").Redact("startup-user-john-smith-s-notes and John.Smith");
        Assert.DoesNotContain("john", text, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Redact_ComputerNameInEventText() => Assert.Equal("Crash on <pc> today", R().Redact("Crash on bossie-pc today"));

    [Fact]
    public void Redact_TimesAndVersionsUntouched()
    {
        var r = R();
        Assert.Equal("2026-12-16T08:30:12+00:00", r.Redact("2026-12-16T08:30:12+00:00"));
        Assert.Equal("Driver 31.0.101.4502", r.Redact("Driver 31.0.101.4502"));
        Assert.Equal("10.0.26100", r.Redact("10.0.26100"));
    }

    [Fact]
    public void Redact_JsonDoesNotMutateInput()
    {
        var original = JsonNode.Parse("""{"name":"Bossie"}""")!;
        R().Redact(original);
        Assert.Equal("""{"name":"Bossie"}""", original.ToJsonString());
    }
}
