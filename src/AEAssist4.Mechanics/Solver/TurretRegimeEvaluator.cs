using AEAssist4.CombatRoutine.Contracts;

namespace AEAssist4.Mechanics;

/// <summary>炮台/读条移动模式评估输入快照（纯值类型，零堆分配）。</summary>
public readonly record struct TurretRegimeInput
{
    public bool TurretModeEnabled { get; init; }
    public TimelineTurretHoldMode HoldPolicyMode { get; init; }
    public bool PlanNeedsMove { get; init; }
    public SolveTier Tier { get; init; }
    public float EffectiveDeadlineSec { get; init; }
    public float NowSec { get; init; }
    public float BudgetSec { get; init; }
    public float SlackSec { get; init; }
    public float SlackWithSprint { get; init; }
    public bool WantSprint { get; init; }
    public float MinSdf { get; init; }
    public bool OutsideLearnedDeathwall { get; init; }
    public bool IsInsideContinuousAvoidance { get; init; }
    public bool IsCasting { get; init; }
    public bool SlidecastWindowActive { get; init; }
    public float CastWaitSec { get; init; }
    public float SlideWindowSec { get; init; }
    public bool CombatValueActive { get; init; }
    public bool CombatValueIsCasting { get; init; }
    public float? NextCastDurationSec { get; init; }
    public bool NextCastSlidecastEligible { get; init; }

    private readonly float _preferStaySoftSlackBonusSec;
    private readonly bool _hasPreferStaySoftSlackBonusSec;

    /// <summary>PreferStay 软策略给予的站桩宽裕加成（秒，未显式设置时回退默认值 0.25s）。</summary>
    public float PreferStaySoftSlackBonusSec
    {
        get => _hasPreferStaySoftSlackBonusSec
            ? _preferStaySoftSlackBonusSec
            : TurretTuning.Default.PreferStaySoftSlackBonusSec;
        init
        {
            _preferStaySoftSlackBonusSec = value;
            _hasPreferStaySoftSlackBonusSec = true;
        }
    }
}

/// <summary>炮台/读条移动模式评估输出决策。</summary>
public readonly record struct TurretRegimeDecision
{
    public bool NeedsMove { get; init; }
    public bool MovePermittedNow { get; init; }
    public bool MustInterruptCast { get; init; }
    public float TimeUntilMandatoryMoveSec { get; init; }
    public CasterMovementRegime Regime { get; init; }
    public byte SlidecastStepsPlanned { get; init; }
    public GuideUrgencyTier UrgencyTier { get; init; }
    public float Urgency01 { get; init; }
    public bool IsContinuousEscapeMove { get; init; }
    public bool HasUrgentDiscreteDeadline { get; init; }
}

/// <summary>
/// 读条职业炮台模式状态与紧迫度纯函数评估器（自 <see cref="HybridAvoidanceSolver"/> BuildResult 抽离，零堆分配）。
/// </summary>
public static class TurretRegimeEvaluator
{
    /// <summary>判定当前输入是否存在并发紧迫离散死线（不可被常驻顺劈 PlannedInstant 降级覆写）。</summary>
    public static bool ComputeHasUrgentDiscreteDeadline(in TurretRegimeInput input) =>
        float.IsFinite(input.EffectiveDeadlineSec)
        && (input.SlackSec < 0f
            || input.WantSprint
            || (input.IsCasting && !input.SlidecastWindowActive && input.CastWaitSec > input.SlackSec)
            || input.OutsideLearnedDeathwall);

    /// <summary>判定当前移动是否属于无并发紧迫离散死线的常驻规避（IsContinuousAvoidance）撤离。</summary>
    public static bool ComputeIsContinuousEscapeMove(in TurretRegimeInput input, bool hasUrgentDiscreteDeadline) =>
        !hasUrgentDiscreteDeadline
        && input.PlanNeedsMove
        && input.Tier is SolveTier.L0Analytic or SolveTier.L2AnalyticRefined
        && input.IsInsideContinuousAvoidance;

    /// <summary>
    /// 判定是否需要按需尝试规划滑步棘轮（避免快路径分支无意义调用棘轮搜索），并输出软宽裕时间 <paramref name="holdSlackSec"/>。
    /// </summary>
    public static bool ShouldConsiderSlidecastRatchet(in TurretRegimeInput input, out float holdSlackSec)
    {
        var hasUrgent = ComputeHasUrgentDiscreteDeadline(in input);
        var isContinuousEscape = ComputeIsContinuousEscapeMove(in input, hasUrgent);
        if (isContinuousEscape
            || !input.TurretModeEnabled
            || !input.PlanNeedsMove
            || input.SlackSec < 0f
            || input.Tier == SolveTier.Unavoidable
            || input.HoldPolicyMode == TimelineTurretHoldMode.ImmediateMove)
        {
            holdSlackSec = float.NegativeInfinity;
            return false;
        }

        var sCur = input.SlackSec - input.CastWaitSec;
        holdSlackSec = input.HoldPolicyMode == TimelineTurretHoldMode.PreferStay && input.SlackSec > 0f
            ? sCur + input.PreferStaySoftSlackBonusSec
            : sCur;
        return holdSlackSec >= 0f;
    }

    /// <summary>有限死线的 R2 延迟判据：仅可信下一发读条（且声明可滑步时才计滑步信用）能放进纯驻留预算才允许等待。</summary>
    public static bool CanDelayMoveForKnownNextCast(
        bool isCasting,
        float? nextCastDurationSec,
        bool nextCastSlidecastEligible,
        bool planNeedsMove,
        float slackSec,
        float slideWin)
    {
        if (!planNeedsMove || isCasting)
            return false;
        if (!float.IsFinite(slackSec) || slackSec < 0f)
            return false;
        if (nextCastDurationSec is not { } nextCastSec || !(nextCastSec > 0f))
            return false;
        var credit = nextCastSlidecastEligible ? MathF.Max(0f, slideWin) : 0f;
        var requiredStill = MathF.Max(0f, nextCastSec - credit);
        return requiredStill <= slackSec;
    }

    /// <summary>
    /// 评估移动许可、读条打断、炮台模式与紧迫度等级。
    /// </summary>
    public static TurretRegimeDecision Evaluate(in TurretRegimeInput input, bool ratchetPlanned = false, byte ratchetSteps = 0)
    {
        var hasUrgentDiscreteDeadline = ComputeHasUrgentDiscreteDeadline(in input);
        var isContinuousEscapeMove = ComputeIsContinuousEscapeMove(in input, hasUrgentDiscreteDeadline);
        var sCur = input.SlackSec - input.CastWaitSec;

        bool needsMove;
        bool movePermittedNow;
        bool mustInterrupt;
        float timeUntilMove;
        CasterMovementRegime regime;
        byte slideSteps = 0;

        if (isContinuousEscapeMove)
        {
            // 常驻无快照规避危险（如非读条常驻顺劈）无离散 PONR 死线：L0/L2 已给出单调脱出路径时立即按普通 PlannedInstant 撤离并禁起新读条，
            // 不进 TurretHold / 滑步棘轮等待 / EmergencyBreak，也不触发 survival 疾跑。
            regime = CasterMovementRegime.PlannedInstant;
            movePermittedNow = true;
            needsMove = true;
            mustInterrupt = false;
            timeUntilMove = 0f;
        }
        else if (!input.TurretModeEnabled)
        {
            // 仅当剩余读条超出宽裕时间时打断（修复 L2 无条件断条 RC-1），且不可因 tier == Unavoidable 豁免正在读条的近战（如武士居合）断条求生。
            mustInterrupt = input.IsCasting
                && !input.SlidecastWindowActive
                && input.PlanNeedsMove
                && float.IsFinite(input.SlackSec)
                && input.CastWaitSec > input.SlackSec;
            var holdingNonEmergencyCast = input.CombatValueActive
                && input.CombatValueIsCasting
                && input.IsCasting
                && !input.SlidecastWindowActive
                && input.PlanNeedsMove
                && input.Tier != SolveTier.Unavoidable
                && !mustInterrupt
                && input.SlackSec >= input.CastWaitSec;
            var emergencyDeadlineBreached = input.PlanNeedsMove
                && float.IsFinite(input.SlackSec)
                && input.SlackSec < 0f;
            needsMove = input.PlanNeedsMove && !holdingNonEmergencyCast;
            movePermittedNow = needsMove;
            timeUntilMove = holdingNonEmergencyCast
                ? (float.IsFinite(input.SlackSec) ? MathF.Max(0f, input.SlackSec + input.SlideWindowSec) : float.PositiveInfinity)
                : (!input.PlanNeedsMove || !float.IsFinite(input.EffectiveDeadlineSec)
                    ? float.PositiveInfinity
                    : (input.Tier == SolveTier.Unavoidable ? 0f : MathF.Max(0f, input.EffectiveDeadlineSec - input.NowSec - input.BudgetSec)));
            regime = holdingNonEmergencyCast || !input.PlanNeedsMove
                ? CasterMovementRegime.TurretHold
                : (input.Tier == SolveTier.Unavoidable || mustInterrupt || emergencyDeadlineBreached)
                    ? CasterMovementRegime.EmergencyBreak
                    : CasterMovementRegime.PlannedInstant;
        }
        else if (!input.PlanNeedsMove)
        {
            regime = CasterMovementRegime.TurretHold;
            movePermittedNow = false;
            needsMove = false;
            mustInterrupt = false;
            timeUntilMove = float.PositiveInfinity;
        }
        else if (input.SlackSec < 0f || input.Tier == SolveTier.Unavoidable)
        {
            // R3 EmergencyBreak：死线已不足或已无完全安全解，任何 HoldPolicyMode 都绝不能覆盖逃生。
            regime = CasterMovementRegime.EmergencyBreak;
            movePermittedNow = true;
            needsMove = true;
            mustInterrupt = input.IsCasting
                && !input.SlidecastWindowActive
                && (!float.IsFinite(input.SlackSec) || input.SlackSec < 0f || input.CastWaitSec > input.SlackSec);
            timeUntilMove = 0f;
        }
        else if (input.HoldPolicyMode == TimelineTurretHoldMode.ImmediateMove)
        {
            // ImmediateMove：跳过站桩与滑步棘轮滞后，立即切入 PlannedInstant（仍不打断非紧急读条）。
            regime = CasterMovementRegime.PlannedInstant;
            movePermittedNow = !input.IsCasting || input.SlidecastWindowActive;
            needsMove = movePermittedNow;
            mustInterrupt = false;
            timeUntilMove = 0f;
        }
        else
        {
            var holdSlack = input.HoldPolicyMode == TimelineTurretHoldMode.PreferStay && input.SlackSec > 0f
                ? sCur + input.PreferStaySoftSlackBonusSec
                : sCur;

            if (holdSlack >= 0f && ratchetPlanned)
            {
                // R1 SlidecastRatchet：1..MaxRatchetSteps 步滑步棘轮可达；读条未进滑步窗时先锁移动、仅预报计划。
                regime = CasterMovementRegime.SlidecastRatchet;
                movePermittedNow = !input.IsCasting || input.SlidecastWindowActive;
                needsMove = movePermittedNow;
                mustInterrupt = false;
                slideSteps = ratchetSteps;
                timeUntilMove = float.IsFinite(input.SlackSec) ? MathF.Max(0f, input.SlackSec + input.SlideWindowSec) : float.PositiveInfinity;
            }
            else if (holdSlack >= 0f && input.IsCasting && !input.SlidecastWindowActive && input.SlackSec > 0f)
            {
                // R0 TurretHold：正在读条且非滑步窗，剩余宽裕足够等待当前读条完成（且非 1-2 步滑步棘轮解）。
                regime = CasterMovementRegime.TurretHold;
                movePermittedNow = false;
                needsMove = false;
                mustInterrupt = false;
                timeUntilMove = float.IsFinite(input.SlackSec) ? MathF.Max(0f, input.SlackSec + input.SlideWindowSec) : float.PositiveInfinity;
            }
            else if (input.IsCasting && !input.SlidecastWindowActive && input.CastWaitSec > input.SlackSec)
            {
                // R3 EmergencyBreak：当前读条无法在死线前完成，立刻打断逃生。
                regime = CasterMovementRegime.EmergencyBreak;
                movePermittedNow = true;
                needsMove = true;
                mustInterrupt = true;
                timeUntilMove = 0f;
            }
            else if (CanDelayMoveForKnownNextCast(
                input.IsCasting,
                input.NextCastDurationSec,
                input.NextCastSlidecastEligible,
                input.PlanNeedsMove,
                input.SlackSec,
                input.SlideWindowSec))
            {
                // 有限死线的 R2：已知下一发可信读条（可滑步动作才计信用）能放进纯驻留预算时改为延迟移动，
                // 先完成读条再走；旧字段 TimeUntilMandatoryMoveSec 只发布纯驻留（不含滑步信用）。
                regime = CasterMovementRegime.TurretHold;
                movePermittedNow = false;
                needsMove = false;
                mustInterrupt = false;
                timeUntilMove = float.IsFinite(input.EffectiveDeadlineSec)
                    ? MathF.Max(0f, input.SlackSec)
                    : float.PositiveInfinity;
            }
            else
            {
                // R2 PlannedInstant：宽裕非负但不适合滑步棘轮，规划瞬发 GCD/位移。
                // 无截止死线的软走位（如安全回魔纹）保持 TimeUntilMandatoryMoveSec = +Infinity。
                regime = CasterMovementRegime.PlannedInstant;
                movePermittedNow = !input.IsCasting || input.SlidecastWindowActive;
                needsMove = movePermittedNow;
                mustInterrupt = false;
                timeUntilMove = float.IsFinite(input.EffectiveDeadlineSec) ? 0f : float.PositiveInfinity;
            }
        }

        GuideUrgencyTier urgencyTier;
        float urgency01;
        var sprintRescues = float.IsFinite(input.SlackWithSprint) && input.SlackWithSprint >= 0f && input.MinSdf >= 0f;
        if (!input.PlanNeedsMove)
        {
            urgencyTier = GuideUrgencyTier.None;
            urgency01 = 0f;
        }
        else if (isContinuousEscapeMove && (!float.IsFinite(input.EffectiveDeadlineSec) || input.SlackSec > 1.5f))
        {
            urgencyTier = GuideUrgencyTier.Comfortable;
            urgency01 = 0.5f;
        }
        else if (!needsMove)
        {
            urgencyTier = GuideUrgencyTier.PreviewHold;
            urgency01 = float.IsFinite(input.SlackSec) ? Math.Clamp(1f - (input.SlackSec / 2.0f), 0f, 1f) : 0f;
        }
        else if (input.SlackSec < 0f && input.WantSprint && sprintRescues)
        {
            urgencyTier = GuideUrgencyTier.SprintRequired;
            urgency01 = 1f;
        }
        else if (input.Tier == SolveTier.Unavoidable || (float.IsFinite(input.SlackWithSprint) && input.SlackWithSprint < 0f))
        {
            urgencyTier = GuideUrgencyTier.Unavoidable;
            urgency01 = 1f;
        }
        else if (input.SlackSec <= 0.35f)
        {
            urgencyTier = GuideUrgencyTier.Critical;
            urgency01 = Math.Clamp(1f - (input.SlackSec / 2.0f), 0f, 1f);
        }
        else if (input.SlackSec <= 1.5f)
        {
            urgencyTier = GuideUrgencyTier.Tightening;
            urgency01 = Math.Clamp(1f - (input.SlackSec / 2.0f), 0f, 1f);
        }
        else
        {
            urgencyTier = GuideUrgencyTier.Comfortable;
            urgency01 = float.IsFinite(input.SlackSec) ? Math.Clamp(1f - (input.SlackSec / 2.0f), 0f, 1f) : 0f;
        }

        return new TurretRegimeDecision
        {
            NeedsMove = needsMove,
            MovePermittedNow = movePermittedNow,
            MustInterruptCast = mustInterrupt,
            TimeUntilMandatoryMoveSec = timeUntilMove,
            Regime = regime,
            SlidecastStepsPlanned = slideSteps,
            UrgencyTier = urgencyTier,
            Urgency01 = urgency01,
            IsContinuousEscapeMove = isContinuousEscapeMove,
            HasUrgentDiscreteDeadline = hasUrgentDiscreteDeadline
        };
    }
}
