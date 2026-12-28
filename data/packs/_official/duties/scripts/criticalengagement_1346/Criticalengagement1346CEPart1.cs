using System.Numerics;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.Criticalengagement1346;

public sealed partial class Criticalengagement1346EncounterScript
{
    /// <summary>Tracks a raidwide from visual cast start until its delayed hit event (mirrors BMR RaidwideCastDelay).</summary>
    private sealed class DelayedRaidwideComponent(EncounterModule module, uint visualActionId, uint hitActionId, float delaySec) : EncounterComponent(module)
    {
        private bool _active;
        private ulong _sourceEntityId;
        private float _triggerAtSec;

        public override void Reset()
        {
            _active = false;
            _sourceEntityId = 0UL;
            _triggerAtSec = 0f;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(visualActionId);
            sink.RegisterOwnedActionId(hitActionId);
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId != visualActionId)
                return;
            _active = true;
            _sourceEntityId = caster.EntityId;
            _triggerAtSec = (cast.EndSec > nowSec ? cast.EndSec : nowSec + 4f) + delaySec;
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == hitActionId)
                _active = false;
        }

        public override void Update(in EncounterWorldView world)
        {
            if (_active && world.NowSec > _triggerAtSec + 1f)
                _active = false;
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (!_active)
                return;
            sink.SubmitCombatHint(new CombatHintSpec
            {
                Kind = CombatHintKind.Raidwide,
                SourceEntityId = _sourceEntityId,
                ActionOrStatusId = hitActionId,
                TriggerAtSec = _triggerAtSec,
                Severity = 3,
                HintCode = "raidwide"
            });
        }
    }

    private sealed class CE212ManyMouthstoFeedModule : EncounterModule
    {
        public CE212ManyMouthstoFeedModule()
            : base(ArenaBoundsSpec.Circle(new Vector2(-870f, -560f), 25f))
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            // Source: Dawntrail/Foray/CriticalEngagement/CE212ManyMouthstoFeed.cs
            ActivatePersistentComponent(new VenomComponent(this));
            ActivatePersistentComponent(new VenomGrowComponent(this));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 50548u, HazardShape.Cone, 30f, 0.7853982f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 50547u, HazardShape.Cone, 30f, 0.7853982f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 50549u, HazardShape.Cone, 30f, 0.7853982f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 47228u, HazardShape.Cone, 30f, 0.7853982f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 47230u, HazardShape.Circle, 5f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 47223u, HazardShape.Circle, 10f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 49729u, HazardShape.Cone, 26f, 1.5707964f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 47221u, HazardShape.Cone, 26f, 1.5707964f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 47220u, HazardShape.Rect, 52f, 5f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new CombatHintsComponent(this, [
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 47231u, StatusId = 0u, Severity = 3, HintCode = "raidwide" },
            ]));
        }

        private sealed class VenomComponent : EncounterComponent
        {
            private const uint VenomCastId = 47216u;
            private const uint VenomOid = 0x1EBFEDu;
            private const int MaxEntries = 32;
            private readonly Vector2[] _origins = new Vector2[MaxEntries];
            private readonly float[] _ends = new float[MaxEntries];
            private int _count;

            public VenomComponent(EncounterModule module) : base(module) { }

            public override void Reset() => _count = 0;

            public override void RegisterOwnedIds(IMechanicSink sink) => sink.RegisterOwnedActionId(VenomCastId);

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId != VenomCastId || _count >= MaxEntries)
                    return;
                _origins[_count] = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
                _ends[_count] = cast.EndSec > nowSec ? cast.EndSec : nowSec + 4.8f;
                _count++;
            }

            public override void OnActorEAnim(in EncounterActor actor, ushort param1, ushort param2, float nowSec)
            {
                var state = ((uint)param1 << 16) | param2;
                if (actor.DataId != VenomOid || state != 0x00010002u)
                    return;
                for (var i = 0; i < _count; i++)
                {
                    if (Vector2.DistanceSquared(_origins[i], actor.PosXZ) <= 0.01f)
                    {
                        RemoveAt(i);
                        return;
                    }
                }
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                for (var i = 0; i < _count; i++)
                {
                    var spec = HazardSpec.Circle(_origins[i], 2f, world.NowSec, _ends[i], id: VenomCastId + (uint)i, actionId: VenomCastId);
                    sink.SubmitHazard(in spec);
                }
            }

            private void RemoveAt(int idx)
            {
                var last = _count - 1;
                if (idx < last)
                {
                    _origins[idx] = _origins[last];
                    _ends[idx] = _ends[last];
                }
                _count = last;
            }
        }

        private sealed class VenomGrowComponent : EncounterComponent
        {
            private const uint VenomOid = 0x1EBFEDu;
            private const uint VenomTickId = 47217u;
            private const float MaxRadius = 22f;
            private const int MaxEntries = 8;

            private struct VenomZone
            {
                public Vector2 PosXZ;
                public int NumCasts;
            }

            private readonly VenomZone[] _zones = new VenomZone[MaxEntries];
            private int _count;

            public VenomGrowComponent(EncounterModule module) : base(module) { }

            public override void Reset() => _count = 0;

            public override void RegisterOwnedIds(IMechanicSink sink) => sink.RegisterOwnedActionId(VenomTickId);

            public override void OnActorEAnim(in EncounterActor actor, ushort param1, ushort param2, float nowSec)
            {
                if (actor.DataId != VenomOid)
                    return;
                var state = ((uint)param1 << 16) | param2;
                if (state == 0x00010002u && _count < MaxEntries)
                {
                    _zones[_count++] = new VenomZone { PosXZ = actor.PosXZ, NumCasts = 0 };
                }
            }

            public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (_count == 0 || cast.ActionId != VenomTickId)
                    return;
                for (var i = 0; i < _count; i++)
                {
                    if (Vector2.DistanceSquared(_zones[i].PosXZ, caster.PosXZ) <= 0.01f)
                    {
                        _zones[i].NumCasts++;
                        if (_zones[i].NumCasts >= 8)
                            RemoveAt(i);
                        return;
                    }
                }
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                var max = _count > 2 ? 2 : _count;
                for (var i = 0; i < max; i++)
                {
                    // Use full radius for AI safety hints so movement commits to the next safe region.
                    var spec = HazardSpec.Circle(_zones[i].PosXZ, MaxRadius, world.NowSec, world.NowSec + 10f, id: VenomTickId + (uint)i, actionId: VenomTickId);
                    sink.SubmitHazard(in spec);
                }
            }

            private void RemoveAt(int idx)
            {
                var last = _count - 1;
                for (var i = idx; i < last; i++)
                    _zones[i] = _zones[i + 1];
                _count = last;
            }
        }
    }

    private sealed class CE207DoubleTroubleModule : EncounterModule
    {
        public CE207DoubleTroubleModule()
            : base(ArenaBoundsSpec.Circle(new Vector2(-215f, -65f), 22f))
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
            // Source: Dawntrail/Foray/CriticalEngagement/CE207DoubleTrouble.cs
            ActivatePersistentComponent(new DualCutComponent(this));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 47076u, HazardShape.Circle, 10f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 47077u, HazardShape.Cross, 60f, 2f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 49052u, HazardShape.Rect, 20f, 5f, 0f, AoeOriginSource.SourceActor, isChargeRect: true));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 49053u, HazardShape.Rect, 20f, 5f, 0f, AoeOriginSource.SourceActor, isChargeRect: true));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 47070u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 47072u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 47078u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new DelayedRaidwideComponent(this, 47079u, 47080u, 0.8f));
        }

        private sealed class DualCutComponent : EncounterComponent
        {
            private const uint FirstId = 50691u;
            private const uint SecondId = 50692u;
            private const float Range = 60f;
            private const float HalfAngle = 1.5707964f;

            private bool _hasFirstPending;
            private Vector2 _pendingPos;
            private float _pendingRot;
            private float _pendingAct;
            private readonly TimedHazard[] _aoes = new TimedHazard[2];
            private int _count;

            public DualCutComponent(EncounterModule module) : base(module) { }

            public override void Reset()
            {
                _hasFirstPending = false;
                _count = 0;
            }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(FirstId);
                sink.RegisterOwnedActionId(SecondId);
            }

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId is not (FirstId or SecondId))
                    return;
                var pos = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
                var rot = cast.RotationRad;
                var act = cast.EndSec > nowSec ? cast.EndSec : nowSec + (cast.ActionId == FirstId ? 2.8f : 4.8f);
                if (!_hasFirstPending)
                {
                    _hasFirstPending = true;
                    _pendingPos = pos;
                    _pendingRot = rot;
                    _pendingAct = act;
                    return;
                }

                var isFirst = cast.ActionId == FirstId;
                var p1 = isFirst ? pos : _pendingPos;
                var r1 = isFirst ? rot : _pendingRot;
                var a1 = isFirst ? act : _pendingAct;
                var p2 = isFirst ? _pendingPos : pos;
                var r2 = isFirst ? _pendingRot : rot;
                var a2 = isFirst ? _pendingAct : act;
                var p2Offset = p2 + 5f * MechanicsMath.DirectionFromFacing(r2);

                _aoes[0] = new TimedHazard { OriginXZ = p1, FacingRad = r1, ActivationSec = a1, Id = FirstId };
                _aoes[1] = new TimedHazard { OriginXZ = p2Offset, FacingRad = r2, ActivationSec = a2, Id = SecondId };
                _count = 2;
                _hasFirstPending = false;
            }

            public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (_count == 0 || cast.ActionId is not (FirstId or SecondId))
                    return;
                var prevCount = _count;
                RemoveFirst(_aoes, ref _count);
                if (prevCount == 2 && _count == 1)
                    _aoes[0].OriginXZ -= 5f * MechanicsMath.DirectionFromFacing(_aoes[0].FacingRad);
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                for (var i = 0; i < _count; i++)
                {
                    ref readonly var a = ref _aoes[i];
                    var spec = HazardSpec.Cone(a.OriginXZ, a.FacingRad, Range, HalfAngle, world.NowSec, a.ActivationSec, id: a.Id, dangerWeight: i == 0 ? 1.2f : 0.8f, actionId: a.Id);
                    sink.SubmitHazard(in spec);
                }
            }
        }
    }

    private sealed class CE213QuarriedAwayModule : EncounterModule
    {
        public CE213QuarriedAwayModule()
            : base(ArenaBoundsSpec.Circle(new Vector2(-519f, -641f), 24.5f))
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
            // Source: Dawntrail/Foray/CriticalEngagement/CE213QuarriedAway.cs
            ActivatePersistentComponent(new RightLeftCombinationComponent(this));
            ActivatePersistentComponent(new AcclaimComponent(this));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 47164u, HazardShape.Cone, 40f, 0.5235988f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 47165u, HazardShape.Circle, 5f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 47163u, HazardShape.Rect, 50f, 5f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 47170u, HazardShape.Rect, 50f, 5f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new CombatHintsComponent(this, [
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 47757u, StatusId = 0u, Severity = 3, HintCode = "raidwide" },
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 47171u, StatusId = 0u, Severity = 3, HintCode = "raidwide" },
            ]));
        }

        private sealed class RightLeftCombinationComponent : EncounterComponent
        {
            private const uint RightLeft = 47166u;
            private const uint RightLeftOut = 47169u;
            private const uint LeftRight = 47167u;
            private const uint LeftRightOut = 47168u;
            private const float Range = 40f;
            private const float HalfAngle = 1.5707964f;

            private readonly TimedHazard[] _aoes = new TimedHazard[2];
            private int _count;

            public RightLeftCombinationComponent(EncounterModule module) : base(module) { }

            public override void Reset() => _count = 0;

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(RightLeft);
                sink.RegisterOwnedActionId(RightLeftOut);
                sink.RegisterOwnedActionId(LeftRight);
                sink.RegisterOwnedActionId(LeftRightOut);
            }

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId is not (RightLeft or LeftRight))
                    return;
                var loc = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
                var rot = cast.RotationRad;
                var act = cast.EndSec > nowSec ? cast.EndSec : nowSec + 5f;
                _aoes[0] = new TimedHazard { OriginXZ = loc, FacingRad = rot, ActivationSec = act, Id = cast.ActionId };
                _aoes[1] = new TimedHazard { OriginXZ = loc - 5f * MechanicsMath.DirectionFromFacing(rot), FacingRad = MechanicsMath.NormalizeSignedAngle(rot + MathF.PI), ActivationSec = act + 2.2f, Id = cast.ActionId + 100u };
                _count = 2;
            }

            public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (_count == 0 || cast.ActionId is not (RightLeft or RightLeftOut or LeftRight or LeftRightOut))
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
                    var spec = HazardSpec.Cone(a.OriginXZ, a.FacingRad, Range, HalfAngle, world.NowSec, a.ActivationSec, id: a.Id, dangerWeight: i == 0 ? 1.2f : 0.8f, actionId: a.Id is RightLeft or LeftRight ? a.Id : a.Id == RightLeft + 100u ? RightLeftOut : LeftRightOut);
                    sink.SubmitHazard(in spec);
                }
            }
        }

        private sealed class AcclaimComponent : EncounterComponent
        {
            private const uint AcclaimLong = 47157u;
            private const uint AcclaimShort = 47158u;
            private const uint GolemVisualOid = 0x4BBFu;
            private const uint BlueArrowStatus = 2056u;
            private const float FirstRepeatSec = 8.35f;
            private const float RepeatSec = 7.35f;
            private const float EffectGraceSec = 0.15f;
            // Nominal NPC cast durations can precede the effect by over 300 ms.
            private const float EffectTimeoutSec = 0.45f;
            private const float Range = 40f;
            private const float HalfAngle = 0.7853982f;
            private const int MaxAoes = 32;
            private const int MaxGolems = 8;

            private struct PendingGolem
            {
                public ulong EntityId;
                public int Turns;
            }

            private readonly TimedHazard[] _aoes = new TimedHazard[MaxAoes];
            private int _aoeCount;
            private readonly PendingGolem[] _golems = new PendingGolem[MaxGolems];
            private int _golemCount;
            private uint _seq = 1u;

            public AcclaimComponent(EncounterModule module) : base(module) { }

            public override void Reset()
            {
                _aoeCount = 0;
                _golemCount = 0;
                _seq = 1u;
            }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(AcclaimLong);
                sink.RegisterOwnedActionId(AcclaimShort);
            }

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId is not (AcclaimLong or AcclaimShort) || caster.DataId != GolemVisualOid)
                    return;
                var loc = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
                var isLong = cast.ActionId == AcclaimLong;
                var act = cast.EndSec > nowSec ? cast.EndSec : nowSec + (isLong ? 12f : 3f);
                // The short cast supersedes the arrow forecast for this golem only.
                var index = FindWave(caster.EntityId, cast.ActionId, act);
                if (index < 0)
                {
                    if (_aoeCount == MaxAoes) return;
                    index = _aoeCount++;
                    _aoes[index] = new TimedHazard { OwnerId = caster.EntityId, Id = cast.ActionId ^ (_seq++ * 2654435761u) };
                }
                ref var wave = ref _aoes[index];
                wave.OriginXZ = loc;
                wave.FacingRad = cast.RotationRad;
                wave.ActivationSec = act;
                wave.Param1 = isLong ? 1f : 0f;
            }

            private int FindWave(ulong owner, uint action, float at)
            {
                for (var i = 0; i < _aoeCount; i++)
                {
                    ref readonly var wave = ref _aoes[i];
                    if (wave.OwnerId == owner && (wave.Param1 > 0.5f) == (action == AcclaimLong)
                        && MathF.Abs(wave.ActivationSec - at) < 2f)
                        return i;
                }
                return -1;
            }

            public override void OnStatusGain(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
            {
                if (status.StatusId != BlueArrowStatus || _golemCount >= MaxGolems)
                    return;
                var turns = status.ExtraParam switch
                {
                    0x43B => 3,
                    0x43C => 2,
                    0x43D => 1,
                    _ => 0
                };
                if (turns != 0)
                {
                    _golems[_golemCount++] = new PendingGolem { EntityId = actor.EntityId, Turns = turns };
                }
            }

            public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId is not (AcclaimLong or AcclaimShort))
                    return;
                var index = FindWave(caster.EntityId, cast.ActionId, nowSec);
                if (index >= 0) RemoveAt(_aoes, ref _aoeCount, index);
            }

            public override void OnCastCancelled(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId is not (AcclaimLong or AcclaimShort)) return;
                for (var i = _aoeCount - 1; i >= 0; --i)
                    if (_aoes[i].OwnerId == caster.EntityId)
                        RemoveAt(_aoes, ref _aoeCount, i);
            }

            public override void Update(in EncounterWorldView world)
            {
                for (var i = _aoeCount - 1; i >= 0; --i)
                    if (world.NowSec > _aoes[i].ActivationSec + EffectTimeoutSec)
                        RemoveAt(_aoes, ref _aoeCount, i);
                if (_golemCount == 0)
                    return;
                for (var g = _golemCount - 1; g >= 0; g--)
                {
                    if (!world.TryFindActor(_golems[g].EntityId, out var golemActor))
                        continue;
                    var turns = _golems[g].Turns;
                    var matched = false;
                    var initialCount = _aoeCount;
                    for (var i = 0; i < initialCount; i++)
                    {
                        if (_aoes[i].Param1 < 0.5f || Vector2.DistanceSquared(_aoes[i].OriginXZ, golemActor.PosXZ) > 0.25f)
                            continue;
                        var rot = _aoes[i].FacingRad;
                        var origin = _aoes[i].OriginXZ;
                        var baseAct = _aoes[i].ActivationSec;
                        var owner = _aoes[i].OwnerId;
                        for (var t = 0; t < 3 && _aoeCount < MaxAoes; t++)
                        {
                            if (t < turns) rot = MechanicsMath.NormalizeSignedAngle(rot - MathF.PI / 2f);
                            var at = baseAct + FirstRepeatSec + RepeatSec * t;
                            if (FindWave(owner, AcclaimShort, at) >= 0) continue;
                            _aoes[_aoeCount++] = new TimedHazard
                            {
                                OwnerId = owner, OriginXZ = origin, FacingRad = rot, ActivationSec = at,
                                Id = AcclaimShort ^ (_seq++ * 2654435761u)
                            };
                        }
                        matched = true;
                        break;
                    }
                    if (matched)
                    {
                        var last = _golemCount - 1;
                        _golems[g] = _golems[last];
                        _golemCount = last;
                    }
                }
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                for (var i = 0; i < _aoeCount; i++)
                {
                    ref readonly var a = ref _aoes[i];
                    if (a.ActivationSec - 5f > world.NowSec)
                        continue;
                    var end = MathF.Min(a.ActivationSec + EffectTimeoutSec,
                        MathF.Max(world.NowSec, a.ActivationSec) + EffectGraceSec);
                    var spec = HazardSpec.Cone(a.OriginXZ, a.FacingRad, Range, HalfAngle,
                        MathF.Max(world.NowSec, a.ActivationSec - 0.35f), end,
                        ownerEntityId: a.OwnerId, id: a.Id, actionId: a.Param1 > 0.5f ? AcclaimLong : AcclaimShort);
                    sink.SubmitHazard(in spec);
                }
            }
        }
    }

    private sealed class CE209ForbiddenFoliosModule : EncounterModule
    {
        public CE209ForbiddenFoliosModule()
            : base(ArenaBoundsSpec.Circle(new Vector2(659f, 659f), 24.5f))
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents()
        {
            SetArenaModifier(12, 22, ArenaModifierOp.ReplaceOuter, DefaultBounds);
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            // Source: Dawntrail/Foray/CriticalEngagement/CE209ForbiddenFolios.cs
            ActivatePersistentComponent(new InvincibleStatusComponent(this, 4875u, "folio_invincible"));
            ActivatePersistentComponent(new CoverToCoverComponent(this));
            ActivatePersistentComponent(new KnowledgeLevelComponent(this));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 47301u, HazardShape.Circle, 15f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 47306u, HazardShape.Rect, 50f, 3f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 47305u, HazardShape.Cross, 25f, 5f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 47325u, HazardShape.Cone, 60f, 0.3926991f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 47324u, HazardShape.Rect, 50f, 2.5f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new TowerComponent(this, 47322u, defaultRadiusYalms: 3f, defaultMinSoakers: 3, defaultMaxSoakers: 5));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 49492u, HazardShape.Circle, 9f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 47307u, HazardShape.Circle, 4f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new CombatHintsComponent(this, [
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 47328u, StatusId = 0u, Severity = 3, HintCode = "raidwide" },
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 47296u, StatusId = 0u, Severity = 3, HintCode = "raidwide" },
            ]));
        }

        private sealed class CoverToCoverComponent : EncounterComponent
        {
            private const uint ForwardId = 47302u;
            private const uint BackwardId = 47303u;
            private const float Range = 30f;
            private const float HalfAngle = 1.5707964f;

            private readonly TimedHazard[] _aoes = new TimedHazard[2];
            private int _count;

            public CoverToCoverComponent(EncounterModule module) : base(module) { }

            public override void Reset() => _count = 0;

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(ForwardId);
                sink.RegisterOwnedActionId(BackwardId);
            }

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId != ForwardId)
                    return;
                var loc = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
                var rot = cast.RotationRad;
                var act = cast.EndSec > nowSec ? cast.EndSec : nowSec + 4f;
                _aoes[0] = new TimedHazard { OriginXZ = loc, FacingRad = rot, ActivationSec = act, Id = ForwardId };
                _aoes[1] = new TimedHazard { OriginXZ = loc - 5f * MechanicsMath.DirectionFromFacing(rot), FacingRad = MechanicsMath.NormalizeSignedAngle(rot + MathF.PI), ActivationSec = act + 4.2f, Id = BackwardId };
                _count = 2;
            }

            public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (_count == 0 || cast.ActionId is not (ForwardId or BackwardId))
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
                    var spec = HazardSpec.Cone(a.OriginXZ, a.FacingRad, Range, HalfAngle, world.NowSec, a.ActivationSec, id: a.Id, dangerWeight: i == 0 ? 1.2f : 0.8f, actionId: a.Id);
                    sink.SubmitHazard(in spec);
                }
            }
        }

        private sealed class KnowledgeLevelComponent : EncounterComponent
        {
            private const float Range = 25f;
            private const float Half180 = 1.5707964f;
            private const float Half120 = 1.0471976f;
            private const int MaxEntries = 8;
            private const int MaxPlayers = 32;

            private struct CorrectionEntry
            {
                public ulong EntityId;
                public byte Level;
            }

            private readonly TimedHazard[] _aoes = new TimedHazard[MaxEntries];
            private readonly CorrectionEntry[] _corrections = new CorrectionEntry[MaxPlayers];
            private int _count;
            private int _correctionCount;

            public KnowledgeLevelComponent(EncounterModule module) : base(module) { }

            public override void Reset()
            {
                _count = 0;
                _correctionCount = 0;
            }

            public override void OnStatusGain(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
            {
                var level = status.StatusId switch
                {
                    5014u => (byte)1,
                    5015u => (byte)2,
                    5016u => (byte)3,
                    5017u => (byte)4,
                    5018u => (byte)5,
                    _ => (byte)0
                };
                if (level == 0)
                    return;
                for (var i = 0; i < _correctionCount; i++)
                {
                    if (_corrections[i].EntityId == actor.EntityId)
                    {
                        _corrections[i].Level = level;
                        return;
                    }
                }
                if (_correctionCount < MaxPlayers)
                    _corrections[_correctionCount++] = new CorrectionEntry { EntityId = actor.EntityId, Level = level };
            }

            public override void OnStatusLose(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
            {
                if (status.StatusId is not (5014u or 5015u or 5016u or 5017u or 5018u))
                    return;
                for (var i = _correctionCount - 1; i >= 0; i--)
                {
                    if (_corrections[i].EntityId == actor.EntityId)
                    {
                        _corrections[i] = _corrections[--_correctionCount];
                        return;
                    }
                }
            }

            // Queried once EncounterActor exposes Occult Crescent ForayInfo.Level.
            private bool TryGetCorrectionLevel(ulong entityId, out byte level)
            {
                for (var i = 0; i < _correctionCount; i++)
                {
                    if (_corrections[i].EntityId == entityId)
                    {
                        level = _corrections[i].Level;
                        return true;
                    }
                }
                level = 0;
                return false;
            }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(49879u);
                sink.RegisterOwnedActionId(47314u);
                sink.RegisterOwnedActionId(47309u);
                sink.RegisterOwnedActionId(47312u);
                sink.RegisterOwnedActionId(47310u);
                sink.RegisterOwnedActionId(47313u);
                sink.RegisterOwnedActionId(47308u);
                sink.RegisterOwnedActionId(47311u);
            }

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                // EncounterActor does not yet expose Occult Crescent ForayInfo.Level, so emit all active cones conservatively.
                var half = cast.ActionId switch
                {
                    49879u or 47309u or 47310u or 47308u => Half180,
                    47314u or 47312u or 47313u or 47311u => Half120,
                    _ => 0f
                };
                if (half <= 0f || _count >= MaxEntries)
                    return;
                var loc = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
                var act = cast.EndSec > nowSec ? cast.EndSec : nowSec + 11f;
                _aoes[_count++] = new TimedHazard { OriginXZ = loc, FacingRad = cast.RotationRad, Param1 = half, ActivationSec = act, Id = cast.ActionId };
            }

            public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId is 49879u or 47314u or 47309u or 47312u or 47310u or 47313u or 47308u or 47311u)
                    _count = 0;
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                for (var i = 0; i < _count; i++)
                {
                    ref readonly var a = ref _aoes[i];
                    var spec = HazardSpec.Cone(a.OriginXZ, a.FacingRad, Range, a.Param1, world.NowSec, a.ActivationSec, id: a.Id, actionId: a.Id);
                    sink.SubmitHazard(in spec);
                }
            }
        }
    }

    private sealed class CE205CursedResurgenceModule : EncounterModule
    {
        private const uint DragonOid = 0x4C46u;
        private const uint WardOid = 0x4C48u;
        private ulong _wardEntityId;
        private ulong _dragonEntityId;
        private bool _wardAlive;

        public CE205CursedResurgenceModule()
            : base(ArenaBoundsSpec.Rect(new Vector2(-688f, 150f), 20f, 20f))
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents()
        {
            _wardEntityId = 0UL;
            _dragonEntityId = 0UL;
            _wardAlive = false;
            RegisterComponents();
        }

        public override void Update(in EncounterWorldView world)
        {
            _wardAlive = false;
            _wardEntityId = 0UL;
            _dragonEntityId = 0UL;
            for (var i = 0; i < world.Actors.Length; i++)
            {
                ref readonly var a = ref world.Actors[i];
                if (a.DataId == WardOid && !a.IsDead && a.IsTargetable)
                {
                    _wardAlive = true;
                    _wardEntityId = a.EntityId;
                }
                else if (a.DataId == DragonOid && !a.IsDead)
                {
                    _dragonEntityId = a.EntityId;
                }
            }
            base.Update(in world);
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (_wardAlive)
            {
                sink.SubmitPriorityTarget(new PriorityTargetSpec
                {
                    EntityId = _wardEntityId,
                    DataId = WardOid,
                    Kind = PriorityTargetKind.FocusAdd,
                    Priority = 20,
                    ReasonCode = "aetherial_ward"
                });
                if (_dragonEntityId != 0UL)
                {
                    sink.SubmitPriorityTarget(new PriorityTargetSpec
                    {
                        EntityId = _dragonEntityId,
                        DataId = DragonOid,
                        Kind = PriorityTargetKind.Forbidden,
                        Priority = 100,
                        ReasonCode = "ward_shield_boss"
                    });
                }
            }
            base.Emit(in world, sink);
        }

        private void RegisterComponents()
        {
            // Source: Dawntrail/Foray/CriticalEngagement/CE205CursedResurgence.cs
            ActivatePersistentComponent(new BreathInThreesComponent(this));
            ActivatePersistentComponent(new NecrohazeMiddleComponent(this));
            ActivatePersistentComponent(new AetherialWardComponent(this));
            ActivatePersistentComponent(new NecrohazeComponent(this));
            ActivatePersistentComponent(new CatchingComponent(this));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 48265u, HazardShape.Rect, 40f, 5f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 48262u, HazardShape.Circle, 8f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 48260u, HazardShape.Cone, 60f, 2.3561945f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new CombatHintsComponent(this, [
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 48277u, StatusId = 0u, Severity = 3, HintCode = "raidwide" },
            ]));
        }

        private sealed class BreathInThreesComponent : EncounterComponent
        {
            private const uint Cast1 = 48270u;
            private const uint Cast2 = 48248u;
            private const float Range = 60f;
            private const float HalfAngle = 1.0471976f;
            private readonly TimedHazard[] _aoes = new TimedHazard[8];
            private int _count;

            public BreathInThreesComponent(EncounterModule module) : base(module) { }

            public override void Reset() => _count = 0;

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(Cast1);
                sink.RegisterOwnedActionId(Cast2);
            }

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId is not (Cast1 or Cast2) || _count >= _aoes.Length)
                    return;
                var loc = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
                var act = cast.EndSec > nowSec ? cast.EndSec : nowSec + (cast.ActionId == Cast1 ? 5f : 2.5f);
                _aoes[_count++] = new TimedHazard { OwnerId = caster.EntityId, OriginXZ = loc, FacingRad = cast.RotationRad, ActivationSec = act, Id = cast.ActionId };
            }

            public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId is not (Cast1 or Cast2))
                    return;
                for (var i = _count - 1; i >= 0; i--)
                {
                    if (_aoes[i].OwnerId == caster.EntityId)
                        RemoveAt(_aoes, ref _count, i);
                }
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (_count == 0)
                    return;
                for (var i = 0; i < _count; i++)
                {
                    ref readonly var a = ref _aoes[i];
                    var spec = HazardSpec.Cone(a.OriginXZ, a.FacingRad, Range, HalfAngle, world.NowSec, a.ActivationSec, id: a.Id + (uint)i, actionId: a.Id);
                    sink.SubmitHazard(in spec);
                }
                if (world.HasPrimaryBoss)
                {
                    var dir = MechanicsMath.NormalizeOrDefault(world.Player.PosXZ - world.PrimaryBoss.PosXZ, new Vector2(0f, -1f));
                    sink.SubmitGoal(new GoalHintSpec
                    {
                        Kind = GoalHintKind.PointAnchor,
                        TargetXZ = world.PrimaryBoss.PosXZ + dir * 7f,
                        RadiusYalms = 3f,
                        Weight = 2f,
                        StartSec = world.NowSec,
                        EndSec = _aoes[0].ActivationSec
                    });
                }
            }
        }

        private sealed class NecrohazeMiddleComponent : EncounterComponent
        {
            private const uint CastId = 50484u;
            private bool _active;
            private Vector2 _origin;
            private float _endSec;

            public NecrohazeMiddleComponent(EncounterModule module) : base(module) { }

            public override void Reset() => _active = false;

            public override void RegisterOwnedIds(IMechanicSink sink) => sink.RegisterOwnedActionId(CastId);

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId != CastId)
                    return;
                _active = true;
                _origin = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
                _endSec = nowSec + 300f;
            }

            public override void OnActorDeath(in EncounterActor actor, float nowSec)
            {
                if (actor.DataId == WardOid)
                    _active = false;
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (!_active)
                    return;
                var spec = HazardSpec.Circle(_origin, 5f, world.NowSec, _endSec, id: CastId, actionId: CastId);
                sink.SubmitHazard(in spec);
            }
        }

        private sealed class AetherialWardComponent : EncounterComponent
        {
            private const uint DirEObjOid = 0x1EC094u;
            private const float HalfAngle = 0.7853982f;
            private readonly float[] _angles = new float[4];
            private int _count;

            public AetherialWardComponent(EncounterModule module) : base(module) { }

            public override void Reset() => _count = 0;

            public override void OnActorEAnim(in EncounterActor actor, ushort param1, ushort param2, float nowSec)
            {
                if (actor.DataId != DirEObjOid)
                    return;
                var state = ((uint)param1 << 16) | param2;
                if (state == 0x00010002u && _count < 4)
                    _angles[_count++] = actor.FacingRad;
                else if (state is 0x00040008u or 0x00040020u)
                    _count = 0;
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (_count == 0)
                    return;
                var center = Module.CurrentBounds.CenterXZ;
                for (var i = 0; i < _count; i++)
                {
                    var spec = DonutSectorHazard(center, _angles[i], 4f, 5f, HalfAngle, world.NowSec, world.NowSec + 10f, id: 0x1EC094u + (uint)i, dangerWeight: 0.5f);
                    sink.SubmitHazard(in spec);
                }

                // Direct AI toward the first unshielded cardinal direction.
                ReadOnlySpan<float> cardinals = [0f, 1.5707964f, MathF.PI, -1.5707964f];
                for (var i = 0; i < 4; i++)
                {
                    var cardinal = cardinals[i];
                    var shielded = false;
                    for (var j = 0; j < _count; j++)
                    {
                        if (MathF.Abs(MechanicsMath.AngleDelta(_angles[j], cardinal)) <= 0.1f)
                        {
                            shielded = true;
                            break;
                        }
                    }
                    if (!shielded)
                    {
                        sink.SubmitGoal(new GoalHintSpec
                        {
                            Kind = GoalHintKind.PointAnchor,
                            TargetXZ = center + MechanicsMath.DirectionFromFacing(cardinal) * 10f,
                            RadiusYalms = 4f,
                            Weight = 5f,
                            StartSec = world.NowSec,
                            EndSec = world.NowSec + 1f
                        });
                        break;
                    }
                }
            }
        }

        private sealed class NecrohazeComponent : EncounterComponent
        {
            private const uint HazeOid = 0x4C47u;
            private const uint WardCastId = 48271u;
            private const uint DirEObjOid = 0x1EC094u;
            private const int MaxHazes = 16;

            private readonly ulong[] _hazeIds = new ulong[MaxHazes];
            private int _count;
            private bool _isMoving;

            public NecrohazeComponent(EncounterModule module) : base(module) { }

            public override void Reset()
            {
                _count = 0;
                _isMoving = false;
            }

            public override void OnActorCreated(in EncounterActor actor, float nowSec)
            {
                if (actor.DataId == HazeOid && _count < MaxHazes)
                    _hazeIds[_count++] = actor.EntityId;
            }

            public override void OnActorDeath(in EncounterActor actor, float nowSec)
            {
                if (actor.DataId == HazeOid)
                    RemoveId(actor.EntityId);
            }

            public override void OnActorRenderFlagsChanged(in EncounterActor actor, uint oldFlags, uint newFlags, float nowSec)
            {
                if (actor.DataId == HazeOid && newFlags == 16384u)
                    RemoveId(actor.EntityId);
            }

            public override void OnActorEAnim(in EncounterActor actor, ushort param1, ushort param2, float nowSec)
            {
                var state = ((uint)param1 << 16) | param2;
                if (actor.DataId == DirEObjOid && state == 0x00040020u)
                    _isMoving = false;
            }

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == WardCastId)
                    _isMoving = true;
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (_count == 0)
                    return;
                var center = Module.CurrentBounds.CenterXZ;
                for (var i = 0; i < _count; i++)
                {
                    if (!world.TryFindActor(_hazeIds[i], out var haze))
                        continue;
                    if (_isMoving)
                    {
                        var offset = haze.PosXZ - center;
                        var len = offset.Length();
                        var arc = len > 0.5f ? 5f / len : 0f;
                        var dir = MechanicsMath.DirectionFromFacing(haze.FacingRad);
                        var cross = offset.X * dir.Y - offset.Y * dir.X;
                        var spec = ArcCapsuleHazard(center, haze.PosXZ, 5f, cross > 0f ? -arc : arc, world.NowSec, world.NowSec + 10f, id: 48268u + (uint)i);
                        sink.SubmitHazard(in spec);
                    }
                    else
                    {
                        var spec = HazardSpec.Circle(haze.PosXZ, 5f, world.NowSec, world.NowSec + 10f, id: 48263u + (uint)i, actionId: 48263u);
                        sink.SubmitHazard(in spec);
                    }
                }
            }

            private void RemoveId(ulong id)
            {
                for (var i = _count - 1; i >= 0; i--)
                {
                    if (_hazeIds[i] == id)
                    {
                        var last = _count - 1;
                        _hazeIds[i] = _hazeIds[last];
                        _count = last;
                    }
                }
            }
        }

        private sealed class CatchingComponent : EncounterComponent
        {
            private const uint CauterizeId = 48265u;
            private const uint CatchingId = 48267u;
            private const uint HazeOid = 0x4C47u;
            private const int MaxAoes = 16;

            private readonly TimedHazard[] _aoes = new TimedHazard[MaxAoes];
            private int _count;

            public CatchingComponent(EncounterModule module) : base(module) { }

            public override void Reset() => _count = 0;

            public override void RegisterOwnedIds(IMechanicSink sink) => sink.RegisterOwnedActionId(CatchingId);

            public override void Update(in EncounterWorldView world)
            {
                if (_pendingCheck && _count < MaxAoes)
                {
                    _pendingCheck = false;
                    for (var i = 0; i < world.Actors.Length && _count < MaxAoes; i++)
                    {
                        ref readonly var actor = ref world.Actors[i];
                        if (actor.DataId != HazeOid || actor.IsDead)
                            continue;
                        if (IntersectsRect(actor.PosXZ, 5f, _lastOrigin, _lastRot, 40f, 5f))
                        {
                            _aoes[_count++] = new TimedHazard
                            {
                                OriginXZ = actor.PosXZ,
                                FacingRad = actor.FacingRad,
                                ActivationSec = _lastAct,
                                Id = CatchingId + (uint)_count
                            };
                        }
                    }
                }
            }

            private bool _pendingCheck;
            private Vector2 _lastOrigin;
            private float _lastRot;
            private float _lastAct;

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId != CauterizeId)
                    return;
                _pendingCheck = true;
                _lastOrigin = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
                _lastRot = cast.RotationRad;
                _lastAct = (cast.EndSec > nowSec ? cast.EndSec : nowSec + 7f) + 0.6f;
            }

            public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (_count != 0 && cast.ActionId == CatchingId)
                    RemoveFirst(_aoes, ref _count);
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                for (var i = 0; i < _count; i++)
                {
                    ref readonly var a = ref _aoes[i];
                    var spec = HazardSpec.Rect(a.OriginXZ, a.FacingRad, 30f, 5f, world.NowSec, a.ActivationSec, id: a.Id, actionId: CatchingId);
                    sink.SubmitHazard(in spec);
                }
            }

            private static bool IntersectsRect(Vector2 circlePos, float radius, Vector2 rectOrigin, float rectFacing, float length, float halfWidth)
            {
                var fwd = MechanicsMath.DirectionFromFacing(rectFacing);
                var right = new Vector2(-fwd.Y, fwd.X);
                var rel = circlePos - rectOrigin;
                var localFwd = Vector2.Dot(rel, fwd);
                var localRight = Vector2.Dot(rel, right);
                var clampedFwd = Math.Clamp(localFwd, 0f, length);
                var clampedRight = Math.Clamp(localRight, -halfWidth, halfWidth);
                var dx = localFwd - clampedFwd;
                var dy = localRight - clampedRight;
                return dx * dx + dy * dy <= radius * radius;
            }
        }
    }

    private sealed class CE210ImbalancedDietModule : EncounterModule
    {
        public CE210ImbalancedDietModule()
            : base(ArenaBoundsSpec.Circle(new Vector2(765f, 0f), 24f))
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            // Source: Dawntrail/Foray/CriticalEngagement/CE210ImbalancedDiet.cs
            ActivatePersistentComponent(new SpinningInhaleComponent(this));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 50425u, HazardShape.Circle, 11f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 48116u, HazardShape.Rect, 40f, 25f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 50424u, HazardShape.Rect, 40f, 25f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 50422u, HazardShape.Cone, 12f, 1.0471976f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 50467u, HazardShape.Cone, 12f, 1.0471976f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 48109u, HazardShape.Rect, 50f, 3f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 48111u, HazardShape.Rect, 50f, 3f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 48112u, HazardShape.Cone, 60f, 0.2617994f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 48110u, HazardShape.Cone, 60f, 0.2617994f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 50469u, HazardShape.Cone, 8f, 1.0471976f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 48104u, HazardShape.Cone, 60f, 0.2617994f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new CombatHintsComponent(this, [
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 50426u, StatusId = 0u, Severity = 3, HintCode = "raidwide" },
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 48100u, StatusId = 0u, Severity = 3, HintCode = "raidwide" },
            ]));
        }

        private sealed class SpinningInhaleComponent : EncounterComponent
        {
            private const uint StartId = 48113u;
            private const uint StepId = 48249u;
            private const float Range = 30f;
            private const float HalfAngle = 0.2617994f;
            private const float Increment = -0.2617994f;
            private const float StepSec = 0.15f;

            private bool _active;
            private Vector2 _origin;
            private float _facing;
            private float _nextAct;
            private int _remaining;

            public SpinningInhaleComponent(EncounterModule module) : base(module) { }

            public override void Reset()
            {
                _active = false;
                _remaining = 0;
            }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(StartId);
                sink.RegisterOwnedActionId(StepId);
            }

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId != StartId)
                    return;
                _active = true;
                _origin = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
                _facing = cast.RotationRad;
                _nextAct = (cast.EndSec > nowSec ? cast.EndSec : nowSec + 5f) + StepSec;
                _remaining = 25;
            }

            public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (!_active || cast.ActionId != StepId)
                    return;
                _remaining--;
                if (_remaining <= 0)
                {
                    _active = false;
                }
                else
                {
                    _facing = MechanicsMath.NormalizeSignedAngle(_facing + Increment);
                    _nextAct = nowSec + StepSec;
                }
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (!_active)
                    return;
                var angVel = Increment / StepSec;
                var spec = HazardSpec.Cone(_origin, _facing, Range, HalfAngle, world.NowSec, _nextAct, id: StartId, isRotating: true, angularVelocityRadPerSec: angVel, motionRefSec: world.NowSec, actionId: StartId);
                sink.SubmitHazard(in spec);

                // Keep player within 6y of center for reliable dodging around the rotating cone.
                var center = Module.CurrentBounds.CenterXZ;
                var dir = MechanicsMath.NormalizeOrDefault(world.Player.PosXZ - center, new Vector2(0f, -1f));
                sink.SubmitGoal(new GoalHintSpec
                {
                    Kind = GoalHintKind.PointAnchor,
                    TargetXZ = center + dir * MathF.Min(4.5f, Vector2.Distance(world.Player.PosXZ, center)),
                    RadiusYalms = 5.5f,
                    Weight = 3f,
                    StartSec = world.NowSec,
                    EndSec = _nextAct
                });
            }
        }
    }

    private sealed class CE215WebofTerrorModule : EncounterModule
    {
        public CE215WebofTerrorModule()
            : base(ArenaBoundsSpec.Circle(new Vector2(170f, -136f), 20f))
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            // Source: Dawntrail/Foray/CriticalEngagement/CE215WebofTerror.cs
            ActivatePersistentComponent(new BedrockUpliftComponent(this));
            ActivatePersistentComponent(new ConformityAddsComponent(this));
            ActivatePersistentComponent(new ArachnidFunnelComponent(this));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 50376u, HazardShape.Cone, 50f, 0.3926991f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new AddsPriorityComponent(this, [0x4DFBu], priority: 10));
            ActivatePersistentComponent(new CombatHintsComponent(this, [
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 50375u, StatusId = 0u, Severity = 3, HintCode = "raidwide" },
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 50366u, StatusId = 0u, Severity = 3, HintCode = "raidwide" },
            ]));
        }

        private sealed class BedrockUpliftComponent : EncounterComponent
        {
            private const uint Ring1 = 50379u;
            private const uint Ring2 = 50380u;
            private const uint Ring3 = 50381u;
            private const int MaxSeqs = 8;

            private struct Seq
            {
                public Vector2 Origin;
                public int CastsDone;
                public float NextAct;
            }

            private readonly Seq[] _seqs = new Seq[MaxSeqs];
            private int _count;

            public BedrockUpliftComponent(EncounterModule module) : base(module) { }

            public override void Reset() => _count = 0;

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(Ring1);
                sink.RegisterOwnedActionId(Ring2);
                sink.RegisterOwnedActionId(Ring3);
            }

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId != Ring1 || _count >= MaxSeqs)
                    return;
                var origin = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
                var act = cast.EndSec > nowSec ? cast.EndSec : nowSec + 5f;
                _seqs[_count++] = new Seq { Origin = origin, CastsDone = 0, NextAct = act };
            }

            public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                var order = cast.ActionId switch
                {
                    Ring1 => 0,
                    Ring2 => 1,
                    Ring3 => 2,
                    _ => -1
                };
                if (order < 0)
                    return;
                for (var i = _count - 1; i >= 0; i--)
                {
                    if (_seqs[i].CastsDone == order && Vector2.DistanceSquared(_seqs[i].Origin, caster.PosXZ) <= 4f)
                    {
                        _seqs[i].CastsDone++;
                        if (_seqs[i].CastsDone >= 3)
                        {
                            var last = _count - 1;
                            _seqs[i] = _seqs[last];
                            _count = last;
                        }
                        else
                        {
                            _seqs[i].NextAct = nowSec + 2f;
                        }
                        return;
                    }
                }
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                for (var i = 0; i < _count; i++)
                {
                    ref readonly var s = ref _seqs[i];
                    var id = Ring1 + (uint)i * 10u;
                    var spec = s.CastsDone switch
                    {
                        0 => HazardSpec.Circle(s.Origin, 13f, world.NowSec, s.NextAct, id: id, dangerWeight: 1.2f, actionId: Ring1),
                        1 => HazardSpec.Donut(s.Origin, 10f, 20f, world.NowSec, s.NextAct, id: id + 1u, actionId: Ring2),
                        _ => HazardSpec.Donut(s.Origin, 20f, 30f, world.NowSec, s.NextAct, id: id + 2u, actionId: Ring3)
                    };
                    sink.SubmitHazard(in spec);
                }
            }
        }

        private sealed class ConformityAddsComponent : EncounterComponent
        {
            private const uint QueensOrdersStatus = 2056u;
            private const uint Conformity1 = 50377u;
            private const float HalfAngle = 0.3926991f;
            private const int MaxAdds = 8;

            private struct TrackedAdd
            {
                public ulong EntityId;
                public float InitRot;
                public float PrevRot;
                public bool RotationDone;
                public Vector2 FinalPos;
                public float FinalRot;
            }

            private readonly TrackedAdd[] _adds = new TrackedAdd[MaxAdds];
            private int _count;
            private float _activation;

            public ConformityAddsComponent(EncounterModule module) : base(module) { }

            public override void Reset()
            {
                _count = 0;
                _activation = 0f;
            }

            public override void RegisterOwnedIds(IMechanicSink sink) => sink.RegisterOwnedActionId(Conformity1);

            public override void OnStatusGain(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
            {
                if (status.StatusId != QueensOrdersStatus || _count >= MaxAdds)
                    return;
                _adds[_count++] = new TrackedAdd { EntityId = actor.EntityId, InitRot = actor.FacingRad, PrevRot = actor.FacingRad };
            }

            public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (_count != 0 && cast.ActionId == Conformity1)
                {
                    _activation = 0f;
                    var last = _count - 1;
                    for (var i = 0; i < last; i++)
                        _adds[i] = _adds[i + 1];
                    _count = last;
                }
            }

            public override void Update(in EncounterWorldView world)
            {
                if (_count == 0)
                    return;
                for (var i = 0; i < _count; i++)
                {
                    ref var add = ref _adds[i];
                    if (add.RotationDone)
                        continue;
                    if (_activation <= 0f)
                        _activation = world.NowSec + 5.5f;
                    if (!world.TryFindActor(add.EntityId, out var actor))
                        continue;
                    var deltaInit = MathF.Abs(MechanicsMath.AngleDelta(actor.FacingRad, add.InitRot));
                    var deltaPrev = MathF.Abs(MechanicsMath.AngleDelta(actor.FacingRad, add.PrevRot));
                    if (deltaInit > 0.1f && deltaPrev < 0.001f)
                    {
                        add.RotationDone = true;
                        add.FinalPos = actor.PosXZ;
                        add.FinalRot = actor.FacingRad;
                    }
                    add.PrevRot = actor.FacingRad;
                }
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (_count == 0)
                    return;
                var center = Module.CurrentBounds.CenterXZ;
                for (var i = 0; i < _count; i++)
                {
                    ref readonly var add = ref _adds[i];
                    if (!add.RotationDone)
                        continue;
                    var dir = MechanicsMath.DirectionFromFacing(add.FinalRot);
                    var hitDist = RayCircleDistance(add.FinalPos - center, dir, 25f);
                    if (hitDist <= 0f)
                        continue;
                    var edgePos = add.FinalPos + dir * hitDist;
                    var coneAngle = MechanicsMath.FacingFromDirection(center - edgePos);
                    for (var j = 0; j < 8; j++)
                    {
                        var compass = j * 0.7853982f - MathF.PI;
                        if (MathF.Abs(MechanicsMath.AngleDelta(coneAngle, compass)) <= 0.3490659f)
                        {
                            var finalPos = center + MechanicsMath.DirectionFromFacing(compass + MathF.PI) * 25f;
                            var finalFacing = MechanicsMath.FacingFromDirection(center - finalPos);
                            var spec = HazardSpec.Cone(finalPos, finalFacing, 50f, HalfAngle, world.NowSec, _activation > 0f ? _activation : world.NowSec + 5.5f, id: Conformity1 + (uint)i, actionId: Conformity1);
                            sink.SubmitHazard(in spec);
                            break;
                        }
                    }
                }
            }

            private static float RayCircleDistance(Vector2 offset, Vector2 dir, float radius)
            {
                var b = Vector2.Dot(offset, dir);
                var c = offset.LengthSquared() - radius * radius;
                var disc = b * b - c;
                if (disc < 0f)
                    return -1f;
                return -b + MathF.Sqrt(disc);
            }
        }

        private sealed class ArachnidFunnelComponent : EncounterComponent
        {
            private const uint WebBoss = 50369u;
            private const uint WebAdd = 50370u;
            private const uint Funnel = 50371u;
            private const uint Funnel1 = 50372u;
            private const int MaxChain = 12;

            private readonly ulong[] _chain = new ulong[MaxChain];
            private int _count;
            private float _activation;

            public ArachnidFunnelComponent(EncounterModule module) : base(module) { }

            public override void Reset()
            {
                _count = 0;
                _activation = 0f;
            }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(WebBoss);
                sink.RegisterOwnedActionId(WebAdd);
                sink.RegisterOwnedActionId(Funnel);
                sink.RegisterOwnedActionId(Funnel1);
            }

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == WebBoss && cast.TargetEntityId != 0UL && _count + 2 <= MaxChain)
                {
                    _chain[_count++] = caster.EntityId;
                    _chain[_count++] = cast.TargetEntityId;
                }
                else if (cast.ActionId == Funnel)
                {
                    _activation = cast.EndSec > nowSec ? cast.EndSec : nowSec + 5f;
                }
            }

            public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == WebAdd && cast.TargetEntityId != 0UL && _count < MaxChain)
                {
                    _chain[_count++] = cast.TargetEntityId;
                }
                else if (_count != 0 && cast.ActionId is Funnel or Funnel1)
                {
                    var last = _count - 1;
                    for (var i = 0; i < last; i++)
                        _chain[i] = _chain[i + 1];
                    _count = last;
                    if (_count == 1)
                        _count = 0;
                }
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (_count < 2)
                    return;
                var segs = _count - 1;
                if (segs > 2)
                    segs = 2;
                for (var i = 0; i < segs; i++)
                {
                    if (!world.TryFindActor(_chain[i], out var src) || !world.TryFindActor(_chain[i + 1], out var dst))
                        continue;
                    var delta = dst.PosXZ - src.PosXZ;
                    var len = delta.Length();
                    if (len < 0.2f)
                        continue;
                    var rot = MechanicsMath.FacingFromDirection(delta);
                    var endSec = (_activation > 0f ? _activation : world.NowSec + 5f) + i * 1.4f;
                    var spec = HazardSpec.Rect(src.PosXZ, rot, len, 10f, world.NowSec, endSec, id: Funnel + (uint)i, dangerWeight: i == 0 ? 1.2f : 0.8f, actionId: Funnel);
                    sink.SubmitHazard(in spec);
                }
            }
        }
    }

    private sealed class CE201ABeastUnleashedModule : EncounterModule
    {
        public CE201ABeastUnleashedModule()
            : base(ArenaBoundsSpec.Rect(new Vector2(238f, 352f), 20f, 20f))
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            // Source: Dawntrail/Foray/CriticalEngagement/CE201ABeastUnleashed.cs
            var ruby = new RubyReflectionComponent(this);
            ActivatePersistentComponent(ruby);
            ActivatePersistentComponent(new TopazRayComponent(this, ruby));
            ActivatePersistentComponent(new TailToClawComponent(this, ruby));
            ActivatePersistentComponent(new SpinebreakingStampedeComponent(this));
            ActivatePersistentComponent(new DelayedRaidwideComponent(this, 48284u, 50637u, 0.7f));
            ActivatePersistentComponent(new CombatHintsComponent(this, [
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 48298u, StatusId = 0u, Severity = 3, HintCode = "raidwide" },
            ]));
        }

        private sealed class RubyReflectionComponent : EncounterComponent
        {
            private const uint TopazStoneOid = 0x4C50u;
            private const uint Outline1Oid = 0x1EC045u;
            private const uint Outline2Oid = 0x1EC046u;
            private const int MaxCells = 16;

            public readonly Vector2[] StonePositions = new Vector2[16];
            public readonly float[] StoneRotations = new float[16];
            public readonly ulong[] StoneIds = new ulong[16];
            public int StoneCount;

            private readonly Vector2[] _cellCenters = new Vector2[MaxCells];
            private readonly float[] _cellHalfSizes = new float[MaxCells];
            private readonly float[] _cellEnds = new float[MaxCells];
            public int ActiveCellCount;
            public bool InterceptActive;

            private static readonly Vector2[] Quadrants = [new(228f, 342f), new(248f, 342f), new(228f, 362f), new(248f, 362f)];

            // Four L-shaped cell groups relative to center (238, 352) for Reflection1 (0x01000200) and Reflection2 (0x00100020).
            private static readonly int[][] Ref1Groups =
            [
                [0, 1, 5, 9],
                [4, 8, 12, 13],
                [2, 3, 7, 11],
                [6, 10, 14, 15]
            ];
            private static readonly int[][] Ref2Groups =
            [
                [0, 4, 5, 6],
                [1, 2, 3, 7],
                [8, 12, 13, 14],
                [9, 10, 11, 15]
            ];

            public RubyReflectionComponent(EncounterModule module) : base(module) { }

            public override void Reset()
            {
                StoneCount = 0;
                ActiveCellCount = 0;
                InterceptActive = false;
            }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(48285u);
                sink.RegisterOwnedActionId(48286u);
                sink.RegisterOwnedActionId(48287u);
            }

            public override void OnActorPlayActionTimeline(in EncounterActor actor, ushort timelineId, float nowSec)
            {
                if (actor.DataId == TopazStoneOid && timelineId == 0x2489 && StoneCount < StoneIds.Length)
                {
                    StoneIds[StoneCount] = actor.EntityId;
                    StonePositions[StoneCount] = actor.PosXZ;
                    StoneRotations[StoneCount] = actor.FacingRad;
                    StoneCount++;
                }
            }

            public override void OnActorEAnim(in EncounterActor actor, ushort param1, ushort param2, float nowSec)
            {
                var state = ((uint)param1 << 16) | param2;
                var center = Module.CurrentBounds.CenterXZ;
                if (actor.DataId == Outline1Oid && state == 0x00010002u)
                {
                    InterceptActive = true;
                    var act = nowSec + 11.8f;
                    for (var i = 0; i < StoneCount; i++)
                    {
                        var pos = StonePositions[i];
                        var backPos = pos - MechanicsMath.DirectionFromFacing(StoneRotations[i]) * 3f;
                        for (var q = 0; q < Quadrants.Length; q++)
                        {
                            var quad = Quadrants[q];
                            if (InSquare(pos, quad, 10f) && !InSquare(backPos, quad, 10f) && ActiveCellCount < MaxCells)
                            {
                                _cellCenters[ActiveCellCount] = quad;
                                _cellHalfSizes[ActiveCellCount] = 10f;
                                _cellEnds[ActiveCellCount] = act;
                                ActiveCellCount++;
                            }
                        }
                    }
                }
                else if (actor.DataId == Outline2Oid && state is 0x00100020u or 0x01000200u)
                {
                    InterceptActive = true;
                    var act = nowSec + 14.8f;
                    var groups = state == 0x00100020u ? Ref2Groups : Ref1Groups;
                    var dir = MechanicsMath.DirectionFromFacing(actor.FacingRad);
                    for (var g = 0; g < groups.Length; g++)
                    {
                        var grp = groups[g];
                        var triggered = false;
                        for (var s = 0; s < StoneCount && !triggered; s++)
                        {
                            var pos = StonePositions[s];
                            var back = pos - MechanicsMath.DirectionFromFacing(StoneRotations[s]) * 3f;
                            var inNow = false;
                            var inBack = false;
                            for (var k = 0; k < grp.Length; k++)
                            {
                                var cell = RotatedCellCenter(center, grp[k], dir);
                                if (InSquare(pos, cell, 5f)) inNow = true;
                                if (InSquare(back, cell, 5f)) inBack = true;
                            }
                            if (inNow && !inBack)
                                triggered = true;
                        }
                        if (triggered)
                        {
                            for (var k = 0; k < grp.Length && ActiveCellCount < MaxCells; k++)
                            {
                                _cellCenters[ActiveCellCount] = RotatedCellCenter(center, grp[k], dir);
                                _cellHalfSizes[ActiveCellCount] = 5f;
                                _cellEnds[ActiveCellCount] = act;
                                ActiveCellCount++;
                            }
                        }
                    }
                }
            }

            public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId is 48285u or 48286u or 48287u)
                    ActiveCellCount = 0;
            }

            public bool OverlapsCircle(Vector2 circleCenter, float radius)
            {
                for (var i = 0; i < ActiveCellCount; i++)
                {
                    var hs = _cellHalfSizes[i];
                    var rel = circleCenter - _cellCenters[i];
                    var cx = Math.Clamp(rel.X, -hs, hs);
                    var cz = Math.Clamp(rel.Y, -hs, hs);
                    var dx = rel.X - cx;
                    var dz = rel.Y - cz;
                    if (dx * dx + dz * dz <= radius * radius)
                        return true;
                }
                return false;
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                for (var i = 0; i < ActiveCellCount; i++)
                {
                    var hs = _cellHalfSizes[i];
                    var spec = HazardSpec.Rect(_cellCenters[i], 0f, hs, hs, world.NowSec, _cellEnds[i], backLengthYalms: hs, id: 48287u + (uint)i, actionId: 48287u);
                    sink.SubmitHazard(in spec);
                }
            }

            private static Vector2 RotatedCellCenter(Vector2 center, int cellIdx, Vector2 rotDir)
            {
                var lx = -15f + 10f * (cellIdx & 3);
                var lz = -15f + 10f * (cellIdx >> 2);
                // BMR Transform(default, rubyRot.ToDirection()) rotates (x, z) by (dir.Z, dir.X).
                var rx = lx * rotDir.Y + lz * rotDir.X;
                var rz = -lx * rotDir.X + lz * rotDir.Y;
                return center + new Vector2(rx, rz);
            }

            private static bool InSquare(Vector2 p, Vector2 center, float halfSize)
            {
                var d = p - center;
                return MathF.Abs(d.X) <= halfSize && MathF.Abs(d.Y) <= halfSize;
            }
        }

        private sealed class TopazRayComponent : EncounterComponent
        {
            private const uint Ray1 = 48281u;
            private const uint Ray2 = 48282u;
            private readonly RubyReflectionComponent _ruby;
            private readonly TimedHazard[] _aoes = new TimedHazard[16];
            private readonly uint[] _actionIds = new uint[16];
            private int _count;

            public TopazRayComponent(EncounterModule module, RubyReflectionComponent ruby) : base(module)
            {
                _ruby = ruby;
            }

            public override void Reset() => _count = 0;

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(Ray1);
                sink.RegisterOwnedActionId(Ray2);
            }

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId is not (Ray1 or Ray2) || _count >= _aoes.Length)
                    return;
                var origin = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
                var act = cast.EndSec > nowSec ? cast.EndSec : nowSec + 3f;
                var useCell = _ruby.InterceptActive && _ruby.OverlapsCircle(origin, 4f);
                _actionIds[_count] = cast.ActionId;
                _aoes[_count++] = new TimedHazard
                {
                    OriginXZ = useCell ? CellCenter(Module.CurrentBounds.CenterXZ, origin) : origin,
                    Param1 = useCell ? 5f : 4f,
                    Param2 = useCell ? 1f : 0f,
                    ActivationSec = act,
                    Id = cast.ActionId + (uint)_count
                };
            }

            public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId is Ray1 or Ray2)
                {
                    _ruby.StoneCount = 0;
                    _ruby.InterceptActive = false;
                    _count = 0;
                }
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                for (var i = 0; i < _count; i++)
                {
                    ref readonly var a = ref _aoes[i];
                    var spec = a.Param2 > 0.5f
                        ? HazardSpec.Rect(a.OriginXZ, 0f, 5f, 5f, world.NowSec, a.ActivationSec, backLengthYalms: 5f, id: a.Id, actionId: _actionIds[i])
                        : HazardSpec.Circle(a.OriginXZ, a.Param1, world.NowSec, a.ActivationSec, id: a.Id, actionId: _actionIds[i]);
                    sink.SubmitHazard(in spec);
                }
            }

            private static Vector2 CellCenter(Vector2 arenaCenter, Vector2 pos)
            {
                var off = pos - arenaCenter;
                var ix = CoordIndex(off.X);
                var iz = CoordIndex(off.Y);
                return arenaCenter + new Vector2(-15f + 10f * ix, -15f + 10f * iz);
            }

            private static int CoordIndex(float c) => c < -10f ? 0 : c < 0f ? 1 : c < 10f ? 2 : 3;
        }

        private sealed class TailToClawComponent : EncounterComponent
        {
            private const uint TailToClaw = 48295u;
            private const uint TailToClaw1 = 48297u;
            private const uint ClawToTail = 48294u;
            private const uint ClawToTail1 = 48296u;
            private const float Range = 45f;
            private const float HalfAngle = 1.5707964f;

            private readonly RubyReflectionComponent _ruby;
            private readonly TimedHazard[] _aoes = new TimedHazard[2];
            private int _count;

            public TailToClawComponent(EncounterModule module, RubyReflectionComponent ruby) : base(module)
            {
                _ruby = ruby;
            }

            public override void Reset() => _count = 0;

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(TailToClaw);
                sink.RegisterOwnedActionId(TailToClaw1);
                sink.RegisterOwnedActionId(ClawToTail);
                sink.RegisterOwnedActionId(ClawToTail1);
            }

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId is not (TailToClaw or ClawToTail))
                    return;
                var loc = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
                var rot = cast.RotationRad;
                var act = cast.EndSec > nowSec ? cast.EndSec : nowSec + 6f;
                _aoes[0] = new TimedHazard { OriginXZ = loc, FacingRad = rot, ActivationSec = act, Id = cast.ActionId };
                _aoes[1] = new TimedHazard { OriginXZ = loc - 5f * MechanicsMath.DirectionFromFacing(rot), FacingRad = MechanicsMath.NormalizeSignedAngle(rot + MathF.PI), ActivationSec = act + 3.1f, Id = cast.ActionId + 100u };
                _count = 2;
            }

            public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (_count == 0 || cast.ActionId is not (TailToClaw or TailToClaw1 or ClawToTail or ClawToTail1))
                    return;
                var prev = _count;
                RemoveFirst(_aoes, ref _count);
                if (prev == 2 && _count == 1)
                    _aoes[0].OriginXZ -= 5f * MechanicsMath.DirectionFromFacing(_aoes[0].FacingRad);
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (_ruby.ActiveCellCount != 0)
                    return;
                for (var i = 0; i < _count; i++)
                {
                    ref readonly var a = ref _aoes[i];
                    var spec = HazardSpec.Cone(a.OriginXZ, a.FacingRad, Range, HalfAngle, world.NowSec, a.ActivationSec, id: a.Id, dangerWeight: i == 0 ? 1.2f : 0.8f, actionId: a.Id is TailToClaw or ClawToTail ? a.Id : a.Id == TailToClaw + 100u ? TailToClaw1 : ClawToTail1);
                    sink.SubmitHazard(in spec);
                }
            }
        }

        private sealed class SpinebreakingStampedeComponent : EncounterComponent
        {
            private const uint MidVisual = 48289u;
            private const uint MidHit = 49507u;
            private const uint CircleVisual = 48288u;
            private const uint CircleHit = 49506u;

            private bool _hasMid;
            private float _midRot;
            private float _midAct;
            private bool _hasCircle;
            private Vector2 _circleOrigin;
            private float _circleAct;

            public SpinebreakingStampedeComponent(EncounterModule module) : base(module) { }

            public override void Reset()
            {
                _hasMid = false;
                _hasCircle = false;
            }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(MidVisual);
                sink.RegisterOwnedActionId(MidHit);
                sink.RegisterOwnedActionId(CircleVisual);
                sink.RegisterOwnedActionId(CircleHit);
            }

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == MidVisual)
                {
                    _hasMid = true;
                    _midRot = cast.RotationRad;
                    _midAct = (cast.EndSec > nowSec ? cast.EndSec : nowSec + 2.5f) + 5.1f;
                }
                else if (cast.ActionId == CircleVisual)
                {
                    _hasCircle = true;
                    _circleOrigin = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
                    _circleAct = (cast.EndSec > nowSec ? cast.EndSec : nowSec + 2.5f) + 6.1f;
                }
            }

            public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == MidHit)
                    _hasMid = false;
                else if (cast.ActionId == CircleHit)
                    _hasCircle = false;
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (_hasMid)
                {
                    if (!world.HasKnockbackImmunity(world.Player.EntityId))
                    {
                        var center = Module.CurrentBounds.CenterXZ;
                        sink.SubmitKinematicsOverride(new KinematicsSpec
                        {
                            Kind = KinematicsKind.Knockback,
                            OriginXZ = center,
                            DirectionRad = _midRot,
                            DistanceYalms = 15f,
                            IsRadial = false,
                            IsSplitLeftRight = true,
                            ImmuneCanNegate = true,
                            StartSec = world.NowSec,
                            EndSec = _midAct,
                            TargetPartyMask = PartyBitMask.All8
                        });
                        if (_hasCircle)
                        {
                            sink.SubmitGoal(new GoalHintSpec
                            {
                                Kind = GoalHintKind.PointAnchor,
                                TargetXZ = _circleOrigin,
                                RadiusYalms = 5f,
                                Weight = 5f,
                                StartSec = world.NowSec,
                                EndSec = _midAct,
                                KnockbackDependent = true
                            });
                        }
                    }
                    else if (_hasCircle && !world.HasKnockbackImmunity(world.Player.EntityId, MathF.Max(0f, _circleAct - world.NowSec)))
                    {
                        sink.SubmitKinematicsOverride(new KinematicsSpec
                        {
                            Kind = KinematicsKind.Knockback,
                            OriginXZ = _circleOrigin,
                            DistanceYalms = 30f,
                            IsRadial = true,
                            ImmuneCanNegate = true,
                            StartSec = world.NowSec,
                            EndSec = _circleAct,
                            TargetPartyMask = PartyBitMask.All8
                        });
                    }
                }
                else if (_hasCircle && !world.HasKnockbackImmunity(world.Player.EntityId))
                {
                    sink.SubmitKinematicsOverride(new KinematicsSpec
                    {
                        Kind = KinematicsKind.Knockback,
                        OriginXZ = _circleOrigin,
                        DistanceYalms = 30f,
                        IsRadial = true,
                        ImmuneCanNegate = true,
                        StartSec = world.NowSec,
                        EndSec = _circleAct,
                        TargetPartyMask = PartyBitMask.All8
                    });
                }
            }
        }
    }
}
