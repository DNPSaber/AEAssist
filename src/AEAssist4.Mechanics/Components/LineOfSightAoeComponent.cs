using System.Numerics;

namespace AEAssist4.Mechanics;

/// <summary>视线遮挡体存活状态过滤策略。</summary>
public enum LineOfSightBlockerFilter : byte
{
    /// <summary>仅存活实体（默认，兼容既有石柱/岩石/冰柱机制）。</summary>
    AliveOnly = 0,
    /// <summary>优先已阵亡或不可选中实体（如石化后的小怪尸体），若场上无符合者再回退至全部匹配实体。</summary>
    PreferDeadOrUntargetable = 1,
    /// <summary>同时纳入存活与已阵亡的匹配实体。</summary>
    Any = 2
}

/// <summary>
/// 视线遮挡（LoS）掩体 AoE 组件（零堆分配）：支持径向与矩形阴影、动态存活遮挡体 DataId 列表、
/// 可选 AnimState1/AnimState2/EventState 排除过滤与 MapEffect 门控。
/// </summary>
public sealed class LineOfSightAoeComponent : EncounterComponent
{
    /// <summary>最大并发活跃视线遮挡施法槽位数。</summary>
    public const int MaxActiveCasts = 16;

    private struct ActiveCast
    {
        public ulong CasterId;
        public Vector2 OriginXZ;
        public float FacingRad;
        public float StartSec;
        public float EndSec;
    }

    private readonly uint[] _blockerDataIds;
    private readonly LineOfSightSegmentBlocker[] _segmentBlockers;
    private readonly byte? _excludeAnimState1;
    private readonly byte? _excludeAnimState2;
    private readonly byte? _excludeEventState;
    private readonly byte? _gateMapEffectIndex;
    private readonly uint? _gateMapEffectState;
    private readonly float _defaultDurationSec;
    private readonly float _halfWidthYalms;
    private readonly float _dangerWeight;
    private readonly bool _safeInsideHitbox;
    private readonly bool _blockersImpassable;
    private readonly float _blockerShadowRadiusScale;
    private readonly LineOfSightMode _mode;
    private readonly LineOfSightBlockerFilter _blockerFilter;

    private readonly ActiveCast[] _casts = new ActiveCast[MaxActiveCasts];
    private int _count;
    private bool _mapEffectGateOpen;

    /// <summary>构造视线遮挡 AoE 组件。</summary>
    public LineOfSightAoeComponent(
        EncounterModule module,
        uint actionId,
        float maxRangeYalms,
        uint[] blockerDataIds,
        LineOfSightMode mode = LineOfSightMode.Radial,
        float halfWidthYalms = 0f,
        bool safeInsideHitbox = false,
        bool blockersImpassable = true,
        byte? excludeAnimState1 = null,
        byte? excludeAnimState2 = null,
        byte? excludeEventState = null,
        byte? gateMapEffectIndex = null,
        uint? gateMapEffectState = null,
        float defaultDurationSec = 7f,
        float dangerWeight = 6f,
        LineOfSightSegmentBlocker[]? segmentBlockers = null,
        float blockerShadowRadiusScale = 1f,
        LineOfSightBlockerFilter blockerFilter = LineOfSightBlockerFilter.AliveOnly)
        : base(module)
    {
        ActionId = actionId;
        MaxRangeYalms = MathF.Max(1f, maxRangeYalms);
        _blockerDataIds = blockerDataIds ?? [];
        _segmentBlockers = segmentBlockers ?? [];
        _mode = mode;
        _halfWidthYalms = halfWidthYalms;
        _safeInsideHitbox = safeInsideHitbox;
        _blockersImpassable = blockersImpassable;
        _excludeAnimState1 = excludeAnimState1;
        _excludeAnimState2 = excludeAnimState2;
        _excludeEventState = excludeEventState;
        _gateMapEffectIndex = gateMapEffectIndex;
        _gateMapEffectState = gateMapEffectState;
        _defaultDurationSec = MathF.Max(0.5f, defaultDurationSec);
        _dangerWeight = dangerWeight > 0f ? dangerWeight : 6f;
        _blockerShadowRadiusScale = blockerShadowRadiusScale is > 0f and <= 1f ? blockerShadowRadiusScale : 1f;
        _blockerFilter = blockerFilter;
        _mapEffectGateOpen = !gateMapEffectIndex.HasValue;
    }

    /// <summary>触发动作 ID。</summary>
    public uint ActionId { get; }
    /// <summary>最大射程（yalms）。</summary>
    public float MaxRangeYalms { get; }
    /// <summary>当前是否处于激活读条期。</summary>
    public bool IsCastActive => _count > 0;
    /// <summary>当前活跃视线遮挡施法槽位数。</summary>
    public int ActiveCount => _count;

    /// <inheritdoc />
    public override void Reset()
    {
        Array.Clear(_casts, 0, _count);
        _count = 0;
        _mapEffectGateOpen = !_gateMapEffectIndex.HasValue;
    }

    /// <inheritdoc />
    public override void RegisterOwnedIds(IMechanicSink sink)
    {
        if (ActionId != 0u)
            sink.RegisterOwnedActionId(ActionId);
    }

    /// <inheritdoc />
    public override void OnMapEffect(in MapEffectEvent mapEffect)
    {
        if (_gateMapEffectIndex is { } idx && mapEffect.Index == idx)
            _mapEffectGateOpen = !_gateMapEffectState.HasValue || mapEffect.State == _gateMapEffectState.Value;
    }

    /// <inheritdoc />
    public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
    {
        if (cast.ActionId != ActionId)
            return;

        var originXZ = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
        var facingRad = cast.RotationRad;
        var endSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + _defaultDurationSec;
        var startSec = MathF.Max(nowSec, endSec - 0.35f);

        if (caster.EntityId != 0UL)
        {
            for (var i = 0; i < _count; i++)
            {
                if (_casts[i].CasterId == caster.EntityId)
                {
                    _casts[i] = new ActiveCast
                    {
                        CasterId = caster.EntityId,
                        OriginXZ = originXZ,
                        FacingRad = facingRad,
                        StartSec = startSec,
                        EndSec = endSec
                    };
                    return;
                }
            }
        }

        var entry = new ActiveCast
        {
            CasterId = caster.EntityId,
            OriginXZ = originXZ,
            FacingRad = facingRad,
            StartSec = startSec,
            EndSec = endSec
        };

        if (_count < MaxActiveCasts)
        {
            _casts[_count++] = entry;
            return;
        }

        // 槽位已满时覆盖最早结束的一条，避免丢失最新波次。
        var earliestIdx = FindEarliestEndIndex();
        _casts[earliestIdx] = entry;
    }

    /// <inheritdoc />
    public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
    {
        if (cast.ActionId == ActionId)
            RemoveCastsByCaster(caster.EntityId);
    }

    /// <inheritdoc />
    public override void OnCastCancelled(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
    {
        if (cast.ActionId == ActionId)
            RemoveCastsByCaster(caster.EntityId);
    }

    /// <inheritdoc />
    public override void OnActorDeath(in EncounterActor actor, float nowSec)
    {
        if (actor.EntityId != 0UL)
            RemoveCastsByCaster(actor.EntityId);
    }

    /// <inheritdoc />
    public override void OnActorDestroyed(in EncounterActor actor, float nowSec)
    {
        if (actor.EntityId != 0UL)
            RemoveCastsByCaster(actor.EntityId);
    }

    /// <inheritdoc />
    public override void Update(in EncounterWorldView world)
    {
        for (var i = _count - 1; i >= 0; i--)
        {
            ref var c = ref _casts[i];
            EncounterActor actor = default;
            var hasLiveCaster = c.CasterId != 0UL && world.TryFindActor(c.CasterId, out actor);
            var stillCastingSame = hasLiveCaster && actor.IsCasting && actor.CastActionId == ActionId;

            if (stillCastingSame)
            {
                var resolveRemainingSec = actor.ResolveRemainingSecOrCast;
                if (resolveRemainingSec > 0.05f)
                {
                    var liveEnd = world.NowSec + resolveRemainingSec;
                    if (liveEnd > c.EndSec)
                    {
                        c.EndSec = liveEnd;
                        c.StartSec = MathF.Max(world.NowSec, liveEnd - 0.35f);
                    }
                }
                else if (world.NowSec >= c.EndSec)
                {
                    c.EndSec = world.NowSec + 0.25f;
                }
            }

            if (hasLiveCaster && actor.IsDead)
            {
                RemoveAt(i);
                continue;
            }

            if (world.NowSec > c.EndSec + 0.15f && !stillCastingSame)
                RemoveAt(i);
        }
    }

    /// <inheritdoc />
    public override void Emit(in EncounterWorldView world, IMechanicSink sink)
    {
        if (_count == 0)
            return;

        // 配置了 MapEffect 掩体生成门控但门控尚未打开时（例如阿蒙冰柱落地前的空窗），不提前发射零掩体必死 AoE 避免误报 Unavoidable 与白交疾跑。
        if (_gateMapEffectIndex.HasValue && !_mapEffectGateOpen)
            return;

        var blockers = default(LineOfSightBlockerBuffer16);
        byte blockerCount = 0;
        var segBlockers = default(LineOfSightSegmentBlockerBuffer8);
        byte segBlockerCount = 0;

        if (_mapEffectGateOpen)
        {
            if (_blockerFilter == LineOfSightBlockerFilter.AliveOnly)
            {
                for (var i = 0; i < world.Actors.Length && blockerCount < LineOfSightShelterSpec.MaxBlockers; i++)
                {
                    ref readonly var actor = ref world.Actors[i];
                    if (!ObstacleProtectionHelper.MatchesProtectedActor(
                        in actor, _blockerDataIds, _excludeAnimState1, _excludeAnimState2, _excludeEventState))
                    {
                        continue;
                    }

                    blockers[blockerCount++] = new LineOfSightBlocker(actor.PosXZ, actor.HitboxRadius > 0.1f ? actor.HitboxRadius : 1.0f);
                }
            }
            else if (_blockerFilter == LineOfSightBlockerFilter.PreferDeadOrUntargetable)
            {
                for (var i = 0; i < world.Actors.Length && blockerCount < LineOfSightShelterSpec.MaxBlockers; i++)
                {
                    ref readonly var actor = ref world.Actors[i];
                    if ((!actor.IsDead && actor.IsTargetable)
                        || !MatchesBlockerActorIgnoreDead(in actor, _blockerDataIds, _excludeAnimState1, _excludeAnimState2, _excludeEventState))
                    {
                        continue;
                    }

                    blockers[blockerCount++] = new LineOfSightBlocker(actor.PosXZ, actor.HitboxRadius > 0.1f ? actor.HitboxRadius : 1.0f);
                }

                if (blockerCount == 0)
                {
                    for (var i = 0; i < world.Actors.Length && blockerCount < LineOfSightShelterSpec.MaxBlockers; i++)
                    {
                        ref readonly var actor = ref world.Actors[i];
                        if (!MatchesBlockerActorIgnoreDead(in actor, _blockerDataIds, _excludeAnimState1, _excludeAnimState2, _excludeEventState))
                            continue;

                        blockers[blockerCount++] = new LineOfSightBlocker(actor.PosXZ, actor.HitboxRadius > 0.1f ? actor.HitboxRadius : 1.0f);
                    }
                }
            }
            else
            {
                for (var i = 0; i < world.Actors.Length && blockerCount < LineOfSightShelterSpec.MaxBlockers; i++)
                {
                    ref readonly var actor = ref world.Actors[i];
                    if (!MatchesBlockerActorIgnoreDead(in actor, _blockerDataIds, _excludeAnimState1, _excludeAnimState2, _excludeEventState))
                        continue;

                    blockers[blockerCount++] = new LineOfSightBlocker(actor.PosXZ, actor.HitboxRadius > 0.1f ? actor.HitboxRadius : 1.0f);
                }
            }

            var segLimit = Math.Min(_segmentBlockers.Length, LineOfSightShelterSpec.MaxSegmentBlockers);
            for (var i = 0; i < segLimit; i++)
                segBlockers[segBlockerCount++] = _segmentBlockers[i];
        }

        // 按 EndSec 升序做零分配插入排序，确保首波 ID 兼容 ActionId 且最早波次优先发射。
        Span<int> order = stackalloc int[MaxActiveCasts];
        for (var i = 0; i < _count; i++)
            order[i] = i;
        for (var i = 1; i < _count; i++)
        {
            var key = order[i];
            var keyEnd = _casts[key].EndSec;
            var j = i - 1;
            while (j >= 0 && _casts[order[j]].EndSec > keyEnd)
            {
                order[j + 1] = order[j];
                j--;
            }
            order[j + 1] = key;
        }

        Span<bool> consumed = stackalloc bool[MaxActiveCasts];
        var waveIndex = 0u;
        for (var o = 0; o < _count; o++)
        {
            if (consumed[o])
                continue;

            consumed[o] = true;
            ref readonly var rep = ref _casts[order[o]];
            var originXZ = rep.OriginXZ;
            var facingRad = rep.FacingRad;
            var startSec = rep.StartSec;
            var endSec = rep.EndSec;
            var ownerId = rep.CasterId;
            var rectDir = _mode == LineOfSightMode.Rect && _halfWidthYalms <= 0f
                ? HazardPrimitive.DirectionFromFacing(facingRad)
                : Vector2.Zero;

            for (var j = o + 1; j < _count; j++)
            {
                if (consumed[j])
                    continue;

                ref readonly var other = ref _casts[order[j]];
                if (!CanMergeWave(originXZ, facingRad, endSec, rectDir, in other))
                    continue;

                consumed[j] = true;
                // 若同波平行平面波存在更靠后的原点，取更靠后者以覆盖完整射程。
                if (_mode == LineOfSightMode.Rect && _halfWidthYalms <= 0f
                    && Vector2.Dot(other.OriginXZ - originXZ, rectDir) < 0f)
                {
                    originXZ = other.OriginXZ;
                }
                if (other.StartSec < startSec)
                    startSec = other.StartSec;
                if (other.EndSec > endSec)
                    endSec = other.EndSec;
            }

            var specId = waveIndex == 0u ? ActionId : ActionId ^ (waveIndex * 2654435761u);
            var spec = new LineOfSightShelterSpec
            {
                Id = specId,
                ActionId = ActionId,
                Mode = _mode,
                OriginXZ = originXZ,
                MaxRangeYalms = MaxRangeYalms,
                FacingRad = facingRad,
                HalfWidthYalms = _halfWidthYalms,
                StartSec = startSec,
                EndSec = endSec,
                SafeInsideHitbox = _safeInsideHitbox,
                BlockersImpassable = _blockersImpassable,
                BlockerShadowRadiusScale = _blockerShadowRadiusScale,
                DangerWeight = _dangerWeight,
                OwnerEntityId = ownerId,
                TargetPartyMask = PartyBitMask.All8,
                Blockers = blockers,
                BlockerCount = blockerCount,
                SegmentBlockers = segBlockers,
                SegmentBlockerCount = segBlockerCount
            };
            sink.SubmitLineOfSightShelter(in spec);
            waveIndex++;
        }
    }

    private bool CanMergeWave(Vector2 repOrigin, float repFacing, float repEndSec, Vector2 rectDir, in ActiveCast other)
    {
        if (MathF.Abs(other.EndSec - repEndSec) > 0.35f)
            return false;
        if (MathF.Abs(MechanicsMath.AngleDelta(repFacing, other.FacingRad)) > 0.05f)
            return false;

        if (_mode == LineOfSightMode.Rect && _halfWidthYalms <= 0f)
            return MathF.Abs(Vector2.Dot(other.OriginXZ - repOrigin, rectDir)) <= 2.0f;

        return Vector2.DistanceSquared(other.OriginXZ, repOrigin) <= 0.25f;
    }

    private void RemoveCastsByCaster(ulong casterId)
    {
        if (_count == 0)
            return;

        // 配置了 MapEffect 掩体生成门控但门控尚未打开时（例如阿蒙冰柱落地前的空窗），不提前发射零掩体必死 AoE 避免误报 Unavoidable 与白交疾跑。
        if (_gateMapEffectIndex.HasValue && !_mapEffectGateOpen)
            return;

        if (casterId != 0UL)
        {
            for (var i = _count - 1; i >= 0; i--)
            {
                if (_casts[i].CasterId == casterId)
                    RemoveAt(i);
            }
            return;
        }

        // 兼容无实体 ID 的合成测试桩：优先移除 CasterId==0 的槽位，否则仅移除最早结束的单条。
        var removedZero = false;
        for (var i = _count - 1; i >= 0; i--)
        {
            if (_casts[i].CasterId == 0UL)
            {
                RemoveAt(i);
                removedZero = true;
            }
        }
        if (!removedZero && _count > 0)
            RemoveAt(FindEarliestEndIndex());
    }

    private int FindEarliestEndIndex()
    {
        var earliestIdx = 0;
        var earliestEnd = _casts[0].EndSec;
        for (var i = 1; i < _count; i++)
        {
            if (_casts[i].EndSec < earliestEnd)
            {
                earliestEnd = _casts[i].EndSec;
                earliestIdx = i;
            }
        }
        return earliestIdx;
    }

    private static bool MatchesBlockerActorIgnoreDead(
        in EncounterActor actor,
        uint[] dataIds,
        byte? excludeAnimState1,
        byte? excludeAnimState2,
        byte? excludeEventState)
    {
        if (actor.DataId == 0u)
            return false;
        if (excludeAnimState1 is { } a1 && actor.AnimState1 == a1)
            return false;
        if (excludeAnimState2 is { } a2 && actor.AnimState2 == a2)
            return false;
        if (excludeEventState is { } es && actor.EventState == es)
            return false;

        for (var i = 0; i < dataIds.Length; i++)
        {
            if (dataIds[i] == actor.DataId)
                return true;
        }
        return false;
    }

    private void RemoveAt(int index)
    {
        var remaining = _count - index - 1;
        if (remaining > 0)
            Array.Copy(_casts, index + 1, _casts, index, remaining);
        _casts[--_count] = default;
    }
}
