using Smiff.Adapters;
using Smiff.Api;
using Smiff.Core;
using Smiff.Llm;

namespace Smiff.Cli;

public static class RenderCommand
{
    public static async Task<int> RunAsync(string[] args)
    {
        if (!TryParseArgs(args, out var filePath, out var requestedPort, out var sourceDir))
        {
            Console.Error.WriteLine("usage: smiff render <analysis-file> [--port <N>] [--source-dir <dir>]");
            return 1;
        }

        if (!File.Exists(filePath))
        {
            Console.Error.WriteLine($"file not found: {filePath}");
            return 1;
        }

        AnalysisFile file;
        try { file = await AnalysisFileIo.LoadAsync(filePath); }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"failed to load {filePath}: {ex.Message}");
            return 1;
        }

        // Choose where blob content comes from. Default is the real git repo
        // recorded in the analysis file; --source-dir reads plain files instead
        // (git out of the loop), so the repo need not exist on this machine.
        Func<ISourceRepository> makeSource;
        string llmCwd;
        if (sourceDir is not null)
        {
            if (!Directory.Exists(sourceDir))
            {
                Console.Error.WriteLine($"--source-dir not found: {sourceDir}");
                return 1;
            }
            var fullSourceDir = Path.GetFullPath(sourceDir);
            makeSource = () => new DiskSourceRepository(fullSourceDir);
            llmCwd = fullSourceDir;
        }
        else
        {
            if (!Directory.Exists(Path.Combine(file.Subject.RepoPath, ".git")))
            {
                Console.Error.WriteLine(
                    $"repo path from analysis file not found: {file.Subject.RepoPath}");
                return 1;
            }
            makeSource = () => new GitSourceRepository(file.Subject.RepoPath);
            llmCwd = file.Subject.RepoPath;
        }

        var runner = new ProcessRunner();
        var llm = await CliShared.ResolveLlmProviderAsync(runner, llmCwd, required: false);
        var port = requestedPort ?? CliShared.PickFreePort();

        var session = AnalysisFileIo.ToSession(file);

        var builder = WebApplication.CreateBuilder(new WebApplicationOptions());
        builder.WebHost.UseUrls($"http://127.0.0.1:{port}");
        // CreateBuilder only wires up the static web assets manifest in the
        // Development environment. We ship as a compiled DLL that runs in
        // Production, so load it explicitly — otherwise blazor.web.js,
        // site.css and monaco-interop.js all 404.
        builder.WebHost.UseStaticWebAssets();

        builder.Services.AddRazorComponents().AddInteractiveServerComponents();
        builder.Services.AddSingleton<SessionStore>(_ =>
        {
            var store = new SessionStore();
            store.Set(session);
            return store;
        });
        builder.Services.AddSingleton<ISourceRepository>(_ => makeSource());
        builder.Services.AddSingleton<AnnotationService>();
        builder.Services.AddSingleton<ILlmClient>(_ => llm is null
            ? new UnavailableLlmClient()
            : LlmClientFactory.Create(llm));
        builder.Services.AddSingleton<IAnalyzerLog, ConsoleAnalyzerLog>();
        builder.Services.AddSingleton<ChatService>();

        var app = builder.Build();
        app.UseStaticFiles();
        app.UseAntiforgery();
        app.MapRazorComponents<Smiff.Web.App>().AddInteractiveServerRenderMode();
        BlobEndpoint.Map(app);

        app.Lifetime.ApplicationStarted.Register(() =>
        {
            Console.WriteLine($"Open: http://localhost:{port}");
            if (llm is null)
                Console.WriteLine("(no LLM provider configured — chat will be unavailable)");
        });

        await app.RunAsync();
        return 0;
    }

    internal static bool TryParseArgs(string[] args, out string filePath, out int? port, out string? sourceDir)
    {
        filePath = "";
        port = null;
        sourceDir = null;
        string? path = null;
        for (var i = 0; i < args.Length; i++)
        {
            if (args[i] == "--port")
            {
                if (i + 1 >= args.Length || !int.TryParse(args[i + 1], out var p) || p < 1 || p > 65535)
                {
                    Console.Error.WriteLine("--port requires a valid TCP port (1-65535).");
                    return false;
                }
                port = p;
                i++;
            }
            else if (args[i] == "--source-dir")
            {
                if (i + 1 >= args.Length)
                {
                    Console.Error.WriteLine("--source-dir requires a directory path.");
                    return false;
                }
                sourceDir = args[i + 1];
                i++;
            }
            else if (path is null)
            {
                path = args[i];
            }
            else
            {
                Console.Error.WriteLine($"unexpected argument: {args[i]}");
                return false;
            }
        }
        if (path is null) return false;
        filePath = path;
        return true;
    }
}

internal sealed class UnavailableLlmClient : ILlmClient
{
    public Task<string> CompleteAsync(string systemPrompt, string userPrompt, int maxTokens, CancellationToken ct) =>
        throw new InvalidOperationException(
            "No LLM provider configured. Set SMIFF_LLM_PROVIDER (and provider-specific env) to enable chat.");

    public IAsyncEnumerable<string> StreamAsync(
        string systemPrompt, IReadOnlyList<ChatTurn> messages, int maxTokens,
        CancellationToken ct) =>
        throw new InvalidOperationException(
            "No LLM provider configured. Set SMIFF_LLM_PROVIDER (and provider-specific env) to enable chat.");
}
