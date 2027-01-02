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
/// 通用简单 AoE 组件（零堆分配）：支持多动作 ID 匹配与 Circle/Donut/Cone/Rect/Cross/DonutSector/Capsule/ChargeRect，
/// 可选门控 ActionId（如 Rush 结束前抑制后续重叠矩形）以及 FIFO 延迟队列（如冲锋连击）。
/// </summary>
public sealed class SimpleAoeComponent : EncounterComponent
{
    /// <summary>最大并发活跃 AoE 槽位数。</summary>
    public const int MaxActiveCasts = 32;

    private const int MaxFutureSteps = 2;
    private const float DelayedEventCastStaleTimeoutSec = 6.0f;
    private const float EventCastClearDedupWindowSec = 0.15f;

    private struct SimpleAoeCastPayload
    {
        public ulong TargetId;
        public uint HazardId;
        public Vector2 OriginXZ;
        public Vector2 SecondaryXZ;
        public float FacingRad;
        public float LengthOverride;
        public float ActivateAtSec;
        public bool IsDelayedQueueItem;
        public bool TargetOriginResolved;
    }

    private readonly uint[] _actionIds;
    private readonly ActiveCastBuffer<SimpleAoeCastPayload> _casts = new(MaxActiveCasts);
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

    /// <summary>构造单动作 ID 通用简单 AoE 组件。</summary>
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
        : this(
            module,
            actionId != 0u ? [actionId] : [],
            shape,
            param1,
            param2,
            param3,
            originSource,
            isChargeRect,
            facingOffsetRad,
            defaultDurationSec,
            dangerWeight,
            gateWhileCastingActionIds,
            delayAfterCastSec,
            staggerStepSec,
            clearOnEventCastActionId,
            followSourceActor,
            maxCasts,
            riskyWithSecondsLeft,
            maxRisky)
    {
    }

    /// <summary>构造多动作 ID 通用简单 AoE 组件。</summary>
    public SimpleAoeComponent(
        EncounterModule module,
        uint[] actionIds,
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
        _actionIds = NormalizeActionIds(actionIds);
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

    /// <summary>首个触发动作 ID（无有效动作 ID 时为 0）。</summary>
    public uint ActionId => _actionIds.Length > 0 ? _actionIds[0] : 0u;
    /// <summary>全部触发动作 ID 只读视图。</summary>
    public ReadOnlySpan<uint> ActionIds => _actionIds;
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
    public int ActiveCount => _casts.Count;

    /// <summary>检查动作 ID 是否匹配本组件任一触发 ID。</summary>
    public bool MatchesActionId(uint actionId)
    {
        if (actionId == 0u)
            return false;
        for (var i = 0; i < _actionIds.Length; i++)
        {
            if (_actionIds[i] == actionId)
                return true;
        }
        return false;
    }

    /// <inheritdoc />
    public override void Reset()
    {
        _casts.Clear();
        _gateActiveCount = 0;
        _nextSeq = 1u;
        _lastClearEventSec = float.NegativeInfinity;
    }

    /// <inheritdoc />
    public override void RegisterOwnedIds(IMechanicSink sink)
    {
        for (var i = 0; i < _actionIds.Length; i++)
        {
            if (_actionIds[i] != 0u)
                sink.RegisterOwnedActionId(_actionIds[i]);
        }
        if (_clearOnEventCastActionId != 0u)
            sink.RegisterOwnedActionId(_clearOnEventCastActionId);
    }

    /// <inheritdoc />
    public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
    {
        if (IsGateAction(cast.ActionId))
            _gateActiveCount++;

        if (!MatchesActionId(cast.ActionId) || _casts.Count >= _casts.Capacity)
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
        var queueIndex = isDelayed ? _casts.Count : 0;
        var activateAt = isDelayed ? castEnd + _delayAfterCastSec + (_staggerStepSec * queueIndex) : castEnd;
        var endAt = isDelayed ? activateAt + 0.5f : castEnd;
        var startAt = isDelayed ? MathF.Max(nowSec, activateAt - 0.35f) : MathF.Max(nowSec, castEnd - 0.35f);

        var id = cast.ActionId ^ (_nextSeq++ * 2654435761u);
        _casts.TryAdd(new ActiveCastSlot<SimpleAoeCastPayload>
        {
            CasterId = caster.EntityId,
            ActionId = cast.ActionId,
            StartSec = startAt,
            EndSec = endAt,
            Payload = new SimpleAoeCastPayload
            {
                TargetId = targetId,
                HazardId = id,
                OriginXZ = origin,
                SecondaryXZ = castLoc,
                FacingRad = facing,
                LengthOverride = lengthOverride,
                ActivateAtSec = activateAt,
                IsDelayedQueueItem = isDelayed,
                TargetOriginResolved = false
            }
        });
    }

    /// <inheritdoc />
    public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
    {
        if (IsGateAction(cast.ActionId) && _gateActiveCount > 0)
            _gateActiveCount--;

        if (!MatchesActionId(cast.ActionId) || _clearOnEventCastActionId != 0u || _delayAfterCastSec > 0f)
            return;

        _casts.RemoveByCasterAndAction(caster.EntityId, cast.ActionId);
    }

    /// <inheritdoc />
    public override void OnCastCancelled(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
    {
        if (IsGateAction(cast.ActionId) && _gateActiveCount > 0)
            _gateActiveCount--;

        if (!MatchesActionId(cast.ActionId))
            return;

        _casts.RemoveByCasterAndAction(caster.EntityId, cast.ActionId);
    }

    /// <inheritdoc />
    public override void OnActorDeath(in EncounterActor actor, float nowSec) => RemoveNonDelayedCastsByCaster(actor.EntityId);

    /// <inheritdoc />
    public override void OnActorDestroyed(in EncounterActor actor, float nowSec) => RemoveNonDelayedCastsByCaster(actor.EntityId);

    private void RemoveNonDelayedCastsByCaster(ulong casterId)
    {
        for (var i = _casts.Count - 1; i >= 0; i--)
        {
            ref readonly var slot = ref _casts[i];
            if (!slot.Payload.IsDelayedQueueItem && slot.CasterId == casterId)
                _casts.RemoveAtPreserveOrder(i);
        }
    }

    /// <inheritdoc />
    public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
    {
        if (_clearOnEventCastActionId == 0u || cast.ActionId != _clearOnEventCastActionId || _casts.Count <= 0)
            return;

        // 同一波次多目标结算会产生同刻多条 ActionEffect；按短时间窗去重防止单波误弹多个队列项。
        if (nowSec - _lastClearEventSec < EventCastClearDedupWindowSec)
            return;
        _lastClearEventSec = nowSec;
        _casts.RemoveAtPreserveOrder(0);
    }

    /// <inheritdoc />
    public override void Update(in EncounterWorldView world)
    {
        for (var i = _casts.Count - 1; i >= 0; i--)
        {
            ref var slot = ref _casts[i];
            EncounterActor actor = default;
            var hasLiveCaster = slot.CasterId != 0UL && world.TryFindActor(slot.CasterId, out actor);
            var stillCastingSame = hasLiveCaster && actor.IsCasting && actor.CastActionId == slot.ActionId;

            if (!slot.Payload.IsDelayedQueueItem && stillCastingSame)
            {
                var resolveRemaining = actor.ResolveRemainingSecOrCast;
                if (resolveRemaining > 0.05f)
                {
                    var liveEnd = world.NowSec + resolveRemaining;
                    if (liveEnd > slot.EndSec)
                    {
                        slot.EndSec = liveEnd;
                        slot.StartSec = MathF.Max(world.NowSec, liveEnd - 0.35f);
                    }
                }
                else if (world.NowSec >= slot.EndSec)
                {
                    slot.EndSec = world.NowSec + 0.25f;
                }
            }

            if (!slot.Payload.IsDelayedQueueItem && hasLiveCaster && actor.IsDead)
            {
                _casts.RemoveAtPreserveOrder(i);
                continue;
            }

            if (slot.Payload.IsDelayedQueueItem && _clearOnEventCastActionId != 0u)
            {
                if (world.NowSec > MathF.Max(slot.EndSec, slot.Payload.ActivateAtSec) + DelayedEventCastStaleTimeoutSec && !stillCastingSame)
                {
                    _casts.RemoveAtPreserveOrder(i);
                    continue;
                }
            }
            else if (world.NowSec > slot.EndSec + 0.15f && !stillCastingSame)
            {
                _casts.RemoveAtPreserveOrder(i);
                continue;
            }

            if (OriginSource == AoeOriginSource.TargetActor && (FollowSourceActor || !slot.Payload.TargetOriginResolved))
            {
                var resolvedTargetId = hasLiveCaster && actor.CastTargetId != 0UL ? actor.CastTargetId : slot.Payload.TargetId;
                if (resolvedTargetId != 0UL && world.TryFindActor(resolvedTargetId, out var tgt))
                {
                    slot.Payload.OriginXZ = tgt.PosXZ;
                    slot.Payload.TargetId = resolvedTargetId;
                    slot.Payload.TargetOriginResolved = true;
                }
            }
            else if (FollowSourceActor && hasLiveCaster && OriginSource == AoeOriginSource.SourceActor)
            {
                slot.Payload.OriginXZ = actor.PosXZ;
                slot.Payload.FacingRad = actor.FacingRad + FacingOffsetRad;
            }
        }
    }

    /// <inheritdoc />
    public override void Emit(in EncounterWorldView world, IMechanicSink sink)
    {
        if (_casts.Count == 0 || _gateActiveCount > 0)
            return;

        var earliestStartSec = float.PositiveInfinity;
        if (_casts.Count > 1)
        {
            for (var i = 0; i < _casts.Count; i++)
            {
                ref readonly var item = ref _casts[i];
                if (item.Payload.IsDelayedQueueItem && item.EndSec > world.NowSec && item.StartSec < earliestStartSec)
                    earliestStartSec = item.StartSec;
            }
        }

        var futureEmitted = 0;
        var emittedRisky = 0;
        var emittedCount = Math.Min(_casts.Count, _maxCasts);
        for (var i = 0; i < emittedCount; i++)
        {
            ref readonly var slot = ref _casts[i];
            ref readonly var p = ref slot.Payload;
            var isWithinRiskyWindow = _riskyWithSecondsLeft <= 0f || (slot.EndSec - world.NowSec) <= _riskyWithSecondsLeft;
            var isRisky = isWithinRiskyWindow && emittedRisky < _maxRisky;
            if (!isRisky)
                continue;
            emittedRisky++;

            var spec = Shape switch
            {
                HazardShape.Circle => HazardSpec.Circle(p.OriginXZ, Param1, slot.StartSec, slot.EndSec, ownerEntityId: slot.CasterId, id: p.HazardId, dangerWeight: DangerWeight, actionId: slot.ActionId),
                HazardShape.Donut => HazardSpec.Donut(p.OriginXZ, Param2, Param1, slot.StartSec, slot.EndSec, ownerEntityId: slot.CasterId, id: p.HazardId, dangerWeight: DangerWeight, actionId: slot.ActionId),
                HazardShape.Cone => HazardSpec.Cone(p.OriginXZ, p.FacingRad, Param1, Param2, slot.StartSec, slot.EndSec, ownerEntityId: slot.CasterId, id: p.HazardId, dangerWeight: DangerWeight, actionId: slot.ActionId),
                HazardShape.DonutSector => new HazardSpec
                {
                    Id = p.HazardId, ActionId = slot.ActionId, Shape = HazardShape.DonutSector, Certainty = HazardCertainty.DeterministicStatic,
                    OriginXZ = p.OriginXZ, FacingRad = p.FacingRad, Param1 = Param1, Param2 = Param2, Param3 = Param3,
                    OwnerEntityId = slot.CasterId, TargetPartyMask = PartyBitMask.All8,
                    StartSec = slot.StartSec, EndSec = slot.EndSec, DangerWeight = DangerWeight
                },
                HazardShape.Rect => HazardSpec.Rect(p.OriginXZ, p.FacingRad, p.LengthOverride, Param2, slot.StartSec, slot.EndSec, Param3, ownerEntityId: slot.CasterId, id: p.HazardId, dangerWeight: DangerWeight, actionId: slot.ActionId),
                HazardShape.Cross => HazardSpec.Cross(p.OriginXZ, p.FacingRad, Param1, Param2, slot.StartSec, slot.EndSec, ownerEntityId: slot.CasterId, id: p.HazardId, dangerWeight: DangerWeight, actionId: slot.ActionId),
                HazardShape.Capsule => new HazardSpec
                {
                    Id = p.HazardId, ActionId = slot.ActionId, Shape = HazardShape.Capsule, Certainty = HazardCertainty.DeterministicStatic,
                    OriginXZ = p.OriginXZ, SecondaryXZ = p.SecondaryXZ, Param1 = Param1,
                    OwnerEntityId = slot.CasterId, TargetPartyMask = PartyBitMask.All8,
                    StartSec = slot.StartSec, EndSec = slot.EndSec, DangerWeight = DangerWeight
                },
                _ => HazardSpec.Circle(p.OriginXZ, Param1, slot.StartSec, slot.EndSec, ownerEntityId: slot.CasterId, id: p.HazardId, dangerWeight: DangerWeight, actionId: slot.ActionId)
            };
            sink.SubmitHazard(in spec);

            if (p.IsDelayedQueueItem
                && futureEmitted < MaxFutureSteps
                && slot.EndSec > world.NowSec
                && float.IsFinite(earliestStartSec)
                && slot.StartSec > earliestStartSec + 0.25f)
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

    private static uint[] NormalizeActionIds(uint[]? actionIds)
    {
        if (actionIds is null || actionIds.Length == 0)
            return [];
        var validCount = 0;
        for (var i = 0; i < actionIds.Length; i++)
        {
            if (actionIds[i] != 0u && !ContainsBefore(actionIds, i, actionIds[i]))
                validCount++;
        }
        if (validCount == 0)
            return [];
        var result = new uint[validCount];
        var write = 0;
        for (var i = 0; i < actionIds.Length; i++)
        {
            var id = actionIds[i];
            if (id != 0u && !ContainsBefore(actionIds, i, id))
                result[write++] = id;
        }
        return result;
    }

    private static bool ContainsBefore(uint[] ids, int endExclusive, uint target)
    {
        for (var i = 0; i < endExclusive; i++)
        {
            if (ids[i] == target)
                return true;
        }
        return false;
    }
}
