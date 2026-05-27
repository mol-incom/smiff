// One-shot preview of the `smiff render` web UI.
//
// Builds the app, lays out a throwaway directory of plain files (no git) as
// <dir>/<ref>/<path> that exercises every change kind (modified / added-lines /
// removed-lines / renamed) plus annotations, renders it via `render
// --source-dir`, screenshots it to tools/preview.png, and tears everything
// down. Run it after editing the UI to see the result.
//
//   node tools/preview.mjs [--no-build] [--serve] [--out <file.png>]
import fs from 'node:fs';
import os from 'node:os';
import path from 'node:path';
import crypto from 'node:crypto';
import { spawn } from 'node:child_process';
import { fileURLToPath } from 'node:url';
import { shoot } from './shoot.mjs';

const REPO = path.resolve(path.dirname(fileURLToPath(import.meta.url)), '..');
const DLL = path.join(REPO, 'src/Smiff/bin/Debug/net10.0/Smiff.dll');

const args = process.argv.slice(2);
const noBuild = args.includes('--no-build');
const serve = args.includes('--serve');
const out = (() => { const i = args.indexOf('--out'); return i >= 0 ? args[i + 1] : path.join(REPO, 'tools/preview.png'); })();

const run = (cmd, cmdArgs, opts = {}) => new Promise((res, rej) => {
  const p = spawn(cmd, cmdArgs, { stdio: 'inherit', ...opts });
  p.on('exit', code => code === 0 ? res() : rej(new Error(`${cmd} exited ${code}`)));
});

// --- fixture content -------------------------------------------------------
const calcV1 = `namespace Demo;

public static class Calculator
{
    // Adds two numbers and rounds to two decimals.
    public static decimal Add(decimal a, decimal b)
    {
        var sum = a + b;
        return decimal.Round(sum, 2);
    }

    public static decimal Subtract(decimal a, decimal b)
    {
        return decimal.Round(a - b, 2);
    }

    public static decimal Divide(decimal a, decimal b)
    {
        if (b == 0) throw new DivideByZeroException();
        return decimal.Round(a / b, 2);
    }
}
`;
const calcV2 = `namespace Demo;

public static class Calculator
{
    // Adds two numbers using banker's rounding to two decimals.
    public static decimal Add(decimal a, decimal b)
    {
        var sum = a + b;
        return decimal.Round(sum, 2, MidpointRounding.ToEven);
    }

    public static decimal Subtract(decimal a, decimal b)
    {
        return decimal.Round(a - b, 2);
    }

    public static decimal Divide(decimal a, decimal b)
    {
        if (b == 0) throw new DivideByZeroException();
        return decimal.Round(a / b, 2);
    }

    // Added: multiply with the same rounding contract as the others.
    public static decimal Multiply(decimal a, decimal b)
    {
        return decimal.Round(a * b, 2, MidpointRounding.ToEven);
    }
}
`;
const legacy = `namespace Demo;

// Legacy shim kept only for the v0 API. Slated for removal.
public static class Legacy
{
    public static decimal Add(decimal a, decimal b) => a + b;
    public static decimal Sub(decimal a, decimal b) => a - b;
    public static decimal Mul(decimal a, decimal b) => a * b;
    public static decimal Div(decimal a, decimal b) => a / b;
}
`;
const oldName = `namespace Demo;

public sealed class OldName
{
    public string Greet(string who) => $"hello {who}";
}
`;
const newName = `namespace Demo;

public sealed class NewName
{
    public string Greet(string who) => $"hello, {who}!";
    public string Farewell(string who) => $"bye {who}";
}
`;

const uuid = () => crypto.randomUUID();
const now = new Date().toISOString();
const region = (file, from, to) => ({ File: file, LineRange: { FromLine: from, ToLine: to } });
const thread = (role, content) => ({ Id: uuid(), Messages: content ? [{ Id: uuid(), Role: role, Content: content, CreatedAt: now }] : [] });

function buildAnalysis(repoPath, leftRef, rightRef) {
  const seg1 = uuid(), seg2 = uuid();
  return {
    Version: 1,
    Subject: {
      RepoPath: repoPath, LeftRef: leftRef, RightRef: rightRef,
      Source: { Kind: 'GitHubPr', Title: 'Demo: tidy up Calculator', Author: 'preview', PrNumber: 42, Body: 'Fixture PR for layout preview.' },
    },
    Analysis: {
      Status: 'Done',
      Segments: [
        {
          Id: seg1, Title: 'Use banker’s rounding in Calculator.Add',
          Description: 'Switches `Add` to `MidpointRounding.ToEven` so half-cent sums round consistently.',
          Changes: [{ Left: region('src/Calculator.cs', 5, 9), Right: region('src/Calculator.cs', 5, 9) }],
          SegmentThread: thread('User', null),
        },
        {
          Id: seg2, Title: 'Add Calculator.Multiply',
          Description: 'New helper mirroring the rounding contract of the other operations.',
          Changes: [{ Left: null, Right: region('src/Calculator.cs', 26, 30) }],
          SegmentThread: thread('User', null),
        },
        {
          Id: uuid(), Title: 'Drop the Legacy shim',
          Description: 'Removes the unused v0 compatibility class.',
          Changes: [{ Left: region('src/Legacy.cs', 1, 12), Right: null }],
          SegmentThread: thread('User', null),
        },
        {
          Id: uuid(), Title: 'Rename OldName → NewName',
          Description: 'Renames the class and extends its API.',
          Changes: [{ Left: region('src/OldName.cs', 1, 6), Right: region('src/NewName.cs', 1, 7) }],
          SegmentThread: thread('User', null),
        },
      ],
      Error: null,
    },
    Annotations: [
      { Id: uuid(), SegmentId: seg1, Line: { File: 'src/Calculator.cs', Side: 'Right', LineRange: { FromLine: 8, ToLine: 8 } },
        Author: 'Llm', Thread: thread('Assistant', 'Banker’s rounding avoids upward bias on repeated half-cent sums — good call.'), MarkedForExport: true },
      { Id: uuid(), SegmentId: seg2, Line: null,
        Author: 'User', Thread: thread('User', 'Should Multiply guard against overflow for large decimals?'), MarkedForExport: false },
      { Id: uuid(), SegmentId: null, Line: null,
        Author: 'User', Thread: thread('User', 'Overall this is a clean tidy-up. Ship after the overflow question is resolved.'), MarkedForExport: false },
    ],
  };
}

// --- orchestration ---------------------------------------------------------
let render;
let serving = false;
let cleanedUp = false;
const srcDir = fs.realpathSync(fs.mkdtempSync(path.join(os.tmpdir(), 'smiff-preview-src-')));
const jsonPath = path.join(os.tmpdir(), `smiff-preview-${process.pid}.json`);

function cleanup() {
  if (cleanedUp) return;
  cleanedUp = true;
  if (render) render.kill('SIGTERM');
  fs.rmSync(srcDir, { recursive: true, force: true });
  fs.rmSync(jsonPath, { force: true });
}

// Write <srcDir>/<ref>/<rel>. The disk source repo serves blobs by (ref, path),
// so two ref dirs stand in for two commits — no git needed.
const write = (ref, rel, content) => {
  const full = path.join(srcDir, ref, rel);
  fs.mkdirSync(path.dirname(full), { recursive: true });
  fs.writeFileSync(full, content);
};

try {
  if (!noBuild) await run('dotnet', ['build', path.join(REPO, 'src/Smiff/Smiff.csproj'), '-nologo', '-v:q']);
  if (!fs.existsSync(DLL)) throw new Error(`built DLL not found at ${DLL} (drop --no-build?)`);

  const [leftRef, rightRef] = ['left', 'right'];

  // Two sides exercising every change kind. The asymmetry is what matters:
  // Legacy.cs / OldName.cs exist only on the left, NewName.cs only on the
  // right — so the missing side's blob fetch 404s -> empty, and Monaco renders
  // it as all-removed / all-added. (Calculator.cs is present both sides:
  // modified, with the added Multiply method.) Keep this one-sided realism —
  // a fixture that writes every file to both sides hides one-sided bugs.
  write(leftRef, 'src/Calculator.cs', calcV1);
  write(leftRef, 'src/Legacy.cs', legacy);
  write(leftRef, 'src/OldName.cs', oldName);
  write(rightRef, 'src/Calculator.cs', calcV2);
  write(rightRef, 'src/NewName.cs', newName);

  // RepoPath is unused in --source-dir mode (the .git check is skipped); pass a
  // placeholder so it's obvious this fixture has no repo.
  fs.writeFileSync(jsonPath, JSON.stringify(
    buildAnalysis('<disk fixture: no git repo>', leftRef, rightRef), null, 2));

  // start render with git out of the loop, and grab the port it prints
  const url = await new Promise((res, rej) => {
    render = spawn('dotnet', [DLL, 'render', jsonPath, '--source-dir', srcDir], { stdio: ['ignore', 'pipe', 'pipe'] });
    const to = setTimeout(() => rej(new Error('render did not start within 60s')), 60000);
    render.stdout.on('data', d => {
      const m = String(d).match(/Open:\s*(http:\/\/\S+)/);
      if (m) { clearTimeout(to); res(m[1]); }
    });
    render.stderr.on('data', d => process.stderr.write(d));
    render.on('exit', c => rej(new Error(`render exited early (${c})`)));
  });

  if (serve) {
    serving = true; // keep the server up for the user; teardown moves to the signal handler
    for (const sig of ['SIGINT', 'SIGTERM']) process.on(sig, () => { cleanup(); process.exit(0); });
    console.log(`\nServing the example analysis — open in your browser:\n\n    ${url}\n\nPress Ctrl+C to stop.`);
    await new Promise(() => {}); // run until interrupted
  }

  const { snapshot } = await shoot({ url: url.replace('localhost', '127.0.0.1'), out, wait: '.monaco-editor', full: true, size: '1500x1600' });
  console.log(`\npreview written to ${out}`);
  console.log('snapshot:', JSON.stringify(snapshot));
} finally {
  if (!serving) cleanup();
}
