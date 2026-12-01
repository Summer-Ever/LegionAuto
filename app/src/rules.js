import { randomUUID } from 'node:crypto';
import { RULES_FILE } from './paths.js';
import { readJson, writeJson } from './util.js';

export const TRIGGERS = ['session-lock', 'session-unlock', 'logon', 'ac-connect', 'ac-disconnect', 'manual'];

export function loadRules() {
  const doc = readJson(RULES_FILE, null);
  if (!doc || !Array.isArray(doc.rules)) return { version: 1, rules: [] };
  return doc;
}

export function saveRules(doc) {
  writeJson(RULES_FILE, doc);
}

export function findRule(doc, ref) {
  if (!ref) return null;
  const byId = doc.rules.find((r) => r.id === ref);
  if (byId) return byId;
  const byName = doc.rules.filter((r) => r.name === ref);
  if (byName.length === 1) return byName[0];
  if (byName.length > 1) throw new Error(`规则名不唯一（${byName.length} 条同名），请用 id 指定: ${byName.map((r) => r.id).join(', ')}`);
  return null;
}

export function describeActions(actions) {
  return (actions || []).map((a) => {
    if (a.type === 'run') return `run ${a.command} ${a.args ?? ''}`.trim();
    if (a.type === 'power-mode') return `power-mode ${a.mode}`;
    if (a.type === 'deactivate-gpu') return 'deactivate-gpu（不支持）';
    return `unknown:${a.type}`;
  }).join(' + ');
}

export function createRule({ name, trigger, exclusive = false, runOnStartup = false, enabled = true, actions = [], note = '' }) {
  if (!TRIGGERS.includes(trigger)) throw new Error(`未知触发器: ${trigger}，可选: ${TRIGGERS.join(', ')}`);
  if (!name || !String(name).trim()) throw new Error('规则需要 --name');
  if (!actions.length) throw new Error('规则至少需要一个动作（--run 或 --power）');
  return {
    id: randomUUID(),
    name: String(name).trim(),
    enabled: Boolean(enabled),
    trigger,
    exclusive: Boolean(exclusive),
    runOnStartup: Boolean(runOnStartup),
    actions,
    ...(note ? { note } : {}),
  };
}

export function matchingRules(doc, event) {
  return doc.rules.filter((r) => {
    if (!r.enabled) return false;
    if (r.trigger === event) return true;
    // LLT RunOnStartup: pipeline also runs when the toolkit starts (logon).
    if (event === 'logon' && r.runOnStartup) return true;
    return false;
  });
}
