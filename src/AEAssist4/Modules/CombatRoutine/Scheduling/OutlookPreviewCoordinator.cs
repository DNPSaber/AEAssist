using System.Runtime.CompilerServices;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Framework.Diagnostics;

namespace AEAssist4.CombatRoutine;

/// <summary>协调 v3 纯前瞻“下一发硬读条”预告的采样、校验、缓存与撤销，不建冻结也不写受理承诺。</summary>
internal sealed class OutlookPreviewCoordinator(
    IOutlookCastPreviewChannel? channel,
    SchedulerDiagnostics diagnostics,
    Func<(TimelineSchedule? Schedule, TimelinePhaseState PhaseState)>? timelineContext)
{
    private bool _invokedThisFrame;
    private bool _published;
    private ulong _targetId;
    private long _phaseToken;
    private long _epoch;
    private long _expiresAtMs = long.MinValue;

    /// <summary>本帧是否已在普通战斗决策点调用过前瞻。</summary>
    public bool InvokedThisFrame => _invokedThisFrame;

    /// <summary>每帧开始时重置单帧调用标记。</summary>
    public void ResetFrameFlag() => _invokedThisFrame = false;

    /// <summary>在普通战斗决策点、进入候选 build 或旧 Resolve 之前调用一次前瞻并发布或撤销只读预告。</summary>
    public void Observe(
        in CombatFrame frame,
        in CombatFrame packageFrame,
        IRotationCallbackHost rotation,
        ICombatFrame callbackFrame,
        long epoch,
        bool manualPending)
    {
        _invokedThisFrame = true;
        var nowMs = frame.Header.SampledAtMs;
        var targetId = frame.CurrentTarget.ObjectId ?? 0UL;
        var phaseToken = ComputePhaseToken(in frame);

        // 旧预告只在同一代/同一目标/同一阶段且未过期时可续用；否则先撤销再决定本次是否发布。
        if (_published
            && (targetId == 0UL
                || targetId != _targetId
                || phaseToken != _phaseToken
                || epoch != _epoch
                || nowMs > _expiresAtMs))
        {
            var reason = targetId == 0UL || targetId != _targetId
                ? "TargetChanged"
                : phaseToken != _phaseToken
                    ? "PhaseChanged"
                    : epoch != _epoch ? "GenerationChanged" : "Expired";
            Revoke(reason);
        }

        bool supportsOutlook;
        try
        {
            supportsOutlook = rotation.SupportsOutlook;
        }
        catch (Exception exception)
        {
            diagnostics.RecordOutlook($"Faulted:{exception.GetType().Name}");
            Revoke("Faulted");
            return;
        }
        if (!supportsOutlook)
        {
            // v1/v2/未声明 WithOutlook：保持 Unsupported，零行为变化（无诊断、无预告）。
            Revoke("Unsupported");
            return;
        }
        if (manualPending)
        {
            // 手动锁/手操热栏请求待选：不调用前瞻，撤销旧预告，让手操优先。
            Revoke("ManualLock");
            return;
        }

        OutlookInvocationResult result;
        try
        {
            result = rotation.InvokeOutlook(callbackFrame, epoch);
        }
        catch (Exception exception)
        {
            // 自定义宿主或代理边界外的异常一律隔离：不中断候选/旧 Resolve，不当作安全证明。
            diagnostics.RecordOutlook($"Faulted:{exception.GetType().Name}");
            Revoke("Faulted");
            return;
        }

        switch (result.Outcome)
        {
            case OutlookInvocationOutcome.Plan:
                var plan = result.Plan;
                if (TryBuildPreview(in packageFrame, in plan, nowMs, out var preview, out var invalidReason))
                {
                    Publish(in preview, phaseToken, epoch, nowMs);
                    break;
                }
                diagnostics.RecordOutlookNoPreview(invalidReason);
                Revoke("NoPreview");
                break;
            case OutlookInvocationOutcome.NoPlan:
                diagnostics.RecordOutlook("NoPlan");
                Revoke("NoPlan");
                break;
            case OutlookInvocationOutcome.Invalid:
                diagnostics.RecordOutlook("Invalid");
                Revoke("Invalid");
                break;
            case OutlookInvocationOutcome.Rejected:
                diagnostics.RecordOutlook("Rejected");
                Revoke("Rejected");
                break;
            case OutlookInvocationOutcome.Faulted:
                diagnostics.RecordOutlook("Faulted");
                Revoke("Faulted");
                break;
            default:
                Revoke("Unsupported");
                break;
        }
    }

    /// <summary>撤销当前已发布的前瞻预告。</summary>
    public void Revoke(string reason)
    {
        if (!_published)
            return;
        _published = false;
        _targetId = 0UL;
        _phaseToken = 0;
        _epoch = 0;
        _expiresAtMs = long.MinValue;
        channel?.Clear();
        diagnostics.RecordOutlookRevoked(reason);
    }

    private void Publish(in OutlookCastPreview preview, long phaseToken, long epoch, long nowMs)
    {
        _published = true;
        _targetId = preview.TargetObjectId;
        _phaseToken = phaseToken;
        _epoch = epoch;
        _expiresAtMs = preview.ExpiresAtMs;
        channel?.Publish(in preview, nowMs);
        diagnostics.RecordOutlookPreview(in preview);
    }

    // 仅当首步为可证明的“下一发硬读条”时才形成只读预告：CastTimeMs>0、起手在视界内、目标/动作/资源与当帧匹配。
    private static bool TryBuildPreview(
        in CombatFrame frame,
        in OutlookPlan plan,
        long nowMs,
        out OutlookCastPreview preview,
        out string invalidReason)
    {
        preview = default;
        invalidReason = string.Empty;
        if (plan.HorizonMs is <= 0 or > OutlookPlan.MaxHorizonMs)
        {
            invalidReason = "Horizon";
            return false;
        }
        if (!plan.Gcd.TryGetStep(0, out var step))
        {
            invalidReason = "NoStep";
            return false;
        }
        if (step.CastTimeMs <= 0)
        {
            invalidReason = "Instant";
            return false;
        }
        if (step.StartOffsetMs < 0 || step.StartOffsetMs > plan.HorizonMs)
        {
            invalidReason = "StartOffset";
            return false;
        }
        var targetId = frame.CurrentTarget.ObjectId ?? 0UL;
        if (targetId == 0UL)
        {
            invalidReason = "NoTarget";
            return false;
        }
        var targetMatches = step.Target.Kind switch
        {
            ActionTargetKind.CurrentTarget => true,
            ActionTargetKind.ObjectId => step.Target.Value == targetId,
            _ => false
        };
        if (!targetMatches)
        {
            invalidReason = "Target";
            return false;
        }
        if (!TryValidateAction(in frame, step.ActionKey, out var actionReason))
        {
            invalidReason = actionReason;
            return false;
        }

        preview = new OutlookCastPreview
        {
            SampledAtMs = nowMs,
            ExpiresAtMs = nowMs + plan.HorizonMs,
            TargetObjectId = targetId,
            ActionKey = step.ActionKey,
            CastTimeMs = step.CastTimeMs,
            StartOffsetMs = step.StartOffsetMs,
            PositionLockMs = Math.Max(0, step.PositionLockMs),
            HorizonMs = plan.HorizonMs,
            StopFlushMarginMs = Movement.MovementArbiter.DefaultStopFlushMarginMs,
        };
        return true;
    }

    // 只凭当帧已采样动作事实证明“下一发读条的资源/解锁匹配”：不要求 IsUsable/IsOffCooldown（滚动 GCD 期间可为 false）。
    private static bool TryValidateAction(in CombatFrame frame, ActionCatalogKey key, out string reason)
    {
        reason = "ActionMissing";
        var states = frame.ActionStates.Span;
        for (var index = 0; index < states.Length; index++)
        {
            var state = states[index];
            if (!string.Equals(state.ActionKey.Value, key.Value, StringComparison.OrdinalIgnoreCase))
                continue;
            if (state.Availability != Availability.Available)
            {
                reason = "ActionUnavailable";
                return false;
            }
            if (state.IsUnlocked == false)
            {
                reason = "ActionLocked";
                return false;
            }
            if (state.IsResourceSufficient == false)
            {
                reason = "Resource";
                return false;
            }
            if (state.ResolvedId is not > 0u && state.CanonicalId == 0u)
            {
                reason = "ActionUnresolved";
                return false;
            }
            if (state.CastTimeMs is { } knownCast && knownCast <= 0)
            {
                reason = "ActionInstant";
                return false;
            }
            reason = string.Empty;
            return true;
        }
        return false;
    }

    // 阶段/会话身份：时间轴阶段（阶段 ID + 切换次数 + 轴实例）、运行时与区域；变化即撤销旧预告（同 ID 重入也换代）。
    private long ComputePhaseToken(in CombatFrame frame)
    {
        var hash = new HashCode();
        hash.Add(frame.Header.RuntimeSessionId);
        hash.Add(frame.Header.TerritoryId);
        if (timelineContext is not null)
        {
            try
            {
                var (schedule, phaseState) = timelineContext();
                hash.Add(schedule is null ? 0 : RuntimeHelpers.GetHashCode(schedule));
                hash.Add(phaseState.PhaseId, StringComparer.Ordinal);
                hash.Add(phaseState.TransitionCount);
            }
            catch (Exception boundaryError)
            {
                BoundaryDiagnostics.Record(boundaryError);
                // 时间轴上下文不可用：仅按运行时/区域判定阶段身份，未知不伪造阶段匹配。
            }
        }
        return hash.ToHashCode();
    }
}
