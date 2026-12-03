using System;
using System.Collections.Generic;
using System.Drawing;
using System.Threading;
using System.Windows.Forms;

namespace LegionAuto
{
    internal sealed class ProbeForm : Form
    {
        private readonly Label _thermalValue;
        private readonly Label _smartFanValue;
        private readonly Label _modeValue;
        private readonly Label _hint;
        private readonly TextBox[] _boxes = new TextBox[4];
        private readonly Label[] _rowLabels = new Label[4];
        private readonly ActionButton _saveBtn;
        private readonly ActionButton _closeBtn;
        private readonly System.Windows.Forms.Timer _timer;
        private int _busy;
        private int? _primary;

        public ProbeForm()
        {
            Text = "校准性能模式";
            StartPosition = FormStartPosition.CenterParent;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            ClientSize = new Size(Theme.S(524), Theme.S(444));
            BackColor = Theme.P.Bg;
            Font = Theme.FBody;
            AutoScaleMode = AutoScaleMode.None;
            DoubleBuffered = true;
            try { Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); }
            catch { }

            var title = new Label();
            title.Text = "校准性能模式";
            title.Font = Theme.FHeading;
            title.ForeColor = Theme.P.Text;
            title.AutoSize = true;
            title.Location = new Point(Theme.S(24), Theme.S(16));
            Controls.Add(title);

            _hint = new Label();
            _hint.Text = "按 Fn + Q 切换各档位，观察数值，然后修改下面的名称并保存。";
            _hint.Font = Theme.FSmall;
            _hint.ForeColor = Theme.P.Sub;
            _hint.AutoSize = true;
            _hint.Location = new Point(Theme.S(24), Theme.S(46));
            Controls.Add(_hint);

            var thermalCaption = MakeCaption("Thermal 原始值", Theme.S(24), Theme.S(78));
            var smartCaption = MakeCaption("SmartFan 原始值", Theme.S(156), Theme.S(78));
            Add(thermalCaption);
            Add(smartCaption);

            _thermalValue = MakeValue(Theme.S(24), Theme.S(96), Theme.P.Accent);
            _smartFanValue = MakeValue(Theme.S(156), Theme.S(96), Theme.P.Green);
            Add(_thermalValue);
            Add(_smartFanValue);

            _modeValue = new Label();
            _modeValue.Text = "—";
            _modeValue.Font = Theme.FHeading;
            _modeValue.ForeColor = Theme.P.Text;
            _modeValue.AutoSize = true;
            _modeValue.Location = new Point(Theme.S(300), Theme.S(104));
            Controls.Add(_modeValue);

            var names = History.ModeNames();
            int rowY = Theme.S(164);
            for (int i = 0; i < 4; i++)
            {
                int raw = i + 1;
                var label = new Label();
                label.Text = "原始值 " + raw;
                label.Font = Theme.FSmall;
                label.ForeColor = Theme.P.Sub;
                label.AutoSize = true;
                label.Location = new Point(Theme.S(24), rowY + (i * Theme.S(46)) + Theme.S(5));
                _rowLabels[i] = label;
                Controls.Add(label);

                var box = new TextBox();
                box.Font = Theme.FBody;
                box.BorderStyle = BorderStyle.FixedSingle;
                box.BackColor = Theme.P.Card;
                box.ForeColor = Theme.P.Text;
                box.SetBounds(Theme.S(128), rowY + (i * Theme.S(46)), Theme.S(372), Theme.S(26));
                string current;
                box.Text = names.TryGetValue(raw, out current) ? current : "";
                _boxes[i] = box;
                Controls.Add(box);
            }

            _saveBtn = new ActionButton("保存名称", true);
            _saveBtn.SetBounds(Theme.S(300), Theme.S(360), Theme.S(110), Theme.S(34));
            _saveBtn.Clicked += delegate { SaveNames(); };
            Controls.Add(_saveBtn);

            _closeBtn = new ActionButton("关闭", false);
            _closeBtn.SetBounds(Theme.S(420), Theme.S(360), Theme.S(80), Theme.S(34));
            _closeBtn.Clicked += delegate { Close(); };
            Controls.Add(_closeBtn);

            _timer = new System.Windows.Forms.Timer();
            _timer.Interval = 800;
            _timer.Tick += delegate { RefreshValues(); };
            Shown += delegate
            {
                Theme.ApplyTitleBar(this);
                _timer.Start();
                RefreshValues();
            };
            FormClosing += delegate { _timer.Stop(); };
        }

        private Label MakeCaption(string text, int x, int y)
        {
            var label = new Label();
            label.Text = text;
            label.Font = Theme.FTiny;
            label.ForeColor = Theme.P.Sub;
            label.AutoSize = true;
            label.Location = new Point(x, y);
            return label;
        }

        private Label MakeValue(int x, int y, Color color)
        {
            var label = new Label();
            label.Text = "—";
            label.Font = Theme.FNumber;
            label.ForeColor = color;
            label.AutoSize = true;
            label.Location = new Point(x, y);
            return label;
        }

        private void Add(Control control)
        {
            Controls.Add(control);
        }

        private void RefreshValues()
        {
            if (Interlocked.Exchange(ref _busy, 1) == 1) return;
            ThreadPool.QueueUserWorkItem(delegate
            {
                try
                {
                    LiveMode live = Gz.Read();
                    string mode = live.Available ? History.ModeName(live.Primary) : null;
                    OnUi(delegate { Apply(live, mode); });
                }
                finally
                {
                    Interlocked.Exchange(ref _busy, 0);
                }
            });
        }

        private void Apply(LiveMode live, string modeName)
        {
            if (!live.Available)
            {
                _thermalValue.Text = "—";
                _smartFanValue.Text = "—";
                _modeValue.Text = "无法读取";
                _hint.Text = "读取失败：需要管理员权限，或该机型不支持这些 WMI 接口。";
                _hint.ForeColor = Theme.P.Red;
                return;
            }
            _thermalValue.Text = live.Thermal.HasValue ? live.Thermal.Value.ToString() : "—";
            _smartFanValue.Text = live.SmartFan.HasValue ? live.SmartFan.Value.ToString() : "—";
            _modeValue.Text = "→ " + (modeName ?? "未知");
            _hint.Text = "按 Fn + Q 切换各档位，观察数值，然后修改下面的名称并保存。";
            _hint.ForeColor = Theme.P.Sub;

            _primary = live.Primary;
            for (int i = 0; i < 4; i++)
            {
                bool active = _primary.HasValue && _primary.Value == i + 1;
                _rowLabels[i].Text = "原始值 " + (i + 1) + (active ? "（当前）" : "");
                _rowLabels[i].ForeColor = active ? Theme.P.Accent : Theme.P.Sub;
                _boxes[i].BackColor = active ? Theme.P.AccentSoft : Theme.P.Card;
            }
        }

        private void SaveNames()
        {
            var updates = new Dictionary<int, string>();
            for (int i = 0; i < 4; i++)
            {
                string text = _boxes[i].Text.Trim();
                if (text.Length > 0) updates[i + 1] = text;
            }
            try
            {
                History.SaveModeNames(updates);
                AppInfo.LogLine("已更新性能模式名称映射");
                DialogResult = DialogResult.OK;
                Close();
            }
            catch (Exception e)
            {
                MessageBox.Show(this, "保存失败：" + e.Message, "LegionAuto",
                    MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            using (var pen = new Pen(Theme.P.Border))
            {
                e.Graphics.DrawLine(pen, Theme.S(24), Theme.S(146), ClientSize.Width - Theme.S(24), Theme.S(146));
                e.Graphics.DrawLine(pen, Theme.S(24), Theme.S(344), ClientSize.Width - Theme.S(24), Theme.S(344));
            }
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
