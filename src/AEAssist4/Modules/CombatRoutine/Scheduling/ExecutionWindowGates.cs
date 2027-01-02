using AEAssist4.Actions;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Framework.MemApi;
using AEAssist4.Jobs;
using AEAssist4.Mechanics;

namespace AEAssist4.CombatRoutine;

// 提交门：一个 intent 此刻能不能交出去。调度器提交与优先级请求选择共用同一判定。
internal static class ExecutionWindowGates
{
    // 共通能力技可以在 GCD 空闲时使用；GCD 转动时仍受常规织入容量和动画锁约束，且均受服务器回包栅栏约束。
    public static bool AllowsFrameworkOgcd(in ExecutionWindow window, in ExecutionHostState state, bool allowPrePull = false)
        => window.OgcdQueueOpen && !window.ClosedForCycle && !window.ServerAckPending
            && (allowPrePull || window.PrePullOpenMs is not > 0)
            && (window.CanSubmitOgcd || state.GcdRemainingMs == 0 && window.SubmittedReservations == 0);

    public static bool AllowsEmergencyTrueNorth(in ExecutionWindow window, in ExecutionHostState state)
        => window.OgcdQueueOpen && !window.ClosedForCycle && !window.ServerAckPending
            && window.PrePullOpenMs is not > 0
            && window.SubmittedReservations == 0
            && state.GcdDurationMs > 0
            && state.GcdRemainingMs >= JobActionPositional.EmergencyTrueNorthMinGcdRemainingMs
            && state.GcdRemainingMs > (window.GcdQueueOpenMs ?? 0);

    public static bool AllowsFrameworkAction(ActionIntent intent, in ExecutionWindow window, in ExecutionHostState state)
        => intent.Lane == ActionLane.Gcd
            ? window.PrePullOpenMs is not > 0 && Allows(intent, window)
            : AllowsFrameworkOgcd(window, state, intent.PrePull)
                || (intent.OgcdWeavePolicy != OgcdWeavePolicy.Standard
                    && FrameworkActionDecision.IsTrueNorth(intent.ActionKey)
                    && AllowsEmergencyTrueNorth(window, state));

    // 判定顺序是关闸 → lane 队列 → 插槽容量 → 插槽时机。
    //   关闸：plan 要求本 GCD 周期不再出任何动作，谁都别放。
    //   容量：plan 步骤的序列布局本身就是它的容量声明——一个 GCD 后面跟三个 oGCD，那就是要占三个插槽，
    //         所以 plan 只受物理上限约束；常规决策（规则/优先级请求/utility）按宿主两插/三插配置封顶。
    //   时机：SecondHalf 要等后半段相位；后半段一开，本周期剩下的插槽都按 Asap 处理。
    // forced：强制级优先请求（时间轴/热键）允许声明了 AllowIdle/AllowGcdTail 的 oGCD 在 GCD 尾段提交——
    // 此时织入容量算出来是 0，但 oGCD 队列开放且无动画锁/回包栅栏，可以先把减伤丢出去，代价是紧接的 GCD 被动画锁轻微后推。
    public static bool Allows(ActionIntent intent, ExecutionWindow window, bool planStep = false, bool forced = false)
    {
        if (window.ClosedForCycle)
            return false;
        if (intent.Lane == ActionLane.Gcd)
            return window.CanSubmitGcd;
        if (!window.OgcdQueueOpen)
            return false;
        // 常规决策按 `CanSubmitOgcd`（已扣掉本周期已用插槽）；plan 步骤的序列布局本身就是容量声明，
        // 只看"从此刻起还插不插得下"，不再拿整周期总数和已用数相减。
        // 仅显式声明 OgcdWeavePolicy.AllowGcdTail 的能力技（如星灵移位）允许在 GCD 尾段排队窗内提前提交；
        // AllowIdle（及 AllowGcdTail）均允许 GCD 空闲或 forced 抢插时提交。
        var allowGcdTailIdleOgcd = intent is { Lane: ActionLane.Ogcd, OgcdWeavePolicy: OgcdWeavePolicy.AllowGcdTail }
            && !window.ServerAckPending
            && window.SubmittedReservations == 0
            && window.PrePullOpenMs is not > 0
            && window.GcdRemainingMs is > 0
            && window.GcdQueueOpenMs is > 0
            && window.GcdRemainingMs <= window.GcdQueueOpenMs;
        if (!planStep && !window.CanSubmitOgcd
            && !allowGcdTailIdleOgcd
            && !(intent is { Lane: ActionLane.Ogcd, OgcdWeavePolicy: >= OgcdWeavePolicy.AllowIdle }
                && (window.CanSubmitIdleOgcd || (forced && !window.ServerAckPending))))
            return false;
        if (planStep && (window.ServerAckPending || window.WeavesThatFit <= 0))
            return false;
        return intent.Weave == WeaveTiming.Asap || window.SecondHalfOpen;
    }
}

// 在候选选择及最终提交时检查新的读条与位置锁定技能。瞬发与无锁动作不受影响。
// 已知纯驻留预算时按 MotionConstraintBudget 同源规则判定：滑步信用只授予确认可滑步的实际动作，
// 位置锁/引导/热病不享信用；实测仍在移动或旧保守回退时仍拦截读条。
internal readonly struct CastSubmissionGate(
    bool holdCasts,
    long? maxCastTimeMs,
    SchedulerDiagnostics? diagnostics = null,
    long atMs = 0,
    bool forceCancelCast = false,
    float? slackToDeadlineSec = null,
    long? maxStationaryMs = null,
    long startDelayMs = 0,
    long? externalHardCapMs = null,
    bool measuredMoving = false)
{
    // 确认可滑步动作的默认滑步窗口（与求解器/运动仲裁 450ms 口径一致）。
    internal const long DefaultSlidecastWindowMs = 450L;

    private bool HasStationaryBudget => maxStationaryMs.HasValue;

    public bool IsRestricted => holdCasts || forceCancelCast || maxCastTimeMs.HasValue || slackToDeadlineSec.HasValue
        || maxStationaryMs.HasValue || measuredMoving;

    // 角色站稳且仅因未知地面采样限制读条时，对手动热栏同时解除 maxCastTimeMs 与 maxStationaryMs 拦截；保留移动保持、强制断条、外部硬上限与位置锁。
    public CastSubmissionGate ForManualHotbar(in CombatFrame frame, in ExecutionHostState state)
        => state.IsTerrainOnlyCastLimit
            && maxCastTimeMs == 0L
            && maxStationaryMs is null or 0L
            && !externalHardCapMs.HasValue
            && frame.Player.IsMoving == false
            && !measuredMoving
            ? new(holdCasts, null, diagnostics, atMs, forceCancelCast, slackToDeadlineSec,
                maxStationaryMs: null, startDelayMs: startDelayMs, externalHardCapMs: externalHardCapMs, measuredMoving: measuredMoving)
            : this;

    public bool Blocks(ICombatFrame frame, in ActionIntent intent)
    {
        if (!IsRestricted || intent.Kind is not (ActionKind.Gcd or ActionKind.Ogcd))
            return false;
        var action = FrameQuery.Action(frame, intent.ActionKey);
        return Blocks(intent.Kind, action?.CastTimeMs, intent.ActionKey, action?.ResolvedId);
    }

    public bool Blocks(ActionKind kind, long? castTimeMs, ActionCatalogKey key, uint? actionId)
    {
        if (kind is not (ActionKind.Gcd or ActionKind.Ogcd))
            return false;
        if (!EvaluateBlock(kind, castTimeMs, actionId, out _, out var movement))
            return false;
        diagnostics?.NoteCastBlock(key, actionId, castTimeMs ?? 0L, maxCastTimeMs, movement, atMs, forceCancelCast);
        return true;
    }

    // 纯只读预览：与正式提交门同源判定，但不写诊断/寄存器；供候选预检区分已知读条冲突与等待。
    public bool TryPreviewBlock(ActionKind kind, long? castTimeMs, uint? actionId, out MotionCastBlockReason reason)
    {
        reason = MotionCastBlockReason.None;
        if (kind is not (ActionKind.Gcd or ActionKind.Ogcd))
            return false;
        return EvaluateBlock(kind, castTimeMs, actionId, out reason, out _);
    }

    private bool EvaluateBlock(ActionKind kind, long? castTimeMs, uint? actionId,
        out MotionCastBlockReason reason, out bool movement)
    {
        reason = MotionCastBlockReason.None;
        movement = false;
        if (kind is not (ActionKind.Gcd or ActionKind.Ogcd))
            return false;

        var positionLockMs = actionId is > 0 and var posId
            ? ActionPositionLockCatalog.GetPositionLockMs(posId)
            : 0L;
        var channelMs = actionId is > 0 and var chanId
            ? GetChannelMs(chanId)
            : 0L;
        var isTrueInstant = castTimeMs is not > 0 && positionLockMs == 0L && channelMs == 0L;

        // 实测仍在移动：读条会被移动打断，不能因起步锁存到期或旧采样而放行。
        if (measuredMoving && castTimeMs is > 0)
        {
            reason = MotionCastBlockReason.MeasuredMovement;
            movement = true;
            return true;
        }

        if (HasStationaryBudget)
        {
            if (isTrueInstant)
                return false;

            var effectiveExternalCap = forceCancelCast ? 0L : externalHardCapMs;
            var snapshot = MotionConstraintBudget.FromStationary(
                maxStationaryMs!.Value,
                startDelayMs,
                effectiveExternalCap,
                holdCasts,
                hardBlocked: forceCancelCast);
            var query = new MotionConstraintCastQuery
            {
                CastTimeMs = castTimeMs ?? 0L,
                SlidecastEligible = castTimeMs is > 0 && positionLockMs == 0L && channelMs == 0L,
                VerifiedSlideMs = DefaultSlidecastWindowMs,
                PositionLockMs = positionLockMs,
                ChannelMs = channelMs
            };
            var decision = MotionConstraintBudget.EvaluateCast(in snapshot, in query);
            if (decision.Allowed)
            {
                // 旧保守上限仍保留为额外硬约束：位置锁/引导与纯驻留均不得越过旧上限。
                if (slackToDeadlineSec is { } legacySlack && actionId is > 0 and var legacyId
                    && IsActionLockedByDeadline(legacyId, legacySlack))
                {
                    reason = MotionCastBlockReason.LegacyLimit;
                    movement = holdCasts;
                    return true;
                }

                return false;
            }

            reason = decision.BlockReason;
            movement = holdCasts || decision.BlockReason == MotionCastBlockReason.HoldCasts;
            return true;
        }

        if (isTrueInstant)
            return false;

        if (slackToDeadlineSec is { } slack && actionId is > 0 and var id && IsActionLockedByDeadline(id, slack))
        {
            reason = MotionCastBlockReason.LegacyLimit;
            movement = holdCasts;
            return true;
        }

        var castMs = castTimeMs ?? 0L;
        if (!holdCasts && !forceCancelCast && !(castMs > maxCastTimeMs) && !(positionLockMs > maxCastTimeMs) && !(channelMs > maxCastTimeMs))
            return false;

        reason = forceCancelCast ? MotionCastBlockReason.HardDanger
            : holdCasts ? MotionCastBlockReason.HoldCasts
            : positionLockMs > maxCastTimeMs && positionLockMs >= channelMs && positionLockMs >= castMs ? MotionCastBlockReason.PositionLock
            : channelMs > maxCastTimeMs && channelMs >= castMs ? MotionCastBlockReason.Channel
            : MotionCastBlockReason.LegacyLimit;
        movement = holdCasts;
        return true;
    }

    // 移动即打断类引导/定身技能的最小静止需求毫秒数（未收录返回 0）。
    internal static long GetChannelMs(uint actionId) => actionId switch
    {
        SprintJobGuardrails.NinjaTenChiJinActionId => 3_200L,
        SprintJobGuardrails.SamuraiMeditateActionId => 3_000L,
        SprintJobGuardrails.MachinistFlamethrowerActionId => 1_000L,
        SprintJobGuardrails.PaladinPassageOfArmsActionId => 1_000L,
        SprintJobGuardrails.AstrologianCollectiveUnconsciousActionId => 1_000L,
        SprintJobGuardrails.DancerImprovisationActionId => 1_000L,
        _ => 0L
    };

    /// <summary>
    /// 判断动作是否因位置锁定时间超过剩余安全裕度而被拦截（<c>SlackToDeadlineSec &lt; PositionLockSec</c>）。
    /// </summary>
    public static bool IsActionLockedByDeadline(float slackToDeadlineSec, float positionLockSec)
        => positionLockSec > 0f
            && float.IsFinite(positionLockSec)
            && float.IsFinite(slackToDeadlineSec)
            && slackToDeadlineSec < positionLockSec;

    /// <summary>
    /// 查询 <see cref="ActionPositionLockCatalog"/> 判断指定技能是否因位置锁定超过剩余安全裕度而被拦截。
    /// </summary>
    public static bool IsActionLockedByDeadline(uint actionId, float slackToDeadlineSec)
        => actionId != 0u
            && ActionPositionLockCatalog.TryGetPositionLockSec(actionId, out var lockSec)
            && IsActionLockedByDeadline(slackToDeadlineSec, lockSec);

    /// <summary>
    /// 判断玩家是否持有会阻止施放动作的变身类状态；未传入委托时默认查询 <see cref="TransformationStatusCatalog.IsTransformationStatus"/>。
    /// </summary>
    public static bool IsActionBlockedByTransformationStatus(
        ReadOnlySpan<uint> activePlayerStatuses,
        Func<uint, bool>? isBlockingTransformationStatus = null)
    {
        if (activePlayerStatuses.IsEmpty)
            return false;
        if (isBlockingTransformationStatus is null)
        {
            for (var i = 0; i < activePlayerStatuses.Length; i++)
            {
                if (TransformationStatusCatalog.IsTransformationStatus(activePlayerStatuses[i]))
                    return true;
            }
            return false;
        }
        for (var i = 0; i < activePlayerStatuses.Length; i++)
        {
            if (isBlockingTransformationStatus(activePlayerStatuses[i]))
                return true;
        }
        return false;
    }

    /// <summary>基于当前战斗帧玩家状态列表判断是否持有阻断常规施法的变身/角色扮演状态（零堆分配）。</summary>
    public static bool IsActionBlockedByTransformationStatus(in CombatFrame frame)
    {
        var playerId = frame.Player.ObjectId;
        if (playerId == 0UL)
            return false;
        var statuses = frame.Statuses.Span;
        for (var i = 0; i < statuses.Length; i++)
        {
            ref readonly var st = ref statuses[i];
            if (st.TargetObjectId == playerId && TransformationStatusCatalog.IsTransformationStatus(st.StatusId))
                return true;
        }
        return false;
    }
}
