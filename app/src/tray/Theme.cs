using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using Microsoft.Win32;

namespace LegionAuto
{
    internal sealed class Palette
    {
        public Color Bg;
        public Color Card;
        public Color Border;
        public Color Text;
        public Color Sub;
        public Color Muted;
        public Color Accent;
        public Color AccentHover;
        public Color AccentSoft;
        public Color Green;
        public Color Orange;
        public Color Red;
        public Color Purple;
        public Color Track;
        public Color RowHover;
        public Color Zebra;
        public Color ChipBg;
        public Color Shadow;
        public Color White;
    }

    internal static class Theme
    {
        public static Palette P;
        public static bool IsDark;
        public static float Scale = 1f;

        public static Font FTitle;
        public static Font FHeading;
        public static Font FSub;
        public static Font FBody;
        public static Font FSmall;
        public static Font FTiny;
        public static Font FNumber;
        public static Font FMono;

        public static int S(int value)
        {
            return (int)Math.Round(value * Scale);
        }

        public static int S(float value)
        {
            return (int)Math.Round(value * Scale);
        }

        public static void Init()
        {
            using (var g = Graphics.FromHwnd(IntPtr.Zero))
            {
                Scale = g.DpiX / 96f;
                if (Scale < 1f) Scale = 1f;
            }

            string cjk = PickFont("Microsoft YaHei UI", "Microsoft YaHei", "Segoe UI");
            string mono = PickFont("Cascadia Mono", "Consolas", "Courier New");

            FTitle = new Font(cjk, 15f, FontStyle.Bold);
            FHeading = new Font(cjk, 12f, FontStyle.Bold);
            FSub = new Font(cjk, 9.5f);
            FBody = new Font(cjk, 9f);
            FSmall = new Font(cjk, 8.5f);
            FTiny = new Font(cjk, 8f);
            FNumber = new Font(cjk, 17f, FontStyle.Bold);
            FMono = new Font(mono, 8.5f);

            bool dark;
            string pref = LoadPreference();
            if (pref == "dark") dark = true;
            else if (pref == "light") dark = false;
            else dark = SystemUsesDark();
            Apply(dark);
        }

        public static void Toggle()
        {
            Apply(!IsDark);
            SavePreference(IsDark ? "dark" : "light");
        }

        public static void Apply(bool dark)
        {
            IsDark = dark;
            var p = new Palette();
            if (dark)
            {
                p.Bg = Color.FromArgb(17, 19, 24);
                p.Card = Color.FromArgb(27, 30, 37);
                p.Border = Color.FromArgb(45, 50, 62);
                p.Text = Color.FromArgb(234, 238, 246);
                p.Sub = Color.FromArgb(152, 162, 180);
                p.Muted = Color.FromArgb(105, 115, 133);
                p.Accent = Color.FromArgb(92, 138, 255);
                p.AccentHover = Color.FromArgb(116, 156, 255);
                p.AccentSoft = Color.FromArgb(33, 41, 60);
                p.Green = Color.FromArgb(66, 190, 136);
                p.Orange = Color.FromArgb(236, 166, 70);
                p.Red = Color.FromArgb(238, 108, 108);
                p.Purple = Color.FromArgb(167, 139, 250);
                p.Track = Color.FromArgb(40, 45, 56);
                p.RowHover = Color.FromArgb(37, 42, 52);
                p.Zebra = Color.FromArgb(31, 34, 42);
                p.ChipBg = Color.FromArgb(37, 41, 50);
                p.Shadow = Color.FromArgb(70, 0, 0, 0);
                p.White = Color.White;
            }
            else
            {
                p.Bg = Color.FromArgb(243, 246, 251);
                p.Card = Color.White;
                p.Border = Color.FromArgb(228, 233, 242);
                p.Text = Color.FromArgb(25, 32, 48);
                p.Sub = Color.FromArgb(108, 118, 138);
                p.Muted = Color.FromArgb(148, 158, 178);
                p.Accent = Color.FromArgb(47, 107, 255);
                p.AccentHover = Color.FromArgb(76, 126, 255);
                p.AccentSoft = Color.FromArgb(233, 240, 255);
                p.Green = Color.FromArgb(30, 158, 106);
                p.Orange = Color.FromArgb(224, 138, 20);
                p.Red = Color.FromArgb(220, 70, 70);
                p.Purple = Color.FromArgb(124, 58, 237);
                p.Track = Color.FromArgb(236, 240, 247);
                p.RowHover = Color.FromArgb(245, 248, 253);
                p.Zebra = Color.FromArgb(250, 251, 254);
                p.ChipBg = Color.FromArgb(240, 244, 250);
                p.Shadow = Color.FromArgb(16, 0, 0, 0);
                p.White = Color.White;
            }
            P = p;
        }

        public static Color ModeColor(int? raw)
        {
            if (raw == 1) return P.Accent;
            if (raw == 2) return P.Green;
            if (raw == 3) return P.Orange;
            if (raw == 4) return P.Purple;
            return P.Muted;
        }

        public static Color ColorOfName(string name)
        {
            if (string.IsNullOrEmpty(name)) return P.Muted;
            if (name.Contains("安静")) return P.Accent;
            if (name.Contains("均衡")) return P.Green;
            if (name.Contains("野兽")) return P.Orange;
            if (name.Contains("自定义") || name.Contains("超能")) return P.Purple;
            return P.Muted;
        }

        private static string PickFont(params string[] candidates)
        {
            try
            {
                var installed = new InstalledFontCollection();
                var families = installed.Families;
                foreach (string candidate in candidates)
                {
                    foreach (var family in families)
                    {
                        if (string.Equals(family.Name, candidate, StringComparison.OrdinalIgnoreCase)) return candidate;
                    }
                }
            }
            catch
            {
            }
            return "Segoe UI";
        }

        private static bool SystemUsesDark()
        {
            try
            {
                using (var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize"))
                {
                    if (key != null)
                    {
                        object value = key.GetValue("AppsUseLightTheme");
                        if (value is int) return (int)value == 0;
                    }
                }
            }
            catch
            {
            }
            return false;
        }

        private static string LoadPreference()
        {
            try
            {
                if (!File.Exists(AppInfo.ThemeFile)) return "auto";
                string text = File.ReadAllText(AppInfo.ThemeFile);
                if (text.IndexOf("\"dark\"", StringComparison.Ordinal) >= 0) return "dark";
                if (text.IndexOf("\"light\"", StringComparison.Ordinal) >= 0) return "light";
            }
            catch
            {
            }
            return "auto";
        }

        private static void SavePreference(string mode)
        {
            try
            {
                Directory.CreateDirectory(AppInfo.DataDir);
                File.WriteAllText(AppInfo.ThemeFile, "{\r\n  \"mode\": \"" + mode + "\"\r\n}\r\n");
            }
            catch
            {
            }
        }

        [DllImport("dwmapi.dll")]
        private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);

        public static void ApplyTitleBar(Form form)
        {
            try
            {
                IntPtr handle = form.Handle;
                int dark = IsDark ? 1 : 0;
                DwmSetWindowAttribute(handle, 20, ref dark, 4);
                int caption = ColorRef(P.Card);
                DwmSetWindowAttribute(handle, 35, ref caption, 4);
                int text = ColorRef(P.Text);
                DwmSetWindowAttribute(handle, 36, ref text, 4);
            }
            catch
            {
            }
        }

        private static int ColorRef(Color c)
        {
            return c.R | (c.G << 8) | (c.B << 16);
        }
    }

    internal static class Draw
    {
        public const TextFormatFlags LeftCenter =
            TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine |
            TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix;

        public const TextFormatFlags LeftCenterEllipsis = LeftCenter | TextFormatFlags.EndEllipsis;

        public const TextFormatFlags RightCenter =
            TextFormatFlags.Right | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine |
            TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix;

        public const TextFormatFlags Center =
            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine |
            TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix;

        public static GraphicsPath Round(Rectangle rect, int radius)
        {
            var path = new GraphicsPath();
            int w = Math.Max(1, rect.Width);
            int h = Math.Max(1, rect.Height);
            int r = Math.Max(0, Math.Min(radius, Math.Min(w, h) / 2));
            if (r <= 0)
            {
                path.AddRectangle(new Rectangle(rect.X, rect.Y, w, h));
                return path;
            }
            int d = r * 2;
            path.AddArc(rect.X, rect.Y, d, d, 180, 90);
            path.AddArc(rect.X + w - d, rect.Y, d, d, 270, 90);
            path.AddArc(rect.X + w - d, rect.Y + h - d, d, d, 0, 90);
            path.AddArc(rect.X, rect.Y + h - d, d, d, 90, 90);
            path.CloseFigure();
            return path;
        }

        public static void FillRound(Graphics g, Rectangle rect, int radius, Color color)
        {
            using (var path = Round(rect, radius))
            using (var brush = new SolidBrush(color))
            {
                g.FillPath(brush, path);
            }
        }

        public static void StrokeRound(Graphics g, Rectangle rect, int radius, Color color)
        {
            using (var path = Round(rect, radius))
            using (var pen = new Pen(color))
            {
                g.DrawPath(pen, path);
            }
        }

        public static void Text(Graphics g, string text, Font font, Color color, Rectangle rect, TextFormatFlags flags)
        {
            TextRenderer.DrawText(g, text ?? "", font, rect, color, flags);
        }

        public static void TextRight(Graphics g, string text, Font font, Color color, Rectangle rect)
        {
            TextRenderer.DrawText(g, text ?? "", font, rect, color, RightCenter | TextFormatFlags.EndEllipsis);
        }

        public static void Switch(Graphics g, Rectangle track, bool on, bool hover)
        {
            int radius = track.Height / 2;
            Color bg = on ? Theme.P.Accent : (hover ? Theme.P.Muted : Theme.P.Track);
            if (!on && !hover) bg = Theme.P.Track;
            FillRound(g, track, radius, bg);
            int knob = track.Height - Theme.S(6);
            int x = on ? track.Right - knob - Theme.S(3) : track.Left + Theme.S(3);
            var knobRect = new Rectangle(x, track.Top + Theme.S(3), knob, knob);
            using (var brush = new SolidBrush(on ? Color.White : (Theme.IsDark ? Theme.P.Sub : Theme.P.Muted)))
            {
                g.FillEllipse(brush, knobRect);
            }
        }

        public static Color Mix(Color a, Color b, double t)
        {
            if (t < 0) t = 0;
            if (t > 1) t = 1;
            return Color.FromArgb(
                (int)(a.R + (b.R - a.R) * t),
                (int)(a.G + (b.G - a.G) * t),
                (int)(a.B + (b.B - a.B) * t));
        }
    }
}
