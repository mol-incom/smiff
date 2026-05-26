using System.Runtime.CompilerServices;
using Azure;
using Azure.AI.Inference;

namespace Smiff.Llm;

public sealed class GitHubModelsClient : ILlmClient
{
    private static readonly Uri Endpoint = new("https://models.inference.ai.azure.com");

    private readonly ChatCompletionsClient _client;
    private readonly string _model;

    public GitHubModelsClient(string model, string token)
    {
        _model = model;
        _client = new ChatCompletionsClient(Endpoint, new AzureKeyCredential(token));
    }

    public async Task<string> CompleteAsync(
        string systemPrompt, string userPrompt, int maxTokens, CancellationToken ct)
    {
        var options = new ChatCompletionsOptions
        {
            Model = _model,
            MaxTokens = maxTokens,
        };
        options.Messages.Add(new ChatRequestSystemMessage(systemPrompt));
        options.Messages.Add(new ChatRequestUserMessage(userPrompt));

        try
        {
            Response<ChatCompletions> response = await _client.CompleteAsync(options, ct);
            return response.Value.Content ?? string.Empty;
        }
        catch (RequestFailedException ex) when (ex.Status == 429)
        {
            throw new LlmRateLimitException(ex.Message, ParseRetryAfter(ex), ex);
        }
    }

    public async IAsyncEnumerable<string> StreamAsync(
        string systemPrompt,
        IReadOnlyList<ChatTurn> messages,
        int maxTokens,
        [EnumeratorCancellation] CancellationToken ct)
    {
        var options = new ChatCompletionsOptions
        {
            Model = _model,
            MaxTokens = maxTokens,
        };
        options.Messages.Add(new ChatRequestSystemMessage(systemPrompt));
        foreach (var m in messages)
        {
            options.Messages.Add(m.Role == "user"
                ? new ChatRequestUserMessage(m.Content)
                : new ChatRequestAssistantMessage(m.Content));
        }

        StreamingResponse<StreamingChatCompletionsUpdate> stream;
        try
        {
            stream = await _client.CompleteStreamingAsync(options, ct);
        }
        catch (RequestFailedException ex) when (ex.Status == 429)
        {
            throw new LlmRateLimitException(ex.Message, ParseRetryAfter(ex), ex);
        }

        await foreach (var update in stream.WithCancellation(ct))
        {
            if (!string.IsNullOrEmpty(update.ContentUpdate))
                yield return update.ContentUpdate;
        }
    }

    private static TimeSpan? ParseRetryAfter(RequestFailedException ex)
    {
        // RFC 7231: Retry-After is either delta-seconds or HTTP-date.
        var response = ex.GetRawResponse();
        if (response is null) return null;
        if (!response.Headers.TryGetValue("Retry-After", out var raw) || string.IsNullOrEmpty(raw))
            return null;
        if (int.TryParse(raw, out var secs)) return TimeSpan.FromSeconds(secs);
        if (DateTimeOffset.TryParse(raw, out var when))
        {
            var delta = when - DateTimeOffset.UtcNow;
            return delta.Ticks > 0 ? delta : TimeSpan.Zero;
        }
        return null;
    }
}
