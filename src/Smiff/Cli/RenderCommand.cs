using Smiff.Adapters;
using Smiff.Api;
using Smiff.Core;
using Smiff.Llm;

namespace Smiff.Cli;

public static class RenderCommand
{
    public static async Task<int> RunAsync(string[] args)
    {
        if (!TryParseArgs(args, out var filePath, out var requestedPort))
        {
            Console.Error.WriteLine("usage: smiff render <analysis-file> [--port <N>]");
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

        if (!Directory.Exists(Path.Combine(file.Subject.RepoPath, ".git")))
        {
            Console.Error.WriteLine(
                $"repo path from analysis file not found: {file.Subject.RepoPath}");
            return 1;
        }

        var runner = new ProcessRunner();
        var llm = await CliShared.ResolveLlmProviderAsync(runner, file.Subject.RepoPath, required: false);
        var port = requestedPort ?? CliShared.PickFreePort();

        var session = AnalysisFileIo.ToSession(file);

        var builder = WebApplication.CreateBuilder(new WebApplicationOptions());
        builder.WebHost.UseUrls($"http://127.0.0.1:{port}");

        builder.Services.AddRazorComponents().AddInteractiveServerComponents();
        builder.Services.AddSingleton<SessionStore>(_ =>
        {
            var store = new SessionStore();
            store.Set(session);
            return store;
        });
        builder.Services.AddSingleton(_ => new RepoService(file.Subject.RepoPath));
        builder.Services.AddSingleton<DiffProvider>();
        builder.Services.AddSingleton<AnnotationService>();
        builder.Services.AddSingleton<ILlmClient>(_ => llm switch
        {
            null => new UnavailableLlmClient(),
            { Provider: LlmProvider.OpenAi } => new OpenAiClient(
                llm.Model,
                Environment.GetEnvironmentVariable("SMIFF_OPENAI_API_KEY")!),
            { Provider: LlmProvider.ClaudeCli } => new ClaudeCliClient(llm.Model),
            _ => new AnthropicApiClient(
                llm.Model,
                Environment.GetEnvironmentVariable("SMIFF_ANTHROPIC_API_KEY")!),
        });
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

    private static bool TryParseArgs(string[] args, out string filePath, out int? port)
    {
        filePath = "";
        port = null;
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
