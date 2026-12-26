using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Jobs;

namespace AEAssist4.ACR.Common;

/// <summary>面向候选目标的零分配决策复核委托；支持 <c>ref struct</c> 状态传参。</summary>
public delegate ResolverResult CandidateTargetEvaluator<TState>(
    ICombatFrame frame,
    in EntitySnapshot candidate,
    in TState state,
    out string? matchedRuleId)
    where TState : allows ref struct;

/// <summary>各职业 AoE 目标评估共用的零分配几何命中统计、动作规格查表与评分辅助。</summary>
public static class AoeTargetingHelper
{
    /// <summary>校验当前帧与上下文是否允许开展多目标 AoE 评估（未禁用 AoE、已进战、非倒计时且至少 2 名敌人）。</summary>
    public static bool CanEvaluateAoe(ICombatFrame frame, in AoeTargetingContext targets) =>
        !frame.AoeDisabled
        && frame.Encounter.InCombat == true
        && targets.Enemies.Length >= 2
        && TargetSelection.PhaseOf(frame) != TargetSelectionPhase.Countdown;

    /// <summary>从职业等级动作表中按实际动作 ID 查找带有效威力（或目标侧 AoE DoT）与 AoE 半径的动作规格。</summary>
    public static bool TryFindAreaAction(
        IReadOnlyList<SimulatedActionSpec> actions,
        uint id,
        out SimulatedActionSpec match,
        bool requireHostileOrigin = false)
    {
        for (var index = 0; index < actions.Count; index++)
        {
            var action = actions[index];
            if (action.ActionId == id
                && (action.Potency > 0 || TryGetAoeDot(in action, out _))
                && action.AoeRadiusYalms > 0
                && (!requireHostileOrigin || !action.AoeFromSelf))
            {
                match = action;
                return true;
            }
        }

        match = default;
        return false;
    }

    private static bool TryGetAoeDot(in SimulatedActionSpec action, out SimulatedAppliedStatus dot)
    {
        if (action.AoeAppliesTargetStatuses && action.AppliedStatuses is { Count: > 0 } statuses)
        {
            for (var i = 0; i < statuses.Count; i++)
            {
                var status = statuses[i];
                if (status.Side == SimulatedStatusSide.Target
                    && status.Potency > 0
                    && status.DurationMs > 0
                    && status.TickIntervalMs > 0)
                {
                    dot = status;
                    return true;
                }
            }
        }

        dot = default;
        return false;
    }

    private static AoeTargetDamage BuildDamage(in SimulatedActionSpec action) =>
        TryGetAoeDot(in action, out var dot)
            ? new AoeTargetDamage(
                action.Potency,
                action.Potency * action.AoeSecondaryPotencyMultiplier,
                dot.StatusId,
                dot.DurationMs,
                dot.TickIntervalMs,
                dot.Potency)
            : new AoeTargetDamage(
                action.Potency,
                action.Potency * action.AoeSecondaryPotencyMultiplier);

    /// <summary>计算从 <paramref name="origin"/> 朝向 <paramref name="targetPosition"/> 的游戏约定弧度角，重合时回退 <paramref name="fallbackFacing"/>。</summary>
    public static float FacingTowards(Vector3 origin, Vector3 targetPosition, float? fallbackFacing)
    {
        var direction = targetPosition - origin;
        return direction.X != 0 || direction.Z != 0
            ? MathF.Atan2(direction.X, direction.Z)
            : fallbackFacing ?? float.NaN;
    }

    /// <summary>统计圆域内命中的敌人数量。</summary>
    public static int CountCircleHits(
        Vector3 center,
        float radius,
        ReadOnlySpan<EntitySnapshot> enemies,
        bool requireCanBeHitByAoe = false)
    {
        var circle = new AoeCircle(center, radius);
        var hits = 0;
        foreach (ref readonly var enemy in enemies)
        {
            if ((!requireCanBeHitByAoe || TargetQuery.CanBeHitByAoe(enemy)) && circle.Contains(enemy))
                hits++;
        }

        return hits;
    }

    /// <summary>统计从玩家位置沿指定朝向延伸的矩形范围内命中的敌人数量。</summary>
    public static int CountRectHits(
        Vector3 origin,
        float facing,
        float length,
        float halfWidth,
        ReadOnlySpan<EntitySnapshot> enemies,
        bool requireCanBeHitByAoe = false)
    {
        if (float.IsNaN(facing))
            return 0;

        var rect = new AoeRect(origin, facing, length, halfWidth);
        var hits = 0;
        foreach (ref readonly var enemy in enemies)
        {
            if ((!requireCanBeHitByAoe || TargetQuery.CanBeHitByAoe(enemy)) && rect.Contains(enemy))
                hits++;
        }

        return hits;
    }

    /// <summary>统计从玩家位置沿指定朝向张开的扇形范围内命中的敌人数量。</summary>
    public static int CountConeHits(
        Vector3 origin,
        float facing,
        float radius,
        float halfAngleRadians,
        ReadOnlySpan<EntitySnapshot> enemies,
        bool requireCanBeHitByAoe = false)
    {
        if (float.IsNaN(facing))
            return 0;

        var cone = new AoeCone(origin, facing, radius, halfAngleRadians);
        var hits = 0;
        foreach (ref readonly var enemy in enemies)
        {
            if ((!requireCanBeHitByAoe || TargetQuery.CanBeHitByAoe(enemy)) && cone.Contains(enemy))
                hits++;
        }

        return hits;
    }

    /// <summary>按以候选目标为圆心的圆形 AoE 规格对当前候选目标进行威力评分。</summary>
    public static AoeTargetingDecision ScoreCircleSpec(
        ICombatFrame frame,
        in AoeTargetingContext targets,
        in AoeTargetCandidate candidate,
        Vector3 position,
        ActionCatalogKey key,
        in SimulatedActionSpec action)
    {
        var damage = BuildDamage(in action);
        return AoeTargetingQuery.Score(
            frame,
            targets,
            candidate,
            key,
            new AoeCircle(position, action.AoeRadiusYalms),
            damage);
    }

    /// <summary>按动作规格自动匹配矩形、扇形或圆形几何形状对当前候选目标进行威力评分。</summary>
    public static AoeTargetingDecision ScoreAreaSpec(
        ICombatFrame frame,
        in AoeTargetingContext targets,
        in AoeTargetCandidate candidate,
        Vector3 position,
        ActionCatalogKey key,
        in SimulatedActionSpec action,
        bool respectAoeFromSelf = false)
    {
        var damage = BuildDamage(in action);
        if (action.AoeLineHalfWidthYalms <= 0 && action.AoeConeHalfAngleRadians <= 0)
        {
            var center = respectAoeFromSelf && action.AoeFromSelf
                ? (frame.Player.PositionYalms ?? position)
                : position;
            return AoeTargetingQuery.Score(
                frame,
                targets,
                candidate,
                key,
                new AoeCircle(center, action.AoeRadiusYalms),
                damage);
        }

        if (frame.Player.PositionYalms is not { } origin)
            return default;

        var facing = FacingTowards(origin, position, frame.Player.FacingRadians);
        if (action.AoeConeHalfAngleRadians > 0)
        {
            return AoeTargetingQuery.Score(
                frame,
                targets,
                candidate,
                key,
                new AoeCone(origin, facing, action.AoeRadiusYalms, action.AoeConeHalfAngleRadians),
                damage);
        }

        return AoeTargetingQuery.Score(
            frame,
            targets,
            candidate,
            key,
            new AoeRect(origin, facing, action.AoeRadiusYalms, action.AoeLineHalfWidthYalms),
            damage);
    }

    /// <summary>校验候选目标是否已通过通用准入且处于指定技能与最大射程的可达范围内。</summary>
    public static bool CanAim(
        ICombatFrame frame,
        in EntitySnapshot candidate,
        ActionCatalogKey key,
        float maxRange) =>
        !candidate.IsInvincible && TargetSelection.Admit(frame, candidate.ObjectId) == TargetAdmission.Admitted
        && TargetQuery.CanReach(frame, key, in candidate, maxRange);

    /// <summary>
    /// 消费宿主提供的 <see cref="ICombatFrame.AoeTargeting"/> 选敌建议：校验 AoE 开关、阶段、敌对兼容性、
    /// 候选实体与可达性后，调用 <paramref name="evaluate"/> 复核；仅当产出同一动作的 <see cref="ResolverOutcome.Execute"/>
    /// 决策时将目标锁定至建议实体并透传 <paramref name="matchedRuleId"/>。
    /// </summary>
    public static bool TryResolveAdvice<TState>(
        ICombatFrame frame,
        float maxRange,
        in TState state,
        CandidateTargetEvaluator<TState> evaluate,
        out ResolverResult result,
        out string? matchedRuleId,
        Func<ICombatFrame, EntitySnapshot, ActionCatalogKey, bool>? customCanAim = null)
        where TState : allows ref struct
    {
        ArgumentNullException.ThrowIfNull(frame);
        ArgumentNullException.ThrowIfNull(evaluate);

        result = ResolverResult.NoDecision;
        matchedRuleId = null;

        var advice = frame.AoeTargeting;
        if (frame.AoeDisabled
            || !advice.IsValid
            || TargetSelection.PhaseOf(frame) == TargetSelectionPhase.Countdown
            || FrameQuery.Action(frame, advice.ActionKey) is not { } actionState
            || actionState.TargetCompatibility is not (ActionTargetCompatibility.Hostile or ActionTargetCompatibility.Any or ActionTargetCompatibility.Ground)
            || !TargetSelection.TryFindEntity(frame, advice.ObjectId, out var candidate)
            || candidate.IsInvincible)
        {
            return false;
        }

        var canAim = customCanAim is not null
            ? customCanAim(frame, candidate, advice.ActionKey)
            : CanAim(frame, in candidate, advice.ActionKey, maxRange);
        if (!canAim)
            return false;

        var decision = evaluate(frame, in candidate, in state, out var ruleId);
        if (decision.Outcome != ResolverOutcome.Execute || decision.Intent.ActionKey != advice.ActionKey)
            return false;

        if (actionState.TargetCompatibility == ActionTargetCompatibility.Ground)
        {
            if (decision.Intent.Target.Kind != ActionTargetKind.Location)
                return false;
            result = decision;
            matchedRuleId = ruleId;
            return true;
        }

        if (actionState.TargetCompatibility == ActionTargetCompatibility.Any
            && decision.Intent.Target.Kind != ActionTargetKind.ObjectId)
        {
            return false;
        }

        result = ResolverResult.Execute(decision.Intent with { Target = ActionTarget.ForObjectId(advice.ObjectId) });
        matchedRuleId = ruleId;
        return true;
    }
}
