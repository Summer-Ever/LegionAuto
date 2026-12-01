using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Text;
using System.Threading;
using System.Windows.Forms;

namespace LegionAuto
{
    internal static class Program
    {
        [STAThread]
        private static void Main(string[] args)
        {
            if (args.Length > 0 && args[0] == "/panel")
            {
                if (!IsElevated())
                {
                    LaunchPanelTask();
                    return;
                }
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                Application.Run(new PanelForm());
                return;
            }
            bool created;
            using (var mutex = new Mutex(true, "LegionAutoTray_SingleInstance", out created))
            {
                if (!created) return;
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                Application.Run(new TrayContext());
            }
        }

        private static bool IsElevated()
        {
            try
            {
                using (var identity = System.Security.Principal.WindowsIdentity.GetCurrent())
                {
                    var principal = new System.Security.Principal.WindowsPrincipal(identity);
                    return principal.IsInRole(System.Security.Principal.WindowsBuiltInRole.Administrator);
                }
            }
            catch
            {
                return false;
            }
        }

        private static void LaunchPanelTask()
        {
            try
            {
                var psi = new ProcessStartInfo("schtasks.exe", "/Run /TN LegionAuto_Panel");
                psi.UseShellExecute = false;
                psi.CreateNoWindow = true;
                psi.WindowStyle = ProcessWindowStyle.Hidden;
                psi.RedirectStandardOutput = true;
                psi.RedirectStandardError = true;
                using (Process p = Process.Start(psi)) { p.WaitForExit(8000); }
            }
            catch
            {
            }
        }
    }

    internal sealed class RunResult
    {
        public bool Ok;
        public string Output;
    }

    internal static class AppInfo
    {
        public static readonly string DataDir;
        public static readonly string LogFile;
        public static readonly string RulesFile;
        public static readonly string PauseFile;
        public static readonly string NodeExe;
        public static readonly string CliPath;
        public static readonly string AppDir;
        public static readonly string IotExe = @"C:\Program Files (x86)\iot_driver\iot_driver.exe";

        static AppInfo()
        {
            DataDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "LegionAuto");
            LogFile = Path.Combine(DataDir, "logs", "legion-auto.log");
            RulesFile = Path.Combine(DataDir, "rules.json");
            PauseFile = Path.Combine(DataDir, "paused");
            string exeDir = Path.GetDirectoryName(Application.ExecutablePath);
            AppDir = Path.GetDirectoryName(exeDir);
            CliPath = Path.Combine(AppDir, "cli.js");
            string node = ReadJsonString(Path.Combine(DataDir, "install.json"), "nodeExe");
            NodeExe = string.IsNullOrEmpty(node) ? "node.exe" : node;
        }

        public static RunResult RunNode(string args)
        {
            var psi = new ProcessStartInfo(NodeExe, "\"" + CliPath + "\" " + args);
            psi.UseShellExecute = false;
            psi.CreateNoWindow = true;
            psi.WorkingDirectory = AppDir;
            psi.RedirectStandardOutput = true;
            psi.RedirectStandardError = true;
            psi.StandardOutputEncoding = Encoding.UTF8;
            psi.StandardErrorEncoding = Encoding.UTF8;
            try
            {
                using (Process p = Process.Start(psi))
                {
                    string stdout = p.StandardOutput.ReadToEnd();
                    string stderr = p.StandardError.ReadToEnd();
                    p.WaitForExit(60000);
                    bool ok = p.HasExited && p.ExitCode == 0;
                    string output = (stdout + "\n" + stderr).Trim();
                    return new RunResult { Ok = ok, Output = output };
                }
            }
            catch (Exception e)
            {
                return new RunResult { Ok = false, Output = e.Message };
            }
        }

        public static string ReadJsonString(string file, string key)
        {
            try
            {
                if (!File.Exists(file)) return null;
                string text = File.ReadAllText(file);
                int keyIndex = text.IndexOf("\"" + key + "\"", StringComparison.Ordinal);
                if (keyIndex < 0) return null;
                int colon = text.IndexOf(':', keyIndex);
                if (colon < 0) return null;
                int quote = text.IndexOf('"', colon + 1);
                if (quote < 0) return null;
                var sb = new StringBuilder();
                for (int i = quote + 1; i < text.Length; i++)
                {
                    char c = text[i];
                    if (c == '\\' && i + 1 < text.Length)
                    {
                        sb.Append(text[++i]);
                        continue;
                    }
                    if (c == '"') break;
                    sb.Append(c);
                }
                return sb.ToString();
            }
            catch
            {
                return null;
            }
        }

        public static bool IsPaused
        {
            get
            {
                try { return File.Exists(PauseFile); }
                catch { return false; }
            }
        }

        public static void SetPaused(bool paused)
        {
            if (paused)
            {
                Directory.CreateDirectory(DataDir);
                File.WriteAllText(PauseFile, DateTime.Now.ToString("o"));
            }
            else
            {
                if (File.Exists(PauseFile)) File.Delete(PauseFile);
            }
        }

        public static void EnsureIotDriver()
        {
            try
            {
                if (!File.Exists(IotExe)) return;
                if (Process.GetProcessesByName("iot_driver").Length > 0) return;
                if ((DateTime.Now - _lastIotAttempt).TotalSeconds < 60) return;
                _lastIotAttempt = DateTime.Now;
                var psi = new ProcessStartInfo(IotExe);
                psi.UseShellExecute = false;
                psi.WorkingDirectory = Path.GetDirectoryName(IotExe);
                Process.Start(psi);
            }
            catch
            {
            }
        }

        private static DateTime _lastIotAttempt = DateTime.MinValue;

        public static string Trim(string s, int max)
        {
            if (s == null) return "";
            s = s.Replace("\r", " ").Replace("\n", " ").Trim();
            return s.Length <= max ? s : s.Substring(0, max - 1) + "…";
        }
    }

    internal sealed class TrayContext : ApplicationContext
    {
        private readonly Form _marshal;
        private readonly NotifyIcon _tray;
        private readonly ToolStripMenuItem _statusItem;
        private readonly ToolStripMenuItem _pauseItem;
        private readonly System.Windows.Forms.Timer _timer;
        private int _refreshing;
        private PanelForm _panel;

        public TrayContext()
        {
            _marshal = new Form();
            _marshal.ShowInTaskbar = false;
            IntPtr unused = _marshal.Handle;

            var menu = new ContextMenuStrip();
            _statusItem = new ToolStripMenuItem("状态读取中…");
            _statusItem.Enabled = false;
            menu.Items.Add(_statusItem);
            menu.Items.Add(new ToolStripSeparator());

            menu.Items.Add(new ToolStripMenuItem("打开控制面板", null, delegate { OpenPanel(); }));
            var triggerMenu = new ToolStripMenuItem("立即触发");
            AddTrigger(triggerMenu, "锁屏时", "session-lock");
            AddTrigger(triggerMenu, "解锁时", "session-unlock");
            AddTrigger(triggerMenu, "登录时", "logon");
            AddTrigger(triggerMenu, "检查电源变化", "ac-change");
            menu.Items.Add(triggerMenu);

            _pauseItem = new ToolStripMenuItem("暂停自动化");
            _pauseItem.Click += delegate { TogglePause(); };
            menu.Items.Add(_pauseItem);

            menu.Items.Add(new ToolStripMenuItem("刷新状态", null, delegate { RefreshAsync(); }));
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add(new ToolStripMenuItem("打开日志", null, delegate { OpenPath(AppInfo.LogFile); }));
            menu.Items.Add(new ToolStripMenuItem("编辑规则 (rules.json)", null, delegate { OpenPath(AppInfo.RulesFile); }));
            menu.Items.Add(new ToolStripMenuItem("打开程序目录", null, delegate { OpenPath(AppInfo.AppDir); }));
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add(new ToolStripMenuItem("退出", null, delegate { ExitApp(); }));
            menu.Opening += delegate { UpdatePauseText(); };

            _tray = new NotifyIcon();
            try { _tray.Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); }
            catch { }
            if (_tray.Icon == null) _tray.Icon = SystemIcons.Application;
            _tray.Text = "LegionAuto 自动化";
            _tray.Visible = true;
            _tray.ContextMenuStrip = menu;
            _tray.DoubleClick += delegate { OpenPanel(); };

            _timer = new System.Windows.Forms.Timer();
            _timer.Interval = 15000;
            _timer.Tick += delegate { RefreshAsync(); };
            _timer.Start();

            ShowBalloon("托盘已启动；双击打开控制面板", ToolTipIcon.Info);
            RefreshAsync();
        }

        private void OpenPanel()
        {
            try
            {
                if (_panel == null || _panel.IsDisposed)
                {
                    _panel = new PanelForm();
                    _panel.Show();
                }
                else
                {
                    if (_panel.WindowState == FormWindowState.Minimized) _panel.WindowState = FormWindowState.Normal;
                    _panel.Activate();
                }
            }
            catch (Exception e)
            {
                ShowBalloon("打开面板失败：" + e.Message, ToolTipIcon.Error);
            }
        }

        private void AddTrigger(ToolStripMenuItem parent, string label, string ev)
        {
            var item = new ToolStripMenuItem(label, null, delegate { RunTrigger(ev, label); });
            parent.DropDownItems.Add(item);
        }

        private void RunTrigger(string ev, string label)
        {
            ThreadPool.QueueUserWorkItem(delegate
            {
                RunResult r = AppInfo.RunNode("trigger " + ev);
                if (r.Ok)
                {
                    ShowBalloon("已执行：" + label, ToolTipIcon.Info);
                    RefreshAsync();
                }
                else
                {
                    ShowBalloon("执行失败：" + AppInfo.Trim(r.Output, 160), ToolTipIcon.Error);
                }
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
                    RunResult r = AppInfo.RunNode("status --brief");
                    string text = r.Ok ? ParseStatus(r.Output) : "状态读取失败（node 或 cli.js 不可用）";
                    try
                    {
                        _marshal.BeginInvoke(new Action(delegate
                        {
                            _statusItem.Text = text;
                            _tray.Text = AppInfo.Trim("LegionAuto | " + text, 63);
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

        private static string ParseStatus(string output)
        {
            var map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            string[] lines = output.Split('\n');
            foreach (string raw in lines)
            {
                string line = raw.Trim();
                int eq = line.IndexOf('=');
                if (eq <= 0) continue;
                map[line.Substring(0, eq)] = line.Substring(eq + 1).Trim();
            }
            string rules, enabled, paused, power, ac;
            map.TryGetValue("rules", out rules);
            map.TryGetValue("enabled", out enabled);
            map.TryGetValue("paused", out paused);
            map.TryGetValue("power", out power);
            map.TryGetValue("ac", out ac);
            if (rules == null) return "状态读取失败";

            string mode = PanelForm.ModeText(power);
            string acText = ac == "AC" ? "AC" : ac == "BAT" ? "电池" : "";
            string pauseText = paused == "1" ? "已暂停" : "运行中";
            return string.Format("模式: {0} | 规则: {1}/{2} | {3}{4}",
                mode, enabled, rules, pauseText, acText.Length > 0 ? " | " + acText : "");
        }

        private void TogglePause()
        {
            try
            {
                bool p = !AppInfo.IsPaused;
                AppInfo.SetPaused(p);
                ShowBalloon(p ? "已暂停自动化；计划任务仍运行但规则会被跳过" : "已恢复自动化",
                    p ? ToolTipIcon.Warning : ToolTipIcon.Info);
                UpdatePauseText();
            }
            catch (Exception e)
            {
                ShowBalloon("操作失败: " + AppInfo.Trim(e.Message, 150), ToolTipIcon.Error);
            }
        }

        private void UpdatePauseText()
        {
            try { _pauseItem.Text = AppInfo.IsPaused ? "恢复自动化" : "暂停自动化"; }
            catch { }
        }

        private void OpenPath(string target)
        {
            try
            {
                if (File.Exists(target)) Process.Start("notepad.exe", "\"" + target + "\"");
                else if (Directory.Exists(target)) Process.Start("explorer.exe", "\"" + target + "\"");
                else MessageBox.Show("尚不存在：\n" + target, "LegionAuto", MessageBoxButtons.OK, MessageBoxIcon.Information);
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
