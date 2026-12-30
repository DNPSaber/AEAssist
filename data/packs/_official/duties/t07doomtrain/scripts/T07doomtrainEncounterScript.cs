using System;
using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.T07doomtrain;

/// <summary>
/// Hand-verified encounter script for Hell on Rails Normal ('t07doomtrain', T1307 / CFC 1076).
/// Built from Lumina Action/EventRange geometry (planmap.lgb cars 1-6) and community cross-checks.
/// Fixes frozen Car 1 ArenaBounds, adds Derailment Siege shared tower (45649, Omen 558 blind spot),
/// fixes Lightning Burst tankbuster (Icon 343 / 45660 / 45661) with helper-safe clear,
/// and leaves Omen-backed lines/cones/circles to AutoHazardSensor.
/// Zero EX-exclusive IDs (ex74).
/// </summary>
public sealed class T07doomtrainEncounterScript : EcsEncounterModule
{
    public const string Key = "t07doomtrain";
    public const uint MapTerritoryId = 1307u;

    private const ushort ModIdCarBounds = 10;
    private const short ModPrioCarBounds = 20;

    // Verified Normal primary actor OID (metadata.json primaryActorOid=18992; zero EX OIDs).
    public const uint OidDoomtrain = 0x4A30u;

    // Verified Normal ActionIds (Lumina 45618-45667; zero EX-exclusive 45668-45715 / 47527 IDs).
    public const uint AidLightningExpress = 45618u;       // Directional knockback 30y (CT=12, ER=70, XA=70, 6s)
    public const uint AidUnlimitedExpressVisual = 45623u; // Car transition / raidwide cast shell (CT=1, 5s)
    public const uint AidUnlimitedExpress = 45624u;       // Car transition / raidwide resolve (CT=12, ER=70, XA=70, 5.9s)
    public const uint AidThunderousBreath = 45635u;       // Full-car elevation-scoped line (ER=70, XA=70, Omen=249)
    public const uint AidRunawayTrainVisual = 45638u;     // Intermission transition shell (CT=1, 5s)
    public const uint AidShockwave = 45647u;              // Intermission raidwide hit (CT=2, ER=50, 0s)
    public const uint AidDerailmentSiegeShell = 45648u;   // Multi-hit shared tower cast shell (CT=1, 6s)
    public const uint AidDerailmentSiegeTower = 45649u;   // Multi-hit shared tower (CT=2, ER=5, 10s, Omen=558)
    public const uint AidLightningBurstShell = 45660u;    // Dual/AoE tankbuster shell (CT=1, 5s)
    public const uint AidLightningBurst = 45661u;         // Dual/AoE tankbuster resolve (CT=2, ER=5, 0.5s)
    public const uint AidWindpipeDrawIn = 45667u;         // Directional draw-in pull -20y (CT=12, ER=30, XA=20, 7s, Omen=719)

    // Shared tankbuster headmarker (verified with existing CFC 1076 script and cross-checked).
    public const uint IconLightningBurst = 343u;

    public static readonly ArenaBoundsSpec Car1Bounds = ArenaBoundsSpec.Rect(new Vector2(100f, 100f), 10f, 15f, 0f);
    public static readonly ArenaBoundsSpec Car2Bounds = ArenaBoundsSpec.Rect(new Vector2(100f, 150f), 10f, 15f, 0f);
    public static readonly ArenaBoundsSpec Car3Bounds = ArenaBoundsSpec.Rect(new Vector2(100f, 200f), 10f, 15f, 0f);
    public static readonly ArenaBoundsSpec Car4Bounds = ArenaBoundsSpec.Rect(new Vector2(100f, 250f), 10f, 15f, 0f);
    public static readonly ArenaBoundsSpec Car5Bounds = ArenaBoundsSpec.Rect(new Vector2(100f, 300f), 10f, 15f, 0f);
    public static readonly ArenaBoundsSpec Car6Bounds = ArenaBoundsSpec.Rect(new Vector2(100f, 350f), 10f, 15f, 0f);

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public T07doomtrainEncounterScript()
        : base(Car1Bounds)
    {
        RegisterComponents();
    }

    internal void SetArenaModifierSynced(
        ushort modifierId,
        short priority,
        ArenaModifierOp op,
        in ArenaBoundsSpec bounds,
        float requiredPlayerYBelow = float.NaN)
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

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Omen-backed lines/cones/circles (45619-45622, 45627, 45629-45633, 45637, 45643, 45654, 45659)
        // are intentionally left to AutoHazardSensor (which also covers previously missing 45630).
        b.BaseArena(Car1Bounds);
        b.Oid(OidDoomtrain, 10, isBoss: true);

        b.CombatHint(CombatHintKind.Raidwide, actionId: AidUnlimitedExpressVisual, statusId: 0u, severity: 3, hintCode: "unlimited_express");
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidUnlimitedExpress, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidThunderousBreath, statusId: 0u, severity: 3, hintCode: "thunderous_breath");
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidRunawayTrainVisual, statusId: 0u, severity: 3, hintCode: "intermission_start");
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidShockwave, statusId: 0u, severity: 3, hintCode: "shockwave");
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidDerailmentSiegeShell, statusId: 0u, severity: 3, hintCode: "derailment_siege");
        b.CombatHint(CombatHintKind.TankBuster, actionId: AidLightningBurstShell, statusId: 0u, severity: 4, hintCode: "lightning_burst");
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        ActivatePersistentComponent(new CarAndWindpipeComponent(this));
        ActivatePersistentComponent(new KnockbackComponent(
            this, AidLightningExpress, 30f,
            isRadial: false, ignoreImmunity: false, isDrawIn: false, stopAtWall: true));
        // Derailment Siege (45649, Omen 558): multi-hit shared soak tower (unsoaked penalty=45652).
        // AutoHazardSensor exempts Omen 558 (m0562_share_trap_o0g2); TowerComponent owns 45649 to emit the soak goal.
        ActivatePersistentComponent(new TowerComponent(
            this, AidDerailmentSiegeTower,
            defaultRadiusYalms: 5f, defaultMinSoakers: 1, defaultMaxSoakers: 8));
        // Lightning Burst (Icon 343 / 45661): tankbuster AoEs with helper-safe EventCast clearing via BaitAwayComponent.
        ActivatePersistentComponent(new BaitAwayComponent(
            this, HazardShape.Circle, 5f, 0f,
            actionId: AidLightningBurst, iconId: IconLightningBurst, tetherId: 0u,
            isTankBuster: true, defaultDurationSec: 5.6f));
    }

    private static ArenaBoundsSpec GetBoundsForCar(int car) => car switch
    {
        2 => Car2Bounds,
        3 => Car3Bounds,
        4 => Car4Bounds,
        5 => Car5Bounds,
        6 => Car6Bounds,
        _ => Car1Bounds
    };

    /// <summary>
    /// Tracks active train car (1-6, verified from Lumina planmap.lgb EventRange centers Z=100..350),
    /// dynamically switches ArenaBounds so cars 2-6 stay in-bounds, and emits Windpipe (45667) draw-in
    /// with Car 2 and Car 5 safe wall segments.
    /// </summary>
    private sealed class CarAndWindpipeComponent : EncounterComponent
    {
        private static readonly SafeWallSegment[] Car2Walls =
        [
            new SafeWallSegment(new Vector2(100.1f, 150.1f), new Vector2(104.9f, 150.1f)),
            new SafeWallSegment(new Vector2(95.1f, 160.1f), new Vector2(99.9f, 160.1f))
        ];
        private static readonly SafeWallSegment[] Car5Walls =
        [
            new SafeWallSegment(new Vector2(105.1f, 305.1f), new Vector2(109.9f, 305.1f))
        ];

        private readonly T07doomtrainEncounterScript _script;
        private int _car = 1;
        private int _appliedBoundsCar = 1;
        private bool _active;
        private Vector2 _originXZ;
        private float _dirRad;
        private float _startSec;
        private float _endSec;

        public CarAndWindpipeComponent(T07doomtrainEncounterScript module) : base(module)
        {
            _script = module;
        }

        public override ComponentLifetime Lifetime => ComponentLifetime.ModulePersistent;

        public override void Reset()
        {
            _car = 1;
            _active = false;
            _originXZ = Vector2.Zero;
            _dirRad = 0f;
            _startSec = 0f;
            _endSec = 0f;
            if (_appliedBoundsCar != 1)
            {
                _appliedBoundsCar = 1;
                _script.ClearArenaModifierSynced(ModIdCarBounds);
            }
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidWindpipeDrawIn);
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId != AidWindpipeDrawIn)
                return;
            _active = true;
            _originXZ = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
            _dirRad = cast.RotationRad;
            _startSec = nowSec;
            _endSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 7f;
        }

        public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == AidWindpipeDrawIn)
                _active = false;
            else if (cast.ActionId == AidUnlimitedExpress && _car < 6)
                _car++;
        }

        public override void Update(in EncounterWorldView world)
        {
            var py = world.Player.PosXZ.Y;
            var detectedCar = py >= 325f ? 6
                : py >= 275f ? 5
                : py >= 225f ? 4
                : py >= 175f ? 3
                : py >= 125f ? 2
                : 1;
            if (detectedCar != _car)
                _car = detectedCar;

            if (_car != _appliedBoundsCar)
            {
                _appliedBoundsCar = _car;
                if (_car == 1)
                {
                    _script.ClearArenaModifierSynced(ModIdCarBounds);
                }
                else
                {
                    var bounds = GetBoundsForCar(_car);
                    _script.SetArenaModifierSynced(
                        ModIdCarBounds, ModPrioCarBounds, ArenaModifierOp.ReplaceOuter, in bounds, float.NaN);
                }
            }

            if (_active && world.NowSec > _endSec + 0.5f)
                _active = false;
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (!_active)
                return;

            var buf = default(SafeWallSegmentBuffer8);
            byte count = 0;
            if (_car == 2)
            {
                buf[0] = Car2Walls[0];
                buf[1] = Car2Walls[1];
                count = 2;
            }
            else if (_car == 5)
            {
                buf[0] = Car5Walls[0];
                count = 1;
            }

            sink.SubmitKinematicsOverride(new KinematicsSpec
            {
                Kind = KinematicsKind.Knockback,
                OriginXZ = _originXZ,
                DirectionRad = _dirRad,
                DistanceYalms = -20f,
                StartSec = _startSec,
                EndSec = _endSec,
                IsRadial = false,
                ImmuneCanNegate = false,
                TargetPartyMask = PartyBitMask.All8,
                StopAtWall = count == 0,
                SafeWalls = buf,
                SafeWallCount = count
            });
        }
    }
}
