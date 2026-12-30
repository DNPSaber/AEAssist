using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.D14praetorium;

/// <summary>
/// Generated from BossModReborn CFC 16 for duty 'd14praetorium' (Territory 1044).
/// </summary>
public sealed class D14praetoriumEncounterScript : MultiBossEncounterScript
{
    public const string Key = "d14praetorium";
    public const uint MapTerritoryId = 1044u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public D14praetoriumEncounterScript()
    {
        RegisterBoss(new D141ColossusModule(), [0x3872u]);
        RegisterBoss(new D142NeroModule(), [0x3873u]);
        RegisterBoss(new D143GaiusModule(), [0x3875u]);
    }

    private sealed class D141ColossusModule : EncounterModule
    {
        // Source: data/duties/flows/1044.flow.json (boss_1_d141colossus, DataId 14450)
        public D141ColossusModule()
            : base(ArenaBoundsSpec.Circle(new Vector2(192f, 0f), 20f))
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            // Source: RealmReborn/Dungeon/D14Praetorium/D141Colossus.cs
            ActivatePersistentComponent(new SimpleAoeComponent(this, 28473u, HazardShape.Cone, 25f, 0.785f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 5.0f));
            ActivatePersistentComponent(new SpreadFromCastComponent(this, 28472u, 5f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 28470u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 9.0f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 28469u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 7.0f));
            ActivatePersistentComponent(new CombatHintsComponent(this, [
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 28474u, StatusId = 0u, Severity = 3, HintCode = "raidwide" },
            ]));
        }
    }

    private sealed class D142NeroModule : EncounterModule
    {
        private static readonly Vector2 ArenaCenterXZ = new(-164f, 0f);
        private static readonly ArenaBoundsSpec StartingBounds = ArenaBoundsSpec.Rect(ArenaCenterXZ, 29f, 29.6f);
        private static readonly ArenaBoundsSpec ClosedBounds = ArenaBoundsSpec.Circle(ArenaCenterXZ, 20f);

        public D142NeroModule()
            : base(StartingBounds)
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            // Source: RealmReborn/Dungeon/D14Praetorium/D142Nero.cs
            ActivatePersistentComponent(new NeroArenaChangeComponent(this));
            ActivatePersistentComponent(new AugmentedSufferingComponent(this));
            ActivatePersistentComponent(new AddsPriorityComponent(this, [0x3874u], priority: 1, reasonCode: "magitek_death_claw"));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 28481u, HazardShape.Circle, 7f, 0f, 0f, AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 3.5f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 28478u, HazardShape.Cone, 45f, 0.785f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 7.0f));
            ActivatePersistentComponent(new StackWithCastComponent(this, 28477u, 6f, isDonutStack: false, donutInnerRadiusYalms: 0f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 28482u, HazardShape.Cone, 7f, 1.047f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 3.0f));
            ActivatePersistentComponent(new CombatHintsComponent(this, [
                new CombatHintRule { Kind = CombatHintKind.TankBuster, ActionId = 28483u, StatusId = 0u, Severity = 4, HintCode = "tankbuster" },
            ]));
        }

        private sealed class NeroArenaChangeComponent(EncounterModule module) : EncounterComponent(module)
        {
            private bool _started;
            private bool _warningInit;
            private float _deadlineSec;

            public override void Reset()
            {
                _started = false;
                _warningInit = false;
                _deadlineSec = 0f;
                Module.ClearArenaModifier(10);
            }

            public override void OnMapEffect(in MapEffectEvent mapEffect)
            {
                if (mapEffect.Index == 0x00 && mapEffect.State == 0x00020001u)
                {
                    _started = true;
                    Module.SetArenaModifier(10, 20, ArenaModifierOp.ReplaceOuter, ClosedBounds);
                }
            }

            public override void Update(in EncounterWorldView world)
            {
                if (!_started && !_warningInit)
                {
                    _warningInit = true;
                    _deadlineSec = world.NowSec + 3.6f;
                }
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (_started || !_warningInit)
                    return;

                var endSec = MathF.Max(_deadlineSec, world.NowSec + 0.5f);
                var hazard = HazardSpec.Donut(ArenaCenterXZ, 20f, 35f, world.NowSec, endSec, id: 142001u);
                sink.SubmitHazard(in hazard);
            }
        }

        private sealed class AugmentedSufferingComponent(EncounterModule module) : EncounterComponent(module)
        {
            private const uint ActionId = 28476u;

            private bool _active;
            private ulong _casterId;
            private Vector2 _originXZ;
            private float _startSec;
            private float _endSec;

            public override void Reset()
            {
                _active = false;
                _casterId = 0UL;
                _originXZ = default;
                _startSec = 0f;
                _endSec = 0f;
            }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(ActionId);
            }

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId != ActionId)
                    return;
                _active = true;
                _casterId = caster.EntityId;
                _originXZ = caster.PosXZ;
                _startSec = nowSec;
                _endSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 5f;
            }

            public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == ActionId && caster.EntityId == _casterId)
                    _active = false;
            }

            public override void Update(in EncounterWorldView world)
            {
                if (!_active)
                    return;
                if (world.TryFindActor(_casterId, out var caster) && !caster.IsDead)
                    _originXZ = caster.PosXZ;
                if (world.NowSec > _endSec + 0.5f)
                    _active = false;
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (!_active)
                    return;

                var endSec = MathF.Max(_endSec, world.NowSec + 0.25f);
                sink.SubmitKinematicsOverride(new KinematicsSpec
                {
                    Kind = KinematicsKind.Knockback,
                    OriginXZ = _originXZ,
                    DistanceYalms = 12f,
                    StartSec = _startSec,
                    EndSec = endSec,
                    IsRadial = true,
                    ImmuneCanNegate = true,
                    TargetPartyMask = PartyBitMask.All8
                });

                // Match BMR SDInvertedCircle(Arena.Center, 8f) safe region while casting Augmented Suffering.
                sink.SubmitGoal(new GoalHintSpec
                {
                    Kind = GoalHintKind.SoakDisk,
                    TargetXZ = Module.CurrentBounds.CenterXZ,
                    RadiusYalms = 8f,
                    TargetPartyMask = PartyBitMask.All8,
                    Weight = 20f,
                    StartSec = _startSec,
                    EndSec = endSec,
                    DeadbandYalms = 0.5f,
                    IsMandatory = true,
                    RequiresExactOccupancy = false
                });
            }
        }
    }

    private sealed class D143GaiusModule : EncounterModule
    {
        public D143GaiusModule()
            : base(ArenaBoundsSpec.Rect(new Vector2(-562f, 220f), 14.5f, 19.5f, 0f))
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            // Source: RealmReborn/Dungeon/D14Praetorium/D143Gaius.cs
            ActivatePersistentComponent(new TerminusEstComponent(this));
            ActivatePersistentComponent(new AddEnrageComponent(this));
            ActivatePersistentComponent(new AddsPriorityComponent(this, [0x3877u], priority: 10, reasonCode: "phantom_gaius_add"));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 29052u, HazardShape.Circle, 8f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 5.0f));
            ActivatePersistentComponent(new StackWithCastComponent(this, 28493u, 6f, isDonutStack: false, donutInnerRadiusYalms: 0f));
            ActivatePersistentComponent(new SpreadFromCastComponent(this, 28492u, 5f));
            ActivatePersistentComponent(new CombatHintsComponent(this, [
                new CombatHintRule { Kind = CombatHintKind.TankBuster, ActionId = 28494u, StatusId = 0u, Severity = 4, HintCode = "tankbuster" },
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 28495u, StatusId = 0u, Severity = 3, HintCode = "raidwide" },
            ]));
        }

        private sealed class TerminusEstComponent(EncounterModule module) : EncounterComponent(module)
        {
            private const uint TerminusEstDataId = 0x3878u;
            private const uint TripleActionId = 28487u;
            private const uint QuintupleActionId = 28488u;
            private const int MaxEntries = 32;

            private struct Entry
            {
                public ulong EntityId;
                public Vector2 OriginXZ;
                public float FacingRad;
                public float EndSec;
            }

            private readonly Entry[] _entries = new Entry[MaxEntries];
            private int _count;

            public override void Reset()
            {
                Array.Clear(_entries, 0, _count);
                _count = 0;
            }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(TripleActionId);
                sink.RegisterOwnedActionId(QuintupleActionId);
            }

            public override void OnActorCreated(in EncounterActor actor, float nowSec)
            {
                if (actor.DataId != TerminusEstDataId || _count >= MaxEntries)
                    return;
                for (var i = 0; i < _count; i++)
                {
                    if (_entries[i].EntityId == actor.EntityId)
                        return;
                }
                _entries[_count++] = new Entry
                {
                    EntityId = actor.EntityId,
                    OriginXZ = actor.PosXZ,
                    FacingRad = actor.FacingRad,
                    EndSec = nowSec + 6f
                };
            }

            public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId is TripleActionId or QuintupleActionId)
                    Reset();
            }

            public override void Update(in EncounterWorldView world)
            {
                for (var i = _count - 1; i >= 0; i--)
                {
                    if (world.NowSec > _entries[i].EndSec + 3f)
                    {
                        _entries[i] = _entries[--_count];
                        _entries[_count] = default;
                        continue;
                    }
                    if (world.TryFindActor(_entries[i].EntityId, out var actor))
                    {
                        _entries[i].OriginXZ = actor.PosXZ;
                        _entries[i].FacingRad = actor.FacingRad;
                    }
                }
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                for (var i = 0; i < _count; i++)
                {
                    ref readonly var e = ref _entries[i];
                    var endSec = MathF.Max(e.EndSec, world.NowSec + 0.5f);
                    var hazard = HazardSpec.Rect(e.OriginXZ, e.FacingRad, 40f, 2f, world.NowSec, endSec, id: TripleActionId ^ (uint)i);
                    sink.SubmitHazard(in hazard);
                }
            }
        }

        private sealed class AddEnrageComponent(EncounterModule module) : EncounterComponent(module)
        {
            private const uint EnrageActionId = 28500u;
            private float _enrageSec;

            public override void Reset() => _enrageSec = 0f;

            public override void Update(in EncounterWorldView world)
            {
                if (!world.HasPrimaryBoss || world.PrimaryBoss.IsDead)
                {
                    _enrageSec = 0f;
                    return;
                }

                var targetable = world.PrimaryBoss.IsTargetable;
                if (_enrageSec <= 0f && !targetable)
                    _enrageSec = world.NowSec + 92.4f;
                else if (_enrageSec > 0f && targetable)
                    _enrageSec = 0f;
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (_enrageSec <= 0f)
                    return;

                sink.SubmitCombatHint(new CombatHintSpec
                {
                    Kind = CombatHintKind.Raidwide,
                    SourceEntityId = world.HasPrimaryBoss ? world.PrimaryBoss.EntityId : 0UL,
                    TargetPartyMask = PartyBitMask.All8,
                    ActionOrStatusId = EnrageActionId,
                    TriggerAtSec = _enrageSec,
                    Severity = 5,
                    HintCode = "add_phase_enrage"
                });
            }
        }
    }
}
