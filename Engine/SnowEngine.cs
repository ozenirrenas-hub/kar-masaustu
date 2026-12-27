using System;
using System.Collections.Generic;
using KarMasaustu.Native;
using SkiaSharp;

namespace KarMasaustu.Engine;

public sealed class SnowEngine
{
    public const float GroundCellWidth = 4f;
    private const float Gravity = 640f;

    private readonly Random _rng = new();
    private readonly SoundFx _sound;

    public OverlaySettings Settings { get; } = new();

    public float Width { get; private set; } = 1920f;
    public float Height { get; private set; } = 1080f;
    public float GroundY { get; private set; } = 1040f; // WorkingArea bottom (top of taskbar)

    // Ground snow heightmap (physics + silky smoothed visual display array)
    public float[] GroundSnow { get; private set; } = Array.Empty<float>();
    public float[] GroundSnowDisplay { get; private set; } = Array.Empty<float>();
    public int GroundCells => GroundSnow.Length;

    // Entities
    public List<Snowflake> Flakes { get; } = new(900);
    public List<PuffParticle> Particles { get; } = new(650);
    public List<SnowClump> Clumps { get; } = new(320);
    public Dictionary<string, SurfaceSnowPile> Surfaces { get; } = new();
    public List<Snowball> Snowballs { get; } = new();
    public List<Snowman> Snowmen { get; } = new();
    public List<ThrownSnowball> ThrownSnowballs { get; } = new();
    public Snowplow Plow { get; } = new();
    public ChristmasTree Tree { get; } = new();
    public CableCarSystem CableCar { get; } = new();

    // Environment
    public float Time { get; private set; }
    public float Wind { get; private set; }
    public float BurstTimer { get; private set; }
    public string? ToastMessage { get; private set; }
    public float ToastTimer { get; private set; }
    public float HighMotionTimer { get; private set; }
    public bool IsHighMotionActive => HighMotionTimer > 0f || Plow.Active || _dragSnowman != null || _dragSnowball != null || _dragTree || _draggingIconId != null;

    // Interaction state
    private int _nextEntityId = 1;
    private Snowman? _dragSnowman;
    private Snowball? _dragSnowball;
    private bool _dragTree;
    private float _dragOffsetX;
    private float _dragOffsetY;
    private float _pointerDownX;
    private float _pointerDownY;
    private bool _pointerMovedEnoughForDrag;
    private float _prevCursorX;
    private float _prevCursorY;
    private bool _hasPrevCursor;
    private bool _prevLeftDown;
    private string? _draggingIconId;
    private float _iconDragShedCarry;
    private int _lastPlowDir = -1;
    private float _relaxAccum;

    // Reusable zero-allocation scratch collections for 300 Hz surface updates
    private readonly HashSet<string> _activeSurfaceIds = new(96);
    private readonly List<string> _staleSurfaceIds = new(32);

    private static readonly SKColor[] ScarfPalette =
    {
        new(178, 38, 44),   // Deep winter crimson
        new(38, 102, 82),   // Pine evergreen
        new(188, 132, 42),  // Warm ochre/brass
        new(48, 86, 138),   // Nordic navy
        new(132, 54, 96)    // Mulled plum
    };

    public SnowEngine(SoundFx sound)
    {
        _sound = sound;
    }

    public void Initialize(float width, float height, float groundY)
    {
        Width = Math.Max(320f, width);
        Height = Math.Max(240f, height);
        GroundY = Math.Clamp(groundY, 120f, Height);

        int cells = (int)MathF.Ceiling(Width / GroundCellWidth) + 1;
        GroundSnow = new float[cells];
        GroundSnowDisplay = new float[cells];

        // Gentle organic initial snow carpet so desktop feels cozy immediately
        for (int i = 0; i < cells; i++)
        {
            float nx = i / (float)cells;
            float hill = 13f
                + MathF.Sin(nx * MathF.PI * 3.5f + 0.4f) * 5.2f
                + MathF.Cos(nx * MathF.PI * 8.5f) * 2.4f
                + MathF.Sin(nx * MathF.PI * 17f) * 1.0f;
            float val = Math.Max(6f, hill);
            GroundSnow[i] = val;
            GroundSnowDisplay[i] = val;
        }

        // Seed flakes across the screen
        Flakes.Clear();
        int initialFlakes = 260;
        for (int i = 0; i < initialFlakes; i++)
        {
            var f = SpawnFlake(randomY: true);
            Flakes.Add(f);
        }

        // Christmas tree positioned cleanly near lower-right without blocking desktop icons on left
        Tree.X = Width - 155f;
        Tree.GroundY = GroundY;
        Tree.Scale = 1.0f;
        Tree.LightMode = TreeLightMode.WarmGold;

        // Cable car high across the top margin
        SetupCableCar();

        // Spawn two playful starter snowmen ready for a friendly snowball war
        Snowmen.Clear();
        Snowballs.Clear();
        SpawnSnowman(Width * 0.28f, threeTier: true, scale: 0.96f, hat: SnowmanHat.TopHat);
        SpawnSnowman(Width * 0.68f, threeTier: true, scale: 1.0f, hat: SnowmanHat.SantaHat);
        if (Snowmen.Count >= 2)
        {
            Snowmen[0].Facing = 1;
            Snowmen[1].Facing = -1;
            Snowmen[0].ActionCooldown = 2.0f;
            Snowmen[1].ActionCooldown = 3.2f;
        }

        ShowToast("Kar Masaüstü aktif  •  Ctrl+Shift+D: Tipi  •  Ctrl+Shift+K: Küreyici  •  Ctrl+Shift+S: Kar Topu");
    }

    public void UpdateGroundBaseline(float targetGroundY, float dt)
    {
        targetGroundY = Math.Clamp(targetGroundY, 160f, Height);
        float diff = targetGroundY - GroundY;
        if (Math.Abs(diff) < 0.25f)
        {
            GroundY = targetGroundY;
            return;
        }

        // Smoothly glide ground baseline in lockstep with taskbar hide/show animation (~140ms)
        float alpha = 1f - MathF.Exp(-dt * 26f);
        float step = diff * alpha;
        if (Math.Abs(diff) < 1.2f) step = diff;

        float prevGround = GroundY;
        GroundY += step;
        float delta = GroundY - prevGround;

        // Keep tree, snowplow, and grounded snowmen/snowballs glued cleanly to the moving baseline
        Tree.GroundY = GroundY;
        if (Plow.Active) Plow.Y = GroundY;

        for (int i = 0; i < Snowmen.Count; i++)
        {
            var sm = Snowmen[i];
            if (!sm.IsDragging && sm.Vy == 0f)
                sm.GroundY += delta;
        }

        for (int i = 0; i < Snowballs.Count; i++)
        {
            var b = Snowballs[i];
            if (!b.IsDragging && b.Vy == 0f)
                b.Y += delta;
        }

        HighMotionTimer = Math.Max(HighMotionTimer, 0.35f);
    }

    public void Resize(float width, float height, float groundY)
    {
        if (Math.Abs(width - Width) < 2f && Math.Abs(height - Height) < 2f && Math.Abs(groundY - GroundY) < 2f)
            return;

        float[] oldSnow = GroundSnow;
        Width = Math.Max(320f, width);
        Height = Math.Max(240f, height);
        GroundY = Math.Clamp(groundY, 120f, Height);

        int newCells = (int)MathF.Ceiling(Width / GroundCellWidth) + 1;
        var next = new float[newCells];
        var nextDisp = new float[newCells];
        if (oldSnow.Length > 0)
        {
            for (int i = 0; i < newCells; i++)
            {
                int src = Math.Clamp((int)(i * (oldSnow.Length / (float)newCells)), 0, oldSnow.Length - 1);
                next[i] = oldSnow[src];
                nextDisp[i] = oldSnow[src];
            }
        }
        GroundSnow = next;
        GroundSnowDisplay = nextDisp;
        Tree.GroundY = GroundY;
        Tree.X = Math.Clamp(Tree.X, 70f, Width - 70f);
        foreach (var sm in Snowmen)
        {
            sm.GroundY = GroundY;
            sm.X = Math.Clamp(sm.X, 40f, Width - 40f);
        }
        SetupCableCar();
    }

    private void SetupCableCar()
    {
        CableCar.LeftX = -10f;
        CableCar.LeftY = 58f;
        CableCar.RightX = Width + 10f;
        CableCar.RightY = 92f;
        CableCar.Sag = Math.Clamp(Width * 0.022f, 22f, 48f);

        if (CableCar.Cabins.Count == 0)
        {
            CableCar.Cabins.Add(new CableCarCabin
            {
                T = 0.22f,
                Speed = 0.026f,
                Direction = 1,
                BodyColor = new SKColor(162, 38, 42), // Alpine crimson
                RoofSnow = 0.6f
            });
            CableCar.Cabins.Add(new CableCarCabin
            {
                T = 0.78f,
                Speed = 0.026f,
                Direction = -1,
                BodyColor = new SKColor(36, 86, 112), // Alpine slate blue
                RoofSnow = 0.5f
            });
        }
    }

    public void ShowToast(string msg, float duration = 4.2f)
    {
        ToastMessage = msg;
        ToastTimer = duration;
    }

    public void TriggerSnowBurst()
    {
        BurstTimer = 6.5f;
        if (Settings.Intensity == SnowIntensity.Off)
            Settings.Intensity = SnowIntensity.Normal;

        // Instant dramatic swirl of fresh flakes
        for (int i = 0; i < 140; i++)
        {
            var f = SpawnFlake(randomY: false);
            f.Y = NextFloat(-80f, Height * 0.22f);
            Flakes.Add(f);
        }
        ShowToast("Hızlı Kar Patlaması! (Ctrl+Shift+D)", 2.5f);
        _sound.PlaySnowPoof(Settings.SoundEnabled);
    }

    public void TriggerSnowplow()
    {
        if (Plow.Active) return;
        _lastPlowDir = -_lastPlowDir;
        Plow.Active = true;
        Plow.Direction = _lastPlowDir;
        Plow.Y = GroundY;
        Plow.X = Plow.Direction > 0 ? -240f : Width + 240f;
        Plow.Speed = 430f;
        ShowToast("Kar Küreyici Yola Çıktı! (Ctrl+Shift+K)", 2.6f);
        _sound.PlayPlowHorn(Settings.SoundEnabled);
    }

    public void ClearAllSnow()
    {
        Array.Clear(GroundSnow);
        foreach (var pile in Surfaces.Values)
            Array.Clear(pile.Heights);
        Clumps.Clear();
        Tree.SnowCap = 0f;
        foreach (var cab in CableCar.Cabins)
            cab.RoofSnow = 0f;
        ShowToast("Tüm karlar temizlendi", 2.0f);
    }

    private bool _prevOnlySnowSavedSnowmen = true;
    private bool _prevOnlySnowSavedTree = true;
    private bool _prevOnlySnowSavedCable = true;
    public bool IsOnlySnowMode => !Settings.ShowSnowmen && !Settings.ShowChristmasTree && !Settings.ShowCableCar;

    public void ToggleMasterVisible()
    {
        Settings.MasterVisible = !Settings.MasterVisible;
        if (!Settings.MasterVisible)
        {
            _dragSnowman = null;
            _dragSnowball = null;
            _dragTree = false;
        }
        else
        {
            ShowToast("Kar Masaüstü tekrar açıldı (Ctrl+Shift+H ile gizle)", 2.2f);
        }
    }

    public void ToggleOnlySnowMode()
    {
        if (!Settings.MasterVisible)
            Settings.MasterVisible = true;

        if (!IsOnlySnowMode)
        {
            _prevOnlySnowSavedSnowmen = Settings.ShowSnowmen;
            _prevOnlySnowSavedTree = Settings.ShowChristmasTree;
            _prevOnlySnowSavedCable = Settings.ShowCableCar;

            Settings.ShowSnowmen = false;
            Settings.ShowChristmasTree = false;
            Settings.ShowCableCar = false;
            _dragSnowman = null;
            _dragSnowball = null;
            _dragTree = false;
            ThrownSnowballs.Clear();
            if (Settings.Intensity == SnowIntensity.Off)
                Settings.Intensity = SnowIntensity.Normal;

            ShowToast("Sadece Kar Modu AÇIK (Ctrl+Shift+O ile oyuncakları geri getir)", 2.8f);
        }
        else
        {
            Settings.ShowSnowmen = _prevOnlySnowSavedSnowmen || true;
            Settings.ShowChristmasTree = _prevOnlySnowSavedTree;
            Settings.ShowCableCar = _prevOnlySnowSavedCable;
            ShowToast("Sadece Kar Modu kapatıldı — kardan adamlar & süsler geri geldi!", 2.5f);
        }
    }

    public void ToggleSnowmen()
    {
        Settings.ShowSnowmen = !Settings.ShowSnowmen;
        if (!Settings.ShowSnowmen)
        {
            _dragSnowman = null;
            _dragSnowball = null;
            ThrownSnowballs.Clear();
            ShowToast("Kardan adamlar gizlendi (Ctrl+Shift+M ile geri açabilirsin)", 2.8f);
        }
        else
        {
            if (Snowmen.Count == 0)
            {
                SpawnSnowman(Width * 0.28f, threeTier: true, scale: 0.96f, hat: SnowmanHat.TopHat);
                SpawnSnowman(Width * 0.68f, threeTier: true, scale: 1.0f, hat: SnowmanHat.SantaHat);
            }
            ShowToast("Kardan adamlar geri geldi!", 2.4f);
        }
    }

    public Snowball SpawnSnowballAt(float x, float y, float radius = 16f)
    {
        var b = new Snowball
        {
            Id = _nextEntityId++,
            X = Math.Clamp(x, 30f, Width - 30f),
            Y = Math.Clamp(y, 40f, GroundY - radius),
            Radius = radius,
            LastRollX = x
        };
        Snowballs.Add(b);
        SpawnPuff(b.X, b.Y, 10, 85f);
        _sound.PlaySnowPoof(Settings.SoundEnabled);
        return b;
    }

    public Snowman SpawnSnowman(float x, bool threeTier = true, float scale = 1.0f, SnowmanHat? hat = null)
    {
        var sm = new Snowman
        {
            Id = _nextEntityId++,
            X = Math.Clamp(x, 45f, Width - 45f),
            GroundY = GroundY,
            Scale = scale,
            ThreeTier = threeTier,
            Hat = hat ?? (SnowmanHat)_rng.Next(6),
            ScarfColor = ScarfPalette[_rng.Next(ScarfPalette.Length)],
            Facing = _rng.Next(2) == 0 ? 1 : -1,
            BreathPhase = NextFloat(0f, MathF.PI * 2f),
            ActionCooldown = NextFloat(1.8f, 4.0f),
            SquashX = 1.24f,
            SquashY = 0.78f
        };
        Snowmen.Add(sm);
        SpawnPuff(sm.X, sm.GroundY - 36f * scale, 18, 125f, includeSparkles: true);
        return sm;
    }

    public void ClearSnowmenAndBalls()
    {
        Snowmen.Clear();
        Snowballs.Clear();
        ThrownSnowballs.Clear();
        ShowToast("Kardan adamlar temizlendi", 2.0f);
    }

    public void UpdateSurfaces(List<TrackedSurface> tracked, float dt)
    {
        dt = Math.Clamp(dt, 0.001f, 0.05f);
        _activeSurfaceIds.Clear();

        // Frame-rate-independent velocity smoothing (identical crisp response at 60 Hz, 144 Hz, and 300 Hz!)
        float velAlpha = 1f - MathF.Exp(-dt * 42f);

        for (int ti = 0; ti < tracked.Count; ti++)
        {
            var ts = tracked[ti];
            _activeSurfaceIds.Add(ts.Id);

            if (!Surfaces.TryGetValue(ts.Id, out var pile))
            {
                float cellW = ts.IsDesktopIcon ? 5f : 7f;
                int count = Math.Max(4, (int)MathF.Ceiling(ts.Width / cellW) + 1);
                pile = new SurfaceSnowPile
                {
                    Id = ts.Id,
                    IsDesktopIcon = ts.IsDesktopIcon,
                    Left = ts.Left,
                    Right = ts.Right,
                    Top = ts.Top,
                    Bottom = ts.Bottom,
                    PrevLeft = ts.Left,
                    PrevTop = ts.Top,
                    HasPrevPos = true,
                    IsOccluded = ts.IsTopOccluded,
                    CellWidth = cellW,
                    MaxSnow = ts.IsDesktopIcon ? 18f : 24f,
                    Heights = new float[count],
                    DisplayHeights = new float[count]
                };

                // Only give a gentle starting dusting during initial boot (< 1.2s) so new/moved windows NEVER magically pop snow!
                if (Time < 1.2f && Settings.Intensity != SnowIntensity.Off && !ts.IsTopOccluded)
                {
                    for (int i = 1; i < count - 1; i++)
                    {
                        float arch = MathF.Sin((i / (float)(count - 1)) * MathF.PI);
                        float v = (ts.IsDesktopIcon ? NextFloat(4.5f, 8.2f) : NextFloat(3.5f, 6.8f)) * (0.45f + 0.55f * arch);
                        pile.Heights[i] = v;
                        pile.DisplayHeights[i] = v;
                    }
                }
                Surfaces[ts.Id] = pile;
            }
            else
            {
                float dx = ts.Left - pile.PrevLeft;
                float dy = ts.Top - pile.PrevTop;
                float dist = MathF.Sqrt(dx * dx + dy * dy);
                if (dist > 0.35f)
                    HighMotionTimer = 0.55f;

                if (pile.ShedCooldown > 0f)
                    pile.ShedCooldown = Math.Max(0f, pile.ShedCooldown - dt);
                if (pile.ShakeEnergy > 0f)
                    pile.ShakeEnergy = Math.Max(0f, pile.ShakeEnergy - dt * 1.85f);

                // Desktop icon teleported after drag-drop -> shed remaining snow cleanly from previous location
                if (pile.IsDesktopIcon && dist > 12f)
                {
                    ShedSurfaceSnow(pile, 1.0f, dx * 0.25f, dy * 0.25f, pile.PrevLeft, pile.PrevTop, playSound: true);
                    pile.SlideVel = 0f;
                    pile.SlideFrac = 0f;
                }
                else if (!pile.IsDesktopIcon && pile.HasPrevPos)
                {
                    // REAL-WORLD 300 Hz RIGID-BODY INERTIA, FRICTION & LEFT-RIGHT SHAKE PHYSICS
                    float instVx = dx / dt;
                    float instVy = dy / dt;

                    pile.PrevVx = pile.Vx;
                    pile.PrevVy = pile.Vy;
                    pile.Vx += (instVx - pile.Vx) * velAlpha;
                    pile.Vy += (instVy - pile.Vy) * velAlpha;

                    float ax = (pile.Vx - pile.PrevVx) / dt;
                    float ay = (pile.Vy - pile.PrevVy) / dt;

                    // Detect left-right shaking (direction reversals while dragging)
                    int moveDirX = Math.Abs(pile.Vx) > 130f ? MathF.Sign(pile.Vx) : 0;
                    if (moveDirX != 0 && pile.LastMoveDirX != 0 && moveDirX != pile.LastMoveDirX && !ts.IsTopOccluded)
                    {
                        float reversalStrength = Math.Clamp(Math.Abs(pile.Vx) / 380f, 0.4f, 1.5f);
                        pile.ShakeEnergy = Math.Min(3.0f, pile.ShakeEnergy + reversalStrength);

                        // Inertial shove slides the snow slightly & splashes snow outward while keeping the snow cap visible!
                        pile.SlideVel += -moveDirX * Math.Clamp(Math.Abs(pile.Vx) * 0.36f, 75f, 240f);

                        if (pile.ShedCooldown <= 0f)
                        {
                            // Splash lively snow chunks & powder sideways without wiping the cap empty in one shake!
                            SplashSnowSideways(pile, ts.Left, ts.Top, splashDir: -moveDirX, strength: reversalStrength);
                            pile.ShedCooldown = 0.085f;
                        }
                    }
                    if (moveDirX != 0)
                        pile.LastMoveDirX = moveDirX;
                    else if (Math.Abs(pile.Vx) < 30f && pile.ShakeEnergy < 0.05f)
                        pile.LastMoveDirX = 0;

                    // Also emit subtle trailing snow spray during fast continuous horizontal sweeps
                    if (Math.Abs(pile.Vx) > 460f && pile.ShedCooldown <= 0f && !ts.IsTopOccluded)
                    {
                        SplashSnowSideways(pile, ts.Left, ts.Top, splashDir: -MathF.Sign(pile.Vx), strength: 0.45f);
                        pile.ShedCooldown = 0.095f;
                    }

                    // 1. Horizontal inertia vs. static friction:
                    // Smooth single-direction dragging keeps snow rock-solid on the window ledge (zero flicker/reset!).
                    // Sharp acceleration, sudden braking, or shaking overcomes friction and slides the snow sheet!
                    const float staticFrictionAccel = 1650f;
                    float absAx = Math.Abs(ax);
                    if (absAx > staticFrictionAccel)
                    {
                        float excessAx = MathF.Sign(ax) * (absAx - staticFrictionAccel);
                        pile.SlideVel += -excessAx * 0.024f * dt;
                    }

                    if (Math.Abs(pile.Vx) > 540f)
                    {
                        float airPush = -(pile.Vx - MathF.Sign(pile.Vx) * 540f) * 1.15f;
                        pile.SlideVel += airPush * dt;
                    }

                    // Kinetic friction (frame-rate independent!)
                    pile.SlideVel = Math.Clamp(pile.SlideVel, -540f, 540f);
                    pile.SlideVel *= MathF.Exp(-dt * 9.5f);
                    if (Math.Abs(pile.SlideVel) < 4f) pile.SlideVel = 0f;

                    // Physically shift snow mass across the ledge; snow pushed past either edge spills off!
                    if (pile.SlideVel != 0f && !ts.IsTopOccluded)
                    {
                        pile.SlideFrac += (pile.SlideVel * dt) / pile.CellWidth;
                        int cellSteps = (int)MathF.Truncate(pile.SlideFrac);
                        if (cellSteps != 0)
                        {
                            pile.SlideFrac -= cellSteps;
                            ShiftSurfaceSnowWithSpillover(pile, cellSteps, ts.Left, ts.Top);
                        }
                    }

                    // 2. Pulling window DOWN faster than snow wants to follow -> snow detaches in mid-air and falls!
                    if (pile.Vy > 440f && pile.ShedCooldown <= 0f && !ts.IsTopOccluded)
                    {
                        float dropIntensity = Math.Clamp((pile.Vy - 440f) / 850f, 0.14f, 0.65f);
                        ShedTopLayer(pile, dropIntensity, pile.PrevLeft, pile.PrevTop, extraVx: pile.Vx * 0.25f, extraVy: -20f);
                        pile.ShedCooldown = 0.075f;
                    }

                    // 3. Sudden upward toss / stop -> snow hops upward and scatters!
                    if (ay > 4200f && pile.PrevVy < -210f && pile.ShedCooldown <= 0f && !ts.IsTopOccluded)
                    {
                        float tossIntensity = Math.Clamp((ay - 4200f) / 8500f, 0.16f, 0.58f);
                        ShedTopLayer(pile, tossIntensity, ts.Left, ts.Top, extraVx: pile.Vx * 0.35f, extraVy: -150f);
                        pile.ShedCooldown = 0.085f;
                    }
                }

                pile.PrevLeft = ts.Left;
                pile.PrevTop = ts.Top;
                pile.HasPrevPos = true;
                pile.Left = ts.Left;
                pile.Right = ts.Right;
                pile.Top = ts.Top;
                pile.Bottom = ts.Bottom;
                pile.IsOccluded = ts.IsTopOccluded;
                pile.MissedFrames = 0;

                int expected = Math.Max(4, (int)MathF.Ceiling(ts.Width / pile.CellWidth) + 1);
                if (Math.Abs(expected - pile.Heights.Length) > 3)
                {
                    var resized = new float[expected];
                    var resizedDisp = new float[expected];
                    int minLen = Math.Min(expected, pile.Heights.Length);
                    Array.Copy(pile.Heights, resized, minLen);
                    Array.Copy(pile.DisplayHeights, resizedDisp, Math.Min(expected, pile.DisplayHeights.Length));
                    pile.Heights = resized;
                    pile.DisplayHeights = resizedDisp;
                }
            }
        }

        // Only remove surfaces that truly closed/minimized (grace window ~200ms at 300Hz prevents flicker!)
        _staleSurfaceIds.Clear();
        foreach (var kv in Surfaces)
        {
            if (!_activeSurfaceIds.Contains(kv.Key))
            {
                kv.Value.MissedFrames++;
                if (kv.Value.MissedFrames > 45)
                {
                    if (!kv.Value.IsOccluded)
                        ShedSurfaceSnow(kv.Value, 0.85f);
                    _staleSurfaceIds.Add(kv.Key);
                }
            }
        }
        for (int i = 0; i < _staleSurfaceIds.Count; i++)
            Surfaces.Remove(_staleSurfaceIds[i]);
    }

    /// <summary>
    /// Physically shifts the snow heightmap along a window ledge under inertia.
    /// Snow pushed off either edge tumbles off as real SnowClumps!
    /// </summary>
    private void ShiftSurfaceSnowWithSpillover(SurfaceSnowPile pile, int steps, float left, float top)
    {
        var h = pile.Heights;
        int len = h.Length;
        if (len < 3) return;

        int dir = Math.Sign(steps);
        int count = Math.Min(Math.Abs(steps), 4);
        float spilledMass = 0f;

        for (int s = 0; s < count; s++)
        {
            if (dir > 0)
            {
                // Shift RIGHT -> spill off right edge!
                spilledMass += h[len - 1];
                for (int i = len - 1; i > 0; i--)
                    h[i] = h[i - 1];
                h[0] = 0f;
            }
            else
            {
                // Shift LEFT -> spill off left edge!
                spilledMass += h[0];
                for (int i = 0; i < len - 1; i++)
                    h[i] = h[i + 1];
                h[len - 1] = 0f;
            }
        }

        if (spilledMass > 0.8f)
        {
            float edgeX = dir > 0 ? pile.Right : left;
            int chunks = Math.Clamp((int)(spilledMass * 0.45f) + 1, 1, 6);
            for (int k = 0; k < chunks && Clumps.Count < 310; k++)
            {
                float r = Math.Clamp(spilledMass * 0.35f + NextFloat(1.6f, 3.2f), 2.2f, 7.2f);
                Clumps.Add(new SnowClump
                {
                    X = edgeX + dir * NextFloat(0f, 6f),
                    Y = top - NextFloat(1f, Math.Min(12f, spilledMass)),
                    Vx = pile.Vx * 0.35f + pile.SlideVel * 0.65f + dir * NextFloat(25f, 85f),
                    Vy = NextFloat(-35f, 25f),
                    RadiusX = r * NextFloat(0.85f, 1.3f),
                    RadiusY = r * NextFloat(0.70f, 1.05f),
                    Rotation = NextFloat(0f, MathF.PI * 2f),
                    RotSpeed = dir * NextFloat(2.5f, 7.5f),
                    IsIcicle = false,
                    Alpha = (byte)_rng.Next(225, 255)
                });
            }
            SpawnPuff(edgeX, top - 3f, Math.Min(6, chunks + 1), 85f);
            if (spilledMass > 5.5f)
                _sound.PlaySnowPoof(Settings.SoundEnabled);
        }
    }

    /// <summary>
    /// Detaches a proportional top layer of snow from a window ledge (for fast downward pulls, upward tosses, or hard shakes)
    /// without magically erasing all snow at once.
    /// </summary>
    private void ShedTopLayer(SurfaceSnowPile pile, float frac, float originLeft, float originTop, float extraVx, float extraVy)
    {
        float shedSum = 0f;
        for (int i = 0; i < pile.Heights.Length; i++)
        {
            float h = pile.Heights[i];
            if (h < 1.0f) continue;

            float take = h * frac;
            pile.Heights[i] = Math.Max(0f, h - take);
            shedSum += take;

            float px = originLeft + i * pile.CellWidth;
            float py = originTop - h * 0.65f;

            if (take > 0.9f && Clumps.Count < 310 && _rng.NextDouble() < 0.28)
            {
                float r = Math.Clamp(take * 0.65f + NextFloat(1.4f, 2.8f), 2.2f, 6.8f);
                Clumps.Add(new SnowClump
                {
                    X = px + NextFloat(-3f, 3f),
                    Y = py,
                    Vx = extraVx * NextFloat(0.5f, 1.15f) + NextFloat(-45f, 45f) + Wind * 0.25f,
                    Vy = extraVy + NextFloat(-35f, 20f),
                    RadiusX = r * NextFloat(0.85f, 1.3f),
                    RadiusY = r * NextFloat(0.70f, 1.05f),
                    Rotation = NextFloat(0f, MathF.PI * 2f),
                    RotSpeed = NextFloat(-5f, 5f),
                    IsIcicle = false,
                    Alpha = (byte)_rng.Next(220, 255)
                });
            }
            else if (take > 0.5f && Particles.Count < 620 && _rng.NextDouble() < 0.35)
            {
                Particles.Add(new PuffParticle
                {
                    X = px + NextFloat(-3f, 3f),
                    Y = py,
                    Vx = extraVx * 0.5f + NextFloat(-55f, 55f),
                    Vy = extraVy * 0.7f + NextFloat(-45f, 15f),
                    Radius = NextFloat(1.8f, 3.6f),
                    Life = 0f,
                    MaxLife = NextFloat(0.45f, 1.0f),
                    Color = new SKColor(246, 251, 255, 220)
                });
            }
        }

        if (shedSum > 14f)
            _sound.PlaySnowPoof(Settings.SoundEnabled);
    }

    /// <summary>
    /// Splashes lively snow clumps & powder sideways off a window while keeping the snow cap attached during dragging!
    /// Gently trims a small fraction per shake so snow gradually thins over many shakes instead of vanishing instantly.
    /// </summary>
    private void SplashSnowSideways(SurfaceSnowPile pile, float left, float top, int splashDir, float strength)
    {
        float trimFrac = Math.Clamp(0.06f * strength, 0.03f, 0.12f);
        int spawnedClumps = 0;

        for (int i = 0; i < pile.Heights.Length; i++)
        {
            float h = pile.Heights[i];
            if (h < 1.2f) continue;

            // Keep a soft base frosting while gently trimming top snow on each splash
            float take = Math.Max(0f, (h - 2.0f) * trimFrac);
            pile.Heights[i] = Math.Max(0f, h - take);

            float px = left + i * pile.CellWidth;
            float py = top - h * 0.72f;

            if (spawnedClumps < 14 && Clumps.Count < 310 && _rng.NextDouble() < 0.18 * strength)
            {
                spawnedClumps++;
                float r = Math.Clamp(h * 0.24f + NextFloat(1.5f, 3.0f), 2.1f, 5.8f);
                Clumps.Add(new SnowClump
                {
                    X = px + NextFloat(-3f, 3f),
                    Y = py,
                    Vx = splashDir * NextFloat(90f, 240f) * Math.Clamp(strength, 0.6f, 1.4f) + NextFloat(-35f, 35f),
                    Vy = -NextFloat(35f, 135f),
                    RadiusX = r * NextFloat(0.85f, 1.3f),
                    RadiusY = r * NextFloat(0.70f, 1.05f),
                    Rotation = NextFloat(0f, MathF.PI * 2f),
                    RotSpeed = splashDir * NextFloat(3f, 8f),
                    IsIcicle = false,
                    Alpha = (byte)_rng.Next(220, 255)
                });
            }
            else if (Particles.Count < 620 && _rng.NextDouble() < 0.24 * strength)
            {
                Particles.Add(new PuffParticle
                {
                    X = px + NextFloat(-3f, 3f),
                    Y = py,
                    Vx = splashDir * NextFloat(70f, 195f) + NextFloat(-40f, 40f),
                    Vy = -NextFloat(25f, 110f),
                    Radius = NextFloat(1.6f, 3.4f),
                    Life = 0f,
                    MaxLife = NextFloat(0.45f, 0.95f),
                    Color = new SKColor(246, 251, 255, 225)
                });
            }
        }

        if (spawnedClumps >= 4)
            _sound.PlaySnowPoof(Settings.SoundEnabled);
    }

    private void ShedSurfaceSnow(
        SurfaceSnowPile pile,
        float intensity,
        float moveDx = 0f,
        float moveDy = 0f,
        float? originLeft = null,
        float? originTop = null,
        bool playSound = false)
    {
        float baseLeft = originLeft ?? pile.Left;
        float baseTop = originTop ?? pile.Top;
        float inertiaVx = Math.Clamp(-moveDx * 4.2f, -210f, 210f);
        float inertiaVy = Math.Clamp(-moveDy * 2.5f, -150f, 80f);
        float totalShed = 0f;

        pile.ShedShimmer = Math.Min(1f, pile.ShedShimmer + intensity * 0.85f);

        for (int i = 0; i < pile.Heights.Length; i++)
        {
            float h = pile.Heights[i];
            if (h <= 0.5f) continue;

            float shedFrac = (pile.IsDesktopIcon && intensity > 0.65f)
                ? 1.0f
                : Math.Clamp(intensity * (pile.IsDesktopIcon ? 0.92f : 0.78f), 0.28f, 1.0f);
            float shed = h * shedFrac;
            pile.Heights[i] = Math.Max(0f, h - shed);
            totalShed += shed;

            float px = baseLeft + i * pile.CellWidth;
            float py = baseTop - h * 0.45f;

            // 1. Spawn physical falling snow clumps (soft chunks that splash into ground snow on impact!)
            if (shed > 1.2f && Clumps.Count < 300 && _rng.NextDouble() < (pile.IsDesktopIcon ? 0.72 : 0.42))
            {
                float r = Math.Clamp(shed * 0.55f + NextFloat(1.4f, 3.0f), 2.4f, 7.8f);
                Clumps.Add(new SnowClump
                {
                    X = px + NextFloat(-2.5f, 2.5f),
                    Y = py + NextFloat(-2f, 2f),
                    Vx = inertiaVx * NextFloat(0.45f, 1.15f) + NextFloat(-55f, 55f) + Wind * 0.35f,
                    Vy = inertiaVy * 0.55f + NextFloat(-95f, 10f),
                    RadiusX = r * NextFloat(0.85f, 1.35f),
                    RadiusY = r * NextFloat(0.70f, 1.10f),
                    Rotation = NextFloat(0f, MathF.PI * 2f),
                    RotSpeed = NextFloat(-5.5f, 5.5f),
                    IsIcicle = false,
                    Alpha = (byte)_rng.Next(220, 255)
                });
            }

            // 2. Break off delicate crystal icicles if the ledge had thick snow!
            if (h > 10.5f && Clumps.Count < 305 && _rng.NextDouble() < 0.14)
            {
                Clumps.Add(new SnowClump
                {
                    X = px,
                    Y = baseTop + 4f,
                    Vx = inertiaVx * 0.35f + NextFloat(-28f, 28f),
                    Vy = NextFloat(10f, 55f),
                    RadiusX = NextFloat(1.4f, 2.2f),
                    RadiusY = NextFloat(4.5f, 9.0f),
                    Rotation = NextFloat(-0.25f, 0.25f),
                    RotSpeed = NextFloat(-3.5f, 3.5f),
                    IsIcicle = true,
                    Alpha = 215
                });
            }

            // 3. Soft cascading snow mist/powder cloud trailing behind the moved folder/window
            if (shed > 0.7f && Particles.Count < 620 && _rng.NextDouble() < 0.78)
            {
                Particles.Add(new PuffParticle
                {
                    X = px + NextFloat(-4f, 4f),
                    Y = py + NextFloat(-3f, 3f),
                    Vx = inertiaVx * NextFloat(0.25f, 0.75f) + NextFloat(-68f, 68f) + Wind * 0.45f,
                    Vy = inertiaVy * 0.35f + NextFloat(-75f, 15f),
                    Radius = NextFloat(1.6f, 4.0f),
                    Life = 0f,
                    MaxLife = NextFloat(0.55f, 1.25f),
                    Color = new SKColor(246, 251, 255, 225)
                });
            }
        }

        if (playSound && totalShed > 10f)
            _sound.PlaySnowPoof(Settings.SoundEnabled);
    }

    /// <summary>
    /// Returns true ONLY when the mouse is hovering an interactive toy (snowman, snowball, tree, cable car),
    /// actively dragging, or holding Alt over snow to scoop a snowball. Keeps desktop 100% click-through everywhere else!
    /// </summary>
    public bool NeedsMouseCapture(float x, float y, bool altDown)
    {
        if (!Settings.MasterVisible)
            return false;

        if (_dragSnowman != null || _dragSnowball != null || _dragTree)
            return true;

        if (Settings.ShowSnowmen)
        {
            for (int i = Snowballs.Count - 1; i >= 0; i--)
            {
                var b = Snowballs[i];
                float dx = x - b.X;
                float dy = y - b.Y;
                if (dx * dx + dy * dy <= (b.Radius + 8f) * (b.Radius + 8f))
                    return true;
            }

            for (int i = Snowmen.Count - 1; i >= 0; i--)
            {
                if (Snowmen[i].HitTest(x, y))
                    return true;
            }
        }

        if (Settings.ShowChristmasTree && Tree.HitTest(x, y))
            return true;

        if (Settings.ShowCableCar)
        {
            foreach (var cab in CableCar.Cabins)
                if (cab.HitTest(x, y)) return true;
        }

        if (Settings.ShowSnowmen && (Settings.SnowballRollMode || altDown))
        {
            float snowH = SampleGroundSnow(x);
            if (y >= GroundY - Math.Max(22f, snowH + 14f) && y <= GroundY + 4f)
                return true;
        }

        return false;
    }

    /// <summary>
    /// Called every frame with current cursor coordinates & LButton state (even while click-through!)
    /// for passive snow sweeping, plus LIVE snow shedding while dragging a Windows desktop folder icon!
    /// </summary>
    public void UpdateCursorPassive(float x, float y, float dt, bool leftButtonDown)
    {
        if (!_hasPrevCursor)
        {
            _prevCursorX = x;
            _prevCursorY = y;
            _prevLeftDown = leftButtonDown;
            _hasPrevCursor = true;
            return;
        }

        float dx = x - _prevCursorX;
        float dy = y - _prevCursorY;
        float dist = MathF.Sqrt(dx * dx + dy * dy);
        float speed = dt > 0.0001f ? dist / dt : 0f;

        // Detect starting a drag on a real Windows desktop folder icon!
        if (leftButtonDown && !_prevLeftDown && _dragSnowman == null && _dragSnowball == null && !_dragTree)
        {
            _draggingIconId = null;
            _iconDragShedCarry = 0f;
            foreach (var pile in Surfaces.Values)
            {
                if (!pile.IsDesktopIcon) continue;
                if (x >= pile.Left - 10f && x <= pile.Right + 10f && y >= pile.Top - 16f && y <= pile.Bottom + 16f)
                {
                    _draggingIconId = pile.Id;
                    break;
                }
            }
        }
        else if (!leftButtonDown && _prevLeftDown)
        {
            // Icon released -> shed any remaining snow dramatically!
            if (_draggingIconId != null && Surfaces.TryGetValue(_draggingIconId, out var releasedPile))
            {
                ShedSurfaceSnow(releasedPile, 0.95f, dx, dy, x - releasedPile.Width * 0.5f, y - 24f, playSound: true);
            }
            _draggingIconId = null;
        }

        // While actively dragging a desktop folder icon, cascade realistic snow chunks & mist behind the cursor!
        if (leftButtonDown && _draggingIconId != null && dist > 1.8f && Surfaces.TryGetValue(_draggingIconId, out var draggedPile))
        {
            _iconDragShedCarry += dist;
            if (_iconDragShedCarry > 12f)
            {
                _iconDragShedCarry = 0f;
                // Gradually empty the icon's snow cap and drop clumps right from the moving icon!
                ShedSurfaceSnow(draggedPile, 0.36f, dx * 2.2f, dy * 2.2f, x - draggedPile.Width * 0.5f, y - 22f, playSound: false);

                // Extra live powder trail right off the dragged folder
                for (int k = 0; k < 4 && Clumps.Count < 305; k++)
                {
                    Clumps.Add(new SnowClump
                    {
                        X = x + NextFloat(-22f, 22f),
                        Y = y - NextFloat(12f, 30f),
                        Vx = -dx * NextFloat(2f, 5f) + NextFloat(-45f, 45f) + Wind * 0.25f,
                        Vy = -dy * 1.5f + NextFloat(-45f, 15f),
                        RadiusX = NextFloat(2.2f, 5.2f),
                        RadiusY = NextFloat(1.8f, 4.0f),
                        Rotation = NextFloat(0f, MathF.PI * 2f),
                        RotSpeed = NextFloat(-6f, 6f),
                        IsIcicle = false,
                        Alpha = (byte)_rng.Next(210, 250)
                    });
                }
            }
        }

        _prevCursorX = x;
        _prevCursorY = y;
        _prevLeftDown = leftButtonDown;

        if (speed < 110f) return;

        float sweepVx = Math.Clamp(dx / Math.Max(dt, 0.008f), -520f, 520f);
        float sweepVy = Math.Clamp(dy / Math.Max(dt, 0.008f), -420f, 220f);

        // 1. Sweep ground snow pile
        if (y >= GroundY - 90f && y <= GroundY + 12f)
        {
            int centerCell = (int)(x / GroundCellWidth);
            int radiusCells = 8;
            for (int c = centerCell - radiusCells; c <= centerCell + radiusCells; c++)
            {
                if (c < 0 || c >= GroundCells) continue;
                float h = GroundSnow[c];
                if (h <= 0.8f) continue;

                float cellTop = GroundY - h;
                if (y < cellTop - 16f) continue;

                float falloff = 1f - Math.Abs(c - centerCell) / (float)(radiusCells + 1);
                float remove = Math.Min(h, falloff * Math.Min(speed * 0.012f, 5.5f));
                GroundSnow[c] = Math.Max(0f, h - remove);

                // Push some snow sideways along cursor movement
                int pushCell = c + (dx >= 0 ? 3 : -3);
                if (pushCell >= 0 && pushCell < GroundCells)
                    GroundSnow[pushCell] = Math.Min(82f, GroundSnow[pushCell] + remove * 0.35f);

                if (remove > 0.9f && Particles.Count < 480 && _rng.NextDouble() < 0.45)
                {
                    Particles.Add(new PuffParticle
                    {
                        X = c * GroundCellWidth,
                        Y = cellTop + NextFloat(-2f, 4f),
                        Vx = sweepVx * 0.38f + NextFloat(-45f, 45f),
                        Vy = Math.Min(-45f, sweepVy * 0.25f - NextFloat(30f, 110f)),
                        Radius = NextFloat(2.0f, 4.2f),
                        Life = 0f,
                        MaxLife = NextFloat(0.45f, 0.95f),
                        Color = new SKColor(245, 250, 255, 235)
                    });
                }
            }
        }

        // 2. Sweep snow off desktop icons & window ledges (skip window ledges while LBUTTON is held so dragging a titlebar doesn't erase its snow!)
        foreach (var pile in Surfaces.Values)
        {
            if (pile.IsOccluded) continue;
            if (!pile.IsDesktopIcon && leftButtonDown) continue;
            if (x < pile.Left - 14f || x > pile.Right + 14f || Math.Abs(y - pile.Top) > 22f)
                continue;

            int idx = (int)((x - pile.Left) / pile.CellWidth);
            for (int k = idx - 3; k <= idx + 3; k++)
            {
                if (k < 0 || k >= pile.Heights.Length) continue;
                float h = pile.Heights[k];
                if (h <= 0.5f) continue;
                float take = Math.Min(h, 3.8f);
                pile.Heights[k] -= take;
                if (Particles.Count < 480 && _rng.NextDouble() < 0.55)
                {
                    Particles.Add(new PuffParticle
                    {
                        X = pile.Left + k * pile.CellWidth,
                        Y = pile.Top - h * 0.5f,
                        Vx = sweepVx * 0.42f + NextFloat(-40f, 40f),
                        Vy = NextFloat(-95f, -20f),
                        Radius = NextFloat(1.8f, 3.6f),
                        Life = 0f,
                        MaxLife = NextFloat(0.4f, 0.85f),
                        Color = new SKColor(246, 251, 255, 230)
                    });
                }
            }
        }

        // 3. Shake snow off Christmas tree branches if cursor sweeps through it
        if (Settings.ShowChristmasTree && Tree.SnowCap > 0.05f && Tree.HitTest(x, y) && speed > 320f)
        {
            Tree.SnowCap = Math.Max(0f, Tree.SnowCap - 0.05f);
            SpawnPuff(x, y, 4, 90f);
        }

        // 4. Gently disturb nearby snowflakes with cursor breeze
        float breezeRadiusSq = 68f * 68f;
        for (int i = 0; i < Flakes.Count; i++)
        {
            var f = Flakes[i];
            float fdx = f.X - x;
            float fdy = f.Y - y;
            if (fdx * fdx + fdy * fdy < breezeRadiusSq)
            {
                f.Vx += sweepVx * 0.08f;
                f.Vy += sweepVy * 0.05f;
                Flakes[i] = f;
            }
        }
    }

    public void OnPointerDown(float x, float y, bool isRightButton, bool isDoubleClick, bool altDown)
    {
        _pointerDownX = x;
        _pointerDownY = y;
        _pointerMovedEnoughForDrag = false;

        // 1. Snowmen & Snowballs interaction (only when enabled)
        if (Settings.ShowSnowmen)
        {
            for (int i = Snowmen.Count - 1; i >= 0; i--)
            {
                var sm = Snowmen[i];
                if (!sm.HitTest(x, y)) continue;

                if (isRightButton || isDoubleClick)
                {
                    CycleSnowmanHat(sm);
                    return;
                }

                _dragSnowman = sm;
                sm.IsDragging = true;
                sm.WindUpProgress = 0f;
                sm.DragShakeAccumulator = 0f;
                _dragOffsetX = sm.X - x;
                _dragOffsetY = sm.GroundY - y;
                return;
            }

            // 2. Snowballs interaction
            for (int i = Snowballs.Count - 1; i >= 0; i--)
            {
                var b = Snowballs[i];
                float dx = x - b.X;
                float dy = y - b.Y;
                if (dx * dx + dy * dy <= (b.Radius + 8f) * (b.Radius + 8f))
                {
                    if (isRightButton)
                    {
                        SpawnPuff(b.X, b.Y, 12, 110f);
                        Snowballs.RemoveAt(i);
                        _sound.PlaySnowPoof(Settings.SoundEnabled);
                        return;
                    }
                    _dragSnowball = b;
                    b.IsDragging = true;
                    b.LastRollX = x;
                    _dragOffsetX = b.X - x;
                    _dragOffsetY = b.Y - y;
                    return;
                }
            }
        }

        // 3. Cable car cabin click -> swing & drop roof snow!
        if (Settings.ShowCableCar)
        {
            foreach (var cab in CableCar.Cabins)
            {
                if (cab.HitTest(x, y))
                {
                    cab.SwingVel += (cab.Direction > 0 ? 1.8f : -1.8f);
                    if (cab.RoofSnow > 0.08f)
                    {
                        SpawnPuff(cab.ScreenX, cab.ScreenY + 4f, 12, 95f);
                        cab.RoofSnow = 0f;
                    }
                    _sound.PlayChime(Settings.SoundEnabled);
                    return;
                }
            }
        }

        // 4. Christmas Tree click/drag
        if (Settings.ShowChristmasTree && Tree.HitTest(x, y))
        {
            if (isRightButton)
            {
                CycleTreeLights();
                return;
            }
            _dragTree = true;
            Tree.IsDragging = true;
            _dragOffsetX = Tree.X - x;
            _dragOffsetY = Tree.GroundY - y;
            return;
        }

        // 5. Scoop a brand-new snowball directly from ground snow (Alt+drag or SnowballRollMode)
        if (Settings.ShowSnowmen && !isRightButton && (altDown || Settings.SnowballRollMode))
        {
            float h = SampleGroundSnow(x);
            if (y >= GroundY - Math.Max(26f, h + 14f))
            {
                var b = SpawnSnowballAt(x, GroundY - 14f, 13f);
                _dragSnowball = b;
                b.IsDragging = true;
                b.LastRollX = x;
                _dragOffsetX = 0f;
                _dragOffsetY = 0f;
            }
        }
    }

    public void OnPointerMove(float x, float y)
    {
        if (Hypot(x - _pointerDownX, y - _pointerDownY) > 6f)
            _pointerMovedEnoughForDrag = true;

        if (_dragSnowman != null)
        {
            float prevX = _dragSnowman.X;
            _dragSnowman.X = Math.Clamp(x + _dragOffsetX, 30f, Width - 30f);
            _dragSnowman.GroundY = Math.Clamp(y + _dragOffsetY, 90f, GroundY);
            float moveX = _dragSnowman.X - prevX;
            _dragSnowman.WobbleVel += Math.Clamp(moveX * 0.035f, -0.5f, 0.5f);
            _dragSnowman.DragShakeAccumulator += Math.Abs(moveX);
            if (_dragSnowman.DragShakeAccumulator > 220f)
            {
                _dragSnowman.DragShakeAccumulator = 0f;
                PopSnowmanHat(_dragSnowman);
                _dragSnowman.Mood = SnowmanMood.Surprised;
                _dragSnowman.MoodTimer = 1.6f;
            }
        }
        else if (_dragSnowball != null)
        {
            float nx = Math.Clamp(x + _dragOffsetX, 18f, Width - 18f);
            float ny = Math.Clamp(y + _dragOffsetY, 20f, GroundY - _dragSnowball.Radius);
            float rollDx = nx - _dragSnowball.X;
            _dragSnowball.X = nx;
            _dragSnowball.Y = ny;
            _dragSnowball.Rotation += rollDx * 0.05f;

            // Rolling on ground snow grows the snowball!
            if (ny >= GroundY - _dragSnowball.Radius - 22f && Math.Abs(rollDx) > 0.5f)
            {
                int cell = Math.Clamp((int)(nx / GroundCellWidth), 0, GroundCells - 1);
                if (GroundSnow[cell] > 1.2f && _dragSnowball.Radius < 30f)
                {
                    float scoop = Math.Min(GroundSnow[cell], Math.Abs(rollDx) * 0.06f);
                    GroundSnow[cell] -= scoop;
                    _dragSnowball.Radius = Math.Min(30f, _dragSnowball.Radius + scoop * 0.14f);
                }
            }
        }
        else if (_dragTree)
        {
            Tree.X = Math.Clamp(x + _dragOffsetX, 75f, Width - 75f);
        }
    }

    public void OnPointerUp(float x, float y)
    {
        if (_dragSnowman != null)
        {
            var sm = _dragSnowman;
            sm.IsDragging = false;
            sm.Vy = 0f;
            _dragSnowman = null;

            // Gentle tap without drag also gives a friendly little jump!
            if (!_pointerMovedEnoughForDrag)
            {
                sm.Vy = -190f;
                sm.SquashX = 0.86f;
                sm.SquashY = 1.18f;
                _sound.PlaySnowPoof(Settings.SoundEnabled);
            }
        }
        else if (_dragSnowball != null)
        {
            var b = _dragSnowball;
            b.IsDragging = false;
            _dragSnowball = null;

            TryMergeSnowball(b);
        }
        else if (_dragTree)
        {
            Tree.IsDragging = false;
            _dragTree = null != _dragSnowman; // false
            _dragTree = false;
            if (!_pointerMovedEnoughForDrag)
            {
                CycleTreeLights();
            }
        }
    }

    private void CycleSnowmanHat(Snowman sm)
    {
        sm.Hat = (SnowmanHat)(((int)sm.Hat + 1) % 6);
        PopSnowmanHat(sm);
        SpawnPuff(sm.X, sm.HeadCenterY - sm.HeadRadius, 10, 95f, includeSparkles: true);
        _sound.PlayHatPop(Settings.SoundEnabled);
    }

    private void PopSnowmanHat(Snowman sm)
    {
        sm.HatPopY = -2f;
        sm.HatPopVy = -185f;
        sm.HatPopSpin = NextFloat(-7f, 7f);
    }

    public void CycleTreeLights()
    {
        Tree.LightMode = (TreeLightMode)(((int)Tree.LightMode + 1) % 4);
        SpawnPuff(Tree.X, Tree.GroundY - Tree.Height * 0.65f, 14, 110f, includeSparkles: true);
        _sound.PlayChime(Settings.SoundEnabled);
    }

    private void TryMergeSnowball(Snowball dropped)
    {
        // 1. Check if dropped onto another snowball -> create 2-tier Snowman!
        for (int i = 0; i < Snowballs.Count; i++)
        {
            var other = Snowballs[i];
            if (other.Id == dropped.Id) continue;

            float dist = Hypot(dropped.X - other.X, dropped.Y - other.Y);
            if (dist <= (dropped.Radius + other.Radius) * 1.25f)
            {
                float avgR = (dropped.Radius + other.Radius) * 0.5f;
                float scale = Math.Clamp(avgR / 18f, 0.72f, 1.26f);
                float spawnX = (dropped.X + other.X) * 0.5f;

                Snowballs.Remove(dropped);
                Snowballs.Remove(other);

                var sm = SpawnSnowman(spawnX, threeTier: false, scale: scale);
                _sound.PlaySnowmanBuilt(Settings.SoundEnabled);
                ShowToast("Yeni kardan adam oluşturuldu! (3. kar topuyla büyütebilir, sağ tıkla şapka değiştirebilirsin)", 3.2f);
                return;
            }
        }

        // 2. Check if dropped onto an existing 2-tier Snowman -> upgrade to 3-tier Giant/Classic Snowman!
        foreach (var sm in Snowmen)
        {
            if (sm.HitTest(dropped.X, dropped.Y))
            {
                if (!sm.ThreeTier)
                {
                    sm.ThreeTier = true;
                    sm.Scale = Math.Min(1.28f, sm.Scale + 0.14f);
                }
                else
                {
                    sm.Scale = Math.Min(1.32f, sm.Scale + 0.08f);
                }
                sm.SquashX = 1.26f;
                sm.SquashY = 0.76f;
                Snowballs.Remove(dropped);
                SpawnPuff(sm.X, sm.MidCenterY, 20, 140f, includeSparkles: true);
                _sound.PlaySnowmanBuilt(Settings.SoundEnabled);
                return;
            }
        }
    }

    public void Step(float dt)
    {
        dt = Math.Clamp(dt, 0.001f, 0.045f);
        Time += dt;

        if (ToastTimer > 0f)
        {
            ToastTimer -= dt;
            if (ToastTimer <= 0f) ToastMessage = null;
        }

        if (HighMotionTimer > 0f)
            HighMotionTimer = Math.Max(0f, HighMotionTimer - dt);
        if (Clumps.Count > 0)
            HighMotionTimer = Math.Max(HighMotionTimer, 0.25f);

        if (BurstTimer > 0f)
            BurstTimer = Math.Max(0f, BurstTimer - dt);

        // Smooth organic wind + gusts
        float gust = BurstTimer > 0f ? 95f : 0f;
        Wind = MathF.Sin(Time * 0.37f) * 26f + MathF.Sin(Time * 0.89f) * 14f + gust * (0.65f + 0.35f * MathF.Sin(Time * 2.1f));

        UpdateSnowflakes(dt);
        // Smooth visual snow heightmap interpolation (silky rising/falling snow pillows at any Hz!)
        SmoothVisualSnowHeights(dt);

        // Run heightmap relaxation at fixed 60 Hz even on a 300 Hz display (saves CPU with identical visual smoothness)
        _relaxAccum += dt;
        if (_relaxAccum >= 1f / 60f)
        {
            float rdt = Math.Min(_relaxAccum, 0.05f);
            _relaxAccum = 0f;
            RelaxGroundSnow(rdt);
            RelaxSurfaceSnow(rdt);
        }
        UpdateSnowClumps(dt);
        if (Settings.ShowSnowmen)
        {
            UpdateSnowballs(dt);
            UpdateSnowmen(dt);
            UpdateThrownSnowballs(dt);
        }
        UpdateSnowplow(dt);
        UpdateTree(dt);
        UpdateCableCar(dt);
        UpdateParticles(dt);
    }

    private void UpdateSnowflakes(float dt)
    {
        int targetCount = Settings.Intensity switch
        {
            SnowIntensity.Off => 0,
            SnowIntensity.Light => 130,
            SnowIntensity.Normal => 310,
            SnowIntensity.Blizzard => 640,
            _ => 300
        };
        if (BurstTimer > 0f)
            targetCount = Math.Max(targetCount, 720);

        // Gradually spawn or trim flakes
        int spawnBudget = BurstTimer > 0f ? 22 : 7;
        while (Flakes.Count < targetCount && spawnBudget-- > 0)
            Flakes.Add(SpawnFlake(randomY: false));

        bool allowTrim = Flakes.Count > targetCount;

        for (int i = Flakes.Count - 1; i >= 0; i--)
        {
            var f = Flakes[i];
            float sway = MathF.Sin(Time * f.SwayFreq + f.Phase) * f.SwayAmp;
            float layerWindScale = f.Layer == 0 ? 0.55f : (f.Layer == 1 ? 0.85f : 1.15f);

            f.Vx += ((Wind * layerWindScale + sway) - f.Vx) * Math.Min(1f, dt * 2.4f);
            f.X += f.Vx * dt;
            f.Y += f.Vy * dt;
            f.Rotation += f.RotSpeed * dt;

            // Wrap horizontally
            if (f.X < -24f) f.X += Width + 48f;
            else if (f.X > Width + 24f) f.X -= Width + 48f;

            bool landed = false;

            // 1. Check landing on desktop icons & window ledges (including top-row desktop icons!)
            if (Settings.SurfaceAccumulation && f.Y > -4f && f.Y < GroundY - 24f)
            {
                foreach (var pile in Surfaces.Values)
                {
                    if (pile.IsOccluded) continue;
                    if (f.X < pile.Left || f.X > pile.Right) continue;
                    int idx = Math.Clamp((int)((f.X - pile.Left) / pile.CellWidth), 0, pile.Heights.Length - 1);
                    float surfY = pile.Top - pile.Heights[idx];
                    if (f.Y >= surfY - 2.5f && f.Y <= pile.Top + 7f)
                    {
                        double stickChance = pile.IsDesktopIcon ? 0.72 : 0.52;
                        if (pile.Heights[idx] < pile.MaxSnow && _rng.NextDouble() < stickChance)
                        {
                            float add = f.Radius * (BurstTimer > 0f ? 0.95f : 0.68f);
                            pile.Heights[idx] = Math.Min(pile.MaxSnow, pile.Heights[idx] + add);
                            if (idx > 0) pile.Heights[idx - 1] = Math.Min(pile.MaxSnow, pile.Heights[idx - 1] + add * 0.55f);
                            if (idx + 1 < pile.Heights.Length) pile.Heights[idx + 1] = Math.Min(pile.MaxSnow, pile.Heights[idx + 1] + add * 0.55f);
                            landed = true;
                        }
                        break;
                    }
                }
            }

            // 2. Check landing on Christmas Tree branches
            if (!landed && Settings.ShowChristmasTree && Tree.SnowCap < 1f && Tree.HitTest(f.X, f.Y) && _rng.NextDouble() < 0.08)
            {
                Tree.SnowCap = Math.Min(1f, Tree.SnowCap + 0.004f);
                landed = true;
            }

            // 3. Check landing on Cable Car roofs
            if (!landed && Settings.ShowCableCar)
            {
                foreach (var cab in CableCar.Cabins)
                {
                    if (cab.RoofSnow < 1f && Math.Abs(f.X - cab.ScreenX) < 20f && Math.Abs(f.Y - (cab.ScreenY + 4f)) < 8f)
                    {
                        cab.RoofSnow = Math.Min(1f, cab.RoofSnow + 0.015f);
                        landed = true;
                        break;
                    }
                }
            }

            // 4. Check landing on ground snow heightmap
            if (!landed)
            {
                int cell = Math.Clamp((int)(f.X / GroundCellWidth), 0, GroundCells - 1);
                float groundSurfaceY = GroundY - GroundSnow[cell];
                if (f.Y >= groundSurfaceY)
                {
                    if (Settings.SurfaceAccumulation)
                    {
                        float add = f.Radius * (BurstTimer > 0f ? 0.78f : 0.48f);
                        AddGroundSnow(cell, add);
                    }
                    landed = true;
                }
            }

            if (landed || f.Y > Height + 16f)
            {
                if (allowTrim)
                {
                    Flakes.RemoveAt(i);
                    allowTrim = Flakes.Count > targetCount;
                }
                else
                {
                    Flakes[i] = SpawnFlake(randomY: false);
                }
            }
            else
            {
                Flakes[i] = f;
            }
        }
    }

    private Snowflake SpawnFlake(bool randomY)
    {
        double roll = _rng.NextDouble();
        int layer = roll < 0.38 ? 0 : (roll < 0.80 ? 1 : 2);
        float radius = layer switch
        {
            0 => NextFloat(1.3f, 2.2f),
            1 => NextFloat(2.3f, 3.8f),
            _ => NextFloat(4.0f, 5.8f)
        };
        float speedY = layer switch
        {
            0 => NextFloat(28f, 48f),
            1 => NextFloat(52f, 86f),
            _ => NextFloat(88f, 132f)
        };
        if (BurstTimer > 0f) speedY *= 1.45f;

        return new Snowflake
        {
            X = NextFloat(-20f, Width + 20f),
            Y = randomY ? NextFloat(0f, GroundY - 12f) : NextFloat(-45f, -4f),
            Vx = Wind * 0.5f,
            Vy = speedY,
            Radius = radius,
            Phase = NextFloat(0f, MathF.PI * 2f),
            SwayAmp = NextFloat(12f, 36f),
            SwayFreq = NextFloat(0.9f, 2.2f),
            Rotation = NextFloat(0f, MathF.PI * 2f),
            RotSpeed = NextFloat(-1.4f, 1.4f),
            Layer = layer,
            Alpha = layer == 0 ? (byte)_rng.Next(110, 165) : (layer == 1 ? (byte)_rng.Next(185, 235) : (byte)_rng.Next(225, 255))
        };
    }

    private void AddGroundSnow(int center, float amount)
    {
        const float maxH = 98f;
        // Slight wind-biased Gaussian spread so snow builds realistic organic drifts
        int windShift = Wind > 22f ? 1 : (Wind < -22f ? -1 : 0);
        for (int offset = -3; offset <= 3; offset++)
        {
            int idx = center + offset + windShift;
            if (idx < 0 || idx >= GroundCells) continue;
            float dist = Math.Abs(offset);
            float weight = dist switch
            {
                0 => 0.48f,
                1 => 0.32f,
                2 => 0.16f,
                _ => 0.06f
            };
            GroundSnow[idx] = Math.Min(maxH, GroundSnow[idx] + amount * weight);
        }
    }

    private void SmoothVisualSnowHeights(float dt)
    {
        float alpha = 1f - MathF.Exp(-dt * 16f);
        for (int i = 0; i < GroundCells; i++)
            GroundSnowDisplay[i] += (GroundSnow[i] - GroundSnowDisplay[i]) * alpha;

        foreach (var pile in Surfaces.Values)
        {
            var h = pile.Heights;
            var d = pile.DisplayHeights;
            int len = Math.Min(h.Length, d.Length);
            for (int i = 0; i < len; i++)
                d[i] += (h[i] - d[i]) * alpha;
        }
    }

    private void RelaxGroundSnow(float dt)
    {
        // Smooth angle-of-repose relaxation so snow settles into soft natural pillows instead of sharp spikes
        float rate = Math.Min(0.32f, dt * 10f);
        for (int pass = 0; pass < 2; pass++)
        {
            for (int i = 1; i < GroundCells - 1; i++)
            {
                float diffL = GroundSnow[i] - GroundSnow[i - 1];
                if (diffL > 1.25f)
                {
                    float move = (diffL - 1.25f) * rate;
                    GroundSnow[i] -= move;
                    GroundSnow[i - 1] += move;
                }
                float diffR = GroundSnow[i] - GroundSnow[i + 1];
                if (diffR > 1.25f)
                {
                    float move = (diffR - 1.25f) * rate;
                    GroundSnow[i] -= move;
                    GroundSnow[i + 1] += move;
                }
            }
        }
    }

    private void RelaxSurfaceSnow(float dt)
    {
        float rate = Math.Min(0.26f, dt * 8f);
        foreach (var pile in Surfaces.Values)
        {
            if (pile.ShedShimmer > 0f)
                pile.ShedShimmer = Math.Max(0f, pile.ShedShimmer - dt * 2.5f);

            var h = pile.Heights;
            for (int i = 1; i < h.Length - 1; i++)
            {
                float avg = (h[i - 1] + h[i + 1]) * 0.5f;
                if (h[i] - avg > 1.4f)
                {
                    float move = (h[i] - avg - 1.4f) * rate;
                    h[i] -= move;
                    h[i - 1] += move * 0.5f;
                    h[i + 1] += move * 0.5f;
                }
            }
            // Natural pillow taper at the very ends of a folder/window
            if (h.Length >= 3)
            {
                h[0] = Math.Min(h[0], h[1] * 0.55f);
                h[^1] = Math.Min(h[^1], h[^2] * 0.55f);
            }
        }
    }

    private void UpdateSnowClumps(float dt)
    {
        for (int i = Clumps.Count - 1; i >= 0; i--)
        {
            var c = Clumps[i];
            c.Age += dt;
            c.Vy += (c.IsIcicle ? 780f : 560f) * dt;
            c.Vx += Wind * (c.IsIcicle ? 0.08f : 0.25f) * dt;
            c.Vx *= MathF.Pow(0.985f, dt * 60f);
            c.X += c.Vx * dt;
            c.Y += c.Vy * dt;
            c.Rotation += c.RotSpeed * dt;

            bool impacted = false;

            // Check landing on another lower window/icon ledge after brief fall
            if (Settings.SurfaceAccumulation && c.Age > 0.16f && c.Vy > 0f)
            {
                foreach (var pile in Surfaces.Values)
                {
                    if (pile.IsOccluded) continue;
                    if (c.X < pile.Left || c.X > pile.Right) continue;
                    int idx = Math.Clamp((int)((c.X - pile.Left) / pile.CellWidth), 0, pile.Heights.Length - 1);
                    float surfY = pile.Top - pile.Heights[idx];
                    if (c.Y >= surfY - 2f && c.Y <= pile.Top + 6f)
                    {
                        if (!c.IsIcicle)
                            pile.Heights[idx] = Math.Min(pile.MaxSnow, pile.Heights[idx] + c.RadiusX * 0.55f);
                        SpawnPuff(c.X, surfY, c.IsIcicle ? 5 : 4, 70f, includeSparkles: c.IsIcicle);
                        impacted = true;
                        break;
                    }
                }
            }

            // Check landing on ground snow -> splash into powder & genuinely add to ground snow drift!
            if (!impacted)
            {
                float floorY = GroundY - SampleGroundSnow(c.X);
                if (c.Y >= floorY || c.Y > Height + 20f || c.Age > 4.0f)
                {
                    if (c.Y >= floorY && c.X >= 0f && c.X <= Width)
                    {
                        if (Settings.SurfaceAccumulation && !c.IsIcicle)
                        {
                            int cell = Math.Clamp((int)(c.X / GroundCellWidth), 0, GroundCells - 1);
                            AddGroundSnow(cell, c.RadiusX * 0.95f);
                        }
                        SpawnPuff(c.X, floorY, c.IsIcicle ? 6 : 5, 85f, includeSparkles: c.IsIcicle);
                    }
                    impacted = true;
                }
            }

            if (impacted) Clumps.RemoveAt(i);
            else Clumps[i] = c;
        }
    }

    public float SampleGroundSnow(float x)
    {
        if (GroundCells == 0) return 0f;
        int idx = Math.Clamp((int)(x / GroundCellWidth), 0, GroundCells - 1);
        return GroundSnow[idx];
    }

    private void UpdateSnowballs(float dt)
    {
        foreach (var b in Snowballs)
        {
            if (b.IsDragging) continue;

            b.Vy += Gravity * dt;
            b.X += b.Vx * dt;
            b.Y += b.Vy * dt;
            b.Vx *= MathF.Pow(0.92f, dt * 60f);
            b.Rotation += b.Vx * dt * 0.04f;

            float snowH = SampleGroundSnow(b.X);
            float floorY = GroundY - b.Radius - snowH * 0.35f;
            if (b.Y >= floorY)
            {
                b.Y = floorY;
                if (Math.Abs(b.Vy) > 70f)
                {
                    b.Vy = -b.Vy * 0.25f;
                    SpawnPuff(b.X, GroundY - snowH * 0.4f, 5, 65f);
                }
                else
                {
                    b.Vy = 0f;
                }
            }

            if (b.X < b.Radius) { b.X = b.Radius; b.Vx = Math.Abs(b.Vx) * 0.5f; }
            if (b.X > Width - b.Radius) { b.X = Width - b.Radius; b.Vx = -Math.Abs(b.Vx) * 0.5f; }
        }
    }

    private void UpdateSnowmen(float dt)
    {
        for (int i = 0; i < Snowmen.Count; i++)
        {
            var sm = Snowmen[i];
            sm.BreathPhase += dt * 2.2f;

            // Spring back squash & wobble organically
            sm.SquashX += (1f - sm.SquashX) * Math.Min(1f, dt * 9f);
            sm.SquashY += (1f - sm.SquashY) * Math.Min(1f, dt * 9f);
            sm.WobbleVel += (-sm.WobbleAngle * 42f - sm.WobbleVel * 6.5f) * dt;
            sm.WobbleAngle += sm.WobbleVel * dt;

            // Hat pop physics
            if (sm.HatPopY < 0f || sm.HatPopVy < 0f)
            {
                sm.HatPopVy += 680f * dt;
                sm.HatPopY += sm.HatPopVy * dt;
                sm.HatPopAngle += sm.HatPopSpin * dt;
                if (sm.HatPopY >= 0f)
                {
                    sm.HatPopY = 0f;
                    sm.HatPopVy = 0f;
                    sm.HatPopAngle = 0f;
                    sm.HatPopSpin = 0f;
                }
            }

            if (sm.MoodTimer > 0f)
            {
                sm.MoodTimer -= dt;
                if (sm.MoodTimer <= 0f)
                    sm.Mood = SnowmanMood.Happy;
            }

            if (sm.IsDragging) continue;

            // Gravity & horizontal hop velocity
            sm.Vy += Gravity * dt;
            sm.X += sm.Vx * dt;
            sm.GroundY += sm.Vy * dt;
            sm.Vx *= MathF.Pow(0.90f, dt * 60f);

            float groundFloor = GroundY - SampleGroundSnow(sm.X) * 0.25f;
            if (sm.GroundY >= groundFloor)
            {
                if (sm.Vy > 130f)
                {
                    sm.SquashX = 1.22f;
                    sm.SquashY = 0.80f;
                    SpawnPuff(sm.X, groundFloor, 7, 75f);
                }
                sm.GroundY = groundFloor;
                sm.Vy = 0f;
            }

            sm.X = Math.Clamp(sm.X, 42f, Width - 42f);

            // Snowball War AI (when 2+ snowmen exist)
            if (Settings.SnowballWarEnabled && Snowmen.Count >= 2 && sm.Vy == 0f)
            {
                if (sm.WindUpProgress > 0f)
                {
                    sm.WindUpProgress += dt * 1.95f;
                    sm.Mood = SnowmanMood.Aiming;
                    if (sm.WindUpProgress >= 1f)
                    {
                        sm.WindUpProgress = 0f;
                        FireSnowballAtTarget(sm);
                        sm.ActionCooldown = NextFloat(1.9f, 3.8f);
                        sm.Mood = SnowmanMood.Happy;
                    }
                }
                else
                {
                    sm.ActionCooldown -= dt;
                    if (sm.ActionCooldown <= 0f)
                    {
                        var target = PickOpponent(sm);
                        if (target != null)
                        {
                            float dist = Math.Abs(target.X - sm.X);
                            sm.Facing = target.X >= sm.X ? 1 : -1;

                            // Occasionally hop to adjust distance/cover
                            if (dist < 130f || dist > Width * 0.72f || _rng.NextDouble() < 0.26)
                            {
                                float dir = dist < 130f ? -sm.Facing : (dist > Width * 0.72f ? sm.Facing : (_rng.Next(2) == 0 ? 1 : -1));
                                sm.Vx = dir * NextFloat(110f, 185f);
                                sm.Vy = -NextFloat(165f, 225f);
                                sm.SquashX = 0.86f;
                                sm.SquashY = 1.18f;
                                sm.ActionCooldown = NextFloat(0.9f, 1.8f);
                            }
                            else
                            {
                                sm.TargetSnowmanId = target.Id;
                                sm.WindUpProgress = 0.01f;
                            }
                        }
                        else
                        {
                            sm.ActionCooldown = 2.0f;
                        }
                    }
                }
            }
        }
    }

    private Snowman? PickOpponent(Snowman self)
    {
        Snowman? best = null;
        float bestScore = float.MaxValue;
        foreach (var other in Snowmen)
        {
            if (other.Id == self.Id || other.IsDragging) continue;
            float dist = Math.Abs(other.X - self.X) + NextFloat(0f, 240f);
            if (dist < bestScore)
            {
                bestScore = dist;
                best = other;
            }
        }
        return best;
    }

    private void FireSnowballAtTarget(Snowman shooter)
    {
        Snowman? target = null;
        foreach (var s in Snowmen)
            if (s.Id == shooter.TargetSnowmanId) { target = s; break; }
        if (target == null) return;

        float startX = shooter.X + shooter.Facing * shooter.MidRadius * 1.25f;
        float startY = shooter.MidCenterY - 4f * shooter.Scale;

        float targetX = target.X + NextFloat(-22f, 22f);
        float targetY = target.HeadCenterY + NextFloat(-6f, 22f);

        float dx = targetX - startX;
        float dy = targetY - startY;
        float flightTime = Math.Clamp(Math.Abs(dx) / 480f, 0.45f, 1.35f);

        // Ballistic velocity accounting for gravity
        float vx = dx / flightTime;
        float vy = (dy - 0.5f * Gravity * flightTime * flightTime) / flightTime;

        ThrownSnowballs.Add(new ThrownSnowball
        {
            OwnerId = shooter.Id,
            X = startX,
            Y = startY,
            PrevX1 = startX, PrevY1 = startY,
            PrevX2 = startX, PrevY2 = startY,
            PrevX3 = startX, PrevY3 = startY,
            Vx = vx,
            Vy = vy,
            Radius = 6.5f * shooter.Scale
        });

        shooter.WobbleVel += shooter.Facing * 1.4f;
        shooter.SquashX = 1.12f;
        shooter.SquashY = 0.90f;
        _sound.PlaySnowPoof(Settings.SoundEnabled);
    }

    private void UpdateThrownSnowballs(float dt)
    {
        for (int i = ThrownSnowballs.Count - 1; i >= 0; i--)
        {
            var sb = ThrownSnowballs[i];
            sb.PrevX3 = sb.PrevX2; sb.PrevY3 = sb.PrevY2;
            sb.PrevX2 = sb.PrevX1; sb.PrevY2 = sb.PrevY1;
            sb.PrevX1 = sb.X;      sb.PrevY1 = sb.Y;
            sb.Age += dt;
            sb.Vx += Wind * 0.14f * dt;
            sb.Vy += Gravity * dt;
            sb.X += sb.Vx * dt;
            sb.Y += sb.Vy * dt;

            bool exploded = false;

            // Mid-air snowball collision!
            for (int j = i - 1; j >= 0; j--)
            {
                var other = ThrownSnowballs[j];
                float d = Hypot(sb.X - other.X, sb.Y - other.Y);
                if (d < sb.Radius + other.Radius + 3f)
                {
                    SpawnPuff((sb.X + other.X) * 0.5f, (sb.Y + other.Y) * 0.5f, 14, 150f, includeSparkles: true);
                    ThrownSnowballs.RemoveAt(i);
                    ThrownSnowballs.RemoveAt(j);
                    i--;
                    exploded = true;
                    _sound.PlaySnowPoof(Settings.SoundEnabled);
                    break;
                }
            }
            if (exploded) continue;

            // Hit another snowman!
            foreach (var sm in Snowmen)
            {
                if (sm.Id == sb.OwnerId) continue;
                if (sm.HitTest(sb.X, sb.Y))
                {
                    sm.HitsTaken++;
                    sm.WobbleVel += (sb.Vx >= 0 ? 1 : -1) * 4.2f;
                    sm.SquashX = 1.24f;
                    sm.SquashY = 0.78f;
                    sm.Mood = sm.HitsTaken % 2 == 0 ? SnowmanMood.Angry : SnowmanMood.Surprised;
                    sm.MoodTimer = 2.0f;
                    sm.ActionCooldown = Math.Min(sm.ActionCooldown, 0.75f); // Quick retaliation!
                    if (sm.HitsTaken % 3 == 0)
                        PopSnowmanHat(sm);

                    SpawnPuff(sb.X, sb.Y, 16, 155f, includeSparkles: true);
                    _sound.PlaySnowPoof(Settings.SoundEnabled);
                    exploded = true;
                    break;
                }
            }

            // Ground collision
            if (!exploded)
            {
                float floor = GroundY - SampleGroundSnow(sb.X);
                if (sb.Y >= floor || sb.X < -40f || sb.X > Width + 40f || sb.Age > 4.5f)
                {
                    if (sb.Y >= floor && sb.X >= 0 && sb.X <= Width)
                    {
                        int cell = Math.Clamp((int)(sb.X / GroundCellWidth), 0, GroundCells - 1);
                        AddGroundSnow(cell, 3.2f);
                        SpawnPuff(sb.X, floor, 8, 95f);
                    }
                    exploded = true;
                }
            }

            if (exploded)
                ThrownSnowballs.RemoveAt(i);
        }
    }

    private void UpdateSnowplow(float dt)
    {
        if (!Plow.Active) return;

        Plow.X += Plow.Direction * Plow.Speed * dt;
        Plow.WheelAngle += Plow.Direction * Plow.Speed * dt * 0.042f;
        Plow.BeaconPhase += dt * 9.5f;
        Plow.EngineBob = MathF.Sin(Time * 28f) * 1.1f;

        // Blade front position clears ground snow into a huge dramatic snow spray!
        float bladeX = Plow.X + Plow.Direction * 96f;
        int startCell = Math.Clamp((int)((bladeX - 24f) / GroundCellWidth), 0, GroundCells - 1);
        int endCell = Math.Clamp((int)((bladeX + 24f) / GroundCellWidth), 0, GroundCells - 1);

        float clearedTotal = 0f;
        for (int c = startCell; c <= endCell; c++)
        {
            if (GroundSnow[c] > 0.2f)
            {
                clearedTotal += GroundSnow[c];
                GroundSnow[c] = 0f;
            }
        }

        if (clearedTotal > 1f)
        {
            int count = Math.Clamp((int)(clearedTotal * 0.25f), 2, 12);
            for (int k = 0; k < count && Particles.Count < 490; k++)
            {
                Particles.Add(new PuffParticle
                {
                    X = bladeX + NextFloat(-8f, 8f),
                    Y = GroundY - NextFloat(4f, 26f),
                    Vx = Plow.Direction * NextFloat(120f, 310f),
                    Vy = -NextFloat(140f, 340f),
                    Radius = NextFloat(2.5f, 5.5f),
                    Life = 0f,
                    MaxLife = NextFloat(0.55f, 1.1f),
                    Color = new SKColor(244, 250, 255, 240)
                });
            }
        }

        // Rumble shakes snow off icons/windows vertically above the plow!
        foreach (var pile in Surfaces.Values)
        {
            if (bladeX >= pile.Left - 30f && bladeX <= pile.Right + 30f)
                ShedSurfaceSnow(pile, 0.35f);
        }

        // Snowmen playfully hop out of the plow's path!
        foreach (var sm in Snowmen)
        {
            if (sm.IsDragging) continue;
            float dist = Math.Abs(sm.X - bladeX);
            if (dist < 72f && sm.Vy == 0f)
            {
                sm.Vy = -310f;
                sm.Vx = Plow.Direction * 135f;
                sm.Mood = SnowmanMood.Surprised;
                sm.MoodTimer = 1.8f;
                PopSnowmanHat(sm);
            }
        }

        // Snowballs get tossed gently ahead
        foreach (var b in Snowballs)
        {
            if (b.IsDragging) continue;
            if (Math.Abs(b.X - bladeX) < 50f && b.Y > GroundY - 65f)
            {
                b.Vx = Plow.Direction * 240f;
                b.Vy = -260f;
            }
        }

        // Exhaust smoke puff
        if (_rng.NextDouble() < 0.35 && Particles.Count < 490)
        {
            float exhaustX = Plow.X - Plow.Direction * 42f;
            Particles.Add(new PuffParticle
            {
                X = exhaustX,
                Y = GroundY - 76f,
                Vx = -Plow.Direction * NextFloat(15f, 45f) + Wind * 0.25f,
                Vy = -NextFloat(30f, 65f),
                Radius = NextFloat(4f, 7.5f),
                Life = 0f,
                MaxLife = NextFloat(0.5f, 0.9f),
                Color = new SKColor(215, 224, 236, 130)
            });
        }

        if ((Plow.Direction > 0 && Plow.X > Width + 280f) || (Plow.Direction < 0 && Plow.X < -280f))
        {
            Plow.Active = false;
        }
    }

    private void UpdateTree(float dt)
    {
        if (!Settings.ShowChristmasTree) return;
        Tree.ShimmerPhase += dt * 2.4f;
        Tree.GroundY = GroundY;
    }

    private void UpdateCableCar(float dt)
    {
        if (!Settings.ShowCableCar) return;

        foreach (var cab in CableCar.Cabins)
        {
            // Realistic station deceleration near ends (smooth ease in/out instead of abrupt bounce!)
            float edgeDist = MathF.Min(cab.T - 0.03f, 0.97f - cab.T);
            float stationEase = Math.Clamp(edgeDist / 0.09f, 0.18f, 1.0f);
            float smoothSpeed = cab.Speed * (0.25f + 0.75f * stationEase * stationEase * (3f - 2f * stationEase));

            cab.T += cab.Direction * smoothSpeed * dt;
            if (cab.T >= 0.96f)
            {
                cab.T = 0.96f;
                cab.Direction = -1;
                cab.SwingVel += 0.22f;
            }
            else if (cab.T <= 0.04f)
            {
                cab.T = 0.04f;
                cab.Direction = 1;
                cab.SwingVel -= 0.22f;
            }

            // Smooth damped pendulum physics influenced by wind
            float targetSwing = Math.Clamp(Wind * 0.0022f, -0.22f, 0.22f);
            float accel = -12f * (cab.SwingAngle - targetSwing) - 2.4f * cab.SwingVel;
            cab.SwingVel += accel * dt;
            cab.SwingAngle += cab.SwingVel * dt;

            var (cx, cy, _) = CableCar.SampleCable(cab.T);
            cab.ScreenX = cx;
            cab.ScreenY = cy;
        }
    }

    private void UpdateParticles(float dt)
    {
        for (int i = Particles.Count - 1; i >= 0; i--)
        {
            var p = Particles[i];
            p.Life += dt;
            if (p.Life >= p.MaxLife)
            {
                Particles.RemoveAt(i);
                continue;
            }
            p.Vy += (p.IsSparkle ? 90f : 340f) * dt;
            p.Vx *= MathF.Pow(0.97f, dt * 60f);
            p.X += p.Vx * dt;
            p.Y += p.Vy * dt;
            Particles[i] = p;
        }
    }

    public void SpawnPuff(float x, float y, int count, float speed, bool includeSparkles = false)
    {
        for (int i = 0; i < count && Particles.Count < 490; i++)
        {
            float ang = NextFloat(0f, MathF.PI * 2f);
            float mag = NextFloat(speed * 0.35f, speed);
            bool sparkle = includeSparkles && i % 3 == 0;
            Particles.Add(new PuffParticle
            {
                X = x + NextFloat(-6f, 6f),
                Y = y + NextFloat(-6f, 6f),
                Vx = MathF.Cos(ang) * mag,
                Vy = MathF.Sin(ang) * mag - 45f,
                Radius = sparkle ? NextFloat(2.2f, 3.8f) : NextFloat(2.2f, 4.8f),
                Life = 0f,
                MaxLife = NextFloat(0.35f, 0.85f),
                Color = sparkle ? new SKColor(255, 224, 140, 245) : new SKColor(246, 251, 255, 240),
                IsSparkle = sparkle
            });
        }
    }

    private float NextFloat(float min, float max) => min + (float)_rng.NextDouble() * (max - min);
    private static float Hypot(float dx, float dy) => MathF.Sqrt(dx * dx + dy * dy);
}
