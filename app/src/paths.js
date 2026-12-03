import path from 'node:path';
import os from 'node:os';
import { fileURLToPath } from 'node:url';

const __dirname = path.dirname(fileURLToPath(import.meta.url));

export const APP_DIR = path.resolve(__dirname, '..');
export const CLI_PATH = path.join(APP_DIR, 'cli.js');
export const NODE_EXE = process.execPath;
export const TRAY_EXE = path.join(APP_DIR, 'bin', 'LegionAutoTray.exe');
export const HIDDEN_VBS = path.join(APP_DIR, 'hidden.vbs');
export const SAMPLER_PS = path.join(APP_DIR, 'src', 'ps', 'ModeSampler.ps1');

// LEGIONAUTO_DATA_DIR is used by tests / portable runs.
const DATA_OVERRIDE = process.env.LEGIONAUTO_DATA_DIR;
export const DATA_DIR = DATA_OVERRIDE
  ? path.resolve(DATA_OVERRIDE)
  : path.join(os.homedir(), 'AppData', 'Local', 'LegionAuto');
export const RULES_FILE = path.join(DATA_DIR, 'rules.json');
export const STATE_FILE = path.join(DATA_DIR, 'state.json');
export const TASKS_DIR = path.join(DATA_DIR, 'tasks');
export const LOG_DIR = path.join(DATA_DIR, 'logs');
export const LOG_FILE = path.join(LOG_DIR, 'legion-auto.log');
export const PAUSE_FILE = path.join(DATA_DIR, 'paused');
export const INSTALL_FILE = path.join(DATA_DIR, 'install.json');
export const HISTORY_DIR = path.join(DATA_DIR, 'history');
export const MODE_MAP_FILE = path.join(DATA_DIR, 'mode-map.json');
export const LAST_SWITCH_FILE = path.join(DATA_DIR, 'last-switch.json');
export const THEME_FILE = path.join(DATA_DIR, 'theme.json');

export const IOT_EXE = 'C:\\Program Files (x86)\\iot_driver\\iot_driver.exe';
