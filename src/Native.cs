using System;
using System.Runtime.InteropServices;

namespace AutoShutdown
{
    internal static class Native
    {
        [StructLayout(LayoutKind.Sequential)]
        private struct LASTINPUTINFO
        {
            public uint cbSize;
            public uint dwTime;
        }

        [DllImport("user32.dll")]
        private static extern bool GetLastInputInfo(ref LASTINPUTINFO plii);

        [DllImport("user32.dll")]
        public static extern bool SetProcessDPIAware();

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, string lParam);

        /// <summary>Chữ gợi ý mờ trong TextBox khi trống.</summary>
        public static void SetCueBanner(IntPtr textBox, string text)
        {
            try { SendMessage(textBox, 0x1501, new IntPtr(1), text); } catch { }
        }

        [DllImport("dwmapi.dll")]
        private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);

        /// <summary>Thanh tiêu đề tối (Windows 10 1809+ / 11).</summary>
        public static void UseDarkTitleBar(IntPtr hwnd)
        {
            try
            {
                int on = 1;
                if (DwmSetWindowAttribute(hwnd, 20, ref on, 4) != 0) DwmSetWindowAttribute(hwnd, 19, ref on, 4);
                int caption = 0x00140F0B;   // COLORREF (BGR) của #0B0F14 – Windows 11
                DwmSetWindowAttribute(hwnd, 35, ref caption, 4);
            }
            catch { }
        }

        [DllImport("kernel32.dll")]
        private static extern uint GetTickCount();

        [DllImport("powrprof.dll")]
        private static extern uint CallNtPowerInformation(int informationLevel, IntPtr inputBuffer,
            uint inputBufferLength, out uint outputBuffer, uint outputBufferLength);

        private const int SystemExecutionState = 16;
        public const uint ES_SYSTEM_REQUIRED = 0x00000001;
        public const uint ES_DISPLAY_REQUIRED = 0x00000002;
        public const uint ES_AWAYMODE_REQUIRED = 0x00000040;

        private const uint ES_CONTINUOUS = 0x80000000;

        [DllImport("kernel32.dll")]
        private static extern uint SetThreadExecutionState(uint esFlags);

        /// <summary>
        /// Giữ máy không tự ngủ / ngủ đông; màn hình vẫn tắt theo Windows. Trả về false nếu Windows từ chối.
        /// Trạng thái gắn với luồng gọi nên phải gọi từ luồng giao diện; app thoát là tự hết hiệu lực.
        /// </summary>
        public static bool KeepSystemAwake(bool on)
        {
            return SetThreadExecutionState(on ? ES_CONTINUOUS | ES_SYSTEM_REQUIRED : ES_CONTINUOUS) != 0;
        }

        private const int WM_SYSCOMMAND = 0x0112;
        private const int SC_MONITORPOWER = 0xF170;

        [DllImport("user32.dll")]
        private static extern bool PostMessage(IntPtr hWnd, int msg, IntPtr wParam, IntPtr lParam);

        /// <summary>Tắt màn hình ngay (máy vẫn chạy). Động chuột hoặc bấm phím là sáng lại.</summary>
        public static void TurnOffDisplay(IntPtr hwnd)
        {
            PostMessage(hwnd, WM_SYSCOMMAND, new IntPtr(SC_MONITORPOWER), new IntPtr(2));
        }

        /// <summary>Tick (ms) của lần cuối có thao tác chuột/bàn phím.</summary>
        public static uint LastInputTick()
        {
            LASTINPUTINFO lii = new LASTINPUTINFO();
            lii.cbSize = (uint)Marshal.SizeOf(typeof(LASTINPUTINFO));
            if (!GetLastInputInfo(ref lii)) return GetTickCount();
            return lii.dwTime;
        }

        /// <summary>Số mili-giây kể từ lần thao tác cuối.</summary>
        public static uint IdleMilliseconds()
        {
            return unchecked(GetTickCount() - LastInputTick());
        }

        /// <summary>
        /// Cờ EXECUTION_STATE toàn hệ thống. Video player / trình duyệt đang phát video
        /// thường giữ ES_DISPLAY_REQUIRED; app tải file, render... giữ ES_SYSTEM_REQUIRED.
        /// </summary>
        /// <param name="holding">App đang tự giữ máy thức: nhả ra trong lúc đọc rồi giữ lại, để không nhầm chính mình
        /// là app khác. Giữ lại cũng đặt lại bộ đếm ngủ của Windows, nên máy không kịp ngủ xen vào.</param>
        public static uint OtherExecutionFlags(bool holding)
        {
            if (holding) KeepSystemAwake(false);
            try
            {
                uint state;
                uint status = CallNtPowerInformation(SystemExecutionState, IntPtr.Zero, 0, out state, 4);
                return status == 0 ? state : 0;
            }
            finally { if (holding) KeepSystemAwake(true); }
        }
    }

    /// <summary>
    /// Đọc/ghi "Sleep after" và "Hibernate after" của gói nguồn Windows đang dùng
    /// (giống powercfg /change ...). Không cần quyền admin.
    /// </summary>
    internal static class PowerPlan
    {
        [DllImport("powrprof.dll")]
        private static extern uint PowerGetActiveScheme(IntPtr userRootPowerKey, out IntPtr activePolicyGuid);
        [DllImport("powrprof.dll")]
        private static extern uint PowerReadACValueIndex(IntPtr rootPowerKey, ref Guid scheme, ref Guid subGroup, ref Guid setting, out uint value);
        [DllImport("powrprof.dll")]
        private static extern uint PowerWriteACValueIndex(IntPtr rootPowerKey, ref Guid scheme, ref Guid subGroup, ref Guid setting, uint value);
        [DllImport("powrprof.dll")]
        private static extern uint PowerWriteDCValueIndex(IntPtr rootPowerKey, ref Guid scheme, ref Guid subGroup, ref Guid setting, uint value);
        [DllImport("powrprof.dll")]
        private static extern uint PowerSetActiveScheme(IntPtr userRootPowerKey, ref Guid scheme);
        [DllImport("powrprof.dll")]
        [return: MarshalAs(UnmanagedType.U1)]
        private static extern bool IsPwrHibernateAllowed();
        [DllImport("kernel32.dll")]
        private static extern IntPtr LocalFree(IntPtr mem);

        private static Guid SubSleep = new Guid("238c9fa8-0aad-41ed-83f4-97be242c8f20");
        private static Guid StandbyIdle = new Guid("29f6c1db-86da-48c5-9fdb-f2b67b1f44da");
        private static Guid HibernateIdle = new Guid("9d7815a6-7ee4-497e-8888-515a05f02364");

        /// <summary>Máy có cho ngủ đông không (phần cứng hỗ trợ và đã bật powercfg /hibernate on).</summary>
        public static bool HibernateAllowed
        {
            get { try { return IsPwrHibernateAllowed(); } catch { return false; } }
        }

        /// <summary>"Sleep after" khi cắm điện, phút (0 = không bao giờ, -1 = không đọc được).</summary>
        public static int SleepAfterMinutes { get { return ReadMinutes(StandbyIdle); } }

        /// <summary>"Hibernate after" khi cắm điện, phút (0 = không bao giờ, -1 = không đọc được).</summary>
        public static int HibernateAfterMinutes { get { return ReadMinutes(HibernateIdle); } }

        /// <summary>Đặt "Hibernate after" (cắm điện và dùng pin); 0 = không bao giờ. Ném lỗi nếu thất bại.</summary>
        public static void SetHibernateAfterMinutes(int minutes)
        {
            Guid scheme = ActiveScheme();
            uint seconds = (uint)Math.Max(0, minutes) * 60u;
            Check(PowerWriteACValueIndex(IntPtr.Zero, ref scheme, ref SubSleep, ref HibernateIdle, seconds), "PowerWriteACValueIndex");
            Check(PowerWriteDCValueIndex(IntPtr.Zero, ref scheme, ref SubSleep, ref HibernateIdle, seconds), "PowerWriteDCValueIndex");
            Check(PowerSetActiveScheme(IntPtr.Zero, ref scheme), "PowerSetActiveScheme");
        }

        /// <summary>Đặt "Sleep after" khi cắm điện (giống powercfg /change standby-timeout-ac); 0 = không bao giờ. Ném lỗi nếu thất bại.</summary>
        public static void SetSleepAfterMinutes(int minutes)
        {
            Guid scheme = ActiveScheme();
            uint seconds = (uint)Math.Max(0, minutes) * 60u;
            Check(PowerWriteACValueIndex(IntPtr.Zero, ref scheme, ref SubSleep, ref StandbyIdle, seconds), "PowerWriteACValueIndex");
            Check(PowerSetActiveScheme(IntPtr.Zero, ref scheme), "PowerSetActiveScheme");
        }

        private static int ReadMinutes(Guid setting)
        {
            try
            {
                Guid scheme = ActiveScheme();
                uint seconds;
                if (PowerReadACValueIndex(IntPtr.Zero, ref scheme, ref SubSleep, ref setting, out seconds) != 0) return -1;
                return (int)(seconds / 60);
            }
            catch { return -1; }
        }

        private static Guid ActiveScheme()
        {
            IntPtr p;
            Check(PowerGetActiveScheme(IntPtr.Zero, out p), "PowerGetActiveScheme");
            try { return (Guid)Marshal.PtrToStructure(p, typeof(Guid)); }
            finally { LocalFree(p); }
        }

        private static void Check(uint err, string api)
        {
            if (err != 0) throw new InvalidOperationException(api + " lỗi " + err + (err == 5 ? " (không đủ quyền)" : ""));
        }
    }
}
