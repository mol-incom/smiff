using System.Runtime.CompilerServices;
using Smiff.Llm;

namespace Smiff.Core;

public sealed class ChatService
{
    private const int MaxTokens = 2048;
    private readonly IAnthropicClient _llm;

    public ChatService(IAnthropicClient llm) => _llm = llm;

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

        await foreach (var chunk in _llm.StreamAsync(systemContext, turns, MaxTokens, ct))
            yield return chunk;
    }
}
