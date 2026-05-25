# smiff

LLM-driven semantic PR review tool. Takes a GitHub PR number, asks Claude to
segment the diff into coherent change segments, and renders them as a
document-style local web page with per-annotation chat.

## Requirements

- .NET 10 SDK
- `gh` CLI, authenticated (`gh auth status` should be green)
- `ANTHROPIC_API_KEY` env var

## Install

```
dotnet build
```

## Run

From inside a cloned GitHub repo:

```
ANTHROPIC_API_KEY=sk-... dotnet run --project src/Smiff -- <pr-number>
```

Optionally override the model:

```
SMIFF_MODEL=claude-sonnet-4-6 ANTHROPIC_API_KEY=sk-... \
  dotnet run --project src/Smiff -- <pr-number>
```

The tool prints a `Open: http://localhost:<port>` URL. Open it in a browser.
Ctrl+C to stop; nothing is persisted.

## Design

See `docs/superpowers/specs/2026-05-25-smiff-design.md` for the design spec
and `docs/superpowers/plans/2026-05-25-smiff-v1.md` for the implementation
plan that built this v1.

## Status

v1 — feature-complete per the design spec. Future work tracked in the
spec's "Future work" section (re-analysis, GitHub write-back, agentic
analyzer, streaming analysis, local-only diffs, etc.).
