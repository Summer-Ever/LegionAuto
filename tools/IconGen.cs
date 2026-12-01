using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;

namespace IconGen
{
    internal static class Program
    {
        private static void Main(string[] args)
        {
            string outPath = args.Length > 0 ? args[0] : "app.ico";
            int[] sizes = { 16, 20, 24, 32, 40, 48, 64, 96, 128, 256 };
            WriteIco(outPath, sizes);
            Console.WriteLine("wrote " + outPath);
        }

        private static void WriteIco(string path, int[] sizes)
        {
            var datas = new List<byte[]>();
            foreach (int s in sizes)
            {
                using (Bitmap bmp = Draw(s))
                    datas.Add(ToDib(bmp));
            }
            using (var ms = new MemoryStream())
            using (var w = new BinaryWriter(ms))
            {
                w.Write((ushort)0);
                w.Write((ushort)1);
                w.Write((ushort)sizes.Length);
                int offset = 6 + 16 * sizes.Length;
                for (int i = 0; i < sizes.Length; i++)
                {
                    int s = sizes[i];
                    w.Write((byte)(s >= 256 ? 0 : s));
                    w.Write((byte)(s >= 256 ? 0 : s));
                    w.Write((byte)0);
                    w.Write((byte)0);
                    w.Write((ushort)1);
                    w.Write((ushort)32);
                    w.Write((uint)datas[i].Length);
                    w.Write((uint)offset);
                    offset += datas[i].Length;
                }
                foreach (byte[] d in datas) w.Write(d);
                File.WriteAllBytes(path, ms.ToArray());
            }
        }

        private static Bitmap Draw(int size)
        {
            var bmp = new Bitmap(size, size, PixelFormat.Format32bppArgb);
            using (Graphics g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                g.Clear(Color.Transparent);
                g.ScaleTransform(size / 256f, size / 256f);

                using (var bg = RoundRect(8, 8, 240, 240, 54))
                using (var lg = new LinearGradientBrush(new RectangleF(8, 8, 240, 240),
                    Color.FromArgb(255, 32, 42, 96), Color.FromArgb(255, 9, 12, 32), 50f))
                {
                    g.FillPath(lg, bg);
                }

                using (var glow = new PathGradientBrush(RoundRect(8, 8, 240, 240, 54)))
                {
                    glow.CenterColor = Color.FromArgb(60, 93, 228, 255);
                    glow.SurroundColors = new[] { Color.FromArgb(0, 93, 228, 255) };
                    glow.CenterPoint = new PointF(120, 150);
                    g.FillPath(glow, RoundRect(8, 8, 240, 240, 54));
                }

                using (var rim = new Pen(Color.FromArgb(70, 150, 190, 255), 2.5f))
                    g.DrawPath(rim, RoundRect(9, 9, 238, 238, 53));

                using (var screenOuter = RoundRect(74, 58, 148, 100, 12))
                using (var screenPen = new Pen(Color.FromArgb(255, 93, 228, 255), 7f))
                {
                    screenPen.LineJoin = LineJoin.Round;
                    g.DrawPath(screenPen, screenOuter);
                }
                using (var screenFill = new SolidBrush(Color.FromArgb(255, 10, 18, 38)))
                    g.FillPath(screenFill, RoundRect(82, 66, 132, 84, 6));

                using (var codePen = new Pen(Color.FromArgb(255, 120, 240, 255), 6f))
                {
                    codePen.StartCap = LineCap.Round;
                    codePen.EndCap = LineCap.Round;
                    g.DrawLine(codePen, 102, 88, 132, 88);
                    g.DrawLine(codePen, 102, 104, 158, 104);
                    g.DrawLine(codePen, 102, 120, 142, 120);
                }

                using (var basePath = new GraphicsPath())
                {
                    basePath.AddPolygon(new[]
                    {
                        new PointF(70, 158), new PointF(226, 158), new PointF(238, 178),
                        new PointF(58, 178),
                    });
                    using (var lg2 = new LinearGradientBrush(new RectangleF(58, 156, 180, 24),
                        Color.FromArgb(255, 70, 92, 168), Color.FromArgb(255, 34, 44, 92), 90f))
                        g.FillPath(lg2, basePath);
                }
                using (var keyGlow = new Pen(Color.FromArgb(255, 93, 228, 255), 4f))
                {
                    keyGlow.StartCap = LineCap.Round;
                    keyGlow.EndCap = LineCap.Round;
                    g.DrawLine(keyGlow, 84, 168, 212, 168);
                }

                PointF gearCenter = new PointF(192, 194);
                using (var gear = new GraphicsPath())
                {
                    const int teeth = 8;
                    float rOuter = 34, rInner = 24;
                    var pts = new List<PointF>();
                    for (int i = 0; i < teeth * 2; i++)
                    {
                        double ang = Math.PI * i / teeth - Math.PI / 2;
                        float r = (i % 2 == 0) ? rOuter : rInner;
                        pts.Add(new PointF(
                            gearCenter.X + (float)(Math.Cos(ang) * r),
                            gearCenter.Y + (float)(Math.Sin(ang) * r)));
                    }
                    gear.AddPolygon(pts.ToArray());
                    using (var gearBrush = new SolidBrush(Color.FromArgb(255, 167, 139, 250)))
                        g.FillPath(gearBrush, gear);
                }
                using (var gearRing = new Pen(Color.FromArgb(255, 22, 28, 64), 6f))
                    g.DrawEllipse(gearRing, gearCenter.X - 17, gearCenter.Y - 17, 34, 34);
                using (var hub = new SolidBrush(Color.FromArgb(255, 22, 28, 64)))
                    g.FillEllipse(hub, gearCenter.X - 8, gearCenter.Y - 8, 16, 16);

                if (size <= 24)
                {
                    using (var shine = new SolidBrush(Color.FromArgb(36, 255, 255, 255)))
                        g.FillEllipse(shine, 40, 40, 176, 90);
                }
            }
            return bmp;
        }

        private static byte[] ToDib(Bitmap bmp)
        {
            int w = bmp.Width, h = bmp.Height;
            BitmapData data = bmp.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
            int stride = data.Stride;
            byte[] raw = new byte[stride * h];
            Marshal.Copy(data.Scan0, raw, 0, raw.Length);
            bmp.UnlockBits(data);

            using (var ms = new MemoryStream())
            using (var bw = new BinaryWriter(ms))
            {
                bw.Write(40);
                bw.Write(w);
                bw.Write(h * 2);
                bw.Write((ushort)1);
                bw.Write((ushort)32);
                bw.Write(0);
                bw.Write(w * h * 4);
                bw.Write(0);
                bw.Write(0);
                bw.Write(0);
                bw.Write(0);
                for (int y = h - 1; y >= 0; y--) bw.Write(raw, y * stride, w * 4);
                int maskStride = ((w + 31) / 32) * 4;
                byte[] mask = new byte[maskStride * h];
                for (int y = 0; y < h; y++) bw.Write(mask, 0, maskStride);
                return ms.ToArray();
            }
        }

        private static GraphicsPath RoundRect(float x, float y, float w, float h, float r)
        {
            var p = new GraphicsPath();
            float d = r * 2;
            p.AddArc(x, y, d, d, 180, 90);
            p.AddArc(x + w - d, y, d, d, 270, 90);
            p.AddArc(x + w - d, y + h - d, d, d, 0, 90);
            p.AddArc(x, y + h - d, d, d, 90, 90);
            p.CloseFigure();
            return p;
        }
    }
}
