using System;
using System.Runtime.InteropServices;

namespace KarMasaustu.Native;

public static class Win32Overlay
{
    public const int GWL_EXSTYLE = -20;
    public const int WS_EX_TRANSPARENT = 0x00000020;
    public const int WS_EX_LAYERED = 0x00080000;
    public const int WS_EX_TOOLWINDOW = 0x00000080;
    public const int WS_EX_NOACTIVATE = 0x08000000;

    public const int WM_HOTKEY = 0x0312;
    public const uint MOD_ALT = 0x0001;
    public const uint MOD_CONTROL = 0x0002;
    public const uint MOD_SHIFT = 0x0004;
    public const uint MOD_NOREPEAT = 0x4000;

    public const int HOTKEY_BURST_SNOW = 9001;  // Ctrl+Shift+D
    public const int HOTKEY_SNOWPLOW = 9002;    // Ctrl+Shift+K
    public const int HOTKEY_SPAWN_BALL = 9003;  // Ctrl+Shift+S
    public const int HOTKEY_DECOR = 9004;       // Ctrl+Shift+T
    public const int HOTKEY_SNOWMEN = 9005;     // Ctrl+Shift+M
    public const int HOTKEY_HIDE_ALL = 9006;    // Ctrl+Shift+H
    public const int HOTKEY_ONLY_SNOW = 9007;   // Ctrl+Shift+O

    public const int VK_LBUTTON = 0x01;
    public const int VK_RBUTTON = 0x02;
    public const int VK_SHIFT = 0x10;
    public const int VK_CONTROL = 0x11;
    public const int VK_MENU = 0x12; // Alt

    [StructLayout(LayoutKind.Sequential)]
    public struct POINT
    {
        public int X;
        public int Y;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct RECT
    {
        public int Left;
        public int Top;
        public int Right;
        public int Bottom;

        public int Width => Right - Left;
        public int Height => Bottom - Top;
    }

    [DllImport("user32.dll", SetLastError = true)]
    private static extern IntPtr GetWindowLongPtr(IntPtr hWnd, int nIndex);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern IntPtr SetWindowLongPtr(IntPtr hWnd, int nIndex, IntPtr dwNewLong);

    [DllImport("user32.dll", SetLastError = true)]
    public static extern bool RegisterHotKey(IntPtr hWnd, int id, uint fsModifiers, uint vk);

    [DllImport("user32.dll", SetLastError = true)]
    public static extern bool UnregisterHotKey(IntPtr hWnd, int id);

    [DllImport("user32.dll")]
    public static extern bool GetCursorPos(out POINT lpPoint);

    [DllImport("user32.dll")]
    public static extern short GetAsyncKeyState(int vKey);

    [DllImport("dwmapi.dll")]
    public static extern int DwmFlush();

    [DllImport("winmm.dll")]
    public static extern uint timeBeginPeriod(uint uPeriod);

    [DllImport("winmm.dll")]
    public static extern uint timeEndPeriod(uint uPeriod);

    private const int ENUM_CURRENT_SETTINGS = -1;

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct DEVMODE
    {
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)]
        public string dmDeviceName;
        public short dmSpecVersion;
        public short dmDriverVersion;
        public short dmSize;
        public short dmDriverExtra;
        public int dmFields;
        public int dmPositionX;
        public int dmPositionY;
        public int dmDisplayOrientation;
        public int dmDisplayFixedOutput;
        public short dmColor;
        public short dmDuplex;
        public short dmYResolution;
        public short dmTTOption;
        public short dmCollate;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)]
        public string dmFormName;
        public short dmLogPixels;
        public int dmBitsPerPel;
        public int dmPelsWidth;
        public int dmPelsHeight;
        public int dmDisplayFlags;
        public int dmDisplayFrequency;
        public int dmICMMethod;
        public int dmICMIntent;
        public int dmMediaType;
        public int dmDitherType;
        public int dmReserved1;
        public int dmReserved2;
        public int dmPanningWidth;
        public int dmPanningHeight;
    }

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern bool EnumDisplaySettings(string? lpszDeviceName, int iModeNum, ref DEVMODE lpDevMode);

    public static int GetPrimaryRefreshRateHz()
    {
        var dm = new DEVMODE { dmSize = (short)Marshal.SizeOf<DEVMODE>() };
        if (EnumDisplaySettings(null, ENUM_CURRENT_SETTINGS, ref dm) && dm.dmDisplayFrequency >= 30 && dm.dmDisplayFrequency <= 1000)
            return dm.dmDisplayFrequency;
        return 60;
    }

    public static bool IsKeyDown(int vk) => (GetAsyncKeyState(vk) & 0x8000) != 0;

    public static void InitOverlayStyles(IntPtr hwnd)
    {
        long exStyle = GetWindowLongPtr(hwnd, GWL_EXSTYLE).ToInt64();
        exStyle |= WS_EX_LAYERED | WS_EX_TRANSPARENT | WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE;
        SetWindowLongPtr(hwnd, GWL_EXSTYLE, new IntPtr(exStyle));
    }

    public static void SetClickThrough(IntPtr hwnd, bool clickThrough)
    {
        long exStyle = GetWindowLongPtr(hwnd, GWL_EXSTYLE).ToInt64();
        long target = clickThrough
            ? (exStyle | WS_EX_TRANSPARENT | WS_EX_NOACTIVATE)
            : ((exStyle & ~WS_EX_TRANSPARENT) | WS_EX_NOACTIVATE);

        if (target != exStyle)
        {
            SetWindowLongPtr(hwnd, GWL_EXSTYLE, new IntPtr(target));
        }
    }

    public static void RegisterGlobalHotkeys(IntPtr hwnd)
    {
        RegisterHotKey(hwnd, HOTKEY_BURST_SNOW, MOD_CONTROL | MOD_SHIFT | MOD_NOREPEAT, (uint)'D');
        RegisterHotKey(hwnd, HOTKEY_SNOWPLOW, MOD_CONTROL | MOD_SHIFT | MOD_NOREPEAT, (uint)'K');
        RegisterHotKey(hwnd, HOTKEY_SPAWN_BALL, MOD_CONTROL | MOD_SHIFT | MOD_NOREPEAT, (uint)'S');
        RegisterHotKey(hwnd, HOTKEY_DECOR, MOD_CONTROL | MOD_SHIFT | MOD_NOREPEAT, (uint)'T');
        RegisterHotKey(hwnd, HOTKEY_SNOWMEN, MOD_CONTROL | MOD_SHIFT | MOD_NOREPEAT, (uint)'M');
        RegisterHotKey(hwnd, HOTKEY_HIDE_ALL, MOD_CONTROL | MOD_SHIFT | MOD_NOREPEAT, (uint)'H');
        RegisterHotKey(hwnd, HOTKEY_ONLY_SNOW, MOD_CONTROL | MOD_SHIFT | MOD_NOREPEAT, (uint)'O');
    }

    public static void UnregisterGlobalHotkeys(IntPtr hwnd)
    {
        UnregisterHotKey(hwnd, HOTKEY_BURST_SNOW);
        UnregisterHotKey(hwnd, HOTKEY_SNOWPLOW);
        UnregisterHotKey(hwnd, HOTKEY_SPAWN_BALL);
        UnregisterHotKey(hwnd, HOTKEY_DECOR);
        UnregisterHotKey(hwnd, HOTKEY_SNOWMEN);
        UnregisterHotKey(hwnd, HOTKEY_HIDE_ALL);
        UnregisterHotKey(hwnd, HOTKEY_ONLY_SNOW);
    }
}
