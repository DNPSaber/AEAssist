using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.D17baelsarsWall;

/// <summary>
/// Generated from BossModReborn CFC 219 for duty 'd17baelsars_wall' (Territory 1114), with custom-logic parity.
/// </summary>
public sealed class D17baelsarsWallEncounterScript : MultiBossEncounterScript
{
    public const string Key = "d17baelsars_wall";
    public const uint MapTerritoryId = 1114u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public D17baelsarsWallEncounterScript()
    {
        RegisterBoss(new D171MagitekPredatorModule(), [0x1938u]);
        RegisterBoss(new D172ArmoredWeaponModule(), [0x193Au]);
        RegisterBoss(new D173TheGriffinModule(), [0x193Du]);
    }

    private sealed class D171MagitekPredatorModule : EncounterModule
    {
        private const uint OidSkyArmorReinforcement = 0x1939u;
        private const uint AidMagitekMissile = 7348u;
        private const uint SidPrey = 562u;

        public D171MagitekPredatorModule()
            : base(ArenaBoundsSpec.Rect(new Vector2(-174f, 73f), 19.5f, 19.5f))
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            // Source: Heavensward/Dungeon/D17BaelsarsWall/D171MagitekPredator.cs
            ActivatePersistentComponent(new SimpleAoeComponent(this, 7347u, HazardShape.Rect, 42.94f, 3f, 0f, AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 3f));
            ActivatePersistentComponent(new AddsPriorityComponent(this, [OidSkyArmorReinforcement], priority: 10, kind: PriorityTargetKind.FocusAdd, reasonCode: "focus_add"));
            ActivatePersistentComponent(new MagitekMissileComponent(this));
            ActivatePersistentComponent(new CombatHintsComponent(this, [
                new CombatHintRule { Kind = CombatHintKind.TankBuster, ActionId = 7346u, StatusId = 0u, Severity = 4, HintCode = "tankbuster" },
            ]));
        }

        private sealed class MagitekMissileComponent : EncounterComponent
        {
            private const int MaxTargets = 8;

            private struct PreyEntry
            {
                public ulong TargetId;
                public float TriggerAtSec;
            }

            private readonly PreyEntry[] _targets = new PreyEntry[MaxTargets];
            private int _count;

            public MagitekMissileComponent(EncounterModule module) : base(module) { }

            public override void Reset()
            {
                Array.Clear(_targets, 0, _count);
                _count = 0;
            }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(AidMagitekMissile);
            }

            public override void OnStatusGain(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
            {
                if (status.StatusId != SidPrey || _count >= MaxTargets)
                    return;

                for (var i = 0; i < _count; i++)
                {
                    if (_targets[i].TargetId == actor.EntityId)
                    {
                        _targets[i].TriggerAtSec = nowSec + 5f;
                        return;
                    }
                }

                _targets[_count++] = new PreyEntry { TargetId = actor.EntityId, TriggerAtSec = nowSec + 5f };
            }

            public override void OnStatusLose(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
            {
                if (status.StatusId == SidPrey)
                    RemoveByTarget(actor.EntityId);
            }

            public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == AidMagitekMissile)
                    RemoveByTarget(cast.TargetEntityId);
            }

            public override void Update(in EncounterWorldView world)
            {
                for (var i = _count - 1; i >= 0; i--)
                {
                    if (world.NowSec > _targets[i].TriggerAtSec + 0.5f)
                        RemoveAt(i);
                }
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                for (var i = 0; i < _count; i++)
                {
                    ref readonly var t = ref _targets[i];
                    sink.SubmitCombatHint(new CombatHintSpec
                    {
                        Kind = CombatHintKind.HealCheck,
                        TargetEntityId = t.TargetId,
                        ActionOrStatusId = AidMagitekMissile,
                        TriggerAtSec = t.TriggerAtSec,
                        Severity = 4,
                        HintCode = "prey_missile"
                    });
                }
            }

            private void RemoveByTarget(ulong targetId)
            {
                if (targetId == 0UL)
                    return;
                for (var i = _count - 1; i >= 0; i--)
                {
                    if (_targets[i].TargetId == targetId)
                        RemoveAt(i);
                }
            }

            private void RemoveAt(int index)
            {
                var rem = _count - index - 1;
                if (rem > 0)
                    Array.Copy(_targets, index + 1, _targets, index, rem);
                _targets[--_count] = default;
            }
        }
    }

    private sealed class D172ArmoredWeaponModule : EncounterModule
    {
        public D172ArmoredWeaponModule()
            : base(ArenaBoundsSpec.Rect(new Vector2(116f, 0f), 19.5f, 19.5f))
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            // Source: Heavensward/Dungeon/D17BaelsarsWall/D172ArmoredWeapon.cs
            ActivatePersistentComponent(new SimpleAoeComponent(this, 7360u, HazardShape.Rect, 40.94f, 1f, 0f, AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 4f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 31469u, HazardShape.Circle, 5f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 4f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 7355u, HazardShape.Circle, 5f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 4f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 31352u, HazardShape.Circle, 5f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 2f));
            ActivatePersistentComponent(new StayMoveComponent(this, pyreticStatusId: 1132u));
            ActivatePersistentComponent(new CombatHintsComponent(this, [
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 7356u, StatusId = 0u, Severity = 3, HintCode = "raidwide" },
            ]));
        }
    }

    private sealed class D173TheGriffinModule : EncounterModule
    {
        private static readonly Vector2 ArenaCenter = new(351.24f, 391.86f);
        private const uint OidBoss = 0x193Du;
        private const uint OidRestraintCollar = 0x193Eu;
        private const uint OidBladeOfTheGriffin = 0x193Fu;
        private const uint AidBigBoot = 7367u;
        private const uint AidRestraintCollar = 7369u;
        private const uint AidCorrosion = 7372u;
        private const uint IconKnockback = 22u;
        private const uint IconFetters = 1u;
        private const uint SidFetters = 3421u;

        public D173TheGriffinModule()
            : base(ArenaBoundsSpec.Circle(ArenaCenter, 19.1f))
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            // Source: Heavensward/Dungeon/D17BaelsarsWall/D173TheGriffin.cs
            ActivatePersistentComponent(new GriffinPriorityComponent(this));
            ActivatePersistentComponent(new RestraintCollarComponent(this));
            ActivatePersistentComponent(new BigBootComponent(this));
            ActivatePersistentComponent(new CorrosionComponent(this));
            ActivatePersistentComponent(new Gaze(this, 7364u, invertLookAt: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 7365u, HazardShape.Cone, 41.5f, 1.571f, 0f, AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 4.5f));
            ActivatePersistentComponent(new CombatHintsComponent(this, [
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 7370u, StatusId = 0u, Severity = 3, HintCode = "raidwide" },
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 7363u, StatusId = 0u, Severity = 3, HintCode = "raidwide" },
                new CombatHintRule { Kind = CombatHintKind.TankBuster, ActionId = 7362u, StatusId = 0u, Severity = 4, HintCode = "tankbuster" },
            ]));
        }

        private sealed class GriffinPriorityComponent : EncounterComponent
        {
            public GriffinPriorityComponent(EncounterModule module) : base(module) { }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                for (var i = 0; i < world.Actors.Length; i++)
                {
                    ref readonly var actor = ref world.Actors[i];
                    if (actor.IsDead || !actor.IsTargetable || !actor.IsHostile)
                        continue;

                    if (actor.DataId == OidRestraintCollar)
                    {
                        sink.SubmitPriorityTarget(new PriorityTargetSpec
                        {
                            EntityId = actor.EntityId,
                            DataId = actor.DataId,
                            Kind = PriorityTargetKind.FocusAdd,
                            Priority = 20,
                            ReasonCode = "destroy_collar"
                        });
                    }
                    else if (actor.DataId == OidBladeOfTheGriffin && Vector2.DistanceSquared(actor.PosXZ, ArenaCenter) <= 25f)
                    {
                        sink.SubmitPriorityTarget(new PriorityTargetSpec
                        {
                            EntityId = actor.EntityId,
                            DataId = actor.DataId,
                            Kind = PriorityTargetKind.FocusAdd,
                            Priority = 20,
                            ReasonCode = "destroy_center_blade"
                        });
                    }
                    else if (actor.DataId == OidBoss)
                    {
                        sink.SubmitPriorityTarget(new PriorityTargetSpec
                        {
                            EntityId = actor.EntityId,
                            DataId = actor.DataId,
                            Kind = PriorityTargetKind.FocusAdd,
                            Priority = 10,
                            ReasonCode = "focus_boss"
                        });
                    }
                }
            }
        }

        private sealed class RestraintCollarComponent : EncounterComponent
        {
            private ulong _chainTargetId;
            private bool _chainsActive;
            private bool _casting;
            private float _hintEndSec;

            public RestraintCollarComponent(EncounterModule module) : base(module) { }

            public override void Reset()
            {
                _chainTargetId = 0UL;
                _chainsActive = false;
                _casting = false;
                _hintEndSec = 0f;
            }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedHeadmarkerId(IconFetters);
                sink.RegisterOwnedActionId(AidRestraintCollar);
            }

            public override void OnEventIcon(in EncounterActor actor, uint iconId, ulong targetEntityId, float nowSec)
            {
                if (iconId != IconFetters)
                    return;

                _chainTargetId = targetEntityId != 0UL ? targetEntityId : actor.EntityId;
                _casting = true;
                _hintEndSec = nowSec + 6f;
            }

            public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == AidRestraintCollar)
                    _casting = false;
            }

            public override void OnStatusGain(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
            {
                if (status.StatusId != SidFetters)
                    return;

                if (_chainTargetId == 0UL || actor.EntityId == _chainTargetId)
                {
                    _chainTargetId = actor.EntityId;
                    _chainsActive = true;
                    _hintEndSec = nowSec + MathF.Max(1f, status.RemainingSec);
                }
            }

            public override void OnStatusLose(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
            {
                if (status.StatusId != SidFetters || actor.EntityId != _chainTargetId)
                    return;

                if (!_casting)
                {
                    _chainTargetId = 0UL;
                    _chainsActive = false;
                }
            }

            public override void Update(in EncounterWorldView world)
            {
                if (_chainTargetId == 0UL)
                    return;

                var fettered = world.HasStatus(_chainTargetId, SidFetters);
                if (fettered)
                    _chainsActive = true;
                else if (!_casting)
                {
                    _chainTargetId = 0UL;
                    _chainsActive = false;
                }
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (_chainTargetId != 0UL)
                {
                    sink.SubmitCombatHint(new CombatHintSpec
                    {
                        Kind = CombatHintKind.HealCheck,
                        TargetEntityId = _chainTargetId,
                        ActionOrStatusId = _chainsActive ? SidFetters : AidRestraintCollar,
                        TriggerAtSec = _hintEndSec > world.NowSec ? _hintEndSec : world.NowSec + 2f,
                        Severity = _chainsActive ? (byte)4 : (byte)3,
                        HintCode = _chainsActive ? "destroy_fetters" : "fetters_incoming"
                    });
                }

                for (var i = 0; i < world.Actors.Length; i++)
                {
                    ref readonly var actor = ref world.Actors[i];
                    if (actor.DataId != OidRestraintCollar || actor.IsDead || !actor.IsTargetable)
                        continue;

                    sink.SubmitGoal(new GoalHintSpec
                    {
                        Kind = GoalHintKind.PointAnchor,
                        TargetXZ = actor.PosXZ,
                        RadiusYalms = MathF.Max(1f, actor.HitboxRadius + 2.6f),
                        DeadbandYalms = 1f,
                        Weight = 9f,
                        StartSec = world.NowSec,
                        EndSec = world.NowSec + 1f,
                        IsMandatory = true
                    });
                    sink.SubmitRadarMarker(new RadarMarkerSpec
                    {
                        Id = 0x193E0001u,
                        Kind = RadarMarkerKind.CircleRing,
                        PosXZ = actor.PosXZ,
                        RadiusYalms = MathF.Max(1f, actor.HitboxRadius + 1f),
                        Label = "COLLAR"
                    });
                    return;
                }
            }
        }

        private sealed class BigBootComponent : EncounterComponent
        {
            private ulong _targetId;
            private Vector2 _originXZ;
            private float _startSec;
            private float _endSec;

            public BigBootComponent(EncounterModule module) : base(module) { }

            public override void Reset()
            {
                _targetId = 0UL;
                _originXZ = Vector2.Zero;
                _startSec = 0f;
                _endSec = 0f;
            }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedHeadmarkerId(IconKnockback);
                sink.RegisterOwnedActionId(AidBigBoot);
            }

            public override void OnEventIcon(in EncounterActor actor, uint iconId, ulong targetEntityId, float nowSec)
            {
                if (iconId != IconKnockback)
                    return;

                _targetId = targetEntityId != 0UL ? targetEntityId : actor.EntityId;
                _startSec = nowSec;
                _endSec = nowSec + 5f;
            }

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId != AidBigBoot)
                    return;

                if (cast.TargetEntityId != 0UL)
                    _targetId = cast.TargetEntityId;
                _originXZ = caster.PosXZ;
                _startSec = nowSec;
                _endSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 3f;
            }

            public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == AidBigBoot)
                    _targetId = 0UL;
            }

            public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == AidBigBoot)
                    _targetId = 0UL;
            }

            public override void Update(in EncounterWorldView world)
            {
                if (_targetId != 0UL && world.NowSec > _endSec + 0.5f)
                    _targetId = 0UL;
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (_targetId == 0UL || _targetId != world.Player.EntityId)
                    return;

                var origin = world.HasPrimaryBoss ? world.PrimaryBoss.PosXZ : _originXZ;
                sink.SubmitKinematicsOverride(new KinematicsSpec
                {
                    Kind = KinematicsKind.Knockback,
                    OriginXZ = origin,
                    DistanceYalms = 15f,
                    StartSec = _startSec,
                    EndSec = _endSec,
                    IsRadial = true,
                    ImmuneCanNegate = false,
                    TargetPartyMask = world.PlayerSlot >= 0 ? PartyBitMask.FromSlot(world.PlayerSlot) : PartyBitMask.All8
                });
            }
        }

        private sealed class CorrosionComponent : EncounterComponent
        {
            private const int MaxEntries = 32;

            private struct CastEntry
            {
                public ulong CasterId;
                public Vector2 OriginXZ;
                public float StartSec;
                public float EndSec;
            }

            private readonly CastEntry[] _entries = new CastEntry[MaxEntries];
            private int _count;

            public CorrosionComponent(EncounterModule module) : base(module) { }

            public override void Reset()
            {
                Array.Clear(_entries, 0, _count);
                _count = 0;
            }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(AidCorrosion);
            }

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId != AidCorrosion || _count >= MaxEntries)
                    return;

                _entries[_count++] = new CastEntry
                {
                    CasterId = caster.EntityId,
                    OriginXZ = cast.HasLocation ? cast.LocationXZ : caster.PosXZ,
                    StartSec = nowSec,
                    EndSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 20f
                };
            }

            public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == AidCorrosion)
                    RemoveByCaster(caster.EntityId);
            }

            public override void OnActorDeath(in EncounterActor actor, float nowSec)
            {
                if (actor.DataId == OidBladeOfTheGriffin)
                    RemoveByCaster(actor.EntityId);
            }

            public override void OnActorDestroyed(in EncounterActor actor, float nowSec)
            {
                if (actor.DataId == OidBladeOfTheGriffin)
                    RemoveByCaster(actor.EntityId);
            }

            public override void Update(in EncounterWorldView world)
            {
                for (var i = _count - 1; i >= 0; i--)
                {
                    if (world.NowSec > _entries[i].EndSec + 0.25f)
                        RemoveAt(i);
                }
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (_count == 0)
                    return;

                var totalBlades = 0;
                var aliveBlades = 0;
                for (var i = 0; i < world.Actors.Length; i++)
                {
                    ref readonly var actor = ref world.Actors[i];
                    if (actor.DataId != OidBladeOfTheGriffin)
                        continue;
                    totalBlades++;
                    if (!actor.IsDead)
                        aliveBlades++;
                }

                // Suppress Corrosion AOEs when all 9 blades are still alive (focus center blade first).
                if (totalBlades == 0 || (totalBlades >= 9 && aliveBlades == totalBlades))
                    return;

                for (var i = 0; i < _count; i++)
                {
                    ref readonly var e = ref _entries[i];
                    sink.SubmitHazard(HazardSpec.Circle(e.OriginXZ, 9f, e.StartSec, e.EndSec, ownerEntityId: e.CasterId, id: AidCorrosion ^ unchecked((uint)e.CasterId), actionId: AidCorrosion));
                }
            }

            private void RemoveByCaster(ulong casterId)
            {
                for (var i = _count - 1; i >= 0; i--)
                {
                    if (_entries[i].CasterId == casterId)
                        RemoveAt(i);
                }
            }

            private void RemoveAt(int index)
            {
                var rem = _count - index - 1;
                if (rem > 0)
                    Array.Copy(_entries, index + 1, _entries, index, rem);
                _entries[--_count] = default;
            }
        }
    }
}
