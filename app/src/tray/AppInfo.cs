using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Windows.Forms;

namespace LegionAuto
{
    internal sealed class RunResult
    {
        public bool Ok;
        public string Output;
    }

    internal static class AppInfo
    {
        public static readonly string DataDir;
        public static readonly string HistoryDir;
        public static readonly string LogsDir;
        public static readonly string LogFile;
        public static readonly string CrashFile;
        public static readonly string RulesFile;
        public static readonly string PauseFile;
        public static readonly string ModeMapFile;
        public static readonly string LastSwitchFile;
        public static readonly string ThemeFile;
        public static readonly string SettingsFile;
        public static readonly string PanelRequestFile;
        public static readonly string NodeExe;
        public static readonly string CliPath;
        public static readonly string AppDir;
        public static readonly string SamplerPs;
        public static readonly string IotExe = @"C:\Program Files (x86)\iot_driver\iot_driver.exe";

        public const string SamplerMutex = @"Local\LegionAuto_ModeSampler";
        public const string Version = "1.2.1";

        public static bool IsElevated
        {
            get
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
        }

        static AppInfo()
        {
            string dataOverride = Environment.GetEnvironmentVariable("LEGIONAUTO_DATA_DIR");
            DataDir = string.IsNullOrEmpty(dataOverride)
                ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "LegionAuto")
                : Path.GetFullPath(dataOverride);
            HistoryDir = Path.Combine(DataDir, "history");
            LogsDir = Path.Combine(DataDir, "logs");
            LogFile = Path.Combine(LogsDir, "legion-auto.log");
            CrashFile = Path.Combine(LogsDir, "crash.log");
            RulesFile = Path.Combine(DataDir, "rules.json");
            PauseFile = Path.Combine(DataDir, "paused");
            ModeMapFile = Path.Combine(DataDir, "mode-map.json");
            LastSwitchFile = Path.Combine(DataDir, "last-switch.json");
            ThemeFile = Path.Combine(DataDir, "theme.json");
            SettingsFile = Path.Combine(DataDir, "settings.json");
            PanelRequestFile = Path.Combine(DataDir, "panel-request");

            string exeDir = Path.GetDirectoryName(Application.ExecutablePath);
            string appOverride = Environment.GetEnvironmentVariable("LEGIONAUTO_APP_DIR");
            AppDir = string.IsNullOrEmpty(appOverride) ? Path.GetDirectoryName(exeDir) : Path.GetFullPath(appOverride);
            CliPath = Path.Combine(AppDir, "cli.js");
            SamplerPs = Path.Combine(AppDir, "src", "ps", "ModeSampler.ps1");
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

        public static void LogLine(string message)
        {
            try
            {
                Directory.CreateDirectory(LogsDir);
                File.AppendAllText(LogFile,
                    "[" + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + "] " + message + "\r\n", Encoding.UTF8);
            }
            catch
            {
            }
        }

        public static void LogCrash(Exception ex, string context)
        {
            try
            {
                Directory.CreateDirectory(LogsDir);
                if (File.Exists(CrashFile) && new FileInfo(CrashFile).Length > 256 * 1024)
                {
                    if (File.Exists(CrashFile + ".1")) File.Delete(CrashFile + ".1");
                    File.Move(CrashFile, CrashFile + ".1");
                }
                File.AppendAllText(CrashFile,
                    "[" + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + "] " + context + "\r\n" +
                    (ex == null ? "(无异常信息)\r\n" : ex.ToString() + "\r\n") + "\r\n", Encoding.UTF8);
            }
            catch
            {
            }
        }

        public static string Trim(string s, int max)
        {
            if (s == null) return "";
            s = s.Replace("\r", " ").Replace("\n", " ").Trim();
            return s.Length <= max ? s : s.Substring(0, max - 1) + "…";
        }
    }

    internal sealed class AppSettings
    {
        public int RetentionDays = 180;
        public int LogLines = 400;

        public static AppSettings Load()
        {
            var settings = new AppSettings();
            try
            {
                if (File.Exists(AppInfo.SettingsFile))
                {
                    Dictionary<string, object> obj =
                        Json.AsObject(Json.Parse(File.ReadAllText(AppInfo.SettingsFile)));
                    settings.RetentionDays = JsonInt(obj, "retentionDays", settings.RetentionDays);
                    settings.LogLines = JsonInt(obj, "logLines", settings.LogLines);
                }
            }
            catch
            {
            }
            if (settings.RetentionDays < 0) settings.RetentionDays = 0;
            settings.LogLines = Math.Max(100, Math.Min(2000, settings.LogLines));
            return settings;
        }

        public void Save()
        {
            Directory.CreateDirectory(AppInfo.DataDir);
            string json = "{\r\n  \"retentionDays\": " + RetentionDays +
                          ",\r\n  \"logLines\": " + LogLines + "\r\n}\r\n";
            File.WriteAllText(AppInfo.SettingsFile, json, new UTF8Encoding(false));
        }

        private static int JsonInt(Dictionary<string, object> obj, string key, int fallback)
        {
            object value = Json.Get(obj, key);
            if (value == null) return fallback;
            try { return Convert.ToInt32(value, System.Globalization.CultureInfo.InvariantCulture); }
            catch { return fallback; }
        }
    }
}
