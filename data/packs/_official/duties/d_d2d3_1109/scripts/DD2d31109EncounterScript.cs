using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.DD2d31109;

/// <summary>
/// Generated from BossModReborn CFC 31 for duty 'd_d2d3_1109' (Territory 1109).
/// </summary>
public sealed class DD2d31109EncounterScript : MultiBossEncounterScript
{
    public const string Key = "d_d2d3_1109";
    public const uint MapTerritoryId = 1109u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public DD2d31109EncounterScript()
    {
        RegisterBoss(new D051DemonTomeModule(), [0xE82u]);
        RegisterBoss(new D052ByblosModule(), [0xE83u]);
        RegisterBoss(new D053EverlivingBibliotaphModule(), [0xE84u]);
    }

    private sealed class D051DemonTomeModule : EncounterModule
    {
        public D051DemonTomeModule()
            : base(ArenaBoundsSpec.Rect(new Vector2(0f, 0f), 19.5f, 9.5f))
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            // Source: Heavensward/Dungeon/D05GreatGubalLibrary/D051DemonTome.cs
            ActivatePersistentComponent(new DisclosureSpinComponent(this));
            ActivatePersistentComponent(new ThinIceComponent(this, 911u, slideDistanceYalms: 15f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 4818u, HazardShape.Rect, 20.5f, 11f, 0f, AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 8f));
            ActivatePersistentComponent(new KnockbackComponent(this, 3519u, 20f, isRadial: false, ignoreImmunity: false, isDrawIn: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 3521u, HazardShape.Rect, 57.84f, 3.5f, 0f, AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 3f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 3520u, HazardShape.Rect, 57.84f, 4f, 0f, AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 3f));
            ActivatePersistentComponent(new CombatHintsComponent(this, [
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 3961u, StatusId = 0u, Severity = 3, HintCode = "raidwide" },
            ]));
        }

        /// <summary>Tracks Disclosure Spin (12.5y circle around boss) from Disclosure cast until spin finishes.</summary>
        private sealed class DisclosureSpinComponent(EncounterModule module) : EncounterComponent(module)
        {
            private const uint DisclosureActionId = 4818u;
            private const uint SpinActionId = 3989u;
            private bool _active;
            private float _endSec;

            public override void Reset() => _active = false;
            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(DisclosureActionId);
                sink.RegisterOwnedActionId(SpinActionId);
            }

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId != DisclosureActionId)
                    return;
                _active = true;
                _endSec = (cast.EndSec > nowSec ? cast.EndSec : nowSec + 8f) + 2.4f;
            }

            public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == SpinActionId)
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
                if (endSec <= world.NowSec || !_active || !world.HasPrimaryBoss)
                    return;
                sink.SubmitHazard(HazardSpec.Circle(world.PrimaryBoss.PosXZ, 12.5f, MathF.Max(world.NowSec, endSec - 0.35f), endSec, id: SpinActionId, actionId: SpinActionId));
            }
        }
    }

    private sealed class D052ByblosModule : EncounterModule
    {
        public D052ByblosModule()
            : base(ArenaBoundsSpec.Circle(new Vector2(177.78f, 27.11f), 24.18f))
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            // Source: Heavensward/Dungeon/D05GreatGubalLibrary/D052Byblos.cs
            ActivatePersistentComponent(new BibliocideTetherComponent(this));
            ActivatePersistentComponent(new VoidzoneComponent(this, 3f, entityDataId: 4293u, dropActionId: 0u));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 5058u, HazardShape.Rect, 24.2f, 1.5f, 0f, AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 4f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 4165u, HazardShape.Cone, 12f, 0.785f, 0f, AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 2.5f));
            ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Rect, 20f, 4f, actionId: 4163u, iconId: 0u, tetherId: 0u, isTankBuster: false, defaultDurationSec: 4f));
            ActivatePersistentComponent(new PageTearCleaveComponent(this));
        }

        /// <summary>Suppresses Page Tear cleave while Byblos is invincible (status 325).</summary>
        private sealed class PageTearCleaveComponent(EncounterModule module) : EncounterComponent(module)
        {
            private readonly CleaveComponent _inner = new(module, 4159u, HazardShape.Cone, 8f, 0.785f, activeOnlyDuringCast: false, enemyOids: [0xE83u]);
            public override void Reset() => _inner.Reset();
            public override void RegisterOwnedIds(IMechanicSink sink) => _inner.RegisterOwnedIds(sink);
            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec) => _inner.OnCastStarted(in caster, in cast, nowSec);
            public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec) => _inner.OnCastFinished(in caster, in cast, nowSec);
            public override void OnCastCancelled(in EncounterActor caster, in ActorCastInfo cast, float nowSec) => _inner.OnCastCancelled(in caster, in cast, nowSec);
            public override void OnActorDeath(in EncounterActor actor, float nowSec) => _inner.OnActorDeath(in actor, nowSec);
            public override void OnActorDestroyed(in EncounterActor actor, float nowSec) => _inner.OnActorDestroyed(in actor, nowSec);
            public override void Update(in EncounterWorldView world) => _inner.Update(in world);
            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (world.HasPrimaryBoss && world.HasStatus(world.PrimaryBoss.EntityId, 325u))
                {
                    sink.SubmitCombatHint(new CombatHintSpec
                    {
                        Kind = CombatHintKind.Dispel,
                        SourceEntityId = world.PrimaryBoss.EntityId,
                        TargetEntityId = world.PrimaryBoss.EntityId,
                        ActionOrStatusId = 325u,
                        TriggerAtSec = world.NowSec + 1f,
                        Severity = 2,
                        HintCode = "boss_invuln"
                    });
                    return;
                }
                _inner.Emit(in world, sink);
            }
        }

        /// <summary>Guides player tethered to Whale Oil (tether 3) to pull the orb onto Byblos.</summary>
        private sealed class BibliocideTetherComponent(EncounterModule module) : EncounterComponent(module)
        {
            private const uint TetherId = 3u;
            private ulong _sourceId;
            private ulong _targetId;
            private float _endSec;

            public override void Reset()
            {
                _sourceId = 0UL;
                _targetId = 0UL;
            }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedTetherId(TetherId);
            }

            public override void OnTethered(in EncounterActor source, in ActorTetherEvent tether, float nowSec)
            {
                if (tether.TetherId == TetherId && tether.TargetEntityId != 0UL)
                {
                    _sourceId = source.EntityId;
                    _targetId = tether.TargetEntityId;
                    _endSec = nowSec + 5f;
                }
            }

            public override void OnUntethered(in EncounterActor source, in ActorTetherEvent tether, float nowSec)
            {
                if ((tether.TetherId == 0u || tether.TetherId == TetherId)
                    && (tether.TargetEntityId == _targetId
                        || (tether.TargetEntityId == 0UL && source.EntityId != 0UL && (source.EntityId == _sourceId || source.EntityId == _targetId))))
                {
                    _sourceId = 0UL;
                    _targetId = 0UL;
                }
            }

            public override void Update(in EncounterWorldView world)
            {
                if (_targetId != 0UL && world.NowSec > _endSec + 0.5f)
                {
                    _sourceId = 0UL;
                    _targetId = 0UL;
                }
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (_targetId == 0UL || _targetId != world.Player.EntityId || !world.HasPrimaryBoss)
                    return;
                sink.SubmitGoal(new GoalHintSpec
                {
                    Kind = GoalHintKind.SoakDisk,
                    TargetXZ = world.PrimaryBoss.PosXZ,
                    RadiusYalms = MathF.Max(2f, world.PrimaryBoss.HitboxRadius + 1f),
                    TargetPartyMask = world.PlayerSlot >= 0 ? PartyBitMask.FromSlot(world.PlayerSlot) : PartyBitMask.All8,
                    Weight = 6f,
                    StartSec = world.NowSec,
                    EndSec = _endSec,
                    IsMandatory = true
                });
            }
        }
    }

    private sealed class D053EverlivingBibliotaphModule : EncounterModule
    {
        private static readonly Vector2 ArenaCenter = new(377.8f, -59.7f);

        public D053EverlivingBibliotaphModule()
            : base(ArenaBoundsSpec.Circle(ArenaCenter, 24.5f))
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            // Source: Heavensward/Dungeon/D05GreatGubalLibrary/D053TheEverlivingBibliotaph.cs
            ActivatePersistentComponent(new AddsPriorityComponent(this, [0xE85u, 0xE86u, 0xE87u], priority: 20, reasonCode: "library_add"));
            ActivatePersistentComponent(new VoidCallTowerComponent(this));
            ActivatePersistentComponent(new VoidSparkBaitComponent(this, ArenaCenter));
            ActivatePersistentComponent(new VoidSparkComponent(this));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 3531u, HazardShape.Rect, 41f, 2f, 0f, AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 3f));
            ActivatePersistentComponent(new CleaveComponent(this, 3532u, HazardShape.Cone, 7.5f, 0.785f, activeOnlyDuringCast: false, enemyOids: [0xE84u]));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 3535u, HazardShape.Circle, 5f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 3f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 3529u, HazardShape.Circle, 15f, 0f, 0f, AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 4f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 3528u, HazardShape.Donut, 25f, 12f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 3f));
        }

        /// <summary>Tracks Void Call towers (0x1E99F3) with dynamic soaker counts.</summary>
        private sealed class VoidCallTowerComponent(EncounterModule module) : EncounterComponent(module)
        {
            private const uint TowerDataId = 0x1E99F3u;
            private const uint VoidCallActionId = 3524u;
            private readonly Vector2[] _positions = new Vector2[6];
            private readonly float[] _ends = new float[6];
            private int _count;

            public override void Reset() => _count = 0;
            public override void RegisterOwnedIds(IMechanicSink sink) => sink.RegisterOwnedActionId(VoidCallActionId);

            public override void OnActorCreated(in EncounterActor actor, float nowSec)
            {
                if (actor.DataId == TowerDataId && _count < _positions.Length)
                {
                    _positions[_count] = actor.PosXZ;
                    _ends[_count] = nowSec + 17.8f;
                    _count++;
                }
                else if (actor.DataId is 0xE85u or 0xE86u or 0xE87u)
                {
                    _count = 0;
                }
            }

            public override void OnActorEAnim(in EncounterActor actor, ushort param1, ushort param2, float nowSec)
            {
                var state = ((uint)param1 << 16) | param2;
                if (state != 0x00100020u)
                    return;
                for (var i = _count - 1; i >= 0; i--)
                {
                    if (Vector2.DistanceSquared(_positions[i], actor.PosXZ) < 1f)
                    {
                        _count--;
                        _positions[i] = _positions[_count];
                        _ends[i] = _ends[_count];
                        return;
                    }
                }
            }

            public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId != VoidCallActionId)
                    return;

                var pos = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
                var removedAny = false;
                for (var i = _count - 1; i >= 0; i--)
                {
                    if (Vector2.DistanceSquared(_positions[i], pos) <= 9f)
                    {
                        _count--;
                        _positions[i] = _positions[_count];
                        _ends[i] = _ends[_count];
                        removedAny = true;
                    }
                }
                if (!removedAny)
                    _count = 0;
            }

            public override void Update(in EncounterWorldView world)
            {
                for (var i = _count - 1; i >= 0; i--)
                {
                    if (world.NowSec > _ends[i] + 0.5f)
                    {
                        _count--;
                        _positions[i] = _positions[_count];
                        _ends[i] = _ends[_count];
                    }
                }
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (_count == 0)
                    return;
                var slots = default(SlotCandidateBuffer8);
                byte slotCount = 0;
                var earliestSec = float.MaxValue;
                for (var i = 0; i < _count && slotCount < 8; i++)
                {
                    if (_ends[i] < earliestSec)
                        earliestSec = _ends[i];
                    slots[slotCount] = new SlotCandidateSpec
                    {
                        SlotIndex = slotCount,
                        AnchorXZ = _positions[i],
                        CoreRadiusYalms = 3f,
                        MinSoakers = 1,
                        AllowedPositions = PartyPositionMask.All,
                        IsVitalSlot = true
                    };
                    slotCount++;
                }
                if (slotCount == 0)
                    return;
                sink.SubmitSlotAssignment(new SlotAssignmentSpec
                {
                    RuleId = VoidCallActionId,
                    StageIndex = 0,
                    Mode = SlotAssignmentMode.PriorityQueue,
                    SlotCount = slotCount,
                    Slots = slots,
                    ResolveAtSec = earliestSec,
                    AllowedPartyMask = PartyBitMask.All8
                });
            }
        }

        /// <summary>Guides Void Spark icon (23) target to drop orb outside 22.5y from center.</summary>
        private sealed class VoidSparkBaitComponent(EncounterModule module, Vector2 center) : EncounterComponent(module)
        {
            private const uint IconId = 23u;
            private const uint BaitActionId = 3526u;
            private ulong _targetId;
            private float _endSec;

            public override void Reset() => _targetId = 0UL;
            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedHeadmarkerId(IconId);
                sink.RegisterOwnedActionId(BaitActionId);
            }

            public override void OnEventIcon(in EncounterActor actor, uint iconId, ulong targetEntityId, float nowSec)
            {
                if (iconId == IconId && targetEntityId != 0UL)
                {
                    _targetId = targetEntityId;
                    _endSec = nowSec + 5.1f;
                }
            }

            public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == BaitActionId && cast.TargetEntityId == _targetId)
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
                sink.SubmitHazard(HazardSpec.Circle(center, 22.5f, world.NowSec, _endSec, id: BaitActionId, dangerWeight: 2f, actionId: BaitActionId));
            }
        }

        /// <summary>Tracks Voidsphere orbs (8y circle) from spawn until Void Spark (3780) finishes.</summary>
        private sealed class VoidSparkComponent(EncounterModule module) : EncounterComponent(module)
        {
            private const uint SphereDataId = 0xEC5u;
            private const uint VoidSparkActionId = 3780u;
            private readonly Vector2[] _positions = new Vector2[8];
            private readonly float[] _ends = new float[8];
            private int _count;

            public override void Reset() => _count = 0;
            public override void RegisterOwnedIds(IMechanicSink sink) => sink.RegisterOwnedActionId(VoidSparkActionId);

            public override void OnActorCreated(in EncounterActor actor, float nowSec)
            {
                if (actor.DataId != SphereDataId || _count >= _positions.Length)
                    return;
                _positions[_count] = actor.PosXZ;
                _ends[_count] = nowSec + 9.8f;
                _count++;
            }

            public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId != VoidSparkActionId || _count == 0)
                    return;
                _count--;
                for (var i = 0; i < _count; i++)
                {
                    _positions[i] = _positions[i + 1];
                    _ends[i] = _ends[i + 1];
                }
            }

            public override void Update(in EncounterWorldView world)
            {
                for (var i = _count - 1; i >= 0; i--)
                {
                    if (world.NowSec > _ends[i] + 0.5f)
                    {
                        _count--;
                        for (var j = i; j < _count; j++)
                        {
                            _positions[j] = _positions[j + 1];
                            _ends[j] = _ends[j + 1];
                        }
                    }
                }
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                for (var i = 0; i < _count; i++)
                {
                    var endSec = _ends[i];
                    if (endSec <= world.NowSec)
                        continue;
                    sink.SubmitHazard(HazardSpec.Circle(_positions[i], 8f, MathF.Max(world.NowSec, endSec - 0.35f), endSec, id: VoidSparkActionId + (uint)i, actionId: VoidSparkActionId));
                }
            }
        }
    }
}
