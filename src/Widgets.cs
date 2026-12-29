using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Windows.Forms;

namespace AutoShutdown
{
    /// <summary>Control tự vẽ. BackColor = màu nền phía sau (để bo góc đẹp).</summary>
    internal abstract class DarkControl : Control
    {
        protected bool Hover;
        protected bool Down;

        protected DarkControl()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                     ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            ForeColor = Theme.Text;
            BackColor = Theme.Bg;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(BackColor);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
            Draw(g);
        }

        protected abstract void Draw(Graphics g);

        protected override void OnMouseEnter(EventArgs e) { Hover = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { Hover = false; Down = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnMouseDown(MouseEventArgs e) { Down = true; Invalidate(); base.OnMouseDown(e); }
        protected override void OnMouseUp(MouseEventArgs e) { Down = false; Invalidate(); base.OnMouseUp(e); }

        protected static void CenterText(Graphics g, string s, Font f, Color c, RectangleF r)
        {
            using (StringFormat sf = new StringFormat())
            using (SolidBrush b = new SolidBrush(c))
            {
                sf.Alignment = StringAlignment.Center;
                sf.LineAlignment = StringAlignment.Center;
                sf.FormatFlags = StringFormatFlags.NoWrap;
                g.DrawString(s, f, b, r, sf);
            }
        }
    }

    // ------------------------------------------------------------------ nút bo góc
    internal sealed class RoundButton : DarkControl
    {
        public Color Fill = Color.Empty;
        public Color Border = Theme.Line2;
        public float Radius = 12;
        public string IconKind;
        public bool Underline;

        public RoundButton(string text)
        {
            Text = text;
            Font = Theme.Semi(14);
            Cursor = Cursors.Hand;
            TabStop = true;
        }

        protected override void Draw(Graphics g)
        {
            Color fill = Fill;
            if (Enabled && (Hover || Down))
            {
                Color baseC = fill == Color.Empty ? BackColor : fill;
                fill = Theme.Lighten(baseC, Down ? 0.12f : 0.06f);
            }
            RectangleF r = new RectangleF(0, 0, Width, Height);
            Theme.FillRound(g, fill, Border, r, Radius);

            Color fore = Enabled ? ForeColor : Theme.Blend(ForeColor, BackColor, 0.4f);
            Font f = Underline ? new Font(Font, FontStyle.Underline) : Font;
            SizeF ts = g.MeasureString(Text, f);
            float iconW = IconKind == null ? 0 : (string.IsNullOrEmpty(Text) ? 18 : 18 + 8);
            float x = (Width - (ts.Width + iconW)) / 2f;
            if (IconKind != null)
                Theme.Icon(g, IconKind, new RectangleF(x, (Height - 18) / 2f, 18, 18), fore);
            using (SolidBrush b = new SolidBrush(fore))
                g.DrawString(Text, f, b, x + iconW, (Height - ts.Height) / 2f);
            if (Underline) f.Dispose();
        }

        protected override void OnTextChanged(EventArgs e) { Invalidate(); base.OnTextChanged(e); }
        protected override void OnEnabledChanged(EventArgs e) { Cursor = Enabled ? Cursors.Hand : Cursors.Default; Invalidate(); base.OnEnabledChanged(e); }
    }

    // ------------------------------------------------------------------ công tắc
    internal sealed class ToggleSwitch : DarkControl
    {
        private bool on;
        public event EventHandler CheckedChanged;

        public ToggleSwitch()
        {
            Size = new Size(52, 30);
            Cursor = Cursors.Hand;
        }

        public bool Checked
        {
            get { return on; }
            set { if (on != value) { on = value; Invalidate(); } }
        }

        protected override void OnClick(EventArgs e)
        {
            on = !on;
            Invalidate();
            EventHandler h = CheckedChanged;
            if (h != null) h(this, EventArgs.Empty);
            base.OnClick(e);
        }

        protected override void Draw(Graphics g)
        {
            Color track = on ? Theme.Accent : Theme.Line2;
            if (Hover) track = Theme.Lighten(track, 0.08f);
            Theme.FillRound(g, track, Color.Empty, new RectangleF(0, 0, Width, Height), Height / 2f);
            float k = Height - 8;
            float x = on ? Width - 4 - k : 4;
            using (SolidBrush b = new SolidBrush(on ? Theme.Bg : Theme.Muted))
                g.FillEllipse(b, x, 4, k, k);
        }
    }

    // ------------------------------------------------------------------ vòng chỉnh giờ
    /// <summary>
    /// Kéo nút trên viền để chỉnh số phút. Một vòng là 60 phút như kim phút: qua đỉnh thì cộng / trừ một giờ.
    /// ValueChanged chạy khi thả chuột.
    /// </summary>
    internal sealed class TimeDial : DarkControl
    {
        public const int Min = 5, Max = 600, Snap = 5;
        private const float R = 98, Thick = 12;
        private int minutes;
        private double raw;            // vị trí con trỏ tính bằng phút, có thể vượt quá Min / Max
        private int startMinutes;
        public Color ArcColor = Theme.Accent;
        public Color BigColor = Theme.Text;
        public string TopText = "", BottomText = "";
        public Func<int, string> Format = delegate(int v) { return v.ToString(); };
        public event EventHandler ValueChanged;

        public TimeDial() { Size = new Size(228, 228); }

        public bool Dragging { get; private set; }

        /// <summary>Đang kéo thì bỏ qua giá trị gán từ ngoài.</summary>
        public int Minutes
        {
            get { return minutes; }
            set { if (!Dragging) minutes = value; }
        }

        private PointF At(double min, float radius)
        {
            double a = min / 60.0 * 2 * Math.PI;
            return new PointF((float)(Width / 2f + radius * Math.Sin(a)), (float)(Height / 2f - radius * Math.Cos(a)));
        }

        private bool OnRim(Point p)
        {
            double dx = p.X - Width / 2f, dy = p.Y - Height / 2f, d = Math.Sqrt(dx * dx + dy * dy);
            return d > R - 26 && d < R + 20;
        }

        private void MoveTo(Point p)
        {
            double at = Math.Atan2(p.X - Width / 2f, Height / 2f - p.Y) / (2 * Math.PI) * 60;
            double d = (at - raw) % 60;
            if (d < 0) d += 60;
            if (d > 30) d -= 60;
            raw += d;
            if (raw > Max + 60) raw -= 60;          // kéo quá đầu nhiều vòng thì lùi lại không phải quay hết
            if (raw < Min - 60) raw += 60;
            minutes = Math.Max(Min, Math.Min(Max, (int)Math.Round(raw / Snap) * Snap));
            Invalidate();
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left && OnRim(e.Location))
            {
                startMinutes = minutes;
                raw = minutes;
                Dragging = true;
                MoveTo(e.Location);
            }
            base.OnMouseDown(e);
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            if (Dragging) MoveTo(e.Location);
            else Cursor = OnRim(e.Location) ? Cursors.Hand : Cursors.Default;
            base.OnMouseMove(e);
        }

        protected override void OnMouseUp(MouseEventArgs e) { EndDrag(); base.OnMouseUp(e); }
        protected override void OnMouseCaptureChanged(EventArgs e) { if (!Capture) EndDrag(); base.OnMouseCaptureChanged(e); }

        private void EndDrag()
        {
            if (!Dragging) return;
            Dragging = false;
            EventHandler h = ValueChanged;
            if (minutes != startMinutes && h != null) h(this, EventArgs.Empty);
        }

        protected override void Draw(Graphics g)
        {
            RectangleF r = new RectangleF(Width / 2f - R, Height / 2f - R, R * 2, R * 2);
            // Từ một giờ trở lên thì cả vòng có nền màu đậm, để biết đã qua vòng đầu.
            using (Pen bg = new Pen(minutes >= 60 ? Theme.Blend(ArcColor, BackColor, 0.42f) : Theme.Line, Thick)) g.DrawEllipse(bg, r);
            for (int m = 0; m < 60; m += 5)
                using (Pen p = new Pen(m % 15 == 0 ? Theme.Muted : Theme.Line2, 2))
                    g.DrawLine(p, At(m, m % 15 == 0 ? 80 : 84), At(m, 87));
            if (minutes % 60 > 0)
                using (Pen p = new Pen(ArcColor, Thick))
                {
                    p.StartCap = p.EndCap = LineCap.Round;
                    g.DrawArc(p, r, -90, minutes % 60 * 6f);
                }
            PointF k = At(minutes, R);
            using (SolidBrush b = new SolidBrush(ArcColor)) g.FillEllipse(b, k.X - 15, k.Y - 15, 30, 30);
            using (SolidBrush b = new SolidBrush(Theme.Text)) g.FillEllipse(b, k.X - 11, k.Y - 11, 22, 22);

            using (Font fs = Theme.F(13))
            using (Font fb = Theme.Bold(28))
            {
                float cy = Height / 2f;
                CenterText(g, TopText, fs, Theme.Muted, new RectangleF(0, cy - 40, Width, 20));
                CenterText(g, Format(minutes), fb, BigColor, new RectangleF(0, cy - 20, Width, 40));
                CenterText(g, BottomText, fs, Theme.Muted, new RectangleF(0, cy + 21, Width, 20));
            }
        }
    }

    // ------------------------------------------------------------------ khung thẻ (chứa control con)
    internal class CardPanel : Panel
    {
        public Color Fill = Theme.Card;
        public Color Border = Theme.Line;
        public float Radius = 14;
        public readonly List<int> Separators = new List<int>();

        public CardPanel()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                     ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(Parent != null ? Parent.BackColor : Theme.Bg);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            Theme.FillRound(g, Fill, Border, new RectangleF(0, 0, Width, Height), Radius);
            using (Pen p = new Pen(Theme.Line))
                foreach (int y in Separators) g.DrawLine(p, 1, y, Width - 2, y);
            base.OnPaint(e);
        }

        /// <summary>Thêm nhãn chữ có nền trùng màu thẻ.</summary>
        public Label AddLabel(string text, Font font, Color color, int x, int y, int w, int h)
        {
            Label l = new Label();
            l.Text = text;
            l.Font = font;
            l.ForeColor = color;
            l.BackColor = Fill;
            l.AutoSize = false;
            l.SetBounds(x, y, w, h);
            Controls.Add(l);
            return l;
        }
    }

    // ------------------------------------------------------------------ nút chọn phân đoạn / thanh tab
    internal sealed class Segmented : DarkControl
    {
        public string[] Items = new string[0];
        public Color TrackFill = Theme.Bg;
        public Color SelFill = Theme.Track;
        public float Pad = 4;
        public float Radius = 10;
        private int selected;
        private int hoverIndex = -1;
        public event EventHandler SelectedChanged;

        public Segmented() { Font = Theme.F(14); Cursor = Cursors.Hand; }

        public int SelectedIndex
        {
            get { return selected; }
            set { if (selected != value) { selected = value; Invalidate(); } }
        }

        private RectangleF Cell(int i)
        {
            float w = (Width - Pad * 2) / Items.Length;
            return new RectangleF(Pad + i * w, Pad, w, Height - Pad * 2);
        }

        protected override void Draw(Graphics g)
        {
            if (TrackFill != Color.Empty)
                Theme.FillRound(g, TrackFill, Color.Empty, new RectangleF(0, 0, Width, Height), Radius);
            for (int i = 0; i < Items.Length; i++)
            {
                RectangleF c = Cell(i);
                bool sel = i == selected;
                if (sel) Theme.FillRound(g, SelFill, Color.Empty, c, Radius - 2);
                else if (i == hoverIndex) Theme.FillRound(g, Theme.Blend(SelFill, TrackFill == Color.Empty ? BackColor : TrackFill, 0.45f), Color.Empty, c, Radius - 2);
                using (Font f = sel ? Theme.Semi(Font.Size) : Theme.F(Font.Size))
                    CenterText(g, Items[i], f, sel ? Theme.Text : Theme.Muted, c);
            }
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            int i = Hit(e.Location);
            if (i != hoverIndex) { hoverIndex = i; Invalidate(); }
            base.OnMouseMove(e);
        }

        protected override void OnMouseLeave(EventArgs e) { hoverIndex = -1; base.OnMouseLeave(e); }

        protected override void OnMouseClick(MouseEventArgs e)
        {
            int i = Hit(e.Location);
            if (i >= 0 && i != selected)
            {
                selected = i;
                Invalidate();
                EventHandler h = SelectedChanged;
                if (h != null) h(this, EventArgs.Empty);
            }
            base.OnMouseClick(e);
        }

        private int Hit(Point p)
        {
            for (int i = 0; i < Items.Length; i++) if (Cell(i).Contains(p)) return i;
            return -1;
        }
    }

    // ------------------------------------------------------------------ bộ tăng / giảm  [−] giá trị [+]
    internal sealed class Stepper : DarkControl
    {
        public int Min = 0, Max = 100, Step = 1;
        public Func<int, string> Format = delegate(int v) { return v.ToString(); };
        public Func<int, int, int> StepFunc;   // (giá trị, hướng ±1) -> giá trị mới (tuỳ chọn)
        public string LockedText;              // chữ hiện thay giá trị khi bị khóa (Enabled = false)
        private int value;
        public event EventHandler ValueChanged;

        public Stepper() { Size = new Size(150, 36); Font = Theme.Semi(15); }

        public int Value
        {
            get { return value; }
            set { this.value = Math.Max(Min, Math.Min(Max, value)); Invalidate(); }
        }

        private RectangleF Minus { get { return new RectangleF(0, 0, Height, Height); } }
        private RectangleF Plus { get { return new RectangleF(Width - Height, 0, Height, Height); } }

        protected override void Draw(Graphics g)
        {
            Point m = PointToClient(MousePosition);
            DrawBtn(g, Minus, "−", Hover && Minus.Contains(m));
            DrawBtn(g, Plus, "+", Hover && Plus.Contains(m));
            CenterText(g, Enabled || LockedText == null ? Format(value) : LockedText, Font, Enabled ? Theme.Text : Theme.Muted, new RectangleF(Height, 0, Width - Height * 2, Height));
        }

        private void DrawBtn(Graphics g, RectangleF r, string s, bool hot)
        {
            Theme.FillRound(g, hot ? Theme.Lighten(BackColor, 0.06f) : Color.Empty, Theme.Line2, r, 9);
            using (Font f = Theme.F(18)) CenterText(g, s, f, Enabled ? Theme.Text2 : Theme.Blend(Theme.Muted, BackColor, 0.5f), new RectangleF(r.X, r.Y - 1, r.Width, r.Height));
        }

        protected override void OnMouseMove(MouseEventArgs e) { Invalidate(); base.OnMouseMove(e); }

        protected override void OnMouseClick(MouseEventArgs e)
        {
            if (Minus.Contains(e.Location)) Bump(-1);
            else if (Plus.Contains(e.Location)) Bump(1);
            base.OnMouseClick(e);
        }

        protected override void OnMouseDoubleClick(MouseEventArgs e) { OnMouseClick(e); }

        protected override void OnMouseWheel(MouseEventArgs e) { Bump(e.Delta > 0 ? 1 : -1); base.OnMouseWheel(e); }

        protected override void OnEnabledChanged(EventArgs e) { Invalidate(); base.OnEnabledChanged(e); }

        private void Bump(int dir)
        {
            int nv = StepFunc != null ? StepFunc(value, dir) : value + dir * Step;
            nv = Math.Max(Min, Math.Min(Max, nv));
            if (nv == value) return;
            value = nv;
            Invalidate();
            EventHandler h = ValueChanged;
            if (h != null) h(this, EventArgs.Empty);
        }
    }

    // ------------------------------------------------------------------ chọn giờ  HH:mm  (mũi tên trên/dưới, lăn chuột)
    internal sealed class TimeSpinner : DarkControl
    {
        public int Hour = 23, Minute = 0;
        public event EventHandler Changed;

        public TimeSpinner() { Size = new Size(176, 100); Cursor = Cursors.Hand; }

        private RectangleF Box { get { return new RectangleF(0, 22, Width, Height - 44); } }
        private bool IsHour(Point p) { return p.X < Width / 2; }

        protected override void Draw(Graphics g)
        {
            Theme.FillRound(g, Theme.Bg, Theme.Line2, Box, 10);
            using (Font f = Theme.Bold(36))
            {
                CenterText(g, Hour.ToString("00"), f, Theme.Text, new RectangleF(0, Box.Y, Width / 2f - 6, Box.Height));
                CenterText(g, ":", f, Theme.Blend(Theme.Muted, BackColor, 0.6f), new RectangleF(Width / 2f - 12, Box.Y - 3, 24, Box.Height));
                CenterText(g, Minute.ToString("00"), f, Theme.Text, new RectangleF(Width / 2f + 6, Box.Y, Width / 2f - 6, Box.Height));
            }
            Point m = PointToClient(MousePosition);
            for (int i = 0; i < 2; i++)
            {
                float cx = i == 0 ? Width / 4f : Width * 3 / 4f;
                bool hotCol = Hover && (IsHour(m) == (i == 0));
                Color up = hotCol && m.Y < 22 ? Theme.Text : Theme.Muted;
                Color dn = hotCol && m.Y > Height - 22 ? Theme.Text : Theme.Muted;
                Theme.Icon(g, "up", new RectangleF(cx - 8, 3, 16, 16), up);
                Theme.Icon(g, "down", new RectangleF(cx - 8, Height - 19, 16, 16), dn);
            }
        }

        protected override void OnMouseMove(MouseEventArgs e) { Invalidate(); base.OnMouseMove(e); }

        protected override void OnMouseClick(MouseEventArgs e)
        {
            int dir = e.Y < 22 ? 1 : (e.Y > Height - 22 ? -1 : (e.Button == MouseButtons.Right ? -1 : 1));
            Adjust(IsHour(e.Location), dir);
            base.OnMouseClick(e);
        }

        protected override void OnMouseDoubleClick(MouseEventArgs e) { OnMouseClick(e); }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            Adjust(IsHour(PointToClient(MousePosition)), e.Delta > 0 ? 1 : -1);
            base.OnMouseWheel(e);
        }

        private void Adjust(bool hour, int dir)
        {
            if (hour) Hour = (Hour + dir + 24) % 24;
            else Minute = ((Minute / 5) * 5 + dir * 5 + 60) % 60;
            Invalidate();
            EventHandler h = Changed;
            if (h != null) h(this, EventArgs.Empty);
        }
    }

    // ------------------------------------------------------------------ thanh tiến trình mảnh
    internal sealed class FlatBar : DarkControl
    {
        public float Value;
        public Color BarColor = Theme.Amber;

        public FlatBar() { Height = 6; }

        protected override void Draw(Graphics g)
        {
            Theme.FillRound(g, Theme.Track, Color.Empty, new RectangleF(0, 0, Width, Height), Height / 2f);
            float w = Width * Math.Max(0, Math.Min(1, Value));
            if (w >= Height) Theme.FillRound(g, BarColor, Color.Empty, new RectangleF(0, 0, w, Height), Height / 2f);
        }
    }

    // ------------------------------------------------------------------ thanh chia nhiều phần (công suất theo bộ phận)
    internal sealed class StackBar : DarkControl
    {
        public double[] Values = new double[0];
        public Color[] Colors = new Color[0];

        public StackBar() { Height = 10; }

        protected override void Draw(Graphics g)
        {
            double total = 0;
            foreach (double v in Values) total += Math.Max(0, v);
            if (total <= 0) { Theme.FillRound(g, Theme.Track, Color.Empty, new RectangleF(0, 0, Width, Height), Height / 2f); return; }
            using (GraphicsPath clip = Theme.Round(new RectangleF(0, 0, Width, Height), Height / 2f))
            {
                g.SetClip(clip);
                float x = 0, gap = 2;
                for (int i = 0; i < Values.Length; i++)
                {
                    float w = (float)(Width * Math.Max(0, Values[i]) / total);
                    if (w <= 0) continue;
                    using (SolidBrush b = new SolidBrush(Colors[i % Colors.Length]))
                        g.FillRectangle(b, x, 0, Math.Max(1, w - (i < Values.Length - 1 ? gap : 0)), Height);
                    x += w;
                }
                g.ResetClip();
            }
        }
    }

    // ------------------------------------------------------------------ icon đơn
    internal sealed class IconBox : DarkControl
    {
        public string Kind;
        public Color IconColor = Theme.Text;
        public IconBox(string kind) { Kind = kind; Size = new Size(18, 18); }
        protected override void Draw(Graphics g) { Theme.Icon(g, Kind, new RectangleF(0, 0, Width, Height), IconColor); }
    }

    // ------------------------------------------------------------------ menu khay tối
    internal sealed class DarkMenuColors : ProfessionalColorTable
    {
        public override Color MenuItemSelected { get { return Theme.Line; } }
        public override Color MenuItemSelectedGradientBegin { get { return Theme.Line; } }
        public override Color MenuItemSelectedGradientEnd { get { return Theme.Line; } }
        public override Color MenuItemBorder { get { return Theme.Line; } }
        public override Color MenuBorder { get { return Theme.Line2; } }
        public override Color ToolStripDropDownBackground { get { return Theme.Card; } }
        public override Color ImageMarginGradientBegin { get { return Theme.Card; } }
        public override Color ImageMarginGradientMiddle { get { return Theme.Card; } }
        public override Color ImageMarginGradientEnd { get { return Theme.Card; } }
        public override Color SeparatorDark { get { return Theme.Track; } }
        public override Color SeparatorLight { get { return Theme.Card; } }
    }

    internal sealed class DarkMenuRenderer : ToolStripProfessionalRenderer
    {
        public DarkMenuRenderer() : base(new DarkMenuColors()) { RoundedEdges = false; }

        protected override void OnRenderArrow(ToolStripArrowRenderEventArgs e)
        {
            e.ArrowColor = Theme.Muted;
            base.OnRenderArrow(e);
        }

        protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
        {
            if (!e.Item.Enabled) e.TextColor = e.Item.ForeColor;   // dòng trạng thái: giữ màu, không làm xám
            base.OnRenderItemText(e);
        }
    }
}
