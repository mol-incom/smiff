# GitHub Models LLM Client Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Add a `GitHubModelsClient` (`ILlmClient` implementation backed by `Azure.AI.Inference`), centralize provider-to-client dispatch in an `LlmClientFactory`, and rename the existing `ANTHROPIC_API_KEY` / `OPENAI_API_KEY` env vars to the project-scoped `SMIFF_` prefix.

**Architecture:** A fourth provider value (`GitHubModels`) joins `Anthropic`, `OpenAi`, `ClaudeCli` in `LlmProvider`. `LlmProviderConfig` gains an `ApiKey` field so credentials are resolved once in `CliShared.ResolveLlmProviderAsync` and the resulting record is handed to `LlmClientFactory.Create`, removing the duplicated switch in `AnalyzeCommand.cs` and `RenderCommand.cs`. `GitHubModelsClient` translates HTTP 429 responses to a new `LlmRateLimitException` carrying the `Retry-After` value, so retry logic can be added later at a higher layer without re-touching the client.

**Tech Stack:** .NET 10, C#, xUnit, NuGet packages `Anthropic 12.23.0`, `OpenAI 2.10.0`, and new `Azure.AI.Inference` (latest stable).

**Spec:** `docs/superpowers/specs/2026-05-26-github-models-llm-client-design.md`

---

## File Map

**New files**
- `src/Smiff/Llm/LlmRateLimitException.cs` — exception type with `TimeSpan? RetryAfter`.
- `src/Smiff/Llm/GitHubModelsClient.cs` — `ILlmClient` over `Azure.AI.Inference.ChatCompletionsClient`.
- `src/Smiff/Llm/LlmClientFactory.cs` — single `Create(LlmProviderConfig)` switch.
- `tests/Smiff.Tests/Llm/LlmClientFactoryTests.cs` — asserts each enum maps to the expected client type.

**Modified files**
- `src/Smiff/Smiff.csproj` — add `Azure.AI.Inference` package reference.
- `src/Smiff/Llm/AnthropicApiClient.cs` — accept API key via ctor instead of env-implicit read.
- `src/Smiff/Llm/OpenAiClient.cs` — accept API key explicitly + new optional `Uri? endpoint` ctor param.
- `src/Smiff/Cli/CliShared.cs` — extend `LlmProvider`, extend `LlmProviderConfig`, migrate env-var names, add `github-models` branch.
- `src/Smiff/Cli/AnalyzeCommand.cs` — replace inline provider switch with `LlmClientFactory.Create`.
- `src/Smiff/Cli/RenderCommand.cs` — same, preserving the `null → UnavailableLlmClient` guard.
- `README.md` — update provider/env table.

**Discipline note for the implementer:** if any of the SDK constructor signatures shown below don't match the installed package version, **read the SDK source/docs** (decompile the NuGet, browse the upstream repo) before adapting. Do NOT add try/catches that swallow type-mismatch errors, parameterless overloads that "just work", or other hacks to dodge a compile error.

---

## Task 1: Add `Azure.AI.Inference` NuGet package

**Files:**
- Modify: `src/Smiff/Smiff.csproj`

- [ ] **Step 1: Add package reference**

Edit `src/Smiff/Smiff.csproj` — add `<PackageReference Include="Azure.AI.Inference" Version="1.0.0" />` inside the existing `<ItemGroup>`. If `1.0.0` does not resolve, run `dotnet package search Azure.AI.Inference --exact-match` to find the latest stable (or latest prerelease, if no stable exists) and use that version.

Final `<ItemGroup>` should read:

```xml
<ItemGroup>
  <PackageReference Include="Anthropic" Version="12.23.0" />
  <PackageReference Include="Azure.AI.Inference" Version="1.0.0" />
  <PackageReference Include="LibGit2Sharp" Version="0.31.0" />
  <PackageReference Include="Markdig" Version="1.2.0" />
  <PackageReference Include="OpenAI" Version="2.10.0" />
</ItemGroup>
```

- [ ] **Step 2: Restore and build**

Run: `dotnet build`
Expected: build succeeds, output mentions restoring `Azure.AI.Inference`.

- [ ] **Step 3: Commit**

```bash
git add src/Smiff/Smiff.csproj
git commit -m "deps: add Azure.AI.Inference for GitHub Models support"
```

---

## Task 2: Add `LlmRateLimitException`

**Files:**
- Create: `src/Smiff/Llm/LlmRateLimitException.cs`

- [ ] **Step 1: Write the class**

Create `src/Smiff/Llm/LlmRateLimitException.cs`:

```csharp
namespace Smiff.Llm;

public sealed class LlmRateLimitException : Exception
{
    public TimeSpan? RetryAfter { get; }

    public LlmRateLimitException(string message, TimeSpan? retryAfter, Exception inner)
        : base(message, inner)
    {
        RetryAfter = retryAfter;
    }
}
```

- [ ] **Step 2: Build to confirm it compiles**

Run: `dotnet build`
Expected: succeeds.

- [ ] **Step 3: Commit**

```bash
git add src/Smiff/Llm/LlmRateLimitException.cs
git commit -m "llm: add LlmRateLimitException for future retry logic"
```

---

## Task 3: Migrate Anthropic to `SMIFF_ANTHROPIC_API_KEY` + ctor-injected key

This task is atomic: the ctor change breaks all call sites, so the call sites are updated in the same commit. `LlmProviderConfig` does not yet have `ApiKey` — we add a temporary inline `Environment.GetEnvironmentVariable("SMIFF_ANTHROPIC_API_KEY")` read at the call sites, which goes away in Task 5 when the resolver populates the record.

**Files:**
- Modify: `src/Smiff/Llm/AnthropicApiClient.cs`
- Modify: `src/Smiff/Cli/CliShared.cs` (env-var check string only)
- Modify: `src/Smiff/Cli/AnalyzeCommand.cs:64-69`
- Modify: `src/Smiff/Cli/RenderCommand.cs:58-64`

- [ ] **Step 1: Change `AnthropicApiClient` ctor to take the key explicitly**

Replace the existing ctor at the top of `AnthropicApiClient.cs`:

```csharp
public AnthropicApiClient(string model, string apiKey)
{
    _model = model;
    _sdk = new Anthropic.AnthropicClient(apiKey);
}
```

**SDK uncertainty:** the `Anthropic` package (v12.23.0) constructor signature for passing an API key is most likely `AnthropicClient(string apiKey)`. If that doesn't compile, browse the package — `dotnet nuget locals all --list` to find the cache, then look at the `Anthropic.dll` reflection or the upstream repo — and use whatever overload accepts an explicit key. Do NOT add a hack that bypasses key passing.

- [ ] **Step 2: Update env-var check in `CliShared.ResolveLlmProviderAsync`**

In `src/Smiff/Cli/CliShared.cs`, in the `anthropic` case (currently around line 49), change the env-var name from `ANTHROPIC_API_KEY` to `SMIFF_ANTHROPIC_API_KEY`. Update the error message to match.

```csharp
case "anthropic":
    if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("SMIFF_ANTHROPIC_API_KEY")))
    {
        Console.Error.WriteLine("SMIFF_ANTHROPIC_API_KEY is not set.");
        return null;
    }
    provider = LlmProvider.Anthropic;
    defaultModel = "claude-opus-4-7";
    break;
```

- [ ] **Step 3: Update the call site in `AnalyzeCommand.cs`**

Replace the switch at `AnalyzeCommand.cs:64-69`:

```csharp
ILlmClient llmClient = llm.Provider switch
{
    LlmProvider.OpenAi => new OpenAiClient(llm.Model),
    LlmProvider.ClaudeCli => new ClaudeCliClient(llm.Model),
    _ => new AnthropicApiClient(
        llm.Model,
        Environment.GetEnvironmentVariable("SMIFF_ANTHROPIC_API_KEY")!),
};
```

- [ ] **Step 4: Update the call site in `RenderCommand.cs`**

Replace the registration at `RenderCommand.cs:58-64`:

```csharp
builder.Services.AddSingleton<ILlmClient>(_ => llm switch
{
    null => new UnavailableLlmClient(),
    { Provider: LlmProvider.OpenAi } => new OpenAiClient(llm.Model),
    { Provider: LlmProvider.ClaudeCli } => new ClaudeCliClient(llm.Model),
    _ => new AnthropicApiClient(
        llm.Model,
        Environment.GetEnvironmentVariable("SMIFF_ANTHROPIC_API_KEY")!),
});
```

- [ ] **Step 5: Build and run existing tests**

Run: `dotnet build && dotnet test`
Expected: build succeeds, all existing tests pass.

- [ ] **Step 6: Commit**

```bash
git add src/Smiff/Llm/AnthropicApiClient.cs src/Smiff/Cli/CliShared.cs src/Smiff/Cli/AnalyzeCommand.cs src/Smiff/Cli/RenderCommand.cs
git commit -m "llm: migrate Anthropic to SMIFF_ANTHROPIC_API_KEY and explicit ctor"
```

---

## Task 4: Migrate OpenAI to `SMIFF_OPENAI_API_KEY` + optional endpoint override

**Files:**
- Modify: `src/Smiff/Llm/OpenAiClient.cs`
- Modify: `src/Smiff/Cli/CliShared.cs` (env-var check string)
- Modify: `src/Smiff/Cli/AnalyzeCommand.cs` (call site)
- Modify: `src/Smiff/Cli/RenderCommand.cs` (call site)

- [ ] **Step 1: Rewrite the `OpenAiClient` ctor**

Replace the top of `src/Smiff/Llm/OpenAiClient.cs` (the `using`s and the ctor) with:

```csharp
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
            var options = new OpenAIClientOptions { Endpoint = endpoint };
            _chat = new ChatClient(model, credential, options);
        }
    }
```

Leave `CompleteAsync`, `StreamAsync`, and `ExtractText` unchanged.

**SDK uncertainty:** `OpenAI 2.10.0` exposes `ChatClient` with overloads taking `ApiKeyCredential` and `OpenAIClientOptions`. If the property is named `Endpoint` on a different type, look up `OpenAIClientOptions` in the package source. Don't reach for `HttpClientFactory`-style workarounds — the SDK has first-class support for this.

- [ ] **Step 2: Update env-var check in `CliShared.cs`**

In the `openai` case, change `OPENAI_API_KEY` → `SMIFF_OPENAI_API_KEY` and update the error message.

```csharp
case "openai":
    if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("SMIFF_OPENAI_API_KEY")))
    {
        Console.Error.WriteLine("SMIFF_OPENAI_API_KEY is not set.");
        return null;
    }
    provider = LlmProvider.OpenAi;
    defaultModel = "gpt-5";
    break;
```

- [ ] **Step 3: Update the OpenAI call sites**

In `AnalyzeCommand.cs`, change the OpenAI arm:

```csharp
LlmProvider.OpenAi => new OpenAiClient(
    llm.Model,
    Environment.GetEnvironmentVariable("SMIFF_OPENAI_API_KEY")!),
```

In `RenderCommand.cs`, same:

```csharp
{ Provider: LlmProvider.OpenAi } => new OpenAiClient(
    llm.Model,
    Environment.GetEnvironmentVariable("SMIFF_OPENAI_API_KEY")!),
```

- [ ] **Step 4: Build and test**

Run: `dotnet build && dotnet test`
Expected: succeeds.

- [ ] **Step 5: Commit**

```bash
git add src/Smiff/Llm/OpenAiClient.cs src/Smiff/Cli/CliShared.cs src/Smiff/Cli/AnalyzeCommand.cs src/Smiff/Cli/RenderCommand.cs
git commit -m "llm: migrate OpenAI to SMIFF_OPENAI_API_KEY, add optional endpoint ctor"
```

---

## Task 5: Extend `LlmProvider` + `LlmProviderConfig`, add `github-models` resolver branch

**Files:**
- Modify: `src/Smiff/Cli/CliShared.cs`

- [ ] **Step 1: Extend the enum and record**

In `src/Smiff/Cli/CliShared.cs` lines 7-9, change:

```csharp
public enum LlmProvider { Anthropic, OpenAi, ClaudeCli, GitHubModels }

public sealed record LlmProviderConfig(LlmProvider Provider, string Model, string? ApiKey);
```

- [ ] **Step 2: Populate `ApiKey` for existing providers and add the new branch**

Update `ResolveLlmProviderAsync` so each case captures the credential into a local `string? apiKey` and the final `return` includes it. Final shape of the method body:

```csharp
var raw = Environment.GetEnvironmentVariable("SMIFF_LLM_PROVIDER");
if (string.IsNullOrEmpty(raw) && !required) return null;

var providerStr = (raw ?? "anthropic").Trim().ToLowerInvariant();
LlmProvider provider;
string defaultModel;
string? apiKey = null;
switch (providerStr)
{
    case "anthropic":
        apiKey = Environment.GetEnvironmentVariable("SMIFF_ANTHROPIC_API_KEY");
        if (string.IsNullOrWhiteSpace(apiKey))
        {
            Console.Error.WriteLine("SMIFF_ANTHROPIC_API_KEY is not set.");
            return null;
        }
        provider = LlmProvider.Anthropic;
        defaultModel = "claude-opus-4-7";
        break;
    case "openai":
        apiKey = Environment.GetEnvironmentVariable("SMIFF_OPENAI_API_KEY");
        if (string.IsNullOrWhiteSpace(apiKey))
        {
            Console.Error.WriteLine("SMIFF_OPENAI_API_KEY is not set.");
            return null;
        }
        provider = LlmProvider.OpenAi;
        defaultModel = "gpt-5";
        break;
    case "github-models":
        apiKey = Environment.GetEnvironmentVariable("SMIFF_GITHUB_TOKEN");
        if (string.IsNullOrWhiteSpace(apiKey))
        {
            Console.Error.WriteLine("SMIFF_GITHUB_TOKEN is not set.");
            return null;
        }
        provider = LlmProvider.GitHubModels;
        defaultModel = "gpt-5.5";
        break;
    case "claude-cli":
        if (!await CheckClaudeCliAsync(runner, cwd))
        {
            Console.Error.WriteLine(
                "`claude` CLI not found on PATH. Install Claude Code and run `claude /login`.");
            return null;
        }
        provider = LlmProvider.ClaudeCli;
        defaultModel = "claude-opus-4-7";
        break;
    default:
        Console.Error.WriteLine(
            $"unknown SMIFF_LLM_PROVIDER '{providerStr}'. Valid: anthropic, openai, github-models, claude-cli.");
        return null;
}

var model = Environment.GetEnvironmentVariable("SMIFF_MODEL") ?? defaultModel;
return new LlmProviderConfig(provider, model, apiKey);
```

- [ ] **Step 3: Build**

Run: `dotnet build`
Expected: succeeds. The call sites in `AnalyzeCommand` / `RenderCommand` still compile because the new `ApiKey` record field is a positional addition with a nullable type — but the old call sites still reach for `Environment.GetEnvironmentVariable("SMIFF_ANTHROPIC_API_KEY")!` and the new switch arm for `GitHubModels` falls into the `_ =>` Anthropic fallback at the call sites. Those will be cleaned up in Task 8.

- [ ] **Step 4: Run tests**

Run: `dotnet test`
Expected: existing tests pass.

- [ ] **Step 5: Commit**

```bash
git add src/Smiff/Cli/CliShared.cs
git commit -m "cli: add GitHubModels provider + plumb ApiKey through LlmProviderConfig"
```

---

## Task 6: Write `LlmClientFactoryTests` (failing)

**Files:**
- Create: `tests/Smiff.Tests/Llm/LlmClientFactoryTests.cs`

- [ ] **Step 1: Write the test file**

Create `tests/Smiff.Tests/Llm/LlmClientFactoryTests.cs`:

```csharp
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
```

- [ ] **Step 2: Run the tests to confirm they fail to compile**

Run: `dotnet test tests/Smiff.Tests/Smiff.Tests.csproj --filter FullyQualifiedName~LlmClientFactoryTests`
Expected: build FAILS with errors mentioning `LlmClientFactory` and `GitHubModelsClient` not being defined. (That's what we want — we're going to define them in Tasks 7 and 8.)

- [ ] **Step 3: Commit** (red, but a coherent test target)

```bash
git add tests/Smiff.Tests/Llm/LlmClientFactoryTests.cs
git commit -m "test: add LlmClientFactory tests (red; types not yet defined)"
```

---

## Task 7: Implement `GitHubModelsClient`

**Files:**
- Create: `src/Smiff/Llm/GitHubModelsClient.cs`

- [ ] **Step 1: Write the class**

Create `src/Smiff/Llm/GitHubModelsClient.cs`:

```csharp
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
        // Per RFC 7231: Retry-After is either delta-seconds or HTTP-date.
        var raw = ex.GetRawResponse()?.Headers.TryGetValue("Retry-After", out var v) == true ? v : null;
        if (string.IsNullOrEmpty(raw)) return null;
        if (int.TryParse(raw, out var secs)) return TimeSpan.FromSeconds(secs);
        if (DateTimeOffset.TryParse(raw, out var when))
        {
            var delta = when - DateTimeOffset.UtcNow;
            return delta.Ticks > 0 ? delta : TimeSpan.Zero;
        }
        return null;
    }
}
```

**SDK uncertainty:** Property and type names in `Azure.AI.Inference` (especially `ChatCompletionsOptions.Model`/`MaxTokens`, `ChatRequestSystemMessage`, `StreamingChatCompletionsUpdate.ContentUpdate`, and the streaming entry-point method name) match the typical Azure SDK shape but the installed package version may differ. If you hit type-not-found or member-not-found, look up the actual surface in the NuGet package (open `~/.nuget/packages/azure.ai.inference/<version>/lib/<tfm>/Azure.AI.Inference.xml` for IntelliSense docs, or grep the DLL with `dotnet-ildasm`). Map your method calls accordingly. Don't downgrade to a `HttpClient`-direct call to dodge the SDK.

Same discipline for `RequestFailedException.GetRawResponse()` — the actual accessor for headers in `Azure.Core` may be `Response.Headers.TryGetValue` or `Response.Headers.GetValues`. Use what compiles, not what you guess.

- [ ] **Step 2: Build**

Run: `dotnet build`
Expected: succeeds.

- [ ] **Step 3: Commit**

```bash
git add src/Smiff/Llm/GitHubModelsClient.cs
git commit -m "llm: add GitHubModelsClient via Azure.AI.Inference"
```

---

## Task 8: Implement `LlmClientFactory` and switch call sites over to it

**Files:**
- Create: `src/Smiff/Llm/LlmClientFactory.cs`
- Modify: `src/Smiff/Cli/AnalyzeCommand.cs:64-69`
- Modify: `src/Smiff/Cli/RenderCommand.cs:58-64`

- [ ] **Step 1: Write `LlmClientFactory`**

Create `src/Smiff/Llm/LlmClientFactory.cs`:

```csharp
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
```

- [ ] **Step 2: Run the factory tests — expect green**

Run: `dotnet test tests/Smiff.Tests/Smiff.Tests.csproj --filter FullyQualifiedName~LlmClientFactoryTests`
Expected: all 4 tests PASS.

- [ ] **Step 3: Replace inline switch in `AnalyzeCommand`**

In `src/Smiff/Cli/AnalyzeCommand.cs`, replace the entire switch block (currently around line 64-69, after the changes from Tasks 3-4) with:

```csharp
ILlmClient llmClient = LlmClientFactory.Create(llm);
```

- [ ] **Step 4: Replace inline switch in `RenderCommand`**

In `src/Smiff/Cli/RenderCommand.cs`, replace the `AddSingleton<ILlmClient>` registration (around line 58-64 after Task-3/4 changes) with:

```csharp
builder.Services.AddSingleton<ILlmClient>(_ => llm is null
    ? new UnavailableLlmClient()
    : LlmClientFactory.Create(llm));
```

- [ ] **Step 5: Build and run full test suite**

Run: `dotnet build && dotnet test`
Expected: build succeeds, all tests pass (including the 4 new factory tests).

- [ ] **Step 6: Commit**

```bash
git add src/Smiff/Llm/LlmClientFactory.cs src/Smiff/Cli/AnalyzeCommand.cs src/Smiff/Cli/RenderCommand.cs
git commit -m "cli: centralize LLM provider dispatch in LlmClientFactory"
```

---

## Task 9: Update README and verify env-var migration is clean

**Files:**
- Modify: `README.md`

- [ ] **Step 1: Locate the provider/env table in README**

Run: `grep -n "ANTHROPIC_API_KEY\|OPENAI_API_KEY\|SMIFF_LLM_PROVIDER" README.md`
Expected: lines referencing the old env-var names show up. (If they don't, the README never documented them — skip the edit and proceed to Step 3.)

- [ ] **Step 2: Update the README**

Replace the documented env vars and provider list to reflect:

| `SMIFF_LLM_PROVIDER` | Credential env var          | Default `SMIFF_MODEL` |
|----------------------|------------------------------|------------------------|
| `anthropic`          | `SMIFF_ANTHROPIC_API_KEY`    | `claude-opus-4-7`      |
| `openai`             | `SMIFF_OPENAI_API_KEY`       | `gpt-5`                |
| `github-models`      | `SMIFF_GITHUB_TOKEN`         | `gpt-5.5`              |
| `claude-cli`         | — (uses local `claude` login)| `claude-opus-4-7`      |

Add a short note about GitHub Models — that it uses a GitHub PAT with `models:read` scope, is rate-limited on the free tier, and is independent of any Copilot subscription.

- [ ] **Step 3: Verify no stragglers**

Run: `grep -rn "ANTHROPIC_API_KEY\|OPENAI_API_KEY" --include="*.cs" --include="*.md" .`
Expected: zero matches in source. Any matches must be either bare strings in test fixtures (unlikely) or env-var docs we missed. Fix each.

- [ ] **Step 4: Final build + test**

Run: `dotnet build && dotnet test`
Expected: succeeds.

- [ ] **Step 5: Commit**

```bash
git add README.md
git commit -m "docs: document SMIFF_ env vars and github-models provider"
```

---

## Verification

After all tasks complete, sanity-check the wiring end-to-end (if you have a token to spare):

- [ ] `SMIFF_LLM_PROVIDER=github-models SMIFF_GITHUB_TOKEN=<your-pat-with-models:read> dotnet run --project src/Smiff -- analyze <some-pr-number>`
  Expected: analysis runs against GitHub Models. (Will likely hit free-tier rate limit on a real diff — that's fine, the path resolved correctly.)
- [ ] `SMIFF_LLM_PROVIDER=github-models SMIFF_GITHUB_TOKEN=<bad-token> dotnet run …`
  Expected: 401-shaped exception bubbles up (NOT an `LlmRateLimitException`).

If you cannot test live, at least confirm:

- [ ] `SMIFF_LLM_PROVIDER=github-models dotnet run --project src/Smiff -- analyze 1` (no token set)
  Expected: stderr says `SMIFF_GITHUB_TOKEN is not set.` and exits non-zero.
