using LibGit2Sharp;

namespace Smiff.Core;

public sealed class RepoService : IDisposable
{
    private readonly Repository _repo;

    public string RepoPath { get; }

    public RepoService(string repoPath)
    {
        RepoPath = Path.GetFullPath(repoPath);
        _repo = new Repository(RepoPath);
    }

    /// <summary>
    /// Walks upward from <paramref name="startPath"/> to find the working
    /// directory of the enclosing git repository. Handles worktrees
    /// (where the gitdir is inside the main repo's .git/worktrees/X)
    /// by asking libgit2 for the working directory directly.
    /// Returns null for bare repos or when no repo is found.
    /// </summary>
    public static string? Discover(string startPath)
    {
        var found = Repository.Discover(startPath);
        if (found is null) return null;
        using var repo = new Repository(found);
        var workdir = repo.Info.WorkingDirectory;
        if (workdir is null) return null;
        return Path.GetFullPath(workdir.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar));
    }

    public string? ResolveRef(string refOrSha)
    {
        var obj = _repo.Lookup(refOrSha);
        return obj is Commit c ? c.Sha : null;
    }

    public string? ReadBlob(string sha, string path)
    {
        if (_repo.Lookup(sha) is not Commit commit) return null;
        var entry = commit[path];
        if (entry?.Target is not Blob blob) return null;
        return blob.GetContentText();
    }

    internal Repository UnderlyingRepo => _repo;  // for DiffProvider

    public void Dispose() => _repo.Dispose();
}
