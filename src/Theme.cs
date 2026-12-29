using System;
using System.Drawing;
using System.Drawing.Drawing2D;

namespace AutoShutdown
{
    /// <summary>Bảng màu, font và hàm vẽ dùng chung (theo bản thiết kế đã duyệt).</summary>
    internal static class Theme
    {
        public static readonly Color Bar = Hex("#0B0F14");
        public static readonly Color Bg = Hex("#0F1419");
        public static readonly Color Card = Hex("#161C23");
        public static readonly Color Line = Hex("#1E2630");
        public static readonly Color Line2 = Hex("#2A3440");
        public static readonly Color Track = Hex("#222B35");
        public static readonly Color Text = Hex("#E6EDF3");
        public static readonly Color Text2 = Hex("#C5D0DA");
        public static readonly Color Muted = Hex("#8B98A5");
        public static readonly Color Accent = Hex("#3DDC97");
        public static readonly Color OnAccent = Hex("#0B0F14");
        public static readonly Color Amber = Hex("#F5A524");
        public static readonly Color AmberText = Hex("#F5C26B");
        public static readonly Color AmberBg = Blend(Hex("#F5A524"), Hex("#0F1419"), 0.08f);
        public static readonly Color AmberLine = Blend(Hex("#F5A524"), Hex("#0F1419"), 0.30f);
        public static readonly Color AmberBtn = Blend(Hex("#F5A524"), Hex("#0F1419"), 0.16f);
        public static readonly Color Danger = Hex("#FF9B8F");

        public static Font F(float px) { return new Font("Segoe UI", px, FontStyle.Regular, GraphicsUnit.Pixel); }
        public static Font Semi(float px) { return new Font("Segoe UI Semibold", px, FontStyle.Regular, GraphicsUnit.Pixel); }
        public static Font Bold(float px) { return new Font("Segoe UI", px, FontStyle.Bold, GraphicsUnit.Pixel); }

        public static Color Hex(string h)
        {
            return Color.FromArgb(Convert.ToInt32(h.Substring(1, 2), 16),
                Convert.ToInt32(h.Substring(3, 2), 16), Convert.ToInt32(h.Substring(5, 2), 16));
        }

        /// <summary>Trộn màu a lên nền b với độ phủ t (giả lập rgba trên nền đặc).</summary>
        public static Color Blend(Color a, Color b, float t)
        {
            return Color.FromArgb((int)(b.R + (a.R - b.R) * t), (int)(b.G + (a.G - b.G) * t), (int)(b.B + (a.B - b.B) * t));
        }

        public static Color Lighten(Color c, float t) { return Blend(Color.White, c, t); }

        public static GraphicsPath Round(RectangleF r, float rad)
        {
            GraphicsPath p = new GraphicsPath();
            float d = Math.Min(rad * 2, Math.Min(r.Width, r.Height));
            if (d <= 0.5f) { p.AddRectangle(r); return p; }
            p.AddArc(r.X, r.Y, d, d, 180, 90);
            p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            p.CloseFigure();
            return p;
        }

        public static void FillRound(Graphics g, Color fill, Color border, RectangleF r, float rad)
        {
            r = new RectangleF(r.X + 0.5f, r.Y + 0.5f, r.Width - 1, r.Height - 1);
            using (GraphicsPath p = Round(r, rad))
            {
                if (fill != Color.Empty && fill.A > 0) using (SolidBrush b = new SolidBrush(fill)) g.FillPath(b, p);
                if (border != Color.Empty && border.A > 0) using (Pen pen = new Pen(border)) g.DrawPath(pen, p);
            }
        }

        /// <summary>Vẽ icon nét (hệ toạ độ 24x24) vào hình chữ nhật r.</summary>
        public static void Icon(Graphics g, string kind, RectangleF r, Color c)
        {
            GraphicsState st = g.Save();
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TranslateTransform(r.X, r.Y);
            g.ScaleTransform(r.Width / 24f, r.Height / 24f);
            using (Pen p = new Pen(c, 2.1f))
            {
                p.StartCap = p.EndCap = LineCap.Round;
                p.LineJoin = LineJoin.Round;
                switch (kind)
                {
                    case "clock":
                        g.DrawEllipse(p, 4, 5, 16, 16);
                        g.DrawLines(p, new[] { new PointF(12, 9), new PointF(12, 13), new PointF(14.5f, 15) });
                        g.DrawLine(p, 9, 2, 15, 2);
                        break;
                    case "pause":
                        g.DrawLine(p, 8, 5, 8, 19);
                        g.DrawLine(p, 16, 5, 16, 19);
                        break;
                    case "play":
                        g.DrawPolygon(p, new[] { new PointF(8, 5), new PointF(19, 12), new PointF(8, 19) });
                        break;
                    case "power":
                        g.DrawArc(p, 5.5f, 5.5f, 13, 13, -50, 280);
                        g.DrawLine(p, 12, 3, 12, 11);
                        break;
                    case "right":
                        g.DrawLines(p, new[] { new PointF(9, 6), new PointF(15, 12), new PointF(9, 18) });
                        break;
                    case "left":
                        g.DrawLines(p, new[] { new PointF(15, 6), new PointF(9, 12), new PointF(15, 18) });
                        break;
                    case "up":
                        g.DrawLines(p, new[] { new PointF(6, 15), new PointF(12, 9), new PointF(18, 15) });
                        break;
                    case "down":
                        g.DrawLines(p, new[] { new PointF(6, 9), new PointF(12, 15), new PointF(18, 9) });
                        break;
                    case "check":
                        g.DrawLines(p, new[] { new PointF(5, 12), new PointF(10, 17), new PointF(19, 7) });
                        break;
                    case "bell":
                        g.DrawLines(p, new[] { new PointF(6, 16), new PointF(6, 10) });
                        g.DrawArc(p, 6, 4, 12, 12, 180, 180);
                        g.DrawLines(p, new[] { new PointF(18, 10), new PointF(18, 16), new PointF(20, 18), new PointF(4, 18), new PointF(6, 16) });
                        g.DrawArc(p, 10, 18, 4, 4, 0, 180);
                        break;
                    case "list":
                        g.DrawLine(p, 8, 7, 19, 7); g.DrawLine(p, 8, 12, 19, 12); g.DrawLine(p, 8, 17, 19, 17);
                        g.DrawLine(p, 4.5f, 7, 4.6f, 7); g.DrawLine(p, 4.5f, 12, 4.6f, 12); g.DrawLine(p, 4.5f, 17, 4.6f, 17);
                        break;
                    case "window":
                        g.DrawRectangle(p, 4, 5, 16, 14);
                        g.DrawLine(p, 4, 9, 20, 9);
                        break;
                    case "monitor":
                        g.DrawRectangle(p, 3, 4, 18, 12);
                        g.DrawLine(p, 12, 16, 12, 20);
                        g.DrawLine(p, 8, 20, 16, 20);
                        break;
                    case "bolt":
                        g.DrawPolygon(p, new[] { new PointF(13, 3), new PointF(5, 14), new PointF(11, 14), new PointF(10, 21), new PointF(18, 10), new PointF(12, 10) });
                        break;
                    case "close":
                        g.DrawLine(p, 6, 6, 18, 18); g.DrawLine(p, 18, 6, 6, 18);
                        break;
                }
            }
            g.Restore(st);
        }

        public static Icon MakeAppIcon(Color color)
        {
            Bitmap bmp = new Bitmap(32, 32);
            using (Graphics g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                using (SolidBrush b = new SolidBrush(color)) g.FillEllipse(b, 1, 1, 30, 30);
                using (Pen p = new Pen(Bg, 3.2f))
                {
                    p.StartCap = p.EndCap = LineCap.Round;
                    g.DrawArc(p, 9, 9.5f, 14, 14, -55, 290);
                    g.DrawLine(p, 16, 7, 16, 15);
                }
            }
            return System.Drawing.Icon.FromHandle(bmp.GetHicon());
        }
    }
}
