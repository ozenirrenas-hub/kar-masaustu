using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using KarMasaustu.Engine;

namespace KarMasaustu;

public sealed class TrayMenuController : IDisposable
{
    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool DestroyIcon(IntPtr hIcon);

    private readonly NotifyIcon _notifyIcon;
    private readonly Icon _trayIcon;
    private readonly IntPtr _iconHandle;
    private readonly SnowEngine _engine;
    private readonly Action _onExit;
    private readonly Func<(float x, float y)> _getCursorLogical;

    private ToolStripMenuItem _miMasterVisible = null!;
    private ToolStripMenuItem _miOnlySnow = null!;
    private ToolStripMenuItem _miOff = null!;
    private ToolStripMenuItem _miLight = null!;
    private ToolStripMenuItem _miNormal = null!;
    private ToolStripMenuItem _miBlizzard = null!;
    private ToolStripMenuItem _miRollMode = null!;
    private ToolStripMenuItem _miSnowmen = null!;
    private ToolStripMenuItem _miWar = null!;
    private ToolStripMenuItem _miSurface = null!;
    private ToolStripMenuItem _miTree = null!;
    private ToolStripMenuItem _miCable = null!;
    private ToolStripMenuItem _miSound = null!;

    public TrayMenuController(SnowEngine engine, Func<(float x, float y)> getCursorLogical, Action onExit)
    {
        _engine = engine;
        _getCursorLogical = getCursorLogical;
        _onExit = onExit;

        (_trayIcon, _iconHandle) = CreateSnowflakeIcon();

        var menu = BuildContextMenu();
        _notifyIcon = new NotifyIcon
        {
            Icon = _trayIcon,
            Text = "Kar Masaüstü — Kış Overlay",
            Visible = true,
            ContextMenuStrip = menu
        };

        _notifyIcon.DoubleClick += (_, _) => _engine.TriggerSnowBurst();
    }

    private ContextMenuStrip BuildContextMenu()
    {
        var menu = new ContextMenuStrip();

        _miMasterVisible = new ToolStripMenuItem("👁️ Her Şeyi Göster / Gizle (Ctrl+Shift+H)", null, (_, _) =>
        {
            _engine.ToggleMasterVisible();
            SyncChecks();
        });
        menu.Items.Add(_miMasterVisible);

        _miOnlySnow = new ToolStripMenuItem("❄️ Sadece Kar Modu (Ctrl+Shift+O)", null, (_, _) =>
        {
            _engine.ToggleOnlySnowMode();
            SyncChecks();
        });
        menu.Items.Add(_miOnlySnow);

        menu.Items.Add(new ToolStripSeparator());

        menu.Items.Add("🌨️ Hızlı Kar Patlaması (Ctrl+Shift+D)", null, (_, _) => _engine.TriggerSnowBurst());
        menu.Items.Add("🚜 Kar Küreyici Gönder (Ctrl+Shift+K)", null, (_, _) => _engine.TriggerSnowplow());
        menu.Items.Add("⚪ Kar Topu Oluştur (Ctrl+Shift+S)", null, (_, _) =>
        {
            if (!_engine.Settings.ShowSnowmen)
                _engine.Settings.ShowSnowmen = true;
            var (cx, cy) = _getCursorLogical();
            _engine.SpawnSnowballAt(cx, Math.Min(cy, _engine.GroundY - 22f), 17f);
            SyncChecks();
            _engine.ShowToast("Kar topu oluşturuldu! İkisini üst üste koy → Kardan Adam!", 3.0f);
        });
        menu.Items.Add("⛄ Yeni Kardan Adam Ekle", null, (_, _) =>
        {
            if (!_engine.Settings.ShowSnowmen)
                _engine.Settings.ShowSnowmen = true;
            float x = 140f + Random.Shared.NextSingle() * Math.Max(100f, _engine.Width - 280f);
            _engine.SpawnSnowman(x, threeTier: true, scale: 0.92f + Random.Shared.NextSingle() * 0.22f);
            SyncChecks();
            _engine.ShowToast("Yeni kardan adam geldi! (Sağ tık/çift tık = Şapka değiştir)", 3.0f);
        });

        menu.Items.Add(new ToolStripSeparator());

        // Snow Intensity submenu
        var intensityMenu = new ToolStripMenuItem("🌨️ Kar Yoğunluğu");
        _miOff = new ToolStripMenuItem("Kapalı", null, (_, _) => SetIntensity(SnowIntensity.Off));
        _miLight = new ToolStripMenuItem("Hafif", null, (_, _) => SetIntensity(SnowIntensity.Light));
        _miNormal = new ToolStripMenuItem("Normal", null, (_, _) => SetIntensity(SnowIntensity.Normal));
        _miBlizzard = new ToolStripMenuItem("Tipi", null, (_, _) => SetIntensity(SnowIntensity.Blizzard));
        intensityMenu.DropDownItems.AddRange(new ToolStripItem[] { _miOff, _miLight, _miNormal, _miBlizzard });
        menu.Items.Add(intensityMenu);

        _miRollMode = new ToolStripMenuItem("🧤 Kar Topu Yuvarlama Modu", null, (_, _) =>
        {
            _engine.Settings.SnowballRollMode = !_engine.Settings.SnowballRollMode;
            SyncChecks();
            _engine.ShowToast(_engine.Settings.SnowballRollMode
                ? "Kar Yuvarlama Modu AÇIK: Zemin karından tıklayıp top yuvarla!"
                : "Kar Yuvarlama Modu kapalı (Alt + sürükle ile her zaman alabilirsin)", 3.0f);
        });
        menu.Items.Add(_miRollMode);

        _miSnowmen = new ToolStripMenuItem("⛄ Kardan Adamları Göster (Ctrl+Shift+M)", null, (_, _) =>
        {
            _engine.ToggleSnowmen();
            SyncChecks();
        });
        menu.Items.Add(_miSnowmen);

        _miWar = new ToolStripMenuItem("🎯 Kartopu Savaşı", null, (_, _) =>
        {
            _engine.Settings.SnowballWarEnabled = !_engine.Settings.SnowballWarEnabled;
            SyncChecks();
        });
        menu.Items.Add(_miWar);

        _miSurface = new ToolStripMenuItem("📁 Klasör & Pencere Üstü Kar", null, (_, _) =>
        {
            _engine.Settings.SurfaceAccumulation = !_engine.Settings.SurfaceAccumulation;
            SyncChecks();
        });
        menu.Items.Add(_miSurface);

        _miTree = new ToolStripMenuItem("🎄 Yılbaşı Ağacı", null, (_, _) =>
        {
            _engine.Settings.ShowChristmasTree = !_engine.Settings.ShowChristmasTree;
            SyncChecks();
        });
        menu.Items.Add(_miTree);

        _miCable = new ToolStripMenuItem("🚡 Teleferik", null, (_, _) =>
        {
            _engine.Settings.ShowCableCar = !_engine.Settings.ShowCableCar;
            SyncChecks();
        });
        menu.Items.Add(_miCable);

        _miSound = new ToolStripMenuItem("🔊 Ses Efektleri", null, (_, _) =>
        {
            _engine.Settings.SoundEnabled = !_engine.Settings.SoundEnabled;
            SyncChecks();
        });
        menu.Items.Add(_miSound);

        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add("✨ Ağaç Işık Modunu Değiştir", null, (_, _) => _engine.CycleTreeLights());
        menu.Items.Add("🧹 Tüm Karları Temizle", null, (_, _) => _engine.ClearAllSnow());
        menu.Items.Add("💨 Kardan Adamları Temizle", null, (_, _) => _engine.ClearSnowmenAndBalls());

        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add("❓ Kısayollar ve İpuçları", null, (_, _) =>
        {
            _engine.ShowToast("Ctrl+Shift+H: Hepsini Gizle/Aç | O: Sadece Kar | D: Tipi | K: Küreyici | M: Kardan Adam | S: Kar Topu", 6.5f);
        });
        menu.Items.Add("🚪 Çıkış", null, (_, _) => _onExit());

        menu.Opening += (_, _) => SyncChecks();
        SyncChecks();
        return menu;
    }

    private void SetIntensity(SnowIntensity intensity)
    {
        _engine.Settings.Intensity = intensity;
        SyncChecks();
    }

    public void SyncChecks()
    {
        _miMasterVisible.Checked = _engine.Settings.MasterVisible;
        _miOnlySnow.Checked = _engine.IsOnlySnowMode;
        _miOff.Checked = _engine.Settings.Intensity == SnowIntensity.Off;
        _miLight.Checked = _engine.Settings.Intensity == SnowIntensity.Light;
        _miNormal.Checked = _engine.Settings.Intensity == SnowIntensity.Normal;
        _miBlizzard.Checked = _engine.Settings.Intensity == SnowIntensity.Blizzard;
        _miRollMode.Checked = _engine.Settings.SnowballRollMode;
        _miSnowmen.Checked = _engine.Settings.ShowSnowmen;
        _miWar.Checked = _engine.Settings.SnowballWarEnabled;
        _miSurface.Checked = _engine.Settings.SurfaceAccumulation;
        _miTree.Checked = _engine.Settings.ShowChristmasTree;
        _miCable.Checked = _engine.Settings.ShowCableCar;
        _miSound.Checked = _engine.Settings.SoundEnabled;
    }

    private static (Icon icon, IntPtr handle) CreateSnowflakeIcon()
    {
        using var bmp = new Bitmap(32, 32);
        using var g = Graphics.FromImage(bmp);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.Clear(Color.Transparent);

        using var bgBrush = new SolidBrush(Color.FromArgb(235, 24, 52, 86));
        g.FillEllipse(bgBrush, 1, 1, 30, 30);

        using var pen = new Pen(Color.FromArgb(245, 248, 255), 2.1f) { StartCap = LineCap.Round, EndCap = LineCap.Round };
        float cx = 16f, cy = 16f, r = 10f;
        for (int i = 0; i < 3; i++)
        {
            float a = i * MathF.PI / 3f;
            float dx = MathF.Cos(a) * r;
            float dy = MathF.Sin(a) * r;
            g.DrawLine(pen, cx - dx, cy - dy, cx + dx, cy + dy);
        }

        IntPtr hIcon = bmp.GetHicon();
        return (Icon.FromHandle(hIcon), hIcon);
    }

    public void Dispose()
    {
        _notifyIcon.Visible = false;
        _notifyIcon.Dispose();
        _trayIcon.Dispose();
        if (_iconHandle != IntPtr.Zero)
            DestroyIcon(_iconHandle);
    }
}
