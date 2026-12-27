using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;

namespace KarMasaustu.Native;

public sealed class TrackedSurface
{
    public string Id { get; init; } = "";
    public IntPtr Hwnd { get; init; }
    public bool IsDesktopIcon { get; init; }
    public float Left { get; set; }
    public float Top { get; set; }
    public float Right { get; set; }
    public float Bottom { get; set; }
    public bool IsTopOccluded { get; set; }
    public float Width => Right - Left;
}

/// <summary>
/// Ultra-low-overhead 300 Hz window ledge tracker:
/// - Full EnumWindows topology refresh runs every ~160ms.
/// - Every single VSync frame (up to 300 Hz!), known window HWNDs are polled directly via DwmGetWindowAttribute (~0.01ms, zero allocations!)
///   so snow stays magnetically glued to moving windows at native 300 Hz with minimal CPU.
/// </summary>
public sealed class SurfaceTracker
{
    private const uint LVM_FIRST = 0x1000;
    private const uint LVM_GETITEMCOUNT = LVM_FIRST + 4;
    private const uint LVM_GETITEMRECT = LVM_FIRST + 14;
    private const int LVIR_ICON = 1;
    private const int LVIR_BOUNDS = 0;

    private const uint PROCESS_VM_OPERATION = 0x0008;
    private const uint PROCESS_VM_READ = 0x0010;
    private const uint PROCESS_VM_WRITE = 0x0020;
    private const uint MEM_COMMIT = 0x1000;
    private const uint MEM_RELEASE = 0x8000;
    private const uint PAGE_READWRITE = 0x04;

    private const int DWMWA_EXTENDED_FRAME_BOUNDS = 9;
    private const int DWMWA_CLOAKED = 14;

    private delegate bool EnumWindowsProc(IntPtr hWnd, IntPtr lParam);

    [DllImport("user32.dll")]
    private static extern bool EnumWindows(EnumWindowsProc lpEnumFunc, IntPtr lParam);

    [DllImport("user32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern IntPtr FindWindow(string? lpClassName, string? lpWindowName);

    [DllImport("user32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern IntPtr FindWindowEx(IntPtr hwndParent, IntPtr hwndChildAfter, string? lpszClass, string? lpszWindow);

    [DllImport("user32.dll")]
    private static extern IntPtr GetForegroundWindow();

    [DllImport("user32.dll", SetLastError = true)]
    private static extern IntPtr GetWindowLongPtr(IntPtr hWnd, int nIndex);

    [DllImport("user32.dll")]
    private static extern bool GetLayeredWindowAttributes(IntPtr hwnd, out uint crKey, out byte bAlpha, out uint dwFlags);

    private const uint LWA_ALPHA = 0x00000002;

    [DllImport("user32.dll")]
    private static extern bool IsWindow(IntPtr hWnd);

    [DllImport("user32.dll")]
    private static extern bool IsWindowVisible(IntPtr hWnd);

    [DllImport("user32.dll")]
    private static extern bool IsIconic(IntPtr hWnd);

    [DllImport("user32.dll")]
    private static extern bool GetWindowRect(IntPtr hWnd, out Win32Overlay.RECT lpRect);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetClassName(IntPtr hWnd, StringBuilder lpClassName, int nMaxCount);

    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint lpdwProcessId);

    [DllImport("user32.dll")]
    private static extern IntPtr SendMessage(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam);

    [DllImport("user32.dll")]
    private static extern bool ClientToScreen(IntPtr hWnd, ref Win32Overlay.POINT lpPoint);

    [DllImport("dwmapi.dll")]
    private static extern int DwmGetWindowAttribute(IntPtr hwnd, int dwAttribute, out Win32Overlay.RECT pvAttribute, int cbAttribute);

    [DllImport("dwmapi.dll")]
    private static extern int DwmGetWindowAttribute(IntPtr hwnd, int dwAttribute, out int pvAttribute, int cbAttribute);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern IntPtr OpenProcess(uint dwDesiredAccess, bool bInheritHandle, uint dwProcessId);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern IntPtr VirtualAllocEx(IntPtr hProcess, IntPtr lpAddress, UIntPtr dwSize, uint flAllocationType, uint flProtect);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool VirtualFreeEx(IntPtr hProcess, IntPtr lpAddress, UIntPtr dwSize, uint dwFreeType);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool WriteProcessMemory(IntPtr hProcess, IntPtr lpBaseAddress, ref Win32Overlay.RECT lpBuffer, UIntPtr nSize, out UIntPtr lpNumberOfBytesWritten);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool ReadProcessMemory(IntPtr hProcess, IntPtr lpBaseAddress, out Win32Overlay.RECT lpBuffer, UIntPtr nSize, out UIntPtr lpNumberOfBytesRead);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool CloseHandle(IntPtr hObject);

    private readonly struct CachedWindowMeta
    {
        public readonly IntPtr Hwnd;
        public readonly string Id;
        public CachedWindowMeta(IntPtr hwnd, string id)
        {
            Hwnd = hwnd;
            Id = id;
        }
    }

    private IntPtr _cachedDesktopListView = IntPtr.Zero;
    private IntPtr _cachedTaskbarHwnd = IntPtr.Zero;
    private int _desktopScanCooldown = 0;

    // Reusable zero-allocation buffers for 300 Hz polling
    private readonly List<CachedWindowMeta> _knownWindows = new(32);
    private readonly List<TrackedSurface> _cachedDesktopIcons = new(64);
    private readonly List<Win32Overlay.RECT> _occluders = new(32);
    private readonly List<TrackedSurface> _resultBuffer = new(96);
    private readonly StringBuilder _clsBuf = new(64);
    private readonly Dictionary<IntPtr, string> _idCache = new(64);
    private readonly int _rectStructSize = Marshal.SizeOf<Win32Overlay.RECT>();

    /// <summary>
    /// Tracks real Windows taskbar top edge in real time (supports native Auto-Hide AND Windhawk smart hide when a window nears/overlaps taskbar).
    /// Returns screenHeight when taskbar is hidden so ground snow & snowmen smoothly drop to the very bottom instead of floating!
    /// </summary>
    public float GetDynamicGroundY(float screenOffsetY, float screenHeight, float dpiScaleY)
    {
        if (_cachedTaskbarHwnd == IntPtr.Zero || !IsWindow(_cachedTaskbarHwnd))
            _cachedTaskbarHwnd = FindWindow("Shell_TrayWnd", null);

        if (_cachedTaskbarHwnd == IntPtr.Zero || !IsWindowVisible(_cachedTaskbarHwnd))
            return screenHeight;

        if (DwmGetWindowAttribute(_cachedTaskbarHwnd, DWMWA_CLOAKED, out int cloaked, sizeof(int)) == 0 && cloaked != 0)
            return screenHeight;

        long exStyle = GetWindowLongPtr(_cachedTaskbarHwnd, Win32Overlay.GWL_EXSTYLE).ToInt64();
        if ((exStyle & Win32Overlay.WS_EX_LAYERED) != 0
            && GetLayeredWindowAttributes(_cachedTaskbarHwnd, out uint _, out byte alpha, out uint flags)
            && (flags & LWA_ALPHA) != 0 && alpha < 25)
        {
            return screenHeight;
        }

        Win32Overlay.RECT tbRect;
        int hr = DwmGetWindowAttribute(_cachedTaskbarHwnd, DWMWA_EXTENDED_FRAME_BOUNDS, out tbRect, _rectStructSize);
        if (hr != 0 && !GetWindowRect(_cachedTaskbarHwnd, out tbRect))
            return screenHeight;

        float tbTop = tbRect.Top / dpiScaleY - screenOffsetY;
        float tbBottom = tbRect.Bottom / dpiScaleY - screenOffsetY;

        // Taskbar slid off bottom of screen or collapsed
        if (tbTop >= screenHeight - 4f || tbBottom <= tbTop + 4f || tbTop < screenHeight - 160f)
            return screenHeight;

        // Windhawk smart auto-hide (often slides XAML visual while keeping Shell_TrayWnd rect intact when any window nears taskbar):
        // If any visible open window's bottom edge approaches/overlaps the taskbar zone, treat taskbar as hidden!
        for (int i = 0; i < _occluders.Count; i++)
        {
            var win = _occluders[i];
            if (win.Bottom >= tbTop - 10f)
                return screenHeight;
        }

        return Math.Clamp(tbTop, screenHeight - 160f, screenHeight);
    }

    public List<TrackedSurface> ScanSurfaces(
        IntPtr selfHwnd,
        float screenOffsetX,
        float screenOffsetY,
        float screenWidth,
        float screenHeight,
        float dpiScaleX,
        float dpiScaleY,
        bool includeDesktopIcons,
        bool includeWindows,
        bool refreshWindowTopology,
        bool refreshDesktopIcons)
    {
        _resultBuffer.Clear();
        _occluders.Clear();

        if (includeWindows || includeDesktopIcons)
        {
            if (refreshWindowTopology || _knownWindows.Count == 0)
            {
                RefreshWindowTopology(selfHwnd);
            }

            IntPtr fgHwnd = GetForegroundWindow();

            // Ultra-fast 300 Hz direct rect poll over known Z-ordered windows (zero EnumWindows overhead!)
            for (int i = 0; i < _knownWindows.Count; i++)
            {
                var meta = _knownWindows[i];
                IntPtr hWnd = meta.Hwnd;
                if (!IsWindow(hWnd) || !IsWindowVisible(hWnd) || IsIconic(hWnd))
                    continue;

                Win32Overlay.RECT rect;
                int hr = DwmGetWindowAttribute(hWnd, DWMWA_EXTENDED_FRAME_BOUNDS, out rect, _rectStructSize);
                if (hr != 0 && !GetWindowRect(hWnd, out rect))
                    continue;

                if (rect.Width < 120 || rect.Height < 60)
                    continue;

                float lx = rect.Left / dpiScaleX - screenOffsetX;
                float ly = rect.Top / dpiScaleY - screenOffsetY;
                float rx = rect.Right / dpiScaleX - screenOffsetX;
                float by = rect.Bottom / dpiScaleY - screenOffsetY;

                if (rx <= 0 || lx >= screenWidth || by <= 0 || ly >= screenHeight)
                    continue;

                // The active foreground window being held/dragged by the user is NEVER occluded by invisible system drag/snap layers!
                bool isForeground = (hWnd == fgHwnd);
                bool topOccluded = !isForeground && IsLedgeOccluded(lx, rx, ly, _occluders);

                _occluders.Add(new Win32Overlay.RECT
                {
                    Left = (int)lx,
                    Top = (int)ly,
                    Right = (int)rx,
                    Bottom = (int)by
                });

                if (!includeWindows)
                    continue;

                bool edgeClipped = ly < -6 || ly > screenHeight - 30;
                _resultBuffer.Add(new TrackedSurface
                {
                    Id = meta.Id,
                    Hwnd = hWnd,
                    IsDesktopIcon = false,
                    Left = lx + 6f,
                    Right = rx - 6f,
                    Top = ly,
                    Bottom = by,
                    IsTopOccluded = topOccluded || edgeClipped
                });
            }
        }

        if (includeDesktopIcons)
        {
            if (refreshDesktopIcons)
            {
                _cachedDesktopIcons.Clear();
                try
                {
                    ScanDesktopIcons(_cachedDesktopIcons, screenOffsetX, screenOffsetY, screenWidth, screenHeight, dpiScaleX, dpiScaleY);
                }
                catch
                {
                    // Graceful fallback
                }
            }

            for (int i = 0; i < _cachedDesktopIcons.Count; i++)
            {
                var icon = _cachedDesktopIcons[i];
                icon.IsTopOccluded = IsLedgeOccluded(icon.Left, icon.Right, icon.Top + 8f, _occluders);
                _resultBuffer.Add(icon);
            }
        }

        return _resultBuffer;
    }

    private void RefreshWindowTopology(IntPtr selfHwnd)
    {
        _knownWindows.Clear();
        EnumWindows((hWnd, _) =>
        {
            if (hWnd == selfHwnd || !IsWindowVisible(hWnd) || IsIconic(hWnd))
                return true;

            if (DwmGetWindowAttribute(hWnd, DWMWA_CLOAKED, out int cloaked, sizeof(int)) == 0 && cloaked != 0)
                return true;

            // Ignore invisible / click-through / tool / no-activate / translucent Windows 11 Snap & drag ghost windows!
            long exStyle = GetWindowLongPtr(hWnd, Win32Overlay.GWL_EXSTYLE).ToInt64();
            if ((exStyle & (Win32Overlay.WS_EX_TRANSPARENT | Win32Overlay.WS_EX_TOOLWINDOW | Win32Overlay.WS_EX_NOACTIVATE)) != 0)
                return true;

            if ((exStyle & Win32Overlay.WS_EX_LAYERED) != 0
                && GetLayeredWindowAttributes(hWnd, out uint _, out byte alpha, out uint flags)
                && (flags & LWA_ALPHA) != 0 && alpha < 180)
            {
                return true;
            }

            _clsBuf.Clear();
            GetClassName(hWnd, _clsBuf, _clsBuf.Capacity);
            string className = _clsBuf.ToString();

            if (className is "Progman" or "WorkerW" or "Shell_TrayWnd" or "Shell_SecondaryTrayWnd"
                or "NotifyIconOverflowWindow" or "TopLevelWindowForOverflowXamlIsland"
                or "Xaml_WindowedPopupClass" or "Windows.UI.Core.CoreWindow"
                or "XamlExplorerHostIslandWindow" or "Shell_InputSwitchTopLevelWindow" or "ForegroundStaging")
            {
                return true;
            }

            if (!_idCache.TryGetValue(hWnd, out var id))
            {
                id = $"win_{hWnd.ToInt64()}";
                if (_idCache.Count > 256) _idCache.Clear();
                _idCache[hWnd] = id;
            }

            _knownWindows.Add(new CachedWindowMeta(hWnd, id));
            return true;
        }, IntPtr.Zero);
    }

    private static bool IsLedgeOccluded(float lx, float rx, float y, List<Win32Overlay.RECT> occluders)
    {
        float midX = (lx + rx) * 0.5f;
        float q1X = lx + (rx - lx) * 0.25f;
        float q3X = lx + (rx - lx) * 0.75f;
        int hits = 0;

        for (int i = 0; i < occluders.Count; i++)
        {
            var occ = occluders[i];
            if (y >= occ.Top - 2 && y <= occ.Bottom + 2)
            {
                if (midX >= occ.Left && midX <= occ.Right) hits++;
                if (q1X >= occ.Left && q1X <= occ.Right) hits++;
                if (q3X >= occ.Left && q3X <= occ.Right) hits++;
                if (hits >= 2) return true;
            }
        }
        return false;
    }

    private IntPtr FindDesktopListView()
    {
        if (_cachedDesktopListView != IntPtr.Zero && _desktopScanCooldown > 0)
        {
            _desktopScanCooldown--;
            return _cachedDesktopListView;
        }

        _desktopScanCooldown = 25;
        IntPtr progman = FindWindow("Progman", null);
        IntPtr defView = FindWindowEx(progman, IntPtr.Zero, "SHELLDLL_DefView", null);

        if (defView == IntPtr.Zero)
        {
            EnumWindows((hWnd, _) =>
            {
                IntPtr p = FindWindowEx(hWnd, IntPtr.Zero, "SHELLDLL_DefView", null);
                if (p != IntPtr.Zero)
                {
                    defView = p;
                    return false;
                }
                return true;
            }, IntPtr.Zero);
        }

        _cachedDesktopListView = defView != IntPtr.Zero
            ? FindWindowEx(defView, IntPtr.Zero, "SysListView32", null)
            : IntPtr.Zero;

        return _cachedDesktopListView;
    }

    private void ScanDesktopIcons(
        List<TrackedSurface> target,
        float screenOffsetX,
        float screenOffsetY,
        float screenWidth,
        float screenHeight,
        float dpiScaleX,
        float dpiScaleY)
    {
        IntPtr listView = FindDesktopListView();
        if (listView == IntPtr.Zero)
            return;

        int count = (int)SendMessage(listView, LVM_GETITEMCOUNT, IntPtr.Zero, IntPtr.Zero);
        if (count <= 0 || count > 200)
            return;

        GetWindowThreadProcessId(listView, out uint pid);
        if (pid == 0)
            return;

        IntPtr hProc = OpenProcess(PROCESS_VM_OPERATION | PROCESS_VM_READ | PROCESS_VM_WRITE, false, pid);
        if (hProc == IntPtr.Zero)
            return;

        IntPtr remoteMem = IntPtr.Zero;
        try
        {
            uint rectSize = (uint)_rectStructSize;
            remoteMem = VirtualAllocEx(hProc, IntPtr.Zero, (UIntPtr)rectSize, MEM_COMMIT, PAGE_READWRITE);
            if (remoteMem == IntPtr.Zero)
                return;

            var origin = new Win32Overlay.POINT { X = 0, Y = 0 };
            ClientToScreen(listView, ref origin);

            for (int i = 0; i < count; i++)
            {
                var reqRect = new Win32Overlay.RECT { Left = LVIR_ICON };
                if (!WriteProcessMemory(hProc, remoteMem, ref reqRect, (UIntPtr)rectSize, out _))
                    continue;

                IntPtr ok = SendMessage(listView, LVM_GETITEMRECT, (IntPtr)i, remoteMem);
                if (ok == IntPtr.Zero)
                {
                    reqRect = new Win32Overlay.RECT { Left = LVIR_BOUNDS };
                    WriteProcessMemory(hProc, remoteMem, ref reqRect, (UIntPtr)rectSize, out _);
                    ok = SendMessage(listView, LVM_GETITEMRECT, (IntPtr)i, remoteMem);
                    if (ok == IntPtr.Zero) continue;
                }

                if (!ReadProcessMemory(hProc, remoteMem, out var iconRect, (UIntPtr)rectSize, out _))
                    continue;

                float lx = (origin.X + iconRect.Left) / dpiScaleX - screenOffsetX;
                float ly = (origin.Y + iconRect.Top) / dpiScaleY - screenOffsetY;
                float rx = (origin.X + iconRect.Right) / dpiScaleX - screenOffsetX;
                float by = (origin.Y + iconRect.Bottom) / dpiScaleY - screenOffsetY;

                float w = rx - lx;
                if (w < 20 || w > 180 || ly < -8 || ly > screenHeight - 36 || rx <= 0 || lx >= screenWidth)
                    continue;

                // Center snow neatly over the actual icon graphic (inset horizontal padding + align to icon top edge)
                float insetX = Math.Clamp(w * 0.16f, 6f, 16f);
                float iconTopOffset = Math.Clamp((by - ly) * 0.15f, 4f, 10f);

                target.Add(new TrackedSurface
                {
                    Id = $"icon_{i}",
                    IsDesktopIcon = true,
                    Left = lx + insetX,
                    Right = rx - insetX,
                    Top = ly + iconTopOffset,
                    Bottom = by
                });
            }
        }
        finally
        {
            if (remoteMem != IntPtr.Zero)
                VirtualFreeEx(hProc, remoteMem, UIntPtr.Zero, MEM_RELEASE);
            CloseHandle(hProc);
        }
    }
}
