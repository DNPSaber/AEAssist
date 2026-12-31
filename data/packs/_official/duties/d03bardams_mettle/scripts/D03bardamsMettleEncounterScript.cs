using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.D03bardamsMettle;

/// <summary>
/// Encounter script for Bardam's Mettle (CFC 240, Territory 1143).
/// Matched against BossModReborn Stormblood/Dungeon/D03BardamsMettle/*.cs.
/// </summary>
public sealed class D03bardamsMettleEncounterScript : MultiBossEncounterScript
{
    public const string Key = "d03bardams_mettle";
    public const uint MapTerritoryId = 1143u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public D03bardamsMettleEncounterScript()
    {
        RegisterBoss(new D033YolModule(), [0x1AA6u]);
        RegisterBoss(new D031GarulaModule(), [0x1A9Eu]);
        RegisterBoss(new D032HunterOfBardamModule(), [0x1AA5u]);
    }

    private sealed class D033YolModule : EncounterModule
    {
        private const uint BossDataId = 0x1AA6u;

        public D033YolModule()
            : base(ArenaBoundsSpec.Circle(new Vector2(24.0f, -475.7f), 19.0f))
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            // Source: Stormblood/Dungeon/D03BardamsMettle/D033Yol.cs
            // Prioritize wings and eagle adds over boss (BMR CalculateModuleAIHints).
            ActivatePersistentComponent(new AddsPriorityComponent(this, [0x1C0Bu, 0x1C0Au, 0x1AA7u], priority: 10));
            ActivatePersistentComponent(new FeatherSquallComponent(this));
            ActivatePersistentComponent(new SpreadFromIconComponent(this, 23u, 6f, durationSec: 5.4f, clearActionId: 7948u));
            ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Cone, 42.8f, 0.785f,
                actionId: 7951u, iconId: 16u, defaultDurationSec: 5.4f) { IconSourceDataId = BossDataId });
            ActivatePersistentComponent(new Gaze(this, 7949u, invertLookAt: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 7953u, HazardShape.Rect, 40.5f, 1f, 0f, AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 2.5f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 7954u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 2.5f));
            ActivatePersistentComponent(new CombatHintsComponent(this, [
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 7946u, StatusId = 0u, Severity = 3, HintCode = "raidwide" },
            ]));
        }

        /// <summary>Tracks Yol's dive charge triggered by timeline event 0x1E43 off-center.</summary>
        private sealed class FeatherSquallComponent : EncounterComponent
        {
            private const uint AidFeatherSquall = 7950u;
            private static readonly Vector2 CenterPos = new(24f, -475.5f);

            private bool _active;
            private Vector2 _originXZ;
            private float _facingRad;
            private float _startSec;
            private float _endSec;

            public FeatherSquallComponent(EncounterModule module) : base(module) { }

            public override void Reset() => _active = false;

            public override void RegisterOwnedIds(IMechanicSink sink) => sink.RegisterOwnedActionId(AidFeatherSquall);

            public override void OnActorPlayActionTimeline(in EncounterActor actor, ushort timelineId, float nowSec)
            {
                if (timelineId == 0x1E43 && actor.DataId == BossDataId && Vector2.DistanceSquared(actor.PosXZ, CenterPos) > 1f)
                {
                    _active = true;
                    _originXZ = actor.PosXZ;
                    _facingRad = actor.FacingRad;
                    _startSec = nowSec;
                    _endSec = nowSec + 6.7f;
                }
            }

            public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == AidFeatherSquall)
                    _active = false;
            }

            public override void Update(in EncounterWorldView world)
            {
                if (_active && world.NowSec > _endSec + 0.5f)
                    _active = false;
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (!_active)
                    return;
                var spec = HazardSpec.Rect(_originXZ, _facingRad, 42.8f, 3f, _startSec, _endSec, id: AidFeatherSquall, actionId: AidFeatherSquall, dangerWeight: 2f);
                sink.SubmitHazard(in spec);
            }
        }
    }

    private sealed class D031GarulaModule : EncounterModule
    {
        public D031GarulaModule()
            : base(ArenaBoundsSpec.Circle(new Vector2(3.9f, 248.7f), 24.5f))
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            // Source: Stormblood/Dungeon/D03BardamsMettle/D031Garula.cs
            ActivatePersistentComponent(new SimpleAoeComponent(this, 9394u, HazardShape.Circle, 3.7f, 0f, 0f, AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 3.0f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 7932u, HazardShape.Rect, 20f, 4f, 0f, AoeOriginSource.SourceActor, isChargeRect: true, defaultDurationSec: 4.5f));
            ActivatePersistentComponent(new RushChargeComponent(this));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 9395u, HazardShape.Cone, 29.15f, 1.047f, 0f, AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 5.5f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 7927u, HazardShape.Cone, 13f, 1.047f, 0f, AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 2.5f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 7955u, HazardShape.Circle, 3f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 1.5f));
        }

        /// <summary>Garula's Rush charge tether: clears when boss stops casting, keeps target at >=23y and others out of line.</summary>
        private sealed class RushChargeComponent : EncounterComponent
        {
            private const uint AidRush = 7929u;
            private const uint TetherRush = 10u;
            private const float HalfWidth = 4f;
            private const float MinDistance = 23f;

            private bool _active;
            private bool _castStarted;
            private ulong _sourceId;
            private ulong _targetId;
            private float _startSec;
            private float _endSec;

            public RushChargeComponent(EncounterModule module) : base(module) { }

            public override void Reset()
            {
                _active = false;
                _castStarted = false;
                _sourceId = 0UL;
                _targetId = 0UL;
            }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(AidRush);
                sink.RegisterOwnedTetherId(TetherRush);
            }

            public override void OnTethered(in EncounterActor source, in ActorTetherEvent tether, float nowSec)
            {
                if (tether.TetherId == TetherRush)
                {
                    _active = true;
                    _sourceId = source.EntityId;
                    _targetId = tether.TargetEntityId;
                    _startSec = nowSec;
                    _endSec = nowSec + 10.1f;
                }
            }

            public override void OnUntethered(in EncounterActor source, in ActorTetherEvent tether, float nowSec)
            {
                if (!_active || _castStarted || (tether.TetherId != 0u && tether.TetherId != TetherRush))
                    return;
                if (_sourceId != 0UL && source.EntityId != _sourceId
                    && (tether.TargetEntityId == 0UL || tether.TargetEntityId != _targetId)
                    && source.EntityId != _targetId)
                    return;
                _endSec = MathF.Min(_endSec, nowSec + 0.5f);
            }

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId != AidRush)
                    return;
                _active = true;
                _castStarted = true;
                _sourceId = caster.EntityId;
                if (cast.TargetEntityId != 0UL)
                    _targetId = cast.TargetEntityId;
                _startSec = nowSec;
                _endSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 10.1f;
            }

            public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == AidRush)
                    Reset();
            }

            public override void Update(in EncounterWorldView world)
            {
                if (!_active)
                    return;
                if (world.NowSec > _endSec + 0.5f)
                {
                    Reset();
                    return;
                }
                if (_castStarted && world.HasPrimaryBoss && !world.PrimaryBoss.IsCasting)
                    Reset();
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (!_active || _targetId == 0UL)
                    return;
                if (!world.TryFindActor(_sourceId, out var boss) && !world.HasPrimaryBoss)
                    return;
                if (boss.EntityId == 0UL)
                    boss = world.PrimaryBoss;

                if (_targetId == world.Player.EntityId)
                {
                    // Distance-falloff charge: keep targeted player >= 23y away from boss.
                    var spec = HazardSpec.Circle(boss.PosXZ, MinDistance, _startSec, _endSec, id: AidRush, actionId: AidRush, dangerWeight: 2f);
                    sink.SubmitHazard(in spec);
                    return;
                }

                if (!world.TryFindActor(_targetId, out var target) || target.IsDead)
                    return;
                var delta = target.PosXZ - boss.PosXZ;
                var len = delta.Length();
                if (len <= 0.1f)
                    return;
                var facing = MechanicsMath.FacingFromDirection(delta);
                var rect = HazardSpec.Rect(boss.PosXZ, facing, len, HalfWidth, _startSec, _endSec, id: AidRush, actionId: AidRush, dangerWeight: 2f);
                sink.SubmitHazard(in rect);
            }
        }
    }

    private sealed class D032HunterOfBardamModule : EncounterModule
    {
        public D032HunterOfBardamModule()
            : base(ArenaBoundsSpec.Circle(new Vector2(-28.5f, -14.2f), 19.5f))
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            // Source: Stormblood/Dungeon/D03BardamsMettle/D032HunterOfBardam.cs
            ActivatePersistentComponent(new HunterOfBardamForbiddenComponent(this));
            ActivatePersistentComponent(new MeteorImpactLoSComponent(this));
            ActivatePersistentComponent(new HeavyStrikeComponent(this));
            ActivatePersistentComponent(new TremblorComponent(this));
            ActivatePersistentComponent(new ChasingAoeComponent(this, 9597u, 9598u, 4f, intervalSec: 1.5f, numHits: 9, iconId: 197u));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 7934u, HazardShape.Circle, 5f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 4.0f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 9600u, HazardShape.Circle, 9f, 0f, 0f, AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 4.0f));
            ActivatePersistentComponent(new TowerComponent(this, 7937u, defaultRadiusYalms: 3f, defaultMinSoakers: 1, defaultMaxSoakers: 1));
            ActivatePersistentComponent(new StackWithIconComponent(this, 58u, 9601u, 20f, durationSec: 3.5f, isDonutStack: true, donutInnerRadiusYalms: 10f));
            ActivatePersistentComponent(new Gaze(this, 7940u, invertLookAt: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 9599u, HazardShape.Rect, 46.25f, 2.5f, 0f, AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 2.5f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 9597u, HazardShape.Circle, 4f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 4.0f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 9598u, HazardShape.Circle, 4f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 1.5f));
        }

        /// <summary>Forbids attacking all targets during the Hunter of Bardam trial.</summary>
        private sealed class HunterOfBardamForbiddenComponent(EncounterModule module) : EncounterComponent(module)
        {
            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                sink.SubmitPriorityTarget(new PriorityTargetSpec
                {
                    EntityId = 0UL,
                    DataId = 0u,
                    Kind = PriorityTargetKind.Forbidden,
                    Priority = 100,
                    ReasonCode = "hunter_of_bardam_forbidden"
                });
            }
        }

        /// <summary>MeteorImpact (9602): LoS behind StarShard (0x1F4A) only when exactly one shard survives.</summary>
        private sealed class MeteorImpactLoSComponent : EncounterComponent
        {
            private const uint AidMeteorImpact = 9602u;
            private const uint StarShardDataId = 0x1F4Au;
            private const float MaxRange = 50f;

            private bool _active;
            private ulong _casterId;
            private Vector2 _originXZ;
            private float _startSec;
            private float _endSec;

            public MeteorImpactLoSComponent(EncounterModule module) : base(module) { }

            public override void Reset()
            {
                _active = false;
                _casterId = 0UL;
            }

            public override void RegisterOwnedIds(IMechanicSink sink) => sink.RegisterOwnedActionId(AidMeteorImpact);

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId != AidMeteorImpact)
                    return;
                _active = true;
                _casterId = caster.EntityId;
                _originXZ = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
                _endSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 30f;
                _startSec = MathF.Max(nowSec, _endSec - 0.35f);
            }

            public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == AidMeteorImpact)
                    _active = false;
            }

            public override void Update(in EncounterWorldView world)
            {
                if (_active && world.NowSec > _endSec + 0.5f)
                    _active = false;
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (!_active)
                    return;

                var aliveCount = 0;
                Vector2 shardPos = default;
                var shardRadius = 2.4f;
                for (var i = 0; i < world.Actors.Length; i++)
                {
                    ref readonly var actor = ref world.Actors[i];
                    if (actor.DataId != StarShardDataId || actor.IsDead)
                        continue;
                    aliveCount++;
                    if (aliveCount == 1)
                    {
                        shardPos = actor.PosXZ;
                        shardRadius = actor.HitboxRadius > 0.1f ? actor.HitboxRadius : 2.4f;
                    }
                    else
                    {
                        // BMR only activates the LoS safezone once exactly 1 surviving StarShard remains.
                        return;
                    }
                }

                if (aliveCount != 1)
                    return;

                var blockers = default(LineOfSightBlockerBuffer16);
                blockers[0] = new LineOfSightBlocker(shardPos, shardRadius);
                var spec = new LineOfSightShelterSpec
                {
                    Id = AidMeteorImpact,
                    Mode = LineOfSightMode.Radial,
                    OriginXZ = _originXZ,
                    MaxRangeYalms = MaxRange,
                    StartSec = _startSec,
                    EndSec = _endSec,
                    SafeInsideHitbox = false,
                    BlockersImpassable = true,
                    DangerWeight = 6f,
                    OwnerEntityId = _casterId,
                    TargetPartyMask = PartyBitMask.All8,
                    Blockers = blockers,
                    BlockerCount = 1
                };
                sink.SubmitLineOfSightShelter(in spec);
            }
        }

        /// <summary>HeavyStrike (9591 -> 9592/9593/9594): 270-degree concentric cone then two donut sectors.</summary>
        private sealed class HeavyStrikeComponent : EncounterComponent
        {
            private const uint AidHeavyStrike = 9591u;
            private const uint AidHeavyStrike1 = 9592u;
            private const uint AidHeavyStrike2 = 9593u;
            private const uint AidHeavyStrike3 = 9594u;
            private const float HalfAngleRad = 135f * (MathF.PI / 180f);
            private const int MaxSequences = 4;

            private struct Seq
            {
                public uint Sequence;
                public int Step;
                public Vector2 OriginXZ;
                public float FacingRad;
                public float EndSec;
            }

            private readonly Seq[] _seqs = new Seq[MaxSequences];
            private int _count;
            private uint _sequence;

            public HeavyStrikeComponent(EncounterModule module) : base(module) { }

            public override void Reset()
            {
                Array.Clear(_seqs, 0, _count);
                _count = 0;
                _sequence = 0;
            }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(AidHeavyStrike);
                sink.RegisterOwnedActionId(AidHeavyStrike1);
                sink.RegisterOwnedActionId(AidHeavyStrike2);
                sink.RegisterOwnedActionId(AidHeavyStrike3);
            }

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId != AidHeavyStrike || _count >= MaxSequences)
                    return;
                _seqs[_count++] = new Seq
                {
                    Sequence = ++_sequence,
                    Step = 0,
                    OriginXZ = cast.HasLocation ? cast.LocationXZ : caster.PosXZ,
                    FacingRad = cast.RotationRad,
                    EndSec = (cast.EndSec > nowSec ? cast.EndSec : nowSec + 4f) + 1.0f
                };
            }

            public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                var order = cast.ActionId switch
                {
                    AidHeavyStrike1 => 0,
                    AidHeavyStrike2 => 1,
                    AidHeavyStrike3 => 2,
                    _ => -1
                };
                if (order < 0)
                    return;

                var pos = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
                for (var i = _count - 1; i >= 0; i--)
                {
                    if (_seqs[i].Step != order || Vector2.DistanceSquared(_seqs[i].OriginXZ, pos) > 25f)
                        continue;
                    if (order >= 2)
                    {
                        RemoveAt(i);
                    }
                    else
                    {
                        _seqs[i].Step = order + 1;
                        _seqs[i].OriginXZ = pos;
                        _seqs[i].FacingRad = cast.RotationRad;
                        _seqs[i].EndSec = nowSec + 1.3f;
                    }
                    return;
                }
            }

            public override void Update(in EncounterWorldView world)
            {
                for (var i = _count - 1; i >= 0; i--)
                {
                    if (world.NowSec > _seqs[i].EndSec + 1.5f)
                        RemoveAt(i);
                }
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                for (var i = 0; i < _count; i++)
                {
                    ref readonly var s = ref _seqs[i];
                    var start = MathF.Max(world.NowSec, s.EndSec - 0.5f);
                    if (s.Step == 0)
                    {
                        var cone = HazardSpec.Cone(s.OriginXZ, s.FacingRad, 6.5f, HalfAngleRad, start, s.EndSec, id: HazardSpec.InstanceId(AidHeavyStrike1, s.Sequence), actionId: AidHeavyStrike1);
                        sink.SubmitHazard(in cone);
                    }
                    else
                    {
                        var inner = s.Step == 1 ? 6.5f : 12.5f;
                        var outer = s.Step == 1 ? 12.5f : 18.5f;
                        var id = s.Step == 1 ? AidHeavyStrike2 : AidHeavyStrike3;
                        var sector = new HazardSpec
                        {
                            Id = HazardSpec.InstanceId(id, s.Sequence),
                            ActionId = id,
                            Shape = HazardShape.DonutSector,
                            Certainty = HazardCertainty.DeterministicStatic,
                            OriginXZ = s.OriginXZ,
                            FacingRad = s.FacingRad,
                            Param1 = outer,
                            Param2 = inner,
                            Param3 = HalfAngleRad,
                            TargetPartyMask = PartyBitMask.All8,
                            StartSec = start,
                            EndSec = s.EndSec,
                            DangerWeight = 1f
                        };
                        sink.SubmitHazard(in sector);
                    }
                }
            }

            private void RemoveAt(int index)
            {
                var rem = _count - index - 1;
                if (rem > 0)
                    Array.Copy(_seqs, index + 1, _seqs, index, rem);
                _seqs[--_count] = default;
            }
        }

        /// <summary>Tremblor (9596 -> 9595) concentric circle/donut sequence plus standalone final donut fallback.</summary>
        private sealed class TremblorComponent : EncounterComponent
        {
            private const uint AidTremblor1 = 9596u;
            private const uint AidTremblor2 = 9595u;

            private int _step = -1;
            private Vector2 _seqOriginXZ;
            private float _seqEndSec;

            private bool _standaloneActive;
            private Vector2 _standaloneOriginXZ;
            private float _standaloneEndSec;

            public TremblorComponent(EncounterModule module) : base(module) { }

            public override void Reset()
            {
                _step = -1;
                _standaloneActive = false;
            }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(AidTremblor1);
                sink.RegisterOwnedActionId(AidTremblor2);
            }

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == AidTremblor1)
                {
                    _step = 0;
                    _seqOriginXZ = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
                    _seqEndSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 4f;
                }
                else if (cast.ActionId == AidTremblor2)
                {
                    _standaloneActive = true;
                    _standaloneOriginXZ = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
                    _standaloneEndSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 4f;
                }
            }

            public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == AidTremblor1 && _step == 0)
                {
                    _step = 1;
                    _seqOriginXZ = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
                    _seqEndSec = nowSec + 1.5f;
                }
                else if (cast.ActionId == AidTremblor2)
                {
                    _standaloneActive = false;
                    if (_step == 1)
                        _step = -1;
                }
            }

            public override void Update(in EncounterWorldView world)
            {
                if (_step >= 0 && world.NowSec > _seqEndSec + 1.5f)
                    _step = -1;
                if (_standaloneActive && world.NowSec > _standaloneEndSec + 0.5f)
                    _standaloneActive = false;
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (_step == 0)
                {
                    var spec = HazardSpec.Circle(_seqOriginXZ, 10f, world.NowSec, _seqEndSec, id: AidTremblor1, actionId: AidTremblor1);
                    sink.SubmitHazard(in spec);
                }
                else if (_step == 1)
                {
                    var spec = HazardSpec.Donut(_seqOriginXZ, 10f, 20f, world.NowSec, _seqEndSec, id: AidTremblor2, actionId: AidTremblor2);
                    sink.SubmitHazard(in spec);
                }
                else if (_standaloneActive)
                {
                    var spec = HazardSpec.Donut(_standaloneOriginXZ, 10f, 20f, world.NowSec, _standaloneEndSec, id: AidTremblor2, actionId: AidTremblor2);
                    sink.SubmitHazard(in spec);
                }
            }
        }
    }
}
