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
    /// Walks upward from <paramref name="startPath"/> looking for a .git
    /// directory. Returns the discovered repo root, or null.
    /// </summary>
    public static string? Discover(string startPath)
    {
        var found = Repository.Discover(startPath);
        if (found is null) return null;
        // Repository.Discover returns the path to the .git directory (with
        // trailing slash). Normalise to the working directory root.
        var dotGit = found.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        var repoRoot = Path.GetDirectoryName(dotGit);
        // Normalize the path to handle macOS /private symlink resolution
        return Path.GetFullPath(repoRoot!);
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
