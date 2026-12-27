# ❄️ Kar Masaüstü

**English** | **[🇹🇷 Türkçe](README.tr.md)**

**A lightweight, native Windows winter desktop overlay written in C# (.NET 10 + WPF + SkiaSharp) with real-time snow physics, folder & window-ledge snow accumulation, interactive snowmen, a snowplow, a Christmas tree, and a cable car.**

![Kar Masaüstü Live Demo](assets/demo.gif)

---

## ⬇️ Download

Download the latest standalone `.exe` for **Windows 10/11 (x64)** — no .NET runtime installation required:

👉 **[Download Latest Release (`KarMasaustu.exe`)](https://github.com/ozenirrenas-hub/kar-masaustu/releases/latest)**

> **Windows SmartScreen Notice:** Because this is an unsigned, indie open-source executable, Windows may show a *"Windows protected your PC"* prompt on first launch. Click **More info → Run anyway**, or build directly from source below.

---

## ✨ Features

- **📁 Folder & Window Ledge Snow:** Snowflakes realistically pile up on top of desktop folders and open windows. Shake or drag a window sharply and the snow slides and spills off the edges with real inertia.
- **⛄ Interactive Snowmen & Snowball Wars:** Spawn snowballs, stack them to build 2-tier or 3-tier snowmen, right-click / double-click to swap hats (Top Hat, Beanie, Viking, Crown, Santa), and watch them toss snowballs at each other.
- **🚜 Animated Snowplow:** Press `Ctrl + Shift + K` to dispatch a snowplow with headlights that sweeps accumulated snow right off your taskbar.
- **🎄 Christmas Tree & 🚡 Cable Car:** Cycle warm light modes on the Christmas tree and watch illuminated cable cars glide along the top of your screen.
- **⚡ Low CPU & Adaptive VSync (60–300 Hz):** Hardware `DwmFlush` VSync automatically adapts to your monitor refresh rate — ~3% CPU during calm snowfall and **0% CPU** when hidden.
- **🌐 Auto English / Turkish UI:** Automatically matches your Windows language (switchable anytime from the system tray menu).
- **🔊 100% Offline & Procedural Audio:** Zero external audio files, zero network calls, zero telemetry.

---

## ⌨️ Hotkeys

The app lives quietly in your bottom-right **System Tray (`❄️`)**. Right-click the tray icon for all settings, or use global hotkeys anywhere:

| Shortcut | Action |
| :--- | :--- |
| `Ctrl + Shift + H` | Hide / Show all (0% CPU when hidden) |
| `Ctrl + Shift + O` | Snow-Only mode (hide toys, keep snow) |
| `Ctrl + Shift + D` | Trigger Snow Burst (blizzard) |
| `Ctrl + Shift + K` | Dispatch Snowplow |
| `Ctrl + Shift + S` | Spawn Snowball at cursor |
| `Ctrl + Shift + T` | Toggle Christmas Tree & Cable Car |
| `Ctrl + Shift + M` | Toggle Snowmen |
| `Alt + Drag` | Roll a snowball from ground snow |

---

## 🔒 Security & Transparency

- **100% Offline:** No internet access, no analytics, no auto-updaters, and no registry modifications.
- **Desktop Folder Detection:** `Native/SurfaceTracker.cs` reads desktop icon bounding rectangles (`LVM_GETITEMRECT`) so snow aligns cleanly on top of your folders. It uses standard Win32 calls (`OpenProcess`, `VirtualAllocEx`, `ReadProcessMemory`) and releases all handles and allocations in a `finally` block. You can disable *"Folder & Window Ledge Snow"* anytime from the tray menu.

---

## 🛠️ Build from Source

Requires **.NET 10 SDK (Windows x64)**:

```powershell
dotnet publish KarMasaustu.csproj -c Release -r win-x64 --self-contained true `
  -p:PublishSingleFile=true `
  -p:IncludeNativeLibrariesForSelfExtract=true `
  -p:EnableCompressionInSingleFile=true `
  -p:DebugType=none `
  -p:DebugSymbols=false `
  -o dist\release
```

Output: `dist\release\KarMasaustu.exe`

---

## 📄 License

[MIT License](LICENSE)
