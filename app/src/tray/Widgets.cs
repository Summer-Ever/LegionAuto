using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Windows.Forms;

namespace LegionAuto
{
    internal abstract class Painted : Control
    {
        protected Painted()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                     ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            BackColor = Theme.P.Bg;
            Font = Theme.FBody;
        }

        public virtual void ApplyTheme()
        {
            BackColor = Theme.P.Bg;
            Invalidate();
        }
    }

    internal class Card : Painted
    {
        protected int Radius { get { return Theme.S(14); } }

        public override void ApplyTheme()
        {
            base.ApplyTheme();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            var body = new Rectangle(0, Theme.S(1), Width - 1, Height - Theme.S(3));
            using (var shadowPath = Draw.Round(new Rectangle(body.X, body.Y + Theme.S(2), body.Width, body.Height), Radius))
            using (var shadow = new SolidBrush(Theme.P.Shadow))
            {
                g.FillPath(shadow, shadowPath);
            }
            using (var path = Draw.Round(body, Radius))
            using (var brush = new SolidBrush(Theme.P.Card))
            {
                g.FillPath(brush, path);
            }
            using (var path = Draw.Round(body, Radius))
            using (var pen = new Pen(Theme.P.Border))
            {
                g.DrawPath(pen, path);
            }
            OnPaintContent(g, new Rectangle(Theme.S(20), Theme.S(16), Width - Theme.S(40), Height - Theme.S(32)));
        }

        protected virtual void OnPaintContent(Graphics g, Rectangle content)
        {
        }
    }

    internal sealed class HeaderBar : Painted
    {
        public event Action ThemeClicked;

        private string _status = "正在读取…";
        private Color _dot = Color.Empty;
        private Rectangle _themeRect;
        private bool _hoverTheme;
        private static Image _icon;

        public void SetStatus(string status, Color dot)
        {
            _status = status ?? "";
            _dot = dot;
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            int pad = Theme.S(2);
            int iconSize = Theme.S(34);
            var iconRect = new Rectangle(pad, (Height - iconSize) / 2, iconSize, iconSize);
            Image img = IconImage();
            if (img != null)
            {
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.DrawImage(img, iconRect);
            }
            else
            {
                Draw.FillRound(g, iconRect, Theme.S(9), Theme.P.Accent);
                Draw.Text(g, "LA", Theme.FSmall, Color.White, iconRect, Draw.Center);
            }

            int textX = iconRect.Right + Theme.S(12);
            Draw.Text(g, "LegionAuto", Theme.FTitle, Theme.P.Text,
                new Rectangle(textX, Theme.S(4), Math.Max(40, Width - textX - Theme.S(280)), Theme.S(24)), Draw.LeftCenter);
            Draw.Text(g, "联想拯救者自动化 · 计划任务驱动 · 性能模式历史", Theme.FSmall, Theme.P.Sub,
                new Rectangle(textX, Theme.S(30), Math.Max(40, Width - textX - Theme.S(280)), Theme.S(18)), Draw.LeftCenterEllipsis);

            int btn = Theme.S(34);
            _themeRect = new Rectangle(Width - pad - btn, (Height - btn) / 2, btn, btn);
            if (_hoverTheme) Draw.FillRound(g, _themeRect, btn / 2, Theme.P.RowHover);
            DrawThemeGlyph(g, _themeRect);

            Size size = TextRenderer.MeasureText(_status, Theme.FSmall);
            int pillWidth = size.Width + Theme.S(36);
            int pillHeight = Theme.S(28);
            var pill = new Rectangle(_themeRect.Left - Theme.S(12) - pillWidth, (Height - pillHeight) / 2, pillWidth, pillHeight);
            Draw.FillRound(g, pill, pillHeight / 2, Theme.P.ChipBg);
            int dotSize = Theme.S(7);
            using (var brush = new SolidBrush(_dot == Color.Empty ? Theme.P.Muted : _dot))
            {
                g.FillEllipse(brush, pill.Left + Theme.S(13), pill.Top + (pillHeight - dotSize) / 2, dotSize, dotSize);
            }
            Draw.Text(g, _status, Theme.FSmall, Theme.P.Sub,
                new Rectangle(pill.Left + Theme.S(25), pill.Top, pillWidth - Theme.S(31), pillHeight), Draw.LeftCenter);
        }

        private static Image IconImage()
        {
            if (_icon != null) return _icon;
            try
            {
                using (var icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath))
                {
                    if (icon != null) _icon = icon.ToBitmap();
                }
            }
            catch
            {
            }
            return _icon;
        }

        private void DrawThemeGlyph(Graphics g, Rectangle area)
        {
            int c = Theme.S(15);
            var rect = new Rectangle(area.X + (area.Width - c) / 2, area.Y + (area.Height - c) / 2, c, c);
            if (Theme.IsDark)
            {
                // sun
                using (var pen = new Pen(Theme.P.Sub, Math.Max(1.2f, Theme.S(1.4f))))
                {
                    g.DrawEllipse(pen, rect);
                    int len = Theme.S(4);
                    int gap = Theme.S(3);
                    g.DrawLine(pen, rect.X + c / 2, rect.Top - gap - len + Theme.S(2), rect.X + c / 2, rect.Top - gap);
                    g.DrawLine(pen, rect.X + c / 2, rect.Bottom + gap, rect.X + c / 2, rect.Bottom + gap + len - Theme.S(2));
                    g.DrawLine(pen, rect.Left - gap - len + Theme.S(2), rect.Y + c / 2, rect.Left - gap, rect.Y + c / 2);
                    g.DrawLine(pen, rect.Right + gap, rect.Y + c / 2, rect.Right + gap + len - Theme.S(2), rect.Y + c / 2);
                }
            }
            else
            {
                using (var brush = new SolidBrush(Theme.P.Sub))
                {
                    g.FillEllipse(brush, rect);
                }
                using (var brush = new SolidBrush(Theme.P.Bg))
                {
                    g.FillEllipse(brush, rect.X + Theme.S(5), rect.Y - Theme.S(2), c, c);
                }
            }
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            bool hover = _themeRect.Contains(e.Location);
            if (hover != _hoverTheme)
            {
                _hoverTheme = hover;
                Cursor = hover ? Cursors.Hand : Cursors.Default;
                Invalidate();
            }
            base.OnMouseMove(e);
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            if (_hoverTheme)
            {
                _hoverTheme = false;
                Cursor = Cursors.Default;
                Invalidate();
            }
            base.OnMouseLeave(e);
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            if (_themeRect.Contains(e.Location))
            {
                Action handler = ThemeClicked;
                if (handler != null) handler();
            }
            base.OnMouseDown(e);
        }
    }

    internal sealed class ModeCard : Card
    {
        public event Action<int> ModeRequested;

        private LiveMode _info = new LiveMode();
        private string _name = "读取中…";
        private int _hover = -1;
        private readonly Rectangle[] _pills = new Rectangle[3];
        private static readonly string[] Labels = { "安静", "均衡", "野兽" };
        private static readonly int[] Values = { 1, 2, 3 };

        public void SetData(LiveMode info, string name)
        {
            _info = info ?? new LiveMode();
            _name = name ?? "读取失败";
            Invalidate();
        }

        protected override void OnPaintContent(Graphics g, Rectangle c)
        {
            Draw.Text(g, "性能模式", Theme.FSmall, Theme.P.Sub,
                new Rectangle(c.X, c.Y, c.Width, Theme.S(16)), Draw.LeftCenter);

            string name = _info.Available ? _name : "无法读取";
            Color color = _info.Available ? Theme.ModeColor(_info.Primary) : Theme.P.Muted;
            int dot = Theme.S(9);
            int y = c.Y + Theme.S(18);
            using (var brush = new SolidBrush(color))
            {
                g.FillEllipse(brush, c.X, y + Theme.S(13), dot, dot);
            }
            Draw.Text(g, name, Theme.FNumber, color,
                new Rectangle(c.X + dot + Theme.S(9), y, c.Width - dot - Theme.S(9), Theme.S(36)), Draw.LeftCenter);

            int lineY = y + Theme.S(38);
            string raw = _info.Available
                ? "Thermal " + Show(_info.Thermal) + " · SmartFan " + Show(_info.SmartFan)
                : "需要管理员权限才能读取联想的 WMI 接口";
            Draw.Text(g, raw, Theme.FSmall, _info.Available ? Theme.P.Sub : Theme.P.Muted,
                new Rectangle(c.X, lineY, c.Width, Theme.S(16)), Draw.LeftCenterEllipsis);

            if (_info.Available)
            {
                string fans = "双风扇 " + ShowRpm(_info.Fan1) + " / " + ShowRpm(_info.Fan2) + " RPM";
                Draw.Text(g, fans, Theme.FTiny, Theme.P.Muted,
                    new Rectangle(c.X, lineY + Theme.S(18), c.Width, Theme.S(14)), Draw.LeftCenterEllipsis);
            }

            int pillW = Theme.S(66);
            int pillH = Theme.S(30);
            int gap = Theme.S(8);
            int px = c.X;
            int py = c.Bottom - pillH;
            for (int i = 0; i < 3; i++)
            {
                _pills[i] = new Rectangle(px, py, pillW, pillH);
                bool active = _info.Primary.HasValue && _info.Primary.Value == Values[i];
                bool hover = _hover == i;
                Color bg = active ? Theme.P.Accent : (hover ? Theme.P.AccentSoft : Theme.P.ChipBg);
                Color fg = active ? Color.White : (hover ? Theme.P.Accent : Theme.P.Sub);
                Draw.FillRound(g, _pills[i], Theme.S(8), bg);
                Draw.Text(g, Labels[i], Theme.FSmall, fg, _pills[i], Draw.Center);
                px += pillW + gap;
            }
        }

        private static string Show(int? value)
        {
            return value.HasValue ? value.Value.ToString() : "-";
        }

        private static string ShowRpm(int? value)
        {
            return value.HasValue ? value.Value.ToString("N0") : "-";
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            int hover = -1;
            for (int i = 0; i < 3; i++)
            {
                if (_pills[i].Contains(e.Location)) { hover = i; break; }
            }
            if (hover != _hover)
            {
                _hover = hover;
                Cursor = hover >= 0 ? Cursors.Hand : Cursors.Default;
                Invalidate();
            }
            base.OnMouseMove(e);
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            if (_hover != -1)
            {
                _hover = -1;
                Cursor = Cursors.Default;
                Invalidate();
            }
            base.OnMouseLeave(e);
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            for (int i = 0; i < 3; i++)
            {
                if (_pills[i].Contains(e.Location))
                {
                    Action<int> handler = ModeRequested;
                    if (handler != null) handler(Values[i]);
                    break;
                }
            }
            base.OnMouseDown(e);
        }
    }

    internal sealed class UsageCard : Card
    {
        private DayStats _stats;

        public void SetData(DayStats stats)
        {
            _stats = stats;
            Invalidate();
        }

        protected override void OnPaintContent(Graphics g, Rectangle c)
        {
            Draw.Text(g, "今日使用时长", Theme.FSmall, Theme.P.Sub,
                new Rectangle(c.X, c.Y, c.Width, Theme.S(16)), Draw.LeftCenter);

            if (_stats == null || _stats.TotalSeconds <= 0)
            {
                Draw.Text(g, "今天还没有模式切换记录", Theme.FSmall, Theme.P.Muted,
                    new Rectangle(c.X, c.Y, c.Width, c.Height), Draw.Center);
                return;
            }

            int size = Math.Min(Theme.S(108), c.Height - Theme.S(26));
            if (size < Theme.S(60)) size = Theme.S(60);
            var donut = new Rectangle(c.X, c.Y + Theme.S(20), size, size);
            var modes = Slice(_stats);
            DrawDonut(g, donut, modes);

            var center = new Rectangle(donut.X, donut.Y + donut.Height / 2 - Theme.S(20), donut.Width, Theme.S(24));
            Draw.Text(g, _stats.Switches.ToString(), Theme.FHeading, Theme.P.Text, center, Draw.Center);
            Draw.Text(g, "次切换", Theme.FTiny, Theme.P.Muted,
                new Rectangle(donut.X, donut.Y + donut.Height / 2 + Theme.S(4), donut.Width, Theme.S(14)), Draw.Center);

            int lx = donut.Right + Theme.S(20);
            int ly = donut.Top + Theme.S(2);
            int rowH = Theme.S(23);
            for (int i = 0; i < modes.Count; i++)
            {
                ModeStat m = modes[i];
                var row = new Rectangle(lx, ly + i * rowH, Math.Max(10, c.Right - lx), rowH);
                int dot = Theme.S(8);
                using (var brush = new SolidBrush(Theme.ColorOfName(m.Name)))
                {
                    g.FillEllipse(brush, row.X, row.Y + (rowH - dot) / 2, dot, dot);
                }
                Draw.Text(g, m.Name, Theme.FSmall, Theme.P.Text,
                    new Rectangle(row.X + dot + Theme.S(8), row.Y, Math.Max(10, row.Width - dot - Theme.S(8) - Theme.S(52)), rowH), Draw.LeftCenterEllipsis);
                Draw.TextRight(g, m.Percent.ToString("0.#") + "%", Theme.FSmall, Theme.P.Sub,
                    new Rectangle(row.Right - Theme.S(52), row.Y, Theme.S(48), rowH));
            }

            Draw.Text(g, "累计 " + FormatSpan(_stats.TotalSeconds), Theme.FTiny, Theme.P.Muted,
                new Rectangle(lx, c.Bottom - Theme.S(15), Math.Max(10, c.Right - lx), Theme.S(14)), Draw.LeftCenterEllipsis);
        }

        private static List<ModeStat> Slice(DayStats stats)
        {
            var result = new List<ModeStat>();
            double others = 0;
            for (int i = 0; i < stats.Modes.Count; i++)
            {
                if (i < 3)
                {
                    result.Add(stats.Modes[i]);
                }
                else
                {
                    others += stats.Modes[i].Seconds;
                }
            }
            if (others > 0)
            {
                result.Add(new ModeStat
                {
                    Name = "其他",
                    Seconds = others,
                    Percent = stats.TotalSeconds > 0 ? others / stats.TotalSeconds * 100 : 0,
                });
            }
            return result;
        }

        private void DrawDonut(Graphics g, Rectangle area, List<ModeStat> modes)
        {
            float thick = Theme.S(12);
            float radius = Math.Min(area.Width, area.Height) / 2f - thick / 2f;
            float cx = area.X + area.Width / 2f;
            float cy = area.Y + area.Height / 2f;
            using (var track = new Pen(Theme.P.Track, thick))
            {
                g.DrawEllipse(track, cx - radius, cy - radius, radius * 2, radius * 2);
            }
            double total = _stats.TotalSeconds <= 0 ? 1 : _stats.TotalSeconds;
            float start = -90f;
            foreach (ModeStat mode in modes)
            {
                float sweep = (float)(mode.Seconds / total * 360.0);
                if (sweep <= 0.5f) continue;
                using (var pen = new Pen(Theme.ColorOfName(mode.Name), thick))
                {
                    pen.StartCap = LineCap.Flat;
                    pen.EndCap = LineCap.Flat;
                    g.DrawArc(pen, cx - radius, cy - radius, radius * 2, radius * 2, start, Math.Max(1f, sweep - 2f));
                }
                start += sweep;
            }
        }

        private static string FormatSpan(double seconds)
        {
            int s = (int)Math.Round(seconds);
            if (s >= 3600) return (s / 3600) + "小时" + ((s % 3600) / 60).ToString("00") + "分";
            if (s >= 60) return (s / 60) + "分" + (s % 60).ToString("00") + "秒";
            return s + "秒";
        }
    }

    internal sealed class AutoCard : Card
    {
        public event Action PauseRequested;

        private bool _paused;
        private int _enabled;
        private int _total;
        private int _switches;
        private bool _sampler;
        private Rectangle _button;
        private bool _hoverButton;

        public void SetData(bool paused, int enabled, int total, int switches)
        {
            _paused = paused;
            _enabled = enabled;
            _total = total;
            _switches = switches;
            Invalidate();
        }

        public void SetSampler(bool on)
        {
            if (_sampler != on)
            {
                _sampler = on;
                Invalidate();
            }
        }

        protected override void OnPaintContent(Graphics g, Rectangle c)
        {
            Draw.Text(g, "自动化", Theme.FSmall, Theme.P.Sub,
                new Rectangle(c.X, c.Y, c.Width, Theme.S(16)), Draw.LeftCenter);

            int dot = Theme.S(9);
            int y = c.Y + Theme.S(20);
            Color color = _paused ? Theme.P.Orange : Theme.P.Green;
            using (var brush = new SolidBrush(color))
            {
                g.FillEllipse(brush, c.X, y + Theme.S(10), dot, dot);
            }
            Draw.Text(g, _paused ? "已暂停" : "运行中", Theme.FHeading, Theme.P.Text,
                new Rectangle(c.X + dot + Theme.S(9), y, Math.Max(10, c.Width - dot - Theme.S(9)), Theme.S(26)), Draw.LeftCenter);

            Draw.Text(g, "规则 " + _enabled + " / " + _total + " 启用", Theme.FSmall, Theme.P.Sub,
                new Rectangle(c.X, y + Theme.S(32), c.Width, Theme.S(16)), Draw.LeftCenterEllipsis);

            string sampler = (_sampler ? "记录器运行中" : "记录器未运行") + " · 今日 " + _switches + " 次切换";
            Draw.Text(g, sampler, Theme.FTiny, Theme.P.Muted,
                new Rectangle(c.X, y + Theme.S(52), c.Width, Theme.S(14)), Draw.LeftCenterEllipsis);

            int bw = Theme.S(116);
            int bh = Theme.S(32);
            _button = new Rectangle(c.X, c.Bottom - bh, bw, bh);
            Color bg = _paused ? Theme.P.Green : Theme.P.AccentSoft;
            Color fg = _paused ? Color.White : Theme.P.Accent;
            if (_hoverButton) bg = Draw.Mix(bg, _paused ? Color.White : Theme.P.Accent, _paused ? 0.12 : 0.10);
            Draw.FillRound(g, _button, Theme.S(8), bg);
            Draw.Text(g, _paused ? "恢复自动化" : "暂停自动化", Theme.FSmall, fg, _button, Draw.Center);
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            bool hover = _button.Contains(e.Location);
            if (hover != _hoverButton)
            {
                _hoverButton = hover;
                Cursor = hover ? Cursors.Hand : Cursors.Default;
                Invalidate();
            }
            base.OnMouseMove(e);
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            if (_hoverButton)
            {
                _hoverButton = false;
                Cursor = Cursors.Default;
                Invalidate();
            }
            base.OnMouseLeave(e);
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            if (_button.Contains(e.Location))
            {
                Action handler = PauseRequested;
                if (handler != null) handler();
            }
            base.OnMouseDown(e);
        }
    }

    internal sealed class TabBar : Painted
    {
        public event Action<int> TabSelected;

        private int _selected;
        private int _hover = -1;
        private static readonly string[] Tabs = { "历史", "规则", "日志", "设置" };
        private readonly Rectangle[] _rects = new Rectangle[4];

        public int SelectedIndex
        {
            get { return _selected; }
            set
            {
                int v = Math.Max(0, Math.Min(3, value));
                if (v != _selected)
                {
                    _selected = v;
                    Invalidate();
                }
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            int w = Width / 4;
            for (int i = 0; i < 4; i++)
            {
                _rects[i] = new Rectangle(i * w, 0, i == 3 ? Width - 3 * w : w, Height);
                var rect = _rects[i];
                rect.Inflate(-Theme.S(3), -Theme.S(3));
                bool selected = i == _selected;
                bool hover = i == _hover && !selected;
                if (selected) Draw.FillRound(g, rect, Theme.S(9), Theme.P.AccentSoft);
                else if (hover) Draw.FillRound(g, rect, Theme.S(9), Theme.P.RowHover);
                Color color = selected ? Theme.P.Accent : Theme.P.Sub;
                Draw.Text(g, Tabs[i], Theme.FBody, color, rect, Draw.Center);
            }
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            int hover = -1;
            for (int i = 0; i < 4; i++)
            {
                if (_rects[i].Contains(e.Location)) { hover = i; break; }
            }
            if (hover != _hover)
            {
                _hover = hover;
                Cursor = hover >= 0 ? Cursors.Hand : Cursors.Default;
                Invalidate();
            }
            base.OnMouseMove(e);
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            if (_hover != -1)
            {
                _hover = -1;
                Cursor = Cursors.Default;
                Invalidate();
            }
            base.OnMouseLeave(e);
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            for (int i = 0; i < 4; i++)
            {
                if (_rects[i].Contains(e.Location))
                {
                    SelectedIndex = i;
                    Action<int> handler = TabSelected;
                    if (handler != null) handler(i);
                    break;
                }
            }
            base.OnMouseDown(e);
        }
    }

    internal sealed class ActionButton : Painted
    {
        public event Action Clicked;

        private bool _hover;
        private bool _pressed;
        private readonly bool _primary;

        public ActionButton(string text, bool primary)
        {
            Text = text;
            _primary = primary;
            Font = Theme.FSmall;
            Cursor = Cursors.Hand;
        }

        public int PreferredWidth
        {
            get { return TextRenderer.MeasureText(Text, Theme.FSmall).Width + Theme.S(30); }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            var rect = new Rectangle(0, 0, Width - 1, Height - 1);
            Color bg = _primary ? Theme.P.Accent : Theme.P.Card;
            if (_hover) bg = _primary ? Theme.P.AccentHover : Theme.P.RowHover;
            if (_pressed) bg = _primary ? Draw.Mix(Theme.P.Accent, Color.Black, 0.12) : Theme.P.AccentSoft;
            Draw.FillRound(g, rect, Theme.S(9), bg);
            if (!_primary)
            {
                using (var path = Draw.Round(rect, Theme.S(9)))
                using (var pen = new Pen(Theme.P.Border))
                {
                    g.DrawPath(pen, path);
                }
            }
            Draw.Text(g, Text, Theme.FSmall, _primary ? Color.White : Theme.P.Text, rect, Draw.Center);
        }

        protected override void OnMouseEnter(EventArgs e)
        {
            _hover = true;
            Invalidate();
            base.OnMouseEnter(e);
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            _hover = false;
            _pressed = false;
            Invalidate();
            base.OnMouseLeave(e);
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            _pressed = true;
            Invalidate();
            base.OnMouseDown(e);
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            bool wasPressed = _pressed;
            _pressed = false;
            Invalidate();
            if (wasPressed && ClientRectangle.Contains(e.Location))
            {
                Action handler = Clicked;
                if (handler != null) handler();
            }
            base.OnMouseUp(e);
        }
    }

    internal abstract class ContentSurface : Painted
    {
        public override void ApplyTheme()
        {
            BackColor = Theme.P.Bg;
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            var outer = new Rectangle(0, 0, Width - 1, Height - 1);
            using (var path = Draw.Round(outer, Theme.S(14)))
            using (var brush = new SolidBrush(Theme.P.Card))
            {
                g.FillPath(brush, path);
            }
            using (var path = Draw.Round(outer, Theme.S(14)))
            using (var pen = new Pen(Theme.P.Border))
            {
                g.DrawPath(pen, path);
            }
            var inner = new Rectangle(Theme.S(16), Theme.S(12), Math.Max(10, Width - Theme.S(32)), Math.Max(10, Height - Theme.S(24)));
            var state = g.Save();
            using (var path = Draw.Round(new Rectangle(Theme.S(2), Theme.S(2), Width - Theme.S(5), Height - Theme.S(5)), Theme.S(12)))
            {
                g.SetClip(path);
            }
            OnPaintBody(g, inner);
            g.Restore(state);
        }

        protected abstract void OnPaintBody(Graphics g, Rectangle inner);
    }

    internal sealed class HistRow
    {
        public string Time;
        public string From;
        public string To;
        public string Power;
        public string Proc;
        public string Source;
        public bool IsStart;
    }

    internal sealed class HistoryView : ContentSurface
    {
        private List<HistRow> _rows = new List<HistRow>();
        private int _scroll;
        private int _hover = -1;

        private Rectangle _body;
        private int _headerH;
        private int _rowH;

        public void SetRows(List<HistRow> rows)
        {
            _rows = rows ?? new List<HistRow>();
            _scroll = Clamp(_scroll, 0, Math.Max(0, _rows.Count - VisibleRows()));
            Invalidate();
        }

        private int VisibleRows()
        {
            if (_rowH <= 0) return 1;
            return Math.Max(1, (_body.Height - _headerH) / _rowH);
        }

        private static int Clamp(int value, int min, int max)
        {
            if (value < min) return min;
            if (value > max) return max;
            return value;
        }

        protected override void OnPaintBody(Graphics g, Rectangle inner)
        {
            _body = inner;
            _headerH = Theme.S(28);
            _rowH = Theme.S(38);

            int colW = Math.Max(10, inner.Width - Theme.S(10));
            int[] xs = new int[5];
            xs[0] = inner.X;
            xs[1] = inner.X + (int)(colW * 0.17);
            xs[2] = inner.X + (int)(colW * 0.50);
            xs[3] = inner.X + (int)(colW * 0.61);
            xs[4] = inner.X + (int)(colW * 0.85);
            int[] widths = { xs[1] - xs[0], xs[2] - xs[1], xs[3] - xs[2], xs[4] - xs[3], inner.Right - Theme.S(12) - xs[4] };

            var header = new Rectangle(inner.X, inner.Y, inner.Width, _headerH);
            string[] titles = { "时间", "切换", "电源", "前台进程", "来源" };
            for (int i = 0; i < 5; i++)
            {
                Draw.Text(g, titles[i], Theme.FTiny, Theme.P.Muted,
                    new Rectangle(xs[i], header.Y, widths[i], _headerH), Draw.LeftCenter);
            }
            using (var pen = new Pen(Theme.P.Border))
            {
                g.DrawLine(pen, inner.X, header.Bottom - Theme.S(4), inner.Right - Theme.S(10), header.Bottom - Theme.S(4));
            }

            if (_rows.Count == 0)
            {
                Draw.Text(g, "还没有模式切换记录 —— 记录器运行后会自动记录每一次切换", Theme.FSmall, Theme.P.Muted,
                    new Rectangle(inner.X, header.Bottom, inner.Width, Math.Max(10, inner.Bottom - header.Bottom)), Draw.Center);
                return;
            }

            int top = header.Bottom + Theme.S(4);
            int visible = Math.Max(1, (inner.Bottom - top) / _rowH);
            int maxScroll = Math.Max(0, _rows.Count - visible);
            if (_scroll > maxScroll) _scroll = maxScroll;
            if (_scroll < 0) _scroll = 0;

            for (int i = 0; i < visible; i++)
            {
                int index = _scroll + i;
                if (index >= _rows.Count) break;
                var row = new Rectangle(inner.X - Theme.S(6), top + i * _rowH, inner.Width + Theme.S(12) - Theme.S(10), _rowH);
                if (index == _hover) Draw.FillRound(g, row, Theme.S(7), Theme.P.RowHover);
                else if (index % 2 == 1) Draw.FillRound(g, row, Theme.S(7), Theme.P.Zebra);

                HistRow data = _rows[index];
                int textY = row.Y;
                Draw.Text(g, data.Time, Theme.FSmall, Theme.P.Sub,
                    new Rectangle(xs[0] + Theme.S(6), textY, widths[0] - Theme.S(8), _rowH), Draw.LeftCenterEllipsis);

                string change = data.IsStart ? "（起点）→ " + data.To : data.From + " → " + data.To;
                Draw.Text(g, change, Theme.FSmall, Theme.P.Text,
                    new Rectangle(xs[1], textY, widths[1] - Theme.S(10), _rowH), Draw.LeftCenterEllipsis);

                Color powerColor = data.Power == "电池" ? Theme.P.Orange : Theme.P.Sub;
                Draw.Text(g, data.Power, Theme.FTiny, powerColor,
                    new Rectangle(xs[2], textY, widths[2], _rowH), Draw.LeftCenterEllipsis);

                Draw.Text(g, data.Proc, Theme.FTiny, Theme.P.Sub,
                    new Rectangle(xs[3], textY, widths[3] - Theme.S(10), _rowH), Draw.LeftCenterEllipsis);

                string source = string.IsNullOrEmpty(data.Source) ? "—" : data.Source;
                Size size = TextRenderer.MeasureText(source, Theme.FTiny);
                int chipW = Math.Min(widths[4], size.Width + Theme.S(14));
                int chipH = Theme.S(20);
                var chip = new Rectangle(xs[4], row.Y + (_rowH - chipH) / 2, Math.Max(Theme.S(20), chipW), chipH);
                Color chipBg = Theme.P.ChipBg;
                Color chipFg = Theme.P.Sub;
                if (source.StartsWith("自动化", StringComparison.Ordinal)) { chipBg = Theme.P.AccentSoft; chipFg = Theme.P.Accent; }
                else if (source.StartsWith("手动", StringComparison.Ordinal)) { chipBg = Theme.ColorOfName("均衡"); chipFg = Color.White; }
                else if (source.StartsWith("外部", StringComparison.Ordinal)) { chipBg = Theme.P.ChipBg; chipFg = Theme.P.Muted; }
                Draw.FillRound(g, chip, Theme.S(6), chipBg);
                Draw.Text(g, source, Theme.FTiny, chipFg, chip, Draw.Center);
            }

            if (maxScroll > 0) DrawScroll(g, inner, top, visible, maxScroll);
        }

        private void DrawScroll(Graphics g, Rectangle inner, int top, int visible, int maxScroll)
        {
            int width = Theme.S(5);
            var track = new Rectangle(inner.Right - width - Theme.S(1), top, width, Math.Max(10, inner.Bottom - top));
            Draw.FillRound(g, track, width / 2, Theme.P.Track);
            int total = _rows.Count;
            int thumbH = Math.Max(Theme.S(24), (int)(track.Height * (double)visible / total));
            int maxThumb = track.Height - thumbH;
            int thumbY = track.Y + (maxScroll == 0 ? 0 : (int)(maxThumb * (double)_scroll / maxScroll));
            var thumb = new Rectangle(track.X, thumbY, width, thumbH);
            Draw.FillRound(g, thumb, width / 2, Theme.P.Muted);
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            int visible = VisibleRows();
            int maxScroll = Math.Max(0, _rows.Count - visible);
            int delta = e.Delta > 0 ? -3 : 3;
            _scroll = Clamp(_scroll + delta, 0, maxScroll);
            Invalidate();
            base.OnMouseWheel(e);
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            int headerH = Theme.S(28);
            int rowH = Theme.S(38);
            int visible = Math.Max(1, (_body.Height - headerH) / rowH);
            int index = -1;
            if (e.Y >= _body.Y + headerH + Theme.S(4))
            {
                int slot = (e.Y - (_body.Y + headerH + Theme.S(4))) / rowH;
                if (slot >= 0 && slot < visible) index = _scroll + slot;
            }
            if (index != _hover)
            {
                _hover = index;
                Invalidate();
            }
            base.OnMouseMove(e);
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            if (_hover != -1)
            {
                _hover = -1;
                Invalidate();
            }
            base.OnMouseLeave(e);
        }
    }

    internal sealed class RulesView : ContentSurface
    {
        public event Action<string, bool> ToggleRequested;
        public event Action<string, string> RunRequested;

        private List<RuleInfo> _rules = new List<RuleInfo>();
        private int _hover = -1;
        private bool _hoverSwitch;
        private int _scroll;
        private Rectangle _body;

        public void SetRules(List<RuleInfo> rules)
        {
            _rules = rules ?? new List<RuleInfo>();
            int rowH = Theme.S(58);
            int visible = Math.Max(1, (_body.Height - Theme.S(8)) / rowH);
            int maxScroll = Math.Max(0, _rules.Count - visible);
            if (_scroll > maxScroll) _scroll = maxScroll;
            if (_scroll < 0) _scroll = 0;
            Invalidate();
        }

        protected override void OnPaintBody(Graphics g, Rectangle inner)
        {
            _body = inner;
            int rowH = Theme.S(58);
            int top = inner.Y;
            int visible = Math.Max(1, (inner.Bottom - top) / rowH);
            int maxScroll = Math.Max(0, _rules.Count - visible);
            if (_scroll > maxScroll) _scroll = maxScroll;
            if (_scroll < 0) _scroll = 0;

            if (_rules.Count == 0)
            {
                Draw.Text(g, "还没有规则。用命令行或「编辑 rules.json」添加。", Theme.FSmall, Theme.P.Muted,
                    new Rectangle(inner.X, inner.Y, inner.Width, Math.Max(10, inner.Height)), Draw.Center);
                return;
            }

            for (int i = 0; i < visible; i++)
            {
                int index = _scroll + i;
                if (index >= _rules.Count) break;
                RuleInfo rule = _rules[index];
                var row = new Rectangle(inner.X - Theme.S(6), top + i * rowH, inner.Width + Theme.S(12), rowH);
                if (index == _hover) Draw.FillRound(g, row, Theme.S(8), Theme.P.RowHover);

                Color nameColor = rule.Enabled ? Theme.P.Text : Theme.P.Muted;
                Color subColor = rule.Enabled ? Theme.P.Sub : Theme.P.Muted;
                int textX = row.X + Theme.S(10);
                int textW = Math.Max(20, row.Width - Theme.S(90));
                Draw.Text(g, rule.Name, Theme.FBody, nameColor,
                    new Rectangle(textX, row.Y + Theme.S(8), textW, Theme.S(20)), Draw.LeftCenterEllipsis);
                string sub = Rules.TriggerText(rule.Trigger) + " · " + rule.ActionsText;
                Draw.Text(g, sub, Theme.FTiny, subColor,
                    new Rectangle(textX, row.Y + Theme.S(30), textW, Theme.S(16)), Draw.LeftCenterEllipsis);

                int sw = Theme.S(40);
                int sh = Theme.S(22);
                var track = new Rectangle(row.Right - sw - Theme.S(12), row.Y + (rowH - sh) / 2, sw, sh);
                bool hoverSwitch = index == _hover && _hoverSwitch;
                Draw.Switch(g, track, rule.Enabled, hoverSwitch);
            }

            if (maxScroll > 0)
            {
                int width = Theme.S(5);
                var track = new Rectangle(inner.Right - width, top, width, Math.Max(10, inner.Bottom - top));
                Draw.FillRound(g, track, width / 2, Theme.P.Track);
                int thumbH = Math.Max(Theme.S(24), (int)(track.Height * (double)visible / _rules.Count));
                int thumbY = track.Y + (int)((track.Height - thumbH) * (double)_scroll / maxScroll);
                Draw.FillRound(g, new Rectangle(track.X, thumbY, width, thumbH), width / 2, Theme.P.Muted);
            }
        }

        private int RowAt(Point p)
        {
            int rowH = Theme.S(58);
            int top = _body.Y;
            int visible = Math.Max(1, (_body.Height) / rowH);
            if (p.Y < top) return -1;
            int slot = (p.Y - top) / rowH;
            if (slot < 0 || slot >= visible) return -1;
            int index = _scroll + slot;
            return index < _rules.Count ? index : -1;
        }

        private Rectangle SwitchRect(int index)
        {
            int rowH = Theme.S(58);
            int top = _body.Y + (index - _scroll) * rowH;
            int sw = Theme.S(40);
            int sh = Theme.S(22);
            return new Rectangle(_body.Right - sw - Theme.S(12), top + (rowH - sh) / 2, sw, sh);
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            int index = RowAt(e.Location);
            bool overSwitch = index >= 0 && SwitchRect(index).Contains(e.Location);
            if (index != _hover || overSwitch != _hoverSwitch)
            {
                _hover = index;
                _hoverSwitch = overSwitch;
                Cursor = overSwitch ? Cursors.Hand : (index >= 0 ? Cursors.Default : Cursors.Default);
                Invalidate();
            }
            base.OnMouseMove(e);
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            if (_hover != -1 || _hoverSwitch)
            {
                _hover = -1;
                _hoverSwitch = false;
                Cursor = Cursors.Default;
                Invalidate();
            }
            base.OnMouseLeave(e);
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            int index = RowAt(e.Location);
            if (index >= 0 && SwitchRect(index).Contains(e.Location))
            {
                Action<string, bool> handler = ToggleRequested;
                if (handler != null) handler(_rules[index].Id, !_rules[index].Enabled);
            }
            base.OnMouseDown(e);
        }

        protected override void OnMouseDoubleClick(MouseEventArgs e)
        {
            int index = RowAt(e.Location);
            if (index >= 0)
            {
                Action<string, string> handler = RunRequested;
                if (handler != null) handler(_rules[index].Id, _rules[index].Name);
            }
            base.OnMouseDoubleClick(e);
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            int rowH = Theme.S(58);
            int visible = Math.Max(1, _body.Height / rowH);
            int maxScroll = Math.Max(0, _rules.Count - visible);
            _scroll = Math.Max(0, Math.Min(maxScroll, _scroll + (e.Delta > 0 ? -2 : 2)));
            Invalidate();
            base.OnMouseWheel(e);
        }
    }

    internal sealed class LogView : ContentSurface
    {
        private string[] _lines = new string[0];
        private int _scroll;
        private bool _stick = true;

        public void SetLines(string[] lines)
        {
            _lines = lines ?? new string[0];
            int visible = VisibleLines();
            int maxScroll = Math.Max(0, _lines.Length - visible);
            if (_stick) _scroll = maxScroll;
            if (_scroll > maxScroll) _scroll = maxScroll;
            if (_scroll < 0) _scroll = 0;
            Invalidate();
        }

        private int VisibleLines()
        {
            int lineH = Theme.S(16);
            int h = Math.Max(1, Height - Theme.S(24));
            return Math.Max(1, h / lineH);
        }

        protected override void OnPaintBody(Graphics g, Rectangle inner)
        {
            if (_lines.Length == 0)
            {
                Draw.Text(g, "（暂无日志）", Theme.FSmall, Theme.P.Muted, inner, Draw.Center);
                return;
            }
            int lineH = Theme.S(16);
            int visible = Math.Max(1, inner.Height / lineH);
            int maxScroll = Math.Max(0, _lines.Length - visible);
            if (_scroll > maxScroll) _scroll = maxScroll;
            if (_scroll < 0) _scroll = 0;

            for (int i = 0; i < visible; i++)
            {
                int index = _scroll + i;
                if (index >= _lines.Length) break;
                Draw.Text(g, _lines[index], Theme.FMono, Theme.P.Sub,
                    new Rectangle(inner.X, inner.Y + i * lineH, inner.Width - Theme.S(8), lineH), Draw.LeftCenterEllipsis);
            }

            if (maxScroll > 0)
            {
                int width = Theme.S(5);
                var track = new Rectangle(inner.Right - width, inner.Y, width, inner.Height);
                Draw.FillRound(g, track, width / 2, Theme.P.Track);
                int thumbH = Math.Max(Theme.S(24), (int)(track.Height * (double)visible / _lines.Length));
                int thumbY = track.Y + (int)((track.Height - thumbH) * (double)_scroll / maxScroll);
                Draw.FillRound(g, new Rectangle(track.X, thumbY, width, thumbH), width / 2, Theme.P.Muted);
            }
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            int visible = VisibleLines();
            int maxScroll = Math.Max(0, _lines.Length - visible);
            _scroll = Math.Max(0, Math.Min(maxScroll, _scroll + (e.Delta > 0 ? -3 : 3)));
            _stick = _scroll >= maxScroll;
            Invalidate();
            base.OnMouseWheel(e);
        }
    }
}
