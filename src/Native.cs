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
        public static extern bool LockWorkStation();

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
        public static uint SystemExecutionFlags()
        {
            uint state;
            uint status = CallNtPowerInformation(SystemExecutionState, IntPtr.Zero, 0, out state, 4);
            return status == 0 ? state : 0;
        }
    }
}
