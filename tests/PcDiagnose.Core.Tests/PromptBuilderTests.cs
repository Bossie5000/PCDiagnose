using System.Text;
using PcDiagnose.Core.Ai;
using PcDiagnose.Core.Model;
using Xunit;

namespace PcDiagnose.Core.Tests;

public class PromptBuilderTests
{
    static readonly Redactor Red = new(TestScans.User);

    [Fact]
    public void Prompt_ContainsAllFixIds()
    {
        var p = PromptBuilder.Build(TestScans.Typical(), Red, "English");
        Assert.All(FixCatalog.All, f => Assert.Contains(f.Id, p));
    }

    [Fact]
    public void Prompt_ContainsSchemaAndScanId()
    {
        var p = PromptBuilder.Build(TestScans.Typical(), Red, "English");
        Assert.Contains("pcdiag-analysis/1", p);
        Assert.Contains("2026-12-16T08-30-12Z-7f3a", p);
        Assert.Contains("```json", p);
    }

    [Fact]
    public void Prompt_ContainsLanguageInstruction()
        => Assert.Contains("Afrikaans", PromptBuilder.Build(TestScans.Typical(), Red, "Afrikaans"));

    [Fact]
    public void Prompt_NoUsernameAnywhere()
    {
        var p = PromptBuilder.Build(TestScans.Typical(), Red, "English");
        Assert.DoesNotContain("bossie", p, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("ABC123XYZ", p);
        Assert.DoesNotContain("192.168.1.20", p);
    }

    [Fact]
    public void Prompt_TypicalNotTrimmed()
    {
        var p = PromptBuilder.Build(TestScans.Typical(), Red, "English");
        Assert.Contains("Old tool", p);           // disabled startup item kept when there's room
        Assert.Contains("15 GB free of 256 GB.", p); // details kept
    }

    [Fact]
    public void Prompt_HugeScan_Under25KB_AndKeepsAllCheckIds()
    {
        var scan = TestScans.Huge();
        var p = PromptBuilder.Build(scan, Red, "English");
        Assert.InRange(Encoding.UTF8.GetByteCount(p), 1, PromptBuilder.MaxBytes);
        Assert.All(scan.Checks, c => Assert.Contains($"\"{c.CheckId}\"", p));
        Assert.Contains("run-hklm-app-0", p); // the highest-value list keeps its first items
    }

    [Fact]
    public void Prompt_IncludesUnavailableReason()
        => Assert.Contains("Access denied", PromptBuilder.Build(TestScans.Typical(), Red, "English"));

    [Fact]
    public void RepairPrompt_MentionsSchemaAndScan()
    {
        var p = PromptBuilder.BuildRepair("2026-12-16T08-30-12Z-7f3a");
        Assert.Contains("pcdiag-analysis/1", p);
        Assert.Contains("2026-12-16T08-30-12Z-7f3a", p);
    }
}
