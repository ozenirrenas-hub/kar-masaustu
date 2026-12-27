using System.Globalization;

namespace KarMasaustu.Engine;

/// <summary>
/// Lightweight TR / EN localization (auto-detects Windows UI language, toggleable from the tray menu).
/// </summary>
public static class Strings
{
    public static bool IsTurkish { get; set; } =
        CultureInfo.CurrentUICulture.TwoLetterISOLanguageName.Equals("tr", System.StringComparison.OrdinalIgnoreCase);

    public static string T(string tr, string en) => IsTurkish ? tr : en;

    public static string AppTrayTooltip => T("Kar Masaüstü — Kış Overlay", "Kar Masaüstü — Winter Overlay");

    public static string StartupToast => T(
        "Kar Masaüstü aktif  •  Sağ alt ❄️ tepsi ikonuna sağ tıkla  •  Ctrl+Shift+H: Gizle  •  K: Küreyici  •  S: Kar Topu",
        "Kar Masaüstü active  •  Right-click ❄️ tray icon  •  Ctrl+Shift+H: Hide  •  K: Plow  •  S: Snowball");

    public static string SnowBurstToast => T("Hızlı Kar Patlaması! (Ctrl+Shift+D)", "Snow Burst! (Ctrl+Shift+D)");
    public static string SnowplowToast => T("Kar Küreyici Yola Çıktı! (Ctrl+Shift+K)", "Snowplow Dispatched! (Ctrl+Shift+K)");
    public static string ClearSnowToast => T("Tüm karlar temizlendi", "All snow cleared");
    public static string ResumedToast => T("Kar Masaüstü tekrar açıldı (Ctrl+Shift+H ile gizle)", "Kar Masaüstü shown (Ctrl+Shift+H to hide)");
    public static string OnlySnowOnToast => T("Sadece Kar Modu AÇIK (Ctrl+Shift+O ile oyuncakları geri getir)", "Snow-Only Mode ON (Ctrl+Shift+O to restore toys)");
    public static string OnlySnowOffToast => T("Sadece Kar Modu kapatıldı — kardan adamlar & süsler geri geldi!", "Snow-Only Mode OFF — snowmen & decor restored!");
    public static string SnowmenHiddenToast => T("Kardan adamlar gizlendi (Ctrl+Shift+M ile geri açabilirsin)", "Snowmen hidden (Ctrl+Shift+M to restore)");
    public static string SnowmenShownToast => T("Kardan adamlar geri geldi!", "Snowmen restored!");
    public static string ClearSnowmenToast => T("Kardan adamlar temizlendi", "Snowmen cleared");
    public static string SnowmanBuiltToast => T(
        "Yeni kardan adam oluşturuldu! (3. kar topuyla büyütebilir, sağ tıkla şapka değiştirebilirsin)",
        "Snowman built! (Stack a 3rd snowball to grow, right-click to swap hats)");
    public static string SnowballSpawnedToast => T(
        "Kar topu oluşturuldu! İkisini üst üste koy → Kardan Adam!",
        "Snowball spawned! Stack two together → Snowman!");
    public static string NewSnowmanToast => T(
        "Yeni kardan adam geldi! (Sağ tık/çift tık = Şapka değiştir)",
        "New snowman added! (Right-click / double-click to swap hat)");
    public static string DecorOnToast => T("Yılbaşı Ağacı & Teleferik açıldı", "Christmas Tree & Cable Car shown");
    public static string DecorOffToast => T("Yılbaşı Ağacı & Teleferik gizlendi", "Christmas Tree & Cable Car hidden");
    public static string RollModeOnToast => T(
        "Kar Yuvarlama Modu AÇIK: Zemin karından tıklayıp top yuvarla!",
        "Snowball Roll Mode ON: Click & drag on ground snow to roll a ball!");
    public static string RollModeOffToast => T(
        "Kar Yuvarlama Modu kapalı (Alt + sürükle ile her zaman alabilirsin)",
        "Snowball Roll Mode off (hold Alt + drag anytime)");
    public static string ShortcutsToast => T(
        "Ctrl+Shift+H: Gizle/Aç | O: Sadece Kar | D: Tipi | K: Küreyici | M: Kardan Adam | S: Kar Topu | T: Ağaç/Teleferik",
        "Ctrl+Shift+H: Hide/Show | O: Snow Only | D: Burst | K: Plow | M: Snowmen | S: Snowball | T: Tree/Cable Car");
}
