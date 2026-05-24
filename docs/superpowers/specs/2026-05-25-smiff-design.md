# smiff — Semantic PR review tool

**Status:** Design (v1)
**Date:** 2026-05-25

## Problem

GitHub's PR diff view is a textual delta, line-by-line. It hides higher-level intent: a function moving between files appears as an unrelated delete-and-add; a refactor that splits one function into two reads as a wall of removals next to a wall of additions; a struct field added and propagated through every constructor looks like many independent edits. Reviewers reconstruct the *story* of a change from the *symptoms* of the change, and the more cross-file the change, the more reconstruction is needed.

smiff inverts the relationship. An LLM analyzes the diff first, groups related edits into coherent **change segments** ("function `validateUser` moved from `user.go` to `validation.go` with a package qualifier added to one call"), and renders each segment as a section of a single, document-style web page. The reviewer reads the change as a narrative of intent, with the underlying diff blocks supporting each section. The same LLM seeds initial review annotations and is available throughout the session to discuss any of them with the reviewer.

The tool runs locally, holds all state in memory for one review session, and is wired to GitHub only as a thin adapter that translates a PR number into a local pair of refs.

## Goals (v1)

- Take a GitHub PR number from inside a cloned repo, produce a semantic segmentation, and render it as a document-style web page.
- Support free-form segments whose location data identifies arbitrary regions on each "side" of the diff, including cross-file moves and one-sided additions/removals.
- Seed LLM-authored review annotations (line-anchored, segment-anchored, or PR-wide).
- Allow per-annotation chat with the LLM during the review session.
- Keep the core agnostic to GitHub — a `ReviewSubject` is just two refs in a repo.

## Non-goals (v1)

- No disk persistence. State lives in process memory; Ctrl+C ends the session.
- No re-analysis within a session.
- No GitHub write-back of comments.
- No agentic analyzer, no streaming analysis, no segment iteration with the LLM.
- No support for local-only diffs (`base..head` without a PR).
- No multi-provider LLM support.

These all appear in the "Future work" section so we don't lose them.

## Architecture

Single ASP.NET Core 10 process. The CLI entrypoint, the web server, the LLM client, and the Git interactions all live in one .NET executable. Blazor Server hosts the UI. Git operations go through LibGit2Sharp; no `git` CLI dependency.

```
┌──────────────────────────────────────────────────────────┐
│  CLI: smiff <pr-num>                                     │
└──────────────────────────────────────────────────────────┘
                           │
                           ▼
┌──────────────────────────────────────────────────────────┐
│  Source Adapters (translate external concepts → refs)    │
│  ─ GitHubPrAdapter:  gh pr view + gh pr fetch            │
│  ─ LocalRefAdapter:  base_ref..head_ref     (v2)         │
└──────────────────────────────────────────────────────────┘
                           │
                           ▼ ReviewSubject { repo, leftRef, rightRef, source }
┌──────────────────────────────────────────────────────────┐
│  Core (no GitHub awareness)                              │
│                                                          │
│  RepoService       — LibGit2Sharp: refs, blobs @ ref     │
│  DiffProvider      — LibGit2Sharp diff left..right       │
│  Analyzer          — LLM call → segments (v1: one-shot)  │
│  AnnotationService — line/segment/PR threads in memory   │
│  ChatService       — LLM ↔ user discussion per thread    │
└──────────────────────────────────────────────────────────┘
                           │
                           ▼
┌──────────────────────────────────────────────────────────┐
│  Blazor Server UI                                        │
│  ─ SignalR streams LLM tokens into threads               │
│  ─ Monaco (JS interop) renders diff blocks               │
└──────────────────────────────────────────────────────────┘
```

The boundary between adapters and core matters: nothing inside core takes a PR number or a GitHub URL. Future GitHub sync (writing comments back) lives behind the same boundary as a separate service that reads annotations and writes via `gh`.

## Data model (in-memory)

Everything is scoped to one `Session` per `smiff` invocation. A `Session` is constructed from the `ReviewSubject` produced by the source adapter, then accumulates analysis results and annotations over its lifetime. The terminology uses "left" / "right" rather than "base" / "head" so the model generalises beyond PR review.

```csharp
record Session(
    Guid Id,
    string RepoPath,            // absolute
    string LeftRef,             // SHA
    string RightRef,            // SHA
    SourceMetadata Source,      // PR # + title + author
    Analysis Analysis,          // result of the (single) LLM analysis run
    List<Annotation> Annotations
);

record SourceMetadata(string Kind, string Title, string Author, int? PrNumber);

record Analysis(
    AnalysisStatus Status,      // Pending | Running | Done | Failed
    List<Segment> Segments,     // display order = list order
    string? Error
);

record Segment(
    Guid Id,
    string Title,
    string Description,         // markdown
    List<Change> Changes,
    Thread SegmentThread        // empty until used
);

record Change(Region? Left, Region? Right);  // either side may be null
record Region(string File, Range LineRange);
record Range(int FromLine, int ToLine);      // 1-based, inclusive

record Annotation(
    Guid Id,
    Guid? SegmentId,            // set ⇒ scoped to that segment
    AnchorLine? Line,           // set ⇒ rendered on that line
    Author Author,              // Llm | User
    Thread Thread,
    bool MarkedForExport        // future GitHub sync flag
);

record AnchorLine(string File, Side Side, Range LineRange);
enum Side { Left, Right }

record Thread(Guid Id, List<ThreadMessage> Messages);
record ThreadMessage(Guid Id, MessageRole Role, string Content, DateTimeOffset CreatedAt);
```

### Annotation scope rules

`Annotation` carries an optional `SegmentId` and an optional `Line`. The four combinations:

- `Line != null, SegmentId == null` — line-anchored, segment-agnostic. Rendered on the line in every segment whose `Change` covers it. (In v1 the document only shows lines via segments; if no segment covers the line, the annotation does not render anywhere. A future "files view" would also surface it.)
- `Line != null, SegmentId != null` — line-anchored, scoped. Rendered on the line only when viewing that segment.
- `Line == null, SegmentId != null` — segment-level thread, rendered at the end of the segment.
- `Line == null, SegmentId == null` — PR-level thread, reached from the sticky header.

### `Change.Left` and `Change.Right`

Each side identifies an arbitrary `Region`: a file plus a line range. Either may be null, representing pure addition (only `Right`) or pure removal (only `Left`). When both are present, their files may differ — that is how cross-file moves are expressed. The renderer treats `Left → Right` as the visual direction "before → after" but the data does not bake that interpretation in.

## Analyzer (v1)

Single-shot LLM call. Deliberately minimal; richer variants are out of scope for v1.

**Input assembly** (server-side, before the LLM call):

1. Unified diff between `leftRef` and `rightRef` via LibGit2Sharp (`Diff.Compare<Patch>` with a context-line setting equivalent to `--unified=10`) — wide context so the LLM can reason about surrounding code and extract accurate line numbers.
2. For each changed file, the full content at `rightRef` (read via LibGit2Sharp blob lookup). Files over a per-file or aggregate size budget are truncated with a `[truncated]` marker (proposed thresholds: 200 KB per file, 1 MB aggregate). v1 does not attempt cleverness around budget.
3. PR title and body as metadata only ("the author described this PR as: …"). The LLM is instructed to derive segmentation from the diff itself, not the description.

**Prompt shape** (sketch; refined during implementation):

```
You are reviewing a code change. Group related edits into "change segments"
— coherent units of intent. Cross-file groupings are encouraged. Each segment
has a title, a markdown description, and a list of changes; each change has
an optional left side (file, line range) and an optional right side. A pure
addition omits the left side; a pure removal omits the right.

After segmentation, propose up to 3 review annotations per segment. Each
annotation is either line-anchored, segment-anchored, or PR-wide. Mark a
severity: info | nit | issue.

Return JSON matching the provided schema. No prose outside the JSON.

[Diff follows]
[File contents follow]
```

The schema is enforced via structured outputs. On parse failure, retry once with a "return only JSON" follow-up. On the second failure, surface an error in the UI and leave the session in a failed state.

**LLM client**: the official Anthropic beta C# SDK (`https://platform.claude.com/docs/en/api/sdks/csharp`).

**Model selection**: hard-coded default to the latest Opus 4.x at build time; overridable via `SMIFF_MODEL` env var.

**Size guardrail (v1)**: if the assembled prompt exceeds a conservative token estimate (~150K tokens by char-count proxy), refuse with a "PR too large for v1" error rather than attempt chunking.

## UI

A single full-width, top-to-bottom document. Each segment is a section. No persistent side panels. Threads expand inline; nothing slides in from the side.

**Page structure (top to bottom):**

- **Sticky header bar.** PR number, title, author, ref pair. One button: "💬 PR thread" (opens the PR-wide thread inline near the header).
- **Document body.** A list of segment sections in `Analysis.Segments` order. Each section:
  - **Section heading** — the segment title.
  - **Description paragraph** — rendered from the segment's markdown via `Markdig` server-side.
  - **Diff blocks** — one per `Change` in the segment, each labelled with the left and right ranges. Rendered with Monaco in diff mode for two-sided changes, or a single read-only Monaco editor for one-sided changes.
  - **Inline line annotations** — anchored annotations belonging to the segment render between or around their diff block, styled as cards with the LLM's comment plus their thread.
  - **Segment-level thread** — rendered at the end of the section.
- **Footer** — optional, can stay empty in v1.

**Threads:** always rendered expanded. Each thread shows its messages as a vertical list with a reply input box at the bottom. Submitting a reply calls the LLM with the relevant context (segment text, the change's code, full thread history). LLM tokens stream into the new assistant message via SignalR.

**File content fetching:** Monaco needs file content for each diff block. A server endpoint `GET /api/blob?ref=<sha>&path=<path>` reads the blob via LibGit2Sharp and returns the content. Results are cached per `(ref, path)` in process memory for the session lifetime.

**Mark-for-export:** the `MarkedForExport` flag exists in the data model but the UI control is hidden behind a feature flag (defaulted off in v1). It surfaces once GitHub sync is implemented.

## Startup, configuration, runtime

**CLI:**

```
smiff <pr-num>
```

No optional arguments in v1.

**Startup sequence:**

1. Verify cwd is inside a git repo (`Repository.Discover` from LibGit2Sharp). Exit with a clear error otherwise.
2. Verify `gh` is on `$PATH` and authenticated (`gh auth status`). Exit with instructions otherwise.
3. Verify `ANTHROPIC_API_KEY` env var is set. Exit with instructions otherwise.
4. Resolve PR: `gh pr view <num> --json` for title, author, base and head refs. If the refs aren't present in the local repo, fetch them — see Open Considerations for the fallback approach.
5. Pick a free ephemeral port (bind to `127.0.0.1:0`, read assigned port).
6. Start Kestrel. Print `Open: http://localhost:<port>` to stdout. Do not auto-open the browser.
7. Kick off the analyzer on a background task. The UI loads showing an "Analyzing…" placeholder and rerenders when the analysis completes.
8. Ctrl+C shuts everything down. Nothing to clean up.

**Configuration:** env vars only.

- `ANTHROPIC_API_KEY` — required.
- `SMIFF_MODEL` — optional model override.

## Open considerations

A few items not fully settled, called out for the implementation phase:

- **Markdown rendering trust boundary.** LLM-produced markdown is rendered through `Markdig` and shown to the user. We need to sanitize aggressively (no inline HTML, no script-allowing extensions). Standard Markdig configuration handles this if explicit.
- **Truncation marker.** When file content is truncated, the LLM should be told *what* was truncated. Marker format and the choice of "what to keep" is left to implementation, with a sensible default of "keep the regions overlapping the diff hunks plus N lines of context on each side".
- **Concurrency model for ChatService.** A single user clicking through threads quickly may have multiple in-flight LLM streams. The model is "one stream per thread, sequential within a thread, parallel across threads". Cancelling a stream when the user navigates away is desirable but not required for v1.
- **Fetching missing refs via LibGit2Sharp.** LibGit2Sharp can fetch refs from a remote, but credentialing is awkward — it doesn't transparently use the OS-level git credential helper or SSH agent. If a PR's head ref is missing locally and LibGit2Sharp's fetch fails on credentials, v1 falls back to a one-time `git fetch origin <ref>` shell-out, which inherits the user's normal git auth. All subsequent reads (blobs, diffs, ref resolution) stay on LibGit2Sharp.

## Future work

Captured here so we don't lose sight of the trajectory.

**Analyzer:**
- Agentic analyzer with tool access (read files, grep, follow imports, look at history) for deeper analysis.
- Streaming analysis: segments appear as the LLM produces them.
- Iterating with the LLM to refine segmentation — split, merge, edit, regenerate individual segments.
- Cost guardrails / chunking for very large PRs.
- Multi-provider LLM support.

**Workflow:**
- Re-analysis from within an open session, with stale-anchor handling for annotations.
- Disk persistence / session resume across `smiff` invocations.
- `smiff <base-ref>..<head-ref>` for reviewing local diffs without a GitHub PR.

**GitHub integration:**
- Sync `MarkedForExport` annotations to a GitHub PR review (`gh pr review` / GraphQL).
- Pull existing PR review comments into the session as additional context.

**UI polish:**
- "Mark for export" checkbox surfaced in the UI.
- Annotation re-anchoring when re-analysis moves things.
- Keyboard shortcuts, segment jump, search.
