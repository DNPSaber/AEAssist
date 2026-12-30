using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.T10imdugud;

/// <summary>
/// Encounter script for The Final Coil of Bahamut - Turn 1 (t10imdugud, Territory 193 / CFC 107).
/// Cross-checked against Cactbot t10.ts/t10.txt, CN Lumina Action dump (2901-2921),
/// and T193 planmap.lgb/visualWallModels (w1b1_b3_ring1.mdl centered at (0, -300)).
/// Strictly isolated from T1-T5 (1220-1258), T6-T9 (1943-2180), and T11+ (2922+).
/// No unverified Boss/Add DataIds used.
/// </summary>
public sealed class T10imdugudEncounterScript : EncounterModule, IEncounterScript
{
    public const string Key = "t10imdugud";
    public const uint MapTerritoryId = 193u;

    private static readonly Vector2 ArenaCenter = new(0f, -300f);
    private const float ArenaRadiusYalms = 21.5f;

    public string DutyKey => Key;
    public uint TerritoryId => MapTerritoryId;

    public T10imdugudEncounterScript()
        : base(ArenaBoundsSpec.Circle(ArenaCenter, ArenaRadiusYalms))
    {
        RegisterComponents();
    }

    public void ApplyStrategy(DutyStrategySelection? selection) => ApplyStrategySelection(selection);
    public new void ResetRun() => base.ResetRun();
    protected override void OnInitializeComponents() => RegisterComponents();

    private void RegisterComponents()
    {
        // Spike Flail (2903u / 2917u): Lumina castSec=2.5s, castType=3, range=0, er=25, omen=3, ta=false.
        ActivatePersistentComponent(new SimpleAoeComponent(
            this, 2903u, HazardShape.Cone, 25f, 1.047f, 0f, AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 2.5f));
        ActivatePersistentComponent(new SimpleAoeComponent(
            this, 2917u, HazardShape.Cone, 25f, 1.047f, 0f, AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 2.5f));
        // Electrocharge / Electric Burst circle puddle (2908u): Lumina castSec=3.0s, castType=2, range=100, er=6.
        ActivatePersistentComponent(new SimpleAoeComponent(
            this, 2908u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 3f));
        // Heat Lightning spread (2912u): Lumina castSec=4.6s, castType=2, range=100, er=5.
        ActivatePersistentComponent(new SpreadFromCastComponent(this, 2912u, 5f, defaultDurationSec: 4.6f));
        // Wild Charge line stack (HM 0x001F = 31u -> 2907u / 0xB5B): Lumina castSec=3.0s, xAxisModifier=10 -> hw=5f.
        ActivatePersistentComponent(new LineStackComponent(
            this, iconId: 31u, resolveActionId: 2907u, lengthYalms: 50f, halfWidthYalms: 5f, durationSec: 5.5f));
        // Cyclonic Chaos tether (Tether 0x0015 = 21u -> 2913u/2914u).
        ActivatePersistentComponent(new CyclonicChaosComponent(this));
        // Prey marker (HM 0x001E = 30u -> Erratic Blaster 2904u/2905u/2906u).
        ActivatePersistentComponent(new ImdugudPreyComponent(this));
        // Tankbusters and raidwides verified in CN Lumina and Cactbot t10.txt.
        ActivatePersistentComponent(new CombatHintsComponent(this, [
            new CombatHintRule { Kind = CombatHintKind.TankBuster, ActionId = 2901u, StatusId = 0u, Severity = 4, HintCode = "crackle_hiss" },
            new CombatHintRule { Kind = CombatHintKind.TankBuster, ActionId = 2902u, StatusId = 0u, Severity = 4, HintCode = "critical_rip" },
            new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 2909u, StatusId = 0u, Severity = 3, HintCode = "electrocharge_phase" },
            new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 2910u, StatusId = 0u, Severity = 4, HintCode = "electric_burst" },
            new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 2911u, StatusId = 0u, Severity = 3, HintCode = "heat_lightning" },
            new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 2915u, StatusId = 0u, Severity = 4, HintCode = "electric_burst" },
            new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 2921u, StatusId = 0u, Severity = 4, HintCode = "electric_burst" },
        ]));
        // Explicit ownership for T10 instant variants (Crackle Hiss/Erratic Blaster/Static Discharge).
        ActivatePersistentComponent(new ImdugudOwnershipComponent(this));
    }

    /// <summary>Cyclonic Chaos (Tether 21u / 0x0015, Actions 2913u/2914u).</summary>
    private sealed class CyclonicChaosComponent(EncounterModule module) : EncounterComponent(module)
    {
        private const uint TetherCyclonic = 21u;
        private const uint AidCyclonicStart = 2913u;
        private const uint AidCyclonicResolve = 2914u;
        private const float RadiusYalms = 5f;
        private const float DurationSec = 6.5f;

        private bool _active;
        private ulong _targetId;
        private float _startSec;
        private float _endSec;

        public override void Reset()
        {
            _active = false;
            _targetId = 0UL;
            _startSec = 0f;
            _endSec = 0f;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedTetherId(TetherCyclonic);
            sink.RegisterOwnedActionId(AidCyclonicStart);
            sink.RegisterOwnedActionId(AidCyclonicResolve);
        }

        public override void OnTethered(in EncounterActor source, in ActorTetherEvent tether, float nowSec)
        {
            if (tether.TetherId != TetherCyclonic || tether.TargetEntityId == 0UL)
                return;
            _active = true;
            _targetId = tether.TargetEntityId;
            _startSec = nowSec;
            _endSec = nowSec + DurationSec;
        }

        public override void OnUntethered(in EncounterActor source, in ActorTetherEvent tether, float nowSec)
        {
            if (tether.TetherId != 0u && tether.TetherId != TetherCyclonic)
                return;
            if (tether.TargetEntityId == 0UL || tether.TargetEntityId == _targetId)
                Reset();
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == AidCyclonicResolve)
                Reset();
        }

        public override void Update(in EncounterWorldView world)
        {
            if (_active && world.NowSec > _endSec + 0.5f)
                Reset();
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (!_active || _targetId == 0UL)
                return;
            if (!world.TryFindActor(_targetId, out var target) || target.IsDead)
                return;

            sink.SubmitRadarMarker(new RadarMarkerSpec
            {
                Id = AidCyclonicResolve,
                Kind = RadarMarkerKind.CircleRing,
                PosXZ = target.PosXZ,
                RadiusYalms = RadiusYalms,
                Label = "CYCLONIC"
            });

            if (world.Player.EntityId != _targetId)
            {
                sink.SubmitGoal(new GoalHintSpec
                {
                    Kind = GoalHintKind.SoakDisk,
                    TargetXZ = target.PosXZ,
                    RadiusYalms = RadiusYalms,
                    TargetEntityId = _targetId,
                    TargetPartyMask = world.PlayerSlot >= 0 ? PartyBitMask.FromSlot(world.PlayerSlot) : PartyBitMask.All8,
                    Weight = 4f,
                    StartSec = _startSec,
                    EndSec = _endSec,
                    IsMandatory = false
                });
            }
        }
    }

    /// <summary>Prey marker (HM 30u / 0x001E -> Erratic Blaster 2904u/2905u/2906u).</summary>
    private sealed class ImdugudPreyComponent(EncounterModule module) : EncounterComponent(module)
    {
        private const uint IconPrey = 30u;
        private const uint AidErraticStart = 2904u;
        private const uint AidErraticHit = 2905u;
        private const uint AidElectricity = 2906u;
        private const float DurationSec = 6.0f;

        private bool _active;
        private ulong _targetId;
        private float _endSec;

        public override void Reset()
        {
            _active = false;
            _targetId = 0UL;
            _endSec = 0f;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedHeadmarkerId(IconPrey);
            sink.RegisterOwnedActionId(AidErraticStart);
            sink.RegisterOwnedActionId(AidErraticHit);
            sink.RegisterOwnedActionId(AidElectricity);
        }

        public override void OnEventIcon(in EncounterActor actor, uint iconId, ulong targetEntityId, float nowSec)
        {
            if (iconId != IconPrey || targetEntityId == 0UL)
                return;
            _active = true;
            _targetId = targetEntityId;
            _endSec = nowSec + DurationSec;
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId is AidErraticHit or AidElectricity)
                Reset();
        }

        public override void Update(in EncounterWorldView world)
        {
            if (_active && world.NowSec > _endSec + 0.5f)
                Reset();
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (!_active || _targetId == 0UL)
                return;
            if (!world.TryFindActor(_targetId, out var target) || target.IsDead)
                return;

            sink.SubmitRadarMarker(new RadarMarkerSpec
            {
                Id = AidErraticHit,
                Kind = RadarMarkerKind.CircleRing,
                PosXZ = target.PosXZ,
                RadiusYalms = 3f,
                Label = "PREY"
            });

            if (world.Player.EntityId == _targetId)
            {
                sink.SubmitCombatHint(new CombatHintSpec
                {
                    Kind = CombatHintKind.TankBuster,
                    TargetEntityId = _targetId,
                    TargetPartyMask = world.PlayerSlot >= 0 ? PartyBitMask.FromSlot(world.PlayerSlot) : PartyBitMask.All8,
                    ActionOrStatusId = AidErraticHit,
                    TriggerAtSec = _endSec,
                    Severity = 3,
                    HintCode = "prey_mitigate"
                });
            }
        }
    }

    /// <summary>Explicit ownership for T10 instant add/phase sub-actions (2916, 2918, 2919, 2920).</summary>
    private sealed class ImdugudOwnershipComponent(EncounterModule module) : EncounterComponent(module)
    {
        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(2916u);
            sink.RegisterOwnedActionId(2918u);
            sink.RegisterOwnedActionId(2919u);
            sink.RegisterOwnedActionId(2920u);
        }
    }
}
