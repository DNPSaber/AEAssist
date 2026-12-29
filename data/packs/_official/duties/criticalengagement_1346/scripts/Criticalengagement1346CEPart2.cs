using System.Numerics;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.Criticalengagement1346;

public sealed partial class Criticalengagement1346EncounterScript
{
    private sealed class CE206DarkArtistryModule : EncounterModule
    {
        public CE206DarkArtistryModule()
            : base(ArenaBoundsSpec.Rect(new Vector2(224f, -860f), 20f, 20f))
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            // Source: Dawntrail/Foray/CriticalEngagement/CE206DarkArtistry.cs
            ActivatePersistentComponent(new TimelineSpawnAoeComponent(this, 0x4BC2u, 4564, 47175u, HazardShape.Circle, 8f, 0f, 7.1f, waveWindowSec: 1f, doubleWave: true));
            ActivatePersistentComponent(new TimelineSpawnAoeComponent(this, 0x4BC3u, 4561, 47176u, HazardShape.Cross, 80f, 3.5f, 9f, waveWindowSec: 0f, doubleWave: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 47180u, HazardShape.Rect, 70f, 6f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 47181u, HazardShape.Rect, 50f, 25f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new CombatHintsComponent(this, [
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 47182u, StatusId = 0u, Severity = 3, HintCode = "raidwide" },
            ]));
        }

        private sealed class TimelineSpawnAoeComponent : EncounterComponent
        {
            private readonly uint _actorOid;
            private readonly ushort _timelineId;
            private readonly uint _actionId;
            private readonly HazardShape _shape;
            private readonly float _param1;
            private readonly float _param2;
            private readonly float _delaySec;
            private readonly float _waveWindowSec;
            private readonly bool _doubleWave;
            private readonly TimedHazard[] _aoes = new TimedHazard[16];
            private int _count;

            public TimelineSpawnAoeComponent(
                EncounterModule module,
                uint actorOid,
                ushort timelineId,
                uint actionId,
                HazardShape shape,
                float param1,
                float param2,
                float delaySec,
                float waveWindowSec,
                bool doubleWave)
                : base(module)
            {
                _actorOid = actorOid;
                _timelineId = timelineId;
                _actionId = actionId;
                _shape = shape;
                _param1 = param1;
                _param2 = param2;
                _delaySec = delaySec;
                _waveWindowSec = waveWindowSec;
                _doubleWave = doubleWave;
            }

            public override void Reset() => _count = 0;

            public override void RegisterOwnedIds(IMechanicSink sink) => sink.RegisterOwnedActionId(_actionId);

            public override void OnActorPlayActionTimeline(in EncounterActor actor, ushort timelineId, float nowSec)
            {
                if (actor.DataId != _actorOid || timelineId != _timelineId || _count >= _aoes.Length)
                    return;
                _aoes[_count++] = new TimedHazard
                {
                    OwnerId = actor.EntityId,
                    OriginXZ = actor.PosXZ,
                    FacingRad = actor.FacingRad,
                    ActivationSec = nowSec + _delaySec,
                    Id = _actionId ^ ((uint)(_count + 1) * 2654435761u)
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

            public override void Update(in EncounterWorldView world)
            {
                for (var i = _count - 1; i >= 0; i--)
                {
                    if (world.NowSec > _aoes[i].ActivationSec + 0.5f)
                        RemoveAt(_aoes, ref _count, i);
                }
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (_count == 0)
                    return;
                var limit = _count;
                var firstCount = _count;
                if (_doubleWave && _waveWindowSec > 0f)
                {
                    var deadline = _aoes[0].ActivationSec + _waveWindowSec;
                    firstCount = 0;
                    while (firstCount < _count && _aoes[firstCount].ActivationSec < deadline)
                        firstCount++;
                    limit = firstCount * 2 < _count ? firstCount * 2 : _count;
                }
                else if (limit > 4)
                {
                    limit = 4;
                }

                var riskyWindow = _doubleWave ? 4f : 5f;
                for (var i = 0; i < limit; i++)
                {
                    ref readonly var a = ref _aoes[i];
                    if (a.ActivationSec - riskyWindow > world.NowSec)
                        continue;
                    var w = i < firstCount ? 1.2f : 0.7f;
                    var spec = _shape == HazardShape.Cross
                        ? HazardSpec.Cross(a.OriginXZ, a.FacingRad, _param1, _param2, world.NowSec, a.ActivationSec, id: a.Id, dangerWeight: w, actionId: _actionId)
                        : HazardSpec.Circle(a.OriginXZ, _param1, world.NowSec, a.ActivationSec, id: a.Id, dangerWeight: w, actionId: _actionId);
                    sink.SubmitHazard(in spec);
                }
            }
        }
    }

    private sealed class CE208FamiliarTacticsModule : EncounterModule
    {
        public CE208FamiliarTacticsModule()
            : base(ArenaBoundsSpec.Circle(new Vector2(-390f, 700f), 29.5f))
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
            // Source: Dawntrail/Foray/CriticalEngagement/CE208FamiliarTactics.cs
            ActivatePersistentComponent(new UnbowedSpiritComponent(this));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 47540u, HazardShape.Rect, 70f, 3f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 47537u, HazardShape.Circle, 12f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 47534u, HazardShape.Circle, 12f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 47538u, HazardShape.Cross, 60f, 5f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 47543u, HazardShape.Circle, 25f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 47535u, HazardShape.Cross, 60f, 4f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 47541u, HazardShape.Cone, 40f, 1.0471976f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new CombatHintsComponent(this, [
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 47544u, StatusId = 0u, Severity = 3, HintCode = "raidwide" },
            ]));
        }

        private sealed class UnbowedSpiritComponent : EncounterComponent
        {
            private const uint PuddleOid = 0x4BDAu;
            private const uint CrosswindsId = 47535u;
            private const uint CycloneId = 47534u;
            private readonly ulong[] _puddles = new ulong[16];
            private int _count;
            private bool _circular;

            public UnbowedSpiritComponent(EncounterModule module) : base(module) { }

            public override void Reset()
            {
                _count = 0;
                _circular = false;
            }

            public override void OnActorCreated(in EncounterActor actor, float nowSec)
            {
                if (actor.DataId != PuddleOid || _count >= _puddles.Length)
                    return;
                if (_count == 0)
                {
                    var off = actor.PosXZ - Module.CurrentBounds.CenterXZ;
                    _circular = MathF.Abs(off.X % 10f) > 1f || MathF.Abs(off.Y % 10f) > 1f;
                }
                _puddles[_count++] = actor.EntityId;
            }

            public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (_count != 0 && cast.ActionId is CrosswindsId or CycloneId)
                {
                    var last = _count - 1;
                    for (var i = 0; i < last; i++)
                        _puddles[i] = _puddles[i + 1];
                    _count = last;
                }
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                var center = Module.CurrentBounds.CenterXZ;
                for (var i = 0; i < _count; i++)
                {
                    if (!world.TryFindActor(_puddles[i], out var p))
                        continue;
                    var dir = MechanicsMath.DirectionFromFacing(p.FacingRad);
                    HazardSpec spec;
                    if (_circular)
                    {
                        var off = p.PosXZ - center;
                        var len = off.Length();
                        var arc = len > 0.5f ? 4f / len : 0f;
                        var cross = off.X * dir.Y - off.Y * dir.X;
                        spec = ArcCapsuleHazard(center, p.PosXZ, 4.2f, cross > 0f ? -arc : arc, world.NowSec, world.NowSec + 5f, id: 47531u + (uint)i, dangerWeight: 1.3f);
                    }
                    else
                    {
                        spec = CapsuleHazard(p.PosXZ, p.PosXZ + dir * 4f, 4.2f, world.NowSec, world.NowSec + 5f, id: 47531u + (uint)i, dangerWeight: 1.3f);
                    }
                    sink.SubmitHazard(in spec);
                }
            }
        }
    }

    private sealed class CE204AppallingBehaviorModule : EncounterModule
    {
        public CE204AppallingBehaviorModule()
            : base(ArenaBoundsSpec.Circle(new Vector2(807f, -562f), 20f))
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            // Source: Dawntrail/Foray/CriticalEngagement/CE204AppallingBehavior.cs
            ActivatePersistentComponent(new RouletteComponent(this));
            ActivatePersistentComponent(new EsotericInstructionComponent(this));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 49794u, HazardShape.Circle, 8f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 49792u, HazardShape.Cone, 40f, 1.5707964f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 49797u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 50493u, HazardShape.Circle, 15f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 50491u, HazardShape.Cone, 50f, 0.8726646f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new CombatHintsComponent(this, [
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 50450u, StatusId = 0u, Severity = 3, HintCode = "raidwide" },
            ]));
        }

        private sealed class RouletteComponent : EncounterComponent
        {
            private const uint VisualId = 49787u;
            private const uint CircleId = 49788u;
            private const uint InnerId = 49789u;
            private const uint OuterId = 49790u;
            private const uint RingOuterOid = 0x1EC02Bu;
            private const uint RingInnerOid = 0x1EC02Cu;

            private bool _hasCircle;
            private float _circleAct;
            private bool _hasOuter;
            private float _outerRot;
            private float _outerAct;
            private bool _hasInner;
            private float _innerRot;
            private float _innerAct;

            public RouletteComponent(EncounterModule module) : base(module) { }

            public override void Reset()
            {
                _hasCircle = false;
                _hasOuter = false;
                _hasInner = false;
            }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(VisualId);
                sink.RegisterOwnedActionId(CircleId);
                sink.RegisterOwnedActionId(InnerId);
                sink.RegisterOwnedActionId(OuterId);
            }

            public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == VisualId)
                {
                    _hasCircle = true;
                    _circleAct = nowSec + 18.3f;
                }
            }

            public override void OnActorEAnim(in EncounterActor actor, ushort param1, ushort param2, float nowSec)
            {
                if (actor.DataId is not (RingOuterOid or RingInnerOid))
                    return;
                var state = ((uint)param1 << 16) | param2;
                if (state is not (0x00040010u or 0x00040020u))
                    return;
                var isCw = state == 0x00040020u;
                var sign = isCw ? -1f : 1f;
                if (actor.DataId == RingOuterOid)
                {
                    _hasOuter = true;
                    _outerRot = MechanicsMath.NormalizeSignedAngle(actor.FacingRad + sign * (3f * MathF.PI / 8f) + MathF.PI / 8f);
                    _outerAct = nowSec + 10f;
                }
                else
                {
                    _hasInner = true;
                    _innerRot = MechanicsMath.NormalizeSignedAngle(actor.FacingRad + sign * (2f * MathF.PI / 3f) - MathF.PI / 3f);
                    _innerAct = nowSec + 10f;
                }
            }

            public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == CircleId)
                {
                    _hasCircle = false;
                    _hasOuter = false;
                    _hasInner = false;
                }
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                var center = Module.CurrentBounds.CenterXZ;
                if (_hasCircle)
                {
                    var spec = HazardSpec.Circle(center, 5f, world.NowSec, _circleAct, id: CircleId, actionId: CircleId);
                    sink.SubmitHazard(in spec);
                }
                if (_hasOuter)
                {
                    var s1 = DonutSectorHazard(center, _outerRot, 12f, 20f, 1.1780972f, world.NowSec, _outerAct, id: OuterId, actionId: OuterId);
                    var s2 = s1 with { Id = OuterId + 100u, FacingRad = MechanicsMath.NormalizeSignedAngle(_outerRot + MathF.PI) };
                    sink.SubmitHazard(in s1);
                    sink.SubmitHazard(in s2);
                }
                if (_hasInner)
                {
                    var s1 = DonutSectorHazard(center, _innerRot, 5f, 12f, 1.0471976f, world.NowSec, _innerAct, id: InnerId, actionId: InnerId);
                    var s2 = s1 with { Id = InnerId + 100u, FacingRad = MechanicsMath.NormalizeSignedAngle(_innerRot + MathF.PI) };
                    sink.SubmitHazard(in s1);
                    sink.SubmitHazard(in s2);
                }
            }
        }

        private sealed class EsotericInstructionComponent : EncounterComponent
        {
            private const uint KeeperOid = 0x4D90u;
            private const uint KeeperVfxOid = 0x1EC02Au;
            private const uint InstId = 49773u;
            private const uint InstSwapId = 49774u;
            private const uint ReverseId = 49775u;
            private const uint SwapTetherId = 207u;
            private const uint BadBreathId = 49777u;
            private const uint PlaincrackerId = 49779u;
            private const int MaxKeepers = 8;

            private struct KeeperAoe
            {
                public ulong ActorId;
                public Vector2 OriginXZ;
                public float FacingRad;
                public bool IsCone;
                public float ActivationSec;
            }

            private readonly ulong[] _keeperIds = new ulong[MaxKeepers];
            private readonly Vector2[] _keeperPos = new Vector2[MaxKeepers];
            private int _keeperCount;
            private readonly KeeperAoe[] _aoes = new KeeperAoe[MaxKeepers];
            private int _aoeCount;
            private bool _swap;
            private bool _reversed;

            public EsotericInstructionComponent(EncounterModule module) : base(module) { }

            public override void Reset()
            {
                _keeperCount = 0;
                _aoeCount = 0;
                _swap = false;
                _reversed = false;
            }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(BadBreathId);
                sink.RegisterOwnedActionId(PlaincrackerId);
                sink.RegisterOwnedTetherId(SwapTetherId);
            }

            public override void Update(in EncounterWorldView world)
            {
                _keeperCount = 0;
                for (var i = 0; i < world.Actors.Length && _keeperCount < MaxKeepers; i++)
                {
                    ref readonly var a = ref world.Actors[i];
                    if (a.DataId != KeeperOid)
                        continue;
                    _keeperIds[_keeperCount] = a.EntityId;
                    _keeperPos[_keeperCount] = a.PosXZ;
                    _keeperCount++;
                }
            }

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == InstSwapId)
                {
                    _swap = true;
                    _reversed = false;
                }
                else if (cast.ActionId == ReverseId)
                {
                    _reversed = true;
                }
            }

            public override void OnActorEAnim(in EncounterActor actor, ushort param1, ushort param2, float nowSec)
            {
                if (actor.DataId != KeeperVfxOid || _aoeCount >= MaxKeepers)
                    return;
                var state = ((uint)param1 << 16) | param2;
                if (state is not (0x00010002u or 0x00100020u))
                    return;
                for (var i = 0; i < _keeperCount; i++)
                {
                    if (Vector2.DistanceSquared(_keeperPos[i], actor.PosXZ) <= 0.01f)
                    {
                        _aoes[_aoeCount++] = new KeeperAoe
                        {
                            ActorId = _keeperIds[i],
                            OriginXZ = actor.PosXZ,
                            FacingRad = actor.FacingRad,
                            IsCone = state == 0x00010002u
                        };
                        return;
                    }
                }
            }

            public override void OnTethered(in EncounterActor source, in ActorTetherEvent tether, float nowSec)
            {
                if (tether.TetherId != SwapTetherId)
                    return;
                var sIdx = -1;
                var tIdx = -1;
                for (var i = 0; i < _aoeCount; i++)
                {
                    if (_aoes[i].ActorId == source.EntityId) sIdx = i;
                    else if (_aoes[i].ActorId == tether.TargetEntityId) tIdx = i;
                }
                if (sIdx < 0 || tIdx < 0)
                    return;
                var tmpOrigin = _aoes[sIdx].OriginXZ;
                var tmpRot = _aoes[sIdx].FacingRad;
                _aoes[sIdx].OriginXZ = _aoes[tIdx].OriginXZ;
                _aoes[sIdx].FacingRad = _aoes[tIdx].FacingRad;
                _aoes[tIdx].OriginXZ = tmpOrigin;
                _aoes[tIdx].FacingRad = tmpRot;
            }

            public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId is not (InstId or InstSwapId))
                    return;
                var baseDelay = cast.ActionId == InstSwapId ? 12.6f : 6f;
                for (var i = 0; i < _aoeCount; i++)
                    _aoes[i].ActivationSec = nowSec + baseDelay + i * 4.5f;
            }

            public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (_aoeCount != 0 && cast.ActionId is BadBreathId or PlaincrackerId)
                {
                    var last = _aoeCount - 1;
                    for (var i = 0; i < last; i++)
                        _aoes[i] = _aoes[i + 1];
                    _aoeCount = last;
                }
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (_aoeCount == 0)
                    return;
                if (!_swap || _reversed)
                {
                    var max = _aoeCount > 2 ? 2 : _aoeCount;
                    for (var i = 0; i < max; i++)
                    {
                        ref readonly var a = ref _aoes[i];
                        var act = a.ActivationSec > 0f ? a.ActivationSec : world.NowSec + 6f;
                        var w = i == 0 ? 1.2f : 0.7f;
                        var spec = a.IsCone
                            ? HazardSpec.Cone(a.OriginXZ, a.FacingRad, 50f, 0.8726646f, world.NowSec, act, id: BadBreathId + (uint)i, dangerWeight: w, actionId: BadBreathId)
                            : HazardSpec.Circle(a.OriginXZ, 30f, world.NowSec, act, id: PlaincrackerId + (uint)i, dangerWeight: w, actionId: PlaincrackerId);
                        sink.SubmitHazard(in spec);
                    }
                }
                else
                {
                    sink.SubmitGoal(new GoalHintSpec
                    {
                        Kind = GoalHintKind.PointAnchor,
                        TargetXZ = Module.CurrentBounds.CenterXZ,
                        RadiusYalms = 5f,
                        Weight = 5f,
                        StartSec = world.NowSec,
                        EndSec = world.NowSec + 1f
                    });
                }
            }
        }
    }

    private sealed class CE214TinyTerrorModule : EncounterModule
    {
        public CE214TinyTerrorModule()
            : base(ArenaBoundsSpec.Circle(new Vector2(152f, 716f), 20f))
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            // Source: Dawntrail/Foray/CriticalEngagement/CE214TinyTerror.cs
            var dualcast = new DiminutiveDualcastComponent(this);
            ActivatePersistentComponent(dualcast);
            ActivatePersistentComponent(new TinyQuakeComponent(this));
            ActivatePersistentComponent(new CometComponent(this));
            ActivatePersistentComponent(new FlareHolyMergeComponent(this));
            ActivatePersistentComponent(new SphereGrowableComponent(this, dualcast));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 48321u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new CombatHintsComponent(this, [
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 48329u, StatusId = 0u, Severity = 3, HintCode = "raidwide" },
            ]));
        }

        private sealed class TinyQuakeComponent : EncounterComponent
        {
            private const uint InnerId = 48323u;
            private const uint MiddleId = 48324u;
            private const uint OuterId = 48325u;
            private readonly TimedHazard[] _aoes = new TimedHazard[8];
            private int _count;

            public TinyQuakeComponent(EncounterModule module) : base(module) { }

            public override void Reset() => _count = 0;

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(InnerId);
                sink.RegisterOwnedActionId(MiddleId);
                sink.RegisterOwnedActionId(OuterId);
            }

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId is not (InnerId or MiddleId or OuterId) || _count >= _aoes.Length)
                    return;
                var inner = cast.ActionId == InnerId ? 0f : cast.ActionId == MiddleId ? 10f : 20f;
                var outer = cast.ActionId == InnerId ? 10f : cast.ActionId == MiddleId ? 20f : 30f;
                _aoes[_count++] = new TimedHazard
                {
                    OwnerId = caster.EntityId,
                    OriginXZ = cast.HasLocation ? cast.LocationXZ : caster.PosXZ,
                    Param1 = inner,
                    Param2 = outer,
                    ActivationSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 4f,
                    Id = cast.ActionId
                };
                SortByActivation(_aoes, _count);
            }

            public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (_count != 0 && cast.ActionId is InnerId or MiddleId or OuterId)
                    RemoveFirst(_aoes, ref _count);
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                var max = _count > 2 ? 2 : _count;
                for (var i = 0; i < max; i++)
                {
                    ref readonly var a = ref _aoes[i];
                    var w = i == 0 ? 1.2f : 0.4f;
                    var spec = a.Param1 <= 0.01f
                        ? HazardSpec.Circle(a.OriginXZ, a.Param2, world.NowSec, a.ActivationSec, id: a.Id, dangerWeight: w, actionId: a.Id)
                        : HazardSpec.Donut(a.OriginXZ, a.Param1, a.Param2, world.NowSec, a.ActivationSec, id: a.Id, dangerWeight: w, actionId: a.Id);
                    sink.SubmitHazard(in spec);
                }
            }
        }

        private sealed class DiminutiveDualcastComponent : EncounterComponent
        {
            private const uint BlizzardId = 48319u;
            private const uint FireId = 48318u;
            private readonly TimedHazard[] _aoes = new TimedHazard[12];
            private int _count;
            public bool MiddleActive;

            public DiminutiveDualcastComponent(EncounterModule module) : base(module) { }

            public override void Reset()
            {
                _count = 0;
                MiddleActive = false;
            }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(BlizzardId);
                sink.RegisterOwnedActionId(FireId);
            }

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId is not (BlizzardId or FireId) || _count >= _aoes.Length)
                    return;
                var isFire = cast.ActionId == FireId;
                _aoes[_count++] = new TimedHazard
                {
                    OriginXZ = cast.HasLocation ? cast.LocationXZ : caster.PosXZ,
                    FacingRad = cast.RotationRad,
                    Param1 = isFire ? 1f : 0f,
                    ActivationSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 6f,
                    Id = cast.ActionId ^ ((uint)(_count + 1) * 2654435761u)
                };
                if (isFire)
                    MiddleActive = true;
            }

            public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId is not (BlizzardId or FireId))
                    return;
                if (_count > 0)
                    RemoveFirst(_aoes, ref _count);
                if (cast.ActionId == FireId)
                    MiddleActive = false;
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                var max = _count > 4 ? 4 : _count;
                if (max == 0)
                    return;
                var deadline = _aoes[0].ActivationSec + 1f;
                for (var i = 0; i < max; i++)
                {
                    ref readonly var a = ref _aoes[i];
                    var w = a.ActivationSec <= deadline ? 1.2f : 0.6f;
                    var spec = a.Param1 > 0.5f
                        ? HazardSpec.Circle(a.OriginXZ, 14f, world.NowSec, a.ActivationSec, id: a.Id, dangerWeight: w, actionId: FireId)
                        : HazardSpec.Cone(a.OriginXZ, a.FacingRad, 40f, 0.5235988f, world.NowSec, a.ActivationSec, id: a.Id, dangerWeight: w, actionId: BlizzardId);
                    sink.SubmitHazard(in spec);
                }
            }
        }

        private sealed class CometComponent : EncounterComponent
        {
            private const uint SmallSphereOid = 0x4C74u;
            private const uint ApprenticeOid = 0x4C6Eu;
            private readonly ulong[] _spheres = new ulong[8];
            private readonly Vector2[] _spherePos = new Vector2[8];
            private readonly int[] _mages = new int[8];
            private int _count;

            public CometComponent(EncounterModule module) : base(module) { }

            public override void Reset() => _count = 0;

            public override void OnActorCreated(in EncounterActor actor, float nowSec)
            {
                if (actor.DataId == SmallSphereOid && _count < _spheres.Length)
                {
                    _spheres[_count] = actor.EntityId;
                    _spherePos[_count] = actor.PosXZ;
                    _mages[_count] = 0;
                    _count++;
                }
            }

            public override void OnActorDeath(in EncounterActor actor, float nowSec)
            {
                if (actor.DataId != SmallSphereOid)
                    return;
                for (var i = _count - 1; i >= 0; i--)
                {
                    if (_spheres[i] == actor.EntityId)
                    {
                        var last = _count - 1;
                        _spheres[i] = _spheres[last];
                        _spherePos[i] = _spherePos[last];
                        _mages[i] = _mages[last];
                        _count = last;
                    }
                }
            }

            public override void Update(in EncounterWorldView world)
            {
                if (_count == 0)
                    return;
                for (var s = 0; s < _count; s++)
                {
                    if (world.TryFindActor(_spheres[s], out var sp))
                        _spherePos[s] = sp.PosXZ;
                }
                for (var i = 0; i < world.Actors.Length; i++)
                {
                    ref readonly var a = ref world.Actors[i];
                    if (a.DataId != ApprenticeOid)
                        continue;
                    for (var s = 0; s < _count; s++)
                    {
                        if (Vector2.DistanceSquared(a.PosXZ, _spherePos[s]) <= 16f)
                        {
                            _mages[s]++;
                            break;
                        }
                    }
                }
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (_count == 0)
                    return;
                var best = 0;
                for (var i = 1; i < _count; i++)
                {
                    if (_mages[i] > _mages[best])
                        best = i;
                }
                sink.SubmitPriorityTarget(new PriorityTargetSpec
                {
                    EntityId = _spheres[best],
                    DataId = SmallSphereOid,
                    Kind = PriorityTargetKind.FocusAdd,
                    Priority = 20,
                    ReasonCode = "comet_most_mages"
                });
            }
        }

        private sealed class FlareHolyMergeComponent : EncounterComponent
        {
            private const uint MergeTetherId = 415u;
            private const uint FlareSphereOid = 0x4C70u;
            private const uint TinyFlareId = 48313u;
            private const uint TinyHolyId = 48312u;

            private struct MergeItem
            {
                public Vector2 Origin;
                public float Distance;
                public bool IsFlare;
                public float ActivationSec;
            }

            private readonly MergeItem[] _items = new MergeItem[8];
            private int _count;

            public FlareHolyMergeComponent(EncounterModule module) : base(module) { }

            public override void Reset() => _count = 0;

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(TinyFlareId);
                sink.RegisterOwnedActionId(TinyHolyId);
                sink.RegisterOwnedTetherId(MergeTetherId);
            }

            public override void OnTethered(in EncounterActor source, in ActorTetherEvent tether, float nowSec)
            {
                if (tether.TetherId != MergeTetherId || _count >= _items.Length)
                    return;
                _pendingSources[_count] = source.EntityId;
                _pendingTargets[_count] = tether.TargetEntityId;
                _pendingIsFlare[_count] = source.DataId == FlareSphereOid;
                _pendingNeedResolve[_count] = true;
                _count++;
            }

            private readonly ulong[] _pendingSources = new ulong[8];
            private readonly ulong[] _pendingTargets = new ulong[8];
            private readonly bool[] _pendingIsFlare = new bool[8];
            private readonly bool[] _pendingNeedResolve = new bool[8];

            public override void Update(in EncounterWorldView world)
            {
                var resolvedAll = _count >= 4;
                var anyNew = false;
                for (var i = 0; i < _count; i++)
                {
                    if (!_pendingNeedResolve[i])
                        continue;
                    if (!world.TryFindActor(_pendingSources[i], out var src) || !world.TryFindActor(_pendingTargets[i], out var dst))
                    {
                        resolvedAll = false;
                        continue;
                    }
                    _items[i] = new MergeItem
                    {
                        Origin = (src.PosXZ + dst.PosXZ) * 0.5f,
                        Distance = Vector2.Distance(src.PosXZ, dst.PosXZ),
                        IsFlare = _pendingIsFlare[i]
                    };
                    _pendingNeedResolve[i] = false;
                    anyNew = true;
                }
                if (anyNew && resolvedAll)
                {
                    for (var i = 1; i < _count; i++)
                    {
                        var key = _items[i];
                        var j = i - 1;
                        while (j >= 0 && _items[j].Distance > key.Distance)
                        {
                            _items[j + 1] = _items[j];
                            j--;
                        }
                        _items[j + 1] = key;
                    }
                    var start = world.NowSec + 9.1f;
                    for (var i = 0; i < _count; i++)
                        _items[i].ActivationSec = start + 3f * i;
                }
            }

            public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (_count != 0 && cast.ActionId is TinyFlareId or TinyHolyId)
                {
                    var last = _count - 1;
                    for (var i = 0; i < last; i++)
                    {
                        _items[i] = _items[i + 1];
                        _pendingSources[i] = _pendingSources[i + 1];
                        _pendingTargets[i] = _pendingTargets[i + 1];
                        _pendingIsFlare[i] = _pendingIsFlare[i + 1];
                        _pendingNeedResolve[i] = _pendingNeedResolve[i + 1];
                    }
                    _count = last;
                }
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                var max = _count > 2 ? 2 : _count;
                var kbSent = false;
                for (var i = 0; i < max; i++)
                {
                    if (_pendingNeedResolve[i])
                        continue;
                    ref readonly var item = ref _items[i];
                    var act = item.ActivationSec > 0f ? item.ActivationSec : world.NowSec + 9f;
                    if (item.IsFlare)
                    {
                        var spec = HazardSpec.Circle(item.Origin, 18f, world.NowSec, act, id: TinyFlareId + (uint)i, actionId: TinyFlareId);
                        sink.SubmitHazard(in spec);
                    }
                    else if (!kbSent && !world.HasKnockbackImmunity(world.Player.EntityId, MathF.Max(0f, act - world.NowSec)))
                    {
                        sink.SubmitKinematicsOverride(new KinematicsSpec
                        {
                            Kind = KinematicsKind.Knockback,
                            OriginXZ = item.Origin,
                            DistanceYalms = 15f,
                            IsRadial = true,
                            ImmuneCanNegate = true,
                            StartSec = world.NowSec,
                            EndSec = act,
                            TargetPartyMask = PartyBitMask.All8
                        });
                        kbSent = true;
                    }
                }
            }
        }

        private sealed class SphereGrowableComponent : EncounterComponent
        {
            private const uint ApprenticeOid = 0x4C6Eu;
            private const uint FlareGrowOid = 0x4C6Fu;
            private const uint HolyGrowOid = 0x4C71u;
            private const uint TinyFlare1 = 48311u;
            private const uint TinyHoly1 = 48312u;

            private readonly DiminutiveDualcastComponent _dualcast;
            private readonly Vector2[] _magePos = new Vector2[4];
            private readonly float[] _mageAngle = new float[4];
            private int _mageCount;

            private ulong _orbId;
            private uint _orbOid;
            private Vector2 _startPos;
            private int _startIndex = -1;
            private int _direction;
            private float _activation;

            public SphereGrowableComponent(EncounterModule module, DiminutiveDualcastComponent dualcast) : base(module)
            {
                _dualcast = dualcast;
            }

            public override void Reset()
            {
                _mageCount = 0;
                _orbId = 0UL;
                _orbOid = 0u;
                _startIndex = -1;
                _direction = 0;
                _activation = 0f;
            }

            public override void OnActorCreated(in EncounterActor actor, float nowSec)
            {
                if (actor.DataId == ApprenticeOid && _mageCount < 4)
                {
                    var center = Module.CurrentBounds.CenterXZ;
                    var ang = MechanicsMath.FacingFromDirection(actor.PosXZ - center);
                    if (MathF.Abs(MechanicsMath.AngleDelta(ang, MathF.PI)) < 0.01f)
                        ang = MathF.PI;
                    _magePos[_mageCount] = actor.PosXZ;
                    _mageAngle[_mageCount] = ang;
                    _mageCount++;
                    if (_mageCount == 4)
                    {
                        for (var i = 1; i < 4; i++)
                        {
                            var ka = _mageAngle[i];
                            var kp = _magePos[i];
                            var j = i - 1;
                            while (j >= 0 && _mageAngle[j] < ka)
                            {
                                _mageAngle[j + 1] = _mageAngle[j];
                                _magePos[j + 1] = _magePos[j];
                                j--;
                            }
                            _mageAngle[j + 1] = ka;
                            _magePos[j + 1] = kp;
                        }
                    }
                }
                else if (actor.DataId is FlareGrowOid or HolyGrowOid)
                {
                    _orbId = actor.EntityId;
                    _orbOid = actor.DataId;
                    _startPos = actor.PosXZ;
                    _startIndex = -1;
                    _direction = 0;
                    _activation = nowSec + 15.6f;
                }
            }

            public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId is TinyFlare1 or TinyHoly1)
                {
                    _orbId = 0UL;
                    _startIndex = -1;
                    _direction = 0;
                    _activation = 0f;
                }
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (_mageCount < 4 || _orbId == 0UL || !world.TryFindActor(_orbId, out var orb))
                    return;
                if (_startIndex < 0)
                {
                    for (var i = 0; i < 4; i++)
                    {
                        if (Vector2.DistanceSquared(_magePos[i], orb.PosXZ) <= 0.25f)
                        {
                            _startIndex = i;
                            _startPos = orb.PosXZ;
                            break;
                        }
                    }
                    if (_startIndex < 0)
                        return;
                }
                if (_direction == 0)
                {
                    var moved = orb.PosXZ - _startPos;
                    if (moved.LengthSquared() < 9f)
                        return;
                    var bestIdx = -1;
                    var bestDot = float.MinValue;
                    for (var i = 0; i < 4; i++)
                    {
                        if (i == _startIndex)
                            continue;
                        var dir = MechanicsMath.NormalizeOrDefault(_magePos[i] - _startPos, Vector2.Zero);
                        var d = Vector2.Dot(dir, moved);
                        if (d > bestDot)
                        {
                            bestDot = d;
                            bestIdx = i;
                        }
                    }
                    if (bestIdx < 0)
                        return;
                    _direction = (bestIdx - _startIndex + 4) % 4 == 1 ? 1 : -1;
                }

                var targetPos = _magePos[(_startIndex + 4 - _direction) % 4];
                if (_orbOid == FlareGrowOid)
                {
                    var spec = HazardSpec.Circle(targetPos, 18f, world.NowSec, _activation, id: TinyFlare1, actionId: TinyFlare1);
                    sink.SubmitHazard(in spec);
                }
                else if (!_dualcast.MiddleActive && !world.HasKnockbackImmunity(world.Player.EntityId, MathF.Max(0f, _activation - world.NowSec)))
                {
                    sink.SubmitKinematicsOverride(new KinematicsSpec
                    {
                        Kind = KinematicsKind.Knockback,
                        OriginXZ = targetPos,
                        DistanceYalms = 15f,
                        IsRadial = true,
                        ImmuneCanNegate = true,
                        StartSec = world.NowSec,
                        EndSec = _activation,
                        TargetPartyMask = PartyBitMask.All8
                    });
                }
            }
        }
    }

    private sealed class CE211LostontheWindModule : EncounterModule
    {
        public CE211LostontheWindModule()
            : base(ArenaBoundsSpec.Circle(new Vector2(-150f, -860f), 24f))
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            // Source: Dawntrail/Foray/CriticalEngagement/CE211LostontheWind.cs
            var buffet = new BuffetComponent(this);
            ActivatePersistentComponent(new BitingWindComponent(this));
            ActivatePersistentComponent(buffet);
            ActivatePersistentComponent(new TendronRipperComponent(this, buffet));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 47445u, HazardShape.Cone, 60f, 0.5235988f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 47448u, HazardShape.Circle, 15f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 47443u, HazardShape.Circle, 13f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 47449u, HazardShape.Donut, 60f, 5f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 47441u, HazardShape.Cone, 60f, 1.5707964f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new DelayedRaidwideComponent(this, 47436u, 48120u, 0.9f));
        }

        private sealed class BitingWindComponent : EncounterComponent
        {
            private const uint WindOid = 0x4BE2u;
            private readonly ulong[] _windIds = new ulong[8];
            private int _windCount;

            public BitingWindComponent(EncounterModule module) : base(module) { }

            public override void Reset() => _windCount = 0;

            public override void Update(in EncounterWorldView world)
            {
                _windCount = 0;
                for (var i = 0; i < world.Actors.Length && _windCount < _windIds.Length; i++)
                {
                    ref readonly var a = ref world.Actors[i];
                    if (a.DataId == WindOid && !a.IsDead)
                        _windIds[_windCount++] = a.EntityId;
                }
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                var center = Module.CurrentBounds.CenterXZ;
                for (var i = 0; i < _windCount; i++)
                {
                    if (!world.TryFindActor(_windIds[i], out var wind))
                        continue;
                    var dir = wind.PosXZ - center;
                    var fwd = MechanicsMath.DirectionFromFacing(wind.FacingRad);
                    var orthoR = new Vector2(-fwd.Y, fwd.X);
                    var ccw = Vector2.Dot(orthoR, dir) < 0f;
                    var mult = ccw ? -1f : 1f;
                    var near = ArcCapsuleHazard(center, wind.PosXZ, 4f, mult * 0.2617994f, world.NowSec, world.NowSec + 1.1f, id: 47437u + (uint)i * 4u, dangerWeight: 1.5f);
                    var soon = ArcCapsuleHazard(center, wind.PosXZ, 4f, mult * 0.4363323f, world.NowSec, world.NowSec + 3f, id: 47437u + (uint)i * 4u + 1u, dangerWeight: 1.0f);
                    var far = ArcCapsuleHazard(center, wind.PosXZ, 4f, mult * 0.6108652f, world.NowSec, world.NowSec + 10f, id: 47437u + (uint)i * 4u + 2u, dangerWeight: 0.6f);
                    var obstacle = HazardSpec.Circle(wind.PosXZ, 5f, world.NowSec, world.NowSec + 5f, id: 47437u + (uint)i * 4u + 3u, dangerWeight: 2.5f);
                    sink.SubmitHazard(in near);
                    sink.SubmitHazard(in soon);
                    sink.SubmitHazard(in far);
                    sink.SubmitHazard(in obstacle);
                }
            }
        }

        private sealed class BuffetComponent : EncounterComponent
        {
            private const uint BuffetWindOid = 0x1EBFA9u;
            private const uint BuffetId = 47440u;
            private bool _hasKb;
            private Vector2 _origin;
            private float _dirRad;
            private float _act;
            private int _numCasts;
            public bool Active;

            public BuffetComponent(EncounterModule module) : base(module) { }

            public override void Reset()
            {
                _hasKb = false;
                _numCasts = 0;
                Active = false;
            }

            public override void RegisterOwnedIds(IMechanicSink sink) => sink.RegisterOwnedActionId(BuffetId);

            public override void OnActorEAnim(in EncounterActor actor, ushort param1, ushort param2, float nowSec)
            {
                if (actor.DataId != BuffetWindOid)
                    return;
                var state = ((uint)param1 << 16) | param2;
                if (state == 0x00010002u)
                {
                    var delay = _numCasts == 0 ? 11.7f : _numCasts == 3 ? 12.7f : 14.7f;
                    _hasKb = true;
                    _origin = actor.PosXZ;
                    _dirRad = actor.FacingRad;
                    _act = nowSec + delay;
                }
                else if (state == 0x00100020u)
                {
                    Active = true;
                }
            }

            public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == BuffetId)
                {
                    _hasKb = false;
                    _numCasts++;
                    Active = false;
                }
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (!_hasKb || world.HasKnockbackImmunity(world.Player.EntityId, MathF.Max(0f, _act - world.NowSec)))
                    return;
                sink.SubmitKinematicsOverride(new KinematicsSpec
                {
                    Kind = KinematicsKind.Knockback,
                    OriginXZ = _origin,
                    DirectionRad = _dirRad,
                    DistanceYalms = 24f,
                    IsRadial = false,
                    ImmuneCanNegate = true,
                    StartSec = world.NowSec,
                    EndSec = _act,
                    TargetPartyMask = PartyBitMask.All8
                });
            }
        }

        private sealed class TendronRipperComponent : EncounterComponent
        {
            private const uint WindIconId = 506u;
            private const uint RipperId = 47439u;
            private readonly BuffetComponent _buffet;
            private readonly TimedHazard[] _aoes = new TimedHazard[2];
            private int _count;

            public TendronRipperComponent(EncounterModule module, BuffetComponent buffet) : base(module)
            {
                _buffet = buffet;
            }

            public override void Reset() => _count = 0;

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(RipperId);
                sink.RegisterOwnedHeadmarkerId(WindIconId);
            }

            public override void OnEventIcon(in EncounterActor actor, uint iconId, ulong targetEntityId, float nowSec)
            {
                if (iconId != WindIconId)
                    return;
                var center = Module.CurrentBounds.CenterXZ;
                var off = actor.PosXZ - center;
                var fwd = MechanicsMath.DirectionFromFacing(actor.FacingRad);
                var ccw = off.X * fwd.Y - off.Y * fwd.X > 0f;
                var deg = off.LengthSquared() > 256f ? 40f : 35f;
                var rad = (ccw ? deg : -deg) * 0.017453292f;
                var predicted = RotateAround(center, actor.PosXZ, rad);
                var act = nowSec + 5.1f;
                _aoes[0] = new TimedHazard { OriginXZ = predicted, FacingRad = -MathF.PI, Param1 = 4.2f, ActivationSec = act, Id = RipperId };
                _aoes[1] = new TimedHazard { OriginXZ = predicted, FacingRad = -2.3561945f, Param1 = 4.2f, ActivationSec = act, Id = RipperId + 1u };
                _count = 2;
            }

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId != RipperId)
                    return;
                for (var i = 0; i < _count; i++)
                {
                    if (MathF.Abs(MechanicsMath.AngleDelta(_aoes[i].FacingRad, cast.RotationRad)) <= 0.02f)
                    {
                        _aoes[i].OriginXZ = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
                        _aoes[i].FacingRad = cast.RotationRad;
                        _aoes[i].Param1 = 4f;
                        break;
                    }
                }
            }

            public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == RipperId)
                    _count = 0;
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (_buffet.Active)
                    return;
                for (var i = 0; i < _count; i++)
                {
                    ref readonly var a = ref _aoes[i];
                    var spec = HazardSpec.Cross(a.OriginXZ, a.FacingRad, 60f, a.Param1, world.NowSec, a.ActivationSec, id: a.Id, actionId: RipperId);
                    sink.SubmitHazard(in spec);
                }
            }
        }
    }

    private sealed class CE203AheadoftheCompetitionModule : EncounterModule
    {
        public CE203AheadoftheCompetitionModule()
            : base(ArenaBoundsSpec.Circle(new Vector2(-82f, 485f), 19.5f))
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents()
        {
            SetArenaModifier(11, 21, ArenaModifierOp.ReplaceOuter, DefaultBounds);
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            // Source: Dawntrail/Foray/CriticalEngagement/CE203AheadoftheCompetition.cs
            ActivatePersistentComponent(new DissipateComponent(this));
            ActivatePersistentComponent(new ShockComponent(this));
            ActivatePersistentComponent(new ManyHeadedBreathComponent(this));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 47192u, HazardShape.Cone, 40f, 0.1745329f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, dangerWeight: 1.3f));
            ActivatePersistentComponent(new Gaze(this, 47191u, invertLookAt: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 47190u, HazardShape.Rect, 70f, 2f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, dangerWeight: 1.3f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 47188u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 47185u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 47187u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 47189u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 47186u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 47201u, HazardShape.Circle, 8f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 47199u, HazardShape.Circle, 8f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 47202u, HazardShape.Circle, 8f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 47203u, HazardShape.Circle, 8f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 47200u, HazardShape.Circle, 8f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new CombatHintsComponent(this, [
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 47209u, StatusId = 0u, Severity = 3, HintCode = "raidwide" },
            ]));
        }

        private sealed class DissipateComponent : EncounterComponent
        {
            private const uint PoisonOrbOid = 2015175u;
            private readonly Vector2[] _positions = new Vector2[16];
            private int _count;
            private bool _active;

            public DissipateComponent(EncounterModule module) : base(module) { }

            public override void Reset()
            {
                _count = 0;
                _active = false;
            }

            public override void OnActorEAnim(in EncounterActor actor, ushort param1, ushort param2, float nowSec)
            {
                if (actor.DataId == PoisonOrbOid)
                    _active = true;
            }

            public override void OnActorDestroyed(in EncounterActor actor, float nowSec)
            {
                if (actor.DataId == PoisonOrbOid)
                    _active = false;
            }

            public override void Update(in EncounterWorldView world)
            {
                _count = 0;
                for (var i = 0; i < world.Actors.Length && _count < _positions.Length; i++)
                {
                    ref readonly var a = ref world.Actors[i];
                    if (a.DataId == PoisonOrbOid && a.EventState != 7)
                        _positions[_count++] = a.PosXZ;
                }
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                var w = _active ? 2f : 1f;
                for (var i = 0; i < _count; i++)
                {
                    var spec = HazardSpec.Circle(_positions[i], 8.5f, world.NowSec, world.NowSec + 10f, id: PoisonOrbOid + (uint)i, dangerWeight: w);
                    sink.SubmitHazard(in spec);
                }
            }
        }

        private sealed class ShockComponent : EncounterComponent
        {
            private const uint ShockId = 47194u;
            private const uint MidId = 47195u;
            private const uint OutId = 47196u;
            private readonly TimedHazard[] _aoes = new TimedHazard[8];
            private int _count;

            public ShockComponent(EncounterModule module) : base(module) { }

            public override void Reset() => _count = 0;

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(ShockId);
                sink.RegisterOwnedActionId(MidId);
                sink.RegisterOwnedActionId(OutId);
            }

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId is not (ShockId or MidId or OutId) || _count >= _aoes.Length)
                    return;
                var inner = cast.ActionId == ShockId ? 0f : cast.ActionId == MidId ? 10f : 20f;
                var outer = cast.ActionId == ShockId ? 10f : cast.ActionId == MidId ? 20f : 30f;
                _aoes[_count++] = new TimedHazard
                {
                    OriginXZ = cast.HasLocation ? cast.LocationXZ : caster.PosXZ,
                    Param1 = inner,
                    Param2 = outer,
                    ActivationSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 4f,
                    Id = cast.ActionId
                };
                SortByActivation(_aoes, _count);
            }

            public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (_count != 0 && cast.ActionId is ShockId or MidId or OutId)
                    RemoveFirst(_aoes, ref _count);
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                var max = _count > 2 ? 2 : _count;
                for (var i = 0; i < max; i++)
                {
                    ref readonly var a = ref _aoes[i];
                    var w = i == 0 ? 1.2f : 0.4f;
                    var spec = a.Param1 <= 0.01f
                        ? HazardSpec.Circle(a.OriginXZ, a.Param2, world.NowSec, a.ActivationSec, id: a.Id, dangerWeight: w, actionId: a.Id)
                        : HazardSpec.Donut(a.OriginXZ, a.Param1, a.Param2, world.NowSec, a.ActivationSec, id: a.Id, dangerWeight: w, actionId: a.Id);
                    sink.SubmitHazard(in spec);
                }
            }
        }

        private sealed class ManyHeadedBreathComponent : EncounterComponent
        {
            private const uint VisualId = 47212u;
            private const uint FrontId = 50673u;
            private const uint RightId = 50674u;
            private const uint LeftId = 50675u;
            private readonly TimedHazard[] _aoes = new TimedHazard[6];
            private int _count;

            public ManyHeadedBreathComponent(EncounterModule module) : base(module) { }

            public override void Reset() => _count = 0;

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(VisualId);
                sink.RegisterOwnedActionId(FrontId);
                sink.RegisterOwnedActionId(RightId);
                sink.RegisterOwnedActionId(LeftId);
            }

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId != VisualId || _count >= _aoes.Length)
                    return;
                _aoes[_count++] = new TimedHazard
                {
                    OriginXZ = cast.HasLocation ? cast.LocationXZ : caster.PosXZ,
                    FacingRad = cast.RotationRad,
                    ActivationSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 1f,
                    Id = VisualId + (uint)_count
                };
            }

            public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (_count != 0 && cast.ActionId is FrontId or RightId or LeftId)
                    RemoveFirst(_aoes, ref _count);
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                var max = _count > 2 ? 2 : _count;
                for (var i = 0; i < max; i++)
                {
                    ref readonly var a = ref _aoes[i];
                    var spec = HazardSpec.Cone(a.OriginXZ, a.FacingRad, 30f, 1.0471976f, world.NowSec, a.ActivationSec, id: a.Id, dangerWeight: i == 0 ? 1.2f : 0.4f, actionId: VisualId);
                    sink.SubmitHazard(in spec);
                }
            }
        }
    }

    private sealed class CE202AcceptNoImitatorsModule : EncounterModule
    {
        public CE202AcceptNoImitatorsModule()
            : base(ArenaBoundsSpec.Circle(new Vector2(500f, -310f), 25f))
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            // Source: Dawntrail/Foray/CriticalEngagement/CE202AcceptNoImitators.cs
            ActivatePersistentComponent(new ShapeshiftingSupercellComponent(this));
            ActivatePersistentComponent(new ShapeshiftingSupercellRingsComponent(this));
            ActivatePersistentComponent(new HellishBreathComponent(this));
            ActivatePersistentComponent(new HellwardBoundComponent(this));
            ActivatePersistentComponent(new VoidzoneComponent(this, 17.5f, entityDataId: 2015388u, dropActionId: 0u));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 48366u, HazardShape.Cross, 60f, 8f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 48354u, HazardShape.Donut, 30f, 10f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 48343u, HazardShape.Rect, 20f, 5f, 0f, AoeOriginSource.SourceActor, isChargeRect: true, dangerWeight: 1.3f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 48345u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 48341u, HazardShape.Circle, 15f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new CombatHintsComponent(this, [
                new CombatHintRule { Kind = CombatHintKind.TankBuster, ActionId = 48337u, StatusId = 0u, Severity = 4, HintCode = "tankbuster" },
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 48335u, StatusId = 0u, Severity = 3, HintCode = "raidwide" },
            ]));
        }

        private sealed class ShapeshiftingSupercellComponent : EncounterComponent
        {
            private const uint TurnRightIcon = 546u;
            private const uint TurnLeftIcon = 547u;
            private const uint ConeStartId = 48357u;
            private const uint ConeStepId = 48359u;
            private const float Range = 60f;
            private const float HalfAngle = 0.7853982f;
            private const float StepSec = 2.5f;

            private readonly Vector2[] _pendingOrigins = new Vector2[3];
            private readonly float[] _pendingRots = new float[3];
            private readonly float[] _pendingActs = new float[3];
            private int _pendingCount;
            private float _increment;

            private struct Seq
            {
                public Vector2 Origin;
                public float Facing;
                public float Increment;
                public float NextAct;
                public int Remaining;
            }

            private readonly Seq[] _seqs = new Seq[3];
            private int _seqCount;

            public ShapeshiftingSupercellComponent(EncounterModule module) : base(module) { }

            public override void Reset()
            {
                _pendingCount = 0;
                _increment = 0f;
                _seqCount = 0;
            }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(ConeStartId);
                sink.RegisterOwnedActionId(ConeStepId);
                sink.RegisterOwnedHeadmarkerId(TurnRightIcon);
                sink.RegisterOwnedHeadmarkerId(TurnLeftIcon);
            }

            public override void OnEventIcon(in EncounterActor actor, uint iconId, ulong targetEntityId, float nowSec)
            {
                if (iconId == TurnLeftIcon)
                    _increment = 0.5235988f;
                else if (iconId == TurnRightIcon)
                    _increment = -0.5235988f;
                InitIfReady();
            }

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId != ConeStartId || _pendingCount >= 3)
                    return;
                _pendingOrigins[_pendingCount] = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
                _pendingRots[_pendingCount] = cast.RotationRad;
                _pendingActs[_pendingCount] = cast.EndSec > nowSec ? cast.EndSec : nowSec + 6f;
                _pendingCount++;
                InitIfReady();
            }

            public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (_seqCount == 0 || cast.ActionId is not (ConeStartId or ConeStepId))
                    return;
                for (var i = _seqCount - 1; i >= 0; i--)
                {
                    if (Vector2.DistanceSquared(_seqs[i].Origin, caster.PosXZ) <= 4f && MathF.Abs(MechanicsMath.AngleDelta(_seqs[i].Facing, cast.RotationRad)) <= 0.25f)
                    {
                        _seqs[i].Remaining--;
                        if (_seqs[i].Remaining <= 0)
                        {
                            var last = _seqCount - 1;
                            _seqs[i] = _seqs[last];
                            _seqCount = last;
                        }
                        else
                        {
                            _seqs[i].Facing = MechanicsMath.NormalizeSignedAngle(_seqs[i].Facing + _seqs[i].Increment);
                            _seqs[i].NextAct = nowSec + StepSec;
                        }
                        return;
                    }
                }
            }

            private void InitIfReady()
            {
                if (_pendingCount == 3 && MathF.Abs(_increment) > 0.01f)
                {
                    for (var i = 0; i < 3; i++)
                    {
                        _seqs[i] = new Seq
                        {
                            Origin = _pendingOrigins[i],
                            Facing = _pendingRots[i],
                            Increment = _increment,
                            NextAct = _pendingActs[i],
                            Remaining = 6
                        };
                    }
                    _seqCount = 3;
                    _pendingCount = 0;
                    _increment = 0f;
                }
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                for (var i = 0; i < _seqCount; i++)
                {
                    ref readonly var s = ref _seqs[i];
                    var angVel = s.Increment / StepSec;
                    var spec = HazardSpec.Cone(s.Origin, s.Facing, Range, HalfAngle, world.NowSec, s.NextAct, id: ConeStartId + (uint)i, isRotating: true, angularVelocityRadPerSec: angVel, motionRefSec: world.NowSec, actionId: ConeStartId);
                    sink.SubmitHazard(in spec);
                }
            }
        }

        private sealed class ShapeshiftingSupercellRingsComponent : EncounterComponent
        {
            private const uint Inner1 = 48360u;
            private const uint Inner2 = 50767u;
            private const uint MidId = 48361u;
            private const uint OutId = 48362u;
            private readonly TimedHazard[] _aoes = new TimedHazard[8];
            private int _count;

            public ShapeshiftingSupercellRingsComponent(EncounterModule module) : base(module) { }

            public override void Reset() => _count = 0;

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(Inner1);
                sink.RegisterOwnedActionId(Inner2);
                sink.RegisterOwnedActionId(MidId);
                sink.RegisterOwnedActionId(OutId);
            }

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId is not (Inner1 or Inner2 or MidId or OutId) || _count >= _aoes.Length)
                    return;
                var inner = cast.ActionId is Inner1 or Inner2 ? 0f : cast.ActionId == MidId ? 8f : 16f;
                var outer = cast.ActionId is Inner1 or Inner2 ? 8f : cast.ActionId == MidId ? 16f : 30f;
                _aoes[_count++] = new TimedHazard
                {
                    OriginXZ = cast.HasLocation ? cast.LocationXZ : caster.PosXZ,
                    Param1 = inner,
                    Param2 = outer,
                    ActivationSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 6f,
                    Id = cast.ActionId
                };
                SortByActivation(_aoes, _count);
            }

            public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (_count != 0 && cast.ActionId is Inner1 or Inner2 or MidId or OutId)
                    RemoveFirst(_aoes, ref _count);
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                var max = _count > 2 ? 2 : _count;
                for (var i = 0; i < max; i++)
                {
                    ref readonly var a = ref _aoes[i];
                    var w = i == 0 ? 1.2f : 0.4f;
                    var spec = a.Param1 <= 0.01f
                        ? HazardSpec.Circle(a.OriginXZ, a.Param2, world.NowSec, a.ActivationSec, id: a.Id, dangerWeight: w, actionId: a.Id)
                        : HazardSpec.Donut(a.OriginXZ, a.Param1, a.Param2, world.NowSec, a.ActivationSec, id: a.Id, dangerWeight: w, actionId: a.Id);
                    sink.SubmitHazard(in spec);
                }
            }
        }

        private sealed class HellishBreathComponent : EncounterComponent
        {
            private const uint Vis1 = 48347u;
            private const uint Vis2 = 48348u;
            private const uint Vis3 = 48349u;
            private const uint Hit1 = 48662u;
            private const uint Hit2 = 48663u;
            private const uint Hit3 = 50677u;
            private readonly TimedHazard[] _aoes = new TimedHazard[6];
            private int _count;

            public HellishBreathComponent(EncounterModule module) : base(module) { }

            public override void Reset() => _count = 0;

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(Vis1);
                sink.RegisterOwnedActionId(Vis2);
                sink.RegisterOwnedActionId(Vis3);
                sink.RegisterOwnedActionId(Hit1);
                sink.RegisterOwnedActionId(Hit2);
                sink.RegisterOwnedActionId(Hit3);
            }

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId is not (Vis1 or Vis2 or Vis3) || _count >= _aoes.Length)
                    return;
                _aoes[_count++] = new TimedHazard
                {
                    OriginXZ = cast.HasLocation ? cast.LocationXZ : caster.PosXZ,
                    FacingRad = cast.RotationRad,
                    ActivationSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 2f,
                    Id = cast.ActionId
                };
                SortByActivation(_aoes, _count);
            }

            public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (_count != 0 && cast.ActionId is Hit1 or Hit2 or Hit3)
                    RemoveFirst(_aoes, ref _count);
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                var max = _count > 2 ? 2 : _count;
                for (var i = 0; i < max; i++)
                {
                    ref readonly var a = ref _aoes[i];
                    var spec = HazardSpec.Cone(a.OriginXZ, a.FacingRad, 60f, 0.5235988f, world.NowSec, a.ActivationSec, id: a.Id, dangerWeight: i == 0 ? 1.2f : 0.4f, actionId: a.Id);
                    sink.SubmitHazard(in spec);
                }
            }
        }

        private sealed class HellwardBoundComponent : EncounterComponent
        {
            private const uint ArrowOid = 0x1EC09Bu;
            private const uint StartId = 48343u;
            private const uint NextId = 48344u;

            private readonly Vector2[] _arrowPos = new Vector2[4];
            private readonly float[] _arrowRot = new float[4];
            private readonly bool[] _used = new bool[4];
            private int _arrowCount;
            private bool _needBuild;

            private readonly TimedHazard[] _aoes = new TimedHazard[4];
            private int _aoeCount;

            public HellwardBoundComponent(EncounterModule module) : base(module) { }

            public override void Reset()
            {
                _arrowCount = 0;
                _needBuild = false;
                _aoeCount = 0;
            }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(StartId);
                sink.RegisterOwnedActionId(NextId);
            }

            public override void OnActorCreated(in EncounterActor actor, float nowSec)
            {
                if (actor.DataId != ArrowOid || _arrowCount >= 4)
                    return;
                _arrowPos[_arrowCount] = actor.PosXZ;
                _arrowRot[_arrowCount] = actor.FacingRad;
                _used[_arrowCount] = false;
                _arrowCount++;
                if (_arrowCount == 4)
                    _needBuild = true;
            }

            public override void Update(in EncounterWorldView world)
            {
                if (!_needBuild)
                    return;
                _needBuild = false;
                var bossPos = world.HasPrimaryBoss ? world.PrimaryBoss.PosXZ : Module.CurrentBounds.CenterXZ;
                Span<int> order = stackalloc int[4];
                for (var step = 0; step < 4; step++)
                {
                    var chosen = -1;
                    if (step == 0)
                    {
                        var bestDist = float.MaxValue;
                        for (var i = 0; i < 4; i++)
                        {
                            var d = Vector2.DistanceSquared(_arrowPos[i], bossPos);
                            if (d < bestDist)
                            {
                                bestDist = d;
                                chosen = i;
                            }
                        }
                    }
                    else
                    {
                        var prev = order[step - 1];
                        var fwd = MechanicsMath.DirectionFromFacing(_arrowRot[prev]);
                        var bestDot = float.MinValue;
                        for (var i = 0; i < 4; i++)
                        {
                            if (_used[i])
                                continue;
                            var dir = MechanicsMath.NormalizeOrDefault(_arrowPos[i] - _arrowPos[prev], Vector2.Zero);
                            var dot = Vector2.Dot(fwd, dir);
                            if (dot > bestDot)
                            {
                                bestDot = dot;
                                chosen = i;
                            }
                        }
                    }
                    if (chosen < 0)
                        return;
                    _used[chosen] = true;
                    order[step] = chosen;
                }

                _aoeCount = 0;
                for (var i = 1; i < 4; i++)
                {
                    var p0 = _arrowPos[order[i - 1]];
                    var p1 = _arrowPos[order[i]];
                    var delta = p1 - p0;
                    var len = delta.Length();
                    _aoes[_aoeCount++] = new TimedHazard
                    {
                        OriginXZ = p0,
                        FacingRad = MechanicsMath.FacingFromDirection(delta),
                        Param1 = len,
                        ActivationSec = world.NowSec + 6f + i,
                        Id = NextId + (uint)i
                    };
                }
                var lastIdx = order[3];
                _aoes[_aoeCount++] = new TimedHazard
                {
                    OriginXZ = _arrowPos[lastIdx],
                    FacingRad = _arrowRot[lastIdx],
                    Param1 = 40f,
                    ActivationSec = world.NowSec + 10f,
                    Id = NextId + 10u
                };
                _arrowCount = 0;
            }

            public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (_aoeCount != 0 && cast.ActionId is StartId or NextId)
                    RemoveFirst(_aoes, ref _aoeCount);
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                var max = _aoeCount > 2 ? 2 : _aoeCount;
                for (var i = 0; i < max; i++)
                {
                    ref readonly var a = ref _aoes[i];
                    var spec = HazardSpec.Rect(a.OriginXZ, a.FacingRad, a.Param1, 5f, world.NowSec, a.ActivationSec, id: a.Id, dangerWeight: i == 0 ? 1.2f : 0.4f, actionId: NextId);
                    sink.SubmitHazard(in spec);
                }
            }
        }
    }
}
