using System.Runtime.CompilerServices;
using Smiff.Llm;

namespace Smiff.Core;

public sealed class ChatService
{
    private const int MaxTokens = 2048;
    private readonly ILlmClient _llm;
    private readonly IAnalyzerLog _log;

    public ChatService(ILlmClient llm, IAnalyzerLog log) { _llm = llm; _log = log; }

    public async IAsyncEnumerable<string> StreamAsync(
        string systemContext,
        IReadOnlyList<ThreadMessage> threadHistory,
        [EnumeratorCancellation] CancellationToken ct)
    {
        var turns = threadHistory
            .Select(m => new ChatTurn(
                m.Role == MessageRole.User ? "user" : "assistant",
                m.Content))
            .ToList();

        var historySummary = string.Join(", ", turns.Select(t => $"{t.Role}={t.Content.Length}c"));
        _log.Info($"Chat LLM call: system={systemContext.Length} chars, history=[{historySummary}]");

        await foreach (var chunk in _llm.StreamAsync(systemContext, turns, MaxTokens, ct))
            yield return chunk;
    }
}
