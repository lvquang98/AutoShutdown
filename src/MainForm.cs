using System;
using System.Drawing;
using System.IO;
using System.Text;
using System.Windows.Forms;

namespace AutoShutdown
{
    /// <summary>
    /// Cửa sổ chính theo bản thiết kế: 3 tab (Tổng quan / Hẹn giờ / Cài đặt)
    /// + 2 trang con của Cài đặt (Nâng cao, Nhật ký). Bấm X chỉ ẩn xuống khay.
    /// </summary>
    internal sealed class MainForm : Form
    {
        public const int PageOverview = 0, PageSchedule = 1, PageSettings = 2, PageAdvanced = 3, PageLog = 4, PageEnergy = 5;
        private const int W = 480, PageTop = 64, PageH = 620;
        private static readonly int[] NavPages = { PageOverview, PageSchedule, PageEnergy, PageSettings };
        private static readonly System.Globalization.CultureInfo Vi = new System.Globalization.CultureInfo("vi-VN");
        private static readonly Color CMonitor = Theme.Hex("#5AA9FF"), CGpu = Theme.Accent, CCpu = Theme.Amber, CRest = Theme.Hex("#3A4552");

        private readonly TrayApp app;
        private readonly Timer refresh;
        private readonly Segmented nav;
        private readonly Panel[] pages = new Panel[6];

        // Điện năng
        private Label lblWatts, lblWattsNote, lblMonW, lblGpuW, lblCpuW, lblRestW, lblGpuName;
        private StackBar stack;
        private Segmented segPeriod;
        private Label tOnVal, tOnSub, tKwhVal, tKwhSub, tCostVal, tCostSub, lblSavedTitle, lblSavedSub;
        private Stepper stPrice, stMonitor;
        private bool loading;          // đang nạp giá trị vào control -> không lưu ngược
        public bool ReallyClose;

        // Tổng quan
        private Ring ring;
        private Label lblHint, lblToggleSub;
        private ToggleSwitch swEnabled, swKeepAwake;
        private RoundButton btnPause;
        private CardPanel bannerOverview;
        private Label lblBannerOverview;

        // Hẹn giờ
        private TimeSpinner spinner;
        private ToggleSwitch swDaily;
        private RoundButton btnSetAt;
        private CardPanel bannerSchedule;
        private Label lblBannerSchedule;

        // Cài đặt
        private Stepper stTimeout;
        private Segmented segAction;
        private ToggleSwitch swAuto;
        private ToggleSwitch swHibernate;
        private Stepper stHibernate, stSleep;
        private Label lblHibernateSub;

        // Nâng cao
        private ToggleSwitch swPower, swHours;
        private TextBox txtExclude;
        private Stepper stFrom, stTo, stWarn;

        // Nhật ký
        private TextBox txtLog;

        public MainForm(TrayApp app, Icon icon)
        {
            this.app = app;
            Text = "AutoShutdown";
            Icon = icon;
            FormBorderStyle = FormBorderStyle.FixedSingle;
            MaximizeBox = false;
            StartPosition = FormStartPosition.CenterScreen;
            BackColor = Theme.Bg;
            ForeColor = Theme.Text;
            Font = Theme.F(14);
            ClientSize = new Size(W, PageTop + PageH);

            nav = new Segmented();
            nav.Items = new[] { "Tổng quan", "Hẹn giờ", "Điện năng", "Cài đặt" };
            nav.TrackFill = Color.Empty;
            nav.SelFill = Theme.Line;
            nav.Pad = 0;
            nav.Radius = 9;
            nav.BackColor = Theme.Bg;
            nav.SetBounds(16, 12, W - 32, 42);
            nav.SelectedChanged += delegate { ShowPage(NavPages[nav.SelectedIndex]); };
            Controls.Add(nav);

            for (int i = 0; i < pages.Length; i++)
            {
                Panel p = new Panel();
                p.BackColor = Theme.Bg;
                p.SetBounds(0, PageTop, W, PageH);
                p.Visible = i == 0;
                pages[i] = p;
                Controls.Add(p);
            }
            BuildOverview(pages[PageOverview]);
            BuildSchedule(pages[PageSchedule]);
            BuildSettings(pages[PageSettings]);
            BuildAdvanced(pages[PageAdvanced]);
            BuildLog(pages[PageLog]);
            BuildEnergy(pages[PageEnergy]);

            refresh = new Timer();
            refresh.Interval = 500;
            refresh.Tick += delegate { if (Visible) RefreshStatus(); };
            refresh.Start();

            HandleCreated += delegate { Native.UseDarkTitleBar(Handle); };
            FormClosing += OnClosing;
            RefreshStatus();
        }

        // ================================================================== dựng giao diện

        private static Label AddLabel(Control parent, string text, Font f, Color c, int x, int y, int w, int h)
        {
            Label l = new Label();
            l.Text = text;
            l.Font = f;
            l.ForeColor = c;
            l.BackColor = parent.BackColor;
            l.AutoSize = false;
            l.SetBounds(x, y, w, h);
            parent.Controls.Add(l);
            return l;
        }

        private static RoundButton AddButton(Control parent, string text, string icon, int x, int y, int w, int h)
        {
            RoundButton b = new RoundButton(text);
            b.IconKind = icon;
            b.BackColor = parent.BackColor;
            b.SetBounds(x, y, w, h);
            parent.Controls.Add(b);
            return b;
        }

        private static ToggleSwitch AddSwitch(Control parent, int x, int y)
        {
            ToggleSwitch s = new ToggleSwitch();
            s.BackColor = parent.BackColor;
            s.Location = new Point(x, y);
            parent.Controls.Add(s);
            return s;
        }

        private static CardPanel AddCard(Control parent, int x, int y, int w, int h)
        {
            CardPanel c = new CardPanel();
            c.BackColor = Theme.Card;
            c.SetBounds(x, y, w, h);
            parent.Controls.Add(c);
            return c;
        }

        private static Stepper AddStepper(Control parent, int x, int y, int w)
        {
            Stepper s = new Stepper();
            s.BackColor = parent.BackColor;
            s.SetBounds(x, y, w, 36);
            parent.Controls.Add(s);
            return s;
        }

        /// <summary>Dải màu cam báo hẹn giờ đang chạy, có nút Hủy.</summary>
        private CardPanel AddScheduleBanner(Control parent, int y, out Label text)
        {
            CardPanel b = AddCard(parent, 20, y, W - 40, 60);
            b.Fill = Theme.AmberBg;
            b.Border = Theme.AmberLine;
            b.BackColor = Theme.AmberBg;
            b.Radius = 12;
            IconBox ic = new IconBox("clock");
            ic.IconColor = Theme.Amber;
            ic.BackColor = Theme.AmberBg;
            ic.Location = new Point(16, 21);
            b.Controls.Add(ic);
            text = AddLabel(b, "", Theme.F(14), Theme.Text, 44, 19, W - 40 - 44 - 90, 22);
            RoundButton cancel = AddButton(b, "Hủy", null, W - 40 - 14 - 64, 12, 64, 36);
            cancel.Fill = Theme.AmberBtn;
            cancel.Border = Color.Empty;
            cancel.ForeColor = Theme.AmberText;
            cancel.Font = Theme.Semi(13);
            cancel.Radius = 8;
            cancel.Click += delegate { app.CancelSchedule(); RefreshStatus(); };
            return b;
        }

        private void BuildOverview(Panel p)
        {
            ring = new Ring();
            ring.BackColor = Theme.Bg;
            ring.Location = new Point((W - 220) / 2, 10);
            p.Controls.Add(ring);

            lblHint = AddLabel(p, "", Theme.F(14), Theme.Text2, 20, 238, W - 40, 22);
            lblHint.TextAlign = ContentAlignment.MiddleCenter;

            CardPanel card = AddCard(p, 20, 270, W - 40, 144);
            card.Separators.Add(72);
            AddLabel(card, "Tự tắt máy khi không dùng", Theme.Semi(16), Theme.Text, 18, 13, 320, 24);
            lblToggleSub = AddLabel(card, "", Theme.F(13), Theme.Muted, 18, 40, 320, 20);
            swEnabled = AddSwitch(card, W - 40 - 18 - 52, 21);
            swEnabled.CheckedChanged += delegate { app.SetEnabled(swEnabled.Checked); RefreshStatus(); };

            AddLabel(card, "Giữ máy chạy", Theme.Semi(16), Theme.Text, 18, 85, 320, 24);
            AddLabel(card, "Máy không ngủ, app chạy tiếp khi màn hình tắt", Theme.F(13), Theme.Muted, 18, 112, 330, 20);
            swKeepAwake = AddSwitch(card, W - 40 - 18 - 52, 93);
            swKeepAwake.CheckedChanged += delegate { app.SetKeepAwake(swKeepAwake.Checked); RefreshStatus(); };

            int bw = (W - 40 - 10) / 2;
            btnPause = AddButton(p, "Tạm dừng 1 giờ", "pause", 20, 426, bw, 48);
            btnPause.Click += delegate { app.TogglePause(); RefreshStatus(); };
            RoundButton btnSched = AddButton(p, "Hẹn giờ tắt", "clock", 30 + bw, 426, bw, 48);
            btnSched.Click += delegate { ShowPage(PageSchedule); };
            RoundButton btnScreen = AddButton(p, "Tắt màn hình ngay", "monitor", 20, 484, W - 40, 48);
            btnScreen.Click += delegate { app.TurnOffScreen(); };

            bannerOverview = AddScheduleBanner(p, 544, out lblBannerOverview);
        }

        private void BuildSchedule(Panel p)
        {
            AddLabel(p, "Tắt máy sau", Theme.Semi(18), Theme.Text, 20, 20, 300, 28);
            int[] mins = { 15, 30, 60, 90, 120, 180 };
            string[] names = { "15 phút", "30 phút", "1 giờ", "1,5 giờ", "2 giờ", "3 giờ" };
            int cw = (W - 40 - 20) / 3;
            for (int i = 0; i < mins.Length; i++)
            {
                int m = mins[i];
                RoundButton b = AddButton(p, names[i], null, 20 + (i % 3) * (cw + 10), 58 + (i / 3) * 74, cw, 64);
                b.Fill = Theme.Card;
                b.Font = Theme.Semi(16);
                b.Click += delegate { app.ScheduleIn(m); RefreshStatus(); };
            }
            AddLabel(p, "Bấm một nút là đặt xong.", Theme.F(13), Theme.Muted, 20, 204, 300, 20);

            AddLabel(p, "Hoặc tắt vào lúc", Theme.Semi(18), Theme.Text, 20, 244, 300, 28);
            CardPanel card = AddCard(p, 20, 282, W - 40, 124);
            spinner = new TimeSpinner();
            spinner.BackColor = Theme.Card;
            spinner.Location = new Point(16, 12);
            card.Controls.Add(spinner);
            Label lblDaily = AddLabel(card, "Mỗi ngày", Theme.F(14), Theme.Text2, 200, 51, 160, 22);
            lblDaily.TextAlign = ContentAlignment.MiddleRight;
            swDaily = AddSwitch(card, W - 40 - 16 - 52, 47);
            spinner.Changed += delegate { UpdateSetAtText(); };

            btnSetAt = AddButton(p, "Đặt giờ tắt máy", null, 20, 420, W - 40, 52);
            btnSetAt.Fill = Theme.Accent;
            btnSetAt.Border = Color.Empty;
            btnSetAt.ForeColor = Theme.OnAccent;
            btnSetAt.Font = Theme.Bold(15);
            btnSetAt.Click += delegate
            {
                app.ScheduleAt(spinner.Hour, spinner.Minute, swDaily.Checked);
                RefreshStatus();
            };

            bannerSchedule = AddScheduleBanner(p, 540, out lblBannerSchedule);
        }

        private void UpdateSetAtText()
        {
            btnSetAt.Text = string.Format("Đặt giờ tắt máy lúc {0:00}:{1:00}", spinner.Hour, spinner.Minute);
        }

        private void BuildSettings(Panel p)
        {
            CardPanel card = AddCard(p, 20, 20, W - 40, 230);
            card.Separators.Add(66);
            card.Separators.Add(168);

            AddLabel(card, "Tắt khi không dùng sau", Theme.F(15), Theme.Text, 16, 21, 220, 24);
            stTimeout = AddStepper(card, W - 40 - 16 - 156, 15, 156);
            stTimeout.Min = 1;
            stTimeout.Max = 600;
            stTimeout.Format = FormatMinutes;
            stTimeout.StepFunc = delegate(int v, int dir)
            {
                if (dir > 0) return v < 5 ? v + 1 : (v < 60 ? v + 5 : v + 15);
                return v <= 5 ? v - 1 : (v <= 60 ? v - 5 : v - 15);
            };
            stTimeout.ValueChanged += delegate { if (!loading) { app.CurrentSettings.TimeoutMinutes = stTimeout.Value; app.SaveSettings(); } };

            AddLabel(card, "Khi hết giờ thì", Theme.F(15), Theme.Text, 16, 80, 220, 24);
            segAction = new Segmented();
            segAction.Items = new[] { "Tắt máy", "Ngủ (Sleep)", "Khóa máy" };
            segAction.BackColor = Theme.Card;
            segAction.SetBounds(16, 112, W - 40 - 32, 46);
            card.Controls.Add(segAction);
            segAction.SelectedChanged += delegate
            {
                if (loading) return;
                IdleAction[] map = { IdleAction.Shutdown, IdleAction.Sleep, IdleAction.Lock };
                app.CurrentSettings.Action = map[segAction.SelectedIndex];
                app.SaveSettings();
            };

            AddLabel(card, "Mở cùng Windows", Theme.F(15), Theme.Text, 16, 186, 220, 24);
            swAuto = AddSwitch(card, W - 40 - 16 - 52, 183);
            swAuto.CheckedChanged += delegate
            {
                if (loading) return;
                try { Settings.AutoStart = swAuto.Checked; }
                catch (Exception ex) { Logger.Write("Lỗi đặt khởi động cùng Windows: " + ex.Message); }
            };

            RowButton adv = new RowButton();
            adv.Title = "Tùy chọn nâng cao";
            adv.Sub = "Không tắt khi xem video, app ngoại lệ, khung giờ, thời gian báo trước";
            adv.BackColor = Theme.Bg;
            adv.SetBounds(20, 262, W - 40, 78);
            adv.Click += delegate { ShowPage(PageAdvanced); };
            p.Controls.Add(adv);

            int bw = (W - 40 - 10) / 2;
            RoundButton test = AddButton(p, "Thử cảnh báo", "bell", 20, 350, bw, 44);
            test.Click += delegate { app.ShowWarning(true); };
            RoundButton log = AddButton(p, "Xem nhật ký", "list", 30 + bw, 350, bw, 44);
            log.Click += delegate { ShowPage(PageLog); };

            // Máy ngủ sau / ngủ đông khi máy ngủ lâu: ghi thẳng vào "Sleep after" và "Hibernate after" của Windows
            int cw = W - 40;
            CardPanel hib = AddCard(p, 20, 404, cw, 184);
            hib.Separators.Add(58);
            hib.Separators.Add(126);
            AddLabel(hib, "Máy ngủ sau (cắm điện)", Theme.F(15), Theme.Text, 16, 17, 210, 24);
            stSleep = AddStepper(hib, cw - 16 - 190, 11, 190);
            stSleep.Max = int.MaxValue;   // Windows có thể đang đặt giá trị ngoài danh sách, vẫn hiện đúng
            stSleep.Format = delegate(int v) { return v == 0 ? "Không bao giờ" : FormatMinutes(v); };
            stSleep.StepFunc = NextSleepChoice;
            stSleep.ValueChanged += delegate { if (!loading) ApplySleep(stSleep.Value); };

            AddLabel(hib, "Ngủ đông khi máy ngủ lâu", Theme.F(15), Theme.Text, 16, 69, 330, 22);
            lblHibernateSub = AddLabel(hib, "", Theme.F(13), Theme.Muted, 16, 93, cw - 100, 20);
            swHibernate = AddSwitch(hib, cw - 16 - 52, 77);
            AddLabel(hib, "Sau khi không dùng", Theme.F(15), Theme.Text, 16, 143, 220, 24);
            stHibernate = AddStepper(hib, cw - 16 - 156, 137, 156);
            stHibernate.Min = 15; stHibernate.Max = 720; stHibernate.Step = 15;
            stHibernate.Format = FormatMinutes;
            swHibernate.CheckedChanged += delegate
            {
                stHibernate.Enabled = swHibernate.Checked;
                if (!loading) ApplyHibernate(swHibernate.Checked ? stHibernate.Value : 0);
            };
            stHibernate.ValueChanged += delegate
            {
                if (loading) return;
                app.CurrentSettings.HibernateMinutes = stHibernate.Value;
                app.SaveSettings();
                if (swHibernate.Checked) ApplyHibernate(stHibernate.Value);
            };

            IconBox ok = new IconBox("check");
            ok.IconColor = Theme.Accent;
            ok.Size = new Size(16, 16);
            ok.Location = new Point(20, PageH - 24);
            p.Controls.Add(ok);
            AddLabel(p, "Thay đổi được lưu ngay.", Theme.F(13), Theme.Muted, 42, PageH - 25, 300, 20);
        }

        // Các mức giống trong Settings của Windows; 0 = không bao giờ, nằm sau mức dài nhất.
        private static readonly int[] SleepChoices = { 1, 2, 3, 5, 10, 15, 20, 25, 30, 45, 60, 120, 180, 240, 300 };

        private static int NextSleepChoice(int v, int dir)
        {
            int last = SleepChoices[SleepChoices.Length - 1];
            if (dir > 0)
            {
                if (v == 0) return 0;
                foreach (int c in SleepChoices) if (c > v) return c;
                return 0;
            }
            if (v == 0) return last;
            for (int i = SleepChoices.Length - 1; i >= 0; i--) if (SleepChoices[i] < v) return SleepChoices[i];
            return v;
        }

        /// <summary>Ghi "Sleep after" khi cắm điện vào gói nguồn Windows (0 = không bao giờ), rồi đọc lại để hiển thị đúng.</summary>
        private void ApplySleep(int minutes)
        {
            try
            {
                PowerPlan.SetSleepAfterMinutes(minutes);
                Logger.Write(minutes > 0 ? "Đặt máy ngủ sau " + FormatMinutes(minutes) + " (cắm điện)." : "Đặt máy không bao giờ ngủ (cắm điện).");
            }
            catch (Exception ex)
            {
                Logger.Write("Lỗi đặt thời gian ngủ: " + ex.Message);
                MessageBox.Show(this, "Không đổi được thời gian ngủ của Windows.\n" + ex.Message, "AutoShutdown",
                    MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
            LoadHibernateControls();
        }

        /// <summary>Ghi "Hibernate after" vào gói nguồn Windows (0 = tắt), rồi đọc lại để hiển thị đúng.</summary>
        private void ApplyHibernate(int minutes)
        {
            try
            {
                PowerPlan.SetHibernateAfterMinutes(minutes);
                Logger.Write(minutes > 0 ? "Bật ngủ đông sau " + FormatMinutes(minutes) + " không dùng." : "Tắt ngủ đông tự động.");
            }
            catch (Exception ex)
            {
                Logger.Write("Lỗi đặt ngủ đông: " + ex.Message);
                MessageBox.Show(this, "Không đổi được cài đặt ngủ đông của Windows.\n" + ex.Message, "AutoShutdown",
                    MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
            LoadHibernateControls();
        }

        private void LoadHibernateControls()
        {
            bool prev = loading;
            loading = true;
            try
            {
                bool allowed = PowerPlan.HibernateAllowed;
                int cur = PowerPlan.HibernateAfterMinutes;
                int sleep = PowerPlan.SleepAfterMinutes;
                stSleep.Enabled = sleep >= 0;
                stSleep.Value = Math.Max(0, sleep);
                swHibernate.Checked = cur > 0;
                stHibernate.Value = cur > 0 ? cur : app.CurrentSettings.HibernateMinutes;
                stHibernate.Enabled = cur > 0;
                swHibernate.Enabled = allowed || cur > 0;
                if (!allowed) lblHibernateSub.Text = "Máy chưa bật ngủ đông (powercfg /hibernate on)";
                else lblHibernateSub.Text = "Gần như không tốn điện, mở lại vẫn còn nguyên app";
            }
            finally { loading = prev; }
        }

        private static string FormatMinutes(int v)
        {
            if (v < 60) return v + " phút";
            if (v % 60 == 0) return (v / 60) + " giờ";
            return (v / 60) + " giờ " + (v % 60) + "p";
        }

        private RoundButton AddBack(Panel p, string title)
        {
            RoundButton back = AddButton(p, "Cài đặt", "left", 12, 12, 112, 36);
            back.Border = Color.Empty;
            back.ForeColor = Theme.Text2;
            back.Click += delegate { ShowPage(PageSettings); };
            AddLabel(p, title, Theme.Semi(18), Theme.Text, 20, 58, 400, 28);
            return back;
        }

        private void BuildAdvanced(Panel p)
        {
            AddBack(p, "Tùy chọn nâng cao");
            int cw = W - 40;
            CardPanel card = AddCard(p, 20, 98, cw, 352);
            card.Separators.Add(74);
            card.Separators.Add(170);
            card.Separators.Add(284);

            AddLabel(card, "Không tắt khi xem video / tải file", Theme.F(15), Theme.Text, 16, 14, 330, 22);
            AddLabel(card, "Có app đang giữ cho máy thức", Theme.F(13), Theme.Muted, 16, 38, 330, 20);
            swPower = AddSwitch(card, cw - 16 - 52, 22);
            swPower.CheckedChanged += delegate { if (!loading) { app.CurrentSettings.RespectPowerRequests = swPower.Checked; app.SaveSettings(); } };

            AddLabel(card, "Không tắt khi các app này đang chạy", Theme.F(15), Theme.Text, 16, 86, 360, 22);
            CardPanel host = new CardPanel();
            host.Fill = Theme.Bg;
            host.Border = Theme.Line2;
            host.Radius = 9;
            host.BackColor = Theme.Bg;
            host.SetBounds(16, 116, cw - 32, 40);
            card.Controls.Add(host);
            txtExclude = new TextBox();
            txtExclude.BorderStyle = BorderStyle.None;
            txtExclude.BackColor = Theme.Bg;
            txtExclude.ForeColor = Theme.Text;
            txtExclude.Font = Theme.F(14);
            txtExclude.SetBounds(12, 10, cw - 32 - 24, 22);
            host.Controls.Add(txtExclude);
            txtExclude.HandleCreated += delegate { Native.SetCueBanner(txtExclude.Handle, "Ví dụ: obs64, steam"); };
            txtExclude.TextChanged += delegate { if (!loading) { app.CurrentSettings.ExcludedProcesses = txtExclude.Text.Trim(); app.SaveSettings(); } };

            AddLabel(card, "Chỉ tự tắt trong khung giờ", Theme.F(15), Theme.Text, 16, 186, 300, 22);
            swHours = AddSwitch(card, cw - 16 - 52, 182);
            swHours.CheckedChanged += delegate
            {
                stFrom.Enabled = stTo.Enabled = swHours.Checked;
                if (!loading) { app.CurrentSettings.UseActiveHours = swHours.Checked; app.SaveSettings(); }
            };
            AddLabel(card, "Từ", Theme.F(14), Theme.Muted, 16, 234, 30, 22);
            stFrom = AddStepper(card, 48, 228, 140);
            AddLabel(card, "đến", Theme.F(14), Theme.Muted, 204, 234, 36, 22);
            stTo = AddStepper(card, 242, 228, 140);
            foreach (Stepper s in new[] { stFrom, stTo })
            {
                s.Min = 0; s.Max = 23;
                s.Format = delegate(int v) { return v.ToString("00") + ":00"; };
                s.StepFunc = delegate(int v, int dir) { return (v + dir + 24) % 24; };
            }
            stFrom.ValueChanged += delegate { if (!loading) { app.CurrentSettings.ActiveFromHour = stFrom.Value; app.SaveSettings(); } };
            stTo.ValueChanged += delegate { if (!loading) { app.CurrentSettings.ActiveToHour = stTo.Value; app.SaveSettings(); } };

            AddLabel(card, "Báo trước khi tắt", Theme.F(15), Theme.Text, 16, 306, 200, 22);
            stWarn = AddStepper(card, cw - 16 - 150, 300, 150);
            stWarn.Min = 10; stWarn.Max = 300; stWarn.Step = 10;
            stWarn.Format = delegate(int v) { return v + " giây"; };
            stWarn.ValueChanged += delegate { if (!loading) { app.CurrentSettings.WarningSeconds = stWarn.Value; app.SaveSettings(); } };

            // Điện năng: giá điện + công suất màn hình
            CardPanel card2 = AddCard(p, 20, 462, cw, 128);
            card2.Separators.Add(64);
            AddLabel(card2, "Giá điện", Theme.F(15), Theme.Text, 16, 21, 200, 22);
            stPrice = AddStepper(card2, cw - 16 - 180, 14, 180);
            stPrice.Min = 500; stPrice.Max = 10000; stPrice.Step = 100;
            stPrice.Format = delegate(int v) { return v.ToString("N0", Vi) + " đ/kWh"; };
            stPrice.ValueChanged += delegate { if (!loading) { app.CurrentSettings.ElectricityPrice = stPrice.Value; app.SaveSettings(); } };
            AddLabel(card2, "Công suất màn hình", Theme.F(15), Theme.Text, 16, 85, 200, 22);
            stMonitor = AddStepper(card2, cw - 16 - 150, 78, 150);
            stMonitor.Min = 0; stMonitor.Max = 300; stMonitor.Step = 1;
            stMonitor.Format = delegate(int v) { return v + " W"; };
            stMonitor.ValueChanged += delegate { if (!loading) { app.CurrentSettings.MonitorWatts = stMonitor.Value; app.SaveSettings(); } };

            AddLabel(p, "Hẹn giờ tắt máy không bị ảnh hưởng bởi các tùy chọn trên.", Theme.F(13), Theme.Muted, 20, 598, W - 40, 20);
        }

        private Label Legend(CardPanel card, Color c, string name, int x, int y, out Label value)
        {
            Panel dot = new Panel();
            dot.BackColor = c;
            dot.SetBounds(x, y + 6, 8, 8);
            card.Controls.Add(dot);
            Label n = AddLabel(card, name, Theme.F(13), Theme.Text2, x + 16, y, 130, 20);
            value = AddLabel(card, "", Theme.Semi(13), Theme.Text, x + 140, y, 54, 20);
            value.TextAlign = ContentAlignment.TopRight;
            return n;
        }

        private CardPanel Tile(Panel p, int x, int w, string title, out Label val, out Label sub)
        {
            CardPanel t = AddCard(p, x, 272, w, 96);
            t.Radius = 12;
            AddLabel(t, title, Theme.F(12), Theme.Muted, 12, 14, w - 20, 18);
            val = AddLabel(t, "", Theme.Bold(19), Theme.Text, 10, 36, w - 14, 28);
            sub = AddLabel(t, "", Theme.F(12), Theme.Muted, 12, 68, w - 20, 18);
            return t;
        }

        private void BuildEnergy(Panel p)
        {
            int cw = W - 40;
            CardPanel hero = AddCard(p, 20, 18, cw, 186);
            AddLabel(hero, "Công suất đang dùng", Theme.F(13), Theme.Muted, 18, 16, 200, 20);
            lblWattsNote = AddLabel(hero, "cập nhật mỗi giây", Theme.F(12), Theme.Muted, cw - 18 - 200, 17, 200, 20);
            lblWattsNote.TextAlign = ContentAlignment.TopRight;
            lblWatts = AddLabel(hero, "", Theme.Bold(44), Theme.Text, 12, 38, cw - 30, 56);

            stack = new StackBar();
            stack.BackColor = Theme.Card;
            stack.SetBounds(18, 100, cw - 36, 10);
            stack.Colors = new[] { CMonitor, CGpu, CCpu, CRest };
            hero.Controls.Add(stack);

            int colW = (cw - 36 - 16) / 2;
            Legend(hero, CMonitor, "Màn hình", 18, 124, out lblMonW);
            lblGpuName = Legend(hero, CGpu, "Card đồ họa", 18 + colW + 16, 124, out lblGpuW);
            Legend(hero, CCpu, "CPU", 18, 150, out lblCpuW);
            Legend(hero, CRest, "Còn lại", 18 + colW + 16, 150, out lblRestW);
            foreach (Label l in new[] { lblMonW, lblGpuW, lblCpuW, lblRestW }) l.Left = l.Left - 140 + colW - 54;

            segPeriod = new Segmented();
            segPeriod.Items = new[] { "Hôm nay", "Tuần này", "Tháng này" };
            segPeriod.Font = Theme.F(13);
            segPeriod.TrackFill = Theme.Card;
            segPeriod.BackColor = Theme.Bg;
            segPeriod.SetBounds(20, 216, cw, 44);
            segPeriod.SelectedChanged += delegate { RefreshEnergy(); };
            p.Controls.Add(segPeriod);

            int tw = (cw - 20) / 3;
            Tile(p, 20, tw, "Thời gian bật", out tOnVal, out tOnSub);
            Tile(p, 30 + tw, tw, "Điện tiêu thụ", out tKwhVal, out tKwhSub);
            Tile(p, 40 + tw * 2, tw, "Tiền điện", out tCostVal, out tCostSub);

            CardPanel saved = AddCard(p, 20, 382, cw, 70);
            saved.Fill = Theme.Blend(Theme.Accent, Theme.Bg, 0.08f);
            saved.Border = Theme.Blend(Theme.Accent, Theme.Bg, 0.28f);
            saved.BackColor = saved.Fill;
            saved.Radius = 12;
            IconBox bolt = new IconBox("bolt");
            bolt.IconColor = Theme.Accent;
            bolt.BackColor = saved.Fill;
            bolt.Size = new Size(22, 22);
            bolt.Location = new Point(18, 24);
            saved.Controls.Add(bolt);
            lblSavedTitle = AddLabel(saved, "", Theme.Semi(14), Theme.Text, 52, 14, cw - 66, 22);
            lblSavedSub = AddLabel(saved, "", Theme.F(12), Theme.Hex("#8FD9B6"), 52, 38, cw - 66, 20);

            Label note = AddLabel(p, "Số liệu là ước tính (sai lệch ±15–20%). Card đồ họa đo thật, phần còn lại tính theo tải CPU.",
                Theme.F(12.5f), Theme.Muted, 20, 556, cw - 150, 40);
            RoundButton edit = AddButton(p, "Sửa giá điện", null, W - 20 - 132, 558, 132, 36);
            edit.Font = Theme.Semi(13);
            edit.Radius = 8;
            edit.Click += delegate { ShowPage(PageAdvanced); };
        }

        private static string Hm(double secs)
        {
            long s = (long)secs;
            return (s / 3600) + "h" + ((s % 3600) / 60).ToString("00");
        }

        private void RefreshEnergy()
        {
            EnergyMeter m = app.Energy;
            if (m == null) return;
            Settings s = app.CurrentSettings;

            lblWatts.Text = Math.Round(m.TotalWatts).ToString("0") + " W";
            stack.Values = new[] { m.MonitorWatts, m.GpuWatts, m.CpuWatts, m.RestWatts };
            stack.Invalidate();
            lblMonW.Text = Math.Round(m.MonitorWatts) + " W";
            lblGpuW.Text = Math.Round(m.GpuWatts) + " W";
            lblCpuW.Text = Math.Round(m.CpuWatts) + " W";
            lblRestW.Text = Math.Round(m.RestWatts) + " W";
            lblGpuName.Text = m.GpuMeasured ? "Card đồ họa" : "Card (ước tính)";
            lblWattsNote.Text = m.DisplayOn ? "cập nhật mỗi giây" : "màn hình đang tắt";

            EnergyStats st = segPeriod.SelectedIndex == 0 ? m.Today() : (segPeriod.SelectedIndex == 1 ? m.ThisWeek() : m.ThisMonth());
            double kwh = st.Wh / 1000.0;
            tOnVal.Text = Hm(st.OnSeconds);
            tOnSub.Text = "để không " + Hm(st.IdleSeconds);
            tKwhVal.Text = kwh.ToString(kwh < 10 ? "N2" : "N1", Vi) + " kWh";
            tKwhSub.Text = st.OnSeconds > 60 ? "TB " + Math.Round(st.Wh / (st.OnSeconds / 3600.0)) + " W" : "TB –";
            tCostVal.Text = Math.Round(kwh * s.ElectricityPrice).ToString("N0", Vi) + " đ";
            tCostSub.Text = s.ElectricityPrice.ToString("N0", Vi) + " đ/kWh";

            string period = segPeriod.SelectedIndex == 0 ? "Hôm nay" : (segPeriod.SelectedIndex == 1 ? "Tuần này" : "Tháng này");
            double savedKwh = st.SavedWh / 1000.0;
            if (st.SavedSeconds > 0)
            {
                lblSavedTitle.Text = "Tiết kiệm nhờ tự tắt máy: " + Math.Round(savedKwh * s.ElectricityPrice).ToString("N0", Vi) + " đ";
                lblSavedSub.Text = period + " máy được tắt sớm " + Hm(st.SavedSeconds) + " · ≈ " + savedKwh.ToString("N2", Vi) + " kWh";
            }
            else
            {
                lblSavedTitle.Text = "Tiết kiệm nhờ tự tắt máy: chưa có";
                lblSavedSub.Text = "Sẽ được tính khi app tắt máy hoặc cho máy ngủ.";
            }
        }

        private void BuildLog(Panel p)
        {
            AddBack(p, "Nhật ký");
            CardPanel host = AddCard(p, 20, 98, W - 40, 432);
            txtLog = new TextBox();
            txtLog.Multiline = true;
            txtLog.ReadOnly = true;
            txtLog.ScrollBars = ScrollBars.Vertical;
            txtLog.BorderStyle = BorderStyle.None;
            txtLog.BackColor = Theme.Card;
            txtLog.ForeColor = Theme.Text2;
            txtLog.Font = new Font("Consolas", 12f, FontStyle.Regular, GraphicsUnit.Pixel);
            txtLog.SetBounds(12, 12, W - 40 - 24, 432 - 24);
            host.Controls.Add(txtLog);

            int bw = (W - 40 - 10) / 2;
            RoundButton clear = AddButton(p, "Xóa nhật ký", null, 20, 546, bw, 48);
            clear.ForeColor = Theme.Danger;
            clear.Click += delegate
            {
                if (MessageBox.Show(this, "Xóa toàn bộ nhật ký?", "AutoShutdown", MessageBoxButtons.YesNo, MessageBoxIcon.Question) == DialogResult.Yes)
                {
                    try { File.WriteAllText(Settings.LogPath, "", Encoding.UTF8); } catch { }
                    LoadLog();
                }
            };
            RoundButton folder = AddButton(p, "Mở thư mục", null, 30 + bw, 546, bw, 48);
            folder.Click += delegate { try { System.Diagnostics.Process.Start("explorer.exe", "\"" + Settings.Dir + "\""); } catch { } };
        }

        // ================================================================== điều hướng + nạp dữ liệu

        public void ShowPage(int index)
        {
            if (index < 0 || index >= pages.Length) return;
            if (index == PageSettings || index == PageAdvanced) LoadSettingsControls();
            if (index == PageLog) LoadLog();
            if (index == PageSchedule) LoadScheduleControls();
            for (int i = 0; i < pages.Length; i++) pages[i].Visible = i == index;
            nav.SelectedIndex = index == PageEnergy ? 2 : (index >= PageSettings ? 3 : index);
            RefreshStatus();
        }

        private void LoadSettingsControls()
        {
            Settings s = app.CurrentSettings;
            loading = true;
            try
            {
                stTimeout.Value = s.TimeoutMinutes;
                segAction.SelectedIndex = s.Action == IdleAction.Lock ? 2 : (s.Action == IdleAction.Shutdown ? 0 : 1);
                try { swAuto.Checked = Settings.AutoStart; } catch { }
                swPower.Checked = s.RespectPowerRequests;
                txtExclude.Text = s.ExcludedProcesses;
                swHours.Checked = s.UseActiveHours;
                stFrom.Value = s.ActiveFromHour;
                stTo.Value = s.ActiveToHour;
                stFrom.Enabled = stTo.Enabled = s.UseActiveHours;
                stWarn.Value = s.WarningSeconds;
                stPrice.Value = s.ElectricityPrice;
                stMonitor.Value = s.MonitorWatts;
            }
            finally { loading = false; }
            LoadHibernateControls();
        }

        private void LoadScheduleControls()
        {
            Settings s = app.CurrentSettings;
            if (s.ScheduleDaily) { spinner.Hour = s.ScheduleHour; spinner.Minute = s.ScheduleMinute; }
            swDaily.Checked = s.ScheduleDaily;
            spinner.Invalidate();
            UpdateSetAtText();
        }

        private void LoadLog()
        {
            try
            {
                if (!File.Exists(Settings.LogPath)) { txtLog.Text = "(chưa có nhật ký)"; return; }
                string[] lines = File.ReadAllLines(Settings.LogPath, Encoding.UTF8);
                StringBuilder sb = new StringBuilder();
                for (int i = lines.Length - 1; i >= Math.Max(0, lines.Length - 300); i--) sb.AppendLine(lines[i]);
                txtLog.Text = sb.Length == 0 ? "(trống)" : sb.ToString();
                txtLog.SelectionStart = 0;
                txtLog.ScrollToCaret();
            }
            catch (Exception ex) { txtLog.Text = "Không đọc được log: " + ex.Message; }
        }

        // ================================================================== cập nhật trạng thái

        public void RefreshStatus()
        {
            Settings s = app.CurrentSettings;
            uint idleSec = Native.IdleMilliseconds() / 1000;
            long total = (long)s.TimeoutMinutes * 60;
            string act = Settings.ActionText(s.Action);

            if (s.KeepAwake)
            {
                ring.Progress = 1;
                ring.RingColor = Theme.Accent;
                ring.TopText = "Giữ máy chạy"; ring.Big = "Đang bật"; ring.BottomText = "";
                ring.BigColor = Theme.Text;
                lblHint.Text = app.NextScheduled.HasValue
                    ? "Máy không ngủ, nhưng vẫn tắt theo hẹn giờ bên dưới."
                    : "Máy không ngủ và không tự tắt. Màn hình vẫn tắt được.";
            }
            else if (!s.Enabled)
            {
                ring.Progress = 0;
                ring.TopText = ""; ring.Big = "Đang tắt"; ring.BottomText = "";
                ring.BigColor = Theme.Muted;
                lblHint.Text = "Bật công tắc bên dưới để tự tắt máy khi không dùng.";
            }
            else if (app.IsPaused)
            {
                ring.Progress = 0;
                ring.TopText = "Tạm dừng đến"; ring.Big = app.PausedUntil.ToString("HH:mm"); ring.BottomText = "";
                ring.BigColor = Theme.Text;
                lblHint.Text = "Bấm \"Tiếp tục\" để chạy lại ngay.";
            }
            else if (app.BlockReason != null)
            {
                ring.Progress = 1;
                ring.RingColor = Theme.Amber;
                ring.TopText = "Đã đủ giờ"; ring.Big = "Đang chờ"; ring.BottomText = "";
                ring.BigColor = Theme.AmberText;
                lblHint.Text = "Chưa tắt vì " + app.BlockReason + ".";
            }
            else
            {
                long left = Math.Max(0, total - idleSec);
                ring.Progress = total > 0 ? Math.Min(1f, idleSec / (float)total) : 0;
                ring.RingColor = Theme.Accent;
                ring.TopText = act + " sau";
                ring.Big = TrayApp.FormatSpan(left);
                ring.BottomText = "nếu không dùng";
                ring.BigColor = Theme.Text;
                lblHint.Text = "Đụng chuột hoặc bàn phím là đếm lại từ đầu.";
            }
            ring.Invalidate();

            if (swEnabled.Checked != s.Enabled) swEnabled.Checked = s.Enabled;
            lblToggleSub.Text = s.KeepAwake && s.Enabled
                ? "Tạm ngưng vì đang giữ máy chạy"
                : "Sau " + FormatMinutes(s.TimeoutMinutes) + " · có báo trước " + s.WarningSeconds + " giây";
            if (swKeepAwake.Checked != s.KeepAwake) swKeepAwake.Checked = s.KeepAwake;
            btnPause.Text = app.IsPaused ? "Tiếp tục" : "Tạm dừng 1 giờ";
            btnPause.IconKind = app.IsPaused ? "play" : "pause";
            btnPause.Enabled = s.Enabled && !s.KeepAwake;
            btnPause.Invalidate();

            DateTime? next = app.NextScheduled;
            string bannerText = null;
            if (next.HasValue)
            {
                long secs = (long)Math.Max(0, (next.Value - DateTime.Now).TotalSeconds);
                bannerText = "Hẹn " + act.ToLower() + " lúc " + next.Value.ToString("HH:mm") +
                             (next.Value.Date != DateTime.Today ? " mai" : "") +
                             (app.NextScheduledIsDaily ? " (mỗi ngày)" : "") + " · còn " + HumanSpan(secs);
            }
            bannerOverview.Visible = bannerSchedule.Visible = bannerText != null;
            if (bannerText != null) lblBannerOverview.Text = lblBannerSchedule.Text = bannerText;

            if (pages[PageEnergy].Visible) RefreshEnergy();
        }

        private static string HumanSpan(long secs)
        {
            long h = secs / 3600, m = (secs % 3600) / 60;
            if (h > 0) return h + " giờ " + m + " phút";
            if (m > 0) return m + " phút";
            return secs + " giây";
        }

        private void OnClosing(object sender, FormClosingEventArgs e)
        {
            if (ReallyClose || e.CloseReason == CloseReason.WindowsShutDown) { refresh.Stop(); return; }
            e.Cancel = true;   // bấm X -> chỉ ẩn xuống khay
            Hide();
            app.NotifyHidden();
        }
    }
}
