# ❄️ Kar Masaüstü

**Windows masaüstüne doğal, hafif ve etkileşimli bir kış atmosferi getiren native C# (.NET + WPF + SkiaSharp) overlay uygulaması.**

*A lightweight, native Windows winter desktop overlay with real-time snow physics, folder & window-ledge snow accumulation, interactive snowmen, a snowplow, a Christmas tree, and a cable car.*

![Kar Masaüstü Preview](assets/preview.png)

---

## ⬇️ İndir / Download

En son hazır sürümü tek tıkla indirin (ekstra .NET kurulumu gerektirmez):

👉 **[Son Sürümü İndir (`KarMasaustu.exe`)](https://github.com/ozenirrenas-hub/kar-masaustu/releases/latest)**

> **Windows SmartScreen Notu:** Açık kaynaklı ve imzasız bireysel bir `.exe` olduğu için Windows ilk açılışta *"Windows bilgisayarınızı korudu"* uyarısı gösterebilir. **Ek bilgi → Yine de çalıştır** diyebilir ya da aşağıdan doğrudan kaynak koddan kendiniz derleyebilirsiniz.

---

## ✨ Özellikler / Features

- **📁 Klasör & Pencere Üstü Kar Birikimi:** Kar taneleri masaüstü klasörlerinin ve açık pencerelerin üst kenarlarında birikir; pencereyi hızlıca salladığınızda kar ataletle kayıp kenardan dökülür.
- **⛄ Etkileşimli Kardan Adam & Kartopu Savaşı:** Kar topları oluşturup üst üste koyarak kardan adam yapın, şapkalarını değiştirin (sağ tık / çift tık), kartopu fırlatın.
- **🚜 Kar Küreyici:** Tek kısayolla masaüstündeki birikmiş karı süpüren animasyonlu kar küreyici gönderin.
- **🎄 Yılbaşı Ağacı & 🚡 Teleferik:** Işık modu değiştirilebilir yılbaşı ağacı ve istasyonda frenleyen animasyonlu teleferik.
- **⚡ Düşük CPU & Adaptif VSync (60–300 Hz):** Donanım VSync (`DwmFlush`) ile monitör hızınıza uyum sağlar; sakin sahnede ~%3 CPU, gizliyken **%0 CPU** tüketir.
- **🔊 %100 Offline & Prosedürel Sesler:** Harici ses dosyası, internet bağlantısı veya telemetri yok.

---

## ⌨️ Kısayollar / Hotkeys

Uygulama sistem tepsisinde (System Tray) çalışır. Menüye tepsi ikonuna sağ tıklayarak ulaşabilir veya aşağıdaki global kısayolları kullanabilirsiniz:

| Kısayol | İşlev |
| :--- | :--- |
| `Ctrl + Shift + H` | Her şeyi gizle / göster (gizliyken %0 CPU) |
| `Ctrl + Shift + O` | Sadece Kar modu |
| `Ctrl + Shift + D` | Hızlı kar patlaması (tipi) |
| `Ctrl + Shift + K` | Kar küreyici gönder |
| `Ctrl + Shift + S` | İmleç konumunda kar topu oluştur |
| `Ctrl + Shift + T` | Yılbaşı ağacı & teleferiği aç / kapat |
| `Ctrl + Shift + M` | Kardan adamları aç / kapat |
| `Alt + Sürükle` | Zemin karından kar topu yuvarla |

---

## 🔒 Güvenlik ve Şeffaflık / Security & Transparency

- **%100 Offline:** Ağ erişimi, analitik, güncelleme kontrolü veya kayıt defteri değişikliği içermez.
- **Masaüstü Klasör Koordinatları:** `Native/SurfaceTracker.cs`, yalnızca masaüstü simgelerinin ekrandaki konumlarını (`LVM_GETITEMRECT`) okuyarak karın klasörlerin tam üstüne hizalanmasını sağlar. Bu işlem için standart Windows Win32 API çağrıları (`OpenProcess`, `VirtualAllocEx`, `ReadProcessMemory`) kullanılır ve bellek/handle kaynakları her tarama sonunda `finally` bloğunda serbest bırakılır. İsterseniz sistem tepsisinden *"Klasör & Pencere Üstü Kar"* seçeneğini kapatabilirsiniz.

---

## 🛠️ Kaynak Koddan Derleme / Build from Source

Gereksinim: **.NET 10 SDK (Windows x64)**

```powershell
dotnet publish KarMasaustu.csproj -c Release -r win-x64 --self-contained true `
  -p:PublishSingleFile=true `
  -p:IncludeNativeLibrariesForSelfExtract=true `
  -p:EnableCompressionInSingleFile=true `
  -p:DebugType=none `
  -p:DebugSymbols=false `
  -o dist\release
```

Çıktı `dist\release\KarMasaustu.exe` konumunda oluşur.

---

## 📄 Lisans / License

[MIT License](LICENSE)
