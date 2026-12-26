using System.Numerics;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.Criticalengagement1346;

public sealed partial class Criticalengagement1346EncounterScript
{
    private sealed class FTMN1TwoHeadedAevisModule : EncounterModule
    {
        public FTMN1TwoHeadedAevisModule()
            : base(ArenaBoundsSpec.Rect(new Vector2(-900f, 700f), 20f, 20f))
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            // Source: Dawntrail/Foray/ForkedTowerMagic/Normal/FTMN1TwoHeadedAevis/FTMN1TwoHeadedAevis.cs
            var lip = new LightningIcePoisonComponent(this);
            var hypo = new HypothermalCombustionShockComponent(this);
            var storm = new StormsBreathComponent(this);
            var hissing = new HissingRepriseComponent(this, storm);
            lip.Hissing = hissing;
            hypo.Hissing = hissing;
            storm.Hissing = hissing;

            ActivatePersistentComponent(hissing);
            ActivatePersistentComponent(storm);
            ActivatePersistentComponent(lip);
            ActivatePersistentComponent(hypo);
            ActivatePersistentComponent(new BlazeLoopComponent(this));
            ActivatePersistentComponent(new ThunderfrostTempestComponent(this));
            ActivatePersistentComponent(new BuffetComponent(this));
            ActivatePersistentComponent(new SpreadFromCastComponent(this, 47748u, 6f));
            ActivatePersistentComponent(new SpreadFromCastComponent(this, 47747u, 6f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 49720u, HazardShape.Rect, 60f, 2.5f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 50658u, HazardShape.Rect, 40f, 5f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
        }

        private sealed class HissingRepriseComponent : EncounterComponent
        {
            private const uint EasterlyStatus = 5403u;
            private const uint WesterlyStatus = 5404u;
            private const uint BuffetEast = 49724u;
            private const uint BuffetWest = 49725u;

            private readonly StormsBreathComponent _storm;
            private bool _east;
            private bool _west;
            private float _activation;

            public HissingRepriseComponent(EncounterModule module, StormsBreathComponent storm) : base(module)
            {
                _storm = storm;
            }

            public bool IsActiveForPlayer => _east || _west;

            public override void Reset()
            {
                _east = false;
                _west = false;
                _activation = 0f;
            }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(BuffetEast);
                sink.RegisterOwnedActionId(BuffetWest);
            }

            public override void OnStatusGain(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
            {
                if (!actor.IsPlayer)
                    return;
                if (status.StatusId == EasterlyStatus)
                {
                    _east = true;
                    _west = false;
                    _activation = nowSec + MathF.Max(0.5f, status.RemainingSec);
                }
                else if (status.StatusId == WesterlyStatus)
                {
                    _west = true;
                    _east = false;
                    _activation = nowSec + MathF.Max(0.5f, status.RemainingSec);
                }
            }

            public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId is BuffetEast or BuffetWest)
                {
                    _east = false;
                    _west = false;
                    _activation = 0f;
                }
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (!_east && !_west)
                    return;
                var center = Module.CurrentBounds.CenterXZ;
                var origin = new Vector2(_east ? -880f : -920f, center.Y);
                var dirRad = _east ? -1.5707964f : 1.5707964f;
                if (!world.HasKnockbackImmunity(world.Player.EntityId, MathF.Max(0f, _activation - world.NowSec)))
                {
                    sink.SubmitKinematicsOverride(new KinematicsSpec
                    {
                        Kind = KinematicsKind.Knockback,
                        OriginXZ = origin,
                        DirectionRad = dirRad,
                        DistanceYalms = 21f,
                        IsRadial = false,
                        ImmuneCanNegate = true,
                        StartSec = world.NowSec,
                        EndSec = _activation,
                        TargetPartyMask = world.PlayerSlot >= 0 ? PartyBitMask.FromSlot(world.PlayerSlot) : PartyBitMask.All8
                    });
                }
                if (_storm.HasActive)
                {
                    sink.SubmitGoal(new GoalHintSpec
                    {
                        Kind = GoalHintKind.PointAnchor,
                        TargetXZ = center,
                        RadiusYalms = 5f,
                        Weight = 5f,
                        StartSec = world.NowSec,
                        EndSec = _activation
                    });
                }
            }
        }

        private sealed class StormsBreathComponent : EncounterComponent
        {
            private const uint CastId = 47613u;
            public HissingRepriseComponent? Hissing;
            private bool _active;
            private float _activation;

            public bool HasActive => _active;

            public StormsBreathComponent(EncounterModule module) : base(module) { }

            public override void Reset()
            {
                _active = false;
                _activation = 0f;
            }

            public override void RegisterOwnedIds(IMechanicSink sink) => sink.RegisterOwnedActionId(CastId);

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId != CastId)
                    return;
                _active = true;
                _activation = cast.EndSec > nowSec ? cast.EndSec : nowSec + 8f;
            }

            public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == CastId)
                    _active = false;
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (!_active || (Hissing is not null && Hissing.IsActiveForPlayer))
                    return;
                if (world.HasKnockbackImmunity(world.Player.EntityId, MathF.Max(0f, _activation - world.NowSec)))
                    return;
                // Slightly larger radius (19y) keeps knockback landing well inside the square arena.
                sink.SubmitKinematicsOverride(new KinematicsSpec
                {
                    Kind = KinematicsKind.Knockback,
                    OriginXZ = Module.CurrentBounds.CenterXZ,
                    DistanceYalms = 19f,
                    IsRadial = true,
                    ImmuneCanNegate = true,
                    StartSec = world.NowSec,
                    EndSec = _activation,
                    TargetPartyMask = PartyBitMask.All8
                });
            }
        }

        private sealed class LightningIcePoisonComponent : EncounterComponent
        {
            private const uint PoisonId = 47617u;
            private const uint LightningId = 50697u;
            private const uint IceId = 50698u;
            public HissingRepriseComponent? Hissing;
            private readonly TimedHazard[] _aoes = new TimedHazard[12];
            private int _count;

            public LightningIcePoisonComponent(EncounterModule module) : base(module) { }

            public override void Reset() => _count = 0;

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(PoisonId);
                sink.RegisterOwnedActionId(LightningId);
                sink.RegisterOwnedActionId(IceId);
            }

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId is not (PoisonId or LightningId or IceId) || _count >= _aoes.Length)
                    return;
                _aoes[_count++] = new TimedHazard
                {
                    OwnerId = caster.EntityId,
                    OriginXZ = cast.HasLocation ? cast.LocationXZ : caster.PosXZ,
                    Param1 = cast.ActionId == PoisonId ? 18f : 15f,
                    ActivationSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 8f,
                    Id = cast.ActionId
                };
            }

            public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId is not (PoisonId or LightningId or IceId))
                    return;
                for (var i = _count - 1; i >= 0; i--)
                {
                    if (_aoes[i].OwnerId == caster.EntityId)
                    {
                        RemoveAt(_aoes, ref _count, i);
                        return;
                    }
                }
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (_count == 0 || (Hissing is not null && Hissing.IsActiveForPlayer))
                    return;
                for (var i = 0; i < _count; i++)
                {
                    ref readonly var a = ref _aoes[i];
                    var spec = HazardSpec.Circle(a.OriginXZ, a.Param1, world.NowSec, a.ActivationSec, id: a.Id + (uint)i, actionId: a.Id);
                    sink.SubmitHazard(in spec);
                }
                sink.SubmitGoal(new GoalHintSpec
                {
                    Kind = GoalHintKind.PointAnchor,
                    TargetXZ = ClampToSquare(world.Player.PosXZ, Module.CurrentBounds.CenterXZ, 17f),
                    RadiusYalms = 2f,
                    Weight = 0.5f,
                    StartSec = world.NowSec,
                    EndSec = _aoes[0].ActivationSec
                });
            }
        }

        private sealed class HypothermalCombustionShockComponent : EncounterComponent
        {
            private const uint IceOrbOid = 0x4C17u;
            private const uint LightningOrbOid = 0x4C16u;
            private const uint TempestVisual = 47735u;
            private const uint IceCluster = 50698u;
            private const uint LightningCluster = 50697u;
            private const uint HypoId = 47707u;
            private const uint ShockId = 47706u;

            public HissingRepriseComponent? Hissing;
            private readonly ulong[] _pendingOrbIds = new ulong[8];
            private readonly uint[] _pendingOrbOids = new uint[8];
            private readonly Vector2[] _pendingOrbPos = new Vector2[8];
            private int _pendingCount;

            private readonly TimedHazard[] _aoes = new TimedHazard[8];
            private int _aoeCount;

            public HypothermalCombustionShockComponent(EncounterModule module) : base(module) { }

            public override void Reset()
            {
                _pendingCount = 0;
                _aoeCount = 0;
            }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(HypoId);
                sink.RegisterOwnedActionId(ShockId);
            }

            public override void OnActorCreated(in EncounterActor actor, float nowSec)
            {
                if (actor.DataId is IceOrbOid or LightningOrbOid && _pendingCount < _pendingOrbIds.Length)
                {
                    _pendingOrbIds[_pendingCount] = actor.EntityId;
                    _pendingOrbOids[_pendingCount] = actor.DataId;
                    _pendingOrbPos[_pendingCount] = actor.PosXZ;
                    _pendingCount++;
                }
            }

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == TempestVisual)
                {
                    var act = (cast.EndSec > nowSec ? cast.EndSec : nowSec + 5f) + 2.7f;
                    for (var i = 0; i < _pendingCount && _aoeCount < _aoes.Length; i++)
                    {
                        _aoes[_aoeCount++] = new TimedHazard
                        {
                            OriginXZ = _pendingOrbPos[i],
                            ActivationSec = act,
                            Id = HypoId + (uint)_aoeCount
                        };
                    }
                    _pendingCount = 0;
                }
                else if (_pendingCount != 0 && cast.ActionId is HypoId or ShockId)
                {
                    for (var i = _pendingCount - 1; i >= 0; i--)
                    {
                        if (_pendingOrbIds[i] == caster.EntityId)
                        {
                            var last = _pendingCount - 1;
                            _pendingOrbIds[i] = _pendingOrbIds[last];
                            _pendingOrbOids[i] = _pendingOrbOids[last];
                            _pendingOrbPos[i] = _pendingOrbPos[last];
                            _pendingCount = last;
                            break;
                        }
                    }
                }
                else if (cast.ActionId is IceCluster or LightningCluster)
                {
                    var targetOid = cast.ActionId == IceCluster ? IceOrbOid : LightningOrbOid;
                    var pos = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
                    var act = (cast.EndSec > nowSec ? cast.EndSec : nowSec + 8f) + 2.4f;
                    for (var i = 0; i < _pendingCount && _aoeCount < _aoes.Length; i++)
                    {
                        if (_pendingOrbOids[i] == targetOid && Vector2.DistanceSquared(pos, _pendingOrbPos[i]) <= 225f)
                        {
                            _aoes[_aoeCount++] = new TimedHazard
                            {
                                OwnerId = _pendingOrbIds[i],
                                OriginXZ = _pendingOrbPos[i],
                                ActivationSec = act,
                                Id = ShockId + (uint)_aoeCount
                            };
                        }
                    }
                }
            }

            public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (_aoeCount != 0 && cast.ActionId is HypoId or ShockId)
                    RemoveFirst(_aoes, ref _aoeCount);
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (_aoeCount == 0 || (Hissing is not null && Hissing.IsActiveForPlayer))
                    return;
                var max = _aoeCount > 2 ? 2 : _aoeCount;
                for (var i = 0; i < max; i++)
                {
                    ref readonly var a = ref _aoes[i];
                    var spec = HazardSpec.Circle(a.OriginXZ, 15f, world.NowSec, a.ActivationSec, id: a.Id);
                    sink.SubmitHazard(in spec);
                }
                sink.SubmitGoal(new GoalHintSpec
                {
                    Kind = GoalHintKind.PointAnchor,
                    TargetXZ = ClampToSquare(world.Player.PosXZ, Module.CurrentBounds.CenterXZ, 17f),
                    RadiusYalms = 2f,
                    Weight = 0.5f,
                    StartSec = world.NowSec,
                    EndSec = _aoes[0].ActivationSec
                });
            }
        }

        private sealed class BlazeLoopComponent : EncounterComponent
        {
            private const uint Blaze1 = 50703u;
            private const uint Blaze2 = 50704u;
            private const uint Blaze3 = 50705u;
            private const uint Blazeloop = 47660u;
            private readonly TimedHazard[] _aoes = new TimedHazard[12];
            private int _count;

            public BlazeLoopComponent(EncounterModule module) : base(module) { }

            public override void Reset() => _count = 0;

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(Blaze1);
                sink.RegisterOwnedActionId(Blaze2);
                sink.RegisterOwnedActionId(Blaze3);
                sink.RegisterOwnedActionId(Blazeloop);
            }

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId is not (Blaze1 or Blaze2 or Blaze3) || _count + 2 > _aoes.Length)
                    return;
                var loc = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
                var act = cast.EndSec > nowSec ? cast.EndSec : nowSec + 6f;
                _aoes[_count++] = new TimedHazard { OriginXZ = loc, Param1 = 0f, ActivationSec = act, Id = cast.ActionId };
                _aoes[_count++] = new TimedHazard { OriginXZ = loc, Param1 = 1f, ActivationSec = act + 2.5f, Id = Blazeloop };
            }

            public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (_count != 0 && cast.ActionId is Blaze1 or Blaze2 or Blaze3 or Blazeloop)
                    RemoveFirst(_aoes, ref _count);
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (_count == 0)
                    return;
                var max = _count > 2 ? 2 : _count;
                for (var i = 0; i < max; i++)
                {
                    ref readonly var a = ref _aoes[i];
                    var w = i == 0 ? 1.2f : 0.4f;
                    var spec = a.Param1 < 0.5f
                        ? HazardSpec.Circle(a.OriginXZ, 5f, world.NowSec, a.ActivationSec, id: a.Id, dangerWeight: w, actionId: a.Id)
                        : HazardSpec.Donut(a.OriginXZ, 5f, 60f, world.NowSec, a.ActivationSec, id: a.Id, dangerWeight: w, actionId: a.Id);
                    sink.SubmitHazard(in spec);
                }
                // Encourage positioning near the origin so stepping into the donut is quick.
                sink.SubmitGoal(new GoalHintSpec
                {
                    Kind = GoalHintKind.PointAnchor,
                    TargetXZ = _aoes[0].OriginXZ,
                    RadiusYalms = 6.5f,
                    Weight = 2f,
                    StartSec = world.NowSec,
                    EndSec = _aoes[0].ActivationSec
                });
            }
        }

        private sealed class ThunderfrostTempestComponent : EncounterComponent
        {
            private const uint CastId = 47735u;
            private bool _active;
            private ulong _casterId;
            private float _endSec;

            public ThunderfrostTempestComponent(EncounterModule module) : base(module) { }

            public override void Reset() => _active = false;

            public override void RegisterOwnedIds(IMechanicSink sink) => sink.RegisterOwnedActionId(CastId);

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId != CastId || _active)
                    return;
                _active = true;
                _casterId = caster.EntityId;
                _endSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 5f;
            }

            public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (_active && cast.ActionId == CastId)
                    _active = false;
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (!_active)
                    return;
                sink.SubmitCombatHint(new CombatHintSpec
                {
                    Kind = CombatHintKind.Raidwide,
                    SourceEntityId = _casterId,
                    ActionOrStatusId = CastId,
                    TriggerAtSec = _endSec,
                    Severity = 3,
                    HintCode = "raidwide"
                });
            }
        }

        private sealed class BuffetComponent : EncounterComponent
        {
            private const uint GreenHeadOid = 0x4C12u;
            private const uint BlueHeadOid = 0x4C13u;
            private const uint BuffetTetherId = 429u;
            private const uint EpicHeroStatus = 4192u;
            private const uint FatedHeroStatus = 4194u;
            private const uint EpicVillainStatus = 5400u;
            private const uint FatedVillainStatus = 5401u;

            private ulong _assignedBossId;
            private uint _assignedBossOid;

            public BuffetComponent(EncounterModule module) : base(module) { }

            public override void Reset()
            {
                _assignedBossId = 0UL;
                _assignedBossOid = 0u;
            }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedTetherId(BuffetTetherId);
            }

            public override void OnTethered(in EncounterActor source, in ActorTetherEvent tether, float nowSec)
            {
                if (tether.TetherId == BuffetTetherId && source.IsPlayer)
                {
                    _assignedBossId = tether.TargetEntityId;
                    _assignedBossOid = 0u;
                }
            }

            public override void OnStatusGain(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
            {
                if (!actor.IsPlayer)
                    return;
                if (status.StatusId == EpicHeroStatus)
                    _assignedBossOid = GreenHeadOid;
                else if (status.StatusId == FatedHeroStatus)
                    _assignedBossOid = BlueHeadOid;
            }

            public override void OnStatusLose(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
            {
                if (status.StatusId is EpicVillainStatus or FatedVillainStatus)
                {
                    _assignedBossId = 0UL;
                    _assignedBossOid = 0u;
                }
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                for (var i = 0; i < world.Actors.Length; i++)
                {
                    ref readonly var a = ref world.Actors[i];
                    if (a.DataId is not (GreenHeadOid or BlueHeadOid) || a.IsDead)
                        continue;

                    if (_assignedBossId != 0UL || _assignedBossOid != 0u)
                    {
                        var isMine = _assignedBossId != 0UL ? a.EntityId == _assignedBossId : a.DataId == _assignedBossOid;
                        sink.SubmitPriorityTarget(new PriorityTargetSpec
                        {
                            EntityId = a.EntityId,
                            DataId = a.DataId,
                            Kind = isMine ? PriorityTargetKind.FocusAdd : PriorityTargetKind.Forbidden,
                            Priority = isMine ? 20 : 100,
                            ReasonCode = isMine ? "buffet_assigned_head" : "buffet_wrong_head"
                        });
                    }
                    else if (a.CurrentHp == 1u)
                    {
                        sink.SubmitPriorityTarget(new PriorityTargetSpec
                        {
                            EntityId = a.EntityId,
                            DataId = a.DataId,
                            Kind = PriorityTargetKind.Forbidden,
                            Priority = 90,
                            ReasonCode = "head_at_1hp"
                        });
                    }
                }
            }
        }
    }

    private sealed class FTMN3NecrophobiaModule : EncounterModule
    {
        public FTMN3NecrophobiaModule()
            : base(ArenaBoundsSpec.Circle(new Vector2(100f, 800f), 24f))
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            // Source: Dawntrail/Foray/ForkedTowerMagic/Normal/FTMN3Necrophobia/FTMN3Necrophobia.cs
            ActivatePersistentComponent(new DarkCurrentComponent(this));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 47473u, HazardShape.Cone, 30f, 1.5707964f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 47475u, HazardShape.Rect, 30f, 3f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 47458u, HazardShape.Cone, 60f, 0.3926991f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 47471u, HazardShape.Cone, 60f, 0.3926991f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 50357u, HazardShape.Cone, 60f, 0.3926991f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 47456u, HazardShape.Cross, 45f, 7.5f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 47469u, HazardShape.Cross, 45f, 7.5f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 47466u, HazardShape.Cross, 45f, 7.5f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 47455u, HazardShape.Circle, 18f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 47468u, HazardShape.Circle, 18f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 47465u, HazardShape.Circle, 18f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new CombatHintsComponent(this, [
                new CombatHintRule { Kind = CombatHintKind.TankBuster, ActionId = 47459u, StatusId = 0u, Severity = 4, HintCode = "tankbuster" },
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 47452u, StatusId = 0u, Severity = 3, HintCode = "raidwide" },
            ]));
        }

        private sealed class DarkCurrentComponent : EncounterComponent
        {
            private const uint Dark1 = 47477u;
            private const uint Dark2 = 47478u;
            private readonly TimedHazard[] _aoes = new TimedHazard[8];
            private int _count;

            public DarkCurrentComponent(EncounterModule module) : base(module) { }

            public override void Reset() => _count = 0;

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(Dark1);
                sink.RegisterOwnedActionId(Dark2);
            }

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId != Dark1)
                    return;
                var pos = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
                var rot = cast.RotationRad;
                var act = cast.EndSec > nowSec ? cast.EndSec : nowSec + 5.5f;
                var fwd = MechanicsMath.DirectionFromFacing(rot);
                var orthoL = new Vector2(fwd.Y, -fwd.X);
                _count = 0;
                _aoes[_count++] = new TimedHazard { OriginXZ = pos, FacingRad = rot, ActivationSec = act, Id = Dark1 };
                for (var i = 1; i <= 2; i++)
                {
                    var t = act + 2.1f * i;
                    _aoes[_count++] = new TimedHazard { OriginXZ = pos + orthoL * (10f * i), FacingRad = rot, ActivationSec = t, Id = Dark2 + (uint)(i * 2) };
                    _aoes[_count++] = new TimedHazard { OriginXZ = pos - orthoL * (10f * i), FacingRad = rot, ActivationSec = t, Id = Dark2 + (uint)(i * 2 + 1) };
                }
            }

            public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (_count != 0 && cast.ActionId is Dark1 or Dark2)
                    RemoveFirst(_aoes, ref _count);
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (_count == 0)
                    return;
                var max = _count == 5 ? 3 : _count > 3 ? 4 : _count;
                for (var i = 0; i < max; i++)
                {
                    ref readonly var a = ref _aoes[i];
                    var risky = (max == 4 && i < 2) || (max == 3 && i == 0) || (max == 2 && i < 2) || max == 1;
                    var spec = HazardSpec.Rect(a.OriginXZ, a.FacingRad, 60f, 5f, world.NowSec, a.ActivationSec, id: a.Id, dangerWeight: risky ? 1.2f : 0.4f, actionId: a.Id == Dark1 ? Dark1 : Dark2);
                    sink.SubmitHazard(in spec);
                }
                if (_count == 5)
                {
                    var fwd = MechanicsMath.DirectionFromFacing(_aoes[0].FacingRad);
                    sink.SubmitGoal(new GoalHintSpec
                    {
                        Kind = GoalHintKind.PointAnchor,
                        TargetXZ = _aoes[0].OriginXZ + fwd * 12f,
                        RadiusYalms = 6f,
                        Weight = 3f,
                        StartSec = world.NowSec,
                        EndSec = _aoes[0].ActivationSec
                    });
                }
            }
        }
    }

    private sealed class FTMN4IndexModule : EncounterModule
    {
        private static readonly Vector2 Center = new(0f, -628f);

        private static ArenaBoundsSpec BuildInitialArena()
        {
            Span<ArenaCutout> holes =
            [
                ArenaCutout.Circle(Center, 5.2f),
                // Missing S, NW, and NE wings in the initial arena.
                ArenaCutout.Rect(new Vector2(0f, -649f), 8f, 8f, 0f),
                ArenaCutout.Rect(new Vector2(-18f, -616f), 8f, 8f, 1.0471976f),
                ArenaCutout.Rect(new Vector2(18f, -616f), 8f, 8f, -1.0471976f),
            ];
            return ArenaBoundsSpec.Circle(Center, 28f).WithCutouts(holes);
        }

        private static ArenaBoundsSpec BuildFullArena()
        {
            Span<ArenaCutout> holes = [ArenaCutout.Circle(Center, 5.2f)];
            return ArenaBoundsSpec.Circle(Center, 28f).WithCutouts(holes);
        }

        public FTMN4IndexModule()
            : base(BuildInitialArena())
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents()
        {
            SetArenaModifier(10, 20, ArenaModifierOp.ReplaceOuter, DefaultBounds);
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            // Source: Dawntrail/Foray/ForkedTowerMagic/Normal/FTMN4Index/FTMN4Index.cs
            var panels = new OmniElementPanelsComponent(this);
            var predict = new PredictComponent(this);
            var aim = new ConditionalCircleAoeComponent(this, 48387u, 11f, predict);
            var romeo = new ConditionalCircleAoeComponent(this, 48385u, 15f, predict);
            var shockwave = new ShockwaveComponent(this, aim, romeo);
            aim.Shockwave = shockwave;
            romeo.Shockwave = shockwave;

            ActivatePersistentComponent(new ArenaChangeComponent(this));
            ActivatePersistentComponent(panels);
            ActivatePersistentComponent(new ElementaryEvocationComponent(this, panels));
            ActivatePersistentComponent(new ElementaryExpansionComponent(this, panels));
            ActivatePersistentComponent(new DuologyOfImplementsComponent(this));
            ActivatePersistentComponent(new BombsComponent(this));
            ActivatePersistentComponent(predict);
            ActivatePersistentComponent(shockwave);
            ActivatePersistentComponent(aim);
            ActivatePersistentComponent(romeo);
            ActivatePersistentComponent(new SpreadFromIconComponent(this, 466u, 6f, durationSec: 5f, clearActionId: 48420u));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 48905u, HazardShape.Rect, 15f, 7.5f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new CombatHintsComponent(this, [
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 48415u, StatusId = 0u, Severity = 3, HintCode = "raidwide" },
            ]));
        }

        private sealed class ArenaChangeComponent : EncounterComponent
        {
            public ArenaChangeComponent(EncounterModule module) : base(module) { }

            public override void OnMapEffect(in MapEffectEvent mapEffect)
            {
                if (mapEffect.Index != 0x00)
                    return;
                if (mapEffect.State == 0x00020001u)
                    Module.SetArenaModifier(11, 21, ArenaModifierOp.ReplaceOuter, BuildFullArena());
                else if (mapEffect.State == 0x00080004u)
                    Module.SetArenaModifier(11, 21, ArenaModifierOp.ReplaceOuter, BuildInitialArena());
            }
        }

        private sealed class OmniElementPanelsComponent : EncounterComponent
        {
            public const uint FirePanel = 0x1EC008u;
            public const uint IcePanel = 0x1EC009u;
            public const uint ThunderPanel = 0x1EC00Au;

            private readonly ulong[] _ids = new ulong[6];
            private readonly uint[] _oids = new uint[6];
            private readonly float[] _rots = new float[6];
            private int _count;

            public OmniElementPanelsComponent(EncounterModule module) : base(module) { }

            public override void Reset() => _count = 0;

            public override void OnActorCreated(in EncounterActor actor, float nowSec)
            {
                if (actor.DataId is FirePanel or IcePanel or ThunderPanel && _count < _ids.Length)
                {
                    _ids[_count] = actor.EntityId;
                    _oids[_count] = actor.DataId;
                    _rots[_count] = actor.FacingRad;
                    _count++;
                }
            }

            public override void OnActorDestroyed(in EncounterActor actor, float nowSec)
            {
                for (var i = _count - 1; i >= 0; i--)
                {
                    if (_ids[i] == actor.EntityId)
                    {
                        var last = _count - 1;
                        _ids[i] = _ids[last];
                        _oids[i] = _oids[last];
                        _rots[i] = _rots[last];
                        _count = last;
                    }
                }
            }

            public bool TryGetPanelRotation(uint panelOid, out float rotRad)
            {
                for (var i = 0; i < _count; i++)
                {
                    if (_oids[i] == panelOid)
                    {
                        rotRad = _rots[i];
                        return true;
                    }
                }
                rotRad = 0f;
                return false;
            }
        }

        private sealed class ElementaryEvocationComponent : EncounterComponent
        {
            private const uint FireOrb = 0x4B65u;
            private const uint IceOrb = 0x4B64u;
            private const uint ThunderOrb = 0x4B66u;
            private readonly OmniElementPanelsComponent _panels;
            private readonly TimedHazard[] _aoes = new TimedHazard[12];
            private int _count;

            public ElementaryEvocationComponent(EncounterModule module, OmniElementPanelsComponent panels) : base(module)
            {
                _panels = panels;
            }

            public override void Reset() => _count = 0;

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(48396u);
                sink.RegisterOwnedActionId(48397u);
                sink.RegisterOwnedActionId(48398u);
            }

            public override void OnActorCreated(in EncounterActor actor, float nowSec)
            {
                var panelOid = actor.DataId switch
                {
                    IceOrb => OmniElementPanelsComponent.IcePanel,
                    FireOrb => OmniElementPanelsComponent.FirePanel,
                    ThunderOrb => OmniElementPanelsComponent.ThunderPanel,
                    _ => 0u
                };
                if (panelOid == 0u || !_panels.TryGetPanelRotation(panelOid, out var panelRot))
                    return;
                var delta = MechanicsMath.AngleDelta(actor.FacingRad, panelRot);
                if (delta >= 0f || _count + 2 > _aoes.Length)
                    return;
                var delayIdx = MathF.Abs(delta + 0.5235988f) < 0.1f ? 0 : MathF.Abs(delta + 1.5707964f) < 0.1f ? 1 : 2;
                var act = nowSec + 8f + 2.4f * delayIdx;
                _aoes[_count++] = new TimedHazard { FacingRad = panelRot, ActivationSec = act, Id = 48396u + (uint)_count };
                _aoes[_count++] = new TimedHazard { FacingRad = MechanicsMath.NormalizeSignedAngle(panelRot + MathF.PI), ActivationSec = act, Id = 48396u + (uint)_count };
                SortByActivation(_aoes, _count);
            }

            public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (_count != 0 && cast.ActionId is 48396u or 48397u or 48398u)
                    RemoveFirst(_aoes, ref _count);
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                var origin = world.HasPrimaryBoss ? world.PrimaryBoss.PosXZ : Center;
                var max = _count > 4 ? 4 : _count;
                for (var i = 0; i < max; i++)
                {
                    ref readonly var a = ref _aoes[i];
                    var spec = HazardSpec.Cone(origin, a.FacingRad, 30f, 0.5235988f, world.NowSec, a.ActivationSec, id: a.Id, dangerWeight: i < 2 ? 1.2f : 0.5f);
                    sink.SubmitHazard(in spec);
                }
            }
        }

        private sealed class ElementaryExpansionComponent : EncounterComponent
        {
            private const uint ExpFire = 0x1EC00Bu;
            private const uint ExpIce = 0x1EC00Cu;
            private const uint ExpThunder = 0x1EC00Du;
            private readonly OmniElementPanelsComponent _panels;
            private readonly TimedHazard[] _aoes = new TimedHazard[12];
            private int _count;

            public ElementaryExpansionComponent(EncounterModule module, OmniElementPanelsComponent panels) : base(module)
            {
                _panels = panels;
            }

            public override void Reset() => _count = 0;

            public override void OnActorCreated(in EncounterActor actor, float nowSec)
            {
                var panelOid = actor.DataId switch
                {
                    ExpFire => OmniElementPanelsComponent.FirePanel,
                    ExpIce => OmniElementPanelsComponent.IcePanel,
                    ExpThunder => OmniElementPanelsComponent.ThunderPanel,
                    _ => 0u
                };
                if (panelOid == 0u || !_panels.TryGetPanelRotation(panelOid, out var panelRot) || _count + 2 > _aoes.Length)
                    return;
                var act = nowSec + 6.7f;
                _aoes[_count++] = new TimedHazard { FacingRad = panelRot, ActivationSec = act, Id = 48399u + (uint)_count };
                _aoes[_count++] = new TimedHazard { FacingRad = MechanicsMath.NormalizeSignedAngle(panelRot + MathF.PI), ActivationSec = act, Id = 48399u + (uint)_count };
                SortByActivation(_aoes, _count);
            }

            public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (_count != 0 && cast.ActionId is 48396u or 48397u or 48398u)
                    RemoveFirst(_aoes, ref _count);
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                var origin = world.HasPrimaryBoss ? world.PrimaryBoss.PosXZ : Center;
                var max = _count > 4 ? 4 : _count;
                for (var i = 0; i < max; i++)
                {
                    ref readonly var a = ref _aoes[i];
                    var spec = HazardSpec.Cone(origin, a.FacingRad, 30f, 0.5235988f, world.NowSec, a.ActivationSec, id: a.Id, dangerWeight: i < 2 ? 1.2f : 0.5f);
                    sink.SubmitHazard(in spec);
                }
            }
        }

        private sealed class DuologyOfImplementsComponent : EncounterComponent
        {
            private const uint Iainuki = 48389u;
            private const uint WindSlash = 48391u;
            private readonly TimedHazard[] _aoes = new TimedHazard[8];
            private int _count;

            public DuologyOfImplementsComponent(EncounterModule module) : base(module) { }

            public override void Reset() => _count = 0;

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(Iainuki);
                sink.RegisterOwnedActionId(WindSlash);
            }

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId is not (Iainuki or WindSlash) || _count >= _aoes.Length)
                    return;
                _aoes[_count++] = new TimedHazard
                {
                    OriginXZ = cast.HasLocation ? cast.LocationXZ : caster.PosXZ,
                    FacingRad = cast.RotationRad,
                    ActivationSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 6f,
                    Id = cast.ActionId + (uint)_count
                };
            }

            public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (_count != 0 && cast.ActionId is Iainuki or WindSlash)
                    RemoveFirst(_aoes, ref _count);
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                var max = _count > 3 ? 3 : _count;
                for (var i = 0; i < max; i++)
                {
                    ref readonly var a = ref _aoes[i];
                    var spec = HazardSpec.Cone(a.OriginXZ, a.FacingRad, 30f, 0.5235988f, world.NowSec, a.ActivationSec, id: a.Id, actionId: a.Id < WindSlash ? Iainuki : WindSlash);
                    sink.SubmitHazard(in spec);
                }
            }
        }

        private sealed class BombsComponent : EncounterComponent
        {
            private const uint BombOid = 0x4B60u;

            public BombsComponent(EncounterModule module) : base(module) { }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (world.HasPrimaryBoss && world.PrimaryBoss.MaxHp > 0u && world.PrimaryBoss.CurrentHp <= world.PrimaryBoss.MaxHp * 0.05f)
                    return;
                for (var i = 0; i < world.Actors.Length; i++)
                {
                    ref readonly var a = ref world.Actors[i];
                    if (a.DataId != BombOid || a.IsDead || !a.IsTargetable)
                        continue;
                    sink.SubmitPriorityTarget(new PriorityTargetSpec
                    {
                        EntityId = a.EntityId,
                        DataId = BombOid,
                        Kind = PriorityTargetKind.FocusAdd,
                        Priority = 20,
                        ReasonCode = "kill_bombs"
                    });
                }
            }
        }

        private sealed class PredictComponent : EncounterComponent
        {
            private const uint TetherId = 88u;
            private const uint StatusId = 2552u;
            private const uint PhenomenonOid = 0x4B63u;
            private const uint CleansingId = 48414u;
            private const uint StarfallId = 48413u;

            private struct Entry
            {
                public ulong TargetId;
                public Vector2 PosXZ;
                public bool HasPos;
                public byte Kind; // 0=none, 1=circle, 2=donut
            }

            private readonly Entry[] _entries = new Entry[8];
            private int _count;
            private float _activation;

            public bool HasActive => _count > 0;

            public PredictComponent(EncounterModule module) : base(module) { }

            public override void Reset()
            {
                _count = 0;
                _activation = 0f;
            }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(CleansingId);
                sink.RegisterOwnedActionId(StarfallId);
                sink.RegisterOwnedTetherId(TetherId);
            }

            public override void OnTethered(in EncounterActor source, in ActorTetherEvent tether, float nowSec)
            {
                if (tether.TetherId != TetherId)
                    return;
                var idx = FindOrAdd(tether.TargetEntityId);
                if (idx >= 0)
                {
                    _entries[idx].PosXZ = source.PosXZ;
                    _entries[idx].HasPos = true;
                }
            }

            public override void OnStatusGain(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
            {
                if (status.StatusId != StatusId)
                    return;
                var kind = status.ExtraParam switch
                {
                    0x44C => (byte)2,
                    0x44D => (byte)1,
                    _ => (byte)0
                };
                if (kind == 0)
                    return;
                var idx = FindOrAdd(actor.EntityId);
                if (idx >= 0)
                {
                    _entries[idx].Kind = kind;
                    _activation = nowSec + 10f;
                }
            }

            public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId is CleansingId or StarfallId)
                {
                    for (var i = _count - 1; i >= 0; i--)
                    {
                        if (_entries[i].TargetId == caster.EntityId)
                        {
                            var last = _count - 1;
                            _entries[i] = _entries[last];
                            _count = last;
                            return;
                        }
                    }
                }
            }

            public override void OnActorDestroyed(in EncounterActor actor, float nowSec)
            {
                if (actor.DataId == PhenomenonOid)
                {
                    _count = 0;
                    _activation = 0f;
                }
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                var act = _activation > 0f ? _activation : world.NowSec + 10f;
                for (var i = 0; i < _count; i++)
                {
                    ref readonly var e = ref _entries[i];
                    if (!e.HasPos || e.Kind == 0)
                        continue;
                    if (e.Kind == 1)
                    {
                        var spec = HazardSpec.Circle(e.PosXZ, 10f, world.NowSec, act, id: StarfallId + (uint)i, actionId: StarfallId);
                        sink.SubmitHazard(in spec);
                    }
                    else
                    {
                        var spec = HazardSpec.Donut(e.PosXZ, 4f, 15f, world.NowSec, act, id: CleansingId + (uint)i, actionId: CleansingId);
                        sink.SubmitHazard(in spec);
                        sink.SubmitGoal(new GoalHintSpec
                        {
                            Kind = GoalHintKind.PointAnchor,
                            TargetXZ = e.PosXZ,
                            RadiusYalms = 3.5f,
                            Weight = 8f,
                            StartSec = world.NowSec,
                            EndSec = act
                        });
                    }
                }
            }

            private int FindOrAdd(ulong targetId)
            {
                for (var i = 0; i < _count; i++)
                {
                    if (_entries[i].TargetId == targetId)
                        return i;
                }
                if (_count >= _entries.Length)
                    return -1;
                var idx = _count++;
                _entries[idx] = new Entry { TargetId = targetId };
                return idx;
            }
        }

        private sealed class ShockwaveComponent : EncounterComponent
        {
            private const uint CastId = 48406u;
            private readonly ConditionalCircleAoeComponent _aim;
            private readonly ConditionalCircleAoeComponent _romeo;
            private readonly TimedHazard[] _casters = new TimedHazard[6];
            private int _count;

            public ShockwaveComponent(EncounterModule module, ConditionalCircleAoeComponent aim, ConditionalCircleAoeComponent romeo) : base(module)
            {
                _aim = aim;
                _romeo = romeo;
            }

            public override void Reset() => _count = 0;

            public override void RegisterOwnedIds(IMechanicSink sink) => sink.RegisterOwnedActionId(CastId);

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId != CastId || _count >= _casters.Length)
                    return;
                _casters[_count++] = new TimedHazard
                {
                    OwnerId = caster.EntityId,
                    OriginXZ = cast.HasLocation ? cast.LocationXZ : caster.PosXZ,
                    ActivationSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 5f,
                    Id = CastId + (uint)_count
                };
            }

            public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId != CastId)
                    return;
                for (var i = _count - 1; i >= 0; i--)
                {
                    if (_casters[i].OwnerId == caster.EntityId)
                    {
                        RemoveAt(_casters, ref _count, i);
                        return;
                    }
                }
            }

            public bool IsPlayerAffected(in EncounterWorldView world)
            {
                for (var i = 0; i < _count; i++)
                {
                    if (world.HasKnockbackImmunity(world.Player.EntityId, MathF.Max(0f, _casters[i].ActivationSec - world.NowSec)))
                        continue;
                    if (Vector2.DistanceSquared(world.Player.PosXZ, _casters[i].OriginXZ) <= 225f)
                        return true;
                }
                return false;
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                var activeIdx = -1;
                for (var i = 0; i < _count; i++)
                {
                    if (world.HasKnockbackImmunity(world.Player.EntityId, MathF.Max(0f, _casters[i].ActivationSec - world.NowSec)))
                        continue;
                    if (Vector2.DistanceSquared(world.Player.PosXZ, _casters[i].OriginXZ) <= 225f)
                    {
                        activeIdx = i;
                        break;
                    }
                }
                if (activeIdx < 0)
                    return;

                ref readonly var kb = ref _casters[activeIdx];
                sink.SubmitKinematicsOverride(new KinematicsSpec
                {
                    Kind = KinematicsKind.Knockback,
                    OriginXZ = kb.OriginXZ,
                    DistanceYalms = 10f,
                    IsRadial = true,
                    ImmuneCanNegate = true,
                    StartSec = world.NowSec,
                    EndSec = kb.ActivationSec,
                    TargetPartyMask = world.PlayerSlot >= 0 ? PartyBitMask.FromSlot(world.PlayerSlot) : PartyBitMask.All8
                });

                var hasFollowup = _aim.HasActive || _romeo.HasActive;
                if (hasFollowup)
                {
                    var r = _aim.HasActive ? 12f : 16f;
                    for (var i = 0; i < _count; i++)
                    {
                        if (i == activeIdx)
                            continue;
                        if (Vector2.DistanceSquared(_casters[i].OriginXZ, kb.OriginXZ) > 1f)
                        {
                            var spec = HazardSpec.Circle(_casters[i].OriginXZ, r, world.NowSec, kb.ActivationSec, id: CastId + 50u + (uint)i, actionId: CastId);
                            sink.SubmitHazard(in spec);
                        }
                    }
                }
            }
        }

        private sealed class ConditionalCircleAoeComponent : EncounterComponent
        {
            private readonly uint _actionId;
            private readonly float _radius;
            private readonly PredictComponent _predict;
            public ShockwaveComponent? Shockwave;
            private readonly TimedHazard[] _aoes = new TimedHazard[12];
            private int _count;

            public bool HasActive => _count > 0;

            public ConditionalCircleAoeComponent(EncounterModule module, uint actionId, float radius, PredictComponent predict) : base(module)
            {
                _actionId = actionId;
                _radius = radius;
                _predict = predict;
            }

            public override void Reset() => _count = 0;

            public override void RegisterOwnedIds(IMechanicSink sink) => sink.RegisterOwnedActionId(_actionId);

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId != _actionId || _count >= _aoes.Length)
                    return;
                _aoes[_count++] = new TimedHazard
                {
                    OwnerId = caster.EntityId,
                    OriginXZ = cast.HasLocation ? cast.LocationXZ : caster.PosXZ,
                    ActivationSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 7f,
                    Id = _actionId + (uint)_count
                };
            }

            public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId != _actionId)
                    return;
                for (var i = _count - 1; i >= 0; i--)
                {
                    if (_aoes[i].OwnerId == caster.EntityId)
                    {
                        RemoveAt(_aoes, ref _count, i);
                        return;
                    }
                }
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (_count == 0 || _predict.HasActive || (Shockwave is not null && Shockwave.IsPlayerAffected(in world)))
                    return;
                for (var i = 0; i < _count; i++)
                {
                    ref readonly var a = ref _aoes[i];
                    var spec = HazardSpec.Circle(a.OriginXZ, _radius, world.NowSec, a.ActivationSec, id: a.Id, actionId: _actionId);
                    sink.SubmitHazard(in spec);
                }
            }
        }
    }

    private sealed class FTMN2SwordDancerModule : EncounterModule
    {
        public FTMN2SwordDancerModule()
            : base(ArenaBoundsSpec.Circle(new Vector2(600f, 704f), 24f))
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            // Source: Dawntrail/Foray/ForkedTowerMagic/Normal/FTMN2SwordDancer/FTMN2SwordDancer.cs
            var steelsbreath = new SteelsbreathComponent(this);
            ActivatePersistentComponent(steelsbreath);
            ActivatePersistentComponent(new RushSurgeswordComponent(this, steelsbreath));
            ActivatePersistentComponent(new SwordDanceComponent(this));
            ActivatePersistentComponent(new CycloswordComponent(this));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 49595u, HazardShape.Circle, 5f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 49585u, HazardShape.Rect, 48f, 48f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            // Fix DonutSector parameter order: Param1=outer, Param2=inner, Param3=halfAngleRad.
            ActivatePersistentComponent(new SimpleAoeComponent(this, 49577u, HazardShape.DonutSector, 24f, 19f, 0.7853982f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 49580u, HazardShape.DonutSector, 24f, 19f, 0.7853982f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 49889u, HazardShape.DonutSector, 24f, 19f, 0.7853982f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 49575u, HazardShape.DonutSector, 14f, 9f, 0.7853982f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 49578u, HazardShape.DonutSector, 14f, 9f, 0.7853982f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 49883u, HazardShape.DonutSector, 14f, 9f, 0.7853982f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 50526u, HazardShape.Rect, 20f, 3.5f, 0f, AoeOriginSource.SourceActor, isChargeRect: true));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 50525u, HazardShape.Rect, 20f, 3.5f, 0f, AoeOriginSource.SourceActor, isChargeRect: true));
            ActivatePersistentComponent(new CombatHintsComponent(this, [
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 49617u, StatusId = 0u, Severity = 3, HintCode = "raidwide" },
            ]));
        }

        private sealed class SteelsbreathComponent : EncounterComponent
        {
            private const uint LeapingLiftStatus = 2056u;
            private const uint SteelsbreathCast = 50359u;
            private readonly TimedHazard[] _kbs = new TimedHazard[6];
            private int _count;

            public bool HasActive => _count > 0;

            public SteelsbreathComponent(EncounterModule module) : base(module) { }

            public override void Reset() => _count = 0;

            public override void RegisterOwnedIds(IMechanicSink sink) => sink.RegisterOwnedActionId(SteelsbreathCast);

            public override void OnStatusGain(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
            {
                if (status.StatusId == LeapingLiftStatus && status.ExtraParam == 0x47Bu && _count < _kbs.Length)
                {
                    _kbs[_count++] = new TimedHazard
                    {
                        OriginXZ = actor.PosXZ,
                        ActivationSec = nowSec + 10.7f + 1.1f * _count,
                        Id = SteelsbreathCast + (uint)_count
                    };
                }
            }

            public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (_count != 0 && cast.ActionId == SteelsbreathCast)
                    RemoveFirst(_kbs, ref _count);
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (_count == 0)
                    return;
                ref readonly var kb = ref _kbs[0];
                if (world.HasKnockbackImmunity(world.Player.EntityId, MathF.Max(0f, kb.ActivationSec - world.NowSec)))
                    return;
                sink.SubmitKinematicsOverride(new KinematicsSpec
                {
                    Kind = KinematicsKind.Knockback,
                    OriginXZ = kb.OriginXZ,
                    DistanceYalms = 25f,
                    IsRadial = true,
                    ImmuneCanNegate = true,
                    StartSec = world.NowSec,
                    EndSec = kb.ActivationSec,
                    TargetPartyMask = PartyBitMask.All8
                });
                if (_count >= 2)
                {
                    sink.SubmitGoal(new GoalHintSpec
                    {
                        Kind = GoalHintKind.PointAnchor,
                        TargetXZ = _kbs[1].OriginXZ,
                        RadiusYalms = 7f,
                        Weight = 4f,
                        StartSec = world.NowSec,
                        EndSec = kb.ActivationSec
                    });
                }
            }
        }

        private sealed class RushSurgeswordComponent : EncounterComponent
        {
            private const uint SurgeswordOid = 0x4D7Cu;
            private const uint RushId = 49616u;
            private readonly SteelsbreathComponent _steelsbreath;
            private readonly TimedHazard[] _aoes = new TimedHazard[16];
            private int _count;

            public RushSurgeswordComponent(EncounterModule module, SteelsbreathComponent steelsbreath) : base(module)
            {
                _steelsbreath = steelsbreath;
            }

            public override void Reset() => _count = 0;

            public override void RegisterOwnedIds(IMechanicSink sink) => sink.RegisterOwnedActionId(RushId);

            public override void OnActorPlayActionTimeline(in EncounterActor actor, ushort timelineId, float nowSec)
            {
                if (actor.DataId == SurgeswordOid && timelineId == 0x11D6 && _count < _aoes.Length)
                {
                    _aoes[_count++] = new TimedHazard
                    {
                        OriginXZ = actor.PosXZ,
                        FacingRad = actor.FacingRad,
                        ActivationSec = nowSec + 8.2f,
                        Id = RushId + (uint)_count
                    };
                }
            }

            public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == RushId)
                    _count = 0;
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (_steelsbreath.HasActive)
                    return;
                for (var i = 0; i < _count; i++)
                {
                    ref readonly var a = ref _aoes[i];
                    var spec = HazardSpec.Rect(a.OriginXZ, a.FacingRad, 60f, 3f, world.NowSec, a.ActivationSec, id: a.Id, actionId: RushId);
                    sink.SubmitHazard(in spec);
                }
            }
        }

        private sealed class SwordDanceComponent : EncounterComponent
        {
            private const uint MarkerOid = 0x1EC033u;
            private const uint SwordDanceId = 49614u;
            private readonly TimedHazard[] _aoes = new TimedHazard[8];
            private int _count;

            public SwordDanceComponent(EncounterModule module) : base(module) { }

            public override void Reset() => _count = 0;

            public override void RegisterOwnedIds(IMechanicSink sink) => sink.RegisterOwnedActionId(SwordDanceId);

            public override void OnActorEAnim(in EncounterActor actor, ushort param1, ushort param2, float nowSec)
            {
                var state = ((uint)param1 << 16) | param2;
                if (actor.DataId == MarkerOid && state == 0x00010002u && _count < _aoes.Length)
                {
                    _aoes[_count++] = new TimedHazard
                    {
                        OriginXZ = actor.PosXZ,
                        FacingRad = actor.FacingRad,
                        ActivationSec = nowSec + 8.8f + 2.4f * _count,
                        Id = SwordDanceId + (uint)_count
                    };
                }
            }

            public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (_count != 0 && cast.ActionId == SwordDanceId)
                    RemoveFirst(_aoes, ref _count);
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                var max = _count > 2 ? 2 : _count;
                for (var i = 0; i < max; i++)
                {
                    ref readonly var a = ref _aoes[i];
                    var spec = HazardSpec.Rect(a.OriginXZ, a.FacingRad, 30f, 10f, world.NowSec, a.ActivationSec, backLengthYalms: 30f, id: a.Id, dangerWeight: i == 0 ? 1.2f : 0.7f, actionId: SwordDanceId);
                    sink.SubmitHazard(in spec);
                }
            }
        }

        private sealed class CycloswordComponent : EncounterComponent
        {
            private const uint CycloswordOid = 0x4D79u;
            private const uint CycloswordStatus = 3558u;
            private readonly ulong[] _swordIds = new ulong[8];
            private readonly float[] _swordInner = new float[8];
            private readonly float[] _swordOuter = new float[8];
            private int _swordCount;

            private readonly TimedHazard[] _aoes = new TimedHazard[8];
            private int _aoeCount;

            public CycloswordComponent(EncounterModule module) : base(module) { }

            public override void Reset()
            {
                _swordCount = 0;
                _aoeCount = 0;
            }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(49589u);
                sink.RegisterOwnedActionId(49590u);
                sink.RegisterOwnedActionId(49592u);
                sink.RegisterOwnedActionId(49593u);
            }

            public override void OnActorModelStateChanged(in EncounterActor actor, ushort oldState, ushort newState, float nowSec)
            {
                if (actor.DataId != CycloswordOid || actor.AnimState1 != 1 || actor.AnimState2 != 0)
                    return;
                var (inner, outer) = newState switch
                {
                    4 => (15f, 60f),
                    5 => (20f, 60f),
                    7 => (0f, 15f),
                    31 => (0f, 20f),
                    _ => (-1f, -1f)
                };
                if (outer <= 0f)
                    return;
                for (var i = 0; i < _swordCount; i++)
                {
                    if (_swordIds[i] == actor.EntityId)
                    {
                        _swordInner[i] = inner;
                        _swordOuter[i] = outer;
                        return;
                    }
                }
                if (_swordCount < _swordIds.Length)
                {
                    _swordIds[_swordCount] = actor.EntityId;
                    _swordInner[_swordCount] = inner;
                    _swordOuter[_swordCount] = outer;
                    _swordCount++;
                }
            }

            public override void OnStatusGain(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
            {
                if (status.StatusId != CycloswordStatus || _aoeCount >= _aoes.Length)
                    return;
                for (var i = 0; i < _swordCount; i++)
                {
                    if (_swordIds[i] == actor.EntityId)
                    {
                        _aoes[_aoeCount++] = new TimedHazard
                        {
                            OriginXZ = actor.PosXZ,
                            Param1 = _swordInner[i],
                            Param2 = _swordOuter[i],
                            ActivationSec = nowSec + 8.2f,
                            Id = 49589u + (uint)_aoeCount
                        };
                        return;
                    }
                }
            }

            public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (_aoeCount != 0 && cast.ActionId is 49589u or 49590u or 49592u or 49593u)
                    RemoveFirst(_aoes, ref _aoeCount);
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                for (var i = 0; i < _aoeCount; i++)
                {
                    ref readonly var a = ref _aoes[i];
                    var spec = a.Param1 > 0.01f
                        ? HazardSpec.Donut(a.OriginXZ, a.Param1, a.Param2, world.NowSec, a.ActivationSec, id: a.Id)
                        : HazardSpec.Circle(a.OriginXZ, a.Param2, world.NowSec, a.ActivationSec, id: a.Id);
                    sink.SubmitHazard(in spec);
                }
            }
        }
    }

    private sealed class RegnantChimeraModule : EncounterModule
    {
        public RegnantChimeraModule()
            : base(ArenaBoundsSpec.Unbounded())
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            // Source: Dawntrail/Foray/FATE/ShorelineShowdown.cs
            ActivatePersistentComponent(new BreathComponent(this));
            ActivatePersistentComponent(new DuobreathComponent(this));
            ActivatePersistentComponent(new GlacipotentOrbComponent(this));
            ActivatePersistentComponent(new TheDragonsVoiceBossComponent(this));
            ActivatePersistentComponent(new CacophonyComponent(this));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 50114u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 48636u, HazardShape.Donut, 30f, 8f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 48633u, HazardShape.Circle, 9f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
        }

        private sealed class BreathComponent : EncounterComponent
        {
            private const uint TurnLeft = 547u;
            private const uint TurnRight = 546u;
            private const uint RamStart = 48631u;
            private const uint DragStart = 48629u;
            private const float StepSec = 2.7f;

            private bool _hasSpell;
            private Vector2 _spellOrigin;
            private float _spellRot;
            private float _spellAct;
            private float _increment;

            private bool _active;
            private Vector2 _origin;
            private float _facing;
            private float _activeInc;
            private float _nextAct;
            private int _remaining;

            public BreathComponent(EncounterModule module) : base(module) { }

            public override void Reset()
            {
                _hasSpell = false;
                _increment = 0f;
                _active = false;
                _remaining = 0;
            }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(RamStart);
                sink.RegisterOwnedActionId(48632u);
                sink.RegisterOwnedActionId(49748u);
                sink.RegisterOwnedActionId(DragStart);
                sink.RegisterOwnedActionId(48630u);
                sink.RegisterOwnedActionId(49747u);
                sink.RegisterOwnedHeadmarkerId(TurnLeft);
                sink.RegisterOwnedHeadmarkerId(TurnRight);
            }

            public override void OnEventIcon(in EncounterActor actor, uint iconId, ulong targetEntityId, float nowSec)
            {
                if (iconId == TurnLeft)
                    _increment = 2.0943951f;
                else if (iconId == TurnRight)
                    _increment = -2.0943951f;
                InitIfReady();
            }

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId is RamStart or DragStart)
                {
                    _hasSpell = true;
                    _spellOrigin = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
                    _spellRot = cast.RotationRad;
                    _spellAct = cast.EndSec > nowSec ? cast.EndSec : nowSec + 6f;
                    InitIfReady();
                }
            }

            public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (!_active)
                    return;
                if (cast.ActionId is RamStart or 48632u or 49748u or DragStart or 48630u or 49747u)
                {
                    _remaining--;
                    if (_remaining <= 0)
                    {
                        _active = false;
                    }
                    else
                    {
                        _facing = MechanicsMath.NormalizeSignedAngle(_facing + _activeInc);
                        _nextAct = nowSec + StepSec;
                    }
                }
            }

            private void InitIfReady()
            {
                if (_hasSpell && MathF.Abs(_increment) > 0.01f)
                {
                    _active = true;
                    _origin = _spellOrigin;
                    _facing = _spellRot;
                    _activeInc = _increment;
                    _nextAct = _spellAct;
                    _remaining = 3;
                    _hasSpell = false;
                    _increment = 0f;
                }
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (!_active)
                    return;
                var angVel = _activeInc / StepSec;
                var spec = HazardSpec.Cone(_origin, _facing, 30f, 1.0471976f, world.NowSec, _nextAct, id: RamStart, isRotating: true, angularVelocityRadPerSec: angVel, motionRefSec: world.NowSec);
                sink.SubmitHazard(in spec);
            }
        }

        private sealed class DuobreathComponent : EncounterComponent
        {
            private const uint LeftDuo = 50111u;
            private const uint RightDuo = 50112u;
            private const uint Ram3 = 50116u;
            private const uint Drag3 = 50115u;
            private readonly TimedHazard[] _aoes = new TimedHazard[2];
            private int _count;

            public DuobreathComponent(EncounterModule module) : base(module) { }

            public override void Reset() => _count = 0;

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(LeftDuo);
                sink.RegisterOwnedActionId(RightDuo);
                sink.RegisterOwnedActionId(Ram3);
                sink.RegisterOwnedActionId(Drag3);
            }

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId is not (LeftDuo or RightDuo))
                    return;
                var loc = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
                var rot = cast.RotationRad;
                var act = cast.EndSec > nowSec ? cast.EndSec : nowSec + 5f;
                _aoes[0] = new TimedHazard { OriginXZ = loc, FacingRad = rot, ActivationSec = act, Id = cast.ActionId };
                _aoes[1] = new TimedHazard { OriginXZ = loc - 5f * MechanicsMath.DirectionFromFacing(rot), FacingRad = MechanicsMath.NormalizeSignedAngle(rot + MathF.PI), ActivationSec = act + 3f, Id = cast.ActionId + 100u };
                _count = 2;
            }

            public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (_count == 0 || cast.ActionId is not (LeftDuo or RightDuo or Ram3 or Drag3))
                    return;
                var prev = _count;
                RemoveFirst(_aoes, ref _count);
                if (prev == 2 && _count == 1)
                    _aoes[0].OriginXZ -= 5f * MechanicsMath.DirectionFromFacing(_aoes[0].FacingRad);
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                for (var i = 0; i < _count; i++)
                {
                    ref readonly var a = ref _aoes[i];
                    var spec = HazardSpec.Cone(a.OriginXZ, a.FacingRad, 40f, 1.5707964f, world.NowSec, a.ActivationSec, id: a.Id, dangerWeight: i == 0 ? 1.2f : 0.8f, actionId: i == 0 ? a.Id : a.Id - 100u);
                    sink.SubmitHazard(in spec);
                }
            }
        }

        private sealed class GlacipotentOrbComponent : EncounterComponent
        {
            private const uint OrbOid = 0x4C80u;
            private const uint RamsVoiceId = 48633u;
            private readonly ulong[] _orbs = new ulong[8];
            private int _count;
            private bool _active;

            public GlacipotentOrbComponent(EncounterModule module) : base(module) { }

            public override void Reset()
            {
                _count = 0;
                _active = false;
            }

            public override void OnActorCreated(in EncounterActor actor, float nowSec)
            {
                if (actor.DataId == OrbOid && _count < _orbs.Length)
                    _orbs[_count++] = actor.EntityId;
            }

            public override void OnActorDeath(in EncounterActor actor, float nowSec)
            {
                if (actor.DataId != OrbOid)
                    return;
                for (var i = _count - 1; i >= 0; i--)
                {
                    if (_orbs[i] == actor.EntityId)
                    {
                        var last = _count - 1;
                        _orbs[i] = _orbs[last];
                        _count = last;
                    }
                }
                if (_count == 0)
                    _active = false;
            }

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == RamsVoiceId)
                    _active = true;
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (!_active)
                    return;
                for (var i = 0; i < _count; i++)
                {
                    if (!world.TryFindActor(_orbs[i], out var orb))
                        continue;
                    var spec = HazardSpec.Circle(orb.PosXZ, 12f, world.NowSec, world.NowSec + 5f, id: 48635u + (uint)i);
                    sink.SubmitHazard(in spec);
                }
            }
        }

        private sealed class TheDragonsVoiceBossComponent : EncounterComponent
        {
            private const uint CastId = 48634u;
            private const uint OrbOid = 0x4C7Fu;
            private readonly ulong[] _orbs = new ulong[8];
            private int _orbCount;
            private bool _casting;
            private Vector2 _castOrigin;
            private float _castEnd;

            public TheDragonsVoiceBossComponent(EncounterModule module) : base(module) { }

            public override void Reset()
            {
                _orbCount = 0;
                _casting = false;
            }

            public override void RegisterOwnedIds(IMechanicSink sink) => sink.RegisterOwnedActionId(CastId);

            public override void OnActorCreated(in EncounterActor actor, float nowSec)
            {
                if (actor.DataId == OrbOid && _orbCount < _orbs.Length)
                    _orbs[_orbCount++] = actor.EntityId;
            }

            public override void OnActorDestroyed(in EncounterActor actor, float nowSec)
            {
                if (actor.DataId != OrbOid)
                    return;
                for (var i = _orbCount - 1; i >= 0; i--)
                {
                    if (_orbs[i] == actor.EntityId)
                    {
                        var last = _orbCount - 1;
                        _orbs[i] = _orbs[last];
                        _orbCount = last;
                    }
                }
            }

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId != CastId)
                    return;
                _casting = true;
                _castOrigin = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
                _castEnd = cast.EndSec > nowSec ? cast.EndSec : nowSec + 4f;
            }

            public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == CastId)
                    _casting = false;
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (!_casting)
                    return;
                var spec = HazardSpec.Donut(_castOrigin, 8f, 30f, world.NowSec, _castEnd, id: CastId, actionId: CastId);
                sink.SubmitHazard(in spec);
                if (_orbCount <= 2)
                    return;

                Span<Vector2> positions = stackalloc Vector2[_orbCount];
                var valid = 0;
                for (var i = 0; i < _orbCount; i++)
                {
                    if (world.TryFindActor(_orbs[i], out var o))
                        positions[valid++] = o.PosXZ;
                }
                if (valid <= 2)
                    return;

                var bestIdx = -1;
                var bestMinDistSq = float.MinValue;
                for (var i = 0; i < valid; i++)
                {
                    var minDistSq = float.MaxValue;
                    for (var j = 0; j < valid; j++)
                    {
                        if (i == j)
                            continue;
                        var d = Vector2.DistanceSquared(positions[i], positions[j]);
                        if (d < minDistSq)
                            minDistSq = d;
                    }
                    if (minDistSq > bestMinDistSq)
                    {
                        bestMinDistSq = minDistSq;
                        bestIdx = i;
                    }
                }
                if (bestIdx >= 0)
                {
                    var dir = MechanicsMath.NormalizeOrDefault(positions[bestIdx] - _castOrigin, new Vector2(0f, -1f));
                    sink.SubmitGoal(new GoalHintSpec
                    {
                        Kind = GoalHintKind.PointAnchor,
                        TargetXZ = _castOrigin + dir * 6f,
                        RadiusYalms = 2f,
                        Weight = 10f,
                        StartSec = world.NowSec,
                        EndSec = _castEnd
                    });
                }
            }
        }

        private sealed class CacophonyComponent : EncounterComponent
        {
            private const uint OrbOid = 0x4B71u;
            private const uint ChorusId = 50114u;
            private readonly ulong[] _orbs = new ulong[12];
            private int _count;

            public CacophonyComponent(EncounterModule module) : base(module) { }

            public override void Reset() => _count = 0;

            public override void OnActorCreated(in EncounterActor actor, float nowSec)
            {
                if (actor.DataId == OrbOid && _count < _orbs.Length)
                    _orbs[_count++] = actor.EntityId;
            }

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId != ChorusId)
                    return;
                for (var i = _count - 1; i >= 0; i--)
                {
                    if (_orbs[i] == caster.EntityId)
                    {
                        var last = _count - 1;
                        _orbs[i] = _orbs[last];
                        _count = last;
                    }
                }
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                for (var i = 0; i < _count; i++)
                {
                    if (!world.TryFindActor(_orbs[i], out var orb))
                        continue;
                    var spec = HazardSpec.Circle(orb.PosXZ, 6f, world.NowSec, world.NowSec + 1.5f, id: OrbOid + (uint)i);
                    sink.SubmitHazard(in spec);
                }
            }
        }
    }

    private sealed class InconstantGardenerModule : EncounterModule
    {
        public InconstantGardenerModule()
            : base(ArenaBoundsSpec.Unbounded())
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            // Source: Dawntrail/Foray/FATE/InconstantGardener.cs
            ActivatePersistentComponent(new BurstComponent(this));
            ActivatePersistentComponent(new IambicMarchComponent(this));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 48037u, HazardShape.Circle, 10f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 48032u, HazardShape.Circle, 5f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
        }

        private sealed class BurstComponent : EncounterComponent
        {
            private const uint SeedOid = 0x4C43u;
            private const uint HymnId = 48032u;
            private const uint BurstId = 48033u;
            private readonly ulong[] _seeds = new ulong[16];
            private readonly Vector2[] _seedPos = new Vector2[16];
            private int _seedCount;
            private readonly TimedHazard[] _aoes = new TimedHazard[16];
            private int _aoeCount;

            public BurstComponent(EncounterModule module) : base(module) { }

            public override void Reset()
            {
                _seedCount = 0;
                _aoeCount = 0;
            }

            public override void RegisterOwnedIds(IMechanicSink sink) => sink.RegisterOwnedActionId(BurstId);

            public override void OnActorCreated(in EncounterActor actor, float nowSec)
            {
                if (actor.DataId == SeedOid && _seedCount < _seeds.Length)
                {
                    _seeds[_seedCount] = actor.EntityId;
                    _seedPos[_seedCount] = actor.PosXZ;
                    _seedCount++;
                }
            }

            public override void OnActorDestroyed(in EncounterActor actor, float nowSec)
            {
                if (actor.DataId != SeedOid)
                    return;
                for (var i = _seedCount - 1; i >= 0; i--)
                {
                    if (_seeds[i] == actor.EntityId)
                    {
                        var last = _seedCount - 1;
                        _seeds[i] = _seeds[last];
                        _seedPos[i] = _seedPos[last];
                        _seedCount = last;
                    }
                }
            }

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId != HymnId)
                    return;
                var loc = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
                var act = (cast.EndSec > nowSec ? cast.EndSec : nowSec + 6f) + 3.5f;
                for (var i = 0; i < _seedCount && _aoeCount < _aoes.Length; i++)
                {
                    if (Vector2.DistanceSquared(_seedPos[i], loc) <= 25f)
                    {
                        _aoes[_aoeCount++] = new TimedHazard
                        {
                            OwnerId = _seeds[i],
                            OriginXZ = _seedPos[i],
                            ActivationSec = act,
                            Id = BurstId + (uint)_aoeCount
                        };
                    }
                }
            }

            public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId != BurstId)
                    return;
                for (var i = _aoeCount - 1; i >= 0; i--)
                {
                    if (_aoes[i].OwnerId == caster.EntityId)
                    {
                        RemoveAt(_aoes, ref _aoeCount, i);
                        return;
                    }
                }
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                for (var i = 0; i < _aoeCount; i++)
                {
                    ref readonly var a = ref _aoes[i];
                    if (a.ActivationSec - 6f > world.NowSec)
                        continue;
                    var spec = HazardSpec.Circle(a.OriginXZ, 15f, world.NowSec, a.ActivationSec, id: a.Id, actionId: BurstId);
                    sink.SubmitHazard(in spec);
                }
            }
        }

        private sealed class IambicMarchComponent : EncounterComponent
        {
            private const uint ForwardStatus = 5142u;
            private const uint AboutFaceStatus = 5143u;
            private bool _active;
            private bool _isForward;
            private float _endSec;

            public IambicMarchComponent(EncounterModule module) : base(module) { }

            public override void Reset() => _active = false;

            public override void OnStatusGain(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
            {
                if (!actor.IsPlayer)
                    return;
                if (status.StatusId is ForwardStatus or AboutFaceStatus)
                {
                    _active = true;
                    _isForward = status.StatusId == ForwardStatus;
                    _endSec = nowSec + MathF.Max(0.5f, status.RemainingSec);
                }
            }

            public override void OnStatusLose(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
            {
                if (actor.IsPlayer && status.StatusId is ForwardStatus or AboutFaceStatus)
                    _active = false;
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (!_active)
                    return;
                var dirOffset = _isForward ? 0f : MathF.PI;
                sink.SubmitKinematicsOverride(new KinematicsSpec
                {
                    Kind = KinematicsKind.ForcedMarch,
                    OriginXZ = world.Player.PosXZ,
                    DirectionRad = dirOffset,
                    DistanceYalms = 12f,
                    StartSec = world.NowSec,
                    EndSec = _endSec,
                    TargetPartyMask = world.PlayerSlot >= 0 ? PartyBitMask.FromSlot(world.PlayerSlot) : PartyBitMask.All8
                });

                if (world.HasPrimaryBoss)
                {
                    var awayAngle = MechanicsMath.FacingFromDirection(world.Player.PosXZ - world.PrimaryBoss.PosXZ);
                    var requiredFacing = MechanicsMath.NormalizeSignedAngle(awayAngle - dirOffset);
                    // Forbid all facings outside a +-10 deg cone around requiredFacing (mirroring BMR's 170 deg arc).
                    sink.SubmitForbiddenFacingArc(new ForbiddenFacingArc
                    {
                        CenterAngleRad = MechanicsMath.NormalizeSignedAngle(requiredFacing + MathF.PI),
                        HalfAngleRad = 2.9670597f,
                        ActivateAtSec = world.NowSec,
                        ExpireAtSec = _endSec
                    });
                }
            }
        }
    }
}
