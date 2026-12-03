using System;
using System.Reflection;

namespace LegionAuto
{
    internal sealed class TaskState
    {
        public bool Exists;
        public bool Enabled;
        public bool Running;
        public string Error;
    }

    internal static class TaskSvc
    {
        public const string TrayTask = "LegionAuto_Tray";
        public const string SamplerTask = "LegionAuto_ModeLogger";
        public const string PanelTask = "LegionAuto_Panel";

        public static TaskState Query(string name)
        {
            var state = new TaskState();
            try
            {
                object task = GetTask(name);
                state.Exists = true;
                state.Enabled = (bool)GetProperty(task, "Enabled");
                state.Running = Convert.ToInt32(GetProperty(task, "State")) == 4;
            }
            catch (Exception e)
            {
                Exception inner = Unwrap(e);
                var com = inner as System.Runtime.InteropServices.COMException;
                // 0x80070002 = ERROR_FILE_NOT_FOUND：任务确实不存在
                if (com != null && com.HResult == unchecked((int)0x80070002))
                {
                    state.Exists = false;
                }
                else
                {
                    state.Error = inner.Message;
                }
            }
            return state;
        }

        public static bool SetEnabled(string name, bool enabled)
        {
            try
            {
                object task = GetTask(name);
                task.GetType().InvokeMember("Enabled", BindingFlags.SetProperty, null, task, new object[] { enabled });
                return true;
            }
            catch (Exception e)
            {
                throw Unwrap(e);
            }
        }

        public static bool Run(string name)
        {
            try
            {
                object task = GetTask(name);
                task.GetType().InvokeMember("Run", BindingFlags.InvokeMethod, null, task, new object[] { null });
                return true;
            }
            catch (Exception e)
            {
                throw Unwrap(e);
            }
        }

        public static bool Stop(string name)
        {
            try
            {
                object task = GetTask(name);
                task.GetType().InvokeMember("Stop", BindingFlags.InvokeMethod, null, task, new object[] { null });
                return true;
            }
            catch (Exception e)
            {
                throw Unwrap(e);
            }
        }

        private static object GetTask(string name)
        {
            Type type = Type.GetTypeFromProgID("Schedule.Service");
            if (type == null) throw new InvalidOperationException("计划任务服务不可用");
            object service = Activator.CreateInstance(type);
            type.InvokeMember("Connect", BindingFlags.InvokeMethod, null, service, null);
            object folder = service.GetType().InvokeMember("GetFolder", BindingFlags.InvokeMethod, null, service, new object[] { "\\" });
            return folder.GetType().InvokeMember("GetTask", BindingFlags.InvokeMethod, null, folder, new object[] { name });
        }

        private static object GetProperty(object target, string name)
        {
            return target.GetType().InvokeMember(name, BindingFlags.GetProperty, null, target, null);
        }

        private static Exception Unwrap(Exception e)
        {
            var target = e as TargetInvocationException;
            if (target != null && target.InnerException != null) return target.InnerException;
            return e;
        }
    }
}
