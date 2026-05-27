using FluentAssertions;
using Smiff.Core;
using Smiff.Tests.TestHelpers;

namespace Smiff.Tests.Core;

public class DiffProviderTests
{
    [Fact]
    public void Diff_BetweenTwoCommits_ContainsAddedAndRemovedLines()
    {
        using var repo = new TempGitRepo();
        var c1 = repo.Commit("v1", new() { ["a.txt"] = "alpha\nbeta\ngamma\n" });
        var c2 = repo.Commit("v2", new() { ["a.txt"] = "alpha\nDELTA\ngamma\n" });

        using var svc = new GitSourceRepository(repo.Path);
        var diff = new DiffProvider(svc);

        var patch = diff.UnifiedDiff(c1.Sha, c2.Sha);

        patch.Should().Contain("-beta");
        patch.Should().Contain("+DELTA");
        patch.Should().Contain("a.txt");
    }

    [Fact]
    public void Diff_NoChanges_ReturnsEmpty()
    {
        using var repo = new TempGitRepo();
        var c = repo.Commit("init", new() { ["a.txt"] = "x\n" });
        using var svc = new GitSourceRepository(repo.Path);
        var diff = new DiffProvider(svc);

        diff.UnifiedDiff(c.Sha, c.Sha).Should().BeEmpty();
    }

    [Fact]
    public void ChangedPaths_ListsModifiedAndAddedFiles()
    {
        using var repo = new TempGitRepo();
        var c1 = repo.Commit("v1", new() { ["a.txt"] = "x", ["b.txt"] = "y" });
        var c2 = repo.Commit("v2", new() { ["a.txt"] = "xx", ["c.txt"] = "z" });

        using var svc = new GitSourceRepository(repo.Path);
        var diff = new DiffProvider(svc);

        var paths = diff.ChangedPaths(c1.Sha, c2.Sha).ToHashSet();
        paths.Should().BeEquivalentTo(new[] { "a.txt", "c.txt" });
    }
}
