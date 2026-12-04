using System;
using System.Diagnostics;
using System.Management;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Forms;

namespace LegionAuto
{
    internal sealed class LiveMode
    {
        public int? Thermal;
        public int? SmartFan;
        public int? Fan1;
        public int? Fan2;

        public bool Available { get { return Thermal.HasValue || SmartFan.HasValue; } }
        public int? Primary { get { return Thermal.HasValue ? Thermal : SmartFan; } }
    }

    // Lenovo GameZone WMI bridge (same interface LLT uses).
    internal static class Gz
    {
        private static readonly object Sync = new object();
        private static ManagementObject _instance;

        public static int? Invoke(string method)
        {
            lock (Sync)
            {
                for (int attempt = 0; attempt < 2; attempt++)
                {
                    try
                    {
                        if (_instance == null) _instance = FindInstance();
                        if (_instance == null) return null;
                        using (ManagementBaseObject result = _instance.InvokeMethod(method, null, null))
                        {
                            // Get* 系列是 Boolean 方法，模式值放在 out 参数 Data 里；
                            // 个别机型把返回值放在 ReturnValue 上，两者都兼容。
                            if (result == null) return null;
                            object data = result["Data"];
                            if (data != null) return Convert.ToInt32(data);
                            object rv = result["ReturnValue"];
                            if (rv != null) return Convert.ToInt32(rv);
                            return null;
                        }
                    }
                    catch
                    {
                        _instance = null;
                    }
                }
                return null;
            }
        }

        public static LiveMode Read()
        {
            var mode = new LiveMode();
            mode.Thermal = Invoke("GetThermalMode");
            mode.SmartFan = Invoke("GetSmartFanMode");
            if (mode.Available)
            {
                mode.Fan1 = Invoke("GetFan1Speed");
                mode.Fan2 = Invoke("GetFan2Speed");
            }
            return mode;
        }

        public static bool SetSmartFan(int value)
        {
            lock (Sync)
            {
                for (int attempt = 0; attempt < 2; attempt++)
                {
                    try
                    {
                        if (_instance == null) _instance = FindInstance();
                        if (_instance == null) return false;
                        using (ManagementBaseObject inParams = _instance.GetMethodParameters("SetSmartFanMode"))
                        {
                            inParams["Data"] = (uint)value;
                            using (ManagementBaseObject outParams = _instance.InvokeMethod("SetSmartFanMode", inParams, null))
                            {
                                // 这个方法是 void（部分机型是 Boolean）：成功时结果对象为 null、
                                // 没有 ReturnValue。以前按 ReturnValue==0 判定，把成功当成了失败。
                                // 有 ReturnValue 时：布尔 true 表示成功，整数 0 表示成功。
                                if (outParams != null)
                                {
                                    object rv = outParams["ReturnValue"];
                                    if (rv is bool)
                                    {
                                        if (!(bool)rv) return false;
                                    }
                                    else if (rv != null && Convert.ToInt32(rv) != 0)
                                    {
                                        return false;
                                    }
                                }
                            }
                        }
                        int? now = Invoke("GetSmartFanMode");
                        return now == null || now.Value == value;
                    }
                    catch
                    {
                        _instance = null;
                    }
                }
                return false;
            }
        }

        private static ManagementObject FindInstance()
        {
            try
            {
                var scope = new ManagementScope(@"root\WMI");
                var query = new ObjectQuery("SELECT * FROM LENOVO_GAMEZONE_DATA");
                using (var searcher = new ManagementObjectSearcher(scope, query))
                {
                    foreach (ManagementObject obj in searcher.Get())
                    {
                        return obj;
                    }
                }
            }
            catch
            {
            }
            return null;
        }

        public static bool? AcOnline()
        {
            try
            {
                var status = SystemInformation.PowerStatus.PowerLineStatus;
                if (status == PowerLineStatus.Online) return true;
                if (status == PowerLineStatus.Offline) return false;
                return null;
            }
            catch
            {
                return null;
            }
        }

        public static int? BatteryPercent()
        {
            try
            {
                float p = SystemInformation.PowerStatus.BatteryLifePercent;
                if (p >= 0f && p <= 1f) return (int)Math.Round(p * 100);
            }
            catch
            {
            }
            return null;
        }

        [DllImport("user32.dll")]
        private static extern IntPtr GetForegroundWindow();

        [DllImport("user32.dll")]
        private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint processId);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern int GetWindowText(IntPtr hWnd, StringBuilder text, int count);

        public static string ForegroundProcess(out string title)
        {
            title = "";
            try
            {
                IntPtr handle = GetForegroundWindow();
                if (handle == IntPtr.Zero) return "";
                uint pid;
                GetWindowThreadProcessId(handle, out pid);
                var sb = new StringBuilder(512);
                GetWindowText(handle, sb, sb.Capacity);
                title = sb.ToString();
                return Process.GetProcessById((int)pid).ProcessName;
            }
            catch
            {
                return "";
            }
        }
    }
}
