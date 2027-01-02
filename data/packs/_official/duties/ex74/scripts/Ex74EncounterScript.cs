using System;
using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.Ex74;

/// <summary>
/// Hand-authored encounter script from BossModReborn CFC 1077 for duty 'ex74' (Territory 1308).
/// Models Ex7Doomtrain cars 1-6, intermission, dynamic crates/platforms/portals, launchpad,
/// knockbacks/pulls with crate LoS shelter, plasma beams, electray, tankbuster cones,
/// intermission stack/spread, derailment towers, elevation-scoped third rail, breathlight,
/// plummet waves, hail of thunder prediction, and designated conductor stacks.
/// </summary>
public sealed class Ex74EncounterScript : EcsEncounterModule
{
    public const string Key = "ex74";
    public const uint MapTerritoryId = 1308u;

    public const uint OidDoomtrain = 0x4A37u;
    public const uint OidLevinSignal = 0x4A38u;
    public const uint OidKinematicTurret = 0x4A39u;
    public const uint OidAether = 0x4A3Au;
    public const uint OidGhostTrain = 0x4B81u;
    public const uint OidArcaneRevelation = 0x4A36u;

    public const uint AidZoom = 45655u;
    public const uint AidUnlimitedExpressVisual = 45623u;
    public const uint AidUnlimitedExpress = 45680u;
    public const uint AidTurretCrossing = 45628u;
    public const uint AidLightningBurstVisual = 45660u;
    public const uint AidLightningBurst = 45715u;
    public const uint AidRunawayTrainVisual1 = 45638u;
    public const uint AidRunawayTrainVisual2 = 45644u;
    public const uint AidRunawayTrain = 45645u;
    public const uint AidShockwaveVisual = 45646u;
    public const uint AidShockwave = 45699u;
    public const uint AidPsychokinesis = 45668u;
    public const uint AidPlummet = 45669u;
    public const uint AidArcaneRevelation = 47527u;
    public const uint AidDerailmentSiegeShell1 = 45648u;
    public const uint AidDerailmentSiegeShell2 = 45700u;
    public const uint AidDerailmentSiegeShell3 = 45701u;
    public const uint AidDerailShell1 = 45709u;
    public const uint AidDerailShell2 = 46489u;
    public const uint AidDerailShell3 = 46490u;
    public const uint AidDerailEnrageVisual = 45710u;

    public const uint SidUpHigh = 4721u;
    public const uint IconLightningBurst = 343u;

    internal const ushort ModIdCarLayout = 10;
    internal const short ModPrioCarLayout = 20;
    internal const ushort ModIdIntermission = 20;
    internal const short ModPrioIntermission = 40;

    // 实测车沿位于 X=90 与 X=110，由 ArenaBounds 施加玩家边沿内缩。
    private const float CarHalfWidth = 10f;

    private bool _expressNorthKb;
    private bool _electrayJpSides;
    private bool _electrayCnLpRows;
    private bool _plummetWaymark;
    private bool _arcaneRevForce44;

    private static float DelayedStart(float nowSec, float endSec, float leadSec = 0.35f) =>
        MathF.Max(nowSec, endSec - leadSec);

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public Ex74EncounterScript()
        : base(BuildCar1Bounds())
    {
        RefreshStrategyOptions(ActiveStrategy);
        RegisterComponents();
    }

    public override void ApplyStrategy(DutyStrategySelection? selection) => ApplyStrategySelection(selection);

    protected override void OnStrategyChanged(DutyStrategyRuntime activeStrategy) => RefreshStrategyOptions(activeStrategy);

    private void RefreshStrategyOptions(DutyStrategyRuntime strategy)
    {
        var expressOpt = strategy.GetOption("p1.express", "std_kb");
        _expressNorthKb = string.Equals(expressOpt, "jp_north_kb", StringComparison.OrdinalIgnoreCase);

        var electrayOpt = strategy.GetOption("p3.electray", "std_rows");
        _electrayJpSides = string.Equals(electrayOpt, "jp_sides", StringComparison.OrdinalIgnoreCase);
        _electrayCnLpRows = string.Equals(electrayOpt, "cn_lp_rows", StringComparison.OrdinalIgnoreCase);

        var plummetOpt = strategy.GetOption("p5.plummet", "std_safe");
        _plummetWaymark = string.Equals(plummetOpt, "jp_waymark", StringComparison.OrdinalIgnoreCase);

        var arcaneRevOpt = strategy.GetOption("p4.arcane_revelation", "2_6");
        _arcaneRevForce44 = string.Equals(arcaneRevOpt, "4_4", StringComparison.OrdinalIgnoreCase);
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        b.BaseArena(BuildCar1Bounds());
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidUnlimitedExpressVisual, severity: 3, hintCode: "unlimited_express");
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidUnlimitedExpress, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidRunawayTrainVisual1, severity: 3, hintCode: "intermission_start");
        b.CombatHint(CombatHintKind.TankBuster, actionId: AidLightningBurstVisual, severity: 4, hintCode: "lightning_burst");
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidPsychokinesis, severity: 2, hintCode: "psychokinesis");
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidTurretCrossing, severity: 2, hintCode: "turret_crossing");
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidArcaneRevelation, severity: 2, hintCode: "arcane_revelation");
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidDerailmentSiegeShell1, severity: 3, hintCode: "derailment_siege");
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidDerailmentSiegeShell2, severity: 3, hintCode: "derailment_siege");
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidDerailmentSiegeShell3, severity: 3, hintCode: "derailment_siege");
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidDerailShell1, severity: 3, hintCode: "derail");
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidDerailShell2, severity: 3, hintCode: "derail");
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidDerailShell3, severity: 3, hintCode: "derail");
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidDerailEnrageVisual, severity: 5, hintCode: "enrage");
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

    private static ArenaBoundsSpec BuildCar1Bounds()
    {
        Span<ArenaCutout> cuts = stackalloc ArenaCutout[2];
        cuts[0] = ArenaCutout.Rect(new Vector2(102.5f, 97.5f), 2.01f, 2.01f);
        cuts[1] = ArenaCutout.Rect(new Vector2(97.5f, 107.5f), 2.01f, 2.01f);
        return ArenaBoundsSpec.CustomMultiDiff(new Vector2(100f, 100f), CarHalfWidth, 15f, cuts);
    }

    private void RegisterComponents()
    {
        var arena = ActivatePersistentComponent(new Ex74ArenaChangesComponent(this));
        ActivatePersistentComponent(new Ex74DeadMansComponent(this, arena));
        ActivatePersistentComponent(new Ex74IntermissionComponent(this, arena));
        ActivatePersistentComponent(new Ex74LaterCarsComponent(this, arena));
        ActivatePersistentComponent(new Ex74ArcaneRevelationComponent(this));
        ActivatePersistentComponent(new Ex74ElectrayComponent(this));
        ActivatePersistentComponent(new BaitAwayComponent(
            this,
            HazardShape.Circle,
            5f,
            0f,
            actionId: AidLightningBurst,
            iconId: IconLightningBurst,
            tetherId: 0u,
            isTankBuster: true,
            defaultDurationSec: 5.6f));
    }

    private sealed class Ex74ArenaChangesComponent : EncounterComponent
    {
        private const uint MapStateActivate = 0x00020001u;
        private const uint MapStateCrateGone = 0x00100001u;
        private const uint AidDerail1 = 45711u;
        private const float LaunchpadRadius = 2f;

        private bool _inIntermission;
        private ushort _car5Crates = 0xFFFF;
        private bool _car6Crates = true;
        private bool _launchpadActive;
        private Vector2 _launchpadPos;
        private float _launchpadStartSec;
        private float _launchpadEndSec;
        private Vector2 _carCenter = new(100f, 100f);

        public uint Car { get; private set; } = 1u;
        public bool InIntermission => _inIntermission;
        public bool HasCar6BreakableCrates => _car6Crates;
        public bool IsLaunchpadActive => _launchpadActive;
        public Vector2 CarCenterXZ => _carCenter;

        public Vector2 Portal0Entrance { get; private set; }
        public Vector2 Portal0Exit { get; private set; }
        public Vector2 Portal1Entrance { get; private set; }
        public Vector2 Portal1Exit { get; private set; }
        public int PortalCount { get; private set; }

        private readonly Ex74EncounterScript _script;

        public Ex74ArenaChangesComponent(Ex74EncounterScript module) : base(module)
        {
            _script = module;
        }

        public override void Reset()
        {
            Car = 1u;
            _inIntermission = false;
            _car5Crates = 0xFFFF;
            _car6Crates = true;
            _launchpadActive = false;
            _launchpadPos = Vector2.Zero;
            _launchpadStartSec = 0f;
            _launchpadEndSec = 0f;
            _carCenter = new Vector2(100f, 100f);
            PortalCount = 0;
            _script.ClearArenaModifierSynced(ModIdIntermission);
            _script.ClearArenaModifierSynced(ModIdCarLayout);
        }

        public static Vector2 ComputeCarCenter(uint car) => new(100f, 100f + 50f * (car - 1u));

        public void SetCar(uint car)
        {
            if (car < 1u)
                car = 1u;
            if (car > 6u)
                car = 6u;
            Car = car;
            _inIntermission = false;
            _carCenter = ComputeCarCenter(car);
            PortalCount = 0;
            _script.ClearArenaModifierSynced(ModIdIntermission);

            Span<ArenaCutout> cuts = stackalloc ArenaCutout[16];
            ArenaBoundsSpec bounds;
            switch (car)
            {
                case 1u:
                    _script.ClearArenaModifierSynced(ModIdCarLayout);
                    return;
                case 2u:
                    cuts[0] = ArenaCutout.Rect(new Vector2(107.575f, 147.575f), 2.5f, 2.5f);
                    cuts[1] = ArenaCutout.Rect(new Vector2(92.575f, 157.425f), 2.5f, 2.5f);
                    cuts[2] = ArenaCutout.Rect(new Vector2(97.5f, 147.5f), 2.01f, 2.01f);
                    cuts[3] = ArenaCutout.Rect(new Vector2(102.5f, 157.5f), 2.01f, 2.01f);
                    bounds = ArenaBoundsSpec.CustomMultiDiff(_carCenter, CarHalfWidth, 15f, cuts.Slice(0, 4));
                    break;
                case 4u:
                    cuts[0] = ArenaCutout.Rect(new Vector2(100f, 252.5f), 5f, 2f);
                    bounds = ArenaBoundsSpec.CustomMultiDiff(_carCenter, CarHalfWidth, 15f, cuts.Slice(0, 1));
                    Portal0Entrance = new Vector2(103.5f, 247.5f);
                    Portal0Exit = new Vector2(107.5f, 247.5f);
                    Portal1Entrance = new Vector2(96.5f, 260f);
                    Portal1Exit = new Vector2(92.5f, 260f);
                    PortalCount = 2;
                    break;
                case 5u:
                {
                    var cutCount = 0;
                    for (var i = 0; i < 16; i++)
                    {
                        if ((_car5Crates & (1 << i)) != 0)
                        {
                            cuts[cutCount++] = ArenaCutout.Rect(
                                new Vector2(92.5f + 5f * (i & 3), 292.5f + 5f * (i >> 2)),
                                2.5f,
                                2.5f);
                        }
                    }
                    bounds = cutCount == 0
                        ? ArenaBoundsSpec.Rect(_carCenter, CarHalfWidth, 14.5f)
                        : ArenaBoundsSpec.CustomMultiDiff(_carCenter, CarHalfWidth, 15f, cuts.Slice(0, cutCount));
                    break;
                }
                case 6u:
                {
                    cuts[0] = ArenaCutout.Rect(new Vector2(102.5f, 352.5f), 2.01f, 2.01f);
                    var cutCount = 1;
                    if (_car6Crates)
                    {
                        cuts[cutCount++] = ArenaCutout.Rect(new Vector2(107.5f, 340f), 2.5f, 5f);
                        cuts[cutCount++] = ArenaCutout.Rect(new Vector2(105f, 362.5f), 5f, 2.5f);
                    }
                    bounds = ArenaBoundsSpec.CustomMultiDiff(_carCenter, CarHalfWidth, 15f, cuts.Slice(0, cutCount));
                    Portal0Entrance = new Vector2(96.5f, 350f);
                    Portal0Exit = new Vector2(92.5f, 350f);
                    PortalCount = 1;
                    break;
                }
                default:
                    bounds = ArenaBoundsSpec.Rect(_carCenter, CarHalfWidth, 14.5f);
                    break;
            }
            _script.SetArenaModifierSynced(ModIdCarLayout, ModPrioCarLayout, ArenaModifierOp.ReplaceOuter, in bounds);
        }

        public void NextCar()
        {
            if (Car < 6u)
                SetCar(Car + 1u);
        }

        public int FillActiveCrateBlockers(Span<LineOfSightBlocker> buffer)
        {
            var count = 0;
            switch (Car)
            {
                case 1u:
                    buffer[count++] = new LineOfSightBlocker(new Vector2(102.5f, 97.5f), 2.01f);
                    buffer[count++] = new LineOfSightBlocker(new Vector2(97.5f, 107.5f), 2.01f);
                    break;
                case 2u:
                    buffer[count++] = new LineOfSightBlocker(new Vector2(107.575f, 147.575f), 2.5f);
                    buffer[count++] = new LineOfSightBlocker(new Vector2(92.575f, 157.425f), 2.5f);
                    buffer[count++] = new LineOfSightBlocker(new Vector2(97.5f, 147.5f), 2.01f);
                    buffer[count++] = new LineOfSightBlocker(new Vector2(102.5f, 157.5f), 2.01f);
                    break;
                case 4u:
                    buffer[count++] = new LineOfSightBlocker(new Vector2(100f, 252.5f), 2.5f);
                    break;
                case 5u:
                    for (var i = 0; i < 16 && count < buffer.Length; i++)
                    {
                        if ((_car5Crates & (1 << i)) != 0)
                        {
                            buffer[count++] = new LineOfSightBlocker(
                                new Vector2(92.5f + 5f * (i & 3), 292.5f + 5f * (i >> 2)),
                                2.5f);
                        }
                    }
                    break;
                case 6u:
                    buffer[count++] = new LineOfSightBlocker(new Vector2(102.5f, 352.5f), 2.01f);
                    if (_car6Crates)
                    {
                        buffer[count++] = new LineOfSightBlocker(new Vector2(107.5f, 340f), 2.5f);
                        buffer[count++] = new LineOfSightBlocker(new Vector2(105f, 362.5f), 2.5f);
                    }
                    break;
            }
            return count;
        }

        public bool IsPointOnPlatform(Vector2 posXZ)
        {
            if (Car == 4u)
            {
                if (MathF.Abs(posXZ.X - 107.5f) <= 2.5f && MathF.Abs(posXZ.Y - 250f) <= 5f)
                    return true;
                if (MathF.Abs(posXZ.X - 92.5f) <= 2.5f && MathF.Abs(posXZ.Y - 257.25f) <= 7.25f)
                    return true;
            }
            else if (Car == 6u)
            {
                if (MathF.Abs(posXZ.X - 92.5f) <= 2.5f && MathF.Abs(posXZ.Y - 354.75f) <= 9.75f)
                    return true;
            }
            return false;
        }

        public override void OnMapEffect(in MapEffectEvent mapEffect)
        {
            var idx = mapEffect.Index;
            var state = mapEffect.State;
            if (state == MapStateActivate)
            {
                if (idx == 0x04)
                {
                    SetCar(2u);
                }
                else if (idx == 0x05)
                {
                    SetCar(3u);
                }
                else if (idx >= 0x0A && idx <= 0x0C)
                {
                    _launchpadPos = new Vector2(100f, 212.5f + 50f * (idx - 0x0A));
                    _launchpadStartSec = mapEffect.ObservedAtSec;
                    _launchpadEndSec = mapEffect.ObservedAtSec + 5.1f;
                    _launchpadActive = true;
                }
            }
            else if (state == MapStateCrateGone)
            {
                if (idx >= 0x10 && idx <= 0x1F)
                {
                    _car5Crates &= (ushort)~(1 << (idx - 0x10));
                    if (Car == 5u)
                        SetCar(5u);
                }
                else if (idx == 0x20)
                {
                    _car6Crates = false;
                    if (Car == 6u)
                        SetCar(6u);
                }
            }
        }

        public override void OnActorTargetable(in EncounterActor actor, float nowSec)
        {
            if (actor.DataId == OidAether)
            {
                _inIntermission = true;
                PortalCount = 0;
                _carCenter = new Vector2(-400f, -400f);
                var intermissionBounds = ArenaBoundsSpec.Circle(_carCenter, 14.495f);
                _script.SetArenaModifierSynced(ModIdIntermission, ModPrioIntermission, ArenaModifierOp.ReplaceOuter, in intermissionBounds);
            }
            else if (actor.DataId == OidDoomtrain && (_inIntermission || Car == 3u))
            {
                SetCar(3u);
            }
        }

        public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == AidDerail1)
            {
                _launchpadActive = false;
                NextCar();
            }
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == AidZoom)
            {
                // Keep launchpad cleared after train zoom into car 4/6.
                _launchpadActive = false;
            }
        }

        public override void Update(in EncounterWorldView world)
        {
            if (_launchpadActive && world.NowSec > _launchpadEndSec + 1.0f)
                _launchpadActive = false;
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            sink.RegisterStateBinding(TraversalStateMask.Levitating, SidUpHigh);

            if (Car == 4u && !_inIntermission)
            {
                sink.SubmitPlatformIsland(new PlatformIslandSpec
                {
                    IslandId = 0,
                    Bounds = ArenaBoundsSpec.Rect(_carCenter, CarHalfWidth, 15f),
                    ElevationY = 0f,
                    ElevationToleranceY = 3f,
                    IsWalkableNow = true
                });
                sink.SubmitPlatformIsland(new PlatformIslandSpec
                {
                    IslandId = 1,
                    Bounds = ArenaBoundsSpec.Rect(new Vector2(107.5f, 250f), 2.5f, 5f),
                    ElevationY = 5f,
                    ElevationToleranceY = 3f,
                    IsWalkableNow = true
                });
                sink.SubmitPlatformIsland(new PlatformIslandSpec
                {
                    IslandId = 2,
                    Bounds = ArenaBoundsSpec.Rect(new Vector2(92.5f, 257.25f), 2.5f, 7.25f),
                    ElevationY = 5f,
                    ElevationToleranceY = 3f,
                    IsWalkableNow = true
                });
                sink.SubmitAffordance(new AffordanceSpec
                {
                    Id = 7401u,
                    TriggerKind = AffordanceTriggerKind.WalkInZone,
                    LaunchMode = AffordanceLaunchMode.FixedLanding,
                    FromIslandId = 0,
                    ToIslandId = 1,
                    TriggerXZ = Portal0Entrance,
                    TriggerRadiusYalms = 0.75f,
                    LandingXZ = Portal0Exit,
                    StartY = 0f,
                    HasStartY = true,
                    EndY = 5f,
                    HasEndY = true,
                    IsPortal = true
                });
                sink.SubmitAffordance(new AffordanceSpec
                {
                    Id = 7402u,
                    TriggerKind = AffordanceTriggerKind.WalkInZone,
                    LaunchMode = AffordanceLaunchMode.FixedLanding,
                    FromIslandId = 0,
                    ToIslandId = 2,
                    TriggerXZ = Portal1Entrance,
                    TriggerRadiusYalms = 0.75f,
                    LandingXZ = Portal1Exit,
                    StartY = 0f,
                    HasStartY = true,
                    EndY = 5f,
                    HasEndY = true,
                    IsPortal = true
                });
                sink.SubmitRadarMarker(new RadarMarkerSpec
                {
                    Id = 7401u,
                    Kind = RadarMarkerKind.CircleRing,
                    PosXZ = Portal0Entrance,
                    RadiusYalms = 1.2f,
                    Label = "portal_e"
                });
                sink.SubmitRadarMarker(new RadarMarkerSpec
                {
                    Id = 7402u,
                    Kind = RadarMarkerKind.CircleRing,
                    PosXZ = Portal1Entrance,
                    RadiusYalms = 1.2f,
                    Label = "portal_w"
                });
            }
            else if (Car == 6u && !_inIntermission)
            {
                sink.SubmitPlatformIsland(new PlatformIslandSpec
                {
                    IslandId = 0,
                    Bounds = ArenaBoundsSpec.Rect(_carCenter, CarHalfWidth, 15f),
                    ElevationY = 0f,
                    ElevationToleranceY = 3f,
                    IsWalkableNow = true
                });
                sink.SubmitPlatformIsland(new PlatformIslandSpec
                {
                    IslandId = 1,
                    Bounds = ArenaBoundsSpec.Rect(new Vector2(92.5f, 354.75f), 2.5f, 9.75f),
                    ElevationY = 5f,
                    ElevationToleranceY = 3f,
                    IsWalkableNow = true
                });
                sink.SubmitAffordance(new AffordanceSpec
                {
                    Id = 7403u,
                    TriggerKind = AffordanceTriggerKind.WalkInZone,
                    LaunchMode = AffordanceLaunchMode.FixedLanding,
                    FromIslandId = 0,
                    ToIslandId = 1,
                    TriggerXZ = Portal0Entrance,
                    TriggerRadiusYalms = 0.75f,
                    LandingXZ = Portal0Exit,
                    StartY = 0f,
                    HasStartY = true,
                    EndY = 5f,
                    HasEndY = true,
                    IsPortal = true
                });
                sink.SubmitRadarMarker(new RadarMarkerSpec
                {
                    Id = 7403u,
                    Kind = RadarMarkerKind.CircleRing,
                    PosXZ = Portal0Entrance,
                    RadiusYalms = 1.2f,
                    Label = "portal_w"
                });
            }

            if (_launchpadActive && world.Player.PosXZ.Y < _launchpadPos.Y + LaunchpadRadius)
            {
                sink.SubmitGoal(new GoalHintSpec
                {
                    Kind = GoalHintKind.PointAnchor,
                    TargetXZ = _launchpadPos,
                    RadiusYalms = LaunchpadRadius,
                    TargetPartyMask = PartyBitMask.All8,
                    Weight = 12f,
                    StartSec = _launchpadStartSec,
                    EndSec = _launchpadEndSec,
                    DeadbandYalms = 0.35f,
                    IsMandatory = true
                });
                sink.SubmitRadarMarker(new RadarMarkerSpec
                {
                    Id = 7410u,
                    Kind = RadarMarkerKind.Waypoint,
                    PosXZ = _launchpadPos,
                    RadiusYalms = LaunchpadRadius,
                    Label = "launchpad",
                    ExpiresAtSec = _launchpadEndSec
                });
            }
        }
    }

    private sealed class Ex74DeadMansComponent : EncounterComponent
    {
        private const uint AidOverdraughtSpread = 45663u;
        private const uint AidOverdraughtStack = 45664u;
        private const uint AidExpress = 45670u;
        private const uint AidWindpipeVisual = 45677u;
        private const uint AidWindpipe = 45696u;
        private const uint AidBlastpipeVisual = 45678u;
        private const uint AidBlastpipe = 45679u;
        private const uint AidPlasmaBeam1 = 45671u;
        private const uint AidPlasmaBeam2 = 45672u;
        private const uint AidPlasmaBeam3 = 45674u;
        private const uint AidPlasmaBeam4 = 45673u;
        private const uint AidPlasmaSpread = 45675u;
        private const uint AidHyperexplosivePlasmaStack = 45676u;

        private const int MaxBeams = 8;

        private struct BeamEntry
        {
            public bool Active;
            public ulong ActorId;
            public Vector2 OriginXZ;
            public float FacingRad;
            public float Length;
            public bool IsHigh;
            public float StartSec;
            public float EndSec;
        }

        private readonly Ex74EncounterScript _script;
        private readonly Ex74ArenaChangesComponent _arena;
        private readonly BeamEntry[] _beams = new BeamEntry[MaxBeams];

        // 0 = none, 1 = spread, 2 = partner stack
        private byte _storedOverdraught;
        private bool _overdraughtActive;
        private float _overdraughtStartSec;
        private float _overdraughtEndSec;

        private bool _expressActive;
        private Vector2 _expressOrigin;
        private float _expressStartSec;
        private float _expressEndSec;

        private bool _windpipeActive;
        private Vector2 _windpipeOrigin;
        private float _windpipeStartSec;
        private float _windpipeEndSec;

        private bool _blastpipeActive;
        private Vector2 _blastpipeOrigin;
        private float _blastpipeStartSec;
        private float _blastpipeEndSec;

        public Ex74DeadMansComponent(Ex74EncounterScript module, Ex74ArenaChangesComponent arena) : base(module)
        {
            _script = module;
            _arena = arena;
        }

        public override void Reset()
        {
            _storedOverdraught = 0;
            _overdraughtActive = false;
            _expressActive = false;
            _windpipeActive = false;
            _blastpipeActive = false;
            Array.Clear(_beams, 0, _beams.Length);
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidOverdraughtSpread);
            sink.RegisterOwnedActionId(AidOverdraughtStack);
            sink.RegisterOwnedActionId(AidExpress);
            sink.RegisterOwnedActionId(AidWindpipeVisual);
            sink.RegisterOwnedActionId(AidWindpipe);
            sink.RegisterOwnedActionId(AidBlastpipeVisual);
            sink.RegisterOwnedActionId(AidBlastpipe);
            sink.RegisterOwnedActionId(AidPlasmaBeam1);
            sink.RegisterOwnedActionId(AidPlasmaBeam2);
            sink.RegisterOwnedActionId(AidPlasmaBeam3);
            sink.RegisterOwnedActionId(AidPlasmaBeam4);
            sink.RegisterOwnedActionId(AidPlasmaSpread);
            sink.RegisterOwnedActionId(AidHyperexplosivePlasmaStack);
        }

        public override void OnActorCreated(in EncounterActor actor, float nowSec)
        {
            if (actor.DataId != OidLevinSignal)
                return;

            var isHigh = actor.PositionYalms.Y > 2.0f;
            var pos = actor.PosXZ;
            var length = 30f;
            if (_arena.Car == 2u)
            {
                if (MathF.Abs(pos.X - 92.5f) < 0.5f)
                    length = 20f;
                else if (MathF.Abs(pos.X - 107.5f) < 0.5f)
                    length = 10f;
            }
            else if (_arena.Car == 6u && pos.X < 95f)
            {
                length = 10f;
            }

            AddOrUpdateBeam(actor.EntityId, pos, actor.FacingRad, length, isHigh, nowSec, nowSec + 6.9f);
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            var endSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 6f;
            switch (cast.ActionId)
            {
                case AidOverdraughtSpread:
                    _storedOverdraught = 1;
                    break;
                case AidOverdraughtStack:
                    _storedOverdraught = 2;
                    break;
                case AidExpress:
                    _expressActive = true;
                    _expressOrigin = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
                    _expressStartSec = nowSec;
                    _expressEndSec = endSec;
                    if (_storedOverdraught != 0)
                    {
                        _overdraughtActive = true;
                        _overdraughtStartSec = nowSec;
                        _overdraughtEndSec = endSec + (_arena.Car == 6u ? 5.1f : 5.9f);
                    }
                    break;
                case AidWindpipeVisual:
                    if (_storedOverdraught != 0)
                    {
                        _overdraughtActive = true;
                        _overdraughtStartSec = nowSec;
                        _overdraughtEndSec = endSec + 5.1f;
                    }
                    break;
                case AidWindpipe:
                    _windpipeActive = true;
                    _windpipeOrigin = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
                    _windpipeStartSec = nowSec;
                    _windpipeEndSec = endSec;
                    _blastpipeActive = true;
                    _blastpipeOrigin = new Vector2(99.992f, 84.978f + 50f * (_arena.Car - 1u));
                    _blastpipeStartSec = nowSec;
                    _blastpipeEndSec = endSec + 2.0f;
                    break;
                case AidBlastpipe:
                    _blastpipeActive = true;
                    _blastpipeOrigin = cast.HasLocation ? cast.LocationXZ : new Vector2(99.992f, 84.978f + 50f * (_arena.Car - 1u));
                    _blastpipeStartSec = nowSec;
                    _blastpipeEndSec = MathF.Max(endSec + 0.35f, nowSec + 2.9f);
                    break;
                case AidPlasmaBeam1:
                case AidPlasmaBeam2:
                    AddOrUpdateBeam(
                        caster.EntityId,
                        caster.PosXZ,
                        cast.RotationRad,
                        30f,
                        cast.ActionId == AidPlasmaBeam2 || caster.PositionYalms.Y > 2.0f,
                        nowSec,
                        endSec);
                    break;
                case AidPlasmaBeam4:
                    AddOrUpdateBeam(
                        caster.EntityId,
                        caster.PosXZ,
                        cast.RotationRad,
                        20f,
                        caster.PositionYalms.Y > 2.0f,
                        nowSec,
                        endSec);
                    break;
                case AidPlasmaBeam3:
                    AddOrUpdateBeam(
                        caster.EntityId,
                        caster.PosXZ,
                        cast.RotationRad,
                        10f,
                        caster.PositionYalms.Y > 2.0f,
                        nowSec,
                        endSec);
                    break;
            }
        }

        public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            switch (cast.ActionId)
            {
                case AidExpress:
                    _expressActive = false;
                    break;
                case AidWindpipe:
                    _windpipeActive = false;
                    break;
                case AidBlastpipe:
                    _blastpipeActive = false;
                    break;
                case AidPlasmaBeam1:
                case AidPlasmaBeam2:
                case AidPlasmaBeam3:
                case AidPlasmaBeam4:
                    ClearBeamByCaster(caster.EntityId);
                    break;
            }
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (_storedOverdraught != 0 && (cast.ActionId == AidPlasmaSpread || cast.ActionId == AidHyperexplosivePlasmaStack))
            {
                _storedOverdraught = 0;
                _overdraughtActive = false;
            }
            else if (cast.ActionId == AidBlastpipe)
            {
                _blastpipeActive = false;
            }
        }

        public override void Update(in EncounterWorldView world)
        {
            if (_expressActive && world.NowSec > _expressEndSec + 0.5f)
                _expressActive = false;
            if (_windpipeActive && world.NowSec > _windpipeEndSec + 0.5f)
                _windpipeActive = false;
            if (_blastpipeActive && world.NowSec > _blastpipeEndSec + 0.5f)
                _blastpipeActive = false;
            if (_overdraughtActive && world.NowSec > _overdraughtEndSec + 1.0f)
                _overdraughtActive = false;
            for (var i = 0; i < MaxBeams; i++)
            {
                if (_beams[i].Active && world.NowSec > _beams[i].EndSec + 0.5f)
                    _beams[i].Active = false;
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (_expressActive)
            {
                var walls = default(SafeWallSegmentBuffer8);
                byte wallCount = 0;
                if (_arena.Car == 1u)
                {
                    walls[0] = new SafeWallSegment(new Vector2(104.51f, 94.99f), new Vector2(100.48991f, 94.99f));
                    walls[1] = new SafeWallSegment(new Vector2(99.50995f, 104.9898f), new Vector2(95.49f, 104.9898f));
                    walls[2] = new SafeWallSegment(new Vector2(90f, 114.5f), new Vector2(110f, 114.5f));
                    wallCount = 3;
                }
                else if (_arena.Car == 2u)
                {
                    walls[0] = new SafeWallSegment(new Vector2(95.49f, 144.99001f), new Vector2(99.50995f, 144.99001f));
                    walls[1] = new SafeWallSegment(new Vector2(100.48991f, 154.98981f), new Vector2(104.51f, 154.98981f));
                    walls[2] = new SafeWallSegment(new Vector2(110.075f, 144.575f), new Vector2(105.075f, 144.575f));
                    walls[3] = new SafeWallSegment(new Vector2(95.075f, 154.425f), new Vector2(90.075f, 154.425f));
                    walls[4] = new SafeWallSegment(new Vector2(90f, 164.5f), new Vector2(110f, 164.5f));
                    wallCount = 5;
                }
                sink.SubmitKinematicsOverride(new KinematicsSpec
                {
                    Kind = KinematicsKind.Knockback,
                    OriginXZ = _expressOrigin,
                    DirectionRad = 0f,
                    DistanceYalms = 30f,
                    StartSec = _expressStartSec,
                    EndSec = _expressEndSec,
                    IsRadial = false,
                    ImmuneCanNegate = true,
                    TargetPartyMask = PartyBitMask.All8,
                    StopAtWall = wallCount == 0,
                    StopAfterWall = wallCount == 0,
                    SafeWalls = walls,
                    SafeWallCount = wallCount
                });

                if (!_overdraughtActive && world.Player.PartyPosition != PartyPosition.None)
                {
                    var lpMask = PartyGroupHelper.ResolveLightPartyMask(world.Player.PartyPosition);
                    if (lpMask != PartyPositionMask.None)
                    {
                        var isG1 = (lpMask & PartyPositionMask.MT) != PartyPositionMask.None;
                        var center = _arena.CarCenterXZ;
                        var offsetX = isG1 ? (_script._expressNorthKb ? -4f : -4.5f) : (_script._expressNorthKb ? 4f : 6.5f);
                        var offsetZ = _script._expressNorthKb ? -6f : -2f;
                        sink.SubmitGoal(new GoalHintSpec
                        {
                            Kind = GoalHintKind.PointAnchor,
                            TargetXZ = center + new Vector2(offsetX, offsetZ),
                            RadiusYalms = 1.8f,
                            TargetPartyMask = PartyBitMask.All8,
                            Weight = 1.5f,
                            StartSec = _expressStartSec,
                            EndSec = _expressEndSec,
                            IsMandatory = false
                        });
                    }
                }
            }

            if (_windpipeActive)
            {
                var walls = default(SafeWallSegmentBuffer8);
                byte wallCount = 0;
                if (_arena.Car == 1u)
                {
                    walls[0] = new SafeWallSegment(new Vector2(104.25f, 100.01f), new Vector2(100.75f, 100.01f));
                    walls[1] = new SafeWallSegment(new Vector2(95.75f, 110.01f), new Vector2(99.25f, 110.01f));
                    wallCount = 2;
                }
                else if (_arena.Car == 2u)
                {
                    walls[0] = new SafeWallSegment(new Vector2(109.5f, 150.575f), new Vector2(105.35f, 150.575f));
                    walls[1] = new SafeWallSegment(new Vector2(94.8f, 160.425f), new Vector2(90.5f, 160.425f));
                    walls[2] = new SafeWallSegment(new Vector2(95.75f, 150.01f), new Vector2(99.25f, 150.01f));
                    walls[3] = new SafeWallSegment(new Vector2(100.75f, 160.01f), new Vector2(104.25f, 160.01f));
                    wallCount = 4;
                }
                else if (_arena.Car == 6u)
                {
                    walls[0] = new SafeWallSegment(new Vector2(104.25f, 355.01f), new Vector2(100.75f, 355.01f));
                    wallCount = 1;
                    if (_arena.HasCar6BreakableCrates)
                    {
                        walls[1] = new SafeWallSegment(new Vector2(109.5f, 365.0f), new Vector2(100.25f, 365.0f));
                        wallCount = 2;
                    }
                }
                sink.SubmitKinematicsOverride(new KinematicsSpec
                {
                    Kind = KinematicsKind.Knockback,
                    OriginXZ = _windpipeOrigin,
                    DirectionRad = 0f,
                    DistanceYalms = -28f,
                    StartSec = _windpipeStartSec,
                    EndSec = _windpipeEndSec,
                    IsRadial = false,
                    ImmuneCanNegate = true,
                    TargetPartyMask = PartyBitMask.All8,
                    StopAtWall = true,
                    StopAfterWall = false,
                    SafeWalls = walls,
                    SafeWallCount = wallCount
                });
            }

            if (_blastpipeActive)
            {
                var blastStart = _windpipeActive
                    ? MathF.Min(_windpipeEndSec, DelayedStart(world.NowSec, _blastpipeEndSec))
                    : DelayedStart(world.NowSec, _blastpipeEndSec);
                sink.SubmitHazard(HazardSpec.Rect(
                    _blastpipeOrigin,
                    0f,
                    10f,
                    10f,
                    blastStart,
                    _blastpipeEndSec,
                    id: AidBlastpipe,
                    dangerWeight: _windpipeActive ? 3.5f : 2.5f,
                    actionId: AidBlastpipe));
            }

            var playerHigh = world.Player.PositionYalms.Y > 2.5f || world.HasStatus(world.Player.EntityId, SidUpHigh);
            for (var i = 0; i < MaxBeams; i++)
            {
                if (!_beams[i].Active)
                    continue;
                ref readonly var b = ref _beams[i];
                if (b.IsHigh != playerHigh)
                    continue;
                sink.SubmitHazard(HazardSpec.Rect(
                    b.OriginXZ,
                    b.FacingRad,
                    b.Length,
                    2.5f,
                    DelayedStart(world.NowSec, b.EndSec),
                    b.EndSec,
                    id: AidPlasmaBeam1 + (uint)i,
                    dangerWeight: 2.0f,
                    actionId: AidPlasmaBeam1));
            }

            if (_storedOverdraught != 0)
            {
                sink.SubmitCombatHint(new CombatHintSpec
                {
                    Kind = CombatHintKind.Mitigation,
                    ActionOrStatusId = _storedOverdraught == 2 ? AidOverdraughtStack : AidOverdraughtSpread,
                    TriggerAtSec = _overdraughtActive ? _overdraughtEndSec : world.NowSec + 8f,
                    Severity = 2,
                    HintCode = _storedOverdraught == 2 ? "stored_partner_stack" : "stored_spread",
                    TargetPartyMask = PartyBitMask.All8
                });
            }

            if (_overdraughtActive)
            {
                if (_storedOverdraught == 1)
                {
                    var spreadStart = DelayedStart(world.NowSec, _overdraughtEndSec);
                    for (var i = 0; i < world.Party.Length; i++)
                    {
                        ref readonly var m = ref world.Party[i];
                        if (!m.IsAlive)
                            continue;
                        var isSelf = m.EntityId == world.Player.EntityId;
                        sink.SubmitHazard(HazardSpec.Circle(
                            m.PosXZ,
                            5f,
                            spreadStart,
                            _overdraughtEndSec,
                            certainty: isSelf ? HazardCertainty.SelfOwnedDynamic : HazardCertainty.AllyOwnedDynamic,
                            ownerEntityId: m.EntityId,
                            id: AidPlasmaSpread + (uint)i,
                            actionId: AidPlasmaSpread));
                    }
                }
                else if (_storedOverdraught == 2)
                {
                    Span<ulong> carrierIds = stackalloc ulong[8];
                    Span<Vector2> carrierPos = stackalloc Vector2[8];
                    Span<PartyPosition> carrierPartyPos = stackalloc PartyPosition[8];
                    Span<int> carrierSlots = stackalloc int[8];
                    var carrierCount = 0;
                    var selfCarrierIdx = -1;
                    var selfId = world.Player.EntityId;
                    var selfSlot = world.PlayerSlot;

                    for (var i = 0; i < world.Party.Length && carrierCount < 8; i++)
                    {
                        ref readonly var m = ref world.Party[i];
                        if (!m.IsAlive || (m.Role != JobRole.Tank && m.Role != JobRole.Healer))
                            continue;
                        var pSlot = m.PartySlot >= 0 ? m.PartySlot : i;
                        if (m.EntityId == selfId)
                            selfCarrierIdx = carrierCount;
                        carrierIds[carrierCount] = m.EntityId;
                        carrierPos[carrierCount] = m.PosXZ;
                        carrierPartyPos[carrierCount] = m.PartyPosition;
                        carrierSlots[carrierCount] = pSlot;
                        carrierCount++;
                    }

                    if (carrierCount == 0)
                        return;

                    var hazStart = MathF.Max(world.NowSec, _overdraughtEndSec - 0.35f);
                    if (selfCarrierIdx >= 0)
                    {
                        sink.SubmitCombatHint(new CombatHintSpec
                        {
                            Kind = CombatHintKind.PersonalDamage,
                            TargetEntityId = selfId,
                            TargetPartyMask = PartyBitMask.All8,
                            ActionOrStatusId = AidHyperexplosivePlasmaStack,
                            TriggerAtSec = _overdraughtEndSec,
                            Severity = 3,
                            HintCode = "stack_soak"
                        });
                        for (var c = 0; c < carrierCount; c++)
                        {
                            if (c == selfCarrierIdx)
                                continue;
                            sink.SubmitHazard(HazardSpec.Circle(
                                carrierPos[c],
                                5f,
                                hazStart,
                                _overdraughtEndSec,
                                HazardCertainty.DeterministicStatic,
                                carrierIds[c],
                                AidHyperexplosivePlasmaStack ^ (uint)(c + 1),
                                dangerWeight: 2f,
                                actionId: AidHyperexplosivePlasmaStack));
                        }
                    }
                    else if (carrierCount == 1)
                    {
                        sink.SubmitGoal(new GoalHintSpec
                        {
                            Kind = GoalHintKind.StackOnAlly,
                            TargetXZ = carrierPos[0],
                            TargetEntityId = carrierIds[0],
                            RadiusYalms = 4.0f,
                            TargetPartyMask = PartyBitMask.All8,
                            Weight = 5f,
                            StartSec = _overdraughtStartSec,
                            EndSec = _overdraughtEndSec,
                            IsMandatory = true
                        });
                    }
                    else
                    {
                        var slots = default(SlotCandidateBuffer8);
                        var slotAllowed = PartyBitMask.All8;
                        var selfPosBit = world.Player.PartyPosition != PartyPosition.None
                            ? world.Player.PartyPosition.ToMask()
                            : PartyPositionMask.None;
                        var myCarrierIdx = -1;
                        var hasGrouping = false;

                        for (var c = 0; c < carrierCount; c++)
                        {
                            if ((uint)carrierSlots[c] < 8u && carrierSlots[c] != selfSlot)
                                slotAllowed = slotAllowed.Without(carrierSlots[c]);

                            var resolved = PartyGroupHelper.TryResolveCarrierGroupMask(
                                PartyGroupingMode.PartnerPairs,
                                carrierPartyPos[..carrierCount],
                                c,
                                out var groupMask,
                                PartnerPairPreset.SupportMelee);
                            if (resolved)
                            {
                                hasGrouping = true;
                                if (selfPosBit != PartyPositionMask.None && (groupMask & selfPosBit) != PartyPositionMask.None)
                                    myCarrierIdx = c;
                            }

                            slots[c] = new SlotCandidateSpec
                            {
                                SlotIndex = (byte)c,
                                AnchorXZ = carrierPos[c],
                                CoreRadiusYalms = 4.0f,
                                AllowedPositions = resolved ? groupMask : PartyPositionMask.All,
                                IsVitalSlot = true,
                                MinSoakers = 1,
                                MaxSoakers = 1
                            };
                        }

                        if (hasGrouping && myCarrierIdx >= 0)
                        {
                            for (var c = 0; c < carrierCount; c++)
                            {
                                if (c == myCarrierIdx)
                                    continue;
                                sink.SubmitHazard(HazardSpec.Circle(
                                    carrierPos[c],
                                    5f,
                                    hazStart,
                                    _overdraughtEndSec,
                                    HazardCertainty.DeterministicStatic,
                                    carrierIds[c],
                                    AidHyperexplosivePlasmaStack ^ (uint)(c + 1),
                                    dangerWeight: 2f,
                                    actionId: AidHyperexplosivePlasmaStack));
                            }
                        }

                        sink.SubmitSlotAssignment(new SlotAssignmentSpec
                        {
                            RuleId = AidHyperexplosivePlasmaStack,
                            StageIndex = 0,
                            Mode = SlotAssignmentMode.RoleBalancedPairStack,
                            SlotCount = (byte)carrierCount,
                            Slots = slots,
                            ResolveAtSec = _overdraughtEndSec,
                            AllowedPartyMask = slotAllowed
                        });
                    }
                }
            }
        }

        private void ClearBeamByCaster(ulong casterId)
        {
            if (casterId != 0UL)
            {
                var matched = false;
                for (var i = 0; i < MaxBeams; i++)
                {
                    if (_beams[i].Active && _beams[i].ActorId == casterId)
                    {
                        _beams[i].Active = false;
                        matched = true;
                    }
                }
                if (matched)
                    return;
            }
            Array.Clear(_beams, 0, _beams.Length);
        }

        private void AddOrUpdateBeam(ulong actorId, Vector2 origin, float facing, float length, bool isHigh, float startSec, float endSec)
        {
            var freeIdx = -1;
            for (var i = 0; i < MaxBeams; i++)
            {
                if (_beams[i].Active && _beams[i].ActorId == actorId)
                {
                    _beams[i].OriginXZ = origin;
                    _beams[i].FacingRad = facing;
                    _beams[i].Length = length;
                    _beams[i].IsHigh = isHigh;
                    _beams[i].StartSec = startSec;
                    _beams[i].EndSec = endSec;
                    return;
                }
                if (!_beams[i].Active && freeIdx < 0)
                    freeIdx = i;
            }
            if (freeIdx >= 0)
            {
                _beams[freeIdx] = new BeamEntry
                {
                    Active = true,
                    ActorId = actorId,
                    OriginXZ = origin,
                    FacingRad = facing,
                    Length = length,
                    IsHigh = isHigh,
                    StartSec = startSec,
                    EndSec = endSec
                };
            }
        }
    }

    private sealed class Ex74IntermissionComponent : EncounterComponent
    {
        private const uint AidAetherialRay = 45693u;
        private const uint AidAetherochar = 45697u;
        private const uint AidAetherosote = 45698u;
        private const uint SidDistance = 4541u;
        private const uint IconHorn = 639u;
        private const uint IconAetherialRay = 412u;
        private const uint IconAetherochar = 638u;
        private const uint IconAetherosote = 637u;
        private const float ConeHalfAngleRad = 22.5f * (MathF.PI / 180f);

        private readonly Ex74ArenaChangesComponent _arena;

        private bool _runawayActive;
        private float _runawayEndSec;

        private bool _hasGhostTrainPos;
        private Vector2 _ghostTrainPos;
        private float _nextRotationRad;
        private bool _hasRaySource;
        private Vector2 _raySource;
        private float _rayStartSec;
        private float _rayEndSec;
        private readonly ulong[] _rayTargetIds = new ulong[4];
        private int _rayTargetCount;

        private bool _stackActive;
        private bool _spreadActive;
        private float _ssStartSec;
        private float _ssEndSec;

        public Ex74IntermissionComponent(EncounterModule module, Ex74ArenaChangesComponent arena) : base(module)
        {
            _arena = arena;
        }

        public override void Reset()
        {
            _runawayActive = false;
            _hasGhostTrainPos = false;
            _ghostTrainPos = Vector2.Zero;
            _nextRotationRad = 0f;
            _hasRaySource = false;
            Array.Clear(_rayTargetIds, 0, _rayTargetIds.Length);
            _rayTargetCount = 0;
            _stackActive = false;
            _spreadActive = false;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidRunawayTrainVisual2);
            sink.RegisterOwnedActionId(AidRunawayTrain);
            sink.RegisterOwnedActionId(AidAetherialRay);
            sink.RegisterOwnedActionId(AidAetherochar);
            sink.RegisterOwnedActionId(AidAetherosote);
            sink.RegisterOwnedHeadmarkerId(IconHorn);
            sink.RegisterOwnedHeadmarkerId(IconAetherialRay);
            sink.RegisterOwnedHeadmarkerId(IconAetherochar);
            sink.RegisterOwnedHeadmarkerId(IconAetherosote);
        }

        public override void OnStatusGain(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
        {
            if (status.StatusId != SidDistance)
                return;

            _nextRotationRad = status.ExtraParam switch
            {
                0x578 => 170f * (MathF.PI / 180f),
                0x960 => 106f * (MathF.PI / 180f),
                _ => 0f
            };
        }

        public override void OnEventIcon(in EncounterActor actor, uint iconId, ulong targetEntityId, float nowSec)
        {
            switch (iconId)
            {
                case IconHorn:
                {
                    if (_hasGhostTrainPos)
                    {
                        var center = _arena.CarCenterXZ;
                        var delta = _ghostTrainPos - center;
                        var baseAngle = MechanicsMath.FacingFromDirection(delta);
                        var finalAngle = baseAngle + _nextRotationRad;
                        _raySource = center + (25f * MechanicsMath.DirectionFromFacing(finalAngle));
                        _hasRaySource = true;
                    }
                    _rayStartSec = nowSec;
                    _rayEndSec = nowSec + 9.7f;
                    break;
                }
                case IconAetherialRay:
                {
                    if (_rayTargetCount > 0 && nowSec > _rayEndSec + 0.25f)
                    {
                        Array.Clear(_rayTargetIds, 0, _rayTargetIds.Length);
                        _rayTargetCount = 0;
                    }
                    var id = EncounterWorldView.ResolveIconTargetEntityId(in actor, targetEntityId);
                    if (id != 0UL)
                    {
                        var exists = false;
                        for (var i = 0; i < _rayTargetCount; i++)
                        {
                            if (_rayTargetIds[i] == id)
                            {
                                exists = true;
                                break;
                            }
                        }
                        if (!exists && _rayTargetCount < _rayTargetIds.Length)
                            _rayTargetIds[_rayTargetCount++] = id;
                    }
                    if (_rayEndSec <= nowSec)
                    {
                        _rayStartSec = nowSec;
                        _rayEndSec = nowSec + 7.7f;
                    }
                    break;
                }
                case IconAetherosote:
                    _stackActive = true;
                    _ssStartSec = nowSec;
                    _ssEndSec = nowSec + 6.5f;
                    break;
                case IconAetherochar:
                    _spreadActive = true;
                    _ssStartSec = nowSec;
                    _ssEndSec = nowSec + 6.5f;
                    break;
            }
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            switch (cast.ActionId)
            {
                case AidRunawayTrainVisual2:
                    _runawayActive = true;
                    _runawayEndSec = nowSec + 15.2f;
                    break;
                case AidRunawayTrain:
                    _runawayActive = false;
                    _arena.SetCar(3u);
                    break;
                case AidAetherialRay:
                    if (_rayTargetCount > 0)
                    {
                        var removed = false;
                        if (cast.TargetEntityId != 0UL)
                        {
                            for (var i = 0; i < _rayTargetCount; i++)
                            {
                                if (_rayTargetIds[i] == cast.TargetEntityId)
                                {
                                    for (var j = i + 1; j < _rayTargetCount; j++)
                                        _rayTargetIds[j - 1] = _rayTargetIds[j];
                                    _rayTargetIds[_rayTargetCount - 1] = 0UL;
                                    _rayTargetCount--;
                                    removed = true;
                                    break;
                                }
                            }
                        }
                        if (!removed && _rayTargetCount > 0)
                        {
                            _rayTargetIds[_rayTargetCount - 1] = 0UL;
                            _rayTargetCount--;
                        }
                    }
                    if (_rayTargetCount == 0)
                        _hasRaySource = false;
                    break;
                case AidAetherosote:
                    _stackActive = false;
                    break;
                case AidAetherochar:
                    _spreadActive = false;
                    break;
            }
        }

        public override void Update(in EncounterWorldView world)
        {
            _hasGhostTrainPos = false;
            for (var i = 0; i < world.Actors.Length; i++)
            {
                if (world.Actors[i].DataId == OidGhostTrain)
                {
                    _ghostTrainPos = world.Actors[i].PosXZ;
                    _hasGhostTrainPos = true;
                    break;
                }
            }

            if (_runawayActive && world.NowSec > _runawayEndSec + 1.0f)
                _runawayActive = false;
            if ((_rayTargetCount > 0 || _hasRaySource) && world.NowSec > _rayEndSec + 0.5f)
            {
                Array.Clear(_rayTargetIds, 0, _rayTargetIds.Length);
                _rayTargetCount = 0;
                _hasRaySource = false;
            }
            if ((_stackActive || _spreadActive) && world.NowSec > _ssEndSec + 0.5f)
            {
                _stackActive = false;
                _spreadActive = false;
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (_runawayActive)
            {
                sink.SubmitCombatHint(new CombatHintSpec
                {
                    Kind = CombatHintKind.Raidwide,
                    ActionOrStatusId = AidRunawayTrain,
                    TriggerAtSec = _runawayEndSec,
                    Severity = 4,
                    HintCode = "runaway_train",
                    TargetPartyMask = PartyBitMask.All8
                });
            }

            if (_rayTargetCount > 0 && (_hasRaySource || _hasGhostTrainPos))
            {
                var rayOrigin = _hasRaySource ? _raySource : _ghostTrainPos;
                var rayStart = DelayedStart(world.NowSec, _rayEndSec);
                for (var i = 0; i < _rayTargetCount; i++)
                {
                    var targetId = _rayTargetIds[i];
                    if (!world.TryFindActor(targetId, out var tgt))
                        continue;
                    var facing = MechanicsMath.FacingBetween(rayOrigin, tgt.PosXZ);
                    sink.SubmitHazard(HazardSpec.Cone(
                        rayOrigin,
                        facing,
                        50f,
                        ConeHalfAngleRad,
                        rayStart,
                        _rayEndSec,
                        certainty: targetId == world.Player.EntityId ? HazardCertainty.SelfOwnedDynamic : HazardCertainty.AllyOwnedDynamic,
                        ownerEntityId: targetId,
                        id: AidAetherialRay + (uint)i,
                        dangerWeight: 2.5f,
                        actionId: AidAetherialRay));
                    sink.SubmitCombatHint(new CombatHintSpec
                    {
                        Kind = CombatHintKind.TankBuster,
                        TargetEntityId = targetId,
                        ActionOrStatusId = AidAetherialRay,
                        TriggerAtSec = _rayEndSec,
                        Severity = 4,
                        HintCode = "aetherial_ray",
                        TargetPartyMask = PartyBitMask.All8
                    });
                }
            }

            if (_stackActive)
            {
                Span<ulong> carrierIds = stackalloc ulong[4];
                Span<Vector2> carrierPos = stackalloc Vector2[4];
                Span<PartyPosition> carrierPartyPos = stackalloc PartyPosition[4];
                Span<int> carrierSlots = stackalloc int[4];
                var carrierCount = 0;
                var selfCarrierIdx = -1;
                var selfId = world.Player.EntityId;
                var selfSlot = world.PlayerSlot;

                for (var i = 0; i < world.Party.Length && carrierCount < 4; i++)
                {
                    ref readonly var m = ref world.Party[i];
                    if (!m.IsAlive || m.Role != JobRole.Healer)
                        continue;
                    var pSlot = m.PartySlot >= 0 ? m.PartySlot : i;
                    if (m.EntityId == selfId)
                        selfCarrierIdx = carrierCount;
                    carrierIds[carrierCount] = m.EntityId;
                    carrierPos[carrierCount] = m.PosXZ;
                    carrierPartyPos[carrierCount] = m.PartyPosition;
                    carrierSlots[carrierCount] = pSlot;
                    carrierCount++;
                }

                if (carrierCount > 0)
                {
                    var hazStart = MathF.Max(world.NowSec, _ssEndSec - 0.35f);
                    if (selfCarrierIdx >= 0)
                    {
                        sink.SubmitCombatHint(new CombatHintSpec
                        {
                            Kind = CombatHintKind.PersonalDamage,
                            TargetEntityId = selfId,
                            TargetPartyMask = PartyBitMask.All8,
                            ActionOrStatusId = AidAetherosote,
                            TriggerAtSec = _ssEndSec,
                            Severity = 3,
                            HintCode = "stack_soak"
                        });
                        for (var c = 0; c < carrierCount; c++)
                        {
                            if (c == selfCarrierIdx)
                                continue;
                            sink.SubmitHazard(HazardSpec.Circle(
                                carrierPos[c],
                                6f,
                                hazStart,
                                _ssEndSec,
                                HazardCertainty.DeterministicStatic,
                                carrierIds[c],
                                AidAetherosote ^ (uint)(c + 1),
                                dangerWeight: 2f,
                                actionId: AidAetherosote));
                        }
                    }
                    else if (carrierCount == 1)
                    {
                        sink.SubmitGoal(new GoalHintSpec
                        {
                            Kind = GoalHintKind.StackOnAlly,
                            TargetXZ = carrierPos[0],
                            TargetEntityId = carrierIds[0],
                            RadiusYalms = 4.8f,
                            TargetPartyMask = PartyBitMask.All8,
                            Weight = 5f,
                            StartSec = _ssStartSec,
                            EndSec = _ssEndSec,
                            IsMandatory = true
                        });
                    }
                    else
                    {
                        var slots = default(SlotCandidateBuffer8);
                        var slotAllowed = PartyBitMask.All8;
                        var selfPosBit = world.Player.PartyPosition != PartyPosition.None
                            ? world.Player.PartyPosition.ToMask()
                            : PartyPositionMask.None;
                        var myCarrierIdx = -1;
                        var hasGrouping = false;

                        for (var c = 0; c < carrierCount; c++)
                        {
                            if ((uint)carrierSlots[c] < 8u && carrierSlots[c] != selfSlot)
                                slotAllowed = slotAllowed.Without(carrierSlots[c]);

                            var resolved = PartyGroupHelper.TryResolveCarrierGroupMask(
                                PartyGroupingMode.LightParty,
                                carrierPartyPos[..carrierCount],
                                c,
                                out var groupMask);
                            if (resolved)
                            {
                                hasGrouping = true;
                                if (selfPosBit != PartyPositionMask.None && (groupMask & selfPosBit) != PartyPositionMask.None)
                                    myCarrierIdx = c;
                            }

                            slots[c] = new SlotCandidateSpec
                            {
                                SlotIndex = (byte)c,
                                AnchorXZ = carrierPos[c],
                                CoreRadiusYalms = 4.8f,
                                AllowedPositions = resolved ? groupMask : PartyPositionMask.All,
                                IsVitalSlot = true,
                                MinSoakers = 3,
                                MaxSoakers = 3
                            };
                        }

                        if (hasGrouping && myCarrierIdx >= 0)
                        {
                            for (var c = 0; c < carrierCount; c++)
                            {
                                if (c == myCarrierIdx)
                                    continue;
                                sink.SubmitHazard(HazardSpec.Circle(
                                    carrierPos[c],
                                    6f,
                                    hazStart,
                                    _ssEndSec,
                                    HazardCertainty.DeterministicStatic,
                                    carrierIds[c],
                                    AidAetherosote ^ (uint)(c + 1),
                                    dangerWeight: 2f,
                                    actionId: AidAetherosote));
                            }
                        }

                        sink.SubmitSlotAssignment(new SlotAssignmentSpec
                        {
                            RuleId = AidAetherosote,
                            StageIndex = 0,
                            Mode = SlotAssignmentMode.RoleBalancedPairStack,
                            SlotCount = (byte)carrierCount,
                            Slots = slots,
                            ResolveAtSec = _ssEndSec,
                            AllowedPartyMask = slotAllowed
                        });
                    }
                }
            }

            if (_spreadActive)
            {
                var spreadStart = DelayedStart(world.NowSec, _ssEndSec);
                for (var i = 0; i < world.Party.Length; i++)
                {
                    ref readonly var m = ref world.Party[i];
                    if (!m.IsAlive || m.Role == JobRole.Tank)
                        continue;
                    var isSelf = m.EntityId == world.Player.EntityId;
                    sink.SubmitHazard(HazardSpec.Circle(
                        m.PosXZ,
                        6f,
                        spreadStart,
                        _ssEndSec,
                        certainty: isSelf ? HazardCertainty.SelfOwnedDynamic : HazardCertainty.AllyOwnedDynamic,
                        ownerEntityId: m.EntityId,
                        id: AidAetherochar + (uint)i,
                        actionId: AidAetherochar));
                }
            }
        }
    }

    private sealed class Ex74LaterCarsComponent : EncounterComponent
    {
        private const uint AidDerailmentSiegeVisual5 = 45649u;
        private const uint AidDerailmentSiegeVisual6 = 45703u;
        private const uint AidDerailmentSiegeVisual7 = 45704u;
        private const uint AidDerailmentSiegeVisual8 = 45705u;
        private const uint AidDerailmentSiege1 = 45706u;
        private const uint AidDerailmentSiege2 = 45707u;
        private const uint AidDerail1 = 45711u;
        private const uint AidDerail2 = 45712u;
        private const uint AidThirdRailVisual = 45665u;
        private const uint AidThirdRail = 45666u;
        private const uint AidThunderousBreathFirstVisual = 45687u;
        private const uint AidThunderousBreathSecondVisual = 45688u;
        private const uint AidThunderousBreath = 45689u;
        private const uint AidHeadlightFirstVisual = 45690u;
        private const uint AidHeadlightSecond = 45691u;
        private const uint AidHeadlight = 45692u;
        private const uint IconPlummet = 499u;

        private const int MaxTowers = 8;
        private const int MaxPuddles = 16;
        private const int MaxPlummets = 8;

        private struct TowerEntry
        {
            public bool Active;
            public ulong CasterId;
            public Vector2 PosXZ;
            public float StartSec;
            public float EndSec;
        }

        private struct PuddleEntry
        {
            public bool Active;
            public ulong CasterId;
            public Vector2 PosXZ;
            public bool IsHigh;
            public float StartSec;
            public float EndSec;
        }

        private struct PlummetEntry
        {
            public bool Active;
            public ulong TargetId;
            public float StartSec;
            public float EndSec;
        }

        private readonly Ex74EncounterScript _script;
        private readonly Ex74ArenaChangesComponent _arena;
        private readonly TowerEntry[] _towers = new TowerEntry[MaxTowers];
        private readonly PuddleEntry[] _puddles = new PuddleEntry[MaxPuddles];
        private readonly PlummetEntry[] _plummets = new PlummetEntry[MaxPlummets];

        private bool _shockwaveActive;
        private float _shockwaveEndSec;

        private bool _derailActive;
        private Vector2 _derailOrigin;
        private float _derailFacing;
        private float _derailStartSec;
        private float _derailEndSec;

        private bool _thirdRailBaitActive;
        private float _thirdRailBaitEndSec;

        // Queue of up to 2 breathlight steps: true = air dangerous (ground safe), false = ground dangerous (air safe).
        private int _breathCount;
        private bool _breath0Air;
        private float _breath0StartSec;
        private float _breath0EndSec;
        private bool _breath1Air;
        private float _breath1StartSec;
        private float _breath1EndSec;

        public Ex74LaterCarsComponent(Ex74EncounterScript module, Ex74ArenaChangesComponent arena) : base(module)
        {
            _script = module;
            _arena = arena;
        }

        public override void Reset()
        {
            Array.Clear(_towers, 0, _towers.Length);
            Array.Clear(_puddles, 0, _puddles.Length);
            Array.Clear(_plummets, 0, _plummets.Length);
            _shockwaveActive = false;
            _derailActive = false;
            _thirdRailBaitActive = false;
            _breathCount = 0;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidShockwaveVisual);
            sink.RegisterOwnedActionId(AidShockwave);
            sink.RegisterOwnedActionId(AidDerailmentSiegeShell1);
            sink.RegisterOwnedActionId(AidDerailmentSiegeShell2);
            sink.RegisterOwnedActionId(AidDerailmentSiegeShell3);
            sink.RegisterOwnedActionId(AidDerailmentSiegeVisual5);
            sink.RegisterOwnedActionId(AidDerailmentSiegeVisual6);
            sink.RegisterOwnedActionId(AidDerailmentSiegeVisual7);
            sink.RegisterOwnedActionId(AidDerailmentSiegeVisual8);
            sink.RegisterOwnedActionId(AidDerailmentSiege1);
            sink.RegisterOwnedActionId(AidDerailmentSiege2);
            sink.RegisterOwnedActionId(AidDerailShell1);
            sink.RegisterOwnedActionId(AidDerailShell2);
            sink.RegisterOwnedActionId(AidDerailShell3);
            sink.RegisterOwnedActionId(AidDerail1);
            sink.RegisterOwnedActionId(AidDerail2);
            sink.RegisterOwnedActionId(AidThirdRailVisual);
            sink.RegisterOwnedActionId(AidThirdRail);
            sink.RegisterOwnedActionId(AidThunderousBreathFirstVisual);
            sink.RegisterOwnedActionId(AidThunderousBreathSecondVisual);
            sink.RegisterOwnedActionId(AidThunderousBreath);
            sink.RegisterOwnedActionId(AidHeadlightFirstVisual);
            sink.RegisterOwnedActionId(AidHeadlightSecond);
            sink.RegisterOwnedActionId(AidHeadlight);
            sink.RegisterOwnedActionId(AidPlummet);
            sink.RegisterOwnedHeadmarkerId(IconPlummet);
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            var endSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 5f;
            switch (cast.ActionId)
            {
                case AidDerailmentSiegeVisual5:
                case AidDerailmentSiegeVisual6:
                case AidDerailmentSiegeVisual7:
                case AidDerailmentSiegeVisual8:
                {
                    var defaultDur = cast.ActionId switch
                    {
                        AidDerailmentSiegeVisual5 => 10f,
                        AidDerailmentSiegeVisual6 => 11f,
                        AidDerailmentSiegeVisual7 => 12f,
                        _ => 13f
                    };
                    var towerEnd = cast.EndSec > nowSec ? cast.EndSec : nowSec + defaultDur;
                    AddTower(caster.EntityId, cast.HasLocation ? cast.LocationXZ : caster.PosXZ, nowSec, towerEnd);
                    break;
                }
                case AidDerail1:
                case AidDerail2:
                    _derailActive = true;
                    _derailOrigin = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
                    _derailFacing = cast.RotationRad;
                    _derailStartSec = nowSec;
                    _derailEndSec = endSec;
                    break;
                case AidThirdRail:
                    _thirdRailBaitActive = false;
                    AddPuddle(caster.EntityId, cast.HasLocation ? cast.LocationXZ : caster.PosXZ, caster.PositionYalms.Y > 4f, nowSec, endSec);
                    break;
                case AidThunderousBreathFirstVisual:
                    _breathCount = 2;
                    _breath0Air = false;
                    _breath0StartSec = nowSec;
                    _breath0EndSec = endSec + 1.1f;
                    _breath1Air = true;
                    _breath1StartSec = _breath0EndSec;
                    _breath1EndSec = endSec + 3.6f;
                    break;
                case AidHeadlightFirstVisual:
                    _breathCount = 2;
                    _breath0Air = true;
                    _breath0StartSec = nowSec;
                    _breath0EndSec = endSec + 1.1f;
                    _breath1Air = false;
                    _breath1StartSec = _breath0EndSec;
                    _breath1EndSec = endSec + 3.6f;
                    break;
                case AidPlummet:
                    AddPlummet(cast.TargetEntityId != 0UL ? cast.TargetEntityId : caster.EntityId, nowSec, endSec);
                    break;
            }
        }

        public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            switch (cast.ActionId)
            {
                case AidDerailmentSiegeVisual5:
                case AidDerailmentSiegeVisual6:
                case AidDerailmentSiegeVisual7:
                case AidDerailmentSiegeVisual8:
                    ClearTowerByCaster(caster.EntityId);
                    break;
                case AidDerail1:
                case AidDerail2:
                    _derailActive = false;
                    break;
                case AidThirdRail:
                    for (var i = 0; i < MaxPuddles; i++)
                    {
                        if (_puddles[i].Active && _puddles[i].CasterId == caster.EntityId)
                            _puddles[i].Active = false;
                    }
                    break;
                case AidPlummet:
                    for (var i = 0; i < MaxPlummets; i++)
                    {
                        if (_plummets[i].Active && _plummets[i].TargetId == cast.TargetEntityId)
                            _plummets[i].Active = false;
                    }
                    break;
            }
        }

        public override void OnCastCancelled(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId is AidDerailmentSiegeVisual5 or AidDerailmentSiegeVisual6 or AidDerailmentSiegeVisual7 or AidDerailmentSiegeVisual8)
                ClearTowerByCaster(caster.EntityId);
        }

        public override void OnEventIcon(in EncounterActor actor, uint iconId, ulong targetEntityId, float nowSec)
        {
            if (iconId == IconPlummet)
                AddPlummet(EncounterWorldView.ResolveIconTargetEntityId(in actor, targetEntityId), nowSec, nowSec + 5.0f);
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            switch (cast.ActionId)
            {
                case AidShockwaveVisual:
                    _shockwaveActive = true;
                    _shockwaveEndSec = nowSec + 5.7f;
                    break;
                case AidShockwave:
                    _shockwaveActive = false;
                    break;
                case AidThirdRailVisual:
                    _thirdRailBaitActive = true;
                    _thirdRailBaitEndSec = nowSec + 4.0f;
                    break;
                case AidDerailmentSiege2:
                    // Multi-hit tower: 45706 fires N-1 intermediate hits; clear only on final hit 45707 or cast finish.
                    Array.Clear(_towers, 0, _towers.Length);
                    break;
                case AidHeadlight:
                case AidThunderousBreath:
                    if (_breathCount == 2)
                    {
                        _breath0Air = _breath1Air;
                        _breath0StartSec = _breath1StartSec;
                        _breath0EndSec = _breath1EndSec;
                        _breathCount = 1;
                    }
                    else
                    {
                        _breathCount = 0;
                    }
                    break;
            }
        }

        public override void Update(in EncounterWorldView world)
        {
            if (_shockwaveActive && world.NowSec > _shockwaveEndSec + 1.0f)
                _shockwaveActive = false;
            if (_derailActive && world.NowSec > _derailEndSec + 0.5f)
                _derailActive = false;
            if (_thirdRailBaitActive && world.NowSec > _thirdRailBaitEndSec + 1.0f)
                _thirdRailBaitActive = false;
            if (_breathCount > 0 && world.NowSec > _breath0EndSec + 1.0f)
            {
                if (_breathCount == 2)
                {
                    _breath0Air = _breath1Air;
                    _breath0StartSec = _breath1StartSec;
                    _breath0EndSec = _breath1EndSec;
                    _breathCount = 1;
                }
                else
                {
                    _breathCount = 0;
                }
            }
            for (var i = 0; i < MaxPuddles; i++)
            {
                if (_puddles[i].Active && world.NowSec > _puddles[i].EndSec + 0.5f)
                    _puddles[i].Active = false;
            }
            for (var i = 0; i < MaxTowers; i++)
            {
                if (_towers[i].Active && world.NowSec > _towers[i].EndSec + 0.5f)
                    _towers[i].Active = false;
            }
            for (var i = 0; i < MaxPlummets; i++)
            {
                if (_plummets[i].Active && world.NowSec > _plummets[i].EndSec + 0.5f)
                    _plummets[i].Active = false;
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (_shockwaveActive)
            {
                sink.SubmitCombatHint(new CombatHintSpec
                {
                    Kind = CombatHintKind.Raidwide,
                    ActionOrStatusId = AidShockwave,
                    TriggerAtSec = _shockwaveEndSec,
                    Severity = 3,
                    HintCode = "shockwave",
                    TargetPartyMask = PartyBitMask.All8
                });
            }

            if (_derailActive && !_arena.IsLaunchpadActive)
            {
                sink.SubmitHazard(HazardSpec.Rect(
                    _derailOrigin,
                    _derailFacing,
                    30f,
                    10f,
                    DelayedStart(world.NowSec, _derailEndSec, 0.50f),
                    _derailEndSec,
                    id: AidDerail1,
                    dangerWeight: 2.5f,
                    actionId: AidDerail1));
            }

            // Towers (DerailmentSiege - 8-man stack tower)
            var slotCount = 0;
            var slots = default(SlotCandidateBuffer8);
            var towerResolveSec = 0f;
            var singleTowerPos = Vector2.Zero;
            var singleTowerStart = world.NowSec;
            for (var i = 0; i < MaxTowers && slotCount < 8; i++)
            {
                if (!_towers[i].Active)
                    continue;
                ref readonly var t = ref _towers[i];
                singleTowerPos = t.PosXZ;
                singleTowerStart = t.StartSec;
                slots[slotCount] = new SlotCandidateSpec
                {
                    SlotIndex = (byte)slotCount,
                    AnchorXZ = t.PosXZ,
                    CoreRadiusYalms = 5f,
                    IsVitalSlot = true,
                    AllowedPositions = PartyPositionMask.All
                };
                if (towerResolveSec == 0f || t.EndSec < towerResolveSec)
                    towerResolveSec = t.EndSec;
                slotCount++;
            }
            if (slotCount == 1)
            {
                sink.SubmitGoal(new GoalHintSpec
                {
                    Kind = GoalHintKind.SoakDisk,
                    TargetXZ = singleTowerPos,
                    RadiusYalms = 5f,
                    TargetPartyMask = PartyBitMask.All8,
                    Weight = 7f,
                    StartSec = singleTowerStart,
                    EndSec = towerResolveSec,
                    IsMandatory = true
                });
            }
            else if (slotCount >= 2)
            {
                var perTowerMin = (byte)Math.Clamp(8 / slotCount, 1, 8);
                for (var s = 0; s < slotCount; s++)
                {
                    slots[s] = slots[s] with
                    {
                        MinSoakers = perTowerMin,
                        MaxSoakers = 8
                    };
                }
                sink.SubmitSlotAssignment(new SlotAssignmentSpec
                {
                    RuleId = AidDerailmentSiegeVisual5,
                    StageIndex = 0,
                    Mode = SlotAssignmentMode.PriorityQueue,
                    SlotCount = (byte)slotCount,
                    Slots = slots,
                    ResolveAtSec = towerResolveSec,
                    AllowedPartyMask = PartyBitMask.All8
                });
            }

            // Elevation-scoped ThirdRail puddles
            var playerHigh = world.Player.PositionYalms.Y > 3.5f || world.HasStatus(world.Player.EntityId, SidUpHigh);
            for (var i = 0; i < MaxPuddles; i++)
            {
                if (!_puddles[i].Active)
                    continue;
                ref readonly var p = ref _puddles[i];
                if (p.IsHigh != playerHigh)
                    continue;
                sink.SubmitHazard(HazardSpec.Circle(
                    p.PosXZ,
                    4f,
                    DelayedStart(world.NowSec, p.EndSec),
                    p.EndSec,
                    id: AidThirdRail + (uint)i,
                    dangerWeight: 2.0f,
                    actionId: AidThirdRail));
            }

            if (_thirdRailBaitActive)
            {
                sink.SubmitRadarMarker(new RadarMarkerSpec
                {
                    Id = AidThirdRailVisual,
                    Kind = RadarMarkerKind.CircleRing,
                    PosXZ = world.Player.PosXZ,
                    RadiusYalms = 4f,
                    Label = "rail_bait",
                    ExpiresAtSec = _thirdRailBaitEndSec
                });
            }

            // Breathlight (Headlight = air dangerous / ground safe; ThunderousBreath = ground dangerous / air safe)
            if (_breathCount > 0)
            {
                sink.SubmitCombatHint(new CombatHintSpec
                {
                    Kind = CombatHintKind.Mitigation,
                    ActionOrStatusId = _breath0Air ? AidHeadlight : AidThunderousBreath,
                    TriggerAtSec = _breath0EndSec,
                    Severity = 3,
                    HintCode = _breath0Air ? "breathlight_ground_safe" : "breathlight_platform_safe",
                    TargetPartyMask = PartyBitMask.All8
                });

                if (_breath0Air)
                {
                    // Avoid portal entrances so player does not accidentally warp onto dangerous platform.
                    if (_arena.PortalCount >= 1)
                    {
                        sink.SubmitHazard(HazardSpec.Circle(
                            _arena.Portal0Entrance,
                            1.5f,
                            _breath0StartSec,
                            _breath0EndSec,
                            id: AidHeadlight + 1u,
                            dangerWeight: 2.5f,
                            actionId: AidHeadlight));
                    }
                    if (_arena.PortalCount >= 2)
                    {
                        sink.SubmitHazard(HazardSpec.Circle(
                            _arena.Portal1Entrance,
                            1.5f,
                            _breath0StartSec,
                            _breath0EndSec,
                            id: AidHeadlight + 2u,
                            dangerWeight: 2.5f,
                            actionId: AidHeadlight));
                    }
                    if (playerHigh)
                    {
                        EmitPlatformHazards(DelayedStart(world.NowSec, _breath0EndSec, 0.50f), _breath0EndSec, sink);
                    }
                }
                else
                {
                    // Ground dangerous -> guide player to portal center until confirmed high, then hold inside the platform.
                    if (!playerHigh && _arena.PortalCount > 0)
                    {
                        var portalPos = _arena.Portal0Entrance;
                        if (_arena.PortalCount >= 2 &&
                            Vector2.DistanceSquared(world.Player.PosXZ, _arena.Portal1Entrance) <
                            Vector2.DistanceSquared(world.Player.PosXZ, _arena.Portal0Entrance))
                        {
                            portalPos = _arena.Portal1Entrance;
                        }
                        sink.SubmitGoal(new GoalHintSpec
                        {
                            Kind = GoalHintKind.PointAnchor,
                            TargetXZ = portalPos,
                            RadiusYalms = 0.5f,
                            DeadbandYalms = 0.25f,
                            RequiresExactOccupancy = true,
                            TargetPartyMask = PartyBitMask.All8,
                            Weight = 10f,
                            StartSec = _breath0StartSec,
                            EndSec = _breath0EndSec,
                            IsMandatory = true
                        });
                    }
                    else if (playerHigh)
                    {
                        Vector2 safePlatformAnchor;
                        float deadband;
                        if (_arena.Car == 4u)
                        {
                            safePlatformAnchor = world.Player.PosXZ.X >= 100f
                                ? new Vector2(107.5f, 247.5f)
                                : new Vector2(92.5f, 252.5f);
                            deadband = 1.8f;
                        }
                        else if (_arena.Car == 6u)
                        {
                            safePlatformAnchor = new Vector2(92.5f, 348.0f);
                            deadband = 2.0f;
                        }
                        else
                        {
                            safePlatformAnchor = world.Player.PosXZ;
                            deadband = 1.5f;
                        }

                        sink.SubmitGoal(new GoalHintSpec
                        {
                            Kind = GoalHintKind.PointAnchor,
                            TargetXZ = safePlatformAnchor,
                            RadiusYalms = 2.0f,
                            DeadbandYalms = deadband,
                            TargetPartyMask = PartyBitMask.All8,
                            Weight = 8f,
                            StartSec = _breath0StartSec,
                            EndSec = _breath0EndSec,
                            IsMandatory = true
                        });
                    }
                }
            }

            // Plummet spread waves
            var selfHasPlummet = false;
            var selfPlummetEnd = 0f;
            for (var i = 0; i < MaxPlummets; i++)
            {
                if (!_plummets[i].Active)
                    continue;
                ref readonly var pl = ref _plummets[i];
                if (!world.TryFindActor(pl.TargetId, out var tgt))
                    continue;
                var isSelf = pl.TargetId == world.Player.EntityId;
                if (isSelf)
                {
                    selfHasPlummet = true;
                    selfPlummetEnd = pl.EndSec;
                }
                sink.SubmitHazard(HazardSpec.Circle(
                    tgt.PosXZ,
                    8f,
                    DelayedStart(world.NowSec, pl.EndSec),
                    pl.EndSec,
                    certainty: isSelf ? HazardCertainty.SelfOwnedDynamic : HazardCertainty.AllyOwnedDynamic,
                    ownerEntityId: pl.TargetId,
                    id: AidPlummet + (uint)i,
                    actionId: AidPlummet));
            }
            if (selfHasPlummet && slotCount == 0 && world.Player.PartyPosition != PartyPosition.None)
            {
                Vector2 spreadAnchor;
                var wmSlot = world.Player.PartyPosition switch
                {
                    PartyPosition.MT => 0,
                    PartyPosition.ST => 1,
                    PartyPosition.H2 => 2,
                    PartyPosition.H1 => 3,
                    PartyPosition.D4 => 4,
                    PartyPosition.D2 => 5,
                    PartyPosition.D1 => 6,
                    PartyPosition.D3 => 7,
                    _ => -1
                };
                if (_script._plummetWaymark && wmSlot >= 0 && world.TryGetWaymark(wmSlot, out var wmPos))
                {
                    var wmXZ = new Vector2(wmPos.X, wmPos.Z);
                    var activeCenter = _arena.CarCenterXZ;
                    var dxActive = MathF.Abs(wmXZ.X - activeCenter.X);
                    var dzActive = MathF.Abs(wmXZ.Y - activeCenter.Y);
                    if (dxActive > 12f || dzActive > 16f)
                    {
                        // Project Car 1 waymark delta onto the active train car so Car 2-6 waymarks stay inside bounds.
                        var delta = wmXZ - Ex74ArenaChangesComponent.ComputeCarCenter(1u);
                        wmXZ = (MathF.Abs(delta.X) <= 12f && MathF.Abs(delta.Y) <= 16f)
                            ? activeCenter + delta
                            : activeCenter + (PartyGroupHelper.GetStandardClockDirectionXZ(world.Player.PartyPosition) * 8.5f);
                    }
                    spreadAnchor = wmXZ;
                }
                else
                {
                    var dir = PartyGroupHelper.GetStandardClockDirectionXZ(world.Player.PartyPosition);
                    spreadAnchor = _arena.CarCenterXZ + (dir * 8.5f);
                }
                sink.SubmitGoal(new GoalHintSpec
                {
                    Kind = GoalHintKind.PointAnchor,
                    TargetXZ = spreadAnchor,
                    RadiusYalms = 2.0f,
                    TargetPartyMask = PartyBitMask.All8,
                    Weight = 1.8f,
                    StartSec = world.NowSec,
                    EndSec = selfPlummetEnd,
                    IsMandatory = false
                });
            }
        }

        private void EmitPlatformHazards(float startSec, float endSec, IMechanicSink sink)
        {
            if (_arena.Car == 4u)
            {
                sink.SubmitHazard(HazardSpec.Rect(new Vector2(107.5f, 245f), 0f, 10f, 2.5f, startSec, endSec, id: AidHeadlight + 10u, dangerWeight: 3f, actionId: AidHeadlight));
                sink.SubmitHazard(HazardSpec.Rect(new Vector2(92.5f, 250f), 0f, 14.5f, 2.5f, startSec, endSec, id: AidHeadlight + 11u, dangerWeight: 3f, actionId: AidHeadlight));
            }
            else if (_arena.Car == 6u)
            {
                sink.SubmitHazard(HazardSpec.Rect(new Vector2(92.5f, 345f), 0f, 19.5f, 2.5f, startSec, endSec, id: AidHeadlight + 12u, dangerWeight: 3f, actionId: AidHeadlight));
            }
        }

        private void AddTower(ulong casterId, Vector2 pos, float startSec, float endSec)
        {
            for (var i = 0; i < MaxTowers; i++)
            {
                if (_towers[i].Active && casterId != 0UL && _towers[i].CasterId == casterId)
                {
                    _towers[i].PosXZ = pos;
                    _towers[i].StartSec = startSec;
                    _towers[i].EndSec = endSec;
                    return;
                }
            }
            for (var i = 0; i < MaxTowers; i++)
            {
                if (!_towers[i].Active)
                {
                    _towers[i] = new TowerEntry { Active = true, CasterId = casterId, PosXZ = pos, StartSec = startSec, EndSec = endSec };
                    return;
                }
            }
        }

        private void ClearTowerByCaster(ulong casterId)
        {
            var matched = false;
            for (var i = 0; i < MaxTowers; i++)
            {
                if (_towers[i].Active && casterId != 0UL && _towers[i].CasterId == casterId)
                {
                    _towers[i].Active = false;
                    matched = true;
                }
            }
            if (!matched)
                Array.Clear(_towers, 0, _towers.Length);
        }

        private void AddPuddle(ulong casterId, Vector2 pos, bool isHigh, float startSec, float endSec)
        {
            for (var i = 0; i < MaxPuddles; i++)
            {
                if (!_puddles[i].Active)
                {
                    _puddles[i] = new PuddleEntry { Active = true, CasterId = casterId, PosXZ = pos, IsHigh = isHigh, StartSec = startSec, EndSec = endSec };
                    return;
                }
            }
        }

        private void AddPlummet(ulong targetId, float startSec, float endSec)
        {
            for (var i = 0; i < MaxPlummets; i++)
            {
                if (_plummets[i].Active && _plummets[i].TargetId == targetId)
                {
                    _plummets[i].StartSec = startSec;
                    _plummets[i].EndSec = endSec;
                    return;
                }
            }
            for (var i = 0; i < MaxPlummets; i++)
            {
                if (!_plummets[i].Active)
                {
                    _plummets[i] = new PlummetEntry { Active = true, TargetId = targetId, StartSec = startSec, EndSec = endSec };
                    return;
                }
            }
        }
    }

    private sealed class Ex74ArcaneRevelationComponent : EncounterComponent
    {
        private const uint AidHailOfThunderVisual1 = 45658u;
        private const uint AidHailOfThunderVisual2 = 45656u;
        private const uint AidHailOfThunderVisual3 = 45657u;
        private const uint AidHailOfThunder1 = 45713u;
        private const uint AidHyperconductivePlasma = 45714u;
        private const uint SidDesignatedConductor = 4719u;

        private static readonly Vector2[] Sources = [
            new(0f, -10f),
            new(-4.8f, 0f),
            new(0f, 10f),
            new(4.8f, 0f),
        ];

        private readonly Ex74EncounterScript _script;
        private bool _hasPrevIndicator;
        private Vector2 _prevIndicatorPos;
        private int _advance;
        private int _lastPos;
        private bool _aoeActive;
        private Vector2 _aoePos;
        private float _aoeStartSec;
        private float _aoeEndSec;

        private PartyBitMask _conductors;
        private int _stackQueueCount;
        private float _stackStartSec;
        private float _stackEndSec;
        private float _lastPlasmaResolveSec;

        public Ex74ArcaneRevelationComponent(Ex74EncounterScript module) : base(module)
        {
            _script = module;
        }

        public override void Reset()
        {
            _hasPrevIndicator = false;
            _advance = 0;
            _lastPos = 0;
            _aoeActive = false;
            _conductors = PartyBitMask.Empty;
            _stackQueueCount = 0;
            _lastPlasmaResolveSec = -10f;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidHailOfThunderVisual1);
            sink.RegisterOwnedActionId(AidHailOfThunderVisual2);
            sink.RegisterOwnedActionId(AidHailOfThunderVisual3);
            sink.RegisterOwnedActionId(AidHailOfThunder1);
            sink.RegisterOwnedActionId(AidHyperconductivePlasma);
        }

        public override void OnStatusGain(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
        {
            if (status.StatusId == SidDesignatedConductor && actor.PartySlot >= 0)
                _conductors = _conductors.With(actor.PartySlot);
        }

        public override void OnStatusLose(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
        {
            if (status.StatusId == SidDesignatedConductor && actor.PartySlot >= 0)
                _conductors = _conductors.Without(actor.PartySlot);
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            switch (cast.ActionId)
            {
                case AidHailOfThunderVisual2:
                    _advance = 2;
                    _aoeStartSec = nowSec;
                    _aoeEndSec = nowSec + 7.5f;
                    QueueConductorStack(nowSec, nowSec + 7.5f);
                    break;
                case AidHailOfThunderVisual3:
                    _advance = 3;
                    _aoeStartSec = nowSec;
                    _aoeEndSec = nowSec + 10.5f;
                    QueueConductorStack(nowSec, nowSec + 10.5f);
                    break;
                case AidHailOfThunderVisual1:
                    _advance = 4;
                    _aoeStartSec = nowSec;
                    _aoeEndSec = nowSec + 13.4f;
                    QueueConductorStack(nowSec, nowSec + 13.4f);
                    break;
                case AidHailOfThunder1:
                    _advance = 0;
                    _aoeActive = false;
                    break;
                case AidHyperconductivePlasma:
                    if (_stackQueueCount > 0 && nowSec - _lastPlasmaResolveSec > 0.5f)
                    {
                        _stackQueueCount--;
                        _lastPlasmaResolveSec = nowSec;
                    }
                    break;
            }
        }

        public override void Update(in EncounterWorldView world)
        {
            var found = false;
            var indPos = Vector2.Zero;
            for (var i = 0; i < world.Actors.Length; i++)
            {
                if (world.Actors[i].DataId == OidArcaneRevelation)
                {
                    indPos = world.Actors[i].PosXZ;
                    found = true;
                    break;
                }
            }

            if (found)
            {
                if (_advance != 0 && _hasPrevIndicator)
                {
                    var movement = indPos - _prevIndicatorPos;
                    if (movement.LengthSquared() > 1e-5f)
                    {
                        var center = world.Arena.CenterXZ;
                        var orthoL = new Vector2(movement.Y, -movement.X);
                        var toCenter = center - indPos;
                        var sign = MathF.Sign(Vector2.Dot(orthoL, toCenter));
                        _lastPos = ((_lastPos + _advance * sign) % 4 + 4) % 4;
                        _aoePos = center + Sources[_lastPos];
                        _aoeActive = true;
                        _advance = 0;
                    }
                }
                _prevIndicatorPos = indPos;
                _hasPrevIndicator = true;
            }

            if (_aoeActive && world.NowSec > _aoeEndSec + 0.5f)
                _aoeActive = false;
            if (_stackQueueCount > 0 && world.NowSec > _stackEndSec + 1.0f)
                _stackQueueCount = 0;
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (_aoeActive)
            {
                sink.SubmitHazard(HazardSpec.Circle(
                    _aoePos,
                    16f,
                    DelayedStart(world.NowSec, _aoeEndSec, 0.50f),
                    _aoeEndSec,
                    id: AidHailOfThunder1,
                    dangerWeight: 2.5f,
                    actionId: AidHailOfThunder1));
            }

            if (_stackQueueCount > 0 && !_conductors.IsEmpty)
            {
                Span<ulong> carrierIds = stackalloc ulong[4];
                Span<Vector2> carrierPos = stackalloc Vector2[4];
                Span<PartyPosition> carrierPartyPos = stackalloc PartyPosition[4];
                Span<int> carrierSlots = stackalloc int[4];
                Span<bool> carrierIsTank = stackalloc bool[4];
                var carrierCount = 0;
                var selfCarrierIdx = -1;
                var tankCarrierIdx = -1;
                var nonTankCarrierIdx = -1;
                var selfId = world.Player.EntityId;
                var selfSlot = world.PlayerSlot;

                for (var i = 0; i < world.Party.Length && carrierCount < 4; i++)
                {
                    ref readonly var m = ref world.Party[i];
                    var slot = m.PartySlot >= 0 ? m.PartySlot : i;
                    if (!m.IsAlive || !_conductors.Has(slot))
                        continue;
                    var isTank = m.Role == JobRole.Tank;
                    if (m.EntityId == selfId)
                        selfCarrierIdx = carrierCount;
                    if (isTank && tankCarrierIdx < 0)
                        tankCarrierIdx = carrierCount;
                    else if (!isTank && nonTankCarrierIdx < 0)
                        nonTankCarrierIdx = carrierCount;
                    carrierIds[carrierCount] = m.EntityId;
                    carrierPos[carrierCount] = m.PosXZ;
                    carrierPartyPos[carrierCount] = m.PartyPosition;
                    carrierSlots[carrierCount] = slot;
                    carrierIsTank[carrierCount] = isTank;
                    carrierCount++;
                }

                if (carrierCount > 0)
                {
                    var hazStart = MathF.Max(world.NowSec, _stackEndSec - 0.35f);
                    if (selfCarrierIdx >= 0)
                    {
                        sink.SubmitCombatHint(new CombatHintSpec
                        {
                            Kind = CombatHintKind.PersonalDamage,
                            TargetEntityId = selfId,
                            TargetPartyMask = PartyBitMask.All8,
                            ActionOrStatusId = AidHyperconductivePlasma,
                            TriggerAtSec = _stackEndSec,
                            Severity = 4,
                            HintCode = "stack_soak"
                        });
                        for (var c = 0; c < carrierCount; c++)
                        {
                            if (c == selfCarrierIdx)
                                continue;
                            sink.SubmitHazard(HazardSpec.Circle(
                                carrierPos[c],
                                13f,
                                hazStart,
                                _stackEndSec,
                                HazardCertainty.DeterministicStatic,
                                carrierIds[c],
                                AidHyperconductivePlasma ^ (uint)(c + 1),
                                dangerWeight: 2.5f,
                                actionId: AidHyperconductivePlasma));
                        }
                    }
                    else if (carrierCount == 1)
                    {
                        sink.SubmitGoal(new GoalHintSpec
                        {
                            Kind = GoalHintKind.StackOnAlly,
                            TargetXZ = carrierPos[0],
                            TargetEntityId = carrierIds[0],
                            RadiusYalms = 10f,
                            TargetPartyMask = PartyBitMask.All8,
                            Weight = 5f,
                            StartSec = _stackStartSec,
                            EndSec = _stackEndSec,
                            IsMandatory = true
                        });
                    }
                    else
                    {
                        const PartyPositionMask TanksMask = PartyPositionMask.MT | PartyPositionMask.ST;
                        const PartyPositionMask NonTanksMask =
                            PartyPositionMask.H1 | PartyPositionMask.H2 |
                            PartyPositionMask.D1 | PartyPositionMask.D2 |
                            PartyPositionMask.D3 | PartyPositionMask.D4;

                        var useTankAndSixSplit = !_script._arcaneRevForce44 && carrierCount == 2 && tankCarrierIdx >= 0 && nonTankCarrierIdx >= 0;
                        var slots = default(SlotCandidateBuffer8);
                        var slotAllowed = PartyBitMask.All8;
                        var selfIsTank = world.Player.Role == JobRole.Tank;
                        var selfPosBit = world.Player.PartyPosition != PartyPosition.None
                            ? world.Player.PartyPosition.ToMask()
                            : PartyPositionMask.None;
                        var myCarrierIdx = -1;
                        var hasGrouping = false;

                        for (var c = 0; c < carrierCount; c++)
                        {
                            if ((uint)carrierSlots[c] < 8u && carrierSlots[c] != selfSlot)
                                slotAllowed = slotAllowed.Without(carrierSlots[c]);

                            PartyPositionMask groupMask;
                            byte minS;
                            byte maxS;
                            if (useTankAndSixSplit)
                            {
                                hasGrouping = true;
                                if (carrierIsTank[c])
                                {
                                    groupMask = TanksMask;
                                    minS = 1;
                                    maxS = 1;
                                    if (selfIsTank)
                                        myCarrierIdx = c;
                                }
                                else
                                {
                                    groupMask = NonTanksMask;
                                    minS = 5;
                                    maxS = 5;
                                    if (!selfIsTank)
                                        myCarrierIdx = c;
                                }
                            }
                            else
                            {
                                var resolved = PartyGroupHelper.TryResolveCarrierGroupMask(
                                    PartyGroupingMode.LightParty,
                                    carrierPartyPos[..carrierCount],
                                    c,
                                    out groupMask);
                                if (resolved)
                                {
                                    hasGrouping = true;
                                    if (selfPosBit != PartyPositionMask.None && (groupMask & selfPosBit) != PartyPositionMask.None)
                                        myCarrierIdx = c;
                                }
                                minS = 3;
                                maxS = 3;
                            }

                            slots[c] = new SlotCandidateSpec
                            {
                                SlotIndex = (byte)c,
                                AnchorXZ = carrierPos[c],
                                CoreRadiusYalms = 10f,
                                AllowedPositions = groupMask,
                                IsVitalSlot = true,
                                MinSoakers = minS,
                                MaxSoakers = maxS
                            };
                        }

                        if (hasGrouping && myCarrierIdx >= 0)
                        {
                            for (var c = 0; c < carrierCount; c++)
                            {
                                if (c == myCarrierIdx)
                                    continue;
                                sink.SubmitHazard(HazardSpec.Circle(
                                    carrierPos[c],
                                    13f,
                                    hazStart,
                                    _stackEndSec,
                                    HazardCertainty.DeterministicStatic,
                                    carrierIds[c],
                                    AidHyperconductivePlasma ^ (uint)(c + 1),
                                    dangerWeight: 2.5f,
                                    actionId: AidHyperconductivePlasma));
                            }
                        }

                        sink.SubmitSlotAssignment(new SlotAssignmentSpec
                        {
                            RuleId = AidHyperconductivePlasma,
                            StageIndex = 0,
                            Mode = SlotAssignmentMode.PriorityQueue,
                            SlotCount = (byte)carrierCount,
                            Slots = slots,
                            ResolveAtSec = _stackEndSec,
                            AllowedPartyMask = slotAllowed
                        });
                    }
                }
            }
        }

        private void QueueConductorStack(float startSec, float endSec)
        {
            // Queue unconditionally so SID 4719 arriving slightly after 45656..45658 still resolves the stack cleanly.
            _stackQueueCount++;
            _stackStartSec = startSec;
            _stackEndSec = endSec;
        }
    }

    private sealed class Ex74ElectrayComponent : EncounterComponent
    {
        private const uint AidElectray1 = 45681u;
        private const uint AidElectray4 = 45682u;
        private const uint AidElectray2 = 45683u;
        private const uint AidElectray3 = 45686u;

        private const int MaxCasts = 16;

        private struct Entry
        {
            public bool Active;
            public ulong CasterId;
            public uint ActionId;
            public Vector2 OriginXZ;
            public float FacingRad;
            public float Length;
            public float StartSec;
            public float EndSec;
        }

        private readonly Ex74EncounterScript _script;
        private readonly Entry[] _entries = new Entry[MaxCasts];

        public Ex74ElectrayComponent(Ex74EncounterScript module) : base(module)
        {
            _script = module;
        }

        public override void Reset() => Array.Clear(_entries, 0, _entries.Length);

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidElectray1);
            sink.RegisterOwnedActionId(AidElectray4);
            sink.RegisterOwnedActionId(AidElectray2);
            sink.RegisterOwnedActionId(AidElectray3);
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            var len = cast.ActionId switch
            {
                AidElectray1 => 25f,
                AidElectray4 => 25f,
                AidElectray2 => 20f,
                AidElectray3 => 5f,
                _ => 0f
            };
            if (len <= 0f)
                return;

            for (var i = 0; i < MaxCasts; i++)
            {
                if (!_entries[i].Active)
                {
                    _entries[i] = new Entry
                    {
                        Active = true,
                        CasterId = caster.EntityId,
                        ActionId = cast.ActionId,
                        OriginXZ = cast.HasLocation ? cast.LocationXZ : caster.PosXZ,
                        FacingRad = cast.RotationRad,
                        Length = len,
                        StartSec = nowSec,
                        EndSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 7f
                    };
                    return;
                }
            }
        }

        public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId != AidElectray1 && cast.ActionId != AidElectray4 &&
                cast.ActionId != AidElectray2 && cast.ActionId != AidElectray3)
                return;

            for (var i = 0; i < MaxCasts; i++)
            {
                if (_entries[i].Active && _entries[i].CasterId == caster.EntityId)
                    _entries[i].Active = false;
            }
        }

        public override void Update(in EncounterWorldView world)
        {
            for (var i = 0; i < MaxCasts; i++)
            {
                if (_entries[i].Active && world.NowSec > _entries[i].EndSec + 0.5f)
                    _entries[i].Active = false;
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            var activeCount = 0;
            var earliestEnd = float.MaxValue;
            for (var i = 0; i < MaxCasts; i++)
            {
                if (!_entries[i].Active)
                    continue;
                ref readonly var e = ref _entries[i];
                activeCount++;
                if (e.EndSec < earliestEnd)
                    earliestEnd = e.EndSec;
                sink.SubmitHazard(HazardSpec.Rect(
                    e.OriginXZ,
                    e.FacingRad,
                    e.Length,
                    2.5f,
                    DelayedStart(world.NowSec, e.EndSec),
                    e.EndSec,
                    id: e.ActionId + (uint)i,
                    dangerWeight: 2.0f,
                    actionId: e.ActionId));
            }

            if (activeCount > 0 && world.Player.PartyPosition != PartyPosition.None)
            {
                var lpMask = PartyGroupHelper.ResolveLightPartyMask(world.Player.PartyPosition);
                if (lpMask != PartyPositionMask.None)
                {
                    var isG1 = (lpMask & PartyPositionMask.MT) != PartyPositionMask.None;
                    var offset = _script._electrayJpSides
                        ? new Vector2(isG1 ? -5.5f : 5.5f, 0f)
                        : (_script._electrayCnLpRows
                            ? new Vector2(0f, isG1 ? -4.5f : 4.5f)
                            : new Vector2(isG1 ? -3.5f : 3.5f, world.Player.Role is JobRole.Tank or JobRole.Healer ? -3.5f : 3.5f));
                    sink.SubmitGoal(new GoalHintSpec
                    {
                        Kind = GoalHintKind.PointAnchor,
                        TargetXZ = world.Arena.CenterXZ + offset,
                        RadiusYalms = 3.0f,
                        TargetPartyMask = PartyBitMask.All8,
                        Weight = 1.0f,
                        StartSec = world.NowSec,
                        EndSec = earliestEnd,
                        IsMandatory = false
                    });
                }
            }
        }
    }
}
