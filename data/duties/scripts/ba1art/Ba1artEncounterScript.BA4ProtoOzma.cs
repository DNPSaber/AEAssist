using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.Ba1art;

public sealed partial class Ba1artEncounterScript
{
    private sealed class BA4ProtoOzmaModule : EncounterModule
    {
        private const uint AidAutoAttackSphere = 14251u;
        private const uint AidAutoAttackCube = 14252u;
        private const uint AidAutoAttackStar = 14262u;
        private const uint AidAutoAttackPyramid = 14253u;

        private const uint AidTransfigurationStar = 14258u;
        private const uint AidTransfigurationSphere1 = 14259u;
        private const uint AidTransfigurationSphere2 = 14245u;
        private const uint AidTransfigurationSphere3 = 14239u;
        private const uint AidTransfigurationCube = 14238u;
        private const uint AidTransfigurationPyramid = 14244u;

        private const uint AidMourningStarVisual = 14260u;
        private const uint AidMourningStar = 14261u;
        private const uint AidExecrationVisual = 14246u;
        private const uint AidExecration = 14247u;
        private const uint AidFlareStarVisual = 14240u;
        private const uint AidFlareStar = 14241u;

        private const uint AidShootingStarVisual = 14263u;
        private const uint AidShootingStar = 14264u;
        private const uint AidShootingStarEnrageFirst = 14701u;
        private const uint AidBlackHole = 14237u;
        private const uint AidMeteor = 14248u;
        private const uint AidHoly = 14249u;
        private const uint AidTornado = 14255u;
        private const uint AidMeteorImpact = 14256u;
        private const uint AidDebrisBurst = 14257u;

        private const uint OidBlackHoleBuffer = 0x1EA1A1u;
        private const uint OidOzmasphere = 0x25EAu;
        private const uint OidArsenalUrolith = 0x25EBu;

        private const uint SidAccelerationBomb = 1072u;
        private const uint IconMeteorStack = 62u;
        private const uint IconMeteorBait = 57u;

        private static readonly Vector2 ArenaCenter = new(-17.043f, 29.01f);

        public BA4ProtoOzmaModule()
            : base(ArenaBoundsSpec.CustomDiff(ArenaCenter, 36.85f, 0f, ArenaCenter, 13.4f))
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            var transitions = new OzmaTransitionAttacksComponent(this);
            ActivatePersistentComponent(transitions);
            ActivatePersistentComponent(new OzmaAutoAttacksCubeComponent(this));
            ActivatePersistentComponent(new OzmaAutoAttacksPyramidComponent(this));
            ActivatePersistentComponent(new OzmaAutoAttacksStarComponent(this));
            ActivatePersistentComponent(new OzmaBlackHoleComponent(this));
            ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Circle, 6f, 0f, actionId: AidTornado, iconId: 0u, tetherId: 0u, isTankBuster: false));
            ActivatePersistentComponent(new OzmaShootingStarComponent(this, transitions));
            ActivatePersistentComponent(new OzmaMeteorStackComponent(this));
            ActivatePersistentComponent(new OzmaMeteorBaitComponent(this));
            ActivatePersistentComponent(new SimpleAoeComponent(this, AidMeteorImpact, HazardShape.Circle, 18f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new OzmaSpheresComponent(this));
            ActivatePersistentComponent(new OzmaAccelerationBombComponent(this));
            ActivatePersistentComponent(new OzmaHolyComponent(this));
            ActivatePersistentComponent(new OzmaUrolithPriorityComponent(this));
            ActivatePersistentComponent(new CombatHintsComponent(this, [
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = AidDebrisBurst, StatusId = 0u, Severity = 4, HintCode = "raidwide" },
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = AidShootingStarVisual, StatusId = 0u, Severity = 3, HintCode = "raidwide" },
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = AidShootingStarEnrageFirst, StatusId = 0u, Severity = 5, HintCode = "enrage" },
            ]));
        }

        private enum OzmaTransitionShape : byte
        {
            None = 0,
            Circle = 1,
            Donut = 2,
            Rect = 3
        }

        private sealed class OzmaTransitionAttacksComponent : EncounterComponent
        {
            private const int MaxEntries = 8;
            private static readonly float[] PyramidAngles =
            [
                -120.003f * (MathF.PI / 180f),
                -0.003f * (MathF.PI / 180f),
                119.997f * (MathF.PI / 180f)
            ];
            private static readonly Vector2 PyramidCenter = new(-17f, 29.012f);

            private struct Entry
            {
                public OzmaTransitionShape Shape;
                public Vector2 OriginXZ;
                public float FacingRad;
                public float StartSec;
                public float EndSec;
                public uint Id;
            }

            private readonly Entry[] _entries = new Entry[MaxEntries];
            private int _count;
            private int _numTransfigurations;
            private uint _nextId = 0xB4010000u;

            public OzmaTransitionAttacksComponent(EncounterModule module) : base(module) { }

            public OzmaTransitionShape FirstShape => _count > 0 ? _entries[0].Shape : OzmaTransitionShape.None;

            public override void Reset()
            {
                Array.Clear(_entries, 0, _count);
                _count = 0;
                _numTransfigurations = 0;
            }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(AidMourningStar);
                sink.RegisterOwnedActionId(AidFlareStar);
                sink.RegisterOwnedActionId(AidExecration);
                sink.RegisterOwnedActionId(AidTransfigurationStar);
                sink.RegisterOwnedActionId(AidTransfigurationCube);
                sink.RegisterOwnedActionId(AidTransfigurationPyramid);
            }

            public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                var isPrimary = caster.DataId == 0x25E8u;
                switch (cast.ActionId)
                {
                    case AidTransfigurationStar:
                        if (isPrimary)
                            _numTransfigurations++;
                        if (_numTransfigurations < 7)
                            AddEntry(OzmaTransitionShape.Circle, caster.PosXZ, 0f, nowSec);
                        break;
                    case AidTransfigurationCube:
                        AddEntry(OzmaTransitionShape.Donut, caster.PosXZ, 0f, nowSec);
                        if (isPrimary)
                            _numTransfigurations++;
                        break;
                    case AidTransfigurationPyramid:
                        if (isPrimary)
                        {
                            for (var i = 0; i < 3; i++)
                                AddEntry(OzmaTransitionShape.Rect, PyramidCenter, PyramidAngles[i], nowSec);
                            _numTransfigurations++;
                        }
                        else
                        {
                            var x = (int)caster.PositionYalms.X;
                            if (x == -58)
                                AddEntry(OzmaTransitionShape.Rect, caster.PosXZ, 59.995f * (MathF.PI / 180f), nowSec);
                            else if (x == -17)
                                AddEntry(OzmaTransitionShape.Rect, caster.PosXZ, MathF.PI, nowSec);
                            else if (x == 24)
                                AddEntry(OzmaTransitionShape.Rect, caster.PosXZ, -60f * (MathF.PI / 180f), nowSec);
                        }
                        break;
                    case AidExecration:
                    case AidFlareStar:
                    case AidMourningStar:
                        if (_count > 0)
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
                    ref readonly var e = ref _entries[i];
                    if (e.EndSec < world.NowSec - 0.1f || e.EndSec >= deadline)
                        continue;

                    switch (e.Shape)
                    {
                        case OzmaTransitionShape.Circle:
                            sink.SubmitHazard(HazardSpec.Circle(e.OriginXZ, 27f, e.StartSec, e.EndSec, id: e.Id, dangerWeight: 2.5f, actionId: AidMourningStar));
                            break;
                        case OzmaTransitionShape.Donut:
                            sink.SubmitHazard(HazardSpec.Donut(e.OriginXZ, 17.5f, 38.5f, e.StartSec, e.EndSec, id: e.Id, dangerWeight: 2.5f, actionId: AidFlareStar));
                            break;
                        case OzmaTransitionShape.Rect:
                            sink.SubmitHazard(HazardSpec.Rect(e.OriginXZ, e.FacingRad, 40.5f, 5.5f, e.StartSec, e.EndSec, id: e.Id, dangerWeight: 2.5f, actionId: AidExecration));
                            break;
                    }
                }
            }

            private void AddEntry(OzmaTransitionShape shape, Vector2 origin, float facingRad, float nowSec)
            {
                if (_count >= MaxEntries)
                    return;
                _entries[_count++] = new Entry
                {
                    Shape = shape,
                    OriginXZ = origin,
                    FacingRad = facingRad,
                    StartSec = nowSec,
                    EndSec = nowSec + 7.8f,
                    Id = _nextId++
                };
            }

            private void RemoveAt(int index)
            {
                var remaining = _count - index - 1;
                if (remaining > 0)
                    Array.Copy(_entries, index + 1, _entries, index, remaining);
                _entries[--_count] = default;
            }
        }

        private sealed class OzmaAutoAttacksCubeComponent : EncounterComponent
        {
            private readonly ulong[] _targets = new ulong[3];
            private int _targetCount;
            private readonly ulong[] _baits = new ulong[3];
            private int _baitCount;
            private float _baitStartSec;
            private float _baitEndSec;
            private int _numCasts;

            public OzmaAutoAttacksCubeComponent(EncounterModule module) : base(module) { }

            public override void Reset()
            {
                Array.Clear(_targets, 0, _targets.Length);
                Array.Clear(_baits, 0, _baits.Length);
                _targetCount = 0;
                _baitCount = 0;
                _numCasts = 0;
            }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(AidAutoAttackCube);
            }

            public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                switch (cast.ActionId)
                {
                    case AidAutoAttackSphere:
                        if (_targetCount == 3)
                            _targetCount = 0;
                        if (cast.TargetEntityId != 0UL)
                            _targets[_targetCount++] = cast.TargetEntityId;
                        break;
                    case AidFlareStarVisual:
                        if (caster.DataId == 0x25E8u)
                            SetBaits(nowSec, nowSec + 4.3f);
                        break;
                    case AidAutoAttackCube:
                        _numCasts++;
                        if (_numCasts % 3 == 0)
                        {
                            _baitCount = 0;
                            if (_numCasts <= 42)
                                SetBaits(nowSec, nowSec + 2.6f);
                        }
                        break;
                    case AidTransfigurationSphere1:
                    case AidTransfigurationSphere2:
                    case AidTransfigurationSphere3:
                        _numCasts = 0;
                        _baitCount = 0;
                        break;
                }
            }

            public override void Update(in EncounterWorldView world)
            {
                if (_baitCount > 0 && world.NowSec > _baitEndSec + 1.5f)
                    _baitCount = 0;
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (_baitCount == 0 || !world.HasPrimaryBoss)
                    return;

                var origin = world.PrimaryBoss.PosXZ;
                var selfId = world.Player.EntityId;
                for (var i = 0; i < _baitCount; i++)
                {
                    var tid = _baits[i];
                    if (tid == 0UL || tid == selfId)
                        continue;
                    if (!world.TryFindActor(tid, out var target) || target.IsDead)
                        continue;

                    var facing = MechanicsMath.FacingBetween(origin, target.PosXZ);
                    sink.SubmitHazard(HazardSpec.Rect(
                        origin, facing, 40.5f, 2f, _baitStartSec, _baitEndSec,
                        certainty: HazardCertainty.AllyOwnedDynamic, ownerEntityId: tid,
                        id: 0xB4020000u + (uint)i, dangerWeight: 1.5f, actionId: AidAutoAttackCube));
                }
            }

            private void SetBaits(float startSec, float endSec)
            {
                _baitCount = _targetCount;
                for (var i = 0; i < _targetCount; i++)
                    _baits[i] = _targets[i];
                _baitStartSec = startSec;
                _baitEndSec = endSec;
            }
        }

        private static bool IsInLane(Vector2 pos, Vector2 origin, Vector2 dir, float length, float halfWidth)
        {
            var rel = pos - origin;
            var along = Vector2.Dot(rel, dir);
            if (along < 0f || along > length)
                return false;
            var perp = MathF.Abs(rel.X * dir.Y - rel.Y * dir.X);
            return perp <= halfWidth;
        }

        private static void UpdateClosestPerLane(
            in EncounterWorldView world,
            Vector2 primaryPos,
            Span<ulong> closestIds,
            Span<Vector2> closestPos,
            Span<float> minDistSq)
        {
            Span<Vector2> dirs =
            [
                new Vector2(0f, 1f),
                MechanicsMath.DirectionFromFacing(120f * (MathF.PI / 180f)),
                MechanicsMath.DirectionFromFacing(-120f * (MathF.PI / 180f))
            ];

            for (var i = 0; i < 3; i++)
            {
                closestIds[i] = 0UL;
                closestPos[i] = Vector2.Zero;
                minDistSq[i] = float.MaxValue;
            }

            for (var i = 0; i < world.Party.Length; i++)
            {
                ref readonly var a = ref world.Party[i];
                if (a.EntityId == 0UL || a.IsDead)
                    continue;
                ConsiderActor(in a, primaryPos, dirs, closestIds, closestPos, minDistSq);
            }

            for (var i = 0; i < world.Actors.Length; i++)
            {
                ref readonly var a = ref world.Actors[i];
                if (!a.IsPlayer || a.EntityId == 0UL || a.IsDead)
                    continue;
                ConsiderActor(in a, primaryPos, dirs, closestIds, closestPos, minDistSq);
            }
        }

        private static void ConsiderActor(
            in EncounterActor a,
            Vector2 primaryPos,
            ReadOnlySpan<Vector2> dirs,
            Span<ulong> closestIds,
            Span<Vector2> closestPos,
            Span<float> minDistSq)
        {
            var pos = a.PosXZ;
            var dSq = Vector2.DistanceSquared(pos, primaryPos);
            for (var j = 0; j < 3; j++)
            {
                if (!IsInLane(pos, primaryPos, dirs[j], 100f, 5f))
                    continue;
                if (dSq < minDistSq[j])
                {
                    minDistSq[j] = dSq;
                    closestIds[j] = a.EntityId;
                    closestPos[j] = pos;
                }
                break;
            }
        }

        private sealed class OzmaAutoAttacksPyramidComponent : EncounterComponent
        {
            private bool _active;

            public OzmaAutoAttacksPyramidComponent(EncounterModule module) : base(module) { }

            public override void Reset() => _active = false;

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(AidAutoAttackPyramid);
            }

            public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                switch (cast.ActionId)
                {
                    case AidExecrationVisual:
                        if (caster.DataId == 0x25E8u)
                            _active = true;
                        break;
                    case AidTransfigurationSphere1:
                    case AidTransfigurationSphere2:
                    case AidTransfigurationSphere3:
                        _active = false;
                        break;
                }
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (!_active || !world.HasPrimaryBoss)
                    return;

                Span<ulong> closestIds = stackalloc ulong[3];
                Span<Vector2> closestPos = stackalloc Vector2[3];
                Span<float> minDistSq = stackalloc float[3];
                UpdateClosestPerLane(in world, world.PrimaryBoss.PosXZ, closestIds, closestPos, minDistSq);

                var selfId = world.Player.EntityId;
                for (var i = 0; i < 3; i++)
                {
                    if (closestIds[i] == 0UL || closestIds[i] == selfId)
                        continue;
                    sink.SubmitHazard(HazardSpec.Circle(
                        closestPos[i], 4f, world.NowSec, world.NowSec + 1.5f,
                        HazardCertainty.AllyOwnedDynamic, closestIds[i], 0xB4030000u + (uint)i, dangerWeight: 1.5f, actionId: AidAutoAttackPyramid));
                }
            }
        }

        private sealed class OzmaAutoAttacksStarComponent : EncounterComponent
        {
            private bool _active;

            public OzmaAutoAttacksStarComponent(EncounterModule module) : base(module) { }

            public override void Reset() => _active = false;

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(AidAutoAttackStar);
            }

            public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                switch (cast.ActionId)
                {
                    case AidMourningStarVisual:
                        if (caster.DataId == 0x25E8u)
                            _active = true;
                        break;
                    case AidTransfigurationSphere1:
                    case AidTransfigurationSphere2:
                    case AidTransfigurationSphere3:
                        _active = false;
                        break;
                }
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (!_active || !world.HasPrimaryBoss)
                    return;

                Span<ulong> closestIds = stackalloc ulong[3];
                Span<Vector2> closestPos = stackalloc Vector2[3];
                Span<float> minDistSq = stackalloc float[3];
                UpdateClosestPerLane(in world, world.PrimaryBoss.PosXZ, closestIds, closestPos, minDistSq);

                var selfPos = world.Player.PosXZ;
                var selfId = world.Player.EntityId;
                var bestIdx = -1;
                var bestDistSq = float.MaxValue;
                for (var i = 0; i < 3; i++)
                {
                    if (closestIds[i] == 0UL)
                        continue;
                    var dSq = Vector2.DistanceSquared(selfPos, closestPos[i]);
                    if (dSq < bestDistSq)
                    {
                        bestDistSq = dSq;
                        bestIdx = i;
                    }
                }

                if (bestIdx >= 0 && closestIds[bestIdx] != selfId && bestDistSq <= 225f)
                {
                    sink.SubmitGoal(new GoalHintSpec
                    {
                        Kind = GoalHintKind.StackOnAlly,
                        TargetXZ = closestPos[bestIdx],
                        RadiusYalms = 4.8f,
                        TargetEntityId = closestIds[bestIdx],
                        TargetPartyMask = world.PlayerSlot >= 0 ? PartyBitMask.FromSlot(world.PlayerSlot) : PartyBitMask.All8,
                        Weight = 3f,
                        StartSec = world.NowSec,
                        EndSec = world.NowSec + 1.5f,
                        IsMandatory = false
                    });
                }
            }
        }

        private sealed class OzmaBlackHoleComponent : EncounterComponent
        {
            private const int MaxBuffers = 8;
            private readonly Vector2[] _buffers = new Vector2[MaxBuffers];
            private int _count;
            private float _startSec;
            private float _endSec;
            private bool _pendingCapture;
            private float _captureAtSec;

            public OzmaBlackHoleComponent(EncounterModule module) : base(module) { }

            public override void Reset()
            {
                _count = 0;
                _pendingCapture = false;
            }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(AidBlackHole);
            }

            public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                switch (cast.ActionId)
                {
                    case AidTransfigurationSphere1:
                    case AidTransfigurationSphere2:
                    case AidTransfigurationSphere3:
                        _pendingCapture = true;
                        _captureAtSec = nowSec;
                        _startSec = nowSec;
                        _endSec = nowSec + 9.1f;
                        break;
                    case AidBlackHole:
                        _count = 0;
                        _pendingCapture = false;
                        break;
                }
            }

            public override void Update(in EncounterWorldView world)
            {
                if (_pendingCapture)
                {
                    _pendingCapture = false;
                    _count = 0;
                    const float innerSq = 13.4f * 13.4f;
                    const float outerSq = 36.85f * 36.85f;
                    for (var i = 0; i < world.Actors.Length && _count < MaxBuffers; i++)
                    {
                        ref readonly var a = ref world.Actors[i];
                        if (a.DataId != OidBlackHoleBuffer)
                            continue;
                        var pos = a.PosXZ;
                        var dSq = Vector2.DistanceSquared(pos, ArenaCenter);
                        if (dSq >= innerSq && dSq <= outerSq && (int)pos.Y != 44)
                            _buffers[_count++] = pos;
                    }
                    if (_captureAtSec > 0f)
                        _endSec = _captureAtSec + 9.1f;
                }

                if (_count > 0 && world.NowSec > _endSec + 1.0f)
                    _count = 0;
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (_count == 0)
                    return;

                var selfPos = world.Player.PosXZ;
                var bestIdx = -1;
                var bestUncovered = false;
                var bestDistSq = float.MaxValue;

                for (var i = 0; i < _count; i++)
                {
                    var pos = _buffers[i];
                    var uncovered = true;
                    for (var j = 0; j < world.Party.Length; j++)
                    {
                        ref readonly var p = ref world.Party[j];
                        if (p.EntityId != 0UL && !p.IsDead && Vector2.DistanceSquared(p.PosXZ, pos) <= 4f)
                        {
                            uncovered = false;
                            break;
                        }
                    }
                    if (uncovered)
                    {
                        for (var j = 0; j < world.Actors.Length; j++)
                        {
                            ref readonly var p = ref world.Actors[j];
                            if (p.IsPlayer && p.EntityId != 0UL && !p.IsDead && Vector2.DistanceSquared(p.PosXZ, pos) <= 4f)
                            {
                                uncovered = false;
                                break;
                            }
                        }
                    }

                    var dSq = Vector2.DistanceSquared(selfPos, pos);
                    if ((uncovered && !bestUncovered) || (uncovered == bestUncovered && dSq < bestDistSq))
                    {
                        bestUncovered = uncovered;
                        bestDistSq = dSq;
                        bestIdx = i;
                    }
                }

                if (bestIdx >= 0)
                {
                    sink.SubmitGoal(new GoalHintSpec
                    {
                        Kind = GoalHintKind.SoakDisk,
                        TargetXZ = _buffers[bestIdx],
                        RadiusYalms = 2f,
                        TargetPartyMask = world.PlayerSlot >= 0 ? PartyBitMask.FromSlot(world.PlayerSlot) : PartyBitMask.All8,
                        Weight = 8f,
                        StartSec = _startSec,
                        EndSec = _endSec,
                        IsMandatory = true
                    });
                }
            }
        }

        private sealed class OzmaHolyComponent : EncounterComponent
        {
            private bool _active;
            private Vector2 _originXZ;
            private float _startSec;
            private float _endSec;

            public OzmaHolyComponent(EncounterModule module) : base(module) { }

            public override void Reset() => _active = false;

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(AidHoly);
            }

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId != AidHoly)
                    return;
                _active = true;
                _originXZ = caster.PosXZ;
                _startSec = nowSec;
                _endSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 4.0f;
            }

            public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == AidHoly)
                    _active = false;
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

                var mask = world.PlayerSlot >= 0 ? PartyBitMask.FromSlot(world.PlayerSlot) : PartyBitMask.All8;
                sink.SubmitKinematicsOverride(new KinematicsSpec
                {
                    Kind = KinematicsKind.Knockback,
                    OriginXZ = _originXZ,
                    DistanceYalms = 3f,
                    StartSec = _startSec,
                    EndSec = _endSec,
                    IsRadial = true,
                    ImmuneCanNegate = true,
                    TargetPartyMask = mask
                });

                if (!world.HasKnockbackImmunity(world.Player.EntityId) && world.HasPrimaryBoss)
                {
                    sink.SubmitHazard(HazardSpec.Donut(
                        world.PrimaryBoss.PosXZ, 21.5f, 80f, _startSec, _endSec,
                        id: 0xB4040001u, dangerWeight: 2f, actionId: AidHoly));
                }
            }
        }

        private sealed class OzmaShootingStarComponent : EncounterComponent
        {
            private const int MaxCasters = 6;
            private struct CasterEntry
            {
                public ulong EntityId;
                public Vector2 OriginXZ;
                public float StartSec;
                public float EndSec;
            }

            private readonly OzmaTransitionAttacksComponent _transitions;
            private readonly CasterEntry[] _casters = new CasterEntry[MaxCasters];
            private int _count;

            public OzmaShootingStarComponent(EncounterModule module, OzmaTransitionAttacksComponent transitions)
                : base(module)
            {
                _transitions = transitions;
            }

            public override void Reset()
            {
                Array.Clear(_casters, 0, _count);
                _count = 0;
            }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(AidShootingStar);
            }

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId != AidShootingStar || _count >= MaxCasters)
                    return;
                _casters[_count++] = new CasterEntry
                {
                    EntityId = caster.EntityId,
                    OriginXZ = caster.PosXZ,
                    StartSec = nowSec,
                    EndSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 5.0f
                };
            }

            public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId != AidShootingStar)
                    return;
                for (var i = _count - 1; i >= 0; i--)
                {
                    if (_casters[i].EntityId == caster.EntityId)
                        RemoveAt(i);
                }
            }

            public override void Update(in EncounterWorldView world)
            {
                for (var i = _count - 1; i >= 0; i--)
                {
                    if (world.NowSec > _casters[i].EndSec + 0.5f)
                        RemoveAt(i);
                }
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (_count == 0)
                    return;

                var selfPos = world.Player.PosXZ;
                var immune = world.HasKnockbackImmunity(world.Player.EntityId);
                var mask = world.PlayerSlot >= 0 ? PartyBitMask.FromSlot(world.PlayerSlot) : PartyBitMask.All8;
                var transitionShape = _transitions.FirstShape;
                var isDonut = transitionShape == OzmaTransitionShape.Donut;
                var isCircle = transitionShape == OzmaTransitionShape.Circle;

                for (var i = 0; i < _count; i++)
                {
                    ref readonly var c = ref _casters[i];
                    if (Vector2.DistanceSquared(selfPos, c.OriginXZ) > 26f * 26f)
                        continue;

                    sink.SubmitKinematicsOverride(new KinematicsSpec
                    {
                        Kind = KinematicsKind.Knockback,
                        OriginXZ = c.OriginXZ,
                        DistanceYalms = 8f,
                        StartSec = c.StartSec,
                        EndSec = c.EndSec,
                        IsRadial = true,
                        ImmuneCanNegate = true,
                        TargetPartyMask = mask
                    });

                    if (immune)
                        continue;

                    var deg1 = float.NaN;
                    var deg2 = float.NaN;
                    switch ((int)c.OriginXZ.X)
                    {
                        case -38:
                            if (!isDonut) deg1 = 60f;
                            if (!isCircle) deg2 = -120f;
                            break;
                        case -17:
                            if (!isDonut) deg1 = 180f;
                            if (!isCircle) deg2 = 0f;
                            break;
                        case 4:
                            if (!isDonut) deg1 = -60f;
                            if (!isCircle) deg2 = 120f;
                            break;
                    }

                    var hasGoal = false;
                    var bestPos = Vector2.Zero;
                    var bestDistSq = float.MaxValue;
                    if (!float.IsNaN(deg1))
                    {
                        var p = c.OriginXZ + MechanicsMath.DirectionFromFacing(deg1 * (MathF.PI / 180f)) * 2f;
                        var dSq = Vector2.DistanceSquared(selfPos, p);
                        if (dSq < bestDistSq)
                        {
                            bestDistSq = dSq;
                            bestPos = p;
                            hasGoal = true;
                        }
                    }
                    if (!float.IsNaN(deg2))
                    {
                        var p = c.OriginXZ + MechanicsMath.DirectionFromFacing(deg2 * (MathF.PI / 180f)) * 2f;
                        var dSq = Vector2.DistanceSquared(selfPos, p);
                        if (dSq < bestDistSq)
                        {
                            bestPos = p;
                            hasGoal = true;
                        }
                    }

                    if (hasGoal)
                    {
                        sink.SubmitGoal(new GoalHintSpec
                        {
                            Kind = GoalHintKind.PointAnchor,
                            TargetXZ = bestPos,
                            RadiusYalms = 1.5f,
                            TargetPartyMask = mask,
                            Weight = 7f,
                            StartSec = c.StartSec,
                            EndSec = c.EndSec,
                            IsMandatory = true
                        });
                    }
                }
            }

            private void RemoveAt(int index)
            {
                var remaining = _count - index - 1;
                if (remaining > 0)
                    Array.Copy(_casters, index + 1, _casters, index, remaining);
                _casters[--_count] = default;
            }
        }

        private sealed class OzmaSpheresComponent : EncounterComponent
        {
            public OzmaSpheresComponent(EncounterModule module) : base(module) { }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                var isTank = world.Player.Role == JobRole.Tank;
                var selfPos = world.Player.PosXZ;
                var hasTankOrb = false;
                var bestTankPos = Vector2.Zero;
                var bestTankDistSq = float.MaxValue;

                for (var i = 0; i < world.Actors.Length; i++)
                {
                    ref readonly var o = ref world.Actors[i];
                    if (o.DataId != OidOzmasphere || o.IsDead)
                        continue;

                    var dir = MechanicsMath.DirectionFromFacing(o.FacingRad);
                    if (isTank)
                    {
                        var soakPos = o.PosXZ + dir * 0.5f;
                        var dSq = Vector2.DistanceSquared(selfPos, soakPos);
                        if (dSq < bestTankDistSq)
                        {
                            bestTankDistSq = dSq;
                            bestTankPos = soakPos;
                            hasTankOrb = true;
                        }
                    }
                    else
                    {
                        var endPos = o.PosXZ + dir * 3f;
                        var id = 0xB4050000u ^ unchecked((uint)o.EntityId);
                        sink.SubmitHazard(new HazardSpec
                        {
                            Id = id,
                            Shape = HazardShape.Capsule,
                            OriginXZ = o.PosXZ,
                            SecondaryXZ = endPos,
                            Param1 = 6f,
                            TargetPartyMask = PartyBitMask.All8,
                            StartSec = world.NowSec,
                            EndSec = world.NowSec + 2f,
                            DangerWeight = 2f
                        });
                    }
                }

                if (hasTankOrb)
                {
                    sink.SubmitGoal(new GoalHintSpec
                    {
                        Kind = GoalHintKind.SoakDisk,
                        TargetXZ = bestTankPos,
                        RadiusYalms = 1f,
                        TargetPartyMask = world.PlayerSlot >= 0 ? PartyBitMask.FromSlot(world.PlayerSlot) : PartyBitMask.All8,
                        Weight = 6f,
                        StartSec = world.NowSec,
                        EndSec = world.NowSec + 2f,
                        IsMandatory = true
                    });
                    sink.SubmitCombatHint(new CombatHintSpec
                    {
                        Kind = CombatHintKind.Mitigation,
                        TargetEntityId = world.Player.EntityId,
                        TargetPartyMask = world.PlayerSlot >= 0 ? PartyBitMask.FromSlot(world.PlayerSlot) : PartyBitMask.All8,
                        ActionOrStatusId = 14242u,
                        TriggerAtSec = world.NowSec,
                        Severity = 3,
                        HintCode = "soak_orb"
                    });
                }
            }
        }

        private sealed class OzmaMeteorBaitComponent : EncounterComponent
        {
            private const int MaxSpreads = 8;
            private struct SpreadEntry
            {
                public ulong TargetId;
                public float StartSec;
                public float EndSec;
            }

            private readonly SpreadEntry[] _spreads = new SpreadEntry[MaxSpreads];
            private int _count;

            public OzmaMeteorBaitComponent(EncounterModule module) : base(module) { }

            public override void Reset()
            {
                Array.Clear(_spreads, 0, _count);
                _count = 0;
            }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedHeadmarkerId(IconMeteorBait);
                sink.RegisterOwnedActionId(AidMeteorImpact);
            }

            public override void OnEventIcon(in EncounterActor actor, uint iconId, ulong targetEntityId, float nowSec)
            {
                if (iconId != IconMeteorBait || targetEntityId == 0UL)
                    return;
                for (var i = 0; i < _count; i++)
                {
                    if (_spreads[i].TargetId == targetEntityId)
                    {
                        _spreads[i].StartSec = nowSec;
                        _spreads[i].EndSec = nowSec + 8.9f;
                        return;
                    }
                }
                if (_count < MaxSpreads)
                    _spreads[_count++] = new SpreadEntry { TargetId = targetEntityId, StartSec = nowSec, EndSec = nowSec + 8.9f };
            }

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == AidMeteorImpact)
                    Reset();
            }

            public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == AidMeteorImpact)
                    Reset();
            }

            public override void Update(in EncounterWorldView world)
            {
                for (var i = _count - 1; i >= 0; i--)
                {
                    if (world.NowSec > _spreads[i].EndSec + 0.2f)
                        RemoveAt(i);
                }
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                var selfId = world.Player.EntityId;
                for (var i = 0; i < _count; i++)
                {
                    ref readonly var s = ref _spreads[i];
                    if (s.TargetId == selfId)
                        continue;
                    if (!world.TryFindActor(s.TargetId, out var target) || target.IsDead)
                        continue;
                    sink.SubmitHazard(HazardSpec.Circle(
                        target.PosXZ, 18f, s.StartSec, s.EndSec,
                        HazardCertainty.AllyOwnedDynamic, s.TargetId,
                        IconMeteorBait ^ unchecked((uint)s.TargetId), dangerWeight: 2f, actionId: AidMeteorImpact));
                }
            }

            private void RemoveAt(int index)
            {
                var remaining = _count - index - 1;
                if (remaining > 0)
                    Array.Copy(_spreads, index + 1, _spreads, index, remaining);
                _spreads[--_count] = default;
            }
        }

        private sealed class OzmaMeteorStackComponent : EncounterComponent
        {
            private bool _active;
            private ulong _targetId;
            private float _startSec;
            private float _endSec;

            public OzmaMeteorStackComponent(EncounterModule module) : base(module) { }

            public override void Reset()
            {
                _active = false;
                _targetId = 0UL;
            }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedHeadmarkerId(IconMeteorStack);
                sink.RegisterOwnedActionId(AidMeteor);
            }

            public override void OnEventIcon(in EncounterActor actor, uint iconId, ulong targetEntityId, float nowSec)
            {
                if (iconId != IconMeteorStack || targetEntityId == 0UL)
                    return;
                _active = true;
                _targetId = targetEntityId;
                _startSec = nowSec;
                _endSec = nowSec + 5.1f;
            }

            public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == AidMeteor)
                    Reset();
            }

            public override void Update(in EncounterWorldView world)
            {
                if (_active && world.NowSec > _endSec + 1.0f)
                    Reset();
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
                    Weight = 6f,
                    StartSec = _startSec,
                    EndSec = _endSec,
                    IsMandatory = true
                });
            }
        }

        private sealed class OzmaAccelerationBombComponent : EncounterComponent
        {
            private bool _active;
            private float _expireAtSec;

            public OzmaAccelerationBombComponent(EncounterModule module) : base(module) { }

            public override void Reset()
            {
                _active = false;
                _expireAtSec = 0f;
            }

            public override void OnStatusGain(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
            {
                if (!actor.IsPlayer || status.StatusId != SidAccelerationBomb)
                    return;
                _active = true;
                _expireAtSec = nowSec + MathF.Max(0.5f, status.RemainingSec);
            }

            public override void OnStatusLose(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
            {
                if (actor.IsPlayer && status.StatusId == SidAccelerationBomb)
                    Reset();
            }

            public override void Update(in EncounterWorldView world)
            {
                if (_active && world.NowSec > _expireAtSec + 0.1f)
                    Reset();
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (!_active)
                    return;

                var remaining = _expireAtSec - world.NowSec;
                if (remaining > 3.1f)
                    return;

                sink.SubmitKinematicsOverride(new KinematicsSpec
                {
                    Kind = KinematicsKind.Acceleration,
                    OriginXZ = world.Player.PosXZ,
                    StartSec = MathF.Max(world.NowSec, _expireAtSec - 3f),
                    EndSec = _expireAtSec,
                    TargetPartyMask = world.PlayerSlot >= 0 ? PartyBitMask.FromSlot(world.PlayerSlot) : PartyBitMask.All8
                });
            }
        }

        private sealed class OzmaUrolithPriorityComponent : EncounterComponent
        {
            public OzmaUrolithPriorityComponent(EncounterModule module) : base(module) { }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                for (var i = 0; i < world.Actors.Length; i++)
                {
                    ref readonly var a = ref world.Actors[i];
                    if (a.DataId != OidArsenalUrolith || a.IsDead || !a.IsTargetable)
                        continue;

                    sink.SubmitPriorityTarget(new PriorityTargetSpec
                    {
                        EntityId = a.EntityId,
                        DataId = a.DataId,
                        Kind = PriorityTargetKind.FocusAdd,
                        Priority = 10,
                        ReasonCode = "arsenal_urolith"
                    });
                }
            }
        }
    }
}
