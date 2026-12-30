using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Framework.MemApi;
using AEAssist4.Mechanics;

namespace AEAssist4.CombatRoutine;

/// <summary>
/// 候选只读预检与正式提交门共享的方向判定：同源读取 <see cref="ExecutionHostState.FacingGate"/> 有效弧/必保持锁向，
/// 按动作实际可能朝向判断；信息不足或快照不可用时回退旧 <see cref="ExecutionHostState.SuppressTargetFacingActions"/> 与实时护栏。
/// </summary>
internal static class FacingGateEvaluator
{
    // 读条/起手到判定之间目标可能横移的几何不确定量（设计算例：3y 处横移 0.6y 约 11.3°）。
    private const float CastTargetUncertaintyYalms = 0.6f;
    // 瞬发动作朝向视为当前帧确定；超过该读条时长才计入位置不确定范围。
    private const long CastUncertaintyThresholdMs = 50L;
    // 瞬发目标面向动作的小幅保守角度裕度（约 2.86°），避免 45°/135° 等边界弧在位置抖动下擦边放行。
    private const float InstantEntityAngularMarginRad = 0.05f;
    // 凝视读条保护提前量（秒）。
    private const float GazeCastMarginSeconds = 0.75f;
    // 进行中读条在服务端判定/滑步自动转向的提前窗（秒）。
    private const float CastCompletionAutoFaceLeadSec = 0.30f;

    /// <summary>
    /// 判断当前已开始的读条在读条结束（含服务端滑步判定提前窗）时，是否会因自动面向目标落入
    /// <see cref="FacingConstraintSnapshot"/> 禁止朝向弧或无安全交集而须安全中断读条。
    /// 自身/无目标读条、快照不可用或几何未知时返回 false（绝不误断自身读条）。
    /// </summary>
    internal static bool ShouldCancelActiveCastForFacingGate(
        in CombatFrame frame,
        FacingConstraintSnapshot? facingGate,
        ulong castTargetId,
        long? castRemainingMs)
    {
        if (facingGate is null || !facingGate.IsAvailable || facingGate.HasUnresolvedInput || !facingGate.HasAnyConstraint)
            return false;
        if (castTargetId == 0UL || castTargetId == frame.Player.ObjectId)
            return false;
        if (castRemainingMs is not { } remMs || remMs <= 0L)
            return false;
        if (frame.Player.PositionYalms is not { } playerPos
            || !float.IsFinite(playerPos.X) || !float.IsFinite(playerPos.Z))
            return false;

        Vector3 targetPos;
        if (FrameQuery.TryFindEntity(in frame, castTargetId, out var entity)
            && entity.PositionYalms is { } entityPos)
        {
            targetPos = entityPos;
        }
        else if (TryFindPartyMemberPosition(in frame, castTargetId, out var partyPos))
        {
            targetPos = partyPos;
        }
        else
        {
            return false;
        }

        if (!float.IsFinite(targetPos.X) || !float.IsFinite(targetPos.Z))
            return false;

        var delta = new Vector2(targetPos.X - playerPos.X, targetPos.Z - playerPos.Z);
        if (delta.LengthSquared() <= 1e-8f)
            return false;

        var nowMs = frame.Header.SampledAtMs;
        var nowSec = (float)(nowMs * 0.001d);
        var completionSec = (float)((nowMs + remMs) * 0.001d);
        var windowStartSec = MathF.Max(nowSec, completionSec - CastCompletionAutoFaceLeadSec);
        var preview = new FacingActionPreview
        {
            TurnKind = FacingActionTurnKind.TargetFacing,
            TargetBearingRad = MathF.Atan2(delta.X, delta.Y),
            AngularHalfWidthRad = 0f,
            StartSec = windowStartSec,
            EndSec = completionSec,
            DirectionKnown = true,
            IsGroundTarget = false
        };

        var result = facingGate.Evaluate(in preview);
        return result.Verdict is FacingGateVerdict.Forbidden or FacingGateVerdict.NoSafeArc;
    }

    private static bool TryFindPartyMemberPosition(in CombatFrame frame, ulong objectId, out Vector3 position)
    {
        foreach (ref readonly var member in frame.Party.Span)
        {
            if (member.ObjectId == objectId && member.PositionYalms is { } pos)
            {
                position = pos;
                return true;
            }
        }
        position = default;
        return false;
    }

    /// <summary>判断目标面向动作是否应被方向门控阻断（候选预检与正式提交门共用）。</summary>
    internal static bool BlocksTargetFacing(
        in CombatFrame frame,
        in ExecutionHostState hostState,
        ActionTarget declaredTarget,
        ResolvedActionTarget? resolvedTarget,
        long? castTimeMs,
        ActionKind actionKind = ActionKind.Gcd)
    {
        var effectiveStartDelayMs = actionKind == ActionKind.Gcd && hostState.StartDelayMs > 0L
            ? hostState.StartDelayMs
            : 0L;

        // 热路径快路径：无同源快照且无外部背对时只回退旧禁向与排队提前窗（与下方完整判定同义，省去重复分支/读取）。
        if (hostState.FacingGate is null && !hostState.ExternalSuppressTargetFacingActions)
            return IsFallbackSuppressed(in hostState, effectiveStartDelayMs, castTimeMs)
                && WouldFaceTarget(in frame, declaredTarget, resolvedTarget);

        if (!WouldFaceTarget(in frame, declaredTarget, resolvedTarget))
            return false;

        // 手动锁向/外部背对（FaceAwayController 等）始终阻断，不因机制快照安全而解除。
        if (hostState.ExternalSuppressTargetFacingActions)
            return true;

        var snapshot = hostState.FacingGate;
        if (snapshot is null || !snapshot.IsAvailable || snapshot.HasUnresolvedInput)
            return IsFallbackSuppressed(in hostState, effectiveStartDelayMs, castTimeMs);
        // 快照未携带任何禁向/必保持约束却仍被旧禁向拦截：属于未解释的约束，回退旧保守门控。
        if (!snapshot.HasAnyConstraint)
            return IsFallbackSuppressed(in hostState, effectiveStartDelayMs, castTimeMs);

        var preview = BuildPreview(in frame, declaredTarget, resolvedTarget, castTimeMs, effectiveStartDelayMs);
        var result = snapshot.Evaluate(in preview);
        return result.Verdict switch
        {
            FacingGateVerdict.Safe => false,
            FacingGateVerdict.Forbidden or FacingGateVerdict.NoSafeArc => true,
            // 无法证明安全（关联/几何未知）：回退旧保守禁向，不新增放行。
            _ => IsFallbackSuppressed(in hostState, effectiveStartDelayMs, castTimeMs)
        };
    }

    private static bool IsFallbackSuppressed(in ExecutionHostState hostState, long effectiveStartDelayMs, long? castTimeMs)
    {
        if (hostState.SuppressTargetFacingActions)
            return true;
        if (hostState.ForbiddenDirectionsNextInMs is not { } nextDirMs)
            return false;
        var castMs = castTimeMs is > 0L ? castTimeMs.Value : 0L;
        if (effectiveStartDelayMs <= 0L && castMs <= 0L)
            return false;
        // 排队 GCD/读条将在 nowMs + effectiveStartDelayMs (+ castMs) 真正触发自动转向，须提前与凝视锁向窗对齐。
        var thresholdMs = (long)MathF.Ceiling(GazeCastMarginSeconds * 1000f) + effectiveStartDelayMs + castMs;
        return nextDirMs <= thresholdMs;
    }

    /// <summary>动作是否可能强制转向非自身目标（自身/玩家自身动作不受禁向弧约束）。</summary>
    internal static bool WouldFaceTarget(in CombatFrame frame, ActionTarget declaredTarget, ResolvedActionTarget? resolvedTarget)
    {
        if (resolvedTarget is { } target)
        {
            return target.Kind == ResolvedActionTargetKind.Location
                || (target.Kind == ResolvedActionTargetKind.ObjectId && target.ObjectId != frame.Player.ObjectId);
        }
        if (declaredTarget.Kind == ActionTargetKind.Self)
            return false;
        return !(declaredTarget.Kind == ActionTargetKind.ObjectId && declaredTarget.Value == frame.Player.ObjectId);
    }

    private static FacingActionPreview BuildPreview(
        in CombatFrame frame,
        ActionTarget declaredTarget,
        ResolvedActionTarget? resolvedTarget,
        long? castTimeMs,
        long startDelayMs)
    {
        var nowMs = frame.Header.SampledAtMs;
        var nowSec = (float)(nowMs * 0.001d);
        if (castTimeMs is not { } knownCastMs)
        {
            // 读条时长未知：无法证明从起手到判定之间的朝向范围。
            return new FacingActionPreview { TurnKind = FacingActionTurnKind.TargetFacing, DirectionKnown = false };
        }
        var castMs = knownCastMs > 0L ? knownCastMs : 0L;
        var castSec = castMs * 0.001d;
        // 排队 GCD 会在 nowMs + startDelayMs 后真正执行并触发自动面向目标，预览窗须完整覆盖到执行结束。
        var endSec = (float)((nowMs + startDelayMs + castMs) * 0.001d);

        var hasTargetPosition = false;
        var targetPos = Vector3.Zero;
        var targetIsEntity = false;
        var targetMoving = false;
        if (resolvedTarget is { } resolved)
        {
            if (resolved.Kind == ResolvedActionTargetKind.Location)
            {
                targetPos = resolved.Location;
                hasTargetPosition = true;
            }
            else if (resolved.ObjectId != 0UL && resolved.ObjectId != frame.Player.ObjectId
                && FrameQuery.TryFindEntity(in frame, resolved.ObjectId, out var entity)
                && entity.PositionYalms is { } entityPos)
            {
                targetPos = entityPos;
                hasTargetPosition = true;
                targetIsEntity = true;
                targetMoving = entity.IsMoving == true;
            }
        }
        else if (declaredTarget.Kind == ActionTargetKind.Location)
        {
            targetPos = declaredTarget.Location;
            hasTargetPosition = true;
        }
        else if (declaredTarget.Kind == ActionTargetKind.ObjectId
            && declaredTarget.Value != 0UL
            && declaredTarget.Value != frame.Player.ObjectId
            && FrameQuery.TryFindEntity(in frame, declaredTarget.Value, out var declaredEntity)
            && declaredEntity.PositionYalms is { } declaredPos)
        {
            targetPos = declaredPos;
            hasTargetPosition = true;
            targetIsEntity = true;
            targetMoving = declaredEntity.IsMoving == true;
        }

        var playerPos = Vector3.Zero;
        var hasPlayerPosition = false;
        if (frame.Player.PositionYalms is { } playerPosition)
        {
            playerPos = playerPosition;
            hasPlayerPosition = true;
        }
        var directionKnown = hasTargetPosition
            && hasPlayerPosition
            && float.IsFinite(playerPos.X) && float.IsFinite(playerPos.Z)
            && float.IsFinite(targetPos.X) && float.IsFinite(targetPos.Z);

        var bearing = 0f;
        var halfWidth = 0f;
        if (directionKnown)
        {
            var playerXZ = new Vector2(playerPos.X, playerPos.Z);
            var targetXZ = new Vector2(targetPos.X, targetPos.Z);
            var delta = targetXZ - playerXZ;
            var dist = delta.Length();
            if (dist <= 1e-4f)
            {
                // 与目标重合时无法确定自动面向方向，不新增放行。
                directionKnown = false;
            }
            else
            {
                bearing = MathF.Atan2(delta.X, delta.Y);
                if (targetIsEntity)
                {
                    if (castSec > CastUncertaintyThresholdMs * 0.001d)
                    {
                        // 目标可能横移：按保守横向位移换算角度不确定范围，要求整段可能朝向都合法。
                        if (targetMoving)
                            directionKnown = false;
                        else
                            halfWidth = MathF.Atan2(CastTargetUncertaintyYalms, MathF.Max(dist, 0.25f));
                    }
                    else
                    {
                        // 瞬发目标面向动作保留小幅保守角度裕度，避免脚本提交的 45°/135° 等边界弧在抖动下擦边放行。
                        halfWidth = InstantEntityAngularMarginRad;
                    }
                }
                else if (castSec > CastUncertaintyThresholdMs * 0.001d && frame.Player.IsMoving == true)
                {
                    // 起手到判定之间玩家可能移动，方位范围不可证明。
                    directionKnown = false;
                }
            }
        }

        return new FacingActionPreview
        {
            TurnKind = FacingActionTurnKind.TargetFacing,
            TargetBearingRad = bearing,
            AngularHalfWidthRad = halfWidth,
            StartSec = nowSec,
            EndSec = endSec,
            DirectionKnown = directionKnown,
            IsGroundTarget = resolvedTarget is { Kind: ResolvedActionTargetKind.Location }
        };
    }
}
