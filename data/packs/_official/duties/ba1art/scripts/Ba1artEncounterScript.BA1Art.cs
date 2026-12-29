using System.Numerics;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.Ba1art;

public sealed partial class Ba1artEncounterScript
{
    private sealed class BA1ArtModule : EncounterModule
    {
        private const uint AidMythcall = 14631u;
        private const uint AidLegendcarver = 14632u;
        private const uint AidLegendspinner = 14633u;
        private const uint AidMythcarver = 14634u;
        private const uint AidMythspinner = 14635u;
        private const uint AidGloryUnearthedFirst = 14636u;
        private const uint AidGloryUnearthedRest = 14637u;
        private const uint AidPitfall = 14639u;
        private const uint AidPiercingDark = 14641u;
        private const uint AidLegendaryGeas = 14642u;
        private const uint AidDefilersDeserts = 14643u;
        private const uint AidThricecull = 14644u;
        private const uint AidAcallamNaSenorach = 14645u;
        private const uint AidAcallamNaSenorachArt = 14628u;
        private const uint AidAcallamNaSenorachOwain = 14629u;

        private const uint OidOrlasrach = 0x265Bu;
        private const uint OidShadowLinksHelper = 0x1EA1A1u;

        private const uint IconGloryUnearthed = 92u;

        private static readonly Vector2 ArenaCenter = new(-128.98f, 748f);
        private static readonly Vector2 ShadowLinksHelperPos = new(-134.917f, 750.44f);

        public BA1ArtModule()
            : base(BuildArena())
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents() => RegisterComponents();

        private static ArenaBoundsSpec BuildArena()
        {
            ReadOnlySpan<ArenaCutout> cutouts =
            [
                ArenaCutout.Rect(new Vector2(-129f, 718f), 20f, 1.15f),
                ArenaCutout.Rect(new Vector2(-129f, 778f), 20f, 1.48f),
                ArenaCutout.Circle(new Vector2(-123.5f, 778f), 1.7f),
                ArenaCutout.Circle(new Vector2(-134.5f, 778f), 1.7f),
                ArenaCutout.Circle(new Vector2(-123.5f, 718f), 1.5f),
                ArenaCutout.Circle(new Vector2(-134.5f, 718f), 1.5f)
            ];
            return ArenaBoundsSpec.CustomMultiDiff(ArenaCenter, 29.5f, 0f, cutouts);
        }

        private void RegisterComponents()
        {
            // Source: Stormblood/Foray/BaldesionArsenal/BA1Art/BA1Art.cs
            ActivatePersistentComponent(new SpreadFromCastComponent(this, AidPiercingDark, 6f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, AidLegendaryGeas, HazardShape.Circle, 8f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, AidPitfall, HazardShape.Circle, 20f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, AidDefilersDeserts, HazardShape.Rect, 35.5f, 4f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new DefilersDesertsPredictComponent(this));
            ActivatePersistentComponent(new LegendaryGeasStayComponent(this));
            ActivatePersistentComponent(new LegendMythSpinnerCarverComponent(this));
            ActivatePersistentComponent(new GloryUnearthedComponent(this));
            ActivatePersistentComponent(new CombatHintsComponent(this, [
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = AidAcallamNaSenorach, StatusId = 0u, Severity = 3, HintCode = "raidwide" },
                new CombatHintRule { Kind = CombatHintKind.TankBuster, ActionId = AidThricecull, StatusId = 0u, Severity = 4, HintCode = "tankbuster" },
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = AidAcallamNaSenorachArt, StatusId = 0u, Severity = 5, HintCode = "enrage" },
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = AidAcallamNaSenorachOwain, StatusId = 0u, Severity = 5, HintCode = "enrage" },
            ]));
        }

        /// <summary>Predicts dual cross AoEs (+0/+45 deg) following Legendary Geas until Defiler's Deserts starts casting.</summary>
        private sealed class DefilersDesertsPredictComponent(EncounterModule module) : EncounterComponent(module)
        {
            private bool _active;
            private Vector2 _originXZ;
            private float _startSec;
            private float _endSec;

            public override void Reset()
            {
                _active = false;
                _originXZ = default;
                _startSec = 0f;
                _endSec = 0f;
            }

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == AidLegendaryGeas)
                {
                    _active = true;
                    _originXZ = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
                    _startSec = nowSec;
                    _endSec = (cast.EndSec > nowSec ? cast.EndSec : nowSec + 4f) + 6.9f;
                }
                else if (cast.ActionId == AidDefilersDeserts)
                {
                    _active = false;
                }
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

                sink.SubmitHazard(HazardSpec.Cross(_originXZ, 0f, 35.5f, 4f, _startSec, _endSec, id: AidDefilersDeserts ^ 0x100u, actionId: AidDefilersDeserts));
                sink.SubmitHazard(HazardSpec.Cross(_originXZ, MathF.PI * 0.25f, 35.5f, 4f, _startSec, _endSec, id: AidDefilersDeserts ^ 0x200u, actionId: AidDefilersDeserts));
            }
        }

        /// <summary>Tracks Shadow Links helper EAnim to enforce Stay2 (stop moving, actions allowed).</summary>
        private sealed class LegendaryGeasStayComponent(EncounterModule module) : EncounterComponent(module)
        {
            private bool _active;
            private float _startSec;
            private float _endSec;

            public override void Reset()
            {
                _active = false;
                _startSec = 0f;
                _endSec = 0f;
            }

            public override void OnActorEAnim(in EncounterActor actor, ushort param1, ushort param2, float nowSec)
            {
                if (actor.DataId != OidShadowLinksHelper)
                    return;
                // EncounterActor does not expose LayoutID (0x76F561u); discriminate by known helper position.
                if (Vector2.DistanceSquared(actor.PosXZ, ShadowLinksHelperPos) > 4f)
                    return;

                var state = ((uint)param1 << 16) | param2;
                if (state == 0x00010002u)
                {
                    _active = true;
                    _startSec = nowSec;
                    _endSec = nowSec + 4.0f;
                }
                else if (state == 0x00040008u)
                {
                    _active = false;
                }
            }

            public override void Update(in EncounterWorldView world)
            {
                if (_active && world.NowSec > _endSec + 0.2f)
                    _active = false;
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (!_active)
                    return;

                sink.SubmitKinematicsOverride(new KinematicsSpec
                {
                    Kind = KinematicsKind.Acceleration,
                    OriginXZ = world.Player.PosXZ,
                    StartSec = _startSec,
                    EndSec = _endSec,
                    TargetPartyMask = world.PlayerSlot >= 0 ? PartyBitMask.FromSlot(world.PlayerSlot) : PartyBitMask.All8
                });
            }
        }

        /// <summary>Tracks Legend/Myth Carver (circle 15) and Spinner (donut 7-22) boss and Orlasrach spear echoes.</summary>
        private sealed class LegendMythSpinnerCarverComponent(EncounterModule module) : EncounterComponent(module)
        {
            private const int MaxAoes = 16;

            private struct QueuedAoe
            {
                public bool IsDonut;
                public Vector2 OriginXZ;
                public float StartSec;
                public float EndSec;
                public uint HazardId;
            }

            private readonly QueuedAoe[] _aoes = new QueuedAoe[MaxAoes];
            private int _count;
            private uint _nextSeq = 1u;
            private bool _mythcall;
            private bool _pendingSpears;
            private bool _pendingSpearIsDonut;
            private float _pendingSpearStartSec;
            private float _pendingSpearEndSec;

            public override void Reset()
            {
                Array.Clear(_aoes, 0, _count);
                _count = 0;
                _nextSeq = 1u;
                _mythcall = false;
                _pendingSpears = false;
            }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(AidMythcall);
                sink.RegisterOwnedActionId(AidLegendcarver);
                sink.RegisterOwnedActionId(AidLegendspinner);
                sink.RegisterOwnedActionId(AidMythcarver);
                sink.RegisterOwnedActionId(AidMythspinner);
            }

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                switch (cast.ActionId)
                {
                    case AidMythcall:
                        _mythcall = true;
                        break;
                    case AidLegendcarver:
                        QueueBossAndSpears(isDonut: false, in caster, in cast, nowSec);
                        break;
                    case AidLegendspinner:
                        QueueBossAndSpears(isDonut: true, in caster, in cast, nowSec);
                        break;
                }
            }

            public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (_count == 0)
                    return;

                if (cast.ActionId is AidLegendcarver or AidLegendspinner or AidMythcarver or AidMythspinner)
                    RemoveAt(0);
            }

            public override void Update(in EncounterWorldView world)
            {
                if (_pendingSpears)
                {
                    _pendingSpears = false;
                    for (var i = 0; i < world.Actors.Length && _count < MaxAoes; i++)
                    {
                        ref readonly var actor = ref world.Actors[i];
                        if (actor.DataId != OidOrlasrach)
                            continue;
                        Enqueue(_pendingSpearIsDonut, actor.PosXZ, _pendingSpearStartSec, _pendingSpearEndSec);
                    }
                }

                for (var i = _count - 1; i >= 0; i--)
                {
                    if (world.NowSec > _aoes[i].EndSec + 0.5f)
                        RemoveAt(i);
                }
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                for (var i = 0; i < _count; i++)
                {
                    ref readonly var aoe = ref _aoes[i];
                    var weight = i == 0 && _count >= 5 ? 2f : 1f;
                    var spec = aoe.IsDonut
                        ? HazardSpec.Donut(aoe.OriginXZ, 7f, 22f, aoe.StartSec, aoe.EndSec, id: aoe.HazardId, dangerWeight: weight, actionId: AidLegendspinner)
                        : HazardSpec.Circle(aoe.OriginXZ, 15f, aoe.StartSec, aoe.EndSec, id: aoe.HazardId, dangerWeight: weight, actionId: AidLegendcarver);
                    sink.SubmitHazard(in spec);
                }
            }

            private void QueueBossAndSpears(bool isDonut, in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                var origin = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
                var endSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 4.5f;
                Enqueue(isDonut, origin, nowSec, endSec);
                if (_mythcall)
                {
                    _mythcall = false;
                    _pendingSpears = true;
                    _pendingSpearIsDonut = isDonut;
                    _pendingSpearStartSec = nowSec;
                    _pendingSpearEndSec = endSec + 2.6f;
                }
            }

            private void Enqueue(bool isDonut, Vector2 originXZ, float startSec, float endSec)
            {
                if (_count >= MaxAoes)
                    return;
                _aoes[_count++] = new QueuedAoe
                {
                    IsDonut = isDonut,
                    OriginXZ = originXZ,
                    StartSec = startSec,
                    EndSec = endSec,
                    HazardId = (isDonut ? AidLegendspinner : AidLegendcarver) ^ (_nextSeq++ * 2654435761u)
                };
            }

            private void RemoveAt(int index)
            {
                var remaining = _count - index - 1;
                if (remaining > 0)
                    Array.Copy(_aoes, index + 1, _aoes, index, remaining);
                _aoes[--_count] = default;
            }
        }

        /// <summary>Tracks Glory Unearthed chasing circles (r=10, 5s initial cast, 6.5y step, 1.5s interval, 5 hits).</summary>
        private sealed class GloryUnearthedComponent(EncounterModule module) : EncounterComponent(module)
        {
            private const int MaxChasers = 8;
            private const float Radius = 10f;
            private const float MoveDistance = 6.5f;
            private const float IntervalSec = 1.5f;
            private const int TotalHits = 5;

            private struct Chaser
            {
                public ulong TargetId;
                public Vector2 CurrentPosXZ;
                public bool HasPosition;
                public float NextHitSec;
                public int HitsRemaining;
            }

            private readonly Chaser[] _chasers = new Chaser[MaxChasers];
            private int _count;

            public override void Reset()
            {
                Array.Clear(_chasers, 0, _count);
                _count = 0;
            }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(AidGloryUnearthedFirst);
                sink.RegisterOwnedActionId(AidGloryUnearthedRest);
                sink.RegisterOwnedHeadmarkerId(IconGloryUnearthed);
            }

            public override void OnEventIcon(in EncounterActor actor, uint iconId, ulong targetEntityId, float nowSec)
            {
                if (iconId != IconGloryUnearthed || targetEntityId == 0UL || _count >= MaxChasers)
                    return;

                for (var i = 0; i < _count; i++)
                {
                    if (_chasers[i].TargetId == targetEntityId)
                    {
                        _chasers[i].NextHitSec = nowSec + 5.0f;
                        _chasers[i].HitsRemaining = TotalHits;
                        return;
                    }
                }

                _chasers[_count++] = new Chaser
                {
                    TargetId = targetEntityId,
                    CurrentPosXZ = default,
                    HasPosition = false,
                    NextHitSec = nowSec + 5.0f,
                    HitsRemaining = TotalHits
                };
            }

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId != AidGloryUnearthedFirst)
                    return;

                var pos = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
                var endSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 5.0f;
                for (var i = 0; i < _count; i++)
                {
                    if (!_chasers[i].HasPosition || Vector2.DistanceSquared(_chasers[i].CurrentPosXZ, pos) <= 100f)
                    {
                        _chasers[i].CurrentPosXZ = pos;
                        _chasers[i].HasPosition = true;
                        _chasers[i].NextHitSec = endSec;
                        return;
                    }
                }

                if (_count < MaxChasers)
                {
                    _chasers[_count++] = new Chaser
                    {
                        TargetId = cast.TargetEntityId,
                        CurrentPosXZ = pos,
                        HasPosition = true,
                        NextHitSec = endSec,
                        HitsRemaining = TotalHits
                    };
                }
            }

            public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId != AidGloryUnearthedFirst && cast.ActionId != AidGloryUnearthedRest)
                    return;

                var pos = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
                var bestIdx = -1;
                var bestDistSq = float.MaxValue;
                for (var i = 0; i < _count; i++)
                {
                    if (!_chasers[i].HasPosition)
                        continue;
                    var dSq = Vector2.DistanceSquared(_chasers[i].CurrentPosXZ, pos);
                    if (dSq < bestDistSq)
                    {
                        bestDistSq = dSq;
                        bestIdx = i;
                    }
                }

                if (bestIdx < 0)
                    return;

                ref var c = ref _chasers[bestIdx];
                c.CurrentPosXZ = pos;
                c.HitsRemaining--;
                if (c.HitsRemaining <= 0)
                    RemoveAt(bestIdx);
                else
                    c.NextHitSec = nowSec + IntervalSec;
            }

            public override void Update(in EncounterWorldView world)
            {
                for (var i = _count - 1; i >= 0; i--)
                {
                    ref var c = ref _chasers[i];
                    if (world.NowSec > c.NextHitSec + 2.5f)
                    {
                        RemoveAt(i);
                        continue;
                    }

                    if (!c.HasPosition && c.TargetId != 0UL && world.TryFindActor(c.TargetId, out var tgt) && !tgt.IsDead)
                    {
                        c.CurrentPosXZ = tgt.PosXZ;
                        c.HasPosition = true;
                    }
                }
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                var selfId = world.Player.EntityId;
                for (var i = 0; i < _count; i++)
                {
                    ref readonly var c = ref _chasers[i];
                    if (!c.HasPosition)
                        continue;

                    var id = AidGloryUnearthedFirst ^ unchecked((uint)c.TargetId) ^ (uint)i;
                    var certainty = c.TargetId == selfId || c.TargetId == 0UL ? HazardCertainty.DeterministicStatic : HazardCertainty.AllyOwnedDynamic;
                    sink.SubmitHazard(HazardSpec.Circle(
                        c.CurrentPosXZ, Radius, world.NowSec, c.NextHitSec,
                        certainty, c.TargetId, id, dangerWeight: 2f, isTrailingWave: true, actionId: AidGloryUnearthedFirst));

                    // Predict one step ahead toward target along the fixed 6.5y chase stride.
                    if (c.HitsRemaining > 1 && c.TargetId != 0UL && world.TryFindActor(c.TargetId, out var target) && !target.IsDead)
                    {
                        var delta = target.PosXZ - c.CurrentPosXZ;
                        var dist = delta.Length();
                        var nextPos = dist > MoveDistance ? c.CurrentPosXZ + (delta * (MoveDistance / dist)) : target.PosXZ;
                        sink.SubmitHazard(HazardSpec.Circle(
                            nextPos, Radius, c.NextHitSec, c.NextHitSec + IntervalSec,
                            certainty, c.TargetId, id ^ 0xA000u, dangerWeight: 1.5f, isTrailingWave: true, actionId: AidGloryUnearthedFirst));
                    }
                }
            }

            private void RemoveAt(int index)
            {
                var remaining = _count - index - 1;
                if (remaining > 0)
                    Array.Copy(_chasers, index + 1, _chasers, index, remaining);
                _chasers[--_count] = default;
            }
        }
    }
}
