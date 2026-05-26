using Smiff.Cli;

namespace Smiff.Llm;

public static class LlmClientFactory
{
    public static ILlmClient Create(LlmProviderConfig cfg) => cfg.Provider switch
    {
        LlmProvider.Anthropic    => new AnthropicApiClient(cfg.Model, cfg.ApiKey!),
        LlmProvider.OpenAi       => new OpenAiClient(cfg.Model, cfg.ApiKey!),
        LlmProvider.GitHubModels => new GitHubModelsClient(cfg.Model, cfg.ApiKey!),
        LlmProvider.ClaudeCli    => new ClaudeCliClient(cfg.Model),
        _ => throw new InvalidOperationException($"unknown provider {cfg.Provider}"),
    };
}
