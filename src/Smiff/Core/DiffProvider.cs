using LibGit2Sharp;

namespace Smiff.Core;

public sealed class DiffProvider
{
    private readonly GitSourceRepository _repo;

    public DiffProvider(GitSourceRepository repo) => _repo = repo;

    public string UnifiedDiff(string leftRef, string rightRef, int contextLines = 10)
    {
        var repo = _repo.UnderlyingRepo;
        var left = (Commit)repo.Lookup(leftRef);
        var right = (Commit)repo.Lookup(rightRef);

        var options = new CompareOptions { ContextLines = contextLines };
        var patch = repo.Diff.Compare<Patch>(left.Tree, right.Tree, options);
        return patch.Content;
    }

    public IEnumerable<string> ChangedPaths(string leftRef, string rightRef)
    {
        var repo = _repo.UnderlyingRepo;
        var left = (Commit)repo.Lookup(leftRef);
        var right = (Commit)repo.Lookup(rightRef);

        var tree = repo.Diff.Compare<TreeChanges>(left.Tree, right.Tree);
        foreach (var change in tree)
            yield return change.Path;
    }
}
