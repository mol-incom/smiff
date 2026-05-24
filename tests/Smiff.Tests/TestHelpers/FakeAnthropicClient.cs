using Smiff.Llm;

namespace Smiff.Tests.TestHelpers;

public sealed class FakeAnthropicClient : IAnthropicClient
{
    public Queue<string> CompletionResponses { get; } = new();
    public Queue<string[]> StreamResponses { get; } = new();

    public List<(string System, string User)> CompleteCalls { get; } = new();
    public List<(string System, IReadOnlyList<ChatTurn> Messages)> StreamCalls { get; } = new();

    public Task<string> CompleteAsync(
        string systemPrompt, string userPrompt, int maxTokens, CancellationToken ct)
    {
        CompleteCalls.Add((systemPrompt, userPrompt));
        if (CompletionResponses.Count == 0)
            throw new InvalidOperationException("No canned completion response.");
        return Task.FromResult(CompletionResponses.Dequeue());
    }

    public async IAsyncEnumerable<string> StreamAsync(
        string systemPrompt,
        IReadOnlyList<ChatTurn> messages,
        int maxTokens,
        [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken ct)
    {
        StreamCalls.Add((systemPrompt, messages));
        if (StreamResponses.Count == 0)
            throw new InvalidOperationException("No canned stream response.");
        foreach (var chunk in StreamResponses.Dequeue())
        {
            ct.ThrowIfCancellationRequested();
            yield return chunk;
            await Task.Yield();
        }
    }
}
