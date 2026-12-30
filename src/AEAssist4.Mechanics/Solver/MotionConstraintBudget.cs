namespace AEAssist4.Mechanics;

/// <summary>提交门拒绝读条的原因分类（用于诊断与断言，不改变动作授权语义）。</summary>
public enum MotionCastBlockReason : byte
{
    /// <summary>未触发任何读条限制。</summary>
    None = 0,
    /// <summary>当前帧要求停手/禁止新读条。</summary>
    HoldCasts = 1,
    /// <summary>硬危险、强制逃生或全局动作锁。</summary>
    HardDanger = 2,
    /// <summary>纯驻留窗口不足（含起手等待）。</summary>
    StationaryWindow = 3,
    /// <summary>位置锁定超过可用驻留时间（不享受滑步信用）。</summary>
    PositionLock = 4,
    /// <summary>引导时长超过可用驻留时间（不享受滑步信用）。</summary>
    Channel = 5,
    /// <summary>超出外部硬上限（如停手状态或强制断条）。</summary>
    ExternalCap = 7,
    /// <summary>旧字段保守上限不足。</summary>
    LegacyLimit = 8,
    /// <summary>安全时长未知且不允许据此批准新读条。</summary>
    UnknownSafety = 9,
    /// <summary>实测仍在移动，读条会被移动打断。</summary>
    MeasuredMovement = 10
}

/// <summary>同源运动约束采样事实：纯驻留、净余量、安全停留与逃生标记统一由本输入表达。</summary>
public readonly record struct MotionConstraintContext
{
    /// <summary>采样单调毫秒。</summary>
    public long SampledAtMs { get; init; }
    /// <summary>到达硬截止的绝对毫秒；null 表示无硬截止（仅软偏好或未知）。</summary>
    public long? DeadlineAtMs { get; init; }
    /// <summary>DeadlineAtMs 是否已经是扣除行程、必等与退出余量后的净余量时刻；true 时不重复扣除。</summary>
    public bool DeadlineIsNetSlack { get; init; }
    /// <summary>已验证净路径长度（yalms）。</summary>
    public float ValidatedPathYalms { get; init; }
    /// <summary>有效移动速度（yalms/s）；非正或非有限表示未知。</summary>
    public float EffectiveSpeedYps { get; init; }
    /// <summary>到达死区容差（yalms）。</summary>
    public float ArrivalDeadbandYalms { get; init; }
    /// <summary>不可与当前驻留重叠的必要等待毫秒。</summary>
    public long MandatoryWaitMs { get; init; }
    /// <summary>退出余量毫秒（如网络/停步预算）。</summary>
    public long ExitMarginMs { get; init; }
    /// <summary>快照缓冲毫秒。</summary>
    public long SnapshotCushionMs { get; init; }
    /// <summary>脚下当前站位未来安全停留毫秒：负数表示已不安全，0 表示未计算/未知，正数表示已知。</summary>
    public int SafeDwellHereMs { get; init; }
    /// <summary>求解已触发强制逃生/必须打断读条。</summary>
    public bool TriggeredEscape { get; init; }
    /// <summary>求解无解。</summary>
    public bool NoSolution { get; init; }
    /// <summary>目标不可达（越界/路径不可行）。</summary>
    public bool Unreachable { get; init; }
    /// <summary>仅有无限期软偏好，没有硬截止。</summary>
    public bool IsIndefiniteSoftPreference { get; init; }
    /// <summary>当前存在硬危险（危险区命中/不可站）。</summary>
    public bool HasHardDanger { get; init; }
    /// <summary>当前帧明确要求暂缓新读条。</summary>
    public bool HoldCasts { get; init; }
    /// <summary>当前处于全局动作锁/热病/冻结等禁止行动状态。</summary>
    public bool ActionLocked { get; init; }
    /// <summary>旧世界提示给出的保守读条上限毫秒；null 表示无旧上限（未知不扩大许可）。</summary>
    public long? LegacyMaxCastTimeMs { get; init; }
    /// <summary>从当前采样到真实起手的预计等待毫秒（仅计一次）。</summary>
    public long StartDelayMs { get; init; }
    /// <summary>外部硬上限毫秒（如停手状态/强制断条）；null 表示无外部上限。</summary>
    public long? ExternalHardCapMs { get; init; }
}

/// <summary>单次读条/定身动作请求（按实际动作的读条、滑步资格与锁定时间评估）。</summary>
public readonly record struct MotionConstraintCastQuery
{
    /// <summary>动作读条或引导时长毫秒；0 表示瞬发（不受读条限制）。</summary>
    public long CastTimeMs { get; init; }
    /// <summary>实际动作是否确认可滑步（仅此类动作享受滑步信用）。</summary>
    public bool SlidecastEligible { get; init; }
    /// <summary>已验证可滑步毫秒数（仅当 SlidecastEligible 为真时参与计算）。</summary>
    public long VerifiedSlideMs { get; init; }
    /// <summary>动作自身位置锁定时长毫秒（不享受滑步信用）。</summary>
    public long PositionLockMs { get; init; }
    /// <summary>动作引导时长毫秒（不享受滑步信用）。</summary>
    public long ChannelMs { get; init; }
    /// <summary>读条结束后额外位置锁毫秒（不享受滑步信用，按读条结束偏移计算）。</summary>
    public long PostCastPositionLockMs { get; init; }
}

/// <summary>同源运动约束计算结果：纯驻留上限、旧保守上限与净余量来自同一采样。</summary>
public readonly record struct MotionConstraintSnapshot
{
    /// <summary>是否存在可据以批准新读条的已知纯驻留预算。</summary>
    public bool IsKnown { get; init; }
    /// <summary>是否已回退到旧保守时限（未知速度/无解/不可达/逃生/无期限软偏好等）。</summary>
    public bool IsConservativeFallback { get; init; }
    /// <summary>是否处于硬阻塞（硬危险/逃生/动作锁/当前停手/已知不可站）。</summary>
    public bool IsHardBlocked { get; init; }
    /// <summary>当前帧是否要求暂缓新读条。</summary>
    public bool HoldCasts { get; init; }
    /// <summary>同源纯驻留上限毫秒；null 表示未知（无期限软偏好或缺少安全时长）。</summary>
    public long? MaxStationaryMs { get; init; }
    /// <summary>不含滑步信用的读条上限毫秒（旧字段与未知回退使用）；null 表示无限制。</summary>
    public long? MaxCastTimeMs { get; init; }
    /// <summary>旧世界提示给出的保守读条上限毫秒（仅诊断与回退）。</summary>
    public long? LegacyMaxCastTimeMs { get; init; }
    /// <summary>扣除起手等待后的可用纯驻留毫秒。</summary>
    public long AvailableStationaryMs { get; init; }
    /// <summary>预计起手等待毫秒。</summary>
    public long StartDelayMs { get; init; }
    /// <summary>有效退出余量毫秒（快照缓冲与退出余量取大）。</summary>
    public long ExitMarginMs { get; init; }
    /// <summary>路径行程耗时毫秒。</summary>
    public long TravelMs { get; init; }
    /// <summary>必要等待毫秒。</summary>
    public long WaitMs { get; init; }
    /// <summary>净余量毫秒（可为负，用于紧急程度判断）。</summary>
    public long NetSlackMs { get; init; }
    /// <summary>是否存在硬截止。</summary>
    public bool HasKnownDeadline { get; init; }
    /// <summary>到达硬截止的绝对毫秒；null 表示无硬截止。</summary>
    public long? DeadlineAtMs { get; init; }
    /// <summary>外部硬上限毫秒（如停手状态/强制断条）。</summary>
    public long? ExternalHardCapMs { get; init; }
}

/// <summary>单次读条动作的评估结果。</summary>
public readonly record struct MotionConstraintCastDecision
{
    /// <summary>是否允许提交该读条/定身动作。</summary>
    public bool Allowed { get; init; }
    /// <summary>拒绝原因。</summary>
    public MotionCastBlockReason BlockReason { get; init; }
    /// <summary>是否使用了滑步信用。</summary>
    public bool UsedSlideCredit { get; init; }
    /// <summary>实际计入的滑步信用毫秒。</summary>
    public long CreditedMs { get; init; }
    /// <summary>动作要求的必要静止毫秒（位置锁/引导不享受滑步信用）。</summary>
    public long RequiredStillMs { get; init; }
    /// <summary>可用纯驻留毫秒（已扣起手等待）。</summary>
    public long AvailableStillMs { get; init; }
    /// <summary>本次评估允许的最大读条毫秒。</summary>
    public long AllowedCastLimitMs { get; init; }
    /// <summary>是否按旧保守字段判定。</summary>
    public bool UsedLegacyGate { get; init; }
    /// <summary>是否存在已知纯驻留预算。</summary>
    public bool HasKnownStationaryBudget { get; init; }
}

/// <summary>
/// 同源运动约束预算：把纯驻留、起手等待、滑步信用与额外位置锁放入同一计算，供运动决策与提交门复用。
/// 未知安全时长不补滑步、不扩大许可；无解/不可达/已触发逃生/未知速度等恢复旧保守时限。
/// </summary>
public static class MotionConstraintBudget
{
    private const float MinEffectiveSpeedYps = 0.1f;
    private const long MaxStationaryCapMs = 600_000L;

    /// <summary>从同一采样事实计算纯驻留预算与旧保守上限。</summary>
    public static MotionConstraintSnapshot Compute(in MotionConstraintContext context)
    {
        var legacy = context.LegacyMaxCastTimeMs;
        var externalCap = context.ExternalHardCapMs;
        var startDelay = Math.Max(0L, context.StartDelayMs);

        var hardBlocked = context.TriggeredEscape || context.NoSolution || context.Unreachable
            || context.HasHardDanger || context.ActionLocked || context.HoldCasts
            || context.SafeDwellHereMs < 0;
        if (hardBlocked)
        {
            return new MotionConstraintSnapshot
            {
                IsKnown = true,
                IsHardBlocked = true,
                HoldCasts = true,
                MaxStationaryMs = 0L,
                MaxCastTimeMs = 0L,
                LegacyMaxCastTimeMs = legacy,
                AvailableStationaryMs = 0L,
                StartDelayMs = startDelay,
                HasKnownDeadline = context.DeadlineAtMs.HasValue && !context.IsIndefiniteSoftPreference,
                DeadlineAtMs = context.IsIndefiniteSoftPreference ? null : context.DeadlineAtMs,
                ExternalHardCapMs = externalCap
            };
        }

        var hasDeadline = context.DeadlineAtMs.HasValue && !context.IsIndefiniteSoftPreference;
        if (!hasDeadline)
        {
            // 无硬截止：无限期软偏好不制造硬截止；只有已知安全驻留才形成纯驻留上限。
            if (context.SafeDwellHereMs > 0)
            {
                var dwell = (long)context.SafeDwellHereMs;
                var available = Math.Max(0L, SaturatingSubtract(dwell, startDelay));
                var maxCast = MinNullable(available, externalCap);
                return new MotionConstraintSnapshot
                {
                    IsKnown = true,
                    MaxStationaryMs = dwell,
                    MaxCastTimeMs = maxCast,
                    LegacyMaxCastTimeMs = legacy,
                    AvailableStationaryMs = available,
                    StartDelayMs = startDelay,
                    ExitMarginMs = 0L,
                    NetSlackMs = dwell,
                    ExternalHardCapMs = externalCap
                };
            }

            // 安全时长未知：不补滑步、不获批新读条；保留旧保守上限与外部硬上限。
            return new MotionConstraintSnapshot
            {
                IsKnown = false,
                IsConservativeFallback = true,
                MaxStationaryMs = null,
                MaxCastTimeMs = MinNullable(legacy, externalCap),
                LegacyMaxCastTimeMs = legacy,
                StartDelayMs = startDelay,
                ExternalHardCapMs = externalCap
            };
        }

        var deadlineAtMs = context.DeadlineAtMs!.Value;
        var speedKnown = float.IsFinite(context.EffectiveSpeedYps) && context.EffectiveSpeedYps > MinEffectiveSpeedYps;
        if (context.DeadlineIsNetSlack)
        {
            // 输入已是求解后的净余量：直接使用，绝不再次扣除行程/等待/退出。
            var netSlack = SaturatingSubtract(deadlineAtMs, context.SampledAtMs);
            var dwellBound = context.SafeDwellHereMs > 0 ? (long)context.SafeDwellHereMs : long.MaxValue;
            var maxStationary = Math.Max(0L, Math.Min(netSlack, dwellBound));
            var available = Math.Max(0L, SaturatingSubtract(maxStationary, startDelay));
            var maxCast = MinNullable(available, externalCap);
            var blockedNow = netSlack < 0;
            return new MotionConstraintSnapshot
            {
                IsKnown = true,
                IsHardBlocked = false,
                HoldCasts = blockedNow,
                MaxStationaryMs = blockedNow ? 0L : maxStationary,
                MaxCastTimeMs = blockedNow ? 0L : maxCast,
                LegacyMaxCastTimeMs = legacy,
                AvailableStationaryMs = available,
                StartDelayMs = startDelay,
                NetSlackMs = netSlack,
                HasKnownDeadline = true,
                DeadlineAtMs = deadlineAtMs,
                ExternalHardCapMs = externalCap
            };
        }

        if (!speedKnown)
        {
            // 未知速度：不能计算行程，恢复旧保守时限；已知安全驻留仍作为额外上限保留。
            var dwellOnly = context.SafeDwellHereMs > 0 ? (long)context.SafeDwellHereMs : (long?)null;
            var fallbackCap = MinNullable(MinNullable(legacy, externalCap), dwellOnly);
            return new MotionConstraintSnapshot
            {
                IsKnown = false,
                IsConservativeFallback = true,
                MaxStationaryMs = dwellOnly,
                MaxCastTimeMs = fallbackCap,
                LegacyMaxCastTimeMs = legacy,
                StartDelayMs = startDelay,
                HasKnownDeadline = true,
                DeadlineAtMs = deadlineAtMs,
                ExternalHardCapMs = externalCap
            };
        }

        var travelMs = ComputeTravelMs(context.ValidatedPathYalms, context.ArrivalDeadbandYalms, context.EffectiveSpeedYps);
        var exitMs = Math.Max(0L, Math.Max(context.SnapshotCushionMs, context.ExitMarginMs));
        var waitMs = Math.Max(0L, context.MandatoryWaitMs);
        var slackMs = SaturatingSubtract(deadlineAtMs, context.SampledAtMs);
        slackMs = SaturatingSubtract(slackMs, travelMs);
        slackMs = SaturatingSubtract(slackMs, waitMs);
        slackMs = SaturatingSubtract(slackMs, exitMs);
        var safeDwellBound = context.SafeDwellHereMs > 0 ? (long)context.SafeDwellHereMs : long.MaxValue;
        var pureStationary = Math.Min(slackMs, safeDwellBound);
        var knownStationary = Math.Max(0L, pureStationary);
        var knownAvailable = Math.Max(0L, SaturatingSubtract(knownStationary, startDelay));
        var knownMaxCast = MinNullable(knownAvailable, externalCap);
        var overDeadline = slackMs < 0;

        return new MotionConstraintSnapshot
        {
            IsKnown = true,
            IsHardBlocked = false,
            HoldCasts = overDeadline,
            MaxStationaryMs = overDeadline ? 0L : knownStationary,
            MaxCastTimeMs = overDeadline ? 0L : knownMaxCast,
            LegacyMaxCastTimeMs = legacy,
            AvailableStationaryMs = knownAvailable,
            StartDelayMs = startDelay,
            ExitMarginMs = exitMs,
            TravelMs = travelMs,
            WaitMs = waitMs,
            NetSlackMs = slackMs,
            HasKnownDeadline = true,
            DeadlineAtMs = deadlineAtMs,
            ExternalHardCapMs = externalCap
        };
    }

    /// <summary>构造仅含旧保守上限的快照（未知预算回退路径使用）。</summary>
    public static MotionConstraintSnapshot FromLegacy(long? legacyMaxCastTimeMs, bool holdCasts, bool hardBlocked = false)
        => new()
        {
            IsKnown = false,
            IsConservativeFallback = true,
            IsHardBlocked = hardBlocked,
            HoldCasts = holdCasts,
            MaxStationaryMs = null,
            MaxCastTimeMs = hardBlocked ? 0L : legacyMaxCastTimeMs,
            LegacyMaxCastTimeMs = legacyMaxCastTimeMs
        };

    /// <summary>构造已发布纯驻留预算的快照（宿主把 WorldHints.MaxStationaryMs 与外部硬上限带入提交门）。</summary>
    public static MotionConstraintSnapshot FromStationary(
        long maxStationaryMs,
        long startDelayMs,
        long? externalHardCapMs,
        bool holdCasts,
        bool hardBlocked)
    {
        var stationary = Math.Max(0L, maxStationaryMs);
        var startDelay = Math.Max(0L, startDelayMs);
        var available = Math.Max(0L, SaturatingSubtract(stationary, startDelay));
        if (holdCasts || hardBlocked)
        {
            return new MotionConstraintSnapshot
            {
                IsKnown = true,
                IsHardBlocked = hardBlocked,
                HoldCasts = holdCasts || hardBlocked,
                MaxStationaryMs = 0L,
                MaxCastTimeMs = 0L,
                AvailableStationaryMs = 0L,
                StartDelayMs = startDelay,
                ExternalHardCapMs = externalHardCapMs
            };
        }

        return new MotionConstraintSnapshot
        {
            IsKnown = true,
            MaxStationaryMs = stationary,
            MaxCastTimeMs = MinNullable(available, externalHardCapMs),
            AvailableStationaryMs = available,
            StartDelayMs = startDelay,
            ExternalHardCapMs = externalHardCapMs
        };
    }

    /// <summary>
    /// 评估单个实际动作是否可读/可定身：读条、位置锁、引导、读条后锁定分别计算，滑步信用只授予确认可滑步的读条。
    /// </summary>
    public static MotionConstraintCastDecision EvaluateCast(
        in MotionConstraintSnapshot snapshot,
        in MotionConstraintCastQuery query)
    {
        var castTime = Math.Max(0L, query.CastTimeMs);
        var postLock = Math.Max(0L, query.PostCastPositionLockMs);
        var positionLock = Math.Max(0L, query.PositionLockMs);
        var channel = Math.Max(0L, query.ChannelMs);
        var startDelay = Math.Max(0L, snapshot.StartDelayMs);

        if (castTime <= 0L && postLock <= 0L && positionLock <= 0L && channel <= 0L)
        {
            // 真瞬发且无位置锁/引导/读条后锁：不受 HoldCasts/IsHardBlocked/MaxStationaryMs 拦截；完整禁动由 ActionsSuppressed 表达。
            return new MotionConstraintCastDecision
            {
                Allowed = true,
                BlockReason = MotionCastBlockReason.None,
                HasKnownStationaryBudget = snapshot.IsKnown
            };
        }

        if (snapshot.IsHardBlocked)
        {
            return new MotionConstraintCastDecision
            {
                Allowed = false,
                BlockReason = MotionCastBlockReason.HardDanger,
                RequiredStillMs = RequiredStill(castTime, 0L, positionLock, channel, postLock),
                HasKnownStationaryBudget = snapshot.IsKnown,
                UsedLegacyGate = !snapshot.IsKnown
            };
        }

        if (snapshot.HoldCasts)
        {
            return new MotionConstraintCastDecision
            {
                Allowed = false,
                BlockReason = MotionCastBlockReason.HoldCasts,
                RequiredStillMs = RequiredStill(castTime, 0L, positionLock, channel, postLock),
                HasKnownStationaryBudget = snapshot.IsKnown,
                UsedLegacyGate = !snapshot.IsKnown
            };
        }

        if (snapshot.IsKnown && snapshot.MaxStationaryMs is { } rawStationary)
        {
            var stationary = Math.Max(0L, rawStationary);
            var available = Math.Max(0L, SaturatingSubtract(stationary, startDelay));
            var effectiveAvailable = snapshot.ExternalHardCapMs is { } externalCap
                ? Math.Min(available, Math.Max(0L, externalCap))
                : available;
            // 仅当存在正的可用纯驻留窗口且无任何位置锁/引导/读条后锁定时才授予滑步信用。
            var canCredit = query.SlidecastEligible
                && castTime > 0L
                && effectiveAvailable > 0L
                && positionLock == 0L
                && channel == 0L
                && postLock == 0L;
            var credit = canCredit
                ? Math.Min(castTime, Math.Max(0L, query.VerifiedSlideMs))
                : 0L;
            var requiredStill = RequiredStill(castTime, credit, positionLock, channel, postLock);
            var allowedLimit = canCredit
                ? SaturatingAdd(effectiveAvailable, credit)
                : effectiveAvailable;

            MotionCastBlockReason reason;
            if (startDelay > stationary)
                reason = MotionCastBlockReason.StationaryWindow;
            else if (positionLock > effectiveAvailable)
                reason = MotionCastBlockReason.PositionLock;
            else if (channel > effectiveAvailable)
                reason = MotionCastBlockReason.Channel;
            else if (snapshot.ExternalHardCapMs is { } cap && requiredStill > Math.Max(0L, cap))
                reason = MotionCastBlockReason.ExternalCap;
            else if (requiredStill > effectiveAvailable)
                reason = MotionCastBlockReason.StationaryWindow;
            else
                reason = MotionCastBlockReason.None;

            var allowed = reason == MotionCastBlockReason.None;
            return new MotionConstraintCastDecision
            {
                Allowed = allowed,
                BlockReason = reason,
                UsedSlideCredit = credit > 0L,
                CreditedMs = credit,
                RequiredStillMs = requiredStill,
                AvailableStillMs = available,
                AllowedCastLimitMs = Math.Max(0L, allowedLimit),
                HasKnownStationaryBudget = true
            };
        }

        // 未知安全时长/旧保守回退：不补滑步信用，按旧保守上限与位置锁/引导约束。
        var legacyLimit = snapshot.MaxCastTimeMs;
        var legacyRequired = RequiredStill(castTime, 0L, positionLock, channel, postLock);
        if (legacyLimit is { } legacy && legacyRequired > legacy)
        {
            var reason = legacyLimit <= 0L
                ? MotionCastBlockReason.UnknownSafety
                : positionLock > legacy && positionLock >= channel && positionLock >= castTime
                    ? MotionCastBlockReason.PositionLock
                    : channel > legacy && channel >= castTime
                        ? MotionCastBlockReason.Channel
                        : MotionCastBlockReason.LegacyLimit;
            return new MotionConstraintCastDecision
            {
                Allowed = false,
                BlockReason = reason,
                RequiredStillMs = legacyRequired,
                AvailableStillMs = Math.Max(0L, legacy),
                AllowedCastLimitMs = Math.Max(0L, legacy),
                UsedLegacyGate = true,
                HasKnownStationaryBudget = false
            };
        }

        return new MotionConstraintCastDecision
        {
            Allowed = true,
            BlockReason = MotionCastBlockReason.None,
            RequiredStillMs = legacyRequired,
            AvailableStillMs = legacyLimit is { } lim ? Math.Max(0L, lim) : long.MaxValue,
            AllowedCastLimitMs = legacyLimit is { } l ? Math.Max(0L, l) : long.MaxValue,
            UsedLegacyGate = true,
            HasKnownStationaryBudget = false
        };
    }

    private static long RequiredStill(long castTime, long credit, long positionLock, long channel, long postLock)
    {
        var still = Math.Max(0L, SaturatingSubtract(castTime, credit));
        still = Math.Max(still, positionLock);
        still = Math.Max(still, channel);
        if (postLock > 0L)
            still = Math.Max(still, SaturatingAdd(castTime, postLock));
        return still;
    }

    private static long ComputeTravelMs(float pathYalms, float arrivalDeadbandYalms, float speedYps)
    {
        if (!float.IsFinite(pathYalms) || pathYalms <= 0f)
            return 0L;
        var deadband = float.IsFinite(arrivalDeadbandYalms) && arrivalDeadbandYalms > 0f ? arrivalDeadbandYalms : 0f;
        var netPath = Math.Max(0f, pathYalms - deadband);
        var seconds = netPath / speedYps;
        var rawMs = Math.Ceiling(seconds * 1000.0);
        if (!double.IsFinite(rawMs) || rawMs >= MaxStationaryCapMs)
            return MaxStationaryCapMs;
        if (rawMs <= 0.0)
            return 0L;
        return (long)rawMs;
    }

    private static long SaturatingAdd(long a, long b)
    {
        if (b > 0L && a > long.MaxValue - b)
            return long.MaxValue;
        if (b < 0L && a < long.MinValue - b)
            return long.MinValue;
        return a + b;
    }

    private static long SaturatingSubtract(long a, long b)
    {
        if (b < 0L && a > long.MaxValue + b)
            return long.MaxValue;
        if (b > 0L && a < long.MinValue + b)
            return long.MinValue;
        return a - b;
    }

    private static long? MinNullable(long? left, long? right) => (left, right) switch
    {
        (null, _) => right,
        (_, null) => left,
        ({ } a, { } b) => Math.Min(a, b)
    };
}
