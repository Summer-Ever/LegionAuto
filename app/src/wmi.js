import { runProcess } from './util.js';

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

export async function getPowerMode() {
  const script = [
    '$o = Get-WmiObject -Namespace root\\wmi -Class LENOVO_GAMEZONE_DATA -ErrorAction Stop;',
    '$r = $o.GetSmartFanMode();',
    '$r.Data',
  ].join(' ');
  const r = await ps(script);
  const v = (r.out || '').trim();
  const n = Number.parseInt(v, 10);
  return Number.isFinite(n) ? n : null;
}

export async function setPowerMode(mode) {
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
  return { ok: true, detail: `${name}(${value})` };
}
