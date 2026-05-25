using System.Text.Json;
using Smiff.Core;

namespace Smiff.Adapters;

public sealed class GitHubPrAdapter
{
    private static readonly IReadOnlyList<string> JsonFields = new[]
    {
        "number", "title", "author", "baseRefOid", "headRefOid", "body"
    };

    private readonly IProcessRunner _runner;

    public GitHubPrAdapter(IProcessRunner runner) => _runner = runner;

    public async Task<ReviewSubject> ResolveAsync(
        string repoPath, int prNumber, CancellationToken ct)
    {
        var args = new List<string> { "pr", "view", prNumber.ToString(), "--json",
            string.Join(",", JsonFields) };
        Console.Error.WriteLine($"[gh] cwd={repoPath} args=`gh {string.Join(" ", args)}`");
        var result = await _runner.RunAsync("gh", args, repoPath, ct);
        if (result.ExitCode != 0)
            throw new InvalidOperationException(
                $"`gh pr view {prNumber}` (cwd={repoPath}) failed with exit {result.ExitCode}: " +
                $"{result.Stderr.Trim()}");

        using var doc = JsonDocument.Parse(result.Stdout);
        var root = doc.RootElement;

        var meta = new SourceMetadata(
            Kind: SourceKind.GitHubPr,
            Title: root.GetProperty("title").GetString() ?? "",
            Author: root.GetProperty("author").GetProperty("login").GetString() ?? "",
            PrNumber: root.GetProperty("number").GetInt32(),
            Body: root.TryGetProperty("body", out var b) ? b.GetString() : null);

        return new ReviewSubject(
            RepoPath: repoPath,
            LeftRef: root.GetProperty("baseRefOid").GetString()!,
            RightRef: root.GetProperty("headRefOid").GetString()!,
            Source: meta);
    }
}
