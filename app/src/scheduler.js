import fs from 'node:fs';
import path from 'node:path';
import { TASKS_DIR, NODE_EXE, CLI_PATH, APP_DIR, TRAY_EXE, HIDDEN_VBS, IOT_EXE } from './paths.js';
import { runProcess } from './util.js';

const WINDIR = process.env.WINDIR || 'C:\\Windows';
const WSCRIPT = path.join(WINDIR, 'System32', 'wscript.exe');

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
    name: 'LegionAuto_Tray',
    desc: '开机启动 LegionAuto 托盘控制面板',
    kind: 'exe',
    exe: TRAY_EXE,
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
  onDemand: true,
  trigger: '',
};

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

function buildXml(task, userId) {
  const triggerXml = task.trigger.replaceAll('__USER__', esc(userId));
  const actionXml = task.kind === 'exe'
    ? `<Exec>
      <Command>${esc(task.exe)}</Command>${task.args ? `
      <Arguments>${esc(task.args)}</Arguments>` : ''}
      <WorkingDirectory>${esc(APP_DIR)}</WorkingDirectory>
    </Exec>`
    : `<Exec>
      <Command>${esc(WSCRIPT)}</Command>
      <Arguments>${esc(`"${HIDDEN_VBS}" "${NODE_EXE}" "${CLI_PATH}" ${task.args}`)}</Arguments>
      <WorkingDirectory>${esc(APP_DIR)}</WorkingDirectory>
    </Exec>`;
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
    <ExecutionTimeLimit>PT3M</ExecutionTimeLimit>
    <Priority>4</Priority>
  </Settings>
  <Actions Context="Author">
    ${actionXml}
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
    results.push(await registerTask(task, userId));
  }
  return results;
}

export async function uninstallAllTasks() {
  const results = [];
  for (const name of ALL_TASK_NAMES) results.push(await unregisterTask(name));
  return results;
}
