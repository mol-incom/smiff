using Smiff.Adapters;
using Smiff.Api;
using Smiff.Cli;
using Smiff.Core;
using Smiff.Llm;

var prep = await CliRunner.PrepareAsync(args);
if (prep is null) return 1;
var (port, subject, provider, model) = prep;

var builder = WebApplication.CreateBuilder(new WebApplicationOptions { Args = args });
builder.WebHost.UseUrls($"http://127.0.0.1:{port}");

builder.Services.AddRazorComponents().AddInteractiveServerComponents();
builder.Services.AddSingleton<SessionStore>(_ =>
{
    var store = new SessionStore();
    store.Set(Session.FromSubject(subject));
    return store;
});
builder.Services.AddSingleton(_ => new RepoService(subject.RepoPath));
builder.Services.AddSingleton<DiffProvider>();
builder.Services.AddSingleton<AnnotationService>();
builder.Services.AddSingleton<ILlmClient>(_ => provider switch
{
    LlmProvider.OpenAi => new OpenAiClient(model),
    LlmProvider.ClaudeCli => new ClaudeCliClient(model),
    _ => new AnthropicApiClient(model),
});
builder.Services.AddSingleton<ChatService>();
builder.Services.AddSingleton<IAnalyzerLog, ConsoleAnalyzerLog>();
builder.Services.AddSingleton<Analyzer>();

var app = builder.Build();
app.UseStaticFiles();
app.UseAntiforgery();
app.MapRazorComponents<Smiff.Web.App>().AddInteractiveServerRenderMode();
BlobEndpoint.Map(app);

// Background analysis kickoff once the host has started.
app.Lifetime.ApplicationStarted.Register(() =>
{
    Console.WriteLine($"Open: http://localhost:{port}");
    _ = Task.Run(async () =>
    {
        try
        {
            var scope = app.Services.CreateScope();
            var sessions = scope.ServiceProvider.GetRequiredService<SessionStore>();
            var repo = scope.ServiceProvider.GetRequiredService<RepoService>();
            var diff = scope.ServiceProvider.GetRequiredService<DiffProvider>();
            var analyzer = scope.ServiceProvider.GetRequiredService<Analyzer>();

            var s = sessions.Current;
            var diffText = diff.UnifiedDiff(s.LeftRef, s.RightRef);
            var files = diff.ChangedPaths(s.LeftRef, s.RightRef)
                .ToDictionary(p => p, p => repo.ReadBlob(s.RightRef, p) ?? "");
            await analyzer.RunAsync(s, diffText, files);
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"Analyzer background task failed: {ex}");
            var sessions = app.Services.GetRequiredService<SessionStore>();
            sessions.Current.Analysis = new Analysis(
                AnalysisStatus.Failed, new(), $"Background task failed: {ex.Message}");
        }
    });
});

await app.RunAsync();
return 0;

sealed file class ConsoleAnalyzerLog : IAnalyzerLog
{
    public void Info(string msg) => Console.WriteLine($"INFO {msg}");
    public void Warn(string msg) => Console.WriteLine($"WARN {msg}");
}
