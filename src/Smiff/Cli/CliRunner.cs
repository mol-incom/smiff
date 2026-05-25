using System.Net;
using System.Net.Sockets;
using Smiff.Adapters;
using Smiff.Core;
using Smiff.Llm;

namespace Smiff.Cli;

public static class CliRunner
{
    public static async Task<(int Port, ReviewSubject Subject, string Model)?> PrepareAsync(string[] args)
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

        if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("ANTHROPIC_API_KEY")))
        {
            Console.Error.WriteLine("ANTHROPIC_API_KEY is not set.");
            return null;
        }

        var model = Environment.GetEnvironmentVariable("SMIFF_MODEL") ?? "claude-opus-4-7";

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

        return (PickFreePort(), subject, model);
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
