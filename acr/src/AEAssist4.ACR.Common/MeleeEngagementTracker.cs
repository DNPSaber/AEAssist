using AEAssist4.CombatRoutine.Contracts;

namespace AEAssist4.ACR.Common;

/// <summary>低威力远程填充战技被抑制或放行的原因。</summary>
public enum MeleeRangedFillerHoldReason : byte
{
    /// <summary>允许释放。</summary>
    None = 0,
    /// <summary>开关已关闭。</summary>
    Disabled = 1,
    /// <summary>尚未进入 GCD 排队提交尾段。</summary>
    GcdQueueWindow = 2,
    /// <summary>当前正快速接近目标，即将进入近战圈。</summary>
    ApproachingMelee = 3,
    /// <summary>刚从圈外跨入近战圈内，等待边界同步。</summary>
    MeleeEntryBoundary = 4,
    /// <summary>无贴身前史时的初始接近宽限。</summary>
    InitialApproachGrace = 5,
    /// <summary>曾贴身后的近圈微退防抖窗口。</summary>
    MicroDisengageDebounce = 6,
}

/// <summary>低威力远程填充战技求值策略（零分配值类型）。</summary>
public readonly record struct MeleeRangedFillerPolicy(
    float? DistanceYalms,
    long DowntimeInMs,
    bool Enabled,
    float MeleeRangeYalms = 3.0f,
    long BaseHoldMs = 450,
    long ExtendedHoldMs = 950,
    long? RangedQueueCommitMs = null);

/// <summary>低威力远程填充战技的求值结果（是否允许及抑制原因）。</summary>
public readonly record struct MeleeRangedFillerDecision(bool Allowed, MeleeRangedFillerHoldReason Reason)
{
    /// <summary>允许释放结果。</summary>
    public static readonly MeleeRangedFillerDecision Allow = new(true, MeleeRangedFillerHoldReason.None);

    /// <summary>按指定原因抑制结果。</summary>
    public static MeleeRangedFillerDecision Hold(MeleeRangedFillerHoldReason reason) => new(false, reason);
}

/// <summary>近战目标接敌与脱离追踪器的只读快照：提供连续离圈时长、实测相对接近速度与低威力远程填充门控（零堆分配）。</summary>
public readonly record struct MeleeEngagementSnapshot(
    ulong TrackedTargetId,
    long OutOfMeleeSinceMs,
    float ClosingSpeedYps,
    bool HadMeleeContact)
{
    /// <summary>默认高速贴近预计进圈耗时阈值（差距 ≥ 2.5y 时收紧至 0.80s）。</summary>
    public const float FarApproachEtaSec = 0.80f;

    /// <summary>默认近圈贴近预计进圈耗时阈值（差距 &lt; 2.5y 时为 0.85s）。</summary>
    public const float NearApproachEtaSec = 0.85f;

    /// <summary>最小有效相对接近速度（yalms/s）。</summary>
    public const float MinClosingSpeedYps = 1.5f;

    /// <summary>微退防抖适用的最大近战圈外差距（yalms，即 3.0y + 2.5y = 5.5y）。</summary>
    public const float MicroDisengageMaxGapYalms = 2.5f;

    /// <summary>判断为 Boss 即将停手/上天的倒计时阈值（毫秒）。</summary>
    public const long ImminentDowntimeFlushMs = 2_000;

    /// <summary>目标读条剩余低于该阈值时允许顺延憋刀（毫秒）。</summary>
    public const long CastTailExtendTriggerMs = 800;

    /// <summary>读条顺延缓冲（毫秒）。</summary>
    public const long CastTailBufferMs = 250;

    /// <summary>新进战/切换目标/复活起身且移动趋近时的初始宽限时长（毫秒），避免速度尚未采样前第 1 帧误放低威力远程填充。</summary>
    public const long InitialApproachGraceMs = 450;

    /// <summary>远程填充 GCD 排队窗口设置键（毫秒）。</summary>
    public const string RangedFillerGcdWindowMsSettingKey = "ranged-filler-gcd-window-ms";

    /// <summary>默认允许提交低威力远程填充的 GCD 剩余时间上限（毫秒）。</summary>
    public const long DefaultRangedQueueCommitMs = 150;

    /// <summary>高延迟自适应抬升允许提交低威力远程填充的 GCD 剩余时间上限（毫秒）。</summary>
    public const long MaxRangedQueueCommitMs = 300;

    /// <summary>刚从近战圈外跨入圈内且仍在移动时给予的边界同步宽限时长（毫秒）。</summary>
    public const long MeleeEntryBoundaryGraceMs = 250;

    /// <summary>当前目标首次进入战斗追踪的帧时间戳（毫秒；未追踪时为 <see cref="long.MaxValue"/>）。</summary>
    public long TrackedSinceMs { get; init; } = long.MaxValue;

    /// <summary>最近一次从近战圈外跨入近战圈内的帧时间戳（毫秒；未刚进圈时为 <see cref="long.MaxValue"/>）。</summary>
    public long EnteredMeleeAtMs { get; init; } = long.MaxValue;

    /// <summary>读取玩家配置的低威力远程填充 GCD 排队窗口（毫秒）；保持默认值时返回 null 以启用高延迟自适应。</summary>
    public static long? ReadConfiguredQueueCommitMs(ICallbackContext? context)
    {
        var configured = SettingQuery.ReadIntOrDefault(
            context,
            RangedFillerGcdWindowMsSettingKey,
            (int)DefaultRangedQueueCommitMs);
        return configured == DefaultRangedQueueCommitMs ? null : Math.Clamp(configured, 0L, 500L);
    }

    /// <summary>返回当前战斗中连续脱离目标近战圈的毫秒数。</summary>
    public long OutOfMeleeDurationMs(ICombatFrame frame) =>
        frame.Encounter.InCombat == true && OutOfMeleeSinceMs != long.MaxValue
            ? Math.Max(0, frame.Header.SampledAtMs - OutOfMeleeSinceMs)
            : 0;

    /// <summary>
    /// 判断当前是否正主动快速贴近指定目标且预计在近战入圈阈值内抵达（用于避免临门一脚交出超距 AoE 回退锁死 GCD）。
    /// </summary>
    public bool IsApproachingMeleeSoon(
        in EntitySnapshot target,
        float? distanceYalms,
        float meleeRangeYalms = 3.0f)
    {
        if (distanceYalms is not { } dist || !float.IsFinite(dist))
            return false;

        var gapYalms = dist - meleeRangeYalms;
        if (gapYalms <= 0f || TrackedTargetId != target.ObjectId || ClosingSpeedYps < MinClosingSpeedYps)
            return false;

        var etaLimit = gapYalms >= MicroDisengageMaxGapYalms ? FarApproachEtaSec : NearApproachEtaSec;
        return gapYalms / ClosingSpeedYps <= etaLimit;
    }

    /// <summary>
    /// 按统一策略评估当前帧是否允许释放低威力远程填充战技，并返回结构化放行/抑制原因（零堆分配）。
    /// 仅在正快速接近目标或曾贴身后的近圈微退窗内短暂抑制，不阻塞远距离罚站、停手抢拍或无前史离线帧。
    /// </summary>
    public MeleeRangedFillerDecision EvaluateRangedFiller(
        ICombatFrame frame,
        in EntitySnapshot target,
        in MeleeRangedFillerPolicy policy)
    {
        if (!policy.Enabled)
            return MeleeRangedFillerDecision.Hold(MeleeRangedFillerHoldReason.Disabled);

        // 预输入窗口内若尚未进入排队尾段，先延迟低威力远程填充以留出回近战圈的缓冲时间。
        var effectiveQueueCommitMs = policy.RangedQueueCommitMs is { } configuredCommitMs
            ? Math.Clamp(configuredCommitMs, 0L, 500L)
            : Math.Clamp(
                Math.Max(
                    DefaultRangedQueueCommitMs,
                    Math.Max(0L, frame.ExecutionWindow.EstimatedLatencyMs ?? 0L)
                        + Math.Max(0L, frame.ExecutionWindow.SafetyMarginMs ?? 0L)
                        + 30L),
                DefaultRangedQueueCommitMs,
                MaxRangedQueueCommitMs);
        if (frame.ExecutionWindow.GcdRemainingMs is > 0 and var gcdRemMs
            && gcdRemMs > effectiveQueueCommitMs)
        {
            return MeleeRangedFillerDecision.Hold(MeleeRangedFillerHoldReason.GcdQueueWindow);
        }

        if (policy.DistanceYalms is not { } dist || !float.IsFinite(dist))
            return MeleeRangedFillerDecision.Allow;

        if (policy.DowntimeInMs is > 0 and <= ImminentDowntimeFlushMs
            || FrameQuery.HpPercent(target) is <= 1)
        {
            return MeleeRangedFillerDecision.Allow;
        }

        var gapYalms = dist - policy.MeleeRangeYalms;
        if (gapYalms <= 0f)
        {
            if (TrackedTargetId != target.ObjectId)
                return MeleeRangedFillerDecision.Allow;

            // 仍在高速接近中或刚从圈外步入边界时，暂缓因原生判定滞后落入的远程填充；静止站桩或超时后仍放行避免死锁。
            if (ClosingSpeedYps >= MinClosingSpeedYps)
                return MeleeRangedFillerDecision.Hold(MeleeRangedFillerHoldReason.ApproachingMelee);

            if (frame.Player.IsMoving == true
                && ClosingSpeedYps > -MinClosingSpeedYps
                && EnteredMeleeAtMs != long.MaxValue
                && Math.Max(0L, frame.Header.SampledAtMs - EnteredMeleeAtMs) < MeleeEntryBoundaryGraceMs)
            {
                return MeleeRangedFillerDecision.Hold(MeleeRangedFillerHoldReason.MeleeEntryBoundary);
            }

            return MeleeRangedFillerDecision.Allow;
        }

        if (TrackedTargetId != target.ObjectId)
            return MeleeRangedFillerDecision.Allow;

        // 正在朝目标高速接近且很快进圈时，避免在贴脸前丢出低威力飞镖锁死 2.5s GCD。
        if (ClosingSpeedYps >= MinClosingSpeedYps)
        {
            var etaLimit = gapYalms >= MicroDisengageMaxGapYalms ? FarApproachEtaSec : NearApproachEtaSec;
            if (gapYalms / ClosingSpeedYps <= etaLimit)
                return MeleeRangedFillerDecision.Hold(MeleeRangedFillerHoldReason.ApproachingMelee);
        }

        // 仅在曾贴身接触该目标且只离开不到 2.5y 时启用短暂防抖；
        // 无贴身前史时，若刚入战/换目标/复活起身且正在移动而非主动远离，给予短暂初始宽限等待速度采样与进圈（站桩仍立即放行）。
        if (!HadMeleeContact)
        {
            if (frame.Player.IsMoving == true
                && TrackedSinceMs != long.MaxValue
                && ClosingSpeedYps > -MinClosingSpeedYps)
            {
                var trackedDurationMs = Math.Max(0L, frame.Header.SampledAtMs - TrackedSinceMs);
                var initialGraceMs = Math.Min(Math.Max(0L, policy.BaseHoldMs), InitialApproachGraceMs);
                if (trackedDurationMs < initialGraceMs)
                    return MeleeRangedFillerDecision.Hold(MeleeRangedFillerHoldReason.InitialApproachGrace);
            }

            return MeleeRangedFillerDecision.Allow;
        }

        if (gapYalms >= MicroDisengageMaxGapYalms)
            return MeleeRangedFillerDecision.Allow;

        if (frame.WorldHints.IsPositionSafe == false
            && frame.Player.IsMoving == true
            && ClosingSpeedYps <= -2.0f
            && gapYalms > 1.5f)
        {
            return MeleeRangedFillerDecision.Allow;
        }

        var effectiveHoldMs = Math.Max(0, policy.BaseHoldMs);
        if (target.IsCasting == true && target.CastRemainingMs is > 0 and <= CastTailExtendTriggerMs and var castRemMs)
        {
            var castHoldMs = Math.Min(Math.Max(effectiveHoldMs, policy.ExtendedHoldMs), castRemMs + CastTailBufferMs);
            if (castHoldMs > effectiveHoldMs)
                effectiveHoldMs = castHoldMs;
        }

        return OutOfMeleeDurationMs(frame) >= effectiveHoldMs
            ? MeleeRangedFillerDecision.Allow
            : MeleeRangedFillerDecision.Hold(MeleeRangedFillerHoldReason.MicroDisengageDebounce);
    }

    /// <summary>
    /// 判断当前帧是否允许释放低威力远程填充战技（贯穿尖、飞刀、无强化燕飞、无强化读条勾刃、飞蛇之牙）。
    /// 仅在正快速接近目标或曾贴身后的近圈微退窗内短暂抑制，不阻塞远距离罚站、停手抢拍或无前史离线帧。
    /// </summary>
    public bool ShouldAllowLowPotencyRangedFiller(
        ICombatFrame frame,
        in EntitySnapshot target,
        float? distanceYalms,
        long downtimeInMs,
        bool autoRangedFillerEnabled,
        float meleeRangeYalms = 3.0f,
        long baseHoldMs = 450,
        long extendedHoldMs = 950,
        long? rangedQueueCommitMs = null)
        => EvaluateRangedFiller(
            frame,
            in target,
            new MeleeRangedFillerPolicy(
                distanceYalms,
                downtimeInMs,
                autoRangedFillerEnabled,
                meleeRangeYalms,
                baseHoldMs,
                extendedHoldMs,
                rangedQueueCommitMs)).Allowed;
}

/// <summary>跨帧零分配追踪近战玩家与当前攻击目标的相对接近速度与离圈持续时长。</summary>
public struct MeleeEngagementTracker
{
    private const long MinSampleDeltaMs = 20;
    private const long MaxSampleDeltaMs = 500;
    private const float MaxClosingSpeedYps = 30f;

    private bool _hasObservedSession;
    private uint _territoryId;
    private ulong _runtimeSessionId;
    private long _lastObservedMs;

    private ulong _trackedTargetId;
    private float _prevDistanceYalms;
    private long _prevDistanceAtMs;
    private float _closingSpeedYps;
    private long _outOfMeleeSinceMs;
    private long _trackedSinceMs;
    private long _enteredMeleeAtMs;
    private bool _hadMeleeContact;
    private bool _hadOutOfMeleeSample;

    /// <summary>获取当前帧追踪器只读快照。</summary>
    public readonly MeleeEngagementSnapshot Snapshot =>
        new(_trackedTargetId, _outOfMeleeSinceMs == 0 ? long.MaxValue : _outOfMeleeSinceMs, _closingSpeedYps, _hadMeleeContact)
        {
            TrackedSinceMs = _trackedSinceMs == 0 ? long.MaxValue : _trackedSinceMs,
            EnteredMeleeAtMs = _enteredMeleeAtMs == 0 ? long.MaxValue : _enteredMeleeAtMs
        };

    /// <summary>重置所有跨帧追踪状态。</summary>
    public void Reset()
    {
        _hasObservedSession = false;
        _territoryId = 0;
        _runtimeSessionId = 0;
        _lastObservedMs = long.MinValue;
        ClearTarget();
    }

    /// <summary>观测当前帧的战斗目标与碰撞箱距离，更新相对接近速度与近战脱离时间锚点。</summary>
    public void Observe(ICombatFrame frame, EntitySnapshot? target, float meleeRangeYalms = 3.0f)
    {
        var nowMs = frame.Header.SampledAtMs;
        if (_hasObservedSession
            && (frame.Header.TerritoryId != _territoryId
                || frame.Header.RuntimeSessionId != _runtimeSessionId
                || nowMs < _lastObservedMs))
        {
            Reset();
        }

        _hasObservedSession = true;
        _territoryId = frame.Header.TerritoryId;
        _runtimeSessionId = frame.Header.RuntimeSessionId;

        var targetId = target?.ObjectId ?? 0UL;
        if (nowMs == _lastObservedMs && targetId == _trackedTargetId && _prevDistanceAtMs != 0)
            return;

        _lastObservedMs = nowMs;

        if (frame.Encounter.InCombat != true
            || frame.Player.IsDead == true
            || target is not { } enemy
            || FrameQuery.HitboxDistanceYalms(frame.Player, enemy) is not { } dist
            || !float.IsFinite(dist))
        {
            ClearTarget();
            return;
        }

        if (enemy.ObjectId != _trackedTargetId)
        {
            _trackedTargetId = enemy.ObjectId;
            _prevDistanceYalms = dist;
            _prevDistanceAtMs = nowMs;
            _closingSpeedYps = 0f;
            _hadMeleeContact = dist <= meleeRangeYalms;
            _hadOutOfMeleeSample = dist > meleeRangeYalms;
            _outOfMeleeSinceMs = long.MaxValue;
            _trackedSinceMs = nowMs;
            _enteredMeleeAtMs = long.MaxValue;
            return;
        }

        var dtMs = nowMs - _prevDistanceAtMs;
        if (dtMs is >= MinSampleDeltaMs and <= MaxSampleDeltaMs)
        {
            var instantClosing = Math.Clamp((_prevDistanceYalms - dist) / (dtMs / 1000f), -MaxClosingSpeedYps, MaxClosingSpeedYps);
            _closingSpeedYps = 0.6f * instantClosing + 0.4f * _closingSpeedYps;
            if (frame.Player.IsMoving == false && (instantClosing <= 0f || MathF.Abs(_closingSpeedYps) < 0.15f))
                _closingSpeedYps = 0f;
            _prevDistanceYalms = dist;
            _prevDistanceAtMs = nowMs;
        }
        else if (dtMs > MaxSampleDeltaMs)
        {
            _closingSpeedYps = 0f;
            _prevDistanceYalms = dist;
            _prevDistanceAtMs = nowMs;
        }

        if (dist <= meleeRangeYalms)
        {
            if (_outOfMeleeSinceMs != long.MaxValue || _hadOutOfMeleeSample)
                _enteredMeleeAtMs = nowMs;
            _hadMeleeContact = true;
            _hadOutOfMeleeSample = false;
            _outOfMeleeSinceMs = long.MaxValue;
        }
        else
        {
            _enteredMeleeAtMs = long.MaxValue;
            _hadOutOfMeleeSample = true;
            if (_hadMeleeContact && _outOfMeleeSinceMs == long.MaxValue)
                _outOfMeleeSinceMs = nowMs;
        }
    }

    private void ClearTarget()
    {
        _trackedTargetId = 0;
        _prevDistanceYalms = 0f;
        _prevDistanceAtMs = 0;
        _closingSpeedYps = 0f;
        _outOfMeleeSinceMs = long.MaxValue;
        _trackedSinceMs = long.MaxValue;
        _enteredMeleeAtMs = long.MaxValue;
        _hadMeleeContact = false;
        _hadOutOfMeleeSample = false;
    }
}
