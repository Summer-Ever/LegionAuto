import fs from 'node:fs';
import path from 'node:path';
import { DATA_DIR, HISTORY_DIR, RULES_FILE, TASKS_DIR, LOG_DIR, APP_DIR, STATE_FILE, PAUSE_FILE, INSTALL_FILE, TRAY_EXE, CLI_PATH, NODE_EXE, SAMPLER_PS } from './paths.js';
import { isAdmin, currentUser, readJson, writeJson, runProcess } from './util.js';
import { loadRules, saveRules } from './rules.js';
import { installAllTasks, uninstallAllTasks, startLoggerTask, TASKS, taskExists } from './scheduler.js';
import { isAcOnline, getPowerMode } from './wmi.js';
import { migrateLlt } from './migrate.js';
import { samplerRunning, todaySummary } from './history.js';
import { log } from './log.js';

export async function install() {
  if (!(await isAdmin())) {
    return { ok: false, detail: '需要管理员权限。请右键以管理员身份运行，或在提权终端中执行：node cli.js install' };
  }

  if (!fs.existsSync(path.join(APP_DIR, 'hidden.vbs'))) {
    return { ok: false, detail: `缺少无窗口启动器: ${path.join(APP_DIR, 'hidden.vbs')}` };
  }

  if (!fs.existsSync(SAMPLER_PS)) {
    return { ok: false, detail: `缺少性能模式采样器: ${SAMPLER_PS}` };
  }

  fs.mkdirSync(DATA_DIR, { recursive: true });
  fs.mkdirSync(TASKS_DIR, { recursive: true });
  fs.mkdirSync(LOG_DIR, { recursive: true });
  fs.mkdirSync(HISTORY_DIR, { recursive: true });

  const out = { ok: true, steps: [] };

  if (!fs.existsSync(RULES_FILE)) {
    const r = migrateLlt({ dryRun: false, replace: true });
    if (r.ok) {
      out.steps.push(`已从 LLT 迁移 ${r.migrated} 条规则${r.warnings.length ? `（${r.warnings.length} 条警告）` : ''}`);
    } else {
      saveRules({ version: 1, rules: [] });
      out.steps.push('未找到可迁移的 LLT 规则，已创建空规则集');
    }
  } else {
    const doc = loadRules();
    out.steps.push(`沿用已有规则集（${doc.rules.length} 条）`);
  }

  const state = readJson(STATE_FILE, {});
  if (typeof state.acOnline !== 'boolean') {
    state.acOnline = await isAcOnline();
    writeJson(STATE_FILE, state);
    out.steps.push(`记录当前电源状态: ${state.acOnline ? 'AC' : '电池'}`);
  }

  const user = await currentUser();
  if (!user) return { ok: false, detail: '无法获取当前用户名（whoami 失败）' };
  out.user = user;

  writeJson(INSTALL_FILE, {
    nodeExe: NODE_EXE,
    cliPath: CLI_PATH,
    appDir: APP_DIR,
    trayExe: TRAY_EXE,
    installedAt: new Date().toISOString(),
  });

  const results = await installAllTasks(user);
  out.tasks = results;
  const failed = results.filter((r) => !r.ok);
  if (failed.length) {
    out.ok = false;
    out.detail = `有 ${failed.length} 个计划任务注册失败`;
  }

  const logger = results.find((r) => r.name === 'LegionAuto_ModeLogger');
  if (logger?.ok) {
    const started = await startLoggerTask();
    out.steps.push(started.code === 0 ? '性能模式记录器已启动' : '性能模式记录器将随下次登录启动');
  }

  log(`install: 用户=${user} 任务成功=${results.filter((r) => r.ok).length}/${results.length}`);
  return out;
}

export async function uninstall({ purge = false } = {}) {
  if (!(await isAdmin())) {
    return { ok: false, detail: '需要管理员权限。请右键以管理员身份运行，或在提权终端中执行：node cli.js uninstall' };
  }
  const results = await uninstallAllTasks();
  await runProcess('taskkill.exe', ['/IM', 'LegionAutoTray.exe', '/F']);
  const failed = results.filter((r) => !r.ok);
  if (purge) {
    fs.rmSync(DATA_DIR, { recursive: true, force: true });
  }
  log(`uninstall: 删除任务成功=${results.filter((r) => r.ok).length}/${results.length}${purge ? '（已清理数据目录）' : ''}`);
  return { ok: failed.length === 0, tasks: results, purged: purge };
}

export async function status() {
  const admin = await isAdmin();
  const doc = loadRules();
  const state = readJson(STATE_FILE, {});
  const tasks = [];
  for (const t of TASKS) tasks.push({ name: t.name, exists: await taskExists(t.name) });
  const summary = todaySummary();
  return {
    admin,
    rules: doc.rules.length,
    enabled: doc.rules.filter((r) => r.enabled).length,
    acOnline: state.acOnline,
    paused: fs.existsSync(PAUSE_FILE),
    powerMode: await getPowerMode(),
    history: { sampler: await samplerRunning(), todaySwitches: summary.switches, todayRecords: summary.records },
    tasks,
  };
}
