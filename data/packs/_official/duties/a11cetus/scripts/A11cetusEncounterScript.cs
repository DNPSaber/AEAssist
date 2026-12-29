using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.A11cetus;

/// <summary>
/// Generated from BossModReborn CFC 120 for duty 'a11cetus' (Territory 508).
/// </summary>
public sealed class A11cetusEncounterScript : MultiBossEncounterScript
{
    public const string Key = "a11cetus";
    public const uint MapTerritoryId = 508u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public A11cetusEncounterScript()
    {
        RegisterBoss(new A11CetusModule(), [0x13F7u]);
        RegisterBoss(new A12IrminsulSawtoothModule(), [0x13F1u]);
        RegisterBoss(new A13CuchulainnModule(), [0x1413u]);
        RegisterBoss(new A14EchidnaModule(), [0x13F3u]);
    }

    private sealed class A11CetusModule : EncounterModule
    {
        public A11CetusModule()
            : base(ArenaBoundsSpec.Circle(new Vector2(-288f, 0f), 30f))
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            // Source: Heavensward/Alliance/A11Cetus/A11Cetus.cs
            ActivatePersistentComponent(new AddsPriorityComponent(this, [0xEEEu], priority: 20, reasonCode: "focus_hydrosphere"));
            ActivatePersistentComponent(new AddsPriorityComponent(this, [0x13FAu, 0x13F8u, 0x13F9u], priority: 10, reasonCode: "focus_add"));
            ActivatePersistentComponent(new VoidzoneComponent(this, 4f, entityDataId: 2006589u, dropActionId: 0u));
            ActivatePersistentComponent(new CleaveComponent(this, 5155u, HazardShape.Rect, 30f, 3f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 5166u, HazardShape.Rect, 20f, 2.5f, 0f, AoeOriginSource.SourceActor, isChargeRect: true));
            ActivatePersistentComponent(new KnockbackComponent(this, 5160u, 18f, isRadial: true, ignoreImmunity: false, isDrawIn: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 5160u, HazardShape.Circle, 14f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 5161u, HazardShape.Donut, 60f, 7f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 5158u, HazardShape.Circle, 10f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 5156u, HazardShape.Cone, 25f, 0.524f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new HydrobombBaitComponent(this));
            ActivatePersistentComponent(new HydrobombAoeComponent(this));
            ActivatePersistentComponent(new HydrosphereTetherComponent(this));
            ActivatePersistentComponent(new CombatHintsComponent(this, [
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 5159u, StatusId = 0u, Severity = 3, HintCode = "raidwide" },
            ]));
        }

        // Tracks Icon20 Hydrobomb rect bait until Hydrobomb casts or times out (BMR HydrobombBait).
        private sealed class HydrobombBaitComponent : EncounterComponent
        {
            private const uint Icon20 = 20u;
            private const uint HydrobombActionId = 5162u;

            private bool _active;
            private ulong _targetId;
            private float _startSec;
            private float _endSec;

            public HydrobombBaitComponent(EncounterModule module) : base(module) { }

            public override void Reset()
            {
                _active = false;
                _targetId = 0UL;
            }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedHeadmarkerId(Icon20);
                sink.RegisterOwnedActionId(HydrobombActionId);
            }

            public override void OnEventIcon(in EncounterActor actor, uint iconId, ulong targetEntityId, float nowSec)
            {
                if (iconId != Icon20)
                    return;
                _active = true;
                _targetId = targetEntityId != 0UL ? targetEntityId : actor.EntityId;
                _startSec = nowSec;
                _endSec = nowSec + 6.2f;
            }

            public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == HydrobombActionId)
                    _active = false;
            }

            public override void Update(in EncounterWorldView world)
            {
                if (_active && world.NowSec > _endSec + 2f)
                    _active = false;
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (!_active || !world.HasPrimaryBoss || !world.TryFindActor(_targetId, out var target))
                    return;

                var delta = target.PosXZ - world.PrimaryBoss.PosXZ;
                var facing = delta.LengthSquared() > 0.01f ? MathF.Atan2(delta.X, delta.Y) : world.PrimaryBoss.FacingRad;
                var certainty = _targetId == world.Player.EntityId ? HazardCertainty.SelfOwnedDynamic : HazardCertainty.AllyOwnedDynamic;
                sink.SubmitHazard(HazardSpec.Rect(
                    world.PrimaryBoss.PosXZ, facing, 50f, 10f, _startSec, _endSec,
                    certainty: certainty, ownerEntityId: _targetId, id: Icon20 ^ HydrobombActionId, dangerWeight: 2.5f, actionId: HydrobombActionId));
            }
        }

        // Projects the sequential Hydrobomb line of circles after the first two hits (BMR HydrobombAOE).
        private sealed class HydrobombAoeComponent : EncounterComponent
        {
            private const uint Icon20 = 20u;
            private const uint HydrobombActionId = 5162u;
            private const int MaxAoes = 8;

            private struct Entry
            {
                public Vector2 PosXZ;
                public float StartSec;
                public float EndSec;
            }

            private readonly Entry[] _entries = new Entry[MaxAoes];
            private int _entryCount;
            private int _castCount;
            private Vector2 _firstPosXZ;
            private float _bossFacingRad;

            public HydrobombAoeComponent(EncounterModule module) : base(module) { }

            public override void Reset()
            {
                Array.Clear(_entries, 0, _entryCount);
                _entryCount = 0;
                _castCount = 0;
                _firstPosXZ = Vector2.Zero;
            }

            public override void OnEventIcon(in EncounterActor actor, uint iconId, ulong targetEntityId, float nowSec)
            {
                if (iconId == Icon20)
                {
                    _castCount = 0;
                    _entryCount = 0;
                }
            }

            public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId != HydrobombActionId)
                    return;

                if (_castCount == 0)
                {
                    _entryCount = 0;
                    _firstPosXZ = caster.PosXZ;
                    var dir = new Vector2(MathF.Sin(_bossFacingRad), MathF.Cos(_bossFacingRad));
                    for (var i = 1; i <= 5 && _entryCount < MaxAoes; i++)
                    {
                        _entries[_entryCount++] = new Entry
                        {
                            PosXZ = caster.PosXZ + dir * (i * 8f),
                            StartSec = nowSec + (i - 1) * 1.6f,
                            EndSec = nowSec + i * 1.6f
                        };
                    }
                }
                else if (_castCount == 1)
                {
                    _entryCount = 0;
                    var delta = caster.PosXZ - _firstPosXZ;
                    var dir = delta.LengthSquared() > 0.01f
                        ? Vector2.Normalize(delta)
                        : new Vector2(MathF.Sin(_bossFacingRad), MathF.Cos(_bossFacingRad));
                    for (var i = 1; i <= 4 && _entryCount < MaxAoes; i++)
                    {
                        _entries[_entryCount++] = new Entry
                        {
                            PosXZ = caster.PosXZ + dir * (i * 8f),
                            StartSec = nowSec + (i - 1) * 1.6f,
                            EndSec = nowSec + i * 1.6f
                        };
                    }
                }
                else if (_entryCount > 0)
                {
                    Array.Copy(_entries, 1, _entries, 0, _entryCount - 1);
                    _entries[--_entryCount] = default;
                }

                _castCount++;
                if (_castCount >= 6)
                {
                    _castCount = 0;
                    _entryCount = 0;
                }
            }

            public override void Update(in EncounterWorldView world)
            {
                if (world.HasPrimaryBoss)
                    _bossFacingRad = world.PrimaryBoss.FacingRad;
                if (_entryCount > 0 && world.NowSec > _entries[_entryCount - 1].EndSec + 2f)
                {
                    _entryCount = 0;
                    _castCount = 0;
                }
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                for (var i = 0; i < _entryCount; i++)
                {
                    ref readonly var e = ref _entries[i];
                    sink.SubmitHazard(HazardSpec.Circle(e.PosXZ, 10f, e.StartSec, e.EndSec, id: HydrobombActionId ^ ((uint)i + 1u), dangerWeight: 3f, actionId: HydrobombActionId));
                }
            }
        }

        // Tracks Tether3 links from Hydrospheres to Hydrocore and prioritizes tethered Hydrospheres (BMR HydrosphereTether).
        private sealed class HydrosphereTetherComponent : EncounterComponent
        {
            private const uint Tether3 = 3u;
            private const int MaxTethers = 8;

            private struct TetherEntry
            {
                public ulong SourceId;
                public ulong TargetId;
            }

            private readonly TetherEntry[] _tethers = new TetherEntry[MaxTethers];
            private int _count;

            public HydrosphereTetherComponent(EncounterModule module) : base(module) { }

            public override void Reset()
            {
                Array.Clear(_tethers, 0, _count);
                _count = 0;
            }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedTetherId(Tether3);
            }

            public override void OnTethered(in EncounterActor source, in ActorTetherEvent tether, float nowSec)
            {
                if (tether.TetherId != Tether3)
                    return;
                for (var i = 0; i < _count; i++)
                {
                    if (_tethers[i].SourceId == source.EntityId)
                    {
                        _tethers[i].TargetId = tether.TargetEntityId;
                        return;
                    }
                }
                if (_count < MaxTethers)
                    _tethers[_count++] = new TetherEntry { SourceId = source.EntityId, TargetId = tether.TargetEntityId };
            }

            public override void OnUntethered(in EncounterActor source, in ActorTetherEvent tether, float nowSec)
            {
                if (tether.TetherId != 0u && tether.TetherId != Tether3)
                    return;
                for (var i = _count - 1; i >= 0; i--)
                {
                    if (_tethers[i].SourceId == source.EntityId)
                    {
                        var remaining = _count - i - 1;
                        if (remaining > 0) Array.Copy(_tethers, i + 1, _tethers, i, remaining);
                        _tethers[--_count] = default;
                    }
                }
            }

            public override void Update(in EncounterWorldView world)
            {
                for (var i = _count - 1; i >= 0; i--)
                {
                    var srcDead = !world.TryFindActor(_tethers[i].SourceId, out var src) || src.IsDead;
                    var dstDead = world.TryFindActor(_tethers[i].TargetId, out var dst) && dst.IsDead;
                    if (srcDead || dstDead)
                    {
                        var remaining = _count - i - 1;
                        if (remaining > 0) Array.Copy(_tethers, i + 1, _tethers, i, remaining);
                        _tethers[--_count] = default;
                    }
                }
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                for (var i = 0; i < _count; i++)
                {
                    ref readonly var t = ref _tethers[i];
                    if (!world.TryFindActor(t.SourceId, out var src))
                        continue;

                    sink.SubmitPriorityTarget(new PriorityTargetSpec
                    {
                        EntityId = src.EntityId,
                        DataId = src.DataId,
                        Kind = PriorityTargetKind.FocusAdd,
                        Priority = 25,
                        ReasonCode = "kill_tethered_hydrosphere"
                    });

                    if (world.TryFindActor(t.TargetId, out var dst))
                    {
                        sink.SubmitRadarMarker(new RadarMarkerSpec
                        {
                            Id = Tether3 ^ ((uint)i + 1u),
                            Kind = RadarMarkerKind.LineLink,
                            PosXZ = src.PosXZ,
                            SecondaryXZ = dst.PosXZ,
                            Label = "tether_kill"
                        });
                    }
                }
            }
        }
    }

    private sealed class A12IrminsulSawtoothModule : EncounterModule
    {
        public A12IrminsulSawtoothModule()
            : base(ArenaBoundsSpec.CustomDiff(new Vector2(0f, 130f), 39.5f, 0f, new Vector2(0f, 130f), 8f))
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            // Source: Heavensward/Alliance/A12IrminsulSawtooth/A12IrminsulSawtooth.cs
            ActivatePersistentComponent(new AddsPriorityComponent(this, [0x13F2u], priority: 20, reasonCode: "focus_ark_ked"));
            ActivatePersistentComponent(new SpreadFromIconComponent(this, 60u, 12f, durationSec: 3.7f, clearActionId: 5205u));
            ActivatePersistentComponent(new LineOfSightAoeComponent(this, 5213u, 70f, [0x13F1u], mode: LineOfSightMode.Radial));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 5172u, HazardShape.Circle, 9f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new CleaveComponent(this, 5207u, HazardShape.Cone, 12f, 1.047f));
            ActivatePersistentComponent(new KnockbackComponent(this, 5209u, 10f, isRadial: true, ignoreImmunity: false, isDrawIn: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 5209u, HazardShape.Cone, 12f, 1.047f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 5208u, HazardShape.Cone, 28f, 1.047f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new MucusSprayComponent(this));
            ActivatePersistentComponent(new MucusBombTetherComponent(this));
            ActivatePersistentComponent(new ResistanceAndDualBossComponent(this));
            ActivatePersistentComponent(new CombatHintsComponent(this, [
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 5212u, StatusId = 0u, Severity = 3, HintCode = "raidwide" },
            ]));
        }

        // Donut AoE 8-20y starting on MucusSpray1 cast and cleared on MucusSpray2 (BMR MucusSpray).
        private sealed class MucusSprayComponent : EncounterComponent
        {
            private const uint CastActionId = 5206u;
            private const uint FinishActionId = 5472u;

            private bool _active;
            private Vector2 _originXZ;
            private float _startSec;
            private float _endSec;

            public MucusSprayComponent(EncounterModule module) : base(module) { }

            public override void Reset() => _active = false;

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(CastActionId);
                sink.RegisterOwnedActionId(FinishActionId);
            }

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId != CastActionId)
                    return;
                _active = true;
                _originXZ = caster.PosXZ;
                _startSec = nowSec;
                _endSec = (cast.EndSec > nowSec ? cast.EndSec : nowSec + 3f) + 2.2f;
            }

            public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == FinishActionId)
                    _active = false;
            }

            public override void Update(in EncounterWorldView world)
            {
                if (_active && world.NowSec > _endSec + 1f)
                    _active = false;
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (_active)
                    sink.SubmitHazard(HazardSpec.Donut(_originXZ, 8f, 20f, _startSec, _endSec, id: CastActionId, actionId: CastActionId, dangerWeight: 3f));
            }
        }

        // Tracks Tether44 player pairs and emits a 12y separation zone around partner (BMR MucusBombTether).
        private sealed class MucusBombTetherComponent : EncounterComponent
        {
            private const uint Tether44 = 44u;
            private const int MaxPairs = 8;

            private struct Pair
            {
                public ulong A;
                public ulong B;
            }

            private readonly Pair[] _pairs = new Pair[MaxPairs];
            private int _count;

            public MucusBombTetherComponent(EncounterModule module) : base(module) { }

            public override void Reset()
            {
                Array.Clear(_pairs, 0, _count);
                _count = 0;
            }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedTetherId(Tether44);
            }

            public override void OnTethered(in EncounterActor source, in ActorTetherEvent tether, float nowSec)
            {
                if (tether.TetherId != Tether44 || tether.TargetEntityId == 0UL)
                    return;
                for (var i = 0; i < _count; i++)
                {
                    if ((_pairs[i].A == source.EntityId && _pairs[i].B == tether.TargetEntityId) ||
                        (_pairs[i].A == tether.TargetEntityId && _pairs[i].B == source.EntityId))
                        return;
                }
                if (_count < MaxPairs)
                    _pairs[_count++] = new Pair { A = source.EntityId, B = tether.TargetEntityId };
            }

            public override void OnUntethered(in EncounterActor source, in ActorTetherEvent tether, float nowSec)
            {
                if (tether.TetherId != 0u && tether.TetherId != Tether44)
                    return;
                for (var i = _count - 1; i >= 0; i--)
                {
                    if (_pairs[i].A == source.EntityId || _pairs[i].B == source.EntityId)
                    {
                        var remaining = _count - i - 1;
                        if (remaining > 0) Array.Copy(_pairs, i + 1, _pairs, i, remaining);
                        _pairs[--_count] = default;
                    }
                }
            }

            public override void Update(in EncounterWorldView world)
            {
                for (var i = _count - 1; i >= 0; i--)
                {
                    var aInvalid = !world.TryFindActor(_pairs[i].A, out var a) || a.IsDead;
                    var bInvalid = !world.TryFindActor(_pairs[i].B, out var b) || b.IsDead;
                    if (aInvalid || bInvalid)
                    {
                        var remaining = _count - i - 1;
                        if (remaining > 0) Array.Copy(_pairs, i + 1, _pairs, i, remaining);
                        _pairs[--_count] = default;
                    }
                }
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                var selfId = world.Player.EntityId;
                for (var i = 0; i < _count; i++)
                {
                    ref readonly var p = ref _pairs[i];
                    if (p.A != selfId && p.B != selfId)
                        continue;
                    var partnerId = p.A == selfId ? p.B : p.A;
                    if (!world.TryFindActor(partnerId, out var partner))
                        continue;

                    sink.SubmitHazard(HazardSpec.Circle(
                        partner.PosXZ, 12f, world.NowSec, world.NowSec + 3f,
                        certainty: HazardCertainty.DeterministicStatic,
                        ownerEntityId: partnerId,
                        id: Tether44 ^ ((uint)i + 1u),
                        dangerWeight: 2.5f,
                        targetPartyMask: world.PlayerSlot >= 0 ? PartyBitMask.FromSlot(world.PlayerSlot) : PartyBitMask.All8));
                    sink.SubmitRadarMarker(new RadarMarkerSpec
                    {
                        Id = Tether44 ^ ((uint)i + 100u),
                        Kind = RadarMarkerKind.LineLink,
                        PosXZ = world.Player.PosXZ,
                        SecondaryXZ = partner.PosXZ,
                        Label = "stretch_tether"
                    });
                }
            }
        }

        // Tracks dual-boss completion and emits switch-target hints for Invincibility / Ranged / Magic resistance.
        private sealed class ResistanceAndDualBossComponent : EncounterComponent
        {
            private const uint IrminsulDataId = 0x13F1u;
            private const uint SawtoothDataId = 0x13EFu;
            private const uint InvincibilityStatusId = 325u;
            private const uint RangedResistanceStatusId = 941u;
            private const uint MagicResistanceStatusId = 942u;

            public ResistanceAndDualBossComponent(EncounterModule module) : base(module) { }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                var role = world.Player.Role;
                var isRanged = role == JobRole.RangedDps;
                var isMagic = role is JobRole.MagicDps or JobRole.Healer;

                for (var i = 0; i < world.Actors.Length; i++)
                {
                    ref readonly var a = ref world.Actors[i];
                    if (a.IsDead || !a.IsTargetable)
                        continue;
                    if (a.DataId != IrminsulDataId && a.DataId != SawtoothDataId)
                        continue;

                    var invinc = world.HasStatus(a.EntityId, InvincibilityStatusId);
                    var rRes = isRanged && world.HasStatus(a.EntityId, RangedResistanceStatusId);
                    var mRes = isMagic && world.HasStatus(a.EntityId, MagicResistanceStatusId);

                    if (!invinc && !rRes && !mRes)
                    {
                        sink.SubmitPriorityTarget(new PriorityTargetSpec
                        {
                            EntityId = a.EntityId,
                            DataId = a.DataId,
                            Kind = PriorityTargetKind.FocusAdd,
                            Priority = 10,
                            ReasonCode = "valid_boss_target"
                        });
                    }
                    else if (a.EntityId == world.Player.TargetId)
                    {
                        var statusId = invinc ? InvincibilityStatusId : rRes ? RangedResistanceStatusId : MagicResistanceStatusId;
                        var hintCode = invinc ? "switch_target_invincible" : rRes ? "switch_target_ranged_resist" : "switch_target_magic_resist";
                        sink.SubmitCombatHint(new CombatHintSpec
                        {
                            Kind = CombatHintKind.Dispel,
                            SourceEntityId = a.EntityId,
                            ActionOrStatusId = statusId,
                            TriggerAtSec = world.NowSec + 0.5f,
                            Severity = 4,
                            HintCode = hintCode
                        });
                    }
                }
            }
        }
    }

    private sealed class A13CuchulainnModule : EncounterModule
    {
        public A13CuchulainnModule()
            : base(ArenaBoundsSpec.Circle(new Vector2(288f, 138.5f), 29.5f))
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            // Source: Heavensward/Alliance/A13Cuchulainn/A13Cuchulainn.cs
            ActivatePersistentComponent(new AddsPriorityComponent(this, [0x1414u, 0x1416u, 0x1417u], priority: 10, reasonCode: "focus_add"));
            ActivatePersistentComponent(new VoidzoneComponent(this, 8f, entityDataId: 2006604u, dropActionId: 5177u));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 5184u, HazardShape.Cone, 36.875f, 0.524f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 5179u, HazardShape.Rect, 32.5f, 3.5f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new CorrosiveBileComponent(this));
            ActivatePersistentComponent(new DevourComponent(this));
            ActivatePersistentComponent(new BileBelowComponent(this));
            ActivatePersistentComponent(new BlackPhlegmTowerComponent(this));
            ActivatePersistentComponent(new CombatHintsComponent(this, [
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 5182u, StatusId = 0u, Severity = 3, HintCode = "raidwide" },
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 5188u, StatusId = 0u, Severity = 3, HintCode = "raidwide" },
            ]));
        }

        // Tracks 5-tick CorrosiveBile cone (BMR CorrosiveBile).
        private sealed class CorrosiveBileComponent : EncounterComponent
        {
            private const uint CastActionId = 5174u;
            private const uint TickActionId = 5175u;

            private bool _active;
            private Vector2 _originXZ;
            private float _facingRad;
            private float _startSec;
            private float _endSec;
            private int _ticks;

            public CorrosiveBileComponent(EncounterModule module) : base(module) { }

            public override void Reset()
            {
                _active = false;
                _ticks = 0;
            }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(CastActionId);
                sink.RegisterOwnedActionId(TickActionId);
            }

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId != CastActionId)
                    return;
                _active = true;
                _originXZ = caster.PosXZ;
                _facingRad = cast.RotationRad;
                _startSec = nowSec;
                _endSec = (cast.EndSec > nowSec ? cast.EndSec : nowSec + 2f) + 5.5f;
                _ticks = 0;
            }

            public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId != TickActionId)
                    return;
                _ticks++;
                if (_ticks >= 5)
                    _active = false;
            }

            public override void Update(in EncounterWorldView world)
            {
                if (_active && (world.NowSec > _endSec + 1f || (world.HasPrimaryBoss && world.PrimaryBoss.IsDead)))
                    _active = false;
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (_active)
                    sink.SubmitHazard(HazardSpec.Cone(_originXZ, _facingRad, 25f, 0.7854f, _startSec, _endSec, id: CastActionId, actionId: CastActionId, dangerWeight: 3f));
            }
        }

        // Projects 10y Devour circle after Beckon finishes (BMR Devour).
        private sealed class DevourComponent : EncounterComponent
        {
            private const uint BeckonActionId = 5184u;
            private const uint DevourActionId = 5185u;

            private bool _active;
            private Vector2 _originXZ;
            private float _startSec;
            private float _endSec;

            public DevourComponent(EncounterModule module) : base(module) { }

            public override void Reset() => _active = false;

            public override void RegisterOwnedIds(IMechanicSink sink) => sink.RegisterOwnedActionId(DevourActionId);

            public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId != BeckonActionId)
                    return;
                _active = true;
                _originXZ = caster.PosXZ;
                _startSec = nowSec;
                _endSec = nowSec + 2.3f;
            }

            public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == DevourActionId)
                    _active = false;
            }

            public override void Update(in EncounterWorldView world)
            {
                if (_active && world.NowSec > _endSec + 1.5f)
                    _active = false;
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (_active)
                    sink.SubmitHazard(HazardSpec.Circle(_originXZ, 10f, _startSec, _endSec, id: DevourActionId, dangerWeight: 4f, actionId: DevourActionId));
            }
        }

        // Emits safe corner platform goals during BileBelow (BMR BileBelow 4 cutouts of r=3.5).
        private sealed class BileBelowComponent : EncounterComponent
        {
            private const uint ActionId = 5181u;
            private static readonly Vector2[] SafePlatforms =
            [
                new(273.85f, 124.59f),
                new(273.85f, 152.88f),
                new(302.11f, 124.59f),
                new(302.11f, 152.88f)
            ];

            private bool _active;
            private float _startSec;
            private float _endSec;

            public BileBelowComponent(EncounterModule module) : base(module) { }

            public override void Reset() => _active = false;
            public override void RegisterOwnedIds(IMechanicSink sink) => sink.RegisterOwnedActionId(ActionId);

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId != ActionId)
                    return;
                _active = true;
                _startSec = nowSec;
                _endSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 6f;
            }

            public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == ActionId)
                    _active = false;
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (!_active)
                    return;
                var bestIdx = 0;
                var bestDistSq = float.PositiveInfinity;
                for (var i = 0; i < SafePlatforms.Length; i++)
                {
                    var dSq = Vector2.DistanceSquared(world.Player.PosXZ, SafePlatforms[i]);
                    if (dSq < bestDistSq)
                    {
                        bestDistSq = dSq;
                        bestIdx = i;
                    }
                }
                sink.SubmitGoal(new GoalHintSpec
                {
                    Kind = GoalHintKind.PointAnchor,
                    TargetXZ = SafePlatforms[bestIdx],
                    RadiusYalms = 3.0f,
                    Weight = 6f,
                    StartSec = _startSec,
                    EndSec = _endSec,
                    IsMandatory = true,
                    TargetPartyMask = world.PlayerSlot >= 0 ? PartyBitMask.FromSlot(world.PlayerSlot) : PartyBitMask.All8
                });
            }
        }

        // Tracks spawned BlackPhlegm orbs as soakable towers (BMR BlackPhlegm).
        private sealed class BlackPhlegmTowerComponent : EncounterComponent
        {
            private const uint BlackPhlegmDataId = 0x1415u;
            private const uint CorruptionActionId = 5191u;
            private const uint GrandCorruptionActionId = 5192u;
            private const int MaxTowers = 8;

            private struct TowerEntry
            {
                public ulong ActorId;
                public Vector2 PosXZ;
                public float ActivationSec;
            }

            private readonly TowerEntry[] _towers = new TowerEntry[MaxTowers];
            private int _count;

            public BlackPhlegmTowerComponent(EncounterModule module) : base(module) { }

            public override void Reset()
            {
                Array.Clear(_towers, 0, _count);
                _count = 0;
            }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(CorruptionActionId);
                sink.RegisterOwnedActionId(GrandCorruptionActionId);
            }

            public override void OnActorCreated(in EncounterActor actor, float nowSec)
            {
                if (actor.DataId != BlackPhlegmDataId || _count >= MaxTowers)
                    return;
                _towers[_count++] = new TowerEntry
                {
                    ActorId = actor.EntityId,
                    PosXZ = actor.PosXZ,
                    ActivationSec = nowSec + 10f
                };
            }

            public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId != CorruptionActionId && cast.ActionId != GrandCorruptionActionId)
                    return;
                for (var i = _count - 1; i >= 0; i--)
                {
                    if (_towers[i].ActorId == caster.EntityId)
                    {
                        var remaining = _count - i - 1;
                        if (remaining > 0) Array.Copy(_towers, i + 1, _towers, i, remaining);
                        _towers[--_count] = default;
                    }
                }
            }

            public override void Update(in EncounterWorldView world)
            {
                for (var i = _count - 1; i >= 0; i--)
                {
                    if (!world.TryFindActor(_towers[i].ActorId, out var a) || a.IsDead)
                    {
                        var remaining = _count - i - 1;
                        if (remaining > 0) Array.Copy(_towers, i + 1, _towers, i, remaining);
                        _towers[--_count] = default;
                    }
                    else
                    {
                        _towers[i].PosXZ = a.PosXZ;
                    }
                }
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (_count == 1)
                {
                    ref readonly var t = ref _towers[0];
                    sink.SubmitGoal(new GoalHintSpec
                    {
                        Kind = GoalHintKind.SoakDisk,
                        TargetXZ = t.PosXZ,
                        RadiusYalms = 3.5f,
                        TargetEntityId = t.ActorId,
                        Weight = 4f,
                        StartSec = world.NowSec,
                        EndSec = t.ActivationSec,
                        IsMandatory = true,
                        TargetPartyMask = PartyBitMask.All8
                    });
                }
                else if (_count >= 2)
                {
                    var slots = default(SlotCandidateBuffer8);
                    var n = _count < 8 ? _count : 8;
                    var resolveSec = _towers[0].ActivationSec;
                    for (var i = 0; i < n; i++)
                    {
                        slots[i] = new SlotCandidateSpec
                        {
                            SlotIndex = (byte)i,
                            AnchorXZ = _towers[i].PosXZ,
                            CoreRadiusYalms = 3.5f,
                            AllowedPositions = PartyPositionMask.All,
                            IsVitalSlot = true
                        };
                        if (_towers[i].ActivationSec < resolveSec)
                            resolveSec = _towers[i].ActivationSec;
                    }
                    sink.SubmitSlotAssignment(new SlotAssignmentSpec
                    {
                        RuleId = CorruptionActionId,
                        StageIndex = 0,
                        Mode = SlotAssignmentMode.PriorityQueue,
                        SlotCount = (byte)n,
                        Slots = slots,
                        ResolveAtSec = resolveSec,
                        AllowedPartyMask = PartyBitMask.All8
                    });
                }
            }
        }
    }

    private sealed class A14EchidnaModule : EncounterModule
    {
        public A14EchidnaModule()
            : base(ArenaBoundsSpec.Circle(new Vector2(288f, -126f), 29.5f))
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            // Source: Heavensward/Alliance/A14Echidna/A14Echidna.cs
            ActivatePersistentComponent(new AddsPriorityComponent(this, [0x13F6u, 0x13F4u, 0x1464u, 0x13F5u], priority: 10, reasonCode: "focus_add"));
            ActivatePersistentComponent(new CleaveComponent(this, 5148u, HazardShape.Cone, 14f, 1.047f));
            ActivatePersistentComponent(new DemonicDescentStackComponent(this));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 5143u, HazardShape.Rect, 18.5f, 30f, 0f, AoeOriginSource.SourceActor, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 5341u, HazardShape.Rect, 18.5f, 30f, 0f, AoeOriginSource.SourceActor, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 5150u, HazardShape.Circle, 20f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 5149u, HazardShape.Circle, 18f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 5195u, HazardShape.Rect, 62f, 3f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 5147u, HazardShape.Circle, 12f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new Gaze(this, 5374u, invertLookAt: false));
            ActivatePersistentComponent(new Gaze(this, 5154u, invertLookAt: false));
            ActivatePersistentComponent(new KnockbackComponent(this, 5144u, 5f, isRadial: true, ignoreImmunity: false, isDrawIn: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 5144u, HazardShape.Circle, 14f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new GehennaRaidwideComponent(this));
            ActivatePersistentComponent(new SplitTetherComponent(this));
            ActivatePersistentComponent(new CombatHintsComponent(this, [
                new CombatHintRule { Kind = CombatHintKind.TankBuster, ActionId = 5153u, StatusId = 0u, Severity = 4, HintCode = "tankbuster" },
            ]));
        }

        // StackWithIcon that clears immediately on any DemonicDescent cast (BMR DemonicDescent).
        private sealed class DemonicDescentStackComponent : EncounterComponent
        {
            private const uint Icon63 = 63u;
            private const uint StackActionId = 5146u;

            private bool _active;
            private ulong _targetId;
            private float _startSec;
            private float _endSec;

            public DemonicDescentStackComponent(EncounterModule module) : base(module) { }

            public override void Reset()
            {
                _active = false;
                _targetId = 0UL;
            }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedHeadmarkerId(Icon63);
                sink.RegisterOwnedActionId(StackActionId);
            }

            public override void OnEventIcon(in EncounterActor actor, uint iconId, ulong targetEntityId, float nowSec)
            {
                if (iconId != Icon63)
                    return;
                _active = true;
                _targetId = targetEntityId != 0UL ? targetEntityId : actor.EntityId;
                _startSec = nowSec;
                _endSec = nowSec + 5.1f;
            }

            public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == StackActionId)
                    _active = false;
            }

            public override void Update(in EncounterWorldView world)
            {
                if (_active && world.NowSec > _endSec + 1f)
                    _active = false;
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (!_active || _targetId == 0UL || _targetId == world.Player.EntityId)
                    return;
                if (!world.TryFindActor(_targetId, out var target) || target.IsDead)
                    return;
                sink.SubmitGoal(new GoalHintSpec
                {
                    Kind = GoalHintKind.StackOnAlly,
                    TargetXZ = target.PosXZ,
                    RadiusYalms = 8f,
                    TargetEntityId = _targetId,
                    TargetPartyMask = PartyBitMask.All8,
                    Weight = 5f,
                    StartSec = _startSec,
                    EndSec = _endSec,
                    IsMandatory = true
                });
            }
        }

        // Emits Gehenna raidwide warning 1.5s ahead when trigger action 5151 fires (BMR Gehenna).
        private sealed class GehennaRaidwideComponent : EncounterComponent
        {
            private const uint TriggerActionId = 5151u;
            private const uint GehennaActionId = 5152u;

            private bool _active;
            private float _triggerAtSec;

            public GehennaRaidwideComponent(EncounterModule module) : base(module) { }

            public override void Reset() => _active = false;

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(GehennaActionId);
            }

            public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == TriggerActionId && !_active)
                {
                    _active = true;
                    _triggerAtSec = nowSec + 1.5f;
                }
                else if (cast.ActionId == GehennaActionId)
                {
                    _active = false;
                }
            }

            public override void Update(in EncounterWorldView world)
            {
                if (_active && world.NowSec > _triggerAtSec + 1.5f)
                    _active = false;
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (!_active)
                    return;
                sink.SubmitCombatHint(new CombatHintSpec
                {
                    Kind = CombatHintKind.Raidwide,
                    ActionOrStatusId = GehennaActionId,
                    TriggerAtSec = _triggerAtSec,
                    Severity = 4,
                    HintCode = "gehenna"
                });
            }
        }

        // Tracks Tether2 between Sinister and Dexter and warns tanks to separate them (BMR SplitTether).
        private sealed class SplitTetherComponent : EncounterComponent
        {
            private const uint Tether2 = 2u;
            private const int MaxPairs = 4;

            private struct Pair
            {
                public ulong A;
                public ulong B;
            }

            private readonly Pair[] _pairs = new Pair[MaxPairs];
            private int _count;

            public SplitTetherComponent(EncounterModule module) : base(module) { }

            public override void Reset()
            {
                Array.Clear(_pairs, 0, _count);
                _count = 0;
            }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedTetherId(Tether2);
            }

            public override void OnTethered(in EncounterActor source, in ActorTetherEvent tether, float nowSec)
            {
                if (tether.TetherId != Tether2 || tether.TargetEntityId == 0UL)
                    return;
                for (var i = 0; i < _count; i++)
                {
                    if ((_pairs[i].A == source.EntityId && _pairs[i].B == tether.TargetEntityId) ||
                        (_pairs[i].A == tether.TargetEntityId && _pairs[i].B == source.EntityId))
                        return;
                }
                if (_count < MaxPairs)
                    _pairs[_count++] = new Pair { A = source.EntityId, B = tether.TargetEntityId };
            }

            public override void OnUntethered(in EncounterActor source, in ActorTetherEvent tether, float nowSec)
            {
                if (tether.TetherId != 0u && tether.TetherId != Tether2)
                    return;
                for (var i = _count - 1; i >= 0; i--)
                {
                    if (_pairs[i].A == source.EntityId || _pairs[i].B == source.EntityId)
                    {
                        var remaining = _count - i - 1;
                        if (remaining > 0) Array.Copy(_pairs, i + 1, _pairs, i, remaining);
                        _pairs[--_count] = default;
                    }
                }
            }

            public override void Update(in EncounterWorldView world)
            {
                for (var i = _count - 1; i >= 0; i--)
                {
                    var aInvalid = !world.TryFindActor(_pairs[i].A, out var a) || a.IsDead;
                    var bInvalid = !world.TryFindActor(_pairs[i].B, out var b) || b.IsDead;
                    if (aInvalid || bInvalid)
                    {
                        var remaining = _count - i - 1;
                        if (remaining > 0) Array.Copy(_pairs, i + 1, _pairs, i, remaining);
                        _pairs[--_count] = default;
                    }
                }
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                var selfId = world.Player.EntityId;
                for (var i = 0; i < _count; i++)
                {
                    ref readonly var p = ref _pairs[i];
                    if (!world.TryFindActor(p.A, out var a) || !world.TryFindActor(p.B, out var b))
                        continue;

                    sink.SubmitRadarMarker(new RadarMarkerSpec
                    {
                        Id = Tether2 ^ ((uint)i + 1u),
                        Kind = RadarMarkerKind.LineLink,
                        PosXZ = a.PosXZ,
                        SecondaryXZ = b.PosXZ,
                        Label = "separate_adds"
                    });

                    if (a.TargetId == selfId || b.TargetId == selfId)
                    {
                        sink.SubmitCombatHint(new CombatHintSpec
                        {
                            Kind = CombatHintKind.TankSwap,
                            SourceEntityId = a.EntityId,
                            TargetEntityId = b.EntityId,
                            TriggerAtSec = world.NowSec + 1f,
                            Severity = 4,
                            HintCode = "separate_tethered_adds"
                        });
                    }
                }
            }
        }
    }
}
