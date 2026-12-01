import fs from 'node:fs';
import { LOG_DIR, LOG_FILE } from './paths.js';

const MAX_SIZE = 1024 * 1024;

export function log(message) {
  const line = `[${new Date().toLocaleString('zh-CN', { hour12: false })}] ${message}\r\n`;
  try {
    fs.mkdirSync(LOG_DIR, { recursive: true });
    if (fs.existsSync(LOG_FILE) && fs.statSync(LOG_FILE).size > MAX_SIZE) {
      fs.renameSync(LOG_FILE, `${LOG_FILE}.1`);
    }
    fs.appendFileSync(LOG_FILE, line, 'utf8');
  } catch {
    // logging must never break automation
  }
}
