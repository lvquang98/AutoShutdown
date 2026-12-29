using System;
using System.Diagnostics;
using System.Drawing;
using System.Windows.Forms;

namespace AutoShutdown
{
    internal sealed class TrayApp : ApplicationContext
    {
        private Settings settings;
        private readonly NotifyIcon tray;
        private readonly Timer timer;
        private readonly Timer screenOffDelay;
        private readonly ToolStripMenuItem miStatus;
        private readonly ToolStripMenuItem miPause;
        private readonly ToolStripMenuItem miKeepAwake;
        private readonly ToolStripMenuItem miSchedule;
        private readonly ToolStripMenuItem miCancelSchedule;
        private readonly Icon iconOn;
        private readonly Icon iconOff;
        private readonly MainForm mainForm;
        public readonly EnergyMeter Energy;

        private WarningForm warning;
        private bool waitingForUserReturn;   // đã kích hoạt, chờ người dùng quay lại mới đếm tiếp
        private DateTime pausedUntil = DateTime.MinValue;
        private string lastBlockReason;
        private bool hiddenTipShown;
        private DateTime lastTickAt = DateTime.UtcNow;
        private DateTime? resumedAt;          // máy vừa thức dậy mà chưa ai chạm chuột/phím

        // ---- Hẹn giờ tắt máy ----
        private DateTime? oneShotAt;          // hẹn một lần (sau N phút / lúc HH:mm)
        private DateTime nextDailyAt;         // lần kế tiếp của hẹn giờ hằng ngày
        private static readonly TimeSpan MissedGrace = TimeSpan.FromMinutes(5);

        // ---- API cho cửa sổ chính ----
        public Settings CurrentSettings { get { return settings; } }
        public bool IsPaused { get { return DateTime.Now < pausedUntil; } }
        public DateTime PausedUntil { get { return pausedUntil; } }
        public string BlockReason { get { return lastBlockReason; } }

        /// <summary>Tự tắt máy hoặc Giữ máy chạy đang bật: máy không ngủ, hai mục Ngủ / Ngủ đông bị khóa.</summary>
        public bool HoldsAwake { get { return settings.Enabled || settings.KeepAwake; } }

        /// <summary>
        /// Số mili-giây không dùng máy. Bộ đếm của Windows tính cả lúc máy ngủ, nên khi máy vừa thức dậy
        /// thì đếm lại từ đầu, để không báo tắt máy ngay.
        /// </summary>
        public uint IdleMs
        {
            get
            {
                uint idle = Native.IdleMilliseconds();
                if (!resumedAt.HasValue) return idle;
                double since = Math.Max(0, (DateTime.UtcNow - resumedAt.Value).TotalMilliseconds);
                if (idle <= since) { resumedAt = null; return idle; }
                return (uint)since;
            }
        }

        /// <summary>Thời điểm hẹn tắt máy gần nhất, null nếu không hẹn.</summary>
        public DateTime? NextScheduled
        {
            get
            {
                DateTime? d = settings.ScheduleDaily ? (DateTime?)nextDailyAt : null;
                if (oneShotAt.HasValue && (!d.HasValue || oneShotAt.Value < d.Value)) return oneShotAt;
                return d;
            }
        }

        public bool NextScheduledIsDaily
        {
            get { return settings.ScheduleDaily && NextScheduled.HasValue && NextScheduled.Value == nextDailyAt; }
        }

        public TrayApp(bool startHidden)
        {
            settings = Settings.Load();
            iconOn = Theme.MakeAppIcon(Theme.Accent);
            iconOff = Theme.MakeAppIcon(Theme.Muted);
            nextDailyAt = NextOccurrence(settings.ScheduleHour, settings.ScheduleMinute, DateTime.Now);

            // ---- menu khay (tối, gọn) ----
            ContextMenuStrip menu = new ContextMenuStrip();
            menu.Renderer = new DarkMenuRenderer();
            menu.BackColor = Theme.Card;
            menu.ShowImageMargin = false;
            menu.Font = Theme.F(14);
            menu.Padding = new Padding(4, 6, 4, 6);

            miStatus = MenuItem("...", null);
            miStatus.Enabled = false;
            miStatus.Font = Theme.Semi(14);
            ToolStripMenuItem miOpen = MenuItem("Mở AutoShutdown", delegate { ShowMain(AutoShutdown.MainForm.PageOverview); });
            miPause = MenuItem("Tạm dừng 1 giờ", delegate { TogglePause(); });

            miKeepAwake = MenuItem("Giữ máy chạy", delegate { SetKeepAwake(!settings.KeepAwake); });
            ToolStripMenuItem miScreenOff = MenuItem("Tắt màn hình ngay", delegate { TurnOffScreen(); });

            miSchedule = MenuItem("Hẹn giờ tắt máy", null);
            ToolStripDropDownMenu dd = (ToolStripDropDownMenu)miSchedule.DropDown;
            dd.Renderer = menu.Renderer;
            dd.BackColor = Theme.Card;
            dd.ShowImageMargin = false;
            dd.Font = menu.Font;
            foreach (int m in new[] { 15, 30, 60, 90, 120, 180 })
            {
                int minutes = m;
                miSchedule.DropDownItems.Add(MenuItem(
                    "Sau " + (minutes < 60 ? minutes + " phút" : (minutes / 60.0).ToString("0.#") + " giờ"),
                    delegate { ScheduleIn(minutes); }));
            }
            miSchedule.DropDownItems.Add(MenuItem("Chọn giờ khác...", delegate { ShowMain(AutoShutdown.MainForm.PageSchedule); }));
            miSchedule.DropDownItems.Add(new ToolStripSeparator());
            miCancelSchedule = MenuItem("Hủy hẹn giờ", delegate { CancelSchedule(); });
            miCancelSchedule.ForeColor = Theme.Danger;
            miSchedule.DropDownItems.Add(miCancelSchedule);

            ToolStripMenuItem miExit = MenuItem("Thoát app", delegate { ExitApp(); });
            miExit.ForeColor = Theme.Danger;

            menu.Items.Add(miStatus);
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add(miOpen);
            menu.Items.Add(miPause);
            menu.Items.Add(miSchedule);
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add(miKeepAwake);
            menu.Items.Add(miScreenOff);
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add(miExit);
            menu.Opening += delegate { RefreshUi(IdleMs); };

            tray = new NotifyIcon();
            tray.ContextMenuStrip = menu;
            tray.Visible = true;
            tray.MouseClick += delegate(object s, MouseEventArgs e) { if (e.Button == MouseButtons.Left) ShowMain(-1); };

            Energy = new EnergyMeter(delegate { return settings; });
            Microsoft.Win32.SystemEvents.SessionEnding += delegate { Energy.Save(); };
            Application.ApplicationExit += delegate { Energy.Save(); };

            mainForm = new MainForm(this, iconOn);

            // Chờ 1 giây rồi mới tắt màn hình, để cú nhả chuột sau khi bấm nút không làm màn hình sáng lại.
            screenOffDelay = new Timer();
            screenOffDelay.Interval = 1000;
            screenOffDelay.Tick += delegate
            {
                screenOffDelay.Stop();
                Logger.Write("Tắt màn hình.");
                Native.TurnOffDisplay(mainForm.Handle);
            };

            ApplyAwake();

            timer = new Timer();
            timer.Interval = 1000;
            timer.Tick += OnTick;
            timer.Start();

            RefreshUi(0);
            Logger.Write("Khởi động. Timeout=" + settings.TimeoutMinutes + " phút, tự tắt máy=" + (settings.Enabled ? "bật" : "tắt"));

            if (startHidden)
                tray.ShowBalloonTip(3000, "AutoShutdown đang chạy",
                    (settings.KeepAwake
                        ? "Đang giữ máy chạy, máy sẽ không ngủ."
                        : (settings.Enabled ? "Tắt máy sau " + settings.TimeoutMinutes + " phút không dùng." : "Tự tắt máy đang tắt.")) +
                    " Bấm icon để mở.", ToolTipIcon.Info);
            else
                ShowMain(AutoShutdown.MainForm.PageOverview);
        }

        private static ToolStripMenuItem MenuItem(string text, EventHandler onClick)
        {
            ToolStripMenuItem mi = onClick != null ? new ToolStripMenuItem(text, null, onClick) : new ToolStripMenuItem(text);
            mi.ForeColor = Theme.Text;
            mi.Padding = new Padding(6, 6, 6, 6);
            return mi;
        }

        // ------------------------------------------------------------------ vòng lặp chính

        private void OnTick(object sender, EventArgs e)
        {
            DateTime now = DateTime.UtcNow;
            if ((now - lastTickAt).TotalSeconds > 30) resumedAt = now;   // đồng hồ đứng lâu = máy vừa ngủ dậy
            lastTickAt = now;

            Energy.Tick(Native.IdleMilliseconds());
            uint idle = IdleMs;
            RefreshUi(idle);

            if (warning != null) return;
            if (CheckSchedule()) return;

            if (waitingForUserReturn)
            {
                if (idle < 5000) waitingForUserReturn = false;
                else return;
            }

            if (!settings.Enabled || IsPaused) return;
            if (idle < (uint)settings.TimeoutMinutes * 60000u) { lastBlockReason = null; return; }

            string reason = FindBlockReason();
            if (reason != null)
            {
                if (reason != lastBlockReason) Logger.Write("Đủ thời gian nhưng bỏ qua: " + reason);
                lastBlockReason = reason;
                return;
            }
            lastBlockReason = null;
            ShowWarningCore(false, "Máy sắp tắt vì không có ai dùng", true);
        }

        private string FindBlockReason()
        {
            if (!settings.InActiveHours(DateTime.Now))
                return "đang ngoài khung giờ " + settings.ActiveFromHour + "h–" + settings.ActiveToHour + "h";

            if (settings.RespectPowerRequests)
            {
                uint f = Native.OtherExecutionFlags(HoldsAwake);
                if ((f & Native.ES_DISPLAY_REQUIRED) != 0) return "có app đang giữ màn hình (xem video?)";
                if ((f & (Native.ES_SYSTEM_REQUIRED | Native.ES_AWAYMODE_REQUIRED)) != 0)
                    return "có app đang giữ máy thức (tải file?)";
            }

            foreach (string name in settings.ExcludedList())
            {
                Process[] ps = Process.GetProcessesByName(name);
                bool running = ps.Length > 0;
                foreach (Process p in ps) p.Dispose();
                if (running) return name + " đang chạy";
            }
            return null;
        }

        // ------------------------------------------------------------------ hẹn giờ

        /// <summary>Kiểm tra hẹn giờ; trả về true nếu đã bật cảnh báo.</summary>
        private bool CheckSchedule()
        {
            DateTime now = DateTime.Now;
            if (oneShotAt.HasValue && now >= oneShotAt.Value)
            {
                DateTime at = oneShotAt.Value;
                oneShotAt = null;
                if (now - at > MissedGrace)
                {
                    Logger.Write("Bỏ qua hẹn giờ " + at.ToString("HH:mm") + " vì máy ngủ/tắt lúc đó.");
                    return false;
                }
                ShowWarningCore(false, "Đến giờ hẹn tắt máy (" + at.ToString("HH:mm") + ")", false);
                return true;
            }
            if (settings.ScheduleDaily && now >= nextDailyAt)
            {
                DateTime at = nextDailyAt;
                nextDailyAt = NextOccurrence(settings.ScheduleHour, settings.ScheduleMinute, now.AddMinutes(1));
                if (now - at > MissedGrace)
                {
                    Logger.Write("Bỏ qua hẹn giờ hằng ngày " + at.ToString("HH:mm") + " vì máy ngủ/tắt lúc đó.");
                    return false;
                }
                ShowWarningCore(false, "Đến giờ hẹn tắt máy (" + at.ToString("HH:mm") + ")", false);
                return true;
            }
            return false;
        }

        private static DateTime NextOccurrence(int hour, int minute, DateTime from)
        {
            DateTime t = from.Date.AddHours(hour).AddMinutes(minute);
            return t > from ? t : t.AddDays(1);
        }

        public void ScheduleIn(int minutes)
        {
            oneShotAt = DateTime.Now.AddMinutes(minutes);
            Logger.Write("Hẹn giờ: Tắt máy lúc " + oneShotAt.Value.ToString("HH:mm dd/MM"));
            tray.ShowBalloonTip(2500, "Đã hẹn giờ",
                "Tắt máy lúc " + oneShotAt.Value.ToString("HH:mm") + ".", ToolTipIcon.Info);
            RefreshUi(IdleMs);
        }

        public void ScheduleAt(int hour, int minute, bool daily)
        {
            if (daily)
            {
                settings.ScheduleDaily = true;
                settings.ScheduleHour = hour;
                settings.ScheduleMinute = minute;
                SaveSettings();
                oneShotAt = null;
                Logger.Write(string.Format("Hẹn giờ hằng ngày lúc {0:00}:{1:00}", hour, minute));
            }
            else
            {
                oneShotAt = NextOccurrence(hour, minute, DateTime.Now);
                Logger.Write("Hẹn giờ một lần lúc " + oneShotAt.Value.ToString("HH:mm dd/MM"));
            }
            RefreshUi(IdleMs);
        }

        public void CancelSchedule()
        {
            bool had = oneShotAt.HasValue || settings.ScheduleDaily;
            oneShotAt = null;
            if (settings.ScheduleDaily)
            {
                settings.ScheduleDaily = false;
                SaveSettings();
            }
            if (had) Logger.Write("Hủy hẹn giờ.");
            RefreshUi(IdleMs);
        }

        // ------------------------------------------------------------------ cảnh báo + thực hiện

        public void ShowWarning(bool isTest)
        {
            ShowWarningCore(isTest, "Máy sắp tắt vì không có ai dùng", true);
        }

        private void ShowWarningCore(bool isTest, string reason, bool cancelOnInput)
        {
            if (warning != null) { warning.Activate(); return; }
            warning = new WarningForm(settings.WarningSeconds, isTest, reason, cancelOnInput);
            warning.Icon = iconOn;
            warning.Finished += delegate(WarningForm.Result r)
            {
                warning = null;
                if (r == WarningForm.Result.Cancelled)
                {
                    Logger.Write((isTest ? "[Thử] " : "") + "Người dùng hủy.");
                    return;
                }
                if (isTest)
                {
                    Logger.Write("[Thử] Hết giờ – sẽ tắt máy (không thực hiện).");
                    tray.ShowBalloonTip(3000, "AutoShutdown", "Thử xong – máy không bị tắt.", ToolTipIcon.Info);
                    return;
                }
                waitingForUserReturn = true;
                ShutDownNow();
            };
            warning.Show();
        }

        private void ShutDownNow()
        {
            Logger.Write("Thực hiện: Tắt máy");
            Energy.MarkPowerOff();
            try
            {
                ProcessStartInfo psi = new ProcessStartInfo("shutdown.exe", "/s /t 0");
                psi.CreateNoWindow = true;
                psi.UseShellExecute = false;
                Process.Start(psi);
            }
            catch (Exception ex)
            {
                Logger.Write("Lỗi khi thực hiện: " + ex.Message);
            }
        }

        // ------------------------------------------------------------------ điều khiển

        /// <summary>Lưu cài đặt hiện tại (cửa sổ chính gọi sau mỗi thay đổi – tự lưu).</summary>
        public void SaveSettings()
        {
            try { settings.Save(); } catch (Exception ex) { Logger.Write("Lỗi lưu settings: " + ex.Message); }
            nextDailyAt = NextOccurrence(settings.ScheduleHour, settings.ScheduleMinute, DateTime.Now);
            lastBlockReason = null;
            RefreshUi(IdleMs);
        }

        /// <summary>Tự tắt máy khi không dùng. Bật thì máy thức đến giờ tắt, và Giữ máy chạy tự tắt.</summary>
        public void SetEnabled(bool on)
        {
            if (settings.Enabled == on) return;
            settings.Enabled = on;
            if (on) settings.KeepAwake = false;
            pausedUntil = DateTime.MinValue;
            ApplyAwake();
            SaveSettings();
            Logger.Write(on ? "Bật tự tắt máy." : "Tắt tự tắt máy.");
        }

        public void TogglePause()
        {
            pausedUntil = IsPaused ? DateTime.MinValue : DateTime.Now.AddHours(1);
            Logger.Write(IsPaused ? "Tạm dừng đến " + pausedUntil.ToString("HH:mm") : "Tiếp tục.");
            RefreshUi(IdleMs);
        }

        /// <summary>
        /// Giữ máy chạy: máy không ngủ và không tự tắt, nên Tự tắt máy tự tắt theo (tắt Giữ máy chạy không bật lại).
        /// Hẹn giờ tắt máy vẫn chạy. Không đụng vào cài đặt nguồn của Windows, nên tắt đi là mọi thứ về như cũ.
        /// </summary>
        public void SetKeepAwake(bool on)
        {
            if (settings.KeepAwake == on) return;
            settings.KeepAwake = on;
            if (on) { settings.Enabled = false; pausedUntil = DateTime.MinValue; }
            ApplyAwake();
            SaveSettings();
            Logger.Write(on ? "Bật giữ máy chạy." : "Tắt giữ máy chạy.");
        }

        private void ApplyAwake()
        {
            if (!Native.KeepSystemAwake(HoldsAwake))
                Logger.Write("Lỗi: Windows không nhận lệnh " + (HoldsAwake ? "giữ" : "thôi giữ") + " máy thức.");
        }

        public void TurnOffScreen()
        {
            screenOffDelay.Stop();
            screenOffDelay.Start();
        }

        public void NotifyHidden()
        {
            if (hiddenTipShown) return;
            hiddenTipShown = true;
            tray.ShowBalloonTip(2500, "AutoShutdown vẫn đang chạy",
                "App chạy ngầm dưới khay. Bấm icon để mở lại.", ToolTipIcon.Info);
        }

        /// <summary>Mở cửa sổ chính; page = -1 giữ nguyên trang đang xem.</summary>
        private void ShowMain(int page)
        {
            if (page >= 0) mainForm.ShowPage(page);
            mainForm.RefreshStatus();
            if (!mainForm.Visible) mainForm.Show();
            if (mainForm.WindowState == FormWindowState.Minimized) mainForm.WindowState = FormWindowState.Normal;
            mainForm.Activate();
        }

        // ------------------------------------------------------------------ UI khay

        private void RefreshUi(uint idleMs)
        {
            bool active = settings.Enabled && !IsPaused;
            tray.Icon = active ? iconOn : iconOff;

            string state;
            if (settings.KeepAwake) state = "Đang giữ máy chạy";
            else if (!settings.Enabled) state = "Tự tắt máy đang tắt";
            else if (IsPaused) state = "Tạm dừng đến " + pausedUntil.ToString("HH:mm");
            else if (lastBlockReason != null) state = "Đang chờ: " + lastBlockReason;
            else
            {
                long left = (long)settings.TimeoutMinutes * 60 - idleMs / 1000;
                if (left < 0) left = 0;
                state = "Tắt máy sau " + FormatSpan(left);
            }
            miStatus.Text = state;
            miPause.Text = IsPaused ? "Tiếp tục ngay" : "Tạm dừng 1 giờ";
            miPause.Enabled = settings.Enabled;
            miKeepAwake.Text = settings.KeepAwake ? "Thôi giữ máy chạy" : "Giữ máy chạy";

            DateTime? next = NextScheduled;
            miSchedule.Text = next.HasValue
                ? "Hẹn giờ: " + next.Value.ToString("HH:mm") + " (còn " +
                  FormatSpan((long)Math.Max(0, (next.Value - DateTime.Now).TotalSeconds)) + ")"
                : "Hẹn giờ tắt máy";
            miCancelSchedule.Enabled = next.HasValue;

            string tip = "AutoShutdown – " + state + (next.HasValue ? " · hẹn " + next.Value.ToString("HH:mm") : "");
            tray.Text = tip.Length > 63 ? tip.Substring(0, 60) + "..." : tip; // giới hạn 63 ký tự
        }

        public static string FormatSpan(long seconds)
        {
            if (seconds >= 3600) return string.Format("{0}h{1:00}", seconds / 3600, (seconds % 3600) / 60);
            return string.Format("{0}:{1:00}", seconds / 60, seconds % 60);
        }

        private void ExitApp()
        {
            Logger.Write("Thoát.");
            timer.Stop();
            screenOffDelay.Stop();
            Native.KeepSystemAwake(false);
            Energy.Dispose();
            if (warning != null) warning.Close();
            mainForm.ReallyClose = true;
            mainForm.Close();
            tray.Visible = false;
            tray.Dispose();
            ExitThread();
        }
    }
}
