using System;
using System.Collections.Generic;
using SkiaSharp;

namespace KarMasaustu.Engine;

public enum SnowIntensity
{
    Off = 0,
    Light = 1,
    Normal = 2,
    Blizzard = 3
}

public enum SnowmanHat
{
    TopHat = 0,
    SantaHat = 1,
    Beanie = 2,
    Viking = 3,
    Crown = 4,
    Cowboy = 5
}

public enum SnowmanMood
{
    Happy = 0,
    Aiming = 1,
    Surprised = 2,
    Angry = 3
}

public enum TreeLightMode
{
    WarmGold = 0,
    ClassicFestive = 1,
    IceWhite = 2,
    Off = 3
}

public sealed class OverlaySettings
{
    public bool MasterVisible { get; set; } = true;
    public SnowIntensity Intensity { get; set; } = SnowIntensity.Normal;
    public bool SurfaceAccumulation { get; set; } = true;
    public bool DesktopIconSnow { get; set; } = true;
    public bool WindowLedgeSnow { get; set; } = true;
    public bool ShowSnowmen { get; set; } = true;
    public bool SnowballWarEnabled { get; set; } = true;
    public bool ShowChristmasTree { get; set; } = true;
    public bool ShowCableCar { get; set; } = true;
    public bool SoundEnabled { get; set; } = true;
    public bool SnowballRollMode { get; set; } = false;
}

public struct Snowflake
{
    public float X;
    public float Y;
    public float Vx;
    public float Vy;
    public float Radius;
    public float Phase;
    public float SwayAmp;
    public float SwayFreq;
    public float Rotation;
    public float RotSpeed;
    public int Layer; // 0 = far, 1 = mid, 2 = near crystal
    public byte Alpha;
}

public struct PuffParticle
{
    public float X;
    public float Y;
    public float Vx;
    public float Vy;
    public float Radius;
    public float Life;
    public float MaxLife;
    public SKColor Color;
    public bool IsSparkle;
}

/// <summary>
/// A physical falling snow clump or broken icicle shed when a folder/window moves or is shaken.
/// Splashes into powder on impact and adds real snow mass to the ground/ledge below!
/// </summary>
public struct SnowClump
{
    public float X;
    public float Y;
    public float Vx;
    public float Vy;
    public float RadiusX;
    public float RadiusY;
    public float Rotation;
    public float RotSpeed;
    public float Age;
    public bool IsIcicle;
    public byte Alpha;
}

public sealed class SurfaceSnowPile
{
    public string Id { get; init; } = "";
    public bool IsDesktopIcon { get; set; }
    public float Left { get; set; }
    public float Top { get; set; }
    public float Right { get; set; }
    public float Bottom { get; set; }
    public float Width => Right - Left;
    public float[] Heights { get; set; } = Array.Empty<float>();
    public float[] DisplayHeights { get; set; } = Array.Empty<float>();
    public float CellWidth { get; set; } = 6f;
    public float MaxSnow { get; set; } = 22f;
    public int MissedFrames { get; set; }
    public bool IsOccluded { get; set; }

    // Real-world rigid-body & snow-sheet inertia physics state
    public bool HasPrevPos { get; set; }
    public float PrevLeft { get; set; }
    public float PrevTop { get; set; }
    public float Vx { get; set; }
    public float Vy { get; set; }
    public float PrevVx { get; set; }
    public float PrevVy { get; set; }
    public float SlideVel { get; set; }      // Horizontal velocity of snow sheet relative to ledge
    public float SlideFrac { get; set; }     // Sub-cell fractional accumulator for smooth shifting
    public int LastMoveDirX { get; set; }    // Tracks back-and-forth horizontal shaking direction
    public float ShakeEnergy { get; set; }   // Accumulates when window is shaken left-right
    public float ShedCooldown { get; set; }  // Prevents overshedding on 300 Hz frames
    public float ShedShimmer { get; set; }
}

public sealed class Snowball
{
    public int Id { get; init; }
    public float X { get; set; }
    public float Y { get; set; } // Center Y
    public float Vx { get; set; }
    public float Vy { get; set; }
    public float Radius { get; set; } = 15f;
    public float Rotation { get; set; }
    public bool IsDragging { get; set; }
    public float LastRollX { get; set; }
}

public sealed class Snowman
{
    public int Id { get; init; }
    public float X { get; set; }
    public float GroundY { get; set; } // Feet Y
    public float Vx { get; set; }
    public float Vy { get; set; }
    public float Scale { get; set; } = 1.0f; // 0.72 mini, 1.0 classic, 1.28 giant
    public bool ThreeTier { get; set; } = true;
    public SnowmanHat Hat { get; set; } = SnowmanHat.TopHat;
    public SKColor ScarfColor { get; set; } = new SKColor(186, 42, 46);
    public int Facing { get; set; } = 1; // +1 right, -1 left

    // Expressive animation state
    public SnowmanMood Mood { get; set; } = SnowmanMood.Happy;
    public float MoodTimer { get; set; }
    public float SquashX { get; set; } = 1f;
    public float SquashY { get; set; } = 1f;
    public float WobbleAngle { get; set; }
    public float WobbleVel { get; set; }
    public float BreathPhase { get; set; }
    public float HatPopY { get; set; }
    public float HatPopVy { get; set; }
    public float HatPopSpin { get; set; }
    public float HatPopAngle { get; set; }
    public bool IsDragging { get; set; }
    public float DragShakeAccumulator { get; set; }

    // Snowball war AI state
    public float ActionCooldown { get; set; } = 2.5f;
    public float WindUpProgress { get; set; } // 0 = idle, >0..1 winding up throw
    public int TargetSnowmanId { get; set; } = -1;
    public int HitsTaken { get; set; }
    public float HopTimer { get; set; }

    public float TotalHeight => (ThreeTier ? 106f : 78f) * Scale;
    public float BaseRadius => 26f * Scale;
    public float MidRadius => (ThreeTier ? 19.5f : 18f) * Scale;
    public float HeadRadius => 15f * Scale;

    public float HeadCenterY => ThreeTier
        ? GroundY - (BaseRadius * 1.65f + MidRadius * 1.48f + HeadRadius * 0.92f)
        : GroundY - (BaseRadius * 1.55f + HeadRadius * 1.05f);

    public float MidCenterY => ThreeTier
        ? GroundY - (BaseRadius * 1.65f + MidRadius * 0.72f)
        : GroundY - (BaseRadius * 0.95f);

    public float BaseCenterY => GroundY - BaseRadius * 0.88f;

    public bool HitTest(float px, float py)
    {
        float halfW = BaseRadius * 1.35f;
        float top = HeadCenterY - HeadRadius * 2.1f;
        return px >= X - halfW && px <= X + halfW && py >= top && py <= GroundY + 6f;
    }
}

public sealed class ThrownSnowball
{
    public int OwnerId { get; init; }
    public float X { get; set; }
    public float Y { get; set; }
    public float Vx { get; set; }
    public float Vy { get; set; }
    public float Radius { get; set; } = 6.5f;
    public float Age { get; set; }
    public float PrevX1 { get; set; }
    public float PrevY1 { get; set; }
    public float PrevX2 { get; set; }
    public float PrevY2 { get; set; }
    public float PrevX3 { get; set; }
    public float PrevY3 { get; set; }
}

public sealed class Snowplow
{
    public bool Active { get; set; }
    public float X { get; set; }
    public float Y { get; set; } // Road/ground baseline
    public int Direction { get; set; } = 1; // +1 left->right, -1 right->left
    public float Speed { get; set; } = 420f;
    public float WheelAngle { get; set; }
    public float BeaconPhase { get; set; }
    public float EngineBob { get; set; }
}

public sealed class ChristmasTree
{
    public float X { get; set; }
    public float GroundY { get; set; }
    public float Scale { get; set; } = 1.0f;
    public TreeLightMode LightMode { get; set; } = TreeLightMode.WarmGold;
    public bool IsDragging { get; set; }
    public float ShimmerPhase { get; set; }
    public float SnowCap { get; set; } = 0.65f; // 0..1 snow on branches

    public float Width => 148f * Scale;
    public float Height => 228f * Scale;

    public bool HitTest(float px, float py)
    {
        if (py > GroundY + 8 || py < GroundY - Height - 18) return false;
        float t = Math.Clamp((GroundY - py) / Height, 0f, 1f);
        float halfW = (Width * 0.52f) * (1f - t * 0.75f) + 12f;
        return Math.Abs(px - X) <= halfW;
    }
}

public sealed class CableCarCabin
{
    public float T { get; set; } // 0..1 along cable
    public float Speed { get; set; } = 0.032f;
    public int Direction { get; set; } = 1;
    public float SwingAngle { get; set; }
    public float SwingVel { get; set; }
    public float RoofSnow { get; set; } = 0.5f; // 0..1
    public SKColor BodyColor { get; set; } = new SKColor(158, 38, 42);
    public float ScreenX { get; set; }
    public float ScreenY { get; set; }

    public bool HitTest(float px, float py)
    {
        return px >= ScreenX - 28 && px <= ScreenX + 28 && py >= ScreenY - 10 && py <= ScreenY + 46;
    }
}

public sealed class CableCarSystem
{
    public float LeftX { get; set; }
    public float LeftY { get; set; }
    public float RightX { get; set; }
    public float RightY { get; set; }
    public float Sag { get; set; } = 36f;
    public List<CableCarCabin> Cabins { get; } = new();

    public (float x, float y, float slopeAngle) SampleCable(float t)
    {
        t = Math.Clamp(t, 0f, 1f);
        float x = LeftX + (RightX - LeftX) * t;
        float linearY = LeftY + (RightY - LeftY) * t;
        float sagOffset = 4f * Sag * t * (1f - t);
        float y = linearY + sagOffset;

        float dx = RightX - LeftX;
        float dy = (RightY - LeftY) + 4f * Sag * (1f - 2f * t);
        float angle = MathF.Atan2(dy, dx);
        return (x, y, angle);
    }
}
