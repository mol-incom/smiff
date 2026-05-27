# CLAUDE.md

smiff is an LLM-driven semantic PR review tool: `analyze` runs the LLM and
writes an analysis JSON; `render` serves that analysis as a local Blazor Server
web page with Monaco diffs and per-annotation chat. .NET 10, `Microsoft.NET.Sdk.Web`.

## Seeing the web UI (do this when you change anything under `src/Smiff/Web/` or `wwwroot/`)

After editing the render UI, **look at the result** — don't assume it renders:

```
node tools/preview.mjs            # build, render a fixture, screenshot -> tools/preview.png
node tools/preview.mjs --no-build # skip the rebuild (faster for CSS/layout tweaks)
node tools/preview.mjs --serve    # keep it running; open the printed URL in a browser (for humans)
```

Then Read `tools/preview.png`. The fixture is a throwaway directory of plain
files laid out as `<dir>/<ref>/<path>` (no git — rendered via `render
--source-dir`) whose two sides cover every change kind (modified / added-lines /
removed-lines / renamed) plus annotations, so all UI states are on one page. A
file present on only one side (so its missing-side blob 404s → empty) is what
produces the all-added / all-removed states — keep that asymmetry. The command
also prints a DOM snapshot (`diffEditors`, insert/delete decoration counts, …).

`node tools/shoot.mjs <url> [out.png] --wait <selector>` screenshots any
already-running server (e.g. a live `smiff render`). Both tools need Node ≥ 22
and Chrome (`$CHROME_BIN` overrides the path) and are allowlisted in
`.claude/settings.json`, so they run without permission prompts. See
`tools/README.md`.

## Running smiff

Run the **compiled DLL**, not `dotnet run`. `dotnet run` forces the Development
environment via `launchSettings.json` (and resets cwd via the Web SDK's
`RunWorkingDirectory`), which hides Production-only behaviour such as static web
assets not loading. The shipped path is Production:

```
dotnet build
dotnet src/Smiff/bin/Debug/net10.0/Smiff.dll render <analysis.json>
```

`RenderCommand` calls `UseStaticWebAssets()` explicitly because of this.

To render **without git** (e.g. on a machine that doesn't have the repo), point
render at a directory of plain files laid out as `<dir>/<ref>/<path>`:

```
dotnet src/Smiff/bin/Debug/net10.0/Smiff.dll render <analysis.json> --source-dir <dir>
```

This skips the `.git` check and serves blob content via `DiskSourceRepository`
instead of `GitSourceRepository`. Blob content is read by `(ref, path)` through
`ISourceRepository` — the only git seam the render path uses.

## Tests & verifying UI work

`dotnet test`. Web components are covered with bunit.

**Guard render-decision logic with a bunit interop test, not just eyeballs.**
When a component chooses *which* JS function to call (or with which args),
assert that choice in bunit (`JSRuntimeMode.Loose` records the invocation).
`tests/Smiff.Tests/Web/ChangeBlockTests.cs` is the template: for every change
kind — two-sided, added-only (Right), removed-only (Left), renamed — it asserts
`ChangeBlock` invokes `smiffMonaco.renderDiff` (never a single-file editor) with
the expected `(elementId, leftRef, leftPath, rightRef, rightPath)`. This is the
fast hermetic guard; `node tools/preview.mjs` is the visual confirm. Extend
these tests whenever you touch that decision.

**Debugging a "render is wrong" report: screenshot the real instance first.**
Run `node tools/shoot.mjs <url>` against the actual failing `smiff render`
before building a repro. A hand-built fixture that populates *both* diff sides
hides one-sided-change bugs (this exact blind spot once cost two wrong fixes) —
so `preview.mjs`'s fixture deliberately includes added-only and removed-only
changes. The DOM snapshot it prints (`diffEditors`, decoration counts) tells you
which render path actually ran.

## Conventions

- Commit after each completed unit of work (small, focused commits).
