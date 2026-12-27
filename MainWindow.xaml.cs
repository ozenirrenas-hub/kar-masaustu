using System;
using System.Diagnostics;
using System.Threading;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using KarMasaustu.Engine;
using KarMasaustu.Native;
using KarMasaustu.Rendering;
using Microsoft.Win32;
using SkiaSharp;

namespace KarMasaustu;

public partial class MainWindow : Window
{
    private readonly SoundFx _sound = new();
    private readonly SnowEngine _engine;
    private readonly SnowRenderer _renderer = new();
    private readonly SurfaceTracker _surfaceTracker = new();
    private readonly Stopwatch _clock = Stopwatch.StartNew();

    private TrayMenuController? _tray;
    private WriteableBitmap? _bitmap;
    private SKSurface? _cachedSurface;
    private HwndSource? _hwndSource;
    private IntPtr _hwnd;

    // Native hardware VSync (DwmFlush) adaptive 300 Hz loop with frame coalescing
    private Thread? _vsyncThread;
    private volatile bool _running;
    private volatile int _idleVsyncDivider = 1;
    private int _frameQueued;
    private int _vsyncDivider;

    private float _dpiScaleX = 1f;
    private float _dpiScaleY = 1f;
    private double _lastFrameSec;
    private double _lastTopologyScanSec;
    private double _lastIconScanSec;
    private bool _isCurrentlyClickThrough = true;
    private bool _clearedWhileHidden;

    public MainWindow()
    {
        InitializeComponent();
        _engine = new SnowEngine(_sound);
        SystemEvents.DisplaySettingsChanged += OnDisplaySettingsChanged;
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        _hwnd = new WindowInteropHelper(this).Handle;
        Win32Overlay.InitOverlayStyles(_hwnd);
        Win32Overlay.RegisterGlobalHotkeys(_hwnd);
        Win32Overlay.timeBeginPeriod(1);

        _hwndSource = HwndSource.FromHwnd(_hwnd);
        _hwndSource?.AddHook(WndProc);

        ConfigureToPrimaryScreen(isInitial: true);

        _tray = new TrayMenuController(
            _engine,
            getCursorLogical: GetCursorLogicalPosition,
            onExit: () => System.Windows.Application.Current.Shutdown());

        _lastFrameSec = _clock.Elapsed.TotalSeconds;
        _running = true;

        // Run a dedicated DwmFlush() VSync ticker -> locks natively to 300 Hz on 300 Hz monitors!
        _vsyncThread = new Thread(VSyncLoop)
        {
            Name = "KarMasaustu_VSyncTicker",
            IsBackground = true,
            Priority = ThreadPriority.AboveNormal
        };
        _vsyncThread.Start();
    }

    private void VSyncLoop()
    {
        while (_running)
        {
            if (!_engine.Settings.MasterVisible && _clearedWhileHidden)
            {
                Thread.Sleep(45);
                continue;
            }

            // Wait for real monitor hardware VSync (3.33ms on 300 Hz, 6.94ms on 144 Hz, 16.6ms on 60 Hz)
            int hr = Win32Overlay.DwmFlush();
            if (hr != 0)
                Thread.Sleep(3);

            if (!_running) break;

            // Adaptive VSync:
            // Whenever dragging (LBUTTON down -> moving windows/folders/toys), a window is moving/shaking,
            // or snow clumps/plow are active -> FULL native monitor VSync (60/144/240/300 Hz)!
            // When desktop is calm -> scale divider by monitor Hz (1 on 60-119 Hz, 2 on 120-239 Hz, 3 on 240+ Hz)
            // so every display stays >= 60 FPS with low CPU!
            bool lButtonDown = Win32Overlay.IsKeyDown(Win32Overlay.VK_LBUTTON);
            bool turboVSync = lButtonDown || _engine.IsHighMotionActive;
            int idleDivider = _idleVsyncDivider;
            if (!turboVSync && idleDivider > 1)
            {
                _vsyncDivider = (_vsyncDivider + 1) % idleDivider;
                if (_vsyncDivider != 0)
                    continue;
            }
            else
            {
                _vsyncDivider = 0;
            }

            // Coalesce frames: if UI thread is still painting previous frame, skip without queuing lag
            if (Interlocked.Exchange(ref _frameQueued, 1) == 0)
            {
                try
                {
                    Dispatcher.BeginInvoke(DispatcherPriority.Render, OnRenderTick);
                }
                catch
                {
                    Interlocked.Exchange(ref _frameQueued, 0);
                }
            }
        }
    }

    private void ConfigureToPrimaryScreen(bool isInitial)
    {
        int refreshHz = Win32Overlay.GetPrimaryRefreshRateHz();
        _idleVsyncDivider = refreshHz >= 240 ? 3 : (refreshHz >= 120 ? 2 : 1);

        var dpi = VisualTreeHelper.GetDpi(this);
        _dpiScaleX = (float)dpi.DpiScaleX;
        _dpiScaleY = (float)dpi.DpiScaleY;

        double screenW = SystemParameters.PrimaryScreenWidth;
        double screenH = SystemParameters.PrimaryScreenHeight;
        double workBottom = SystemParameters.WorkArea.Bottom;

        Left = 0;
        Top = 0;
        Width = screenW;
        Height = screenH;

        int pixelW = Math.Max(320, (int)Math.Round(screenW * _dpiScaleX));
        int pixelH = Math.Max(240, (int)Math.Round(screenH * _dpiScaleY));

        _cachedSurface?.Dispose();
        _bitmap = new WriteableBitmap(pixelW, pixelH, 96.0 * _dpiScaleX, 96.0 * _dpiScaleY, PixelFormats.Pbgra32, null);
        var skInfo = new SKImageInfo(_bitmap.PixelWidth, _bitmap.PixelHeight, SKColorType.Bgra8888, SKAlphaType.Premul);
        _cachedSurface = SKSurface.Create(skInfo, _bitmap.BackBuffer, _bitmap.BackBufferStride);
        CanvasImage.Source = _bitmap;

        float groundY = (float)Math.Clamp(workBottom, 160.0, screenH);
        if (isInitial)
            _engine.Initialize((float)screenW, (float)screenH, groundY);
        else
            _engine.Resize((float)screenW, (float)screenH, groundY);
    }

    private void OnDisplaySettingsChanged(object? sender, EventArgs e)
    {
        Dispatcher.BeginInvoke(() => ConfigureToPrimaryScreen(isInitial: false));
    }

    private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == Win32Overlay.WM_HOTKEY)
        {
            int id = wParam.ToInt32();
            switch (id)
            {
                case Win32Overlay.HOTKEY_BURST_SNOW:
                    _engine.TriggerSnowBurst();
                    handled = true;
                    break;
                case Win32Overlay.HOTKEY_SNOWPLOW:
                    _engine.TriggerSnowplow();
                    handled = true;
                    break;
                case Win32Overlay.HOTKEY_SPAWN_BALL:
                    if (!_engine.Settings.ShowSnowmen)
                        _engine.Settings.ShowSnowmen = true;
                    var (cx, cy) = GetCursorLogicalPosition();
                    _engine.SpawnSnowballAt(cx, Math.Min(cy, _engine.GroundY - 22f), 17f);
                    _tray?.SyncChecks();
                    _engine.ShowToast("Kar topu oluşturuldu! İkisini üst üste koy → Kardan Adam!", 2.8f);
                    handled = true;
                    break;
                case Win32Overlay.HOTKEY_DECOR:
                    bool next = !(_engine.Settings.ShowChristmasTree || _engine.Settings.ShowCableCar);
                    _engine.Settings.ShowChristmasTree = next;
                    _engine.Settings.ShowCableCar = next;
                    _tray?.SyncChecks();
                    _engine.ShowToast(next ? "Yılbaşı Ağacı & Teleferik açıldı" : "Yılbaşı Ağacı & Teleferik gizlendi", 2.2f);
                    handled = true;
                    break;
                case Win32Overlay.HOTKEY_SNOWMEN:
                    _engine.ToggleSnowmen();
                    _tray?.SyncChecks();
                    handled = true;
                    break;
                case Win32Overlay.HOTKEY_HIDE_ALL:
                    _engine.ToggleMasterVisible();
                    _clearedWhileHidden = false;
                    _tray?.SyncChecks();
                    handled = true;
                    break;
                case Win32Overlay.HOTKEY_ONLY_SNOW:
                    _engine.ToggleOnlySnowMode();
                    _clearedWhileHidden = false;
                    _tray?.SyncChecks();
                    handled = true;
                    break;
            }
        }
        return IntPtr.Zero;
    }

    private (float x, float y) GetCursorLogicalPosition()
    {
        if (Win32Overlay.GetCursorPos(out var pt))
        {
            return (pt.X / _dpiScaleX - (float)Left, pt.Y / _dpiScaleY - (float)Top);
        }
        return (_engine.Width * 0.5f, _engine.GroundY - 40f);
    }

    private void OnRenderTick()
    {
        try
        {
            if (_bitmap == null || !_running) return;

            double now = _clock.Elapsed.TotalSeconds;
            float dt = (float)(now - _lastFrameSec);
            _lastFrameSec = now;
            if (dt <= 0.0005f) dt = 1f / 300f;
            if (dt > 0.05f) dt = 0.05f;

            // If MasterVisible is OFF -> clear once, keep 100% click-through, and sleep at ~0% CPU
            if (!_engine.Settings.MasterVisible)
            {
                if (!_isCurrentlyClickThrough)
                {
                    _isCurrentlyClickThrough = true;
                    Win32Overlay.SetClickThrough(_hwnd, true);
                }
                if (!_clearedWhileHidden)
                {
                    RenderToBitmap();
                    _clearedWhileHidden = true;
                }
                return;
            }
            _clearedWhileHidden = false;

            // 1. Track cursor globally at up to 300 Hz for passive snow sweeping & dynamic click-through switching
            var (cx, cy) = GetCursorLogicalPosition();
            bool altDown = Win32Overlay.IsKeyDown(Win32Overlay.VK_MENU);
            bool leftDown = Win32Overlay.IsKeyDown(Win32Overlay.VK_LBUTTON);

            _engine.UpdateCursorPassive(cx, cy, dt, leftDown);

            bool needCapture = _engine.NeedsMouseCapture(cx, cy, altDown);
            if (needCapture == _isCurrentlyClickThrough)
            {
                _isCurrentlyClickThrough = !needCapture;
                Win32Overlay.SetClickThrough(_hwnd, _isCurrentlyClickThrough);
            }

            // 2. Poll known open window positions EVERY VSync frame (300 Hz, ~0.01ms zero-alloc!)
            // Full EnumWindows topology every 160ms; slower SysListView32 desktop icons every 220ms.
            if (_engine.Settings.SurfaceAccumulation)
            {
                bool refreshTopology = (now - _lastTopologyScanSec) >= 0.16;
                if (refreshTopology) _lastTopologyScanSec = now;

                bool refreshIcons = (now - _lastIconScanSec) >= 0.22;
                if (refreshIcons) _lastIconScanSec = now;

                var surfaces = _surfaceTracker.ScanSurfaces(
                    _hwnd,
                    (float)Left,
                    (float)Top,
                    _engine.Width,
                    _engine.Height,
                    _dpiScaleX,
                    _dpiScaleY,
                    _engine.Settings.DesktopIconSnow,
                    _engine.Settings.WindowLedgeSnow,
                    refreshTopology,
                    refreshIcons);
                _engine.UpdateSurfaces(surfaces, dt);
            }

            // 2b. Track live taskbar visibility/position (native Auto-Hide & Windhawk smart hide) so ground snow never floats!
            float dynamicGroundY = _surfaceTracker.GetDynamicGroundY((float)Top, _engine.Height, _dpiScaleY);
            _engine.UpdateGroundBaseline(dynamicGroundY, dt);

            // 3. Advance physics simulation
            _engine.Step(dt);

            // 4. Render directly into WriteableBitmap BackBuffer via SkiaSharp (zero-copy + sprite cache!)
            RenderToBitmap();
        }
        finally
        {
            Interlocked.Exchange(ref _frameQueued, 0);
        }
    }

    private void RenderToBitmap()
    {
        if (_bitmap == null || _cachedSurface == null) return;
        _bitmap.Lock();
        try
        {
            _renderer.Render(_cachedSurface.Canvas, _engine, _dpiScaleX, _dpiScaleY);
            _cachedSurface.Canvas.Flush();
            _bitmap.AddDirtyRect(new Int32Rect(0, 0, _bitmap.PixelWidth, _bitmap.PixelHeight));
        }
        finally
        {
            _bitmap.Unlock();
        }
    }

    private void OnMouseDown(object sender, MouseButtonEventArgs e)
    {
        var pos = e.GetPosition(this);
        bool isRight = e.ChangedButton == MouseButton.Right;
        bool isDouble = e.ClickCount >= 2;
        bool altDown = Keyboard.Modifiers.HasFlag(ModifierKeys.Alt);

        if (e.ChangedButton == MouseButton.Left)
            CaptureMouse();

        _engine.OnPointerDown((float)pos.X, (float)pos.Y, isRight, isDouble, altDown);
        e.Handled = true;
    }

    private void OnMouseMove(object sender, System.Windows.Input.MouseEventArgs e)
    {
        var pos = e.GetPosition(this);
        _engine.OnPointerMove((float)pos.X, (float)pos.Y);
    }

    private void OnMouseUp(object sender, MouseButtonEventArgs e)
    {
        var pos = e.GetPosition(this);
        if (IsMouseCaptured)
            ReleaseMouseCapture();

        _engine.OnPointerUp((float)pos.X, (float)pos.Y);
        e.Handled = true;
    }

    private void OnClosing(object? sender, System.ComponentModel.CancelEventArgs e)
    {
        _running = false;
        _vsyncThread?.Join(200);
        SystemEvents.DisplaySettingsChanged -= OnDisplaySettingsChanged;

        if (_hwnd != IntPtr.Zero)
            Win32Overlay.UnregisterGlobalHotkeys(_hwnd);

        _hwndSource?.RemoveHook(WndProc);
        _tray?.Dispose();
        _cachedSurface?.Dispose();
        _renderer.Dispose();
        _sound.Dispose();
        Win32Overlay.timeEndPeriod(1);
    }
}
