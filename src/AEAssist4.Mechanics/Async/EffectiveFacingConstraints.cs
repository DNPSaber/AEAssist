namespace AEAssist4.Mechanics;

/// <summary>有效锁向/禁向原因的稳定分类（保留各自来源，不跨原因合并）。</summary>
public enum FacingConstraintReason : byte
{
    /// <summary>无。</summary>
    None = 0,
    /// <summary>普通凝视禁弧（背对施法者）。</summary>
    Gaze = 1,
    /// <summary>反向凝视禁弧（面对施法者）。</summary>
    ReverseGaze = 2,
    /// <summary>非凝视来源的同向禁弧（目标不是施法源也可能同向落入）。</summary>
    NonEyeSameDirection = 3,
    /// <summary>薄冰/冰面滑行锁向。</summary>
    ThinIce = 4,
    /// <summary>强制移动锁向。</summary>
    ForcedMove = 5,
    /// <summary>显式锁向（时间回返锚点/脚本 Submitted 锁向）。</summary>
    ExplicitLock = 6,
    /// <summary>定向格挡（玩家相对敌人的位置约束，按禁向弧保留）。</summary>
    DirectionalParry = 7,
    /// <summary>全局禁向（脚本或外部来源整体禁用面向目标）。</summary>
    GlobalForbidden = 8
}

/// <summary>有效锁向原因位掩码；同一观测无论有多少同心/宽窄表示都只占一位。</summary>
[Flags]
public enum FacingConstraintReasonMask : ulong
{
    /// <summary>无。</summary>
    None = 0,
    /// <summary>普通凝视。</summary>
    Gaze = 1UL << 1,
    /// <summary>反向凝视。</summary>
    ReverseGaze = 1UL << 2,
    /// <summary>非眼同向。</summary>
    NonEyeSameDirection = 1UL << 3,
    /// <summary>薄冰锁向。</summary>
    ThinIce = 1UL << 4,
    /// <summary>强制移动锁向。</summary>
    ForcedMove = 1UL << 5,
    /// <summary>显式锁向。</summary>
    ExplicitLock = 1UL << 6,
    /// <summary>定向格挡。</summary>
    DirectionalParry = 1UL << 7,
    /// <summary>全局禁向。</summary>
    GlobalForbidden = 1UL << 8
}

/// <summary>锁向原因分类与位掩码之间的换算。</summary>
public static class FacingConstraintReasonBits
{
    /// <summary>将单个原因转换为位掩码。</summary>
    public static FacingConstraintReasonMask FromReason(FacingConstraintReason reason) => reason switch
    {
        FacingConstraintReason.Gaze => FacingConstraintReasonMask.Gaze,
        FacingConstraintReason.ReverseGaze => FacingConstraintReasonMask.ReverseGaze,
        FacingConstraintReason.NonEyeSameDirection => FacingConstraintReasonMask.NonEyeSameDirection,
        FacingConstraintReason.ThinIce => FacingConstraintReasonMask.ThinIce,
        FacingConstraintReason.ForcedMove => FacingConstraintReasonMask.ForcedMove,
        FacingConstraintReason.ExplicitLock => FacingConstraintReasonMask.ExplicitLock,
        FacingConstraintReason.DirectionalParry => FacingConstraintReasonMask.DirectionalParry,
        FacingConstraintReason.GlobalForbidden => FacingConstraintReasonMask.GlobalForbidden,
        _ => FacingConstraintReasonMask.None
    };
}

/// <summary>单条锁向/禁向观测输入：携带原因、生效区间与可选观测身份（身份相同视为同一次观测的多种表示）。</summary>
public readonly struct FacingArcObservation
{
    /// <summary>禁弧中心角弧度（游戏约定 <c>(sin f, cos f)</c>）。</summary>
    public float CenterAngleRad { get; init; }
    /// <summary>禁弧半角弧度。</summary>
    public float HalfAngleRad { get; init; }
    /// <summary>原始判定生效时刻（秒）；门控起点会按延迟预算提前。</summary>
    public float ActivateAtSec { get; init; }
    /// <summary>原始判定失效时刻（秒）。</summary>
    public float ExpireAtSec { get; init; }
    /// <summary>是否回返定身前场景（影响锁定提前量）。</summary>
    public bool IsReturnStun { get; init; }
    /// <summary>来源原因。</summary>
    public FacingConstraintReason Reason { get; init; }
    /// <summary>观测身份键；0 表示关联不明，必须作为独立观测保留，不可去重。</summary>
    public ulong ObservationKey { get; init; }
    /// <summary>是否具有可靠观测身份。</summary>
    public bool HasIdentity => ObservationKey != 0UL;
}

/// <summary>必保持朝向约束输入（薄冰/强制移动/显式锁向）；与禁弧不同，它要求动作后的朝向仍落在允许锥内。</summary>
public readonly struct FacingLockObservation
{
    /// <summary>必须保持的朝向弧度。</summary>
    public float RequiredFacingRad { get; init; }
    /// <summary>允许偏差（半角弧度）。</summary>
    public float ToleranceRad { get; init; }
    /// <summary>约束生效起始时刻（秒）。</summary>
    public float StartSec { get; init; }
    /// <summary>约束失效时刻（秒）。</summary>
    public float EndSec { get; init; }
    /// <summary>来源原因。</summary>
    public FacingConstraintReason Reason { get; init; }
    /// <summary>观测身份键；0 表示独立观查，不可与同向约束合并。</summary>
    public ulong ObservationKey { get; init; }
}

/// <summary>去重并按生效窗切片后的有效禁向弧（同观测只计一次，保留原因与时窗）。</summary>
public readonly struct EffectiveFacingArc
{
    /// <summary>禁弧中心角弧度。</summary>
    public float CenterAngleRad { get; init; }
    /// <summary>禁弧半角弧度。</summary>
    public float HalfAngleRad { get; init; }
    /// <summary>原始判定生效时刻（秒）。</summary>
    public float ActivateAtSec { get; init; }
    /// <summary>原始判定失效时刻（秒）。</summary>
    public float ExpireAtSec { get; init; }
    /// <summary>含提前锁向量的门控起始时刻（秒）。</summary>
    public float StartSec { get; init; }
    /// <summary>门控失效时刻（秒）。</summary>
    public float EndSec { get; init; }
    /// <summary>该切片内生效的原因并集。</summary>
    public FacingConstraintReasonMask Reasons { get; init; }
    /// <summary>该切片代表的去重观测数；同观测恒为 1。</summary>
    public int ObservationCount { get; init; }
}

/// <summary>去重并按生效窗切片后的有效必保持朝向约束。</summary>
public readonly struct EffectiveFacingLock
{
    /// <summary>必须保持的朝向弧度。</summary>
    public float RequiredFacingRad { get; init; }
    /// <summary>允许偏差（半角弧度）。</summary>
    public float ToleranceRad { get; init; }
    /// <summary>门控起始时刻（秒）。</summary>
    public float StartSec { get; init; }
    /// <summary>门控失效时刻（秒）。</summary>
    public float EndSec { get; init; }
    /// <summary>该切片内生效的原因并集。</summary>
    public FacingConstraintReasonMask Reasons { get; init; }
    /// <summary>该切片代表的去重观测数；同观测恒为 1。</summary>
    public int ObservationCount { get; init; }
}

/// <summary>候选动作的朝向预览输入。</summary>
public readonly struct FacingActionPreview
{
    /// <summary>动作是否会产生朝向变化。</summary>
    public FacingActionTurnKind TurnKind { get; init; }
    /// <summary>目标/落点方向的方位角弧度（仅 <see cref="FacingActionTurnKind.TargetFacing"/> 有效）。</summary>
    public float TargetBearingRad { get; init; }
    /// <summary>可能方位角的半宽（目标/玩家可能移动造成的不确定范围；0 表示精确）。</summary>
    public float AngularHalfWidthRad { get; init; }
    /// <summary>动作可能造成朝向的起始时刻（秒）。</summary>
    public float StartSec { get; init; }
    /// <summary>动作可能造成朝向的结束时刻（秒）。</summary>
    public float EndSec { get; init; }
    /// <summary>方位/几何是否已知；未知时不得新增放行。</summary>
    public bool DirectionKnown { get; init; }
    /// <summary>是否为地面落点动作（仍会转向落点）。</summary>
    public bool IsGroundTarget { get; init; }
}

/// <summary>动作是否会改变朝向的分类。</summary>
public enum FacingActionTurnKind : byte
{
    /// <summary>自身/无指向动作，不改变朝向。</summary>
    NoTurn = 0,
    /// <summary>面向目标或地面落点，会产生朝向变化。</summary>
    TargetFacing = 1,
    /// <summary>无法判定是否会转向（按可能强转处理，不新增放行）。</summary>
    Unknown = 2
}

/// <summary>锁向门控判定结果。</summary>
public enum FacingGateVerdict : byte
{
    /// <summary>已证明整段可能朝向安全。</summary>
    Safe = 0,
    /// <summary>可能朝向落入禁弧或违反必保持朝向。</summary>
    Forbidden = 1,
    /// <summary>输入关联/几何未知，无法证明安全（回退旧保守门控）。</summary>
    Unknown = 2,
    /// <summary>所需时间窗内不存在任何安全朝向交集（明确无解，不把兜底翻转当安全）。</summary>
    NoSafeArc = 3
}

/// <summary>单次候选动作朝向判定结果。</summary>
public readonly struct FacingGateResult
{
    /// <summary>判定结论。</summary>
    public FacingGateVerdict Verdict { get; init; }
    /// <summary>导致阻断的来源原因位掩码（保留各自原因）。</summary>
    public FacingConstraintReasonMask BlockingReasons { get; init; }
    /// <summary>最早就绪的阻断时刻（秒）。</summary>
    public float BlockedAtSec { get; init; }
    /// <summary>阻断是否成立（只读候选预检与正式提交门同口径使用）。</summary>
    public bool IsBlocked => Verdict is FacingGateVerdict.Forbidden or FacingGateVerdict.NoSafeArc;
    /// <summary>是否因信息不足回退保守门控。</summary>
    public bool IsUnknown => Verdict == FacingGateVerdict.Unknown;
}

/// <summary>
/// 有效方向约束快照：宿主逐帧填充原始观测并 <see cref="Seal"/> 去重切片；候选预检与正式提交门共享同一实例。
/// 热路径零堆分配（定长缓冲，单帧内复用）。
/// </summary>
public sealed class FacingConstraintSnapshot
{
    /// <summary>原始禁弧观测上限。</summary>
    public const int MaxObservations = 64;
    /// <summary>原始必保持朝向观测上限。</summary>
    public const int MaxLocks = 32;
    /// <summary>去重切片后的有效禁弧上限。</summary>
    public const int MaxEffectiveArcs = 192;
    /// <summary>去重切片后的有效锁向上限。</summary>
    public const int MaxEffectiveLocks = 96;
    private const float Epsilon = 1e-5f;
    private const double EpsilonD = 1e-5d;
    private const double SliceMinWidthD = 1e-7d;
    private const double InstantWindowSecD = 0.001d;

    private readonly FacingArcObservation[] _observations = new FacingArcObservation[MaxObservations];
    private readonly FacingLockObservation[] _locks = new FacingLockObservation[MaxLocks];
    private readonly EffectiveFacingArc[] _effectiveArcs = new EffectiveFacingArc[MaxEffectiveArcs];
    private readonly EffectiveFacingLock[] _effectiveLocks = new EffectiveFacingLock[MaxEffectiveLocks];
    // 与 _effectiveArcs/_effectiveLocks 对齐的相对双精度起止时间（相对 _originSec），避免 >32768s 下 float 精度坍塌。
    private readonly double[] _effectiveArcStartRel = new double[MaxEffectiveArcs];
    private readonly double[] _effectiveArcEndRel = new double[MaxEffectiveArcs];
    private readonly double[] _effectiveLockStartRel = new double[MaxEffectiveLocks];
    private readonly double[] _effectiveLockEndRel = new double[MaxEffectiveLocks];
    private double _originSec;
    private int _observationCount;
    private int _lockCount;
    private int _effectiveArcCount;
    private int _effectiveLockCount;

    /// <summary>快照是否由机制层完整构造（false 时调用方回退旧门控）。</summary>
    public bool IsAvailable { get; private set; }
    /// <summary>采样时刻（秒）。</summary>
    public float SampledAtSec { get; private set; }
    /// <summary>是否存在关联不明或几何非法的观测（存在时整体判定为未知）。</summary>
    public bool HasUnresolvedInput { get; private set; }
    /// <summary>当前切片后的有效禁弧。</summary>
    public ReadOnlySpan<EffectiveFacingArc> EffectiveArcs => _effectiveArcs.AsSpan(0, _effectiveArcCount);
    /// <summary>当前切片后的有效必保持朝向约束。</summary>
    public ReadOnlySpan<EffectiveFacingLock> EffectiveLocks => _effectiveLocks.AsSpan(0, _effectiveLockCount);
    /// <summary>快照内是否存在任何禁向或必保持朝向约束。</summary>
    public bool HasAnyConstraint => _effectiveArcCount > 0 || _effectiveLockCount > 0;
    /// <summary>去重后的原始观测数。</summary>
    public int ObservationCount => _observationCount;
    /// <summary>去重后的原始锁向观测数。</summary>
    public int LockCount => _lockCount;

    /// <summary>开始新一帧快照填充；不分配，仅复位计数。</summary>
    public void Begin(float sampledAtSec, bool available = true)
    {
        SampledAtSec = sampledAtSec;
        _originSec = float.IsFinite(sampledAtSec) ? sampledAtSec : 0d;
        IsAvailable = available;
        HasUnresolvedInput = false;
        _observationCount = 0;
        _lockCount = 0;
        _effectiveArcCount = 0;
        _effectiveLockCount = 0;
    }

    /// <summary>停止发布（下一帧由其他来源接管时回退旧禁向/实时护栏）。</summary>
    public void Clear()
    {
        IsAvailable = false;
        HasUnresolvedInput = false;
        _observationCount = 0;
        _lockCount = 0;
        _effectiveArcCount = 0;
        _effectiveLockCount = 0;
    }

    /// <summary>追加一条禁向观测；几何非法时标记未解析并使本次判定回退保守路径。</summary>
    public bool TryAddArc(in FacingArcObservation observation)
    {
        if (!IsFiniteArc(in observation))
        {
            HasUnresolvedInput = true;
            return false;
        }

        if (_observationCount >= _observations.Length)
        {
            HasUnresolvedInput = true;
            return false;
        }

        _observations[_observationCount++] = observation;
        return true;
    }

    /// <summary>追加一条必保持朝向约束。</summary>
    public bool TryAddLock(in FacingLockObservation observation)
    {
        if (!float.IsFinite(observation.RequiredFacingRad)
            || !float.IsFinite(observation.ToleranceRad)
            || observation.ToleranceRad < 0f
            || !float.IsFinite(observation.StartSec)
            || !float.IsFinite(observation.EndSec)
            || observation.EndSec <= observation.StartSec)
        {
            HasUnresolvedInput = true;
            return false;
        }

        if (_lockCount >= _locks.Length)
        {
            HasUnresolvedInput = true;
            return false;
        }

        _locks[_lockCount++] = observation;
        return true;
    }

    /// <summary>
    /// 完成去重与时间切片：同一观测的同心/宽窄表示按各弧实际生效窗取并集且只计一次；
    /// 不同观测（含多眼、反向、非眼同向、显式/格挡/全局）各自保留，关联不明时绝不合并。
    /// </summary>
    public void Seal(LatencyBudgetModel budget = default)
    {
        if (!IsAvailable)
        {
            _effectiveArcCount = 0;
            _effectiveLockCount = 0;
            return;
        }

        _effectiveArcCount = 0;
        _effectiveLockCount = 0;
        if (HasUnresolvedInput)
            return;

        SealArcs(in budget);
        SealLocks();
    }

    private void SealArcs(in LatencyBudgetModel budget)
    {
        var origin = _originSec;
        // 无身份观测：逐条保留，不参与去重（关联不明不得删除禁弧）。
        for (var i = 0; i < _observationCount; i++)
        {
            ref readonly var observation = ref _observations[i];
            if (observation.HasIdentity)
                continue;
            var gateStartRel = (observation.ActivateAtSec - origin) - budget.ComputeFacingPreLockSec(observation.IsReturnStun);
            var expireRel = observation.ExpireAtSec - origin;
            EmitArcCore(observation.CenterAngleRad, MathF.Min(observation.HalfAngleRad, MathF.PI),
                observation.ActivateAtSec, observation.ExpireAtSec,
                gateStartRel, expireRel,
                FacingConstraintReasonBits.FromReason(observation.Reason), 1, observation.IsReturnStun);
        }

        // 有身份观测：按身份分组，按该组全部原始弧的生效边界（含提前锁向量）切片，每片取当前生效弧的并集。
        Span<double> boundaries = stackalloc double[MaxObservations * 4];
        Span<AngleInterval> union = stackalloc AngleInterval[MaxObservations * 2];
        for (var groupStart = 0; groupStart < _observationCount; groupStart++)
        {
            if (!_observations[groupStart].HasIdentity)
                continue;
            var key = _observations[groupStart].ObservationKey;
            if (IsGroupHandled(groupStart, key))
                continue;

            var boundaryCount = 0;
            for (var i = groupStart; i < _observationCount; i++)
            {
                ref readonly var observation = ref _observations[i];
                if (!observation.HasIdentity || observation.ObservationKey != key)
                    continue;
                var gateStartRel = (observation.ActivateAtSec - origin) - budget.ComputeFacingPreLockSec(observation.IsReturnStun);
                var expireRel = observation.ExpireAtSec - origin;
                AddBoundary(boundaries, ref boundaryCount, gateStartRel);
                AddBoundary(boundaries, ref boundaryCount, expireRel);
            }

            if (boundaryCount < 2)
                continue;
            SortBoundaries(boundaries, boundaryCount);

            for (var b = 0; b + 1 < boundaryCount; b++)
            {
                var sliceStartRel = boundaries[b];
                var sliceEndRel = boundaries[b + 1];
                if (sliceEndRel - sliceStartRel <= EpsilonD)
                    continue;

                var unionCount = 0;
                var reasons = FacingConstraintReasonMask.None;
                var activate = float.PositiveInfinity;
                var expire = float.NegativeInfinity;
                var returnStun = false;
                for (var i = groupStart; i < _observationCount; i++)
                {
                    ref readonly var observation = ref _observations[i];
                    if (!observation.HasIdentity || observation.ObservationKey != key)
                        continue;
                    var gateStartRel = (observation.ActivateAtSec - origin) - budget.ComputeFacingPreLockSec(observation.IsReturnStun);
                    var expireRel = observation.ExpireAtSec - origin;
                    // 窗口未完整覆盖该切片时不参与本片（按实际生效窗，不延展宽弧）。
                    if (gateStartRel > sliceStartRel + EpsilonD || expireRel < sliceEndRel - EpsilonD)
                        continue;
                    reasons |= FacingConstraintReasonBits.FromReason(observation.Reason);
                    activate = MathF.Min(activate, observation.ActivateAtSec);
                    expire = MathF.Max(expire, observation.ExpireAtSec);
                    returnStun |= observation.IsReturnStun;
                    AppendArcIntervals(observation.CenterAngleRad, observation.HalfAngleRad, union, ref unionCount);
                }

                if (unionCount == 0)
                    continue;
                MergeAngleIntervals(union, ref unionCount);
                for (var u = 0; u < unionCount; u++)
                {
                    ref readonly var interval = ref union[u];
                    var half = (interval.End - interval.Start) * 0.5f;
                    if (half <= Epsilon)
                        continue;
                    EmitArcCore((interval.Start + interval.End) * 0.5f, half, activate, expire, sliceStartRel, sliceEndRel,
                        reasons, 1, returnStun);
                }
            }
        }
    }

    private void SealLocks()
    {
        var origin = _originSec;
        for (var i = 0; i < _lockCount; i++)
        {
            ref readonly var observation = ref _locks[i];
            if (observation.ObservationKey != 0UL)
                continue;
            EmitLock(in observation, observation.StartSec - origin, observation.EndSec - origin,
                FacingConstraintReasonBits.FromReason(observation.Reason), 1);
        }

        Span<double> boundaries = stackalloc double[MaxLocks * 2];
        Span<AngleInterval> allowed = stackalloc AngleInterval[(MaxEffectiveArcs + MaxEffectiveLocks + 2) * 2];
        for (var groupStart = 0; groupStart < _lockCount; groupStart++)
        {
            if (_locks[groupStart].ObservationKey == 0UL)
                continue;
            var key = _locks[groupStart].ObservationKey;
            if (IsLockGroupHandled(groupStart, key))
                continue;

            var boundaryCount = 0;
            for (var i = groupStart; i < _lockCount; i++)
            {
                ref readonly var observation = ref _locks[i];
                if (observation.ObservationKey != key)
                    continue;
                AddBoundary(boundaries, ref boundaryCount, observation.StartSec - origin);
                AddBoundary(boundaries, ref boundaryCount, observation.EndSec - origin);
            }

            if (boundaryCount < 2)
                continue;
            SortBoundaries(boundaries, boundaryCount);
            for (var b = 0; b + 1 < boundaryCount; b++)
            {
                var sliceStartRel = boundaries[b];
                var sliceEndRel = boundaries[b + 1];
                if (sliceEndRel - sliceStartRel <= EpsilonD)
                    continue;

                // 同一观测的多个表示在 [-π, π] 圆周上精确求允许区间交集（支持宽锥双瓣交集，不丢弃跨 ±π 第二允许瓣）。
                var allowedCount = 1;
                allowed[0] = new AngleInterval(-MathF.PI, MathF.PI);
                var reasons = FacingConstraintReasonMask.None;
                var hasAny = false;
                for (var i = groupStart; i < _lockCount; i++)
                {
                    ref readonly var observation = ref _locks[i];
                    if (observation.ObservationKey != key)
                        continue;
                    if ((observation.StartSec - origin) > sliceStartRel + EpsilonD || (observation.EndSec - origin) < sliceEndRel - EpsilonD)
                        continue;
                    hasAny = true;
                    reasons |= FacingConstraintReasonBits.FromReason(observation.Reason);
                    IntersectLockWithAllowed(allowed, ref allowedCount, observation.RequiredFacingRad, observation.ToleranceRad);
                }

                if (!hasAny)
                    continue;
                if (allowedCount == 0)
                {
                    // 同一观测的多个表示互相矛盾：发出无允许朝向的锁向（判定将明确无解）。
                    EmitLockCore(0f, -1f, sliceStartRel, sliceEndRel, reasons, 1);
                    continue;
                }
                if (allowedCount == 1)
                {
                    var half = (allowed[0].End - allowed[0].Start) * 0.5f;
                    var center = half >= MathF.PI - 1e-6f ? 0f : (allowed[0].Start + allowed[0].End) * 0.5f;
                    EmitLockCore(center, MathF.Min(half, MathF.PI), sliceStartRel, sliceEndRel, reasons, 1);
                    continue;
                }
                if (allowedCount == 2
                    && allowed[0].Start <= -MathF.PI + Epsilon
                    && allowed[1].End >= MathF.PI - Epsilon)
                {
                    var wrappedEnd = allowed[0].End + MathF.Tau;
                    var half = (wrappedEnd - allowed[1].Start) * 0.5f;
                    var center = half >= MathF.PI - 1e-6f ? 0f : MechanicsMath.WrapAngleRad(allowed[1].Start + half);
                    EmitLockCore(center, MathF.Min(half, MathF.PI), sliceStartRel, sliceEndRel, reasons, 1);
                    continue;
                }

                // 两个超半圆同键锁向在圆周两侧形成多段不连通允许瓣：保留整圆锁向记录（计 1 次观测），并用互补禁弧精确切除禁入缝隙。
                EmitLockCore(0f, MathF.PI, sliceStartRel, sliceEndRel, reasons, 1);
                var sliceStartSec = (float)(origin + sliceStartRel);
                var sliceEndSec = (float)(origin + sliceEndRel);
                for (var m = 0; m + 1 < allowedCount; m++)
                {
                    var gapCenter = (allowed[m].End + allowed[m + 1].Start) * 0.5f;
                    var gapHalf = (allowed[m + 1].Start - allowed[m].End) * 0.5f;
                    EmitArcCore(gapCenter, gapHalf, sliceStartSec, sliceEndSec, sliceStartRel, sliceEndRel, reasons, 0, isReturnStun: false);
                }

                var wrapGapWidth = (MathF.PI - allowed[allowedCount - 1].End) + (allowed[0].Start + MathF.PI);
                if (wrapGapWidth > 2f * Epsilon)
                {
                    var wrapGapHalf = wrapGapWidth * 0.5f;
                    var wrapGapCenter = MechanicsMath.WrapAngleRad(allowed[allowedCount - 1].End + wrapGapHalf);
                    EmitArcCore(wrapGapCenter, wrapGapHalf, sliceStartSec, sliceEndSec, sliceStartRel, sliceEndRel, reasons, 0, isReturnStun: false);
                }
            }
        }
    }

    private bool IsGroupHandled(int index, ulong key)
    {
        for (var i = 0; i < index; i++)
        {
            if (_observations[i].HasIdentity && _observations[i].ObservationKey == key)
                return true;
        }
        return false;
    }

    private bool IsLockGroupHandled(int index, ulong key)
    {
        for (var i = 0; i < index; i++)
        {
            if (_locks[i].ObservationKey == key)
                return true;
        }
        return false;
    }

    /// <summary>
    /// 评估一次候选动作的可能朝向：在 [StartSec, EndSec] 每个切片上，取“所有有效禁弧并集 + 所有必保持朝向约束”的
    /// 允许朝向区间，并与可能朝向区间求交；只有整段可能朝向都落在允许区间内才返回安全。
    /// </summary>
    public FacingGateResult Evaluate(in FacingActionPreview preview)
    {
        if (!IsAvailable || HasUnresolvedInput)
            return new FacingGateResult { Verdict = FacingGateVerdict.Unknown };
        if (preview.TurnKind == FacingActionTurnKind.NoTurn)
            return new FacingGateResult { Verdict = FacingGateVerdict.Safe };
        if (preview.TurnKind != FacingActionTurnKind.TargetFacing || !preview.DirectionKnown)
            return new FacingGateResult { Verdict = FacingGateVerdict.Unknown };
        if (!float.IsFinite(preview.TargetBearingRad)
            || !float.IsFinite(preview.AngularHalfWidthRad)
            || preview.AngularHalfWidthRad < 0f)
            return new FacingGateResult { Verdict = FacingGateVerdict.Unknown };

        var origin = _originSec;
        var startRel = float.IsFinite(preview.StartSec) ? preview.StartSec - origin : 0d;
        var endRel = float.IsFinite(preview.EndSec) ? preview.EndSec - origin : startRel;
        if (endRel < startRel)
            endRel = startRel;
        // 瞬发动作的朝向判定发生在单点时刻；以相对双精度给一个极短切片，避免 >32768s 时 float 舍入坍塌为 0 宽。
        if (endRel - startRel <= EpsilonD)
            endRel = startRel + InstantWindowSecD;

        if (!HasAnyConstraint)
            return new FacingGateResult { Verdict = FacingGateVerdict.Safe };

        // 收集窗口内所有约束边界；窗口本身也必须参与切片。
        Span<double> boundaries = stackalloc double[(MaxEffectiveArcs * 2) + (MaxEffectiveLocks * 2) + 4];
        var boundaryCount = 0;
        boundaries[boundaryCount++] = startRel;
        boundaries[boundaryCount++] = endRel;
        CollectBoundaries(_effectiveArcStartRel.AsSpan(0, _effectiveArcCount), _effectiveArcEndRel.AsSpan(0, _effectiveArcCount), startRel, endRel, boundaries, ref boundaryCount);
        CollectBoundaries(_effectiveLockStartRel.AsSpan(0, _effectiveLockCount), _effectiveLockEndRel.AsSpan(0, _effectiveLockCount), startRel, endRel, boundaries, ref boundaryCount);
        SortBoundaries(boundaries, boundaryCount);

        var bearing = preview.TargetBearingRad;
        var halfWidth = preview.AngularHalfWidthRad;
        var possibleStart = bearing - halfWidth;
        var possibleEnd = bearing + halfWidth;

        var blockingReasons = FacingConstraintReasonMask.None;
        var blockedAt = float.PositiveInfinity;
        var sawForbidden = false;
        var evaluatedAnySlice = false;
        Span<AngleInterval> allowed = stackalloc AngleInterval[(MaxEffectiveArcs + MaxEffectiveLocks + 2) * 2];

        for (var b = 0; b + 1 < boundaryCount; b++)
        {
            var sliceStartRel = boundaries[b];
            var sliceEndRel = boundaries[b + 1];
            if (sliceEndRel - sliceStartRel <= SliceMinWidthD)
                continue;
            evaluatedAnySlice = true;

            var allowedCount = 0;
            allowed[allowedCount++] = new AngleInterval(-MathF.PI, MathF.PI);
            var sliceReasons = FacingConstraintReasonMask.None;
            var sliceHasConstraint = false;

            for (var i = 0; i < _effectiveArcCount; i++)
            {
                if (_effectiveArcStartRel[i] > sliceStartRel + EpsilonD || _effectiveArcEndRel[i] < sliceEndRel - EpsilonD)
                    continue;
                ref readonly var arc = ref _effectiveArcs[i];
                sliceHasConstraint = true;
                sliceReasons |= arc.Reasons;
                SubtractArcFromAllowed(allowed, ref allowedCount, arc.CenterAngleRad, arc.HalfAngleRad);
            }

            for (var i = 0; i < _effectiveLockCount; i++)
            {
                if (_effectiveLockStartRel[i] > sliceStartRel + EpsilonD || _effectiveLockEndRel[i] < sliceEndRel - EpsilonD)
                    continue;
                ref readonly var lockConstraint = ref _effectiveLocks[i];
                sliceHasConstraint = true;
                sliceReasons |= lockConstraint.Reasons;
                IntersectLockWithAllowed(allowed, ref allowedCount, lockConstraint.RequiredFacingRad, lockConstraint.ToleranceRad);
            }

            if (!sliceHasConstraint)
                continue;

            var sliceStartSec = (float)(origin + sliceStartRel);
            if (allowedCount == 0)
            {
                // 窗口内不存在任何安全朝向：明确无解，不能把兜底翻转当作安全证明。
                return new FacingGateResult
                {
                    Verdict = FacingGateVerdict.NoSafeArc,
                    BlockingReasons = sliceReasons,
                    BlockedAtSec = sliceStartSec
                };
            }

            var fullyContained = IsPossibleRangeCovered(allowed[..allowedCount], possibleStart, possibleEnd);

            if (fullyContained)
                continue;

            sawForbidden = true;
            blockingReasons |= sliceReasons;
            if (sliceStartSec < blockedAt)
                blockedAt = sliceStartSec;
        }

        if (sawForbidden)
        {
            return new FacingGateResult
            {
                Verdict = FacingGateVerdict.Forbidden,
                BlockingReasons = blockingReasons,
                BlockedAtSec = blockedAt
            };
        }

        if (HasAnyConstraint && !evaluatedAnySlice)
            return new FacingGateResult { Verdict = FacingGateVerdict.Unknown };

        return new FacingGateResult { Verdict = FacingGateVerdict.Safe };
    }

    private static bool IsFiniteArc(in FacingArcObservation observation)
    {
        if (!float.IsFinite(observation.CenterAngleRad)
            || !float.IsFinite(observation.HalfAngleRad)
            || observation.HalfAngleRad <= Epsilon
            || !float.IsFinite(observation.ActivateAtSec)
            || !float.IsFinite(observation.ExpireAtSec)
            || observation.ExpireAtSec <= observation.ActivateAtSec)
            return false;
        return true;
    }

    private void EmitArcCore(float center, float half, float activate, float expire, double startRel, double endRel, FacingConstraintReasonMask reasons, int observationCount, bool isReturnStun)
    {
        _ = isReturnStun;
        if (_effectiveArcCount >= _effectiveArcs.Length || endRel - startRel <= EpsilonD || half <= Epsilon)
            return;
        _effectiveArcStartRel[_effectiveArcCount] = startRel;
        _effectiveArcEndRel[_effectiveArcCount] = endRel;
        _effectiveArcs[_effectiveArcCount++] = new EffectiveFacingArc
        {
            CenterAngleRad = MechanicsMath.WrapAngleRad(center),
            HalfAngleRad = MathF.Min(half, MathF.PI),
            ActivateAtSec = activate,
            ExpireAtSec = expire,
            StartSec = (float)(_originSec + startRel),
            EndSec = (float)(_originSec + endRel),
            Reasons = reasons,
            ObservationCount = observationCount
        };
    }

    private void EmitLock(in FacingLockObservation observation, double startRel, double endRel, FacingConstraintReasonMask reasons, int observationCount)
    {
        if (_effectiveLockCount >= _effectiveLocks.Length || endRel - startRel <= EpsilonD)
            return;
        _effectiveLockStartRel[_effectiveLockCount] = startRel;
        _effectiveLockEndRel[_effectiveLockCount] = endRel;
        _effectiveLocks[_effectiveLockCount++] = new EffectiveFacingLock
        {
            RequiredFacingRad = MechanicsMath.WrapAngleRad(observation.RequiredFacingRad),
            ToleranceRad = MathF.Min(observation.ToleranceRad, MathF.PI),
            StartSec = (float)(_originSec + startRel),
            EndSec = (float)(_originSec + endRel),
            Reasons = reasons,
            ObservationCount = observationCount
        };
    }

    private void EmitLockCore(float required, float tolerance, double startRel, double endRel, FacingConstraintReasonMask reasons, int observationCount)
    {
        if (_effectiveLockCount >= _effectiveLocks.Length || endRel - startRel <= EpsilonD)
            return;
        _effectiveLockStartRel[_effectiveLockCount] = startRel;
        _effectiveLockEndRel[_effectiveLockCount] = endRel;
        _effectiveLocks[_effectiveLockCount++] = new EffectiveFacingLock
        {
            RequiredFacingRad = MechanicsMath.WrapAngleRad(required),
            ToleranceRad = tolerance < 0f ? -1f : MathF.Min(tolerance, MathF.PI),
            StartSec = (float)(_originSec + startRel),
            EndSec = (float)(_originSec + endRel),
            Reasons = reasons,
            ObservationCount = observationCount
        };
    }

    private static void AddBoundary(Span<double> boundaries, ref int count, double value)
    {
        if (count >= boundaries.Length)
            return;
        for (var i = 0; i < count; i++)
        {
            if (Math.Abs(boundaries[i] - value) <= EpsilonD)
                return;
        }
        boundaries[count++] = value;
    }

    private static void SortBoundaries(Span<double> boundaries, int count)
    {
        for (var i = 1; i < count; i++)
        {
            var key = boundaries[i];
            var j = i - 1;
            while (j >= 0 && boundaries[j] > key)
            {
                boundaries[j + 1] = boundaries[j];
                j--;
            }
            boundaries[j + 1] = key;
        }
    }

    private static void AppendArcIntervals(float center, float half, Span<AngleInterval> dest, ref int count)
    {
        var c = MechanicsMath.WrapAngleRad(center);
        if (half >= MathF.PI - Epsilon)
        {
            if (count < dest.Length)
                dest[count++] = new AngleInterval(-MathF.PI, MathF.PI);
            return;
        }
        var s = c - half;
        var e = c + half;
        if (s < -MathF.PI)
        {
            if (count < dest.Length) dest[count++] = new AngleInterval(-MathF.PI, e);
            if (count < dest.Length) dest[count++] = new AngleInterval(s + MathF.Tau, MathF.PI);
        }
        else if (e > MathF.PI)
        {
            if (count < dest.Length) dest[count++] = new AngleInterval(-MathF.PI, e - MathF.Tau);
            if (count < dest.Length) dest[count++] = new AngleInterval(s, MathF.PI);
        }
        else if (count < dest.Length)
        {
            dest[count++] = new AngleInterval(s, e);
        }
    }

    private static void MergeAngleIntervals(Span<AngleInterval> intervals, ref int count)
    {
        if (count <= 1)
            return;
        SortIntervals(intervals, count);
        var write = 1;
        for (var i = 1; i < count; i++)
        {
            ref var last = ref intervals[write - 1];
            var current = intervals[i];
            if (current.Start <= last.End + Epsilon)
                last = new AngleInterval(last.Start, MathF.Max(last.End, current.End));
            else
                intervals[write++] = current;
        }
        count = write;
    }

    private static void SortIntervals(Span<AngleInterval> intervals, int count)
    {
        for (var i = 1; i < count; i++)
        {
            var key = intervals[i];
            var j = i - 1;
            while (j >= 0 && intervals[j].Start > key.Start)
            {
                intervals[j + 1] = intervals[j];
                j--;
            }
            intervals[j + 1] = key;
        }
    }

    private static void SubtractArcFromAllowed(Span<AngleInterval> allowed, ref int count, float center, float half)
    {
        if (count == 0)
            return;
        const float clamp = 1e-6f;
        var c = MechanicsMath.WrapAngleRad(center);
        var h = MathF.Min(half, MathF.PI);
        if (h >= MathF.PI - clamp)
        {
            count = 0;
            return;
        }
        Span<AngleInterval> forbidden = stackalloc AngleInterval[2];
        var forbiddenCount = 0;
        AppendArcIntervals(c, h, forbidden, ref forbiddenCount);
        Span<AngleInterval> result = stackalloc AngleInterval[(MaxEffectiveArcs + MaxEffectiveLocks + 2) * 2];
        var resultCount = 0;
        for (var i = 0; i < count; i++)
        {
            var a = allowed[i];
            var cursor = a.Start;
            for (var f = 0; f < forbiddenCount; f++)
            {
                var fb = forbidden[f];
                if (fb.End <= cursor + Epsilon || fb.Start >= a.End - Epsilon)
                    continue;
                if (fb.Start > cursor + Epsilon && resultCount < result.Length)
                    result[resultCount++] = new AngleInterval(cursor, MathF.Min(fb.Start, a.End));
                cursor = MathF.Max(cursor, fb.End);
                if (cursor >= a.End - Epsilon)
                    break;
            }
            if (cursor < a.End - Epsilon && resultCount < result.Length)
                result[resultCount++] = new AngleInterval(cursor, a.End);
        }
        result[..resultCount].CopyTo(allowed);
        count = resultCount;
    }

    private static void IntersectLockWithAllowed(Span<AngleInterval> allowed, ref int count, float required, float tolerance)
    {
        if (count == 0)
            return;
        if (tolerance < 0f)
        {
            count = 0;
            return;
        }
        var c = MechanicsMath.WrapAngleRad(required);
        var t = MathF.Min(tolerance, MathF.PI);
        if (t >= MathF.PI - 1e-6f)
            return;
        var center = MechanicsMath.WrapAngleRad(c);
        var s = center - t;
        var e = center + t;
        Span<AngleInterval> lockIntervals = stackalloc AngleInterval[2];
        var lockCount = 0;
        if (s < -MathF.PI)
        {
            lockIntervals[lockCount++] = new AngleInterval(-MathF.PI, e);
            lockIntervals[lockCount++] = new AngleInterval(s + MathF.Tau, MathF.PI);
        }
        else if (e > MathF.PI)
        {
            lockIntervals[lockCount++] = new AngleInterval(-MathF.PI, e - MathF.Tau);
            lockIntervals[lockCount++] = new AngleInterval(s, MathF.PI);
        }
        else
        {
            lockIntervals[lockCount++] = new AngleInterval(s, e);
        }
        Span<AngleInterval> result = stackalloc AngleInterval[(MaxEffectiveArcs + MaxEffectiveLocks + 2) * 2];
        var resultCount = 0;
        for (var i = 0; i < count && resultCount < result.Length; i++)
        {
            var a = allowed[i];
            for (var l = 0; l < lockCount && resultCount < result.Length; l++)
            {
                var lo = MathF.Max(a.Start, lockIntervals[l].Start);
                var hi = MathF.Min(a.End, lockIntervals[l].End);
                if (hi > lo + 1e-6f)
                    result[resultCount++] = new AngleInterval(lo, hi);
            }
        }
        result[..resultCount].CopyTo(allowed);
        count = resultCount;
    }

    private static bool IsPossibleRangeCovered(ReadOnlySpan<AngleInterval> allowed, float start, float end)
    {
        // 可能朝向区间 [start,end] 宽度可能超过整圆或跨越 ±π；按 [-π,π] 拆段后逐段要求被允许区间完整覆盖。
        var width = end - start;
        if (width >= MathF.Tau - Epsilon)
        {
            for (var i = 0; i < allowed.Length; i++)
            {
                if (allowed[i].End - allowed[i].Start >= MathF.Tau - Epsilon)
                    return true;
            }
            return false;
        }

        // 将起点归一化到 [-π,π] 后再拆段。
        var s = MechanicsMath.WrapAngleRad(start);
        var e = s + width;
        if (e <= MathF.PI + Epsilon)
            return SegmentCovered(allowed, s, MathF.Min(e, MathF.PI));
        // 跨 +π：拆成 [s, π] 与 [-π, e - 2π]。
        return SegmentCovered(allowed, s, MathF.PI)
            && SegmentCovered(allowed, -MathF.PI, e - MathF.Tau);
    }

    private static bool SegmentCovered(ReadOnlySpan<AngleInterval> allowed, float start, float end)
    {
        if (end < start - Epsilon)
            return true;
        for (var i = 0; i < allowed.Length; i++)
        {
            if (allowed[i].Start <= start + Epsilon && allowed[i].End >= end - Epsilon)
                return true;
        }
        return false;
    }

    private static void CollectBoundaries(ReadOnlySpan<double> starts, ReadOnlySpan<double> ends, double start, double end, Span<double> boundaries, ref int count)
    {
        for (var i = 0; i < starts.Length; i++)
        {
            var itemStart = starts[i];
            var itemEnd = ends[i];
            if (itemEnd <= start + EpsilonD || itemStart >= end - EpsilonD)
                continue;
            AddBoundary(boundaries, ref count, Math.Max(start, itemStart));
            AddBoundary(boundaries, ref count, Math.Min(end, itemEnd));
        }
    }

    private readonly record struct AngleInterval(float Start, float End);
}
