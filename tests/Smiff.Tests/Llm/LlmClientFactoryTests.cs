using Smiff.Cli;
using Smiff.Llm;

namespace Smiff.Tests.Llm;

public class LlmClientFactoryTests
{
    [Fact]
    public void Create_Anthropic_ReturnsAnthropicClient()
    {
        var cfg = new LlmProviderConfig(LlmProvider.Anthropic, "claude-opus-4-7", "dummy-key");
        var client = LlmClientFactory.Create(cfg);
        Assert.IsType<AnthropicApiClient>(client);
    }

    [Fact]
    public void Create_OpenAi_ReturnsOpenAiClient()
    {
        var cfg = new LlmProviderConfig(LlmProvider.OpenAi, "gpt-5", "dummy-key");
        var client = LlmClientFactory.Create(cfg);
        Assert.IsType<OpenAiClient>(client);
    }

    [Fact]
    public void Create_GitHubModels_ReturnsGitHubModelsClient()
    {
        var cfg = new LlmProviderConfig(LlmProvider.GitHubModels, "gpt-5.5", "dummy-token");
        var client = LlmClientFactory.Create(cfg);
        Assert.IsType<GitHubModelsClient>(client);
    }

    [Fact]
    public void Create_ClaudeCli_ReturnsClaudeCliClient_AndDoesNotRequireApiKey()
    {
        var cfg = new LlmProviderConfig(LlmProvider.ClaudeCli, "claude-opus-4-7", ApiKey: null);
        var client = LlmClientFactory.Create(cfg);
        Assert.IsType<ClaudeCliClient>(client);
    }
}
