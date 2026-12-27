using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.Criticalengagement;

public sealed partial class CriticalengagementEncounterScript
{
    private sealed class CE64FeelingTheBurnModule : EncounterModule
    {
        private sealed class PreciseStrikeComponent : EncounterComponent
        {
            private const uint ActionId = 23619u;
            private const uint StatusFrontUnseen = 2644u;
            private const uint StatusBackUnseen = 1709u;
            private const float HalfAngleThreeQuartersPi = 2.3561945f;

            private struct CastEntry
            {
                public ulong EntityId;
                public Vector2 OriginXZ;
                public float FacingRad;
                public float EndSec;
            }

            private readonly CastEntry[] _casts = new CastEntry[8];
            private int _count;

            public PreciseStrikeComponent(EncounterModule module) : base(module) { }

            public override void Reset() => _count = 0;

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(ActionId);
            }

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId != ActionId || _count >= _casts.Length)
                    return;
                _casts[_count++] = new CastEntry
                {
                    EntityId = caster.EntityId,
                    OriginXZ = caster.PosXZ,
                    FacingRad = cast.RotationRad,
                    EndSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 5.0f
                };
            }

            public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId != ActionId)
                    return;
                for (var i = 0; i < _count; i++)
                {
                    if (_casts[i].EntityId == caster.EntityId)
                    {
                        _casts[i] = _casts[--_count];
                        return;
                    }
                }
            }

            public override void Update(in EncounterWorldView world)
            {
                for (var i = _count - 1; i >= 0; i--)
                {
                    if (world.NowSec > _casts[i].EndSec + 0.5f)
                        _casts[i] = _casts[--_count];
                }
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (_count == 0)
                    return;

                var hasFront = world.HasStatus(world.Player.EntityId, StatusFrontUnseen);
                var hasBack = world.HasStatus(world.Player.EntityId, StatusBackUnseen);
                if (!hasFront && !hasBack)
                    return;

                var playerPos = world.Player.PosXZ;
                var bestIdx = -1;
                var bestEnd = float.MaxValue;
                for (var i = 0; i < _count; i++)
                {
                    var dir = MechanicsMath.DirectionFromFacing(_casts[i].FacingRad);
                    var rel = playerPos - _casts[i].OriginXZ;
                    var fwd = rel.X * dir.X + rel.Y * dir.Y;
                    var side = MathF.Abs(-rel.X * dir.Y + rel.Y * dir.X);
                    if (fwd >= -1.0f && fwd <= 60.0f && side <= 3.0f && _casts[i].EndSec < bestEnd)
                    {
                        bestEnd = _casts[i].EndSec;
                        bestIdx = i;
                    }
                }

                if (bestIdx < 0)
                    return;

                var toCaster = MechanicsMath.FacingBetween(playerPos, _casts[bestIdx].OriginXZ);
                var forbiddenCenter = hasFront
                    ? MechanicsMath.NormalizeSignedAngle(toCaster + MathF.PI)
                    : toCaster;

                sink.SubmitForbiddenFacingArc(new ForbiddenFacingArc
                {
                    CenterAngleRad = forbiddenCenter,
                    HalfAngleRad = HalfAngleThreeQuartersPi,
                    ActivateAtSec = bestEnd,
                    ExpireAtSec = bestEnd + 0.25f
                });
            }
        }

        private sealed class AntiPersonnelMissileComponent : EncounterComponent
        {
            private const uint EventCastId = 23610u;
            private const uint IconId = 261u;

            private struct MissileEntry
            {
                public Vector2 OriginXZ;
                public float EndSec;
            }

            private readonly MissileEntry[] _entries = new MissileEntry[16];
            private int _count;

            public AntiPersonnelMissileComponent(EncounterModule module) : base(module) { }

            public override void Reset() => _count = 0;

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(EventCastId);
                sink.RegisterOwnedHeadmarkerId(IconId);
            }

            public override void OnEventIcon(in EncounterActor actor, uint iconId, ulong targetEntityId, float nowSec)
            {
                if (iconId != IconId || _count >= _entries.Length)
                    return;
                _entries[_count++] = new MissileEntry
                {
                    OriginXZ = actor.PosXZ,
                    EndSec = nowSec + 11.0f
                };
            }

            public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId != EventCastId || _count == 0)
                    return;
                for (var i = 1; i < _count; i++)
                    _entries[i - 1] = _entries[i];
                _count--;
            }

            public override void Update(in EncounterWorldView world)
            {
                for (var i = _count - 1; i >= 0; i--)
                {
                    if (world.NowSec > _entries[i].EndSec + 2.0f)
                    {
                        for (var j = i + 1; j < _count; j++)
                            _entries[j - 1] = _entries[j];
                        _count--;
                    }
                }
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                var max = _count < 2 ? _count : 2;
                for (var i = 0; i < max; i++)
                {
                    sink.SubmitHazard(HazardSpec.Rect(
                        _entries[i].OriginXZ,
                        0f,
                        12f,
                        12f,
                        world.NowSec,
                        _entries[i].EndSec,
                        backLengthYalms: 12f,
                        id: EventCastId + (uint)i,
                        actionId: EventCastId));
                }
            }
        }

        private sealed class ChainCannonEscortComponent : EncounterComponent
        {
            private const uint StatusTracking = 2056u;
            private const uint CastEscort = 23612u;
            private const uint HitEscort = 23613u;
            private const uint CastStopTracking = 23614u;

            private struct StaticLine
            {
                public Vector2 OriginXZ;
                public float FacingRad;
                public float EndSec;
                public int Hits;
            }

            private readonly ulong[] _trackingIds = new ulong[8];
            private int _trackingCount;
            private bool _trackingActive;
            private float _trackingEndSec;

            private readonly StaticLine[] _lines = new StaticLine[8];
            private int _lineCount;

            public ChainCannonEscortComponent(EncounterModule module) : base(module) { }

            public override void Reset()
            {
                _trackingCount = 0;
                _trackingActive = false;
                _trackingEndSec = 0f;
                _lineCount = 0;
            }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(CastEscort);
                sink.RegisterOwnedActionId(HitEscort);
            }

            public override void OnStatusGain(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
            {
                if (status.StatusId != StatusTracking)
                    return;
                for (var i = 0; i < _trackingCount; i++)
                {
                    if (_trackingIds[i] == actor.EntityId)
                        return;
                }
                if (_trackingCount < _trackingIds.Length)
                    _trackingIds[_trackingCount++] = actor.EntityId;
                _trackingActive = true;
                if (_trackingEndSec <= nowSec)
                    _trackingEndSec = nowSec + MathF.Max(1.0f, status.RemainingSec);
            }

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == CastEscort)
                {
                    _trackingCount = 0;
                    _trackingActive = false;
                    if (_lineCount < _lines.Length)
                    {
                        _lines[_lineCount++] = new StaticLine
                        {
                            OriginXZ = cast.HasLocation ? cast.LocationXZ : caster.PosXZ,
                            FacingRad = cast.RotationRad,
                            EndSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 1.0f,
                            Hits = 0
                        };
                    }
                }
                else if (cast.ActionId == CastStopTracking)
                {
                    _trackingActive = false;
                }
            }

            public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId != HitEscort)
                    return;
                var pos = caster.PosXZ;
                for (var i = 0; i < _lineCount; i++)
                {
                    if (Vector2.DistanceSquared(_lines[i].OriginXZ, pos) <= 0.25f)
                    {
                        _lines[i].Hits++;
                        if (_lines[i].Hits >= 6)
                            _lines[i] = _lines[--_lineCount];
                        else
                            _lines[i].EndSec = nowSec + 1.0f;
                        return;
                    }
                }
            }

            public override void Update(in EncounterWorldView world)
            {
                if (_trackingCount > 0 && world.NowSec > _trackingEndSec + 1.0f)
                {
                    _trackingCount = 0;
                    _trackingActive = false;
                }
                for (var i = _lineCount - 1; i >= 0; i--)
                {
                    if (world.NowSec > _lines[i].EndSec + 3.0f)
                        _lines[i] = _lines[--_lineCount];
                }
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                for (var i = 0; i < _trackingCount; i++)
                {
                    if (!world.TryFindActor(_trackingIds[i], out var escort) || !escort.IsAlive)
                        continue;

                    var isSelf = escort.TargetId == world.Player.EntityId;
                    if (!isSelf || !_trackingActive)
                    {
                        sink.SubmitHazard(HazardSpec.Rect(
                            escort.PosXZ,
                            escort.FacingRad,
                            60f,
                            2.5f,
                            world.NowSec,
                            _trackingEndSec > world.NowSec ? _trackingEndSec : world.NowSec + 1.0f,
                            id: CastEscort ^ (uint)(i * 17),
                            actionId: CastEscort));
                    }
                    else
                    {
                        for (var j = 0; j < world.Party.Length; j++)
                        {
                            ref readonly var ally = ref world.Party[j];
                            if (!ally.IsAlive || ally.EntityId == world.Player.EntityId)
                                continue;
                            var dist = Vector2.Distance(escort.PosXZ, ally.PosXZ);
                            if (dist <= 0.1f)
                                continue;
                            var halfAngle = dist <= 2.5f ? MathF.PI * 0.5f : MathF.Asin(2.5f / dist);
                            sink.SubmitHazard(HazardSpec.Cone(
                                escort.PosXZ,
                                MechanicsMath.FacingBetween(escort.PosXZ, ally.PosXZ),
                                60f,
                                halfAngle,
                                world.NowSec,
                                _trackingEndSec > world.NowSec ? _trackingEndSec : world.NowSec + 1.0f,
                                HazardCertainty.SelfOwnedDynamic,
                                world.Player.EntityId,
                                id: CastEscort ^ 0x100u ^ (uint)j,
                                actionId: CastEscort));
                        }
                    }
                }

                for (var i = 0; i < _lineCount; i++)
                {
                    sink.SubmitHazard(HazardSpec.Rect(
                        _lines[i].OriginXZ,
                        _lines[i].FacingRad,
                        60f,
                        2.5f,
                        world.NowSec,
                        _lines[i].EndSec,
                        id: HitEscort ^ (uint)(i * 31),
                        actionId: HitEscort));
                }
            }
        }

        private sealed class ChainCannonBossComponent : EncounterComponent
        {
            private const uint CastBoss = 24658u;
            private const uint HitBoss = 24659u;

            private bool _active;
            private Vector2 _originXZ;
            private float _facingRad;
            private float _endSec;
            private int _hits;

            public ChainCannonBossComponent(EncounterModule module) : base(module) { }

            public override void Reset()
            {
                _active = false;
                _hits = 0;
            }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(CastBoss);
                sink.RegisterOwnedActionId(HitBoss);
            }

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId != CastBoss)
                    return;
                _active = true;
                _originXZ = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
                _facingRad = cast.RotationRad;
                _endSec = (cast.EndSec > nowSec ? cast.EndSec : nowSec + 3.0f) + 1.0f;
                _hits = 0;
            }

            public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (!_active || cast.ActionId != HitBoss)
                    return;
                _hits++;
                if (_hits >= 4)
                {
                    _active = false;
                    _hits = 0;
                }
                else
                {
                    _originXZ = caster.PosXZ;
                    _facingRad = cast.RotationRad;
                    _endSec = nowSec + 1.0f;
                }
            }

            public override void Update(in EncounterWorldView world)
            {
                if (_active && world.NowSec > _endSec + 2.0f)
                    _active = false;
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (!_active)
                    return;
                sink.SubmitHazard(HazardSpec.Rect(_originXZ, _facingRad, 60f, 3f, world.NowSec, _endSec, id: CastBoss, actionId: CastBoss));
            }
        }

        public CE64FeelingTheBurnModule()
            : base(ArenaBoundsSpec.Rect(new Vector2(-240f, -230f), 24f, 24f))
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            // Source: Shadowbringers/Foray/CriticalEngagement/CE64FeelingTheBurn.cs
            ActivatePersistentComponent(new PreciseStrikeComponent(this));
            ActivatePersistentComponent(new AntiPersonnelMissileComponent(this));
            ActivatePersistentComponent(new ChainCannonEscortComponent(this));
            ActivatePersistentComponent(new ChainCannonBossComponent(this));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 23615u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 23606u, HazardShape.Rect, 60f, 3f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new CombatHintsComponent(this, [
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 23616u, StatusId = 0u, Severity = 3, HintCode = "raidwide" },
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 23617u, StatusId = 0u, Severity = 3, HintCode = "raidwide" },
                new CombatHintRule { Kind = CombatHintKind.Mitigation, ActionId = 23607u, StatusId = 0u, Severity = 2, HintCode = "analysis_face_weakpoint" },
            ]));
        }
    }

    private sealed class CE42FromBeyondTheGraveModule : EncounterModule
    {
        private static readonly Vector2 ArenaCenterXZ = new(-60f, 800f);

        private sealed class ArenaChangeComponent : EncounterComponent
        {
            private const uint CastGallowsMarch = 24096u;
            private const uint OidDeathwall = 0x1EB173u;

            private bool _shrunk;
            private bool _showDonut;
            private float _endSec;

            public ArenaChangeComponent(EncounterModule module) : base(module) { }

            public override void Reset()
            {
                _shrunk = false;
                _showDonut = false;
                Module.SetArenaModifier(10, 20, ArenaModifierOp.ReplaceOuter, ArenaBoundsSpec.Circle(ArenaCenterXZ, 29.5f));
            }

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == CastGallowsMarch && !_shrunk)
                {
                    _showDonut = true;
                    _endSec = (cast.EndSec > nowSec ? cast.EndSec : nowSec + 3.0f) + 0.8f;
                }
            }

            public override void OnActorCreated(in EncounterActor actor, float nowSec)
            {
                if (actor.DataId == OidDeathwall)
                {
                    _shrunk = true;
                    _showDonut = false;
                    Module.SetArenaModifier(10, 20, ArenaModifierOp.ReplaceOuter, ArenaBoundsSpec.Circle(ArenaCenterXZ, 25f));
                }
            }

            public override void Update(in EncounterWorldView world)
            {
                if (!_shrunk)
                {
                    for (var i = 0; i < world.Actors.Length; i++)
                    {
                        if (world.Actors[i].DataId == OidDeathwall)
                        {
                            _shrunk = true;
                            _showDonut = false;
                            Module.SetArenaModifier(10, 20, ArenaModifierOp.ReplaceOuter, ArenaBoundsSpec.Circle(ArenaCenterXZ, 25f));
                            break;
                        }
                    }
                }
                if (_showDonut && world.NowSec > _endSec + 1.0f)
                    _showDonut = false;
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (!_showDonut)
                    return;
                sink.SubmitHazard(HazardSpec.Donut(ArenaCenterXZ, 25f, 30f, world.NowSec, _endSec, id: 24699u));
            }
        }

        private sealed class SoulPurgeComponent : EncounterComponent
        {
            private const uint CastChainMagick = 24098u;
            private const uint CastCircle = 24099u;
            private const uint CastCircleDual = 24100u;
            private const uint CastDonut = 24101u;
            private const uint CastDonutDual = 24102u;

            private struct PurgeEntry
            {
                public bool IsDonut;
                public Vector2 OriginXZ;
                public float EndSec;
            }

            private bool _dualCast;
            private readonly PurgeEntry[] _queue = new PurgeEntry[4];
            private int _count;

            public SoulPurgeComponent(EncounterModule module) : base(module) { }

            public override void Reset()
            {
                _dualCast = false;
                _count = 0;
            }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(CastCircle);
                sink.RegisterOwnedActionId(CastCircleDual);
                sink.RegisterOwnedActionId(CastDonut);
                sink.RegisterOwnedActionId(CastDonutDual);
            }

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == CastChainMagick)
                {
                    _dualCast = true;
                    return;
                }
                if (cast.ActionId != CastCircle && cast.ActionId != CastDonut)
                    return;

                var isDonut = cast.ActionId == CastDonut;
                var pos = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
                var end = cast.EndSec > nowSec ? cast.EndSec : nowSec + 5.0f;

                Enqueue(isDonut, pos, end);
                if (_dualCast)
                {
                    Enqueue(!isDonut, pos, end + 2.1f);
                    _dualCast = false;
                }
            }

            public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (_count == 0)
                    return;
                if (cast.ActionId is CastCircle or CastCircleDual or CastDonut or CastDonutDual)
                {
                    for (var i = 1; i < _count; i++)
                        _queue[i - 1] = _queue[i];
                    _count--;
                }
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (_count == 0)
                    return;
                ref readonly var first = ref _queue[0];
                var hazard = first.IsDonut
                    ? HazardSpec.Donut(first.OriginXZ, 10f, 30f, world.NowSec, first.EndSec, dangerWeight: _count > 1 ? 2.0f : 1.0f, id: CastDonut, actionId: CastDonut)
                    : HazardSpec.Circle(first.OriginXZ, 10f, world.NowSec, first.EndSec, dangerWeight: _count > 1 ? 2.0f : 1.0f, id: CastCircle, actionId: CastCircle);
                sink.SubmitHazard(hazard);
            }

            private void Enqueue(bool isDonut, Vector2 pos, float endSec)
            {
                if (_count >= _queue.Length)
                    return;
                _queue[_count++] = new PurgeEntry
                {
                    IsDonut = isDonut,
                    OriginXZ = pos,
                    EndSec = endSec
                };
            }
        }

        private sealed class PurifyingLightSafeComponent : EncounterComponent
        {
            private const uint CastPurifyingLight = 24115u;
            private bool _active;
            private Vector2 _centerXZ;
            private float _endSec;

            public PurifyingLightSafeComponent(EncounterModule module) : base(module) { }

            public override void Reset() => _active = false;

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(CastPurifyingLight);
            }

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId != CastPurifyingLight)
                    return;
                _active = true;
                _centerXZ = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
                _endSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 11.0f;
            }

            public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == CastPurifyingLight)
                    _active = false;
            }

            public override void Update(in EncounterWorldView world)
            {
                if (_active && world.NowSec > _endSec + 1.0f)
                    _active = false;
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (!_active)
                    return;
                sink.SubmitRadarMarker(new RadarMarkerSpec
                {
                    Id = CastPurifyingLight,
                    Kind = RadarMarkerKind.CircleRing,
                    PosXZ = _centerXZ,
                    RadiusYalms = 12f,
                    ColorRgba = 0xFF00FF66u,
                    Label = "cleanse_doom",
                    ExpiresAtSec = _endSec
                });
            }
        }

        public CE42FromBeyondTheGraveModule()
            : base(ArenaBoundsSpec.Circle(ArenaCenterXZ, 29.5f))
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            // Source: Shadowbringers/Foray/CriticalEngagement/CE42FromBeyondTheGrave.cs
            ActivatePersistentComponent(new ArenaChangeComponent(this));
            ActivatePersistentComponent(new SoulPurgeComponent(this));
            ActivatePersistentComponent(new PurifyingLightSafeComponent(this));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 24112u, HazardShape.Circle, 8f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 24111u, HazardShape.Rect, 60f, 4f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 24109u, HazardShape.Rect, 40f, 4f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SpreadFromCastComponent(this, 24106u, 8f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 24104u, HazardShape.Circle, 5f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 24103u, HazardShape.Cone, 50f, 1.571f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new VoidzoneComponent(this, 7f, entityDataId: 12850u, dropActionId: 0u));
            ActivatePersistentComponent(new ForcedMarchComponent(this, 2161u, backwardStatusId: 2162u, leftStatusId: 2163u, rightStatusId: 2164u, marchDistanceYalms: 12f));
            ActivatePersistentComponent(new CombatHintsComponent(this, [
                new CombatHintRule { Kind = CombatHintKind.Interrupt, ActionId = 24113u, StatusId = 0u, Severity = 4, HintCode = "interrupt" },
                new CombatHintRule { Kind = CombatHintKind.Interrupt, ActionId = 24107u, StatusId = 0u, Severity = 4, HintCode = "interrupt" },
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 24094u, StatusId = 0u, Severity = 3, HintCode = "raidwide" },
                new CombatHintRule { Kind = CombatHintKind.TankBuster, ActionId = 24093u, StatusId = 0u, Severity = 4, HintCode = "tankbuster" },
            ]));
        }
    }

    private sealed class CE41WithDiremiteAndMainModule : EncounterModule
    {
        private static readonly uint[] EarthbreakerActions = [24082u, 24083u, 24084u];
        private static readonly float[] EarthbreakerInner = [0f, 10f, 20f];
        private static readonly float[] EarthbreakerOuter = [10f, 20f, 30f];

        private sealed class HailfireComponent : EncounterComponent
        {
            private const uint EventCastId = 24089u;
            private const uint IconFirst = 79u;
            private const uint IconLast = 82u;

            private struct BaitEntry
            {
                public ulong TargetId;
                public float EndSec;
            }

            private readonly BaitEntry[] _baits = new BaitEntry[8];
            private int _count;

            public HailfireComponent(EncounterModule module) : base(module) { }

            public override void Reset() => _count = 0;

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(EventCastId);
                for (var id = IconFirst; id <= IconLast; id++)
                    sink.RegisterOwnedHeadmarkerId(id);
            }

            public override void OnEventIcon(in EncounterActor actor, uint iconId, ulong targetEntityId, float nowSec)
            {
                if (iconId < IconFirst || iconId > IconLast || _count >= _baits.Length)
                    return;
                var end = nowSec + 8.2f + (iconId - IconFirst) * 2.1f;
                var insertAt = _count;
                while (insertAt > 0 && _baits[insertAt - 1].EndSec > end)
                {
                    _baits[insertAt] = _baits[insertAt - 1];
                    insertAt--;
                }
                _baits[insertAt] = new BaitEntry
                {
                    TargetId = targetEntityId != 0UL ? targetEntityId : actor.EntityId,
                    EndSec = end
                };
                _count++;
            }

            public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId != EventCastId || _count == 0)
                    return;
                for (var i = 1; i < _count; i++)
                    _baits[i - 1] = _baits[i];
                _count--;
            }

            public override void Update(in EncounterWorldView world)
            {
                for (var i = _count - 1; i >= 0; i--)
                {
                    if (world.NowSec > _baits[i].EndSec + 1.5f)
                    {
                        for (var j = i + 1; j < _count; j++)
                            _baits[j - 1] = _baits[j];
                        _count--;
                    }
                }
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (!world.HasPrimaryBoss)
                    return;
                var origin = world.PrimaryBoss.PosXZ;
                for (var i = 0; i < _count; i++)
                {
                    if (!world.TryFindActor(_baits[i].TargetId, out var target) || !target.IsAlive)
                        continue;
                    var isSelf = target.EntityId == world.Player.EntityId;
                    sink.SubmitHazard(HazardSpec.Rect(
                        origin,
                        MechanicsMath.FacingBetween(origin, target.PosXZ),
                        40f,
                        2f,
                        world.NowSec,
                        _baits[i].EndSec,
                        backLengthYalms: 0f,
                        certainty: isSelf ? HazardCertainty.SelfOwnedDynamic : HazardCertainty.AllyOwnedDynamic,
                        ownerEntityId: target.EntityId,
                        id: EventCastId ^ (uint)(i * 23),
                        actionId: EventCastId));
                }
            }
        }

        private sealed class ShardstrikeCrystalKeepoutComponent : EncounterComponent
        {
            private const uint CastShardstrike = 24087u;
            private const uint OidDimCrystal = 0x31CDu;
            private const uint OidCorruptedCrystal = 0x31CEu;

            private bool _playerTargeted;
            private float _endSec;

            public ShardstrikeCrystalKeepoutComponent(EncounterModule module) : base(module) { }

            public override void Reset() => _playerTargeted = false;

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId != CastShardstrike)
                    return;
                _endSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 5.0f;
            }

            public override void Update(in EncounterWorldView world)
            {
                _playerTargeted = false;
                for (var i = 0; i < world.Actors.Length; i++)
                {
                    ref readonly var a = ref world.Actors[i];
                    if (a.IsCasting && a.CastActionId == CastShardstrike && a.CastTargetId == world.Player.EntityId)
                    {
                        _playerTargeted = true;
                        _endSec = world.NowSec + MathF.Max(0.5f, a.CastRemainingSec);
                        return;
                    }
                }
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (!_playerTargeted)
                    return;
                for (var i = 0; i < world.Actors.Length; i++)
                {
                    ref readonly var c = ref world.Actors[i];
                    if (!c.IsAlive || (c.DataId != OidDimCrystal && c.DataId != OidCorruptedCrystal))
                        continue;
                    sink.SubmitHazard(HazardSpec.Circle(
                        c.PosXZ,
                        6.6f,
                        world.NowSec,
                        _endSec,
                        id: CastShardstrike ^ (uint)(c.EntityId & 0xFFFFUL),
                        actionId: CastShardstrike));
                }
            }
        }

        public CE41WithDiremiteAndMainModule()
            : base(ArenaBoundsSpec.Circle(new Vector2(-220f, 530f), 29.5f))
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            // Source: Shadowbringers/Foray/CriticalEngagement/CE41WithDiremiteAndMain.cs
            ActivatePersistentComponent(new HailfireComponent(this));
            ActivatePersistentComponent(new ShardstrikeCrystalKeepoutComponent(this));
            ActivatePersistentComponent(new ConcentricAoeComponent(this, EarthbreakerActions, EarthbreakerInner, EarthbreakerOuter, intervalSec: 2.0f));
            ActivatePersistentComponent(new SpreadFromCastComponent(this, 24087u, 5f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 24080u, HazardShape.Circle, 8f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new LineOfSightAoeComponent(this, 24078u, 60f, [0x31CEu], mode: LineOfSightMode.Radial));
            ActivatePersistentComponent(new LineOfSightAoeComponent(this, 24077u, 60f, [0x31CDu], mode: LineOfSightMode.Radial));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 24074u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 24073u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 24072u, HazardShape.Circle, 4f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new CombatHintsComponent(this, [
                new CombatHintRule { Kind = CombatHintKind.TankBuster, ActionId = 24085u, StatusId = 0u, Severity = 4, HintCode = "tankbuster" },
            ]));
        }
    }

    private sealed class CE53HereComesTheCavalryModule : EncounterModule
    {
        private sealed class CallRazeComponent : EncounterComponent
        {
            private const uint CastVisual = 23948u;
            private const uint HitRaze = 23949u;

            private int _remaining;
            private float _lastHitSec;
            private float _nextTriggerSec;

            public CallRazeComponent(EncounterModule module) : base(module) { }

            public override void Reset()
            {
                _remaining = 0;
                _lastHitSec = -10f;
                _nextTriggerSec = 0f;
            }

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId != CastVisual)
                    return;
                _remaining = 3;
                _nextTriggerSec = (cast.EndSec > nowSec ? cast.EndSec : nowSec + 3.0f) + 2.1f;
            }

            public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId != HitRaze || _remaining <= 0)
                    return;
                if (nowSec > _lastHitSec + 1.0f)
                {
                    _lastHitSec = nowSec;
                    _remaining--;
                }
                if (_remaining > 0)
                    _nextTriggerSec = _lastHitSec + 2.0f;
            }

            public override void Update(in EncounterWorldView world)
            {
                if (_remaining > 0 && world.NowSec > _nextTriggerSec + 3.0f)
                    _remaining = 0;
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (_remaining <= 0)
                    return;
                sink.SubmitCombatHint(new CombatHintSpec
                {
                    Kind = CombatHintKind.Raidwide,
                    ActionOrStatusId = CastVisual,
                    TriggerAtSec = _nextTriggerSec,
                    Severity = 3,
                    HintCode = "raidwide_x3"
                });
            }
        }

        public CE53HereComesTheCavalryModule()
            : base(ArenaBoundsSpec.Circle(new Vector2(-750f, 790f), 25f))
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            // Source: Shadowbringers/Foray/CriticalEngagement/CE53HereComesTheCavalry.cs
            ActivatePersistentComponent(new CallRazeComponent(this));
            ActivatePersistentComponent(new KnockbackComponent(this, 23940u, 12f, isRadial: false, ignoreImmunity: true, isDrawIn: false, isSplitLeftRight: true));
            ActivatePersistentComponent(new StackWithCastComponent(this, 23952u, 8f, isDonutStack: false, donutInnerRadiusYalms: 0f));
            ActivatePersistentComponent(new SpreadFromCastComponent(this, 23951u, 6f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 23947u, HazardShape.Donut, 30f, 10f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 23945u, HazardShape.Circle, 15f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Circle, 2f, 0f, actionId: 23943u, iconId: 0u, tetherId: 57u, isTankBuster: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 23939u, HazardShape.Rect, 60f, 5f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 24872u, HazardShape.Circle, 10f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new VoidzoneComponent(this, 6f, entityDataId: 2011603u, dropActionId: 23937u));
            ActivatePersistentComponent(new KnockbackComponent(this, 23934u, 35f, isRadial: false, ignoreImmunity: true, isDrawIn: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 23936u, HazardShape.Rect, 20f, 3f, 0f, AoeOriginSource.SourceActor, isChargeRect: true));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 23932u, HazardShape.Circle, 8f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 23931u, HazardShape.Cone, 8f, 1.047f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
        }
    }

    private sealed class CE51ThereWouldBeBloodModule : EncounterModule
    {
        public CE51ThereWouldBeBloodModule()
            : base(ArenaBoundsSpec.Circle(new Vector2(-390f, 230f), 25f))
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            // Source: Shadowbringers/Foray/CriticalEngagement/CE51ThereWouldBeBlood.cs
            ActivatePersistentComponent(new Gaze(this, 23573u, invertLookAt: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 23572u, HazardShape.Rect, 55f, 5f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 24322u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 23579u, HazardShape.Cone, 30f, 0.785f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 21475u, HazardShape.Rect, 30f, 6f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 23570u, HazardShape.Circle, 5f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 23569u, HazardShape.Donut, 40f, 6f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 23568u, HazardShape.Circle, 15f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new CombatHintsComponent(this, [
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 23470u, StatusId = 0u, Severity = 3, HintCode = "raidwide" },
                new CombatHintRule { Kind = CombatHintKind.TankBuster, ActionId = 23469u, StatusId = 0u, Severity = 4, HintCode = "tankbuster" },
            ]));
        }
    }

    private sealed class CE54NeverCryWolfModule : EncounterModule
    {
        private sealed class AgeOfEndlessFrostComponent : EncounterComponent
        {
            private const uint CastCW = 23590u;
            private const uint CastCCW = 23591u;
            private const uint CastFirst = 23592u;
            private const uint CastRest = 23593u;
            private const float StepRad = 0.6981317f; // 40 deg
            private const float HalfAngleRad = 0.1745329f; // 10 deg

            private struct Seq
            {
                public Vector2 OriginXZ;
                public float RotationRad;
                public float IncrementRad;
                public float NextHitSec;
                public int ExplosionsLeft;
            }

            private readonly float[] _pendingRots = new float[6];
            private int _pendingCount;
            private float _pendingIncrement;
            private float _pendingEndSec;
            private Vector2 _pendingOrigin;

            private readonly Seq[] _seqs = new Seq[6];
            private int _seqCount;

            public AgeOfEndlessFrostComponent(EncounterModule module) : base(module) { }

            public override void Reset()
            {
                _pendingCount = 0;
                _pendingIncrement = 0f;
                _seqCount = 0;
            }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(CastFirst);
                sink.RegisterOwnedActionId(CastRest);
            }

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                switch (cast.ActionId)
                {
                    case CastCW:
                        _pendingIncrement = -StepRad;
                        InitIfReady();
                        break;
                    case CastCCW:
                        _pendingIncrement = StepRad;
                        InitIfReady();
                        break;
                    case CastFirst:
                        if (_pendingCount < _pendingRots.Length)
                        {
                            _pendingRots[_pendingCount++] = cast.RotationRad;
                            _pendingOrigin = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
                            _pendingEndSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 5.0f;
                            InitIfReady();
                        }
                        break;
                }
            }

            public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId != CastFirst && cast.ActionId != CastRest)
                    return;
                var pos = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
                for (var i = 0; i < _seqCount; i++)
                {
                    if (Vector2.DistanceSquared(_seqs[i].OriginXZ, pos) > 1.0f)
                        continue;
                    if (MathF.Abs(MechanicsMath.AngleDelta(_seqs[i].RotationRad, cast.RotationRad)) > 0.15f)
                        continue;
                    _seqs[i].RotationRad = MechanicsMath.NormalizeSignedAngle(_seqs[i].RotationRad + _seqs[i].IncrementRad);
                    _seqs[i].NextHitSec = nowSec + 2.0f;
                    _seqs[i].ExplosionsLeft--;
                    if (_seqs[i].ExplosionsLeft <= 0)
                        _seqs[i] = _seqs[--_seqCount];
                    return;
                }
            }

            public override void Update(in EncounterWorldView world)
            {
                for (var i = _seqCount - 1; i >= 0; i--)
                {
                    if (world.NowSec > _seqs[i].NextHitSec + 3.0f)
                        _seqs[i] = _seqs[--_seqCount];
                }
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                for (var i = 0; i < _seqCount; i++)
                {
                    sink.SubmitHazard(HazardSpec.Cone(
                        _seqs[i].OriginXZ,
                        _seqs[i].RotationRad,
                        40f,
                        HalfAngleRad,
                        world.NowSec,
                        _seqs[i].NextHitSec,
                        id: CastFirst ^ (uint)(i * 19),
                        actionId: CastFirst));
                }
            }

            private void InitIfReady()
            {
                if (_pendingCount < 6 || _pendingIncrement == 0f)
                    return;
                _seqCount = 0;
                for (var i = 0; i < 6; i++)
                {
                    _seqs[_seqCount++] = new Seq
                    {
                        OriginXZ = _pendingOrigin,
                        RotationRad = _pendingRots[i],
                        IncrementRad = _pendingIncrement,
                        NextHitSec = _pendingEndSec,
                        ExplosionsLeft = 7
                    };
                }
                _pendingCount = 0;
                _pendingIncrement = 0f;
            }
        }

        private sealed class ThermalGustComponent : EncounterComponent
        {
            private const uint OidImaginifer = 0x319Fu;
            private const uint CastThermalGust = 23589u;

            private struct Entry
            {
                public ulong EntityId;
                public Vector2 OriginXZ;
                public float FacingRad;
                public float EndSec;
            }

            private readonly Entry[] _entries = new Entry[16];
            private int _count;

            public ThermalGustComponent(EncounterModule module) : base(module) { }

            public override void Reset() => _count = 0;

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(CastThermalGust);
            }

            public override void OnActorCreated(in EncounterActor actor, float nowSec)
            {
                if (actor.DataId != OidImaginifer || _count >= _entries.Length)
                    return;
                for (var i = 0; i < _count; i++)
                {
                    if (_entries[i].EntityId == actor.EntityId)
                        return;
                }
                _entries[_count++] = new Entry
                {
                    EntityId = actor.EntityId,
                    OriginXZ = actor.PosXZ,
                    FacingRad = actor.FacingRad,
                    EndSec = nowSec + 6.5f
                };
            }

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId != CastThermalGust)
                    return;
                for (var i = 0; i < _count; i++)
                {
                    if (_entries[i].EntityId == caster.EntityId)
                    {
                        _entries[i].OriginXZ = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
                        _entries[i].FacingRad = cast.RotationRad;
                        _entries[i].EndSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 2.0f;
                        return;
                    }
                }
                if (_count < _entries.Length)
                {
                    _entries[_count++] = new Entry
                    {
                        EntityId = caster.EntityId,
                        OriginXZ = cast.HasLocation ? cast.LocationXZ : caster.PosXZ,
                        FacingRad = cast.RotationRad,
                        EndSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 2.0f
                    };
                }
            }

            public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId != CastThermalGust)
                    return;
                for (var i = 0; i < _count; i++)
                {
                    if (_entries[i].EntityId == caster.EntityId)
                    {
                        _entries[i] = _entries[--_count];
                        return;
                    }
                }
            }

            public override void Update(in EncounterWorldView world)
            {
                for (var i = _count - 1; i >= 0; i--)
                {
                    if (world.NowSec > _entries[i].EndSec + 2.0f)
                        _entries[i] = _entries[--_count];
                }
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                for (var i = 0; i < _count; i++)
                {
                    sink.SubmitHazard(HazardSpec.Rect(
                        _entries[i].OriginXZ,
                        _entries[i].FacingRad,
                        60f,
                        2f,
                        world.NowSec,
                        _entries[i].EndSec,
                        id: CastThermalGust ^ (uint)(i * 13),
                        actionId: CastThermalGust));
                }
            }
        }

        private sealed class BracingWindComponent : EncounterComponent
        {
            private const uint CastBracingWind = 23586u;

            private struct WindEntry
            {
                public ulong EntityId;
                public Vector2 OriginXZ;
                public float FacingRad;
                public float EndSec;
            }

            private readonly WindEntry[] _entries = new WindEntry[8];
            private int _count;

            public bool HasActive => _count > 0;

            public BracingWindComponent(EncounterModule module) : base(module) { }

            public override void Reset() => _count = 0;

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(CastBracingWind);
            }

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId != CastBracingWind || _count >= _entries.Length)
                    return;
                _entries[_count++] = new WindEntry
                {
                    EntityId = caster.EntityId,
                    OriginXZ = cast.HasLocation ? cast.LocationXZ : caster.PosXZ,
                    FacingRad = cast.RotationRad,
                    EndSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 9.0f
                };
            }

            public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId != CastBracingWind)
                    return;
                for (var i = 0; i < _count; i++)
                {
                    if (_entries[i].EntityId == caster.EntityId)
                    {
                        _entries[i] = _entries[--_count];
                        return;
                    }
                }
            }

            public override void Update(in EncounterWorldView world)
            {
                for (var i = _count - 1; i >= 0; i--)
                {
                    if (world.NowSec > _entries[i].EndSec + 0.5f)
                        _entries[i] = _entries[--_count];
                }
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                for (var i = 0; i < _count; i++)
                {
                    sink.SubmitHazard(HazardSpec.Rect(
                        _entries[i].OriginXZ,
                        _entries[i].FacingRad,
                        48f,
                        6f,
                        world.NowSec,
                        _entries[i].EndSec,
                        id: CastBracingWind ^ (uint)(i * 29),
                        actionId: CastBracingWind));
                    sink.SubmitKinematicsOverride(new KinematicsSpec
                    {
                        Kind = KinematicsKind.Knockback,
                        OriginXZ = _entries[i].OriginXZ,
                        DirectionRad = _entries[i].FacingRad,
                        DistanceYalms = 40f,
                        IsRadial = false,
                        ImmuneCanNegate = true,
                        StartSec = world.NowSec,
                        EndSec = _entries[i].EndSec,
                        TargetPartyMask = PartyBitMask.All8
                    });
                }
            }
        }

        private sealed class LunarCryComponent : EncounterComponent
        {
            private const uint CastLunarCry = 23588u;
            private const uint CastPillarPierce = 23583u;
            private const uint OidIcicle = 0x319Eu;

            private readonly BracingWindComponent _wind;
            private readonly ulong[] _fallingIds = new ulong[16];
            private int _fallingCount;
            private bool _active;
            private Vector2 _originXZ;
            private float _endSec;
            private ulong _casterId;

            public LunarCryComponent(EncounterModule module, BracingWindComponent wind) : base(module)
            {
                _wind = wind;
            }

            public override void Reset()
            {
                _fallingCount = 0;
                _active = false;
            }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(CastLunarCry);
            }

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == CastLunarCry)
                {
                    _active = true;
                    _casterId = caster.EntityId;
                    _originXZ = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
                    _endSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 14.0f;
                }
                else if (cast.ActionId == CastPillarPierce)
                {
                    for (var i = 0; i < _fallingCount; i++)
                    {
                        if (_fallingIds[i] == caster.EntityId)
                            return;
                    }
                    if (_fallingCount < _fallingIds.Length)
                        _fallingIds[_fallingCount++] = caster.EntityId;
                }
            }

            public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == CastLunarCry)
                    _active = false;
            }

            public override void Update(in EncounterWorldView world)
            {
                if (_active && world.NowSec > _endSec + 1.0f)
                    _active = false;
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (!_active || _wind.HasActive)
                    return;

                var blockers = default(LineOfSightBlockerBuffer16);
                byte count = 0;
                for (var i = 0; i < world.Actors.Length && count < LineOfSightShelterSpec.MaxBlockers; i++)
                {
                    ref readonly var a = ref world.Actors[i];
                    if (a.DataId != OidIcicle || !a.IsAlive || IsFalling(a.EntityId))
                        continue;
                    blockers[count++] = new LineOfSightBlocker(a.PosXZ, MathF.Max(1.5f, a.HitboxRadius));
                }

                sink.SubmitLineOfSightShelter(new LineOfSightShelterSpec
                {
                    Id = CastLunarCry,
                    Mode = LineOfSightMode.Radial,
                    OriginXZ = _originXZ,
                    MaxRangeYalms = 80f,
                    StartSec = world.NowSec,
                    EndSec = _endSec,
                    SafeInsideHitbox = false,
                    BlockersImpassable = true,
                    DangerWeight = 5.0f,
                    OwnerEntityId = _casterId,
                    TargetPartyMask = PartyBitMask.All8,
                    Blockers = blockers,
                    BlockerCount = count
                });
            }

            private bool IsFalling(ulong entityId)
            {
                for (var i = 0; i < _fallingCount; i++)
                {
                    if (_fallingIds[i] == entityId)
                        return true;
                }
                return false;
            }
        }

        public CE54NeverCryWolfModule()
            : base(ArenaBoundsSpec.Rect(new Vector2(-830f, 190f), 24f, 24f))
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            // Source: Shadowbringers/Foray/CriticalEngagement/CE54NeverCryWolf.cs
            var wind = ActivatePersistentComponent(new BracingWindComponent(this));
            ActivatePersistentComponent(new LunarCryComponent(this, wind));
            ActivatePersistentComponent(new ThermalGustComponent(this));
            ActivatePersistentComponent(new AgeOfEndlessFrostComponent(this));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 23601u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 23596u, HazardShape.Circle, 10f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 23594u, HazardShape.Donut, 40f, 10f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 23584u, HazardShape.Circle, 8f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 23583u, HazardShape.Rect, 80f, 2f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 23582u, HazardShape.Circle, 4f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new CombatHintsComponent(this, [
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 23602u, StatusId = 0u, Severity = 3, HintCode = "raidwide" },
            ]));
        }
    }

    private sealed class CE52TimeToBurnModule : EncounterModule
    {
        private sealed class TimeEruptionBombReproduceComponent : EncounterComponent
        {
            private const uint OidClock = 0x1EB17Au;
            private const uint OidTimeBomb1 = 0x1EB17Bu;
            private const uint CastTimeEruptionHit = 23956u;
            private const uint CastStartTime = 23955u;
            private const uint CastTimeBomb = 23957u;
            private const uint CastTimeBombHit = 23958u;
            private const uint CastCrimsonCyclone = 23959u;

            private struct CycloneEntry
            {
                public Vector2 OriginXZ;
                public float FacingRad;
                public float EndSec;
            }

            private struct ClockEntry
            {
                public Vector2 PosXZ;
                public float DelaySec;
            }

            private float _bombsEndSec;
            private bool _bombsActive;
            private float _eruptionStartSec;
            private bool _eruptionStarted;

            private readonly CycloneEntry[] _cyclones = new CycloneEntry[8];
            private int _cycloneCount;

            private readonly ClockEntry[] _clocks = new ClockEntry[12];
            private int _clockCount;
            private readonly Vector2[] _safeSpots = new Vector2[2];
            private int _safeSpotCount;

            public TimeEruptionBombReproduceComponent(EncounterModule module) : base(module) { }

            public override void Reset()
            {
                _bombsActive = false;
                _eruptionStarted = false;
                _cycloneCount = 0;
                _clockCount = 0;
                _safeSpotCount = 0;
            }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(CastTimeEruptionHit);
                sink.RegisterOwnedActionId(CastTimeBombHit);
                sink.RegisterOwnedActionId(CastCrimsonCyclone);
            }

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                switch (cast.ActionId)
                {
                    case CastTimeBomb:
                        _bombsActive = true;
                        _bombsEndSec = nowSec + 23.2f;
                        break;
                    case CastCrimsonCyclone:
                        if (_cycloneCount < _cyclones.Length)
                        {
                            _cyclones[_cycloneCount++] = new CycloneEntry
                            {
                                OriginXZ = cast.HasLocation ? cast.LocationXZ : caster.PosXZ,
                                FacingRad = cast.RotationRad,
                                EndSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 10.0f
                            };
                        }
                        break;
                    case CastStartTime:
                        _eruptionStarted = true;
                        _eruptionStartSec = nowSec;
                        break;
                }
            }

            public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                switch (cast.ActionId)
                {
                    case CastTimeBombHit:
                        _bombsActive = false;
                        break;
                    case CastCrimsonCyclone:
                        if (_cycloneCount > 0)
                        {
                            for (var i = 1; i < _cycloneCount; i++)
                                _cyclones[i - 1] = _cyclones[i];
                            _cycloneCount--;
                        }
                        break;
                    case CastTimeEruptionHit:
                        _safeSpotCount = 0;
                        var pos = caster.PosXZ;
                        for (var i = 0; i < _clockCount; i++)
                        {
                            if (Vector2.DistanceSquared(_clocks[i].PosXZ, pos) <= 1.0f)
                            {
                                for (var j = i + 1; j < _clockCount; j++)
                                    _clocks[j - 1] = _clocks[j];
                                _clockCount--;
                                break;
                            }
                        }
                        if (_clockCount == 0)
                            _eruptionStarted = false;
                        break;
                }
            }

            public override void OnActorEAnim(in EncounterActor actor, ushort param1, ushort param2, float nowSec)
            {
                if (actor.DataId != OidClock || _clockCount >= _clocks.Length)
                    return;
                var state = ((uint)param1 << 16) | param2;
                var delay = state switch
                {
                    0x00010002u => 9.7f,
                    0x00010020u => 11.7f,
                    _ => 0f
                };
                if (delay <= 0f)
                    return;

                var insertAt = _clockCount;
                while (insertAt > 0 && _clocks[insertAt - 1].DelaySec > delay)
                {
                    _clocks[insertAt] = _clocks[insertAt - 1];
                    insertAt--;
                }
                _clocks[insertAt] = new ClockEntry { PosXZ = actor.PosXZ, DelaySec = delay };
                _clockCount++;

                if (_clockCount == 9)
                {
                    _safeSpots[0] = _clocks[_clockCount - 2].PosXZ;
                    _safeSpots[1] = _clocks[_clockCount - 1].PosXZ;
                    _safeSpotCount = 2;
                }
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                for (var i = 0; i < _safeSpotCount; i++)
                {
                    sink.SubmitRadarMarker(new RadarMarkerSpec
                    {
                        Id = CastTimeEruptionHit ^ (uint)(i + 1),
                        Kind = RadarMarkerKind.Landmark,
                        PosXZ = _safeSpots[i],
                        RadiusYalms = 10f,
                        ColorRgba = 0xFF00FF66u,
                        Label = "slow_clock"
                    });
                }

                if (_bombsActive)
                {
                    var idx = 0u;
                    for (var i = 0; i < world.Actors.Length; i++)
                    {
                        ref readonly var b = ref world.Actors[i];
                        if (b.DataId != OidTimeBomb1)
                            continue;
                        sink.SubmitHazard(HazardSpec.Cone(
                            b.PosXZ,
                            b.FacingRad,
                            60f,
                            0.7853982f,
                            world.NowSec,
                            _bombsEndSec,
                            id: CastTimeBombHit ^ idx++,
                            actionId: CastTimeBombHit));
                    }
                    return;
                }

                if (_cycloneCount > 0)
                {
                    for (var i = 0; i < _cycloneCount; i++)
                    {
                        sink.SubmitHazard(HazardSpec.Rect(
                            _cyclones[i].OriginXZ,
                            _cyclones[i].FacingRad,
                            60f,
                            10f,
                            world.NowSec,
                            _cyclones[i].EndSec,
                            id: CastCrimsonCyclone ^ (uint)i,
                            actionId: CastCrimsonCyclone));
                    }
                    return;
                }

                if (_eruptionStarted)
                {
                    var max = _clockCount > 2 ? _clockCount - 2 : _clockCount;
                    for (var i = 0; i < max; i++)
                    {
                        sink.SubmitHazard(HazardSpec.Rect(
                            _clocks[i].PosXZ,
                            0f,
                            10f,
                            10f,
                            world.NowSec,
                            _eruptionStartSec + _clocks[i].DelaySec,
                            backLengthYalms: 10f,
                            id: CastTimeEruptionHit ^ (uint)i,
                            actionId: CastTimeEruptionHit));
                    }
                }
            }
        }

        public CE52TimeToBurnModule()
            : base(ArenaBoundsSpec.Rect(new Vector2(-550f, 0f), 29.5f, 29.5f))
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            // Source: Shadowbringers/Foray/CriticalEngagement/CE52TimeToBurn.cs
            ActivatePersistentComponent(new TimeEruptionBombReproduceComponent(this));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 23960u, HazardShape.Circle, 8f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new CombatHintsComponent(this, [
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 23962u, StatusId = 0u, Severity = 3, HintCode = "raidwide" },
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 23963u, StatusId = 0u, Severity = 3, HintCode = "raidwide" },
                new CombatHintRule { Kind = CombatHintKind.TankBuster, ActionId = 23961u, StatusId = 0u, Severity = 4, HintCode = "tankbuster" },
            ]));
        }
    }

    private sealed class CE63WornToShadowModule : EncounterModule
    {
        private static readonly Vector2 ArenaCenterXZ = new(-480f, -690f);

        private sealed class StormcallComponent : EncounterComponent
        {
            private const uint StatusOrbMovement = 2234u;
            private const uint CastExplosion = 24122u;

            private struct OrbEntry
            {
                public ulong EntityId;
                public Vector2 OriginXZ;
                public float EndSec;
            }

            private readonly OrbEntry[] _orbs = new OrbEntry[6];
            private int _count;

            public StormcallComponent(EncounterModule module) : base(module) { }

            public override void Reset() => _count = 0;

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(CastExplosion);
            }

            public override void OnStatusGain(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
            {
                if (status.StatusId != StatusOrbMovement || _count >= _orbs.Length)
                    return;
                var dir = MechanicsMath.NormalizeOrDefault(actor.PosXZ - ArenaCenterXZ, new Vector2(0f, -1f));
                var projected = ArenaCenterXZ + 30f * dir;
                var end = nowSec + (status.ExtraParam == 0x1Eu ? 9.7f : 19.9f);
                var insertAt = _count;
                while (insertAt > 0 && _orbs[insertAt - 1].EndSec > end)
                {
                    _orbs[insertAt] = _orbs[insertAt - 1];
                    insertAt--;
                }
                _orbs[insertAt] = new OrbEntry
                {
                    EntityId = actor.EntityId,
                    OriginXZ = projected,
                    EndSec = end
                };
                _count++;
            }

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId != CastExplosion)
                    return;
                var pos = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
                var end = cast.EndSec > nowSec ? cast.EndSec : nowSec + 1.5f;
                for (var i = 0; i < _count; i++)
                {
                    if (_orbs[i].EntityId == caster.EntityId)
                    {
                        _orbs[i].OriginXZ = pos;
                        _orbs[i].EndSec = end;
                        return;
                    }
                }
            }

            public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId != CastExplosion)
                    return;
                for (var i = 0; i < _count; i++)
                {
                    if (_orbs[i].EntityId == caster.EntityId)
                    {
                        for (var j = i + 1; j < _count; j++)
                            _orbs[j - 1] = _orbs[j];
                        _count--;
                        return;
                    }
                }
            }

            public override void Update(in EncounterWorldView world)
            {
                for (var i = _count - 1; i >= 0; i--)
                {
                    if (world.NowSec > _orbs[i].EndSec + 2.0f)
                    {
                        for (var j = i + 1; j < _count; j++)
                            _orbs[j - 1] = _orbs[j];
                        _count--;
                    }
                }
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                var max = _count < 2 ? _count : 2;
                for (var i = 0; i < max; i++)
                {
                    sink.SubmitHazard(HazardSpec.Circle(
                        _orbs[i].OriginXZ,
                        35f,
                        world.NowSec,
                        _orbs[i].EndSec,
                        id: CastExplosion ^ (uint)i,
                        actionId: CastExplosion));
                }
            }
        }

        private sealed class ForeshadowingComponent : EncounterComponent
        {
            private const uint CastShadowsCast = 24129u;
            private const uint CastPulse = 24130u;
            private const uint CastStorm = 24131u;
            private const uint CastGust = 24132u;
            private const uint CastEchoPulse = 24133u;
            private const uint CastEchoStorm = 24134u;
            private const uint CastEchoGust = 24135u;

            private enum ShadowShape : byte { None = 0, Pulse = 1, Storm = 2, Gust = 3 }

            private struct AoeEntry
            {
                public ulong EntityId;
                public ShadowShape Shape;
                public Vector2 OriginXZ;
                public float FacingRad;
                public float EndSec;
            }

            private ShadowShape _bossShape;
            private readonly ulong[] _pendingAdds = new ulong[4];
            private readonly Vector2[] _pendingPos = new Vector2[4];
            private readonly float[] _pendingRot = new float[4];
            private int _pendingCount;
            private float _lastBossEndSec;

            private readonly AoeEntry[] _aoes = new AoeEntry[6];
            private int _aoeCount;

            public ForeshadowingComponent(EncounterModule module) : base(module) { }

            public override void Reset()
            {
                _bossShape = ShadowShape.None;
                _pendingCount = 0;
                _aoeCount = 0;
            }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(CastPulse);
                sink.RegisterOwnedActionId(CastStorm);
                sink.RegisterOwnedActionId(CastGust);
                sink.RegisterOwnedActionId(CastEchoPulse);
                sink.RegisterOwnedActionId(CastEchoStorm);
                sink.RegisterOwnedActionId(CastEchoGust);
            }

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                switch (cast.ActionId)
                {
                    case CastPulse:
                        AddBossCast(ShadowShape.Pulse, caster.EntityId, cast, nowSec);
                        break;
                    case CastStorm:
                        AddBossCast(ShadowShape.Storm, caster.EntityId, cast, nowSec);
                        break;
                    case CastGust:
                        AddBossCast(ShadowShape.Gust, caster.EntityId, cast, nowSec);
                        break;
                    case CastShadowsCast:
                        if (_pendingCount < _pendingAdds.Length)
                        {
                            _pendingAdds[_pendingCount] = caster.EntityId;
                            _pendingPos[_pendingCount] = caster.PosXZ;
                            _pendingRot[_pendingCount] = cast.RotationRad;
                            _pendingCount++;
                            InitEchoesIfReady(nowSec);
                        }
                        break;
                }
            }

            public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                switch (cast.ActionId)
                {
                    case CastPulse:
                    case CastStorm:
                    case CastGust:
                        _bossShape = ShadowShape.None;
                        RemoveAoe(caster.EntityId);
                        break;
                    case CastEchoPulse:
                    case CastEchoStorm:
                    case CastEchoGust:
                        RemoveAoe(caster.EntityId);
                        _pendingCount = 0;
                        break;
                }
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                var limit = _aoeCount == 5 ? 1 : _aoeCount;
                for (var i = 0; i < limit; i++)
                {
                    ref readonly var a = ref _aoes[i];
                    var hazard = a.Shape switch
                    {
                        ShadowShape.Pulse => HazardSpec.Donut(a.OriginXZ, 8f, 25f, world.NowSec, a.EndSec, id: CastPulse ^ (uint)i, actionId: CastPulse),
                        ShadowShape.Storm => HazardSpec.Cone(a.OriginXZ, a.FacingRad, 36f, 1.134464f, world.NowSec, a.EndSec, id: CastStorm ^ (uint)i, actionId: CastStorm),
                        _ => HazardSpec.Circle(a.OriginXZ, 20f, world.NowSec, a.EndSec, id: CastGust ^ (uint)i, actionId: CastGust)
                    };
                    sink.SubmitHazard(hazard);
                }
            }

            private void AddBossCast(ShadowShape shape, ulong id, in ActorCastInfo cast, float nowSec)
            {
                _bossShape = shape;
                _lastBossEndSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 5.0f;
                if (_aoeCount < _aoes.Length)
                {
                    _aoes[_aoeCount++] = new AoeEntry
                    {
                        EntityId = id,
                        Shape = shape,
                        OriginXZ = cast.LocationXZ,
                        FacingRad = cast.RotationRad,
                        EndSec = _lastBossEndSec
                    };
                }
                InitEchoesIfReady(nowSec);
            }

            private void InitEchoesIfReady(float nowSec)
            {
                if (_bossShape == ShadowShape.None || _pendingCount != 4)
                    return;
                var end = (_lastBossEndSec > nowSec ? _lastBossEndSec : nowSec + 5.0f) + 11.1f;
                for (var i = 0; i < 4 && _aoeCount < _aoes.Length; i++)
                {
                    _aoes[_aoeCount++] = new AoeEntry
                    {
                        EntityId = _pendingAdds[i],
                        Shape = _bossShape,
                        OriginXZ = _pendingPos[i],
                        FacingRad = _pendingRot[i],
                        EndSec = end
                    };
                }
                _pendingCount = 0;
            }

            private void RemoveAoe(ulong id)
            {
                for (var i = 0; i < _aoeCount; i++)
                {
                    if (_aoes[i].EntityId == id)
                    {
                        for (var j = i + 1; j < _aoeCount; j++)
                            _aoes[j - 1] = _aoes[j];
                        _aoeCount--;
                        return;
                    }
                }
            }
        }

        public CE63WornToShadowModule()
            : base(ArenaBoundsSpec.Circle(ArenaCenterXZ, 29.5f))
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            // Source: Shadowbringers/Foray/CriticalEngagement/CE63WornToShadow.cs
            ActivatePersistentComponent(new StormcallComponent(this));
            ActivatePersistentComponent(new ForeshadowingComponent(this));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 24127u, HazardShape.Circle, 3f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new CombatHintsComponent(this, [
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 24124u, StatusId = 0u, Severity = 3, HintCode = "raidwide" },
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 24125u, StatusId = 0u, Severity = 3, HintCode = "raidwide" },
                new CombatHintRule { Kind = CombatHintKind.TankBuster, ActionId = 24123u, StatusId = 0u, Severity = 4, HintCode = "tankbuster" },
            ]));
        }
    }

    private sealed class CE44FamiliarFaceModule : EncounterModule
    {
        private static readonly Vector2 ArenaCenterXZ = new(330f, 390f);

        private sealed class ControlTowerAppearComponent : EncounterComponent
        {
            private const uint CastAppear = 23830u;
            private const uint CastTowerfall = 23818u;

            private struct TowerAoe
            {
                public Vector2 OriginXZ;
                public float EndSec;
            }

            private readonly TowerAoe[] _aoes = new TowerAoe[6];
            private int _aoeCount;

            private readonly ArenaCutout[] _cutouts = new ArenaCutout[8];
            private int _cutoutCount;

            public ControlTowerAppearComponent(EncounterModule module) : base(module) { }

            public override void Reset()
            {
                _aoeCount = 0;
                _cutoutCount = 0;
                Module.SetArenaModifier(11, 21, ArenaModifierOp.ReplaceOuter, ArenaBoundsSpec.Circle(ArenaCenterXZ, 29.5f));
            }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(CastAppear);
            }

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId != CastAppear)
                    return;
                var pos = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
                for (var i = 0; i < _aoeCount; i++)
                {
                    if (Vector2.DistanceSquared(_aoes[i].OriginXZ, pos) <= 0.01f)
                        return;
                }
                if (_aoeCount < _aoes.Length)
                {
                    _aoes[_aoeCount++] = new TowerAoe
                    {
                        OriginXZ = pos,
                        EndSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 4.0f
                    };
                }
            }

            public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == CastAppear)
                {
                    var pos = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
                    for (var i = 0; i < _aoeCount; i++)
                    {
                        if (Vector2.DistanceSquared(_aoes[i].OriginXZ, pos) <= 0.01f)
                        {
                            _aoes[i] = _aoes[--_aoeCount];
                            break;
                        }
                    }
                    for (var i = 0; i < _cutoutCount; i++)
                    {
                        if (Vector2.DistanceSquared(_cutouts[i].CenterXZ, pos) <= 0.01f)
                            return;
                    }
                    if (_cutoutCount < _cutouts.Length)
                    {
                        _cutouts[_cutoutCount++] = ArenaCutout.Circle(pos, 5.5f);
                        UpdateBounds();
                    }
                }
                else if (cast.ActionId == CastTowerfall)
                {
                    _aoeCount = 0;
                    var pos = caster.PosXZ;
                    for (var i = 0; i < _cutoutCount; i++)
                    {
                        if (Vector2.DistanceSquared(_cutouts[i].CenterXZ, pos) <= 0.25f)
                        {
                            _cutouts[i] = _cutouts[--_cutoutCount];
                            UpdateBounds();
                            return;
                        }
                    }
                }
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                for (var i = 0; i < _aoeCount; i++)
                {
                    sink.SubmitHazard(HazardSpec.Circle(
                        _aoes[i].OriginXZ,
                        6f,
                        world.NowSec,
                        _aoes[i].EndSec,
                        id: CastAppear ^ (uint)i,
                        actionId: CastAppear));
                }
            }

            private void UpdateBounds()
            {
                if (_cutoutCount == 0)
                    Module.SetArenaModifier(11, 21, ArenaModifierOp.ReplaceOuter, ArenaBoundsSpec.Circle(ArenaCenterXZ, 29.5f));
                else
                    Module.SetArenaModifier(11, 21, ArenaModifierOp.ReplaceOuter, ArenaBoundsSpec.CustomMultiDiff(ArenaCenterXZ, 29.5f, 0f, _cutouts.AsSpan(0, _cutoutCount)));
            }
        }

        private sealed class HammerfallComponent : EncounterComponent
        {
            private const uint OidHammer = 0x1EB17Fu;
            private const uint CastHammerfall = 23825u;

            private struct HammerEntry
            {
                public Vector2 OriginXZ;
                public float EndSec;
            }

            private readonly HammerEntry[] _hammers = new HammerEntry[6];
            private int _count;

            public HammerfallComponent(EncounterModule module) : base(module) { }

            public override void Reset() => _count = 0;

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(CastHammerfall);
            }

            public override void OnActorCreated(in EncounterActor actor, float nowSec)
            {
                if (actor.DataId != OidHammer || _count >= _hammers.Length)
                    return;
                _hammers[_count++] = new HammerEntry
                {
                    OriginXZ = actor.PosXZ,
                    EndSec = nowSec + 12.6f
                };
            }

            public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId != CastHammerfall || _count == 0)
                    return;
                for (var i = 1; i < _count; i++)
                    _hammers[i - 1] = _hammers[i];
                _count--;
            }

            public override void Update(in EncounterWorldView world)
            {
                for (var i = _count - 1; i >= 0; i--)
                {
                    if (world.NowSec > _hammers[i].EndSec + 3.0f)
                    {
                        for (var j = i + 1; j < _count; j++)
                            _hammers[j - 1] = _hammers[j];
                        _count--;
                    }
                }
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                var max = _count < 2 ? _count : 2;
                for (var i = 0; i < max; i++)
                {
                    sink.SubmitHazard(HazardSpec.Circle(
                        _hammers[i].OriginXZ,
                        37f,
                        world.NowSec,
                        _hammers[i].EndSec,
                        dangerWeight: i == 0 && _count > 1 ? 2.0f : 1.0f,
                        id: CastHammerfall ^ (uint)i,
                        actionId: CastHammerfall));
                }
            }
        }

        public CE44FamiliarFaceModule()
            : base(ArenaBoundsSpec.Circle(ArenaCenterXZ, 29.5f))
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            // Source: Shadowbringers/Foray/CriticalEngagement/CE44FamiliarFace.cs
            ActivatePersistentComponent(new ControlTowerAppearComponent(this));
            ActivatePersistentComponent(new ExaflareComponent(this, 23819u, 23820u, radiusYalms: 8f, stepDistanceYalms: 8f, intervalSec: 0.8f, totalExplosions: 8));
            ActivatePersistentComponent(new HammerfallComponent(this));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 23822u, HazardShape.Rect, 60f, 18f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 23821u, HazardShape.Rect, 60f, 18f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 23818u, HazardShape.Rect, 40f, 5f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SpreadFromCastComponent(this, 23823u, 6f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 23826u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new CombatHintsComponent(this, [
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 23828u, StatusId = 0u, Severity = 3, HintCode = "raidwide" },
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 23829u, StatusId = 0u, Severity = 3, HintCode = "raidwide" },
                new CombatHintRule { Kind = CombatHintKind.TankBuster, ActionId = 23827u, StatusId = 0u, Severity = 4, HintCode = "tankbuster" },
            ]));
        }
    }

    private sealed class CE62LooksToDieForModule : EncounterModule
    {
        private sealed class LightningBoltDistantClapComponent : EncounterComponent
        {
            private const uint CastBolt = 23968u;
            private const uint CastClap = 23969u;

            private struct BoltEntry
            {
                public Vector2 OriginXZ;
                public bool IsDonut;
                public float EndSec;
            }

            private readonly BoltEntry[] _entries = new BoltEntry[16];
            private int _count;

            public LightningBoltDistantClapComponent(EncounterModule module) : base(module) { }

            public override void Reset() => _count = 0;

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(CastBolt);
                sink.RegisterOwnedActionId(CastClap);
            }

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId != CastBolt || _count >= _entries.Length)
                    return;
                _entries[_count++] = new BoltEntry
                {
                    OriginXZ = cast.HasLocation ? cast.LocationXZ : caster.PosXZ,
                    IsDonut = false,
                    EndSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 4.0f
                };
            }

            public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == CastBolt)
                {
                    var pos = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
                    for (var i = 0; i < _count; i++)
                    {
                        if (Vector2.DistanceSquared(_entries[i].OriginXZ, pos) <= 1.0f)
                        {
                            _entries[i].IsDonut = true;
                            _entries[i].EndSec = nowSec + 6.1f;
                            return;
                        }
                    }
                }
                else if (cast.ActionId == CastClap)
                {
                    var pos = caster.PosXZ;
                    for (var i = 0; i < _count; i++)
                    {
                        if (Vector2.DistanceSquared(_entries[i].OriginXZ, pos) <= 1.0f)
                        {
                            _entries[i] = _entries[--_count];
                            return;
                        }
                    }
                }
            }

            public override void Update(in EncounterWorldView world)
            {
                for (var i = _count - 1; i >= 0; i--)
                {
                    if (world.NowSec > _entries[i].EndSec + 2.0f)
                        _entries[i] = _entries[--_count];
                }
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                for (var i = 0; i < _count; i++)
                {
                    ref readonly var e = ref _entries[i];
                    var hazard = e.IsDonut
                        ? HazardSpec.Donut(e.OriginXZ, 4f, 10f, world.NowSec, e.EndSec, id: CastClap ^ (uint)i, actionId: CastClap)
                        : HazardSpec.Circle(e.OriginXZ, 4f, world.NowSec, e.EndSec, id: CastBolt ^ (uint)i, actionId: CastBolt);
                    sink.SubmitHazard(hazard);
                }
            }
        }

        private sealed class BurnComponent : EncounterComponent
        {
            private const uint OidBallOfFire = 0x31CBu;
            private const uint CastBurn = 23976u;

            private struct BurnEntry
            {
                public ulong EntityId;
                public Vector2 OriginXZ;
                public float EndSec;
            }

            private readonly BurnEntry[] _entries = new BurnEntry[16];
            private int _count;
            private readonly ulong[] _seen = new ulong[32];
            private int _seenCount;

            public BurnComponent(EncounterModule module) : base(module) { }

            public override void Reset()
            {
                _count = 0;
                _seenCount = 0;
            }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(CastBurn);
            }

            public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId != CastBurn || _count == 0)
                    return;
                for (var i = 1; i < _count; i++)
                    _entries[i - 1] = _entries[i];
                _count--;
            }

            public override void Update(in EncounterWorldView world)
            {
                for (var i = 0; i < world.Actors.Length; i++)
                {
                    ref readonly var a = ref world.Actors[i];
                    if (a.DataId != OidBallOfFire || a.AnimState1 != 1 || HasSeen(a.EntityId))
                        continue;
                    if (_seenCount < _seen.Length)
                        _seen[_seenCount++] = a.EntityId;
                    if (_count < _entries.Length)
                    {
                        _entries[_count++] = new BurnEntry
                        {
                            EntityId = a.EntityId,
                            OriginXZ = a.PosXZ,
                            EndSec = world.NowSec + 5.0f
                        };
                    }
                }

                for (var i = _count - 1; i >= 0; i--)
                {
                    if (world.NowSec > _entries[i].EndSec + 2.0f)
                    {
                        for (var j = i + 1; j < _count; j++)
                            _entries[j - 1] = _entries[j];
                        _count--;
                    }
                }
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (_count == 0)
                    return;
                var minEndSec = float.MaxValue;
                for (var i = 0; i < _count; i++)
                {
                    if (_entries[i].EndSec >= world.NowSec - 0.1f && _entries[i].EndSec < minEndSec)
                        minEndSec = _entries[i].EndSec;
                }
                if (minEndSec == float.MaxValue)
                    return;
                var deadline = minEndSec + 1.0f;
                for (var i = 0; i < _count; i++)
                {
                    if (_entries[i].EndSec < world.NowSec - 0.1f || _entries[i].EndSec >= deadline)
                        continue;
                    sink.SubmitHazard(HazardSpec.Circle(
                        _entries[i].OriginXZ,
                        8f,
                        world.NowSec,
                        _entries[i].EndSec,
                        id: CastBurn ^ (uint)i,
                        actionId: CastBurn));
                }
            }

            private bool HasSeen(ulong id)
            {
                for (var i = 0; i < _seenCount; i++)
                {
                    if (_seen[i] == id)
                        return true;
                }
                return false;
            }
        }

        public CE62LooksToDieForModule()
            : base(ArenaBoundsSpec.Circle(new Vector2(-200f, -580f), 20f))
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            // Source: Shadowbringers/Foray/CriticalEngagement/CE62LooksToDieFor.cs
            ActivatePersistentComponent(new LightningBoltDistantClapComponent(this));
            ActivatePersistentComponent(new ExaflareComponent(this, 23972u, 23973u, radiusYalms: 5f, stepDistanceYalms: 5f, intervalSec: 1.1f, totalExplosions: 4));
            ActivatePersistentComponent(new BurnComponent(this));
            ActivatePersistentComponent(new SpreadFromCastComponent(this, 23984u, 6f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 23977u, HazardShape.Cone, 40f, 1.571f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 23978u, HazardShape.Cone, 40f, 1.571f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 23970u, HazardShape.Rect, 80f, 5f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new CombatHintsComponent(this, [
                new CombatHintRule { Kind = CombatHintKind.HealCheck, ActionId = 23979u, StatusId = 0u, Severity = 4, HintCode = "charybdis_hp_to_1" },
                new CombatHintRule { Kind = CombatHintKind.TankBuster, ActionId = 23985u, StatusId = 0u, Severity = 4, HintCode = "tankbuster" },
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 23981u, StatusId = 0u, Severity = 3, HintCode = "raidwide" },
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 23982u, StatusId = 0u, Severity = 3, HintCode = "raidwide" },
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 23974u, StatusId = 0u, Severity = 3, HintCode = "raidwide" },
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 23975u, StatusId = 0u, Severity = 3, HintCode = "raidwide" },
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 23964u, StatusId = 0u, Severity = 3, HintCode = "raidwide" },
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 23966u, StatusId = 0u, Severity = 3, HintCode = "raidwide" },
            ]));
        }
    }
}
