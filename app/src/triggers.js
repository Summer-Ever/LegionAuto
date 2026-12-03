import fs from 'node:fs';
import { loadRules, matchingRules } from './rules.js';
import { executeAction } from './actions.js';
import { isAcOnline } from './wmi.js';
import { readJson, writeJson } from './util.js';
import { STATE_FILE, PAUSE_FILE } from './paths.js';
import { log } from './log.js';

export const EVENTS = ['session-lock', 'session-unlock', 'logon', 'ac-change'];

export function isPaused() {
  return fs.existsSync(PAUSE_FILE);
}

export async function handleTrigger(event, { dryRun = false } = {}) {
  if (!EVENTS.includes(event)) {
    return { error: `未知事件: ${event}，可选: ${EVENTS.join(', ')}` };
  }

  if (isPaused()) {
    log(`已暂停自动化，忽略 ${event}`);
    return { event, skipped: true, reason: '自动化已暂停' };
  }

  let ev = event;

  if (event === 'ac-change') {
    const online = await isAcOnline();
    if (online === null) {
      log('ac-change: 读取电源状态失败，跳过');
      return { event, skipped: true, reason: '无法读取电源状态' };
    }
    const state = readJson(STATE_FILE, {});
    const prev = state.acOnline;
    if (typeof prev !== 'boolean') {
      if (!dryRun) {
        state.acOnline = online;
        writeJson(STATE_FILE, state);
      }
      log(`ac-change: 初始化电源状态 ${online ? 'AC' : '电池'}，不触发规则`);
      return { event, skipped: true, reason: '首次初始化', acOnline: online };
    }
    if (prev === online) {
      log('ac-change: 电源状态未变化，忽略');
      return { event, skipped: true, reason: '状态未变化', acOnline: online };
    }
    if (!dryRun) {
      state.acOnline = online;
      writeJson(STATE_FILE, state);
    }
    ev = online ? 'ac-connect' : 'ac-disconnect';
  }

  const doc = loadRules();
  const rules = matchingRules(doc, ev);
  log(`触发 ${ev}：匹配到 ${rules.length} 条规则${dryRun ? '（dry-run，不执行）' : ''}`);

  const executed = [];
  for (const rule of rules) {
    const results = [];
    if (dryRun) {
      for (const action of rule.actions) {
        results.push({ action, executed: false });
      }
      log(`  规则「${rule.name}」(${rule.id.slice(0, 8)}): ${rule.actions.length} 个动作（跳过执行）`);
    } else {
      for (const action of rule.actions) {
        const res = await executeAction(action, { event: ev, rule: rule.name, ruleId: rule.id });
        results.push({ action, ...res });
        log(`  规则「${rule.name}」动作 ${action.type}: ${res.ok ? '成功' : '失败'} ${res.detail ?? ''}`.trim());
      }
    }
    executed.push({ id: rule.id, name: rule.name, exclusive: rule.exclusive, results });
    if (rule.exclusive) {
      log(`  规则「${rule.name}」为 exclusive，停止后续匹配`);
      break;
    }
  }

  return { event: ev, executed };
}
