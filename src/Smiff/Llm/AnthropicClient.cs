using Anthropic;
using Anthropic.Models.Messages;

namespace Smiff.Llm;

public sealed class AnthropicClient : IAnthropicClient
{
    private readonly Anthropic.AnthropicClient _sdk;
    private readonly string _model;

    public AnthropicClient(string model)
    {
        _model = model;
        _sdk = new Anthropic.AnthropicClient();  // reads ANTHROPIC_API_KEY from env
    }

    public async Task<string> CompleteAsync(
        string systemPrompt, string userPrompt, int maxTokens, CancellationToken ct)
    {
        var parameters = new MessageCreateParams
        {
            Model = _model,
            MaxTokens = maxTokens,
            System = systemPrompt,
            Messages =
            [
                new MessageParam { Role = Role.User, Content = userPrompt },
            ],
        };
        var message = await _sdk.Messages.Create(parameters, cancellationToken: ct);
        return ExtractText(message);
    }

    public async IAsyncEnumerable<string> StreamAsync(
        string systemPrompt,
        IReadOnlyList<ChatTurn> messages,
        int maxTokens,
        [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken ct)
    {
        var parameters = new MessageCreateParams
        {
            Model = _model,
            MaxTokens = maxTokens,
            System = systemPrompt,
            Messages = messages.Select(m => new MessageParam
            {
                Role = m.Role == "user" ? Role.User : Role.Assistant,
                Content = m.Content,
            }).ToList(),
        };

        await foreach (var streamEvent in _sdk.Messages.CreateStreaming(parameters, cancellationToken: ct))
        {
            var delta = ExtractDelta(streamEvent);
            if (delta is not null)
                yield return delta;
        }
    }

    private static string ExtractText(Message message)
    {
        // message.Content is IReadOnlyList<ContentBlock>; each ContentBlock is a union type.
        // We use TryPickText to extract TextBlock instances and concatenate their text.
        var sb = new System.Text.StringBuilder();
        foreach (var block in message.Content)
        {
            if (block.TryPickText(out var textBlock))
                sb.Append(textBlock.Text);
        }
        return sb.ToString();
    }

    private static string? ExtractDelta(RawMessageStreamEvent streamEvent)
    {
        // We care only about content_block_delta events with a text_delta.
        if (!streamEvent.TryPickContentBlockDelta(out var deltaEvent))
            return null;

        if (!deltaEvent.Delta.TryPickText(out var textDelta))
            return null;

        return textDelta.Text;
    }
}
