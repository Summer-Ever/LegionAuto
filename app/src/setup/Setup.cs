using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.IO.Compression;
using System.Reflection;
using System.Text;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

namespace LegionAutoSetup
{
    internal static class Program
    {
        private const string AppName = "LegionAuto";
        private const string RegKey = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\LegionAuto";

        [STAThread]
        private static void Main(string[] args)
        {
            if (args.Length >= 2 && args[0] == "/uninstall-run")
            {
                RunUninstall(args[1], args.Length > 2 && args[2] == "purge");
                return;
            }
            if (args.Length >= 1 && args[0] == "/uninstall")
            {
                RelaunchFromTemp("/uninstall-run \"" + InstallDir + "\"");
                return;
            }
            if (args.Length >= 1 && args[0] == "/ui-run")
            {
                RunUi();
                return;
            }
            if (args.Length >= 1 && args[0] == "/silent")
            {
                bool purge = args.Length > 1 && args[1] == "purge";
                Environment.Exit(RunSilent(purge));
                return;
            }
            if (IsInsideInstallDir(Application.ExecutablePath))
            {
                RelaunchFromTemp("/ui-run");
                return;
            }
            RunUi();
        }

        internal static string LogPath
        {
            get { return Path.Combine(Path.GetTempPath(), "LegionAutoSetup.log"); }
        }

        private static void SilentLog(string line)
        {
            try { File.AppendAllText(LogPath, DateTime.Now.ToString("HH:mm:ss") + " " + line + "\r\n", Encoding.UTF8); }
            catch { }
        }

        private static int RunSilent(bool purge)
        {
            try { if (File.Exists(LogPath)) File.Delete(LogPath); } catch { }
            string dir = InstallDir;
            string zip = Path.Combine(Path.GetTempPath(), "LegionAutoPayload_" + Guid.NewGuid().ToString("N") + ".zip");
            try
            {
                if (purge)
                {
                    KillTray();
                    string uo;
                    int uc = RunNode(dir, "uninstall --purge", out uo);
                    SilentLog("uninstall(purge) exit=" + uc + "\n" + uo);
                    RemoveShortcuts();
                    RemoveRegistry();
                    try { if (Directory.Exists(dir)) Directory.Delete(dir, true); } catch { }
                    SilentLog("purge done");
                    return uc == 0 ? 0 : 1;
                }

                KillTray();
                using (Stream s = Assembly.GetExecutingAssembly().GetManifestResourceStream("payload.zip"))
                {
                    if (s == null) throw new Exception("missing payload resource");
                    using (FileStream fs = File.Create(zip)) s.CopyTo(fs);
                }
                if (Directory.Exists(dir))
                {
                    foreach (string f in Directory.GetFiles(dir, "*", SearchOption.AllDirectories))
                        try { File.SetAttributes(f, FileAttributes.Normal); } catch { }
                    try { Directory.Delete(dir, true); } catch (Exception e) { SilentLog("clean warn: " + e.Message); }
                }
                Directory.CreateDirectory(dir);
                ZipFile.ExtractToDirectory(zip, dir);
                try { File.Delete(zip); } catch { }
                try { File.Copy(Application.ExecutablePath, Path.Combine(dir, "Setup.exe"), true); } catch { }
                SilentLog("extracted to " + dir);

                string output;
                int code = RunNode(dir, "install", out output);
                SilentLog("install exit=" + code + "\n" + output);
                if (code != 0) return 1;

                string tray = Path.Combine(dir, "app", "bin", "LegionAutoTray.exe");
                string setup = Path.Combine(dir, "Setup.exe");
                string sm = StartMenuDir;
                Directory.CreateDirectory(sm);
                CreateShortcut(Path.Combine(sm, "LegionAuto 控制面板.lnk"), tray, "/panel", Path.Combine(dir, "app"), "LegionAuto 控制面板");
                CreateShortcut(Path.Combine(sm, "卸载 LegionAuto.lnk"), setup, "/uninstall", dir, "卸载 LegionAuto");
                CreateShortcut(DesktopLnk, tray, "/panel", Path.Combine(dir, "app"), "LegionAuto 控制面板");
                WriteRegistry();
                SilentLog("shortcuts+registry done");

                try
                {
                    var psi = new ProcessStartInfo(tray);
                    psi.UseShellExecute = false;
                    psi.WorkingDirectory = Path.Combine(dir, "app");
                    Process.Start(psi);
                    SilentLog("tray started");
                }
                catch (Exception e) { SilentLog("tray start warn: " + e.Message); }
                return 0;
            }
            catch (Exception e)
            {
                SilentLog("ERROR " + e);
                return 1;
            }
            finally
            {
                try { if (File.Exists(zip)) File.Delete(zip); } catch { }
            }
        }

        internal static void RemoveShortcuts()
        {
            try
            {
                string sm = StartMenuDir;
                if (Directory.Exists(sm)) Directory.Delete(sm, true);
                if (File.Exists(DesktopLnk)) File.Delete(DesktopLnk);
            }
            catch { }
        }

        private static void RunUi()
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.Run(new SetupForm());
        }

        private static bool IsInsideInstallDir(string exePath)
        {
            try
            {
                string dir = InstallDir.TrimEnd('\\') + "\\";
                return exePath.StartsWith(dir, StringComparison.OrdinalIgnoreCase);
            }
            catch
            {
                return false;
            }
        }

        internal static string InstallDir
        {
            get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), AppName); }
        }

        private static void RelaunchFromTemp(string arguments)
        {
            string temp = Path.Combine(Path.GetTempPath(), "LegionAutoSetup_" + Guid.NewGuid().ToString("N") + ".exe");
            File.Copy(Application.ExecutablePath, temp, true);
            var psi = new ProcessStartInfo(temp, arguments);
            psi.UseShellExecute = false;
            Process.Start(psi);
        }

        internal static int RunNode(string workDir, string arguments, out string output)
        {
            string node = Path.Combine(workDir, "node.exe");
            string cli = Path.Combine(workDir, "app", "cli.js");
            if (!File.Exists(node) || !File.Exists(cli))
            {
                output = "缺少 node.exe 或 app\\cli.js：" + workDir;
                return -1;
            }
            var psi = new ProcessStartInfo(node, "\"" + cli + "\" " + arguments);
            psi.UseShellExecute = false;
            psi.CreateNoWindow = true;
            psi.WorkingDirectory = Path.Combine(workDir, "app");
            psi.RedirectStandardOutput = true;
            psi.RedirectStandardError = true;
            psi.StandardOutputEncoding = Encoding.UTF8;
            psi.StandardErrorEncoding = Encoding.UTF8;
            try
            {
                using (Process p = Process.Start(psi))
                {
                    string so = p.StandardOutput.ReadToEnd();
                    string se = p.StandardError.ReadToEnd();
                    p.WaitForExit(120000);
                    output = (so + "\n" + se).Trim();
                    return p.HasExited ? p.ExitCode : -1;
                }
            }
            catch (Exception e)
            {
                output = e.Message;
                return -1;
            }
        }

        internal static void KillTray()
        {
            try
            {
                var psi = new ProcessStartInfo("taskkill.exe", "/IM LegionAutoTray.exe /F");
                psi.UseShellExecute = false;
                psi.CreateNoWindow = true;
                psi.RedirectStandardOutput = true;
                psi.RedirectStandardError = true;
                using (Process p = Process.Start(psi)) { p.WaitForExit(5000); }
            }
            catch
            {
            }
        }

        internal static void CreateShortcut(string lnkPath, string target, string arguments, string workDir, string description)
        {
            try
            {
                Type t = Type.GetTypeFromProgID("WScript.Shell");
                if (t == null) return;
                object shell = Activator.CreateInstance(t);
                object sc = t.InvokeMember("CreateShortcut", BindingFlags.InvokeMethod, null, shell, new object[] { lnkPath });
                Type st = sc.GetType();
                st.InvokeMember("TargetPath", BindingFlags.SetProperty, null, sc, new object[] { target });
                st.InvokeMember("Arguments", BindingFlags.SetProperty, null, sc, new object[] { arguments ?? "" });
                st.InvokeMember("WorkingDirectory", BindingFlags.SetProperty, null, sc, new object[] { workDir });
                st.InvokeMember("IconLocation", BindingFlags.SetProperty, null, sc, new object[] { target + ",0" });
                st.InvokeMember("Description", BindingFlags.SetProperty, null, sc, new object[] { description });
                st.InvokeMember("Save", BindingFlags.InvokeMethod, null, sc, null);
            }
            catch
            {
            }
        }

        internal static string StartMenuDir
        {
            get
            {
                return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonPrograms), AppName);
            }
        }

        internal static string DesktopLnk
        {
            get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonDesktopDirectory), "LegionAuto 控制面板.lnk"); }
        }

        internal static void WriteRegistry()
        {
            try
            {
                string setup = Path.Combine(InstallDir, "Setup.exe");
                using (RegistryKey k = Registry.LocalMachine.CreateSubKey(RegKey))
                {
                    k.SetValue("DisplayName", "LegionAuto 自动化");
                    k.SetValue("DisplayVersion", "1.2.1");
                    k.SetValue("Publisher", "LegionAuto");
                    k.SetValue("InstallLocation", InstallDir);
                    k.SetValue("DisplayIcon", Path.Combine(InstallDir, "app", "bin", "LegionAutoTray.exe"));
                    k.SetValue("UninstallString", "\"" + setup + "\" /uninstall");
                    k.SetValue("NoModify", 1, RegistryValueKind.DWord);
                    k.SetValue("NoRepair", 1, RegistryValueKind.DWord);
                }
            }
            catch
            {
            }
        }

        internal static void RemoveRegistry()
        {
            try { Registry.LocalMachine.DeleteSubKeyTree(RegKey, false); }
            catch { }
        }

        private static void RunUninstall(string dir, bool purge)
        {
            KillTray();
            string output;
            if (Directory.Exists(dir)) RunNode(dir, "uninstall" + (purge ? " --purge" : ""), out output);
            try
            {
                string sm = StartMenuDir;
                if (Directory.Exists(sm)) Directory.Delete(sm, true);
                if (File.Exists(DesktopLnk)) File.Delete(DesktopLnk);
            }
            catch { }
            RemoveRegistry();
            Thread.Sleep(400);
            try
            {
                if (Directory.Exists(dir)) Directory.Delete(dir, true);
            }
            catch { }
            try
            {
                MessageBox.Show("LegionAuto 已卸载。" + (purge ? "\n配置与日志已删除。" : "\n配置与日志保留在 %LOCALAPPDATA%\\LegionAuto。"),
                    "LegionAuto", MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
            catch { }
        }
    }

    internal sealed class SetupForm : Form
    {
        private readonly Label _title;
        private readonly Label _status;
        private readonly ProgressBar _bar;
        private readonly Button _install;
        private readonly Button _uninstall;
        private readonly CheckBox _purge;
        private readonly CheckBox _autostartTray;

        public SetupForm()
        {
            Text = "LegionAuto 安装程序";
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            StartPosition = FormStartPosition.CenterScreen;
            ClientSize = new Size(460, 250);
            Font = new Font("Microsoft YaHei UI", 9f);

            _title = new Label();
            _title.Text = "LegionAuto — 联想拯救者自动化（LLT 自动化替代）";
            _title.Font = new Font("Microsoft YaHei UI", 10f, FontStyle.Bold);
            _title.SetBounds(18, 16, 424, 24);
            Controls.Add(_title);

            _status = new Label();
            _status.Text = "锁屏进入安静模式，解锁进入野兽模式；由计划任务触发，托盘显示状态，并记录性能模式使用历史。";
            _status.SetBounds(18, 44, 424, 44);
            Controls.Add(_status);

            _bar = new ProgressBar();
            _bar.SetBounds(18, 92, 424, 16);
            _bar.Style = ProgressBarStyle.Continuous;
            Controls.Add(_bar);

            _autostartTray = new CheckBox();
            _autostartTray.Text = "开机自动启动托盘（推荐）";
            _autostartTray.Checked = true;
            _autostartTray.SetBounds(18, 118, 300, 22);
            Controls.Add(_autostartTray);

            _purge = new CheckBox();
            _purge.Text = "卸载时同时删除规则与日志";
            _purge.SetBounds(18, 142, 300, 22);
            Controls.Add(_purge);

            _install = new Button();
            _install.Text = "安装";
            _install.SetBounds(238, 190, 96, 32);
            _install.Click += delegate { DoInstall(); };
            Controls.Add(_install);

            _uninstall = new Button();
            _uninstall.Text = "卸载";
            _uninstall.SetBounds(346, 190, 96, 32);
            _uninstall.Click += delegate { DoUninstall(); };
            Controls.Add(_uninstall);

            if (Directory.Exists(Program.InstallDir))
                _status.Text = "检测到已安装于 " + Program.InstallDir + "\n再次安装将覆盖程序文件（保留你的规则）。";
        }

        private void DoInstall()
        {
            _install.Enabled = false;
            _uninstall.Enabled = false;
            _bar.Value = 0;
            string dir = Program.InstallDir;
            string zip = Path.Combine(Path.GetTempPath(), "LegionAutoPayload_" + Guid.NewGuid().ToString("N") + ".zip");
            string error = null;

            var worker = new Thread(new ThreadStart(delegate
            {
                try
                {
                    SetStatus("正在停止旧托盘…", 5);
                    Program.KillTray();

                    SetStatus("正在释放文件到 " + dir, 15);
                    using (Stream s = Assembly.GetExecutingAssembly().GetManifestResourceStream("payload.zip"))
                    {
                        if (s == null) throw new Exception("安装包缺少 payload 资源");
                        using (FileStream fs = File.Create(zip)) s.CopyTo(fs);
                    }
                    if (Directory.Exists(dir))
                    {
                        foreach (string f in Directory.GetFiles(dir, "*", SearchOption.AllDirectories))
                            try { File.SetAttributes(f, FileAttributes.Normal); } catch { }
                        try { Directory.Delete(dir, true); } catch { }
                    }
                    Directory.CreateDirectory(dir);
                    ZipFile.ExtractToDirectory(zip, dir);
                    try { File.Delete(zip); } catch { }
                    try { File.Copy(Application.ExecutablePath, Path.Combine(dir, "Setup.exe"), true); } catch { }

                    SetStatus("正在注册计划任务并迁移 LLT 规则…", 55);
                    string output;
                    int code = Program.RunNode(dir, "install", out output);
                    if (code != 0)
                    {
                        error = "注册失败：\n" + Trim(output);
                        return;
                    }

                    SetStatus("正在创建快捷方式…", 80);
                    string tray = Path.Combine(dir, "app", "bin", "LegionAutoTray.exe");
                    string setup = Path.Combine(dir, "Setup.exe");
                    string sm = Program.StartMenuDir;
                    Directory.CreateDirectory(sm);
                    Program.CreateShortcut(Path.Combine(sm, "LegionAuto 控制面板.lnk"), tray, "/panel", Path.Combine(dir, "app"), "LegionAuto 控制面板");
                    Program.CreateShortcut(Path.Combine(sm, "卸载 LegionAuto.lnk"), setup, "/uninstall", dir, "卸载 LegionAuto");
                    Program.CreateShortcut(Program.DesktopLnk, tray, "/panel", Path.Combine(dir, "app"), "LegionAuto 控制面板");
                    Program.WriteRegistry();

                    if (!_autostartTray.Checked)
                    {
                        var psi = new ProcessStartInfo("schtasks.exe", "/Change /TN LegionAuto_Tray /DISABLE");
                        psi.UseShellExecute = false;
                        psi.CreateNoWindow = true;
                        using (Process p = Process.Start(psi)) { p.WaitForExit(8000); }
                    }

                    SetStatus("启动托盘…", 95);
                    try
                    {
                        var psi = new ProcessStartInfo(tray);
                        psi.UseShellExecute = false;
                        psi.WorkingDirectory = Path.Combine(dir, "app");
                        Process.Start(psi);
                    }
                    catch { }

                    SetStatus("安装完成。", 100);
                }
                catch (Exception e)
                {
                    error = e.Message;
                }
                finally
                {
                    try { if (File.Exists(zip)) File.Delete(zip); } catch { }
                    BeginInvoke(new Action(delegate
                    {
                        _install.Enabled = true;
                        _uninstall.Enabled = true;
                        if (error != null)
                        {
                            _bar.Value = 0;
                            _status.Text = "安装失败。";
                            MessageBox.Show(error, "LegionAuto 安装失败", MessageBoxButtons.OK, MessageBoxIcon.Error);
                        }
                        else
                        {
                            MessageBox.Show("安装完成！\n\n托盘图标已启动，右键查看状态与菜单。\n规则文件：" + Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "LegionAuto", "rules.json") + "\n性能模式历史：" + Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "LegionAuto", "history"),
                                "LegionAuto", MessageBoxButtons.OK, MessageBoxIcon.Information);
                        }
                    }));
                }
            }));
            worker.IsBackground = true;
            worker.Start();
        }

        private void DoUninstall()
        {
            if (MessageBox.Show("确定卸载 LegionAuto 吗？\n计划任务将被删除，托盘将退出。", "确认卸载",
                    MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes)
                return;
            string dir = Program.InstallDir;
            bool purge = _purge.Checked;
            _install.Enabled = false;
            _uninstall.Enabled = false;
            SetStatus("正在卸载…", 30);
            var worker = new Thread(new ThreadStart(delegate
            {
                Program.KillTray();
                string output;
                if (Directory.Exists(dir)) Program.RunNode(dir, "uninstall" + (purge ? " --purge" : ""), out output);
                try
                {
                    string sm = Program.StartMenuDir;
                    if (Directory.Exists(sm)) Directory.Delete(sm, true);
                    if (File.Exists(Program.DesktopLnk)) File.Delete(Program.DesktopLnk);
                }
                catch { }
                Program.RemoveRegistry();
                SetStatus("正在删除程序文件…", 70);
                Thread.Sleep(500);
                try { if (Directory.Exists(dir)) Directory.Delete(dir, true); } catch { }
                SetStatus("卸载完成。", 100);
                BeginInvoke(new Action(delegate
                {
                    _install.Enabled = true;
                    _uninstall.Enabled = true;
                    MessageBox.Show("LegionAuto 已卸载。" + (purge ? "\n配置与日志已删除。" : "\n配置与日志保留在 %LOCALAPPDATA%\\LegionAuto。"),
                        "LegionAuto", MessageBoxButtons.OK, MessageBoxIcon.Information);
                }));
            }));
            worker.IsBackground = true;
            worker.Start();
        }

        private void SetStatus(string text, int percent)
        {
            BeginInvoke(new Action(delegate
            {
                _status.Text = text;
                if (percent >= 0) _bar.Value = Math.Min(100, Math.Max(0, percent));
            }));
        }

        private static string Trim(string s)
        {
            if (string.IsNullOrEmpty(s)) return "（无输出）";
            return s.Length > 1200 ? s.Substring(s.Length - 1200) : s;
        }
    }
}
