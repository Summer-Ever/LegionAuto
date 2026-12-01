#!/usr/bin/env node
import fs from 'node:fs';
import path from 'node:path';
import { LOG_FILE, PAUSE_FILE, STATE_FILE } from './src/paths.js';
import { readJson } from './src/util.js';
import { loadRules, saveRules, findRule, createRule, describeActions, TRIGGERS } from './src/rules.js';
import { handleTrigger, EVENTS } from './src/triggers.js';
import { install, uninstall, status } from './src/install.js';
import { migrateLlt } from './src/migrate.js';
import { getPowerMode, setPowerMode, POWER_MODES } from './src/wmi.js';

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
    const modeName = Object.entries(POWER_MODES).find(([, n]) => n === r.powerMode)?.[0];
    console.log(`性能模式: ${modeName ? `${modeName} (${r.powerMode})` : '未知'}`);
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
        const res = await executeAction(action);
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
      const r = await setPowerMode(mode);
      console.log(r.ok ? `已切换: ${r.detail}` : `切换失败: ${r.detail}`);
      process.exitCode = r.ok ? 0 : 1;
      return;
    }
    throw new Error('用法: power get | power set <mode>');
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

main().catch((e) => {
  console.error(`错误: ${e.message}`);
  process.exitCode = 1;
});
