# Source repository abstraction (`ISourceRepository`)

**Date:** 2026-05-27
**Status:** Approved — ready for implementation plan

## Goal

Make it possible to run the **render** path without a real git repository on
disk, primarily so render-side behaviour can be tested without standing up a
full `TempGitRepo`. Git stays the production default; we only add a seam and a
non-git implementation behind it.

Decoupling **analyze** from git is explicitly out of scope here (a likely
follow-up task). Analyze keeps talking to git concretely.

## Background: where git touches render today

At render time git is used in exactly one place: the `/api/blob` endpoint calls
`RepoService.ReadBlob(ref, path)` to return a file's full text, which Monaco
then diffs client-side. `DiffProvider` is registered in `RenderCommand` but is
**never injected** by any render component — the diff is computed in the
browser, not on the server. So the entire render-time git surface is one method:
content by `(ref, path)`.

`LeftRef` / `RightRef` in an analysis file are full commit SHAs
(`baseRefOid` / `headRefOid` from `gh pr view`), so they contain no path
separators — a `<root>/<ref>/<path>` disk layout is unambiguous.

## The interface

New interface in `Smiff.Core`, deliberately minimal now and designed to grow as
analyze is decoupled later:

```csharp
public interface ISourceRepository
{
    /// <summary>
    /// Full text of <paramref name="path"/> as it exists at
    /// <paramref name="ref"/>, or null if the file is absent at that ref.
    /// </summary>
    string? ReadFile(string @ref, string path);
}
```

`ReadFile` replaces the current `ReadBlob` name ("blob" is git jargon; the
interface is general). `ResolveRef`, unified-diff, and changed-paths stay as
concrete git-only members for now — they are analyze-only and join the interface
when analyze is decoupled.

## Implementations

### `GitSourceRepository : ISourceRepository, IDisposable`

Today's `RepoService`, renamed. Same LibGit2Sharp internals. Implements
`ReadFile` (the renamed `ReadBlob`). Retains as concrete (non-interface) members,
used by analyze and `DiffProvider`:

- `static string? Discover(string startPath)`
- `string? ResolveRef(string refOrSha)`
- `string RepoPath { get; }`
- `internal Repository UnderlyingRepo` (consumed by `DiffProvider`)

### `DiskSourceRepository : ISourceRepository`

New, no git, no disposal. Constructed with a root directory.

- `ReadFile(ref, path)` reads `<root>/<ref>/<path>`; returns the text if the
  file exists, else null.
- Path safety: normalize the combined path and confirm it stays under `root`;
  if it escapes (e.g. via `..`), return null rather than reading. This mirrors
  the "not found" contract and backstops the endpoint's own guard.

A test fixture is then just plain files: `root/<left-sha>/foo.cs`,
`root/<right-sha>/foo.cs` — written with `File.WriteAllText`, no git.

## Render wiring (`RenderCommand`)

- Parse a new optional `--source-dir <dir>` argument (alongside the existing
  `--port`).
- **With `--source-dir`:** register `ISourceRepository` =
  `DiskSourceRepository(dir)`; validate `dir` exists (fail fast with a clear
  message, mirroring the existing repo-not-found error); **skip** the `.git`
  existence check.
- **Without it (default/production):** register `ISourceRepository` =
  `GitSourceRepository(file.Subject.RepoPath)`; keep the existing `.git` check.
- `BlobEndpoint` is changed to take `ISourceRepository` instead of
  `RepoService`, and calls `ReadFile`.
- **Remove the `DiffProvider` singleton registration** from `RenderCommand`: it
  is dead in the render graph and is the last concrete-git coupling there.
- **LLM provider cwd:** `ResolveLlmProviderAsync` is currently called with
  `file.Subject.RepoPath` as its working directory. That path may not exist on
  this machine in `--source-dir` mode (the repo is deliberately absent), and the
  cwd is only used to spawn `claude --version` for the `claude-cli` provider. So
  in `--source-dir` mode, pass the source dir (guaranteed to exist) as the cwd
  instead of `Subject.RepoPath`. Default mode is unchanged.

## Analyze (`AnalyzeCommand`) — behaviour unchanged

Only the rename touches it: `new RepoService(...)` → `new GitSourceRepository(...)`,
`repo.ReadBlob(...)` → `repo.ReadFile(...)`. It still uses `Discover`,
`ResolveRef`, and `DiffProvider` concretely.

## Data flow (render) — unchanged externally

Browser → `GET /api/blob?ref=&path=` → `BlobEndpoint` →
`ISourceRepository.ReadFile(ref, path)` → text (200) or 404. The endpoint's
existing traversal guard (reject `..` / rooted paths) stays. Only the backing
implementation is now swappable.

## Error handling

- `DiskSourceRepository.ReadFile`: missing file → null → 404 (same contract as
  git "not found"). Path escaping `root` → null.
- `--source-dir` pointing at a non-existent directory → fail before starting the
  web app, with a clear message.
- Default git mode behaves exactly as today.

## Testing

- **New `DiskSourceRepositoryTests`**: build a temp dir of plain `<ref>/<path>`
  files (no git); assert `ReadFile` returns content, returns null for an unknown
  path and an unknown ref, and refuses a traversal path. This is the
  "test render's content source without a full git repo" payoff.
- **`RepoServiceTests` / `DiffProviderTests`** → renamed to target
  `GitSourceRepository`; they keep `TempGitRepo`, since testing the *git*
  implementation legitimately requires git.
- **One `BlobEndpoint`-level test** backed by `DiskSourceRepository` proving the
  render seam serves blobs (200 + body) and 404s a missing path — end-to-end
  with no git.
- bunit Web tests (`ChangeBlockTests`, etc.) unchanged — they already mock JS
  interop and never reach the source repository.

## Out of scope

- Decoupling analyze from git (`Discover` / `ResolveRef` / `DiffProvider`).
- Bundling blob snapshots into the analysis file / making analysis files
  portable. (Render still resolves content from git or a `--source-dir`, not
  from the JSON.)
- Any change to the analysis file format or version.
