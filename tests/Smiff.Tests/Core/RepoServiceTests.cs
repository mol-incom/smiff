using FluentAssertions;
using Smiff.Core;
using Smiff.Tests.TestHelpers;

namespace Smiff.Tests.Core;

public class RepoServiceTests
{
    [Fact]
    public void Discover_FromSubdirectory_FindsRepoRoot()
    {
        using var repo = new TempGitRepo();
        repo.Commit("init", new() { ["a.txt"] = "hi" });
        Directory.CreateDirectory(Path.Combine(repo.Path, "sub"));

        var found = RepoService.Discover(Path.Combine(repo.Path, "sub"));
        found.Should().Be(repo.Path);
    }

    [Fact]
    public void Discover_OutsideRepo_ReturnsNull()
    {
        var tmp = Directory.CreateTempSubdirectory("not-a-repo-").FullName;
        try
        {
            RepoService.Discover(tmp).Should().BeNull();
        }
        finally { Directory.Delete(tmp, true); }
    }

    [Fact]
    public void ReadBlob_ReturnsContentAtRef()
    {
        using var repo = new TempGitRepo();
        var c1 = repo.Commit("v1", new() { ["a.txt"] = "first" });
        var c2 = repo.Commit("v2", new() { ["a.txt"] = "second" });

        var svc = new RepoService(repo.Path);

        svc.ReadBlob(c1.Sha, "a.txt").Should().Be("first");
        svc.ReadBlob(c2.Sha, "a.txt").Should().Be("second");
    }

    [Fact]
    public void ReadBlob_UnknownPath_ReturnsNull()
    {
        using var repo = new TempGitRepo();
        var c = repo.Commit("init", new() { ["a.txt"] = "x" });
        var svc = new RepoService(repo.Path);

        svc.ReadBlob(c.Sha, "missing.txt").Should().BeNull();
    }

    [Fact]
    public void ResolveRef_ResolvesShaAndBranch()
    {
        using var repo = new TempGitRepo();
        var c = repo.Commit("init", new() { ["a.txt"] = "x" });

        var svc = new RepoService(repo.Path);

        svc.ResolveRef(c.Sha).Should().Be(c.Sha);
        svc.ResolveRef("HEAD").Should().Be(c.Sha);
    }
}
