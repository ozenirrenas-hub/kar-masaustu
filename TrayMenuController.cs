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
    private ToolStripMenuItem _miLangTr = null!;
    private ToolStripMenuItem _miLangEn = null!;

    public TrayMenuController(SnowEngine engine, Func<(float x, float y)> getCursorLogical, Action onExit)
    {
        _engine = engine;
        _getCursorLogical = getCursorLogical;
        _onExit = onExit;

        (_trayIcon, _iconHandle) = CreateSnowflakeIcon();

        _notifyIcon = new NotifyIcon
        {
            Icon = _trayIcon,
            Text = Strings.AppTrayTooltip,
            Visible = true,
            ContextMenuStrip = BuildContextMenu()
        };

        _notifyIcon.DoubleClick += (_, _) => _engine.TriggerSnowBurst();
    }

    private void RebuildMenu()
    {
        var oldMenu = _notifyIcon.ContextMenuStrip;
        _notifyIcon.Text = Strings.AppTrayTooltip;
        _notifyIcon.ContextMenuStrip = BuildContextMenu();
        oldMenu?.Dispose();
    }

    private ContextMenuStrip BuildContextMenu()
    {
        var menu = new ContextMenuStrip();

        _miMasterVisible = new ToolStripMenuItem(
            Strings.T("👁️ Her Şeyi Göster / Gizle (Ctrl+Shift+H)", "👁️ Show / Hide All (Ctrl+Shift+H)"),
            null,
            (_, _) => { _engine.ToggleMasterVisible(); SyncChecks(); });
        menu.Items.Add(_miMasterVisible);

        _miOnlySnow = new ToolStripMenuItem(
            Strings.T("❄️ Sadece Kar Modu (Ctrl+Shift+O)", "❄️ Snow-Only Mode (Ctrl+Shift+O)"),
            null,
            (_, _) => { _engine.ToggleOnlySnowMode(); SyncChecks(); });
        menu.Items.Add(_miOnlySnow);

        menu.Items.Add(new ToolStripSeparator());

        menu.Items.Add(
            Strings.T("🌨️ Hızlı Kar Patlaması (Ctrl+Shift+D)", "🌨️ Snow Burst (Ctrl+Shift+D)"),
            null,
            (_, _) => _engine.TriggerSnowBurst());
        menu.Items.Add(
            Strings.T("🚜 Kar Küreyici Gönder (Ctrl+Shift+K)", "🚜 Dispatch Snowplow (Ctrl+Shift+K)"),
            null,
            (_, _) => _engine.TriggerSnowplow());
        menu.Items.Add(
            Strings.T("⚪ Kar Topu Oluştur (Ctrl+Shift+S)", "⚪ Spawn Snowball (Ctrl+Shift+S)"),
            null,
            (_, _) =>
            {
                if (!_engine.Settings.ShowSnowmen)
                    _engine.Settings.ShowSnowmen = true;
                var (cx, cy) = _getCursorLogical();
                _engine.SpawnSnowballAt(cx, Math.Min(cy, _engine.GroundY - 22f), 17f);
                SyncChecks();
                _engine.ShowToast(Strings.SnowballSpawnedToast, 3.0f);
            });
        menu.Items.Add(
            Strings.T("⛄ Yeni Kardan Adam Ekle", "⛄ Add New Snowman"),
            null,
            (_, _) =>
            {
                if (!_engine.Settings.ShowSnowmen)
                    _engine.Settings.ShowSnowmen = true;
                float x = 140f + Random.Shared.NextSingle() * Math.Max(100f, _engine.Width - 280f);
                _engine.SpawnSnowman(x, threeTier: true, scale: 0.92f + Random.Shared.NextSingle() * 0.22f);
                SyncChecks();
                _engine.ShowToast(Strings.NewSnowmanToast, 3.0f);
            });

        menu.Items.Add(new ToolStripSeparator());

        // Snow Intensity submenu
        var intensityMenu = new ToolStripMenuItem(Strings.T("🌨️ Kar Yoğunluğu", "🌨️ Snow Intensity"));
        _miOff = new ToolStripMenuItem(Strings.T("Kapalı", "Off"), null, (_, _) => SetIntensity(SnowIntensity.Off));
        _miLight = new ToolStripMenuItem(Strings.T("Hafif", "Light"), null, (_, _) => SetIntensity(SnowIntensity.Light));
        _miNormal = new ToolStripMenuItem(Strings.T("Normal", "Normal"), null, (_, _) => SetIntensity(SnowIntensity.Normal));
        _miBlizzard = new ToolStripMenuItem(Strings.T("Tipi", "Blizzard"), null, (_, _) => SetIntensity(SnowIntensity.Blizzard));
        intensityMenu.DropDownItems.AddRange(new ToolStripItem[] { _miOff, _miLight, _miNormal, _miBlizzard });
        menu.Items.Add(intensityMenu);

        _miRollMode = new ToolStripMenuItem(
            Strings.T("🧤 Kar Topu Yuvarlama Modu", "🧤 Snowball Roll Mode"),
            null,
            (_, _) =>
            {
                _engine.Settings.SnowballRollMode = !_engine.Settings.SnowballRollMode;
                SyncChecks();
                _engine.ShowToast(_engine.Settings.SnowballRollMode
                    ? Strings.RollModeOnToast
                    : Strings.RollModeOffToast, 3.0f);
            });
        menu.Items.Add(_miRollMode);

        _miSnowmen = new ToolStripMenuItem(
            Strings.T("⛄ Kardan Adamları Göster (Ctrl+Shift+M)", "⛄ Show Snowmen (Ctrl+Shift+M)"),
            null,
            (_, _) => { _engine.ToggleSnowmen(); SyncChecks(); });
        menu.Items.Add(_miSnowmen);

        _miWar = new ToolStripMenuItem(
            Strings.T("🎯 Kartopu Savaşı", "🎯 Snowball War"),
            null,
            (_, _) => { _engine.Settings.SnowballWarEnabled = !_engine.Settings.SnowballWarEnabled; SyncChecks(); });
        menu.Items.Add(_miWar);

        _miSurface = new ToolStripMenuItem(
            Strings.T("📁 Klasör & Pencere Üstü Kar", "📁 Folder & Window Ledge Snow"),
            null,
            (_, _) => { _engine.Settings.SurfaceAccumulation = !_engine.Settings.SurfaceAccumulation; SyncChecks(); });
        menu.Items.Add(_miSurface);

        _miTree = new ToolStripMenuItem(
            Strings.T("🎄 Yılbaşı Ağacı", "🎄 Christmas Tree"),
            null,
            (_, _) => { _engine.Settings.ShowChristmasTree = !_engine.Settings.ShowChristmasTree; SyncChecks(); });
        menu.Items.Add(_miTree);

        _miCable = new ToolStripMenuItem(
            Strings.T("🚡 Teleferik", "🚡 Cable Car"),
            null,
            (_, _) => { _engine.Settings.ShowCableCar = !_engine.Settings.ShowCableCar; SyncChecks(); });
        menu.Items.Add(_miCable);

        _miSound = new ToolStripMenuItem(
            Strings.T("🔊 Ses Efektleri", "🔊 Sound Effects"),
            null,
            (_, _) => { _engine.Settings.SoundEnabled = !_engine.Settings.SoundEnabled; SyncChecks(); });
        menu.Items.Add(_miSound);

        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add(
            Strings.T("✨ Ağaç Işık Modunu Değiştir", "✨ Cycle Tree Lights"),
            null,
            (_, _) => _engine.CycleTreeLights());
        menu.Items.Add(
            Strings.T("🧹 Tüm Karları Temizle", "🧹 Clear All Snow"),
            null,
            (_, _) => _engine.ClearAllSnow());
        menu.Items.Add(
            Strings.T("💨 Kardan Adamları Temizle", "💨 Clear Snowmen"),
            null,
            (_, _) => _engine.ClearSnowmenAndBalls());

        menu.Items.Add(new ToolStripSeparator());

        // Language switcher
        var langMenu = new ToolStripMenuItem("🌐 Dil / Language");
        _miLangTr = new ToolStripMenuItem("Türkçe", null, (_, _) => SetLanguage(true));
        _miLangEn = new ToolStripMenuItem("English", null, (_, _) => SetLanguage(false));
        langMenu.DropDownItems.AddRange(new ToolStripItem[] { _miLangTr, _miLangEn });
        menu.Items.Add(langMenu);

        menu.Items.Add(
            Strings.T("❓ Kısayollar ve İpuçları", "❓ Hotkeys & Tips"),
            null,
            (_, _) => _engine.ShowToast(Strings.ShortcutsToast, 6.5f));
        menu.Items.Add(
            Strings.T("🚪 Çıkış", "🚪 Exit"),
            null,
            (_, _) => _onExit());

        menu.Opening += (_, _) => SyncChecks();
        SyncChecks();
        return menu;
    }

    private void SetLanguage(bool turkish)
    {
        if (Strings.IsTurkish == turkish) return;
        Strings.IsTurkish = turkish;
        RebuildMenu();
        _engine.ShowToast(turkish ? "Dil: Türkçe" : "Language: English", 2.0f);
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
        _miLangTr.Checked = Strings.IsTurkish;
        _miLangEn.Checked = !Strings.IsTurkish;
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
