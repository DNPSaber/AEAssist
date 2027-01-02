using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.DD2d21065;

/// <summary>
/// Generated from BossModReborn CFC 39 for duty 'd_d2d2_1065' (Territory 1065).
/// </summary>
public sealed class DD2d21065EncounterScript : MultiBossEncounterScript
{
    public const string Key = "d_d2d2_1065";
    public const uint MapTerritoryId = 1065u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public DD2d21065EncounterScript()
    {
        RegisterBoss(new D031RangdaModule(), [0xEA6u]);
        RegisterBoss(new D032GyascutusModule(), [0x3970u]);
        RegisterBoss(new D033NidhoggModule(), [0x39CAu]);
    }

    private sealed class D031RangdaModule : EncounterModule
    {
        public D031RangdaModule()
            : base(ArenaBoundsSpec.Circle(new Vector2(334.75f, -202.76f), 25.69f))
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            // Source: Heavensward/Dungeon/D03Aery/D031Rangda.cs
            ActivatePersistentComponent(new AddsPriorityComponent(this, [0xEA7u], priority: 20, reasonCode: "leyak"));
            ActivatePersistentComponent(new ElectrocutionBaitComponent(this));
            ActivatePersistentComponent(new IonosphericChargeComponent(this));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 3889u, HazardShape.Donut, 60f, 8f, 0f, AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 7.0f));
            ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Circle, 5f, 0f, actionId: 0u, iconId: 0u, tetherId: 6u, isTankBuster: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 3893u, HazardShape.Circle, 3f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 3.0f));
            ActivatePersistentComponent(new CleaveComponent(this, 3887u, HazardShape.Cone, 12.9f, 1.047f, activeOnlyDuringCast: false, enemyOids: [0xEA6u]));
        }

        /// <summary>Tracks Electrocution line baits (64.9x5) targeting up to 3 players.</summary>
        private sealed class ElectrocutionBaitComponent(EncounterModule module) : EncounterComponent(module)
        {
            private const uint VisualActionId = 3890u;
            private const uint HitActionId = 3891u;
            private bool _active;
            private ulong _casterId;
            private float _endSec;
            private int _hits;

            public override void Reset()
            {
                _active = false;
                _hits = 0;
            }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(VisualActionId);
                sink.RegisterOwnedActionId(HitActionId);
            }

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId != VisualActionId)
                    return;
                _active = true;
                _casterId = caster.EntityId;
                _hits = 0;
                _endSec = (cast.EndSec > nowSec ? cast.EndSec : nowSec + 3f) + 0.9f;
            }

            public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId != HitActionId || !_active)
                    return;
                if (++_hits >= 3)
                {
                    _active = false;
                    _hits = 0;
                }
            }

            public override void Update(in EncounterWorldView world)
            {
                if (_active && world.NowSec > _endSec + 1.5f)
                    _active = false;
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                var endSec = _endSec;
                if (!_active || endSec <= world.NowSec || !world.TryFindActor(_casterId, out var caster))
                    return;
                var selfId = world.Player.EntityId;
                for (var i = 0; i < world.Party.Length; i++)
                {
                    ref readonly var member = ref world.Party[i];
                    if (member.IsDead || member.EntityId == selfId)
                        continue;
                    var delta = member.PosXZ - caster.PosXZ;
                    if (delta.LengthSquared() < 0.01f)
                        continue;
                    var facing = MechanicsMath.FacingFromDirection(delta);
                    sink.SubmitHazard(HazardSpec.Rect(
                        caster.PosXZ,
                        facing,
                        64.9f,
                        2.5f,
                        MathF.Max(world.NowSec, endSec - 0.35f),
                        endSec,
                        certainty: HazardCertainty.AllyOwnedDynamic,
                        ownerEntityId: member.EntityId,
                        id: HazardSpec.InstanceId(HitActionId, member.EntityId),
                        dangerWeight: 1.5f,
                        actionId: HitActionId));
                }
            }
        }

        /// <summary>Guides player with Lightning tether (6) to pass it to a Blackened Statue (0xEA8).</summary>
        private sealed class IonosphericChargeComponent(EncounterModule module) : EncounterComponent(module)
        {
            private const uint TetherId = 6u;
            private const uint StatueDataId = 0xEA8u;
            private ulong _tetherSourceId;
            private ulong _tetherTargetId;
            private float _endSec;

            public override void Reset()
            {
                _tetherSourceId = 0UL;
                _tetherTargetId = 0UL;
            }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedTetherId(TetherId);
            }

            public override void OnTethered(in EncounterActor source, in ActorTetherEvent tether, float nowSec)
            {
                if (tether.TetherId == TetherId && tether.TargetEntityId != 0UL)
                {
                    _tetherSourceId = source.EntityId;
                    _tetherTargetId = tether.TargetEntityId;
                    _endSec = nowSec + 10.1f;
                }
            }

            public override void OnUntethered(in EncounterActor source, in ActorTetherEvent tether, float nowSec)
            {
                if ((tether.TetherId == 0u || tether.TetherId == TetherId)
                    && (tether.TargetEntityId == _tetherTargetId
                        || (tether.TargetEntityId == 0UL && source.EntityId != 0UL && (source.EntityId == _tetherSourceId || source.EntityId == _tetherTargetId))))
                {
                    _tetherSourceId = 0UL;
                    _tetherTargetId = 0UL;
                }
            }

            public override void Update(in EncounterWorldView world)
            {
                if (_tetherTargetId != 0UL && world.NowSec > _endSec + 0.5f)
                {
                    _tetherSourceId = 0UL;
                    _tetherTargetId = 0UL;
                }
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (_tetherTargetId == 0UL || _tetherTargetId != world.Player.EntityId)
                    return;
                for (var i = 0; i < world.Actors.Length; i++)
                {
                    ref readonly var statue = ref world.Actors[i];
                    if (statue.DataId != StatueDataId || statue.IsDead)
                        continue;
                    sink.SubmitGoal(new GoalHintSpec
                    {
                        Kind = GoalHintKind.SoakDisk,
                        TargetXZ = statue.PosXZ,
                        RadiusYalms = 4f,
                        TargetPartyMask = world.PlayerSlot >= 0 ? PartyBitMask.FromSlot(world.PlayerSlot) : PartyBitMask.All8,
                        Weight = 6f,
                        StartSec = world.NowSec,
                        EndSec = _endSec,
                        IsMandatory = true
                    });
                }
            }
        }
    }

    private sealed class D032GyascutusModule : EncounterModule
    {
        private static readonly Vector2 ArenaCenter = new(11.978f, 67.979f);

        public D032GyascutusModule()
            : base(ArenaBoundsSpec.Circle(ArenaCenter, 26.5f))
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            // Source: Heavensward/Dungeon/D03Aery/D032Gyascutus.cs
            ActivatePersistentComponent(new ArenaChangeComponent(this, ArenaCenter));
            ActivatePersistentComponent(new BodySlamCenterComponent(this, ArenaCenter));
            ActivatePersistentComponent(new KnockbackComponent(this, 31234u, 10f, isRadial: true, ignoreImmunity: false, isDrawIn: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 30190u, HazardShape.Donut, 20f, 11f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 8.0f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 30184u, HazardShape.Circle, 10f, 0f, 0f, AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 10.0f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 30191u, HazardShape.Circle, 12f, 0f, 0f, AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 4.0f));
            ActivatePersistentComponent(new CombatHintsComponent(this, [
                new CombatHintRule { Kind = CombatHintKind.TankBuster, ActionId = 30193u, StatusId = 0u, Severity = 4, HintCode = "tankbuster" },
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 31233u, StatusId = 0u, Severity = 3, HintCode = "raidwide" },
            ]));
        }

        /// <summary>Shrinks arena from 26.5y to 19.9y on MapEffect(0, 0x00020001) after Inflammable Fumes.</summary>
        private sealed class ArenaChangeComponent(EncounterModule module, Vector2 center) : EncounterComponent(module)
        {
            private const uint FumesActionId = 30181u;
            private bool _warningActive;
            private bool _shrunk;
            private float _warningEndSec;

            public override void Reset()
            {
                _warningActive = false;
                _shrunk = false;
                Module.ClearArenaModifier(10);
            }

            public override void RegisterOwnedIds(IMechanicSink sink) => sink.RegisterOwnedActionId(FumesActionId);

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == FumesActionId && !_shrunk)
                {
                    _warningActive = true;
                    _warningEndSec = (cast.EndSec > nowSec ? cast.EndSec : nowSec + 4f) + 0.8f;
                }
            }

            public override void OnMapEffect(in MapEffectEvent mapEffect)
            {
                if (mapEffect.Index == 0 && mapEffect.State == 0x00020001u)
                {
                    _shrunk = true;
                    _warningActive = false;
                    Module.SetArenaModifier(10, 20, ArenaModifierOp.ReplaceOuter, ArenaBoundsSpec.Circle(center, 19.9f));
                }
            }

            public override void Update(in EncounterWorldView world)
            {
                if (_warningActive && world.NowSec > _warningEndSec + 0.5f)
                    _warningActive = false;
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (_shrunk)
                    sink.SetArenaBounds(ArenaBoundsSpec.Circle(center, 19.9f));
                if (_warningActive && _warningEndSec > world.NowSec)
                    sink.SubmitHazard(HazardSpec.Donut(center, 19.9f, 27f, MathF.Max(world.NowSec, _warningEndSec - 0.35f), _warningEndSec, id: FumesActionId, actionId: FumesActionId));
            }
        }

        /// <summary>Stay within 9y of arena center during Body Slam knockback.</summary>
        private sealed class BodySlamCenterComponent(EncounterModule module, Vector2 center) : EncounterComponent(module)
        {
            private const uint BodySlamActionId = 31234u;
            private bool _active;
            private float _endSec;

            public override void Reset() => _active = false;
            public override void RegisterOwnedIds(IMechanicSink sink) => sink.RegisterOwnedActionId(BodySlamActionId);

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId != BodySlamActionId)
                    return;
                _active = true;
                _endSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 4f;
            }

            public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == BodySlamActionId)
                    _active = false;
            }

            public override void Update(in EncounterWorldView world)
            {
                if (_active && world.NowSec > _endSec + 0.5f)
                    _active = false;
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                var endSec = _endSec;
                if (_active && endSec > world.NowSec)
                    sink.SubmitHazard(HazardSpec.Donut(center, 9f, 27f, MathF.Max(world.NowSec, endSec - 0.35f), endSec, id: BodySlamActionId, dangerWeight: 2f, actionId: BodySlamActionId));
            }
        }
    }

    private sealed class D033NidhoggModule : EncounterModule
    {
        public D033NidhoggModule()
            : base(ArenaBoundsSpec.Circle(new Vector2(35f, -267f), 32.5f))
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            // Source: Heavensward/Dungeon/D03Aery/D033Nidhogg.cs
            ActivatePersistentComponent(new AddsPriorityComponent(this, [0x39CBu], priority: 30, reasonCode: "sable_price"));
            ActivatePersistentComponent(new AddsPriorityComponent(this, [0x39CCu, 0x39CDu], priority: 15, reasonCode: "nidhogg_add"));
            ActivatePersistentComponent(new FettersComponent(this));
            ActivatePersistentComponent(new TouchdownHintComponent(this));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 30209u, HazardShape.Rect, 30f, 4f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 4.0f));
            ActivatePersistentComponent(new StackWithCastComponent(this, 30224u, 6f, isDonutStack: false, donutInnerRadiusYalms: 0f, defaultDurationSec: 7.0f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 30200u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 4.0f));
            ActivatePersistentComponent(new SpreadFromCastComponent(this, 30202u, 6f, defaultDurationSec: 5.0f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 30198u, HazardShape.Rect, 80f, 11f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 5.0f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 30195u, HazardShape.Rect, 30f, 34f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 3.5f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 30197u, HazardShape.Rect, 68f, 8f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 3.5f));
            ActivatePersistentComponent(new CombatHintsComponent(this, [
                new CombatHintRule { Kind = CombatHintKind.TankBuster, ActionId = 30205u, StatusId = 0u, Severity = 4, HintCode = "tankbuster" },
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 30207u, StatusId = 0u, Severity = 3, HintCode = "raidwide" },
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 30206u, StatusId = 0u, Severity = 3, HintCode = "raidwide" },
            ]));
        }

        /// <summary>Tracks Sable Weave fetters and pulls non-chained allies toward The Sable Price.</summary>
        private sealed class FettersComponent(EncounterModule module) : EncounterComponent(module)
        {
            private const uint SableWeaveActionId = 30204u;
            private const uint SablePriceDataId = 0x39CBu;
            private const uint FettersStatusId = 3324u;
            private ulong _chainTargetId;
            private bool _casting;
            private bool _chained;
            private float _expireSec;

            public override void Reset()
            {
                _chainTargetId = 0UL;
                _casting = false;
                _chained = false;
                _expireSec = 0f;
            }

            public override void RegisterOwnedIds(IMechanicSink sink) => sink.RegisterOwnedActionId(SableWeaveActionId);

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == SableWeaveActionId)
                {
                    _chainTargetId = cast.TargetEntityId;
                    _casting = true;
                    var end = cast.EndSec > nowSec ? cast.EndSec : nowSec + 8f;
                    _expireSec = MathF.Max(_expireSec, end + 2f);
                }
            }

            public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == SableWeaveActionId)
                    _casting = false;
            }

            public override void OnStatusGain(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
            {
                if (status.StatusId != FettersStatusId)
                    return;
                _chainTargetId = actor.EntityId;
                _chained = true;
                _expireSec = MathF.Max(_expireSec, nowSec + 10f);
            }

            public override void OnStatusLose(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
            {
                if (status.StatusId == FettersStatusId && actor.EntityId == _chainTargetId)
                {
                    _chained = false;
                    _casting = false;
                    _chainTargetId = 0UL;
                    _expireSec = 0f;
                }
            }

            public override void Update(in EncounterWorldView world)
            {
                if (_chainTargetId == 0UL)
                    return;
                if (world.NowSec > _expireSec)
                {
                    _chained = false;
                    _casting = false;
                    _chainTargetId = 0UL;
                    _expireSec = 0f;
                    return;
                }
                var hasFetters = world.HasStatus(_chainTargetId, FettersStatusId);
                if (hasFetters)
                    _chained = true;
                else if (!_casting)
                {
                    _chained = false;
                    _chainTargetId = 0UL;
                    _expireSec = 0f;
                }
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (_chainTargetId == 0UL || (!_casting && !_chained))
                    return;

                if (_chained)
                {
                    sink.SubmitCombatHint(new CombatHintSpec
                    {
                        Kind = CombatHintKind.Raidwide,
                        TargetEntityId = _chainTargetId,
                        ActionOrStatusId = FettersStatusId,
                        TriggerAtSec = world.NowSec + 1f,
                        Severity = 4,
                        HintCode = "destroy_fetters"
                    });
                }

                for (var i = 0; i < world.Actors.Length; i++)
                {
                    ref readonly var fetter = ref world.Actors[i];
                    if (fetter.DataId != SablePriceDataId || fetter.IsDead)
                        continue;
                    var safeRad = fetter.HitboxRadius + 3f;
                    sink.SubmitHazard(HazardSpec.Donut(
                        fetter.PosXZ,
                        safeRad,
                        40f,
                        world.NowSec,
                        world.NowSec + 1f,
                        id: HazardSpec.InstanceId(SablePriceDataId, fetter.EntityId),
                        dangerWeight: 1.5f,
                        actionId: SableWeaveActionId));
                    break;
                }
            }
        }

        /// <summary>Predicts Touchdown raidwide 7.3s after Massacre.</summary>
        private sealed class TouchdownHintComponent(EncounterModule module) : EncounterComponent(module)
        {
            private const uint MassacreActionId = 30207u;
            private const uint TouchdownActionId = 30199u;
            private float _hitAtSec;

            public override void Reset() => _hitAtSec = 0f;
            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(MassacreActionId);
                sink.RegisterOwnedActionId(TouchdownActionId);
            }

            public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == MassacreActionId)
                    _hitAtSec = nowSec + 7.3f;
                else if (cast.ActionId == TouchdownActionId)
                    _hitAtSec = 0f;
            }

            public override void Update(in EncounterWorldView world)
            {
                if (_hitAtSec > 0f && world.NowSec > _hitAtSec + 1f)
                    _hitAtSec = 0f;
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (_hitAtSec <= 0f)
                    return;
                sink.SubmitCombatHint(new CombatHintSpec
                {
                    Kind = CombatHintKind.Raidwide,
                    ActionOrStatusId = TouchdownActionId,
                    TriggerAtSec = _hitAtSec,
                    Severity = 3,
                    HintCode = "touchdown_raidwide"
                });
            }
        }
    }
}
