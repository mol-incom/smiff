# Dev tools

Helpers for *seeing* the `smiff render` web UI while iterating on it. No npm
install — they use Node's built-ins and your local Chrome.

**Requirements:** Node ≥ 22 (global `WebSocket`/`fetch`) and Google Chrome.
Override the browser with `CHROME_BIN`; the default is the macOS path.

## `preview.mjs` — one-shot UI preview

```
node tools/preview.mjs            # build, render a fixture, screenshot, tear down
node tools/preview.mjs --no-build # skip the dotnet build (faster)
node tools/preview.mjs --out /tmp/x.png
```

Creates a throwaway git repo with two commits covering every change kind
(modified / added-lines / removed-lines / renamed) plus annotations, renders
that analysis, and writes `tools/preview.png` (gitignored). It prints a DOM
snapshot (`diffEditors`, decoration counts, …) so you can sanity-check the
render without opening the image.

Edit the UI, re-run, look at `tools/preview.png`.

## `shoot.mjs` — screenshot any local page

```
node tools/shoot.mjs <url> [out.png] [--wait <selector>] [--size WxH] [--full] [--timeout <ms>]
node tools/shoot.mjs http://localhost:5000/ out.png --wait .monaco-editor
```

Launches headless Chrome, waits for the selector, writes the PNG, and prints
the same DOM snapshot. `preview.mjs` builds on this; use it directly against
a server you already have running.
