using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Framework.Log;
using ManualActionPress = AEAssist4.Framework.MemApi.ManualActionPress;
using IMemApiAction = AEAssist4.Framework.MemApi.IMemApiAction;

namespace AEAssist4.CombatRoutine;

// 热栏按键只保存短期意图；每帧允许另一条 lane 和常规循环在等待期间继续运行。
internal sealed class ManualActionQueue
{
    // 前冲步、以太变移、回避跳跃、地狱入境、地狱出境与速涂：按面向释放的位移能力技，允许卡 GCD 立即提交。
    internal static bool IsClipGcdMovementAction(uint actionId)
        => MovementActionCatalog.TryGet(actionId, out var spec) && spec.AllowManualClipGcd;

    public const string Source = "manual-hotbar";
    private const int Capacity = 4;
    private readonly List<(ManualActionPress Press, ActionIntent Intent)> _pending = new(Capacity);

    /// <summary>是否存在尚未被选中的手操热栏请求（手动锁让权：Outlook 预告不调用/撤销）。</summary>
    public bool HasPending => _pending.Count > 0;
    private (ulong Session, ulong Player, uint Territory, JobId Job)? _scope;

    public void Observe(CombatFrame frame, bool enabled)
    {
        if (!enabled || frame.Encounter.InCombat != true || frame.Encounter.IsPvp != false
            || frame.Header.TerritoryId == 0 || frame.Player.ObjectId == 0 || frame.Player.JobId is not { } job)
        {
            Reset();
            return;
        }

        var scope = (frame.Header.RuntimeSessionId, frame.Player.ObjectId, frame.Header.TerritoryId, job);
        if (_scope != scope)
            _pending.Clear();
        _scope = scope;
    }

    public void Reset()
    {
        _scope = null;
        _pending.Clear();
    }

    public bool TryEnqueue(ManualActionPress press)
    {
        if (_scope is not { } scope || scope.Player != press.PlayerId || scope.Territory != press.TerritoryId
            || scope.Job != press.Job)
        {
            if (CombatLog.IsActive)
            {
                CombatLog.Debug(
                    CombatLogCategory.Req,
                    "req.manual.drop",
                    nameof(ManualActionQueue),
                    null,
                    CombatLog.Field("reason", _scope is null ? "out_of_scope" : "scope_mismatch"),
                    CombatLog.Field("baseActionId", press.BaseActionId),
                    CombatLog.Field("actualId", press.ActualId));
            }
            return false;
        }

        for (var i = _pending.Count - 1; i >= 0; i--)
        {
            var queued = _pending[i];
            if (press.PressedAtMs >= queued.Intent.DeadlineMs)
                _pending.RemoveAt(i);
            else if (queued.Press.BaseActionId == press.BaseActionId)
            {
                // 连按只保留一份，重新选中目标后按键则以这次输入为准。
                _pending[i] = (press, BuildIntent(press));
                if (CombatLog.IsActive)
                {
                    CombatLog.Debug(
                        CombatLogCategory.Req,
                        "req.manual.enqueue",
                        nameof(ManualActionQueue),
                        null,
                        CombatLog.Field("baseActionId", press.BaseActionId),
                        CombatLog.Field("actualId", press.ActualId),
                        CombatLog.Field("targetId", press.Target.ObjectId),
                        CombatLog.Field("isGcd", press.IsGcd),
                        CombatLog.Field("replaced", true));
                }
                return true;
            }
        }
        if (_pending.Count >= Capacity)
        {
            if (CombatLog.IsActive)
            {
                CombatLog.Debug(
                    CombatLogCategory.Req,
                    "req.manual.drop",
                    nameof(ManualActionQueue),
                    null,
                    CombatLog.Field("reason", "capacity"),
                    CombatLog.Field("baseActionId", press.BaseActionId),
                    CombatLog.Field("actualId", press.ActualId));
            }
            return false;
        }
        _pending.Add((press, BuildIntent(press)));
        if (CombatLog.IsActive)
        {
            CombatLog.Debug(
                CombatLogCategory.Req,
                "req.manual.enqueue",
                nameof(ManualActionQueue),
                null,
                CombatLog.Field("baseActionId", press.BaseActionId),
                CombatLog.Field("actualId", press.ActualId),
                CombatLog.Field("targetId", press.Target.ObjectId),
                CombatLog.Field("isGcd", press.IsGcd),
                CombatLog.Field("replaced", false));
        }
        return true;
    }

    public (ActionIntent Intent, FrozenSubmission Frozen, bool ClipGcd, bool OverwriteQueuedGcd)? Select(
        in ExecutionWindow window,
        in ExecutionHostState state,
        IManualActionExecutionHost host,
        AttemptLedger attempts,
        IMemApiAction? actions,
        out bool holdGcdLane,
        CastSubmissionGate castGate = default,
        bool allowClipGcd = false,
        bool canOverwriteQueuedGcd = false)
    {
        holdGcdLane = false;
        var gcdWindowReadyOrNear = !window.ClosedForCycle
            && !state.ActionsSuppressed
            && !state.IsCasting
            && window.PrePullOpenMs is not > 0
            && (window.CanSubmitGcd || canOverwriteQueuedGcd || state.GcdRemainingMs <= CombatScheduler.ActionQueueWindowMs);

        for (var i = 0; i < _pending.Count;)
        {
            var (press, intent) = _pending[i];
            if (state.NowMs >= intent.DeadlineMs)
            {
                LogManualDrop("expired", press.ActualId, intent.ActionKey.Value);
                _pending.RemoveAt(i);
                continue;
            }

            // 动态跟随技能变换（如贤者均衡→均衡诊断/预后或触发替换）：同通道内刷新实际 ID，避免等待期被误丢弃。
            if (actions is not null)
            {
                var resolvedId = actions.CheckActionChange(press.BaseActionId);
                if (resolvedId == 0)
                {
                    LogManualDrop("action_changed", press.ActualId, intent.ActionKey.Value);
                    _pending.RemoveAt(i);
                    continue;
                }

                if (resolvedId != press.ActualId)
                {
                    if (actions.IsGcdAction(resolvedId) is { } resolvedIsGcd && resolvedIsGcd != press.IsGcd)
                    {
                        LogManualDrop("action_changed", press.ActualId, intent.ActionKey.Value);
                        _pending.RemoveAt(i);
                        continue;
                    }

                    press = press with { ActualId = resolvedId };
                    intent = BuildIntent(press, intent.DeadlineMs);
                    _pending[i] = (press, intent);
                }
            }

            var clipGcd = allowClipGcd && !press.IsGcd && IsClipGcdMovementAction(press.ActualId);
            var overwriteQueuedGcd = press.IsGcd && canOverwriteQueuedGcd && !window.CanSubmitGcd;
            if (!Allows(intent, window, state, clipGcd, overwriteQueuedGcd) || attempts.HasSubmittedAction(press.ActualId))
            {
                // 手动 GCD 在 GCD 排队窗已开、仅因动画锁/队列尚未就绪暂缓时保留 GCD 通道，避免 ACR 抢先偷走这一发 GCD。
                if (press.IsGcd && gcdWindowReadyOrNear && !attempts.HasSubmittedAction(press.ActualId)
                    && (state.AnimationLockMs > 0 || window.ServerAckPending))
                {
                    holdGcdLane = true;
                }
                i++;
                continue;
            }
            var castTime = castGate.IsRestricted ? actions?.GetCastTimeMs(press.ActualId) : null;
            if (castGate.Blocks(intent.Kind, castTime, intent.ActionKey, press.ActualId))
            {
                if (press.IsGcd && gcdWindowReadyOrNear)
                    holdGcdLane = true;
                i++;
                continue;
            }
            var error = host.ValidateManualAction(intent, press.ActualId, press.Target, overwriteQueuedGcd);
            if (error is ErrorCode.ActionUnavailable or ErrorCode.OutOfRange or ErrorCode.LineOfSightBlocked or ErrorCode.WindowUnavailable)
            {
                if (press.IsGcd && gcdWindowReadyOrNear && error is ErrorCode.WindowUnavailable or ErrorCode.ActionUnavailable)
                    holdGcdLane = true;
                i++;
                continue;
            }
            _pending.RemoveAt(i);
            if (error == ErrorCode.None)
                return (intent, new FrozenSubmission(ErrorCode.None, press.ActualId, press.Target)
                {
                    ExpectedCastTimeMs = castTime ?? actions?.GetCastTimeMs(press.ActualId) ?? 0
                }, clipGcd, overwriteQueuedGcd);
            if (CombatLog.IsActive)
            {
                CombatLog.Debug(
                    CombatLogCategory.Req,
                    "req.manual.drop",
                    nameof(ManualActionQueue),
                    null,
                    CombatLog.Field("reason", "validation_failed"),
                    CombatLog.Field("code", error.ToString()),
                    CombatLog.Field("actualId", press.ActualId),
                    CombatLog.Field("action", intent.ActionKey.Value));
            }
        }
        return null;
    }

    private static void LogManualDrop(string reason, uint actualId, string actionKey)
    {
        if (!CombatLog.IsActive)
            return;
        CombatLog.Debug(
            CombatLogCategory.Req,
            "req.manual.drop",
            nameof(ManualActionQueue),
            null,
            CombatLog.Field("reason", reason),
            CombatLog.Field("actualId", actualId),
            CombatLog.Field("action", actionKey));
    }

    private static ActionIntent BuildIntent(ManualActionPress press, long? deadlineMs = null) => new(new($"host.manual.{press.ActualId}"),
        press.IsGcd ? ActionKind.Gcd : ActionKind.Ogcd, press.IsGcd ? ActionLane.Gcd : ActionLane.Ogcd,
        ActionTarget.ForObjectId(press.Target.ObjectId), DeadlineMs: deadlineMs ?? (press.PressedAtMs + ManualActionPress.LifetimeMs), Source: Source);

    public static bool Allows(in ActionIntent intent, in ExecutionWindow window, in ExecutionHostState state,
        bool clipGcd = false, bool overwriteQueuedGcd = false)
    {
        if (window.PrePullOpenMs is > 0 || state.AnimationLockMs > 0)
            return false;
        // 允许手动 GCD 在 500ms 原生排队窗内直接顶替 ACR 尚未分发的预排队 GCD。
        if (overwriteQueuedGcd && intent.Lane == ActionLane.Gcd)
            return !state.ActionsSuppressed && !state.IsCasting && !window.ClosedForCycle && !window.ServerAckPending
                && window.AnimationLockRemainingMs is not > 0
                && state.GcdRemainingMs is > 0 and <= CombatScheduler.ActionQueueWindowMs;
        // 卡 GCD 只保留游戏可执行前提：不等插入容量/时机、回包栅栏与 plan 周期关闸。
        if (clipGcd && intent.Lane == ActionLane.Ogcd)
            return !state.ActionsSuppressed && !state.IsCasting && window.AnimationLockRemainingMs is not > 0
                && (window.OgcdQueueOpen || window.ClosedForCycle);
        return ExecutionWindowGates.Allows(intent, window);
    }
}
