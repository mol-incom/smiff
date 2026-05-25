using Smiff.Adapters;
using Smiff.Api;
using Smiff.Core;
using Smiff.Llm;

namespace Smiff.Cli;

public static class RenderCommand
{
    public static async Task<int> RunAsync(string[] args)
    {
        if (args.Length != 1)
        {
            Console.Error.WriteLine("usage: smiff render <analysis-file>");
            return 1;
        }

        var filePath = args[0];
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
        var port = CliShared.PickFreePort();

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
            { Provider: LlmProvider.OpenAi } => new OpenAiClient(llm.Model),
            { Provider: LlmProvider.ClaudeCli } => new ClaudeCliClient(llm.Model),
            _ => new AnthropicApiClient(llm.Model),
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
