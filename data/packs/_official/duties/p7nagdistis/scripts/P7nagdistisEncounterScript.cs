using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.P7nagdistis;

/// <summary>
/// Verified encounter script for Abyssos: The Seventh Circle Normal ('p7nagdistis', T1085 / CFC 876).
/// Built from local Lumina geometry, FFLogs v2 normal kill logs (diff=100), and community cross-checks.
/// Strictly isolated from p7s savage IDs and unverified MapEffect constants.
/// </summary>
public sealed class P7nagdistisEncounterScript : EcsEncounterModule
{
    public const string Key = "p7nagdistis";
    public const uint MapTerritoryId = 1085u;

    // Verified P7N Boss OID (never p7s 0x3A2D).
    public const uint OidBoss = 0x3A28u;                    // 14888 Agdistis (Normal)

    // Verified P7N core actions.
    public const uint AidImmortalsObol = 30710u;            // P1->3-island drop (7.5s, er=20, Omen 414)
    public const uint AidHemitheosGlareShort = 30712u;      // Donut 30/5y (7s, Omen 416 n5r7_b3_g05o0w)
    public const uint AidHemitheosGlareLong = 31226u;       // Donut 30/5y (10s, Omen 416 n5r7_b3_g05o0w)
    public const uint AidBoughOfAttisCircle19 = 30714u;     // Circle 19y (8s, Omen 290)
    public const uint AidBoughOfAttisSlamKb = 30717u;       // Rect 50x25y + directional KB (5s, Omen 179)
    public const uint AidBoughOfAttisCircle25 = 30719u;     // Circle 25y (8s, Omen 290)
    public const uint AidStaticMoon = 30722u;               // Circle 10y (5s, Omen 290)
    public const uint AidStymphalianStrike = 30723u;        // Rect 60x8y (5s, Omen 179)
    public const uint AidBladesOfAttisFirst = 30725u;       // Exaflare first (5s, er=7, Omen 269)
    public const uint AidBladesOfAttisRest = 30726u;        // Exaflare rest (er=7, 1.27s interval, 8 total)
    public const uint AidHemitheosHolySpread = 30728u;      // 8-player spread (6s, er=6, HM 311)
    public const uint AidHemitheosAeroTb = 30730u;          // Dual tankbuster (5.4s, er=8, HM 364)
    public const uint AidLightOfLife = 30731u;              // Raidwide (5s, er=60)

    // Verified Headmarkers (from FFLogs nBgLcamf3k8zQCtH#1 & rVhtQ3nB8DyHLXCj#3).
    public const uint IconHolySpread = 311u;                // 0x0137 -> 30728
    public const uint IconAeroTankbuster = 364u;            // 0x016C -> 30730

    private const ushort ModIdSplitArena = 10;
    private const short ModPrioSplitArena = 20;

    private static readonly Vector2 CenterNW = new(85.71058f, 91.75f);
    private static readonly Vector2 CenterS = new(100f, 116.5f);
    private static readonly Vector2 CenterNE = new(114.28942f, 91.75f);
    private const float IslandRadius = 10f;

    private static readonly ArenaBoundsSpec P1Bounds = ArenaBoundsSpec.Circle(new Vector2(100f, 100f), 20f);
    private static readonly ArenaBoundsSpec IslandNW = ArenaBoundsSpec.Circle(CenterNW, IslandRadius);
    private static readonly ArenaBoundsSpec IslandS = ArenaBoundsSpec.Circle(CenterS, IslandRadius);
    private static readonly ArenaBoundsSpec IslandNE = ArenaBoundsSpec.Circle(CenterNE, IslandRadius);
    private static readonly ArenaBoundsSpec SplitArenaBounds = BuildSplitArenaBounds();

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public P7nagdistisEncounterScript()
        : base(P1Bounds)
    {
        RegisterComponents();
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        b.BaseArena(P1Bounds);
        b.Oid(OidBoss, 10, isBoss: true);

        b.SimpleAoe(AidStymphalianStrike, HazardShape.Rect, 60f, 4f, 0f, AoeOriginSource.CastLocation, isCharge: false, defaultDurationSec: 5.0f);
        b.SimpleAoe(AidStaticMoon, HazardShape.Circle, 10f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false, defaultDurationSec: 5.0f);
        b.SimpleAoe(AidBoughOfAttisCircle25, HazardShape.Circle, 25f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false, defaultDurationSec: 8.0f);
        b.SimpleAoe(AidBoughOfAttisSlamKb, HazardShape.Rect, 50f, 12.5f, 0f, AoeOriginSource.CastLocation, isCharge: false, defaultDurationSec: 5.0f);
        b.SimpleAoe(AidBoughOfAttisCircle19, HazardShape.Circle, 19f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false, defaultDurationSec: 8.0f);
        // Omen 416 (n5r7_b3_g05o0w) specifies 5y inner radius (old script used 4f).
        b.SimpleAoe(AidHemitheosGlareLong, HazardShape.Donut, 30f, 5f, 0f, AoeOriginSource.CastLocation, isCharge: false, defaultDurationSec: 10.0f);
        b.SimpleAoe(AidHemitheosGlareShort, HazardShape.Donut, 30f, 5f, 0f, AoeOriginSource.CastLocation, isCharge: false, defaultDurationSec: 7.0f);
        // Lumina specifies EffectRange=20y (old script used 15f) and Cast=7.5s.
        b.SimpleAoe(AidImmortalsObol, HazardShape.Circle, 20f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false, defaultDurationSec: 7.5f);

        b.CombatHint(CombatHintKind.Raidwide, actionId: AidLightOfLife, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.TankBuster, actionId: AidHemitheosAeroTb, statusId: 0u, severity: 4, hintCode: "tankbuster");
    }

    internal void SetArenaModifierSynced(ushort modifierId, short priority, ArenaModifierOp op, in ArenaBoundsSpec bounds, float requiredPlayerYBelow = float.NaN)
    {
        SetArenaModifier(modifierId, priority, op, in bounds, requiredPlayerYBelow);
        TriggerRuleSystem.UpsertArenaModifier(MechWorld, modifierId, priority, op, in bounds, requiredPlayerYBelow);
        MechWorld.FlushDestroyQueue();
        ArenaCompositionSystem.Run(MechWorld, Blueprint);
        CurrentBounds = MechWorld.EffectiveArenaBounds;
    }

    internal void ClearArenaModifierSynced(ushort modifierId)
    {
        ClearArenaModifier(modifierId);
        var idx = MechWorld.ArenaModifiers.FindByModifierId(modifierId);
        if (idx >= 0)
        {
            MechWorld.MarkDestroyBySlot(MechWorld.ArenaModifiers.DenseToSlot[idx]);
            MechWorld.FlushDestroyQueue();
        }
        ArenaCompositionSystem.Run(MechWorld, Blueprint);
        CurrentBounds = MechWorld.EffectiveArenaBounds;
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        // Dual tankbuster (30730) with verified Headmarker 364 (0x016C).
        ActivatePersistentComponent(new BaitAwayComponent(
            this, HazardShape.Circle, 8f, 0f, actionId: AidHemitheosAeroTb,
            iconId: IconAeroTankbuster, tetherId: 0u, isTankBuster: true, defaultDurationSec: 5.4f));
        // Hemitheos's Holy 8-player spread (30728) with verified Headmarker 311 (0x0137).
        ActivatePersistentComponent(new SpreadFromCastComponent(
            this, AidHemitheosHolySpread, 6f, suppressHeadmarkerId: IconHolySpread, defaultDurationSec: 6.0f));
        // Bough of Attis directional knockback (30717).
        ActivatePersistentComponent(new KnockbackComponent(
            this, AidBoughOfAttisSlamKb, 60f, isRadial: false, ignoreImmunity: false, isDrawIn: false));
        // Blades of Attis exaflare (30725 first + 7x 30726 rest, 1.27s interval, 8 total explosions).
        ActivatePersistentComponent(new ExaflareComponent(
            this, AidBladesOfAttisFirst, AidBladesOfAttisRest,
            radiusYalms: 7f, stepDistanceYalms: 7f, intervalSec: 1.27f, totalExplosions: 8));
        // P1 -> 3-island+bridges arena switch driven deterministically by Immortal's Obol (30710).
        ActivatePersistentComponent(new ImmortalObolArenaComponent(this));
        // Verified CastType=1 shell ownership.
        ActivatePersistentComponent(new AgdistisShellOwnershipComponent(this));
    }

    private static ArenaBoundsSpec BuildSplitArenaBounds()
    {
        var polyNW = MakeCircle(CenterNW, IslandRadius, 24);
        var polyS = MakeCircle(CenterS, IslandRadius, 24);
        var polyNE = MakeCircle(CenterNE, IslandRadius, 24);
        var bridgeN = MakeBridge(CenterNW, CenterNE, 4f);
        var bridgeW = MakeBridge(CenterNW, CenterS, 4f);
        var bridgeE = MakeBridge(CenterNE, CenterS, 4f);
        return ArenaBoundsSpec.FromComplexPolygon(
            ComplexPolygonArena.Create([polyNW, polyS, polyNE, bridgeN, bridgeW, bridgeE]));
    }

    private static Vector2[] MakeCircle(Vector2 center, float radius, int sides)
    {
        var pts = new Vector2[sides];
        var step = (MathF.PI * 2f) / sides;
        for (var i = 0; i < sides; i++)
        {
            var (sin, cos) = MathF.SinCos(i * step);
            pts[i] = new Vector2(center.X + radius * sin, center.Y + radius * cos);
        }
        return pts;
    }

    private static Vector2[] MakeBridge(Vector2 a, Vector2 b, float halfWidth)
    {
        var dir = b - a;
        var len = dir.Length();
        if (len < 1e-4f)
            return [a, a, a];
        var unit = dir / len;
        // Trim bridge endpoints inside island rims (1.5y overlap) so internal edges never intersect island centers.
        var trim = MathF.Min(IslandRadius - 1.5f, len * 0.25f);
        var start = a + unit * trim;
        var end = b - unit * trim;
        var n = new Vector2(-unit.Y, unit.X) * halfWidth;
        return [start - n, end - n, end + n, start + n];
    }

    /// <summary>
    /// Switches the arena from the P1 20y circle to the 3-island+bridges ComplexPolygonArena
    /// after Immortal's Obol (30710) completes, avoiding unverified MapEffect constants.
    /// </summary>
    private sealed class ImmortalObolArenaComponent : EncounterComponent
    {
        private readonly P7nagdistisEncounterScript _owner;
        private bool _splitActive;

        public ImmortalObolArenaComponent(P7nagdistisEncounterScript module) : base(module)
        {
            _owner = module;
        }

        public override ComponentLifetime Lifetime => ComponentLifetime.ModulePersistent;

        public override void Reset()
        {
            _splitActive = false;
            _owner.ClearArenaModifierSynced(ModIdSplitArena);
        }

        public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == AidImmortalsObol)
                ActivateSplit();
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == AidImmortalsObol)
                ActivateSplit();
        }

        private void ActivateSplit()
        {
            if (_splitActive)
                return;
            _splitActive = true;
            _owner.SetArenaModifierSynced(ModIdSplitArena, ModPrioSplitArena, ArenaModifierOp.ReplaceOuter, in SplitArenaBounds);
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (!_splitActive)
                return;
            var elevY = world.Player.PositionYalms.Y;
            sink.SubmitPlatformIsland(new PlatformIslandSpec { IslandId = 0, Bounds = IslandNW, ElevationY = elevY, IsWalkableNow = true });
            sink.SubmitPlatformIsland(new PlatformIslandSpec { IslandId = 1, Bounds = IslandS, ElevationY = elevY, IsWalkableNow = true });
            sink.SubmitPlatformIsland(new PlatformIslandSpec { IslandId = 2, Bounds = IslandNE, ElevationY = elevY, IsWalkableNow = true });
        }
    }

    /// <summary>Registers verified non-hazard CastType=1 shells in P7N.</summary>
    private sealed class AgdistisShellOwnershipComponent : EncounterComponent
    {
        public AgdistisShellOwnershipComponent(EncounterModule module) : base(module) { }

        public override ComponentLifetime Lifetime => ComponentLifetime.ModulePersistent;

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(30709u);
            sink.RegisterOwnedActionId(30711u);
            sink.RegisterOwnedActionId(30713u);
            sink.RegisterOwnedActionId(30715u);
            sink.RegisterOwnedActionId(30716u);
            sink.RegisterOwnedActionId(30718u);
            sink.RegisterOwnedActionId(30720u);
            sink.RegisterOwnedActionId(30721u);
            sink.RegisterOwnedActionId(30724u);
            sink.RegisterOwnedActionId(30727u);
            sink.RegisterOwnedActionId(30729u);
        }
    }
}
