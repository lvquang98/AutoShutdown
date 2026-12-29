using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using Microsoft.Win32;

namespace AutoShutdown
{
    internal enum IdleAction { Shutdown, Sleep, Hibernate, Lock }

    internal sealed class Settings
    {
        public bool Enabled = true;
        public int TimeoutMinutes = 30;
        public int WarningSeconds = 60;
        public IdleAction Action = IdleAction.Shutdown;
        public bool RespectPowerRequests = true;   // không tắt khi đang xem video / tải file...
        public string ExcludedProcesses = "";       // vd: obs64, steam (phân cách bằng dấu phẩy)
        public bool UseActiveHours = false;         // chỉ tự tắt trong khung giờ
        public int ActiveFromHour = 23;
        public int ActiveToHour = 7;
        public bool KeepAwake = false;               // giữ máy chạy: không ngủ, tạm ngưng tự tắt máy
        public bool ScheduleDaily = false;           // hẹn giờ tắt máy lặp lại mỗi ngày
        public int ScheduleHour = 23;
        public int ScheduleMinute = 0;
        public int ElectricityPrice = 3000;          // đ/kWh
        public int MonitorWatts = 25;                // GIGABYTE G27F ~25 W khi bật
        public int CpuMaxWatts = 65;                 // TDP CPU (i5-11400F: 65 W)
        public int HibernateMinutes = 60;            // số phút dùng khi bật "ngủ đông khi máy ngủ lâu" (cài vào Windows)

        public static readonly string Dir = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "AutoShutdown");
        public static readonly string FilePath = Path.Combine(Dir, "settings.ini");
        public static readonly string LogPath = Path.Combine(Dir, "log.txt");

        private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
        private const string RunName = "AutoShutdown";

        // Tên cũ của app (trước khi đổi tên) – dùng để chuyển dữ liệu sang tên mới.
        private const string LegacyName = "IdleGuard";

        /// <summary>
        /// Chuyển cài đặt, nhật ký và mục khởi động cùng Windows từ tên cũ (IdleGuard) sang tên mới.
        /// Chỉ chạy một lần: khi thư mục dữ liệu mới chưa tồn tại.
        /// </summary>
        public static void MigrateLegacy()
        {
            try
            {
                string oldDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), LegacyName);
                if (Directory.Exists(oldDir) && !Directory.Exists(Dir))
                {
                    Directory.CreateDirectory(Dir);
                    foreach (string name in new[] { "settings.ini", "log.txt" })
                    {
                        string src = Path.Combine(oldDir, name);
                        if (File.Exists(src)) File.Copy(src, Path.Combine(Dir, name), false);
                    }
                    Logger.Write("Đã chuyển dữ liệu từ " + oldDir);
                }

                using (RegistryKey k = Registry.CurrentUser.OpenSubKey(RunKey, true))
                {
                    if (k != null && k.GetValue(LegacyName) != null)
                    {
                        k.DeleteValue(LegacyName);
                        k.SetValue(RunName, "\"" + System.Windows.Forms.Application.ExecutablePath + "\" --tray");
                    }
                }
            }
            catch (Exception e)
            {
                Logger.Write("Lỗi chuyển dữ liệu cũ: " + e.Message);
            }
        }

        public static Settings Load()
        {
            Settings s = new Settings();
            try
            {
                if (!File.Exists(FilePath)) return s;
                Dictionary<string, string> kv = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                foreach (string raw in File.ReadAllLines(FilePath, Encoding.UTF8))
                {
                    string line = raw.Trim();
                    if (line.Length == 0 || line.StartsWith("#")) continue;
                    int eq = line.IndexOf('=');
                    if (eq <= 0) continue;
                    kv[line.Substring(0, eq).Trim()] = line.Substring(eq + 1).Trim();
                }
                s.Enabled = GetBool(kv, "Enabled", s.Enabled);
                s.TimeoutMinutes = Clamp(GetInt(kv, "TimeoutMinutes", s.TimeoutMinutes), 1, 1440);
                s.WarningSeconds = Clamp(GetInt(kv, "WarningSeconds", s.WarningSeconds), 5, 600);
                string act;
                IdleAction parsed;
                if (kv.TryGetValue("Action", out act) && Enum.TryParse(act, true, out parsed)) s.Action = parsed;
                s.RespectPowerRequests = GetBool(kv, "RespectPowerRequests", s.RespectPowerRequests);
                string ex;
                if (kv.TryGetValue("ExcludedProcesses", out ex)) s.ExcludedProcesses = ex;
                s.UseActiveHours = GetBool(kv, "UseActiveHours", s.UseActiveHours);
                s.ActiveFromHour = Clamp(GetInt(kv, "ActiveFromHour", s.ActiveFromHour), 0, 23);
                s.ActiveToHour = Clamp(GetInt(kv, "ActiveToHour", s.ActiveToHour), 0, 23);
                s.KeepAwake = GetBool(kv, "KeepAwake", s.KeepAwake);
                s.ScheduleDaily = GetBool(kv, "ScheduleDaily", s.ScheduleDaily);
                s.ScheduleHour = Clamp(GetInt(kv, "ScheduleHour", s.ScheduleHour), 0, 23);
                s.ScheduleMinute = Clamp(GetInt(kv, "ScheduleMinute", s.ScheduleMinute), 0, 59);
                s.ElectricityPrice = Clamp(GetInt(kv, "ElectricityPrice", s.ElectricityPrice), 100, 20000);
                s.MonitorWatts = Clamp(GetInt(kv, "MonitorWatts", s.MonitorWatts), 0, 300);
                s.CpuMaxWatts = Clamp(GetInt(kv, "CpuMaxWatts", s.CpuMaxWatts), 15, 400);
                s.HibernateMinutes = Clamp(GetInt(kv, "HibernateMinutes", s.HibernateMinutes), 15, 1440);
            }
            catch (Exception e)
            {
                Logger.Write("Lỗi đọc settings: " + e.Message);
            }
            return s;
        }

        public void Save()
        {
            Directory.CreateDirectory(Dir);
            StringBuilder sb = new StringBuilder();
            sb.AppendLine("# AutoShutdown settings");
            sb.AppendLine("Enabled=" + Enabled);
            sb.AppendLine("TimeoutMinutes=" + TimeoutMinutes);
            sb.AppendLine("WarningSeconds=" + WarningSeconds);
            sb.AppendLine("Action=" + Action);
            sb.AppendLine("RespectPowerRequests=" + RespectPowerRequests);
            sb.AppendLine("ExcludedProcesses=" + ExcludedProcesses);
            sb.AppendLine("UseActiveHours=" + UseActiveHours);
            sb.AppendLine("ActiveFromHour=" + ActiveFromHour);
            sb.AppendLine("ActiveToHour=" + ActiveToHour);
            sb.AppendLine("KeepAwake=" + KeepAwake);
            sb.AppendLine("ScheduleDaily=" + ScheduleDaily);
            sb.AppendLine("ScheduleHour=" + ScheduleHour);
            sb.AppendLine("ScheduleMinute=" + ScheduleMinute);
            sb.AppendLine("ElectricityPrice=" + ElectricityPrice);
            sb.AppendLine("MonitorWatts=" + MonitorWatts);
            sb.AppendLine("CpuMaxWatts=" + CpuMaxWatts);
            sb.AppendLine("HibernateMinutes=" + HibernateMinutes);
            File.WriteAllText(FilePath, sb.ToString(), Encoding.UTF8);
        }

        public string[] ExcludedList()
        {
            List<string> list = new List<string>();
            foreach (string p in ExcludedProcesses.Split(new[] { ',', ';' }, StringSplitOptions.RemoveEmptyEntries))
            {
                string name = p.Trim();
                if (name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
                    name = name.Substring(0, name.Length - 4);
                if (name.Length > 0) list.Add(name);
            }
            return list.ToArray();
        }

        public bool InActiveHours(DateTime now)
        {
            if (!UseActiveHours) return true;
            int h = now.Hour;
            if (ActiveFromHour == ActiveToHour) return true;
            if (ActiveFromHour < ActiveToHour) return h >= ActiveFromHour && h < ActiveToHour;
            return h >= ActiveFromHour || h < ActiveToHour; // khung qua nửa đêm, vd 23h -> 7h
        }

        public static string ActionText(IdleAction a)
        {
            switch (a)
            {
                case IdleAction.Sleep: return "Ngủ";
                case IdleAction.Hibernate: return "Ngủ đông";
                case IdleAction.Lock: return "Khóa máy";
                default: return "Tắt máy";
            }
        }

        /// <summary>Động từ ngắn: "Máy sắp ___".</summary>
        public static string ActionVerb(IdleAction a)
        {
            switch (a)
            {
                case IdleAction.Sleep: return "ngủ";
                case IdleAction.Hibernate: return "ngủ đông";
                case IdleAction.Lock: return "khóa";
                default: return "tắt";
            }
        }

        // ---- Khởi động cùng Windows ----
        public static bool AutoStart
        {
            get
            {
                using (RegistryKey k = Registry.CurrentUser.OpenSubKey(RunKey, false))
                    return k != null && k.GetValue(RunName) != null;
            }
            set
            {
                using (RegistryKey k = Registry.CurrentUser.CreateSubKey(RunKey))
                {
                    if (value) k.SetValue(RunName, "\"" + System.Windows.Forms.Application.ExecutablePath + "\" --tray");
                    else if (k.GetValue(RunName) != null) k.DeleteValue(RunName);
                }
            }
        }

        private static bool GetBool(Dictionary<string, string> kv, string key, bool def)
        {
            string v; bool b;
            return kv.TryGetValue(key, out v) && bool.TryParse(v, out b) ? b : def;
        }

        private static int GetInt(Dictionary<string, string> kv, string key, int def)
        {
            string v; int i;
            return kv.TryGetValue(key, out v) && int.TryParse(v, out i) ? i : def;
        }

        private static int Clamp(int v, int min, int max)
        {
            return v < min ? min : (v > max ? max : v);
        }
    }

    internal static class Logger
    {
        public static void Write(string msg)
        {
            try
            {
                Directory.CreateDirectory(Settings.Dir);
                File.AppendAllText(Settings.LogPath,
                    DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + "  " + msg + Environment.NewLine, Encoding.UTF8);
            }
            catch { }
        }
    }
}
