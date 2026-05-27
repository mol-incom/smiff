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
    /// <remarks>
    /// Implementations are the sole guard against path traversal: a
    /// <paramref name="ref"/> or <paramref name="path"/> that would resolve
    /// outside the implementation's own store MUST yield null, never content
    /// from elsewhere. Callers (e.g. the blob endpoint) do not pre-validate.
    /// </remarks>
    string? ReadFile(string @ref, string path);
}
