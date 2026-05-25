namespace Smiff.Llm;

public sealed record ChatTurn(string Role, string Content);

public interface ILlmClient
{
    Task<string> CompleteAsync(
        string systemPrompt,
        string userPrompt,
        int maxTokens,
        CancellationToken ct);

    IAsyncEnumerable<string> StreamAsync(
        string systemPrompt,
        IReadOnlyList<ChatTurn> messages,
        int maxTokens,
        CancellationToken ct);
}
