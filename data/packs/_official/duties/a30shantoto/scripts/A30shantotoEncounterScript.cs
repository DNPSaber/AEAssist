using System.Collections.Generic;
using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.A30shantoto;

/// <summary>
/// Encounter script for Alliance Raid A30 (a30shantoto, Territory 1368, CFC 1117).
/// Covers A30Shantoto, A31AlZahbi, A32Alexander, A33Awaern, A34Promathia, and A35ShinryuParadox.
/// </summary>
public sealed class A30shantotoEncounterScript : MultiBossEncounterScript
{
    public const string Key = "a30shantoto";
    public const uint MapTerritoryId = 1368u;

    private const float DegToRad = MathF.PI / 180f;
    private const float SnapshotWindowSec = 0.35f;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public A30shantotoEncounterScript()
    {
        RegisterBoss(new A32AlexanderModule(), [0x4D5Cu]);
        RegisterBoss(new A35ShinryuParadoxModule(), [0x4D92u]);
        RegisterBoss(new A30ShantotoModule(), [0x4D9Fu]);
        RegisterBoss(new A34PromathiaModule(), [0x4DEEu]);
        RegisterBoss(new A31AlZahbiModule(), [0x4DA6u]);
        RegisterBoss(new A33AwaernModule(), [0x4DB6u]);
    }

    private static Vector2 CastOrigin(in EncounterActor caster, in ActorCastInfo cast)
        => cast.HasLocation ? cast.LocationXZ : caster.PosXZ;

    private static float CastEnd(in ActorCastInfo cast, float nowSec, float fallbackSec)
        => cast.EndSec > nowSec ? cast.EndSec : nowSec + fallbackSec;

    // -------------------------------------------------------------------------
    // Boss 2: Alexander Resurrected
    // -------------------------------------------------------------------------

    private sealed class A32AlexanderModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public A32AlexanderModule()
            : base(ArenaBoundsSpec.Rect(new Vector2(0f, 360f), 25f, 25f, edgeInsetYalms: 1.5f))
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Dawntrail/Alliance/A32Alexander/A32Alexander.cs
            b.BaseArena(ArenaBoundsSpec.Rect(new Vector2(0f, 360f), 25f, 25f, edgeInsetYalms: 1.5f));
            b.Oid(0x4D5Cu, 10, isBoss: true);
            b.SimpleAoe(50152u, HazardShape.Circle, 7f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(50150u, HazardShape.Circle, 5f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(50219u, HazardShape.Circle, 3f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(50169u, HazardShape.Donut, 18f, 7f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(50143u, HazardShape.Cone, 25f, MathF.PI * 0.25f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(50165u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.CombatHint(CombatHintKind.Raidwide, actionId: 50153u, statusId: 0u, severity: 3, hintCode: "raidwide");
            b.CombatHint(CombatHintKind.Raidwide, actionId: 50161u, statusId: 0u, severity: 3, hintCode: "raidwide");
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Rect, 60f, 3f, actionId: 50849u, iconId: 471u, tetherId: 0u, isTankBuster: false));
            ActivatePersistentComponent(new SpreadFromCastComponent(this, 50163u, 6f));
            ActivatePersistentComponent(new InvincibleStatusComponent(this, 5377u));
            ActivatePersistentComponent(new DivineArrowConeComponent(this));
            ActivatePersistentComponent(new DivineArrowCirclesComponent(this));
            ActivatePersistentComponent(new DivineArrowLinesComponent(this));
            ActivatePersistentComponent(new ImpartialRulingComponent(this));
            ActivatePersistentComponent(new RadiantSacramentComponent(this));
            ActivatePersistentComponent(new ElectrifyTetherComponent(this));
            ActivatePersistentComponent(new MegaHolyStackComponent(this));
        }

        private sealed class DivineArrowConeComponent(EncounterModule module) : EncounterComponent(module)
        {
            private const uint AidCone = 50130u;
            private const uint AidConeSpam = 50478u;
            private const float ConeRadius = 45f;
            private const float ConeHalfAngle = 45f * DegToRad;
            private const float StepIntervalSec = 0.67f;
            private const float StepAngleRad = 20f * DegToRad;
            private const int TotalCuts = 18;
            private const int FuturePreviewCount = 2;

            private static readonly Vector2 DefaultCenter = new(0f, 360f);

            private bool _active;
            private ulong _casterId;
            private Vector2 _originXZ;
            private float _currentRotRad;
            private float _incRad;
            private float _nextHitSec;
            private float _lastAdvanceSec;
            private int _remaining;

            public override ComponentLifetime Lifetime => ComponentLifetime.ModulePersistent;

            public override void Reset()
            {
                _active = false;
                _casterId = 0UL;
                _originXZ = DefaultCenter;
                _currentRotRad = 0f;
                _incRad = 0f;
                _nextHitSec = 0f;
                _lastAdvanceSec = -100f;
                _remaining = 0;
            }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(AidCone);
                sink.RegisterOwnedActionId(AidConeSpam);
                sink.RegisterOwnedHeadmarkerId(691u);
                sink.RegisterOwnedHeadmarkerId(692u);
                sink.RegisterOwnedHeadmarkerId(693u);
                sink.RegisterOwnedHeadmarkerId(694u);
                sink.RegisterOwnedHeadmarkerId(695u);
                sink.RegisterOwnedHeadmarkerId(696u);
                sink.RegisterOwnedHeadmarkerId(697u);
                sink.RegisterOwnedHeadmarkerId(698u);
            }

            public override void OnEventIcon(in EncounterActor actor, uint iconId, ulong targetEntityId, float nowSec)
            {
                float startRot;
                bool reverse;
                switch (iconId)
                {
                    case 691u: startRot = MathF.PI; reverse = false; break;
                    case 692u: startRot = 0f; reverse = false; break;
                    case 693u: startRot = MathF.PI * 0.5f; reverse = false; break;
                    case 694u: startRot = -MathF.PI * 0.5f; reverse = false; break;
                    case 695u: startRot = MathF.PI; reverse = true; break;
                    case 696u: startRot = 0f; reverse = true; break;
                    case 697u: startRot = MathF.PI * 0.5f; reverse = true; break;
                    case 698u: startRot = -MathF.PI * 0.5f; reverse = true; break;
                    default: return;
                }

                var resolvedId = targetEntityId != 0UL ? targetEntityId : actor.EntityId;
                _active = true;
                _casterId = resolvedId;
                _originXZ = actor.EntityId != 0UL ? actor.PosXZ : DefaultCenter;
                _currentRotRad = startRot;
                _incRad = reverse ? StepAngleRad : -StepAngleRad;
                _nextHitSec = nowSec + 13.3f;
                _lastAdvanceSec = -100f;
                _remaining = TotalCuts;
            }

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId != AidCone)
                    return;

                _casterId = caster.EntityId;
                _originXZ = CastOrigin(in caster, in cast);
                _currentRotRad = cast.RotationRad;
                _nextHitSec = CastEnd(in cast, nowSec, 1.0f);
                if (!_active)
                {
                    _active = true;
                    _incRad = -StepAngleRad;
                    _remaining = TotalCuts;
                    _lastAdvanceSec = -100f;
                }
            }

            public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (!_active || (cast.ActionId != AidCone && cast.ActionId != AidConeSpam))
                    return;
                if (nowSec - _lastAdvanceSec < 0.25f)
                    return;

                _lastAdvanceSec = nowSec;
                _currentRotRad += _incRad;
                _remaining--;
                if (_remaining <= 0)
                    Reset();
                else
                    _nextHitSec = nowSec + StepIntervalSec;
            }

            public override void Update(in EncounterWorldView world)
            {
                if (_active && world.NowSec > _nextHitSec + 2.5f)
                    Reset();
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (!_active || _remaining <= 0)
                    return;

                var startSec = MathF.Max(world.NowSec, _nextHitSec - SnapshotWindowSec);
                var current = HazardSpec.Cone(
                    _originXZ, _currentRotRad, ConeRadius, ConeHalfAngle,
                    startSec, _nextHitSec,
                    ownerEntityId: _casterId, id: AidCone, dangerWeight: 2.5f, actionId: AidCone);
                sink.SubmitHazard(in current);

                var previewMax = Math.Min(FuturePreviewCount, _remaining - 1);
                for (var step = 1; step <= previewMax; step++)
                {
                    var futEnd = _nextHitSec + (StepIntervalSec * step);
                    var futStart = MathF.Max(world.NowSec, futEnd - SnapshotWindowSec);
                    var fut = HazardSpec.Cone(
                        _originXZ, _currentRotRad + (_incRad * step), ConeRadius, ConeHalfAngle,
                        futStart, futEnd,
                        ownerEntityId: _casterId, id: unchecked(AidCone + (uint)step), dangerWeight: 1.5f, actionId: AidConeSpam);
                    sink.SubmitFutureHazard(in fut);
                }
            }
        }

        private sealed class DivineArrowCirclesComponent(EncounterModule module) : EncounterComponent(module)
        {
            private struct RingCast
            {
                public ulong CasterId;
                public uint ActionId;
                public Vector2 OriginXZ;
                public float InnerRadius;
                public float OuterRadius;
                public float EndSec;
            }

            private readonly RingCast[] _casts = new RingCast[8];
            private int _count;

            public override ComponentLifetime Lifetime => ComponentLifetime.ModulePersistent;

            public override void Reset()
            {
                Array.Clear(_casts, 0, _count);
                _count = 0;
            }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(50131u);
                sink.RegisterOwnedActionId(50132u);
                sink.RegisterOwnedActionId(50133u);
                sink.RegisterOwnedActionId(50134u);
                sink.RegisterOwnedActionId(50135u);
                sink.RegisterOwnedActionId(50136u);
            }

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                var (inner, outer) = cast.ActionId switch
                {
                    50131u or 50134u => (0f, 10f),
                    50132u or 50135u => (10f, 23f),
                    50133u or 50136u => (23f, 36f),
                    _ => (-1f, -1f)
                };
                if (outer <= 0f)
                    return;

                var origin = CastOrigin(in caster, in cast);
                var endSec = CastEnd(in cast, nowSec, 9.5f);
                for (var i = 0; i < _count; i++)
                {
                    if (_casts[i].CasterId == caster.EntityId && _casts[i].ActionId == cast.ActionId)
                    {
                        _casts[i].OriginXZ = origin;
                        _casts[i].EndSec = endSec;
                        SortByEnd();
                        return;
                    }
                }
                if (_count >= _casts.Length)
                    return;

                _casts[_count++] = new RingCast
                {
                    CasterId = caster.EntityId,
                    ActionId = cast.ActionId,
                    OriginXZ = origin,
                    InnerRadius = inner,
                    OuterRadius = outer,
                    EndSec = endSec
                };
                SortByEnd();
            }

            public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
                => RemoveByCast(caster.EntityId, cast.ActionId);

            public override void OnCastCancelled(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
                => RemoveByCast(caster.EntityId, cast.ActionId);

            public override void Update(in EncounterWorldView world)
            {
                for (var i = _count - 1; i >= 0; i--)
                {
                    if (world.NowSec > _casts[i].EndSec + 0.5f)
                        RemoveAt(i);
                }
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (_count == 0)
                    return;

                ref readonly var first = ref _casts[0];
                var firstSpec = BuildSpec(in first, world.NowSec, 2.0f);
                sink.SubmitHazard(in firstSpec);

                if (_count > 1)
                {
                    ref readonly var second = ref _casts[1];
                    var secondSpec = BuildSpec(in second, world.NowSec, 1.2f);
                    sink.SubmitFutureHazard(in secondSpec);
                }
            }

            private static HazardSpec BuildSpec(in RingCast c, float nowSec, float weight)
            {
                var startSec = MathF.Max(nowSec, c.EndSec - SnapshotWindowSec);
                var id = c.ActionId ^ unchecked((uint)c.CasterId);
                return c.InnerRadius > 0.05f
                    ? HazardSpec.Donut(c.OriginXZ, c.InnerRadius, c.OuterRadius, startSec, c.EndSec, ownerEntityId: c.CasterId, id: id, dangerWeight: weight, actionId: c.ActionId)
                    : HazardSpec.Circle(c.OriginXZ, c.OuterRadius, startSec, c.EndSec, ownerEntityId: c.CasterId, id: id, dangerWeight: weight, actionId: c.ActionId);
            }

            private void RemoveByCast(ulong casterId, uint actionId)
            {
                if (actionId is not (50131u or 50132u or 50133u or 50134u or 50135u or 50136u))
                    return;
                for (var i = _count - 1; i >= 0; i--)
                {
                    if (_casts[i].CasterId == casterId && _casts[i].ActionId == actionId)
                        RemoveAt(i);
                }
            }

            private void SortByEnd()
            {
                for (var i = 1; i < _count; i++)
                {
                    var key = _casts[i];
                    var j = i - 1;
                    while (j >= 0 && _casts[j].EndSec > key.EndSec)
                    {
                        _casts[j + 1] = _casts[j];
                        j--;
                    }
                    _casts[j + 1] = key;
                }
            }

            private void RemoveAt(int index)
            {
                var remaining = _count - index - 1;
                if (remaining > 0)
                    Array.Copy(_casts, index + 1, _casts, index, remaining);
                _casts[--_count] = default;
            }
        }

        private sealed class DivineArrowLinesComponent(EncounterModule module) : EncounterComponent(module)
        {
            private const uint AidLine1 = 50137u;
            private const uint AidLine2 = 50138u;
            private const float WaveWindowSec = 0.5f;

            private struct LineCast
            {
                public ulong CasterId;
                public uint ActionId;
                public Vector2 OriginXZ;
                public float FacingRad;
                public float EndSec;
            }

            private readonly LineCast[] _casts = new LineCast[16];
            private int _count;

            public override ComponentLifetime Lifetime => ComponentLifetime.ModulePersistent;

            public override void Reset()
            {
                Array.Clear(_casts, 0, _count);
                _count = 0;
            }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(AidLine1);
                sink.RegisterOwnedActionId(AidLine2);
            }

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId != AidLine1 && cast.ActionId != AidLine2)
                    return;

                var origin = CastOrigin(in caster, in cast);
                var endSec = CastEnd(in cast, nowSec, 3.5f);
                for (var i = 0; i < _count; i++)
                {
                    if (_casts[i].CasterId == caster.EntityId && _casts[i].ActionId == cast.ActionId)
                    {
                        _casts[i].OriginXZ = origin;
                        _casts[i].FacingRad = cast.RotationRad;
                        _casts[i].EndSec = endSec;
                        SortByEnd();
                        return;
                    }
                }
                if (_count >= _casts.Length)
                    return;

                _casts[_count++] = new LineCast
                {
                    CasterId = caster.EntityId,
                    ActionId = cast.ActionId,
                    OriginXZ = origin,
                    FacingRad = cast.RotationRad,
                    EndSec = endSec
                };
                SortByEnd();
            }

            public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
                => RemoveByCast(caster.EntityId, cast.ActionId);

            public override void OnCastCancelled(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
                => RemoveByCast(caster.EntityId, cast.ActionId);

            public override void Update(in EncounterWorldView world)
            {
                for (var i = _count - 1; i >= 0; i--)
                {
                    if (world.NowSec > _casts[i].EndSec + 0.5f)
                        RemoveAt(i);
                }
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (_count == 0)
                    return;

                var waveDeadline = _casts[0].EndSec + WaveWindowSec;
                for (var i = 0; i < _count; i++)
                {
                    ref readonly var c = ref _casts[i];
                    var startSec = MathF.Max(world.NowSec, c.EndSec - SnapshotWindowSec);
                    var id = c.ActionId ^ unchecked((uint)c.CasterId);
                    var spec = HazardSpec.Rect(
                        c.OriginXZ, c.FacingRad, 60f, 5f, startSec, c.EndSec,
                        ownerEntityId: c.CasterId, id: id, dangerWeight: c.EndSec <= waveDeadline ? 2.0f : 1.2f, actionId: c.ActionId);
                    if (c.EndSec <= waveDeadline)
                        sink.SubmitHazard(in spec);
                    else
                        sink.SubmitFutureHazard(in spec);
                }
            }

            private void RemoveByCast(ulong casterId, uint actionId)
            {
                if (actionId != AidLine1 && actionId != AidLine2)
                    return;
                for (var i = _count - 1; i >= 0; i--)
                {
                    if (_casts[i].CasterId == casterId && _casts[i].ActionId == actionId)
                        RemoveAt(i);
                }
            }

            private void SortByEnd()
            {
                for (var i = 1; i < _count; i++)
                {
                    var key = _casts[i];
                    var j = i - 1;
                    while (j >= 0 && _casts[j].EndSec > key.EndSec)
                    {
                        _casts[j + 1] = _casts[j];
                        j--;
                    }
                    _casts[j + 1] = key;
                }
            }

            private void RemoveAt(int index)
            {
                var remaining = _count - index - 1;
                if (remaining > 0)
                    Array.Copy(_casts, index + 1, _casts, index, remaining);
                _casts[--_count] = default;
            }
        }

        private sealed class ImpartialRulingComponent(EncounterModule module) : EncounterComponent(module)
        {
            private const uint AidShort = 50146u;
            private const uint AidLong = 50147u;
            private const float HalfAngle = MathF.PI * 0.5f;

            private struct ConeCast
            {
                public ulong CasterId;
                public uint ActionId;
                public Vector2 OriginXZ;
                public float FacingRad;
                public float EndSec;
            }

            private readonly ConeCast[] _casts = new ConeCast[4];
            private int _count;

            public override ComponentLifetime Lifetime => ComponentLifetime.ModulePersistent;

            public override void Reset()
            {
                Array.Clear(_casts, 0, _count);
                _count = 0;
            }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(AidShort);
                sink.RegisterOwnedActionId(AidLong);
            }

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId != AidShort && cast.ActionId != AidLong)
                    return;

                var origin = CastOrigin(in caster, in cast);
                var endSec = CastEnd(in cast, nowSec, cast.ActionId == AidShort ? 7.0f : 10.0f);
                for (var i = 0; i < _count; i++)
                {
                    if (_casts[i].CasterId == caster.EntityId && _casts[i].ActionId == cast.ActionId)
                    {
                        _casts[i].OriginXZ = origin;
                        _casts[i].FacingRad = cast.RotationRad;
                        _casts[i].EndSec = endSec;
                        SortByEnd();
                        return;
                    }
                }
                if (_count >= _casts.Length)
                    return;

                _casts[_count++] = new ConeCast
                {
                    CasterId = caster.EntityId,
                    ActionId = cast.ActionId,
                    OriginXZ = origin,
                    FacingRad = cast.RotationRad,
                    EndSec = endSec
                };
                SortByEnd();
            }

            public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
                => RemoveByCast(caster.EntityId, cast.ActionId);

            public override void OnCastCancelled(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
                => RemoveByCast(caster.EntityId, cast.ActionId);

            public override void Update(in EncounterWorldView world)
            {
                for (var i = _count - 1; i >= 0; i--)
                {
                    if (world.NowSec > _casts[i].EndSec + 0.5f)
                        RemoveAt(i);
                }
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (_count == 0)
                    return;

                ref readonly var first = ref _casts[0];
                var firstStart = MathF.Max(world.NowSec, first.EndSec - SnapshotWindowSec);
                var firstSpec = HazardSpec.Cone(
                    first.OriginXZ, first.FacingRad, 60f, HalfAngle, firstStart, first.EndSec,
                    ownerEntityId: first.CasterId, id: first.ActionId ^ unchecked((uint)first.CasterId), dangerWeight: 2.5f, actionId: first.ActionId);
                sink.SubmitHazard(in firstSpec);

                if (_count > 1)
                {
                    ref readonly var second = ref _casts[1];
                    var secondStart = MathF.Max(world.NowSec, second.EndSec - SnapshotWindowSec);
                    var secondSpec = HazardSpec.Cone(
                        second.OriginXZ, second.FacingRad, 60f, HalfAngle, secondStart, second.EndSec,
                        ownerEntityId: second.CasterId, id: second.ActionId ^ unchecked((uint)second.CasterId), dangerWeight: 1.5f, actionId: second.ActionId);
                    sink.SubmitFutureHazard(in secondSpec);
                }
            }

            private void RemoveByCast(ulong casterId, uint actionId)
            {
                if (actionId != AidShort && actionId != AidLong)
                    return;
                for (var i = _count - 1; i >= 0; i--)
                {
                    if (_casts[i].CasterId == casterId && _casts[i].ActionId == actionId)
                        RemoveAt(i);
                }
            }

            private void SortByEnd()
            {
                for (var i = 1; i < _count; i++)
                {
                    var key = _casts[i];
                    var j = i - 1;
                    while (j >= 0 && _casts[j].EndSec > key.EndSec)
                    {
                        _casts[j + 1] = _casts[j];
                        j--;
                    }
                    _casts[j + 1] = key;
                }
            }

            private void RemoveAt(int index)
            {
                var remaining = _count - index - 1;
                if (remaining > 0)
                    Array.Copy(_casts, index + 1, _casts, index, remaining);
                _casts[--_count] = default;
            }
        }

        private sealed class RadiantSacramentComponent(EncounterModule module) : EncounterComponent(module)
        {
            private const uint AidResolve = 50141u;
            private const byte MinIndex = 0x14;
            private const byte MaxIndex = 0x2C;
            private const float TileHalf = 5f;
            private const float DefaultDurationSec = 8.1f;

            private struct TileEntry
            {
                public byte Index;
                public Vector2 CenterXZ;
                public float EndSec;
            }

            private readonly TileEntry[] _tiles = new TileEntry[25];
            private int _count;

            public override ComponentLifetime Lifetime => ComponentLifetime.ModulePersistent;

            public override void Reset()
            {
                Array.Clear(_tiles, 0, _count);
                _count = 0;
            }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(AidResolve);
            }

            public override void OnMapEffect(in MapEffectEvent mapEffect)
            {
                if (mapEffect.Index < MinIndex || mapEffect.Index > MaxIndex)
                    return;

                if (mapEffect.State == 0x00080004u)
                {
                    RemoveByIndex(mapEffect.Index);
                    return;
                }

                if (mapEffect.State != 0x00020001u)
                    return;

                var ix = mapEffect.Index - MinIndex;
                var row = ix % 5;
                var col = ix / 5;
                var center = new Vector2((10f * col) - 20f, 340f + (10f * row));
                var endSec = mapEffect.ObservedAtSec + DefaultDurationSec;

                for (var i = 0; i < _count; i++)
                {
                    if (_tiles[i].Index == mapEffect.Index)
                    {
                        _tiles[i].CenterXZ = center;
                        _tiles[i].EndSec = endSec;
                        SortByEnd();
                        return;
                    }
                }
                if (_count >= _tiles.Length)
                    return;

                _tiles[_count++] = new TileEntry
                {
                    Index = mapEffect.Index,
                    CenterXZ = center,
                    EndSec = endSec
                };
                SortByEnd();
            }

            public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId != AidResolve || _count == 0)
                    return;

                var pos = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
                var bestIdx = -1;
                var bestDistSq = 4.0f;
                for (var i = 0; i < _count; i++)
                {
                    var dSq = Vector2.DistanceSquared(_tiles[i].CenterXZ, pos);
                    if (dSq < bestDistSq)
                    {
                        bestDistSq = dSq;
                        bestIdx = i;
                    }
                }
                if (bestIdx >= 0)
                    RemoveAt(bestIdx);
            }

            public override void Update(in EncounterWorldView world)
            {
                for (var i = _count - 1; i >= 0; i--)
                {
                    if (world.NowSec > _tiles[i].EndSec + 1.0f)
                        RemoveAt(i);
                }
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (_count == 0)
                    return;

                var waveDeadline = _tiles[0].EndSec + 1.0f;
                var activeEmitted = 0;
                for (var i = 0; i < _count; i++)
                {
                    ref readonly var t = ref _tiles[i];
                    var startSec = MathF.Max(world.NowSec, t.EndSec - SnapshotWindowSec);
                    var id = AidResolve ^ unchecked((uint)t.Index << 8);
                    var isCurrentWave = t.EndSec <= waveDeadline && activeEmitted < 15;
                    var spec = HazardSpec.Rect(
                        t.CenterXZ, 0f, TileHalf, TileHalf, startSec, t.EndSec,
                        backLengthYalms: TileHalf, id: id, dangerWeight: isCurrentWave ? 2.0f : 1.0f, actionId: AidResolve);
                    if (isCurrentWave)
                    {
                        sink.SubmitHazard(in spec);
                        activeEmitted++;
                    }
                    else
                    {
                        sink.SubmitFutureHazard(in spec);
                    }
                }
            }

            private void RemoveByIndex(byte index)
            {
                for (var i = _count - 1; i >= 0; i--)
                {
                    if (_tiles[i].Index == index)
                        RemoveAt(i);
                }
            }

            private void SortByEnd()
            {
                for (var i = 1; i < _count; i++)
                {
                    var key = _tiles[i];
                    var j = i - 1;
                    while (j >= 0 && _tiles[j].EndSec > key.EndSec)
                    {
                        _tiles[j + 1] = _tiles[j];
                        j--;
                    }
                    _tiles[j + 1] = key;
                }
            }

            private void RemoveAt(int index)
            {
                var remaining = _count - index - 1;
                if (remaining > 0)
                    Array.Copy(_tiles, index + 1, _tiles, index, remaining);
                _tiles[--_count] = default;
            }
        }

        private sealed class ElectrifyTetherComponent(EncounterModule module) : EncounterComponent(module)
        {
            private const uint AidElectrify = 50156u;
            private const uint TetherElectrify = 428u;

            private struct Entry
            {
                public ulong SourceId;
                public Vector2 OriginXZ;
                public float EndSec;
            }

            private readonly Entry[] _entries = new Entry[4];
            private int _count;

            public override ComponentLifetime Lifetime => ComponentLifetime.ModulePersistent;

            public override void Reset()
            {
                Array.Clear(_entries, 0, _count);
                _count = 0;
            }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(AidElectrify);
                sink.RegisterOwnedTetherId(TetherElectrify);
            }

            public override void OnTethered(in EncounterActor source, in ActorTetherEvent tether, float nowSec)
            {
                if (tether.TetherId != TetherElectrify)
                    return;

                for (var i = 0; i < _count; i++)
                {
                    if (_entries[i].SourceId == source.EntityId)
                    {
                        _entries[i].OriginXZ = source.PosXZ;
                        _entries[i].EndSec = nowSec + 9.0f;
                        SortByEnd();
                        return;
                    }
                }
                if (_count >= _entries.Length)
                    return;

                _entries[_count++] = new Entry
                {
                    SourceId = source.EntityId,
                    OriginXZ = source.PosXZ,
                    EndSec = nowSec + 9.0f
                };
                SortByEnd();
            }

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId != AidElectrify)
                    return;

                var endSec = CastEnd(in cast, nowSec, 1.0f);
                for (var i = 0; i < _count; i++)
                {
                    if (_entries[i].SourceId == caster.EntityId)
                    {
                        _entries[i].OriginXZ = caster.PosXZ;
                        _entries[i].EndSec = endSec;
                        SortByEnd();
                        return;
                    }
                }
                if (_count < _entries.Length)
                {
                    _entries[_count++] = new Entry
                    {
                        SourceId = caster.EntityId,
                        OriginXZ = caster.PosXZ,
                        EndSec = endSec
                    };
                    SortByEnd();
                }
            }

            public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == AidElectrify)
                    RemoveBySource(caster.EntityId);
            }

            public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == AidElectrify)
                    RemoveBySource(caster.EntityId);
            }

            public override void Update(in EncounterWorldView world)
            {
                for (var i = _count - 1; i >= 0; i--)
                {
                    if (world.NowSec > _entries[i].EndSec + 0.5f)
                    {
                        RemoveAt(i);
                        continue;
                    }
                    if (world.TryFindActor(_entries[i].SourceId, out var src))
                        _entries[i].OriginXZ = src.PosXZ;
                }
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                var limit = Math.Min(2, _count);
                for (var i = 0; i < limit; i++)
                {
                    ref readonly var e = ref _entries[i];
                    var startSec = MathF.Max(world.NowSec, e.EndSec - SnapshotWindowSec);
                    var spec = HazardSpec.Circle(
                        e.OriginXZ, 18f, startSec, e.EndSec,
                        ownerEntityId: e.SourceId, id: AidElectrify ^ unchecked((uint)e.SourceId), dangerWeight: 2.0f, actionId: AidElectrify);
                    sink.SubmitHazard(in spec);
                }
            }

            private void SortByEnd()
            {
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

            private void RemoveBySource(ulong sourceId)
            {
                for (var i = _count - 1; i >= 0; i--)
                {
                    if (_entries[i].SourceId == sourceId)
                        RemoveAt(i);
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

        private sealed class MegaHolyStackComponent(EncounterModule module) : EncounterComponent(module)
        {
            private const uint IconMegaHoly = 590u;
            private const uint AidMegaHolyCast = 50158u;
            private const uint AidMegaHolySpam = 50159u;

            private bool _active;
            private ulong _targetId;
            private Vector2 _targetPosXZ;
            private float _endSec;
            private int _remainingHits;

            public override ComponentLifetime Lifetime => ComponentLifetime.ModulePersistent;

            public override void Reset()
            {
                _active = false;
                _targetId = 0UL;
                _targetPosXZ = Vector2.Zero;
                _endSec = 0f;
                _remainingHits = 0;
            }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedHeadmarkerId(IconMegaHoly);
                sink.RegisterOwnedActionId(AidMegaHolyCast);
                sink.RegisterOwnedActionId(AidMegaHolySpam);
            }

            public override void OnEventIcon(in EncounterActor actor, uint iconId, ulong targetEntityId, float nowSec)
            {
                if (iconId != IconMegaHoly)
                    return;

                _active = true;
                _targetId = targetEntityId != 0UL ? targetEntityId : actor.EntityId;
                _targetPosXZ = actor.PosXZ;
                _endSec = nowSec + 7.0f;
                _remainingHits = 3;
            }

            public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (!_active || (cast.ActionId != AidMegaHolyCast && cast.ActionId != AidMegaHolySpam))
                    return;

                _remainingHits--;
                if (_remainingHits <= 0)
                    Reset();
                else
                    _endSec = nowSec + 2.0f;
            }

            public override void Update(in EncounterWorldView world)
            {
                if (!_active)
                    return;

                if (world.NowSec > _endSec + 1.0f)
                {
                    Reset();
                    return;
                }
                if (_targetId != 0UL && world.TryFindActor(_targetId, out var target))
                    _targetPosXZ = target.PosXZ;
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (!_active || _endSec <= world.NowSec)
                    return;

                sink.SubmitGoal(new GoalHintSpec
                {
                    Kind = GoalHintKind.StackOnAlly,
                    TargetEntityId = _targetId,
                    TargetXZ = _targetPosXZ,
                    RadiusYalms = 6f,
                    IsMandatory = true,
                    IsPartyStack = true,
                    StartSec = world.NowSec,
                    EndSec = _endSec
                });
            }
        }
    }

    // -------------------------------------------------------------------------
    // Boss 3: Shinryu Paradox
    // -------------------------------------------------------------------------

    private sealed class A35ShinryuParadoxModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public A35ShinryuParadoxModule()
            : base(ArenaBoundsSpec.Rect(new Vector2(820f, -820f), 30f, 20f))
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Dawntrail/Alliance/A35ShinryuParadox/A35ShinryuParadox.cs
            b.BaseArena(ArenaBoundsSpec.Rect(new Vector2(820f, -820f), 30f, 20f));
            b.Oid(0x4D92u, 10, isBoss: true);
            b.SimpleAoe(49165u, HazardShape.Rect, 60f, 7.5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(49178u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.SourceActor, isCharge: false);
            b.SimpleAoe(49162u, HazardShape.Cone, 60f, 0.393f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(49160u, HazardShape.Cone, 35f, 0.785f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(49159u, HazardShape.DonutSector, 60f, 20f, 0.785f, AoeOriginSource.CastLocation, isCharge: false);
            b.CombatHint(CombatHintKind.Raidwide, actionId: 49113u, statusId: 0u, severity: 3, hintCode: "raidwide");
            b.CombatHint(CombatHintKind.Raidwide, actionId: 49128u, statusId: 0u, severity: 3, hintCode: "raidwide");
            b.CombatHint(CombatHintKind.Raidwide, actionId: 49133u, statusId: 0u, severity: 3, hintCode: "raidwide");
            b.CombatHint(CombatHintKind.Raidwide, actionId: 49179u, statusId: 0u, severity: 3, hintCode: "raidwide");
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new StackWithIconComponent(this, 305u, 49183u, 6f, durationSec: 6.1f, repeatCount: 3));
            ActivatePersistentComponent(new TowerComponent(this, 49140u, defaultRadiusYalms: 2f, defaultMinSoakers: 1, defaultMaxSoakers: 1, forbiddenStatusId: 2852u));
            ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Circle, 6f, 0f, actionId: 49136u, iconId: 344u, tetherId: 0u, isTankBuster: false));
            ActivatePersistentComponent(new ConcentricAoeComponent(this, [49171u, 49172u, 49173u], [0f, 10f, 20f], [10f, 20f, 30f], intervalSec: 2f));
            ActivatePersistentComponent(new ExaflareComponent(this, 49168u, 49169u, 6f, 8f, 2.1f, totalExplosions: 8));
            ActivatePersistentComponent(new FloorMechanicsComponent(this));
            ActivatePersistentComponent(new VortexGazeAndStayMoveComponent(this));
            ActivatePersistentComponent(new StarflareGroupedComponent(this));
            ActivatePersistentComponent(new SwordscrossGroupedComponent(this));
        }

        private sealed class FloorMechanicsComponent(EncounterModule module) : EncounterComponent(module)
        {
            private const uint AidCosmicBreath = 49107u;
            private const uint AidCosmicTail = 49110u;
            private const uint AidAtomicTail = 49130u;
            private const uint AidTwilightNebula = 49113u;
            private const uint AidTwilightRadiance = 49115u;
            private const uint AidTwilightShadow = 49116u;
            private const uint AidCelestialTrailHpDown = 49142u;
            private const uint SidLight = 5352u;
            private const uint SidDark = 5353u;
            private const float TopFloorThresholdY = -890f;

            private static readonly Vector2 HolePos = new(820f, -826f);

            private bool _isP2;
            private int _wantLayer = -1;
            private bool _twilight;
            private bool _hasLight;
            private bool _hasDark;
            private float _endSec;

            public override ComponentLifetime Lifetime => ComponentLifetime.ModulePersistent;

            public override void Reset()
            {
                _isP2 = false;
                _wantLayer = -1;
                _twilight = false;
                _hasLight = false;
                _hasDark = false;
                _endSec = 0f;
            }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(AidCosmicBreath);
                sink.RegisterOwnedActionId(AidCosmicTail);
                sink.RegisterOwnedActionId(AidAtomicTail);
                sink.RegisterOwnedActionId(AidTwilightNebula);
                sink.RegisterOwnedActionId(AidTwilightRadiance);
                sink.RegisterOwnedActionId(AidTwilightShadow);
                sink.RegisterOwnedActionId(AidCelestialTrailHpDown);
            }

            public override void OnMapEffect(in MapEffectEvent mapEffect)
            {
                if (mapEffect.Index == 0x00 && mapEffect.State == 0x02000100u)
                {
                    _isP2 = true;
                    _wantLayer = -1;
                    _twilight = false;
                }
            }

            public override void OnStatusGain(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
            {
                if (!actor.IsLocalPlayer)
                    return;

                if (status.StatusId == SidLight)
                {
                    _hasLight = true;
                    _hasDark = false;
                }
                else if (status.StatusId == SidDark)
                {
                    _hasDark = true;
                    _hasLight = false;
                }
            }

            public override void OnStatusLose(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
            {
                if (!actor.IsLocalPlayer)
                    return;

                if (status.StatusId == SidLight)
                    _hasLight = false;
                else if (status.StatusId == SidDark)
                    _hasDark = false;
            }

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                switch (cast.ActionId)
                {
                    case AidCosmicBreath:
                        _wantLayer = 0;
                        _twilight = false;
                        _endSec = CastEnd(in cast, nowSec, 7.0f);
                        break;
                    case AidCosmicTail:
                    case AidAtomicTail:
                        _wantLayer = 1;
                        _twilight = false;
                        _endSec = CastEnd(in cast, nowSec, 7.0f);
                        break;
                    case AidTwilightNebula:
                        _twilight = true;
                        _endSec = CastEnd(in cast, nowSec, 6.0f);
                        break;
                }
            }

            public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId is AidCosmicBreath or AidCosmicTail or AidAtomicTail or AidTwilightNebula)
                {
                    _wantLayer = -1;
                    _twilight = false;
                    _endSec = 0f;
                }
            }

            public override void Update(in EncounterWorldView world)
            {
                if ((_wantLayer >= 0 || _twilight) && world.NowSec > _endSec + 1.0f)
                {
                    _wantLayer = -1;
                    _twilight = false;
                    _endSec = 0f;
                }
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (_isP2)
                    return;

                var onTopFloor = world.Player.PositionYalms.Y > TopFloorThresholdY;
                var currentLayer = onTopFloor ? 1 : 0;
                var desiredLayer = _twilight
                    ? (_hasLight ? 1 : (_hasDark ? 0 : -1))
                    : _wantLayer;

                if (desiredLayer >= 0 && currentLayer != desiredLayer)
                {
                    sink.SubmitGoal(new GoalHintSpec
                    {
                        Kind = GoalHintKind.PointAnchor,
                        TargetXZ = HolePos,
                        RadiusYalms = onTopFloor ? 3.5f : 1.2f,
                        IsMandatory = true,
                        StartSec = world.NowSec,
                        EndSec = _endSec > world.NowSec ? _endSec : world.NowSec + 1.0f
                    });
                    return;
                }

                // Prevent accidental floor transitions while already on the desired floor or between casts.
                var holeAvoid = HazardSpec.Circle(
                    HolePos, onTopFloor ? 6.2f : 2.2f,
                    world.NowSec, world.NowSec + 1.0f,
                    id: 0x93501u, dangerWeight: 2.0f, actionId: AidCosmicBreath);
                sink.SubmitHazard(in holeAvoid);
            }
        }

        private sealed class VortexGazeAndStayMoveComponent(EncounterModule module) : EncounterComponent(module)
        {
            private const uint IconNoLook = 680u;
            private const uint IconLook = 681u;
            private const uint IconNoMove = 682u;
            private const uint IconMove = 683u;
            private const uint AidVortexCast = 49121u;
            private const uint AidVortexFail = 49123u;
            private const uint AidBladeCast = 49161u;
            private const uint AidBladeFail = 49163u;

            private static readonly Vector2 DefaultBossPos = new(820f, -845f);

            private struct PendingIcon
            {
                public uint IconId;
                public ulong TargetId;
                public float EventSec;
            }

            private ulong _selfEntityId;
            private uint _sourceActionId;
            private byte _gazeMode; // 0=none, 1=look away, 2=look at
            private float _gazeEndSec;
            private byte _moveMode; // 0=none, 1=stay, 2=move
            private float _moveEndSec;
            private readonly PendingIcon[] _pendingIcons = new PendingIcon[8];
            private int _pendingIconCount;

            public override ComponentLifetime Lifetime => ComponentLifetime.ModulePersistent;

            public override void Reset()
            {
                _selfEntityId = 0UL;
                _sourceActionId = 0u;
                _gazeMode = 0;
                _gazeEndSec = 0f;
                _moveMode = 0;
                _moveEndSec = 0f;
                Array.Clear(_pendingIcons, 0, _pendingIconCount);
                _pendingIconCount = 0;
            }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedHeadmarkerId(IconNoLook);
                sink.RegisterOwnedHeadmarkerId(IconLook);
                sink.RegisterOwnedHeadmarkerId(IconNoMove);
                sink.RegisterOwnedHeadmarkerId(IconMove);
                sink.RegisterOwnedActionId(AidVortexFail);
                sink.RegisterOwnedActionId(AidBladeFail);
            }

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId is AidVortexCast or AidBladeCast)
                    _sourceActionId = cast.ActionId;
            }

            public override void OnEventIcon(in EncounterActor actor, uint iconId, ulong targetEntityId, float nowSec)
            {
                if (iconId is not (IconNoLook or IconLook or IconNoMove or IconMove))
                    return;

                if (actor.IsLocalPlayer)
                {
                    ApplyIcon(iconId, nowSec);
                    return;
                }

                var resolvedId = targetEntityId != 0UL ? targetEntityId : actor.EntityId;
                if (_selfEntityId == 0UL)
                {
                    if (resolvedId != 0UL && _pendingIconCount < _pendingIcons.Length)
                    {
                        _pendingIcons[_pendingIconCount++] = new PendingIcon
                        {
                            IconId = iconId,
                            TargetId = resolvedId,
                            EventSec = nowSec
                        };
                    }
                    return;
                }

                if (resolvedId == _selfEntityId)
                    ApplyIcon(iconId, nowSec);
            }

            private void ApplyIcon(uint iconId, float eventSec)
            {
                switch (iconId)
                {
                    case IconNoLook:
                        _gazeMode = 1;
                        _gazeEndSec = eventSec + 7.1f;
                        break;
                    case IconLook:
                        _gazeMode = 2;
                        _gazeEndSec = eventSec + 7.1f;
                        break;
                    case IconNoMove:
                        _moveMode = 1;
                        _moveEndSec = eventSec + 7.1f;
                        break;
                    case IconMove:
                        _moveMode = 2;
                        _moveEndSec = eventSec + 7.1f;
                        break;
                }
            }

            public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId is AidVortexCast or AidBladeCast)
                    ClearStates();
            }

            public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId is AidVortexCast or AidBladeCast)
                    ClearStates();
            }

            private void ClearStates()
            {
                _sourceActionId = 0u;
                _gazeMode = 0;
                _gazeEndSec = 0f;
                _moveMode = 0;
                _moveEndSec = 0f;
                Array.Clear(_pendingIcons, 0, _pendingIconCount);
                _pendingIconCount = 0;
            }

            public override void Update(in EncounterWorldView world)
            {
                if (world.Player.EntityId != 0UL)
                    _selfEntityId = world.Player.EntityId;

                if (_selfEntityId != 0UL && _pendingIconCount > 0)
                {
                    for (var i = 0; i < _pendingIconCount; i++)
                    {
                        ref readonly var p = ref _pendingIcons[i];
                        if (p.TargetId == _selfEntityId && p.EventSec + 7.1f > world.NowSec)
                            ApplyIcon(p.IconId, p.EventSec);
                    }
                    Array.Clear(_pendingIcons, 0, _pendingIconCount);
                    _pendingIconCount = 0;
                }

                if (_gazeMode != 0 && world.NowSec > _gazeEndSec + 0.5f)
                {
                    _gazeMode = 0;
                    _gazeEndSec = 0f;
                }
                if (_moveMode != 0 && world.NowSec > _moveEndSec + 0.5f)
                {
                    _moveMode = 0;
                    _moveEndSec = 0f;
                }
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                var selfMask = world.PlayerSlot >= 0 ? PartyBitMask.FromSlot(world.PlayerSlot) : PartyBitMask.All8;
                var bossPos = world.HasPrimaryBoss ? world.PrimaryBoss.PosXZ : DefaultBossPos;
                var actionId = _sourceActionId != 0u ? _sourceActionId : AidVortexCast;

                if (_gazeMode != 0 && _gazeEndSec > world.NowSec)
                {
                    sink.SubmitKinematicsOverride(new KinematicsSpec
                    {
                        Kind = KinematicsKind.Gaze,
                        ActionId = actionId,
                        OriginXZ = bossPos,
                        StartSec = world.NowSec,
                        EndSec = _gazeEndSec,
                        ExtraParam = _gazeMode == 2 ? 1 : 0,
                        TargetPartyMask = selfMask
                    });
                }

                if (_moveMode != 0 && _moveEndSec > world.NowSec)
                {
                    sink.SubmitKinematicsOverride(new KinematicsSpec
                    {
                        Kind = _moveMode == 1 ? KinematicsKind.Acceleration : KinematicsKind.Freezing,
                        ActionId = actionId,
                        StartSec = world.NowSec,
                        EndSec = _moveEndSec,
                        TargetPartyMask = selfMask
                    });
                }
            }
        }

        private sealed class StarflareGroupedComponent(EncounterModule module) : EncounterComponent(module)
        {
            private const uint AidP1Fast = 49126u;
            private const uint AidP1Slow = 49127u;
            private const uint AidP2Fast = 49175u;
            private const uint AidP2Slow = 49176u;

            private struct LineCast
            {
                public ulong CasterId;
                public uint ActionId;
                public Vector2 OriginXZ;
                public float FacingRad;
                public float EndSec;
            }

            private readonly LineCast[] _casts = new LineCast[24];
            private int _count;

            public override ComponentLifetime Lifetime => ComponentLifetime.ModulePersistent;

            public override void Reset()
            {
                Array.Clear(_casts, 0, _count);
                _count = 0;
            }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(AidP1Fast);
                sink.RegisterOwnedActionId(AidP1Slow);
                sink.RegisterOwnedActionId(AidP2Fast);
                sink.RegisterOwnedActionId(AidP2Slow);
            }

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId is not (AidP1Fast or AidP1Slow or AidP2Fast or AidP2Slow))
                    return;

                var origin = CastOrigin(in caster, in cast);
                var endSec = CastEnd(in cast, nowSec, cast.ActionId is AidP1Fast or AidP2Fast ? 5.0f : 7.0f);
                for (var i = 0; i < _count; i++)
                {
                    if (_casts[i].CasterId == caster.EntityId && _casts[i].ActionId == cast.ActionId)
                    {
                        _casts[i].OriginXZ = origin;
                        _casts[i].FacingRad = cast.RotationRad;
                        _casts[i].EndSec = endSec;
                        SortByEnd();
                        return;
                    }
                }
                if (_count >= _casts.Length)
                    return;

                _casts[_count++] = new LineCast
                {
                    CasterId = caster.EntityId,
                    ActionId = cast.ActionId,
                    OriginXZ = origin,
                    FacingRad = cast.RotationRad,
                    EndSec = endSec
                };
                SortByEnd();
            }

            public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
                => RemoveByCast(caster.EntityId, cast.ActionId);

            public override void OnCastCancelled(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
                => RemoveByCast(caster.EntityId, cast.ActionId);

            public override void Update(in EncounterWorldView world)
            {
                for (var i = _count - 1; i >= 0; i--)
                {
                    if (world.NowSec > _casts[i].EndSec + 0.5f)
                        RemoveAt(i);
                }
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (_count == 0)
                    return;

                var waveDeadline = _casts[0].EndSec + 0.5f;
                for (var i = 0; i < _count; i++)
                {
                    ref readonly var c = ref _casts[i];
                    var startSec = MathF.Max(world.NowSec, c.EndSec - SnapshotWindowSec);
                    var id = c.ActionId ^ unchecked((uint)c.CasterId);
                    var isCurrent = c.EndSec <= waveDeadline;
                    var spec = HazardSpec.Rect(
                        c.OriginXZ, c.FacingRad, 60f, 5f, startSec, c.EndSec,
                        ownerEntityId: c.CasterId, id: id, dangerWeight: isCurrent ? 2.0f : 1.2f, actionId: c.ActionId);
                    if (isCurrent)
                        sink.SubmitHazard(in spec);
                    else
                        sink.SubmitFutureHazard(in spec);
                }
            }

            private void RemoveByCast(ulong casterId, uint actionId)
            {
                if (actionId is not (AidP1Fast or AidP1Slow or AidP2Fast or AidP2Slow))
                    return;
                for (var i = _count - 1; i >= 0; i--)
                {
                    if (_casts[i].CasterId == casterId && _casts[i].ActionId == actionId)
                        RemoveAt(i);
                }
            }

            private void SortByEnd()
            {
                for (var i = 1; i < _count; i++)
                {
                    var key = _casts[i];
                    var j = i - 1;
                    while (j >= 0 && _casts[j].EndSec > key.EndSec)
                    {
                        _casts[j + 1] = _casts[j];
                        j--;
                    }
                    _casts[j + 1] = key;
                }
            }

            private void RemoveAt(int index)
            {
                var remaining = _count - index - 1;
                if (remaining > 0)
                    Array.Copy(_casts, index + 1, _casts, index, remaining);
                _casts[--_count] = default;
            }
        }

        private sealed class SwordscrossGroupedComponent(EncounterModule module) : EncounterComponent(module)
        {
            private const uint AidRight1 = 49153u;
            private const uint AidLeft1 = 49154u;
            private const uint AidRight2 = 49155u;
            private const uint AidLeft2 = 49156u;

            private struct RectCast
            {
                public ulong CasterId;
                public uint ActionId;
                public Vector2 OriginXZ;
                public float FacingRad;
                public float Length;
                public float HalfWidth;
                public float EndSec;
            }

            private readonly RectCast[] _casts = new RectCast[4];
            private int _count;

            public override ComponentLifetime Lifetime => ComponentLifetime.ModulePersistent;

            public override void Reset()
            {
                Array.Clear(_casts, 0, _count);
                _count = 0;
            }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(AidRight1);
                sink.RegisterOwnedActionId(AidLeft1);
                sink.RegisterOwnedActionId(AidRight2);
                sink.RegisterOwnedActionId(AidLeft2);
            }

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                var (len, hw) = cast.ActionId switch
                {
                    AidRight1 or AidLeft1 => (60f, 15f),
                    AidRight2 or AidLeft2 => (70f, 18f),
                    _ => (0f, 0f)
                };
                if (len <= 0f)
                    return;

                var origin = CastOrigin(in caster, in cast);
                var endSec = CastEnd(in cast, nowSec, 9.0f);
                for (var i = 0; i < _count; i++)
                {
                    if (_casts[i].CasterId == caster.EntityId && _casts[i].ActionId == cast.ActionId)
                    {
                        _casts[i].OriginXZ = origin;
                        _casts[i].FacingRad = cast.RotationRad;
                        _casts[i].EndSec = endSec;
                        SortByEnd();
                        return;
                    }
                }
                if (_count >= _casts.Length)
                    return;

                _casts[_count++] = new RectCast
                {
                    CasterId = caster.EntityId,
                    ActionId = cast.ActionId,
                    OriginXZ = origin,
                    FacingRad = cast.RotationRad,
                    Length = len,
                    HalfWidth = hw,
                    EndSec = endSec
                };
                SortByEnd();
            }

            public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
                => RemoveByCast(caster.EntityId, cast.ActionId);

            public override void OnCastCancelled(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
                => RemoveByCast(caster.EntityId, cast.ActionId);

            public override void Update(in EncounterWorldView world)
            {
                for (var i = _count - 1; i >= 0; i--)
                {
                    if (world.NowSec > _casts[i].EndSec + 0.5f)
                        RemoveAt(i);
                }
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (_count == 0)
                    return;

                ref readonly var first = ref _casts[0];
                var firstStart = MathF.Max(world.NowSec, first.EndSec - SnapshotWindowSec);
                var firstSpec = HazardSpec.Rect(
                    first.OriginXZ, first.FacingRad, first.Length, first.HalfWidth, firstStart, first.EndSec,
                    ownerEntityId: first.CasterId, id: first.ActionId ^ unchecked((uint)first.CasterId), dangerWeight: 2.5f, actionId: first.ActionId);
                sink.SubmitHazard(in firstSpec);

                if (_count > 1)
                {
                    ref readonly var second = ref _casts[1];
                    var secondStart = MathF.Max(world.NowSec, second.EndSec - SnapshotWindowSec);
                    var secondSpec = HazardSpec.Rect(
                        second.OriginXZ, second.FacingRad, second.Length, second.HalfWidth, secondStart, second.EndSec,
                        ownerEntityId: second.CasterId, id: second.ActionId ^ unchecked((uint)second.CasterId), dangerWeight: 1.5f, actionId: second.ActionId);
                    sink.SubmitFutureHazard(in secondSpec);
                }
            }

            private void RemoveByCast(ulong casterId, uint actionId)
            {
                if (actionId is not (AidRight1 or AidLeft1 or AidRight2 or AidLeft2))
                    return;
                for (var i = _count - 1; i >= 0; i--)
                {
                    if (_casts[i].CasterId == casterId && _casts[i].ActionId == actionId)
                        RemoveAt(i);
                }
            }

            private void SortByEnd()
            {
                for (var i = 1; i < _count; i++)
                {
                    var key = _casts[i];
                    var j = i - 1;
                    while (j >= 0 && _casts[j].EndSec > key.EndSec)
                    {
                        _casts[j + 1] = _casts[j];
                        j--;
                    }
                    _casts[j + 1] = key;
                }
            }

            private void RemoveAt(int index)
            {
                var remaining = _count - index - 1;
                if (remaining > 0)
                    Array.Copy(_casts, index + 1, _casts, index, remaining);
                _casts[--_count] = default;
            }
        }
    }

    // -------------------------------------------------------------------------
    // Boss 1: Shantotto the Demon
    // -------------------------------------------------------------------------

    private sealed class A30ShantotoModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public A30ShantotoModule()
            : base(ArenaBoundsSpec.Rect(new Vector2(0f, -720f), 24f, 30f, 0f))
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Dawntrail/Alliance/A30Shantoto/A30Shantoto.cs
            b.BaseArena(ArenaBoundsSpec.Rect(new Vector2(0f, -720f), 24f, 30f, 0f));
            b.Oid(0x4D9Fu, 10, isBoss: true);
            b.SimpleAoe(50190u, HazardShape.Rect, 25f, 3f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(50188u, HazardShape.Circle, 8f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(50189u, HazardShape.Circle, 12f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(50191u, HazardShape.Rect, 35f, 5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(50186u, HazardShape.Circle, 13f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(50184u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(50203u, HazardShape.Circle, 10f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(50196u, HazardShape.Rect, 30f, 6f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(50194u, HazardShape.Rect, 21f, 6.5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(50208u, HazardShape.Rect, 80f, 6f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.CombatHint(CombatHintKind.Raidwide, actionId: 50187u, statusId: 0u, severity: 3, hintCode: "raidwide");
            b.CombatHint(CombatHintKind.Raidwide, actionId: 50193u, statusId: 0u, severity: 3, hintCode: "raidwide");
            b.CombatHint(CombatHintKind.Raidwide, actionId: 50215u, statusId: 0u, severity: 3, hintCode: "raidwide");
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new SuperiorStoneIIArenaComponent(this));
            ActivatePersistentComponent(new DiagrammaticDoorwayComponent(this));
            ActivatePersistentComponent(new AeroDynamicsComponent(this));
            ActivatePersistentComponent(new StackWithCastComponent(this, 50185u, 6f, isDonutStack: false, donutInnerRadiusYalms: 0f));
            ActivatePersistentComponent(new StackWithCastComponent(this, 50211u, 6f, repeatActionId: 50212u, repeatCount: 3));
            ActivatePersistentComponent(new SpreadFromCastComponent(this, 50204u, 5f));
            ActivatePersistentComponent(new SharedTankbusterComponent(this, 5f, actionId: 50214u, iconId: 0u));
        }

        private sealed class SuperiorStoneIIArenaComponent : EncounterComponent
        {
            private const ushort ModIdCutoffs = 10;
            private const short ModPrioCutoffs = 20;
            private const uint AidSuperiorStoneIITelegraph = 50194u;
            private const uint AidSuperiorStoneII = 50193u;
            private const uint AidGroundbreakingQuake1 = 50196u;
            private static readonly Vector2[] BaseRect =
            [
                new Vector2(-24f, -750f),
                new Vector2(24f, -750f),
                new Vector2(24f, -690f),
                new Vector2(-24f, -690f)
            ];
            private struct CutoffEntry
            {
                public ulong CasterId;
                public Vector2[] Polygon;
            }

            private readonly List<CutoffEntry> _cutoffs = new(8);
            private readonly List<Vector2[]> _cutoffPolygons = new(8);
            private bool _arenaActive;

            public SuperiorStoneIIArenaComponent(EncounterModule module) : base(module) { }

            public override ComponentLifetime Lifetime => ComponentLifetime.ModulePersistent;

            public override void Reset()
            {
                _arenaActive = false;
                _cutoffs.Clear();
                _cutoffPolygons.Clear();
                Module.ClearArenaModifier(ModIdCutoffs);
            }

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId != AidSuperiorStoneIITelegraph)
                    return;
                var dir = MechanicsMath.DirectionFromFacing(cast.RotationRad);
                var center = caster.PosXZ + (dir * 10.5f);
                var right = new Vector2(-dir.Y, dir.X) * 6.1f;
                var fwd = dir * 10.5f;
                Vector2[] poly = [center - right - fwd, center + right - fwd, center + right + fwd, center - right + fwd];
                if (caster.EntityId != 0UL)
                {
                    for (var i = 0; i < _cutoffs.Count; i++)
                    {
                        if (_cutoffs[i].CasterId == caster.EntityId)
                        {
                            _cutoffs[i] = new CutoffEntry { CasterId = caster.EntityId, Polygon = poly };
                            return;
                        }
                    }
                }
                _cutoffs.Add(new CutoffEntry { CasterId = caster.EntityId, Polygon = poly });
            }

            public override void OnCastCancelled(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId != AidSuperiorStoneIITelegraph || caster.EntityId == 0UL)
                    return;
                var removed = false;
                for (var i = _cutoffs.Count - 1; i >= 0; i--)
                {
                    if (_cutoffs[i].CasterId == caster.EntityId)
                    {
                        _cutoffs.RemoveAt(i);
                        removed = true;
                    }
                }
                if (removed && _arenaActive)
                {
                    if (_cutoffs.Count > 0)
                    {
                        ApplyArenaModifier();
                    }
                    else
                    {
                        _arenaActive = false;
                        _cutoffPolygons.Clear();
                        Module.ClearArenaModifier(ModIdCutoffs);
                    }
                }
            }

            public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == AidSuperiorStoneII && _cutoffs.Count > 0)
                {
                    _arenaActive = true;
                    ApplyArenaModifier();
                }
                else if (cast.ActionId == AidGroundbreakingQuake1)
                {
                    _arenaActive = false;
                    _cutoffs.Clear();
                    _cutoffPolygons.Clear();
                    Module.ClearArenaModifier(ModIdCutoffs);
                }
            }

            public override void Update(in EncounterWorldView world)
            {
                if (_arenaActive && (!world.HasPrimaryBoss || world.PrimaryBoss.IsDead || !world.Player.InCombat))
                {
                    _arenaActive = false;
                    _cutoffs.Clear();
                    _cutoffPolygons.Clear();
                    Module.ClearArenaModifier(ModIdCutoffs);
                }
            }

            private void ApplyArenaModifier()
            {
                _cutoffPolygons.Clear();
                for (var i = 0; i < _cutoffs.Count; i++)
                    _cutoffPolygons.Add(_cutoffs[i].Polygon);
                var bounds = ArenaBoundsSpec.FromComplexPolygon(ComplexPolygonArena.Create([BaseRect], _cutoffPolygons));
                Module.SetArenaModifier(ModIdCutoffs, ModPrioCutoffs, ArenaModifierOp.ReplaceOuter, in bounds);
            }
        }

        private sealed class DiagrammaticDoorwayComponent(EncounterModule module) : EncounterComponent(module)
        {
            private const uint AidFirst = 50201u;
            private const uint AidRest = 50202u;
            private const uint TetherPurple = 384u;
            private const uint TetherPurpleCircle = 383u;
            private const float InnerRadius = 6f;
            private const float OuterRadius = 70f;
            private const float FirstDelaySec = 10.1f;
            private const float StepDelaySec = 3.1f;

            private struct StepEntry
            {
                public ulong TargetActorId;
                public Vector2 OriginXZ;
                public bool HasOrigin;
                public float EndSec;
                public uint ActionId;
                public uint HazardId;
            }

            private readonly StepEntry[] _queue = new StepEntry[16];
            private int _count;
            private float _lastPopSec = -100f;
            private uint _nextSeq;

            public override ComponentLifetime Lifetime => ComponentLifetime.ModulePersistent;

            public override void Reset()
            {
                Array.Clear(_queue, 0, _count);
                _count = 0;
                _lastPopSec = -100f;
                _nextSeq = 0u;
            }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(AidFirst);
                sink.RegisterOwnedActionId(AidRest);
                sink.RegisterOwnedTetherId(TetherPurple);
                sink.RegisterOwnedTetherId(TetherPurpleCircle);
            }

            public override void OnTethered(in EncounterActor source, in ActorTetherEvent tether, float nowSec)
            {
                if (tether.TetherId == TetherPurple)
                {
                    if (_count == 0)
                        Enqueue(source.EntityId, source.PosXZ, hasOrigin: true, nowSec + FirstDelaySec, AidFirst);

                    if (_count > 0)
                        Enqueue(tether.TargetEntityId, Vector2.Zero, hasOrigin: false, _queue[_count - 1].EndSec + StepDelaySec, AidRest);
                }
                else if (tether.TetherId == TetherPurpleCircle && _count > 0)
                {
                    Enqueue(tether.TargetEntityId, Vector2.Zero, hasOrigin: false, _queue[_count - 1].EndSec + StepDelaySec, AidRest);
                }
            }

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId != AidFirst && cast.ActionId != AidRest)
                    return;

                var origin = CastOrigin(in caster, in cast);
                var endSec = CastEnd(in cast, nowSec, cast.ActionId == AidFirst ? 7.0f : 1.0f);
                if (_count == 0)
                {
                    Enqueue(caster.EntityId, origin, hasOrigin: true, endSec, cast.ActionId);
                    return;
                }

                var idx = -1;
                if (caster.EntityId != 0UL)
                {
                    for (var i = 0; i < _count; i++)
                    {
                        if (_queue[i].TargetActorId == caster.EntityId)
                        {
                            idx = i;
                            break;
                        }
                    }
                }
                if (idx < 0 && cast.ActionId == AidFirst)
                {
                    for (var i = 0; i < _count; i++)
                    {
                        if (_queue[i].ActionId == AidFirst)
                        {
                            idx = i;
                            break;
                        }
                    }
                }
                if (idx < 0)
                {
                    Enqueue(caster.EntityId, origin, hasOrigin: true, endSec, cast.ActionId);
                    return;
                }

                _queue[idx].OriginXZ = origin;
                _queue[idx].HasOrigin = true;
                _queue[idx].EndSec = endSec;
                _queue[idx].ActionId = cast.ActionId;
            }

            public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == AidFirst || cast.ActionId == AidRest)
                    PopFront(nowSec);
            }

            public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == AidFirst || cast.ActionId == AidRest)
                    PopFront(nowSec);
            }

            public override void Update(in EncounterWorldView world)
            {
                for (var i = 0; i < _count; i++)
                {
                    if (!_queue[i].HasOrigin && _queue[i].TargetActorId != 0UL && world.TryFindActor(_queue[i].TargetActorId, out var actor))
                    {
                        _queue[i].OriginXZ = actor.PosXZ;
                        _queue[i].HasOrigin = true;
                    }
                }

                while (_count > 0 && world.NowSec > _queue[0].EndSec + 1.5f)
                    RemoveAt(0);
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (_count == 0 || !_queue[0].HasOrigin)
                    return;

                ref readonly var first = ref _queue[0];
                var firstStart = MathF.Max(world.NowSec, first.EndSec - SnapshotWindowSec);
                var firstSpec = HazardSpec.Donut(
                    first.OriginXZ, InnerRadius, OuterRadius, firstStart, first.EndSec,
                    id: first.HazardId, dangerWeight: 2.5f, actionId: first.ActionId);
                sink.SubmitHazard(in firstSpec);

                if (_count > 1 && _queue[1].HasOrigin)
                {
                    ref readonly var second = ref _queue[1];
                    var secondStart = MathF.Max(world.NowSec, second.EndSec - SnapshotWindowSec);
                    var secondSpec = HazardSpec.Donut(
                        second.OriginXZ, InnerRadius, OuterRadius, secondStart, second.EndSec,
                        id: second.HazardId, dangerWeight: 1.5f, actionId: second.ActionId);
                    sink.SubmitFutureHazard(in secondSpec);
                }
            }

            private void Enqueue(ulong targetId, Vector2 origin, bool hasOrigin, float endSec, uint actionId)
            {
                if (_count >= _queue.Length)
                    return;
                _queue[_count++] = new StepEntry
                {
                    TargetActorId = targetId,
                    OriginXZ = origin,
                    HasOrigin = hasOrigin,
                    EndSec = endSec,
                    ActionId = actionId,
                    HazardId = HazardSpec.InstanceId(actionId, ++_nextSeq)
                };
            }

            private void PopFront(float nowSec)
            {
                if (_count == 0 || nowSec - _lastPopSec < 0.4f)
                    return;
                _lastPopSec = nowSec;
                RemoveAt(0);
            }

            private void RemoveAt(int index)
            {
                var remaining = _count - index - 1;
                if (remaining > 0)
                    Array.Copy(_queue, index + 1, _queue, index, remaining);
                _queue[--_count] = default;
            }
        }

        private sealed class AeroDynamicsComponent(EncounterModule module) : EncounterComponent(module)
        {
            private const uint AidSuperiorStoneIITelegraph = 50194u;
            private const uint AidGroundbreakingQuake = 50195u;
            private const uint AidGroundbreakingQuake1 = 50196u;
            private const uint AidAeroDynamics = 50198u;
            private const uint AidAeroDynamicsResolve = 50199u;
            private const uint SidEasterlyWinds = 5398u;
            private const uint SidWesterlyWinds = 5399u;

            private SafeWallSegmentBuffer8 _walls;
            private byte _wallCount;
            private bool _hasWind;
            private float _windDirRad;
            private float _windEndSec;

            public override ComponentLifetime Lifetime => ComponentLifetime.ModulePersistent;

            public override void Reset()
            {
                _walls = default;
                _wallCount = 0;
                _hasWind = false;
                _windDirRad = 0f;
                _windEndSec = 0f;
            }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(AidAeroDynamics);
                sink.RegisterOwnedActionId(AidAeroDynamicsResolve);
            }

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == AidSuperiorStoneIITelegraph)
                {
                    var dir = MechanicsMath.DirectionFromFacing(cast.RotationRad);
                    var right = new Vector2(-dir.Y, dir.X);
                    var leftStart = caster.PosXZ + dir - (right * 6.5f);
                    var leftEnd = leftStart + (dir * 24f);
                    var rightStart = caster.PosXZ + dir + (right * 6.5f);
                    var rightEnd = rightStart + (dir * 24f);

                    if (_wallCount < 8)
                        _walls[_wallCount++] = new SafeWallSegment(leftStart, leftEnd);
                    if (_wallCount < 8)
                        _walls[_wallCount++] = new SafeWallSegment(rightStart, rightEnd);
                }
                else if (cast.ActionId == AidGroundbreakingQuake)
                {
                    _walls = default;
                    _wallCount = 0;
                }
            }

            public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == AidGroundbreakingQuake1)
                {
                    _walls = default;
                    _wallCount = 0;
                }
            }

            public override void OnStatusGain(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
            {
                if (!actor.IsLocalPlayer)
                    return;

                if (status.StatusId == SidEasterlyWinds)
                {
                    // Easterly winds blow westward (-X).
                    _hasWind = true;
                    _windDirRad = -MathF.PI * 0.5f;
                    _windEndSec = nowSec + (status.RemainingSec > 0.5f ? status.RemainingSec : 8f);
                }
                else if (status.StatusId == SidWesterlyWinds)
                {
                    // Westerly winds blow eastward (+X).
                    _hasWind = true;
                    _windDirRad = MathF.PI * 0.5f;
                    _windEndSec = nowSec + (status.RemainingSec > 0.5f ? status.RemainingSec : 8f);
                }
            }

            public override void OnStatusLose(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
            {
                if (actor.IsLocalPlayer && status.StatusId is SidEasterlyWinds or SidWesterlyWinds)
                {
                    _hasWind = false;
                    _windEndSec = 0f;
                }
            }

            public override void Update(in EncounterWorldView world)
            {
                if (_hasWind && world.NowSec > _windEndSec + 0.5f)
                {
                    _hasWind = false;
                    _windEndSec = 0f;
                }
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (!_hasWind || _windEndSec <= world.NowSec)
                    return;

                var selfMask = world.PlayerSlot >= 0 ? PartyBitMask.FromSlot(world.PlayerSlot) : PartyBitMask.All8;
                sink.SubmitKinematicsOverride(new KinematicsSpec
                {
                    Kind = KinematicsKind.Knockback,
                    ActionId = AidAeroDynamicsResolve,
                    OriginXZ = world.Player.PosXZ,
                    DirectionRad = _windDirRad,
                    DistanceYalms = 40f,
                    StartSec = world.NowSec,
                    EndSec = _windEndSec,
                    IsRadial = false,
                    ImmuneCanNegate = true,
                    StopAtWall = false,
                    SafeWalls = _walls,
                    SafeWallCount = _wallCount,
                    TargetPartyMask = selfMask
                });
            }
        }
    }

    // -------------------------------------------------------------------------
    // Trash Boss: Promathia
    // -------------------------------------------------------------------------

    private sealed class A34PromathiaModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        private PromathiaArenaChangesComponent? _arenaChanges;

        public A34PromathiaModule()
            : base(ArenaBoundsSpec.Circle(new Vector2(-820f, -820f), 25f))
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Dawntrail/Alliance/A34Promathia/A34Promathia.cs
            b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(-820f, -820f), 25f));
            b.Oid(0x4DEEu, 10, isBoss: true);
            b.SimpleAoe(50353u, HazardShape.Rect, 16f, 3f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(50354u, HazardShape.Rect, 16f, 3f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(50565u, HazardShape.Circle, 8f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(50332u, HazardShape.Rect, 50f, 2.5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(50329u, HazardShape.Rect, 50f, 25f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(50328u, HazardShape.Cone, 40f, 0.201f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(50355u, HazardShape.Rect, 7f, 3.5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(50351u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(50331u, HazardShape.Rect, 50f, 25f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(50320u, HazardShape.Circle, 16f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.CombatHint(CombatHintKind.Raidwide, actionId: 50343u, statusId: 0u, severity: 3, hintCode: "raidwide");
            b.CombatHint(CombatHintKind.Raidwide, actionId: 50344u, statusId: 0u, severity: 3, hintCode: "raidwide");
            b.CombatHint(CombatHintKind.Raidwide, actionId: 50347u, statusId: 0u, severity: 3, hintCode: "raidwide");
            b.CombatHint(CombatHintKind.Raidwide, actionId: 50694u, statusId: 0u, severity: 3, hintCode: "raidwide");
            b.CombatHint(CombatHintKind.Raidwide, actionId: 50317u, statusId: 0u, severity: 3, hintCode: "raidwide");
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            _arenaChanges = new PromathiaArenaChangesComponent(this);
            ActivatePersistentComponent(_arenaChanges);
            ActivatePersistentComponent(new EmptySeedComponent(this, _arenaChanges));
            ActivatePersistentComponent(new WheelAndBastionComponent(this));
            ActivatePersistentComponent(new DeadlyRebirthKbComponent(this));
            ActivatePersistentComponent(new SpreadFromIconComponent(this, 466u, 6f, durationSec: 5f, clearActionId: 50341u));
            ActivatePersistentComponent(new SpreadFromCastComponent(this, 50340u, 6f));
            ActivatePersistentComponent(new TowerComponent(this, 50335u, defaultRadiusYalms: 4f, defaultMinSoakers: 1, defaultMaxSoakers: 8));
            ActivatePersistentComponent(new AddsPriorityComponent(this, [0x4DF0u], priority: 10));
            ActivatePersistentComponent(new SpreadFromIconComponent(this, 344u, 6f, durationSec: 4f, clearActionId: 50338u));
        }

        private sealed class PromathiaArenaChangesComponent(EncounterModule module) : EncounterComponent(module)
        {
            private const ushort ModIdArena = 3401;
            private const short ModPrioArena = 20;
            private const uint AidFalseGenesis = 50343u;
            private const uint AidFalseGenesisResolve = 50344u;
            private const float PlatformHalfSize = 6.5f;
            private const float SafeInnerHalfSize = 5.5f;

            private static readonly Vector2[] PlatformCenters =
            [
                new(-820f, -807f),
                new(-808.724f, -826.5f),
                new(-831.258f, -826.5f)
            ];

            private static readonly float[] PlatformRotations =
            [
                0f,
                120f * DegToRad,
                -120f * DegToRad
            ];

            private static readonly ArenaBoundsSpec ThreePlatformsSpec =
                ArenaBoundsSpec.FromComplexPolygon(BuildThreePlatformsPolygon());

            private bool _prepActive;
            private float _prepEndSec;
            private bool _threePlatformsActive;

            public override ComponentLifetime Lifetime => ComponentLifetime.ModulePersistent;

            public bool IsThreePlatformsActive => _threePlatformsActive;

            public static Vector2 FindNearestPlatformCenter(Vector2 posXZ)
            {
                var best = PlatformCenters[0];
                var bestDistSq = Vector2.DistanceSquared(posXZ, best);
                for (var i = 1; i < PlatformCenters.Length; i++)
                {
                    var dSq = Vector2.DistanceSquared(posXZ, PlatformCenters[i]);
                    if (dSq < bestDistSq)
                    {
                        bestDistSq = dSq;
                        best = PlatformCenters[i];
                    }
                }
                return best;
            }

            public static bool IsInsideSafePlatformInner(Vector2 posXZ)
            {
                for (var i = 0; i < PlatformCenters.Length; i++)
                {
                    var rel = posXZ - PlatformCenters[i];
                    var (sin, cos) = MathF.SinCos(PlatformRotations[i]);
                    var localX = (rel.X * cos) - (rel.Y * sin);
                    var localZ = (rel.X * sin) + (rel.Y * cos);
                    if (MathF.Abs(localX) <= SafeInnerHalfSize && MathF.Abs(localZ) <= SafeInnerHalfSize)
                        return true;
                }
                return false;
            }

            private static ComplexPolygonArena BuildThreePlatformsPolygon()
            {
                var parts = new Vector2[PlatformCenters.Length][];
                for (var i = 0; i < PlatformCenters.Length; i++)
                {
                    var c = PlatformCenters[i];
                    var (sin, cos) = MathF.SinCos(PlatformRotations[i]);
                    var dir = new Vector2(sin, cos) * PlatformHalfSize;
                    var right = new Vector2(-cos, sin) * PlatformHalfSize;
                    parts[i] =
                    [
                        c - right - dir,
                        c + right - dir,
                        c + right + dir,
                        c - right + dir
                    ];
                }
                return ComplexPolygonArena.Create(parts);
            }

            public override void Reset()
            {
                _prepActive = false;
                _prepEndSec = 0f;
                _threePlatformsActive = false;
                Module.ClearArenaModifier(ModIdArena);
            }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(AidFalseGenesis);
                sink.RegisterOwnedActionId(AidFalseGenesisResolve);
            }

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == AidFalseGenesis)
                {
                    _prepActive = true;
                    _prepEndSec = CastEnd(in cast, nowSec, 9.5f);
                }
            }

            public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == AidFalseGenesis)
                    ActivateThreePlatforms();
            }

            public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == AidFalseGenesis || cast.ActionId == AidFalseGenesisResolve)
                    ActivateThreePlatforms();
            }

            public override void OnMapEffect(in MapEffectEvent mapEffect)
            {
                if (mapEffect.Index != 0x0C)
                    return;

                if (mapEffect.State == 0x00020001u)
                    ActivateThreePlatforms();
                else if (mapEffect.State == 0x00080004u)
                {
                    _prepActive = false;
                    _threePlatformsActive = false;
                    Module.ClearArenaModifier(ModIdArena);
                }
            }

            public override void Update(in EncounterWorldView world)
            {
                if (_prepActive && world.NowSec > _prepEndSec + 1.5f)
                    _prepActive = false;
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (!_prepActive || _threePlatformsActive || IsInsideSafePlatformInner(world.Player.PosXZ))
                    return;

                var target = FindNearestPlatformCenter(world.Player.PosXZ);
                sink.SubmitGoal(new GoalHintSpec
                {
                    Kind = GoalHintKind.PointAnchor,
                    TargetXZ = target,
                    RadiusYalms = 4.5f,
                    IsMandatory = true,
                    StartSec = world.NowSec,
                    EndSec = _prepEndSec > world.NowSec ? _prepEndSec : world.NowSec + 1.0f
                });
            }

            private void ActivateThreePlatforms()
            {
                _prepActive = false;
                if (_threePlatformsActive)
                    return;
                _threePlatformsActive = true;
                Module.SetArenaModifier(ModIdArena, ModPrioArena, ArenaModifierOp.ReplaceOuter, in ThreePlatformsSpec);
            }
        }

        private sealed class EmptySeedComponent(EncounterModule module, PromathiaArenaChangesComponent? arenaChanges) : EncounterComponent(module)
        {
            private const uint AidEmptySeed = 50349u;
            private const int MaxSeeds = 4;
            private static readonly Vector2 ArenaCenter = new(-820f, -820f);

            private struct SeedEntry
            {
                public ulong CasterId;
                public Vector2 OriginXZ;
                public float EndSec;
                public float PlatformRotRad;
                public SafeWallSegmentBuffer8 Walls;
                public byte WallCount;
            }

            private readonly SeedEntry[] _seeds = new SeedEntry[MaxSeeds];
            private int _seedCount;

            public override ComponentLifetime Lifetime => ComponentLifetime.ModulePersistent;

            public override void Reset()
            {
                Array.Clear(_seeds, 0, _seedCount);
                _seedCount = 0;
            }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(AidEmptySeed);
            }

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId != AidEmptySeed)
                    return;

                var originXZ = CastOrigin(in caster, in cast);
                var platformRotRad = ResolvePlatformOrientation(originXZ);
                SafeWallSegmentBuffer8 walls = default;
                byte wallCount = 0;

                if (arenaChanges is { IsThreePlatformsActive: true })
                {
                    var firstCornerDir = platformRotRad + (45f * DegToRad);
                    const float sideLen = 3.5f;
                    for (var i = 0; i < 4; i++)
                    {
                        var angle = firstCornerDir + (i * 90f * DegToRad);
                        var corner = originXZ + (MechanicsMath.DirectionFromFacing(angle) * 8.9f);
                        var end1 = corner + (MechanicsMath.DirectionFromFacing(angle + (225f * DegToRad)) * sideLen);
                        var end2 = corner + (MechanicsMath.DirectionFromFacing(angle - (225f * DegToRad)) * sideLen);
                        if (wallCount < 8)
                            walls[wallCount++] = new SafeWallSegment(corner, end1);
                        if (wallCount < 8)
                            walls[wallCount++] = new SafeWallSegment(corner, end2);
                    }
                }

                var entry = new SeedEntry
                {
                    CasterId = caster.EntityId,
                    OriginXZ = originXZ,
                    EndSec = CastEnd(in cast, nowSec, 5.0f),
                    PlatformRotRad = platformRotRad,
                    Walls = walls,
                    WallCount = wallCount
                };

                if (caster.EntityId != 0UL)
                {
                    for (var i = 0; i < _seedCount; i++)
                    {
                        if (_seeds[i].CasterId == caster.EntityId)
                        {
                            _seeds[i] = entry;
                            return;
                        }
                    }
                }
                if (_seedCount < MaxSeeds)
                    _seeds[_seedCount++] = entry;
            }

            public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == AidEmptySeed)
                    RemoveByCaster(caster.EntityId);
            }

            public override void OnCastCancelled(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == AidEmptySeed)
                    RemoveByCaster(caster.EntityId);
            }

            public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == AidEmptySeed)
                    RemoveByCaster(caster.EntityId);
            }

            public override void Update(in EncounterWorldView world)
            {
                for (var i = _seedCount - 1; i >= 0; i--)
                {
                    if (world.NowSec > _seeds[i].EndSec + 0.5f)
                        RemoveAt(i);
                }
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                var bestIdx = -1;
                var bestDistSq = float.MaxValue;
                for (var i = 0; i < _seedCount; i++)
                {
                    if (_seeds[i].EndSec <= world.NowSec)
                        continue;
                    var distSq = Vector2.DistanceSquared(world.Player.PosXZ, _seeds[i].OriginXZ);
                    if (distSq < bestDistSq)
                    {
                        bestDistSq = distSq;
                        bestIdx = i;
                    }
                }
                if (bestIdx < 0)
                    return;

                ref readonly var seed = ref _seeds[bestIdx];
                sink.SubmitKinematicsOverride(new KinematicsSpec
                {
                    Kind = KinematicsKind.Knockback,
                    ActionId = AidEmptySeed,
                    OriginXZ = seed.OriginXZ,
                    DistanceYalms = 10f,
                    StartSec = world.NowSec,
                    EndSec = seed.EndSec,
                    IsRadial = true,
                    ImmuneCanNegate = true,
                    ScopeShape = HazardSpec.Circle(seed.OriginXZ, 10f, world.NowSec, seed.EndSec, id: AidEmptySeed, actionId: AidEmptySeed),
                    SafeWalls = seed.Walls,
                    SafeWallCount = seed.WallCount,
                    TargetPartyMask = PartyBitMask.All8
                });

                if (arenaChanges is { IsThreePlatformsActive: true } && Vector2.Distance(world.Player.PosXZ, seed.OriginXZ) < 9.5f)
                {
                    var cornerDir = MechanicsMath.DirectionFromFacing(seed.PlatformRotRad + (45f * DegToRad));
                    sink.SubmitGoal(new GoalHintSpec
                    {
                        Kind = GoalHintKind.PointAnchor,
                        TargetXZ = seed.OriginXZ + (cornerDir * 4.0f),
                        RadiusYalms = 1.2f,
                        IsMandatory = true,
                        KnockbackDependent = true,
                        StartSec = world.NowSec,
                        EndSec = seed.EndSec
                    });
                }
            }

            private void RemoveByCaster(ulong casterId)
            {
                for (var i = _seedCount - 1; i >= 0; i--)
                {
                    if (_seeds[i].CasterId == casterId)
                        RemoveAt(i);
                }
            }

            private void RemoveAt(int index)
            {
                var remaining = _seedCount - index - 1;
                if (remaining > 0)
                    Array.Copy(_seeds, index + 1, _seeds, index, remaining);
                _seeds[--_seedCount] = default;
            }

            private static float ResolvePlatformOrientation(Vector2 posXZ)
                => posXZ.Y > ArenaCenter.Y ? 0f : (posXZ.X < ArenaCenter.X ? -120f * DegToRad : 120f * DegToRad);
        }

        private sealed class WheelAndBastionComponent(EncounterModule module) : EncounterComponent(module)
        {
            private const uint IconWheel = 687u;
            private const uint IconBastion = 688u;
            private const uint AidExplosion = 50320u;
            private const uint AidWheelCast = 50321u;
            private const uint AidBastionCast = 50322u;
            private const uint AidWheelFire = 50323u;
            private const uint AidBastionFire = 50324u;
            private const int MaxPendingExplosions = 8;

            private struct ExplosionEntry
            {
                public ulong CasterId;
                public float EndSec;
            }

            private bool _wheelActive;
            private float _wheelEndSec;
            private bool _bastionActive;
            private float _bastionEndSec;
            private readonly ExplosionEntry[] _pendingExplosions = new ExplosionEntry[MaxPendingExplosions];
            private int _pendingExplosionCount;

            public override ComponentLifetime Lifetime => ComponentLifetime.ModulePersistent;

            public override void Reset()
            {
                _wheelActive = false;
                _wheelEndSec = 0f;
                _bastionActive = false;
                _bastionEndSec = 0f;
                Array.Clear(_pendingExplosions, 0, _pendingExplosionCount);
                _pendingExplosionCount = 0;
            }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedHeadmarkerId(IconWheel);
                sink.RegisterOwnedHeadmarkerId(IconBastion);
                sink.RegisterOwnedActionId(AidWheelCast);
                sink.RegisterOwnedActionId(AidBastionCast);
                sink.RegisterOwnedActionId(AidWheelFire);
                sink.RegisterOwnedActionId(AidBastionFire);
            }

            public override void OnEventIcon(in EncounterActor actor, uint iconId, ulong targetEntityId, float nowSec)
            {
                if (iconId == IconWheel)
                {
                    _wheelActive = true;
                    _wheelEndSec = nowSec + 9.9f;
                }
                else if (iconId == IconBastion)
                {
                    _bastionActive = true;
                    _bastionEndSec = nowSec + 9.9f;
                }
            }

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == AidExplosion)
                {
                    UpsertExplosion(caster.EntityId, CastEnd(in cast, nowSec, 5.0f));
                }
                else if (cast.ActionId == AidWheelCast && !_wheelActive)
                {
                    _wheelActive = true;
                    _wheelEndSec = nowSec + 12.6f;
                }
                else if (cast.ActionId == AidBastionCast && !_bastionActive)
                {
                    _bastionActive = true;
                    _bastionEndSec = nowSec + 12.6f;
                }
            }

            public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == AidExplosion)
                    RemoveExplosion(caster.EntityId);
            }

            public override void OnCastCancelled(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == AidExplosion)
                    RemoveExplosion(caster.EntityId);
            }

            public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == AidWheelFire)
                    _wheelActive = false;
                else if (cast.ActionId == AidBastionFire)
                    _bastionActive = false;
            }

            public override void Update(in EncounterWorldView world)
            {
                for (var i = _pendingExplosionCount - 1; i >= 0; i--)
                {
                    if (world.NowSec > _pendingExplosions[i].EndSec + 1.5f)
                        RemoveExplosionAt(i);
                }
                if (_wheelActive && world.NowSec > _wheelEndSec + 1.5f)
                    _wheelActive = false;
                if (_bastionActive && world.NowSec > _bastionEndSec + 1.5f)
                    _bastionActive = false;
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                var bossPos = world.HasPrimaryBoss ? world.PrimaryBoss.PosXZ : new Vector2(-820f, -820f);
                if (_wheelActive && _wheelEndSec > world.NowSec)
                {
                    var startSec = MathF.Max(world.NowSec, _wheelEndSec - SnapshotWindowSec);
                    var spec = HazardSpec.Circle(bossPos, 13f, startSec, _wheelEndSec, id: AidWheelFire, dangerWeight: 2.0f, actionId: AidWheelFire);
                    sink.SubmitHazard(in spec);
                }

                if (_bastionActive && _bastionEndSec > world.NowSec)
                {
                    var startSec = MathF.Max(world.NowSec, _bastionEndSec - SnapshotWindowSec);
                    var spec = HazardSpec.Donut(bossPos, 8f, 50f, startSec, _bastionEndSec, id: AidBastionFire, dangerWeight: 2.0f, actionId: AidBastionFire);
                    if (_pendingExplosionCount > 0)
                        sink.SubmitFutureHazard(in spec);
                    else
                        sink.SubmitHazard(in spec);
                }
            }

            private void UpsertExplosion(ulong casterId, float endSec)
            {
                if (casterId != 0UL)
                {
                    for (var i = 0; i < _pendingExplosionCount; i++)
                    {
                        if (_pendingExplosions[i].CasterId == casterId)
                        {
                            _pendingExplosions[i].EndSec = endSec;
                            return;
                        }
                    }
                }
                if (_pendingExplosionCount < MaxPendingExplosions)
                {
                    _pendingExplosions[_pendingExplosionCount++] = new ExplosionEntry
                    {
                        CasterId = casterId,
                        EndSec = endSec
                    };
                }
            }

            private void RemoveExplosion(ulong casterId)
            {
                for (var i = _pendingExplosionCount - 1; i >= 0; i--)
                {
                    if (_pendingExplosions[i].CasterId == casterId)
                    {
                        RemoveExplosionAt(i);
                        return;
                    }
                }
                if (casterId == 0UL && _pendingExplosionCount > 0)
                    RemoveExplosionAt(_pendingExplosionCount - 1);
            }

            private void RemoveExplosionAt(int index)
            {
                var remaining = _pendingExplosionCount - index - 1;
                if (remaining > 0)
                    Array.Copy(_pendingExplosions, index + 1, _pendingExplosions, index, remaining);
                _pendingExplosions[--_pendingExplosionCount] = default;
            }
        }

        private sealed class DeadlyRebirthKbComponent(EncounterModule module) : EncounterComponent(module)
        {
            private const uint AidCast = 50694u;
            private const uint AidResolve = 50347u;
            private static readonly Vector2 ArenaCenter = new(-820f, -820f);

            private bool _active;
            private float _endSec;

            public override ComponentLifetime Lifetime => ComponentLifetime.ModulePersistent;

            public override void Reset()
            {
                _active = false;
                _endSec = 0f;
            }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(AidResolve);
            }

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == AidCast)
                {
                    _active = true;
                    _endSec = CastEnd(in cast, nowSec, 8.0f) + 2.0f;
                }
            }

            public override void OnCastCancelled(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == AidCast)
                    Reset();
            }

            public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == AidResolve)
                    Reset();
            }

            public override void Update(in EncounterWorldView world)
            {
                if (_active && world.NowSec > _endSec + 1.0f)
                    Reset();
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (!_active || _endSec <= world.NowSec)
                    return;

                sink.SubmitKinematicsOverride(new KinematicsSpec
                {
                    Kind = KinematicsKind.Knockback,
                    ActionId = AidResolve,
                    OriginXZ = ArenaCenter,
                    DirectionRad = 0f,
                    DistanceYalms = 20f,
                    StartSec = world.NowSec,
                    EndSec = _endSec,
                    IsRadial = false,
                    ImmuneCanNegate = true,
                    TargetPartyMask = PartyBitMask.All8
                });
            }
        }
    }

    // -------------------------------------------------------------------------
    // Trash Boss: Al Zahbi
    // -------------------------------------------------------------------------

    private sealed class A31AlZahbiModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public A31AlZahbiModule()
            : base(ArenaBoundsSpec.Rect(new Vector2(721f, 720f), 25f, 20f, 0f))
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Dawntrail/Alliance/A31AlZahbi/A31AlZahbi.cs
            b.BaseArena(ArenaBoundsSpec.Rect(new Vector2(721f, 720f), 25f, 20f, 0f));
            b.Oid(0x4DA6u, 10, isBoss: true);
            b.SimpleAoe(50101u, HazardShape.Rect, 55f, 5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(50098u, HazardShape.Cone, 60f, 1.571f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(50099u, HazardShape.Cone, 60f, 1.571f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(50091u, HazardShape.Rect, 40f, 25f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(50094u, HazardShape.Circle, 9f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(50659u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(50482u, HazardShape.Circle, 10f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(50086u, HazardShape.Rect, 60f, 2.5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(50085u, HazardShape.Circle, 8f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.CombatHint(CombatHintKind.Raidwide, actionId: 50100u, statusId: 0u, severity: 3, hintCode: "raidwide");
            b.CombatHint(CombatHintKind.Raidwide, actionId: 50103u, statusId: 0u, severity: 3, hintCode: "raidwide");
            b.CombatHint(CombatHintKind.Raidwide, actionId: 50092u, statusId: 0u, severity: 3, hintCode: "raidwide");
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new Gaze(this, 50102u, invertLookAt: false));
            ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Circle, 13f, 0f, actionId: 50090u, iconId: 0u, tetherId: 0u, isTankBuster: true));
            ActivatePersistentComponent(new KnockbackComponent(this, 50481u, 22f, isRadial: true, ignoreImmunity: false, isDrawIn: false));
            ActivatePersistentComponent(new ExaflareComponent(this, 50096u, 50097u, 7f, 8f, 2f, totalExplosions: 3));
            ActivatePersistentComponent(new AddsPriorityComponent(this, [0x4DA4u, 0x4DB5u, 0x4DA3u, 0x4DB4u, 0x4DA5u, 0x4DA7u, 0x4DA6u, 0x4DA9u, 0x4DA8u, 0x4DAAu, 0x4DABu], priority: 10));
        }
    }

    // -------------------------------------------------------------------------
    // Trash Boss: Awaern
    // -------------------------------------------------------------------------

    private sealed class A33AwaernModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public A33AwaernModule()
            : base(ArenaBoundsSpec.Rect(new Vector2(-720f, 720f), 30f, 24f, 0f))
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Dawntrail/Alliance/A33Awaern/A33Awaern.cs
            b.BaseArena(ArenaBoundsSpec.Rect(new Vector2(-720f, 720f), 30f, 24f, 0f));
            b.Oid(0x4DB6u, 10, isBoss: true);
            b.SimpleAoe(50487u, HazardShape.Circle, 8f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(50105u, HazardShape.Cone, 60f, 0.262f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(50106u, HazardShape.Cone, 60f, 0.262f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.CombatHint(CombatHintKind.Raidwide, actionId: 50486u, statusId: 0u, severity: 3, hintCode: "raidwide");
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new SpreadFromCastComponent(this, 50502u, 6f));
            ActivatePersistentComponent(new AddsPriorityComponent(this, [0x4DB7u], priority: 10));
        }
    }
}
