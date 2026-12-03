import { runProcess, splitArgs } from './util.js';
import { setPowerMode } from './wmi.js';

export async function executeAction(action, ctx = {}) {
  switch (action?.type) {
    case 'run': {
      if (!action.command) return { ok: false, detail: 'run 动作缺少 command' };
      const args = splitArgs(action.args || '');
      const detach = action.wait === false;
      const r = await runProcess(action.command, args, { detach, cwd: action.cwd });
      if (r.detached) return { ok: true, detail: `已启动: ${action.command}` };
      const errLine = (r.err || '').split(/\r?\n/).map((s) => s.trim()).filter(Boolean)[0] || '';
      return {
        ok: r.code === 0,
        detail: r.code === 0 ? `exit=0` : `exit=${r.code}${errLine ? `: ${errLine.slice(0, 200)}` : ''}`,
      };
    }
    case 'power-mode':
      return setPowerMode(action.mode, ctx);
    case 'deactivate-gpu':
      return { ok: false, unsupported: true, detail: '需要 LLT/NVAPI 才能安全休眠独显，本程序未实现' };
    default:
      return { ok: false, detail: `未知动作类型: ${action?.type}` };
  }
}
