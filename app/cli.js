#!/usr/bin/env node
import fs from 'node:fs';
import path from 'node:path';
import { spawn } from 'node:child_process';
import { LOG_FILE, PAUSE_FILE, STATE_FILE, HISTORY_DIR, SAMPLER_PS, DATA_DIR } from './src/paths.js';
import { readJson, isAdmin } from './src/util.js';
import { loadRules, saveRules, findRule, createRule, describeActions, TRIGGERS } from './src/rules.js';
import { handleTrigger, EVENTS } from './src/triggers.js';
import { install, uninstall, status } from './src/install.js';
import { migrateLlt } from './src/migrate.js';
import { getPowerMode, setPowerMode, POWER_MODES } from './src/wmi.js';
import { taskExists, startLoggerTask, stopLoggerTask, LOGGER_TASK_NAME } from './src/scheduler.js';
import {
  statsForDay, readRecent, todaySummary, loadModeNames, saveModeNames,
  pruneHistory, importLegacy, defaultLegacyDir, samplerRunning, formatSpan,
} from './src/history.js';

const HELP = `
LegionAuto - 联想拯救者自动化（LLT 自动化替代方案）

用法: node cli.js <命令>

  install                     安装（注册计划任务）
  uninstall [--purge]         卸载（删除计划任务，--purge 同时删除配置）
  status [--json]             查看运行状态
  pause | resume              暂停/恢复自动化（计划任务保留）

  rule list                   列出规则
  rule add ...                添加规则
      --name <名称> --trigger <${TRIGGERS.join('|')}>
      [--exclusive] [--run-on-startup] [--disabled] [--note <备注>]
      [--run <命令> [--args <参数>] [--no-wait]]...
      [--power <quiet|balanced|performance>]...
  rule remove <id|名称>       删除规则
  rule enable|disable <id|名称>
  rule run <id|名称>          手动执行规则

  trigger <${EVENTS.join('|')}> [--dry-run]
                              手动触发事件（计划任务用，也可调试）
  ac                          查看当前电源状态

  migrate-llt [--dry-run] [--replace]
                              从 LLT automation.json 迁移规则

  power get                   读取当前性能模式
  power set <quiet|balanced|performance>

  history status              性能模式记录器状态与今日概况
  history recent [-n 20]      最近的模式切换记录
  history stats [--day 2026-12-03] [--json]
                              各模式累计时长 / 占比 / 段数
  history probe               实时打印 WMI 原始值（校准用，Ctrl+C 退出）
  history names [--set 1=安静模式 ...]
                              查看/修改原始值对应的模式名称
  history start | stop        启动/停止记录器计划任务（需管理员）
  history import [--from <目录>]
                              导入旧版 LegionModeLog 的 CSV
  history prune [--days 180]  删除过旧的历史文件
  history path                显示历史数据目录

  log [-n 30]                 查看最近日志
`;

function parseFlags(args) {
  const flags = {};
  const rest = [];
  for (let i = 0; i < args.length; i++) {
    const a = args[i];
    if (a.startsWith('--')) {
      const key = a.slice(2);
      const next = args[i + 1];
      if (next !== undefined && !next.startsWith('--')) {
        if (flags[key] === undefined) flags[key] = next;
        else flags[key] = [].concat(flags[key], next);
        i++;
      } else {
        flags[key] = true;
      }
    } else {
      rest.push(a);
    }
  }
  return { flags, rest };
}

function need(value, message) {
  if (value === undefined || value === '') throw new Error(message);
  return value;
}

function parseRuleAdd(args) {
  const rule = { actions: [] };
  let lastRun = null;
  const next = (i) => {
    const v = args[i + 1];
    if (v === undefined || v.startsWith('--')) throw new Error(`${args[i]} 缺少参数值`);
    return v;
  };
  for (let i = 0; i < args.length; i++) {
    const a = args[i];
    if (a === '--name') { rule.name = next(i); i++; }
    else if (a === '--trigger') { rule.trigger = next(i); i++; }
    else if (a === '--exclusive') rule.exclusive = true;
    else if (a === '--run-on-startup') rule.runOnStartup = true;
    else if (a === '--disabled') rule.enabled = false;
    else if (a === '--note') { rule.note = next(i); i++; }
    else if (a === '--power') {
      rule.actions.push({ type: 'power-mode', mode: next(i) });
      lastRun = null;
      i++;
    } else if (a === '--run') {
      lastRun = { type: 'run', command: next(i), args: '', silent: true, wait: true };
      rule.actions.push(lastRun);
      i++;
    } else if (a === '--args') {
      if (!lastRun) throw new Error('--args 必须紧跟在 --run 之后');
      lastRun.args = next(i);
      i++;
    } else if (a === '--no-wait') {
      if (!lastRun) throw new Error('--no-wait 必须紧跟在 --run 之后');
      lastRun.wait = false;
    } else {
      throw new Error(`未知参数: ${a}`);
    }
  }
  return rule;
}

async function main() {
  const argv = process.argv.slice(2);
  const [cmd, ...rest] = argv;

  if (!cmd || cmd === 'help' || cmd === '--help' || cmd === '-h') {
    console.log(HELP.trim());
    return;
  }

  if (cmd === 'install') {
    const r = await install();
    console.log(r.ok ? '安装完成' : '安装失败');
    r.steps?.forEach((s) => console.log(`  - ${s}`));
    r.tasks?.forEach((t) => console.log(`  ${t.ok ? '[OK]  ' : '[FAIL]'} ${t.name}  ${t.detail}`));
    if (r.detail) console.log(`  ${r.detail}`);
    process.exitCode = r.ok ? 0 : 1;
    return;
  }

  if (cmd === 'uninstall') {
    const { flags } = parseFlags(rest);
    const r = await uninstall({ purge: Boolean(flags.purge) });
    console.log(r.ok ? '卸载完成' : '卸载未完全成功');
    r.tasks?.forEach((t) => console.log(`  ${t.ok ? '[OK]  ' : '[FAIL]'} ${t.name}  ${t.detail}`));
    if (r.purged) console.log('  已删除配置与日志目录');
    if (r.detail) console.log(`  ${r.detail}`);
    process.exitCode = r.ok ? 0 : 1;
    return;
  }

  if (cmd === 'status') {
    const { flags } = parseFlags(rest);
    if (flags.brief) {
      const doc = loadRules();
      const state = readJson(STATE_FILE, {});
      const powerMode = await getPowerMode();
      console.log(`rules=${doc.rules.length}`);
      console.log(`enabled=${doc.rules.filter((r) => r.enabled).length}`);
      console.log(`paused=${fs.existsSync(PAUSE_FILE) ? 1 : 0}`);
      console.log(`power=${powerMode === null ? '' : powerMode}`);
      console.log(`ac=${state.acOnline === true ? 'AC' : state.acOnline === false ? 'BAT' : ''}`);
      return;
    }
    const r = await status();
    if (flags.json) {
      console.log(JSON.stringify(r));
      return;
    }
    console.log(`管理员权限: ${r.admin ? '是' : '否'}`);
    console.log(`规则: ${r.rules} 条（启用 ${r.enabled} 条）`);
    console.log(`自动化: ${r.paused ? '已暂停' : '运行中'}`);
    const modeKey = Object.entries(POWER_MODES).find(([, n]) => n === r.powerMode)?.[0];
    console.log(`性能模式: ${modeKey ? `${modeKey} (${r.powerMode})` : '未知'}`);
    console.log(`模式记录: ${r.history.sampler ? '记录器运行中' : '记录器未运行'}（今日 ${r.history.todaySwitches} 次切换）`);
    console.log(`电源状态: ${r.acOnline === true ? 'AC' : r.acOnline === false ? '电池' : '未知'}`);
    console.log('计划任务:');
    r.tasks.forEach((t) => console.log(`  ${t.exists ? '[已注册]' : '[缺失]  '} ${t.name}`));
    return;
  }

  if (cmd === 'pause' || cmd === 'resume') {
    if (cmd === 'pause') {
      fs.mkdirSync(path.dirname(PAUSE_FILE), { recursive: true });
      fs.writeFileSync(PAUSE_FILE, `${new Date().toISOString()}\n`);
      console.log('已暂停自动化（计划任务仍会运行，但规则会被跳过）');
    } else {
      fs.rmSync(PAUSE_FILE, { force: true });
      console.log('已恢复自动化');
    }
    return;
  }

  if (cmd === 'rule') {
    const [sub, ...args] = rest;
    const doc = loadRules();

    if (sub === 'list' || !sub) {
      const { flags } = parseFlags(args);
      if (flags.plain) {
        doc.rules.forEach((r) => {
          const clean = (s) => String(s ?? '').replace(/[\t\r\n]+/g, ' ');
          console.log([r.id, clean(r.name), r.trigger, r.enabled ? '1' : '0', r.exclusive ? '1' : '0', clean(describeActions(r.actions))].join('\t'));
        });
        return;
      }
      if (!doc.rules.length) { console.log('（无规则）'); return; }
      doc.rules.forEach((r, i) => {
        const flags = [r.enabled ? '启用' : '禁用', r.exclusive ? 'exclusive' : '', r.runOnStartup ? 'runOnStartup' : ''].filter(Boolean).join(',');
        console.log(`${String(i + 1).padStart(2)}. [${r.trigger}] ${r.name}`);
        console.log(`    id=${r.id}  ${flags}`);
        console.log(`    动作: ${describeActions(r.actions)}${r.note ? `  // ${r.note}` : ''}`);
      });
      return;
    }

    if (sub === 'add') {
      const rule = createRule(parseRuleAdd(args));
      doc.rules.push(rule);
      saveRules(doc);
      console.log(`已添加规则: ${rule.name} (${rule.id})`);
      console.log(`  触发器: ${rule.trigger}  动作: ${describeActions(rule.actions)}`);
      return;
    }

    if (sub === 'remove') {
      const ref = need(args[0], '用法: rule remove <id|名称>');
      const rule = findRule(doc, ref);
      if (!rule) throw new Error(`未找到规则: ${ref}`);
      doc.rules = doc.rules.filter((r) => r.id !== rule.id);
      saveRules(doc);
      console.log(`已删除规则: ${rule.name} (${rule.id})`);
      return;
    }

    if (sub === 'enable' || sub === 'disable') {
      const ref = need(args[0], `用法: rule ${sub} <id|名称>`);
      const rule = findRule(doc, ref);
      if (!rule) throw new Error(`未找到规则: ${ref}`);
      rule.enabled = sub === 'enable';
      saveRules(doc);
      console.log(`规则「${rule.name}」已${rule.enabled ? '启用' : '禁用'}`);
      return;
    }

    if (sub === 'run') {
      const ref = need(args[0], '用法: rule run <id|名称>');
      const rule = findRule(doc, ref);
      if (!rule) throw new Error(`未找到规则: ${ref}`);
      const { executeAction } = await import('./src/actions.js');
      for (const action of rule.actions) {
        const res = await executeAction(action, { source: 'manual', rule: rule.name, ruleId: rule.id, event: 'manual' });
        console.log(`  ${action.type}: ${res.ok ? '成功' : '失败'} ${res.detail ?? ''}`.trim());
      }
      return;
    }

    throw new Error(`未知子命令: rule ${sub}`);
  }

  if (cmd === 'trigger') {
    const event = need(rest.find((a) => !a.startsWith('--')), `用法: trigger <${EVENTS.join('|')}>`);
    const dryRun = rest.includes('--dry-run');
    const r = await handleTrigger(event, { dryRun });
    if (r.error) throw new Error(r.error);
    if (r.skipped) console.log(`跳过: ${r.reason}`);
    else {
      console.log(`事件 ${r.event}: 执行 ${r.executed.length} 条规则`);
      r.executed.forEach((e) => {
        console.log(`  - ${e.name}${e.exclusive ? ' (exclusive)' : ''}`);
        e.results.forEach((x) => {
          const status = dryRun ? '（dry-run）' : (x.ok ? '成功' : '失败');
          console.log(`      ${x.action.type}: ${status} ${x.detail ?? ''}`.trim());
        });
      });
    }
    return;
  }

  if (cmd === 'ac') {
    const { isAcOnline } = await import('./src/wmi.js');
    const on = await isAcOnline();
    console.log(on === null ? '无法读取电源状态' : on ? 'AC 供电' : '电池供电');
    return;
  }

  if (cmd === 'migrate-llt') {
    const { flags } = parseFlags(rest);
    const r = migrateLlt({ dryRun: Boolean(flags['dry-run']), replace: Boolean(flags.replace) });
    if (!r.ok) throw new Error(r.detail);
    console.log(`${r.dryRun ? '[dry-run] ' : ''}LLT pipeline ${r.total} 条 → 迁移 ${r.migrated} 条规则`);
    r.rules.forEach((rule) => {
      console.log(`  [${rule.trigger}] ${rule.name}${rule.enabled ? '' : '（禁用）'}`);
      console.log(`      ${describeActions(rule.actions)}${rule.note ? `  // ${rule.note}` : ''}`);
    });
    if (r.warnings.length) {
      console.log('警告:');
      r.warnings.forEach((w) => console.log(`  ! ${w}`));
    }
    return;
  }

  if (cmd === 'power') {
    const sub = rest[0];
    if (sub === 'get' || !sub) {
      const v = await getPowerMode();
      const name = Object.entries(POWER_MODES).find(([, n]) => n === v)?.[0] ?? '未知';
      console.log(v === null ? '读取失败（需要管理员权限）' : `${name} (${v})`);
      return;
    }
    if (sub === 'set') {
      const mode = need(rest[1], '用法: power set <quiet|balanced|performance>');
      const r = await setPowerMode(mode, { source: 'manual' });
      console.log(r.ok ? `已切换: ${r.detail}` : `切换失败: ${r.detail}`);
      process.exitCode = r.ok ? 0 : 1;
      return;
    }
    throw new Error('用法: power get | power set <mode>');
  }

  if (cmd === 'history') {
    const [sub, ...args] = rest;
    const { flags } = parseFlags(args);

    if (!sub || sub === 'status') {
      const running = await samplerRunning();
      const summary = todaySummary();
      const exists = await taskExists(LOGGER_TASK_NAME);
      if (flags.json) {
        console.log(JSON.stringify({ sampler: running, task: exists, today: summary, historyDir: HISTORY_DIR }));
        return;
      }
      console.log(`记录器: ${running ? '运行中' : '未运行'}`);
      console.log(`自启任务: ${exists ? '已注册' : '未注册'}（${LOGGER_TASK_NAME}）`);
      console.log(`今日: ${summary.records} 条记录 · ${summary.switches} 次切换`);
      if (summary.last) {
        console.log(`最后一条: ${fmtClock(summary.last.time)} ${summary.last.from || '（起点）'} → ${summary.last.to}${summary.last.source ? `  [${summary.last.source}]` : ''}`);
      }
      console.log(`目录: ${HISTORY_DIR}`);
      return;
    }

    if (sub === 'recent') {
      const n = Number(flags.n ?? 20) || 20;
      const rows = readRecent(n);
      if (!rows.length) { console.log('（还没有记录；记录器运行后会在模式变化时写入）'); return; }
      if (flags.json) { console.log(JSON.stringify(rows)); return; }
      rows.forEach((r) => {
        let line = `${fmtShort(r.time)}  ${padEnd(r.from || '（起点）', 10)} → ${padEnd(r.to, 10)}`;
        if (r.power) line += ` ${padEnd(r.power, 6)}`;
        if (r.source) line += ` ${padEnd(r.source, 16)}`;
        if (r.proc) line += ` ${r.proc}`;
        console.log(line.trimEnd());
      });
      return;
    }

    if (sub === 'stats') {
      const dayArg = flags.day ? parseDayArg(flags.day) : new Date();
      if (!dayArg) throw new Error('--day 格式应为 2026-12-03');
      const s = statsForDay(dayArg);
      if (flags.json) { console.log(JSON.stringify(s)); return; }
      if (!s.records) { console.log(`（${fmtDate(dayArg)} 没有记录）`); return; }
      console.log('');
      console.log(`  性能模式 · 使用统计（${fmtDate(dayArg)}）`);
      console.log(`  ${'-'.repeat(58)}`);
      console.log(`  记录范围 : ${fmtClock(s.first)} ~ ${fmtClock(s.last)}    切换次数 : ${s.switches}`);
      if (s.staleHours > 12) {
        console.log(`  提示     : 最后一条记录在 ${Math.round(s.staleHours)} 小时前，最后一段可能未计入`);
      }
      console.log('');
      console.log(`  ${padEnd('模式', 14)}${padEnd('段数', 6)}${padEnd('累计时长', 14)}${padEnd('最长一段', 14)}占比`);
      console.log(`  ${'-'.repeat(54)}`);
      s.modes.forEach((m) => {
        console.log(`  ${padEnd(m.name, 14)}${padEnd(String(m.segments), 6)}${padEnd(formatSpan(m.seconds), 14)}${padEnd(formatSpan(m.maxSeconds), 14)}${m.percent.toFixed(1)}%`);
      });
      return;
    }

    if (sub === 'probe') {
      if (!fs.existsSync(SAMPLER_PS)) throw new Error(`缺少采样器: ${SAMPLER_PS}`);
      console.log('实时读取 WMI 原始值（按 Fn+Q 切换模式观察，Ctrl+C 退出）…');
      await runInteractive('powershell.exe', ['-NoProfile', '-ExecutionPolicy', 'Bypass', '-File', SAMPLER_PS, '-DataDir', DATA_DIR_ARG(), '-Probe']);
      return;
    }

    if (sub === 'names') {
      if (flags.set !== undefined) {
        const updates = {};
        for (const item of [].concat(flags.set)) {
          const m = /^(\d+)=(.+)$/.exec(String(item));
          if (!m) throw new Error('--set 格式应为 数字=名称，例如 --set 3=野兽模式');
          updates[m[1]] = m[2];
        }
        saveModeNames(updates);
        console.log('已更新模式名称。');
      }
      const names = loadModeNames();
      if (flags.json) { console.log(JSON.stringify(names)); return; }
      if (flags.set === undefined) console.log('当前模式名称映射:');
      Object.keys(names).sort((a, b) => Number(a) - Number(b)).forEach((k) => console.log(`  ${k} = ${names[k]}`));
      return;
    }

    if (sub === 'start' || sub === 'stop') {
      if (!(await isAdmin())) throw new Error('需要管理员权限：请以管理员身份运行，或从控制面板操作');
      if (!(await taskExists(LOGGER_TASK_NAME))) throw new Error('记录器任务未注册，请先运行 node cli.js install');
      const r = sub === 'start' ? await startLoggerTask() : await stopLoggerTask();
      console.log(r.code === 0 ? `记录器已${sub === 'start' ? '启动' : '停止'}` : `操作失败: ${(r.err || r.out || '').trim()}`);
      process.exitCode = r.code === 0 ? 0 : 1;
      return;
    }

    if (sub === 'import') {
      const from = flags.from ? path.resolve(String(flags.from)) : defaultLegacyDir();
      const r = importLegacy(from);
      if (!r.ok) throw new Error(r.detail);
      console.log(`已导入 ${r.files} 天 / ${r.rows} 条记录 ← ${from}`);
      return;
    }

    if (sub === 'prune') {
      const days = Number(flags.days ?? 180) || 180;
      const r = pruneHistory(days);
      console.log(`已删除 ${r.removed} 个历史文件（保留最近 ${days} 天，目录剩余 ${r.kept} 项）`);
      return;
    }

    if (sub === 'path') {
      console.log(HISTORY_DIR);
      return;
    }

    throw new Error(`未知子命令: history ${sub}（用 node cli.js help 查看帮助）`);
  }

  if (cmd === 'log') {
    const { flags } = parseFlags(rest);
    const n = Number(flags.n ?? 30) || 30;
    if (!fs.existsSync(LOG_FILE)) { console.log('（无日志）'); return; }
    const lines = fs.readFileSync(LOG_FILE, 'utf8').split(/\r?\n/).filter(Boolean);
    console.log(lines.slice(-n).join('\n'));
    return;
  }

  throw new Error(`未知命令: ${cmd}（用 node cli.js help 查看帮助）`);
}

function DATA_DIR_ARG() {
  return DATA_DIR;
}

function parseDayArg(value) {
  const m = /^(\d{4})-(\d{1,2})-(\d{1,2})$/.exec(String(value).trim());
  if (!m) return null;
  const d = new Date(Number(m[1]), Number(m[2]) - 1, Number(m[3]));
  return Number.isNaN(d.getTime()) ? null : d;
}

function displayWidth(s) {
  let w = 0;
  for (const ch of String(s)) w += ch.charCodeAt(0) > 127 ? 2 : 1;
  return w;
}

function padEnd(s, width) {
  const text = String(s ?? '');
  return text + ' '.repeat(Math.max(0, width - displayWidth(text)));
}

function two(n) {
  return String(n).padStart(2, '0');
}

function fmtClock(d) {
  if (!d) return '--:--';
  return `${two(d.getHours())}:${two(d.getMinutes())}`;
}

function fmtShort(d) {
  if (!d) return '--';
  return `${two(d.getMonth() + 1)}-${two(d.getDate())} ${two(d.getHours())}:${two(d.getMinutes())}:${two(d.getSeconds())}`;
}

function fmtDate(d) {
  return `${d.getFullYear()}-${two(d.getMonth() + 1)}-${two(d.getDate())}`;
}

function runInteractive(command, args) {
  return new Promise((resolve) => {
    let child;
    try {
      child = spawn(command, args, { stdio: 'inherit' });
    } catch {
      resolve();
      return;
    }
    child.on('error', () => resolve());
    child.on('exit', () => resolve());
  });
}

main().catch((e) => {
  console.error(`错误: ${e.message}`);
  process.exitCode = 1;
});
