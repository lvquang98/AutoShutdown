using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows.Forms;

namespace AutoShutdown
{
    /// <summary>Số liệu điện năng của một ngày (hoặc tổng nhiều ngày).</summary>
    internal sealed class EnergyStats
    {
        public double OnSeconds;      // thời gian máy bật
        public double IdleSeconds;    // trong đó: thời gian để không (> 1 phút không thao tác)
        public double Wh;             // điện tiêu thụ
        public double SavedSeconds;   // thời gian máy được tắt sớm nhờ app
        public double SavedWh;        // điện tiết kiệm được

        public void Add(EnergyStats o)
        {
            OnSeconds += o.OnSeconds; IdleSeconds += o.IdleSeconds; Wh += o.Wh;
            SavedSeconds += o.SavedSeconds; SavedWh += o.SavedWh;
        }
    }

    /// <summary>
    /// Ước tính công suất tiêu thụ của máy mỗi giây và cộng dồn theo ngày.
    ///
    ///   W = (GPU đo thật qua nvidia-smi + CPU ≈ 8 W + tải × (TDP − 8) + nền 30 W) × 1,15 hao hụt nguồn
    ///       + màn hình (chỉ khi đang sáng)
    ///
    /// Tiết kiệm: từ lúc app tắt / cho máy ngủ đến lúc máy chạy lại × công suất lúc để không, tối đa 12 giờ mỗi lần.
    /// </summary>
    internal sealed class EnergyMeter : IDisposable
    {
        public const double BaseWatts = 30;          // mainboard, RAM, ổ cứng, quạt
        public const double CpuIdleWatts = 8;
        public const double CpuMaxWatts = 65;        // TDP i5-11400F (có thể đổi trong settings.ini)
        public const double PsuLoss = 1.15;          // hiệu suất bộ nguồn ~87%
        public const double GpuFallbackWatts = 15;   // khi không đọc được nvidia-smi
        public static readonly TimeSpan SavedCap = TimeSpan.FromHours(12);

        private static readonly string DataPath = Path.Combine(Settings.Dir, "energy.csv");
        private static readonly string StatePath = Path.Combine(Settings.Dir, "energy-state.ini");

        private readonly Dictionary<string, EnergyStats> days = new Dictionary<string, EnergyStats>();
        private readonly GpuReader gpu = new GpuReader();
        private readonly DisplayWatcher display = new DisplayWatcher();
        private Func<Settings> settings;

        private ulong lastIdle, lastKernel, lastUser;
        private DateTime lastTick = DateTime.MinValue;
        private DateTime lastSave = DateTime.Now;
        private double idleAvgWatts = 85;            // công suất trung bình lúc để không (dùng tính tiết kiệm)
        private DateTime? pendingOff;                 // lúc app tắt máy / cho máy ngủ, chờ máy chạy lại
        private DateTime lastBoot = DateTime.MinValue;

        // ---- giá trị tức thời cho giao diện ----
        public double GpuWatts, CpuWatts, MonitorWatts, RestWatts, TotalWatts;
        public bool GpuMeasured { get { return gpu.Available; } }
        public bool DisplayOn { get { return display.On; } }

        public EnergyMeter(Func<Settings> settingsProvider)
        {
            settings = settingsProvider;
            Load();
            ReadCpuTimes(out lastIdle, out lastKernel, out lastUser);
            gpu.Start();
            HandleBoot();
        }

        // ================================================================== đo mỗi giây

        public void Tick(uint idleMs)
        {
            DateTime now = DateTime.Now;
            Settings s = settings();

            // --- CPU: tải từ GetSystemTimes ---
            ulong idle, kernel, user;
            double load = 0;
            if (ReadCpuTimes(out idle, out kernel, out user))
            {
                ulong total = (kernel - lastKernel) + (user - lastUser);
                ulong dIdle = idle - lastIdle;
                if (total > 0) load = Math.Max(0, Math.Min(1, 1.0 - dIdle / (double)total));
                lastIdle = idle; lastKernel = kernel; lastUser = user;
            }

            GpuWatts = gpu.Available ? gpu.Watts : GpuFallbackWatts;
            CpuWatts = CpuIdleWatts + load * (s.CpuMaxWatts - CpuIdleWatts);
            double inside = (GpuWatts + CpuWatts + BaseWatts) * PsuLoss;
            RestWatts = inside - GpuWatts - CpuWatts;          // nền + hao hụt nguồn
            MonitorWatts = display.On ? s.MonitorWatts : 0.5;
            TotalWatts = inside + MonitorWatts;

            if (lastTick == DateTime.MinValue) { lastTick = now; return; }
            double dt = (now - lastTick).TotalSeconds;
            DateTime prev = lastTick;
            lastTick = now;

            if (dt > 30)
            {
                // Máy vừa ngủ / ngủ đông rồi chạy lại: khoảng trống không tính tiêu thụ.
                if (pendingOff.HasValue) CreditSaved(pendingOff.Value, now);
                return;
            }
            if (dt <= 0) return;

            // Lệnh tắt máy đã chạy mà máy vẫn bật quá 3 phút (bị hủy vì còn file chưa lưu…) -> bỏ đánh dấu.
            if (pendingOff.HasValue && (now - pendingOff.Value).TotalMinutes > 3) { pendingOff = null; SaveState(); }

            EnergyStats d = Day(now);
            d.OnSeconds += dt;
            d.Wh += TotalWatts * dt / 3600.0;
            if (idleMs > 60000)
            {
                d.IdleSeconds += dt;
                idleAvgWatts = idleAvgWatts * 0.995 + TotalWatts * 0.005;   // trung bình trượt lúc để không
            }

            if ((now - lastSave).TotalSeconds >= 60) Save();
        }

        /// <summary>Gọi ngay trước khi app tắt máy / cho máy ngủ / ngủ đông.</summary>
        public void MarkPowerOff()
        {
            pendingOff = DateTime.Now;
            Save();
        }

        private void CreditSaved(DateTime offAt, DateTime backAt)
        {
            pendingOff = null;
            TimeSpan off = backAt - offAt;
            if (off.TotalSeconds <= 0) { SaveState(); return; }
            if (off > SavedCap) off = SavedCap;
            EnergyStats d = Day(offAt);
            d.SavedSeconds += off.TotalSeconds;
            d.SavedWh += idleAvgWatts * off.TotalHours;
            Logger.Write(string.Format("Tiết kiệm: máy tắt {0:0.0} giờ ≈ {1:0.00} kWh", off.TotalHours, idleAvgWatts * off.TotalHours / 1000));
            Save();
        }

        /// <summary>Lần chạy đầu sau khi khởi động máy: bù khoảng từ lúc bật máy tới lúc app chạy, và tính tiết kiệm nếu app đã tắt máy lần trước.</summary>
        private void HandleBoot()
        {
            DateTime now = DateTime.Now;
            DateTime boot = now - TimeSpan.FromMilliseconds(GetTickCount64());
            bool newBoot = Math.Abs((boot - lastBoot).TotalMinutes) > 2;
            if (!newBoot) return;

            if (pendingOff.HasValue && boot > pendingOff.Value) CreditSaved(pendingOff.Value, boot);

            TimeSpan gap = now - boot;
            if (gap.TotalSeconds > 0 && gap.TotalMinutes < 30)
            {
                EnergyStats d = Day(now);
                d.OnSeconds += gap.TotalSeconds;
                d.Wh += idleAvgWatts * gap.TotalHours;
            }
            lastBoot = boot;
            Save();
        }

        // ================================================================== thống kê

        private EnergyStats Day(DateTime t)
        {
            string key = t.ToString("yyyy-MM-dd");
            EnergyStats d;
            if (!days.TryGetValue(key, out d)) { d = new EnergyStats(); days[key] = d; }
            return d;
        }

        /// <summary>Tổng từ ngày from đến hết ngày to.</summary>
        public EnergyStats Range(DateTime from, DateTime to)
        {
            EnergyStats sum = new EnergyStats();
            for (DateTime d = from.Date; d <= to.Date; d = d.AddDays(1))
            {
                EnergyStats x;
                if (days.TryGetValue(d.ToString("yyyy-MM-dd"), out x)) sum.Add(x);
            }
            return sum;
        }

        public EnergyStats Today() { return Range(DateTime.Today, DateTime.Today); }

        public EnergyStats ThisWeek()
        {
            int offset = ((int)DateTime.Today.DayOfWeek + 6) % 7;   // tuần bắt đầu thứ Hai
            return Range(DateTime.Today.AddDays(-offset), DateTime.Today);
        }

        public EnergyStats ThisMonth() { return Range(new DateTime(DateTime.Today.Year, DateTime.Today.Month, 1), DateTime.Today); }

        // ================================================================== lưu / đọc

        private void Load()
        {
            try
            {
                if (File.Exists(DataPath))
                {
                    foreach (string line in File.ReadAllLines(DataPath, Encoding.UTF8))
                    {
                        string[] p = line.Split(',');
                        if (p.Length < 6 || p[0] == "date") continue;
                        EnergyStats d = new EnergyStats();
                        d.OnSeconds = P(p[1]); d.IdleSeconds = P(p[2]); d.Wh = P(p[3]);
                        d.SavedSeconds = P(p[4]); d.SavedWh = P(p[5]);
                        days[p[0]] = d;
                    }
                }
                if (File.Exists(StatePath))
                {
                    foreach (string line in File.ReadAllLines(StatePath, Encoding.UTF8))
                    {
                        int eq = line.IndexOf('=');
                        if (eq <= 0) continue;
                        string k = line.Substring(0, eq), v = line.Substring(eq + 1);
                        long ticks;
                        if (k == "PendingOff" && long.TryParse(v, out ticks) && ticks > 0) pendingOff = new DateTime(ticks);
                        if (k == "LastBoot" && long.TryParse(v, out ticks)) lastBoot = new DateTime(ticks);
                        if (k == "IdleAvgWatts") { double w = P(v); if (w > 5 && w < 1000) idleAvgWatts = w; }
                    }
                }
            }
            catch (Exception e) { Logger.Write("Lỗi đọc dữ liệu điện năng: " + e.Message); }
        }

        public void Save()
        {
            lastSave = DateTime.Now;
            try
            {
                Directory.CreateDirectory(Settings.Dir);
                StringBuilder sb = new StringBuilder();
                sb.AppendLine("date,on_seconds,idle_seconds,wh,saved_seconds,saved_wh");
                List<string> keys = new List<string>(days.Keys);
                keys.Sort(StringComparer.Ordinal);
                foreach (string k in keys)
                {
                    EnergyStats d = days[k];
                    sb.AppendLine(string.Join(",", new[] { k, F(d.OnSeconds), F(d.IdleSeconds), F(d.Wh), F(d.SavedSeconds), F(d.SavedWh) }));
                }
                string tmp = DataPath + ".tmp";
                File.WriteAllText(tmp, sb.ToString(), Encoding.UTF8);
                if (File.Exists(DataPath)) File.Replace(tmp, DataPath, null); else File.Move(tmp, DataPath);
            }
            catch (Exception e) { Logger.Write("Lỗi lưu dữ liệu điện năng: " + e.Message); }
            SaveState();
        }

        private void SaveState()
        {
            try
            {
                File.WriteAllText(StatePath,
                    "PendingOff=" + (pendingOff.HasValue ? pendingOff.Value.Ticks : 0) + Environment.NewLine +
                    "LastBoot=" + lastBoot.Ticks + Environment.NewLine +
                    "IdleAvgWatts=" + F(idleAvgWatts) + Environment.NewLine, Encoding.UTF8);
            }
            catch { }
        }

        private static double P(string s)
        {
            double v;
            return double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out v) ? v : 0;
        }

        private static string F(double v) { return v.ToString("0.###", CultureInfo.InvariantCulture); }

        public void Dispose()
        {
            Save();
            gpu.Stop();
            display.Dispose();
        }

        // ================================================================== Win32

        [DllImport("kernel32.dll")]
        private static extern bool GetSystemTimes(out long idle, out long kernel, out long user);

        [DllImport("kernel32.dll")]
        private static extern ulong GetTickCount64();

        private static bool ReadCpuTimes(out ulong idle, out ulong kernel, out ulong user)
        {
            long i, k, u;
            bool ok = GetSystemTimes(out i, out k, out u);
            idle = (ulong)i; kernel = (ulong)k; user = (ulong)u;
            return ok;
        }
    }

    /// <summary>Đọc công suất card NVIDIA bằng nvidia-smi trên luồng nền (3 giây/lần).</summary>
    internal sealed class GpuReader
    {
        private volatile bool running;
        private volatile bool available;
        private double watts;
        private Thread thread;

        public bool Available { get { return available; } }
        public double Watts { get { return Interlocked.CompareExchange(ref watts, 0, 0); } }

        public void Start()
        {
            running = true;
            thread = new Thread(Loop);
            thread.IsBackground = true;
            thread.Priority = ThreadPriority.BelowNormal;
            thread.Start();
        }

        public void Stop() { running = false; }

        private void Loop()
        {
            int failures = 0;
            while (running && failures < 5)
            {
                double w;
                if (Query(out w)) { Interlocked.Exchange(ref watts, w); available = true; failures = 0; }
                else { failures++; if (failures >= 3) available = false; }
                Thread.Sleep(3000);
            }
        }

        private static bool Query(out double w)
        {
            w = 0;
            try
            {
                ProcessStartInfo psi = new ProcessStartInfo("nvidia-smi", "--query-gpu=power.draw --format=csv,noheader,nounits");
                psi.CreateNoWindow = true;
                psi.UseShellExecute = false;
                psi.RedirectStandardOutput = true;
                using (Process p = Process.Start(psi))
                {
                    string output = p.StandardOutput.ReadToEnd();
                    if (!p.WaitForExit(3000)) { try { p.Kill(); } catch { } return false; }
                    double sum = 0; bool any = false;
                    foreach (string line in output.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries))
                    {
                        double v;
                        if (double.TryParse(line.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out v)) { sum += v; any = true; }
                    }
                    w = sum;
                    return any;
                }
            }
            catch { return false; }
        }
    }

    /// <summary>Theo dõi màn hình đang sáng hay tắt (GUID_CONSOLE_DISPLAY_STATE).</summary>
    internal sealed class DisplayWatcher : NativeWindow, IDisposable
    {
        private static Guid ConsoleDisplayState = new Guid("6FE69556-704A-47A0-8F24-C28D936FDA47");
        private const int WM_POWERBROADCAST = 0x0218;
        private const int PBT_POWERSETTINGCHANGE = 0x8013;
        private IntPtr notify;
        public volatile bool On = true;

        [DllImport("user32.dll")]
        private static extern IntPtr RegisterPowerSettingNotification(IntPtr hRecipient, ref Guid PowerSettingGuid, int Flags);

        [DllImport("user32.dll")]
        private static extern bool UnregisterPowerSettingNotification(IntPtr handle);

        public DisplayWatcher()
        {
            CreateHandle(new CreateParams());
            notify = RegisterPowerSettingNotification(Handle, ref ConsoleDisplayState, 0);
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == WM_POWERBROADCAST && m.WParam.ToInt32() == PBT_POWERSETTINGCHANGE && m.LParam != IntPtr.Zero)
            {
                Guid g = (Guid)Marshal.PtrToStructure(m.LParam, typeof(Guid));
                if (g == ConsoleDisplayState)
                {
                    int state = Marshal.ReadInt32(m.LParam, 20);   // 0 tắt, 1 sáng, 2 mờ
                    On = state != 0;
                }
            }
            base.WndProc(ref m);
        }

        public void Dispose()
        {
            if (notify != IntPtr.Zero) { UnregisterPowerSettingNotification(notify); notify = IntPtr.Zero; }
            DestroyHandle();
        }
    }
}
