using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace LegionAuto
{
    internal sealed class SettingsView : ContentSurface
    {
        public event Action<bool> TrayToggleRequested;
        public event Action<bool> SamplerToggleRequested;
        public event Action<int> RetentionRequested;
        public event Action<int> LogLinesRequested;
        public event Action CleanupRequested;
        public event Action OpenDataRequested;
        public event Action OpenCrashRequested;
        public event Action CalibrateRequested;

        private enum Hot
        {
            None, TraySwitch, SamplerSwitch,
            Ret30, Ret90, Ret180, Ret0,
            Cleanup, Lines200, Lines400, Lines800,
            OpenData, OpenCrash, Calibrate,
        }

        private static readonly int[] RetentionValues = { 30, 90, 180, 0 };
        private static readonly string[] RetentionLabels = { "30 天", "90 天", "180 天", "永久" };
        private static readonly Hot[] RetentionHots = { Hot.Ret30, Hot.Ret90, Hot.Ret180, Hot.Ret0 };

        private static readonly int[] LineValues = { 200, 400, 800 };
        private static readonly Hot[] LineHots = { Hot.Lines200, Hot.Lines400, Hot.Lines800 };

        private bool _trayKnown = true;
        private bool _trayExists;
        private bool _trayOn;
        private bool _samplerKnown = true;
        private bool _samplerExists;
        private bool _samplerOn;
        private bool _samplerRunning;
        private int _retention = 180;
        private int _logLines = 400;

        private Hot _hot = Hot.None;
        private readonly Dictionary<Hot, Rectangle> _hits = new Dictionary<Hot, Rectangle>();

        private const TextFormatFlags WrapFlags =
            TextFormatFlags.Left | TextFormatFlags.Top | TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix;

        public void SetState(bool trayKnown, bool trayExists, bool trayOn,
            bool samplerKnown, bool samplerExists, bool samplerOn,
            bool samplerRunning, int retention, int logLines)
        {
            _trayKnown = trayKnown;
            _trayExists = trayExists;
            _trayOn = trayOn;
            _samplerKnown = samplerKnown;
            _samplerExists = samplerExists;
            _samplerOn = samplerOn;
            _samplerRunning = samplerRunning;
            _retention = retention;
            _logLines = logLines;
            Invalidate();
        }

        protected override void OnPaintBody(Graphics g, Rectangle inner)
        {
            _hits.Clear();
            int gap = Theme.S(30);
            int leftW = (inner.Width - gap) * 52 / 100;
            var left = new Rectangle(inner.X, inner.Y, leftW, inner.Height);
            var right = new Rectangle(inner.X + leftW + gap, inner.Y, inner.Width - leftW - gap, inner.Height);
            PaintStartup(g, left);
            PaintLogs(g, right);
        }

        private void PaintStartup(Graphics g, Rectangle area)
        {
            int x = area.X;
            int w = area.Width;
            int y = area.Y;

            Section(g, "启动与后台", x, y);
            y += Theme.S(28);

            string traySub;
            if (!_trayKnown) traySub = "无法读取任务状态 · 需要管理员权限";
            else if (!_trayExists) traySub = "计划任务未注册 · 重新安装后可用";
            else if (_trayOn) traySub = "登录时自动启动托盘控制面板";
            else traySub = "已关闭，登录后需手动打开";
            SwitchRow(g, x, y, w, "开机自启托盘", traySub, _trayOn, _trayKnown && _trayExists, Hot.TraySwitch);
            y += Theme.S(54);

            string samplerSub;
            if (!_samplerKnown) samplerSub = "无法读取任务状态 · 需要管理员权限";
            else if (!_samplerExists) samplerSub = "计划任务未注册 · 重新安装后可用";
            else if (!_samplerOn) samplerSub = "已停用 · 不会自动采样";
            else if (_samplerRunning) samplerSub = "已启用 · 正在采样，仅在变化时写盘";
            else samplerSub = "已启用 · 当前未运行（等待重启）";
            SwitchRow(g, x, y, w, "性能模式记录器", samplerSub,
                _samplerOn, _samplerKnown && _samplerExists, Hot.SamplerSwitch);
            y += Theme.S(52);

            Section(g, "历史数据", x, y);
            y += Theme.S(28);
            Draw.Text(g, "保留最近", Theme.FSmall, Theme.P.Sub,
                new Rectangle(x, y, Theme.S(64), Theme.S(24)), Draw.LeftCenter);

            int chipW = Theme.S(58);
            int chipH = Theme.S(24);
            int cx = x + Theme.S(70);
            for (int i = 0; i < RetentionValues.Length; i++)
            {
                var rect = new Rectangle(cx, y, chipW, chipH);
                DrawChip(g, rect, RetentionLabels[i], RetentionHots[i], _retention == RetentionValues[i]);
                cx += chipW + Theme.S(6);
            }
            y += chipH + Theme.S(14);

            bool canClean = _retention > 0;
            DrawButton(g, new Rectangle(x, y, Theme.S(132), Theme.S(30)),
                "立即清理旧数据", Hot.Cleanup, canClean);
            Draw.Text(g, canClean ? "删除早于保留期的 CSV 文件" : "保留策略为永久，不会自动删除",
                Theme.FTiny, Theme.P.Muted,
                new Rectangle(x + Theme.S(144), y + Theme.S(2), Math.Max(20, w - Theme.S(144)), Theme.S(26)),
                Draw.LeftCenter);
        }

        private void PaintLogs(Graphics g, Rectangle area)
        {
            int x = area.X;
            int w = area.Width;
            int y = area.Y;

            Section(g, "日志显示", x, y);
            y += Theme.S(28);
            Draw.Text(g, "日志页行数", Theme.FSmall, Theme.P.Sub,
                new Rectangle(x, y, Theme.S(76), Theme.S(24)), Draw.LeftCenter);
            int chipW = Theme.S(56);
            int chipH = Theme.S(24);
            int cx = x + Theme.S(82);
            for (int i = 0; i < LineValues.Length; i++)
            {
                var rect = new Rectangle(cx, y, chipW, chipH);
                DrawChip(g, rect, LineValues[i].ToString(), LineHots[i], _logLines == LineValues[i]);
                cx += chipW + Theme.S(6);
            }
            y += chipH + Theme.S(8);
            Draw.Text(g, "只读取日志末尾若干行并仅绘制可见区域；日志超过 1 MB 自动轮转。",
                Theme.FTiny, Theme.P.Muted,
                new Rectangle(x, y, w, Theme.S(30)), WrapFlags);
            y += Theme.S(38);

            Section(g, "维护与诊断", x, y);
            y += Theme.S(28);
            int bw = (w - Theme.S(12)) / 3;
            DrawButton(g, new Rectangle(x, y, bw, Theme.S(30)), "数据目录", Hot.OpenData, true);
            DrawButton(g, new Rectangle(x + bw + Theme.S(6), y, bw, Theme.S(30)), "崩溃日志", Hot.OpenCrash, true);
            DrawButton(g, new Rectangle(x + (bw + Theme.S(6)) * 2, y, bw, Theme.S(30)), "校准模式", Hot.Calibrate, true);
            y += Theme.S(38);
            Draw.Text(g, "崩溃后由计划任务自动重启（最多 3 次）",
                Theme.FTiny, Theme.P.Muted,
                new Rectangle(x, y, w, Theme.S(16)), Draw.LeftCenterEllipsis);
            Draw.Text(g, "异常详情写入 logs\\crash.log",
                Theme.FTiny, Theme.P.Muted,
                new Rectangle(x, y + Theme.S(16), w, Theme.S(16)), Draw.LeftCenterEllipsis);
        }

        private void Section(Graphics g, string text, int x, int y)
        {
            Draw.Text(g, text, Theme.FSub, Theme.P.Text,
                new Rectangle(x, y, Theme.S(240), Theme.S(22)), Draw.LeftCenter);
        }

        private Rectangle SwitchRow(Graphics g, int x, int y, int w, string title, string sub,
            bool on, bool enabled, Hot hot)
        {
            var row = new Rectangle(x, y, w, Theme.S(46));
            if (_hot == hot) Draw.FillRound(g, row, Theme.S(8), Theme.P.RowHover);
            Draw.Text(g, title, Theme.FBody, enabled ? Theme.P.Text : Theme.P.Muted,
                new Rectangle(x + Theme.S(8), y + Theme.S(3), w - Theme.S(72), Theme.S(20)), Draw.LeftCenter);
            Draw.Text(g, sub, Theme.FTiny, Theme.P.Muted,
                new Rectangle(x + Theme.S(8), y + Theme.S(23), w - Theme.S(72), Theme.S(18)), Draw.LeftCenterEllipsis);

            int sw = Theme.S(40);
            int sh = Theme.S(22);
            var track = new Rectangle(x + w - sw - Theme.S(8), y + (Theme.S(46) - sh) / 2, sw, sh);
            if (enabled) _hits[hot] = row;
            Draw.Switch(g, track, on, enabled && _hot == hot);
            return track;
        }

        private void DrawChip(Graphics g, Rectangle rect, string text, Hot hot, bool selected)
        {
            _hits[hot] = rect;
            bool hover = _hot == hot;
            Color fill = selected ? Theme.P.AccentSoft : (hover ? Theme.P.RowHover : Theme.P.ChipBg);
            Draw.FillRound(g, rect, Theme.S(12), fill);
            if (!selected)
            {
                var body = new Rectangle(rect.X, rect.Y, rect.Width - 1, rect.Height - 1);
                using (var path = Draw.Round(body, Theme.S(12)))
                using (var pen = new Pen(Theme.P.Border))
                {
                    g.DrawPath(pen, path);
                }
            }
            Draw.Text(g, text, Theme.FSmall, selected ? Theme.P.Accent : Theme.P.Sub, rect, Draw.Center);
        }

        private void DrawButton(Graphics g, Rectangle rect, string text, Hot hot, bool enabled)
        {
            if (enabled) _hits[hot] = rect;
            bool hover = enabled && _hot == hot;
            Color fill = hover ? Theme.P.RowHover : Theme.P.ChipBg;
            Draw.FillRound(g, rect, Theme.S(8), fill);
            var body = new Rectangle(rect.X, rect.Y, rect.Width - 1, rect.Height - 1);
            using (var path = Draw.Round(body, Theme.S(8)))
            using (var pen = new Pen(Theme.P.Border))
            {
                g.DrawPath(pen, path);
            }
            Draw.Text(g, text, Theme.FSmall, enabled ? Theme.P.Text : Theme.P.Muted, rect, Draw.Center);
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            Hot hot = HitTest(e.Location);
            if (hot != _hot)
            {
                _hot = hot;
                Cursor = hot == Hot.None ? Cursors.Default : Cursors.Hand;
                Invalidate();
            }
            base.OnMouseMove(e);
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            if (_hot != Hot.None)
            {
                _hot = Hot.None;
                Cursor = Cursors.Default;
                Invalidate();
            }
            base.OnMouseLeave(e);
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            Hot hot = HitTest(e.Location);
            if (hot != Hot.None) Fire(hot);
            base.OnMouseDown(e);
        }

        private Hot HitTest(Point point)
        {
            foreach (var pair in _hits)
            {
                if (pair.Value.Contains(point)) return pair.Key;
            }
            return Hot.None;
        }

        private void Fire(Hot hot)
        {
            switch (hot)
            {
                case Hot.TraySwitch:
                    Raise(TrayToggleRequested, !_trayOn);
                    break;
                case Hot.SamplerSwitch:
                    Raise(SamplerToggleRequested, !_samplerOn);
                    break;
                case Hot.Ret30: Raise(RetentionRequested, 30); break;
                case Hot.Ret90: Raise(RetentionRequested, 90); break;
                case Hot.Ret180: Raise(RetentionRequested, 180); break;
                case Hot.Ret0: Raise(RetentionRequested, 0); break;
                case Hot.Lines200: Raise(LogLinesRequested, 200); break;
                case Hot.Lines400: Raise(LogLinesRequested, 400); break;
                case Hot.Lines800: Raise(LogLinesRequested, 800); break;
                case Hot.Cleanup: Raise(CleanupRequested); break;
                case Hot.OpenData: Raise(OpenDataRequested); break;
                case Hot.OpenCrash: Raise(OpenCrashRequested); break;
                case Hot.Calibrate: Raise(CalibrateRequested); break;
            }
        }

        private static void Raise(Action handler)
        {
            if (handler != null) handler();
        }

        private static void Raise<T>(Action<T> handler, T value)
        {
            if (handler != null) handler(value);
        }
    }
}
