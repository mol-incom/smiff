// Screenshot a local web page with headless Chrome (no npm deps).
//
// Launches its own headless Chrome, drives it over the DevTools Protocol,
// waits for a selector to appear, writes a PNG, and prints a compact DOM
// snapshot (editor / decoration counts) useful for both layout work and
// bug-hunting.
//
//   node tools/shoot.mjs <url> [out.png] [--wait <selector>] [--size WxH] [--full] [--timeout <ms>]
//
// Chrome binary: $CHROME_BIN, else the macOS default.
import fs from 'node:fs';
import os from 'node:os';
import path from 'node:path';
import { spawn } from 'node:child_process';
import { pathToFileURL } from 'node:url';

const CHROME = process.env.CHROME_BIN
  || '/Applications/Google Chrome.app/Contents/MacOS/Google Chrome';

const SNAPSHOT_EXPR = `(() => {
  const q = s => document.querySelectorAll(s).length;
  return {
    hasMonaco: typeof window.monaco !== 'undefined',
    monacoEditors: q('.monaco-editor'),
    diffEditors: q('.monaco-diff-editor'),
    changeBlocks: q('.change-block'),
    mountDivs: q('.monaco-mount'),
    hiddenRegions: q('.diff-hidden-lines'),
    insertDecos: q('.line-insert') + q('.char-insert'),
    deleteDecos: q('.line-delete') + q('.char-delete'),
    annotationCards: q('.annotation-card'),
    bodyTextLen: document.body ? document.body.innerText.length : 0,
  };
})()`;

const sleep = ms => new Promise(r => setTimeout(r, ms));

export async function shoot({ url, out = 'shot.png', wait = null, size = '1500x1000', full = false, timeout = 25000 }) {
  const [w, h] = size.split('x').map(Number);
  const profile = fs.mkdtempSync(path.join(os.tmpdir(), 'shoot-chrome-'));
  const chrome = spawn(CHROME, [
    '--headless=new', '--disable-gpu', '--hide-scrollbars', '--no-first-run',
    `--remote-debugging-port=0`, `--user-data-dir=${profile}`,
    `--window-size=${w},${h}`, 'about:blank',
  ], { stdio: 'ignore' });

  try {
    // Chrome writes the chosen port to DevToolsActivePort once it is ready.
    const portFile = path.join(profile, 'DevToolsActivePort');
    let port = null;
    for (let i = 0; i < 100 && port === null; i++) {
      await sleep(100);
      if (fs.existsSync(portFile)) port = fs.readFileSync(portFile, 'utf8').split('\n')[0].trim();
    }
    if (!port) throw new Error('Chrome did not expose a DevTools port');

    const targets = await (await fetch(`http://127.0.0.1:${port}/json`)).json();
    const page = targets.find(t => t.type === 'page') || targets[0];
    const ws = new WebSocket(page.webSocketDebuggerUrl);
    let id = 0;
    const pending = new Map();
    const send = (method, params = {}) => new Promise(res => {
      const mid = ++id; pending.set(mid, res);
      ws.send(JSON.stringify({ id: mid, method, params }));
    });
    ws.addEventListener('message', ev => {
      const m = JSON.parse(ev.data);
      if (m.id && pending.has(m.id)) { pending.get(m.id)(m.result); pending.delete(m.id); }
    });
    await new Promise(res => ws.addEventListener('open', res));
    await send('Page.enable');
    await send('Runtime.enable');
    await send('Page.navigate', { url });

    const deadline = Date.now() + timeout;
    if (wait) {
      let found = false;
      while (Date.now() < deadline) {
        await sleep(400);
        const r = await send('Runtime.evaluate', {
          returnByValue: true, expression: `document.querySelectorAll(${JSON.stringify(wait)}).length`,
        });
        if ((r.result?.value || 0) > 0) { found = true; break; }
      }
      if (!found) console.warn(`shoot: selector ${wait} never appeared within ${timeout}ms`);
    } else {
      await sleep(1500);
    }
    await sleep(1200); // let layout settle

    const snap = await send('Runtime.evaluate', { returnByValue: true, expression: SNAPSHOT_EXPR });
    const shotRes = await send('Page.captureScreenshot', { format: 'png', captureBeyondViewport: full });
    fs.writeFileSync(out, Buffer.from(shotRes.data, 'base64'));
    ws.close();
    return { out, snapshot: snap.result?.value };
  } finally {
    chrome.kill();
    // Chrome may still be flushing its profile dir as we tear down; retry and
    // swallow — it is a tmp dir, so a leftover is harmless.
    try { fs.rmSync(profile, { recursive: true, force: true, maxRetries: 5, retryDelay: 150 }); }
    catch { /* best effort */ }
  }
}

async function cli() {
  const args = process.argv.slice(2);
  if (args.length === 0 || args[0].startsWith('--')) {
    console.error('usage: node tools/shoot.mjs <url> [out.png] [--wait <selector>] [--size WxH] [--full] [--timeout <ms>]');
    process.exit(1);
  }
  const opts = { url: args[0] };
  if (args[1] && !args[1].startsWith('--')) opts.out = args[1];
  for (let i = 0; i < args.length; i++) {
    if (args[i] === '--wait') opts.wait = args[++i];
    else if (args[i] === '--size') opts.size = args[++i];
    else if (args[i] === '--timeout') opts.timeout = Number(args[++i]);
    else if (args[i] === '--full') opts.full = true;
  }
  const { out, snapshot } = await shoot(opts);
  console.log(`wrote ${out}`);
  console.log('snapshot:', JSON.stringify(snapshot));
}

if (import.meta.url === pathToFileURL(process.argv[1]).href) {
  cli().catch(e => { console.error(e); process.exit(1); });
}
