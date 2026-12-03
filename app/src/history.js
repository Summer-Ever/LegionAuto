import fs from 'node:fs';
import path from 'node:path';
import os from 'node:os';
import { HISTORY_DIR, MODE_MAP_FILE } from './paths.js';
import { readJson, writeJson, runProcess } from './util.js';

export const DEFAULT_MODE_NAMES = { 1: '安静模式', 2: '均衡模式', 3: '野兽模式', 4: '自定义/超能' };
export const POWER_RAW = { quiet: 1, balanced: 2, performance: 3 };

const COLUMNS = ['时间', '事件', '原模式', '新模式', 'Thermal原始值', 'SmartFan原始值', '电源', '电量%', '风扇1转速', '风扇2转速', '前台进程', '窗口标题', '来源'];

export function loadModeNames() {
  const raw = readJson(MODE_MAP_FILE, null);
  const names = { ...DEFAULT_MODE_NAMES };
  if (raw && typeof raw === 'object') {
    for (const [k, v] of Object.entries(raw)) {
      const n = Number(k);
      if (Number.isFinite(n) && typeof v === 'string' && v.trim()) names[n] = v.trim();
    }
  }
  return names;
}

export function saveModeNames(updates) {
  const names = loadModeNames();
  for (const [k, v] of Object.entries(updates || {})) {
    const n = Number(k);
    if (Number.isFinite(n) && String(v).trim()) names[n] = String(v).trim();
  }
  writeJson(MODE_MAP_FILE, names);
  return names;
}

export function modeName(raw, names = loadModeNames()) {
  if (raw === null || raw === undefined || raw === '') return '读取失败';
  const n = Number(raw);
  return names[n] ?? `未知(${n})`;
}

export function dayKey(d = new Date()) {
  const y = d.getFullYear();
  const m = String(d.getMonth() + 1).padStart(2, '0');
  const day = String(d.getDate()).padStart(2, '0');
  return `${y}${m}${day}`;
}

export function csvPath(d = new Date()) {
  return path.join(HISTORY_DIR, `mode-${dayKey(d)}.csv`);
}

function parseLocalTime(value) {
  const m = /^(\d{4})-(\d{2})-(\d{2})[ T](\d{2}):(\d{2}):(\d{2})/.exec(String(value ?? ''));
  if (!m) return null;
  return new Date(Number(m[1]), Number(m[2]) - 1, Number(m[3]), Number(m[4]), Number(m[5]), Number(m[6]));
}

function formatLocalTime(d) {
  const p = (n) => String(n).padStart(2, '0');
  return `${d.getFullYear()}-${p(d.getMonth() + 1)}-${p(d.getDate())} ${p(d.getHours())}:${p(d.getMinutes())}:${p(d.getSeconds())}`;
}

function parseCsvLine(line) {
  const out = [];
  let cur = '';
  let inQuotes = false;
  for (let i = 0; i < line.length; i++) {
    const c = line[i];
    if (inQuotes) {
      if (c === '"') {
        if (line[i + 1] === '"') { cur += '"'; i++; } else { inQuotes = false; }
      } else {
        cur += c;
      }
    } else if (c === '"') {
      inQuotes = true;
    } else if (c === ',') {
      out.push(cur);
      cur = '';
    } else {
      cur += c;
    }
  }
  out.push(cur);
  return out;
}

function toRecord(fields, header) {
  const col = (name) => {
    const i = header.indexOf(name);
    return i >= 0 ? (fields[i] ?? '') : '';
  };
  const time = parseLocalTime(col('时间'));
  if (!time) return null;
  return {
    time,
    event: col('事件'),
    from: col('原模式'),
    to: col('新模式'),
    thermal: col('Thermal原始值'),
    fanRaw: col('SmartFan原始值'),
    power: col('电源'),
    battery: col('电量%'),
    fan1: col('风扇1转速'),
    fan2: col('风扇2转速'),
    proc: col('前台进程'),
    title: col('窗口标题'),
    source: col('来源'),
  };
}

export function readRecords(day = new Date()) {
  const d = day instanceof Date ? day : parseLocalTime(`${day} 00:00:00`);
  if (!d) return [];
  const file = csvPath(d);
  let text;
  try {
    text = fs.readFileSync(file, 'utf8').replace(/^\uFEFF/, '');
  } catch {
    return [];
  }
  const lines = text.split(/\r?\n/).filter((l) => l.trim().length > 0);
  if (lines.length < 2) return [];
  const header = parseCsvLine(lines[0]).map((s) => s.trim());
  const records = [];
  for (let i = 1; i < lines.length; i++) {
    const rec = toRecord(parseCsvLine(lines[i]), header);
    if (rec) records.push(rec);
  }
  records.sort((a, b) => a.time - b.time);
  return records;
}

function startOfDay(d) {
  return new Date(d.getFullYear(), d.getMonth(), d.getDate());
}

function addDays(d, n) {
  return new Date(d.getFullYear(), d.getMonth(), d.getDate() + n);
}

function cell(v) {
  return `"${String(v ?? '').replace(/"/g, '""')}"`;
}

function serializeCsv(records) {
  const header = COLUMNS.map((c) => `"${c}"`).join(',');
  const lines = records.map((r) => [
    formatLocalTime(r.time), r.event, r.from, r.to, r.thermal, r.fanRaw,
    r.power, r.battery, r.fan1, r.fan2, r.proc, r.title, r.source,
  ].map(cell).join(','));
  return `\uFEFF${header}\r\n${lines.join('\r\n')}${lines.length ? '\r\n' : ''}`;
}

export function writeDayRecords(day, records) {
  fs.mkdirSync(HISTORY_DIR, { recursive: true });
  fs.writeFileSync(csvPath(day), serializeCsv(records), 'utf8');
}

export function statsForDay(day = new Date(), now = new Date()) {
  const d = startOfDay(day instanceof Date ? day : parseLocalTime(`${day} 00:00:00`) || new Date());
  const all = readRecords(d);
  const nextDay = addDays(d, 1);
  const nextAll = readRecords(nextDay);
  const nextBoundary = nextAll.length ? nextAll[0].time : null;

  const byName = new Map();
  let totalSeconds = 0;
  for (let i = 0; i < all.length; i++) {
    const cur = all[i];
    if (cur.event === '停止') continue;
    let end;
    if (i + 1 < all.length) end = all[i + 1].time;
    else if (nextBoundary) end = nextBoundary;
    else {
      const dayEnd = addDays(d, 1);
      end = now < dayEnd ? now : dayEnd;
    }
    let seconds = (end - cur.time) / 1000;
    if (!Number.isFinite(seconds) || seconds < 0) seconds = 0;
    const name = cur.to || '未知';
    if (!byName.has(name)) byName.set(name, { name, seconds: 0, segments: 0, maxSeconds: 0 });
    const s = byName.get(name);
    s.seconds += seconds;
    s.segments += 1;
    if (seconds > s.maxSeconds) s.maxSeconds = seconds;
    totalSeconds += seconds;
  }

  const modes = [...byName.values()].sort((a, b) => b.seconds - a.seconds);
  for (const m of modes) m.percent = totalSeconds > 0 ? (m.seconds / totalSeconds) * 100 : 0;

  const last = all.length ? all[all.length - 1].time : null;
  return {
    day: dayKey(d),
    first: all.length ? all[0].time : null,
    last,
    switches: all.filter((r) => r.event === '切换').length,
    records: all.length,
    totalSeconds,
    staleHours: last ? (now - last) / 3600000 : 0,
    modes,
  };
}

export function todaySummary(now = new Date()) {
  const all = readRecords(now);
  return {
    switches: all.filter((r) => r.event === '切换').length,
    records: all.length,
    last: all.length ? all[all.length - 1] : null,
  };
}

export function readRecent(n = 20, now = new Date()) {
  const collected = [];
  let d = startOfDay(now);
  for (let i = 0; i < 14 && collected.length < n; i++) {
    collected.push(...readRecords(d));
    d = addDays(d, -1);
  }
  collected.sort((a, b) => a.time - b.time);
  return collected.slice(-n);
}

export function pruneHistory(days = 180, now = new Date()) {
  const cutoff = addDays(startOfDay(now), -days);
  let removed = 0;
  let entries = [];
  try {
    entries = fs.readdirSync(HISTORY_DIR);
  } catch {
    return { removed, kept: 0 };
  }
  for (const name of entries) {
    const m = /^mode-(\d{8})\.csv$/.exec(name);
    if (!m) continue;
    const fileDay = new Date(Number(m[1].slice(0, 4)), Number(m[1].slice(4, 6)) - 1, Number(m[1].slice(6, 8)));
    if (fileDay < cutoff) {
      try { fs.rmSync(path.join(HISTORY_DIR, name), { force: true }); removed++; } catch { }
    }
  }
  return { removed, kept: entries.length - removed };
}

export function importLegacy(fromDir) {
  let files = [];
  try {
    files = fs.readdirSync(fromDir).filter((n) => /^mode-\d{8}\.csv$/.test(n));
  } catch {
    return { ok: false, detail: `无法读取目录: ${fromDir}` };
  }
  if (!files.length) return { ok: false, detail: `目录中没有 mode-YYYYMMDD.csv: ${fromDir}` };
  let imported = 0;
  let appended = 0;
  for (const name of files) {
    const text = fs.readFileSync(path.join(fromDir, name), 'utf8').replace(/^\uFEFF/, '');
    const lines = text.split(/\r?\n/).filter((l) => l.trim().length > 0);
    if (lines.length < 2) continue;
    const header = parseCsvLine(lines[0]).map((s) => s.trim());
    const legacy = [];
    for (let i = 1; i < lines.length; i++) {
      const rec = toRecord(parseCsvLine(lines[i]), header);
      if (rec) legacy.push(rec);
    }
    if (!legacy.length) continue;
    const d = startOfDay(legacy[0].time);
    const target = csvPath(d);
    const keyOf = (r) => `${r.time.getTime()}|${r.event}|${r.to}`;
    const merged = fs.existsSync(target) ? readRecords(d) : [];
    const seen = new Set(merged.map(keyOf));
    let added = 0;
    for (const r of legacy) {
      if (r.source) continue;
      r.source = '历史导入';
      if (seen.has(keyOf(r))) continue;
      seen.add(keyOf(r));
      merged.push(r);
      added++;
    }
    if (!added) continue;
    merged.sort((a, b) => a.time - b.time);
    writeDayRecords(d, merged);
    imported++;
    appended += added;
  }
  return { ok: true, files: imported, rows: appended };
}

export function defaultLegacyDir() {
  return path.join(os.homedir(), 'Documents', 'LegionModeLog', 'logs');
}

export async function samplerRunning() {
  // Exclude the querying shell itself: its -Command line also contains the script name.
  const script = "$c = @(Get-CimInstance Win32_Process -Filter \"Name='powershell.exe'\" -ErrorAction SilentlyContinue | Where-Object { $_.ProcessId -ne $PID -and $_.CommandLine -like '*ModeSampler.ps1*' }).Count; if ($c -gt 0) { '1' } else { '0' }";
  const r = await runProcess('powershell.exe', ['-NoProfile', '-NonInteractive', '-Command', script]);
  return (r.out || '').trim() === '1';
}

export function formatSpan(seconds) {
  const s = Math.max(0, Math.round(seconds));
  if (s >= 3600) return `${Math.floor(s / 3600)}小时${String(Math.floor((s % 3600) / 60)).padStart(2, '0')}分`;
  if (s >= 60) return `${Math.floor(s / 60)}分${String(s % 60).padStart(2, '0')}秒`;
  return `${s}秒`;
}
