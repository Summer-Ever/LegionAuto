import fs from 'node:fs';
import path from 'node:path';
import { spawn } from 'node:child_process';

export function readJson(file, fallback) {
  try {
    return JSON.parse(fs.readFileSync(file, 'utf8').replace(/^\uFEFF/, ''));
  } catch {
    return fallback;
  }
}

export function writeJson(file, obj) {
  fs.mkdirSync(path.dirname(file), { recursive: true });
  const tmp = `${file}.tmp`;
  fs.writeFileSync(tmp, `\uFEFF${JSON.stringify(obj, null, 2)}`, 'utf8');
  fs.renameSync(tmp, file);
}

// CommandLineToArgvW-ish splitting: enough for quoted paths + plain args.
export function splitArgs(cmdline) {
  const s = String(cmdline ?? '');
  const args = [];
  let i = 0;
  while (i < s.length) {
    while (i < s.length && (s[i] === ' ' || s[i] === '\t')) i++;
    if (i >= s.length) break;
    let cur = '';
    let inQuotes = false;
    while (i < s.length) {
      const c = s[i];
      if (c === '"') { inQuotes = !inQuotes; i++; continue; }
      if (!inQuotes && (c === ' ' || c === '\t')) break;
      cur += c;
      i++;
    }
    args.push(cur);
  }
  return args;
}

export function runProcess(command, args, opts = {}) {
  return new Promise((resolve) => {
    let child;
    try {
      child = spawn(command, args, {
        cwd: opts.cwd,
        windowsHide: true,
        stdio: opts.detach ? 'ignore' : ['ignore', 'pipe', 'pipe'],
      });
    } catch (e) {
      resolve({ code: -1, out: '', err: String(e?.message ?? e) });
      return;
    }
    if (opts.detach) {
      child.unref();
      resolve({ code: 0, out: '', err: '', detached: true });
      return;
    }
    let out = '';
    let err = '';
    child.stdout?.on('data', (d) => { out += d.toString(); });
    child.stderr?.on('data', (d) => { err += d.toString(); });
    child.on('error', (e) => resolve({ code: -1, out, err: `${err}${e?.message ?? e}` }));
    child.on('exit', (code) => resolve({ code: code ?? -1, out, err }));
  });
}

export async function isAdmin() {
  const r = await runProcess('powershell.exe', [
    '-NoProfile', '-NonInteractive', '-Command',
    '([Security.Principal.WindowsPrincipal][Security.Principal.WindowsIdentity]::GetCurrent()).IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)',
  ]);
  return (r.out || '').trim().toLowerCase() === 'true';
}

export async function currentUser() {
  const r = await runProcess('whoami.exe', []);
  return (r.out || '').trim();
}

export function sleep(ms) {
  return new Promise((r) => setTimeout(r, ms));
}
