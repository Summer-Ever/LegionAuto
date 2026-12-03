using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Threading;

namespace LegionAuto
{
    internal sealed class HistRecord
    {
        public DateTime Time;
        public string Event;
        public string From;
        public string To;
        public string Power;
        public string Proc;
        public string Title;
        public string Source;
    }

    internal sealed class ModeStat
    {
        public string Name;
        public double Seconds;
        public int Segments;
        public double MaxSeconds;
        public double Percent;
    }

    internal sealed class DayStats
    {
        public DateTime Day;
        public readonly List<ModeStat> Modes = new List<ModeStat>();
        public double TotalSeconds;
        public int Switches;
        public int Records;
        public DateTime? First;
        public DateTime? Last;
        public double StaleHours;
    }

    internal static class History
    {
        private static readonly Dictionary<int, string> DefaultNames = new Dictionary<int, string>
        {
            { 1, "安静模式" }, { 2, "均衡模式" }, { 3, "野兽模式" }, { 4, "自定义/超能" },
        };

        public static readonly Dictionary<string, int> PowerRaw = new Dictionary<string, int>
        {
            { "quiet", 1 }, { "balanced", 2 }, { "performance", 3 },
        };

        private static Dictionary<int, string> _names;
        private static DateTime _namesStamp = DateTime.MinValue;

        public static Dictionary<int, string> ModeNames()
        {
            try
            {
                var stamp = File.Exists(AppInfo.ModeMapFile) ? File.GetLastWriteTimeUtc(AppInfo.ModeMapFile) : DateTime.MinValue;
                if (_names != null && stamp == _namesStamp) return _names;
                var names = new Dictionary<int, string>(DefaultNames);
                if (stamp != DateTime.MinValue)
                {
                    var root = Json.AsObject(Json.Parse(File.ReadAllText(AppInfo.ModeMapFile)));
                    if (root != null)
                    {
                        foreach (var pair in root)
                        {
                            int raw;
                            string name = Json.AsString(pair.Value);
                            if (int.TryParse(pair.Key, out raw) && !string.IsNullOrWhiteSpace(name)) names[raw] = name.Trim();
                        }
                    }
                }
                _names = names;
                _namesStamp = stamp;
                return names;
            }
            catch
            {
                return _names ?? new Dictionary<int, string>(DefaultNames);
            }
        }

        public static void SaveModeNames(Dictionary<int, string> names)
        {
            var sb = new StringBuilder();
            sb.Append("{\r\n");
            bool first = true;
            var ordered = new List<int>(names.Keys);
            ordered.Sort();
            foreach (int key in ordered)
            {
                if (!first) sb.Append(",\r\n");
                first = false;
                sb.Append("  \"" + key + "\": \"" + Escape(names[key]) + "\"");
            }
            sb.Append("\r\n}\r\n");
            Directory.CreateDirectory(AppInfo.DataDir);
            File.WriteAllText(AppInfo.ModeMapFile, "\uFEFF" + sb, new UTF8Encoding(false));
            _namesStamp = DateTime.MinValue;
        }

        public static string ModeName(int? raw)
        {
            if (!raw.HasValue) return "读取失败";
            string name;
            return ModeNames().TryGetValue(raw.Value, out name) ? name : "未知(" + raw.Value + ")";
        }

        public static string CsvPath(DateTime day)
        {
            return Path.Combine(AppInfo.HistoryDir, "mode-" + day.ToString("yyyyMMdd") + ".csv");
        }

        public static void WriteLastSwitch(string modeKey, string source, string rule)
        {
            try
            {
                Directory.CreateDirectory(AppInfo.DataDir);
                var sb = new StringBuilder();
                sb.Append("{\r\n");
                sb.Append("  \"at\": \"" + DateTime.UtcNow.ToString("o") + "\",\r\n");
                sb.Append("  \"mode\": \"" + Escape(modeKey) + "\",\r\n");
                sb.Append("  \"source\": \"" + Escape(source) + "\",\r\n");
                sb.Append("  \"rule\": " + (string.IsNullOrEmpty(rule) ? "null" : "\"" + Escape(rule) + "\"") + "\r\n");
                sb.Append("}\r\n");
                File.WriteAllText(AppInfo.LastSwitchFile, "\uFEFF" + sb, new UTF8Encoding(false));
            }
            catch
            {
            }
        }

        public static bool SamplerRunning()
        {
            try
            {
                using (Mutex.OpenExisting(AppInfo.SamplerMutex))
                {
                    return true;
                }
            }
            catch
            {
                return false;
            }
        }

        private static string Escape(string s)
        {
            if (s == null) return "";
            return s.Replace("\\", "\\\\").Replace("\"", "\\\"").Replace("\r", "").Replace("\n", " ");
        }

        public static List<HistRecord> ReadDay(DateTime day)
        {
            var list = new List<HistRecord>();
            string file = CsvPath(day);
            string text;
            try
            {
                if (!File.Exists(file)) return list;
                text = File.ReadAllText(file);
            }
            catch
            {
                return list;
            }
            string[] lines = text.Replace("\uFEFF", "").Split(new[] { "\r\n", "\n" }, StringSplitOptions.RemoveEmptyEntries);
            if (lines.Length < 2) return list;
            string[] header = SplitCsv(lines[0]);
            var index = new Dictionary<string, int>(StringComparer.Ordinal);
            for (int i = 0; i < header.Length; i++) index[header[i].Trim()] = i;

            for (int i = 1; i < lines.Length; i++)
            {
                string[] f = SplitCsv(lines[i]);
                var rec = new HistRecord();
                DateTime time;
                if (!DateTime.TryParseExact(Field(f, index, "时间"), "yyyy-MM-dd HH:mm:ss",
                        CultureInfo.InvariantCulture, DateTimeStyles.None, out time)) continue;
                rec.Time = time;
                rec.Event = Field(f, index, "事件");
                rec.From = Field(f, index, "原模式");
                rec.To = Field(f, index, "新模式");
                rec.Power = Field(f, index, "电源");
                rec.Proc = Field(f, index, "前台进程");
                rec.Title = Field(f, index, "窗口标题");
                rec.Source = Field(f, index, "来源");
                list.Add(rec);
            }
            list.Sort(delegate (HistRecord a, HistRecord b) { return a.Time.CompareTo(b.Time); });
            return list;
        }

        private static string Field(string[] fields, Dictionary<string, int> index, string name)
        {
            int i;
            if (!index.TryGetValue(name, out i) || i < 0 || i >= fields.Length) return "";
            return fields[i];
        }

        private static string[] SplitCsv(string line)
        {
            var result = new List<string>();
            var cur = new StringBuilder();
            bool inQuotes = false;
            for (int i = 0; i < line.Length; i++)
            {
                char c = line[i];
                if (inQuotes)
                {
                    if (c == '"')
                    {
                        if (i + 1 < line.Length && line[i + 1] == '"') { cur.Append('"'); i++; }
                        else inQuotes = false;
                    }
                    else cur.Append(c);
                }
                else if (c == '"') inQuotes = true;
                else if (c == ',') { result.Add(cur.ToString()); cur.Length = 0; }
                else cur.Append(c);
            }
            result.Add(cur.ToString());
            return result.ToArray();
        }

        public static DayStats TodayStats()
        {
            return StatsForDay(DateTime.Now);
        }

        public static DayStats StatsForDay(DateTime day)
        {
            var start = day.Date;
            var all = ReadDay(start);
            var next = ReadDay(start.AddDays(1));
            DateTime? nextBoundary = next.Count > 0 ? next[0].Time : (DateTime?)null;
            var stats = new DayStats { Day = start, Records = all.Count };
            if (all.Count > 0)
            {
                stats.First = all[0].Time;
                stats.Last = all[all.Count - 1].Time;
            }
            var map = new Dictionary<string, ModeStat>(StringComparer.Ordinal);

            for (int i = 0; i < all.Count; i++)
            {
                var cur = all[i];
                if (cur.Event == "停止") continue;
                DateTime end;
                if (i + 1 < all.Count) end = all[i + 1].Time;
                else if (nextBoundary.HasValue) end = nextBoundary.Value;
                else
                {
                    var dayEnd = start.AddDays(1);
                    end = DateTime.Now < dayEnd ? DateTime.Now : dayEnd;
                }
                double seconds = (end - cur.Time).TotalSeconds;
                if (seconds < 0) seconds = 0;
                string name = string.IsNullOrEmpty(cur.To) ? "未知" : cur.To;
                ModeStat stat;
                if (!map.TryGetValue(name, out stat))
                {
                    stat = new ModeStat { Name = name };
                    map[name] = stat;
                }
                stat.Seconds += seconds;
                stat.Segments++;
                if (seconds > stat.MaxSeconds) stat.MaxSeconds = seconds;
                stats.TotalSeconds += seconds;
                if (cur.Event == "切换") stats.Switches++;
            }

            foreach (var stat in map.Values)
            {
                stat.Percent = stats.TotalSeconds > 0 ? stat.Seconds / stats.TotalSeconds * 100 : 0;
                stats.Modes.Add(stat);
            }
            stats.Modes.Sort(delegate (ModeStat a, ModeStat b) { return b.Seconds.CompareTo(a.Seconds); });
            if (stats.Last.HasValue) stats.StaleHours = (DateTime.Now - stats.Last.Value).TotalHours;
            return stats;
        }

        public static List<HistRecord> Recent(int count)
        {
            var collected = new List<HistRecord>();
            var day = DateTime.Now.Date;
            for (int i = 0; i < 14 && collected.Count < count; i++)
            {
                collected.AddRange(ReadDay(day));
                day = day.AddDays(-1);
            }
            collected.Sort(delegate (HistRecord a, HistRecord b) { return a.Time.CompareTo(b.Time); });
            if (collected.Count > count) collected.RemoveRange(0, collected.Count - count);
            return collected;
        }

        public static int Prune(int keepDays)
        {
            if (keepDays <= 0) return 0;
            int removed = 0;
            try
            {
                if (!Directory.Exists(AppInfo.HistoryDir)) return 0;
                DateTime cutoff = DateTime.Today.AddDays(-keepDays);
                foreach (string file in Directory.GetFiles(AppInfo.HistoryDir, "mode-*.csv"))
                {
                    string name = Path.GetFileNameWithoutExtension(file);
                    if (name.Length != 13) continue;
                    DateTime day;
                    if (!DateTime.TryParseExact(name.Substring(5), "yyyyMMdd", CultureInfo.InvariantCulture,
                            DateTimeStyles.None, out day)) continue;
                    if (day < cutoff)
                    {
                        try { File.Delete(file); removed++; }
                        catch { }
                    }
                }
            }
            catch
            {
            }
            return removed;
        }
    }
}
