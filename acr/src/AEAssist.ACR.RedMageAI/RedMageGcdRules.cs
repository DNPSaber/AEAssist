using AEAssist4.ACR.Common;
using AEAssist4.CombatRoutine.Contracts;
using static AEAssist4.Jobs.RedMage.RedMageActions;
using static AEAssist4.Jobs.RedMage.RedMageJobFacts;

namespace AEAssist.ACR.RedMageAI;

/// <summary>赤魔法师 GCD 分层优先级规则表（自顶向下静态求值，热路径零堆分配）。</summary>
internal static class RedMageGcdRules
{
    private const string VercureRuleId = "rdm.gcd.vercure";
    private const string VerraiseRuleId = "rdm.gcd.verraise";

    internal static bool IsSupportRule(string rule) =>
        rule is VercureRuleId or VerraiseRuleId;


    private static readonly PriorityPhase<RedMageContext> PrecombatPhase =
        PriorityPhase<RedMageContext>.Rule("rdm.gcd.precombat", Precombat, CanEvaluatePrecombat);

    private static readonly PriorityRule<RedMageContext>[] FinisherAndMeleeComboRules =
    [
        new("rdm.gcd.finisher", Finisher),
        new("rdm.gcd.melee-combo", MeleeCombo),
    ];

    private static readonly PriorityRule<RedMageContext>[] UrgentProcRules =
    [
        new("rdm.gcd.countdown-grand-impact", CountdownGrandImpact),
        new("rdm.gcd.urgent-grand-impact", UrgentGrandImpact),
    ];

    private static readonly PriorityRule<RedMageContext>[] DualcastAndMeleeEntryRules =
    [
        new("rdm.gcd.dualcast", Dualcast),
        new("rdm.gcd.melee-entry", MeleeEntry),
        new("rdm.gcd.grand-impact", GrandImpactRule),
    ];

    private static readonly PriorityRule<RedMageContext>[] OpenerHardcastRules =
    [
        new("rdm.gcd.aoe-starter", AoeStarter),
        new("rdm.gcd.proc-starter", ProcStarter),
        new("rdm.gcd.jolt-starter", JoltStarter),
        new("rdm.gcd.riposte-fallback", RiposteFallback),
    ];

    private static readonly PriorityRule<RedMageContext>[] MovementFallbackRules =
    [
        new("rdm.gcd.enchanted-reprise", EnchantedRepriseRule),
    ];

    private static readonly PriorityPhase<RedMageContext>[] Phases =
    [
        PriorityPhase<RedMageContext>.Rule(VercureRuleId, VercureRule, CanEvaluateVercure),
        PriorityPhase<RedMageContext>.Rule(VerraiseRuleId, VerraiseRule, CanEvaluateVerraise),
        PrecombatPhase,
        PriorityPhase<RedMageContext>.Table(CanEvaluateCombatGcd, FinisherAndMeleeComboRules),
        PriorityPhase<RedMageContext>.Table(CanEvaluateStandardGcd, UrgentProcRules),
        PriorityPhase<RedMageContext>.Table(CanEvaluateStandardGcd, DualcastAndMeleeEntryRules),
        PriorityPhase<RedMageContext>.Table(CanEvaluateHardcastGcd, OpenerHardcastRules),
        PriorityPhase<RedMageContext>.Table(CanEvaluateMovementFallback, MovementFallbackRules),
    ];

    /// <summary>按分层优先级阶段评估赤魔法师 GCD 动作，并输出命中的稳定规则标识。</summary>
    public static ResolverResult Evaluate(in RedMageContext ctx, out string? matchedRuleId)
    {
        if (ctx.EvalMode == GcdEvalMode.Execute && !ctx.Frame.ExecutionWindow.CanSubmitGcd)
        {
            matchedRuleId = null;
            return ResolverResult.NoDecision;
        }

        return PriorityChain.EvaluatePhases<RedMageContext>(Phases, in ctx, out matchedRuleId);
    }

    private static bool CanEvaluateVercure(in RedMageContext ctx) =>
        ctx.EvalMode == GcdEvalMode.Execute
        && ctx.InCombat
        && ctx.AutoHeal
        && ctx.Level >= VercureLevel
        && !ctx.InCombo;

    private static bool CanEvaluateVerraise(in RedMageContext ctx) =>
        ctx.EvalMode == GcdEvalMode.Execute
        && ctx.AutoRaise
        && ctx.Level >= VerraiseLevel
        && ctx.Frame.Encounter.IsPvp != true
        && ctx.Frame.Encounter.CountdownRemainingMs is not >= 0
        && !(ctx.RaiseSkipMeleeCombo && ctx.InCombo);

    private static bool CanEvaluatePrecombat(in RedMageContext ctx) =>
        ctx.HasAttackTarget && !ctx.HoldForDualcastPending && ctx.IsPrecombatGcd;

    private static bool CanEvaluateCombatGcd(in RedMageContext ctx) =>
        ctx.HasAttackTarget && !ctx.HoldForDualcastPending && !ctx.IsPrecombatGcd;

    // 开启超距等待时，只有 MeleeCombo 阶段保留求值；读条、瞬发、显贵冲击与魔续斩等后续 GCD 全部暂停。
    private static bool CanEvaluateStandardGcd(in RedMageContext ctx) =>
        ctx.HasAttackTarget && !ctx.HoldForDualcastPending && !ctx.IsPrecombatGcd && !ctx.HoldFinisherForMp
        && !ctx.HoldMeleeComboForRange;

    private static bool CanEvaluateHardcastGcd(in RedMageContext ctx) =>
        CanEvaluateStandardGcd(in ctx)
        && ctx.EvalMode != GcdEvalMode.ForecastLosslessInstant
        && !ctx.CannotHardcast
        && !ctx.InstantBuffPending
        && !ctx.ManaficationPending
        && !CanUseFightEndingReprise(in ctx);

    private static bool CanEvaluateMovementFallback(in RedMageContext ctx) =>
        CanEvaluateStandardGcd(in ctx)
        && ctx.EvalMode != GcdEvalMode.ForecastLosslessInstant
        && !ctx.InstantBuffPending
        && !ctx.ManaficationPending;

    private static bool CanUseFightEndingReprise(in RedMageContext ctx) =>
        ctx.AutoReprise
        && ((ctx.FightEnding && ctx.FightRemainingMs <= 2_600)
            || RedMageMicroRollout.ShouldCutHardcastForReprise(in ctx)
            || RedMageMicroRollout.ShouldSpendFightEndReprise(in ctx))
        && ctx.WhiteMana >= RepriseManaCost
        && ctx.BlackMana >= RepriseManaCost
        && ctx.CanUse(EnchantedReprise);

    // 0a. 战斗中低于血量阈值时，在非魔元/收尾连击且可站桩或持有瞬发时施放赤治疗：
    // 若已选中可达且低于阈值的友方目标则优先治疗该目标；否则（未选目标/选敌/选自身）最优先治疗自己，自身安全时再治疗最低血量队友。
    private static ResolverResult VercureRule(in RedMageContext ctx)
    {
        if (!ctx.ReadySelf(Vercure))
            return ResolverResult.NoDecision;

        if (ctx.CannotHardcast
            && FrameQuery.Action(ctx.Frame, Vercure.Key) is not { CastTimeMs: 0 }
            && ctx.DualcastRemainingMs <= 0
            && ctx.SwiftcastRemainingMs <= 0)
        {
            return ResolverResult.NoDecision;
        }

        var threshold = ctx.HealHpThreshold;
        var playerId = ctx.Frame.Player.ObjectId;
        var currentTargetId = ctx.Frame.CurrentTarget.ObjectId ?? 0UL;

        if (currentTargetId != 0 && currentTargetId != playerId)
        {
            foreach (ref readonly var member in ctx.Frame.Party.Span)
            {
                if (member.ObjectId != currentTargetId)
                    continue;

                if (FrameQuery.HpPercent(member) is { } selectedHp
                    && selectedHp < threshold
                    && PartyQuery.IsAllyReachable(ctx.Frame, member, HealRange)
                    && TargetQuery.IsReachableOrUnknown(ctx.Frame, Vercure.Key, member.ObjectId))
                {
                    return IntentBuild.Gcd(Vercure.Key, ActionTarget.ForObjectId(member.ObjectId));
                }

                break;
            }
        }

        if (ctx.Frame.Player is { IsDead: false, ObjectId: not 0 } player
            && FrameQuery.HpPercent(player) is { } selfHp
            && selfHp < threshold)
        {
            return IntentBuild.Gcd(Vercure.Key, ActionTarget.Self);
        }

        ulong targetId = 0;
        var lowest = threshold;
        foreach (ref readonly var member in ctx.Frame.Party.Span)
        {
            if (FrameQuery.HpPercent(member) is not { } hp || hp >= lowest
                || !PartyQuery.IsAllyReachable(ctx.Frame, member, HealRange)
                || !TargetQuery.IsReachableOrUnknown(ctx.Frame, Vercure.Key, member.ObjectId))
                continue;
            lowest = hp;
            targetId = member.ObjectId;
        }

        if (targetId == 0)
            return ResolverResult.NoDecision;

        return IntentBuild.Gcd(Vercure.Key, ActionTarget.ForObjectId(targetId));
    }

    // 0a-2. 自动赤复活：遵守复活开关、倒地延迟与魔三连连击保护；持有连续咏唱或即刻咏唱时立即瞬发拉人，
    // 未持瞬发且不在连击中时优先让位给空闲即刻，或读短条魔法（无敌方目标时对自己读赤治疗）触发连续咏唱。
    private static ResolverResult VerraiseRule(in RedMageContext ctx)
    {
        if (!RedMagePolicy.TryFindRaiseTarget(in ctx, out var targetId))
            return ResolverResult.NoDecision;

        if (ctx.Dualcast || ctx.Swift)
            return IntentBuild.Gcd(Verraise.Key, ActionTarget.ForObjectId(targetId));

        if (ctx.DualcastPending
            || PendingEffectQuery.IsActionOnDebounce(ctx.Frame, Swiftcast.Key, 1_500)
            || ctx.InCombo
            || ctx.CannotHardcast)
        {
            return ResolverResult.NoDecision;
        }

        // 空闲能力技窗内即刻咏唱就绪时让位给即刻拉人，避免多读一条 2 秒魔法。
        if (ctx.Level >= SwiftcastLevel
            && !ctx.Accel
            && ctx.ReadySelf(Swiftcast)
            && ctx.Frame.ExecutionWindow is { CanSubmitIdleOgcd: true, CanSubmitOgcd: false, OgcdQueueOpen: true })
        {
            return ResolverResult.NoDecision;
        }

        if (!ctx.HasAttackTarget)
        {
            if (ctx.Level >= VercureLevel
                && ctx.ReadySelf(Vercure)
                && (!ctx.Frame.Player.CurrentMp.HasValue || ctx.Mp >= RedMagePolicy.VerraiseMpCost + RedMagePolicy.VercureMpCost))
            {
                return IntentBuild.Gcd(Vercure.Key, ActionTarget.Self);
            }

            return ResolverResult.NoDecision;
        }

        if (ctx.IsPrecombatGcd)
            return ResolverResult.NoDecision;

        if (ctx.AoeSpell && RedMagePolicy.PickAoeStarter(in ctx) is { } aoeStarter)
            return Hit(aoeStarter);

        if (RedMagePolicy.PickSingleProc(in ctx) is { } procStarter)
            return Hit(procStarter);

        return RedMagePolicy.PickJolt(in ctx) is { } joltStarter
            ? Hit(joltStarter)
            : ResolverResult.NoDecision;
    }

    // 0b. 脱战且非主动攻击：按目标进战状态执行开怪前衔接 GCD。
    private static ResolverResult Precombat(in RedMageContext ctx)
    {
        var frame = ctx.Frame;
        if (!ctx.PullWindowFallback
            && (ctx.Target.InCombat != true || (TargetSelection.PhaseOf(frame) == TargetSelectionPhase.Countdown
                && !OpenerAndManualRecoveryPolicy.PullAlreadyStarted(frame))))
            return ResolverResult.NoDecision;

        var level = ctx.Level;
        var native = ctx.NativeTarget;

        if (ctx.GrandImpactLeftMs > 0 && level >= GrandImpactLevel && RedMagePolicy.Ready(frame, GrandImpact, native))
            return Hit(GrandImpact);

        if (ctx.Dualcast || ctx.Swift || ctx.Accel)
        {
            if (ctx.AoeSpell || (ctx.AoeCleave2 && ctx.Accel && !ctx.Dualcast))
            {
                if (level >= ImpactLevel && RedMagePolicy.Ready(frame, Impact, native))
                    return Hit(Impact);
                if (level >= ScatterLevel && RedMagePolicy.Ready(frame, Scatter, native))
                    return Hit(Scatter);
            }

            if (RedMagePolicy.PickDualcastSpell(in ctx) is { } instantSpell)
                return Hit(instantSpell);
        }

        if (ctx.CannotHardcast)
        {
            return ctx.Target.InCombat == true
                && ctx.AutoReprise
                && ctx.WhiteMana >= RepriseManaCost
                && ctx.BlackMana >= RepriseManaCost
                && ctx.CanUse(EnchantedReprise)
                ? Hit(EnchantedReprise)
                : ResolverResult.NoDecision;
        }

        if (ctx.AoeSpell && RedMagePolicy.PickAoeStarter(in ctx) is { } aoeStarter)
            return Hit(aoeStarter);

        if (RedMagePolicy.PickSingleProc(in ctx) is { } procSpell)
            return Hit(procSpell);

        return RedMagePolicy.PickJolt(in ctx) is { } jolt
            ? Hit(jolt)
            : ResolverResult.NoDecision;
    }

    // 1. 决断 / 焦热 / 赤核爆 / 赤神圣收尾连击优先完成（含禁用 AoE 保护与低蓝等跳保护）。
    private static ResolverResult Finisher(in RedMageContext ctx)
    {
        var level = ctx.Level;
        if (ctx.Combo == Scorch.CanonicalId && level >= ResolutionLevel)
        {
            if (ctx.CanUse(Resolution))
                return Hit(Resolution);
            if (ctx.GrandImpactLeftMs is > 0 and <= 2_500 && level >= GrandImpactLevel && ctx.CanUse(GrandImpact))
                return Hit(GrandImpact);
            if (ctx.Mp < 400)
                return ResolverResult.NoDecision;
        }

        if ((ctx.Combo == Verflare.CanonicalId || ctx.Combo == Verholy.CanonicalId) && level >= ScorchLevel)
        {
            if (ctx.CanUse(Scorch))
                return Hit(Scorch);
            if (ctx.GrandImpactLeftMs is > 0 and <= 2_500 && level >= GrandImpactLevel && ctx.CanUse(GrandImpact))
                return Hit(GrandImpact);
            if (ctx.Mp < 400)
                return ResolverResult.NoDecision;
        }

        if (ctx.ManaStacks >= ManaStacksCap && level >= VerflareLevel)
        {
            if (RedMagePolicy.PickFinisher(in ctx) is { } finisher)
                return Hit(finisher);
        }

        return ResolverResult.NoDecision;
    }

    // 2. 已开启的魔法剑技连击优先打完（含魔元化远程段与魔划圆斩三段）。
    private static ResolverResult MeleeCombo(in RedMageContext ctx)
    {
        if (ctx.HoldFinisherForMp)
            return ResolverResult.NoDecision;

        if (!RedMagePolicy.TryPendingMeleeComboStep(in ctx, out var next, out var range, out _))
            return ResolverResult.NoDecision;

        return ctx.CanReach(next, range) && ctx.CanUse(next)
            ? Hit(next)
            : ResolverResult.NoDecision;
    }

    // 2.5. 自定义起手首轮爆发窗内优先消耗非连咏状态下的显贵冲击。
    private static ResolverResult CountdownGrandImpact(in RedMageContext ctx) =>
        ctx.TrackerSnapshot.CountdownPull
        && !ctx.Sustained
        && (ctx.BurstWindow.OwnBurstCount == 0 || ctx.BurstWindow.SinceBurstStartMs is <= 8_000)
        && !ctx.Dualcast
        && IsGrandImpactReady(in ctx)
            ? Hit(GrandImpact)
            : ResolverResult.NoDecision;

    // 3. 临期显贵冲击或短冷却能力技待织入时优先使用瞬发显贵冲击打开插槽。
    private static ResolverResult UrgentGrandImpact(in RedMageContext ctx)
    {
        if (!IsGrandImpactReady(in ctx))
            return ResolverResult.NoDecision;

        var urgentProcMs = (long)Math.Round(RedMageTuning.Active.UrgentProcMs);
        var gcdDuration = Math.Clamp(ctx.Frame.ExecutionWindow.GcdDurationMs ?? StandardRecastMs, 1500L, 2500L);
        var weaveClose = Math.Max(600L, ctx.Frame.ExecutionWindow.WeaveLockBudgetMs ?? 600L)
            + (ctx.Frame.ExecutionWindow.EstimatedLatencyMs ?? 0L)
            + (ctx.Frame.ExecutionWindow.SafetyMarginMs ?? 0L);
        var maxHorizon = Math.Max(0L, (ctx.Frame.ExecutionWindow.GcdRemainingMs ?? 0L) + gcdDuration - weaveClose);
        var shortCdWaiting = !ctx.Dualcast && !ctx.Swift && !ctx.Accel
            && maxHorizon > 0
            && RedMagePolicy.ShortCooldownSoonOrReady(ctx.Frame, maxHorizon);
        return ctx.GrandImpactLeftMs <= urgentProcMs || shortCdWaiting
            ? Hit(GrandImpact)
            : ResolverResult.NoDecision;
    }

    // 4. 消耗连续咏唱 / 促进 / 即刻咏唱打出瞬发高威长读条魔法（双决断爆发期内魔法剑连击优先于促进消费）。
    private static ResolverResult Dualcast(in RedMageContext ctx)
    {
        var spendAccelNow = ctx.Accel && !(ctx.EmboldenLeftMs > 0 && ctx.Swordplay > 0);
        if (!ctx.Dualcast && !ctx.Swift && !spendAccelNow)
            return ResolverResult.NoDecision;

        if (ctx.AoeSpell || (ctx.AoeCleave2 && ctx.Accel && !ctx.Dualcast))
        {
            if (ctx.Level >= ImpactLevel && ctx.CanUse(Impact))
                return Hit(Impact);
            if (ctx.Level >= ScatterLevel && ctx.CanUse(Scatter))
                return Hit(Scatter);
        }

        return RedMagePolicy.PickDualcastSpell(in ctx) is { } longSpell
            ? Hit(longSpell)
            : ResolverResult.NoDecision;
    }

    // 5. 进近战魔法剑连击（魔法剑术充能 / 爆发期 / 终战停手 / 防止魔元溢出）。
    private static ResolverResult MeleeEntry(in RedMageContext ctx)
    {
        if (!ctx.ShouldEnterMelee)
            return ResolverResult.NoDecision;

        if (IsGrandImpactReady(in ctx)
            && (ctx.GrandImpactLeftMs <= 13_500
                || ctx.Policy.NoTargetBeforeProcExpires(ctx.NowMs, ctx.GrandImpactLeftMs, ctx.Frame.ExecutionWindow.GcdRemainingMs ?? 0)))
        {
            return Hit(GrandImpact);
        }

        if (ctx.AoeMelee && ctx.CanReach(EnchantedMoulinet, MoulinetRange) && ctx.CanUse(EnchantedMoulinet))
            return Hit(EnchantedMoulinet);

        var first = ctx.ManaficationRange ? RangedRiposte : EnchantedRiposte;
        var bladeRange = ctx.ManaficationRange ? SpellRange : MeleeRange;
        return ctx.CanReach(first, bladeRange) && ctx.CanUse(first)
            ? Hit(first)
            : ResolverResult.NoDecision;
    }

    // 6. 显贵冲击（600p 瞬发，不消耗连续咏唱且提供双插能力技窗口）。
    private static ResolverResult GrandImpactRule(in RedMageContext ctx) =>
        IsGrandImpactReady(in ctx)
            ? Hit(GrandImpact)
            : ResolverResult.NoDecision;

    // 7. 移动、禁读条或终战最后时刻用魔续斩兜底，避免断 GCD 或浪费尾余魔元。
    private static ResolverResult EnchantedRepriseRule(in RedMageContext ctx)
    {
        if (!ctx.AutoReprise
            || !ctx.CanUse(EnchantedReprise)
            || ctx.WhiteMana < RepriseManaCost
            || ctx.BlackMana < RepriseManaCost)
        {
            return ResolverResult.NoDecision;
        }

        // 移动中若促进就绪且当前为空闲能力技窗，让位给促进 + 瞬发长读条/显贵冲击，避免白烧魔元打魔续斩。
        var yieldToIdleMoveAccel = ctx.Moving
            && ctx.CannotHardcast
            && !ctx.FightEnding
            && !ctx.DowntimeImminent
            && !ctx.HoldDungeonBurst
            && !ctx.InCombo
            && ctx.GrandImpactLeftMs == 0
            && ctx.Level >= AccelerationLevel
            && ctx.ReadySelf(Acceleration)
            && ctx.Frame.ExecutionWindow is { CanSubmitIdleOgcd: true, CanSubmitOgcd: false, OgcdQueueOpen: true };
        if (yieldToIdleMoveAccel)
            return ResolverResult.NoDecision;

        return ctx.CannotHardcast
            || (ctx.FightEnding && ctx.FightRemainingMs <= 2_600)
            || RedMageMicroRollout.ShouldCutHardcastForReprise(in ctx)
            || RedMageMicroRollout.ShouldSpendFightEndReprise(in ctx)
            ? Hit(EnchantedReprise)
            : ResolverResult.NoDecision;
    }

    // 8a. 群体读条起步：赤震雷 / 赤烈风。
    private static ResolverResult AoeStarter(in RedMageContext ctx) =>
        ctx.AoeSpell && RedMagePolicy.PickAoeStarter(in ctx) is { } aoeStarter
            ? Hit(aoeStarter)
            : ResolverResult.NoDecision;

    // 8b. 单体触发消耗：平衡消耗赤火炎 / 赤飞石。
    private static ResolverResult ProcStarter(in RedMageContext ctx) =>
        RedMagePolicy.PickSingleProc(in ctx) is { } procSpell
            ? Hit(procSpell)
            : ResolverResult.NoDecision;

    // 8c. 常规短读条填充：激荡 / 震荡 / 摇荡。
    private static ResolverResult JoltStarter(in RedMageContext ctx) =>
        RedMagePolicy.PickJolt(in ctx) is { } joltSpell
            ? Hit(joltSpell)
            : ResolverResult.NoDecision;

    // 8d. 极低等级或兜底回退回刺。
    private static ResolverResult RiposteFallback(in RedMageContext ctx) =>
        ctx.CanReach(Riposte, MeleeRange) && ctx.CanUse(Riposte)
            ? Hit(Riposte)
            : ResolverResult.NoDecision;

    private static bool IsGrandImpactReady(in RedMageContext ctx) =>
        ctx.GrandImpactLeftMs > 0 && ctx.Level >= GrandImpactLevel && ctx.CanUse(GrandImpact);

    private static ResolverResult Hit(ActionCatalogEntry action) => IntentBuild.Gcd(action.Key);
}
