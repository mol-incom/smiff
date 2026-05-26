# GitHub Models LLM client + factory refactor + env-var migration

Date: 2026-05-26
Status: design

## Goal

Add a fourth `ILlmClient` implementation that talks to **GitHub Models** (the
free, rate-limited inference endpoint that accepts a GitHub PAT), so users can
drive Smiff from a GitHub token instead of an Anthropic or OpenAI API key.

Two adjacent cleanups land in the same change because we touch the relevant
code anyway:

1. Extract the duplicated provider→client switch into a single factory.
2. Rename `ANTHROPIC_API_KEY` / `OPENAI_API_KEY` env vars to the `SMIFF_`
   prefix used by every other Smiff env var.

## Non-goals

- Retry/back-off logic on 429s. We capture the `Retry-After` header so a future
  change can add retries without re-touching the client, but no retry is
  implemented now.
- Exposing a `SMIFF_OPENAI_BASE_URL` env knob. `OpenAiClient` gains an optional
  `Uri? endpoint` ctor parameter, but no CLI/env path uses it yet.
- Retrofitting `LlmRateLimitException` to `AnthropicApiClient` and
  `OpenAiClient`. They can be migrated when retry logic actually lands.

## Follow-ups (out of scope for this spec)

- ~~Verify whether a GitHub Copilot subscription has any cross-product effect on
  GitHub Models quota.~~ **Resolved 2026-05-26.** Findings:
  - The GitHub Models *free*-tier rate-limit table is indexed by Copilot plan
    (Free / Pro / Business / Enterprise). Enterprise seats get the highest free
    limits (e.g. low-tier models 20 req/min & 450/day vs. 15 & 150 for the
    other tiers; high-tier 15 req/min & 150/day vs. 10 & 50). So Copilot tier
    *does* modestly raise free limits — the earlier "Copilot does not lift
    Models limits" assumption was wrong on this point.
  - Billing is nonetheless separate: GitHub docs state "Billing for GitHub
    Models is separate from billing for GitHub Copilot." Paid GitHub Models
    does not consume Copilot AI Credits; it's flat per-token (~$0.00001/token
    unit) via the GitHub payment method, or BYOK billed through Azure/OpenAI.
  - Practical upshot for Smiff: Copilot is neither required nor sufficient for
    production `github-models` use. The free tier (even Enterprise) is
    prototyping-only; a real `analyze` run can exhaust per-request token
    ceilings. README updated accordingly.

## Components

### New files

- **`src/Smiff/Llm/GitHubModelsClient.cs`** — implements `ILlmClient` via
  `Azure.AI.Inference.ChatCompletionsClient`. Endpoint:
  `https://models.inference.ai.azure.com`. Constructor takes `(string model,
  string token)`. Mirrors `AnthropicApiClient.cs` in shape: separate
  `CompleteAsync` and streaming `StreamAsync`, role mapping from
  `ChatTurn.Role`. Translates HTTP 429 responses into
  `LlmRateLimitException`.
- **`src/Smiff/Llm/LlmClientFactory.cs`** — single static
  `Create(LlmProviderConfig) → ILlmClient` switch.
- **`src/Smiff/Llm/LlmRateLimitException.cs`** — exception type carrying
  `TimeSpan? RetryAfter`. Only thrown by `GitHubModelsClient` today; available
  for the others when retry logic is added.

### Modified files

- **`src/Smiff/Llm/OpenAiClient.cs`** — add an optional `Uri? endpoint`
  parameter to the ctor; when non-null, passes
  `new OpenAIClientOptions { Endpoint = endpoint }` to `ChatClient`. Default
  remains identical (env-driven, OpenAI's hosted endpoint). The existing ctor
  signature is replaced by `(string model, string apiKey, Uri? endpoint =
  null)`; `apiKey` is now passed explicitly rather than read from env inside
  the client.
- **`src/Smiff/Llm/AnthropicApiClient.cs`** — accept the API key explicitly via
  ctor and pass it to the SDK, instead of relying on the SDK's implicit
  `ANTHROPIC_API_KEY` env read. Required so `CliShared` can feed it
  `SMIFF_ANTHROPIC_API_KEY`.
- **`src/Smiff/Cli/CliShared.cs`** —
  - Extend `LlmProvider` enum: add `GitHubModels`.
  - Extend `LlmProviderConfig` record with `string? ApiKey` (null for the
    `ClaudeCli` provider; non-null for the others).
  - In `ResolveLlmProviderAsync`:
    - Migrate the existing `anthropic` and `openai` branches to read
      `SMIFF_ANTHROPIC_API_KEY` / `SMIFF_OPENAI_API_KEY` and pass the value
      through the record.
    - Add a `github-models` branch: requires `SMIFF_GITHUB_TOKEN`, default
      model `gpt-5.5`.
    - Update the "unknown provider" error message to list the new value.
- **`src/Smiff/Cli/AnalyzeCommand.cs`** — replace the inline switch at
  `AnalyzeCommand.cs:64-69` with `LlmClientFactory.Create(llm)`.
- **`src/Smiff/Cli/RenderCommand.cs`** — same replacement at
  `RenderCommand.cs:58-64`, keeping the outer `null → UnavailableLlmClient`
  guard.
- **`README.md`** — update the provider/env-var table to reflect the new names
  and the new `github-models` provider.

### NuGet additions

- `Azure.AI.Inference` (latest stable) in `src/Smiff/Smiff.csproj`.

## Env-var surface (after migration)

| `SMIFF_LLM_PROVIDER` | Credential env var          | Default `SMIFF_MODEL` |
|----------------------|------------------------------|------------------------|
| `anthropic`          | `SMIFF_ANTHROPIC_API_KEY`    | `claude-opus-4-7`      |
| `openai`             | `SMIFF_OPENAI_API_KEY`       | `gpt-5`                |
| `github-models`      | `SMIFF_GITHUB_TOKEN`         | `gpt-5.5`              |
| `claude-cli`         | — (uses local `claude` login)| `claude-opus-4-7`      |

`SMIFF_MODEL` keeps its name — it's already project-scoped.

## Data shapes

```csharp
// CliShared.cs
public enum LlmProvider { Anthropic, OpenAi, ClaudeCli, GitHubModels }

public sealed record LlmProviderConfig(
    LlmProvider Provider,
    string Model,
    string? ApiKey);
```

```csharp
// LlmClientFactory.cs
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

```csharp
// LlmRateLimitException.cs
public sealed class LlmRateLimitException : Exception
{
    public TimeSpan? RetryAfter { get; }
    public LlmRateLimitException(string message, TimeSpan? retryAfter, Exception inner)
        : base(message, inner) { RetryAfter = retryAfter; }
}
```

## Error handling

- **Missing token** for the `github-models` provider:
  `ResolveLlmProviderAsync` returns `null` and writes
  `"SMIFF_GITHUB_TOKEN is not set."` to stderr. Identical shape to the
  existing Anthropic/OpenAI checks.
- **Network/auth failures** from `Azure.AI.Inference` propagate as
  exceptions. `Analyzer` already wraps LLM calls in try/catch and sets
  `AnalysisStatus.Failed` with the exception message — no new plumbing.
- **HTTP 429 (rate limit)** from `GitHubModelsClient` is translated to
  `LlmRateLimitException` with the parsed `Retry-After` value (RFC 7231:
  either delta-seconds or HTTP-date). No retry today; the value is exposed for
  future use.
- **Unknown enum value** in `LlmClientFactory.Create` throws
  `InvalidOperationException` (unreachable in practice, defensive).

## Testing

- **No new client-level unit tests** for `GitHubModelsClient`. Consistent with
  the existing `AnthropicApiClient` / `OpenAiClient` — those have no unit
  tests either, since the SDKs do the work and mocking adds friction without
  catching real bugs. Consumer tests use `FakeLlmClient`.
- **New `LlmClientFactoryTests`** — assert each `LlmProvider` enum value
  produces the expected concrete `ILlmClient` type, and that
  `ClaudeCli` doesn't dereference a null `ApiKey`. Cheap; catches the
  "added a provider, forgot to wire the factory case" footgun.
- **Migration safety check** — grep the repo for `ANTHROPIC_API_KEY` and
  `OPENAI_API_KEY` after the env-var rename, confirm no stragglers in
  README/tests/sample env files.

## Migration impact

Anyone currently exporting `ANTHROPIC_API_KEY` or `OPENAI_API_KEY` will need
to rename to `SMIFF_ANTHROPIC_API_KEY` / `SMIFF_OPENAI_API_KEY`. The README
update covers the visible surface. No backward-compatibility shim is
provided; this is a single-user tool and a hard rename is cleaner than
maintaining two names.
