using Smiff.Adapters;
using Smiff.Core;
using Smiff.Llm;

namespace Smiff.Cli;

public static class AnalyzeCommand
{
    public static async Task<int> RunAsync(string[] args)
    {
        if (args.Length != 1 || !int.TryParse(args[0], out var prNumber))
        {
            Console.Error.WriteLine("usage: smiff analyze <pr-number>");
            return 1;
        }

        var cwdRepo = RepoService.Discover(Environment.CurrentDirectory);
        if (cwdRepo is null)
        {
            Console.Error.WriteLine(
                $"not inside a git repo (looked from {Environment.CurrentDirectory}). " +
                "Note: `dotnet run --project …` resets cwd to the project — invoke the " +
                "compiled DLL directly (`dotnet path/to/Smiff.dll analyze …`) instead.");
            return 1;
        }
        Console.Error.WriteLine($"[smiff] cwd={Environment.CurrentDirectory}");
        Console.Error.WriteLine($"[smiff] repo root={cwdRepo}");

        var runner = new ProcessRunner();
        if (!await CliShared.CheckGhAuthAsync(runner, cwdRepo)) return 1;

        var llm = await CliShared.ResolveLlmProviderAsync(runner, cwdRepo, required: true);
        if (llm is null) return 1;

        var adapter = new GitHubPrAdapter(runner);
        var subject = await adapter.ResolveAsync(cwdRepo, prNumber, CancellationToken.None);

        using (var probe = new RepoService(cwdRepo))
        {
            if (probe.ResolveRef(subject.LeftRef) is null
                || probe.ResolveRef(subject.RightRef) is null)
            {
                Console.Error.WriteLine("Fetching missing PR refs…");
                var fetch = await runner.RunAsync("git",
                    new[] { "fetch", "origin", subject.LeftRef, subject.RightRef },
                    cwdRepo, CancellationToken.None);
                if (fetch.ExitCode != 0)
                {
                    Console.Error.WriteLine($"git fetch failed: {fetch.Stderr}");
                    return 1;
                }
            }
        }

        var session = Session.FromSubject(subject);
        var log = new ConsoleAnalyzerLog();
        using var repo = new RepoService(cwdRepo);
        var diffProvider = new DiffProvider(repo);

        var diffText = diffProvider.UnifiedDiff(session.LeftRef, session.RightRef);
        var files = diffProvider.ChangedPaths(session.LeftRef, session.RightRef)
            .ToDictionary(p => p, p => repo.ReadBlob(session.RightRef, p) ?? "");

        ILlmClient llmClient = llm.Provider switch
        {
            LlmProvider.OpenAi => new OpenAiClient(
                llm.Model,
                Environment.GetEnvironmentVariable("SMIFF_OPENAI_API_KEY")!),
            LlmProvider.ClaudeCli => new ClaudeCliClient(llm.Model),
            _ => new AnthropicApiClient(
                llm.Model,
                Environment.GetEnvironmentVariable("SMIFF_ANTHROPIC_API_KEY")!),
        };

        var analyzer = new Analyzer(llmClient, log);
        await analyzer.RunAsync(session, diffText, files);

        if (session.Analysis.Status == AnalysisStatus.Failed)
        {
            Console.Error.WriteLine($"Analysis failed: {session.Analysis.Error}");
            return 2;
        }

        var outFile = AnalysisFileIo.DefaultFilename(prNumber, DateTimeOffset.Now);
        await AnalysisFileIo.SaveAsync(outFile, AnalysisFileIo.FromSession(session));
        Console.WriteLine($"Wrote {outFile}");
        Console.WriteLine($"Render with: smiff render {outFile}");
        return 0;
    }
}

internal sealed class ConsoleAnalyzerLog : IAnalyzerLog
{
    public void Info(string msg) => Console.WriteLine($"INFO {msg}");
    public void Warn(string msg) => Console.WriteLine($"WARN {msg}");
}
