using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Threading;
using System.Windows.Forms;

namespace LegionAuto
{
    internal static class Program
    {
        [STAThread]
        private static void Main(string[] args)
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
            Application.ThreadException += delegate(object sender, ThreadExceptionEventArgs e)
            {
                AppInfo.LogCrash(e.Exception, "UI 线程异常");
                try
                {
                    MessageBox.Show("发生异常，已写入崩溃日志：\n" + AppInfo.CrashFile +
                                    "\n\n" + AppInfo.Trim(e.Exception.Message, 200),
                        "LegionAuto", MessageBoxButtons.OK, MessageBoxIcon.Error);
                }
                catch
                {
                }
            };
            AppDomain.CurrentDomain.UnhandledException += delegate(object sender, UnhandledExceptionEventArgs e)
            {
                AppInfo.LogCrash(e.ExceptionObject as Exception, "未处理异常");
            };
            Theme.Init();

            if (args.Length > 0 && args[0] == "/probe")
            {
                Application.Run(new ProbeForm());
                return;
            }

            bool panel = args.Length > 0 && args[0] == "/panel";
            bool dev = false;
            int tab = 0;
            foreach (string arg in args)
            {
                if (arg == "/dev") dev = true;
                else if (arg.StartsWith("/tab:", StringComparison.OrdinalIgnoreCase)) int.TryParse(arg.Substring(5), out tab);
            }

            if (panel)
            {
                if (!dev && !AppInfo.IsElevated)
                {
                    OpenElevatedPanel(tab);
                    return;
                }
                // 面板必须由托盘进程承载：关掉窗口后托盘图标仍在。
                // 已有托盘实例时只写请求文件，由它自己把面板调出来。
                bool createdTray;
                using (var trayMutex = new Mutex(true, AppInfo.IsElevated ? AdminTrayMutex : TrayMutex, out createdTray))
                {
                    if (!createdTray)
                    {
                        PanelRequest.Write(tab);
                        return;
                    }
                    Application.Run(new TrayContext(dev, tab));
                }
                return;
            }

            if (!dev && !AppInfo.IsElevated)
            {
                // 手动双击 exe 得到的是非提权进程，读不到联想 WMI；交给提权实例。
                if (ElevatedTrayRunning()) return;
                if (RelaunchElevated(null)) return;
            }

            bool created;
            using (var mutex = new Mutex(true, AppInfo.IsElevated ? AdminTrayMutex : TrayMutex, out created))
            {
                if (!created) return;
                Application.Run(new TrayContext(dev));
            }
        }

        private const string TrayMutex = "LegionAutoTray_SingleInstance";
        private const string AdminTrayMutex = "LegionAutoTray_SingleInstance_Admin";

        private static bool ElevatedTrayRunning()
        {
            try
            {
                using (Mutex.OpenExisting(AdminTrayMutex)) return true;
            }
            catch (WaitHandleCannotBeOpenedException)
            {
                return false;
            }
            catch
            {
                return false;
            }
        }

        private static void OpenElevatedPanel(int tab)
        {
            // 提权实例才能读联想 WMI。请求文件让已在运行的提权托盘自己前置面板。
            PanelRequest.Write(tab);
            if (ElevatedTrayRunning()) return;
            if (TryRunTask(TaskSvc.PanelTask) && WaitTray(4000)) return;
            RelaunchElevated("/panel /tab:" + tab);
        }

        private static bool TryRunTask(string name)
        {
            try
            {
                var psi = new ProcessStartInfo("schtasks.exe", "/Run /TN " + name);
                psi.UseShellExecute = false;
                psi.CreateNoWindow = true;
                psi.WindowStyle = ProcessWindowStyle.Hidden;
                psi.RedirectStandardOutput = true;
                psi.RedirectStandardError = true;
                using (Process p = Process.Start(psi))
                {
                    p.StandardOutput.ReadToEnd();
                    p.StandardError.ReadToEnd();
                    p.WaitForExit(8000);
                    return p.HasExited && p.ExitCode == 0;
                }
            }
            catch
            {
                return false;
            }
        }

        private static bool WaitTray(int timeoutMs)
        {
            for (int waited = 0; waited < timeoutMs; waited += 200)
            {
                if (ElevatedTrayRunning()) return true;
                Thread.Sleep(200);
            }
            return false;
        }

        private static bool RelaunchElevated(string arguments)
        {
            try
            {
                var psi = new ProcessStartInfo(Application.ExecutablePath, arguments ?? "");
                psi.UseShellExecute = true;
                psi.Verb = "runas";
                psi.WorkingDirectory = AppInfo.AppDir;
                Process.Start(psi);
                return true;
            }
            catch
            {
                // 用户拒绝 UAC 时以只读模式继续，界面会提示需要管理员权限。
                return false;
            }
        }
    }

    internal sealed class TrayContext : ApplicationContext
    {
        private readonly Form _marshal;
        private readonly NotifyIcon _tray;
        private readonly ToolStripMenuItem _statusItem;
        private readonly ToolStripMenuItem _pauseItem;
        private readonly ToolStripMenuItem _samplerItem;
        private readonly System.Windows.Forms.Timer _timer;
        private readonly System.Windows.Forms.Timer _requestTimer;
        private readonly bool _dev;
        private int _refreshing;
        private long _requestSeen;
        private PanelForm _panel;
        private ProbeForm _probe;

        public TrayContext(bool dev) : this(dev, -1)
        {
        }

        public TrayContext(bool dev, int initialTab)
        {
            _dev = dev;
            _marshal = new Form();
            _marshal.ShowInTaskbar = false;
            IntPtr unused = _marshal.Handle;

            var menu = new ContextMenuStrip();
            _statusItem = new ToolStripMenuItem("状态读取中…");
            _statusItem.Enabled = false;
            menu.Items.Add(_statusItem);
            menu.Items.Add(new ToolStripSeparator());

            menu.Items.Add(new ToolStripMenuItem("打开控制面板", null, delegate { OpenPanel(0); }));
            menu.Items.Add(new ToolStripMenuItem("设置…", null, delegate { OpenPanel(3); }));

            var triggerMenu = new ToolStripMenuItem("立即触发");
            AddTrigger(triggerMenu, "锁屏时", "session-lock");
            AddTrigger(triggerMenu, "解锁时", "session-unlock");
            AddTrigger(triggerMenu, "登录时", "logon");
            AddTrigger(triggerMenu, "检查电源变化", "ac-change");
            menu.Items.Add(triggerMenu);

            _pauseItem = new ToolStripMenuItem("暂停自动化");
            _pauseItem.Click += delegate { TogglePause(); };
            menu.Items.Add(_pauseItem);
            menu.Items.Add(new ToolStripSeparator());

            menu.Items.Add(new ToolStripMenuItem("校准性能模式…", null, delegate { OpenProbe(); }));
            _samplerItem = new ToolStripMenuItem("启动模式记录器");
            _samplerItem.Click += delegate { ToggleSampler(); };
            menu.Items.Add(_samplerItem);
            menu.Items.Add(new ToolStripSeparator());

            menu.Items.Add(new ToolStripMenuItem("打开日志", null, delegate { OpenPath(AppInfo.LogFile); }));
            menu.Items.Add(new ToolStripMenuItem("打开崩溃日志", null, delegate { OpenPath(AppInfo.CrashFile); }));
            menu.Items.Add(new ToolStripMenuItem("编辑规则 (rules.json)", null, delegate { OpenPath(AppInfo.RulesFile); }));
            menu.Items.Add(new ToolStripMenuItem("打开历史目录", null, delegate { OpenFolder(AppInfo.HistoryDir); }));
            menu.Items.Add(new ToolStripMenuItem("打开程序目录", null, delegate { OpenFolder(AppInfo.AppDir); }));
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add(new ToolStripMenuItem("退出", null, delegate { ExitApp(); }));
            menu.Opening += delegate { UpdateMenuText(); };

            _tray = new NotifyIcon();
            try { _tray.Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); }
            catch { }
            if (_tray.Icon == null) _tray.Icon = SystemIcons.Application;
            _tray.Text = "LegionAuto 自动化";
            _tray.Visible = true;
            _tray.ContextMenuStrip = menu;
            _tray.DoubleClick += delegate { OpenPanel(0); };

            _timer = new System.Windows.Forms.Timer();
            _timer.Interval = 20000;
            _timer.Tick += delegate { RefreshAsync(); };
            _timer.Start();

            _requestSeen = PanelRequest.LastTicks();
            _requestTimer = new System.Windows.Forms.Timer();
            _requestTimer.Interval = 1500;
            _requestTimer.Tick += delegate { CheckPanelRequest(); };
            _requestTimer.Start();

            ShowBalloon("托盘已启动；双击打开控制面板", ToolTipIcon.Info);
            RefreshAsync();
            if (initialTab >= 0) OpenPanel(initialTab);
        }

        // 快捷方式以普通权限运行时，只写请求文件；由这个提权托盘把面板拉起来。
        private void CheckPanelRequest()
        {
            if (!AppInfo.IsElevated) return;
            long ticks = PanelRequest.LastTicks();
            if (ticks == 0 || ticks <= _requestSeen) return;
            _requestSeen = ticks;
            int tab;
            if (PanelRequest.TryRead(out tab)) OpenPanel(tab);
        }

        private void OpenPanel(int tab)
        {
            try
            {
                if (_panel == null || _panel.IsDisposed)
                {
                    _panel = new PanelForm(tab);
                    _panel.Show();
                }
                else
                {
                    if (_panel.WindowState == FormWindowState.Minimized) _panel.WindowState = FormWindowState.Normal;
                    _panel.SelectTab(tab);
                    _panel.Activate();
                }
            }
            catch (Exception e)
            {
                ShowBalloon("打开面板失败：" + e.Message, ToolTipIcon.Error);
            }
        }

        private void OpenProbe()
        {
            try
            {
                if (_probe == null || _probe.IsDisposed) _probe = new ProbeForm();
                _probe.Show();
                _probe.Activate();
            }
            catch (Exception e)
            {
                ShowBalloon("打开校准失败：" + e.Message, ToolTipIcon.Error);
            }
        }

        private void AddTrigger(ToolStripMenuItem parent, string label, string ev)
        {
            parent.DropDownItems.Add(new ToolStripMenuItem(label, null, delegate { RunTrigger(ev, label); }));
        }

        private void RunTrigger(string ev, string label)
        {
            ThreadPool.QueueUserWorkItem(delegate
            {
                RunResult result = AppInfo.RunNode("trigger " + ev);
                if (result.Ok)
                {
                    ShowBalloon("已执行：" + label, ToolTipIcon.Info);
                    RefreshAsync();
                }
                else
                {
                    ShowBalloon("执行失败：" + AppInfo.Trim(result.Output, 160), ToolTipIcon.Error);
                }
            });
        }

        private void ToggleSampler()
        {
            bool running = History.SamplerRunning();
            ThreadPool.QueueUserWorkItem(delegate
            {
                string message;
                try
                {
                    var psi = new ProcessStartInfo("schtasks.exe",
                        (running ? "/End" : "/Run") + " /TN LegionAuto_ModeLogger");
                    psi.UseShellExecute = false;
                    psi.CreateNoWindow = true;
                    psi.RedirectStandardOutput = true;
                    psi.RedirectStandardError = true;
                    using (Process p = Process.Start(psi))
                    {
                        string output = (p.StandardOutput.ReadToEnd() + p.StandardError.ReadToEnd()).Trim();
                        p.WaitForExit(8000);
                        message = p.HasExited && p.ExitCode == 0
                            ? (running ? "已请求停止记录器" : "已请求启动记录器")
                            : "操作失败：" + AppInfo.Trim(output, 140);
                    }
                }
                catch (Exception e)
                {
                    message = "操作失败：" + e.Message;
                }
                ShowBalloon(message, running ? ToolTipIcon.Warning : ToolTipIcon.Info);
                Thread.Sleep(700);
                RefreshAsync();
            });
        }

        private void RefreshAsync()
        {
            if (Interlocked.Exchange(ref _refreshing, 1) == 1) return;
            ThreadPool.QueueUserWorkItem(delegate
            {
                try
                {
                    AppInfo.EnsureIotDriver();
                    string text = BuildStatus();
                    bool sampler = History.SamplerRunning();
                    try
                    {
                        _marshal.BeginInvoke(new Action(delegate
                        {
                            _statusItem.Text = text;
                            _tray.Text = AppInfo.Trim("LegionAuto | " + text, 63);
                            _samplerItem.Text = sampler ? "停止模式记录器" : "启动模式记录器";
                            UpdateMenuText();
                        }));
                    }
                    catch
                    {
                    }
                }
                finally
                {
                    Interlocked.Exchange(ref _refreshing, 0);
                }
            });
        }

        private static string BuildStatus()
        {
            try
            {
                LiveMode live = Gz.Read();
                List<RuleInfo> rules = Rules.Load();
                int enabled = 0;
                foreach (RuleInfo rule in rules) if (rule.Enabled) enabled++;
                string mode = live.Available ? History.ModeName(live.Primary) : "未知";
                bool? ac = Gz.AcOnline();
                string acText = ac.HasValue ? (ac.Value ? " | AC" : " | 电池") : "";
                return "模式: " + mode + " | 规则 " + enabled + "/" + rules.Count + " | " +
                       (AppInfo.IsPaused ? "已暂停" : "运行中") + acText;
            }
            catch
            {
                return "状态读取失败";
            }
        }

        private void UpdateMenuText()
        {
            try { _pauseItem.Text = AppInfo.IsPaused ? "恢复自动化" : "暂停自动化"; }
            catch { }
        }

        private void TogglePause()
        {
            try
            {
                bool paused = !AppInfo.IsPaused;
                AppInfo.SetPaused(paused);
                ShowBalloon(paused ? "已暂停自动化；计划任务仍运行但规则会被跳过" : "已恢复自动化",
                    paused ? ToolTipIcon.Warning : ToolTipIcon.Info);
                UpdateMenuText();
                RefreshAsync();
            }
            catch (Exception e)
            {
                ShowBalloon("操作失败: " + AppInfo.Trim(e.Message, 150), ToolTipIcon.Error);
            }
        }

        private void OpenPath(string target)
        {
            try
            {
                if (System.IO.File.Exists(target)) Process.Start("notepad.exe", "\"" + target + "\"");
                else if (System.IO.Directory.Exists(target)) Process.Start("explorer.exe", "\"" + target + "\"");
                else MessageBox.Show("尚不存在：\n" + target, "LegionAuto", MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
            catch (Exception e)
            {
                MessageBox.Show(e.Message, "LegionAuto", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        private static void OpenFolder(string dir)
        {
            try
            {
                System.IO.Directory.CreateDirectory(dir);
                Process.Start("explorer.exe", "\"" + dir + "\"");
            }
            catch (Exception e)
            {
                MessageBox.Show(e.Message, "LegionAuto", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        private void ExitApp()
        {
            try
            {
                _timer.Stop();
                if (_panel != null && !_panel.IsDisposed) _panel.Close();
                if (_probe != null && !_probe.IsDisposed) _probe.Close();
                _tray.Visible = false;
                _tray.Dispose();
            }
            catch
            {
            }
            try { _marshal.Dispose(); }
            catch { }
            ExitThread();
        }

        private void ShowBalloon(string message, ToolTipIcon icon)
        {
            try
            {
                _marshal.BeginInvoke(new Action(delegate
                {
                    _tray.ShowBalloonTip(3000, "LegionAuto", AppInfo.Trim(message, 250), icon);
                }));
            }
            catch
            {
            }
        }
    }
}
