using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Media;
using System.Windows.Forms;

namespace AutoShutdown
{
    /// <summary>Cửa sổ đếm ngược trước khi tắt máy (không viền, bo góc, luôn nằm trên).</summary>
    internal sealed class WarningForm : Form
    {
        public enum Result { Cancelled, Execute }

        public event Action<Result> Finished;

        private readonly Label lblCount;
        private readonly FlatBar bar;
        private readonly Timer timer;
        private readonly uint startInputTick;
        private readonly bool cancelOnInput;
        private readonly int total;
        private int remaining;
        private int ticks;
        private bool done;

        /// <param name="reason">Dòng tiêu đề, vd "Máy sắp tắt vì không có ai dùng".</param>
        /// <param name="cancelOnInput">true: động chuột/phím là hủy (chế độ không sử dụng).
        /// false: chỉ hủy bằng nút (hẹn giờ – người dùng có thể đang dùng máy).</param>
        public WarningForm(int seconds, IdleAction action, bool isTest, string reason, bool cancelOnInput)
        {
            this.cancelOnInput = cancelOnInput;
            total = remaining = seconds;
            startInputTick = Native.LastInputTick();

            Text = "AutoShutdown";
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = true;
            TopMost = true;
            StartPosition = FormStartPosition.CenterScreen;
            ClientSize = new Size(440, 300);
            BackColor = Theme.Card;
            DoubleBuffered = true;
            using (GraphicsPath p = Theme.Round(new RectangleF(0, 0, 440, 300), 14)) Region = new Region(p);

            // Tiêu đề
            IconBox ic = new IconBox("power");
            ic.IconColor = Theme.AmberText;
            ic.BackColor = Theme.Card;
            Label lblTitle = new Label();
            lblTitle.Text = (isTest ? "[Thử] " : "") + reason;
            lblTitle.Font = Theme.Semi(14);
            lblTitle.ForeColor = Theme.AmberText;
            lblTitle.BackColor = Theme.Card;
            lblTitle.AutoSize = true;
            Controls.Add(lblTitle);
            Size ts = TextRenderer.MeasureText(lblTitle.Text, lblTitle.Font);
            int tx = (440 - (ts.Width + 26)) / 2;
            ic.Location = new Point(tx, 26);
            lblTitle.Location = new Point(tx + 24, 25);
            Controls.Add(ic);

            lblCount = new Label();
            lblCount.AutoSize = false;
            lblCount.TextAlign = ContentAlignment.MiddleCenter;
            lblCount.Font = Theme.Bold(64);
            lblCount.ForeColor = Theme.Text;
            lblCount.BackColor = Theme.Card;
            lblCount.SetBounds(0, 56, 440, 80);
            Controls.Add(lblCount);

            bar = new FlatBar();
            bar.BackColor = Theme.Card;
            bar.SetBounds(24, 148, 392, 6);
            Controls.Add(bar);

            RoundButton btnCancel = new RoundButton("Tôi vẫn đang dùng");
            btnCancel.Fill = Theme.Accent;
            btnCancel.Border = Color.Empty;
            btnCancel.ForeColor = Theme.OnAccent;
            btnCancel.Font = Theme.Bold(16);
            btnCancel.BackColor = Theme.Card;
            btnCancel.SetBounds(24, 172, 392, 54);
            btnCancel.Click += delegate { Finish(Result.Cancelled); };
            Controls.Add(btnCancel);

            RoundButton btnNow = new RoundButton(Settings.ActionText(action) + " ngay");
            btnNow.Border = Color.Empty;
            btnNow.Underline = true;
            btnNow.ForeColor = Theme.Muted;
            btnNow.Font = Theme.F(13);
            btnNow.BackColor = Theme.Card;
            btnNow.SetBounds(140, 238, 160, 34);
            btnNow.Click += delegate { Finish(Result.Execute); };
            Controls.Add(btnNow);

            UpdateCount();
            timer = new Timer();
            timer.Interval = 250;
            timer.Tick += OnTick;

            Shown += delegate
            {
                Activate();
                btnCancel.Focus();
                SystemSounds.Exclamation.Play();
                timer.Start();
            };
            FormClosing += delegate
            {
                if (!done) { done = true; timer.Stop(); RaiseFinished(Result.Cancelled); }
            };
            KeyPreview = true;
            KeyDown += delegate(object s, KeyEventArgs e) { if (e.KeyCode == Keys.Escape || e.KeyCode == Keys.Enter) Finish(Result.Cancelled); };
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            using (GraphicsPath p = Theme.Round(new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f), 14))
            using (Pen pen = new Pen(Theme.Line2))
                e.Graphics.DrawPath(pen, p);
        }

        private void OnTick(object sender, EventArgs e)
        {
            if (done) return;
            if (cancelOnInput && Native.LastInputTick() != startInputTick)
            {
                Finish(Result.Cancelled);
                return;
            }
            ticks++;
            if (ticks % 4 != 0) return;
            remaining--;
            UpdateCount();
            if (remaining <= 0) { Finish(Result.Execute); return; }
            if (remaining <= 10 || remaining % 10 == 0) SystemSounds.Beep.Play();
        }

        private void UpdateCount()
        {
            lblCount.Text = string.Format("{0}:{1:00}", remaining / 60, remaining % 60);
            bar.Value = total > 0 ? remaining / (float)total : 0;
            bar.Invalidate();
        }

        private void Finish(Result r)
        {
            if (done) return;
            done = true;
            timer.Stop();
            RaiseFinished(r);
            Close();
        }

        private void RaiseFinished(Result r)
        {
            Action<Result> h = Finished;
            if (h != null) h(r);
        }
    }
}
