using System;
using System.Globalization;
using System.IO;
using System.Text;

namespace LegionAuto
{
    // 非提权进程不能直接激活提权窗口（UIPI），改用请求文件通知已运行的提权面板前置。
    internal static class PanelRequest
    {
        public static void Write(int tab)
        {
            try
            {
                Directory.CreateDirectory(AppInfo.DataDir);
                File.WriteAllText(AppInfo.PanelRequestFile,
                    DateTime.UtcNow.Ticks.ToString(CultureInfo.InvariantCulture) + "|" + tab,
                    new UTF8Encoding(false));
            }
            catch
            {
            }
        }

        public static long LastTicks()
        {
            try
            {
                return File.Exists(AppInfo.PanelRequestFile)
                    ? File.GetLastWriteTimeUtc(AppInfo.PanelRequestFile).Ticks
                    : 0;
            }
            catch
            {
                return 0;
            }
        }

        public static bool TryRead(out int tab)
        {
            tab = 0;
            try
            {
                if (!File.Exists(AppInfo.PanelRequestFile)) return false;
                string[] parts = File.ReadAllText(AppInfo.PanelRequestFile).Split('|');
                return parts.Length == 2 && int.TryParse(parts[1], out tab);
            }
            catch
            {
                return false;
            }
        }
    }
}
