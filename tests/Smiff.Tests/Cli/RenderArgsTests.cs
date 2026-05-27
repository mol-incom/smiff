using FluentAssertions;
using Smiff.Cli;

namespace Smiff.Tests.Cli;

public class RenderArgsTests
{
    [Fact]
    public void Parses_File_Port_And_SourceDir()
    {
        var ok = RenderCommand.TryParseArgs(
            new[] { "a.json", "--source-dir", "/tmp/src", "--port", "5599" },
            out var file, out var port, out var sourceDir);

        ok.Should().BeTrue();
        file.Should().Be("a.json");
        port.Should().Be(5599);
        sourceDir.Should().Be("/tmp/src");
    }

    [Fact]
    public void SourceDir_DefaultsToNull()
    {
        RenderCommand.TryParseArgs(new[] { "a.json" }, out _, out _, out var sourceDir)
            .Should().BeTrue();
        sourceDir.Should().BeNull();
    }

    [Fact]
    public void SourceDir_WithoutValue_Fails()
    {
        RenderCommand.TryParseArgs(new[] { "a.json", "--source-dir" }, out _, out _, out _)
            .Should().BeFalse();
    }
}
