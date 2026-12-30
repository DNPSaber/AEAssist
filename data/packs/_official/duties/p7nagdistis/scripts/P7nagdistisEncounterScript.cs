using System.Collections.Generic;
using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.P7nagdistis;

/// <summary>
/// Verified encounter script for Abyssos: The Seventh Circle Normal ('p7nagdistis', T1085 / CFC 876).
/// Built from local Lumina geometry, FFLogs v2 normal kill logs (diff=100), and real T1085 combat log
/// evidence (20261230_123230_T1085_MCH_0013.jsonl) for MapEffect arena/bridge transitions.
/// Strictly isolated from p7s savage IDs.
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
    public const uint AidBoughOfAttisSlamKb = 30717u;       // Rect 50x25y half-room slam (5s, Omen 179; no full-arena KB)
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

    private static readonly Vector2 ArenaCenter = new(100f, 100f);
    private static readonly Vector2 CenterNW = new(85.71058f, 91.75f);
    private static readonly Vector2 CenterS = new(100f, 116.5f);
    private static readonly Vector2 CenterNE = new(114.28942f, 91.75f);
    private const float IslandRadius = 10f;

    private static readonly ArenaBoundsSpec P1Bounds = ArenaBoundsSpec.Circle(ArenaCenter, 20f);
    private static readonly ArenaBoundsSpec IslandNW = ArenaBoundsSpec.Circle(CenterNW, IslandRadius);
    private static readonly ArenaBoundsSpec IslandS = ArenaBoundsSpec.Circle(CenterS, IslandRadius);
    private static readonly ArenaBoundsSpec IslandNE = ArenaBoundsSpec.Circle(CenterNE, IslandRadius);

    private static readonly Vector2[] PolyP1 = MakeCircle(ArenaCenter, 20f, 32);
    private static readonly Vector2[] PolyNW = MakeCircle(CenterNW, IslandRadius, 24);
    private static readonly Vector2[] PolyS = MakeCircle(CenterS, IslandRadius, 24);
    private static readonly Vector2[] PolyNE = MakeCircle(CenterNE, IslandRadius, 24);
    private static readonly Vector2[] BridgeN = MakeBridge(CenterNW, CenterNE, 4f);
    private static readonly Vector2[] BridgeW = MakeBridge(CenterNW, CenterS, 4f);
    private static readonly Vector2[] BridgeE = MakeBridge(CenterNE, CenterS, 4f);
    private static readonly ArenaBoundsSpec P1WithIslandsBounds = ArenaBoundsSpec.FromComplexPolygon(
        ComplexPolygonArena.Create([PolyP1, PolyNW, PolyS, PolyNE]));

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
        // Blades of Attis exaflare (30725 first + 7x 30726 rest, 1.27s interval, 8 total explosions).
        ActivatePersistentComponent(new ExaflareComponent(
            this, AidBladesOfAttisFirst, AidBladesOfAttisRest,
            radiusYalms: 7f, stepDistanceYalms: 7f, intervalSec: 1.27f, totalExplosions: 8));
        // P1 <-> union <-> 3-island+bridges arena state machine verified from real T1085 MapEffect logs.
        ActivatePersistentComponent(new ImmortalObolArenaComponent(this));
        // Verified CastType=1 shell ownership.
        ActivatePersistentComponent(new AgdistisShellOwnershipComponent(this));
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
    /// MapEffect-driven arena/bridge state machine verified from real T1085 combat log
    /// (20261230_123230_T1085_MCH_0013.jsonl):
    /// - Index 0: 0x00020001 / 0x02000100 = union (P1 circle + 3 outer islands);
    ///            0x00200010 / 0x00800040 = split 3 islands;
    ///            0x08000004 = restored P1 20y circle.
    /// - Index 1/2/3 (N/W/E bridges): 0x00020001 = raised, 0x00080004 = retracted.
    /// Falls back to Immortal's Obol (30710) cast lifecycle when no MapEffect Index=0 has been observed.
    /// </summary>
    private sealed class ImmortalObolArenaComponent : EncounterComponent
    {
        private enum ArenaPhase : byte
        {
            P1Circle = 0,
            TransitionUnion = 1,
            SplitIslands = 2
        }

        private readonly P7nagdistisEncounterScript _owner;
        private ArenaPhase _phase = ArenaPhase.P1Circle;
        private bool _bridgeN;
        private bool _bridgeW;
        private bool _bridgeE;
        private bool _sawMapEffect0;

        public ImmortalObolArenaComponent(P7nagdistisEncounterScript module) : base(module)
        {
            _owner = module;
        }

        public override ComponentLifetime Lifetime => ComponentLifetime.ModulePersistent;

        public override void Reset()
        {
            _phase = ArenaPhase.P1Circle;
            _bridgeN = false;
            _bridgeW = false;
            _bridgeE = false;
            _sawMapEffect0 = false;
            _owner.ClearArenaModifierSynced(ModIdSplitArena);
        }

        public override void OnMapEffect(in MapEffectEvent mapEffect)
        {
            switch (mapEffect.Index)
            {
                case 0:
                    switch (mapEffect.State)
                    {
                        case 0x00020001u:
                        case 0x02000100u:
                            _sawMapEffect0 = true;
                            _phase = ArenaPhase.TransitionUnion;
                            ApplyBounds();
                            break;
                        case 0x00200010u:
                        case 0x00800040u:
                            _sawMapEffect0 = true;
                            _phase = ArenaPhase.SplitIslands;
                            ApplyBounds();
                            break;
                        case 0x08000004u:
                            _sawMapEffect0 = true;
                            _phase = ArenaPhase.P1Circle;
                            _bridgeN = false;
                            _bridgeW = false;
                            _bridgeE = false;
                            _owner.ClearArenaModifierSynced(ModIdSplitArena);
                            break;
                    }
                    break;
                case 1:
                    if (mapEffect.State == 0x00020001u) { _bridgeN = true; ApplyBounds(); }
                    else if (mapEffect.State == 0x00080004u) { _bridgeN = false; ApplyBounds(); }
                    break;
                case 2:
                    if (mapEffect.State == 0x00020001u) { _bridgeW = true; ApplyBounds(); }
                    else if (mapEffect.State == 0x00080004u) { _bridgeW = false; ApplyBounds(); }
                    break;
                case 3:
                    if (mapEffect.State == 0x00020001u) { _bridgeE = true; ApplyBounds(); }
                    else if (mapEffect.State == 0x00080004u) { _bridgeE = false; ApplyBounds(); }
                    break;
            }
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (!_sawMapEffect0 && cast.ActionId == AidImmortalsObol && _phase == ArenaPhase.P1Circle)
            {
                _phase = ArenaPhase.TransitionUnion;
                ApplyBounds();
            }
        }

        public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (!_sawMapEffect0 && cast.ActionId == AidImmortalsObol && _phase != ArenaPhase.SplitIslands)
            {
                _phase = ArenaPhase.SplitIslands;
                ApplyBounds();
            }
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (!_sawMapEffect0 && cast.ActionId == AidImmortalsObol && _phase != ArenaPhase.SplitIslands)
            {
                _phase = ArenaPhase.SplitIslands;
                ApplyBounds();
            }
        }

        public override void Update(in EncounterWorldView world)
        {
            if (_phase != ArenaPhase.P1Circle && (!world.HasPrimaryBoss || world.PrimaryBoss.IsDead || !world.Player.InCombat))
                Reset();
        }

        private void ApplyBounds()
        {
            switch (_phase)
            {
                case ArenaPhase.P1Circle:
                    _owner.ClearArenaModifierSynced(ModIdSplitArena);
                    break;
                case ArenaPhase.TransitionUnion:
                    _owner.SetArenaModifierSynced(ModIdSplitArena, ModPrioSplitArena, ArenaModifierOp.ReplaceOuter, in P1WithIslandsBounds);
                    break;
                case ArenaPhase.SplitIslands:
                    var parts = new List<Vector2[]>(6) { PolyNW, PolyS, PolyNE };
                    if (_bridgeN) parts.Add(BridgeN);
                    if (_bridgeW) parts.Add(BridgeW);
                    if (_bridgeE) parts.Add(BridgeE);
                    var bounds = ArenaBoundsSpec.FromComplexPolygon(ComplexPolygonArena.Create(parts));
                    _owner.SetArenaModifierSynced(ModIdSplitArena, ModPrioSplitArena, ArenaModifierOp.ReplaceOuter, in bounds);
                    break;
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (_phase != ArenaPhase.SplitIslands)
                return;

            var elevY = world.Player.PositionYalms.Y;
            sink.SubmitPlatformIsland(new PlatformIslandSpec { IslandId = 0, Bounds = IslandNW, ElevationY = elevY, IsWalkableNow = true });
            sink.SubmitPlatformIsland(new PlatformIslandSpec { IslandId = 1, Bounds = IslandS, ElevationY = elevY, IsWalkableNow = true });
            sink.SubmitPlatformIsland(new PlatformIslandSpec { IslandId = 2, Bounds = IslandNE, ElevationY = elevY, IsWalkableNow = true });

            if (_bridgeN)
            {
                sink.SubmitAffordance(new AffordanceSpec { Id = 7001u, TriggerKind = AffordanceTriggerKind.WalkInZone, LaunchMode = AffordanceLaunchMode.FixedLanding, FromIslandId = 0, ToIslandId = 2, TriggerXZ = new Vector2(95.7f, 91.75f), TriggerRadiusYalms = 2f, LandingXZ = new Vector2(104.3f, 91.75f) });
                sink.SubmitAffordance(new AffordanceSpec { Id = 7002u, TriggerKind = AffordanceTriggerKind.WalkInZone, LaunchMode = AffordanceLaunchMode.FixedLanding, FromIslandId = 2, ToIslandId = 0, TriggerXZ = new Vector2(104.3f, 91.75f), TriggerRadiusYalms = 2f, LandingXZ = new Vector2(95.7f, 91.75f) });
            }
            if (_bridgeW)
            {
                sink.SubmitAffordance(new AffordanceSpec { Id = 7003u, TriggerKind = AffordanceTriggerKind.WalkInZone, LaunchMode = AffordanceLaunchMode.FixedLanding, FromIslandId = 0, ToIslandId = 1, TriggerXZ = new Vector2(90.7f, 100.4f), TriggerRadiusYalms = 2f, LandingXZ = new Vector2(95f, 107.8f) });
                sink.SubmitAffordance(new AffordanceSpec { Id = 7004u, TriggerKind = AffordanceTriggerKind.WalkInZone, LaunchMode = AffordanceLaunchMode.FixedLanding, FromIslandId = 1, ToIslandId = 0, TriggerXZ = new Vector2(95f, 107.8f), TriggerRadiusYalms = 2f, LandingXZ = new Vector2(90.7f, 100.4f) });
            }
            if (_bridgeE)
            {
                sink.SubmitAffordance(new AffordanceSpec { Id = 7005u, TriggerKind = AffordanceTriggerKind.WalkInZone, LaunchMode = AffordanceLaunchMode.FixedLanding, FromIslandId = 2, ToIslandId = 1, TriggerXZ = new Vector2(109.3f, 100.4f), TriggerRadiusYalms = 2f, LandingXZ = new Vector2(105f, 107.8f) });
                sink.SubmitAffordance(new AffordanceSpec { Id = 7006u, TriggerKind = AffordanceTriggerKind.WalkInZone, LaunchMode = AffordanceLaunchMode.FixedLanding, FromIslandId = 1, ToIslandId = 2, TriggerXZ = new Vector2(105f, 107.8f), TriggerRadiusYalms = 2f, LandingXZ = new Vector2(109.3f, 100.4f) });
            }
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
