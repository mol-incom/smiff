# CLAUDE.md

smiff is an LLM-driven semantic PR review tool: `analyze` runs the LLM and
writes an analysis JSON; `render` serves that analysis as a local Blazor Server
web page with Monaco diffs and per-annotation chat. .NET 10, `Microsoft.NET.Sdk.Web`.

## Seeing the web UI (do this when you change anything under `src/Smiff/Web/` or `wwwroot/`)

After editing the render UI, **look at the result** — don't assume it renders:

```
node tools/preview.mjs            # build, render a fixture, screenshot -> tools/preview.png
node tools/preview.mjs --no-build # skip the rebuild (faster for CSS/layout tweaks)
```

Then Read `tools/preview.png`. The fixture is a throwaway git repo whose two
commits cover every change kind (modified / added-lines / removed-lines /
renamed) plus annotations, so all UI states are on one page. The command also
prints a DOM snapshot (`diffEditors`, insert/delete decoration counts, …).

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

## Tests

`dotnet test`. Web components are covered with bunit. For the diff-rendering
decision specifically, `tests/Smiff.Tests/Web/ChangeBlockTests.cs` asserts which
JS function `ChangeBlock` invokes — a change with only one side's region (added
or removed lines) must still call `smiffMonaco.renderDiff`, never a single-file
editor.

## Conventions

- Commit after each completed unit of work (small, focused commits).
