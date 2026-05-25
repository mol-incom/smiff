using System.Net;
using System.Net.Sockets;
using Smiff.Adapters;
using Smiff.Core;
using Smiff.Llm;

namespace Smiff.Cli;

public enum LlmProvider { Anthropic, OpenAi, ClaudeCli }

public sealed record CliPrep(int Port, ReviewSubject Subject, LlmProvider Provider, string Model);

public static class CliRunner
{
    public static async Task<CliPrep?> PrepareAsync(string[] args)
    {
        if (args.Length != 1 || !int.TryParse(args[0], out var prNumber))
        {
            Console.Error.WriteLine("usage: smiff <pr-number>");
            return null;
        }

        var cwdRepo = RepoService.Discover(Environment.CurrentDirectory);
        if (cwdRepo is null)
        {
            Console.Error.WriteLine("not inside a git repo.");
            return null;
        }

        var runner = new ProcessRunner();
        var ghAuth = await runner.RunAsync("gh", new[] { "auth", "status" },
                          cwdRepo, CancellationToken.None);
        if (ghAuth.ExitCode != 0)
        {
            Console.Error.WriteLine("gh not authenticated. Run `gh auth login`.");
            return null;
        }

        var providerStr = (Environment.GetEnvironmentVariable("SMIFF_LLM_PROVIDER") ?? "anthropic")
            .Trim().ToLowerInvariant();

        LlmProvider provider;
        string defaultModel;
        switch (providerStr)
        {
            case "anthropic":
                if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("ANTHROPIC_API_KEY")))
                {
                    Console.Error.WriteLine("ANTHROPIC_API_KEY is not set.");
                    return null;
                }
                provider = LlmProvider.Anthropic;
                defaultModel = "claude-opus-4-7";
                break;
            case "openai":
                if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("OPENAI_API_KEY")))
                {
                    Console.Error.WriteLine("OPENAI_API_KEY is not set.");
                    return null;
                }
                provider = LlmProvider.OpenAi;
                defaultModel = "gpt-5";
                break;
            case "claude-cli":
                if (!await IsClaudeCliAvailable(runner, cwdRepo))
                {
                    Console.Error.WriteLine(
                        "`claude` CLI not found on PATH. Install Claude Code and run `claude /login`.");
                    return null;
                }
                provider = LlmProvider.ClaudeCli;
                defaultModel = "claude-opus-4-7";
                break;
            default:
                Console.Error.WriteLine(
                    $"unknown SMIFF_LLM_PROVIDER '{providerStr}'. Valid: anthropic, openai, claude-cli.");
                return null;
        }

        var model = Environment.GetEnvironmentVariable("SMIFF_MODEL") ?? defaultModel;

        var adapter = new GitHubPrAdapter(runner);
        var subject = await adapter.ResolveAsync(cwdRepo, prNumber, CancellationToken.None);

        // Ensure both refs are present locally; fall back to git fetch.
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
                    return null;
                }
            }
        }

        return new CliPrep(PickFreePort(), subject, provider, model);
    }

    private static async Task<bool> IsClaudeCliAvailable(ProcessRunner runner, string cwd)
    {
        try
        {
            var r = await runner.RunAsync("claude", new[] { "--version" }, cwd, CancellationToken.None);
            return r.ExitCode == 0;
        }
        catch { return false; }
    }

    private static int PickFreePort()
    {
        var l = new TcpListener(IPAddress.Loopback, 0);
        l.Start();
        var port = ((IPEndPoint)l.LocalEndpoint).Port;
        l.Stop();
        return port;
    }
}
