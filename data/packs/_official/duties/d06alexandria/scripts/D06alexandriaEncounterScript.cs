using System.Numerics;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.D06alexandria;

/// <summary>
/// Encounter script for Alexandria (Territory 1199, CFC 827).
/// Verified against BossModReborn Dawntrail/Dungeon/D06Alexandria/*.cs.
/// </summary>
public sealed class D06alexandriaEncounterScript : MultiBossEncounterScript
{
    public const string Key = "d06alexandria";
    public const uint MapTerritoryId = 1199u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public D06alexandriaEncounterScript()
    {
        RegisterBoss(new D063EliminatorModule(), [0x41CEu]);
        RegisterBoss(new D061AntivirusXModule(), [0x4173u]);
        RegisterBoss(new D062AmalgamModule(), [0x416Au]);
    }

    private sealed class D063EliminatorModule : EncounterModule
    {
        private static readonly Vector2 ArenaCenterXZ = new(-759f, -648f);

        public D063EliminatorModule()
            : base(ArenaBoundsSpec.Rect(ArenaCenterXZ, 15.5f, 15.5f))
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            // Source: Dawntrail/Dungeon/D06Alexandria/D063Eliminator.cs
            ActivatePersistentComponent(new DisruptionArenaChangeComponent(this, ArenaCenterXZ));
            var impact = ActivatePersistentComponent(new ImpactKnockbackComponent(this));
            ActivatePersistentComponent(new EliminatorLineStackComponent(this, markerAid: 36778u, resolveAid: 36780u, durationSec: 5f, cancelOnLbEnd: false));
            ActivatePersistentComponent(new EliminatorLineStackComponent(this, markerAid: 36786u, resolveAid: 36787u, durationSec: 5.5f, cancelOnLbEnd: true));
            ActivatePersistentComponent(new LightOfSalvationComponent(this, impact));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 36793u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 6f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 39239u, HazardShape.Rect, 50f, 4f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 8.5f));
            ActivatePersistentComponent(new ElectraySpreadComponent(this, ArenaCenterXZ));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 39616u, HazardShape.Donut, 40f, 6f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 7f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 39615u, HazardShape.Rect, 40f, 5f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 7f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 39007u, HazardShape.Cone, 40f, MathF.PI * 0.5f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 5f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 39238u, HazardShape.Cone, 40f, MathF.PI * 0.5f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 7f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 39249u, HazardShape.Cone, 40f, MathF.PI * 0.5f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 7f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 39008u, HazardShape.Cone, 40f, MathF.PI * 0.5f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 5f));
            ActivatePersistentComponent(new CombatHintsComponent(this, [
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 36765u, StatusId = 0u, Severity = 3, HintCode = "raidwide" },
            ]));
        }

        private sealed class DisruptionArenaChangeComponent : EncounterComponent
        {
            private const uint AidDisruption = 36765u;
            private readonly Vector2 _center;
            private bool _warningActive;
            private float _warningStartSec;
            private float _warningEndSec;

            public DisruptionArenaChangeComponent(EncounterModule module, Vector2 center) : base(module)
            {
                _center = center;
            }

            public override void Reset()
            {
                _warningActive = false;
                Module.ClearArenaModifier(10);
            }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(AidDisruption);
            }

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == AidDisruption && Module.CurrentBounds.HalfWidthOrRadius > 15f)
                {
                    _warningActive = true;
                    _warningStartSec = nowSec;
                    _warningEndSec = (cast.EndSec > nowSec ? cast.EndSec : nowSec + 5f) + 0.7f;
                }
            }

            public override void OnMapEffect(in MapEffectEvent mapEffect)
            {
                if (mapEffect.Index == 0x28 && mapEffect.State == 0x00020001u)
                {
                    Module.SetArenaModifier(10, 20, ArenaModifierOp.ReplaceOuter, ArenaBoundsSpec.Rect(_center, 15f, 15f));
                    _warningActive = false;
                }
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (!_warningActive)
                    return;
                EmitRectBorderFrame(sink, _center, 15.5f, 15.5f, 15f, 15f, _warningStartSec, _warningEndSec, 0xD0630100u);
            }
        }

        private sealed class ImpactKnockbackComponent : EncounterComponent
        {
            private const uint AidImpact = 36794u;
            private bool _active;
            private Vector2 _originXZ;
            private float _startSec;
            private float _endSec;

            public bool IsKnockbackActive => _active;

            public ImpactKnockbackComponent(EncounterModule module) : base(module) { }

            public override void Reset() => _active = false;

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(AidImpact);
            }

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId != AidImpact)
                    return;
                _active = true;
                _originXZ = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
                _startSec = nowSec;
                _endSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 6f;
            }

            public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == AidImpact)
                    _active = false;
            }

            public override void Update(in EncounterWorldView world)
            {
                if (_active && world.NowSec > _endSec + 0.25f)
                    _active = false;
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (!_active)
                    return;
                sink.SubmitKinematicsOverride(new KinematicsSpec
                {
                    Kind = KinematicsKind.Knockback,
                    OriginXZ = _originXZ,
                    DistanceYalms = 15f,
                    StartSec = _startSec,
                    EndSec = _endSec,
                    IsRadial = true,
                    ImmuneCanNegate = true,
                    TargetPartyMask = PartyBitMask.All8
                });
            }
        }

        private sealed class EliminatorLineStackComponent : EncounterComponent
        {
            private const float LengthYalms = 40f;
            private const float HalfWidthYalms = 3f;
            private readonly uint _markerAid;
            private readonly uint _resolveAid;
            private readonly float _durationSec;
            private readonly bool _cancelOnLbEnd;

            private bool _active;
            private ulong _sourceId;
            private ulong _targetId;
            private float _startSec;
            private float _endSec;

            public EliminatorLineStackComponent(EncounterModule module, uint markerAid, uint resolveAid, float durationSec, bool cancelOnLbEnd)
                : base(module)
            {
                _markerAid = markerAid;
                _resolveAid = resolveAid;
                _durationSec = durationSec;
                _cancelOnLbEnd = cancelOnLbEnd;
            }

            public override void Reset()
            {
                _active = false;
                _sourceId = 0UL;
                _targetId = 0UL;
            }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(_markerAid);
                sink.RegisterOwnedActionId(_resolveAid);
            }

            public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == _markerAid && cast.TargetEntityId != 0UL)
                {
                    _active = true;
                    _sourceId = caster.EntityId;
                    _targetId = cast.TargetEntityId;
                    _startSec = nowSec;
                    _endSec = nowSec + _durationSec;
                }
                else if (cast.ActionId == _resolveAid && _active)
                {
                    _active = false;
                    _targetId = 0UL;
                }
            }

            public override void OnMapEffect(in MapEffectEvent mapEffect)
            {
                if (_cancelOnLbEnd && mapEffect.Index == 0x2F && mapEffect.State == 0x00080004u)
                {
                    _active = false;
                    _targetId = 0UL;
                }
            }

            public override void Update(in EncounterWorldView world)
            {
                if (_active && world.NowSec > _endSec + 0.25f)
                {
                    _active = false;
                    _targetId = 0UL;
                }
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (!_active || _targetId == 0UL || _targetId == world.Player.EntityId)
                    return;

                Vector2 sourcePos;
                if (_sourceId != 0UL && world.TryFindActor(_sourceId, out var src))
                    sourcePos = src.PosXZ;
                else if (world.HasPrimaryBoss)
                    sourcePos = world.PrimaryBoss.PosXZ;
                else
                    return;

                if (!world.TryFindActor(_targetId, out var target) || target.IsDead)
                    return;

                sink.SubmitGoal(new GoalHintSpec
                {
                    Kind = GoalHintKind.LineStack,
                    OriginXZ = sourcePos,
                    TargetXZ = target.PosXZ,
                    RadiusYalms = HalfWidthYalms,
                    LengthYalms = LengthYalms,
                    MinAlongYalms = 1.5f,
                    TargetEntityId = _targetId,
                    TargetPartyMask = PartyBitMask.All8,
                    Weight = 5f,
                    StartSec = _startSec,
                    EndSec = _endSec,
                    IsMandatory = true
                });
            }
        }

        private sealed class LightOfSalvationComponent : EncounterComponent
        {
            private const uint AidMarker = 36783u;
            private const uint AidResolve = 36784u;
            private const float LengthYalms = 40f;
            private const float HalfWidthYalms = 3f;
            private readonly ImpactKnockbackComponent _impact;

            private bool _active;
            private ulong _sourceId;
            private ulong _targetId;
            private float _startSec;
            private float _endSec;

            public LightOfSalvationComponent(EncounterModule module, ImpactKnockbackComponent impact) : base(module)
            {
                _impact = impact;
            }

            public override void Reset()
            {
                _active = false;
                _sourceId = 0UL;
                _targetId = 0UL;
            }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(AidMarker);
                sink.RegisterOwnedActionId(AidResolve);
            }

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId != AidMarker)
                    return;
                var targetId = cast.TargetEntityId != 0UL ? cast.TargetEntityId : caster.CastTargetId;
                if (targetId == 0UL)
                    return;
                _active = true;
                _sourceId = caster.EntityId;
                _targetId = targetId;
                _startSec = nowSec;
                _endSec = (cast.EndSec > nowSec ? cast.EndSec : nowSec + 5.9f) + 0.2f;
            }

            public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == AidResolve)
                {
                    _active = false;
                    _targetId = 0UL;
                }
            }

            public override void OnMapEffect(in MapEffectEvent mapEffect)
            {
                if (mapEffect.Index == 0x2F && mapEffect.State == 0x00080004u)
                {
                    _active = false;
                    _targetId = 0UL;
                }
            }

            public override void Update(in EncounterWorldView world)
            {
                if (_active && world.NowSec > _endSec + 0.25f)
                {
                    _active = false;
                    _targetId = 0UL;
                }
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (!_active || _impact.IsKnockbackActive || _targetId == 0UL || _targetId == world.Player.EntityId)
                    return;
                if (!world.TryFindActor(_sourceId, out var src) || !world.TryFindActor(_targetId, out var target) || target.IsDead)
                    return;

                var facing = MechanicsMath.FacingBetween(src.PosXZ, target.PosXZ);
                sink.SubmitHazard(HazardSpec.Rect(
                    src.PosXZ, facing, LengthYalms, HalfWidthYalms, _startSec, _endSec,
                    certainty: HazardCertainty.AllyOwnedDynamic, ownerEntityId: _sourceId, id: AidResolve, actionId: AidResolve));
            }
        }

        private sealed class ElectraySpreadComponent : EncounterComponent
        {
            private const uint AidElectray = 39243u;
            private const uint AidHalo = 39616u;
            private const uint AidPartition1 = 39007u;
            private const uint AidPartition2 = 39238u;
            private const uint AidPartition3 = 39249u;
            private const uint AidPartition4 = 39008u;
            private const float SpreadRadius = 6f;

            private struct SpreadEntry
            {
                public ulong CasterId;
                public ulong TargetId;
                public float StartSec;
                public float EndSec;
            }

            private readonly Vector2 _northForbiddenCenter;
            private readonly SpreadEntry[] _spreads = new SpreadEntry[8];
            private int _count;
            private int _suppressorCount;

            public ElectraySpreadComponent(EncounterModule module, Vector2 arenaCenter) : base(module)
            {
                _northForbiddenCenter = arenaCenter - new Vector2(0f, 15f);
            }

            public override void Reset()
            {
                Array.Clear(_spreads, 0, _count);
                _count = 0;
                _suppressorCount = 0;
            }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(AidElectray);
                sink.RegisterOwnedHeadmarkerId(139u);
            }

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (IsSuppressor(cast.ActionId))
                {
                    _suppressorCount++;
                    return;
                }

                if (cast.ActionId != AidElectray || _count >= _spreads.Length)
                    return;
                var targetId = cast.TargetEntityId != 0UL ? cast.TargetEntityId : caster.CastTargetId;
                if (targetId == 0UL)
                    return;

                _spreads[_count++] = new SpreadEntry
                {
                    CasterId = caster.EntityId,
                    TargetId = targetId,
                    StartSec = nowSec,
                    EndSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 5f
                };
            }

            public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (IsSuppressor(cast.ActionId))
                {
                    if (_suppressorCount > 0)
                        _suppressorCount--;
                    return;
                }

                if (cast.ActionId != AidElectray)
                    return;
                for (var i = _count - 1; i >= 0; i--)
                {
                    if (_spreads[i].CasterId == caster.EntityId)
                        RemoveAt(i);
                }
            }

            public override void Update(in EncounterWorldView world)
            {
                for (var i = _count - 1; i >= 0; i--)
                {
                    if (world.NowSec > _spreads[i].EndSec + 0.15f)
                        RemoveAt(i);
                }
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (_count == 0 || _suppressorCount > 0)
                    return;

                var selfId = world.Player.EntityId;
                for (var i = 0; i < _count; i++)
                {
                    ref readonly var s = ref _spreads[i];
                    if (s.TargetId == selfId)
                        continue;
                    if (!world.TryFindActor(s.TargetId, out var target) || target.IsDead)
                        continue;
                    sink.SubmitHazard(HazardSpec.Circle(
                        target.PosXZ, SpreadRadius, s.StartSec, s.EndSec,
                        HazardCertainty.AllyOwnedDynamic, s.TargetId, AidElectray ^ unchecked((uint)s.TargetId), dangerWeight: 2f, actionId: AidElectray));
                }

                sink.SubmitHazard(HazardSpec.Circle(
                    _northForbiddenCenter, 15f, _spreads[0].StartSec, _spreads[0].EndSec,
                    id: 0xD0630200u, dangerWeight: 1.5f, actionId: AidElectray));
            }

            private static bool IsSuppressor(uint actionId) =>
                actionId == AidHalo
                || actionId == AidPartition1
                || actionId == AidPartition2
                || actionId == AidPartition3
                || actionId == AidPartition4;

            private void RemoveAt(int index)
            {
                var remaining = _count - index - 1;
                if (remaining > 0)
                    Array.Copy(_spreads, index + 1, _spreads, index, remaining);
                _spreads[--_count] = default;
            }
        }
    }

    private sealed class D061AntivirusXModule : EncounterModule
    {
        private static readonly Vector2 ArenaCenterXZ = new(852f, 823f);

        public D061AntivirusXModule()
            : base(ArenaBoundsSpec.Rect(ArenaCenterXZ, 22.5f, 17.5f, 0f))
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            // Source: Dawntrail/Dungeon/D06Alexandria/D061AntivirusX.cs
            ActivatePersistentComponent(new ImmuneResponseArenaChangeComponent(this, ArenaCenterXZ));
            ActivatePersistentComponent(new PathoCircuitCrossPurgeComponent(this, ArenaCenterXZ));
            ActivatePersistentComponent(new QuarantineDisinfectionComponent(this));
            ActivatePersistentComponent(new CombatHintsComponent(this, [
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 36387u, StatusId = 0u, Severity = 3, HintCode = "raidwide" },
            ]));
        }

        private sealed class ImmuneResponseArenaChangeComponent : EncounterComponent
        {
            private const uint AidImmuneResponseVisualSmall = 36378u;
            private readonly Vector2 _center;
            private bool _warningActive;
            private float _warningStartSec;
            private float _warningEndSec;

            public ImmuneResponseArenaChangeComponent(EncounterModule module, Vector2 center) : base(module)
            {
                _center = center;
            }

            public override void Reset()
            {
                _warningActive = false;
                Module.ClearArenaModifier(11);
            }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(AidImmuneResponseVisualSmall);
            }

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == AidImmuneResponseVisualSmall && Module.CurrentBounds.HalfWidthOrRadius > 21f)
                {
                    _warningActive = true;
                    _warningStartSec = nowSec;
                    _warningEndSec = (cast.EndSec > nowSec ? cast.EndSec : nowSec + 5f) + 0.8f;
                }
            }

            public override void OnMapEffect(in MapEffectEvent mapEffect)
            {
                if (mapEffect.Index == 0x03 && mapEffect.State == 0x00020001u)
                {
                    Module.SetArenaModifier(11, 21, ArenaModifierOp.ReplaceOuter, ArenaBoundsSpec.Rect(_center, 20f, 15f));
                    _warningActive = false;
                }
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (!_warningActive)
                    return;
                EmitRectBorderFrame(sink, _center, 22.5f, 17.5f, 20f, 15f, _warningStartSec, _warningEndSec, 0xD0610100u);
            }
        }

        private sealed class PathoCircuitCrossPurgeComponent : EncounterComponent
        {
            private const uint OidInterferonR = 0x4174u;
            private const uint OidInterferonC = 0x4175u;
            private const uint AidImmuneSmall = 36379u;
            private const uint AidImmuneBig = 36381u;
            private const uint AidPathocircuit = 36382u;
            private const uint AidPathocross = 36383u;

            private enum ShapeKind : byte
            {
                Donut = 0,
                Cross = 1,
                ConeSmall = 2,
                ConeBig = 3
            }

            private struct Entry
            {
                public uint HazardId;
                public ShapeKind Kind;
                public Vector2 OriginXZ;
                public float FacingRad;
                public float StartSec;
                public float EndSec;
                public bool PadDonut;
            }

            private readonly Vector2 _center;
            private readonly Entry[] _entries = new Entry[12];
            private int _count;
            private int _numCasts;
            private uint _seq = 1u;

            public PathoCircuitCrossPurgeComponent(EncounterModule module, Vector2 center) : base(module)
            {
                _center = center;
            }

            public override void Reset()
            {
                Array.Clear(_entries, 0, _count);
                _count = 0;
                _numCasts = 0;
                _seq = 1u;
            }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(AidImmuneSmall);
                sink.RegisterOwnedActionId(AidImmuneBig);
                sink.RegisterOwnedActionId(AidPathocircuit);
                sink.RegisterOwnedActionId(AidPathocross);
            }

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId != AidImmuneBig && cast.ActionId != AidImmuneSmall)
                    return;
                var kind = cast.ActionId == AidImmuneBig ? ShapeKind.ConeBig : ShapeKind.ConeSmall;
                var origin = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
                var endSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 6f;
                AddEntry(kind, origin, cast.RotationRad, nowSec, endSec);
            }

            public override void OnActorCreated(in EncounterActor actor, float nowSec)
            {
                if (actor.DataId != OidInterferonR && actor.DataId != OidInterferonC)
                    return;
                var kind = actor.DataId == OidInterferonR ? ShapeKind.Donut : ShapeKind.Cross;
                var act = _count == 0 ? nowSec + 9.9f : _entries[0].EndSec + (2.5f * _count);
                AddEntry(kind, actor.PosXZ, 0f, nowSec, act);
            }

            public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (_count == 0)
                    return;

                switch (cast.ActionId)
                {
                    case AidPathocross:
                    case AidPathocircuit:
                        RemoveAt(0);
                        _numCasts++;
                        if (_numCasts == 5)
                            _numCasts = 0;
                        break;
                    case AidImmuneBig:
                    case AidImmuneSmall:
                        RemoveAt(0);
                        break;
                }
            }

            public override void Update(in EncounterWorldView world)
            {
                for (var i = _count - 1; i >= 0; i--)
                {
                    if (world.NowSec > _entries[i].EndSec + 1.5f)
                        RemoveAt(i);
                }
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (_count == 0)
                    return;

                ref readonly var e0 = ref _entries[0];
                var inner0 = (_numCasts > 0 || !e0.PadDonut) ? 4f : 5.5f;
                EmitEntry(sink, in e0, inner0, _count > 1 ? 2.5f : 1f);

                if (_count > 1)
                {
                    ref readonly var e1 = ref _entries[1];
                    var donut0 = e0.Kind == ShapeKind.Donut;
                    var isDonuts = donut0 && e1.Kind == ShapeKind.Donut;
                    var isConeWithDelay = (e1.Kind == ShapeKind.ConeBig || e1.Kind == ShapeKind.ConeSmall) && (e1.EndSec - e0.EndSec) > 2f;
                    var isCross = e1.Kind == ShapeKind.Cross;
                    var isFrontDonutAndConeSmall = Vector2.DistanceSquared(e1.OriginXZ, _center) <= 1f && e1.Kind == ShapeKind.Donut && e0.Kind == ShapeKind.ConeSmall;
                    var isRisky = !isDonuts && !(isConeWithDelay && isCross) && !isFrontDonutAndConeSmall && !(donut0 && isCross);
                    if (isRisky)
                    {
                        EmitEntry(sink, in e1, e1.PadDonut ? 5.5f : 4f, 1f);
                    }
                }
            }

            private void AddEntry(ShapeKind kind, Vector2 origin, float facing, float startSec, float endSec)
            {
                if (_count >= _entries.Length)
                    return;
                _entries[_count++] = new Entry
                {
                    HazardId = 0xD0610200u ^ (_seq++ * 2654435761u),
                    Kind = kind,
                    OriginXZ = origin,
                    FacingRad = facing,
                    StartSec = startSec,
                    EndSec = endSec,
                    PadDonut = _count > 0 && kind == ShapeKind.Donut
                };

                for (var i = 1; i < _count; i++)
                {
                    var key = _entries[i];
                    var j = i - 1;
                    while (j >= 0 && _entries[j].EndSec > key.EndSec)
                    {
                        _entries[j + 1] = _entries[j];
                        j--;
                    }
                    _entries[j + 1] = key;
                }
            }

            private static void EmitEntry(IMechanicSink sink, in Entry e, float donutInner, float weight)
            {
                switch (e.Kind)
                {
                    case ShapeKind.Donut:
                        sink.SubmitHazard(HazardSpec.Donut(e.OriginXZ, donutInner, 40f, e.StartSec, e.EndSec, id: e.HazardId, dangerWeight: weight, actionId: AidPathocircuit));
                        break;
                    case ShapeKind.Cross:
                        sink.SubmitHazard(HazardSpec.Cross(e.OriginXZ, 0f, 40f, 3f, e.StartSec, e.EndSec, id: e.HazardId, dangerWeight: weight, actionId: AidPathocross));
                        break;
                    case ShapeKind.ConeSmall:
                        sink.SubmitHazard(HazardSpec.Cone(e.OriginXZ, e.FacingRad, 40f, MathF.PI / 3f, e.StartSec, e.EndSec, id: e.HazardId, dangerWeight: weight, actionId: AidImmuneSmall));
                        break;
                    case ShapeKind.ConeBig:
                        sink.SubmitHazard(HazardSpec.Cone(e.OriginXZ, e.FacingRad, 40f, (MathF.PI * 2f) / 3f, e.StartSec, e.EndSec, id: e.HazardId, dangerWeight: weight, actionId: AidImmuneBig));
                        break;
                }
            }

            private void RemoveAt(int index)
            {
                var remaining = _count - index - 1;
                if (remaining > 0)
                    Array.Copy(_entries, index + 1, _entries, index, remaining);
                _entries[--_count] = default;
            }
        }

        private sealed class QuarantineDisinfectionComponent : EncounterComponent
        {
            private const uint IconDisinfection = 344u;
            private const uint IconQuarantine = 62u;
            private const uint AidDisinfection = 36385u;
            private const uint AidQuarantine = 36386u;
            private static readonly Vector2 DisinfectionSafeAnchor = new(852f, 808f);

            private bool _stackActive;
            private ulong _stackTargetId;
            private float _stackStartSec;
            private float _stackEndSec;

            private bool _baitActive;
            private ulong _baitSourceId;
            private ulong _baitTargetId;
            private float _baitStartSec;
            private float _baitEndSec;

            public QuarantineDisinfectionComponent(EncounterModule module) : base(module) { }

            public override void Reset()
            {
                _stackActive = false;
                _stackTargetId = 0UL;
                _baitActive = false;
                _baitSourceId = 0UL;
                _baitTargetId = 0UL;
            }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedHeadmarkerId(IconDisinfection);
                sink.RegisterOwnedHeadmarkerId(IconQuarantine);
                sink.RegisterOwnedActionId(AidDisinfection);
                sink.RegisterOwnedActionId(AidQuarantine);
            }

            public override void OnEventIcon(in EncounterActor actor, uint iconId, ulong targetEntityId, float nowSec)
            {
                if (targetEntityId == 0UL)
                    return;

                if (iconId == IconDisinfection)
                {
                    _baitActive = true;
                    _baitSourceId = actor.EntityId;
                    _baitTargetId = targetEntityId;
                    _baitStartSec = nowSec;
                    _baitEndSec = nowSec + 5.1f;
                }
                else if (iconId == IconQuarantine)
                {
                    _stackActive = true;
                    _stackTargetId = targetEntityId;
                    _stackStartSec = nowSec;
                    _stackEndSec = nowSec + 5.1f;
                }
            }

            public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == AidDisinfection)
                    _baitActive = false;
                else if (cast.ActionId == AidQuarantine)
                    _stackActive = false;
            }

            public override void Update(in EncounterWorldView world)
            {
                if (_baitActive && world.NowSec > _baitEndSec + 0.25f)
                    _baitActive = false;
                if (_stackActive && world.NowSec > _stackEndSec + 0.25f)
                    _stackActive = false;
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                var selfId = world.Player.EntityId;
                var selfIsDisinfection = _baitActive && _baitTargetId == selfId;

                if (_baitActive && _baitTargetId != 0UL)
                {
                    sink.SubmitCombatHint(new CombatHintSpec
                    {
                        Kind = CombatHintKind.TankBuster,
                        SourceEntityId = _baitSourceId,
                        TargetEntityId = _baitTargetId,
                        ActionOrStatusId = AidDisinfection,
                        TriggerAtSec = _baitEndSec,
                        Severity = 4,
                        HintCode = "bait_tankbuster"
                    });

                    if (selfIsDisinfection)
                    {
                        if (_baitEndSec - 2f >= world.NowSec)
                        {
                            sink.SubmitGoal(new GoalHintSpec
                            {
                                Kind = GoalHintKind.PointAnchor,
                                TargetXZ = DisinfectionSafeAnchor,
                                RadiusYalms = 3f,
                                TargetPartyMask = world.PlayerSlot >= 0 ? PartyBitMask.FromSlot(world.PlayerSlot) : PartyBitMask.All8,
                                Weight = 1f,
                                StartSec = _baitStartSec,
                                EndSec = _baitEndSec,
                                IsMandatory = false
                            });
                        }
                    }
                    else if (world.TryFindActor(_baitTargetId, out var baitTarget) && !baitTarget.IsDead)
                    {
                        sink.SubmitHazard(HazardSpec.Circle(
                            baitTarget.PosXZ, 6f, _baitStartSec, _baitEndSec,
                            HazardCertainty.AllyOwnedDynamic, _baitTargetId, AidDisinfection, dangerWeight: 2f, actionId: AidDisinfection));
                    }
                }

                // Disinfection target is forbidden from joining the Quarantine stack
                if (_stackActive && !selfIsDisinfection && _stackTargetId != 0UL && _stackTargetId != selfId)
                {
                    if (world.TryFindActor(_stackTargetId, out var stackTarget) && !stackTarget.IsDead)
                    {
                        sink.SubmitGoal(new GoalHintSpec
                        {
                            Kind = GoalHintKind.StackOnAlly,
                            TargetXZ = stackTarget.PosXZ,
                            RadiusYalms = 4.8f,
                            TargetEntityId = _stackTargetId,
                            TargetPartyMask = PartyBitMask.All8,
                            Weight = 5f,
                            StartSec = _stackStartSec,
                            EndSec = _stackEndSec,
                            IsMandatory = true
                        });
                    }
                }
            }
        }
    }

    private sealed class D062AmalgamModule : EncounterModule
    {
        private static readonly Vector2 ArenaCenterXZ = new(-533f, -373f);

        public D062AmalgamModule()
            : base(ArenaBoundsSpec.Rect(ArenaCenterXZ, 23f, 23f))
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            // Source: Dawntrail/Dungeon/D06Alexandria/D062Amalgam.cs
            ActivatePersistentComponent(new ElectrowaveArenaChangeComponent(this, ArenaCenterXZ));
            ActivatePersistentComponent(new TernaryChargeComponent(this));
            ActivatePersistentComponent(new SupercellMatrix1TriConeComponent(this));
            ActivatePersistentComponent(new StackWithCastComponent(this, 36333u, 6f, isDonutStack: false, donutInnerRadiusYalms: 0f, defaultDurationSec: 5f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 36336u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 4f));
            ActivatePersistentComponent(new SpreadFromCastComponent(this, 36334u, 6f, suppressHeadmarkerId: 139u, defaultDurationSec: 5f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 39138u, HazardShape.Rect, 55f, 4f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 7.8f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 36331u, HazardShape.Rect, 90f, 12.5f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 5f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 36330u, HazardShape.Rect, 90f, 12.5f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 5f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 36327u, HazardShape.Rect, 90f, 7.5f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 5f));
            ActivatePersistentComponent(new CombatHintsComponent(this, [
                new CombatHintRule { Kind = CombatHintKind.TankBuster, ActionId = 36339u, StatusId = 0u, Severity = 4, HintCode = "tankbuster" },
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 36338u, StatusId = 0u, Severity = 3, HintCode = "raidwide" },
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 36323u, StatusId = 0u, Severity = 3, HintCode = "raidwide" },
            ]));
        }

        private sealed class ElectrowaveArenaChangeComponent : EncounterComponent
        {
            private const uint AidElectrowave = 36338u;
            private readonly Vector2 _center;
            private bool _warningActive;
            private float _warningStartSec;
            private float _warningEndSec;

            public ElectrowaveArenaChangeComponent(EncounterModule module, Vector2 center) : base(module)
            {
                _center = center;
            }

            public override void Reset()
            {
                _warningActive = false;
                Module.ClearArenaModifier(12);
            }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(AidElectrowave);
            }

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == AidElectrowave && Module.CurrentBounds.HalfWidthOrRadius > 21f)
                {
                    _warningActive = true;
                    _warningStartSec = nowSec;
                    _warningEndSec = (cast.EndSec > nowSec ? cast.EndSec : nowSec + 5f) + 0.5f;
                }
            }

            public override void OnMapEffect(in MapEffectEvent mapEffect)
            {
                if (mapEffect.Index == 0x27 && mapEffect.State == 0x00020001u)
                {
                    Module.SetArenaModifier(12, 22, ArenaModifierOp.ReplaceOuter, ArenaBoundsSpec.Rect(_center, 20f, 20f));
                    _warningActive = false;
                }
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (!_warningActive)
                    return;
                EmitRectBorderFrame(sink, _center, 23f, 23f, 20f, 20f, _warningStartSec, _warningEndSec, 0xD0620100u);
            }
        }

        private sealed class TernaryChargeComponent : EncounterComponent
        {
            private const uint AidCharge1 = 39254u;
            private const uint AidCharge2 = 39255u;
            private const uint AidCharge3 = 39256u;

            private struct Sequence
            {
                public Vector2 CenterXZ;
                public int Step; // 0 = circle 10, 1 = donut 10-20, 2 = donut 20-30
                public float NextHitSec;
            }

            private readonly Sequence[] _sequences = new Sequence[4];
            private int _count;

            public TernaryChargeComponent(EncounterModule module) : base(module) { }

            public override void Reset()
            {
                Array.Clear(_sequences, 0, _count);
                _count = 0;
            }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(AidCharge1);
                sink.RegisterOwnedActionId(AidCharge2);
                sink.RegisterOwnedActionId(AidCharge3);
            }

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId != AidCharge1 || _count >= _sequences.Length)
                    return;
                var center = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
                _sequences[_count++] = new Sequence
                {
                    CenterXZ = center,
                    Step = 0,
                    NextHitSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 4f
                };
            }

            public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                var order = cast.ActionId switch
                {
                    AidCharge1 => 0,
                    AidCharge2 => 1,
                    AidCharge3 => 2,
                    _ => -1
                };
                if (order < 0 || _count == 0)
                    return;

                var loc = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
                for (var i = _count - 1; i >= 0; i--)
                {
                    if (_sequences[i].Step == order && Vector2.DistanceSquared(_sequences[i].CenterXZ, loc) <= 1f)
                    {
                        if (order == 2)
                        {
                            RemoveAt(i);
                        }
                        else
                        {
                            _sequences[i].Step = order + 1;
                            _sequences[i].NextHitSec = nowSec + 2f;
                        }
                        return;
                    }
                }
            }

            public override void Update(in EncounterWorldView world)
            {
                for (var i = _count - 1; i >= 0; i--)
                {
                    if (world.NowSec > _sequences[i].NextHitSec + 1.5f)
                        RemoveAt(i);
                }
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                for (var i = 0; i < _count; i++)
                {
                    ref readonly var seq = ref _sequences[i];
                    var id = 0xD0620200u + (uint)(i * 4 + seq.Step);
                    var spec = seq.Step switch
                    {
                        0 => HazardSpec.Circle(seq.CenterXZ, 10f, world.NowSec, seq.NextHitSec, id: id, actionId: AidCharge1),
                        1 => HazardSpec.Donut(seq.CenterXZ, 10f, 20f, world.NowSec, seq.NextHitSec, id: id, actionId: AidCharge2),
                        _ => HazardSpec.Donut(seq.CenterXZ, 20f, 30f, world.NowSec, seq.NextHitSec, id: id, actionId: AidCharge3)
                    };
                    sink.SubmitHazard(in spec);
                }
            }

            private void RemoveAt(int index)
            {
                var remaining = _count - index - 1;
                if (remaining > 0)
                    Array.Copy(_sequences, index + 1, _sequences, index, remaining);
                _sequences[--_count] = default;
            }
        }

        private sealed class SupercellMatrix1TriConeComponent : EncounterComponent
        {
            private const uint AidSupercellMatrix1 = 39136u;
            private const float SideLength = 40f;
            private const float HalfAngle = MathF.PI * 0.25f;

            private struct Entry
            {
                public ulong CasterId;
                public uint HazardId;
                public Vector2 OriginXZ;
                public float FacingRad;
                public float StartSec;
                public float EndSec;
            }

            private readonly Entry[] _entries = new Entry[12];
            private int _count;
            private uint _seq = 1u;

            public SupercellMatrix1TriConeComponent(EncounterModule module) : base(module) { }

            public override void Reset()
            {
                Array.Clear(_entries, 0, _count);
                _count = 0;
                _seq = 1u;
            }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(AidSupercellMatrix1);
            }

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId != AidSupercellMatrix1 || _count >= _entries.Length)
                    return;
                _entries[_count++] = new Entry
                {
                    CasterId = caster.EntityId,
                    HazardId = AidSupercellMatrix1 ^ (_seq++ * 2654435761u),
                    OriginXZ = cast.HasLocation ? cast.LocationXZ : caster.PosXZ,
                    FacingRad = cast.RotationRad,
                    StartSec = nowSec,
                    EndSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 10.1f
                };
            }

            public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId != AidSupercellMatrix1)
                    return;
                for (var i = _count - 1; i >= 0; i--)
                {
                    if (_entries[i].CasterId == caster.EntityId)
                        RemoveAt(i);
                }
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
                Span<Vector2> tri = stackalloc Vector2[3];
                for (var i = 0; i < _count; i++)
                {
                    ref readonly var e = ref _entries[i];
                    tri[0] = e.OriginXZ;
                    tri[1] = e.OriginXZ + (SideLength * MechanicsMath.DirectionFromFacing(e.FacingRad + HalfAngle));
                    tri[2] = e.OriginXZ + (SideLength * MechanicsMath.DirectionFromFacing(e.FacingRad - HalfAngle));
                    sink.SubmitHazard(HazardSpec.Polygon(tri, e.StartSec, e.EndSec, id: e.HazardId, actionId: AidSupercellMatrix1));
                }
            }

            private void RemoveAt(int index)
            {
                var remaining = _count - index - 1;
                if (remaining > 0)
                    Array.Copy(_entries, index + 1, _entries, index, remaining);
                _entries[--_count] = default;
            }
        }
    }

    private static void EmitRectBorderFrame(
        IMechanicSink sink,
        Vector2 center,
        float outerHalfW,
        float outerHalfL,
        float innerHalfW,
        float innerHalfL,
        float startSec,
        float endSec,
        uint baseId)
    {
        var stripW = (outerHalfW - innerHalfW) * 0.5f;
        var stripL = (outerHalfL - innerHalfL) * 0.5f;
        if (stripL > 0.05f)
        {
            sink.SubmitHazard(HazardSpec.Rect(new Vector2(center.X, center.Y - innerHalfL - stripL), 0f, stripL, outerHalfW, startSec, endSec, backLengthYalms: stripL, id: baseId));
            sink.SubmitHazard(HazardSpec.Rect(new Vector2(center.X, center.Y + innerHalfL + stripL), 0f, stripL, outerHalfW, startSec, endSec, backLengthYalms: stripL, id: baseId + 1u));
        }
        if (stripW > 0.05f)
        {
            sink.SubmitHazard(HazardSpec.Rect(new Vector2(center.X - innerHalfW - stripW, center.Y), 0f, innerHalfL, stripW, startSec, endSec, backLengthYalms: innerHalfL, id: baseId + 2u));
            sink.SubmitHazard(HazardSpec.Rect(new Vector2(center.X + innerHalfW + stripW, center.Y), 0f, innerHalfL, stripW, startSec, endSec, backLengthYalms: innerHalfL, id: baseId + 3u));
        }
    }
}
