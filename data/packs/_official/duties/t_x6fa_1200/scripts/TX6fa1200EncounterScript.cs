using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.TX6fa1200;

/// <summary>
/// Encounter script for Everkeep / Zoraal Ja (Territory 1200, CFC 995).
/// Verified against BossModReborn Dawntrail/Trial/T02ZoraalJa/*.cs.
/// </summary>
public sealed class TX6fa1200EncounterScript : MultiBossEncounterScript
{
    public const string Key = "t_x6fa_1200";
    public const uint MapTerritoryId = 1200u;

    private const float DegToRad = MathF.PI / 180f;
    private static readonly Vector2 ArenaCenterXZ = new(100f, 100f);

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public TX6fa1200EncounterScript()
    {
        RegisterBoss(new T02ZoraalJaModule(), [0x42A9u]);
        RegisterBoss(new T02ZoraalJaP2Module(), [0x42B4u]);
    }

    private sealed class T02ZoraalJaModule : EncounterModule
    {
        public T02ZoraalJaModule()
            : base(ArenaBoundsSpec.Rect(ArenaCenterXZ, 20f, 20f, 45f * DegToRad))
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            // Source: Dawntrail/Trial/T02ZoraalJa/T02ZoraalJa.cs
            // Note: BMR Raw.Update ends P1 when PrimaryActor is dead/untargetable; MultiBossEncounterScript switches automatically to P2 (0x42B4).
            ActivatePersistentComponent(new DoubleEdgedSwordsComponent(this));
            // 38184/37712 (Blade Warp charge rects): ta=true charge from SourceActor -> CastLocation; Lumina cast=4.3s / 2.3s.
            ActivatePersistentComponent(new SimpleAoeComponent(this, 38184u, HazardShape.Rect, 20f, 2f, 0f, AoeOriginSource.SourceActor, isChargeRect: true, defaultDurationSec: 4.3f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 37712u, HazardShape.Rect, 20f, 2f, 0f, AoeOriginSource.SourceActor, isChargeRect: true, defaultDurationSec: 2.3f));
            // 37709 (Burst orb AoE): Lumina cast=8.0s, ct=2, er=8, ta=false -> SourceActor.
            ActivatePersistentComponent(new SimpleAoeComponent(this, 37709u, HazardShape.Circle, 8f, 0f, 0f, AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 8.0f));
            ActivatePersistentComponent(new CombatHintsComponent(this, [
                new CombatHintRule { Kind = CombatHintKind.TankBuster, ActionId = 37715u, StatusId = 0u, HeadmarkerId = 218u, Severity = 4, HintCode = "tankbuster" },
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 37707u, StatusId = 0u, Severity = 3, HintCode = "raidwide" },
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 37744u, StatusId = 0u, Severity = 3, HintCode = "raidwide" },
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 37708u, StatusId = 0u, Severity = 3, HintCode = "raidwide" },
            ]));
        }

        private sealed class DoubleEdgedSwordsComponent : EncounterComponent
        {
            private const uint AidDoubleEdgedSwords = 37714u;

            private struct Entry
            {
                public ulong CasterId;
                public uint HazardId;
                public Vector2 PosXZ;
                public float RotRad;
                public float EndSec;
                public float TimeoutSec;
            }

            private readonly Entry[] _entries = new Entry[4];
            private int _count;
            private uint _seq = 1u;

            public DoubleEdgedSwordsComponent(EncounterModule module) : base(module) { }

            public override void Reset()
            {
                Array.Clear(_entries, 0, _count);
                _count = 0;
                _seq = 1u;
            }

            public override void RegisterOwnedIds(IMechanicSink sink) => sink.RegisterOwnedActionId(AidDoubleEdgedSwords);

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId != AidDoubleEdgedSwords || _count >= _entries.Length)
                    return;

                var endSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 5f;
                _entries[_count++] = new Entry
                {
                    CasterId = caster.EntityId,
                    HazardId = 0x120000u + _seq++,
                    PosXZ = cast.HasLocation ? cast.LocationXZ : caster.PosXZ,
                    RotRad = cast.RotationRad,
                    EndSec = endSec,
                    TimeoutSec = endSec + 1.5f
                };
            }

            public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (_count <= 0 || cast.ActionId != AidDoubleEdgedSwords)
                    return;

                var idx = -1;
                if (caster.EntityId != 0UL)
                {
                    for (var i = 0; i < _count; i++)
                    {
                        if (_entries[i].CasterId == caster.EntityId)
                        {
                            idx = i;
                            break;
                        }
                    }
                }
                if (idx < 0)
                    idx = 0;

                var rem = _count - idx - 1;
                if (rem > 0)
                    Array.Copy(_entries, idx + 1, _entries, idx, rem);
                _entries[--_count] = default;
            }

            public override void Update(in EncounterWorldView world)
            {
                for (var i = _count - 1; i >= 0; i--)
                {
                    if (world.NowSec > _entries[i].TimeoutSec)
                    {
                        var rem = _count - i - 1;
                        if (rem > 0)
                            Array.Copy(_entries, i + 1, _entries, i, rem);
                        _entries[--_count] = default;
                    }
                }
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                for (var i = 0; i < _count; i++)
                {
                    ref readonly var e = ref _entries[i];
                    var endSec = MathF.Max(e.EndSec, world.NowSec + 0.25f);
                    var startSec = MathF.Max(world.NowSec, endSec - 0.35f);
                    sink.SubmitHazard(HazardSpec.Cone(
                        e.PosXZ, e.RotRad, 30f, 90f * DegToRad, startSec, endSec,
                        ownerEntityId: e.CasterId, id: e.HazardId, dangerWeight: i == 0 ? 3f : 0.8f, actionId: AidDoubleEdgedSwords));
                }
            }
        }
    }

    private sealed class T02ZoraalJaP2Module : EncounterModule
    {
        public T02ZoraalJaP2Module()
            : base(ArenaBoundsSpec.Rect(ArenaCenterXZ, 20f, 20f, 45f * DegToRad))
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            // Source: Dawntrail/Trial/T02ZoraalJa/T02ZoraalJaP2.cs
            ActivatePersistentComponent(new DawnOfAnAgeArenaChangeComponent(this));
            var chasm = ActivatePersistentComponent(new ChasmOfVollokComponent(this));
            ActivatePersistentComponent(new HalfFullComponent(this, chasm));
            // 37741 (Half Circuit): Lumina cast=7.3s, ct=12, er=60, xa=60, ta=false -> SourceActor.
            ActivatePersistentComponent(new SimpleAoeComponent(this, 37741u, HazardShape.Rect, 60f, 30f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 7.3f));
            ActivatePersistentComponent(new ForgedTrackComponent(this));
            ActivatePersistentComponent(new DutysEdgeLineStackComponent(this));
            ActivatePersistentComponent(new SpreadFromIconComponent(this, 376u, 5.5f, durationSec: 5.3f, clearActionId: 37752u));
            // 37735/37743 (circle r=10) & 37734/37742 (donut 10..30): Lumina cast=7.0s, ta=false -> SourceActor.
            ActivatePersistentComponent(new SimpleAoeComponent(this, 37735u, HazardShape.Circle, 10f, 0f, 0f, AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 7.0f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 37743u, HazardShape.Circle, 10f, 0f, 0f, AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 7.0f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 37734u, HazardShape.Donut, 30f, 10f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 7.0f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 37742u, HazardShape.Donut, 30f, 10f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 7.0f));
            ActivatePersistentComponent(new OwnedVisualActionSuppressionComponent(this, 37753u));
            ActivatePersistentComponent(new CombatHintsComponent(this, [
                new CombatHintRule { Kind = CombatHintKind.TankBuster, ActionId = 37754u, StatusId = 0u, HeadmarkerId = 218u, Severity = 4, HintCode = "tankbuster" },
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 37716u, StatusId = 0u, Severity = 3, HintCode = "raidwide" },
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 37718u, StatusId = 0u, Severity = 3, HintCode = "raidwide" },
            ]));
        }

        private sealed class OwnedVisualActionSuppressionComponent : EncounterComponent
        {
            private readonly uint _actionId;

            public OwnedVisualActionSuppressionComponent(EncounterModule module, uint actionId) : base(module)
            {
                _actionId = actionId;
            }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                if (_actionId != 0u)
                    sink.RegisterOwnedActionId(_actionId);
            }
        }

        private sealed class DawnOfAnAgeArenaChangeComponent : EncounterComponent
        {
            private const uint AidDawnOfAnAge = 37716u;
            private const float InvSqrt2 = 0.70710678f;
            private bool _shrunk;
            private bool _warningActive;
            private float _warnStartSec;
            private float _warnEndSec;

            public DawnOfAnAgeArenaChangeComponent(EncounterModule module) : base(module) { }

            public override void Reset()
            {
                _shrunk = false;
                _warningActive = false;
                Module.ClearArenaModifier(10);
            }

            public override void OnMapEffect(in MapEffectEvent mapEffect)
            {
                if (mapEffect.Index == 0x20)
                {
                    if (mapEffect.State == 0x00020001u)
                    {
                        _warningActive = true;
                        _warnStartSec = mapEffect.ObservedAtSec;
                        _warnEndSec = mapEffect.ObservedAtSec + 8f;
                    }
                    else if (mapEffect.State == 0x00080004u)
                    {
                        _warningActive = false;
                        _shrunk = true;
                        Module.SetArenaModifier(10, 20, ArenaModifierOp.ReplaceOuter, ArenaBoundsSpec.Rect(ArenaCenterXZ, 10f, 10f, 45f * DegToRad));
                    }
                }
                else if (mapEffect.Index == 0x1B && mapEffect.State == 0x00080004u)
                {
                    _shrunk = false;
                    Module.ClearArenaModifier(10);
                }
            }

            public override void Update(in EncounterWorldView world)
            {
                if (_warningActive && world.NowSec > _warnEndSec + 0.5f)
                    _warningActive = false;
                if (_shrunk && (!world.Player.InCombat || (world.HasPrimaryBoss && world.PrimaryBoss.IsDead)))
                {
                    _shrunk = false;
                    Module.ClearArenaModifier(10);
                }
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                var half = _shrunk ? 10f : 20f;
                sink.SetArenaBounds(ArenaBoundsSpec.Rect(ArenaCenterXZ, half, half, 45f * DegToRad));

                if (_warningActive)
                {
                    var warnEnd = MathF.Max(_warnEndSec, world.NowSec + 0.25f);
                    var warnStart = MathF.Max(world.NowSec, warnEnd - 0.35f);
                    // Four rotated strips covering outer diamond half-extent 10..40 (incl. P2 cutscene spawn outside 20x20).
                    for (var i = 0; i < 4; i++)
                    {
                        var rotRad = (45f + i * 90f) * DegToRad;
                        var normal = MechanicsMath.DirectionFromFacing(rotRad);
                        var center = ArenaCenterXZ + normal * 25f;
                        sink.SubmitHazard(HazardSpec.Rect(
                            center, rotRad, 15f, 40f, warnStart, warnEnd, backLengthYalms: 15f,
                            id: 0x120100u + (uint)i, dangerWeight: 2f, actionId: AidDawnOfAnAge));
                    }

                    // Pull any player outside the 10x10 inner safe diamond (e.g. out-of-bounds P2 spawn) back inside before floor drop.
                    var delta = world.Player.PosXZ - ArenaCenterXZ;
                    var u = (delta.X + delta.Y) * InvSqrt2;
                    var v = (-delta.X + delta.Y) * InvSqrt2;
                    if (MathF.Abs(u) > 9.75f || MathF.Abs(v) > 9.75f)
                    {
                        sink.SubmitGoal(new GoalHintSpec
                        {
                            Kind = GoalHintKind.SoakDisk,
                            TargetXZ = ArenaCenterXZ,
                            RadiusYalms = 9.5f,
                            TargetPartyMask = PartyBitMask.All8,
                            Weight = 6f,
                            StartSec = _warnStartSec,
                            EndSec = warnEnd,
                            IsMandatory = true
                        });
                    }
                }
            }
        }

        private sealed class ChasmOfVollokComponent : EncounterComponent
        {
            private const uint Aid1 = 37720u;
            private const uint Aid2 = 37722u;
            private const float PlatformOffset = 21.2132f;
            private const int MaxEntries = 32;

            private struct Entry
            {
                public ulong CasterId;
                public ulong Aid2CasterId;
                public uint HazardId;
                public Vector2 PosXZ;
                public Vector2 CenterXZ;
                public float RotRad;
                public float EndSec;
                public float TimeoutSec;
                public bool IsProjected;
            }

            private readonly Entry[] _entries = new Entry[MaxEntries];
            private int _count;
            private uint _seq = 1u;

            public ChasmOfVollokComponent(EncounterModule module) : base(module) { }

            public int ActiveCount => _count;

            public override void Reset()
            {
                Array.Clear(_entries, 0, _count);
                _count = 0;
                _seq = 1u;
            }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(Aid1);
                sink.RegisterOwnedActionId(Aid2);
            }

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == Aid2)
                {
                    var aid2Pos = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
                    var aid2End = cast.EndSec > nowSec ? cast.EndSec : nowSec + 0.7f;
                    var bestIdx = -1;
                    var bestDistSq = 1.25f;
                    for (var i = 0; i < _count; i++)
                    {
                        if (!_entries[i].IsProjected || _entries[i].Aid2CasterId != 0UL)
                            continue;
                        var dSq = TileMatchDistSq(in _entries[i], aid2Pos);
                        if (dSq <= bestDistSq)
                        {
                            bestDistSq = dSq;
                            bestIdx = i;
                        }
                    }

                    if (bestIdx >= 0)
                    {
                        _entries[bestIdx].Aid2CasterId = caster.EntityId;
                        _entries[bestIdx].EndSec = MathF.Max(_entries[bestIdx].EndSec, aid2End);
                        _entries[bestIdx].TimeoutSec = MathF.Max(_entries[bestIdx].TimeoutSec, aid2End + 1.5f);
                    }
                    else if (_count < MaxEntries)
                    {
                        var fwd = MechanicsMath.DirectionFromFacing(cast.RotationRad);
                        _entries[_count++] = new Entry
                        {
                            CasterId = 0UL,
                            Aid2CasterId = caster.EntityId,
                            HazardId = 0x120200u + _seq++,
                            PosXZ = aid2Pos,
                            CenterXZ = aid2Pos + (fwd * 2.5f),
                            RotRad = cast.RotationRad,
                            EndSec = aid2End,
                            TimeoutSec = aid2End + 1.5f,
                            IsProjected = true
                        };
                    }
                    return;
                }

                if (cast.ActionId != Aid1 || _count >= MaxEntries)
                    return;

                var pos = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
                var isProjected = !Module.CurrentBounds.ToArenaBounds().ContainsRawPoint(caster.PosXZ);
                if (isProjected)
                {
                    var offsetX = pos.X > ArenaCenterXZ.X ? -PlatformOffset : PlatformOffset;
                    var offsetZ = pos.Y > ArenaCenterXZ.Y ? -PlatformOffset : PlatformOffset;
                    pos = new Vector2(pos.X + offsetX, pos.Y + offsetZ);
                }

                var endSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 7f;
                var dir = MechanicsMath.DirectionFromFacing(cast.RotationRad);
                _entries[_count++] = new Entry
                {
                    CasterId = caster.EntityId,
                    Aid2CasterId = 0UL,
                    HazardId = 0x120200u + _seq++,
                    PosXZ = pos,
                    CenterXZ = pos + (dir * 2.5f),
                    RotRad = cast.RotationRad,
                    EndSec = endSec,
                    TimeoutSec = endSec + 1.5f,
                    IsProjected = isProjected
                };
            }

            public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (_count <= 0)
                    return;

                if (cast.ActionId == Aid1)
                {
                    for (var i = _count - 1; i >= 0; i--)
                    {
                        // Projected side-platform casts stay active until main-platform Aid2 resolves (~50-60ms later).
                        if (!_entries[i].IsProjected && _entries[i].CasterId == caster.EntityId)
                        {
                            RemoveAt(i);
                            return;
                        }
                    }
                    return;
                }

                if (cast.ActionId == Aid2)
                {
                    if (caster.EntityId != 0UL)
                    {
                        for (var i = _count - 1; i >= 0; i--)
                        {
                            if (_entries[i].Aid2CasterId == caster.EntityId)
                            {
                                RemoveAt(i);
                                return;
                            }
                        }
                    }

                    // Fallback by tile origin/center proximity when Aid2 CastStarted was not observed prior to CastFinished.
                    var finishPos = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
                    var bestIdx = -1;
                    var bestDistSq = 2.25f;
                    for (var i = 0; i < _count; i++)
                    {
                        if (!_entries[i].IsProjected)
                            continue;
                        var dSq = TileMatchDistSq(in _entries[i], finishPos);
                        if (dSq <= bestDistSq)
                        {
                            bestDistSq = dSq;
                            bestIdx = i;
                        }
                    }
                    if (bestIdx >= 0)
                        RemoveAt(bestIdx);
                }
            }

            private static float TileMatchDistSq(in Entry e, Vector2 probeXZ) =>
                MathF.Min(Vector2.DistanceSquared(e.PosXZ, probeXZ), Vector2.DistanceSquared(e.CenterXZ, probeXZ));

            public override void Update(in EncounterWorldView world)
            {
                for (var i = _count - 1; i >= 0; i--)
                {
                    if (world.NowSec > _entries[i].TimeoutSec)
                        RemoveAt(i);
                }
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                for (var i = 0; i < _count; i++)
                {
                    ref readonly var e = ref _entries[i];
                    var endSec = MathF.Max(e.EndSec, world.NowSec + 0.25f);
                    var startSec = MathF.Max(world.NowSec, endSec - 0.35f);
                    sink.SubmitHazard(HazardSpec.Rect(
                        e.PosXZ, e.RotRad, 5f, 2.5f, startSec, endSec,
                        ownerEntityId: e.Aid2CasterId != 0UL ? e.Aid2CasterId : e.CasterId,
                        id: e.HazardId, dangerWeight: 2f, actionId: e.IsProjected ? Aid2 : Aid1));
                }
            }

            private void RemoveAt(int index)
            {
                var rem = _count - index - 1;
                if (rem > 0)
                    Array.Copy(_entries, index + 1, _entries, index, rem);
                _entries[--_count] = default;
            }
        }

        private sealed class HalfFullComponent : EncounterComponent
        {
            private const uint AidHalfFull = 37738u;
            private readonly ChasmOfVollokComponent _chasm;
            private bool _active;
            private ulong _casterId;
            private Vector2 _posXZ;
            private float _rotRad;
            private float _endSec;
            private float _timeoutSec;

            public HalfFullComponent(EncounterModule module, ChasmOfVollokComponent chasm) : base(module)
            {
                _chasm = chasm;
            }

            public override void Reset()
            {
                _active = false;
                _casterId = 0UL;
            }

            public override void RegisterOwnedIds(IMechanicSink sink) => sink.RegisterOwnedActionId(AidHalfFull);

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId != AidHalfFull || _active)
                    return;
                _active = true;
                _casterId = caster.EntityId;
                _posXZ = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
                _rotRad = cast.RotationRad;
                _endSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 6.3f;
                _timeoutSec = _endSec + 1.5f;
            }

            public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == AidHalfFull && (_casterId == 0UL || caster.EntityId == _casterId))
                {
                    _active = false;
                    _casterId = 0UL;
                }
            }

            public override void Update(in EncounterWorldView world)
            {
                if (_active && world.NowSec > _timeoutSec)
                {
                    _active = false;
                    _casterId = 0UL;
                }
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (!_active || _chasm.ActiveCount != 0)
                    return;
                var endSec = MathF.Max(_endSec, world.NowSec + 0.25f);
                var startSec = MathF.Max(world.NowSec, endSec - 0.35f);
                sink.SubmitHazard(HazardSpec.Rect(_posXZ, _rotRad, 60f, 30f, startSec, endSec, ownerEntityId: _casterId, id: 0x120300u, dangerWeight: 2f, actionId: AidHalfFull));
            }
        }

        private sealed class ForgedTrackComponent : EncounterComponent
        {
            private const uint OidFang1 = 0x42AAu;
            private const uint TetherForgedTrack = 86u;
            private const uint AidForgedTrackTelegraph = 37729u;
            private const uint AidForgedTrack = 37730u;
            // Verified in BossMod/Util/Angle.cs: AnglesIntercardinals[0] = -45.003 deg, [2] = 134.999 deg
            private const float Intercardinal0Rad = -45.003f * DegToRad;
            private const float Intercardinal2Rad = 134.999f * DegToRad;
            private const int MaxEntries = 32;

            private struct Entry
            {
                public uint HazardId;
                public Vector2 PosXZ;
                public float RotRad;
                public float EndSec;
            }

            private readonly Entry[] _entries = new Entry[MaxEntries];
            private int _count;
            private uint _seq = 1u;

            public ForgedTrackComponent(EncounterModule module) : base(module) { }

            public override void Reset()
            {
                Array.Clear(_entries, 0, _count);
                _count = 0;
                _seq = 1u;
            }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(AidForgedTrackTelegraph);
                sink.RegisterOwnedActionId(AidForgedTrack);
                sink.RegisterOwnedTetherId(TetherForgedTrack);
            }

            public override void OnTethered(in EncounterActor source, in ActorTetherEvent tether, float nowSec)
            {
                if (source.DataId != OidFang1 || _count >= MaxEntries)
                    return;

                var casterOffset = source.PosXZ - ArenaCenterXZ;
                var patternX = MathF.Abs(MechanicsMath.AngleDelta(source.FacingRad, Intercardinal0Rad)) <= DegToRad
                            || MathF.Abs(MechanicsMath.AngleDelta(source.FacingRad, Intercardinal2Rad)) <= DegToRad;
                var fwd = MechanicsMath.DirectionFromFacing(source.FacingRad);
                // Matches BMR WDir.OrthoR(): (-Z, X)
                var rightDir = new Vector2(-fwd.Y, fwd.X);
                var laneOffset = Vector2.Dot(casterOffset, rightDir);
                var lane1 = laneOffset > -8f && laneOffset < -7f;
                var lane3 = laneOffset > 2f && laneOffset < 3f;
                var adjustedLaneOffset = laneOffset + (patternX ? 5f * (lane1 || lane3 ? 1f : -1f) : 0f);
                var pos = ArenaCenterXZ + rightDir * adjustedLaneOffset;

                _entries[_count++] = new Entry
                {
                    HazardId = 0x120400u + _seq++,
                    PosXZ = pos,
                    RotRad = source.FacingRad,
                    EndSec = nowSec + 13.5f
                };
            }

            public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (_count > 0 && cast.ActionId == AidForgedTrack)
                {
                    var rem = _count - 1;
                    if (rem > 0)
                        Array.Copy(_entries, 1, _entries, 0, rem);
                    _entries[--_count] = default;
                }
            }

            public override void Update(in EncounterWorldView world)
            {
                for (var i = _count - 1; i >= 0; i--)
                {
                    if (world.NowSec > _entries[i].EndSec + 0.5f)
                    {
                        var rem = _count - i - 1;
                        if (rem > 0)
                            Array.Copy(_entries, i + 1, _entries, i, rem);
                        _entries[--_count] = default;
                    }
                }
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                var max = _count > 4 ? 4 : _count;
                for (var i = 0; i < max; i++)
                {
                    ref readonly var e = ref _entries[i];
                    var startSec = MathF.Max(world.NowSec, e.EndSec - 0.55f);
                    sink.SubmitHazard(HazardSpec.Rect(e.PosXZ, e.RotRad, 10f, 2.5f, startSec, e.EndSec, backLengthYalms: 10f, id: e.HazardId, dangerWeight: 2f, actionId: AidForgedTrack));
                }
            }
        }

        private sealed class DutysEdgeLineStackComponent : EncounterComponent
        {
            private const uint AidMarker = 35567u;
            private const uint AidResolve = 37750u;
            private bool _active;
            private ulong _targetId;
            private int _remainingHits;
            private float _startSec;
            private float _endSec;

            public DutysEdgeLineStackComponent(EncounterModule module) : base(module) { }

            public override void Reset()
            {
                _active = false;
                _targetId = 0UL;
                _remainingHits = 0;
            }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(AidMarker);
                sink.RegisterOwnedActionId(AidResolve);
            }

            public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == AidMarker && cast.TargetEntityId != 0UL)
                {
                    _active = true;
                    _targetId = cast.TargetEntityId;
                    _remainingHits = 4;
                    _startSec = nowSec;
                    _endSec = nowSec + 5.4f;
                }
                else if (_active && cast.ActionId == AidResolve)
                {
                    _remainingHits--;
                    if (_remainingHits <= 0)
                    {
                        _active = false;
                        _targetId = 0UL;
                    }
                    else
                    {
                        _endSec = nowSec + 2.3f;
                    }
                }
            }

            public override void Update(in EncounterWorldView world)
            {
                if (_active && world.NowSec > _endSec + 0.5f)
                    _active = false;
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (!_active || _targetId == 0UL || !world.HasPrimaryBoss)
                    return;
                var isSelfTarget = _targetId == world.Player.EntityId;
                EncounterActor target = default;
                if (isSelfTarget)
                {
                    if (world.Player.IsDead)
                        return;
                }
                else if (!world.TryFindActor(_targetId, out target) || target.IsDead)
                {
                    return;
                }

                sink.SubmitCombatHint(new CombatHintSpec
                {
                    Kind = CombatHintKind.PersonalDamage,
                    TargetEntityId = _targetId,
                    TargetPartyMask = PartyBitMask.All8,
                    ActionOrStatusId = AidResolve,
                    TriggerAtSec = MathF.Max(world.NowSec + 0.1f, _endSec),
                    Severity = 4,
                    HintCode = "dutys_edge_stack"
                });

                if (isSelfTarget)
                {
                    var selfSrcPos = world.PrimaryBoss.PosXZ;
                    if (StackGatherHelper.TryResolveSelfLineStackTarget(
                            in world,
                            selfSrcPos,
                            halfWidthYalms: 3.5f,
                            lengthYalms: 25f,
                            out var gatherCenter,
                            out var minAlong))
                    {
                        sink.SubmitGoal(new GoalHintSpec
                        {
                            Kind = GoalHintKind.LineStack,
                            OriginXZ = selfSrcPos,
                            TargetXZ = gatherCenter,
                            RadiusYalms = 3.5f,
                            LengthYalms = 25f,
                            MinAlongYalms = minAlong,
                            TargetEntityId = 0UL,
                            TargetPartyMask = PartyBitMask.All8,
                            Weight = 5f,
                            StartSec = _startSec,
                            EndSec = _endSec,
                            IsMandatory = true
                        });
                    }
                    return;
                }

                var srcPos = world.PrimaryBoss.PosXZ;
                sink.SubmitGoal(new GoalHintSpec
                {
                    Kind = GoalHintKind.LineStack,
                    OriginXZ = srcPos,
                    TargetXZ = target.PosXZ,
                    RadiusYalms = 3.5f,
                    LengthYalms = 25f,
                    MinAlongYalms = 2.0f,
                    TargetEntityId = _targetId,
                    TargetPartyMask = PartyBitMask.All8,
                    Weight = 5f,
                    StartSec = _startSec,
                    EndSec = _endSec,
                    IsMandatory = true
                });
            }
        }
    }
}
