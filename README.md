# smiff

LLM-driven semantic PR review tool. Takes a GitHub PR number, asks Claude to
segment the diff into coherent change segments, and renders them as a
document-style local web page with per-annotation chat.

## Requirements

- .NET 10 SDK
- `gh` CLI, authenticated (`gh auth status` should be green)
- One LLM provider configured (see below)

## LLM provider

Pick one of four providers via `SMIFF_LLM_PROVIDER` (default: `anthropic`):

| Provider      | `SMIFF_LLM_PROVIDER` | Required                                            | Default `SMIFF_MODEL` |
| ------------- | -------------------- | --------------------------------------------------- | --------------------- |
| Anthropic API | `anthropic`          | `SMIFF_ANTHROPIC_API_KEY`                           | `claude-opus-4-7`     |
| OpenAI API    | `openai`             | `SMIFF_OPENAI_API_KEY`                              | `gpt-5`               |
| GitHub Models | `github-models`      | `SMIFF_GITHUB_TOKEN` (PAT with `models:read` scope) | `gpt-5.5`             |
| Claude CLI    | `claude-cli`         | `claude` on PATH, logged in (`claude /login`)       | `claude-opus-4-7`     |

The `claude-cli` provider shells out to `claude -p` and uses whatever auth
Claude Code itself has (subscription OAuth or an Anthropic API key). Useful
when you have a Claude.ai/Claude Code subscription but no standalone API
key. Note: subscription quotas apply, no real token streaming (output is
buffered), and it depends on the locally installed `claude` binary.

The `github-models` provider talks to GitHub's hosted inference endpoint
(`models.inference.ai.azure.com`). The free tier is for prototyping, not
production: limits are tight (roughly 10–15 requests/min and 50–150/day
for higher-tier models), so a real `analyze` run on a substantial diff
can hit the per-request token ceiling or the daily cap. Your Copilot plan
slightly raises the *free* limits (Enterprise seats get the highest free
tier), but Copilot is neither required nor sufficient for production use.
For real throughput, opt into paid GitHub Models — billed separately from
Copilot, per-token via your GitHub payment method — or bring your own
Azure/OpenAI key.

## Build

From the smiff repo root:

```
dotnet build
```

## Run

After `dotnet build`, invoke the compiled DLL directly so the calling
shell's working directory is preserved:

```
SMIFF=~/work/tools/smiff/src/Smiff/bin/Debug/net10.0/Smiff.dll
```

> **Prefer the compiled DLL over `dotnet run --project …`.** Smiff is a
> `Microsoft.NET.Sdk.Web` project, and the Web SDK sets MSBuild's
> `RunWorkingDirectory` to the project directory. `dotnet run` launches the
> binary with that as its cwd, which breaks any path resolved relative to your
> shell's pwd: `analyze`'s repo discovery walks up from cwd and finds the smiff
> repo instead of your target (and writes the output JSON next to the smiff
> sources), and `render` looks for a relative analysis-file argument under the
> smiff sources rather than where you are. The DLL invocations below bypass
> `dotnet run` entirely and preserve the calling shell's pwd.
>
> If you do want `dotnet run`, override the working directory back to your
> shell's pwd with `--property:RunWorkingDirectory=.`:
>
>     dotnet run --project ~/work/tools/smiff/src/Smiff \
>       --property:RunWorkingDirectory=. -- analyze <pr-number>

### `analyze <pr-number>`

Run from inside the cloned target repo. Calls the LLM and writes the
analysis to a timestamped JSON file in cwd:

```
cd /path/to/some-cloned-github-repo
SMIFF_ANTHROPIC_API_KEY=sk-... dotnet $SMIFF analyze <pr-number>
# → smiff-pr1234-20260525-143022.json
```

OpenAI:

```
SMIFF_LLM_PROVIDER=openai SMIFF_OPENAI_API_KEY=sk-... \
  dotnet $SMIFF analyze <pr-number>
```

GitHub Models (PAT-driven, free tier):

```
SMIFF_LLM_PROVIDER=github-models SMIFF_GITHUB_TOKEN=ghp_... \
  dotnet $SMIFF analyze <pr-number>
```

Claude CLI (subscription auth, no API key needed):

```
SMIFF_LLM_PROVIDER=claude-cli dotnet $SMIFF analyze <pr-number>
```

Optionally override the model:

```
SMIFF_MODEL=claude-sonnet-4-6 SMIFF_ANTHROPIC_API_KEY=sk-... \
  dotnet $SMIFF analyze <pr-number>
```

### `render <analysis-file> [--port N]`

Starts the local web server using a previously-saved analysis. No LLM
call is made for rendering; iterate on the UI against a stable input:

```
dotnet $SMIFF render smiff-pr1234-20260525-143022.json
```

By default a free port is picked. Pin one with `--port` (useful when
iterating so the URL doesn't change between restarts):

```
dotnet $SMIFF render smiff-pr1234-20260525-143022.json --port 5000
```

The tool prints `Open: http://localhost:<port>`. Open that in a browser.
Ctrl+C to stop; nothing is persisted.

For chat to work in `render`, set `SMIFF_LLM_PROVIDER` (and the
provider-specific env). If unset, the page still renders but chat submit
will error.

## Design

- Spec: `docs/superpowers/specs/2026-05-25-smiff-design.md`
- Implementation plan: `docs/superpowers/plans/2026-05-25-smiff-v1.md`

## Status

v1 — feature-complete per the design spec.

### Known minor gaps vs. spec (none break v1 functionality)

- **No app-level blob cache.** `/api/blob` reads via LibGit2Sharp on every
  request. Spec asked for an explicit per-`(ref, path)` in-memory cache;
  LibGit2Sharp caches internally but we don't add a layer on top.
- **Truncation marker is just `[truncated]`.** Spec asked that the LLM be
  told *what* was truncated (e.g., line ranges kept vs. dropped). Currently
  the marker is opaque.
- **Annotation severity is dropped.** The analyzer prompt asks Claude for a
  `severity` field (info | nit | issue) and the JSON parser reads it, but the
  data-model `Annotation` record (per spec) has no severity field, so the
  hint is discarded. To surface it: add `Severity` to `Annotation` and
  thread it through to the UI.

### Not yet verified

- Real-PR end-to-end (needs API key + a target PR).
- Browser UI behavior (Monaco loading via CDN, SignalR streaming).
- `/api/blob` integration.

Future work (re-analysis, GitHub write-back, agentic analyzer, streaming
analysis, local-only diffs) is tracked in the spec's "Future work" section.
