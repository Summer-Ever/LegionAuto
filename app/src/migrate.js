import fs from 'node:fs';
import path from 'node:path';
import os from 'node:os';
import { randomUUID } from 'node:crypto';
import { loadRules, saveRules } from './rules.js';

const LLT_AUTOMATION = path.join(os.homedir(), 'AppData', 'Local', 'LenovoLegionToolkit', 'automation.json');

const TRIGGER_MAP = [
  ['SessionLockAutomationPipelineTrigger', 'session-lock'],
  ['SessionUnlockAutomationPipelineTrigger', 'session-unlock'],
  ['ACAdapterConnectedAutomationPipelineTrigger', 'ac-connect'],
  ['ACAdapterDisconnectedAutomationPipelineTrigger', 'ac-disconnect'],
];

const TRIGGER_LABEL = {
  'session-lock': '锁屏',
  'session-unlock': '解锁',
  'ac-connect': '接入电源',
  'ac-disconnect': '断开电源',
  manual: '手动',
};

function typeOf(step) {
  return String(step?.$type ?? '');
}

function mapTrigger(trigger) {
  if (!trigger) return 'manual';
  const t = String(trigger.$type ?? '');
  for (const [needle, name] of TRIGGER_MAP) {
    if (t.includes(needle)) return name;
  }
  return null;
}

function mapSteps(steps) {
  const actions = [];
  const warnings = [];
  for (const step of steps || []) {
    const t = typeOf(step);
    if (t.includes('RunAutomationStep')) {
      actions.push({
        type: 'run',
        command: step.ScriptPath,
        args: step.ScriptArguments ?? '',
        silent: step.RunSilently !== false,
        wait: step.WaitUntilFinished === true,
      });
    } else if (t.includes('PowerModeAutomationStep')) {
      const mode = String(step.State ?? '').toLowerCase();
      const normalized = mode === 'balance' || mode === 'balanced' ? 'balanced' : mode;
      if (['quiet', 'balanced', 'performance'].includes(normalized)) {
        actions.push({ type: 'power-mode', mode: normalized });
      } else {
        warnings.push(`不支持的电源模式: ${step.State}`);
      }
    } else if (t.includes('DeactivateGPUAutomationStep')) {
      actions.push({ type: 'deactivate-gpu' });
      warnings.push('DeactivateGPU 需要 LLT/NVAPI，规则已生成但默认禁用');
    } else {
      warnings.push(`不支持的动作: ${t.split('.').pop()}`);
    }
  }
  return { actions, warnings };
}

export function migrateLlt({ dryRun = false, replace = false } = {}) {
  if (!fs.existsSync(LLT_AUTOMATION)) {
    return { ok: false, detail: `未找到 LLT 配置: ${LLT_AUTOMATION}` };
  }
  const raw = fs.readFileSync(LLT_AUTOMATION, 'utf8').replace(/^\uFEFF/, '');
  let llt;
  try {
    llt = JSON.parse(raw);
  } catch (e) {
    return { ok: false, detail: `解析 automation.json 失败: ${e.message}` };
  }

  const pipelines = Array.isArray(llt.Pipelines) ? llt.Pipelines : [];
  const warnings = [];
  const migrated = [];

  pipelines.forEach((p, index) => {
    const trigger = mapTrigger(p.Trigger);
    if (!trigger) {
      warnings.push(`跳过 pipeline #${index + 1}: 不支持的触发器 ${p.Trigger?.$type ?? 'null'}`);
      return;
    }
    const { actions, warnings: stepWarnings } = mapSteps(p.Steps);
    stepWarnings.forEach((w) => warnings.push(`「${p.Name || `#${index + 1}`}」${w}`));
    if (!actions.length) {
      warnings.push(`跳过 pipeline #${index + 1}: 没有任何动作`);
      return;
    }
    const hasUnsupported = actions.some((a) => a.type === 'deactivate-gpu');
    const name = p.Name || `${TRIGGER_LABEL[trigger]}自动规则 ${index + 1}`;
    migrated.push({
      id: randomUUID(),
      name,
      enabled: !hasUnsupported,
      trigger,
      exclusive: Boolean(p.IsExclusive),
      runOnStartup: Boolean(p.RunOnStartup),
      actions,
      ...(hasUnsupported ? { note: '包含本程序不支持的动作（deactivate-gpu），已禁用' } : {}),
      _sourceId: p.Id,
    });
  });

  const result = {
    ok: true,
    dryRun,
    total: pipelines.length,
    migrated: migrated.length,
    warnings,
    rules: migrated.map(({ _sourceId, ...r }) => r),
  };

  if (!dryRun) {
    const doc = replace ? { version: 1, rules: [] } : loadRules();
    doc.rules.push(...migrated.map(({ _sourceId, ...r }) => r));
    saveRules(doc);
  }

  return result;
}
