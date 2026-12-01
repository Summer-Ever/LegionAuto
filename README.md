# LegionAuto

联想拯救者（Legion）自动化工具 —— Lenovo Legion Toolkit（LLT）自动化功能的独立替代实现。

锁屏进入安静模式、解锁进入野兽模式、插拔电源切换性能模式，并联动键盘灯。触发由 Windows 计划任务负责（可靠、崩溃不影响），托盘程序只作为控制面板。

## 功能

- **4 类触发器**：锁屏 / 解锁 / 登录 / AC↔电池切换
- **动作**：切换性能模式（安静/均衡/野兽）、执行任意命令、键盘灯开/关（配合 KbdLightService）
- **规则引擎**：`rules.json` 增删改，支持 exclusive、runOnStartup、启用/禁用
- **LLT 规则一键迁移**：读取 `%LOCALAPPDATA%\LenovoLegionToolkit\automation.json` 自动转换
- **托盘控制面板**：状态总览、规则列表、立即触发、暂停自动化、日志查看
- **静默运行**：计划任务通过 wscript 隐藏控制台，无窗口闪烁
- **键盘灯驱动守护**：托盘自动拉起 `iot_driver`，并注册登录启动任务

## 安装

下载 `LegionAutoSetup.exe`（单文件，内置 Node 运行时），双击安装。需要管理员权限。

安装到 `C:\Program Files\LegionAuto`，注册以下计划任务：

| 任务 | 触发 |
| --- | --- |
| `LegionAuto_SessionLock` | 锁屏 |
| `LegionAuto_SessionUnlock` | 解锁 |
| `LegionAuto_Logon` | 登录（延迟 15s） |
| `LegionAuto_PowerChange` | 电源事件（Kernel-Power 105） |
| `LegionAuto_Tray` | 登录启动托盘（延迟 10s） |
| `LegionAuto_IotDriver` | 登录启动键盘灯驱动（延迟 5s，仅当驱动存在） |

卸载：开始菜单「卸载 LegionAuto」，或「应用和功能」中卸载。

## 命令行

程序目录下的 `cli.js`（随安装包内置 node.exe）：

```bash
node cli.js status                  # 运行状态
node cli.js rule list               # 规则列表
node cli.js rule add --name "名称" --trigger session-lock --power quiet
node cli.js rule remove <id|名称>
node cli.js rule enable|disable <id|名称>
node cli.js rule run <id|名称>       # 立即执行
node cli.js trigger session-lock    # 手动触发事件
node cli.js pause | resume          # 暂停/恢复自动化
node cli.js migrate-llt             # 从 LLT 迁移规则
node cli.js power get|set quiet|balanced|performance
node cli.js log -n 50
```

触发器：`session-lock` `session-unlock` `logon` `ac-connect` `ac-disconnect` `manual`

## 数据位置

- 规则与状态：`%LOCALAPPDATA%\LegionAuto\`
- 日志：`%LOCALAPPDATA%\LegionAuto\logs\legion-auto.log`

## 从源码构建

需要 .NET Framework 4.x 的 `csc.exe` 和 Node.js（构建时用于打包）。

```powershell
powershell -ExecutionPolicy Bypass -File .\build.ps1
```

产物：`dist\LegionAutoSetup.exe`。

## 说明

- 性能模式切换走 `root\wmi LENOVO_GAMEZONE_DATA`（`GetSmartFanMode` / `SetSmartFanMode`），与 LLT 相同。
- 键盘灯依赖独立的 [KbdLightService](https://github.com/) 与 `iot_driver` 桥接，缺失时相关规则会失败但不影响其它规则。
- 与 Legion Zone 共存；与 LLT 的自动化功能重复，建议只保留其一。

## License

MIT
