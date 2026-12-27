# ❄️ Kar Masaüstü

**Windows masaüstüne doğal, hafif ve etkileşimli bir kış atmosferi getiren native C# (.NET 10 + WPF + SkiaSharp) overlay uygulaması.**

*A lightweight, native Windows winter desktop overlay with real-time snow physics, folder & window-ledge snow accumulation, interactive snowmen, a snowplow, a Christmas tree, and a cable car.*

![Kar Masaüstü Live Demo](assets/demo.gif)

---

## ⬇️ İndir / Download

En son hazır sürümü tek tıkla indirin (ekstra .NET kurulumu gerektirmez — Windows 10/11 x64):

👉 **[Son Sürümü İndir (`KarMasaustu.exe`)](https://github.com/ozenirrenas-hub/kar-masaustu/releases/latest)**

> **Windows SmartScreen Notu / SmartScreen Notice:** Açık kaynaklı ve imzasız bireysel bir `.exe` olduğu için Windows ilk açılışta uyarı gösterebilir (*Ek bilgi → Yine de çalıştır* / *More info → Run anyway*) veya aşağıdan doğrudan kaynak koddan derleyebilirsiniz.

---

## ✨ Özellikler / Features

- **📁 Klasör & Pencere Üstü Kar Birikimi / Folder & Window Ledge Snow:** Kar taneleri masaüstü klasörlerinin ve açık pencerelerin üst kenarlarında birikir; pencereyi hızlıca salladığınızda kar ataletle kayıp kenardan dökülür.
- **⛄ Etkileşimli Kardan Adam & Kartopu Savaşı / Interactive Snowmen & Snowball War:** Kar topları oluşturup üst üste koyarak kardan adam yapın, şapkalarını değiştirin (sağ tık / çift tık), kartopu fırlatın.
- **🚜 Kar Küreyici / Snowplow:** Tek kısayolla görev çubuğu üzerindeki birikmiş karı süpüren animasyonlu kar küreyici gönderin.
- **🎄 Yılbaşı Ağacı & 🚡 Teleferik / Christmas Tree & Cable Car:** Işık modu değiştirilebilir yılbaşı ağacı ve istasyonda frenleyen animasyonlu teleferik.
- **⚡ Düşük CPU & Adaptif VSync (60–300 Hz) / Adaptive VSync:** Donanım VSync (`DwmFlush`) ile 60–300 Hz monitörlere otomatik uyum sağlar; sakin sahnede ~%3 CPU, gizliyken **%0 CPU** tüketir.
- **🌐 Otomatik Türkçe / İngilizce Arayüz / Auto TR & EN UI:** Sistem dilini otomatik algılar; sistem tepsisinden tek tıkla değiştirilebilir.
- **🔊 %100 Offline & Prosedürel Sesler / 100% Offline Procedural Audio:** Harici ses dosyası, internet bağlantısı veya telemetri yok.

---

## ⌨️ Kısayollar / Hotkeys

Uygulama sağ alt sistem tepsisinde (`❄️`) çalışır. Tepsi ikonuna sağ tıklayarak tüm ayarlara ulaşabilir veya global kısayolları kullanabilirsiniz:

| Kısayol / Shortcut | Türkçe | English |
| :--- | :--- | :--- |
| `Ctrl + Shift + H` | Her şeyi gizle / göster (%0 CPU) | Hide / Show all (0% CPU) |
| `Ctrl + Shift + O` | Sadece Kar modu | Snow-Only mode |
| `Ctrl + Shift + D` | Hızlı kar patlaması (tipi) | Snow burst |
| `Ctrl + Shift + K` | Kar küreyici gönder | Dispatch snowplow |
| `Ctrl + Shift + S` | İmleç konumunda kar topu oluştur | Spawn snowball at cursor |
| `Ctrl + Shift + T` | Yılbaşı ağacı & teleferik | Toggle tree & cable car |
| `Ctrl + Shift + M` | Kardan adamları aç / kapat | Toggle snowmen |
| `Alt + Sürükle / Drag` | Zemin karından kar topu yuvarla | Roll snowball from ground snow |

---

## 🔒 Güvenlik ve Şeffaflık / Security & Transparency

- **%100 Offline:** Ağ erişimi, analitik, güncelleme kontrolü veya kayıt defteri değişikliği içermez.
- **Masaüstü Klasör Koordinatları:** `Native/SurfaceTracker.cs`, yalnızca masaüstü simgelerinin ekrandaki konumlarını (`LVM_GETITEMRECT`) okuyarak karın klasörlerin tam üstüne hizalanmasını sağlar. Bu işlem için standart Windows Win32 API çağrıları (`OpenProcess`, `VirtualAllocEx`, `ReadProcessMemory`) kullanılır ve bellek/handle kaynakları her tarama sonunda `finally` bloğunda serbest bırakılır. İsterseniz tepsi menüsünden *"Klasör & Pencere Üstü Kar"* seçeneğini kapatabilirsiniz.

---

## 🛠️ Kaynak Koddan Derleme / Build from Source

Gereksinim / Requirement: **.NET 10 SDK (Windows x64)**

```powershell
dotnet publish KarMasaustu.csproj -c Release -r win-x64 --self-contained true `
  -p:PublishSingleFile=true `
  -p:IncludeNativeLibrariesForSelfExtract=true `
  -p:EnableCompressionInSingleFile=true `
  -p:DebugType=none `
  -p:DebugSymbols=false `
  -o dist\release
```

Çıktı / Output: `dist\release\KarMasaustu.exe`

---

## 📄 Lisans / License

[MIT License](LICENSE)
