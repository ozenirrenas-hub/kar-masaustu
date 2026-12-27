using System;
using System.Collections.Generic;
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

        // Optional headless 60fps demo frame sequence renderer for showcase GIF/MP4
        if (e.Args.Length >= 2 && e.Args[0] == "--render-demo-frames")
        {
            RenderDemoSequence(e.Args[1]);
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

    private static void DrawDesktopBackdrop(
        SKCanvas canvas,
        int width,
        int height,
        float groundY,
        List<TrackedSurface> surfaces)
    {
        // Deep alpine night desktop wallpaper
        using var bgPaint = new SKPaint();
        bgPaint.Shader = SKShader.CreateLinearGradient(
            new SKPoint(0, 0), new SKPoint(width * 0.25f, height),
            new[] { new SKColor(12, 18, 30), new SKColor(19, 30, 48), new SKColor(15, 22, 36) },
            SKShaderTileMode.Clamp);
        canvas.DrawRect(0, 0, width, height, bgPaint);

        // Subtle atmospheric horizon glow
        using var glowPaint = new SKPaint { IsAntialias = true };
        glowPaint.Shader = SKShader.CreateRadialGradient(
            new SKPoint(width * 0.62f, height * 0.36f),
            width * 0.55f,
            new[] { new SKColor(52, 92, 138, 42), new SKColor(15, 22, 36, 0) },
            SKShaderTileMode.Clamp);
        canvas.DrawRect(0, 0, width, height, glowPaint);

        using var fill = new SKPaint { IsAntialias = true, Style = SKPaintStyle.Fill };
        using var stroke = new SKPaint { IsAntialias = true, Style = SKPaintStyle.Stroke, StrokeWidth = 1f };

        // Draw realistic stylized desktop folders & dark app window
        for (int i = 0; i < surfaces.Count; i++)
        {
            var s = surfaces[i];
            if (s.IsDesktopIcon)
            {
                float fx = s.Left - 2f;
                float fy = s.Top + 1f;
                float fw = (s.Right - s.Left) + 4f;
                float fh = (s.Bottom - s.Top) - 18f;

                // Folder tab
                fill.Color = new SKColor(194, 150, 56, 235);
                canvas.DrawRoundRect(new SKRoundRect(new SKRect(fx, fy - 5f, fx + fw * 0.44f, fy + 6f), 3f, 3f), fill);
                // Folder body
                fill.Color = new SKColor(224, 178, 74, 240);
                canvas.DrawRoundRect(new SKRoundRect(new SKRect(fx, fy, fx + fw, fy + fh), 5f, 5f), fill);
                // Subtle top highlight
                fill.Color = new SKColor(246, 212, 122, 130);
                canvas.DrawRect(fx + 3f, fy + 3f, fw - 6f, 3f, fill);
                // Subtle label bar below folder
                fill.Color = new SKColor(225, 234, 248, 125);
                canvas.DrawRoundRect(new SKRoundRect(new SKRect(fx + 5f, fy + fh + 7f, fx + fw - 5f, fy + fh + 12f), 2f, 2f), fill);
            }
            else
            {
                // Sleek dark Windows 11 code/app window
                var winRect = new SKRect(s.Left, s.Top, s.Right, s.Bottom);
                // Soft drop shadow
                fill.Color = new SKColor(0, 0, 0, 95);
                canvas.DrawRoundRect(new SKRoundRect(new SKRect(winRect.Left + 4, winRect.Top + 10, winRect.Right + 4, winRect.Bottom + 14), 10f, 10f), fill);
                // Window surface
                fill.Color = new SKColor(24, 29, 38, 246);
                canvas.DrawRoundRect(new SKRoundRect(winRect, 10f, 10f), fill);
                // Titlebar band
                fill.Color = new SKColor(31, 38, 50, 250);
                canvas.DrawRoundRect(new SKRoundRect(new SKRect(winRect.Left, winRect.Top, winRect.Right, winRect.Top + 32f), 10f, 10f), fill);
                canvas.DrawRect(winRect.Left, winRect.Top + 20f, winRect.Width, 12f, fill);
                // Hairline window border
                stroke.Color = new SKColor(120, 145, 180, 52);
                canvas.DrawRoundRect(new SKRoundRect(winRect, 10f, 10f), stroke);
                // Minimal window buttons on top right
                float btnY = winRect.Top + 16f;
                fill.Color = new SKColor(148, 163, 184, 150);
                canvas.DrawCircle(winRect.Right - 58f, btnY, 4f, fill);
                canvas.DrawCircle(winRect.Right - 40f, btnY, 4f, fill);
                fill.Color = new SKColor(224, 108, 117, 190);
                canvas.DrawCircle(winRect.Right - 22f, btnY, 4f, fill);
                // Subtle minimalist code lines inside window
                float lineY = winRect.Top + 56f;
                float[] lineWidths = { 0.42f, 0.64f, 0.50f, 0.72f, 0.36f, 0.58f, 0.46f, 0.66f, 0.30f };
                SKColor[] accents =
                {
                    new SKColor(97, 175, 239, 95),
                    new SKColor(148, 163, 184, 60),
                    new SKColor(152, 195, 121, 80),
                    new SKColor(148, 163, 184, 58),
                    new SKColor(198, 120, 221, 80),
                    new SKColor(148, 163, 184, 55),
                    new SKColor(86, 182, 194, 85),
                    new SKColor(148, 163, 184, 52),
                    new SKColor(229, 192, 123, 75)
                };
                for (int li = 0; li < lineWidths.Length && lineY < winRect.Bottom - 24f; li++)
                {
                    float indent = (li % 3 == 0) ? 26f : 48f;
                    float lw = (winRect.Width - indent - 42f) * lineWidths[li];
                    fill.Color = accents[li];
                    canvas.DrawRoundRect(new SKRoundRect(new SKRect(winRect.Left + indent, lineY, winRect.Left + indent + lw, lineY + 7f), 3f, 3f), fill);
                    lineY += 22f;
                }
            }
        }

        // Translucent dark Windows 11 taskbar
        fill.Color = new SKColor(14, 18, 26, 242);
        canvas.DrawRect(0, groundY, width, height - groundY, fill);
        stroke.Color = new SKColor(255, 255, 255, 24);
        canvas.DrawLine(0, groundY, width, groundY, stroke);

        // Centered minimal taskbar icons
        float tbH = height - groundY;
        float iconS = Math.Min(22f, tbH * 0.55f);
        float iconY = groundY + (tbH - iconS) * 0.5f;
        SKColor[] tbCols =
        {
            new SKColor(56, 189, 248, 210),
            new SKColor(224, 178, 74, 200),
            new SKColor(99, 102, 241, 200),
            new SKColor(52, 211, 153, 195),
            new SKColor(244, 114, 182, 190)
        };
        float startX = width * 0.5f - (tbCols.Length * (iconS + 14f) - 14f) * 0.5f;
        for (int k = 0; k < tbCols.Length; k++)
        {
            fill.Color = tbCols[k];
            canvas.DrawRoundRect(new SKRoundRect(new SKRect(startX + k * (iconS + 14f), iconY, startX + k * (iconS + 14f) + iconS, iconY + iconS), 5f, 5f), fill);
        }
    }

    private static void RenderDemoSequence(string outDir)
    {
        Directory.CreateDirectory(outDir);

        const int W = 1280;
        const int H = 720;
        const float GroundY = 678f;
        const int TotalFrames = 720; // 12.0s @ 60fps
        const float Dt = 1f / 60f;

        using var sound = new SoundFx();
        var engine = new SnowEngine(sound);
        engine.Settings.SoundEnabled = false;
        engine.Initialize(W, H, GroundY);
        engine.ShowToast("", 0f);

        float winLeft = 360f;
        const float winW = 500f;
        const float winTop = 185f;
        const float winBottom = 465f;

        var surfaces = new List<TrackedSurface>
        {
            new() { Id = "icon_0", IsDesktopIcon = true, Left = 34, Top = 42, Right = 90, Bottom = 104 },
            new() { Id = "icon_1", IsDesktopIcon = true, Left = 34, Top = 132, Right = 90, Bottom = 194 },
            new() { Id = "icon_2", IsDesktopIcon = true, Left = 34, Top = 222, Right = 90, Bottom = 284 },
            new() { Id = "icon_3", IsDesktopIcon = true, Left = 34, Top = 312, Right = 90, Bottom = 374 },
            new() { Id = "win_demo", IsDesktopIcon = false, Left = winLeft, Top = winTop, Right = winLeft + winW, Bottom = winBottom }
        };

        // Add playful snowmen lineup with distinct hats
        engine.Snowmen.Clear();
        engine.SpawnSnowman(260f, true, 0.92f, SnowmanHat.TopHat);
        engine.SpawnSnowman(520f, true, 0.98f, SnowmanHat.Viking);
        engine.SpawnSnowman(740f, false, 0.84f, SnowmanHat.Crown);
        engine.SpawnSnowman(930f, true, 0.94f, SnowmanHat.SantaHat);
        engine.Snowmen[0].Facing = 1;
        engine.Snowmen[1].Facing = 1;
        engine.Snowmen[2].Facing = -1;
        engine.Snowmen[3].Facing = -1;

        // Pre-warm 220 frames so snow is already lush on folders, window ledge, and ground from frame 0
        for (int w = 0; w < 220; w++)
        {
            engine.UpdateSurfaces(surfaces, Dt);
            engine.Step(Dt);
            engine.ShowToast("", 0f);
        }

        using var frameSurf = SKSurface.Create(new SKImageInfo(W, H, SKColorType.Bgra8888, SKAlphaType.Premul));
        using var overlaySurf = SKSurface.Create(new SKImageInfo(W, H, SKColorType.Bgra8888, SKAlphaType.Premul));
        using var renderer = new SnowRenderer();

        for (int f = 0; f < TotalFrames; f++)
        {
            // Choreographed desktop showcase:
            // 1) Frames 120..190: Smoothly drag window right
            if (f >= 120 && f < 190)
            {
                float t = (f - 120) / 70f;
                float ease = 0.5f - 0.5f * MathF.Cos(t * MathF.PI);
                winLeft = 360f + 165f * ease;
            }
            // 2) Frames 205..238: Whip window sharply left & sudden stop -> dramatic snow slide + spillover!
            else if (f >= 205 && f < 238)
            {
                float t = (f - 205) / 33f;
                float ease = 1f - MathF.Pow(1f - t, 2.2f);
                winLeft = 525f - 245f * ease;
            }
            // 3) Frames 285..345: Glide back toward center
            else if (f >= 285 && f < 345)
            {
                float t = (f - 285) / 60f;
                float ease = 0.5f - 0.5f * MathF.Cos(t * MathF.PI);
                winLeft = 280f + 100f * ease;
            }

            surfaces[4].Left = winLeft;
            surfaces[4].Right = winLeft + winW;

            // 4) Frame 320: Trigger snow burst + cycle Christmas tree lights
            if (f == 320)
            {
                engine.TriggerSnowBurst();
                engine.CycleTreeLights();
            }

            // 5) Frame 465: Dispatch the snowplow across the whole taskbar!
            if (f == 465)
            {
                engine.TriggerSnowplow();
            }

            engine.UpdateSurfaces(surfaces, Dt);
            engine.Step(Dt);
            engine.ShowToast("", 0f); // Keep demo GIF/MP4 spotless

            // Composite desktop backdrop + real SkiaSharp snow overlay
            DrawDesktopBackdrop(frameSurf.Canvas, W, H, GroundY, surfaces);
            renderer.Render(overlaySurf.Canvas, engine, 1f, 1f);
            using var ovImg = overlaySurf.Snapshot();
            frameSurf.Canvas.DrawImage(ovImg, 0f, 0f, SKSamplingOptions.Default);

            using var snap = frameSurf.Snapshot();
            using var png = snap.Encode(SKEncodedImageFormat.Png, 90);
            string fp = Path.Combine(outDir, $"frame_{f:D4}.png");
            using var fs = File.Create(fp);
            png.SaveTo(fs);
        }
    }

    private static void RenderPreviewSnapshot(string outPath)
    {
        using var sound = new SoundFx();
        var engine = new SnowEngine(sound);
        engine.Settings.SoundEnabled = false;
        engine.Initialize(1600f, 900f, 860f);

        var fakeSurfaces = new List<TrackedSurface>
        {
            new() { Id = "icon_0", IsDesktopIcon = true, Left = 28, Top = 48, Right = 96, Bottom = 112 },
            new() { Id = "icon_1", IsDesktopIcon = true, Left = 28, Top = 148, Right = 96, Bottom = 212 },
            new() { Id = "icon_2", IsDesktopIcon = true, Left = 28, Top = 248, Right = 96, Bottom = 312 },
            new() { Id = "win_demo", IsDesktopIcon = false, Left = 420, Top = 240, Right = 1040, Bottom = 620 }
        };
        engine.UpdateSurfaces(fakeSurfaces, 1f / 60f);

        engine.SpawnSnowman(490f, true, 0.94f, SnowmanHat.Beanie);
        engine.SpawnSnowman(740f, true, 1.02f, SnowmanHat.Viking);
        engine.SpawnSnowman(940f, false, 0.85f, SnowmanHat.Crown);
        engine.SpawnSnowballAt(365f, 825f, 19f);

        for (int f = 0; f < 220; f++)
            engine.Step(1f / 60f);

        for (int s = 0; s < 10; s++)
        {
            fakeSurfaces[3].Left += 24f;
            fakeSurfaces[3].Right += 24f;
            engine.UpdateSurfaces(fakeSurfaces, 1f / 60f);
            engine.Step(1f / 60f);
        }
        for (int s = 0; s < 14; s++)
        {
            engine.UpdateSurfaces(fakeSurfaces, 1f / 60f);
            engine.Step(1f / 60f);
        }

        engine.ShowToast("", 0f);

        using var surface = SKSurface.Create(new SKImageInfo(1600, 900, SKColorType.Bgra8888, SKAlphaType.Premul));
        DrawDesktopBackdrop(surface.Canvas, 1600, 900, 860f, fakeSurfaces);

        using var overlaySurf = SKSurface.Create(new SKImageInfo(1600, 900, SKColorType.Bgra8888, SKAlphaType.Premul));
        using var renderer = new SnowRenderer();
        renderer.Render(overlaySurf.Canvas, engine, 1f, 1f);
        using var overlayImg = overlaySurf.Snapshot();
        surface.Canvas.DrawImage(overlayImg, 0f, 0f, SKSamplingOptions.Default);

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
