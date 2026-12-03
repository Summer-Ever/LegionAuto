import { runProcess, readJson, writeJson } from './util.js';
import { STATE_FILE, LAST_SWITCH_FILE } from './paths.js';

const PS = 'powershell.exe';
const PS_ARGS = ['-NoProfile', '-NonInteractive', '-ExecutionPolicy', 'Bypass', '-Command'];

// LLT PowerModeState: 1 = Quiet, 2 = Balance, 3 = Performance
export const POWER_MODES = { quiet: 1, balanced: 2, performance: 3 };

function ps(script) {
  return runProcess(PS, [...PS_ARGS, script]);
}

export async function isAcOnline() {
  const script = [
    '$b = Get-CimInstance -Namespace root/wmi -ClassName BatteryStatus -ErrorAction SilentlyContinue;',
    "if ($b) { if ($b.PowerOnline) { 'AC' } else { 'BAT' } }",
    'else {',
    '  $w = Get-CimInstance -ClassName Win32_Battery -ErrorAction SilentlyContinue;',
    "  if ($w -and ($w.BatteryStatus -eq 2)) { 'AC' } else { 'BAT' }",
    '}',
  ].join(' ');
  const r = await ps(script);
  const v = (r.out || '').trim();
  if (v === 'AC') return true;
  if (v === 'BAT') return false;
  return null;
}

// WMI read requires admin. When the caller isn't elevated the read fails; fall
// back to the last known mode persisted by a successful read/set.
export async function getPowerMode() {
  const script = [
    '$o = Get-WmiObject -Namespace root\\wmi -Class LENOVO_GAMEZONE_DATA -ErrorAction Stop;',
    '$r = $o.GetSmartFanMode();',
    '$r.Data',
  ].join(' ');
  const r = await ps(script);
  const v = (r.out || '').trim();
  const n = Number.parseInt(v, 10);
  if (Number.isFinite(n)) {
    cachePowerMode(n);
    return n;
  }
  const cached = readJson(STATE_FILE, {}).powerMode;
  return Number.isFinite(cached) ? cached : null;
}

function cachePowerMode(mode) {
  try {
    const state = readJson(STATE_FILE, {});
    if (state.powerMode === mode) return;
    state.powerMode = mode;
    writeJson(STATE_FILE, state);
  } catch {
    /* state file is best-effort */
  }
}

// ctx describes who caused the change: { source: 'rule'|'manual'|'cli', rule, event }.
// It is persisted so the sampler can attribute the recorded switch.
export async function setPowerMode(mode, ctx = {}) {
  const name = String(mode || '').toLowerCase();
  const value = POWER_MODES[name];
  if (!value) {
    return { ok: false, detail: `未知电源模式: ${mode}（可选 quiet/balanced/performance）` };
  }
  const script = [
    '$o = Get-WmiObject -Namespace root\\wmi -Class LENOVO_GAMEZONE_DATA -ErrorAction Stop;',
    `$r = $o.SetSmartFanMode([uint32]${value});`,
    '$r.ReturnValue',
  ].join(' ');
  const r = await ps(script);
  const out = (r.out || '').trim();
  const err = (r.err || '').trim();
  if (r.code !== 0 || err) {
    const firstLine = (err || out).split(/\r?\n/).filter(Boolean)[0] || '未知错误';
    return { ok: false, detail: firstLine.slice(0, 300) };
  }
  cachePowerMode(value);
  writeLastSwitch(name, ctx);
  return { ok: true, detail: `${name}(${value})` };
}

function writeLastSwitch(modeName, ctx) {
  try {
    writeJson(LAST_SWITCH_FILE, {
      at: new Date().toISOString(),
      mode: modeName,
      source: ctx?.rule ? 'rule' : (ctx?.source || 'cli'),
      rule: ctx?.rule ?? null,
      event: ctx?.event ?? null,
    });
  } catch {
    /* attribution is best-effort */
  }
}
