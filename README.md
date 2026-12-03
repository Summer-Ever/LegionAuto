# LegionAuto

联想拯救者（Legion）自动化工具 —— Lenovo Legion Toolkit（LLT）自动化功能的独立替代实现。

锁屏进入安静模式、解锁进入野兽模式、插拔电源切换性能模式，并联动键盘灯。触发由 Windows 计划任务负责（可靠、崩溃不影响），托盘程序只作为控制面板。

内置性能模式记录器（整合自 `lenovo-legion-mode-logger`）：后台采样当前模式、风扇与电源，按天写入 CSV，并用环形图展示今日各模式使用时长。

## 功能

- **4 类触发器**：锁屏 / 解锁 / 登录 / AC↔电池切换
- **动作**：切换性能模式（安静/均衡/野兽）、执行任意命令、键盘灯开/关（配合 KbdLightService）
- **规则引擎**：`rules.json` 增删改，支持 exclusive、runOnStartup、启用/禁用
- **LLT 规则一键迁移**：读取 `%LOCALAPPDATA%\LenovoLegionToolkit\automation.json` 自动转换
- **性能模式历史**：每 2 秒采样，仅在变化时落盘；记录时间、模式切换、电源、电量、双风扇转速、前台进程与窗口标题
- **来源归因**：自动区分「自动化『规则名』」「手动」「命令行」「外部/未知」
- **模式校准**：Fn+Q 逐档读取原始值并自定义名称（安静/均衡/野兽/自定义）
- **现代控制面板**：自绘深/浅色主题、环形使用统计、历史/规则/日志三视图、暂停自动化、主题切换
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
| `LegionAuto_ModeLogger` | 登录（延迟 8s），常驻模式采样 |
| `LegionAuto_Tray` | 登录启动托盘（延迟 10s） |
| `LegionAuto_IotDriver` | 登录启动键盘灯驱动（延迟 5s，仅当驱动存在） |

卸载：开始菜单「卸载 LegionAuto」，或「应用和功能」中卸载。

## 命令行

程序目录下的 `cli.js`（随安装包内置 node.exe）：

```bash
node cli.js status                  # 运行状态（含记录器与今日切换次数）
node cli.js rule list               # 规则列表
node cli.js rule add --name "名称" --trigger session-lock --power quiet
node cli.js rule remove <id|名称>
node cli.js rule enable|disable <id|名称>
node cli.js rule run <id|名称>       # 立即执行
node cli.js trigger session-lock    # 手动触发事件
node cli.js pause | resume          # 暂停/恢复自动化
node cli.js migrate-llt             # 从 LLT 迁移规则
node cli.js power get|set quiet|balanced|performance
node cli.js history status          # 记录器状态与今日概况
node cli.js history stats [--day 2026-12-03] [--json]
node cli.js history recent [-n 20]  # 最近切换
node cli.js history probe           # 实时读取模式原始值（校准用）
node cli.js history names [--set 4=超能模式]
node cli.js history import [--from 目录]  # 导入旧版 logger 的 CSV
node cli.js history start|stop      # 手动启停采样器
node cli.js history prune [--days 180]
node cli.js log -n 50
```

触发器：`session-lock` `session-unlock` `logon` `ac-connect` `ac-disconnect` `manual`

## 数据位置

- 规则与状态：`%LOCALAPPDATA%\LegionAuto\`
- 模式历史：`%LOCALAPPDATA%\LegionAuto\history\mode-YYYYMMDD.csv`（UTF-8 BOM，Excel 可直接打开）
- 模式名称、最近一次切换、主题：`mode-map.json` / `last-switch.json` / `theme.json`
- 日志：`%LOCALAPPDATA%\LegionAuto\logs\legion-auto.log`、`logs\mode-sampler.log`

CSV 列：`时间,事件,原模式,新模式,Thermal原始值,SmartFan原始值,电源,电量%,风扇1转速,风扇2转速,前台进程,窗口标题,来源`。

## 性能设计

- 采样器是常驻 PowerShell（计划任务隐藏运行），每 2 秒读取一次 WMI，**仅在与上次不同才追加一行 CSV**，空闲开销可忽略。
- 托盘/控制面板不再定时启动 node 进程，而是直接用 `System.Management` 读取 WMI；界面刷新与 IO 在后台线程完成，UI 只做绘制。
- 控制面板三个定时器分别负责实时数值（1.2s）、文件数据（6s）、日志（仅日志页 2s），隐藏时自动降频。
- 历史 CSV 只保留必要字段，定期用 `history prune` 清理旧数据。

## 从源码构建

需要 .NET Framework 4.x 的 `csc.exe` 和 Node.js（构建时用于打包）。

```powershell
powershell -ExecutionPolicy Bypass -File .\build.ps1
```

产物：`dist\LegionAutoSetup.exe`。

## 说明

- 性能模式切换走 `root\wmi LENOVO_GAMEZONE_DATA`（`GetSmartFanMode` / `SetSmartFanMode`），与 LLT 相同；读取模式原始值需要管理员权限，控制面板通过计划任务以管理员身份启动。
- 键盘灯依赖独立的 [KbdLightService](https://github.com/) 与 `iot_driver` 桥接，缺失时相关规则会失败但不影响其它规则。
- 与 Legion Zone 共存；与 LLT 的自动化功能重复，建议只保留其一。

## License

MIT
