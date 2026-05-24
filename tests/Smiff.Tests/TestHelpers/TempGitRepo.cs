using LibGit2Sharp;

namespace Smiff.Tests.TestHelpers;

public sealed class TempGitRepo : IDisposable
{
    public string Path { get; }
    public Repository Repo { get; }
    private static readonly Signature Sig =
        new("test", "test@test", DateTimeOffset.UtcNow);

    public TempGitRepo()
    {
        var tempPath = Directory.CreateTempSubdirectory("smiff-test-").FullName;
        Repository.Init(tempPath);
        // After init, get the canonical path via LibGit2Sharp's Discover to ensure
        // consistent path normalization (handles macOS /private symlink)
        var discovered = Repository.Discover(tempPath);
        var dotGit = discovered!.TrimEnd(System.IO.Path.DirectorySeparatorChar, System.IO.Path.AltDirectorySeparatorChar);
        Path = System.IO.Path.GetDirectoryName(dotGit)!;
        Repo = new Repository(Path);
    }

    public Commit Commit(string message, Dictionary<string, string?> files)
    {
        foreach (var (relPath, content) in files)
        {
            var full = System.IO.Path.Combine(Path, relPath);
            if (content is null)
            {
                if (File.Exists(full)) File.Delete(full);
                continue;
            }
            Directory.CreateDirectory(System.IO.Path.GetDirectoryName(full)!);
            File.WriteAllText(full, content);
        }
        Commands.Stage(Repo, "*");
        return Repo.Commit(message, Sig, Sig);
    }

    public void Dispose()
    {
        Repo.Dispose();
        try { Directory.Delete(Path, recursive: true); } catch { /* best effort */ }
    }
}
