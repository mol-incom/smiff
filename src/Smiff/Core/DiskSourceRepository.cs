namespace Smiff.Core;

/// <summary>
/// File content from a plain directory laid out as <c>&lt;root&gt;/&lt;ref&gt;/&lt;path&gt;</c>.
/// No git involved, so render can run against a snapshot of files. Refuses any
/// resolved path that escapes <c>root</c>.
/// </summary>
public sealed class DiskSourceRepository : ISourceRepository
{
    private readonly string _root;

    public DiskSourceRepository(string root) => _root = Path.GetFullPath(root);

    public string? ReadFile(string @ref, string path)
    {
        if (string.IsNullOrEmpty(@ref) || string.IsNullOrEmpty(path)) return null;

        var combined = Path.GetFullPath(Path.Combine(_root, @ref, path));
        // Refuse anything that resolves outside the root (e.g. via "..").
        if (combined != _root
            && !combined.StartsWith(_root + Path.DirectorySeparatorChar, StringComparison.Ordinal))
            return null;

        return File.Exists(combined) ? File.ReadAllText(combined) : null;
    }
}
