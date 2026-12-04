import fs from 'node:fs';
import path from 'node:path';
import { TASKS_DIR, NODE_EXE, CLI_PATH, APP_DIR, TRAY_EXE, HIDDEN_VBS, IOT_EXE, SAMPLER_PS, DATA_DIR } from './paths.js';
import { runProcess } from './util.js';

const WINDIR = process.env.WINDIR || 'C:\\Windows';
const WSCRIPT = path.join(WINDIR, 'System32', 'wscript.exe');
const POWERSHELL = path.join(WINDIR, 'System32', 'WindowsPowerShell', 'v1.0', 'powershell.exe');

const BASE_TASKS = [
  {
    name: 'LegionAuto_SessionLock',
    desc: '锁屏时执行 LegionAuto 规则',
    args: 'trigger session-lock',
    trigger: `
      <SessionStateChangeTrigger>
        <Enabled>true</Enabled>
        <StateChange>SessionLock</StateChange>
        <UserId>__USER__</UserId>
      </SessionStateChangeTrigger>`,
  },
  {
    name: 'LegionAuto_SessionUnlock',
    desc: '解锁时执行 LegionAuto 规则',
    args: 'trigger session-unlock',
    trigger: `
      <SessionStateChangeTrigger>
        <Enabled>true</Enabled>
        <StateChange>SessionUnlock</StateChange>
        <UserId>__USER__</UserId>
      </SessionStateChangeTrigger>`,
  },
  {
    name: 'LegionAuto_Logon',
    desc: '登录时执行 LegionAuto 规则（RunOnStartup）',
    args: 'trigger logon',
    trigger: `
      <LogonTrigger>
        <Enabled>true</Enabled>
        <UserId>__USER__</UserId>
        <Delay>PT15S</Delay>
      </LogonTrigger>`,
  },
  {
    name: 'LegionAuto_PowerChange',
    desc: 'AC/电池切换时执行 LegionAuto 规则',
    args: 'trigger ac-change',
    trigger: `
      <EventTrigger>
        <Enabled>true</Enabled>
        <Subscription>&lt;QueryList&gt;&lt;Query Id="0" Path="System"&gt;&lt;Select Path="System"&gt;*[System[Provider[@Name='Microsoft-Windows-Kernel-Power'] and (EventID=105)]]&lt;/Select&gt;&lt;/Query&gt;&lt;/QueryList&gt;</Subscription>
        <Delay>PT3S</Delay>
      </EventTrigger>`,
  },
  {
    name: 'LegionAuto_ModeLogger',
    desc: '性能模式历史记录器（每 2 秒采样，模式变化时写 CSV）',
    kind: 'ps',
    unlimited: true,
    restart: true,
    psArgs: ['-DataDir', DATA_DIR, '-IntervalSeconds', '2'],
    trigger: `
      <LogonTrigger>
        <Enabled>true</Enabled>
        <UserId>__USER__</UserId>
        <Delay>PT8S</Delay>
      </LogonTrigger>`,
  },
  {
    name: 'LegionAuto_Tray',
    desc: '开机启动 LegionAuto 托盘控制面板',
    kind: 'exe',
    exe: TRAY_EXE,
    unlimited: true,
    restart: true,
    trigger: `
      <LogonTrigger>
        <Enabled>true</Enabled>
        <UserId>__USER__</UserId>
        <Delay>PT10S</Delay>
      </LogonTrigger>`,
  },
];

const IOT_TASK = {
  name: 'LegionAuto_IotDriver',
  desc: '登录时启动键盘灯驱动 iot_driver',
  kind: 'exe',
  exe: IOT_EXE,
  unlimited: true,
  trigger: `
      <LogonTrigger>
        <Enabled>true</Enabled>
        <UserId>__USER__</UserId>
        <Delay>PT5S</Delay>
      </LogonTrigger>`,
};

// On-demand only (no triggers): lets shortcuts open the panel elevated without UAC.
const PANEL_TASK = {
  name: 'LegionAuto_Panel',
  desc: '打开 LegionAuto 控制面板（按需，最高权限）',
  kind: 'exe',
  exe: TRAY_EXE,
  args: '/panel',
  unlimited: true,
  onDemand: true,
  trigger: '',
};

export const LOGGER_TASK_NAME = 'LegionAuto_ModeLogger';

export const TASKS = [
  ...BASE_TASKS,
  PANEL_TASK,
  ...(fs.existsSync(IOT_EXE) ? [IOT_TASK] : []),
];
const ALL_TASK_NAMES = [...BASE_TASKS.map((t) => t.name), PANEL_TASK.name, IOT_TASK.name];

function esc(s) {
  return String(s)
    .replace(/&/g, '&amp;')
    .replace(/</g, '&lt;')
    .replace(/>/g, '&gt;')
    .replace(/"/g, '&quot;');
}

function actionFor(task) {
  if (task.kind === 'exe') {
    return `<Exec>
      <Command>${esc(task.exe)}</Command>${task.args ? `
      <Arguments>${esc(task.args)}</Arguments>` : ''}
      <WorkingDirectory>${esc(APP_DIR)}</WorkingDirectory>
    </Exec>`;
  }
  const tokens = task.kind === 'ps'
    ? [HIDDEN_VBS, POWERSHELL, '-NoProfile', '-NonInteractive', '-ExecutionPolicy', 'Bypass', '-File', SAMPLER_PS, ...task.psArgs]
    : [HIDDEN_VBS, NODE_EXE, CLI_PATH, ...task.args.split(' ')];
  const args = tokens.map((t) => `"${t}"`).join(' ');
  return `<Exec>
      <Command>${esc(WSCRIPT)}</Command>
      <Arguments>${esc(args)}</Arguments>
      <WorkingDirectory>${esc(APP_DIR)}</WorkingDirectory>
    </Exec>`;
}

function buildXml(task, userId) {
  const triggerXml = task.trigger.replaceAll('__USER__', esc(userId));
  const restartXml = task.restart
    ? `
    <RestartOnFailure>
      <Interval>PT1M</Interval>
      <Count>3</Count>
    </RestartOnFailure>` : '';
  return `<?xml version="1.0" encoding="UTF-16"?>
<Task version="1.2" xmlns="http://schemas.microsoft.com/windows/2004/02/mit/task">
  <RegistrationInfo>
    <Author>LegionAuto</Author>
    <Description>${esc(task.desc)}</Description>
  </RegistrationInfo>
  <Triggers>${triggerXml}
  </Triggers>
  <Principals>
    <Principal id="Author">
      <UserId>${esc(userId)}</UserId>
      <LogonType>InteractiveToken</LogonType>
      <RunLevel>HighestAvailable</RunLevel>
    </Principal>
  </Principals>
  <Settings>
    <MultipleInstancesPolicy>IgnoreNew</MultipleInstancesPolicy>
    <DisallowStartIfOnBatteries>false</DisallowStartIfOnBatteries>
    <StopIfGoingOnBatteries>false</StopIfGoingOnBatteries>
    <AllowHardTerminate>true</AllowHardTerminate>
    <StartWhenAvailable>false</StartWhenAvailable>
    <RunOnlyIfNetworkAvailable>false</RunOnlyIfNetworkAvailable>
    <IdleSettings>
      <StopOnIdleEnd>false</StopOnIdleEnd>
      <RestartOnIdle>false</RestartOnIdle>
    </IdleSettings>
    <AllowStartOnDemand>true</AllowStartOnDemand>
    <Enabled>true</Enabled>
    <Hidden>false</Hidden>
    <RunOnlyIfIdle>false</RunOnlyIfIdle>
    <WakeToRun>false</WakeToRun>
    <ExecutionTimeLimit>${task.unlimited ? 'PT0S' : 'PT3M'}</ExecutionTimeLimit>${restartXml}
    <Priority>4</Priority>
  </Settings>
  <Actions Context="Author">
    ${actionFor(task)}
  </Actions>
</Task>
`;
}

export async function taskExists(name) {
  const r = await runProcess('schtasks.exe', ['/Query', '/TN', name, '/FO', 'LIST']);
  return r.code === 0;
}

export async function registerTask(task, userId) {
  fs.mkdirSync(TASKS_DIR, { recursive: true });
  const xmlFile = path.join(TASKS_DIR, `${task.name}.xml`);
  fs.writeFileSync(xmlFile, `\uFEFF${buildXml(task, userId)}`, 'utf16le');
  const r = await runProcess('schtasks.exe', ['/Create', '/TN', task.name, '/XML', xmlFile, '/F']);
  const ok = r.code === 0 && await taskExists(task.name);
  return { name: task.name, ok, detail: ok ? '已注册' : (r.err || r.out || '注册失败').trim().split(/\r?\n/)[0] };
}

export async function unregisterTask(name) {
  await runProcess('schtasks.exe', ['/End', '/TN', name]);
  const r = await runProcess('schtasks.exe', ['/Delete', '/TN', name, '/F']);
  const exists = await taskExists(name);
  return { name, ok: !exists, detail: exists ? (r.err || r.out || '删除失败').trim().split(/\r?\n/)[0] : '已删除' };
}

export async function installAllTasks(userId) {
  const results = [];
  for (const task of TASKS) {
    if (task.kind === 'exe' && !fs.existsSync(task.exe)) {
      results.push({ name: task.name, ok: false, detail: `缺少文件: ${task.exe}` });
      continue;
    }
    if (task.kind === 'ps' && !fs.existsSync(SAMPLER_PS)) {
      results.push({ name: task.name, ok: false, detail: `缺少文件: ${SAMPLER_PS}` });
      continue;
    }
    results.push(await registerTask(task, userId));
  }
  return results;
}

export async function uninstallAllTasks() {
  const results = [];
  for (const name of ALL_TASK_NAMES) results.push(await unregisterTask(name));
  return results;
}

export async function startLoggerTask() {
  return runProcess('schtasks.exe', ['/Run', '/TN', LOGGER_TASK_NAME]);
}

export async function stopLoggerTask() {
  return runProcess('schtasks.exe', ['/End', '/TN', LOGGER_TASK_NAME]);
}
