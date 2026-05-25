# smiff

LLM-driven semantic PR review tool. Takes a GitHub PR number, asks Claude to
segment the diff into coherent change segments, and renders them as a
document-style local web page with per-annotation chat.

## Requirements

- .NET 10 SDK
- `gh` CLI, authenticated (`gh auth status` should be green)
- `ANTHROPIC_API_KEY` env var

## Build

From the smiff repo root:

```
dotnet build
```

## Run

`smiff` operates on the git repository in your **current working directory**,
so you run it from inside the cloned target repo (not from this repo).

```
cd /path/to/some-cloned-github-repo
ANTHROPIC_API_KEY=sk-... dotnet run --project ~/work/tools/smiff/src/Smiff -- <pr-number>
```

Or, after `dotnet build`, skip the rebuild overhead:

```
cd /path/to/some-cloned-github-repo
ANTHROPIC_API_KEY=sk-... dotnet ~/work/tools/smiff/src/Smiff/bin/Debug/net10.0/Smiff.dll <pr-number>
```

Optionally override the model:

```
SMIFF_MODEL=claude-sonnet-4-6 ANTHROPIC_API_KEY=sk-... \
  dotnet run --project ~/work/tools/smiff/src/Smiff -- <pr-number>
```

The tool prints `Open: http://localhost:<port>`. Open that in a browser.
Ctrl+C to stop; nothing is persisted.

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
