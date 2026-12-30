using System.Numerics;

namespace AEAssist4.Mechanics;

/// <summary>简单 AoE 原点来源策略。</summary>
public enum AoeOriginSource : byte
{
    /// <summary>施法者自身坐标。</summary>
    SourceActor = 0,
    /// <summary>咏唱地面目标坐标（未提供时回退至施法者坐标）。</summary>
    CastLocation = 1,
    /// <summary>咏唱目标实体坐标。</summary>
    TargetActor = 2
}

/// <summary>
/// 通用简单 AoE 组件（零堆分配）：支持 Circle/Donut/Cone/Rect/Cross/DonutSector/Capsule/ChargeRect，
/// 可选门控 ActionId（如 Rush 结束前抑制后续重叠矩形）以及 FIFO 延迟队列（如冲锋连击）。
/// </summary>
public sealed class SimpleAoeComponent : EncounterComponent
{
    /// <summary>最大并发活跃 AoE 槽位数。</summary>
    public const int MaxActiveCasts = 32;

    private const int MaxFutureSteps = 2;
    private const float DelayedEventCastStaleTimeoutSec = 6.0f;
    private const float EventCastClearDedupWindowSec = 0.15f;

    private struct ActiveCast
    {
        public ulong CasterId;
        public ulong TargetId;
        public uint HazardId;
        public Vector2 OriginXZ;
        public Vector2 SecondaryXZ;
        public float FacingRad;
        public float LengthOverride;
        public float StartSec;
        public float EndSec;
        public float ActivateAtSec;
        public bool IsDelayedQueueItem;
        public bool TargetOriginResolved;
    }

    private readonly ActiveCast[] _casts = new ActiveCast[MaxActiveCasts];
    private int _count;
    private uint _nextSeq = 1u;
    private readonly uint[] _gateActiveActionIds;
    private int _gateActiveCount;
    private readonly float _delayAfterCastSec;
    private readonly float _staggerStepSec;
    private readonly uint _clearOnEventCastActionId;
    private readonly int _maxCasts;
    private readonly float _riskyWithSecondsLeft;
    private readonly int _maxRisky;
    private float _lastClearEventSec = float.NegativeInfinity;

    /// <summary>构造通用简单 AoE 组件。</summary>
    public SimpleAoeComponent(
        EncounterModule module,
        uint actionId,
        HazardShape shape,
        float param1,
        float param2 = 0f,
        float param3 = 0f,
        AoeOriginSource originSource = AoeOriginSource.CastLocation,
        bool isChargeRect = false,
        float facingOffsetRad = 0f,
        float defaultDurationSec = 4f,
        float dangerWeight = 1f,
        uint[]? gateWhileCastingActionIds = null,
        float delayAfterCastSec = 0f,
        float staggerStepSec = 0f,
        uint clearOnEventCastActionId = 0u,
        bool followSourceActor = false,
        int maxCasts = MaxActiveCasts,
        float riskyWithSecondsLeft = 0f,
        int maxRisky = MaxActiveCasts)
        : base(module)
    {
        ActionId = actionId;
        Shape = isChargeRect ? HazardShape.Rect : shape;
        Param1 = MathF.Max(0f, param1);
        Param2 = MathF.Max(0f, param2);
        Param3 = MathF.Max(0f, param3);
        OriginSource = originSource;
        IsChargeRect = isChargeRect;
        FacingOffsetRad = facingOffsetRad;
        DefaultDurationSec = MathF.Max(0.1f, defaultDurationSec);
        DangerWeight = dangerWeight > 0f ? dangerWeight : 1f;
        _gateActiveActionIds = gateWhileCastingActionIds ?? [];
        _delayAfterCastSec = MathF.Max(0f, delayAfterCastSec);
        _staggerStepSec = MathF.Max(0f, staggerStepSec);
        _clearOnEventCastActionId = clearOnEventCastActionId;
        FollowSourceActor = followSourceActor;
        _maxCasts = Math.Clamp(maxCasts, 1, MaxActiveCasts);
        _riskyWithSecondsLeft = MathF.Max(0f, riskyWithSecondsLeft);
        _maxRisky = Math.Clamp(maxRisky, 1, MaxActiveCasts);
    }

    /// <summary>触发动作 ID。</summary>
    public uint ActionId { get; }
    /// <summary>危险形状。</summary>
    public HazardShape Shape { get; }
    /// <summary>主尺寸（半径/外径/长度）。</summary>
    public float Param1 { get; }
    /// <summary>次尺寸（内径/半角弧度/半宽）。</summary>
    public float Param2 { get; }
    /// <summary>第三尺寸（后向长度）。</summary>
    public float Param3 { get; }
    /// <summary>原点来源。</summary>
    public AoeOriginSource OriginSource { get; }
    /// <summary>是否为冲锋动态长度矩形（从施法者指向 CastLocation）。</summary>
    public bool IsChargeRect { get; }
    /// <summary>朝向偏移弧度。</summary>
    public float FacingOffsetRad { get; }
    /// <summary>默认持续秒数。</summary>
    public float DefaultDurationSec { get; }
    /// <summary>危险权重。</summary>
    public float DangerWeight { get; }
    /// <summary>是否实时跟随施法者坐标与朝向。</summary>
    public bool FollowSourceActor { get; }
    /// <summary>当前活跃 AoE 数量。</summary>
    public int ActiveCount => _count;

    /// <inheritdoc />
    public override void Reset()
    {
        Array.Clear(_casts, 0, _count);
        _count = 0;
        _gateActiveCount = 0;
        _nextSeq = 1u;
        _lastClearEventSec = float.NegativeInfinity;
    }

    /// <inheritdoc />
    public override void RegisterOwnedIds(IMechanicSink sink)
    {
        if (ActionId != 0u)
            sink.RegisterOwnedActionId(ActionId);
        if (_clearOnEventCastActionId != 0u)
            sink.RegisterOwnedActionId(_clearOnEventCastActionId);
    }

    /// <inheritdoc />
    public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
    {
        if (IsGateAction(cast.ActionId))
            _gateActiveCount++;

        if (cast.ActionId != ActionId || _count >= MaxActiveCasts)
            return;

        var startPos = caster.PosXZ;
        var castLoc = cast.HasLocation ? cast.LocationXZ : startPos;
        var targetId = cast.TargetEntityId != 0UL ? cast.TargetEntityId : caster.CastTargetId;
        var origin = IsChargeRect
            ? startPos
            : (OriginSource is AoeOriginSource.CastLocation or AoeOriginSource.TargetActor ? castLoc : startPos);
        var facing = cast.RotationRad + FacingOffsetRad;
        var lengthOverride = Param1;

        if (IsChargeRect)
        {
            var delta = castLoc - startPos;
            var dist = delta.Length();
            if (dist > 0.1f)
            {
                facing = MechanicsMath.FacingFromDirection(delta) + FacingOffsetRad;
                lengthOverride = dist;
            }
        }

        var castEnd = cast.EndSec > nowSec ? cast.EndSec : nowSec + DefaultDurationSec;
        var isDelayed = _delayAfterCastSec > 0f || _clearOnEventCastActionId != 0u;
        var queueIndex = isDelayed ? _count : 0;
        var activateAt = isDelayed ? castEnd + _delayAfterCastSec + (_staggerStepSec * queueIndex) : castEnd;
        var endAt = isDelayed ? activateAt + 0.5f : castEnd;
        var startAt = isDelayed ? MathF.Max(nowSec, activateAt - 0.35f) : MathF.Max(nowSec, castEnd - 0.35f);

        var id = ActionId ^ (_nextSeq++ * 2654435761u);
        _casts[_count++] = new ActiveCast
        {
            CasterId = caster.EntityId,
            TargetId = targetId,
            HazardId = id,
            OriginXZ = origin,
            SecondaryXZ = castLoc,
            FacingRad = facing,
            LengthOverride = lengthOverride,
            StartSec = startAt,
            ActivateAtSec = activateAt,
            EndSec = endAt,
            IsDelayedQueueItem = isDelayed,
            TargetOriginResolved = false
        };
    }

    /// <inheritdoc />
    public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
    {
        if (IsGateAction(cast.ActionId) && _gateActiveCount > 0)
            _gateActiveCount--;

        if (cast.ActionId != ActionId || _clearOnEventCastActionId != 0u || _delayAfterCastSec > 0f)
            return;

        RemoveCastsByCaster(caster.EntityId);
    }

    /// <inheritdoc />
    public override void OnCastCancelled(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
    {
        if (IsGateAction(cast.ActionId) && _gateActiveCount > 0)
            _gateActiveCount--;

        if (cast.ActionId != ActionId)
            return;

        RemoveCastsByCaster(caster.EntityId);
    }

    /// <inheritdoc />
    public override void OnActorDeath(in EncounterActor actor, float nowSec) => RemoveNonDelayedCastsByCaster(actor.EntityId);

    /// <inheritdoc />
    public override void OnActorDestroyed(in EncounterActor actor, float nowSec) => RemoveNonDelayedCastsByCaster(actor.EntityId);

    private void RemoveCastsByCaster(ulong casterId)
    {
        for (var i = _count - 1; i >= 0; i--)
        {
            if (_casts[i].CasterId == casterId)
                RemoveAt(i);
        }
    }

    private void RemoveNonDelayedCastsByCaster(ulong casterId)
    {
        for (var i = _count - 1; i >= 0; i--)
        {
            if (!_casts[i].IsDelayedQueueItem && _casts[i].CasterId == casterId)
                RemoveAt(i);
        }
    }

    /// <inheritdoc />
    public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
    {
        if (_clearOnEventCastActionId == 0u || cast.ActionId != _clearOnEventCastActionId || _count <= 0)
            return;

        // 同一波次多目标结算会产生同刻多条 ActionEffect；按短时间窗去重防止单波误弹多个队列项。
        if (nowSec - _lastClearEventSec < EventCastClearDedupWindowSec)
            return;
        _lastClearEventSec = nowSec;
        RemoveAt(0);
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

            if (!c.IsDelayedQueueItem && stillCastingSame)
            {
                if (actor.CastRemainingSec > 0.05f)
                {
                    var liveEnd = world.NowSec + actor.CastRemainingSec;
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

            if (!c.IsDelayedQueueItem && hasLiveCaster && actor.IsDead)
            {
                RemoveAt(i);
                continue;
            }

            if (c.IsDelayedQueueItem && _clearOnEventCastActionId != 0u)
            {
                if (world.NowSec > MathF.Max(c.EndSec, c.ActivateAtSec) + DelayedEventCastStaleTimeoutSec && !stillCastingSame)
                {
                    RemoveAt(i);
                    continue;
                }
            }
            else if (world.NowSec > c.EndSec + 0.15f && !stillCastingSame)
            {
                RemoveAt(i);
                continue;
            }

            if (OriginSource == AoeOriginSource.TargetActor && (FollowSourceActor || !c.TargetOriginResolved))
            {
                var resolvedTargetId = hasLiveCaster && actor.CastTargetId != 0UL ? actor.CastTargetId : c.TargetId;
                if (resolvedTargetId != 0UL && world.TryFindActor(resolvedTargetId, out var tgt))
                {
                    c.OriginXZ = tgt.PosXZ;
                    c.TargetId = resolvedTargetId;
                    c.TargetOriginResolved = true;
                }
            }
            else if (FollowSourceActor && hasLiveCaster && OriginSource == AoeOriginSource.SourceActor)
            {
                c.OriginXZ = actor.PosXZ;
                c.FacingRad = actor.FacingRad + FacingOffsetRad;
            }
        }
    }

    /// <inheritdoc />
    public override void Emit(in EncounterWorldView world, IMechanicSink sink)
    {
        if (_count == 0 || _gateActiveCount > 0)
            return;

        var earliestStartSec = float.PositiveInfinity;
        if (_count > 1)
        {
            for (var i = 0; i < _count; i++)
            {
                if (_casts[i].IsDelayedQueueItem && _casts[i].EndSec > world.NowSec && _casts[i].StartSec < earliestStartSec)
                    earliestStartSec = _casts[i].StartSec;
            }
        }

        var futureEmitted = 0;
        var emittedRisky = 0;
        var emittedCount = Math.Min(_count, _maxCasts);
        for (var i = 0; i < emittedCount; i++)
        {
            ref readonly var c = ref _casts[i];
            var isWithinRiskyWindow = _riskyWithSecondsLeft <= 0f || (c.EndSec - world.NowSec) <= _riskyWithSecondsLeft;
            var isRisky = isWithinRiskyWindow && emittedRisky < _maxRisky;
            if (!isRisky)
                continue;
            emittedRisky++;

            var spec = Shape switch
            {
                HazardShape.Circle => HazardSpec.Circle(c.OriginXZ, Param1, c.StartSec, c.EndSec, ownerEntityId: c.CasterId, id: c.HazardId, dangerWeight: DangerWeight, actionId: ActionId),
                HazardShape.Donut => HazardSpec.Donut(c.OriginXZ, Param2, Param1, c.StartSec, c.EndSec, ownerEntityId: c.CasterId, id: c.HazardId, dangerWeight: DangerWeight, actionId: ActionId),
                HazardShape.Cone => HazardSpec.Cone(c.OriginXZ, c.FacingRad, Param1, Param2, c.StartSec, c.EndSec, ownerEntityId: c.CasterId, id: c.HazardId, dangerWeight: DangerWeight, actionId: ActionId),
                HazardShape.DonutSector => new HazardSpec
                {
                    Id = c.HazardId, ActionId = ActionId, Shape = HazardShape.DonutSector, Certainty = HazardCertainty.DeterministicStatic,
                    OriginXZ = c.OriginXZ, FacingRad = c.FacingRad, Param1 = Param1, Param2 = Param2, Param3 = Param3,
                    OwnerEntityId = c.CasterId, TargetPartyMask = PartyBitMask.All8,
                    StartSec = c.StartSec, EndSec = c.EndSec, DangerWeight = DangerWeight
                },
                HazardShape.Rect => HazardSpec.Rect(c.OriginXZ, c.FacingRad, c.LengthOverride, Param2, c.StartSec, c.EndSec, Param3, ownerEntityId: c.CasterId, id: c.HazardId, dangerWeight: DangerWeight, actionId: ActionId),
                HazardShape.Cross => HazardSpec.Cross(c.OriginXZ, c.FacingRad, Param1, Param2, c.StartSec, c.EndSec, ownerEntityId: c.CasterId, id: c.HazardId, dangerWeight: DangerWeight, actionId: ActionId),
                HazardShape.Capsule => new HazardSpec
                {
                    Id = c.HazardId, ActionId = ActionId, Shape = HazardShape.Capsule, Certainty = HazardCertainty.DeterministicStatic,
                    OriginXZ = c.OriginXZ, SecondaryXZ = c.SecondaryXZ, Param1 = Param1,
                    OwnerEntityId = c.CasterId, TargetPartyMask = PartyBitMask.All8,
                    StartSec = c.StartSec, EndSec = c.EndSec, DangerWeight = DangerWeight
                },
                _ => HazardSpec.Circle(c.OriginXZ, Param1, c.StartSec, c.EndSec, ownerEntityId: c.CasterId, id: c.HazardId, dangerWeight: DangerWeight, actionId: ActionId)
            };
            sink.SubmitHazard(in spec);

            if (c.IsDelayedQueueItem
                && futureEmitted < MaxFutureSteps
                && c.EndSec > world.NowSec
                && float.IsFinite(earliestStartSec)
                && c.StartSec > earliestStartSec + 0.25f)
            {
                sink.SubmitFutureHazard(in spec);
                futureEmitted++;
            }
        }
    }

    private bool IsGateAction(uint actionId)
    {
        for (var i = 0; i < _gateActiveActionIds.Length; i++)
        {
            if (_gateActiveActionIds[i] == actionId)
                return true;
        }
        return false;
    }

    private void RemoveAt(int index)
    {
        var remaining = _count - index - 1;
        if (remaining > 0) Array.Copy(_casts, index + 1, _casts, index, remaining);
        _casts[--_count] = default;
    }
}
