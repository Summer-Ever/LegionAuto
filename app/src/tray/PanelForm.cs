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
    internal sealed class PanelForm : Form
    {
        private readonly HeaderBar _header;
        private readonly ModeCard _modeCard;
        private readonly UsageCard _usageCard;
        private readonly AutoCard _autoCard;
        private readonly TabBar _tabs;
        private readonly HistoryView _historyView;
        private readonly RulesView _rulesView;
        private readonly LogView _logView;
        private readonly SettingsView _settingsView;
        private readonly ActionButton _calibrateBtn;
        private readonly ActionButton _openBtn;
        private readonly ActionButton _refreshBtn;
        private readonly ActionButton[] _actions;

        private readonly System.Windows.Forms.Timer _liveTimer;
        private readonly System.Windows.Forms.Timer _fileTimer;
        private readonly System.Windows.Forms.Timer _logTimer;
        private readonly System.Windows.Forms.Timer _requestTimer;

        private int _liveBusy;
        private int _fileBusy;
        private int _logBusy;
        private int _settingsBusy;
        private int _tab;
        private bool _paused;
        private bool _samplerOn;
        private bool _started;
        private long _requestSeen;
        private int _logLines = 400;
        private long _logLength = -1;
        private long _logWriteTicks = -1;
        private string _logText;
        private Rectangle _dataLinkRect;
        private bool _hoverDataLink;

        public PanelForm(int initialTab)
        {
            Text = "LegionAuto 控制面板";
            StartPosition = FormStartPosition.CenterScreen;
            ClientSize = new Size(Theme.S(1000), Theme.S(700));
            MinimumSize = new Size(Theme.S(890), Theme.S(620));
            BackColor = Theme.P.Bg;
            Font = Theme.FBody;
            DoubleBuffered = true;
            AutoScaleMode = AutoScaleMode.None;
            SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint, true);
            UpdateStyles();
            try { Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); }
            catch { }

            _header = new HeaderBar();
            _modeCard = new ModeCard();
            _usageCard = new UsageCard();
            _autoCard = new AutoCard();
            _tabs = new TabBar();
            _historyView = new HistoryView();
            _rulesView = new RulesView();
            _logView = new LogView();
            _settingsView = new SettingsView();
            _calibrateBtn = new ActionButton("校准模式", false);
            _openBtn = new ActionButton("打开历史目录", false);
            _refreshBtn = new ActionButton("刷新", false);
            _actions = new ActionButton[] { _calibrateBtn, _openBtn, _refreshBtn };

            Controls.Add(_header);
            Controls.Add(_modeCard);
            Controls.Add(_usageCard);
            Controls.Add(_autoCard);
            Controls.Add(_tabs);
            Controls.Add(_historyView);
            Controls.Add(_rulesView);
            Controls.Add(_logView);
            Controls.Add(_settingsView);
            Controls.Add(_calibrateBtn);
            Controls.Add(_openBtn);
            Controls.Add(_refreshBtn);

            _header.ThemeClicked += delegate { ToggleTheme(); };
            _modeCard.ModeRequested += delegate(int raw) { RequestMode(raw); };
            _autoCard.PauseRequested += delegate { TogglePause(); };
            _tabs.TabSelected += delegate(int index) { SwitchTab(index); };
            _rulesView.ToggleRequested += delegate(string id, bool enable) { ToggleRule(id, enable); };
            _rulesView.RunRequested += delegate(string id, string name) { RunRule(id, name); };
            _calibrateBtn.Clicked += delegate { OpenProbe(); };
            _openBtn.Clicked += delegate { OpenCurrentTarget(); };
            _refreshBtn.Clicked += delegate { RefreshAll(); };

            _settingsView.TrayToggleRequested += delegate(bool enable) { ApplyTrayAutostart(enable); };
            _settingsView.SamplerToggleRequested += delegate(bool enable) { ApplySampler(enable); };
            _settingsView.RetentionRequested += delegate(int days) { SaveSetting(days, null); };
            _settingsView.LogLinesRequested += delegate(int lines) { SaveSetting(null, lines); };
            _settingsView.CleanupRequested += delegate { CleanupHistory(); };
            _settingsView.OpenDataRequested += delegate { OpenFolder(AppInfo.DataDir); };
            _settingsView.OpenCrashRequested += delegate { OpenFile(AppInfo.CrashFile); };
            _settingsView.CalibrateRequested += delegate { OpenProbe(); };

            _liveTimer = new System.Windows.Forms.Timer();
            _liveTimer.Interval = 1200;
            _liveTimer.Tick += delegate { RefreshLive(); };

            _fileTimer = new System.Windows.Forms.Timer();
            _fileTimer.Interval = 6000;
            _fileTimer.Tick += delegate { RefreshFiles(); };

            _logTimer = new System.Windows.Forms.Timer();
            _logTimer.Interval = 2000;
            _logTimer.Tick += delegate { if (_tab == 2) RefreshLog(); };

            _requestTimer = new System.Windows.Forms.Timer();
            _requestTimer.Interval = 1500;
            _requestTimer.Tick += delegate { CheckPanelRequest(); };

            _logLines = AppSettings.Load().LogLines;
            _tab = Math.Max(0, Math.Min(3, initialTab));
            SwitchTab(_tab);
            _requestSeen = PanelRequest.LastTicks();

            Shown += delegate
            {
                Theme.ApplyTitleBar(this);
                _started = true;
                RefreshAll();
                SetTimers(true);
                _requestTimer.Start();
                // 由计划任务拉起时前台权限受限，主动置顶一次，避免看起来"没反应"。
                Activate();
                TopMost = true;
                TopMost = false;
                Focus();
            };
            FormClosing += delegate
            {
                _started = false;
                SetTimers(false);
                _requestTimer.Stop();
            };
        }

        public void SelectTab(int index)
        {
            SwitchTab(index);
        }

        // 提权实例常驻时，非提权入口只能靠请求文件唤起它（UIPI 禁止跨权限激活窗口）。
        private void CheckPanelRequest()
        {
            // 只有提权实例才响应唤起请求，避免非提权/调试实例抢走请求。
            if (!AppInfo.IsElevated) return;
            long ticks = PanelRequest.LastTicks();
            if (ticks == 0 || ticks <= _requestSeen) return;
            _requestSeen = ticks;
            int tab;
            if (PanelRequest.TryRead(out tab)) SwitchTab(tab);
            if (WindowState == FormWindowState.Minimized) WindowState = FormWindowState.Normal;
            Show();
            Activate();
            TopMost = true;
            TopMost = false;
            Focus();
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            LayoutChildren();
            if (!_started) return;
            SetTimers(WindowState != FormWindowState.Minimized);
        }

        private void SetTimers(bool run)
        {
            if (run)
            {
                _liveTimer.Start();
                _fileTimer.Start();
                _logTimer.Start();
            }
            else
            {
                _liveTimer.Stop();
                _fileTimer.Stop();
                _logTimer.Stop();
            }
            // 最小化时也要能响应“再次打开面板”的请求，这个计时器不随最小化停。
            if (_started) _requestTimer.Start();
        }

        private void LayoutChildren()
        {
            if (_header == null || ClientSize.Width <= 0) return;
            int pad = Theme.S(18);
            int gap = Theme.S(14);
            int w = ClientSize.Width;
            int h = ClientSize.Height;

            _header.SetBounds(pad, Theme.S(12), Math.Max(120, w - pad * 2), Theme.S(58));

            int y = _header.Bottom + gap;
            int cardsH = Theme.S(172);
            int innerW = w - pad * 2;
            int modeW = (int)(innerW * 0.34);
            int autoW = Math.Max(Theme.S(212), (int)(innerW * 0.25));
            int usageW = Math.Max(Theme.S(200), innerW - modeW - autoW - gap * 2);
            _modeCard.SetBounds(pad, y, modeW, cardsH);
            _usageCard.SetBounds(pad + modeW + gap, y, usageW, cardsH);
            _autoCard.SetBounds(pad + modeW + usageW + gap * 2, y, Math.Max(Theme.S(180), innerW - modeW - usageW - gap * 2), cardsH);

            y += cardsH + gap;
            int barH = Theme.S(34);
            _tabs.SetBounds(pad, y, Theme.S(330), barH);
            int bx = w - pad;
            for (int i = _actions.Length - 1; i >= 0; i--)
            {
                ActionButton button = _actions[i];
                if (!button.Visible) continue;
                int bw = Math.Max(Theme.S(64), button.PreferredWidth);
                bx -= bw;
                button.SetBounds(bx, y, bw, barH);
                bx -= Theme.S(8);
            }

            y += barH + gap;
            int footerH = Theme.S(30);
            int contentBottom = h - footerH - Theme.S(4);
            var content = new Rectangle(pad, y, w - pad * 2, Math.Max(Theme.S(90), contentBottom - y));
            _historyView.Bounds = content;
            _rulesView.Bounds = content;
            _logView.Bounds = content;
            _settingsView.Bounds = content;
            Invalidate();
        }

        private void SwitchTab(int index)
        {
            _tab = Math.Max(0, Math.Min(3, index));
            _tabs.SelectedIndex = _tab;
            _historyView.Visible = _tab == 0;
            _rulesView.Visible = _tab == 1;
            _logView.Visible = _tab == 2;
            _settingsView.Visible = _tab == 3;
            _calibrateBtn.Visible = _tab == 0;
            _openBtn.Visible = _tab != 3;
            _openBtn.Text = _tab == 0 ? "打开历史目录" : _tab == 1 ? "编辑 rules.json" : "打开日志文件";
            LayoutChildren();
            if (_tab == 2) RefreshLog();
            if (_tab == 1) RefreshFiles();
            if (_tab == 3) RefreshSettings();
            Invalidate();
        }

        private void RefreshAll()
        {
            RefreshLive();
            RefreshFiles();
            if (_tab == 2) RefreshLog();
            if (_tab == 3) RefreshSettings();
        }

        private void RefreshLive()
        {
            if (Interlocked.Exchange(ref _liveBusy, 1) == 1) return;
            Background(delegate
            {
                try
                {
                    LiveMode live = Gz.Read();
                    string name = History.ModeName(live.Primary);
                    bool sampler = History.SamplerRunning();
                    OnUi(delegate
                    {
                        _modeCard.SetData(live, name);
                        _samplerOn = sampler;
                        _autoCard.SetSampler(sampler);
                        UpdateHeader();
                        Invalidate();
                    });
                }
                finally
                {
                    Interlocked.Exchange(ref _liveBusy, 0);
                }
            });
        }

        private void RefreshFiles()
        {
            if (Interlocked.Exchange(ref _fileBusy, 1) == 1) return;
            Background(delegate
            {
                try
                {
                    List<RuleInfo> rules = Rules.Load();
                    int enabled = 0;
                    foreach (RuleInfo rule in rules) if (rule.Enabled) enabled++;
                    bool paused = AppInfo.IsPaused;
                    DayStats stats = History.TodayStats();
                    List<HistRecord> recent = History.Recent(80);
                    var rows = new List<HistRow>(recent.Count);
                    DateTime today = DateTime.Today;
                    // 最新的记录放最上面，打开面板第一眼就能看到刚发生的切换。
                    for (int i = recent.Count - 1; i >= 0; i--)
                    {
                        HistRecord record = recent[i];
                        rows.Add(new HistRow
                        {
                            Time = record.Time.Date == today
                                ? record.Time.ToString("HH:mm:ss")
                                : record.Time.ToString("MM-dd HH:mm"),
                            From = record.From,
                            To = record.To,
                            Power = record.Power,
                            Proc = string.IsNullOrEmpty(record.Proc) ? "" : record.Proc,
                            Source = record.Source,
                            IsStart = record.Event == "启动" || string.IsNullOrEmpty(record.From),
                        });
                    }
                    OnUi(delegate
                    {
                        _paused = paused;
                        _autoCard.SetData(paused, enabled, rules.Count, stats.Switches);
                        _usageCard.SetData(stats);
                        _rulesView.SetRules(rules);
                        _historyView.SetRows(rows);
                        UpdateHeader();
                        Invalidate();
                    });
                }
                finally
                {
                    Interlocked.Exchange(ref _fileBusy, 0);
                }
            });
        }

        private void RefreshSettings()
        {
            if (Interlocked.Exchange(ref _settingsBusy, 1) == 1) return;
            Background(delegate
            {
                try
                {
                    TaskState tray = TaskSvc.Query(TaskSvc.TrayTask);
                    TaskState sampler = TaskSvc.Query(TaskSvc.SamplerTask);
                    bool running = History.SamplerRunning();
                    AppSettings cfg = AppSettings.Load();
                    OnUi(delegate
                    {
                        _settingsView.SetState(
                            string.IsNullOrEmpty(tray.Error), tray.Exists, tray.Enabled,
                            string.IsNullOrEmpty(sampler.Error), sampler.Exists, sampler.Enabled,
                            running, cfg.RetentionDays, cfg.LogLines);
                        _logLines = cfg.LogLines;
                    });
                }
                finally
                {
                    Interlocked.Exchange(ref _settingsBusy, 0);
                }
            });
        }

        private void ApplyTrayAutostart(bool enable)
        {
            Background(delegate
            {
                string error = null;
                try
                {
                    TaskSvc.SetEnabled(TaskSvc.TrayTask, enable);
                    AppInfo.LogLine(enable ? "已启用开机自启托盘" : "已停用开机自启托盘");
                }
                catch (Exception e)
                {
                    error = e.Message;
                }
                OnUi(delegate
                {
                    if (error != null)
                    {
                        MessageBox.Show(this, "修改开机自启失败：\n" + error + "\n\n需要以管理员身份运行控制面板。",
                            "LegionAuto", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    }
                    RefreshSettings();
                });
            });
        }

        private void ApplySampler(bool enable)
        {
            Background(delegate
            {
                string error = null;
                try
                {
                    TaskSvc.SetEnabled(TaskSvc.SamplerTask, enable);
                    if (enable)
                    {
                        if (!History.SamplerRunning()) TaskSvc.Run(TaskSvc.SamplerTask);
                    }
                    else if (History.SamplerRunning())
                    {
                        TaskSvc.Stop(TaskSvc.SamplerTask);
                    }
                    AppInfo.LogLine(enable ? "性能模式记录器已启用（控制面板）" : "性能模式记录器已停用（控制面板）");
                }
                catch (Exception e)
                {
                    error = e.Message;
                }
                Thread.Sleep(700);
                OnUi(delegate
                {
                    if (error != null)
                    {
                        MessageBox.Show(this, "修改记录器设置失败：\n" + error + "\n\n需要以管理员身份运行控制面板。",
                            "LegionAuto", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    }
                    RefreshSettings();
                    RefreshLive();
                    if (_tab == 2) RefreshLog(true);
                });
            });
        }

        private void SaveSetting(int? retention, int? logLines)
        {
            try
            {
                AppSettings cfg = AppSettings.Load();
                if (retention.HasValue) cfg.RetentionDays = retention.Value;
                if (logLines.HasValue) cfg.LogLines = logLines.Value;
                cfg.Save();
                if (logLines.HasValue)
                {
                    _logLines = cfg.LogLines;
                    RefreshLog(true);
                }
                RefreshSettings();
            }
            catch (Exception e)
            {
                MessageBox.Show(this, "保存设置失败：" + e.Message, "LegionAuto",
                    MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }

        private void CleanupHistory()
        {
            AppSettings cfg = AppSettings.Load();
            if (cfg.RetentionDays <= 0) return;
            if (MessageBox.Show(this, "确定删除早于 " + cfg.RetentionDays + " 天的历史 CSV 吗？\n此操作不可撤销。",
                    "清理历史数据", MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes)
            {
                return;
            }
            Background(delegate
            {
                int removed = History.Prune(cfg.RetentionDays);
                AppInfo.LogLine("清理历史数据：删除 " + removed + " 个文件（保留 " + cfg.RetentionDays + " 天）");
                OnUi(delegate
                {
                    MessageBox.Show(this, removed > 0 ? "已删除 " + removed + " 个历史文件。" : "没有需要清理的历史文件。",
                        "LegionAuto", MessageBoxButtons.OK, MessageBoxIcon.Information);
                    RefreshFiles();
                    RefreshSettings();
                });
            });
        }

        private void OfferElevatedPanel()
        {
            if (MessageBox.Show(this, "切换性能模式需要管理员权限。\n是否以管理员身份重新打开控制面板？",
                    "LegionAuto", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes)
            {
                return;
            }
            Background(delegate
            {
                string error = null;
                try
                {
                    TaskState task = TaskSvc.Query(TaskSvc.PanelTask);
                    if (!task.Exists) error = "计划任务 LegionAuto_Panel 未注册，请以管理员身份重新安装。";
                    else
                    {
                        // 已有提权面板时任务会拒绝新实例；请求文件让那个面板自己前置。
                        PanelRequest.Write(_tab);
                        try { TaskSvc.Run(TaskSvc.PanelTask); }
                        catch (Exception runError)
                        {
                            if (!IsAlreadyRunning(runError)) throw;
                        }
                    }
                }
                catch (Exception e)
                {
                    error = e.Message;
                }
                OnUi(delegate
                {
                    if (error != null)
                    {
                        MessageBox.Show(this, "无法以管理员身份重新打开：\n" + error,
                            "LegionAuto", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    }
                    else
                    {
                        Close();
                    }
                });
            });
        }

        private static bool IsAlreadyRunning(Exception e)
        {
            var com = e as System.Runtime.InteropServices.COMException;
            // 0x800710E0 = ERROR_TASK_NOT_RUNNING / 任务实例已被 IgnoreNew 拒绝
            return com != null && com.HResult == unchecked((int)0x800710E0);
        }

        private void RefreshLog()
        {
            RefreshLog(false);
        }

        private void RefreshLog(bool force)
        {
            if (Interlocked.Exchange(ref _logBusy, 1) == 1) return;
            Background(delegate
            {
                try
                {
                    var info = new FileInfo(AppInfo.LogFile);
                    long length = info.Exists ? info.Length : -1;
                    long ticks = info.Exists ? info.LastWriteTimeUtc.Ticks : -1;
                    if (!force && length == _logLength && ticks == _logWriteTicks && _logText != null) return;

                    string[] lines = info.Exists ? ReadLogTail(_logLines) : new string[0];
                    string text = string.Join("\n", lines);
                    OnUi(delegate
                    {
                        _logLength = length;
                        _logWriteTicks = ticks;
                        if (text != _logText)
                        {
                            _logText = text;
                            _logView.SetLines(lines);
                        }
                    });
                }
                finally
                {
                    Interlocked.Exchange(ref _logBusy, 0);
                }
            });
        }

        private static string[] ReadLogTail(int count)
        {
            try
            {
                if (!File.Exists(AppInfo.LogFile)) return new string[0];
                int window = Math.Min(1024 * 1024, Math.Max(128 * 1024, count * 400));
                string text;
                bool partial;
                using (var fs = new FileStream(AppInfo.LogFile, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                {
                    long length = fs.Length;
                    int take = (int)Math.Min(length, window);
                    partial = take == window;
                    fs.Seek(-take, SeekOrigin.End);
                    var buffer = new byte[take];
                    fs.Read(buffer, 0, take);
                    text = Encoding.UTF8.GetString(buffer);
                }
                string[] all = text.Replace("\r\n", "\n").Split('\n');
                int start = Math.Max(0, all.Length - count);
                if (partial && start == 0) start = 1;
                var result = new List<string>();
                for (int i = start; i < all.Length; i++)
                {
                    if (all[i].Length > 0) result.Add(all[i]);
                }
                return result.ToArray();
            }
            catch
            {
                return new string[0];
            }
        }

        private void UpdateHeader()
        {
            _header.SetStatus(_paused ? "自动化已暂停" : "自动化运行中",
                _paused ? Theme.P.Orange : Theme.P.Green);
        }

        private void RequestMode(int raw)
        {
            if (!AppInfo.IsElevated)
            {
                OfferElevatedPanel();
                return;
            }
            Background(delegate
            {
                bool ok = Gz.SetSmartFan(raw);
                if (ok)
                {
                    string key = raw == 1 ? "quiet" : raw == 2 ? "balanced" : "performance";
                    History.WriteLastSwitch(key, "manual", null);
                    AppInfo.LogLine("控制面板手动切换性能模式 → " + History.ModeName(raw));
                }
                OnUi(delegate
                {
                    if (!ok)
                    {
                        MessageBox.Show(this, "切换失败：需要管理员权限，或该机型不支持该模式。",
                            "LegionAuto", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    }
                    RefreshLive();
                    if (ok) RefreshFiles();
                });
            });
        }

        private void TogglePause()
        {
            try
            {
                bool paused = !AppInfo.IsPaused;
                AppInfo.SetPaused(paused);
                AppInfo.LogLine(paused ? "自动化已暂停（控制面板）" : "自动化已恢复（控制面板）");
                RefreshFiles();
                RefreshLive();
                RefreshLog();
            }
            catch (Exception e)
            {
                MessageBox.Show(this, e.Message, "LegionAuto", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        private void ToggleRule(string id, bool enable)
        {
            Background(delegate
            {
                RunResult result = AppInfo.RunNode("rule " + (enable ? "enable" : "disable") + " \"" + id + "\"");
                OnUi(delegate
                {
                    if (!result.Ok)
                    {
                        MessageBox.Show(this, "操作失败：\n" + AppInfo.Trim(result.Output, 500),
                            "LegionAuto", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    }
                    RefreshFiles();
                });
            });
        }

        private void RunRule(string id, string name)
        {
            if (MessageBox.Show(this, "立即执行规则「" + name + "」？", "LegionAuto",
                    MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes)
            {
                return;
            }
            Background(delegate
            {
                RunResult result = AppInfo.RunNode("rule run \"" + id + "\"");
                OnUi(delegate
                {
                    if (!result.Ok)
                    {
                        MessageBox.Show(this, "执行失败：\n" + AppInfo.Trim(result.Output, 500),
                            "LegionAuto", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    }
                    RefreshAll();
                });
            });
        }

        private void OpenProbe()
        {
            using (var probe = new ProbeForm())
            {
                probe.ShowDialog(this);
            }
            RefreshFiles();
            RefreshLive();
        }

        private void OpenCurrentTarget()
        {
            if (_tab == 0) OpenFolder(AppInfo.HistoryDir);
            else if (_tab == 1) OpenFile(AppInfo.RulesFile);
            else OpenFile(AppInfo.LogFile);
        }

        private static void OpenFolder(string dir)
        {
            try
            {
                Directory.CreateDirectory(dir);
                Process.Start("explorer.exe", "\"" + dir + "\"");
            }
            catch (Exception e)
            {
                MessageBox.Show(e.Message, "LegionAuto", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        private static void OpenFile(string file)
        {
            try
            {
                if (File.Exists(file)) Process.Start("notepad.exe", "\"" + file + "\"");
                else MessageBox.Show("尚不存在：\n" + file, "LegionAuto", MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
            catch (Exception e)
            {
                MessageBox.Show(e.Message, "LegionAuto", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        private void ToggleTheme()
        {
            Theme.Toggle();
            BackColor = Theme.P.Bg;
            ApplyThemeRecursive(this);
            Theme.ApplyTitleBar(this);
            Invalidate(true);
        }

        private static void ApplyThemeRecursive(Control parent)
        {
            foreach (Control child in parent.Controls)
            {
                Painted painted = child as Painted;
                if (painted != null) painted.ApplyTheme();
                if (child.HasChildren) ApplyThemeRecursive(child);
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            var g = e.Graphics;
            int pad = Theme.S(18);
            int y = ClientSize.Height - Theme.S(28);
            string left = "数据目录：" + AppInfo.DataDir;
            Size size = TextRenderer.MeasureText(left, Theme.FTiny);
            _dataLinkRect = new Rectangle(pad, y, size.Width, Theme.S(20));
            Draw.Text(g, left, Theme.FTiny, _hoverDataLink ? Theme.P.Accent : Theme.P.Muted,
                _dataLinkRect, Draw.LeftCenter);
            string right = "v" + AppInfo.Version + " · 计划任务驱动 · 记录器" + (_samplerOn ? "运行中" : "未运行");
            Draw.Text(g, right, Theme.FTiny, Theme.P.Muted,
                new Rectangle(pad, y, Math.Max(10, ClientSize.Width - pad * 2), Theme.S(20)), Draw.RightCenter);
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            bool hover = _dataLinkRect.Contains(e.Location);
            if (hover != _hoverDataLink)
            {
                _hoverDataLink = hover;
                Cursor = hover ? Cursors.Hand : Cursors.Default;
                Invalidate(new Rectangle(0, _dataLinkRect.Y - Theme.S(2), ClientSize.Width, Theme.S(26)));
            }
            base.OnMouseMove(e);
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            if (_hoverDataLink)
            {
                _hoverDataLink = false;
                Cursor = Cursors.Default;
                Invalidate();
            }
            base.OnMouseLeave(e);
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            if (_dataLinkRect.Contains(e.Location)) OpenFolder(AppInfo.DataDir);
            base.OnMouseDown(e);
        }

        private void Background(Action work)
        {
            ThreadPool.QueueUserWorkItem(delegate
            {
                try { work(); }
                catch (Exception e)
                {
                    AppInfo.LogCrash(e, "面板后台任务异常");
                }
            });
        }

        private void OnUi(Action action)
        {
            try
            {
                if (!IsHandleCreated || IsDisposed) return;
                BeginInvoke(action);
            }
            catch
            {
            }
        }
    }
}
