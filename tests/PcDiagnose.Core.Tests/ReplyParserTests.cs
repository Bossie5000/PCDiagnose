using PcDiagnose.Core.Ai;
using Xunit;

namespace PcDiagnose.Core.Tests;

public class ReplyParserTests
{
    const string ScanId = "2026-12-16T08-30-12Z-7f3a";

    static string Reply(string scanId = ScanId, string severity = "high", string actions = """{ "fixId": "temp.cleanup", "why": "6 GB of junk" }""", string explanation = "Your temp folder is huge.") => $$"""
        {
          "schema": "pcdiag-analysis/1",
          "scanId": "{{scanId}}",
          "summary": "Clean up temp files and trim startup.",
          "findings": [
            {
              "checkId": "cleanup.temp",
              "severity": "{{severity}}",
              "title": "Temp files take 6 GB",
              "explanation": "{{explanation}}",
              "evidence": "6.2 GB",
              "actions": [ {{actions}} ]
            }
          ]
        }
        """;

    static AnalysisReply Ok(string text, Redactor? red = null) =>
        Assert.IsType<ParseOutcome.Ok>(ReplyParser.Parse(text, TestScans.Typical(), red)).Reply;

    [Fact]
    public void Parse_Clean()
    {
        var r = Ok(Reply());
        Assert.Equal(ScanId, r.ScanId);
        Assert.Equal("Clean up temp files and trim startup.", r.Summary);
        var f = Assert.Single(r.Findings);
        Assert.Equal("cleanup.temp", f.CheckId);
        Assert.Equal("high", f.Severity);
        var a = Assert.Single(f.Actions);
        Assert.Equal("temp.cleanup", a.FixId);
        Assert.Null(a.Target);
        Assert.Equal(0, r.IgnoredSuggestions);
    }

    [Fact]
    public void Parse_WithChatterAndFences()
        => Assert.Equal(ScanId, Ok("Sure! Here is the analysis {as requested}:\n\n```json\n" + Reply() + "\n```\n\nLet me know if you need more.").ScanId);

    [Fact]
    public void Parse_SmartQuotes()
        => Assert.Equal(ScanId, Ok(Reply().Replace("\"", "“").Replace("“,", "”,").Replace("“:", "”:").Replace("“\n", "”\n").Replace("“ ", "” ")).ScanId);

    [Fact]
    public void Parse_BracesInsideStrings()
        => Assert.Contains("{curly}", Assert.Single(Ok(Reply(explanation: "Weird {curly} text } here")).Findings).Explanation);

    [Fact]
    public void Parse_Truncated_IsInvalidFriendly()
    {
        var full = Reply();
        var o = Assert.IsType<ParseOutcome.Invalid>(ReplyParser.Parse(full[..(full.Length / 2)], TestScans.Typical()));
        Assert.Contains("whole", o.FriendlyMessage);
    }

    [Fact]
    public void Parse_PromptItself_IsInvalid()
        => Assert.IsType<ParseOutcome.Invalid>(ReplyParser.Parse(PromptBuilder.Build(TestScans.Typical(), new Redactor(TestScans.User), "English"), TestScans.Typical()));

    [Fact]
    public void Parse_RepairPrompt_IsInvalid()
        => Assert.IsType<ParseOutcome.Invalid>(ReplyParser.Parse(PromptBuilder.BuildRepair(ScanId), TestScans.Typical()));

    [Fact]
    public void Parse_WholeChatPromptThenReply_ReturnsReply()
    {
        var chat = PromptBuilder.Build(TestScans.Typical(), new Redactor(TestScans.User), "English") + "\n\nClaude:\n```json\n" + Reply() + "\n```";
        Assert.Equal("Clean up temp files and trim startup.", Ok(chat).Summary);
    }

    [Fact] public void LooksLikeReply_Prompt_IsFalse()
        => Assert.False(ReplyParser.LooksLikeReply(PromptBuilder.Build(TestScans.Typical(), new Redactor(TestScans.User), "English")));
    [Fact] public void LooksLikeReply_Reply_IsTrue() => Assert.True(ReplyParser.LooksLikeReply("Here you go:\n" + Reply()));
    [Fact] public void LooksLikeReply_Other_IsFalse() => Assert.False(ReplyParser.LooksLikeReply("hello"));

    [Fact] public void Parse_EmptyString_IsInvalid() => Assert.IsType<ParseOutcome.Invalid>(ReplyParser.Parse("   ", TestScans.Typical()));
    [Fact] public void Parse_OtherJson_IsInvalid() => Assert.IsType<ParseOutcome.Invalid>(ReplyParser.Parse("""{"hello": "world"}""", TestScans.Typical()));

    [Fact]
    public void Parse_WrongScanId_ReturnsWrongScan()
    {
        var o = Assert.IsType<ParseOutcome.WrongScan>(ReplyParser.Parse(Reply(scanId: "2026-01-01T00-00-00Z-0000"), TestScans.Typical()));
        Assert.Equal("2026-01-01T00-00-00Z-0000", o.ReplyScanId);
        Assert.Single(o.Reply.Findings);
    }

    [Fact]
    public void Parse_UnknownFixIds_DroppedAndCounted()
    {
        var r = Ok(Reply(actions: """
            { "fixId": "registry.clean", "why": "x" },
            { "fixId": "startup.disable:run-hkcu-not-real", "why": "x" },
            { "fixId": "startup.disable:run-hkcu-spotify", "why": "Not needed" },
            { "manual": "Uninstall the toolbar." },
            { "why": "neither fix nor manual" }
            """));
        var actions = Assert.Single(r.Findings).Actions;
        Assert.Equal(2, actions.Count);
        Assert.Equal(("startup.disable", "run-hkcu-spotify"), (actions[0].FixId, actions[0].Target));
        Assert.Equal("Uninstall the toolbar.", actions[1].Manual);
        Assert.Equal(3, r.IgnoredSuggestions);
    }

    [Fact]
    public void Parse_RedactedStartupId_ResolvesWithRedactor()
    {
        var r = Ok(Reply(actions: """{ "fixId": "startup.disable:startup-user-<user>-s-notes", "why": "x" }"""), new Redactor(TestScans.User));
        Assert.Equal("startup-user-bossie-s-notes", Assert.Single(Assert.Single(r.Findings).Actions).Target);
    }

    [Fact]
    public void Parse_OverlongFields_Capped()
    {
        var r = Ok(Reply(explanation: new string('x', 5000)));
        Assert.Equal(1500, Assert.Single(r.Findings).Explanation.Length);
    }

    [Fact]
    public void Parse_TooManyFindings_Capped()
    {
        var finding = """{ "checkId": "cleanup.temp", "severity": "low", "title": "t", "explanation": "e", "evidence": "", "actions": [] }""";
        var text = $$"""{ "schema": "pcdiag-analysis/1", "scanId": "{{ScanId}}", "summary": "s", "findings": [ {{string.Join(",", Enumerable.Repeat(finding, 60))}} ] }""";
        Assert.Equal(40, Ok(text).Findings.Count);
    }

    [Fact] public void Parse_BadSeverity_BecomesLow() => Assert.Equal("low", Assert.Single(Ok(Reply(severity: "catastrophic")).Findings).Severity);
    [Fact] public void Parse_SeverityCaseInsensitive() => Assert.Equal("high", Assert.Single(Ok(Reply(severity: "HIGH")).Findings).Severity);

    [Fact]
    public void Parse_MissingOptionalFields_StillOk()
    {
        var text = $$"""{ "schema": "pcdiag-analysis/1", "scanId": "{{ScanId}}", "findings": [ { "checkId": "cleanup.temp" } ] }""";
        var f = Assert.Single(Ok(text).Findings);
        Assert.Equal("low", f.Severity);
        Assert.Equal("", f.Title);
        Assert.Empty(f.Actions);
    }

    [Fact]
    public void Parse_TrailingCommas_Accepted()
        => Assert.Equal(ScanId, Ok(Reply().Replace("\"6.2 GB\",", "\"6.2 GB\",").Replace("]\n    }", "],\n    }")).ScanId);
}
