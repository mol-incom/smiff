using FluentAssertions;
using Smiff.Core;
using Smiff.Tests.TestHelpers;

namespace Smiff.Tests.Core;

public class GitSourceRepositoryTests
{
    [Fact]
    public void Discover_FromSubdirectory_FindsRepoRoot()
    {
        using var repo = new TempGitRepo();
        repo.Commit("init", new() { ["a.txt"] = "hi" });
        Directory.CreateDirectory(Path.Combine(repo.Path, "sub"));

        var found = GitSourceRepository.Discover(Path.Combine(repo.Path, "sub"));
        found.Should().Be(repo.Path);
    }

    [Fact]
    public void Discover_OutsideRepo_ReturnsNull()
    {
        var tmp = Directory.CreateTempSubdirectory("not-a-repo-").FullName;
        try
        {
            GitSourceRepository.Discover(tmp).Should().BeNull();
        }
        finally { Directory.Delete(tmp, true); }
    }

    [Fact]
    public void ReadFile_ReturnsContentAtRef()
    {
        using var repo = new TempGitRepo();
        var c1 = repo.Commit("v1", new() { ["a.txt"] = "first" });
        var c2 = repo.Commit("v2", new() { ["a.txt"] = "second" });

        using var svc = new GitSourceRepository(repo.Path);

        svc.ReadFile(c1.Sha, "a.txt").Should().Be("first");
        svc.ReadFile(c2.Sha, "a.txt").Should().Be("second");
    }

    [Fact]
    public void ReadFile_UnknownPath_ReturnsNull()
    {
        using var repo = new TempGitRepo();
        var c = repo.Commit("init", new() { ["a.txt"] = "x" });
        using var svc = new GitSourceRepository(repo.Path);

        svc.ReadFile(c.Sha, "missing.txt").Should().BeNull();
    }

    [Fact]
    public void ResolveRef_ResolvesShaAndBranch()
    {
        using var repo = new TempGitRepo();
        var c = repo.Commit("init", new() { ["a.txt"] = "x" });

        using var svc = new GitSourceRepository(repo.Path);

        svc.ResolveRef(c.Sha).Should().Be(c.Sha);
        svc.ResolveRef("HEAD").Should().Be(c.Sha);
    }
}
