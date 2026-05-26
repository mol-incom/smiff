using System.ClientModel;
using OpenAI;
using OpenAI.Chat;

namespace Smiff.Llm;

public sealed class OpenAiClient : ILlmClient
{
    private readonly ChatClient _chat;

    public OpenAiClient(string model, string apiKey, Uri? endpoint = null)
    {
        var credential = new ApiKeyCredential(apiKey);
        if (endpoint is null)
        {
            _chat = new ChatClient(model, credential);
        }
        else
        {
#pragma warning disable OPENAI001 // OpenAIClientOptions.Endpoint is experimental
            var options = new OpenAIClientOptions { Endpoint = endpoint };
#pragma warning restore OPENAI001
            _chat = new ChatClient(model, credential, options);
        }
    }

    public async Task<string> CompleteAsync(
        string systemPrompt, string userPrompt, int maxTokens, CancellationToken ct)
    {
        var messages = new List<ChatMessage>
        {
            new SystemChatMessage(systemPrompt),
            new UserChatMessage(userPrompt),
        };
        var options = new ChatCompletionOptions { MaxOutputTokenCount = maxTokens };
        ClientResult<ChatCompletion> result = await _chat.CompleteChatAsync(messages, options, ct);
        return ExtractText(result.Value);
    }

    public async IAsyncEnumerable<string> StreamAsync(
        string systemPrompt,
        IReadOnlyList<ChatTurn> messages,
        int maxTokens,
        [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken ct)
    {
        var chatMessages = new List<ChatMessage> { new SystemChatMessage(systemPrompt) };
        foreach (var m in messages)
        {
            chatMessages.Add(m.Role == "user"
                ? new UserChatMessage(m.Content)
                : new AssistantChatMessage(m.Content));
        }
        var options = new ChatCompletionOptions { MaxOutputTokenCount = maxTokens };

        await foreach (var update in _chat.CompleteChatStreamingAsync(chatMessages, options, ct))
        {
            foreach (var part in update.ContentUpdate)
            {
                if (!string.IsNullOrEmpty(part.Text))
                    yield return part.Text;
            }
        }
    }

    private static string ExtractText(ChatCompletion completion)
    {
        var sb = new System.Text.StringBuilder();
        foreach (var part in completion.Content)
            sb.Append(part.Text);
        return sb.ToString();
    }
}
