using System;
using System.IO;
using System.Threading;
using System.Windows;
using KarMasaustu.Engine;
using KarMasaustu.Native;
using KarMasaustu.Rendering;
using SkiaSharp;

namespace KarMasaustu;

public partial class App : System.Windows.Application
{
    private static Mutex? _singleInstanceMutex;

    protected override void OnStartup(StartupEventArgs e)
    {
        // Optional headless visual-verification snapshot mode
        if (e.Args.Length >= 2 && e.Args[0] == "--render-preview")
        {
            RenderPreviewSnapshot(e.Args[1]);
            Shutdown(0);
            return;
        }

        _singleInstanceMutex = new Mutex(true, "KarMasaustu_SingleInstance_Mutex", out bool createdNew);
        if (!createdNew)
        {
            Shutdown();
            return;
        }
        base.OnStartup(e);
    }

    private static void RenderPreviewSnapshot(string outPath)
    {
        using var sound = new SoundFx();
        var engine = new SnowEngine(sound);
        engine.Settings.SoundEnabled = false;
        engine.Initialize(1600f, 900f, 860f);

        // Simulate desktop folder icons & an open window ledge so we verify snow accumulation visually
        var fakeSurfaces = new System.Collections.Generic.List<TrackedSurface>
        {
            new() { Id = "icon_0", IsDesktopIcon = true, Left = 28, Top = 48, Right = 96, Bottom = 112 },
            new() { Id = "icon_1", IsDesktopIcon = true, Left = 28, Top = 148, Right = 96, Bottom = 212 },
            new() { Id = "icon_2", IsDesktopIcon = true, Left = 28, Top = 248, Right = 96, Bottom = 312 },
            new() { Id = "win_demo", IsDesktopIcon = false, Left = 420, Top = 240, Right = 1040, Bottom = 620 }
        };
        engine.UpdateSurfaces(fakeSurfaces, 1f / 60f);

        // Showcase more hats + snowball + snowplow + snowball war in mid-action
        engine.SpawnSnowman(490f, true, 0.94f, SnowmanHat.Beanie);
        engine.SpawnSnowman(740f, true, 1.02f, SnowmanHat.Viking);
        engine.SpawnSnowman(940f, false, 0.85f, SnowmanHat.Crown);
        engine.SpawnSnowballAt(365f, 825f, 19f);

        for (int f = 0; f < 220; f++)
            engine.Step(1f / 60f);

        // Simulate whipping the window sharply sideways then stopping suddenly (real inertia slide + edge spillover!)
        for (int s = 0; s < 10; s++)
        {
            fakeSurfaces[3].Left += 24f;
            fakeSurfaces[3].Right += 24f;
            engine.UpdateSurfaces(fakeSurfaces, 1f / 60f);
            engine.Step(1f / 60f);
        }
        // Sudden stop -> snow surges rightward & spills off right edge!
        for (int s = 0; s < 14; s++)
        {
            engine.UpdateSurfaces(fakeSurfaces, 1f / 60f);
            engine.Step(1f / 60f);
        }

        using var surface = SKSurface.Create(new SKImageInfo(1600, 900, SKColorType.Bgra8888, SKAlphaType.Premul));
        var canvas = surface.Canvas;

        // Draw a realistic dark winter desktop wallpaper backdrop behind the transparent overlay
        using var bgPaint = new SKPaint();
        bgPaint.Shader = SKShader.CreateLinearGradient(
            new SKPoint(0, 0), new SKPoint(0, 900),
            new[] { new SKColor(18, 28, 44), new SKColor(28, 42, 64), new SKColor(22, 32, 48) },
            SKShaderTileMode.Clamp);
        canvas.DrawRect(0, 0, 1600, 900, bgPaint);

        // Mock folder icons & app window on backdrop so snow alignment is crystal clear
        using var mockPaint = new SKPaint { IsAntialias = true };
        mockPaint.Color = new SKColor(216, 174, 72, 220);
        canvas.DrawRoundRect(new SKRoundRect(new SKRect(34, 50, 90, 94), 5, 5), mockPaint);
        canvas.DrawRoundRect(new SKRoundRect(new SKRect(34, 150, 90, 194), 5, 5), mockPaint);
        canvas.DrawRoundRect(new SKRoundRect(new SKRect(34, 250, 90, 294), 5, 5), mockPaint);

        mockPaint.Color = new SKColor(32, 38, 48, 240);
        canvas.DrawRoundRect(new SKRoundRect(new SKRect(fakeSurfaces[3].Left, fakeSurfaces[3].Top, fakeSurfaces[3].Right, fakeSurfaces[3].Bottom), 8, 8), mockPaint);
        mockPaint.Color = new SKColor(16, 20, 28, 245);
        canvas.DrawRect(0, 860, 1600, 40, mockPaint); // Mock taskbar

        // Composite actual overlay layer on top!
        using var overlaySurf = SKSurface.Create(new SKImageInfo(1600, 900, SKColorType.Bgra8888, SKAlphaType.Premul));
        using var renderer = new SnowRenderer();
        renderer.Render(overlaySurf.Canvas, engine, 1f, 1f);
        using var overlayImg = overlaySurf.Snapshot();
        canvas.DrawImage(overlayImg, 0f, 0f, SKSamplingOptions.Default);

        using var finalImg = surface.Snapshot();
        using var data = finalImg.Encode(SKEncodedImageFormat.Png, 95);
        string? outDir = Path.GetDirectoryName(outPath);
        if (!string.IsNullOrEmpty(outDir))
            Directory.CreateDirectory(outDir);
        using var fs = File.Create(outPath);
        data.SaveTo(fs);
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _singleInstanceMutex?.ReleaseMutex();
        _singleInstanceMutex?.Dispose();
        base.OnExit(e);
    }
}
