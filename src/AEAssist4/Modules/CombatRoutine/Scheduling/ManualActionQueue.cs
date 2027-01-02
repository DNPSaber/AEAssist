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
    internal const long TrailingMashWindowMs = 300L;
    private const int Capacity = 4;
    private readonly List<(ManualActionPress Press, ActionIntent Intent, uint OriginalActualId)> _pending = new(Capacity);
    private readonly (uint BaseActionId, uint ActualId, long AtMs)[] _recentSubmissions = new (uint, uint, long)[Capacity];
    private int _recentSubmissionCount;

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
        {
            _pending.Clear();
            _recentSubmissionCount = 0;
        }
        _scope = scope;
    }

    public void Reset()
    {
        _scope = null;
        _pending.Clear();
        _recentSubmissionCount = 0;
    }

    /// <summary>记录刚成功提交的手动按键，并清理队列中同基础技能的残余连按。</summary>
    public void NoteSubmitted(uint baseActionId, uint actualId, long submittedAtMs)
    {
        if (baseActionId == 0 && actualId == 0)
            return;

        RecordRecent(baseActionId, actualId, submittedAtMs);
        PruneTrailingMashes(baseActionId, actualId, submittedAtMs);
    }

    /// <summary>记录手动按键已获服务器确认，刷新残余连按抑制窗口并清理队列中同技能的残余连按。</summary>
    public void NoteConfirmed(uint actualId, long confirmedAtMs)
    {
        if (actualId == 0)
            return;

        uint matchedBaseId = 0;
        for (var i = 0; i < _recentSubmissionCount; i++)
        {
            if (_recentSubmissions[i].ActualId == actualId)
            {
                matchedBaseId = _recentSubmissions[i].BaseActionId;
                if (confirmedAtMs > _recentSubmissions[i].AtMs)
                    _recentSubmissions[i] = (matchedBaseId, actualId, confirmedAtMs);
                break;
            }
        }

        if (matchedBaseId == 0)
            RecordRecent(0, actualId, confirmedAtMs);

        PruneTrailingMashes(matchedBaseId, actualId, confirmedAtMs);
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

        var replaced = false;
        for (var i = _pending.Count - 1; i >= 0; i--)
        {
            var queued = _pending[i];
            if (press.PressedAtMs >= queued.Intent.DeadlineMs)
            {
                _pending.RemoveAt(i);
                continue;
            }

            if (queued.Press.BaseActionId == press.BaseActionId || (press.IsGcd && queued.Press.IsGcd))
            {
                // 同键连按或同 GCD 车道的新输入一律以最新按键覆写旧项，避免过时 GCD 按 FIFO 抢发。
                if (!replaced)
                {
                    _pending[i] = (press, BuildIntent(press), press.ActualId);
                    replaced = true;
                }
                else
                {
                    _pending.RemoveAt(i);
                }
            }
        }
        if (replaced)
        {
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
        _pending.Add((press, BuildIntent(press), press.ActualId));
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

    public (ActionIntent Intent, FrozenSubmission Frozen, bool ClipGcd, bool OverwriteQueuedGcd, uint BaseActionId)? Select(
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
            var (press, intent, originalActualId) = _pending[i];
            if (state.NowMs >= intent.DeadlineMs)
            {
                LogManualDrop("expired", press.ActualId, intent.ActionKey.Value);
                _pending.RemoveAt(i);
                continue;
            }

            if (IsTrailingMash(in press))
            {
                LogManualDrop("trailing_mash", press.ActualId, intent.ActionKey.Value);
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
                    _pending[i] = (press, intent, originalActualId);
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
            if (error == ErrorCode.ActionUnavailable && press.ActualId != originalActualId)
            {
                // 排队期间发生技能变换且变换后不可用（如居合术/忍术回退为不可用的基础占位技能）：立即丢弃，绝不锁死 GCD 车道 3 秒。
                LogManualDrop("transformed_unavailable", press.ActualId, intent.ActionKey.Value);
                _pending.RemoveAt(i);
                continue;
            }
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
                }, clipGcd, overwriteQueuedGcd, press.BaseActionId);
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

    private void RecordRecent(uint baseActionId, uint actualId, long atMs)
    {
        for (var i = 0; i < _recentSubmissionCount; i++)
        {
            if ((baseActionId != 0 && _recentSubmissions[i].BaseActionId == baseActionId)
                || (actualId != 0 && _recentSubmissions[i].ActualId == actualId))
            {
                _recentSubmissions[i] = (
                    baseActionId != 0 ? baseActionId : _recentSubmissions[i].BaseActionId,
                    actualId != 0 ? actualId : _recentSubmissions[i].ActualId,
                    Math.Max(_recentSubmissions[i].AtMs, atMs));
                return;
            }
        }

        if (_recentSubmissionCount < _recentSubmissions.Length)
        {
            _recentSubmissions[_recentSubmissionCount++] = (baseActionId, actualId, atMs);
            return;
        }

        var oldestIndex = 0;
        for (var i = 1; i < _recentSubmissions.Length; i++)
        {
            if (_recentSubmissions[i].AtMs < _recentSubmissions[oldestIndex].AtMs)
                oldestIndex = i;
        }
        _recentSubmissions[oldestIndex] = (baseActionId, actualId, atMs);
    }

    private void PruneTrailingMashes(uint baseActionId, uint actualId, long atMs)
    {
        var cutoffMs = atMs + TrailingMashWindowMs;
        for (var i = _pending.Count - 1; i >= 0; i--)
        {
            var (press, intent, _) = _pending[i];
            if (press.PressedAtMs > cutoffMs)
                continue;
            if ((baseActionId != 0 && press.BaseActionId == baseActionId)
                || (actualId != 0 && press.ActualId == actualId))
            {
                LogManualDrop("trailing_mash", press.ActualId, intent.ActionKey.Value);
                _pending.RemoveAt(i);
            }
        }
    }

    private bool IsTrailingMash(in ManualActionPress press)
    {
        for (var i = 0; i < _recentSubmissionCount; i++)
        {
            var recent = _recentSubmissions[i];
            if (press.PressedAtMs > recent.AtMs + TrailingMashWindowMs)
                continue;
            if ((recent.BaseActionId != 0 && recent.BaseActionId == press.BaseActionId)
                || (recent.ActualId != 0 && recent.ActualId == press.ActualId))
                return true;
        }
        return false;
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
        ActionTarget.ForObjectId(press.Target.ObjectId), DeadlineMs: deadlineMs ?? (press.PressedAtMs + ManualActionPress.LifetimeMs), Source: Source)
    {
        Origin = ExecutionOrigin.HostManual
    };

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
