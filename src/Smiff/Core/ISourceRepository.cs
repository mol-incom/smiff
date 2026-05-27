namespace Smiff.Core;

/// <summary>
/// Read-only access to a review's file content, addressed by a ref (e.g. a
/// commit SHA) and a repo-relative path. Abstracts away whether the content
/// comes from a real git repository or another store, so the render path can
/// run with git out of the loop.
/// </summary>
public interface ISourceRepository
{
    /// <summary>
    /// Full text of <paramref name="path"/> as it exists at
    /// <paramref name="ref"/>, or null if the file is absent at that ref.
    /// </summary>
    string? ReadFile(string @ref, string path);
}
