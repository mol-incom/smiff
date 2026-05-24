using FluentAssertions;
using Smiff.Adapters;
using Smiff.Core;
using Smiff.Tests.TestHelpers;

namespace Smiff.Tests.Adapters;

public class GitHubPrAdapterTests
{
    private const string Json = """
    {
      "number": 1234,
      "title": "Add user preferences",
      "author": { "login": "alice" },
      "baseRefOid": "aaaa1111aaaa1111aaaa1111aaaa1111aaaa1111",
      "headRefOid": "bbbb2222bbbb2222bbbb2222bbbb2222bbbb2222",
      "body": "Some description"
    }
    """;

    [Fact]
    public async Task Resolve_ReturnsReviewSubjectFromGhJson()
    {
        var runner = new FakeProcessRunner();
        runner.Responses.Enqueue(new ProcessResult(0, Json, ""));

        var adapter = new GitHubPrAdapter(runner);
        var subject = await adapter.ResolveAsync("/repo", 1234, CancellationToken.None);

        subject.RepoPath.Should().Be("/repo");
        subject.LeftRef.Should().Be("aaaa1111aaaa1111aaaa1111aaaa1111aaaa1111");
        subject.RightRef.Should().Be("bbbb2222bbbb2222bbbb2222bbbb2222bbbb2222");
        subject.Source.Kind.Should().Be(SourceKind.GitHubPr);
        subject.Source.PrNumber.Should().Be(1234);
        subject.Source.Title.Should().Be("Add user preferences");
        subject.Source.Author.Should().Be("alice");
        subject.Source.Body.Should().Be("Some description");

        runner.Calls.Should().HaveCount(1);
        runner.Calls[0].Command.Should().Be("gh");
        runner.Calls[0].Args.Should().ContainInOrder("pr", "view", "1234", "--json");
    }

    [Fact]
    public async Task Resolve_GhFails_ThrowsWithStderr()
    {
        var runner = new FakeProcessRunner();
        runner.Responses.Enqueue(new ProcessResult(1, "", "gh: not authenticated"));

        var adapter = new GitHubPrAdapter(runner);
        var act = async () => await adapter.ResolveAsync("/repo", 1, CancellationToken.None);

        (await act.Should().ThrowAsync<InvalidOperationException>())
            .WithMessage("*gh: not authenticated*");
    }
}
