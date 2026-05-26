using System.Net;
using System.Net.Sockets;
using Smiff.Adapters;

namespace Smiff.Cli;

public enum LlmProvider { Anthropic, OpenAi, ClaudeCli, GitHubModels }

public sealed record LlmProviderConfig(LlmProvider Provider, string Model, string? ApiKey);

public static class CliShared
{
    public static async Task<bool> CheckGhAuthAsync(IProcessRunner runner, string cwd)
    {
        var r = await runner.RunAsync("gh", new[] { "auth", "status" }, cwd, CancellationToken.None);
        if (r.ExitCode == 0) return true;
        Console.Error.WriteLine("gh not authenticated. Run `gh auth login`.");
        return false;
    }

    public static async Task<bool> CheckClaudeCliAsync(IProcessRunner runner, string cwd)
    {
        try
        {
            var r = await runner.RunAsync("claude", new[] { "--version" }, cwd, CancellationToken.None);
            return r.ExitCode == 0;
        }
        catch { return false; }
    }

    /// <summary>
    /// Resolves the LLM provider from SMIFF_LLM_PROVIDER + provider-specific env vars.
    /// Returns null if env is missing/invalid (and prints to stderr).
    /// If <paramref name="required"/> is false and no provider env is set at all,
    /// returns null silently — caller can register a stub client.
    /// </summary>
    public static async Task<LlmProviderConfig?> ResolveLlmProviderAsync(
        IProcessRunner runner, string cwd, bool required)
    {
        var raw = Environment.GetEnvironmentVariable("SMIFF_LLM_PROVIDER");
        if (string.IsNullOrEmpty(raw) && !required) return null;

        var providerStr = (raw ?? "anthropic").Trim().ToLowerInvariant();
        LlmProvider provider;
        string defaultModel;
        string? apiKey = null;
        switch (providerStr)
        {
            case "anthropic":
                apiKey = Environment.GetEnvironmentVariable("SMIFF_ANTHROPIC_API_KEY");
                if (string.IsNullOrWhiteSpace(apiKey))
                {
                    Console.Error.WriteLine("SMIFF_ANTHROPIC_API_KEY is not set.");
                    return null;
                }
                provider = LlmProvider.Anthropic;
                defaultModel = "claude-opus-4-7";
                break;
            case "openai":
                apiKey = Environment.GetEnvironmentVariable("SMIFF_OPENAI_API_KEY");
                if (string.IsNullOrWhiteSpace(apiKey))
                {
                    Console.Error.WriteLine("SMIFF_OPENAI_API_KEY is not set.");
                    return null;
                }
                provider = LlmProvider.OpenAi;
                defaultModel = "gpt-5";
                break;
            case "github-models":
                apiKey = Environment.GetEnvironmentVariable("SMIFF_GITHUB_TOKEN");
                if (string.IsNullOrWhiteSpace(apiKey))
                {
                    Console.Error.WriteLine("SMIFF_GITHUB_TOKEN is not set.");
                    return null;
                }
                provider = LlmProvider.GitHubModels;
                defaultModel = "gpt-5.5";
                break;
            case "claude-cli":
                if (!await CheckClaudeCliAsync(runner, cwd))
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
                    $"unknown SMIFF_LLM_PROVIDER '{providerStr}'. Valid: anthropic, openai, github-models, claude-cli.");
                return null;
        }

        var model = Environment.GetEnvironmentVariable("SMIFF_MODEL") ?? defaultModel;
        return new LlmProviderConfig(provider, model, apiKey);
    }

    public static int PickFreePort()
    {
        var l = new TcpListener(IPAddress.Loopback, 0);
        l.Start();
        var port = ((IPEndPoint)l.LocalEndpoint).Port;
        l.Stop();
        return port;
    }
}
