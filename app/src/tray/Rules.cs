using System;
using System.Collections.Generic;
using System.IO;

namespace LegionAuto
{
    internal sealed class RuleInfo
    {
        public string Id;
        public string Name;
        public string Trigger;
        public string ActionsText;
        public string Note;
        public bool Enabled;
        public bool Exclusive;
    }

    internal static class Rules
    {
        public static List<RuleInfo> Load()
        {
            var list = new List<RuleInfo>();
            try
            {
                if (!File.Exists(AppInfo.RulesFile)) return list;
                var root = Json.AsObject(Json.Parse(File.ReadAllText(AppInfo.RulesFile)));
                var array = Json.AsArray(Json.Get(root, "rules"));
                if (array == null) return list;
                foreach (var item in array)
                {
                    var obj = Json.AsObject(item);
                    if (obj == null) continue;
                    var rule = new RuleInfo();
                    rule.Id = Json.AsString(Json.Get(obj, "id")) ?? "";
                    rule.Name = Json.AsString(Json.Get(obj, "name")) ?? "(未命名)";
                    rule.Trigger = Json.AsString(Json.Get(obj, "trigger")) ?? "";
                    rule.Note = Json.AsString(Json.Get(obj, "note")) ?? "";
                    rule.Enabled = Json.AsBool(Json.Get(obj, "enabled"), true);
                    rule.Exclusive = Json.AsBool(Json.Get(obj, "exclusive"), false);
                    rule.ActionsText = DescribeActions(Json.AsArray(Json.Get(obj, "actions")));
                    list.Add(rule);
                }
            }
            catch
            {
            }
            return list;
        }

        public static string TriggerText(string trigger)
        {
            switch (trigger)
            {
                case "session-lock": return "锁屏";
                case "session-unlock": return "解锁";
                case "logon": return "登录";
                case "ac-connect": return "接入电源";
                case "ac-disconnect": return "断开电源";
                case "manual": return "手动";
                default: return string.IsNullOrEmpty(trigger) ? "未知" : trigger;
            }
        }

        public static string ModeText(string mode)
        {
            switch ((mode ?? "").ToLowerInvariant())
            {
                case "quiet": return "安静";
                case "balanced": return "均衡";
                case "performance": return "野兽";
                default: return mode ?? "";
            }
        }

        private static string DescribeActions(List<object> actions)
        {
            if (actions == null || actions.Count == 0) return "（无动作）";
            var parts = new List<string>();
            foreach (var item in actions)
            {
                var action = Json.AsObject(item);
                string type = Json.AsString(Json.Get(action, "type")) ?? "";
                if (type == "run")
                {
                    string command = Json.AsString(Json.Get(action, "command")) ?? "";
                    string args = Json.AsString(Json.Get(action, "args")) ?? "";
                    parts.Add(("运行 " + command + " " + args).Trim());
                }
                else if (type == "power-mode")
                {
                    parts.Add("切换 " + ModeText(Json.AsString(Json.Get(action, "mode"))) + "模式");
                }
                else if (type == "deactivate-gpu")
                {
                    parts.Add("停用独显（不支持）");
                }
                else
                {
                    parts.Add(type);
                }
            }
            return string.Join(" + ", parts.ToArray());
        }
    }
}
