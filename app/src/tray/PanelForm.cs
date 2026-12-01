using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Threading;
using System.Windows.Forms;

namespace LegionAuto
{
    internal sealed class PanelForm : Form
    {
        private readonly Label _modeValue;
        private readonly Label _rulesValue;
        private readonly Label _autoValue;
        private readonly Label _powerValue;
        private readonly Button _pauseBtn;
        private readonly Button _triggerBtn;
        private readonly Button _runBtn;
        private readonly ListView _list;
        private readonly TextBox _log;
        private readonly System.Windows.Forms.Timer _timer;
        private readonly ContextMenuStrip _triggerMenu;

        public PanelForm()
        {
            Text = "LegionAuto 控制面板";
            ClientSize = new Size(800, 620);
            MinimumSize = new Size(720, 540);
            StartPosition = FormStartPosition.CenterScreen;
            BackColor = Color.FromArgb(243, 246, 251);
            Font = new Font("Microsoft YaHei UI", 9f);
            AutoScaleMode = AutoScaleMode.Dpi;
            try { Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); }
            catch { }

            var header = new Panel();
            header.Dock = DockStyle.Top;
            header.Height = 126;
            header.BackColor = Color.White;
            header.Paint += delegate(object s, PaintEventArgs e)
            {
                using (var pen = new Pen(Color.FromArgb(226, 232, 243)))
                    e.Graphics.DrawLine(pen, 0, header.Height - 1, header.Width, header.Height - 1);
            };

            var stats = new TableLayoutPanel();
            stats.Dock = DockStyle.Top;
            stats.Height = 56;
            stats.ColumnCount = 4;
            stats.RowCount = 1;
            stats.Padding = new Padding(18, 4, 12, 8);
            stats.BackColor = Color.White;
            for (int i = 0; i < 4; i++) stats.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 25f));
            stats.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
            header.Controls.Add(stats);

            var titlePanel = new Panel();
            titlePanel.Dock = DockStyle.Top;
            titlePanel.Height = 70;
            titlePanel.BackColor = Color.White;
            header.Controls.Add(titlePanel);

            var title = new Label();
            title.Text = "LegionAuto 控制面板";
            title.Font = new Font("Microsoft YaHei UI", 13f, FontStyle.Bold);
            title.ForeColor = Color.FromArgb(28, 38, 58);
            title.AutoSize = true;
            title.Location = new Point(20, 12);
            titlePanel.Controls.Add(title);

            var subtitle = new Label();
            subtitle.Text = "联想拯救者自动化 · 计划任务驱动 · 键盘灯联动";
            subtitle.Font = new Font("Microsoft YaHei UI", 8.5f);
            subtitle.ForeColor = Color.FromArgb(122, 134, 157);
            subtitle.AutoSize = true;
            subtitle.Location = new Point(22, 42);
            titlePanel.Controls.Add(subtitle);

            _modeValue = AddStat(stats, 0, "性能模式");
            _rulesValue = AddStat(stats, 1, "规则");
            _autoValue = AddStat(stats, 2, "自动化");
            _powerValue = AddStat(stats, 3, "供电");

            var bar = new Panel();
            bar.Dock = DockStyle.Top;
            bar.Height = 50;
            bar.BackColor = Color.White;

            _pauseBtn = MakeButton("暂停自动化", 22, 116, true);
            _pauseBtn.Click += delegate { TogglePause(); };
            bar.Controls.Add(_pauseBtn);

            _triggerBtn = MakeButton("立即触发 ▾", 148, 116, false);
            bar.Controls.Add(_triggerBtn);

            _runBtn = MakeButton("执行选中规则", 274, 116, false);
            _runBtn.Click += delegate { RunSelected(); };
            bar.Controls.Add(_runBtn);

            Button refreshBtn = MakeButton("刷新", 400, 76, false);
            refreshBtn.Click += delegate { RefreshAll(); };
            bar.Controls.Add(refreshBtn);

            Button logBtn = MakeButton("打开日志", 486, 88, false);
            logBtn.Click += delegate { OpenPath(AppInfo.LogFile); };
            bar.Controls.Add(logBtn);

            Button rulesBtn = MakeButton("编辑规则", 584, 88, false);
            rulesBtn.Click += delegate { OpenPath(AppInfo.RulesFile); };
            bar.Controls.Add(rulesBtn);

            _triggerMenu = new ContextMenuStrip();
            AddTriggerItem("锁屏时", "session-lock");
            AddTriggerItem("解锁时", "session-unlock");
            AddTriggerItem("登录时", "logon");
            AddTriggerItem("检查电源变化", "ac-change");
            _triggerBtn.Click += delegate
            {
                _triggerMenu.Show(_triggerBtn, new Point(0, _triggerBtn.Height));
            };

            var listWrap = new Panel();
            listWrap.Dock = DockStyle.Fill;
            listWrap.Padding = new Padding(22, 10, 22, 6);
            listWrap.BackColor = Color.FromArgb(243, 246, 251);

            _list = new ListView();
            _list.Dock = DockStyle.Fill;
            _list.View = View.Details;
            _list.FullRowSelect = true;
            _list.HideSelection = false;
            _list.BorderStyle = BorderStyle.FixedSingle;
            _list.BackColor = Color.White;
            _list.Font = new Font("Microsoft YaHei UI", 9f);
            _list.Columns.Add("名称", 262);
            _list.Columns.Add("触发器", 84);
            _list.Columns.Add("状态", 58);
            _list.Columns.Add("动作", 330);
            _list.ShowItemToolTips = true;
            _list.DoubleClick += delegate { RunSelected(); };
            listWrap.Controls.Add(_list);

            var logPanel = new Panel();
            logPanel.Dock = DockStyle.Bottom;
            logPanel.Height = 168;
            logPanel.BackColor = Color.White;
            logPanel.Padding = new Padding(22, 8, 22, 10);
            logPanel.Paint += delegate(object s, PaintEventArgs e)
            {
                using (var pen = new Pen(Color.FromArgb(226, 232, 243)))
                    e.Graphics.DrawLine(pen, 0, 0, logPanel.Width, 0);
            };

            _log = new TextBox();
            _log.Multiline = true;
            _log.ReadOnly = true;
            _log.ScrollBars = ScrollBars.Vertical;
            _log.Dock = DockStyle.Fill;
            _log.BorderStyle = BorderStyle.None;
            _log.BackColor = Color.FromArgb(250, 251, 254);
            _log.Font = new Font("Consolas", 8.5f);
            _log.WordWrap = false;
            logPanel.Controls.Add(_log);

            var logTitle = new Label();
            logTitle.Text = "最近日志";
            logTitle.Dock = DockStyle.Top;
            logTitle.Height = 24;
            logTitle.Font = new Font("Microsoft YaHei UI", 8.5f, FontStyle.Bold);
            logTitle.ForeColor = Color.FromArgb(90, 102, 124);
            logPanel.Controls.Add(logTitle);

            Controls.Add(listWrap);
            Controls.Add(logPanel);
            Controls.Add(bar);
            Controls.Add(header);

            _timer = new System.Windows.Forms.Timer();
            _timer.Interval = 10000;
            _timer.Tick += delegate { RefreshStatus(); };
            _timer.Start();

            Shown += delegate { RefreshAll(); };
            FormClosing += delegate { _timer.Stop(); };
        }

        public static string ModeText(string power)
        {
            if (power == "1") return "安静";
            if (power == "2") return "均衡";
            if (power == "3") return "野兽";
            return "未知";
        }

        private static string TriggerText(string trigger)
        {
            switch (trigger)
            {
                case "session-lock": return "锁屏";
                case "session-unlock": return "解锁";
                case "logon": return "登录";
                case "ac-connect": return "接入电源";
                case "ac-disconnect": return "断开电源";
                case "manual": return "手动";
                default: return trigger;
            }
        }

        private static Label AddStat(TableLayoutPanel table, int column, string caption)
        {
            var cell = new Panel();
            cell.Dock = DockStyle.Fill;
            cell.Margin = new Padding(6, 0, 6, 0);
            cell.BackColor = Color.White;

            var val = new Label();
            val.Text = "—";
            val.Dock = DockStyle.Fill;
            val.TextAlign = ContentAlignment.MiddleLeft;
            val.Font = new Font("Microsoft YaHei UI", 11.5f, FontStyle.Bold);
            val.ForeColor = Color.FromArgb(30, 40, 60);
            cell.Controls.Add(val);

            var cap = new Label();
            cap.Text = caption;
            cap.Dock = DockStyle.Top;
            cap.Height = 15;
            cap.TextAlign = ContentAlignment.MiddleLeft;
            cap.Font = new Font("Microsoft YaHei UI", 8f);
            cap.ForeColor = Color.FromArgb(130, 141, 162);
            cell.Controls.Add(cap);

            table.Controls.Add(cell, column, 0);
            return val;
        }

        private static Button MakeButton(string text, int x, int width, bool primary)
        {
            var b = new Button();
            b.Text = text;
            b.SetBounds(x, 9, width, 32);
            b.FlatStyle = FlatStyle.Flat;
            b.Font = new Font("Microsoft YaHei UI", 9f);
            b.Cursor = Cursors.Hand;
            b.FlatAppearance.BorderSize = 1;
            if (primary)
            {
                b.BackColor = Color.FromArgb(47, 107, 255);
                b.ForeColor = Color.White;
                b.FlatAppearance.BorderColor = Color.FromArgb(47, 107, 255);
                b.FlatAppearance.MouseOverBackColor = Color.FromArgb(66, 122, 255);
            }
            else
            {
                b.BackColor = Color.White;
                b.ForeColor = Color.FromArgb(38, 48, 68);
                b.FlatAppearance.BorderColor = Color.FromArgb(205, 214, 229);
                b.FlatAppearance.MouseOverBackColor = Color.FromArgb(240, 244, 252);
            }
            return b;
        }

        private void AddTriggerItem(string label, string ev)
        {
            var item = new ToolStripMenuItem(label, null, delegate { RunTrigger(ev, label); });
            _triggerMenu.Items.Add(item);
        }

        private void RefreshAll()
        {
            RefreshStatus();
            RefreshRules();
            RefreshLog();
        }

        private void RefreshStatus()
        {
            Background(delegate
            {
                RunResult r = AppInfo.RunNode("status --brief");
                var map = ParseKv(r.Output);
                Ui(delegate { ApplyStatus(map); });
            });
        }

        private void ApplyStatus(Dictionary<string, string> map)
        {
            string power, rules, enabled, paused, ac;
            map.TryGetValue("power", out power);
            map.TryGetValue("rules", out rules);
            map.TryGetValue("enabled", out enabled);
            map.TryGetValue("paused", out paused);
            map.TryGetValue("ac", out ac);

            string mode = ModeText(power);
            _modeValue.Text = string.IsNullOrEmpty(power) ? "—" : mode;
            _modeValue.ForeColor = power == "1" ? Color.FromArgb(47, 107, 255)
                : power == "2" ? Color.FromArgb(34, 139, 94)
                : power == "3" ? Color.FromArgb(216, 92, 40)
                : Color.FromArgb(120, 130, 150);

            _rulesValue.Text = string.IsNullOrEmpty(rules) ? "—" : (enabled + " / " + rules);
            _rulesValue.ForeColor = Color.FromArgb(30, 40, 60);

            bool isPaused = paused == "1";
            _autoValue.Text = isPaused ? "已暂停" : "运行中";
            _autoValue.ForeColor = isPaused ? Color.FromArgb(214, 138, 20) : Color.FromArgb(34, 139, 94);
            _pauseBtn.Text = isPaused ? "恢复自动化" : "暂停自动化";
            _pauseBtn.BackColor = isPaused ? Color.FromArgb(34, 139, 94) : Color.FromArgb(47, 107, 255);
            _pauseBtn.FlatAppearance.BorderColor = _pauseBtn.BackColor;
            _pauseBtn.FlatAppearance.MouseOverBackColor = isPaused ? Color.FromArgb(52, 158, 112) : Color.FromArgb(66, 122, 255);

            _powerValue.Text = ac == "AC" ? "AC 供电" : ac == "BAT" ? "电池" : "—";
            _powerValue.ForeColor = ac == "BAT" ? Color.FromArgb(214, 138, 20) : Color.FromArgb(30, 40, 60);
        }

        private void RefreshRules()
        {
            Background(delegate
            {
                RunResult r = AppInfo.RunNode("rule list --plain");
                var rows = new List<string[]>();
                if (r.Ok)
                {
                    foreach (string raw in r.Output.Split('\n'))
                    {
                        string line = raw.Trim();
                        if (line.Length == 0) continue;
                        string[] f = line.Split('\t');
                        if (f.Length >= 5) rows.Add(f);
                    }
                }
                Ui(delegate { ApplyRules(rows); });
            });
        }

        private void ApplyRules(List<string[]> rows)
        {
            _list.BeginUpdate();
            _list.Items.Clear();
            foreach (string[] f in rows)
            {
                bool enabled = f.Length > 3 && f[3] == "1";
                var item = new ListViewItem(f.Length > 1 ? f[1] : "");
                item.SubItems.Add(TriggerText(f.Length > 2 ? f[2] : ""));
                item.SubItems.Add(enabled ? "启用" : "禁用");
                item.SubItems.Add(f.Length > 5 ? f[5] : "");
                item.Tag = f.Length > 0 ? f[0] : "";
                item.ToolTipText = item.Text + "\n" + (f.Length > 5 ? f[5] : "");
                if (!enabled) item.ForeColor = Color.FromArgb(160, 168, 184);
                _list.Items.Add(item);
            }
            _list.EndUpdate();
        }

        private void RefreshLog()
        {
            Background(delegate
            {
                string text = "";
                try
                {
                    if (File.Exists(AppInfo.LogFile))
                    {
                        string[] lines = File.ReadAllLines(AppInfo.LogFile);
                        int n = Math.Min(100, lines.Length);
                        text = string.Join("\r\n", lines, lines.Length - n, n);
                    }
                }
                catch
                {
                }
                Ui(delegate
                {
                    _log.Text = text;
                    if (_log.TextLength > 0) _log.SelectionStart = _log.TextLength;
                    _log.ScrollToCaret();
                });
            });
        }

        private void TogglePause()
        {
            try
            {
                AppInfo.SetPaused(!AppInfo.IsPaused);
                RefreshStatus();
                RefreshLog();
            }
            catch (Exception e)
            {
                MessageBox.Show(e.Message, "LegionAuto", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        private void RunTrigger(string ev, string label)
        {
            Background(delegate
            {
                RunResult r = AppInfo.RunNode("trigger " + ev);
                Ui(delegate
                {
                    if (!r.Ok)
                        MessageBox.Show("执行失败：\n" + AppInfo.Trim(r.Output, 800), "LegionAuto",
                            MessageBoxButtons.OK, MessageBoxIcon.Warning);
                });
                RefreshStatus();
                RefreshLog();
            });
        }

        private void RunSelected()
        {
            if (_list.SelectedItems.Count == 0)
            {
                MessageBox.Show("请先在列表中选择一条规则。", "LegionAuto", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            ListViewItem item = _list.SelectedItems[0];
            string id = item.Tag as string;
            if (string.IsNullOrEmpty(id)) return;
            if (MessageBox.Show("立即执行规则：\n" + item.Text + "?\n\n（会按规则里的动作切换性能模式/键盘灯等）",
                    "LegionAuto", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes)
                return;
            Background(delegate
            {
                RunResult r = AppInfo.RunNode("rule run \"" + id + "\"");
                Ui(delegate
                {
                    if (!r.Ok)
                        MessageBox.Show("执行失败：\n" + AppInfo.Trim(r.Output, 800), "LegionAuto",
                            MessageBoxButtons.OK, MessageBoxIcon.Warning);
                });
                RefreshStatus();
                RefreshLog();
            });
        }

        private void OpenPath(string target)
        {
            try
            {
                if (File.Exists(target)) Process.Start("notepad.exe", "\"" + target + "\"");
                else MessageBox.Show("尚不存在：\n" + target, "LegionAuto", MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
            catch (Exception e)
            {
                MessageBox.Show(e.Message, "LegionAuto", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        private static Dictionary<string, string> ParseKv(string output)
        {
            var map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (string raw in output.Split('\n'))
            {
                string line = raw.Trim();
                int eq = line.IndexOf('=');
                if (eq > 0) map[line.Substring(0, eq)] = line.Substring(eq + 1).Trim();
            }
            return map;
        }

        private void Background(Action work)
        {
            ThreadPool.QueueUserWorkItem(delegate
            {
                try { work(); }
                catch (Exception e)
                {
                    Ui(delegate { MessageBox.Show(e.Message, "LegionAuto", MessageBoxButtons.OK, MessageBoxIcon.Error); });
                }
            });
        }

        private void Ui(Action action)
        {
            try { BeginInvoke(action); }
            catch { }
        }
    }
}
