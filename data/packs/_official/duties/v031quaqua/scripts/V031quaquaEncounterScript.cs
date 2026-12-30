using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.V031quaqua;

/// <summary>
/// Encounter script for Variant V3 Aloalo Island (Territory 1176, CFC 961).
/// Verified against BossModReborn Endwalker/Variant/V3AloaloIsland/*.cs.
/// </summary>
public sealed class V031quaquaEncounterScript : MultiBossEncounterScript
{
    public const string Key = "v031quaqua";
    public const uint MapTerritoryId = 1176u;

    private const float DegToRad = MathF.PI / 180f;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public V031quaquaEncounterScript()
    {
        RegisterBoss(new V034StaticeModule(), [0x4050u]);
        RegisterBoss(new V031QuaquaModule(), [0x40BAu]);
        RegisterBoss(new V032KetudukeModule(), [0x4091u]);
        RegisterBoss(new V035LoquloquiModule(), [0x3FD6u]);
        RegisterBoss(new V033TheLalaModule(), [0x4039u]);
    }

    private static float CalcStart(float nowSec, float endSec, float leadSec = 0.35f) =>
        MathF.Max(nowSec, endSec - leadSec);

    private static float CalcEnd(in ActorCastInfo cast, float nowSec, float defaultDurationSec) =>
        cast.EndSec > nowSec ? cast.EndSec : nowSec + defaultDurationSec;

    private static PartyBitMask SelfMask(in EncounterWorldView world) =>
        world.PlayerSlot >= 0 ? PartyBitMask.FromSlot(world.PlayerSlot) : PartyBitMask.All8;

    private static Vector2 OrthoL(Vector2 dir) => new(dir.Y, -dir.X);

    private static bool AlmostEqual(Vector2 a, Vector2 b, float tol) =>
        Vector2.DistanceSquared(a, b) <= tol * tol;

    private struct TetherPair
    {
        public ulong SourceId;
        public ulong TargetId;
        public uint TetherId;
    }

    // -------------------------------------------------------------------------
    // Boss 1: Statice (0x4050)
    // -------------------------------------------------------------------------
    private sealed class V034StaticeModule : EncounterModule
    {
        private static readonly Vector2 ArenaCenterXZ = new(650f, -833f);
        private const float ArenaRadius = 20f;

        public V034StaticeModule()
            : base(ArenaBoundsSpec.Circle(ArenaCenterXZ, ArenaRadius))
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new HiddenMineComponent(this));
            ActivatePersistentComponent(new SurpriseBalloonComponent(this));
            ActivatePersistentComponent(new TrickReloadComponent(this));
            ActivatePersistentComponent(new FireSpreadComponent(this));
            ActivatePersistentComponent(new WhoopeeCushionComponent(this));
            ActivatePersistentComponent(new SurprisingMissileComponent(this));
            ActivatePersistentComponent(new SurprisingWeaponComponent(this));
            ActivatePersistentComponent(new JackInTheBoxComponent(this));

            ActivatePersistentComponent(new SimpleAoeComponent(this, 35136u, HazardShape.Rect, 45f, 4f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 3f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 35135u, HazardShape.Donut, 12f, 6f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 3f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 35131u, HazardShape.Circle, 15f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 4f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 35129u, HazardShape.Circle, 5f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 3f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 35116u, HazardShape.Cone, 40f, 30f * DegToRad, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 6f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 35120u, HazardShape.Rect, 40f, 1f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 4.5f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 35122u, HazardShape.Circle, 4f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 7f));
            ActivatePersistentComponent(new CombatHintsComponent(this, [
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 35142u, StatusId = 0u, Severity = 3, HintCode = "fair_flight" },
                new CombatHintRule { Kind = CombatHintKind.TankBuster, ActionId = 35112u, StatusId = 0u, Severity = 4, HintCode = "shocking_abandon" },
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 35113u, StatusId = 0u, Severity = 3, HintCode = "aero_iv" },
            ]));
        }

        private sealed class HiddenMineComponent : EncounterComponent
        {
            private const uint OidMine = 0x4054u;
            private const uint AidHiddenMine = 35117u;
            private bool _active = true;

            public HiddenMineComponent(EncounterModule module) : base(module) { }

            public override void Reset() => _active = true;

            public override void RegisterOwnedIds(IMechanicSink sink) => sink.RegisterOwnedActionId(AidHiddenMine);

            public override void OnActorDestroyed(in EncounterActor actor, float nowSec)
            {
                if (actor.DataId == OidMine)
                    _active = false;
            }

            public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == AidHiddenMine)
                    _active = false;
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (!_active)
                    return;
                sink.SubmitHazard(HazardSpec.Circle(
                    ArenaCenterXZ, 5f, world.NowSec, world.NowSec + 1f,
                    HazardCertainty.DeterministicStatic, 0UL, AidHiddenMine, dangerWeight: 2f, actionId: AidHiddenMine));
            }
        }

        private sealed class SurpriseBalloonComponent : EncounterComponent
        {
            private const uint AidPop = 35119u;
            private const uint AidFourTonzeWeight = 35122u;
            private const float KnockbackDistance = 13f;
            private const float StandOffset = 3f;
            private const float WeightRadius = 4.5f;
            private const int MaxWeights = 16;

            private struct WeightEntry
            {
                public ulong CasterId;
                public Vector2 PosXZ;
                public float EndSec;
            }

            private bool _popActive;
            private Vector2 _popOrigin;
            private float _popStartSec;
            private float _popEndSec;
            private readonly WeightEntry[] _weights = new WeightEntry[MaxWeights];
            private int _weightCount;

            public SurpriseBalloonComponent(EncounterModule module) : base(module) { }

            public override void Reset()
            {
                _popActive = false;
                Array.Clear(_weights, 0, _weightCount);
                _weightCount = 0;
            }

            public override void RegisterOwnedIds(IMechanicSink sink) => sink.RegisterOwnedActionId(AidPop);

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == AidPop)
                {
                    _popActive = true;
                    _popOrigin = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
                    _popStartSec = nowSec;
                    _popEndSec = CalcEnd(in cast, nowSec, 5f);
                }
                else if (cast.ActionId == AidFourTonzeWeight && _weightCount < MaxWeights)
                {
                    _weights[_weightCount++] = new WeightEntry
                    {
                        CasterId = caster.EntityId,
                        PosXZ = cast.HasLocation ? cast.LocationXZ : caster.PosXZ,
                        EndSec = CalcEnd(in cast, nowSec, 7f)
                    };
                }
            }

            public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == AidPop)
                {
                    _popActive = false;
                }
                else if (cast.ActionId == AidFourTonzeWeight)
                {
                    for (var i = _weightCount - 1; i >= 0; i--)
                    {
                        if (_weights[i].CasterId == caster.EntityId)
                            RemoveWeightAt(i);
                    }
                }
            }

            public override void Update(in EncounterWorldView world)
            {
                if (_popActive && world.NowSec > _popEndSec + 0.15f)
                    _popActive = false;

                for (var i = _weightCount - 1; i >= 0; i--)
                {
                    if (world.NowSec > _weights[i].EndSec + 0.25f)
                        RemoveWeightAt(i);
                }
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (!_popActive)
                    return;

                sink.SubmitKinematicsOverride(new KinematicsSpec
                {
                    Kind = KinematicsKind.Knockback,
                    OriginXZ = _popOrigin,
                    DistanceYalms = KnockbackDistance,
                    StartSec = _popStartSec,
                    EndSec = _popEndSec,
                    IsRadial = true,
                    ImmuneCanNegate = true,
                    TargetPartyMask = PartyBitMask.All8
                });

                var aim = SafeAim(_popOrigin);
                var stand = _popOrigin + aim * StandOffset;
                sink.SubmitGoal(new GoalHintSpec
                {
                    Kind = GoalHintKind.PointAnchor,
                    TargetXZ = stand,
                    RadiusYalms = 1.5f,
                    TargetPartyMask = SelfMask(in world),
                    Weight = 8f,
                    StartSec = world.NowSec,
                    EndSec = _popEndSec,
                    DeadbandYalms = 0.5f,
                    IsMandatory = true,
                    KnockbackDependent = true
                });
            }

            private Vector2 SafeAim(Vector2 origin)
            {
                var best = new Vector2(0f, 1f);
                var bestScore = float.MinValue;
                for (var i = 0; i < 36; i++)
                {
                    var dir = MechanicsMath.DirectionFromFacing((i * 10f) * DegToRad);
                    var dest = origin + dir * (StandOffset + KnockbackDistance);
                    var distFromCenter = (dest - ArenaCenterXZ).Length();
                    if (distFromCenter >= ArenaRadius - 0.5f)
                        continue;

                    var clear = ArenaRadius - distFromCenter - 1.5f;
                    for (var w = 0; w < _weightCount; w++)
                    {
                        var wd = (dest - _weights[w].PosXZ).Length() - WeightRadius;
                        if (wd < clear)
                            clear = wd;
                    }

                    if (clear > bestScore)
                    {
                        bestScore = clear;
                        best = dir;
                    }
                }
                return best;
            }

            private void RemoveWeightAt(int idx)
            {
                var rem = _weightCount - idx - 1;
                if (rem > 0)
                    Array.Copy(_weights, idx + 1, _weights, idx, rem);
                _weights[--_weightCount] = default;
            }
        }

        private sealed class TrickReloadComponent : EncounterComponent
        {
            private const uint AidTrickReload = 35114u;
            private const uint AidMisload = 35110u;
            private const uint AidLockedAndLoaded = 35109u;
            private const uint AidTriggerHappyVisual = 35115u;
            private const uint AidTriggerHappyAoe = 35116u;
            private const uint AidTriggerHappyFake = 35206u;

            private byte _safeLoadsMask;
            private int _numLoads;
            private bool _showHint;
            private string _cachedLabel = string.Empty;

            public TrickReloadComponent(EncounterModule module) : base(module) { }

            public override void Reset()
            {
                _safeLoadsMask = 0;
                _numLoads = 0;
                _showHint = false;
                _cachedLabel = string.Empty;
            }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(AidTrickReload);
                sink.RegisterOwnedActionId(AidMisload);
                sink.RegisterOwnedActionId(AidLockedAndLoaded);
                sink.RegisterOwnedActionId(AidTriggerHappyVisual);
                sink.RegisterOwnedActionId(AidTriggerHappyFake);
            }

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == AidTrickReload)
                {
                    _safeLoadsMask = 0;
                    _numLoads = 0;
                    _showHint = true;
                    _cachedLabel = string.Empty;
                }
            }

            public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == AidTriggerHappyVisual)
                    _showHint = false;
            }

            public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                switch (cast.ActionId)
                {
                    case AidMisload:
                        if (_numLoads < 8)
                            _safeLoadsMask |= (byte)(1 << _numLoads);
                        _numLoads++;
                        RebuildLabel();
                        break;
                    case AidLockedAndLoaded:
                        _numLoads++;
                        RebuildLabel();
                        break;
                    case AidTriggerHappyAoe:
                    case AidTriggerHappyFake:
                        _showHint = false;
                        break;
                }
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (!_showHint || _numLoads == 0 || _cachedLabel.Length == 0)
                    return;

                sink.SubmitRadarMarker(new RadarMarkerSpec
                {
                    Id = 0x340100u,
                    Kind = RadarMarkerKind.TextHint,
                    PosXZ = ArenaCenterXZ,
                    RadiusYalms = 1f,
                    Label = _cachedLabel
                });
            }

            private void RebuildLabel()
            {
                var len = _numLoads > 6 ? _numLoads : 6;
                Span<char> buf = stackalloc char[len];
                for (var i = 0; i < len; i++)
                {
                    buf[i] = i >= _numLoads
                        ? '?'
                        : ((_safeLoadsMask & (1 << i)) != 0 ? 'X' : 'O');
                }
                _cachedLabel = new string(buf);
            }
        }

        private sealed class FireSpreadComponent : EncounterComponent
        {
            private const uint OidBallOfFire = 0x4055u;
            private const uint AidFireSpreadVisual = 35201u;
            private const uint AidFireSpreadFirst = 35125u;
            private const uint AidFireSpreadFirstShort = 35124u;
            private const uint AidFireSpreadRest = 35319u;
            private const uint AidFireSpreadRestShort = 35318u;
            private const uint IconRotateCw = 156u;
            private const uint IconRotateCcw = 157u;
            private const int MaxSequences = 8;
            private const int MaxBalls = 8;
            private const int MaxShown = 3;
            private const int TotalExplosions = 12;

            private struct Sequence
            {
                public Vector2 Pivot;
                public float Along;
                public float NextRotation;
                public int RemainingExplosions;
                public float NextActivation;
                public float Length;
                public uint BaseId;
            }

            private struct BallEntry
            {
                public ulong EntityId;
                public Vector2 PosXZ;
                public bool Alive;
            }

            private readonly Sequence[] _sequences = new Sequence[MaxSequences];
            private int _seqCount;
            private readonly BallEntry[] _balls = new BallEntry[MaxBalls];
            private int _ballCount;
            private float _incrementRad;
            private uint _nextId = 1u;

            public FireSpreadComponent(EncounterModule module) : base(module) { }

            public override void Reset()
            {
                Array.Clear(_sequences, 0, _seqCount);
                _seqCount = 0;
                Array.Clear(_balls, 0, _ballCount);
                _ballCount = 0;
                _incrementRad = 0f;
                _nextId = 1u;
            }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(AidFireSpreadVisual);
                sink.RegisterOwnedActionId(AidFireSpreadFirst);
                sink.RegisterOwnedActionId(AidFireSpreadFirstShort);
                sink.RegisterOwnedActionId(AidFireSpreadRest);
                sink.RegisterOwnedActionId(AidFireSpreadRestShort);
                sink.RegisterOwnedHeadmarkerId(IconRotateCw);
                sink.RegisterOwnedHeadmarkerId(IconRotateCcw);
            }

            public override void OnActorCreated(in EncounterActor actor, float nowSec)
            {
                if (actor.DataId == OidBallOfFire)
                    UpsertBall(actor.EntityId, actor.PosXZ, true);
            }

            public override void OnActorDeath(in EncounterActor actor, float nowSec)
            {
                if (actor.DataId == OidBallOfFire)
                    UpsertBall(actor.EntityId, actor.PosXZ, false);
            }

            public override void OnActorDestroyed(in EncounterActor actor, float nowSec)
            {
                if (actor.DataId != OidBallOfFire)
                    return;

                RemoveBall(actor.EntityId);
                for (var i = _seqCount - 1; i >= 0; i--)
                {
                    if (AlmostEqual(_sequences[i].Pivot, actor.PosXZ, 3f))
                        RemoveSequenceAt(i);
                }

                var anyAlive = false;
                for (var i = 0; i < _ballCount; i++)
                {
                    if (_balls[i].Alive)
                    {
                        anyAlive = true;
                        break;
                    }
                }
                if (!anyAlive)
                {
                    Array.Clear(_sequences, 0, _seqCount);
                    _seqCount = 0;
                    _incrementRad = 0f;
                }
            }

            public override void OnEventIcon(in EncounterActor actor, uint iconId, ulong targetEntityId, float nowSec)
            {
                if (actor.DataId != OidBallOfFire)
                    return;
                if (iconId == IconRotateCw)
                    _incrementRad = -10f * DegToRad;
                else if (iconId == IconRotateCcw)
                    _incrementRad = 10f * DegToRad;
            }

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                var len = cast.ActionId switch
                {
                    AidFireSpreadFirst => 12f,
                    AidFireSpreadFirstShort => 5f,
                    _ => 0f
                };
                if (len == 0f || _seqCount >= MaxSequences)
                    return;

                var loc = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
                var pivot = loc;
                var bestDistSq = float.MaxValue;
                for (var i = 0; i < _ballCount; i++)
                {
                    if (!_balls[i].Alive)
                        continue;
                    var dSq = Vector2.DistanceSquared(_balls[i].PosXZ, loc);
                    if (dSq < bestDistSq)
                    {
                        bestDistSq = dSq;
                        pivot = _balls[i].PosXZ;
                    }
                }

                var along = len < 6f ? 0f : (loc - pivot).Length();
                _sequences[_seqCount++] = new Sequence
                {
                    Pivot = pivot,
                    Along = along,
                    NextRotation = cast.RotationRad,
                    RemainingExplosions = TotalExplosions,
                    NextActivation = CalcEnd(in cast, nowSec, 8f),
                    Length = len,
                    BaseId = 0x340200u + (_nextId++ * 16u)
                };
            }

            public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                var len = cast.ActionId switch
                {
                    AidFireSpreadFirst or AidFireSpreadRest => 12f,
                    AidFireSpreadFirstShort or AidFireSpreadRestShort => 5f,
                    _ => 0f
                };
                if (len == 0f)
                    return;

                var rot = cast.RotationRad;
                var idx = FindSequence(len, rot);
                if (idx < 0)
                    return;

                ref var s = ref _sequences[idx];
                if (_incrementRad == 0f)
                {
                    var deltaDeg = MechanicsMath.AngleDelta(s.NextRotation, rot) * (180f / MathF.PI);
                    var absDeg = MathF.Abs(deltaDeg);
                    if (absDeg > 5f && absDeg < 20f)
                        _incrementRad = (deltaDeg > 0f ? 10f : -10f) * DegToRad;
                }

                s.RemainingExplosions--;
                if (s.RemainingExplosions <= 0)
                {
                    RemoveSequenceAt(idx);
                    return;
                }

                s.NextRotation = _incrementRad != 0f
                    ? MechanicsMath.NormalizeSignedAngle(rot + _incrementRad)
                    : rot;
                s.NextActivation = nowSec + 1.1f;
            }

            public override void Update(in EncounterWorldView world)
            {
                for (var i = 0; i < world.Actors.Length; i++)
                {
                    ref readonly var a = ref world.Actors[i];
                    if (a.DataId == OidBallOfFire)
                        UpsertBall(a.EntityId, a.PosXZ, !a.IsDead);
                }

                for (var i = _seqCount - 1; i >= 0; i--)
                {
                    if (world.NowSec > _sequences[i].NextActivation + 3f)
                        RemoveSequenceAt(i);
                }
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                for (var sIdx = 0; sIdx < _seqCount; sIdx++)
                {
                    ref readonly var s = ref _sequences[sIdx];
                    if (s.RemainingExplosions <= 0)
                        continue;

                    var rot = s.NextRotation;
                    var act = s.NextActivation;
                    var max = _incrementRad != 0f ? Math.Min(s.RemainingExplosions, MaxShown) : 1;
                    for (var i = 0; i < max; i++)
                    {
                        var origin = s.Pivot + s.Along * MechanicsMath.DirectionFromFacing(rot);
                        var weight = i == 0 ? 3f : 1.5f;
                        sink.SubmitHazard(HazardSpec.Rect(
                            origin, rot, s.Length, 2.5f, CalcStart(world.NowSec, act), act,
                            backLengthYalms: 0f, HazardCertainty.DeterministicStatic, 0UL,
                            s.BaseId + (uint)i, dangerWeight: weight));
                        rot = MechanicsMath.NormalizeSignedAngle(rot + _incrementRad);
                        act += 1.1f;
                    }
                }
            }

            private int FindSequence(float len, float rot)
            {
                var best = -1;
                var bestDiff = 0.35f;
                for (var i = 0; i < _seqCount; i++)
                {
                    if (MathF.Abs(_sequences[i].Length - len) > 0.1f)
                        continue;
                    var diff = MathF.Abs(MechanicsMath.AngleDelta(_sequences[i].NextRotation, rot));
                    if (diff < bestDiff)
                    {
                        bestDiff = diff;
                        best = i;
                    }
                }
                return best;
            }

            private void UpsertBall(ulong entityId, Vector2 posXZ, bool alive)
            {
                for (var i = 0; i < _ballCount; i++)
                {
                    if (_balls[i].EntityId == entityId)
                    {
                        _balls[i].PosXZ = posXZ;
                        _balls[i].Alive = alive;
                        return;
                    }
                }
                if (_ballCount < MaxBalls)
                    _balls[_ballCount++] = new BallEntry { EntityId = entityId, PosXZ = posXZ, Alive = alive };
            }

            private void RemoveBall(ulong entityId)
            {
                for (var i = _ballCount - 1; i >= 0; i--)
                {
                    if (_balls[i].EntityId == entityId)
                    {
                        var rem = _ballCount - i - 1;
                        if (rem > 0)
                            Array.Copy(_balls, i + 1, _balls, i, rem);
                        _balls[--_ballCount] = default;
                        return;
                    }
                }
            }

            private void RemoveSequenceAt(int idx)
            {
                var rem = _seqCount - idx - 1;
                if (rem > 0)
                    Array.Copy(_sequences, idx + 1, _sequences, idx, rem);
                _sequences[--_seqCount] = default;
            }
        }

        private sealed class WhoopeeCushionComponent : EncounterComponent
        {
            private const uint OidWhoopeeCushion = 0x1EB932u;
            private const uint AidFairFlight = 35142u;
            private const int MaxCushions = 8;

            private readonly Vector2[] _cushions = new Vector2[MaxCushions];
            private int _count;
            private float _activationSec;

            public WhoopeeCushionComponent(EncounterModule module) : base(module) { }

            public override void Reset()
            {
                _count = 0;
                _activationSec = 0f;
            }

            public override void RegisterOwnedIds(IMechanicSink sink) => sink.RegisterOwnedActionId(AidFairFlight);

            public override void OnActorCreated(in EncounterActor actor, float nowSec)
            {
                if (actor.DataId == OidWhoopeeCushion)
                    AddCushion(actor.PosXZ);
            }

            public override void OnActorDestroyed(in EncounterActor actor, float nowSec)
            {
                if (actor.DataId != OidWhoopeeCushion)
                    return;
                for (var i = _count - 1; i >= 0; i--)
                {
                    if (AlmostEqual(_cushions[i], actor.PosXZ, 1f))
                        RemoveAt(i);
                }
            }

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == AidFairFlight)
                    _activationSec = CalcEnd(in cast, nowSec, 8f);
            }

            public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == AidFairFlight)
                {
                    _count = 0;
                    _activationSec = 0f;
                }
            }

            public override void Update(in EncounterWorldView world)
            {
                for (var i = 0; i < world.Actors.Length; i++)
                {
                    ref readonly var a = ref world.Actors[i];
                    if (a.DataId == OidWhoopeeCushion)
                        AddCushion(a.PosXZ);
                }
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (_count == 0)
                    return;

                var bestIdx = 0;
                var bestDistSq = float.MaxValue;
                var playerPos = world.Player.PosXZ;
                for (var i = 0; i < _count; i++)
                {
                    sink.SubmitRadarMarker(new RadarMarkerSpec
                    {
                        Id = 0x340300u + (uint)i,
                        Kind = RadarMarkerKind.CircleRing,
                        PosXZ = _cushions[i],
                        RadiusYalms = 1.5f,
                        Label = "CUSHION"
                    });
                    var dSq = Vector2.DistanceSquared(_cushions[i], playerPos);
                    if (dSq < bestDistSq)
                    {
                        bestDistSq = dSq;
                        bestIdx = i;
                    }
                }

                // maxSoakers is 4 so every player can stand on any cushion (prefer closest).
                var endSec = _activationSec > 0f ? _activationSec : world.NowSec + 8f;
                sink.SubmitGoal(new GoalHintSpec
                {
                    Kind = GoalHintKind.SoakDisk,
                    TargetXZ = _cushions[bestIdx],
                    RadiusYalms = 1.5f,
                    TargetPartyMask = SelfMask(in world),
                    Weight = _activationSec > 0f ? 10f : 4f,
                    StartSec = world.NowSec,
                    EndSec = endSec,
                    DeadbandYalms = 0.5f,
                    IsMandatory = _activationSec > 0f
                });
            }

            private void AddCushion(Vector2 posXZ)
            {
                for (var i = 0; i < _count; i++)
                {
                    if (AlmostEqual(_cushions[i], posXZ, 1f))
                        return;
                }
                if (_count < MaxCushions)
                    _cushions[_count++] = posXZ;
            }

            private void RemoveAt(int idx)
            {
                var rem = _count - idx - 1;
                if (rem > 0)
                    Array.Copy(_cushions, idx + 1, _cushions, idx, rem);
                _count--;
            }
        }

        private sealed class SurprisingMissileComponent : EncounterComponent
        {
            private const uint OidMissile = 0x405Bu;
            private const uint AidMissileBurst = 35137u;
            private const uint TetherFollow = 17u;
            private const float ForwardExtend = 2f;
            private const int MaxTethers = 16;

            private readonly TetherPair[] _tethers = new TetherPair[MaxTethers];
            private int _tetherCount;

            public SurprisingMissileComponent(EncounterModule module) : base(module) { }

            public override void Reset()
            {
                Array.Clear(_tethers, 0, _tetherCount);
                _tetherCount = 0;
            }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(AidMissileBurst);
                sink.RegisterOwnedTetherId(TetherFollow);
            }

            public override void OnTethered(in EncounterActor source, in ActorTetherEvent tether, float nowSec)
            {
                if (tether.TetherId != TetherFollow)
                    return;
                for (var i = 0; i < _tetherCount; i++)
                {
                    if (_tethers[i].SourceId == source.EntityId)
                    {
                        _tethers[i].TargetId = tether.TargetEntityId;
                        return;
                    }
                }
                if (_tetherCount < MaxTethers)
                    _tethers[_tetherCount++] = new TetherPair { SourceId = source.EntityId, TargetId = tether.TargetEntityId, TetherId = tether.TetherId };
            }

            public override void OnUntethered(in EncounterActor source, in ActorTetherEvent tether, float nowSec)
            {
                for (var i = _tetherCount - 1; i >= 0; i--)
                {
                    if (_tethers[i].SourceId == source.EntityId)
                        RemoveTetherAt(i);
                }
            }

            public override void OnActorDestroyed(in EncounterActor actor, float nowSec)
            {
                for (var i = _tetherCount - 1; i >= 0; i--)
                {
                    if (_tethers[i].SourceId == actor.EntityId || _tethers[i].TargetId == actor.EntityId)
                        RemoveTetherAt(i);
                }
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                var seq = 0u;
                for (var i = 0; i < world.Actors.Length; i++)
                {
                    ref readonly var m = ref world.Actors[i];
                    if (m.DataId != OidMissile || m.IsDead)
                        continue;

                    if (!TryFindTetherTarget(in world, m.EntityId, out var target))
                        continue;

                    var r = (m.HitboxRadius > 0f ? m.HitboxRadius : 1f) + 0.5f;
                    var dir = MechanicsMath.NormalizeOrDefault(target.PosXZ - m.PosXZ, MechanicsMath.DirectionFromFacing(m.FacingRad));
                    sink.SubmitHazard(new HazardSpec
                    { ActionId = AidMissileBurst,
                        Id = 0x340400u + seq,
                        Shape = HazardShape.Capsule,
                        Certainty = HazardCertainty.DeterministicStatic,
                        OriginXZ = m.PosXZ,
                        SecondaryXZ = m.PosXZ + dir * ForwardExtend,
                        Param1 = r,
                        OwnerEntityId = m.EntityId,
                        TargetPartyMask = PartyBitMask.All8,
                        StartSec = world.NowSec,
                        EndSec = world.NowSec + 1f,
                        DangerWeight = 5f
                    });
                    sink.SubmitRadarMarker(new RadarMarkerSpec
                    {
                        Id = 0x340480u + seq,
                        Kind = RadarMarkerKind.LineLink,
                        PosXZ = m.PosXZ,
                        SecondaryXZ = target.PosXZ,
                        Label = "MISSILE"
                    });
                    seq++;
                }
            }

            private bool TryFindTetherTarget(in EncounterWorldView world, ulong missileId, out EncounterActor target)
            {
                for (var i = 0; i < _tetherCount; i++)
                {
                    var candidateId = 0UL;
                    if (_tethers[i].SourceId == missileId)
                        candidateId = _tethers[i].TargetId;
                    else if (_tethers[i].TargetId == missileId)
                        candidateId = _tethers[i].SourceId;

                    if (candidateId != 0UL && world.TryFindActor(candidateId, out var actor) && (actor.IsPlayer || actor.IsNpcBuddy))
                    {
                        target = actor;
                        return true;
                    }
                }
                target = default;
                return false;
            }

            private void RemoveTetherAt(int idx)
            {
                var rem = _tetherCount - idx - 1;
                if (rem > 0)
                    Array.Copy(_tethers, idx + 1, _tethers, idx, rem);
                _tethers[--_tetherCount] = default;
            }
        }

        private sealed class SurprisingWeaponComponent : EncounterComponent
        {
            private const uint OidWeapon = 0x4057u;
            private const uint OidWeaponAlt = 0x4059u;
            private const uint TetherFollow = 17u;
            private const float KeepAway = 3f;
            private const float ForwardExtend = 2f;
            private const int MaxTethers = 16;

            private readonly TetherPair[] _tethers = new TetherPair[MaxTethers];
            private int _tetherCount;

            public SurprisingWeaponComponent(EncounterModule module) : base(module) { }

            public override void Reset()
            {
                Array.Clear(_tethers, 0, _tetherCount);
                _tetherCount = 0;
            }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedTetherId(TetherFollow);
            }

            public override void OnTethered(in EncounterActor source, in ActorTetherEvent tether, float nowSec)
            {
                if (tether.TetherId != TetherFollow)
                    return;
                for (var i = 0; i < _tetherCount; i++)
                {
                    if (_tethers[i].SourceId == source.EntityId)
                    {
                        _tethers[i].TargetId = tether.TargetEntityId;
                        return;
                    }
                }
                if (_tetherCount < MaxTethers)
                    _tethers[_tetherCount++] = new TetherPair { SourceId = source.EntityId, TargetId = tether.TargetEntityId, TetherId = tether.TetherId };
            }

            public override void OnUntethered(in EncounterActor source, in ActorTetherEvent tether, float nowSec)
            {
                for (var i = _tetherCount - 1; i >= 0; i--)
                {
                    if (_tethers[i].SourceId == source.EntityId)
                        RemoveTetherAt(i);
                }
            }

            public override void OnActorDestroyed(in EncounterActor actor, float nowSec)
            {
                for (var i = _tetherCount - 1; i >= 0; i--)
                {
                    if (_tethers[i].SourceId == actor.EntityId || _tethers[i].TargetId == actor.EntityId)
                        RemoveTetherAt(i);
                }
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                var seq = 0u;
                var selfId = world.Player.EntityId;
                for (var i = 0; i < world.Actors.Length; i++)
                {
                    ref readonly var w = ref world.Actors[i];
                    if ((w.DataId != OidWeapon && w.DataId != OidWeaponAlt) || w.IsDead)
                        continue;

                    if (!TryFindTetherTarget(in world, w.EntityId, out var target))
                        continue;

                    sink.SubmitRadarMarker(new RadarMarkerSpec
                    {
                        Id = 0x340580u + seq,
                        Kind = RadarMarkerKind.LineLink,
                        PosXZ = w.PosXZ,
                        SecondaryXZ = target.PosXZ,
                        Label = "WEAPON"
                    });

                    // BMR AddAIHints only forbids weapons tethered to the local player.
                    if (target.EntityId == selfId)
                    {
                        var dir = MechanicsMath.NormalizeOrDefault(target.PosXZ - w.PosXZ, MechanicsMath.DirectionFromFacing(w.FacingRad));
                        sink.SubmitHazard(new HazardSpec
                        {
                            Id = 0x340500u + seq,
                            Shape = HazardShape.Capsule,
                            Certainty = HazardCertainty.DeterministicStatic,
                            OriginXZ = w.PosXZ,
                            SecondaryXZ = w.PosXZ + dir * ForwardExtend,
                            Param1 = KeepAway,
                            OwnerEntityId = w.EntityId,
                            TargetPartyMask = SelfMask(in world),
                            StartSec = world.NowSec,
                            EndSec = world.NowSec + 1f,
                            DangerWeight = 4f
                        });
                    }
                    seq++;
                }
            }

            private bool TryFindTetherTarget(in EncounterWorldView world, ulong weaponId, out EncounterActor target)
            {
                for (var i = 0; i < _tetherCount; i++)
                {
                    var candidateId = 0UL;
                    if (_tethers[i].SourceId == weaponId)
                        candidateId = _tethers[i].TargetId;
                    else if (_tethers[i].TargetId == weaponId)
                        candidateId = _tethers[i].SourceId;

                    if (candidateId != 0UL && world.TryFindActor(candidateId, out var actor) && (actor.IsPlayer || actor.IsNpcBuddy))
                    {
                        target = actor;
                        return true;
                    }
                }
                target = default;
                return false;
            }

            private void RemoveTetherAt(int idx)
            {
                var rem = _tetherCount - idx - 1;
                if (rem > 0)
                    Array.Copy(_tethers, idx + 1, _tethers, idx, rem);
                _tethers[--_tetherCount] = default;
            }
        }

        private sealed class JackInTheBoxComponent : EncounterComponent
        {
            private const uint OidTreasureBox = 0x4056u;
            private const uint AidTreasureBurst = 35127u;
            private const int MaxBoxes = 12;

            private struct BoxAoe
            {
                public ulong EntityId;
                public Vector2 PosXZ;
                public float EndSec;
            }

            private struct PrevBox
            {
                public ulong EntityId;
                public Vector2 PosXZ;
                public float FacingRad;
            }

            private readonly BoxAoe[] _aoes = new BoxAoe[MaxBoxes];
            private int _aoeCount;
            private readonly PrevBox[] _prev = new PrevBox[MaxBoxes];
            private int _prevCount;

            public JackInTheBoxComponent(EncounterModule module) : base(module) { }

            public override void Reset()
            {
                Array.Clear(_aoes, 0, _aoeCount);
                _aoeCount = 0;
                Array.Clear(_prev, 0, _prevCount);
                _prevCount = 0;
            }

            public override void RegisterOwnedIds(IMechanicSink sink) => sink.RegisterOwnedActionId(AidTreasureBurst);

            public override void OnActorModelStateChanged(in EncounterActor actor, ushort oldState, ushort newState, float nowSec)
            {
                if (actor.DataId == OidTreasureBox)
                    Mark(actor.EntityId, actor.PosXZ, nowSec);
            }

            public override void OnActorDestroyed(in EncounterActor actor, float nowSec)
            {
                if (actor.DataId != OidTreasureBox)
                    return;
                RemoveAoe(actor.EntityId);
                RemovePrev(actor.EntityId);
            }

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId != AidTreasureBurst)
                    return;
                UpsertAoe(caster.EntityId, caster.PosXZ, CalcEnd(in cast, nowSec, 1f));
            }

            public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == AidTreasureBurst)
                    RemoveAoe(caster.EntityId);
            }

            public override void Update(in EncounterWorldView world)
            {
                for (var i = 0; i < world.Actors.Length; i++)
                {
                    ref readonly var b = ref world.Actors[i];
                    if (b.DataId != OidTreasureBox || b.IsDead)
                        continue;

                    var pIdx = FindPrev(b.EntityId);
                    if (pIdx < 0)
                    {
                        if (_prevCount < MaxBoxes)
                            _prev[_prevCount++] = new PrevBox { EntityId = b.EntityId, PosXZ = b.PosXZ, FacingRad = b.FacingRad };
                        continue;
                    }

                    var moved = Vector2.DistanceSquared(b.PosXZ, _prev[pIdx].PosXZ) > 1e-4f
                        || MathF.Abs(MechanicsMath.AngleDelta(b.FacingRad, _prev[pIdx].FacingRad)) > 1e-3f;
                    _prev[pIdx].PosXZ = b.PosXZ;
                    _prev[pIdx].FacingRad = b.FacingRad;
                    if (moved)
                        Mark(b.EntityId, b.PosXZ, world.NowSec);
                }

                for (var i = 0; i < _aoeCount; i++)
                {
                    if (world.TryFindActor(_aoes[i].EntityId, out var box) && !box.IsDead)
                        _aoes[i].PosXZ = box.PosXZ;
                }
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                for (var i = 0; i < _aoeCount; i++)
                {
                    ref readonly var a = ref _aoes[i];
                    sink.SubmitHazard(HazardSpec.Circle(
                        a.PosXZ, 15f, CalcStart(world.NowSec, a.EndSec), a.EndSec,
                        HazardCertainty.DeterministicStatic, a.EntityId,
                        0x340600u + unchecked((uint)a.EntityId & 0xFFu), dangerWeight: 3f, actionId: AidTreasureBurst));
                }
            }

            private void Mark(ulong entityId, Vector2 posXZ, float nowSec)
            {
                for (var i = 0; i < _aoeCount; i++)
                {
                    if (_aoes[i].EntityId == entityId)
                        return;
                }
                if (_aoeCount < MaxBoxes)
                    _aoes[_aoeCount++] = new BoxAoe { EntityId = entityId, PosXZ = posXZ, EndSec = nowSec + 1f };
            }

            private void UpsertAoe(ulong entityId, Vector2 posXZ, float endSec)
            {
                for (var i = 0; i < _aoeCount; i++)
                {
                    if (_aoes[i].EntityId == entityId)
                    {
                        _aoes[i].PosXZ = posXZ;
                        _aoes[i].EndSec = endSec;
                        return;
                    }
                }
                if (_aoeCount < MaxBoxes)
                    _aoes[_aoeCount++] = new BoxAoe { EntityId = entityId, PosXZ = posXZ, EndSec = endSec };
            }

            private void RemoveAoe(ulong entityId)
            {
                for (var i = _aoeCount - 1; i >= 0; i--)
                {
                    if (_aoes[i].EntityId == entityId)
                    {
                        var rem = _aoeCount - i - 1;
                        if (rem > 0)
                            Array.Copy(_aoes, i + 1, _aoes, i, rem);
                        _aoes[--_aoeCount] = default;
                        return;
                    }
                }
            }

            private int FindPrev(ulong entityId)
            {
                for (var i = 0; i < _prevCount; i++)
                {
                    if (_prev[i].EntityId == entityId)
                        return i;
                }
                return -1;
            }

            private void RemovePrev(ulong entityId)
            {
                var idx = FindPrev(entityId);
                if (idx < 0)
                    return;
                var rem = _prevCount - idx - 1;
                if (rem > 0)
                    Array.Copy(_prev, idx + 1, _prev, idx, rem);
                _prev[--_prevCount] = default;
            }
        }
    }

    // -------------------------------------------------------------------------
    // Boss 2: Quaqua (0x40BA)
    // -------------------------------------------------------------------------
    private sealed class V031QuaquaModule : EncounterModule
    {
        private static readonly Vector2[] ArenaCenters =
        [
            new(-538f, 94f),
            new(50f, -160f),
            new(850f, 49f),
        ];

        private const float ArenaRadius = 20f;

        public V031QuaquaModule()
            : base(ArenaBoundsSpec.Circle(ArenaCenters[0], ArenaRadius))
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            var arena = new QuaquaArenaResolverComponent(this);
            var rout = new RoutComponent(this);

            ActivatePersistentComponent(arena);
            ActivatePersistentComponent(new ArcaneArmamentsComponent(this));
            ActivatePersistentComponent(rout);
            ActivatePersistentComponent(new ScaldingWavesComponent(this, rout));
            ActivatePersistentComponent(new HammerLandingComponent(this, arena));
            ActivatePersistentComponent(new ArcaneArmamentsPoisonComponent(this, arena));
            ActivatePersistentComponent(new ScaldingWavesFairSkiesComponent(this, arena));
            ActivatePersistentComponent(new ExaflareComponent(this, 35740u, 35741u, radiusYalms: 6f, stepDistanceYalms: 6f, intervalSec: 2.1f, totalExplosions: 7));
            ActivatePersistentComponent(new ArcanePursuitComponent(this, arena));
            ActivatePersistentComponent(new FlowingLanceComponent(this));

            ActivatePersistentComponent(new Gaze(this, 35758u, invertLookAt: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 35733u, HazardShape.Cone, 32f, 60f * DegToRad, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 5.5f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 35744u, HazardShape.Circle, 14f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 6.5f));
            ActivatePersistentComponent(new CombatHintsComponent(this, [
                new CombatHintRule { Kind = CombatHintKind.TankBuster, ActionId = 36119u, StatusId = 0u, Severity = 4, HintCode = "fell_confluence" },
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 35732u, StatusId = 0u, Severity = 3, HintCode = "made_magic" },
            ]));
        }

        private sealed class QuaquaArenaResolverComponent : EncounterComponent
        {
            private const uint OidBoss = 0x40BAu;
            public Vector2 CenterXZ { get; private set; } = ArenaCenters[0];
            private bool _resolved;

            public QuaquaArenaResolverComponent(EncounterModule module) : base(module) { }

            public override void Reset()
            {
                CenterXZ = ArenaCenters[0];
                _resolved = false;
                Module.ClearArenaModifier(10);
            }

            public override void OnActorCreated(in EncounterActor actor, float nowSec)
            {
                if (actor.DataId == OidBoss)
                    Resolve(actor.PosXZ);
            }

            public override void Update(in EncounterWorldView world)
            {
                if (world.HasPrimaryBoss && world.PrimaryBoss.DataId == OidBoss)
                    Resolve(world.PrimaryBoss.PosXZ);
                else if (!_resolved && world.Player.IsValid)
                    Resolve(world.Player.PosXZ);
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink) =>
                sink.SetArenaBounds(ArenaBoundsSpec.Circle(CenterXZ, ArenaRadius));

            private void Resolve(Vector2 posXZ)
            {
                var best = ArenaCenters[0];
                var bestDistSq = Vector2.DistanceSquared(posXZ, best);
                for (var i = 1; i < ArenaCenters.Length; i++)
                {
                    var dSq = Vector2.DistanceSquared(posXZ, ArenaCenters[i]);
                    if (dSq < bestDistSq)
                    {
                        best = ArenaCenters[i];
                        bestDistSq = dSq;
                    }
                }
                if (!_resolved || best != CenterXZ)
                {
                    CenterXZ = best;
                    _resolved = true;
                    Module.SetArenaModifier(10, 20, ArenaModifierOp.ReplaceOuter, ArenaBoundsSpec.Circle(best, ArenaRadius));
                }
            }
        }

        private sealed class ArcaneArmamentsComponent : EncounterComponent
        {
            private const uint OidAethericCharge = 0x40BBu;
            private const uint AidArcaneArmamentsAxeQuoit = 35720u;
            private const uint AidArcaneArmamentsResolve = 35721u;
            private const uint AidRavagingAxe = 35722u;
            private const uint AidRingingQuoits = 35723u;
            private const uint TetherAxe = 256u;
            private const uint TetherQuoit = 257u;
            private const int MaxOrbs = 12;

            private struct OrbAoe
            {
                public ulong EntityId;
                public Vector2 PosXZ;
                public bool IsDonut;
                public float EndSec;
            }

            private struct OrbTether
            {
                public ulong EntityId;
                public uint TetherId;
            }

            private readonly OrbAoe[] _aoes = new OrbAoe[MaxOrbs];
            private int _aoeCount;
            private readonly OrbTether[] _tethers = new OrbTether[MaxOrbs];
            private int _tetherCount;
            private float _activationSec;
            private bool _active;

            public ArcaneArmamentsComponent(EncounterModule module) : base(module) { }

            public override void Reset()
            {
                Array.Clear(_aoes, 0, _aoeCount);
                _aoeCount = 0;
                Array.Clear(_tethers, 0, _tetherCount);
                _tetherCount = 0;
                _activationSec = 0f;
                _active = false;
            }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(AidArcaneArmamentsAxeQuoit);
                sink.RegisterOwnedActionId(AidArcaneArmamentsResolve);
                sink.RegisterOwnedActionId(AidRavagingAxe);
                sink.RegisterOwnedActionId(AidRingingQuoits);
                sink.RegisterOwnedTetherId(TetherAxe);
                sink.RegisterOwnedTetherId(TetherQuoit);
            }

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                switch (cast.ActionId)
                {
                    case AidArcaneArmamentsAxeQuoit:
                        _aoeCount = 0;
                        _active = true;
                        _activationSec = CalcEnd(in cast, nowSec, 8f) + 5f;
                        break;
                    case AidRavagingAxe:
                        UpsertAoe(caster.EntityId, caster.PosXZ, isDonut: false, CalcEnd(in cast, nowSec, 2f));
                        break;
                    case AidRingingQuoits:
                        UpsertAoe(caster.EntityId, caster.PosXZ, isDonut: true, CalcEnd(in cast, nowSec, 2f));
                        break;
                }
            }

            public override void OnTethered(in EncounterActor source, in ActorTetherEvent tether, float nowSec)
            {
                if (tether.TetherId != TetherAxe && tether.TetherId != TetherQuoit)
                    return;

                var orbId = source.DataId == OidAethericCharge ? source.EntityId : tether.TargetEntityId;
                SaveTether(orbId, tether.TetherId);
                if (_active && source.DataId == OidAethericCharge)
                    UpsertAoe(source.EntityId, source.PosXZ, tether.TetherId == TetherQuoit, _activationSec);
            }

            public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId != AidRavagingAxe && cast.ActionId != AidRingingQuoits)
                    return;
                RemoveAoe(caster.EntityId);
                if (_aoeCount == 0)
                {
                    _activationSec = 0f;
                    _active = false;
                }
            }

            public override void Update(in EncounterWorldView world)
            {
                if (_active)
                {
                    for (var i = 0; i < world.Actors.Length; i++)
                    {
                        ref readonly var a = ref world.Actors[i];
                        if (a.DataId != OidAethericCharge || a.IsDead)
                            continue;
                        var tId = GetTether(a.EntityId);
                        if (tId == TetherAxe || tId == TetherQuoit)
                            UpsertAoe(a.EntityId, a.PosXZ, tId == TetherQuoit, _activationSec);
                    }
                }

                for (var i = _aoeCount - 1; i >= 0; i--)
                {
                    if (world.TryFindActor(_aoes[i].EntityId, out var orb) && !orb.IsDead)
                        _aoes[i].PosXZ = orb.PosXZ;
                    if (world.NowSec > _aoes[i].EndSec + 2f)
                        RemoveAoeAt(i);
                }
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                for (var i = 0; i < _aoeCount; i++)
                {
                    ref readonly var a = ref _aoes[i];
                    var id = 0x310100u + unchecked((uint)a.EntityId & 0xFFu);
                    var startSec = CalcStart(world.NowSec, a.EndSec);
                    if (a.IsDonut)
                    {
                        sink.SubmitHazard(HazardSpec.Donut(
                            a.PosXZ, 5f, 18f, startSec, a.EndSec,
                            HazardCertainty.DeterministicStatic, a.EntityId, id, dangerWeight: 3f, actionId: AidRingingQuoits));
                    }
                    else
                    {
                        sink.SubmitHazard(HazardSpec.Circle(
                            a.PosXZ, 14f, startSec, a.EndSec,
                            HazardCertainty.DeterministicStatic, a.EntityId, id, dangerWeight: 3f, actionId: AidRavagingAxe));
                    }
                }
            }

            private void SaveTether(ulong entityId, uint tetherId)
            {
                for (var i = 0; i < _tetherCount; i++)
                {
                    if (_tethers[i].EntityId == entityId)
                    {
                        _tethers[i].TetherId = tetherId;
                        return;
                    }
                }
                if (_tetherCount < MaxOrbs)
                    _tethers[_tetherCount++] = new OrbTether { EntityId = entityId, TetherId = tetherId };
            }

            private uint GetTether(ulong entityId)
            {
                for (var i = 0; i < _tetherCount; i++)
                {
                    if (_tethers[i].EntityId == entityId)
                        return _tethers[i].TetherId;
                }
                return 0u;
            }

            private void UpsertAoe(ulong entityId, Vector2 posXZ, bool isDonut, float endSec)
            {
                for (var i = 0; i < _aoeCount; i++)
                {
                    if (_aoes[i].EntityId == entityId)
                    {
                        _aoes[i].PosXZ = posXZ;
                        _aoes[i].IsDonut = isDonut;
                        _aoes[i].EndSec = endSec;
                        return;
                    }
                }
                if (_aoeCount < MaxOrbs)
                    _aoes[_aoeCount++] = new OrbAoe { EntityId = entityId, PosXZ = posXZ, IsDonut = isDonut, EndSec = endSec };
            }

            private void RemoveAoe(ulong entityId)
            {
                for (var i = _aoeCount - 1; i >= 0; i--)
                {
                    if (_aoes[i].EntityId == entityId)
                    {
                        RemoveAoeAt(i);
                        return;
                    }
                }
            }

            private void RemoveAoeAt(int idx)
            {
                var rem = _aoeCount - idx - 1;
                if (rem > 0)
                    Array.Copy(_aoes, idx + 1, _aoes, idx, rem);
                _aoes[--_aoeCount] = default;
            }
        }

        private sealed class RoutComponent : EncounterComponent
        {
            private const uint AidArcaneArmamentsSpearHammer = 35728u;
            private const uint AidScaldingWaves = 35731u;
            private const uint AidRout = 35729u;
            private const uint AidRoutRepeat = 35730u;
            private const float HalfWidth = 8f;
            private const int MaxCharges = 8;

            private struct ChargeEntry
            {
                public Vector2 FromXZ;
                public float FacingRad;
                public float Length;
                public float EndSec;
            }

            private readonly ChargeEntry[] _charges = new ChargeEntry[MaxCharges];
            private int _count;
            private bool _armed;
            private float _armedAtSec;

            public bool Active => _armed || _count > 0;

            public RoutComponent(EncounterModule module) : base(module) { }

            public override void Reset()
            {
                Array.Clear(_charges, 0, _count);
                _count = 0;
                _armed = false;
                _armedAtSec = 0f;
            }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(AidArcaneArmamentsSpearHammer);
                sink.RegisterOwnedActionId(AidRout);
                sink.RegisterOwnedActionId(AidRoutRepeat);
            }

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == AidArcaneArmamentsSpearHammer)
                {
                    _armed = true;
                    _armedAtSec = nowSec;
                    _count = 0;
                }
                else if (cast.ActionId == AidScaldingWaves && _armed && _count < MaxCharges)
                {
                    var from = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
                    var len = _count == 0 ? 45f : 40f;
                    _charges[_count++] = new ChargeEntry
                    {
                        FromXZ = from,
                        FacingRad = cast.RotationRad,
                        Length = len,
                        EndSec = CalcEnd(in cast, nowSec, 5f)
                    };
                }
            }

            public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId != AidRout && cast.ActionId != AidRoutRepeat)
                    return;

                if (_count > 0)
                {
                    var rem = _count - 1;
                    if (rem > 0)
                        Array.Copy(_charges, 1, _charges, 0, rem);
                    _charges[--_count] = default;
                }
                if (_count == 0)
                    _armed = false;
            }

            public override void Update(in EncounterWorldView world)
            {
                if (_count == 0 && _armed && world.NowSec > _armedAtSec + 25f)
                    _armed = false;
                while (_count > 0 && world.NowSec > _charges[0].EndSec + 5f)
                {
                    var rem = _count - 1;
                    if (rem > 0)
                        Array.Copy(_charges, 1, _charges, 0, rem);
                    _charges[--_count] = default;
                }
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                for (var i = 0; i < _count; i++)
                {
                    ref readonly var c = ref _charges[i];
                    sink.SubmitHazard(HazardSpec.Rect(
                        c.FromXZ, c.FacingRad, c.Length, HalfWidth,
                        CalcStart(world.NowSec, c.EndSec), c.EndSec,
                        backLengthYalms: 0f, HazardCertainty.DeterministicStatic, 0UL,
                        0x310200u + (uint)i, dangerWeight: i == 0 ? 4f : 2f));
                }
            }
        }

        private sealed class ScaldingWavesComponent : EncounterComponent
        {
            private const uint AidScaldingWaves = 35731u;
            private const int MaxCasts = 16;

            private struct CastEntry
            {
                public ulong CasterId;
                public Vector2 OriginXZ;
                public float FacingRad;
                public float EndSec;
            }

            private readonly RoutComponent _rout;
            private readonly CastEntry[] _casts = new CastEntry[MaxCasts];
            private int _count;

            public ScaldingWavesComponent(EncounterModule module, RoutComponent rout) : base(module)
            {
                _rout = rout;
            }

            public override void Reset()
            {
                Array.Clear(_casts, 0, _count);
                _count = 0;
            }

            public override void RegisterOwnedIds(IMechanicSink sink) => sink.RegisterOwnedActionId(AidScaldingWaves);

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId != AidScaldingWaves || _rout.Active || _count >= MaxCasts)
                    return;

                _casts[_count++] = new CastEntry
                {
                    CasterId = caster.EntityId,
                    OriginXZ = cast.HasLocation ? cast.LocationXZ : caster.PosXZ,
                    FacingRad = cast.RotationRad,
                    EndSec = CalcEnd(in cast, nowSec, 3f)
                };
            }

            public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId != AidScaldingWaves)
                    return;
                for (var i = _count - 1; i >= 0; i--)
                {
                    if (_casts[i].CasterId == caster.EntityId)
                        RemoveAt(i);
                }
            }

            public override void Update(in EncounterWorldView world)
            {
                for (var i = _count - 1; i >= 0; i--)
                {
                    if (world.NowSec > _casts[i].EndSec + 0.15f)
                        RemoveAt(i);
                }
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (_rout.Active)
                    return;

                for (var i = 0; i < _count; i++)
                {
                    ref readonly var c = ref _casts[i];
                    sink.SubmitHazard(HazardSpec.Rect(
                        c.OriginXZ, c.FacingRad, 40f, 5f,
                        CalcStart(world.NowSec, c.EndSec), c.EndSec,
                        backLengthYalms: 0f, HazardCertainty.DeterministicStatic, c.CasterId,
                        0x310300u + (uint)i, dangerWeight: 2f, actionId: AidScaldingWaves));
                }
            }

            private void RemoveAt(int idx)
            {
                var rem = _count - idx - 1;
                if (rem > 0)
                    Array.Copy(_casts, idx + 1, _casts, idx, rem);
                _casts[--_count] = default;
            }
        }

        private sealed class HammerLandingComponent : EncounterComponent
        {
            private const uint OidHammerBeacon = 0x40E0u;
            private const uint AidArcaneArmamentsHammers = 35724u;
            private const uint AidHammerLanding = 35725u;
            private const uint AidHammerLandingRepeat = 35726u;
            private const float KnockbackDistance = 20f;
            private const float BeaconMinRadiusSq = 13f * 13f;

            private readonly QuaquaArenaResolverComponent _arena;
            private readonly Vector2[] _landings = new Vector2[3];
            private int _landingCount;
            private int _numCasts;
            private float _firstActivationSec;

            public HammerLandingComponent(EncounterModule module, QuaquaArenaResolverComponent arena) : base(module)
            {
                _arena = arena;
            }

            public override void Reset()
            {
                _landingCount = 0;
                _numCasts = 0;
                _firstActivationSec = 0f;
            }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(AidArcaneArmamentsHammers);
                sink.RegisterOwnedActionId(AidHammerLanding);
                sink.RegisterOwnedActionId(AidHammerLandingRepeat);
            }

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId != AidHammerLanding)
                    return;

                _landingCount = 0;
                _numCasts = 0;
                _firstActivationSec = CalcEnd(in cast, nowSec, 8f);
                _landings[_landingCount++] = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
            }

            public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId != AidHammerLanding && cast.ActionId != AidHammerLandingRepeat)
                    return;

                _numCasts++;
                if (_numCasts >= _landingCount)
                {
                    _landingCount = 0;
                    _firstActivationSec = 0f;
                }
            }

            public override void Update(in EncounterWorldView world)
            {
                if (_firstActivationSec <= 0f || _landingCount >= 3)
                    return;

                var center = _arena.CenterXZ;
                for (var i = 0; i < world.Actors.Length && _landingCount < 3; i++)
                {
                    ref readonly var b = ref world.Actors[i];
                    if (b.DataId != OidHammerBeacon)
                        continue;
                    if (Vector2.DistanceSquared(b.PosXZ, center) < BeaconMinRadiusSq)
                        continue;

                    var dup = false;
                    for (var j = 0; j < _landingCount; j++)
                    {
                        if (AlmostEqual(_landings[j], b.PosXZ, 1f))
                        {
                            dup = true;
                            break;
                        }
                    }
                    if (!dup)
                        _landings[_landingCount++] = b.PosXZ;
                }
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (_firstActivationSec <= 0f || _numCasts >= _landingCount)
                    return;

                for (var i = _numCasts; i < _landingCount; i++)
                {
                    var act = _firstActivationSec + 2.1f * i;
                    sink.SubmitKinematicsOverride(new KinematicsSpec
                    {
                        Kind = KinematicsKind.Knockback,
                        OriginXZ = _landings[i],
                        DistanceYalms = KnockbackDistance,
                        StartSec = world.NowSec,
                        EndSec = act,
                        IsRadial = true,
                        ImmuneCanNegate = true,
                        TargetPartyMask = PartyBitMask.All8
                    });
                }

                var origin = _landings[_numCasts];
                var nextAct = _firstActivationSec + 2.1f * _numCasts;

                Vector2 dir;
                if (_numCasts + 1 < _landingCount)
                    dir = _landings[_numCasts + 1] - origin;
                else if (_landingCount >= 3)
                    dir = _arena.CenterXZ - origin;
                else
                {
                    sink.SubmitGoal(new GoalHintSpec
                    {
                        Kind = GoalHintKind.PointAnchor,
                        TargetXZ = origin,
                        RadiusYalms = 0.5f,
                        TargetPartyMask = SelfMask(in world),
                        Weight = 6f,
                        StartSec = world.NowSec,
                        EndSec = nextAct,
                        IsMandatory = true,
                        KnockbackDependent = true
                    });
                    return;
                }

                if (dir.LengthSquared() < 0.01f)
                    return;

                var aim = Vector2.Normalize(dir);
                sink.SubmitGoal(new GoalHintSpec
                {
                    Kind = GoalHintKind.PointAnchor,
                    TargetXZ = origin + aim * 2f,
                    RadiusYalms = 1.5f,
                    TargetPartyMask = SelfMask(in world),
                    Weight = 8f,
                    StartSec = world.NowSec,
                    EndSec = nextAct,
                    DeadbandYalms = 0.4f,
                    IsMandatory = true,
                    KnockbackDependent = true
                });
            }
        }

        private sealed class ArcaneArmamentsPoisonComponent : EncounterComponent
        {
            private const uint OidPoisonPuddle = 0x1EB94Au;
            private const uint OidSpearMarker = 0x40BDu;
            private const uint AidArcaneArmamentsPoisonSpears = 35747u;
            private const uint TetherWaterSpear = 258u;
            private const float PuddleStartRadius = 6f;
            private const float PuddleMaxRadius = 16f;
            private const float GrowSeconds = 14f;
            private const int MaxPuddles = 8;
            private const int MaxSpears = 8;

            private struct PuddleEntry
            {
                public ulong EntityId;
                public Vector2 PosXZ;
                public float SpawnSec;
            }

            private readonly QuaquaArenaResolverComponent _arena;
            private readonly PuddleEntry[] _puddles = new PuddleEntry[MaxPuddles];
            private int _puddleCount;
            private readonly ulong[] _tetheredSpears = new ulong[MaxSpears];
            private int _spearTetherCount;
            private bool _armamentsActive;

            public ArcaneArmamentsPoisonComponent(EncounterModule module, QuaquaArenaResolverComponent arena) : base(module)
            {
                _arena = arena;
            }

            public override void Reset()
            {
                Array.Clear(_puddles, 0, _puddleCount);
                _puddleCount = 0;
                _spearTetherCount = 0;
                _armamentsActive = false;
            }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(AidArcaneArmamentsPoisonSpears);
                sink.RegisterOwnedTetherId(TetherWaterSpear);
            }

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == AidArcaneArmamentsPoisonSpears)
                {
                    _armamentsActive = true;
                    _puddleCount = 0;
                }
            }

            public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == AidArcaneArmamentsPoisonSpears)
                    _armamentsActive = true;
            }

            public override void OnActorCreated(in EncounterActor actor, float nowSec)
            {
                if (actor.DataId == OidPoisonPuddle && _puddleCount < MaxPuddles)
                {
                    _puddles[_puddleCount++] = new PuddleEntry
                    {
                        EntityId = actor.EntityId,
                        PosXZ = actor.PosXZ,
                        SpawnSec = nowSec
                    };
                    _armamentsActive = false;
                }
            }

            public override void OnActorDestroyed(in EncounterActor actor, float nowSec)
            {
                if (actor.DataId == OidPoisonPuddle)
                    RemovePuddle(actor.EntityId);
            }

            public override void OnActorEState(in EncounterActor actor, ushort state, float nowSec)
            {
                if (actor.DataId == OidPoisonPuddle)
                    RemovePuddle(actor.EntityId);
            }

            public override void OnTethered(in EncounterActor source, in ActorTetherEvent tether, float nowSec)
            {
                if (tether.TetherId != TetherWaterSpear || source.DataId != OidSpearMarker)
                    return;
                for (var i = 0; i < _spearTetherCount; i++)
                {
                    if (_tetheredSpears[i] == source.EntityId)
                        return;
                }
                if (_spearTetherCount < MaxSpears)
                    _tetheredSpears[_spearTetherCount++] = source.EntityId;
            }

            public override void OnUntethered(in EncounterActor source, in ActorTetherEvent tether, float nowSec)
            {
                if (source.DataId != OidSpearMarker)
                    return;
                for (var i = _spearTetherCount - 1; i >= 0; i--)
                {
                    if (_tetheredSpears[i] == source.EntityId)
                    {
                        var rem = _spearTetherCount - i - 1;
                        if (rem > 0)
                            Array.Copy(_tetheredSpears, i + 1, _tetheredSpears, i, rem);
                        _spearTetherCount--;
                        return;
                    }
                }
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                Span<Vector2> origins = stackalloc Vector2[MaxPuddles];
                var originCount = 0;

                for (var i = 0; i < _puddleCount; i++)
                {
                    ref readonly var p = ref _puddles[i];
                    var elapsed = MathF.Max(0f, world.NowSec - p.SpawnSec);
                    var radius = Math.Clamp(PuddleStartRadius + (PuddleMaxRadius - PuddleStartRadius) * (elapsed / GrowSeconds), PuddleStartRadius, PuddleMaxRadius);
                    sink.SubmitHazard(HazardSpec.Circle(
                        p.PosXZ, radius, world.NowSec, world.NowSec + 1f,
                        HazardCertainty.DeterministicStatic, p.EntityId,
                        0x310400u + (uint)i, dangerWeight: 5f));

                    if (radius < PuddleMaxRadius - 0.5f)
                    {
                        var maxEnd = p.SpawnSec + GrowSeconds;
                        sink.SubmitHazard(HazardSpec.Circle(
                            p.PosXZ, PuddleMaxRadius, CalcStart(world.NowSec, maxEnd), maxEnd,
                            HazardCertainty.DeterministicStatic, p.EntityId,
                            0x310440u + (uint)i, dangerWeight: 3f));
                    }
                    if (originCount < origins.Length)
                        origins[originCount++] = p.PosXZ;
                }

                if (originCount == 0 && _armamentsActive)
                {
                    for (var i = 0; i < world.Actors.Length && originCount < origins.Length; i++)
                    {
                        ref readonly var a = ref world.Actors[i];
                        if (a.DataId != OidSpearMarker || a.IsDead)
                            continue;
                        if (IsSpearTethered(a.EntityId))
                            origins[originCount++] = a.PosXZ;
                    }
                }

                if (originCount < 2)
                    return;

                var aPos = origins[0];
                var bPos = origins[1];
                var best = 0f;
                for (var i = 0; i < originCount; i++)
                {
                    for (var j = i + 1; j < originCount; j++)
                    {
                        var dSq = Vector2.DistanceSquared(origins[i], origins[j]);
                        if (dSq > best)
                        {
                            best = dSq;
                            aPos = origins[i];
                            bPos = origins[j];
                        }
                    }
                }

                var mid = aPos + (bPos - aPos) * 0.5f;
                var toWall = mid - _arena.CenterXZ;
                if (toWall.LengthSquared() < 0.01f)
                    return;

                var safe = _arena.CenterXZ + Vector2.Normalize(toWall) * (ArenaRadius - 1.5f);
                sink.SubmitGoal(new GoalHintSpec
                {
                    Kind = GoalHintKind.PointAnchor,
                    TargetXZ = safe,
                    RadiusYalms = 3f,
                    TargetPartyMask = SelfMask(in world),
                    Weight = 4f,
                    StartSec = world.NowSec,
                    EndSec = world.NowSec + 4f,
                    IsMandatory = false
                });
            }

            private bool IsSpearTethered(ulong entityId)
            {
                for (var i = 0; i < _spearTetherCount; i++)
                {
                    if (_tetheredSpears[i] == entityId)
                        return true;
                }
                return false;
            }

            private void RemovePuddle(ulong entityId)
            {
                for (var i = _puddleCount - 1; i >= 0; i--)
                {
                    if (_puddles[i].EntityId == entityId)
                    {
                        var rem = _puddleCount - i - 1;
                        if (rem > 0)
                            Array.Copy(_puddles, i + 1, _puddles, i, rem);
                        _puddles[--_puddleCount] = default;
                    }
                }
            }
        }

        private sealed class ScaldingWavesFairSkiesComponent : EncounterComponent
        {
            private const uint AidInitial = 35735u;
            private const uint AidRepeat = 35736u;
            private const float FirstOffset = 6f;
            private const float Advance = 4f;
            private const float FirstDelay = 2.8f;
            private const float StepSec = 2.1f;
            private const int MaxInitial = 8;
            private const int MaxLines = 16;

            private struct InitialCast
            {
                public ulong CasterId;
                public Vector2 OriginXZ;
                public float FacingRad;
                public float EndSec;
            }

            private struct RectLine
            {
                public Vector2 NextPosXZ;
                public Vector2 AdvanceXZ;
                public float FacingRad;
                public float NextHitSec;
                public int ExplosionsLeft;
                public uint BaseId;
            }

            private readonly QuaquaArenaResolverComponent _arena;
            private readonly InitialCast[] _initials = new InitialCast[MaxInitial];
            private int _initialCount;
            private readonly RectLine[] _lines = new RectLine[MaxLines];
            private int _lineCount;
            private uint _nextLineId = 1u;

            public ScaldingWavesFairSkiesComponent(EncounterModule module, QuaquaArenaResolverComponent arena) : base(module)
            {
                _arena = arena;
            }

            public override void Reset()
            {
                Array.Clear(_initials, 0, _initialCount);
                _initialCount = 0;
                Array.Clear(_lines, 0, _lineCount);
                _lineCount = 0;
                _nextLineId = 1u;
            }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(AidInitial);
                sink.RegisterOwnedActionId(AidRepeat);
            }

            public override void OnActorDestroyed(in EncounterActor actor, float nowSec)
            {
                for (var i = _initialCount - 1; i >= 0; i--)
                {
                    if (_initials[i].CasterId == actor.EntityId)
                        RemoveInitialAt(i);
                }
            }

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId != AidInitial)
                    return;

                if (_initialCount == 0)
                    _lineCount = 0;

                var endSec = CalcEnd(in cast, nowSec, 5f);
                if (_initialCount < MaxInitial)
                {
                    _initials[_initialCount++] = new InitialCast
                    {
                        CasterId = caster.EntityId,
                        OriginXZ = cast.HasLocation ? cast.LocationXZ : caster.PosXZ,
                        FacingRad = cast.RotationRad,
                        EndSec = endSec
                    };
                }

                var side = OrthoL(MechanicsMath.DirectionFromFacing(cast.RotationRad));
                AddLine(caster.PosXZ + FirstOffset * side, Advance * side, cast.RotationRad, endSec + FirstDelay);
                AddLine(caster.PosXZ - FirstOffset * side, -Advance * side, cast.RotationRad, endSec + FirstDelay);
            }

            public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId != AidInitial)
                    return;
                for (var i = _initialCount - 1; i >= 0; i--)
                {
                    if (_initials[i].CasterId == caster.EntityId)
                        RemoveInitialAt(i);
                }
            }

            public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId != AidRepeat)
                    return;

                var best = -1;
                var bestDistSq = float.MaxValue;
                for (var i = 0; i < _lineCount; i++)
                {
                    var dSq = Vector2.DistanceSquared(_lines[i].NextPosXZ, caster.PosXZ);
                    if (dSq < bestDistSq)
                    {
                        bestDistSq = dSq;
                        best = i;
                    }
                }
                if (best < 0 || bestDistSq > 4f)
                    return;

                ref var l = ref _lines[best];
                l.ExplosionsLeft--;
                if (l.ExplosionsLeft <= 0)
                {
                    RemoveLineAt(best);
                    return;
                }
                l.NextPosXZ = caster.PosXZ + l.AdvanceXZ;
                l.NextHitSec = nowSec + StepSec;
            }

            public override void Update(in EncounterWorldView world)
            {
                for (var i = _initialCount - 1; i >= 0; i--)
                {
                    if (world.NowSec > _initials[i].EndSec + 0.25f)
                        RemoveInitialAt(i);
                }
                for (var i = _lineCount - 1; i >= 0; i--)
                {
                    if (world.NowSec > _lines[i].NextHitSec + StepSec * 2f)
                        RemoveLineAt(i);
                }
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                for (var i = 0; i < _initialCount; i++)
                {
                    ref readonly var c = ref _initials[i];
                    sink.SubmitHazard(HazardSpec.Rect(
                        c.OriginXZ, c.FacingRad, 50f, 4f,
                        CalcStart(world.NowSec, c.EndSec), c.EndSec,
                        backLengthYalms: 0f, HazardCertainty.DeterministicStatic, c.CasterId,
                        0x310500u + (uint)i, dangerWeight: 3f));
                }

                for (var i = 0; i < _lineCount; i++)
                {
                    ref readonly var l = ref _lines[i];
                    var show = l.ExplosionsLeft > 2 ? 2 : l.ExplosionsLeft;
                    var pos = l.NextPosXZ;
                    var act = l.NextHitSec;
                    for (var s = 0; s < show; s++)
                    {
                        sink.SubmitHazard(HazardSpec.Rect(
                            pos, l.FacingRad, 25f, 2f,
                            CalcStart(world.NowSec, act), act,
                            backLengthYalms: 25f, HazardCertainty.DeterministicStatic, 0UL,
                            l.BaseId + (uint)s, dangerWeight: s == 0 ? 3f : 1.5f));
                        pos += l.AdvanceXZ;
                        act += StepSec;
                    }
                }
            }

            private void AddLine(Vector2 next, Vector2 advance, float facingRad, float activationSec)
            {
                if (_lineCount >= MaxLines)
                    return;

                var count = 0;
                var center = _arena.CenterXZ;
                var maxR = ArenaRadius + 2.5f;
                var p = next;
                while ((p - center).Length() <= maxR && count < 16)
                {
                    count++;
                    p += advance;
                }
                if (count == 0)
                    return;

                _lines[_lineCount++] = new RectLine
                {
                    NextPosXZ = next,
                    AdvanceXZ = advance,
                    FacingRad = facingRad,
                    NextHitSec = activationSec,
                    ExplosionsLeft = count,
                    BaseId = 0x310540u + (_nextLineId++ * 4u)
                };
            }

            private void RemoveInitialAt(int idx)
            {
                var rem = _initialCount - idx - 1;
                if (rem > 0)
                    Array.Copy(_initials, idx + 1, _initials, idx, rem);
                _initials[--_initialCount] = default;
            }

            private void RemoveLineAt(int idx)
            {
                var rem = _lineCount - idx - 1;
                if (rem > 0)
                    Array.Copy(_lines, idx + 1, _lines, idx, rem);
                _lines[--_lineCount] = default;
            }
        }

        private sealed class ArcanePursuitComponent : EncounterComponent
        {
            private const uint OidPursuitCharge = 0x40BCu;
            private const uint AidArcanePursuit = 35748u;
            private const uint AidFellForces = 35749u;
            private const uint AidLaser = 35750u;
            private const uint AidLaserSecond = 35757u;
            private const float KeepAway = 3.5f;
            private const int MaxLasers = 8;

            private struct LaserEntry
            {
                public ulong CasterId;
                public Vector2 OriginXZ;
                public float FacingRad;
                public float EndSec;
            }

            private readonly QuaquaArenaResolverComponent _arena;
            private readonly LaserEntry[] _lasers = new LaserEntry[MaxLasers];
            private int _laserCount;

            public ArcanePursuitComponent(EncounterModule module, QuaquaArenaResolverComponent arena) : base(module)
            {
                _arena = arena;
            }

            public override void Reset()
            {
                Array.Clear(_lasers, 0, _laserCount);
                _laserCount = 0;
            }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(AidArcanePursuit);
                sink.RegisterOwnedActionId(AidFellForces);
                sink.RegisterOwnedActionId(AidLaser);
                sink.RegisterOwnedActionId(AidLaserSecond);
            }

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if ((cast.ActionId != AidLaser && cast.ActionId != AidLaserSecond) || _laserCount >= MaxLasers)
                    return;

                _lasers[_laserCount++] = new LaserEntry
                {
                    CasterId = caster.EntityId,
                    OriginXZ = caster.PosXZ,
                    FacingRad = cast.RotationRad,
                    EndSec = CalcEnd(in cast, nowSec, 5f)
                };
            }

            public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId != AidLaser && cast.ActionId != AidLaserSecond)
                    return;
                for (var i = _laserCount - 1; i >= 0; i--)
                {
                    if (_lasers[i].CasterId == caster.EntityId)
                        RemoveLaserAt(i);
                }
            }

            public override void Update(in EncounterWorldView world)
            {
                for (var i = _laserCount - 1; i >= 0; i--)
                {
                    if (world.NowSec > _lasers[i].EndSec + 0.25f)
                        RemoveLaserAt(i);
                }
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                var seq = 0u;
                for (var i = 0; i < world.Actors.Length; i++)
                {
                    ref readonly var c = ref world.Actors[i];
                    if (c.DataId != OidPursuitCharge || c.IsDead)
                        continue;

                    sink.SubmitHazard(HazardSpec.Circle(
                        c.PosXZ, KeepAway, world.NowSec, world.NowSec + 1f,
                        HazardCertainty.DeterministicStatic, c.EntityId,
                        0x310600u + seq, dangerWeight: 5f));

                    var dir = MechanicsMath.DirectionFromFacing(c.FacingRad);
                    sink.SubmitHazard(new HazardSpec
                    {
                        Id = 0x310640u + seq,
                        Shape = HazardShape.Capsule,
                        Certainty = HazardCertainty.DeterministicStatic,
                        OriginXZ = c.PosXZ,
                        SecondaryXZ = c.PosXZ + dir * 8f,
                        Param1 = KeepAway,
                        OwnerEntityId = c.EntityId,
                        TargetPartyMask = PartyBitMask.All8,
                        StartSec = world.NowSec,
                        EndSec = world.NowSec + 2f,
                        DangerWeight = 2f
                    });

                    if (c.TargetId != 0UL && world.TryFindActor(c.TargetId, out var target))
                    {
                        sink.SubmitRadarMarker(new RadarMarkerSpec
                        {
                            Id = 0x310680u + seq,
                            Kind = RadarMarkerKind.LineLink,
                            PosXZ = c.PosXZ,
                            SecondaryXZ = target.PosXZ,
                            Label = "ORB"
                        });
                    }
                    seq++;
                }

                // Lasers are harmless to players and destroy chasing orbs.
                if (_laserCount == 0)
                    return;

                var bestGoal = _arena.CenterXZ;
                var bestGoalDistSq = float.MaxValue;
                var bestGoalEnd = world.NowSec + 5f;
                var hasGoal = false;
                var playerPos = world.Player.PosXZ;

                for (var i = 0; i < _laserCount; i++)
                {
                    ref readonly var l = ref _lasers[i];
                    var dir = MechanicsMath.DirectionFromFacing(l.FacingRad);
                    sink.SubmitRadarMarker(new RadarMarkerSpec
                    {
                        Id = 0x3106C0u + (uint)i,
                        Kind = RadarMarkerKind.LineLink,
                        PosXZ = l.OriginXZ,
                        SecondaryXZ = l.OriginXZ + dir * 50f,
                        Label = "LASER"
                    });

                    var t = Math.Clamp(Vector2.Dot(playerPos - l.OriginXZ, dir), 0f, 50f);
                    var proj = l.OriginXZ + dir * t;
                    var offset = proj - _arena.CenterXZ;
                    if (offset.Length() > ArenaRadius - 2f)
                        proj = _arena.CenterXZ + Vector2.Normalize(offset) * (ArenaRadius - 2f);

                    var dSq = Vector2.DistanceSquared(playerPos, proj);
                    if (dSq < bestGoalDistSq)
                    {
                        bestGoalDistSq = dSq;
                        bestGoal = proj;
                        bestGoalEnd = l.EndSec;
                        hasGoal = true;
                    }
                }

                if (hasGoal)
                {
                    sink.SubmitGoal(new GoalHintSpec
                    {
                        Kind = GoalHintKind.PointAnchor,
                        TargetXZ = bestGoal,
                        RadiusYalms = 2.5f,
                        TargetPartyMask = SelfMask(in world),
                        Weight = 5f,
                        StartSec = world.NowSec,
                        EndSec = bestGoalEnd,
                        IsMandatory = false
                    });
                }
            }

            private void RemoveLaserAt(int idx)
            {
                var rem = _laserCount - idx - 1;
                if (rem > 0)
                    Array.Copy(_lasers, idx + 1, _lasers, idx, rem);
                _lasers[--_laserCount] = default;
            }
        }

        private sealed class FlowingLanceComponent : EncounterComponent
        {
            private const uint AidCw = 35745u;
            private const uint AidCcw = 36049u;
            private const uint AidRest = 35746u;
            private const uint IconTurnRight = 235u;
            private const uint IconTurnLeft = 236u;
            private const int TotalCasts = 7;
            private const int MaxShown = 2;
            private const float StepSec = 2.1f;
            private const int MaxLances = 8;

            private struct LanceEntry
            {
                public Vector2 OriginXZ;
                public float BaseRot;
                public float Increment;
                public float FirstActivation;
                public int NumFinished;
                public float ImminentOverride;
                public uint BaseId;
            }

            private readonly LanceEntry[] _lances = new LanceEntry[MaxLances];
            private int _count;
            private uint _nextId = 1u;

            public FlowingLanceComponent(EncounterModule module) : base(module) { }

            public override void Reset()
            {
                Array.Clear(_lances, 0, _count);
                _count = 0;
                _nextId = 1u;
            }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(AidCw);
                sink.RegisterOwnedActionId(AidCcw);
                sink.RegisterOwnedActionId(AidRest);
                sink.RegisterOwnedHeadmarkerId(IconTurnRight);
                sink.RegisterOwnedHeadmarkerId(IconTurnLeft);
            }

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                switch (cast.ActionId)
                {
                    case AidCw:
                        if (_count < MaxLances)
                        {
                            _lances[_count++] = new LanceEntry
                            {
                                OriginXZ = caster.PosXZ,
                                BaseRot = cast.RotationRad,
                                Increment = -15f * DegToRad,
                                FirstActivation = CalcEnd(in cast, nowSec, 8f),
                                BaseId = 0x310700u + (_nextId++ * 4u)
                            };
                        }
                        break;
                    case AidCcw:
                        if (_count < MaxLances)
                        {
                            _lances[_count++] = new LanceEntry
                            {
                                OriginXZ = caster.PosXZ,
                                BaseRot = cast.RotationRad,
                                Increment = 15f * DegToRad,
                                FirstActivation = CalcEnd(in cast, nowSec, 8f),
                                BaseId = 0x310700u + (_nextId++ * 4u)
                            };
                        }
                        break;
                    case AidRest:
                    {
                        var idx = FindLance(caster.PosXZ, cast.HasLocation ? cast.LocationXZ : caster.PosXZ);
                        if (idx >= 0)
                        {
                            ref var l = ref _lances[idx];
                            l.BaseRot = cast.RotationRad - l.NumFinished * l.Increment;
                            l.ImminentOverride = CalcEnd(in cast, nowSec, 1f);
                        }
                        break;
                    }
                }
            }

            public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId != AidCw && cast.ActionId != AidCcw && cast.ActionId != AidRest)
                    return;

                var idx = FindLance(caster.PosXZ, cast.HasLocation ? cast.LocationXZ : caster.PosXZ);
                if (idx < 0)
                    return;

                ref var l = ref _lances[idx];
                l.NumFinished++;
                l.ImminentOverride = 0f;
                if (l.NumFinished >= TotalCasts)
                    RemoveAt(idx);
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                for (var li = 0; li < _count; li++)
                {
                    ref readonly var l = ref _lances[li];
                    var remaining = TotalCasts - l.NumFinished;
                    if (remaining <= 0)
                        continue;

                    var show = remaining > MaxShown ? MaxShown : remaining;
                    for (var i = 0; i < show; i++)
                    {
                        var idx = l.NumFinished + i;
                        var rot = MechanicsMath.NormalizeSignedAngle(l.BaseRot + idx * l.Increment);
                        var time = i == 0 && l.ImminentOverride > 0f
                            ? l.ImminentOverride
                            : l.FirstActivation + StepSec * idx;
                        sink.SubmitHazard(HazardSpec.Cross(
                            l.OriginXZ, rot, 24f, 6f,
                            CalcStart(world.NowSec, time), time,
                            HazardCertainty.DeterministicStatic, 0UL,
                            l.BaseId + (uint)i, dangerWeight: i == 0 ? 4f : 1.5f));
                    }
                }
            }

            private int FindLance(Vector2 casterPos, Vector2 locXZ)
            {
                for (var i = 0; i < _count; i++)
                {
                    if (AlmostEqual(_lances[i].OriginXZ, casterPos, 1f))
                        return i;
                }
                for (var i = 0; i < _count; i++)
                {
                    if (AlmostEqual(_lances[i].OriginXZ, locXZ, 1f))
                        return i;
                }
                return -1;
            }

            private void RemoveAt(int idx)
            {
                var rem = _count - idx - 1;
                if (rem > 0)
                    Array.Copy(_lances, idx + 1, _lances, idx, rem);
                _lances[--_count] = default;
            }
        }
    }

    // -------------------------------------------------------------------------
    // Boss 3: Ketuduke (0x4091)
    // -------------------------------------------------------------------------
    private sealed class V032KetudukeModule : EncounterModule
    {
        private static readonly Vector2 ArenaCenterXZ = new(-790f, -395f);
        private const uint SidBubble = 3745u;

        public V032KetudukeModule()
            : base(ArenaBoundsSpec.Rect(ArenaCenterXZ, 20f, 20f))
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            var hydrosurge = new HydrosurgeComponent(this);
            ActivatePersistentComponent(hydrosurge);
            ActivatePersistentComponent(new SpringCrystalsComponent(this, hydrosurge));
            ActivatePersistentComponent(new StrewnBubblesComponent(this));
            ActivatePersistentComponent(new TwintidesComponent(this));
            ActivatePersistentComponent(new BlowingBubblesComponent(this));
            ActivatePersistentComponent(new TidalWaveComponent(this));
            ActivatePersistentComponent(new WaterIIIComponent(this));
            ActivatePersistentComponent(new WavefoamBubblesComponent(this));
            ActivatePersistentComponent(new AerialShockComponent(this));
            ActivatePersistentComponent(new HundredLashingsComponent(this));
            ActivatePersistentComponent(new RoarHintComponent(this));

            ActivatePersistentComponent(new KnockbackComponent(this, 35471u, 20f, isRadial: false, ignoreImmunity: true, isDrawIn: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 35490u, HazardShape.Circle, 5f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 3f));
            ActivatePersistentComponent(new CombatHintsComponent(this, [
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 35482u, StatusId = 0u, Severity = 3, HintCode = "shock" },
                new CombatHintRule { Kind = CombatHintKind.TankBuster, ActionId = 35491u, StatusId = 0u, Severity = 4, HintCode = "hydroblast" },
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 35476u, StatusId = 0u, Severity = 3, HintCode = "bubble_net_sand" },
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 35457u, StatusId = 0u, Severity = 3, HintCode = "bubble_net" },
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 35493u, StatusId = 0u, Severity = 3, HintCode = "tidal_roar" },
            ]));
        }

        private sealed class RoarHintComponent : EncounterComponent
        {
            private const uint AidRoar = 35474u;
            private const uint AidTidalRoarAoe = 35494u;
            private const uint AidUpdraftAoe = 36112u;
            private const uint AidUpdraftStoneAoe = 35478u;
            private bool _active;

            public RoarHintComponent(EncounterModule module) : base(module) { }

            public override void Reset() => _active = false;

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(AidRoar);
                sink.RegisterOwnedActionId(AidTidalRoarAoe);
                sink.RegisterOwnedActionId(AidUpdraftAoe);
                sink.RegisterOwnedActionId(AidUpdraftStoneAoe);
            }

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == AidRoar)
                    _active = true;
            }

            public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == AidRoar)
                    _active = false;
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (!_active)
                    return;
                sink.SubmitRadarMarker(new RadarMarkerSpec
                {
                    Id = 0x320010u,
                    Kind = RadarMarkerKind.TextHint,
                    PosXZ = ArenaCenterXZ,
                    RadiusYalms = 1f,
                    Label = "ZARATAN_SPAWN"
                });
            }
        }

        private sealed class HydrosurgeComponent : EncounterComponent
        {
            private const uint AidHydrosurge = 35467u;
            private const uint AidHydrosurgeAoe = 35468u;
            private const uint AidFlukeTyphoonAnila = 35471u;

            private bool _active;
            private Vector2 _originXZ;
            private float _facingRad;

            public bool Active => _active;

            public HydrosurgeComponent(EncounterModule module) : base(module) { }

            public override void Reset() => _active = false;

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(AidHydrosurge);
                sink.RegisterOwnedActionId(AidHydrosurgeAoe);
            }

            public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == AidHydrosurgeAoe)
                {
                    _active = true;
                    _originXZ = caster.PosXZ;
                    _facingRad = cast.RotationRad;
                }
            }

            public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == AidFlukeTyphoonAnila)
                    _active = false;
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (!_active)
                    return;
                sink.SubmitHazard(HazardSpec.Rect(
                    _originXZ, _facingRad, 20f, 5f, world.NowSec, world.NowSec + 1f,
                    backLengthYalms: 20f, HazardCertainty.DeterministicStatic, 0UL,
                    AidHydrosurgeAoe, dangerWeight: 3f, actionId: AidHydrosurgeAoe));
            }
        }

        private sealed class SpringCrystalsComponent : EncounterComponent
        {
            private const uint OidSphere = 0x4092u;
            private const uint OidRect = 0x4093u;
            private const uint AidSpringCrystals = 35449u;
            private const uint AidSphereAppear = 35450u;
            private const uint AidRectAppear = 35451u;
            private const uint AidSaturateSphere = 35452u;
            private const uint AidSaturateSphereFast = 35453u;
            private const uint AidSaturateRect = 35454u;
            private const uint AidSaturateRectFast = 35455u;
            private const int MaxCrystals = 16;

            private struct CrystalEntry
            {
                public ulong EntityId;
                public Vector2 OriginXZ;
                public float FacingRad;
                public float EndSec;
                public bool IsRect;
            }

            private readonly HydrosurgeComponent _hydrosurge;
            private readonly CrystalEntry[] _crystals = new CrystalEntry[MaxCrystals];
            private int _count;

            public SpringCrystalsComponent(EncounterModule module, HydrosurgeComponent hydrosurge) : base(module)
            {
                _hydrosurge = hydrosurge;
            }

            public override void Reset()
            {
                Array.Clear(_crystals, 0, _count);
                _count = 0;
            }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(AidSpringCrystals);
                sink.RegisterOwnedActionId(AidSphereAppear);
                sink.RegisterOwnedActionId(AidRectAppear);
                sink.RegisterOwnedActionId(AidSaturateSphere);
                sink.RegisterOwnedActionId(AidSaturateSphereFast);
                sink.RegisterOwnedActionId(AidSaturateRect);
                sink.RegisterOwnedActionId(AidSaturateRectFast);
            }

            public override void OnActorCreated(in EncounterActor actor, float nowSec)
            {
                if (actor.DataId != OidSphere && actor.DataId != OidRect)
                    return;
                if (_count >= MaxCrystals)
                    return;

                _crystals[_count++] = new CrystalEntry
                {
                    EntityId = actor.EntityId,
                    OriginXZ = actor.PosXZ,
                    FacingRad = actor.FacingRad,
                    EndSec = nowSec + 15f,
                    IsRect = actor.DataId == OidRect
                };
            }

            public override void OnStatusGain(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
            {
                if (status.StatusId != SidBubble || (actor.DataId != OidSphere && actor.DataId != OidRect))
                    return;

                var idx = FindCrystal(actor.EntityId);
                if (idx < 0)
                    return;
                // Bubbled crystals shift 20y across the arena midline.
                var shiftX = _crystals[idx].OriginXZ.X < ArenaCenterXZ.X ? 20f : -20f;
                _crystals[idx].OriginXZ = new Vector2(_crystals[idx].OriginXZ.X + shiftX, _crystals[idx].OriginXZ.Y);
            }

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId is not (AidSaturateSphere or AidSaturateSphereFast or AidSaturateRect or AidSaturateRectFast))
                    return;

                var idx = FindCrystal(caster.EntityId);
                if (idx < 0)
                    return;

                _crystals[idx].OriginXZ = caster.PosXZ;
                _crystals[idx].FacingRad = cast.RotationRad;
                _crystals[idx].EndSec = CalcEnd(in cast, nowSec, 3f);
            }

            public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId is not (AidSaturateSphere or AidSaturateSphereFast or AidSaturateRect or AidSaturateRectFast))
                    return;
                RemoveCrystal(caster.EntityId);
            }

            public override void OnActorDestroyed(in EncounterActor actor, float nowSec)
            {
                if (actor.DataId == OidSphere || actor.DataId == OidRect)
                    RemoveCrystal(actor.EntityId);
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                var weight = _hydrosurge.Active ? 0.25f : 2.5f;
                for (var i = 0; i < _count; i++)
                {
                    ref readonly var c = ref _crystals[i];
                    var id = 0x320100u + unchecked((uint)c.EntityId & 0xFFu);
                    var startSec = CalcStart(world.NowSec, c.EndSec);
                    if (c.IsRect)
                    {
                        sink.SubmitHazard(HazardSpec.Rect(
                            c.OriginXZ, c.FacingRad, 38f, 5f, startSec, c.EndSec,
                            backLengthYalms: 38f, HazardCertainty.DeterministicStatic, c.EntityId,
                            id, dangerWeight: weight));
                    }
                    else
                    {
                        sink.SubmitHazard(HazardSpec.Circle(
                            c.OriginXZ, 8f, startSec, c.EndSec,
                            HazardCertainty.DeterministicStatic, c.EntityId,
                            id, dangerWeight: weight));
                    }
                }
            }

            private int FindCrystal(ulong entityId)
            {
                for (var i = 0; i < _count; i++)
                {
                    if (_crystals[i].EntityId == entityId)
                        return i;
                }
                return -1;
            }

            private void RemoveCrystal(ulong entityId)
            {
                var idx = FindCrystal(entityId);
                if (idx < 0)
                    return;
                var rem = _count - idx - 1;
                if (rem > 0)
                    Array.Copy(_crystals, idx + 1, _crystals, idx, rem);
                _crystals[--_count] = default;
            }
        }

        private sealed class StrewnBubblesComponent : EncounterComponent
        {
            private const uint OidBubbleStrewer = 0x1EB936u;
            private const uint AidStrewnBubbles = 35462u;
            private const uint AidSphereShatter = 35463u;
            private const int MaxStrewers = 16;

            private struct StrewerEntry
            {
                public Vector2 OriginXZ;
                public float FacingRad;
                public float EndSec;
            }

            private readonly StrewerEntry[] _strewers = new StrewerEntry[MaxStrewers];
            private int _count;

            public StrewnBubblesComponent(EncounterModule module) : base(module) { }

            public override void Reset()
            {
                Array.Clear(_strewers, 0, _count);
                _count = 0;
            }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(AidStrewnBubbles);
                sink.RegisterOwnedActionId(AidSphereShatter);
            }

            public override void OnActorCreated(in EncounterActor actor, float nowSec)
            {
                if (actor.DataId != OidBubbleStrewer || _count >= MaxStrewers)
                    return;

                _strewers[_count++] = new StrewerEntry
                {
                    OriginXZ = actor.PosXZ,
                    FacingRad = actor.FacingRad,
                    EndSec = nowSec + 5.8f
                };
            }

            public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId != AidSphereShatter)
                    return;
                for (var i = _count - 1; i >= 0; i--)
                {
                    if (AlmostEqual(_strewers[i].OriginXZ, caster.PosXZ, 1f))
                    {
                        var rem = _count - i - 1;
                        if (rem > 0)
                            Array.Copy(_strewers, i + 1, _strewers, i, rem);
                        _strewers[--_count] = default;
                    }
                }
            }

            public override void Update(in EncounterWorldView world)
            {
                for (var i = _count - 1; i >= 0; i--)
                {
                    if (world.NowSec > _strewers[i].EndSec + 3f)
                    {
                        var rem = _count - i - 1;
                        if (rem > 0)
                            Array.Copy(_strewers, i + 1, _strewers, i, rem);
                        _strewers[--_count] = default;
                    }
                }
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                var show = _count > 4 ? 4 : _count;
                for (var i = 0; i < show; i++)
                {
                    ref readonly var s = ref _strewers[i];
                    sink.SubmitHazard(HazardSpec.Rect(
                        s.OriginXZ, s.FacingRad, 20f, 5f,
                        CalcStart(world.NowSec, s.EndSec), s.EndSec,
                        backLengthYalms: 0f, HazardCertainty.DeterministicStatic, 0UL,
                        0x320200u + (uint)i, dangerWeight: 2.5f, actionId: AidSphereShatter));
                }
            }
        }

        private sealed class TwintidesComponent : EncounterComponent
        {
            private const uint AidReceding = 35485u;
            private const uint AidFarTide = 35488u;
            private const uint AidEncroaching = 35487u;
            private const uint AidNearTide = 35486u;
            private const int MaxQueue = 8;

            private struct TideEntry
            {
                public Vector2 OriginXZ;
                public bool IsDonut;
                public float EndSec;
            }

            private readonly TideEntry[] _queue = new TideEntry[MaxQueue];
            private int _count;

            public TwintidesComponent(EncounterModule module) : base(module) { }

            public override void Reset()
            {
                Array.Clear(_queue, 0, _count);
                _count = 0;
            }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(AidReceding);
                sink.RegisterOwnedActionId(AidFarTide);
                sink.RegisterOwnedActionId(AidEncroaching);
                sink.RegisterOwnedActionId(AidNearTide);
            }

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == AidReceding)
                {
                    var endSec = CalcEnd(in cast, nowSec, 5f);
                    Enqueue(caster.PosXZ, false, endSec);
                    Enqueue(caster.PosXZ, true, endSec + 3.6f);
                }
                else if (cast.ActionId == AidEncroaching)
                {
                    var endSec = CalcEnd(in cast, nowSec, 5f);
                    Enqueue(caster.PosXZ, true, endSec);
                    Enqueue(caster.PosXZ, false, endSec + 3.6f);
                }
            }

            public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId is not (AidReceding or AidEncroaching or AidFarTide or AidNearTide))
                    return;
                if (_count > 0)
                    Dequeue();
            }

            public override void Update(in EncounterWorldView world)
            {
                while (_count > 0 && world.NowSec > _queue[0].EndSec + 1.5f)
                    Dequeue();
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (_count == 0)
                    return;

                ref readonly var t = ref _queue[0];
                var startSec = CalcStart(world.NowSec, t.EndSec);
                if (t.IsDonut)
                {
                    sink.SubmitHazard(HazardSpec.Donut(
                        t.OriginXZ, 8f, 60f, startSec, t.EndSec,
                        HazardCertainty.DeterministicStatic, 0UL, AidFarTide, dangerWeight: 3f, actionId: AidFarTide));
                }
                else
                {
                    sink.SubmitHazard(HazardSpec.Circle(
                        t.OriginXZ, 14f, startSec, t.EndSec,
                        HazardCertainty.DeterministicStatic, 0UL, AidNearTide, dangerWeight: 3f, actionId: AidNearTide));
                }
            }

            private void Enqueue(Vector2 originXZ, bool isDonut, float endSec)
            {
                if (_count < MaxQueue)
                    _queue[_count++] = new TideEntry { OriginXZ = originXZ, IsDonut = isDonut, EndSec = endSec };
            }

            private void Dequeue()
            {
                var rem = _count - 1;
                if (rem > 0)
                    Array.Copy(_queue, 1, _queue, 0, rem);
                _queue[--_count] = default;
            }
        }

        private sealed class BlowingBubblesComponent : EncounterComponent
        {
            private const uint OidAiryBubble = 0x4095u;
            private const uint AidBlowingBubbles = 35464u;

            public BlowingBubblesComponent(EncounterModule module) : base(module) { }

            public override void RegisterOwnedIds(IMechanicSink sink) => sink.RegisterOwnedActionId(AidBlowingBubbles);

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                var seq = 0u;
                for (var i = 0; i < world.Actors.Length; i++)
                {
                    ref readonly var a = ref world.Actors[i];
                    if (a.DataId != OidAiryBubble || a.IsDead)
                        continue;

                    sink.SubmitHazard(HazardSpec.Circle(
                        a.PosXZ, 5f, world.NowSec, world.NowSec + 1f,
                        HazardCertainty.DeterministicStatic, a.EntityId,
                        0x320300u + seq++, dangerWeight: 2.5f, actionId: AidBlowingBubbles));
                }
            }
        }

        private sealed class TidalWaveComponent : EncounterComponent
        {
            private const uint AidTidalWave = 36113u;
            private const uint AidTidalWaveAoe = 36114u;
            private const float KnockbackDistance = 27f;

            private bool _active;
            private Vector2 _originXZ;
            private float _facingRad;
            private float _startSec;
            private float _endSec;

            public TidalWaveComponent(EncounterModule module) : base(module) { }

            public override void Reset() => _active = false;

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(AidTidalWave);
                sink.RegisterOwnedActionId(AidTidalWaveAoe);
            }

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId != AidTidalWaveAoe)
                    return;
                _active = true;
                _originXZ = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
                _facingRad = cast.RotationRad;
                _startSec = nowSec;
                _endSec = CalcEnd(in cast, nowSec, 6f);
            }

            public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == AidTidalWaveAoe)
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
                    Kind = KinematicsKind.Knockback,
                    OriginXZ = _originXZ,
                    DirectionRad = _facingRad,
                    DistanceYalms = KnockbackDistance,
                    StartSec = _startSec,
                    EndSec = _endSec,
                    IsRadial = false,
                    ImmuneCanNegate = false,
                    TargetPartyMask = PartyBitMask.All8
                });

                sink.SubmitGoal(new GoalHintSpec
                {
                    Kind = GoalHintKind.PointAnchor,
                    TargetXZ = _originXZ,
                    RadiusYalms = 4f,
                    TargetPartyMask = SelfMask(in world),
                    Weight = 8f,
                    StartSec = world.NowSec,
                    EndSec = _endSec,
                    DeadbandYalms = 1f,
                    IsMandatory = true
                });
            }
        }

        private sealed class WaterIIIComponent : EncounterComponent
        {
            private const uint OidSummonedApa = 0x4113u;
            private const uint AidWaterIII = 36116u;
            private const uint AidWaterIIIApply = 36125u;
            private const uint TetherGood = 1u;
            private const uint TetherStretch = 57u;
            private const float MinStretch = 20f;
            private const int MaxEntries = 8;

            private struct CasterEntry
            {
                public ulong EntityId;
                public Vector2 PosXZ;
                public float EndSec;
            }

            private struct WaterTether
            {
                public ulong ApaId;
                public ulong TargetId;
                public bool Stretched;
            }

            private readonly CasterEntry[] _casters = new CasterEntry[MaxEntries];
            private int _casterCount;
            private readonly WaterTether[] _tethers = new WaterTether[MaxEntries];
            private int _tetherCount;

            public WaterIIIComponent(EncounterModule module) : base(module) { }

            public override void Reset()
            {
                Array.Clear(_casters, 0, _casterCount);
                _casterCount = 0;
                Array.Clear(_tethers, 0, _tetherCount);
                _tetherCount = 0;
            }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(AidWaterIII);
                sink.RegisterOwnedActionId(AidWaterIIIApply);
                sink.RegisterOwnedTetherId(TetherGood);
                sink.RegisterOwnedTetherId(TetherStretch);
            }

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId != AidWaterIII || _casterCount >= MaxEntries)
                    return;
                _casters[_casterCount++] = new CasterEntry
                {
                    EntityId = caster.EntityId,
                    PosXZ = caster.PosXZ,
                    EndSec = CalcEnd(in cast, nowSec, 10f)
                };
            }

            public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId != AidWaterIII)
                    return;
                for (var i = _casterCount - 1; i >= 0; i--)
                {
                    if (_casters[i].EntityId == caster.EntityId)
                        RemoveCasterAt(i);
                }
            }

            public override void OnTethered(in EncounterActor source, in ActorTetherEvent tether, float nowSec)
            {
                if ((tether.TetherId != TetherGood && tether.TetherId != TetherStretch) || source.DataId != OidSummonedApa)
                    return;

                for (var i = _tetherCount - 1; i >= 0; i--)
                {
                    if (_tethers[i].ApaId == source.EntityId || _tethers[i].TargetId == tether.TargetEntityId)
                        RemoveTetherAt(i);
                }
                if (_tetherCount < MaxEntries)
                {
                    _tethers[_tetherCount++] = new WaterTether
                    {
                        ApaId = source.EntityId,
                        TargetId = tether.TargetEntityId,
                        Stretched = tether.TetherId == TetherGood
                    };
                }
            }

            public override void OnUntethered(in EncounterActor source, in ActorTetherEvent tether, float nowSec)
            {
                if (source.DataId != OidSummonedApa)
                    return;
                for (var i = _tetherCount - 1; i >= 0; i--)
                {
                    if (_tethers[i].ApaId == source.EntityId)
                        RemoveTetherAt(i);
                }
            }

            public override void Update(in EncounterWorldView world)
            {
                for (var i = _casterCount - 1; i >= 0; i--)
                {
                    if (world.TryFindActor(_casters[i].EntityId, out var apa) && !apa.IsDead)
                        _casters[i].PosXZ = apa.PosXZ;
                    if (world.NowSec > _casters[i].EndSec + 0.25f)
                        RemoveCasterAt(i);
                }
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                for (var i = 0; i < _casterCount; i++)
                {
                    ref readonly var c = ref _casters[i];
                    sink.SubmitHazard(HazardSpec.Circle(
                        c.PosXZ, MinStretch, CalcStart(world.NowSec, c.EndSec), c.EndSec,
                        HazardCertainty.DeterministicStatic, c.EntityId,
                        0x320400u + (uint)i, dangerWeight: 2.5f));
                }

                var selfId = world.Player.EntityId;
                for (var i = 0; i < _tetherCount; i++)
                {
                    ref readonly var t = ref _tethers[i];
                    if (t.TargetId != selfId || !world.TryFindActor(t.ApaId, out var apa))
                        continue;

                    sink.SubmitRadarMarker(new RadarMarkerSpec
                    {
                        Id = 0x320480u + (uint)i,
                        Kind = RadarMarkerKind.LineLink,
                        PosXZ = apa.PosXZ,
                        SecondaryXZ = world.Player.PosXZ,
                        Label = t.Stretched ? "OK" : "STRETCH"
                    });

                    if (!t.Stretched)
                    {
                        var endSec = world.NowSec + 5f;
                        for (var c = 0; c < _casterCount; c++)
                        {
                            if (_casters[c].EntityId == t.ApaId)
                            {
                                endSec = _casters[c].EndSec;
                                break;
                            }
                        }
                        sink.SubmitGoal(new GoalHintSpec
                        {
                            Kind = GoalHintKind.StayOutside,
                            TargetXZ = apa.PosXZ,
                            RadiusYalms = MinStretch,
                            TargetEntityId = t.ApaId,
                            TargetPartyMask = SelfMask(in world),
                            Weight = 8f,
                            StartSec = world.NowSec,
                            EndSec = endSec,
                            IsMandatory = true
                        });
                    }
                }
            }

            private void RemoveCasterAt(int idx)
            {
                var rem = _casterCount - idx - 1;
                if (rem > 0)
                    Array.Copy(_casters, idx + 1, _casters, idx, rem);
                _casters[--_casterCount] = default;
            }

            private void RemoveTetherAt(int idx)
            {
                var rem = _tetherCount - idx - 1;
                if (rem > 0)
                    Array.Copy(_tethers, idx + 1, _tethers, idx, rem);
                _tethers[--_tetherCount] = default;
            }
        }

        private sealed class WavefoamBubblesComponent : EncounterComponent
        {
            private const uint OidWavefoamBubble = 0x4094u;
            private const uint OidOgrebon = 0x4098u;
            private const uint AidFlukeTyphoonAnila = 35471u;
            private const uint AidAerialShockAoe = 35484u;
            private const uint AidUpdraftStoneAoe = 35478u;
            private const int MaxBubbles = 8;

            private struct BubbleEntry
            {
                public Vector2 PosXZ;
                public float ActivationSec;
            }

            private readonly BubbleEntry[] _bubbles = new BubbleEntry[MaxBubbles];
            private int _count;
            private bool _ogrebonBubbled;

            public WavefoamBubblesComponent(EncounterModule module) : base(module) { }

            public override void Reset()
            {
                Array.Clear(_bubbles, 0, _count);
                _count = 0;
                _ogrebonBubbled = false;
            }

            public override void OnActorCreated(in EncounterActor actor, float nowSec)
            {
                if (actor.DataId != OidWavefoamBubble || _ogrebonBubbled)
                    return;
                AddBubble(actor.PosXZ, nowSec + 12f);
            }

            public override void OnActorDestroyed(in EncounterActor actor, float nowSec)
            {
                if (actor.DataId != OidWavefoamBubble)
                    return;
                for (var i = _count - 1; i >= 0; i--)
                {
                    if (AlmostEqual(_bubbles[i].PosXZ, actor.PosXZ, 1f))
                        RemoveAt(i);
                }
            }

            public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId is AidFlukeTyphoonAnila or AidAerialShockAoe or AidUpdraftStoneAoe)
                    _count = 0;
            }

            public override void Update(in EncounterWorldView world)
            {
                var foundOgrebon = false;
                var bubbled = false;
                for (var i = 0; i < world.Actors.Length; i++)
                {
                    ref readonly var a = ref world.Actors[i];
                    if (a.DataId == OidOgrebon && !a.IsDead)
                    {
                        foundOgrebon = true;
                        bubbled |= world.HasStatus(a.EntityId, SidBubble);
                    }
                }

                if (!foundOgrebon)
                {
                    _ogrebonBubbled = false;
                    return;
                }

                _ogrebonBubbled = bubbled;
                if (_ogrebonBubbled)
                {
                    _count = 0;
                    return;
                }

                for (var i = 0; i < world.Actors.Length; i++)
                {
                    ref readonly var b = ref world.Actors[i];
                    if (b.DataId == OidWavefoamBubble && !b.IsDead)
                        AddBubble(b.PosXZ, world.NowSec + 8f);
                }
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (_ogrebonBubbled)
                {
                    var seq = 0u;
                    for (var i = 0; i < world.Actors.Length; i++)
                    {
                        ref readonly var b = ref world.Actors[i];
                        if (b.DataId != OidWavefoamBubble || b.IsDead)
                            continue;
                        sink.SubmitHazard(HazardSpec.Circle(
                            b.PosXZ, 2f, world.NowSec, world.NowSec + 1f,
                            HazardCertainty.DeterministicStatic, b.EntityId,
                            0x320500u + seq++, dangerWeight: 3f));
                    }
                    return;
                }

                if (_count == 0)
                    return;

                var bestIdx = 0;
                var bestDistSq = float.MaxValue;
                var playerPos = world.Player.PosXZ;
                for (var i = 0; i < _count; i++)
                {
                    sink.SubmitRadarMarker(new RadarMarkerSpec
                    {
                        Id = 0x320580u + (uint)i,
                        Kind = RadarMarkerKind.CircleRing,
                        PosXZ = _bubbles[i].PosXZ,
                        RadiusYalms = 2f,
                        Label = "BUBBLE"
                    });
                    var dSq = Vector2.DistanceSquared(_bubbles[i].PosXZ, playerPos);
                    if (dSq < bestDistSq)
                    {
                        bestDistSq = dSq;
                        bestIdx = i;
                    }
                }

                sink.SubmitGoal(new GoalHintSpec
                {
                    Kind = GoalHintKind.SoakDisk,
                    TargetXZ = _bubbles[bestIdx].PosXZ,
                    RadiusYalms = 2f,
                    TargetPartyMask = SelfMask(in world),
                    Weight = 6f,
                    StartSec = world.NowSec,
                    EndSec = _bubbles[bestIdx].ActivationSec,
                    DeadbandYalms = 0.5f,
                    IsMandatory = true
                });
            }

            private void AddBubble(Vector2 posXZ, float activationSec)
            {
                for (var i = 0; i < _count; i++)
                {
                    if (AlmostEqual(_bubbles[i].PosXZ, posXZ, 1f))
                        return;
                }
                if (_count < MaxBubbles)
                    _bubbles[_count++] = new BubbleEntry { PosXZ = posXZ, ActivationSec = activationSec };
            }

            private void RemoveAt(int idx)
            {
                var rem = _count - idx - 1;
                if (rem > 0)
                    Array.Copy(_bubbles, idx + 1, _bubbles, idx, rem);
                _count--;
            }
        }

        private sealed class AerialShockComponent : EncounterComponent
        {
            private const uint OidOgrebon = 0x4098u;
            private const uint AidAerialShock = 35483u;
            private const uint AidAerialShockAoe = 35484u;

            private bool _active;
            private ulong _casterId;
            private Vector2 _originXZ;
            private float _endSec;

            public AerialShockComponent(EncounterModule module) : base(module) { }

            public override void Reset() => _active = false;

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(AidAerialShock);
                sink.RegisterOwnedActionId(AidAerialShockAoe);
            }

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId != AidAerialShockAoe)
                    return;
                _active = true;
                _casterId = caster.EntityId;
                _originXZ = caster.PosXZ;
                _endSec = CalcEnd(in cast, nowSec, 9.7f);
            }

            public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == AidAerialShockAoe)
                    _active = false;
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (!_active)
                    return;

                for (var i = 0; i < world.Actors.Length; i++)
                {
                    ref readonly var o = ref world.Actors[i];
                    if (o.DataId == OidOgrebon && world.HasStatus(o.EntityId, SidBubble))
                        return;
                }

                sink.SubmitHazard(HazardSpec.Circle(
                    _originXZ, 35f, CalcStart(world.NowSec, _endSec), _endSec,
                    HazardCertainty.DeterministicStatic, _casterId, AidAerialShockAoe, dangerWeight: 4f, actionId: AidAerialShockAoe));
            }
        }

        private sealed class HundredLashingsComponent : EncounterComponent
        {
            private const uint OidZaratan = 0x409Au;
            private const uint AidHundredLashings = 35479u;
            private const uint AidHundredLashingsVisual = 35480u;
            private const uint AidHundredLashingsElevated = 35481u;
            private const int MaxEntries = 8;

            private struct LashingEntry
            {
                public ulong CasterId;
                public Vector2 OriginXZ;
                public float FacingRad;
                public float EndSec;
                public bool Bubbled;
            }

            private readonly LashingEntry[] _entries = new LashingEntry[MaxEntries];
            private int _count;

            public HundredLashingsComponent(EncounterModule module) : base(module) { }

            public override void Reset()
            {
                Array.Clear(_entries, 0, _count);
                _count = 0;
            }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(AidHundredLashings);
                sink.RegisterOwnedActionId(AidHundredLashingsVisual);
                sink.RegisterOwnedActionId(AidHundredLashingsElevated);
            }

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId != AidHundredLashings || _count >= MaxEntries)
                    return;
                _entries[_count++] = new LashingEntry
                {
                    CasterId = caster.EntityId,
                    OriginXZ = caster.PosXZ,
                    FacingRad = cast.RotationRad,
                    EndSec = CalcEnd(in cast, nowSec, 15.5f),
                    Bubbled = false
                };
            }

            public override void OnStatusGain(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
            {
                if (status.StatusId != SidBubble || actor.DataId != OidZaratan)
                    return;
                for (var i = 0; i < _count; i++)
                {
                    if (_entries[i].CasterId == actor.EntityId)
                        _entries[i].Bubbled = true;
                }
            }

            public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId is not (AidHundredLashings or AidHundredLashingsVisual or AidHundredLashingsElevated))
                    return;
                for (var i = _count - 1; i >= 0; i--)
                {
                    if (_entries[i].CasterId == caster.EntityId)
                        RemoveAt(i);
                }
            }

            public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId != AidHundredLashings && cast.ActionId != AidHundredLashingsElevated)
                    return;
                for (var i = _count - 1; i >= 0; i--)
                {
                    if (_entries[i].CasterId == caster.EntityId || AlmostEqual(_entries[i].OriginXZ, caster.PosXZ, 1f))
                        RemoveAt(i);
                }
            }

            public override void Update(in EncounterWorldView world)
            {
                for (var i = _count - 1; i >= 0; i--)
                {
                    if (world.HasStatus(_entries[i].CasterId, SidBubble))
                        _entries[i].Bubbled = true;
                    if (world.NowSec > _entries[i].EndSec + 0.5f)
                        RemoveAt(i);
                }
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                for (var i = 0; i < _count; i++)
                {
                    ref readonly var e = ref _entries[i];
                    if (e.Bubbled)
                        continue;

                    sink.SubmitHazard(HazardSpec.Cone(
                        e.OriginXZ, e.FacingRad, 60f, 90f * DegToRad,
                        CalcStart(world.NowSec, e.EndSec), e.EndSec,
                        HazardCertainty.DeterministicStatic, e.CasterId,
                        0x320600u + (uint)i, dangerWeight: 3f));
                }
            }

            private void RemoveAt(int idx)
            {
                var rem = _count - idx - 1;
                if (rem > 0)
                    Array.Copy(_entries, idx + 1, _entries, idx, rem);
                _entries[--_count] = default;
            }
        }
    }

    // -------------------------------------------------------------------------
    // Boss 4: Loquloqui (0x3FD6)
    // -------------------------------------------------------------------------
    private sealed class V035LoquloquiModule : EncounterModule
    {
        private static readonly Vector2 ArenaCenterXZ = new(950f, -860f);
        private const float InitialHalfW = 25f;
        private const float InitialHalfH = 20f;
        private const float ShrunkHalfW = 20f;
        private const float ShrunkHalfH = 15f;

        public V035LoquloquiModule()
            : base(ArenaBoundsSpec.Rect(ArenaCenterXZ, InitialHalfW, InitialHalfH))
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new LongLostLightArenaComponent(this));
            ActivatePersistentComponent(new PliantPetalsComponent(this));
            ActivatePersistentComponent(new BrilliantBlossomsComponent(this));
            ActivatePersistentComponent(new ShockwaveComponent(this));

            ActivatePersistentComponent(new SimpleAoeComponent(this, 34765u, HazardShape.Circle, 7f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 5f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 36152u, HazardShape.Circle, 18f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 5.7f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 34755u, HazardShape.Circle, 12f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 8f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 34754u, HazardShape.Circle, 4f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 8f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 34753u, HazardShape.Rect, 35f, 5f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 8f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 34752u, HazardShape.Rect, 35f, 1f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 8f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 34749u, HazardShape.Rect, 25f, 20f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 6f));
            ActivatePersistentComponent(new CombatHintsComponent(this, [
                new CombatHintRule { Kind = CombatHintKind.TankBuster, ActionId = 34750u, StatusId = 0u, Severity = 4, HintCode = "protective_will" },
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 34748u, StatusId = 0u, Severity = 3, HintCode = "long_lost_light" },
            ]));
        }

        private sealed class LongLostLightArenaComponent : EncounterComponent
        {
            private const uint AidLongLostLight = 34748u;
            private bool _shrunk;

            public LongLostLightArenaComponent(EncounterModule module) : base(module) { }

            public override void Reset()
            {
                _shrunk = false;
                Module.ClearArenaModifier(11);
            }

            public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (!_shrunk && cast.ActionId == AidLongLostLight)
                {
                    _shrunk = true;
                    Module.SetArenaModifier(11, 21, ArenaModifierOp.ReplaceOuter, ArenaBoundsSpec.Rect(ArenaCenterXZ, ShrunkHalfW, ShrunkHalfH));
                }
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                sink.SetArenaBounds(_shrunk
                    ? ArenaBoundsSpec.Rect(ArenaCenterXZ, ShrunkHalfW, ShrunkHalfH)
                    : ArenaBoundsSpec.Rect(ArenaCenterXZ, InitialHalfW, InitialHalfH));
            }
        }

        private sealed class PliantPetalsComponent : EncounterComponent
        {
            private const uint OidPetalMarkerA = 0x3FD9u;
            private const uint OidPetalMarkerB = 0x3FDAu;
            private const uint TetherFlourish = 259u;
            private const uint AidOPetalsUnfurl = 34757u;
            private const uint AidPetalTravelShort = 35892u;
            private const uint AidPetalTravelLong = 35893u;
            private const uint AidPliantPetals = 34758u;
            private const int MaxItems = 8;

            private struct PetalEntry
            {
                public Vector2 OriginXZ;
                public float EndSec;
                public int Wave;
            }

            private struct TravelEntry
            {
                public ulong CasterId;
                public Vector2 WallXZ;
                public float EndSec;
            }

            private struct WallEntry
            {
                public ulong EntityId;
                public Vector2 PosXZ;
            }

            private struct MatchPair
            {
                public int LandingIdx;
                public int OtherIdx;
                public float DistSq;
            }

            private readonly PetalEntry[] _aoes = new PetalEntry[MaxItems];
            private int _aoeCount;
            private readonly TravelEntry[] _travels = new TravelEntry[MaxItems];
            private int _travelCount;
            private readonly WallEntry[] _walls = new WallEntry[MaxItems];
            private int _wallCount;

            public PliantPetalsComponent(EncounterModule module) : base(module) { }

            public override void Reset()
            {
                Array.Clear(_aoes, 0, _aoeCount);
                _aoeCount = 0;
                Array.Clear(_travels, 0, _travelCount);
                _travelCount = 0;
                Array.Clear(_walls, 0, _wallCount);
                _wallCount = 0;
            }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(AidOPetalsUnfurl);
                sink.RegisterOwnedActionId(AidPetalTravelShort);
                sink.RegisterOwnedActionId(AidPetalTravelLong);
                sink.RegisterOwnedActionId(AidPliantPetals);
                sink.RegisterOwnedTetherId(TetherFlourish);
            }

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                switch (cast.ActionId)
                {
                    case AidOPetalsUnfurl:
                        _aoeCount = 0;
                        _travelCount = 0;
                        _wallCount = 0;
                        break;
                    case AidPetalTravelShort:
                    case AidPetalTravelLong:
                    {
                        var wall = cast.HasLocation && cast.LocationXZ != Vector2.Zero ? cast.LocationXZ : caster.PosXZ;
                        UpsertTravel(caster.EntityId, wall, CalcEnd(in cast, nowSec, 8f));
                        RefreshFromTravels();
                        break;
                    }
                    case AidPliantPetals:
                        UpsertAoe(cast.HasLocation ? cast.LocationXZ : caster.PosXZ, CalcEnd(in cast, nowSec, 2f), hasWave: false, wave: -1);
                        break;
                }
            }

            public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId != AidPetalTravelShort && cast.ActionId != AidPetalTravelLong)
                    return;
                for (var i = _travelCount - 1; i >= 0; i--)
                {
                    if (_travels[i].CasterId == caster.EntityId)
                    {
                        var rem = _travelCount - i - 1;
                        if (rem > 0)
                            Array.Copy(_travels, i + 1, _travels, i, rem);
                        _travels[--_travelCount] = default;
                    }
                }
            }

            public override void OnTethered(in EncounterActor source, in ActorTetherEvent tether, float nowSec)
            {
                if (tether.TetherId != TetherFlourish)
                    return;

                if (source.DataId == OidPetalMarkerA)
                {
                    UpsertAoe(source.PosXZ, nowSec + 20f, hasWave: true, wave: -1);
                    ReclassifyByDistance();
                }
                else if (source.DataId == OidPetalMarkerB)
                {
                    AddWall(source.EntityId, source.PosXZ);
                    ReclassifyByDistance();
                }
            }

            public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId != AidPliantPetals)
                    return;

                var origin = cast.HasLocation && cast.LocationXZ != Vector2.Zero ? cast.LocationXZ : caster.PosXZ;
                var idx = -1;
                for (var i = 0; i < _aoeCount; i++)
                {
                    if (AlmostEqual(_aoes[i].OriginXZ, origin, 3f))
                    {
                        idx = i;
                        break;
                    }
                }
                if (idx < 0 && _aoeCount > 0)
                {
                    var bestDistSq = float.MaxValue;
                    for (var i = 0; i < _aoeCount; i++)
                    {
                        var dSq = Vector2.DistanceSquared(_aoes[i].OriginXZ, origin);
                        if (dSq < bestDistSq)
                        {
                            bestDistSq = dSq;
                            idx = i;
                        }
                    }
                }
                if (idx >= 0)
                    RemoveAoeAt(idx);
            }

            public override void Update(in EncounterWorldView world)
            {
                for (var i = _aoeCount - 1; i >= 0; i--)
                {
                    if (world.NowSec > _aoes[i].EndSec + 3f)
                        RemoveAoeAt(i);
                }
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (_aoeCount == 0)
                    return;

                var knownCount = 0;
                var imminentWave = int.MaxValue;
                for (var i = 0; i < _aoeCount; i++)
                {
                    if (_aoes[i].Wave >= 0)
                    {
                        knownCount++;
                        if (_aoes[i].Wave < imminentWave)
                            imminentWave = _aoes[i].Wave;
                    }
                }
                if (knownCount == 0)
                    imminentWave = -1;

                var hasSubsequent = false;
                for (var i = 0; i < _aoeCount; i++)
                {
                    if (_aoes[i].Wave >= 0 && _aoes[i].Wave > imminentWave)
                    {
                        hasSubsequent = true;
                        break;
                    }
                }

                for (var i = 0; i < _aoeCount; i++)
                {
                    ref readonly var a = ref _aoes[i];
                    var isImminent = knownCount == 0 || (a.Wave >= 0 && a.Wave == imminentWave);
                    var weight = (!hasSubsequent || isImminent) ? 3f : 0.75f;
                    sink.SubmitHazard(HazardSpec.Circle(
                        a.OriginXZ, 15f, CalcStart(world.NowSec, a.EndSec), a.EndSec,
                        HazardCertainty.DeterministicStatic, 0UL,
                        0x350100u + (uint)i, dangerWeight: weight, actionId: AidPliantPetals));
                }
            }

            private void RefreshFromTravels()
            {
                if (_aoeCount == 0)
                    return;
                if (_travelCount == 0)
                {
                    ReclassifyByDistance();
                    return;
                }

                Span<bool> usedL = stackalloc bool[MaxItems];
                Span<bool> usedT = stackalloc bool[MaxItems];
                Span<MatchPair> pairs = stackalloc MatchPair[MaxItems];
                var pairCount = 0;
                var limit = Math.Min(_aoeCount, _travelCount);

                for (var k = 0; k < limit; k++)
                {
                    var bestD = float.MaxValue;
                    var bestL = -1;
                    var bestT = -1;
                    for (var li = 0; li < _aoeCount; li++)
                    {
                        if (usedL[li])
                            continue;
                        for (var ti = 0; ti < _travelCount; ti++)
                        {
                            if (usedT[ti])
                                continue;
                            var d = Vector2.DistanceSquared(_aoes[li].OriginXZ, _travels[ti].WallXZ);
                            if (d < bestD)
                            {
                                bestD = d;
                                bestL = li;
                                bestT = ti;
                            }
                        }
                    }
                    if (bestL < 0)
                        break;
                    usedL[bestL] = true;
                    usedT[bestT] = true;
                    pairs[pairCount++] = new MatchPair { LandingIdx = bestL, OtherIdx = bestT, DistSq = bestD };
                }

                SortPairs(pairs.Slice(0, pairCount));
                var staggered = pairCount >= 4;
                var half = pairCount / 2;
                for (var r = 0; r < pairCount; r++)
                {
                    var li = pairs[r].LandingIdx;
                    var ti = pairs[r].OtherIdx;
                    var wave = staggered && r >= half ? 1 : 0;
                    var delay = wave == 0 ? 2.6f : 6.5f;
                    _aoes[li].EndSec = _travels[ti].EndSec + delay;
                    _aoes[li].Wave = wave;
                }
            }

            private void ReclassifyByDistance()
            {
                if (_aoeCount == 0)
                    return;
                if (_aoeCount < 4)
                {
                    for (var i = 0; i < _aoeCount; i++)
                        _aoes[i].Wave = 0;
                    return;
                }
                if (_wallCount == 0)
                    return;

                Span<bool> usedL = stackalloc bool[MaxItems];
                Span<bool> usedW = stackalloc bool[MaxItems];
                Span<MatchPair> pairs = stackalloc MatchPair[MaxItems];
                var pairCount = 0;
                var limit = Math.Min(_aoeCount, _wallCount);

                for (var k = 0; k < limit; k++)
                {
                    var bestD = float.MaxValue;
                    var bestL = -1;
                    var bestW = -1;
                    for (var li = 0; li < _aoeCount; li++)
                    {
                        if (usedL[li])
                            continue;
                        for (var wi = 0; wi < _wallCount; wi++)
                        {
                            if (usedW[wi])
                                continue;
                            var d = Vector2.DistanceSquared(_aoes[li].OriginXZ, _walls[wi].PosXZ);
                            if (d < bestD)
                            {
                                bestD = d;
                                bestL = li;
                                bestW = wi;
                            }
                        }
                    }
                    if (bestL < 0)
                        break;
                    usedL[bestL] = true;
                    usedW[bestW] = true;
                    pairs[pairCount++] = new MatchPair { LandingIdx = bestL, OtherIdx = bestW, DistSq = bestD };
                }

                SortPairs(pairs.Slice(0, pairCount));
                var half = pairCount / 2;
                for (var r = 0; r < pairCount; r++)
                    _aoes[pairs[r].LandingIdx].Wave = r < half ? 0 : 1;
            }

            private static void SortPairs(Span<MatchPair> pairs)
            {
                for (var i = 1; i < pairs.Length; i++)
                {
                    var key = pairs[i];
                    var j = i - 1;
                    while (j >= 0 && pairs[j].DistSq > key.DistSq)
                    {
                        pairs[j + 1] = pairs[j];
                        j--;
                    }
                    pairs[j + 1] = key;
                }
            }

            private void UpsertAoe(Vector2 originXZ, float endSec, bool hasWave, int wave)
            {
                if (originXZ == Vector2.Zero)
                    return;
                for (var i = 0; i < _aoeCount; i++)
                {
                    if (AlmostEqual(_aoes[i].OriginXZ, originXZ, 1.5f))
                    {
                        _aoes[i].OriginXZ = originXZ;
                        if (endSec > 0f)
                            _aoes[i].EndSec = endSec;
                        if (hasWave)
                            _aoes[i].Wave = wave;
                        return;
                    }
                }
                if (_aoeCount < MaxItems)
                    _aoes[_aoeCount++] = new PetalEntry { OriginXZ = originXZ, EndSec = endSec, Wave = hasWave ? wave : -1 };
            }

            private void UpsertTravel(ulong casterId, Vector2 wallXZ, float endSec)
            {
                for (var i = 0; i < _travelCount; i++)
                {
                    if (_travels[i].CasterId == casterId)
                    {
                        _travels[i].WallXZ = wallXZ;
                        _travels[i].EndSec = endSec;
                        return;
                    }
                }
                if (_travelCount < MaxItems)
                    _travels[_travelCount++] = new TravelEntry { CasterId = casterId, WallXZ = wallXZ, EndSec = endSec };
            }

            private void AddWall(ulong entityId, Vector2 posXZ)
            {
                for (var i = 0; i < _wallCount; i++)
                {
                    if (_walls[i].EntityId == entityId)
                    {
                        _walls[i].PosXZ = posXZ;
                        return;
                    }
                }
                if (_wallCount < MaxItems)
                    _walls[_wallCount++] = new WallEntry { EntityId = entityId, PosXZ = posXZ };
            }

            private void RemoveAoeAt(int idx)
            {
                var rem = _aoeCount - idx - 1;
                if (rem > 0)
                    Array.Copy(_aoes, idx + 1, _aoes, idx, rem);
                _aoes[--_aoeCount] = default;
            }
        }

        private sealed class BrilliantBlossomsComponent : EncounterComponent
        {
            private const uint AidOIsleBloom = 34759u;
            private const uint AidBrilliantBlossoms = 34760u;

            private static readonly Vector2[] Pattern =
            [
                new(-15f, -10f), new(-5f, -10f), new(5f, -10f), new(15f, -10f),
                new(15f, 0f), new(5f, 0f), new(-5f, 0f), new(-15f, 0f),
                new(-15f, 10f), new(-5f, 10f), new(5f, 10f), new(15f, 10f),
            ];

            private struct TileEntry
            {
                public Vector2 OriginXZ;
                public float EndSec;
            }

            private readonly TileEntry[] _tiles = new TileEntry[12];
            private int _count;

            public BrilliantBlossomsComponent(EncounterModule module) : base(module) { }

            public override void Reset()
            {
                Array.Clear(_tiles, 0, _count);
                _count = 0;
            }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(AidOIsleBloom);
                sink.RegisterOwnedActionId(AidBrilliantBlossoms);
            }

            public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId != AidOIsleBloom)
                    return;

                _count = Pattern.Length;
                var t = nowSec + 11.5f;
                for (var i = 0; i < Pattern.Length; i++)
                {
                    _tiles[i] = new TileEntry { OriginXZ = ArenaCenterXZ + Pattern[i], EndSec = t };
                    t += 0.5f;
                }
            }

            public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId != AidBrilliantBlossoms || _count == 0)
                    return;

                var idx = -1;
                for (var i = 0; i < _count; i++)
                {
                    if (AlmostEqual(_tiles[i].OriginXZ, caster.PosXZ, 2f))
                    {
                        idx = i;
                        break;
                    }
                }
                RemoveAt(idx >= 0 ? idx : 0);
            }

            public override void Update(in EncounterWorldView world)
            {
                while (_count > 0 && world.NowSec > _tiles[0].EndSec + 1.5f)
                    RemoveAt(0);
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (_count == 0)
                    return;

                var imminent = _tiles[0].EndSec + 1f;
                for (var i = 0; i < _count; i++)
                {
                    ref readonly var t = ref _tiles[i];
                    var weight = t.EndSec <= imminent ? 3f : 1.5f;
                    sink.SubmitHazard(HazardSpec.Rect(
                        t.OriginXZ, 0f, 5f, 5f, CalcStart(world.NowSec, t.EndSec), t.EndSec,
                        backLengthYalms: 5f, HazardCertainty.DeterministicStatic, 0UL,
                        0x350200u + (uint)i, dangerWeight: weight, actionId: AidBrilliantBlossoms));
                }
            }

            private void RemoveAt(int idx)
            {
                var rem = _count - idx - 1;
                if (rem > 0)
                    Array.Copy(_tiles, idx + 1, _tiles, idx, rem);
                _tiles[--_count] = default;
            }
        }

        private sealed class ShockwaveComponent : EncounterComponent
        {
            private const uint AidStirringOfSpirits = 34763u;
            private const uint AidShockwave = 34764u;
            private const uint AidIslebloomLight = 34765u;
            private const float KnockbackDistance = 8f;
            private const float StandOffset = 2f;
            private const float WallMargin = 2.5f;
            private const int MaxPuddles = 16;

            private struct PuddleEntry
            {
                public ulong CasterId;
                public Vector2 PosXZ;
                public float EndSec;
            }

            private readonly PuddleEntry[] _puddles = new PuddleEntry[MaxPuddles];
            private int _puddleCount;
            private int _left;
            private float _nextSec;

            public ShockwaveComponent(EncounterModule module) : base(module) { }

            public override void Reset()
            {
                Array.Clear(_puddles, 0, _puddleCount);
                _puddleCount = 0;
                _left = 0;
                _nextSec = 0f;
            }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(AidStirringOfSpirits);
                sink.RegisterOwnedActionId(AidShockwave);
            }

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == AidStirringOfSpirits)
                {
                    _left = 4;
                    _nextSec = CalcEnd(in cast, nowSec, 5f) + 2.8f;
                }
                else if (cast.ActionId == AidIslebloomLight && _puddleCount < MaxPuddles)
                {
                    _puddles[_puddleCount++] = new PuddleEntry
                    {
                        CasterId = caster.EntityId,
                        PosXZ = cast.HasLocation ? cast.LocationXZ : caster.PosXZ,
                        EndSec = CalcEnd(in cast, nowSec, 5f)
                    };
                }
            }

            public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId != AidIslebloomLight)
                    return;
                for (var i = _puddleCount - 1; i >= 0; i--)
                {
                    if (_puddles[i].CasterId == caster.EntityId)
                        RemovePuddleAt(i);
                }
            }

            public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId != AidShockwave || _left <= 0)
                    return;
                _left--;
                _nextSec = _left > 0 ? nowSec + 4.5f : 0f;
            }

            public override void Update(in EncounterWorldView world)
            {
                if (_left > 0 && _nextSec > 0f && world.NowSec > _nextSec + 6f)
                {
                    _left = 0;
                    _nextSec = 0f;
                }
                for (var i = _puddleCount - 1; i >= 0; i--)
                {
                    if (world.NowSec > _puddles[i].EndSec + 0.25f)
                        RemovePuddleAt(i);
                }
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (_left <= 0 || _nextSec <= 0f)
                    return;

                sink.SubmitKinematicsOverride(new KinematicsSpec
                {
                    Kind = KinematicsKind.Knockback,
                    OriginXZ = ArenaCenterXZ,
                    DistanceYalms = KnockbackDistance,
                    StartSec = world.NowSec,
                    EndSec = _nextSec,
                    IsRadial = true,
                    ImmuneCanNegate = true,
                    TargetPartyMask = PartyBitMask.All8
                });

                var aim = SafeAim();
                var stand = ArenaCenterXZ + aim * StandOffset;
                sink.SubmitGoal(new GoalHintSpec
                {
                    Kind = GoalHintKind.PointAnchor,
                    TargetXZ = stand,
                    RadiusYalms = 1.5f,
                    TargetPartyMask = SelfMask(in world),
                    Weight = 8f,
                    StartSec = world.NowSec,
                    EndSec = _nextSec,
                    DeadbandYalms = 0.5f,
                    IsMandatory = true,
                    KnockbackDependent = true
                });
            }

            private Vector2 SafeAim()
            {
                var best = new Vector2(1f, 0f);
                var bestScore = float.MinValue;
                for (var i = 0; i < 24; i++)
                {
                    var dir = MechanicsMath.DirectionFromFacing((i * 15f) * DegToRad);
                    var dest = ArenaCenterXZ + dir * (StandOffset + KnockbackDistance);
                    var off = dest - ArenaCenterXZ;
                    var clear = MathF.Min(
                        ShrunkHalfW - WallMargin - MathF.Abs(off.X),
                        ShrunkHalfH - WallMargin - MathF.Abs(off.Y));
                    if (clear < 0f)
                        continue;

                    for (var p = 0; p < _puddleCount; p++)
                    {
                        var pd = (dest - _puddles[p].PosXZ).Length() - 7.5f;
                        if (pd < clear)
                            clear = pd;
                    }

                    if (clear > bestScore)
                    {
                        bestScore = clear;
                        best = dir;
                    }
                }
                return best;
            }

            private void RemovePuddleAt(int idx)
            {
                var rem = _puddleCount - idx - 1;
                if (rem > 0)
                    Array.Copy(_puddles, idx + 1, _puddles, idx, rem);
                _puddles[--_puddleCount] = default;
            }
        }
    }

    // -------------------------------------------------------------------------
    // Boss 5: The Lala (0x4039)
    // -------------------------------------------------------------------------
    private sealed class V033TheLalaModule : EncounterModule
    {
        private static readonly Vector2 ArenaCenterXZ = new(135f, -870f);
        private const uint SidTimesThree = 3721u;
        private const uint SidTimesFive = 3790u;
        private const uint IconPlayerRotateCw = 493u;
        private const uint IconPlayerRotateCcw = 494u;

        public V033TheLalaModule()
            : base(ArenaBoundsSpec.Rect(ArenaCenterXZ, 20f, 20f))
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            var arcanePlot = new ArcanePlotComponent(this);
            var analysis = new AnalysisComponent(this);

            ActivatePersistentComponent(arcanePlot);
            ActivatePersistentComponent(analysis);
            ActivatePersistentComponent(new TargetedLightComponent(this, analysis));
            ActivatePersistentComponent(new CalculatedTrajectoryComponent(this, arcanePlot));

            ActivatePersistentComponent(new SimpleAoeComponent(this, 36141u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 5f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 34949u, HazardShape.Rect, 50f, 4f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 9.3f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 35437u, HazardShape.Rect, 50f, 4f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 20f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 34945u, HazardShape.Donut, 12f, 4f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 5f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 35435u, HazardShape.Donut, 12f, 4f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 20f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 35436u, HazardShape.Circle, 25f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 20f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 34947u, HazardShape.Circle, 25f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 7.5f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 34931u, HazardShape.Cone, 60f, 135f * DegToRad, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 6f));
            ActivatePersistentComponent(new CombatHintsComponent(this, [
                new CombatHintRule { Kind = CombatHintKind.TankBuster, ActionId = 34942u, StatusId = 0u, Severity = 4, HintCode = "strategic_strike" },
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 34943u, StatusId = 0u, Severity = 3, HintCode = "inferno_theorem" },
            ]));
        }

        private sealed class ArcanePlotComponent : EncounterComponent
        {
            private const uint OidArrowBright = 0x1EB941u;
            private const uint OidArrowDim = 0x1EB942u;
            private const uint AidArcanePlot = 34933u;
            private const uint AidArcanePlotAlt = 34934u;
            private const uint AidBrightPulseFirst = 34936u;
            private const uint AidBrightPulseRest = 34937u;
            private const uint AidInfernoTheorem = 34943u;
            private const float TileHalfSize = 4f;
            private const int MaxTiles = 64;
            private const int MaxFirstPulses = 16;

            private struct TileEntry
            {
                public Vector2 OriginXZ;
                public float EndSec;
            }

            private struct FirstPulse
            {
                public Vector2 PosXZ;
                public float EndSec;
            }

            private readonly TileEntry[] _aoes = new TileEntry[MaxTiles];
            private int _aoeCount;
            private readonly Vector2[] _safeCenters = new Vector2[25];
            private int _safeCount;
            private readonly FirstPulse[] _firstPulses = new FirstPulse[MaxFirstPulses];
            private int _pulseCount;
            private float _expireSec;

            public ArcanePlotComponent(EncounterModule module) : base(module) { }

            public override void Reset()
            {
                Array.Clear(_aoes, 0, _aoeCount);
                _aoeCount = 0;
                _safeCount = 0;
                _pulseCount = 0;
                _expireSec = 0f;
            }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(AidArcanePlot);
                sink.RegisterOwnedActionId(AidArcanePlotAlt);
                sink.RegisterOwnedActionId(AidBrightPulseFirst);
                sink.RegisterOwnedActionId(AidBrightPulseRest);
            }

            public bool IsTileUnsafe(Vector2 posXZ)
            {
                for (var i = 0; i < _aoeCount; i++)
                {
                    if (MathF.Abs(posXZ.X - _aoes[i].OriginXZ.X) <= TileHalfSize
                        && MathF.Abs(posXZ.Y - _aoes[i].OriginXZ.Y) <= TileHalfSize)
                    {
                        return true;
                    }
                }
                return false;
            }

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == AidArcanePlot || cast.ActionId == AidArcanePlotAlt)
                {
                    _aoeCount = 0;
                    _pulseCount = 0;
                    _expireSec = 0f;
                    ResetSafeZones();
                }
                else if (cast.ActionId == AidBrightPulseFirst && _pulseCount < MaxFirstPulses)
                {
                    _firstPulses[_pulseCount++] = new FirstPulse
                    {
                        PosXZ = caster.PosXZ,
                        EndSec = CalcEnd(in cast, nowSec, 12f)
                    };
                }
            }

            public override void OnActorCreated(in EncounterActor actor, float nowSec)
            {
                if (actor.DataId == OidArrowBright)
                {
                    var act = FindFirstPulse(actor.PosXZ);
                    AddLine(actor.PosXZ, actor.FacingRad, act > 0f ? act : nowSec + 11.5f, preAdvance: false);
                }
                else if (actor.DataId == OidArrowDim)
                {
                    AddLine(actor.PosXZ, actor.FacingRad, nowSec + 8.2f, preAdvance: true);
                }
            }

            public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == AidBrightPulseFirst || cast.ActionId == AidBrightPulseRest)
                {
                    RefreshExpiry();
                }
                else if (cast.ActionId == AidInfernoTheorem)
                {
                    var target = nowSec + 2f;
                    if (target > _expireSec)
                        _expireSec = target;
                }
            }

            public override void Update(in EncounterWorldView world)
            {
                if (_expireSec > 0f && _aoeCount > 0 && world.NowSec >= _expireSec)
                {
                    _aoeCount = 0;
                    _safeCount = 0;
                    _expireSec = 0f;
                }
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (_aoeCount == 0)
                    return;

                var horizon = world.NowSec + 1.5f;
                for (var i = 0; i < _aoeCount; i++)
                {
                    ref readonly var t = ref _aoes[i];
                    if (t.EndSec > horizon)
                        continue;
                    sink.SubmitHazard(HazardSpec.Rect(
                        t.OriginXZ, 0f, TileHalfSize, TileHalfSize,
                        CalcStart(world.NowSec, t.EndSec), t.EndSec,
                        backLengthYalms: TileHalfSize, HazardCertainty.DeterministicStatic, 0UL,
                        0x330100u + (uint)i, dangerWeight: 3f));
                }

                if (_safeCount > 0)
                {
                    var best = _safeCenters[0];
                    var bestDistSq = float.MaxValue;
                    var playerPos = world.Player.PosXZ;
                    for (var i = 0; i < _safeCount; i++)
                    {
                        var dSq = Vector2.DistanceSquared(_safeCenters[i], playerPos);
                        if (dSq < bestDistSq)
                        {
                            bestDistSq = dSq;
                            best = _safeCenters[i];
                        }
                    }
                    sink.SubmitGoal(new GoalHintSpec
                    {
                        Kind = GoalHintKind.PointAnchor,
                        TargetXZ = best,
                        RadiusYalms = 2f,
                        TargetPartyMask = SelfMask(in world),
                        Weight = 4f,
                        StartSec = world.NowSec,
                        EndSec = _expireSec > 0f ? _expireSec : world.NowSec + 6f,
                        IsMandatory = false
                    });
                }
            }

            private void ResetSafeZones()
            {
                _safeCount = 0;
                for (var z = -16; z <= 16; z += 8)
                {
                    for (var x = -16; x <= 16; x += 8)
                        _safeCenters[_safeCount++] = ArenaCenterXZ + new Vector2(x, z);
                }
            }

            private float FindFirstPulse(Vector2 posXZ)
            {
                for (var i = 0; i < _pulseCount; i++)
                {
                    if (AlmostEqual(_firstPulses[i].PosXZ, posXZ, 1f))
                        return _firstPulses[i].EndSec;
                }
                return 0f;
            }

            private void AddLine(Vector2 originXZ, float facingRad, float activationSec, bool preAdvance)
            {
                var pos = originXZ;
                var offset = 8f * MechanicsMath.DirectionFromFacing(facingRad);
                if (preAdvance)
                    pos += offset;

                var act = activationSec;
                for (var i = 0; i < 5 && _aoeCount < MaxTiles; i++)
                {
                    _aoes[_aoeCount++] = new TileEntry { OriginXZ = pos, EndSec = act };
                    for (var s = _safeCount - 1; s >= 0; s--)
                    {
                        if (MathF.Abs(_safeCenters[s].X - pos.X) <= TileHalfSize
                            && MathF.Abs(_safeCenters[s].Y - pos.Y) <= TileHalfSize)
                        {
                            var rem = _safeCount - s - 1;
                            if (rem > 0)
                                Array.Copy(_safeCenters, s + 1, _safeCenters, s, rem);
                            _safeCount--;
                        }
                    }
                    act += 1.2f;
                    pos += offset;
                }

                // Insertion sort by activation time (zero allocations).
                for (var i = 1; i < _aoeCount; i++)
                {
                    var key = _aoes[i];
                    var j = i - 1;
                    while (j >= 0 && _aoes[j].EndSec > key.EndSec)
                    {
                        _aoes[j + 1] = _aoes[j];
                        j--;
                    }
                    _aoes[j + 1] = key;
                }
                RefreshExpiry();
            }

            private void RefreshExpiry()
            {
                if (_aoeCount == 0)
                    return;
                var latest = _aoes[0].EndSec;
                for (var i = 1; i < _aoeCount; i++)
                {
                    if (_aoes[i].EndSec > latest)
                        latest = _aoes[i].EndSec;
                }
                _expireSec = latest + 5f;
            }
        }

        private sealed class AnalysisComponent : EncounterComponent
        {
            private const uint SidFrontUnseen = 3726u;
            private const uint SidBackUnseen = 3727u;
            private const uint SidRightUnseen = 3728u;
            private const uint SidLeftUnseen = 3729u;
            private const int MaxEntries = 8;

            private readonly ulong[] _entityIds = new ulong[MaxEntries];
            private readonly float[] _entitySafeDir = new float[MaxEntries];
            private int _entityCount;
            private readonly float[] _slotSafeDir = new float[MaxEntries];

            public AnalysisComponent(EncounterModule module) : base(module) { }

            public override void Reset()
            {
                Array.Clear(_entityIds, 0, _entityCount);
                Array.Clear(_entitySafeDir, 0, _entityCount);
                _entityCount = 0;
                Array.Clear(_slotSafeDir, 0, _slotSafeDir.Length);
            }

            public float GetSafeDir(ulong entityId, int slot)
            {
                if ((uint)slot < (uint)_slotSafeDir.Length && _slotSafeDir[slot] != 0f)
                    return _slotSafeDir[slot];
                for (var i = 0; i < _entityCount; i++)
                {
                    if (_entityIds[i] == entityId)
                        return _entitySafeDir[i];
                }
                return 0f;
            }

            public override void OnStatusGain(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
            {
                float offset;
                switch (status.StatusId)
                {
                    case SidFrontUnseen:
                        offset = 0f;
                        break;
                    case SidBackUnseen:
                        offset = MathF.PI;
                        break;
                    case SidLeftUnseen:
                        offset = 90f * DegToRad;
                        break;
                    case SidRightUnseen:
                        offset = -90f * DegToRad;
                        break;
                    default:
                        return;
                }

                if ((uint)actor.PartySlot < (uint)_slotSafeDir.Length)
                    _slotSafeDir[actor.PartySlot] = offset;

                for (var i = 0; i < _entityCount; i++)
                {
                    if (_entityIds[i] == actor.EntityId)
                    {
                        _entitySafeDir[i] = offset;
                        return;
                    }
                }
                if (_entityCount < MaxEntries)
                {
                    _entityIds[_entityCount] = actor.EntityId;
                    _entitySafeDir[_entityCount] = offset;
                    _entityCount++;
                }
            }
        }

        private sealed class TargetedLightComponent : EncounterComponent
        {
            private const uint AidTargetedLight = 36060u;
            private const uint AidTargetedLightAoe = 36061u;
            private const int MaxEntries = 8;

            private struct PlayerState
            {
                public ulong EntityId;
                public int Slot;
                public int RotationCount;
                public float RotationRad;
                public float SafeDirRad;
            }

            private readonly AnalysisComponent _analysis;
            private readonly PlayerState[] _states = new PlayerState[MaxEntries];
            private int _stateCount;
            private bool _active;
            private bool _showEye;
            private float _activationSec;

            public TargetedLightComponent(EncounterModule module, AnalysisComponent analysis) : base(module)
            {
                _analysis = analysis;
            }

            public override void Reset()
            {
                Array.Clear(_states, 0, _stateCount);
                _stateCount = 0;
                _active = false;
                _showEye = false;
                _activationSec = 0f;
            }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(AidTargetedLight);
                sink.RegisterOwnedActionId(AidTargetedLightAoe);
                sink.RegisterOwnedHeadmarkerId(IconPlayerRotateCw);
                sink.RegisterOwnedHeadmarkerId(IconPlayerRotateCcw);
            }

            public override void OnStatusGain(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
            {
                var count = status.StatusId switch
                {
                    SidTimesThree => -1,
                    SidTimesFive => 1,
                    _ => 0
                };
                if (count == 0)
                    return;

                var idx = GetOrCreate(actor.EntityId, actor.PartySlot);
                if (idx >= 0)
                    _states[idx].RotationCount = count;
            }

            public override void OnEventIcon(in EncounterActor actor, uint iconId, ulong targetEntityId, float nowSec)
            {
                var rot = iconId switch
                {
                    IconPlayerRotateCw => -90f * DegToRad,
                    IconPlayerRotateCcw => 90f * DegToRad,
                    _ => 0f
                };
                if (rot == 0f)
                    return;

                var resolvedId = EncounterWorldView.ResolveIconTargetEntityId(in actor, targetEntityId);
                var initialSlot = resolvedId == actor.EntityId ? actor.PartySlot : -1;
                var idx = GetOrCreate(resolvedId, initialSlot);
                if (idx < 0)
                    return;

                ref var s = ref _states[idx];
                var count = s.RotationCount == 0 ? 1 : s.RotationCount;
                s.RotationRad = rot * count;
                s.SafeDirRad = _analysis.GetSafeDir(resolvedId, s.Slot) + s.RotationRad;
            }

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId != AidTargetedLightAoe)
                    return;
                _showEye = true;
                _activationSec = CalcEnd(in cast, nowSec, 10f);
                SyncUnrotatedSafeDirs();
            }

            public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == AidTargetedLight)
                {
                    _active = true;
                    if (_activationSec <= nowSec)
                        _activationSec = nowSec + 0.5f;
                    SyncUnrotatedSafeDirs();
                }
                else if (cast.ActionId == AidTargetedLightAoe)
                {
                    _active = false;
                    _showEye = false;
                    Array.Clear(_states, 0, _stateCount);
                    _stateCount = 0;
                    _activationSec = 0f;
                }
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (!_showEye && !_active)
                    return;

                for (var i = 0; i < _stateCount; i++)
                {
                    if (_states[i].Slot < 0 && world.TryFindPartySlot(_states[i].EntityId, out var resolvedSlot))
                    {
                        _states[i].Slot = resolvedSlot;
                        if (_states[i].RotationRad != 0f)
                            _states[i].SafeDirRad = _analysis.GetSafeDir(_states[i].EntityId, resolvedSlot) + _states[i].RotationRad;
                    }
                }

                var selfId = world.Player.EntityId;
                var selfSlot = world.PlayerSlot;
                var rot = 0f;
                var safeDir = _analysis.GetSafeDir(selfId, selfSlot);
                for (var i = 0; i < _stateCount; i++)
                {
                    if (_states[i].EntityId == selfId || (selfSlot >= 0 && _states[i].Slot == selfSlot))
                    {
                        rot = _states[i].RotationRad;
                        safeDir = _states[i].SafeDirRad;
                        break;
                    }
                }

                if (rot != 0f)
                {
                    sink.SubmitRadarMarker(new RadarMarkerSpec
                    {
                        Id = 0x330200u,
                        Kind = RadarMarkerKind.TextHint,
                        PosXZ = world.Player.PosXZ,
                        RadiusYalms = 1f,
                        Label = rot < 0f ? "LIGHT_CW" : "LIGHT_CCW"
                    });
                }

                if (!_active)
                    return;

                var origin = world.HasPrimaryBoss ? world.PrimaryBoss.PosXZ : ArenaCenterXZ;
                sink.SubmitKinematicsOverride(new KinematicsSpec
                {
                    Kind = KinematicsKind.Gaze,
                    OriginXZ = origin,
                    DirectionRad = MechanicsMath.NormalizeSignedAngle(safeDir),
                    StartSec = world.NowSec,
                    EndSec = _activationSec,
                    ExtraParam = 1, // Inverted gaze: present unseen side toward boss.
                    TargetPartyMask = SelfMask(in world)
                });
            }

            private void SyncUnrotatedSafeDirs()
            {
                for (var i = 0; i < _stateCount; i++)
                {
                    if (_states[i].RotationRad == 0f)
                        _states[i].SafeDirRad = _analysis.GetSafeDir(_states[i].EntityId, _states[i].Slot);
                }
            }

            private int GetOrCreate(ulong entityId, int slot)
            {
                for (var i = 0; i < _stateCount; i++)
                {
                    if ((entityId != 0UL && _states[i].EntityId == entityId) || (slot >= 0 && _states[i].Slot == slot))
                    {
                        if (_states[i].EntityId == 0UL && entityId != 0UL)
                            _states[i].EntityId = entityId;
                        if (_states[i].Slot < 0 && slot >= 0)
                            _states[i].Slot = slot;
                        return i;
                    }
                }
                if (_stateCount >= MaxEntries)
                    return -1;
                var idx = _stateCount++;
                _states[idx] = new PlayerState { EntityId = entityId, Slot = slot };
                return idx;
            }
        }

        private sealed class CalculatedTrajectoryComponent : EncounterComponent
        {
            private const uint AidCalculatedTrajectory = 34941u;
            private const uint SidForcedMarch = 3719u;
            private const float MarchSpeedYalmsPerSec = 4f;
            private const float MarchDurationSec = 6f;
            private const float MarchDistanceYalms = MarchSpeedYalmsPerSec * MarchDurationSec;
            private const int MaxEntries = 8;

            private struct MarchState
            {
                public ulong EntityId;
                public int Slot;
                public int RotationCount;
                public float RotationRad;
                public bool ForcedActive;
                public float ForcedEndSec;
            }

            private readonly ArcanePlotComponent _arcanePlot;
            private readonly MarchState[] _states = new MarchState[MaxEntries];
            private int _stateCount;
            private bool _armed;
            private float _activationSec;

            public CalculatedTrajectoryComponent(EncounterModule module, ArcanePlotComponent arcanePlot) : base(module)
            {
                _arcanePlot = arcanePlot;
            }

            public override void Reset()
            {
                Array.Clear(_states, 0, _stateCount);
                _stateCount = 0;
                _armed = false;
                _activationSec = 0f;
            }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(AidCalculatedTrajectory);
                sink.RegisterOwnedHeadmarkerId(IconPlayerRotateCw);
                sink.RegisterOwnedHeadmarkerId(IconPlayerRotateCcw);
            }

            public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == AidCalculatedTrajectory)
                    _armed = true;
            }

            public override void OnStatusGain(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
            {
                if (!_armed)
                    return;

                switch (status.StatusId)
                {
                    case SidTimesThree:
                    {
                        _activationSec = nowSec + MathF.Max(0.5f, status.RemainingSec);
                        var idx = GetOrCreate(actor.EntityId, actor.PartySlot);
                        if (idx >= 0)
                            _states[idx].RotationCount = -1;
                        break;
                    }
                    case SidTimesFive:
                    {
                        _activationSec = nowSec + MathF.Max(0.5f, status.RemainingSec);
                        var idx = GetOrCreate(actor.EntityId, actor.PartySlot);
                        if (idx >= 0)
                            _states[idx].RotationCount = 1;
                        break;
                    }
                    case SidForcedMarch:
                    {
                        var idx = GetOrCreate(actor.EntityId, actor.PartySlot);
                        if (idx >= 0)
                        {
                            _states[idx].ForcedActive = true;
                            _states[idx].ForcedEndSec = nowSec + MathF.Max(0.5f, status.RemainingSec);
                        }
                        break;
                    }
                }
            }

            public override void OnStatusLose(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
            {
                if (status.StatusId != SidForcedMarch)
                    return;

                var anyActive = false;
                for (var i = 0; i < _stateCount; i++)
                {
                    if (_states[i].EntityId == actor.EntityId || (actor.PartySlot >= 0 && _states[i].Slot == actor.PartySlot))
                        _states[i].ForcedActive = false;
                    if (_states[i].ForcedActive)
                        anyActive = true;
                }

                if (!anyActive)
                {
                    _armed = false;
                    Array.Clear(_states, 0, _stateCount);
                    _stateCount = 0;
                    _activationSec = 0f;
                }
            }

            public override void OnEventIcon(in EncounterActor actor, uint iconId, ulong targetEntityId, float nowSec)
            {
                if (!_armed)
                    return;

                var rot = iconId switch
                {
                    IconPlayerRotateCw => -90f * DegToRad,
                    IconPlayerRotateCcw => 90f * DegToRad,
                    _ => 0f
                };
                if (rot == 0f)
                    return;

                var resolvedId = EncounterWorldView.ResolveIconTargetEntityId(in actor, targetEntityId);
                var initialSlot = resolvedId == actor.EntityId ? actor.PartySlot : -1;
                var idx = GetOrCreate(resolvedId, initialSlot);
                if (idx < 0)
                    return;

                var count = _states[idx].RotationCount == 0 ? 1 : _states[idx].RotationCount;
                _states[idx].RotationRad = rot * count;
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (!_armed)
                    return;

                for (var i = 0; i < _stateCount; i++)
                {
                    if (_states[i].Slot < 0 && world.TryFindPartySlot(_states[i].EntityId, out var resolvedSlot))
                        _states[i].Slot = resolvedSlot;
                }

                var selfId = world.Player.EntityId;
                var selfSlot = world.PlayerSlot;
                var found = false;
                MarchState self = default;
                for (var i = 0; i < _stateCount; i++)
                {
                    if (_states[i].EntityId == selfId || (selfSlot >= 0 && _states[i].Slot == selfSlot))
                    {
                        self = _states[i];
                        found = true;
                        break;
                    }
                }
                if (!found || (self.RotationRad == 0f && !self.ForcedActive))
                    return;

                if (self.RotationRad != 0f)
                {
                    sink.SubmitRadarMarker(new RadarMarkerSpec
                    {
                        Id = 0x330300u,
                        Kind = RadarMarkerKind.TextHint,
                        PosXZ = world.Player.PosXZ,
                        RadiusYalms = 1f,
                        Label = self.RotationRad < 0f ? "MARCH_CW" : "MARCH_CCW"
                    });
                }

                var optimalFacing = SolveSafeFacing(in world, self.RotationRad);
                var travelDirRad = MechanicsMath.NormalizeSignedAngle(optimalFacing + self.RotationRad);
                var endSec = self.ForcedActive ? self.ForcedEndSec : (_activationSec > world.NowSec ? _activationSec : world.NowSec + MarchDurationSec);

                sink.SubmitKinematicsOverride(new KinematicsSpec
                {
                    Kind = KinematicsKind.ForcedMarch,
                    OriginXZ = world.Player.PosXZ,
                    DirectionRad = travelDirRad,
                    DistanceYalms = MarchDistanceYalms,
                    StartSec = world.NowSec,
                    EndSec = endSec,
                    TargetPartyMask = SelfMask(in world),
                    ExtraParam = (int)MarchDurationSec
                });
            }

            private float SolveSafeFacing(in EncounterWorldView world, float rotationRad)
            {
                var arena = world.Arena.ToArenaBounds();
                var currentFacing = world.Player.FacingRad;
                if (arena.IsUnbounded)
                    return MechanicsMath.NormalizeSignedAngle(currentFacing);

                var pos = world.Player.PosXZ;
                var bestFacing = MechanicsMath.NormalizeSignedAngle(currentFacing);
                var bestScore = float.NegativeInfinity;
                const int SampleCount = 24;

                for (var i = 0; i < SampleCount; i++)
                {
                    var candFacing = MechanicsMath.NormalizeSignedAngle(currentFacing + (MechanicsMath.TwoPi / SampleCount) * i);
                    var dir = MechanicsMath.DirectionFromFacing(candFacing + rotationRad);
                    var landing = pos + dir * MarchDistanceYalms;
                    var endSdf = arena.SignedDistanceInside(landing, applyPlayerInset: true);
                    var unsafeTile = _arcanePlot.IsTileUnsafe(landing);

                    var minSdf = endSdf;
                    for (var s = 1; s <= 4; s++)
                    {
                        var pt = pos + dir * (MarchDistanceYalms * (s * 0.2f));
                        var segSdf = arena.SignedDistanceInside(pt, applyPlayerInset: true);
                        if (segSdf < minSdf)
                            minSdf = segSdf;
                        if (_arcanePlot.IsTileUnsafe(pt))
                            unsafeTile = true;
                    }

                    var score = minSdf - MathF.Abs(MechanicsMath.AngleDelta(currentFacing, candFacing)) * 0.15f;
                    if (minSdf >= 0f && !unsafeTile)
                        score += 100f;
                    else if (!unsafeTile)
                        score += 20f;

                    if (score > bestScore)
                    {
                        bestScore = score;
                        bestFacing = candFacing;
                    }
                }
                return bestFacing;
            }

            private int GetOrCreate(ulong entityId, int slot)
            {
                for (var i = 0; i < _stateCount; i++)
                {
                    if ((entityId != 0UL && _states[i].EntityId == entityId) || (slot >= 0 && _states[i].Slot == slot))
                    {
                        if (_states[i].EntityId == 0UL && entityId != 0UL)
                            _states[i].EntityId = entityId;
                        if (_states[i].Slot < 0 && slot >= 0)
                            _states[i].Slot = slot;
                        return i;
                    }
                }
                if (_stateCount >= MaxEntries)
                    return -1;
                var idx = _stateCount++;
                _states[idx] = new MarchState { EntityId = entityId, Slot = slot };
                return idx;
            }
        }
    }
}
