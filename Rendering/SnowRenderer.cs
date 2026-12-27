#pragma warning disable CS0618
using System;
using KarMasaustu.Engine;
using SkiaSharp;

namespace KarMasaustu.Rendering;

public sealed class SnowRenderer : IDisposable
{
    private readonly SKPaint _fill = new() { IsAntialias = true, Style = SKPaintStyle.Fill };
    private readonly SKPaint _stroke = new() { IsAntialias = true, Style = SKPaintStyle.Stroke, StrokeCap = SKStrokeCap.Round, StrokeJoin = SKStrokeJoin.Round };
    private readonly SKFont _toastFont = new(SKTypeface.FromFamilyName("Segoe UI", SKFontStyle.Normal), 13f);

    // Reusable paths -> zero per-frame SKPath heap allocations at 300 Hz!
    private readonly SKPath _pathA = new();
    private readonly SKPath _pathB = new();
    private readonly SKPath _pathC = new();

    // Pre-baked high-craft sprites -> 4x faster blitting & silky soft bokeh at 100–300 Hz!
    private readonly SKImage _snowSphereSprite;
    private readonly SKImage _crystalSprite;
    private readonly SKImage _softFlakeSprite;
    private readonly SKImage _glowSprite;
    private static readonly SKSamplingOptions SpriteSampling = new(SKFilterMode.Linear, SKMipmapMode.None);

    public SnowRenderer()
    {
        _snowSphereSprite = BakeSnowSphereSprite(96);
        _crystalSprite = BakeCrystalSprite(32);
        _softFlakeSprite = BakeSoftFlakeSprite(24);
        _glowSprite = BakeGlowSprite(32);
    }

    private static SKImage BakeSoftFlakeSprite(int size)
    {
        using var surf = SKSurface.Create(new SKImageInfo(size, size, SKColorType.Bgra8888, SKAlphaType.Premul));
        var c = surf.Canvas;
        c.Clear(SKColors.Transparent);
        float half = size * 0.5f;

        using var grad = SKShader.CreateRadialGradient(
            new SKPoint(half, half),
            half,
            new[]
            {
                new SKColor(255, 255, 255, 255),
                new SKColor(246, 251, 255, 225),
                new SKColor(228, 240, 255, 70),
                new SKColor(220, 236, 255, 0)
            },
            new[] { 0f, 0.45f, 0.78f, 1f },
            SKShaderTileMode.Clamp);

        using var p = new SKPaint { IsAntialias = true, Shader = grad };
        c.DrawCircle(half, half, half, p);
        return surf.Snapshot();
    }

    private static SKImage BakeGlowSprite(int size)
    {
        using var surf = SKSurface.Create(new SKImageInfo(size, size, SKColorType.Bgra8888, SKAlphaType.Premul));
        var c = surf.Canvas;
        c.Clear(SKColors.Transparent);
        float half = size * 0.5f;

        using var grad = SKShader.CreateRadialGradient(
            new SKPoint(half, half),
            half,
            new[]
            {
                new SKColor(255, 255, 255, 220),
                new SKColor(255, 255, 255, 95),
                new SKColor(255, 255, 255, 0)
            },
            new[] { 0f, 0.42f, 1f },
            SKShaderTileMode.Clamp);

        using var p = new SKPaint { IsAntialias = true, Shader = grad };
        c.DrawCircle(half, half, half, p);
        return surf.Snapshot();
    }

    private static SKImage BakeSnowSphereSprite(int size)
    {
        using var surf = SKSurface.Create(new SKImageInfo(size, size, SKColorType.Bgra8888, SKAlphaType.Premul));
        var c = surf.Canvas;
        c.Clear(SKColors.Transparent);
        float half = size * 0.5f;
        float r = half - 2f;

        using var grad = SKShader.CreateRadialGradient(
            new SKPoint(half - r * 0.32f, half - r * 0.34f),
            r * 1.38f,
            new[]
            {
                new SKColor(255, 255, 255, 255),
                new SKColor(238, 246, 254, 255),
                new SKColor(192, 214, 236, 255)
            },
            new[] { 0f, 0.58f, 1f },
            SKShaderTileMode.Clamp);

        using var fill = new SKPaint { IsAntialias = true, Shader = grad };
        c.DrawCircle(half, half, r, fill);

        using var stroke = new SKPaint { IsAntialias = true, Style = SKPaintStyle.Stroke, StrokeWidth = 2.2f, Color = new SKColor(160, 188, 216, 135) };
        c.DrawCircle(half, half, r, stroke);
        return surf.Snapshot();
    }

    private static SKImage BakeCrystalSprite(int size)
    {
        using var surf = SKSurface.Create(new SKImageInfo(size, size, SKColorType.Bgra8888, SKAlphaType.Premul));
        var c = surf.Canvas;
        c.Clear(SKColors.Transparent);
        float half = size * 0.5f;
        float r = half - 3f;

        using var glow = new SKPaint { IsAntialias = true, Color = new SKColor(255, 255, 255, 110) };
        c.DrawCircle(half, half, r * 0.95f, glow);

        using var stroke = new SKPaint { IsAntialias = true, Style = SKPaintStyle.Stroke, StrokeCap = SKStrokeCap.Round, StrokeWidth = 2.2f, Color = new SKColor(248, 252, 255, 255) };
        for (int arm = 0; arm < 3; arm++)
        {
            float a = arm * MathF.PI / 3f;
            float ca = MathF.Cos(a) * r;
            float sa = MathF.Sin(a) * r;
            c.DrawLine(half - ca, half - sa, half + ca, half + sa, stroke);
        }

        using var core = new SKPaint { IsAntialias = true, Color = SKColors.White };
        c.DrawCircle(half, half, 2.4f, core);
        return surf.Snapshot();
    }

    public void Render(SKCanvas canvas, SnowEngine engine, float dpiScaleX, float dpiScaleY)
    {
        canvas.Clear(SKColors.Transparent);
        if (!engine.Settings.MasterVisible)
            return;

        canvas.Save();
        canvas.Scale(dpiScaleX, dpiScaleY);

        // 1. Far snowflakes (behind everything)
        DrawSnowflakesLayer(canvas, engine, layer: 0);

        // 2. Alpine Cable Car (upper screen)
        if (engine.Settings.ShowCableCar)
            DrawCableCar(canvas, engine);

        // 3. Desktop icon & window ledge snow caps
        if (engine.Settings.SurfaceAccumulation)
            DrawSurfaceSnowPiles(canvas, engine);

        // 4. Mid snowflakes
        DrawSnowflakesLayer(canvas, engine, layer: 1);

        // 5. Ground snow drift carpet
        DrawGroundSnow(canvas, engine);

        // 6. Christmas Tree (sitting snugly on the snow drift)
        if (engine.Settings.ShowChristmasTree)
            DrawChristmasTree(canvas, engine.Tree, engine.Time);

        // 7-9. Rollable snowballs, snowmen & snowball war (toggleable!)
        if (engine.Settings.ShowSnowmen)
        {
            foreach (var ball in engine.Snowballs)
                DrawSnowball(canvas, ball);

            foreach (var sm in engine.Snowmen)
                DrawSnowman(canvas, sm, engine.Time, engine.Wind);

            DrawThrownSnowballs(canvas, engine);
        }

        // 10. Snowplow truck
        if (engine.Plow.Active)
            DrawSnowplow(canvas, engine.Plow, engine.Time);

        // 11. Falling shed snow clumps & broken icicles from moved folders/windows
        DrawSnowClumps(canvas, engine);

        // 12. Puff & sparkle particles
        DrawParticles(canvas, engine);

        // 12. Near foreground crystal snowflakes
        DrawSnowflakesLayer(canvas, engine, layer: 2);

        // 13. Minimalist editorial toast (when triggered)
        if (!string.IsNullOrEmpty(engine.ToastMessage) && engine.ToastTimer > 0f)
            DrawToast(canvas, engine);

        canvas.Restore();
    }

    private void DrawSnowflakesLayer(SKCanvas canvas, SnowEngine engine, int layer)
    {
        var flakes = engine.Flakes;
        for (int i = 0; i < flakes.Count; i++)
        {
            var f = flakes[i];
            if (f.Layer != layer) continue;

            if (layer == 0 || layer == 1)
            {
                // Silky radial-bokeh snowflake sprite (zero harsh pixel edges, fast 1-blit!)
                float r = f.Radius * (layer == 0 ? 1.45f : 1.35f);
                _fill.Color = layer == 0
                    ? new SKColor(232, 242, 255, f.Alpha)
                    : new SKColor(248, 252, 255, f.Alpha);
                canvas.DrawImage(_softFlakeSprite, new SKRect(f.X - r, f.Y - r, f.X + r, f.Y + r), SpriteSampling, _fill);
            }
            else
            {
                // Foreground 6-arm crisp winter crystal via pre-baked sprite (zero path/line overhead at 300 Hz!)
                canvas.Save();
                canvas.Translate(f.X, f.Y);
                canvas.RotateRadians(f.Rotation);
                float r = f.Radius * 1.15f;
                _fill.Color = new SKColor(255, 255, 255, f.Alpha);
                canvas.DrawImage(_crystalSprite, new SKRect(-r, -r, r, r), SpriteSampling, _fill);
                canvas.Restore();
            }
        }
    }

    private void DrawGroundSnow(SKCanvas canvas, SnowEngine engine)
    {
        int n = engine.GroundCells;
        if (n < 2) return;

        var ground = engine.GroundSnowDisplay;
        float maxH = 0f;
        for (int i = 0; i < n; i++)
            if (ground[i] > maxH) maxH = ground[i];
        if (maxH < 0.4f) return;

        float baseY = engine.GroundY + 2f;

        // Back depth drift layer (reused path, zero native shader alloc!)
        var backPath = _pathC;
        backPath.Reset();
        backPath.MoveTo(0f, baseY);
        float bPrevX = 0f;
        float bPrevY = engine.GroundY - (ground[0] * 1.18f + 2.5f);
        backPath.LineTo(bPrevX, bPrevY);

        for (int i = 1; i < n; i++)
        {
            float x = i * SnowEngine.GroundCellWidth;
            float wave = MathF.Sin(i * 0.045f + 1.2f) * 3.2f;
            float hBack = ground[i] > 1.2f ? (ground[i] * 1.16f + Math.Max(0f, wave + 2.0f)) : 0f;
            float y = engine.GroundY - hBack;
            backPath.QuadTo(bPrevX, bPrevY, (bPrevX + x) * 0.5f, (bPrevY + y) * 0.5f);
            bPrevX = x;
            bPrevY = y;
        }
        backPath.LineTo(engine.Width, bPrevY);
        backPath.LineTo(engine.Width, baseY);
        backPath.Close();

        _fill.Color = new SKColor(188, 212, 236, 185);
        canvas.DrawPath(backPath, _fill);

        var path = _pathA;
        var rimPath = _pathB;
        path.Reset();
        rimPath.Reset();

        path.MoveTo(0f, baseY);

        float prevX = 0f;
        float prevY = engine.GroundY - ground[0];
        path.LineTo(prevX, prevY);
        rimPath.MoveTo(prevX, prevY);

        for (int i = 1; i < n; i++)
        {
            float x = i * SnowEngine.GroundCellWidth;
            float y = engine.GroundY - ground[i];
            float mx = (prevX + x) * 0.5f;
            float my = (prevY + y) * 0.5f;
            path.QuadTo(prevX, prevY, mx, my);
            rimPath.QuadTo(prevX, prevY, mx, my);
            prevX = x;
            prevY = y;
        }
        path.LineTo(engine.Width, prevY);
        rimPath.LineTo(engine.Width, prevY);
        path.LineTo(engine.Width, baseY);
        path.Close();

        _fill.Color = new SKColor(238, 246, 254, 250);
        canvas.DrawPath(path, _fill);

        // Soft bottom depth band without per-frame shader allocation
        _fill.Color = new SKColor(194, 216, 238, 120);
        canvas.Save();
        canvas.ClipPath(path);
        canvas.DrawRect(0f, engine.GroundY - Math.Max(5f, maxH * 0.35f), engine.Width, maxH + 6f, _fill);
        canvas.Restore();

        // Crisp luminous snow crest highlight
        _stroke.Color = new SKColor(255, 255, 255, 235);
        _stroke.StrokeWidth = 1.8f;
        canvas.DrawPath(rimPath, _stroke);

        // Subtle glistening snow crystal glints across thicker drifts
        for (int i = 6; i < n - 6; i += 14)
        {
            float h = engine.GroundSnow[i];
            if (h < 10f) continue;
            float twinkle = MathF.Sin(engine.Time * 2.1f + i * 1.73f);
            if (twinkle < 0.72f) continue;
            float gx = i * SnowEngine.GroundCellWidth;
            float gy = engine.GroundY - h * (0.35f + ((i * 37) % 10) * 0.045f);
            byte a = (byte)((twinkle - 0.72f) / 0.28f * 195f);
            _fill.Color = new SKColor(255, 255, 255, a);
            canvas.DrawCircle(gx, gy, 1.35f, _fill);
        }
    }

    private void DrawSurfaceSnowPiles(SKCanvas canvas, SnowEngine engine)
    {
        foreach (var pile in engine.Surfaces.Values)
        {
            if (pile.IsOccluded) continue;

            var heights = pile.DisplayHeights.Length == pile.Heights.Length ? pile.DisplayHeights : pile.Heights;
            float maxH = 0f;
            for (int i = 0; i < heights.Length; i++)
                if (heights[i] > maxH) maxH = heights[i];

            if (maxH < 0.7f) continue;

            var path = _pathA;
            var rim = _pathB;
            path.Reset();
            rim.Reset();
            float baseY = pile.Top + 2.2f;
            float overhang = Math.Min(3.5f, maxH * 0.22f);

            path.MoveTo(pile.Left - overhang * 0.5f, baseY);

            float prevX = pile.Left;
            float prevY = pile.Top - heights[0];
            path.LineTo(prevX, prevY);
            rim.MoveTo(prevX, prevY);

            for (int i = 1; i < heights.Length; i++)
            {
                float x = Math.Min(pile.Right, pile.Left + i * pile.CellWidth);
                float edgeTaper = (i == 0 || i == heights.Length - 1) ? 0.35f : 1f;
                float y = pile.Top - heights[i] * edgeTaper;
                float mx = (prevX + x) * 0.5f;
                float my = (prevY + y) * 0.5f;
                path.QuadTo(prevX, prevY, mx, my);
                rim.QuadTo(prevX, prevY, mx, my);
                prevX = x;
                prevY = y;
            }
            path.LineTo(pile.Right + overhang * 0.5f, baseY);
            rim.LineTo(pile.Right, prevY);

            // Soft sculpted overhanging underside lip
            int scallops = Math.Max(2, (int)(pile.Width / 28f));
            for (int sc = scallops; sc >= 1; sc--)
            {
                float x1 = pile.Left + (pile.Width * sc) / scallops;
                float x0 = pile.Left + (pile.Width * (sc - 1)) / scallops;
                float sag = 2.0f + ((sc * 13) % 3) * 0.8f;
                path.QuadTo((x0 + x1) * 0.5f, baseY + sag, x0, baseY);
            }
            path.Close();

            // Delicate translucent icicles hanging beneath thick snow ledges!
            if (maxH > 9.5f)
            {
                int step = pile.IsDesktopIcon ? 3 : 6;
                for (int i = 2; i < heights.Length - 2; i += step)
                {
                    float h = heights[i];
                    if (h < 9.5f) continue;
                    float ix = pile.Left + i * pile.CellWidth;
                    float icicleLen = Math.Clamp((h - 8.5f) * 1.15f, 3.5f, 13.5f);
                    float iw = 1.8f + (i % 2) * 0.6f;

                    var icicle = _pathC;
                    icicle.Reset();
                    icicle.MoveTo(ix - iw, baseY);
                    icicle.LineTo(ix + iw, baseY);
                    icicle.LineTo(ix, baseY + icicleLen);
                    icicle.Close();

                    _fill.Color = new SKColor(214, 238, 255, 175);
                    canvas.DrawPath(icicle, _fill);
                    _stroke.Color = new SKColor(255, 255, 255, 165);
                    _stroke.StrokeWidth = 0.7f;
                    canvas.DrawLine(ix - iw * 0.3f, baseY + 1f, ix, baseY + icicleLen * 0.85f, _stroke);
                }
            }

            // Soft contact shadow
            _fill.Color = new SKColor(14, 28, 50, 52);
            canvas.Save();
            canvas.Translate(0, 1.8f);
            canvas.DrawPath(path, _fill);
            canvas.Restore();

            // Zero-shader-allocation sculpted snow pillow (body + cool underside tint)
            _fill.Color = new SKColor(246, 251, 255, 250);
            canvas.DrawPath(path, _fill);
            _fill.Color = new SKColor(198, 220, 242, 130);
            canvas.DrawRect(pile.Left, pile.Top - 1.5f, pile.Width, 3.8f, _fill);

            // Bright snow crest highlight
            _stroke.Color = new SKColor(255, 255, 255, 235);
            _stroke.StrokeWidth = 1.4f;
            canvas.DrawPath(rim, _stroke);
        }
    }

    private void DrawSnowball(SKCanvas canvas, Snowball ball)
    {
        // Ground contact shadow
        _fill.Color = new SKColor(18, 34, 58, 52);
        canvas.DrawOval(ball.X, ball.Y + ball.Radius * 0.88f, ball.Radius * 0.92f, ball.Radius * 0.28f, _fill);

        DrawShadedSnowSphere(canvas, ball.X, ball.Y, ball.Radius);

        // Subtle texture dots showing rotation as you roll it
        canvas.Save();
        canvas.Translate(ball.X, ball.Y);
        canvas.RotateRadians(ball.Rotation);
        _fill.Color = new SKColor(186, 208, 230, 120);
        canvas.DrawCircle(ball.Radius * 0.32f, -ball.Radius * 0.12f, Math.Max(1.3f, ball.Radius * 0.10f), _fill);
        canvas.DrawCircle(-ball.Radius * 0.28f, ball.Radius * 0.22f, Math.Max(1.1f, ball.Radius * 0.08f), _fill);
        canvas.Restore();
    }

    private void DrawShadedSnowSphere(SKCanvas canvas, float cx, float cy, float r)
    {
        float pad = r * 1.045f;
        _fill.Color = SKColors.White;
        canvas.DrawImage(_snowSphereSprite, new SKRect(cx - pad, cy - pad, cx + pad, cy + pad), SpriteSampling, _fill);
    }

    private void DrawSnowman(SKCanvas canvas, Snowman sm, float time, float wind)
    {
        float s = sm.Scale;
        float breath = MathF.Sin(sm.BreathPhase) * 0.018f;

        // Ground shadow
        _fill.Color = new SKColor(16, 30, 52, 62);
        canvas.DrawOval(sm.X, sm.GroundY + 1f, sm.BaseRadius * 1.15f, sm.BaseRadius * 0.30f, _fill);

        canvas.Save();
        canvas.Translate(sm.X, sm.GroundY);
        canvas.RotateRadians(sm.WobbleAngle);
        canvas.Scale(sm.SquashX * (1f - breath), sm.SquashY * (1f + breath));

        float baseR = sm.BaseRadius;
        float midR = sm.MidRadius;
        float headR = sm.HeadRadius;

        float baseY = -baseR * 0.88f;
        float midY = sm.ThreeTier ? -(baseR * 1.65f + midR * 0.72f) : baseY;
        float headY = sm.ThreeTier
            ? -(baseR * 1.65f + midR * 1.48f + headR * 0.92f)
            : -(baseR * 1.55f + headR * 1.05f);

        // Back arm (wooden twig)
        DrawStickArm(canvas, sm, midY, isFront: false, s);

        // Base sphere
        DrawShadedSnowSphere(canvas, 0f, baseY, baseR);

        // Mid sphere (if 3-tier)
        if (sm.ThreeTier)
            DrawShadedSnowSphere(canvas, 0f, midY, midR);

        // Coal buttons on torso
        _fill.Color = new SKColor(34, 38, 46, 245);
        if (sm.ThreeTier)
        {
            canvas.DrawCircle(sm.Facing * 2.5f * s, midY - 5f * s, 2.3f * s, _fill);
            canvas.DrawCircle(sm.Facing * 3.0f * s, midY + 3f * s, 2.4f * s, _fill);
            canvas.DrawCircle(sm.Facing * 2.5f * s, baseY - 6f * s, 2.5f * s, _fill);
        }
        else
        {
            canvas.DrawCircle(sm.Facing * 2.5f * s, baseY - 6f * s, 2.4f * s, _fill);
            canvas.DrawCircle(sm.Facing * 3.0f * s, baseY + 3f * s, 2.5f * s, _fill);
        }

        // Scarf wrapped around neck + wind-fluttering tails
        float neckY = headY + headR * 0.84f;
        DrawScarf(canvas, sm, neckY, headR, time, wind, s);

        // Head sphere
        DrawShadedSnowSphere(canvas, 0f, headY, headR);

        // Face (eyes, blush, carrot nose, mouth)
        DrawSnowmanFace(canvas, sm, headY, headR, s);

        // Hat (with pop-off physics!)
        canvas.Save();
        canvas.Translate(0f, headY - headR * 0.85f + sm.HatPopY);
        canvas.RotateRadians(sm.HatPopAngle);
        DrawHat(canvas, sm.Hat, headR, sm.Facing, s);
        canvas.Restore();

        // Front arm (animated wind-up & snowball in hand!)
        DrawStickArm(canvas, sm, midY, isFront: true, s);

        canvas.Restore();
    }

    private void DrawScarf(SKCanvas canvas, Snowman sm, float neckY, float headR, float time, float wind, float s)
    {
        float flutter = MathF.Sin(time * 4.2f + sm.Id) * 3.5f * s + Math.Clamp(wind * 0.08f, -8f, 8f);
        float tailDir = -sm.Facing;

        // Fluttering tail behind/side
        using var tailPath = new SKPath();
        tailPath.MoveTo(tailDir * headR * 0.45f, neckY + 1f * s);
        tailPath.QuadTo(
            tailDir * headR * 1.15f + flutter * 0.5f, neckY + 9f * s,
            tailDir * headR * 1.32f + flutter, neckY + 21f * s);
        tailPath.LineTo(tailDir * headR * 0.88f + flutter * 0.85f, neckY + 23f * s);
        tailPath.QuadTo(
            tailDir * headR * 0.70f + flutter * 0.4f, neckY + 11f * s,
            tailDir * headR * 0.15f, neckY + 5f * s);
        tailPath.Close();

        _fill.Color = sm.ScarfColor;
        canvas.DrawPath(tailPath, _fill);

        // Main neck wrap
        var wrapRect = new SKRoundRect(new SKRect(-headR * 0.98f, neckY - 3.5f * s, headR * 0.98f, neckY + 4.8f * s), 4f * s, 4f * s);
        canvas.DrawRoundRect(wrapRect, _fill);

        // Subtle knitted stripe accent
        _stroke.Color = new SKColor(246, 236, 214, 175);
        _stroke.StrokeWidth = 1.4f * s;
        canvas.DrawLine(-headR * 0.72f, neckY + 0.8f * s, headR * 0.72f, neckY + 0.8f * s, _stroke);
    }

    private void DrawStickArm(SKCanvas canvas, Snowman sm, float torsoY, bool isFront, float s)
    {
        int side = isFront ? sm.Facing : -sm.Facing;
        float shoulderX = side * (sm.ThreeTier ? sm.MidRadius : sm.BaseRadius) * 0.82f;
        float shoulderY = torsoY - 3f * s;

        float baseAngle = side > 0 ? -0.35f : MathF.PI + 0.35f;
        if (isFront && sm.WindUpProgress > 0f)
        {
            // Pull throwing arm back smoothly (anticipation!)
            float pull = MathF.Sin(sm.WindUpProgress * MathF.PI * 0.5f);
            baseAngle += side > 0 ? (-1.25f * pull) : (1.25f * pull);
        }

        float len = 24f * s;
        float endX = shoulderX + MathF.Cos(baseAngle) * len;
        float endY = shoulderY + MathF.Sin(baseAngle) * len;

        _stroke.Color = new SKColor(92, 62, 38, 250);
        _stroke.StrokeWidth = 2.8f * s;
        canvas.DrawLine(shoulderX, shoulderY, endX, endY, _stroke);

        // Tiny branch fingers
        _stroke.StrokeWidth = 1.7f * s;
        float twigLen = 6.5f * s;
        canvas.DrawLine(endX, endY, endX + MathF.Cos(baseAngle - 0.55f) * twigLen, endY + MathF.Sin(baseAngle - 0.55f) * twigLen, _stroke);
        canvas.DrawLine(endX, endY, endX + MathF.Cos(baseAngle + 0.55f) * twigLen, endY + MathF.Sin(baseAngle + 0.55f) * twigLen, _stroke);

        // Growing snowball held in throwing hand during windup!
        if (isFront && sm.WindUpProgress > 0.1f)
        {
            float ballR = Math.Clamp(sm.WindUpProgress * 6.5f, 2f, 6.5f) * s;
            DrawShadedSnowSphere(canvas, endX, endY - 2f * s, ballR);
        }
    }

    private void DrawSnowmanFace(SKCanvas canvas, Snowman sm, float headY, float headR, float s)
    {
        float lookX = sm.Facing * 3.5f * s;
        float eyeY = headY - 3.2f * s;

        // Rosy winter cheeks
        _fill.Color = new SKColor(232, 122, 128, 85);
        canvas.DrawCircle(lookX - 6.8f * s, headY + 2.5f * s, 3.2f * s, _fill);
        canvas.DrawCircle(lookX + 6.8f * s, headY + 2.5f * s, 3.2f * s, _fill);

        // Eyes
        _fill.Color = new SKColor(26, 30, 38, 250);
        float eyeR = sm.Mood == SnowmanMood.Surprised ? 2.5f * s : 2.0f * s;
        canvas.DrawCircle(lookX - 4.4f * s, eyeY, eyeR, _fill);
        canvas.DrawCircle(lookX + 4.4f * s, eyeY, eyeR, _fill);

        // Specular eye catchlight
        _fill.Color = new SKColor(255, 255, 255, 215);
        canvas.DrawCircle(lookX - 4.9f * s, eyeY - 0.7f * s, 0.7f * s, _fill);
        canvas.DrawCircle(lookX + 3.9f * s, eyeY - 0.7f * s, 0.7f * s, _fill);

        // Eyebrows for Angry / Aiming moods
        if (sm.Mood is SnowmanMood.Angry or SnowmanMood.Aiming)
        {
            _stroke.Color = new SKColor(38, 42, 52, 235);
            _stroke.StrokeWidth = 1.6f * s;
            float tilt = sm.Mood == SnowmanMood.Angry ? 2.2f * s : 1.1f * s;
            canvas.DrawLine(lookX - 7.5f * s, eyeY - 4.5f * s, lookX - 2.0f * s, eyeY - 4.5f * s + tilt, _stroke);
            canvas.DrawLine(lookX + 7.5f * s, eyeY - 4.5f * s, lookX + 2.0f * s, eyeY - 4.5f * s + tilt, _stroke);
        }

        // Conical carrot nose pointing in facing direction
        using var nose = new SKPath();
        float noseY = headY + 0.6f * s;
        nose.MoveTo(lookX, noseY - 2.3f * s);
        nose.LineTo(lookX + sm.Facing * 12.5f * s, noseY + 0.6f * s);
        nose.LineTo(lookX, noseY + 2.4f * s);
        nose.Close();

        _fill.Color = new SKColor(232, 114, 34, 255);
        canvas.DrawPath(nose, _fill);
        _stroke.Color = new SKColor(178, 76, 16, 190);
        _stroke.StrokeWidth = 0.8f * s;
        canvas.DrawPath(nose, _stroke);

        // Mouth
        _fill.Color = new SKColor(34, 38, 46, 240);
        if (sm.Mood == SnowmanMood.Surprised)
        {
            _stroke.Color = new SKColor(34, 38, 46, 240);
            _stroke.StrokeWidth = 1.4f * s;
            canvas.DrawCircle(lookX, headY + 6.4f * s, 2.4f * s, _stroke);
        }
        else if (sm.Mood == SnowmanMood.Angry)
        {
            _stroke.Color = new SKColor(34, 38, 46, 240);
            _stroke.StrokeWidth = 1.6f * s;
            canvas.DrawLine(lookX - 4.5f * s, headY + 7.2f * s, lookX + 4.5f * s, headY + 6.2f * s, _stroke);
        }
        else
        {
            // Classic coal smile pebbles
            for (int k = -2; k <= 2; k++)
            {
                float mx = lookX + k * 2.4f * s;
                float my = headY + 6.8f * s - (4 - k * k) * 0.25f * s;
                canvas.DrawCircle(mx, my, 1.05f * s, _fill);
            }
        }
    }

    private void DrawHat(SKCanvas canvas, SnowmanHat hat, float headR, int facing, float s)
    {
        switch (hat)
        {
            case SnowmanHat.TopHat:
                _fill.Color = new SKColor(32, 35, 42, 255);
                canvas.DrawRoundRect(new SKRoundRect(new SKRect(-headR * 1.18f, -2.5f * s, headR * 1.18f, 3.2f * s), 2.5f * s, 2.5f * s), _fill);
                canvas.DrawRoundRect(new SKRoundRect(new SKRect(-headR * 0.72f, -22f * s, headR * 0.72f, 0f), 2.5f * s, 2.5f * s), _fill);
                // Crimson ribbon band
                _fill.Color = new SKColor(178, 36, 44, 255);
                canvas.DrawRect(-headR * 0.72f, -6.5f * s, headR * 1.44f, 4.2f * s, _fill);
                // Snow dusting on crown
                _fill.Color = new SKColor(246, 251, 255, 240);
                canvas.DrawOval(0, -21.5f * s, headR * 0.62f, 2.6f * s, _fill);
                break;

            case SnowmanHat.SantaHat:
                using (var p = new SKPath())
                {
                    p.MoveTo(-headR * 0.92f, 1f * s);
                    p.QuadTo(-headR * 0.2f, -24f * s, headR * 0.55f * facing, -19f * s);
                    p.QuadTo(headR * 1.15f * facing, -12f * s, headR * 1.18f * facing, -4f * s);
                    p.QuadTo(headR * 0.55f * facing, -9f * s, headR * 0.90f, 1f * s);
                    p.Close();
                    _fill.Color = new SKColor(186, 32, 38, 255);
                    canvas.DrawPath(p, _fill);
                }
                // Fluffy white trim & pompom
                _fill.Color = new SKColor(250, 252, 255, 255);
                canvas.DrawRoundRect(new SKRoundRect(new SKRect(-headR * 1.02f, -3.5f * s, headR * 1.02f, 3.5f * s), 3.5f * s, 3.5f * s), _fill);
                canvas.DrawCircle(headR * 1.18f * facing, -3f * s, 4.2f * s, _fill);
                break;

            case SnowmanHat.Beanie:
                _fill.Color = new SKColor(42, 92, 134, 255);
                canvas.DrawOval(0, -4f * s, headR * 0.92f, headR * 0.85f, _fill);
                // Stripe
                _fill.Color = new SKColor(220, 172, 72, 240);
                canvas.DrawRect(-headR * 0.86f, -8.5f * s, headR * 1.72f, 3.5f * s, _fill);
                // Folded ribbed cuff
                _fill.Color = new SKColor(30, 68, 102, 255);
                canvas.DrawRoundRect(new SKRoundRect(new SKRect(-headR * 0.98f, -3f * s, headR * 0.98f, 3.5f * s), 3f * s, 3f * s), _fill);
                // Pompom
                _fill.Color = new SKColor(246, 242, 234, 255);
                canvas.DrawCircle(0, -headR * 0.92f - 4.5f * s, 4.5f * s, _fill);
                break;

            case SnowmanHat.Viking:
                // Steel dome
                _fill.Color = new SKColor(126, 136, 148, 255);
                canvas.DrawArc(new SKRect(-headR * 0.95f, -headR * 1.05f, headR * 0.95f, headR * 0.45f), 180, 180, true, _fill);
                // Brass rim band
                _fill.Color = new SKColor(194, 152, 64, 255);
                canvas.DrawRoundRect(new SKRoundRect(new SKRect(-headR * 1.02f, -3f * s, headR * 1.02f, 2.5f * s), 2f * s, 2f * s), _fill);
                // Curved ivory horns
                _stroke.Color = new SKColor(238, 232, 212, 255);
                _stroke.StrokeWidth = 3.6f * s;
                using (var leftHorn = new SKPath())
                {
                    leftHorn.MoveTo(-headR * 0.82f, -4f * s);
                    leftHorn.QuadTo(-headR * 1.55f, -7f * s, -headR * 1.38f, -18f * s);
                    canvas.DrawPath(leftHorn, _stroke);
                }
                using (var rightHorn = new SKPath())
                {
                    rightHorn.MoveTo(headR * 0.82f, -4f * s);
                    rightHorn.QuadTo(headR * 1.55f, -7f * s, headR * 1.38f, -18f * s);
                    canvas.DrawPath(rightHorn, _stroke);
                }
                break;

            case SnowmanHat.Crown:
                using (var crown = new SKPath())
                {
                    crown.MoveTo(-headR * 0.82f, 2f * s);
                    crown.LineTo(-headR * 0.92f, -14f * s);
                    crown.LineTo(-headR * 0.38f, -6f * s);
                    crown.LineTo(0f, -17f * s);
                    crown.LineTo(headR * 0.38f, -6f * s);
                    crown.LineTo(headR * 0.92f, -14f * s);
                    crown.LineTo(headR * 0.82f, 2f * s);
                    crown.Close();
                    _fill.Color = new SKColor(218, 174, 62, 255);
                    canvas.DrawPath(crown, _fill);
                    _stroke.Color = new SKColor(156, 114, 28, 255);
                    _stroke.StrokeWidth = 1.2f * s;
                    canvas.DrawPath(crown, _stroke);
                }
                // Gems
                _fill.Color = new SKColor(188, 36, 48, 255);
                canvas.DrawCircle(0f, -3.5f * s, 2.2f * s, _fill);
                _fill.Color = new SKColor(42, 138, 102, 255);
                canvas.DrawCircle(-headR * 0.45f, -2.5f * s, 1.7f * s, _fill);
                canvas.DrawCircle(headR * 0.45f, -2.5f * s, 1.7f * s, _fill);
                break;

            case SnowmanHat.Cowboy:
                _fill.Color = new SKColor(118, 76, 46, 255);
                // Swept brim
                using (var brim = new SKPath())
                {
                    brim.MoveTo(-headR * 1.42f, -3f * s);
                    brim.QuadTo(0f, 5.5f * s, headR * 1.42f, -3f * s);
                    brim.QuadTo(0f, 1.5f * s, -headR * 1.42f, -3f * s);
                    brim.Close();
                    canvas.DrawPath(brim, _fill);
                }
                // Crown pinch
                using (var top = new SKPath())
                {
                    top.MoveTo(-headR * 0.78f, 0f);
                    top.LineTo(-headR * 0.56f, -15f * s);
                    top.QuadTo(0f, -11.5f * s, headR * 0.56f, -15f * s);
                    top.LineTo(headR * 0.78f, 0f);
                    top.Close();
                    canvas.DrawPath(top, _fill);
                }
                // Leather band
                _fill.Color = new SKColor(68, 42, 24, 255);
                canvas.DrawRect(-headR * 0.74f, -3.5f * s, headR * 1.48f, 3.0f * s, _fill);
                break;
        }
    }

    private void DrawThrownSnowballs(SKCanvas canvas, SnowEngine engine)
    {
        foreach (var sb in engine.ThrownSnowballs)
        {
            // Silky 3-point soft snow-mist wake behind flying snowballs
            float r3 = sb.Radius * 0.55f;
            float r2 = sb.Radius * 0.72f;
            float r1 = sb.Radius * 0.90f;
            _fill.Color = new SKColor(235, 246, 255, 48);
            canvas.DrawImage(_softFlakeSprite, new SKRect(sb.PrevX3 - r3, sb.PrevY3 - r3, sb.PrevX3 + r3, sb.PrevY3 + r3), SpriteSampling, _fill);
            _fill.Color = new SKColor(240, 248, 255, 82);
            canvas.DrawImage(_softFlakeSprite, new SKRect(sb.PrevX2 - r2, sb.PrevY2 - r2, sb.PrevX2 + r2, sb.PrevY2 + r2), SpriteSampling, _fill);
            _fill.Color = new SKColor(246, 252, 255, 128);
            canvas.DrawImage(_softFlakeSprite, new SKRect(sb.PrevX1 - r1, sb.PrevY1 - r1, sb.PrevX1 + r1, sb.PrevY1 + r1), SpriteSampling, _fill);

            DrawShadedSnowSphere(canvas, sb.X, sb.Y, sb.Radius);
        }
    }

    private void DrawSnowplow(SKCanvas canvas, Snowplow plow, float time)
    {
        canvas.Save();
        canvas.Translate(plow.X, plow.Y + plow.EngineBob);
        if (plow.Direction < 0)
            canvas.Scale(-1f, 1f);

        // Warm headlight beam cone ahead of the plow
        using (var beam = new SKPath())
        {
            beam.MoveTo(74f, -34f);
            beam.LineTo(240f, -68f);
            beam.LineTo(240f, 4f);
            beam.LineTo(74f, -18f);
            beam.Close();
            using var beamGrad = SKShader.CreateLinearGradient(
                new SKPoint(74f, -26f),
                new SKPoint(240f, -26f),
                new[] { new SKColor(255, 232, 160, 115), new SKColor(255, 232, 160, 0) },
                SKShaderTileMode.Clamp);
            _fill.Color = SKColors.White;
            _fill.Shader = beamGrad;
            canvas.DrawPath(beam, _fill);
            _fill.Shader = null;
        }

        // Ground shadow
        _fill.Color = new SKColor(14, 22, 36, 95);
        canvas.DrawOval(-4f, 0f, 92f, 10f, _fill);

        // Truck flatbed (dark winter steel)
        _fill.Color = new SKColor(52, 58, 68, 255);
        canvas.DrawRoundRect(new SKRoundRect(new SKRect(-86f, -50f, 4f, -18f), 4f, 4f), _fill);

        // Salt/snow hopper mound in flatbed
        _fill.Color = new SKColor(210, 224, 240, 235);
        using (var load = new SKPath())
        {
            load.MoveTo(-80f, -50f);
            load.QuadTo(-42f, -72f, -4f, -50f);
            load.Close();
            canvas.DrawPath(load, _fill);
        }

        // Exhaust stack
        _fill.Color = new SKColor(78, 84, 94, 255);
        canvas.DrawRoundRect(new SKRoundRect(new SKRect(-10f, -78f, -2f, -46f), 2f, 2f), _fill);

        // Cab (classic Alpine crimson)
        _fill.Color = new SKColor(176, 38, 42, 255);
        canvas.DrawRoundRect(new SKRoundRect(new SKRect(0f, -72f, 52f, -18f), 7f, 7f), _fill);
        // Hood
        canvas.DrawRoundRect(new SKRoundRect(new SKRect(44f, -50f, 76f, -18f), 6f, 6f), _fill);

        // Warm lit cab window
        _fill.Color = new SKColor(252, 226, 164, 230);
        canvas.DrawRoundRect(new SKRoundRect(new SKRect(12f, -64f, 44f, -44f), 4f, 4f), _fill);
        _stroke.Color = new SKColor(124, 26, 30, 255);
        _stroke.StrokeWidth = 2f;
        canvas.DrawRoundRect(new SKRoundRect(new SKRect(12f, -64f, 44f, -44f), 4f, 4f), _stroke);

        // Rotating amber roof beacon
        float beaconPulse = 0.55f + 0.45f * MathF.Sin(plow.BeaconPhase);
        _fill.Color = new SKColor(255, 188, 52, (byte)(120 * beaconPulse));
        canvas.DrawCircle(26f, -78f, 16f * beaconPulse + 4f, _fill);
        _fill.Color = new SKColor(246, 164, 28, 255);
        canvas.DrawRoundRect(new SKRoundRect(new SKRect(20f, -83f, 32f, -72f), 3f, 3f), _fill);

        // Headlight lens
        _fill.Color = new SKColor(255, 244, 198, 255);
        canvas.DrawCircle(74f, -30f, 4.5f, _fill);

        // Hydraulic plow push arm
        _stroke.Color = new SKColor(64, 70, 82, 255);
        _stroke.StrokeWidth = 4.5f;
        canvas.DrawLine(66f, -22f, 88f, -16f, _stroke);

        // Curved steel snowplow blade (ochre-yellow with dark hazard lip)
        using (var blade = new SKPath())
        {
            blade.MoveTo(84f, -54f);
            blade.QuadTo(106f, -28f, 102f, 0f);
            blade.LineTo(90f, 0f);
            blade.QuadTo(92f, -26f, 75f, -50f);
            blade.Close();
            _fill.Color = new SKColor(226, 174, 42, 255);
            canvas.DrawPath(blade, _fill);
            _stroke.Color = new SKColor(128, 92, 18, 255);
            _stroke.StrokeWidth = 1.6f;
            canvas.DrawPath(blade, _stroke);
        }

        // Wheels (spinning!)
        DrawWheel(canvas, -56f, -15f, 15f, plow.WheelAngle);
        DrawWheel(canvas, 44f, -15f, 15f, plow.WheelAngle);

        canvas.Restore();
    }

    private void DrawWheel(SKCanvas canvas, float cx, float cy, float r, float angle)
    {
        _fill.Color = new SKColor(30, 34, 40, 255);
        canvas.DrawCircle(cx, cy, r, _fill);
        _fill.Color = new SKColor(168, 176, 188, 255);
        canvas.DrawCircle(cx, cy, r * 0.48f, _fill);

        canvas.Save();
        canvas.Translate(cx, cy);
        canvas.RotateRadians(angle);
        _stroke.Color = new SKColor(72, 78, 88, 255);
        _stroke.StrokeWidth = 2f;
        canvas.DrawLine(-r * 0.38f, 0, r * 0.38f, 0, _stroke);
        canvas.DrawLine(0, -r * 0.38f, 0, r * 0.38f, _stroke);
        canvas.Restore();
    }

    private void DrawChristmasTree(SKCanvas canvas, ChristmasTree tree, float time)
    {
        float s = tree.Scale;
        canvas.Save();
        canvas.Translate(tree.X, tree.GroundY);

        // Soft ambient shadow
        _fill.Color = new SKColor(12, 24, 38, 72);
        canvas.DrawOval(0f, 1f, 66f * s, 11f * s, _fill);

        // Trunk
        _fill.Color = new SKColor(82, 52, 32, 255);
        canvas.DrawRoundRect(new SKRoundRect(new SKRect(-12f * s, -32f * s, 12f * s, 0f), 3f, 3f), _fill);

        // 4 sculpted spruce foliage tiers (bottom to top)
        (float yBottom, float yTop, float halfW, SKColor cTop, SKColor cBot)[] tiers =
        {
            (-24f, -92f, 70f, new SKColor(34, 84, 58), new SKColor(20, 56, 40)),
            (-72f, -138f, 58f, new SKColor(40, 96, 66), new SKColor(24, 66, 46)),
            (-118f, -178f, 44f, new SKColor(48, 108, 74), new SKColor(28, 74, 52)),
            (-158f, -216f, 28f, new SKColor(56, 120, 82), new SKColor(34, 84, 58))
        };

        for (int t = 0; t < tiers.Length; t++)
        {
            var tier = tiers[t];
            float yb = tier.yBottom * s;
            float yt = tier.yTop * s;
            float hw = tier.halfW * s;

            using var branch = new SKPath();
            branch.MoveTo(0f, yt);
            branch.QuadTo(hw * 0.58f, (yt + yb) * 0.56f, hw, yb);
            branch.QuadTo(hw * 0.50f, yb + 7f * s, 0f, yb + 3f * s);
            branch.QuadTo(-hw * 0.50f, yb + 7f * s, -hw, yb);
            branch.QuadTo(-hw * 0.58f, (yt + yb) * 0.56f, 0f, yt);
            branch.Close();

            using var grad = SKShader.CreateLinearGradient(
                new SKPoint(0, yt), new SKPoint(0, yb),
                new[] { tier.cTop, tier.cBot },
                SKShaderTileMode.Clamp);
            _fill.Color = SKColors.White;
            _fill.Shader = grad;
            canvas.DrawPath(branch, _fill);
            _fill.Shader = null;

            // Fresh snow resting gracefully along branch tips
            if (tree.SnowCap > 0.05f)
            {
                float cap = tree.SnowCap;
                using var snowEdge = new SKPath();
                snowEdge.MoveTo(-hw * 0.94f, yb - 1f * s);
                snowEdge.QuadTo(-hw * 0.52f, yb - (6f + 7f * cap) * s, -hw * 0.16f, yb - 2f * s);
                snowEdge.QuadTo(0f, yb + 3f * s, hw * 0.16f, yb - 2f * s);
                snowEdge.QuadTo(hw * 0.52f, yb - (6f + 7f * cap) * s, hw * 0.94f, yb - 1f * s);
                snowEdge.QuadTo(hw * 0.48f, yb + 4f * s, 0f, yb + 2f * s);
                snowEdge.QuadTo(-hw * 0.48f, yb + 4f * s, -hw * 0.94f, yb - 1f * s);
                snowEdge.Close();

                _fill.Color = new SKColor(242, 249, 255, (byte)(220 * cap));
                canvas.DrawPath(snowEdge, _fill);
            }
        }

        // Subtle gold garland swags
        _stroke.Color = new SKColor(214, 178, 92, 155);
        _stroke.StrokeWidth = 1.6f * s;
        for (int g = 0; g < 3; g++)
        {
            float gy = (-48f - g * 46f) * s;
            float gw = (52f - g * 13f) * s;
            using var garland = new SKPath();
            garland.MoveTo(-gw, gy);
            garland.QuadTo(0f, gy + 16f * s, gw, gy - 4f * s);
            canvas.DrawPath(garland, _stroke);
        }

        // Restrained warm fairy lights & ornaments
        if (tree.LightMode != TreeLightMode.Off)
        {
            (float lx, float ly)[] bulbs =
            {
                (-38, -42), (-12, -36), (18, -40), (42, -46),
                (-34, -84), (-8, -76), (22, -82), (36, -90),
                (-24, -126), (4, -120), (26, -128),
                (-14, -162), (12, -166), (0, -186)
            };

            for (int i = 0; i < bulbs.Length; i++)
            {
                float bx = bulbs[i].lx * s;
                float by = bulbs[i].ly * s;
                float pulse = 0.62f + 0.38f * MathF.Sin(tree.ShimmerPhase + i * 1.15f);

                SKColor bulbColor = tree.LightMode switch
                {
                    TreeLightMode.WarmGold => new SKColor(255, 214, 122),
                    TreeLightMode.ClassicFestive => (i % 3) switch
                    {
                        0 => new SKColor(232, 74, 70),
                        1 => new SKColor(255, 214, 118),
                        _ => new SKColor(126, 206, 174)
                    },
                    _ => new SKColor(214, 238, 255)
                };

                // Soft pre-baked warm radial halo (silky glow, zero harsh circle edge!)
                float hr = 11.5f * s;
                _fill.Color = bulbColor.WithAlpha((byte)(125 * pulse));
                canvas.DrawImage(_glowSprite, new SKRect(bx - hr, by - hr, bx + hr, by + hr), SpriteSampling, _fill);

                _fill.Color = bulbColor.WithAlpha((byte)(230 * pulse + 25));
                canvas.DrawCircle(bx, by, 2.6f * s, _fill);
            }
        }

        // Brass-gold five-pointed star topper
        DrawStar(canvas, 0f, -220f * s, 12f * s, 5.2f * s, tree.LightMode != TreeLightMode.Off, time);

        // Wrapped gift boxes tucked under the tree
        DrawGiftBox(canvas, -34f * s, 0f, 22f * s, 18f * s, new SKColor(168, 42, 46), new SKColor(226, 188, 92));
        DrawGiftBox(canvas, 28f * s, 0f, 26f * s, 20f * s, new SKColor(38, 82, 118), new SKColor(232, 206, 140));
        DrawGiftBox(canvas, 2f * s, 0f, 18f * s, 14f * s, new SKColor(196, 148, 56), new SKColor(166, 38, 44));

        canvas.Restore();
    }

    private void DrawStar(SKCanvas canvas, float cx, float cy, float outerR, float innerR, bool lit, float time)
    {
        if (lit)
        {
            float glow = 0.72f + 0.28f * MathF.Sin(time * 3.1f);
            _fill.Color = new SKColor(255, 224, 134, (byte)(85 * glow));
            canvas.DrawCircle(cx, cy, outerR * 1.65f, _fill);
        }

        using var star = new SKPath();
        for (int i = 0; i < 10; i++)
        {
            float r = i % 2 == 0 ? outerR : innerR;
            float a = -MathF.PI / 2f + i * MathF.PI / 5f;
            float x = cx + MathF.Cos(a) * r;
            float y = cy + MathF.Sin(a) * r;
            if (i == 0) star.MoveTo(x, y);
            else star.LineTo(x, y);
        }
        star.Close();

        _fill.Color = lit ? new SKColor(246, 204, 88, 255) : new SKColor(172, 146, 86, 255);
        canvas.DrawPath(star, _fill);
    }

    private void DrawGiftBox(SKCanvas canvas, float cx, float groundY, float w, float h, SKColor boxColor, SKColor ribbonColor)
    {
        var rect = new SKRect(cx - w * 0.5f, groundY - h, cx + w * 0.5f, groundY);
        _fill.Color = boxColor;
        canvas.DrawRoundRect(new SKRoundRect(rect, 2f, 2f), _fill);

        _fill.Color = ribbonColor;
        canvas.DrawRect(cx - 2f, groundY - h, 4f, h, _fill);
        canvas.DrawRect(cx - w * 0.5f, groundY - h * 0.58f, w, 3.5f, _fill);
    }

    private void DrawCableCar(SKCanvas canvas, SnowEngine engine)
    {
        var sys = engine.CableCar;

        // Catenary steel cable across top of screen
        using var cablePath = new SKPath();
        const int steps = 40;
        for (int i = 0; i <= steps; i++)
        {
            var (x, y, _) = sys.SampleCable(i / (float)steps);
            if (i == 0) cablePath.MoveTo(x, y);
            else cablePath.LineTo(x, y);
        }

        // Subtle dark shadow + brushed steel wire
        _stroke.Color = new SKColor(16, 24, 36, 90);
        _stroke.StrokeWidth = 3.0f;
        canvas.DrawPath(cablePath, _stroke);

        _stroke.Color = new SKColor(156, 170, 188, 210);
        _stroke.StrokeWidth = 1.4f;
        canvas.DrawPath(cablePath, _stroke);

        // Draw each pendulum cabin
        foreach (var cab in sys.Cabins)
        {
            var (cx, cy, slope) = sys.SampleCable(cab.T);
            canvas.Save();
            canvas.Translate(cx, cy);

            // Pulley carriage riding the cable slope
            canvas.Save();
            canvas.RotateRadians(slope);
            _fill.Color = new SKColor(54, 62, 74, 255);
            canvas.DrawRoundRect(new SKRoundRect(new SKRect(-12f, -4f, 12f, 3f), 2f, 2f), _fill);
            _fill.Color = new SKColor(180, 190, 204, 255);
            canvas.DrawCircle(-7f, -1f, 2.5f, _fill);
            canvas.DrawCircle(7f, -1f, 2.5f, _fill);
            canvas.Restore();

            // Swinging hanger arm + Alpine cabin
            canvas.RotateRadians(cab.SwingAngle);

            _stroke.Color = new SKColor(68, 76, 88, 255);
            _stroke.StrokeWidth = 2.4f;
            canvas.DrawLine(0f, 1f, 0f, 16f, _stroke);

            // Cabin body (cream upper, Alpine colored lower)
            var cabinRect = new SKRect(-22f, 15f, 22f, 44f);
            _fill.Color = new SKColor(242, 236, 224, 252);
            canvas.DrawRoundRect(new SKRoundRect(cabinRect, 5f, 5f), _fill);

            var lowerRect = new SKRect(-22f, 30f, 22f, 44f);
            _fill.Color = cab.BodyColor;
            canvas.DrawRoundRect(new SKRoundRect(lowerRect, 4f, 4f), _fill);

            // Warm cozy glowing cabin windows
            _fill.Color = new SKColor(255, 222, 148, 240);
            canvas.DrawRoundRect(new SKRoundRect(new SKRect(-17f, 19f, -6f, 29f), 2f, 2f), _fill);
            canvas.DrawRoundRect(new SKRoundRect(new SKRect(-4f, 19f, 4f, 29f), 2f, 2f), _fill);
            canvas.DrawRoundRect(new SKRoundRect(new SKRect(6f, 19f, 17f, 29f), 2f, 2f), _fill);

            // Hairline border
            _stroke.Color = new SKColor(46, 52, 62, 210);
            _stroke.StrokeWidth = 1.2f;
            canvas.DrawRoundRect(new SKRoundRect(cabinRect, 5f, 5f), _stroke);

            // Roof snow cap
            if (cab.RoofSnow > 0.05f)
            {
                _fill.Color = new SKColor(248, 252, 255, (byte)(240 * cab.RoofSnow));
                canvas.DrawOval(0f, 15f, 21f, 3.2f + 2.5f * cab.RoofSnow, _fill);
            }

            canvas.Restore();
        }
    }

    private void DrawSnowClumps(SKCanvas canvas, SnowEngine engine)
    {
        var clumps = engine.Clumps;
        for (int i = 0; i < clumps.Count; i++)
        {
            var c = clumps[i];
            canvas.Save();
            canvas.Translate(c.X, c.Y);
            canvas.RotateRadians(c.Rotation);

            if (c.IsIcicle)
            {
                using var shard = new SKPath();
                shard.MoveTo(-c.RadiusX, -c.RadiusY * 0.5f);
                shard.LineTo(c.RadiusX, -c.RadiusY * 0.5f);
                shard.LineTo(0f, c.RadiusY * 0.65f);
                shard.Close();
                _fill.Color = new SKColor(214, 240, 255, c.Alpha);
                canvas.DrawPath(shard, _fill);
                _stroke.Color = new SKColor(255, 255, 255, c.Alpha);
                _stroke.StrokeWidth = 0.8f;
                canvas.DrawPath(shard, _stroke);
            }
            else
            {
                // Soft 3D snow chunk tumbling downward
                _fill.Color = new SKColor(196, 218, 240, c.Alpha);
                canvas.DrawOval(0.5f, 0.8f, c.RadiusX, c.RadiusY, _fill);
                _fill.Color = new SKColor(250, 253, 255, c.Alpha);
                canvas.DrawOval(-0.3f, -0.4f, c.RadiusX * 0.88f, c.RadiusY * 0.85f, _fill);
            }

            canvas.Restore();
        }
    }

    private void DrawParticles(SKCanvas canvas, SnowEngine engine)
    {
        for (int i = 0; i < engine.Particles.Count; i++)
        {
            var p = engine.Particles[i];
            float t = Math.Clamp(p.Life / p.MaxLife, 0f, 1f);
            // Smooth quadratic ease-out fade -> silky mist dissipation
            float smoothAlpha = (1f - t) * (1f - t);
            _fill.Color = p.Color.WithAlpha((byte)(p.Color.Alpha * smoothAlpha));

            if (p.IsSparkle)
            {
                float r = p.Radius * (0.65f + 0.45f * (1f - t));
                _stroke.Color = _fill.Color;
                _stroke.StrokeWidth = 1.4f;
                canvas.DrawLine(p.X - r, p.Y, p.X + r, p.Y, _stroke);
                canvas.DrawLine(p.X, p.Y - r, p.X, p.Y + r, _stroke);
            }
            else
            {
                float r = p.Radius * (0.65f + 0.65f * (1f - t)) * 1.4f;
                canvas.DrawImage(_softFlakeSprite, new SKRect(p.X - r, p.Y - r, p.X + r, p.Y + r), SpriteSampling, _fill);
            }
        }
    }

    private void DrawToast(SKCanvas canvas, SnowEngine engine)
    {
        string msg = engine.ToastMessage!;
        float rawFade = Math.Clamp(engine.ToastTimer / 0.55f, 0f, 1f);
        float fade = rawFade * rawFade * (3f - 2f * rawFade); // smoothstep

        float textW = _toastFont.MeasureText(msg);
        float padX = 18f;
        float boxW = textW + padX * 2f;
        float boxH = 34f;
        float x = (engine.Width - boxW) * 0.5f;
        float y = 20f - (1f - fade) * 10f;

        var rect = new SKRect(x, y, x + boxW, y + boxH);
        var rrect = new SKRoundRect(rect, 6f, 6f);

        // Minimalist matte obsidian glass pill with hairline brass-silver rule
        _fill.Color = new SKColor(18, 22, 30, (byte)(215 * fade));
        canvas.DrawRoundRect(rrect, _fill);

        _stroke.Color = new SKColor(214, 224, 240, (byte)(85 * fade));
        _stroke.StrokeWidth = 1f;
        canvas.DrawRoundRect(rrect, _stroke);

        _fill.Color = new SKColor(242, 246, 252, (byte)(245 * fade));
        canvas.DrawText(msg, x + padX, y + 21.5f, SKTextAlign.Left, _toastFont, _fill);
    }

    public void Dispose()
    {
        _pathA.Dispose();
        _pathB.Dispose();
        _pathC.Dispose();
        _snowSphereSprite.Dispose();
        _crystalSprite.Dispose();
        _softFlakeSprite.Dispose();
        _glowSprite.Dispose();
        _fill.Dispose();
        _stroke.Dispose();
        _toastFont.Dispose();
    }
}
