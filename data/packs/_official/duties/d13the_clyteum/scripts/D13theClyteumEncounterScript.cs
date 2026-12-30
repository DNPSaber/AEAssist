using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.D13theClyteum;

/// <summary>
/// Generated from BossModReborn CFC 1011 for duty 'd13the_clyteum' (Territory 1345).
/// </summary>
public sealed class D13theClyteumEncounterScript : MultiBossEncounterScript
{
    public const string Key = "d13the_clyteum";
    public const uint MapTerritoryId = 1345u;
    private const uint ChortDataId = 0x4C3Fu;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public D13theClyteumEncounterScript()
    {
        RegisterBoss(new D131EyeOfTheScorpionModule(), [0x4C2Cu]);
        RegisterBoss(new D132ChortModule(), [ChortDataId]);
        RegisterBoss(new D133MalphasModule(), [0x4C28u]);
    }

    private sealed class D131EyeOfTheScorpionModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public D131EyeOfTheScorpionModule()
            : base(ArenaBoundsSpec.Rect(new Vector2(-615f, 575f), 20f, 20f))
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Dawntrail/Dungeon/D13TheClyteum/D131EyeoftheScorpion.cs
            b.BaseArena(ArenaBoundsSpec.Rect(new Vector2(-615f, 575f), 20f, 20f));
            b.StayMoveStatus(5191u, StatusFactPolarity.Pyretic);
            b.CombatHint(CombatHintKind.Raidwide, actionId: 48896u, severity: 3, hintCode: "raidwide");
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new MotionTrackerComponent(this));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 48898u, HazardShape.Circle, 5f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 3f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 50177u, HazardShape.Cone, 70f, 0.873f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 8.5f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 50178u, HazardShape.Cone, 70f, 0.873f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 8.5f));
            ActivatePersistentComponent(new SpreadFromCastComponent(this, 48899u, 6f, suppressHeadmarkerId: 139u, defaultDurationSec: 5f));
            ActivatePersistentComponent(new StackWithCastComponent(this, 48901u, 6f, isDonutStack: false, donutInnerRadiusYalms: 0f, defaultDurationSec: 5f));
        }

        private sealed class MotionTrackerComponent : EncounterComponent
        {
            private const uint OidMotionScanner = 0x4C2Du;
            private const uint SidMotionSensor = 5191u;
            private const uint HeadmarkerCleared = 136u;
            private ulong _beamEntityId;
            private ulong _clearedBeamEntityId;
            private Vector2 _beamPosXZ;
            private bool _playerInBeam;

            public MotionTrackerComponent(EncounterModule module) : base(module) { }

            public override void Reset()
            {
                _beamEntityId = 0UL;
                _clearedBeamEntityId = 0UL;
                _playerInBeam = false;
            }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedHeadmarkerId(HeadmarkerCleared);
            }

            public override void OnActorRenderFlagsChanged(in EncounterActor actor, uint oldFlags, uint newFlags, float nowSec)
            {
                if (actor.DataId != OidMotionScanner)
                    return;

                if (newFlags == 0u)
                {
                    _beamEntityId = actor.EntityId;
                    _clearedBeamEntityId = 0UL;
                }
                else if (newFlags == 16384u && _beamEntityId == actor.EntityId)
                {
                    _beamEntityId = 0UL;
                    _clearedBeamEntityId = 0UL;
                    _playerInBeam = false;
                }
            }

            public override void OnStatusGain(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
            {
                if (actor.IsLocalPlayer && status.StatusId == SidMotionSensor)
                    _clearedBeamEntityId = 0UL;
            }

            public override void OnStatusLose(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
            {
                if (actor.IsLocalPlayer && status.StatusId == SidMotionSensor)
                {
                    _clearedBeamEntityId = _beamEntityId;
                    _playerInBeam = false;
                }
            }

            public override void OnActorDestroyed(in EncounterActor actor, float nowSec)
            {
                if (actor.EntityId == _beamEntityId)
                {
                    _beamEntityId = 0UL;
                    _clearedBeamEntityId = 0UL;
                    _playerInBeam = false;
                }
            }

            public override void OnActorDeath(in EncounterActor actor, float nowSec)
            {
                if (actor.EntityId == _beamEntityId)
                {
                    _beamEntityId = 0UL;
                    _clearedBeamEntityId = 0UL;
                    _playerInBeam = false;
                }
            }

            public override void Update(in EncounterWorldView world)
            {
                _playerInBeam = false;
                if (_beamEntityId == 0UL || _beamEntityId == _clearedBeamEntityId || !world.TryFindActor(_beamEntityId, out var beam))
                    return;

                _beamPosXZ = beam.PosXZ;
                var dir = MechanicsMath.DirectionFromFacing(beam.FacingRad);
                var side = new Vector2(-dir.Y, dir.X);
                var rel = world.Player.PosXZ - beam.PosXZ;
                var forward = Vector2.Dot(rel, dir);
                var lateral = MathF.Abs(Vector2.Dot(rel, side));
                // Matches BMR InRect(pos, rot, front=10f, back=10f, halfWidth=20f).
                _playerInBeam = forward >= -10f && forward <= 10f && lateral <= 20f;
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (!_playerInBeam)
                    return;

                var selfMask = world.PlayerSlot >= 0 ? PartyBitMask.FromSlot(world.PlayerSlot) : PartyBitMask.All8;
                sink.SubmitKinematicsOverride(new KinematicsSpec
                {
                    Kind = KinematicsKind.Pyretic,
                    OriginXZ = _beamPosXZ,
                    StartSec = world.NowSec,
                    EndSec = world.NowSec + 0.5f,
                    TargetPartyMask = selfMask
                });
            }
        }
    }

    private sealed class D132ChortModule : EncounterModule
    {
        private static readonly Vector2 ArenaCenter = new(660f, -141f);
        private const float FloorRadius = 20f;
        private const float SafeRadius = 15f;

        // Admit pulls on the outer floor while keeping planned positions inside the bleed ring.
        public D132ChortModule()
            : base(ArenaBoundsSpec.Circle(ArenaCenter, FloorRadius,
                edgeInsetYalms: FloorRadius - SafeRadius + ArenaBoundsSpec.DefaultEdgeInsetYalms))
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            // Source: Dawntrail/Dungeon/D13TheClyteum/D132Chort.cs
            ActivatePersistentComponent(new BleedingRingComponent(this));
            ActivatePersistentComponent(new BodyWeightExorcismGoalComponent(this));
            ActivatePersistentComponent(new BodyweightTowerComponent(this));
            ActivatePersistentComponent(new SpreadFromIconComponent(this, 558u, 5f, durationSec: 5f, clearActionId: 48885u));
            ActivatePersistentComponent(new StackWithCastComponent(this, 48887u, 6f, isDonutStack: false, donutInnerRadiusYalms: 0f, defaultDurationSec: 5f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 50361u, HazardShape.Cone, 50f, 1.047f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 5f));
            ActivatePersistentComponent(new KnockbackComponent(this, 48878u, 8f, isRadial: true, ignoreImmunity: false, isDrawIn: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 50400u, HazardShape.Rect, 40f, 8f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 3f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 48876u, HazardShape.Rect, 40f, 8f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 3f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 48871u, HazardShape.Rect, 40f, 4f, 0f, AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 5f));
            ActivatePersistentComponent(new CombatHintsComponent(this, [
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 50408u, StatusId = 0u, Severity = 3, HintCode = "raidwide" },
            ]));
        }

        private sealed class BleedingRingComponent : EncounterComponent
        {
            private const byte RingIndex = 0x0B;
            private const uint StandingInBleed = 3077u;
            private bool _ringActive;
            private bool _enteredFloor;

            public BleedingRingComponent(EncounterModule module) : base(module) { }

            public override void Reset()
            {
                _ringActive = false;
                _enteredFloor = false;
                Module.ClearArenaModifier(RingIndex);
            }

            public override void OnMapEffect(in MapEffectEvent mapEffect)
            {
                if (mapEffect.Index != RingIndex)
                    return;

                if (mapEffect.State == 0x00020001u)
                    _ringActive = true;
                else if (mapEffect.State == 0x00080004u)
                {
                    _ringActive = false;
                    Module.ClearArenaModifier(RingIndex);
                }
            }

            public override void Update(in EncounterWorldView world)
            {
                if (!world.Player.InCombat)
                {
                    if (_enteredFloor)
                    {
                        _enteredFloor = false;
                        Module.ClearArenaModifier(RingIndex);
                    }

                    // The ring can remain active while the rest of the party is fighting.
                    if (world.HasPrimaryBoss && world.PrimaryBoss is { DataId: ChortDataId, InCombat: false })
                        _ringActive = false;
                    return;
                }

                if (Module.CurrentBounds.HalfWidthOrRadius <= SafeRadius)
                    return;

                // Late arrivals need one frame on the full floor before the arena gate can follow a shrink.
                var distanceSq = Vector2.DistanceSquared(world.Player.PosXZ, ArenaCenter);
                if (!_enteredFloor)
                {
                    _enteredFloor = distanceSq <= FloorRadius * FloorRadius;
                    return;
                }

                if (_ringActive || (distanceSq >= SafeRadius * SafeRadius && world.HasStatus(world.Player.EntityId, StandingInBleed)))
                    Module.SetArenaModifier(RingIndex, 10, ArenaModifierOp.ReplaceOuter, ArenaBoundsSpec.Circle(ArenaCenter, SafeRadius));
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (!_ringActive || !world.Player.InCombat || !world.Player.IsAlive || Module.CurrentBounds.HalfWidthOrRadius > SafeRadius)
                    return;

                // The map effect can precede the player's bleed status.
                var distanceSq = Vector2.DistanceSquared(world.Player.PosXZ, ArenaCenter);
                if (distanceSq > SafeRadius * SafeRadius && distanceSq <= FloorRadius * FloorRadius)
                    sink.SubmitHazard(HazardSpec.Donut(ArenaCenter, SafeRadius, FloorRadius,
                        world.NowSec, world.NowSec + 1f, id: RingIndex, actionId: 0u));
            }
        }

        private sealed class BodyWeightExorcismGoalComponent : EncounterComponent
        {
            private const uint AidBodyweightExorcism1 = 48878u;
            private bool _active;
            private Vector2 _originXZ;
            private float _endSec;

            public BodyWeightExorcismGoalComponent(EncounterModule module) : base(module) { }

            public override void Reset() => _active = false;

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId != AidBodyweightExorcism1)
                    return;
                _active = true;
                _originXZ = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
                _endSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 2.8f;
            }

            public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == AidBodyweightExorcism1)
                    _active = false;
            }

            public override void Update(in EncounterWorldView world)
            {
                if (_active && world.NowSec > _endSec + 0.15f)
                    _active = false;
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (!_active)
                    return;
                sink.SubmitGoal(new GoalHintSpec
                {
                    Kind = GoalHintKind.PointAnchor,
                    TargetXZ = _originXZ,
                    RadiusYalms = 7f,
                    TargetPartyMask = PartyBitMask.All8,
                    Weight = 6f,
                    StartSec = world.NowSec,
                    EndSec = _endSec,
                    DeadbandYalms = 6f,
                    IsMandatory = false,
                    RequiresExactOccupancy = false
                });
            }
        }

        private sealed class BodyweightTowerComponent : EncounterComponent
        {
            private const uint AidTower = 48882u;
            private const int MaxTowers = 8;

            private struct TowerEntry
            {
                public ulong CasterId;
                public Vector2 PosXZ;
                public float EndSec;
            }

            private readonly TowerEntry[] _entries = new TowerEntry[MaxTowers];
            private int _count;

            public BodyweightTowerComponent(EncounterModule module) : base(module) { }

            public override void Reset() => _count = 0;

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(AidTower);
            }

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId != AidTower || _count >= MaxTowers)
                    return;
                _entries[_count++] = new TowerEntry
                {
                    CasterId = caster.EntityId,
                    PosXZ = cast.HasLocation ? cast.LocationXZ : caster.PosXZ,
                    EndSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 6f
                };
            }

            public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId != AidTower)
                    return;
                for (var i = _count - 1; i >= 0; i--)
                {
                    if (_entries[i].CasterId != caster.EntityId)
                        continue;
                    for (var j = i + 1; j < _count; j++)
                        _entries[j - 1] = _entries[j];
                    _entries[--_count] = default;
                    return;
                }
            }

            public override void Update(in EncounterWorldView world)
            {
                for (var i = _count - 1; i >= 0; i--)
                {
                    if (world.NowSec > _entries[i].EndSec + 0.15f)
                    {
                        for (var j = i + 1; j < _count; j++)
                            _entries[j - 1] = _entries[j];
                        _entries[--_count] = default;
                    }
                }
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (_count == 0)
                    return;

                // Expose only the earliest-activating tower so AI soaks in sequence.
                var nextIdx = 0;
                for (var i = 1; i < _count; i++)
                {
                    if (_entries[i].EndSec < _entries[nextIdx].EndSec)
                        nextIdx = i;
                }

                ref readonly var t = ref _entries[nextIdx];
                sink.SubmitGoal(new GoalHintSpec
                {
                    Kind = GoalHintKind.SoakDisk,
                    TargetXZ = t.PosXZ,
                    RadiusYalms = 4f,
                    TargetPartyMask = PartyBitMask.All8,
                    Weight = 5f,
                    StartSec = world.NowSec,
                    EndSec = t.EndSec,
                    IsMandatory = true
                });
            }
        }
    }

    private sealed class D133MalphasModule : EncounterModule
    {
        public D133MalphasModule()
            : base(ArenaBoundsSpec.Circle(new Vector2(760f, -803f), 20f))
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            // Source: Dawntrail/Dungeon/D13TheClyteum/D133Malphas.cs
            ActivatePersistentComponent(new StringUpComponent(this));
            ActivatePersistentComponent(new SpreadFromCastComponent(this, 48928u, 5f, defaultDurationSec: 5f));
            ActivatePersistentComponent(new StackWithCastComponent(this, 48930u, 6f, isDonutStack: false, donutInnerRadiusYalms: 0f, defaultDurationSec: 5f));
            ActivatePersistentComponent(new SpreadFromCastComponent(this, 50314u, 6f, suppressHeadmarkerId: 344u, defaultDurationSec: 5f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 48935u, HazardShape.Circle, 7f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 6.5f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 48940u, HazardShape.Circle, 7f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 14.5f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 48937u, HazardShape.Cone, 60f, 0.262f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 6.5f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 48943u, HazardShape.Cone, 60f, 0.262f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 14.5f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 48933u, HazardShape.Rect, 80f, 2f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 3f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 50313u, HazardShape.Cone, 30f, 1.571f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 5f));
            ActivatePersistentComponent(new CombatHintsComponent(this, [
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 48920u, StatusId = 0u, Severity = 3, HintCode = "raidwide" },
            ]));
        }

        private sealed class StringUpComponent : EncounterComponent
        {
            private const uint AidStringUp = 48931u;
            private bool _active;
            private float _startSec;
            private float _endSec;

            public StringUpComponent(EncounterModule module) : base(module) { }

            public override void Reset() => _active = false;

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(AidStringUp);
                sink.RegisterOwnedHeadmarkerId(706u);
                sink.RegisterOwnedHeadmarkerId(136u);
            }

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId != AidStringUp)
                    return;
                _active = true;
                _startSec = nowSec;
                _endSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 5f;
            }

            public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == AidStringUp)
                    _active = false;
            }

            public override void Update(in EncounterWorldView world)
            {
                if (_active && world.NowSec > _endSec + 0.15f)
                    _active = false;
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (!_active)
                    return;
                sink.SubmitKinematicsOverride(new KinematicsSpec
                {
                    Kind = KinematicsKind.Freezing,
                    OriginXZ = world.Player.PosXZ,
                    StartSec = _startSec,
                    EndSec = _endSec,
                    TargetPartyMask = PartyBitMask.All8
                });
            }
        }
    }
}
