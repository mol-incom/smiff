using FluentAssertions;
using Smiff.Core;

namespace Smiff.Tests.Core;

public class AnalyzerPromptTests
{
    private static readonly SourceMetadata Meta =
        new(SourceKind.GitHubPr, "T", "a", 1, "body");

    [Fact]
    public void Build_IncludesDiffAndFiles()
    {
        var diff = "--- a/foo\n+++ b/foo\n@@\n-old\n+new\n";
        var files = new Dictionary<string, string> { ["foo"] = "new\n" };
        var prompt = AnalyzerPrompt.Build(Meta, diff, files);

        prompt.User.Should().Contain("--- a/foo");
        prompt.User.Should().Contain("foo");
        prompt.User.Should().Contain("new");
    }

    [Fact]
    public void Build_IncludesJsonSchemaInstruction()
    {
        var prompt = AnalyzerPrompt.Build(Meta, "", new Dictionary<string, string>());
        prompt.System.Should().Contain("change segments");
        prompt.User.Should().Contain("\"segments\"");  // schema mention in user prompt
        prompt.User.Should().Contain("Return JSON");
    }

    [Fact]
    public void Build_TruncatesLargeFiles()
    {
        var huge = new string('x', 250_000);  // > 200KB
        var files = new Dictionary<string, string> { ["big"] = huge };
        var prompt = AnalyzerPrompt.Build(Meta, "", files);
        prompt.User.Should().Contain("[truncated]");
        prompt.User.Length.Should().BeLessThan(huge.Length);
    }

    [Fact]
    public void Build_OverGuardrail_Throws()
    {
        // 6 files of 160KB each = 960KB total (under 1MB), no per-file truncation
        // But combined with headers yields ~2.4M chars = ~600k tokens, exceeds 150k guardrail
        var files = new Dictionary<string, string>();
        for (int i = 0; i < 6; i++)
            files[$"f{i}"] = new string('x', 160_000);
        var act = () => AnalyzerPrompt.Build(Meta, "", files);
        act.Should().Throw<PrTooLargeException>();
    }
}
