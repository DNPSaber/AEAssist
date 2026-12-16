using AEAssist4.ACR.Common;
using AEAssist4.CombatRoutine.Contracts;
using static AEAssist.ACR.BlueMageAI.BlueMagePolicy;
using static AEAssist4.Jobs.BlueMage.BlueMageActions;
using static AEAssist4.Jobs.BlueMage.BlueMageJobFacts;

namespace AEAssist.ACR.BlueMageAI;

/// <summary>青魔法师 GCD 分阶段纯优先级规则表（自顶向下静态求值，热路径零堆分配）。</summary>
internal static class BlueMageGcdRules
{
    private const long FinalStingWindowMs = 4_500;

    private static readonly PriorityPhaseGuard<BlueMageGcdContext> HasTargetGuard =
        static (in BlueMageGcdContext ctx) => ctx.HasTarget;

    private static readonly PriorityPhaseGuard<BlueMageGcdContext> IsWaxingWindow =
        static (in BlueMageGcdContext ctx) => ctx.HasTarget && ctx.WaxingLeft > 0;

    private static readonly PriorityPhaseGuard<BlueMageGcdContext> IsNormalCombat =
        static (in BlueMageGcdContext ctx) => ctx.HasTarget && ctx.WaxingLeft == 0;

    /// <summary>阶段 1：驱散、应急/常规治疗、即刻复活与团伤哥布防御。</summary>
    internal static readonly PriorityRule<BlueMageGcdContext>[] CleanseAndHealRules =
    [
        new("blu.gcd.cleanse", CleanseRule),
        new("blu.gcd.heal", HealRule),
        new("blu.gcd.raise", RaiseRule),
        new("blu.gcd.gobskin", GobskinRule),
    ];

    /// <summary>阶段 2：终极针斩杀、冻结超振动、怒发冲冠快照 DoT 与月之笛起手。</summary>
    internal static readonly PriorityRule<BlueMageGcdContext>[] UtilityAndDotSetupRules =
    [
        new("blu.gcd.final-sting", FinalStingRule),
        new("blu.gcd.ultravibration", UltravibrationRule),
        new("blu.gcd.bristle-dot", BristleDotRule),
        new("blu.gcd.breath-of-magic", BreathOfMagicRule),
        new("blu.gcd.mortal-flame", MortalFlameRule),
        new("blu.gcd.whistle-opener", WhistleOpenerRule),
        new("blu.gcd.moon-flute", MoonFluteRule),
    ];

    /// <summary>阶段 3a：月之笛 15 秒狂战士化爆发窗内优先级。</summary>
    internal static readonly PriorityRule<BlueMageGcdContext>[] WaxingWindowRules =
    [
        new("blu.gcd.waxing-debuff", WaxingDebuffRule),
        new("blu.gcd.waxing-triple-trident", WaxingTripleTridentRule),
        new("blu.gcd.waxing-surpanakha-weave", WaxingSurpanakhaWeaveRule),
        new("blu.gcd.waxing-matra-magic", WaxingMatraMagicRule),
        new("blu.gcd.waxing-conviction-marcato", ConvictionMarcatoRule),
        new("blu.gcd.waxing-winged-reprobation", WingedReprobationRule),
        new("blu.gcd.waxing-rose-of-destruction", WaxingRoseOfDestructionRule),
        new("blu.gcd.waxing-cold-fog", ColdFogRule),
        new("blu.gcd.waxing-magic-hammer", WaxingMagicHammerRule),
        new("blu.gcd.waxing-bristle-torment", WaxingBristleTormentRule),
        new("blu.gcd.waxing-song-of-torment", WaxingSongOfTormentRule),
    ];

    /// <summary>阶段 3b：常态循环（易伤、高威独立冷却 GCD、断罪飞翔、苦闷之歌与回蓝）。</summary>
    internal static readonly PriorityRule<BlueMageGcdContext>[] NormalCombatRules =
    [
        new("blu.gcd.cold-fog", ColdFogRule),
        new("blu.gcd.conviction-marcato", ConvictionMarcatoRule),
        new("blu.gcd.debuff", DebuffRule),
        new("blu.gcd.matra-magic", MatraMagicRule),
        new("blu.gcd.triple-trident", TripleTridentRule),
        new("blu.gcd.rose-of-destruction", RoseOfDestructionRule),
        new("blu.gcd.winged-reprobation", WingedReprobationRule),
        new("blu.gcd.song-of-torment", SongOfTormentRule),
        new("blu.gcd.magic-hammer", MagicHammerRule),
        new("blu.gcd.candy-cane", CandyCaneRule),
    ];

    /// <summary>阶段 4：AoE 填充、禁读条瞬发与单体兜底填充。</summary>
    internal static readonly PriorityRule<BlueMageGcdContext>[] FillerRules =
    [
        new("blu.gcd.aoe-filler", AoeFillerRule),
        new("blu.gcd.cannot-hardcast-filler", CannotHardcastFillerRule),
        new("blu.gcd.single-filler", SingleFillerRule),
    ];

    /// <summary>分阶段静态 GCD 优先级链。</summary>
    private static readonly PriorityPhase<BlueMageGcdContext>[] Phases =
    [
        PriorityPhase<BlueMageGcdContext>.Table(null, CleanseAndHealRules),
        PriorityPhase<BlueMageGcdContext>.Table(HasTargetGuard, UtilityAndDotSetupRules),
        PriorityPhase<BlueMageGcdContext>.Table(IsWaxingWindow, WaxingWindowRules),
        PriorityPhase<BlueMageGcdContext>.Table(IsNormalCombat, NormalCombatRules),
        PriorityPhase<BlueMageGcdContext>.Table(HasTargetGuard, FillerRules),
    ];

    /// <summary>按分阶段优先级链评估青魔法师 GCD 动作，并返回命中规则 ID。</summary>
    public static ResolverResult Evaluate(in BlueMageGcdContext ctx, out string? matchedRuleId) =>
        PriorityChain.EvaluatePhases(Phases, in ctx, out matchedRuleId);

    private static ResolverResult CleanseRule(in BlueMageGcdContext ctx) =>
        ctx.CleanseEnabled && BlueMageHealing.SelectCleanse(ctx.Frame) is { } cleanse
            ? cleanse
            : ResolverResult.NoDecision;

    private static ResolverResult HealRule(in BlueMageGcdContext ctx)
    {
        if (!ctx.HealEnabled)
            return ResolverResult.NoDecision;

        var party = ctx.Policy.GetPartySnapshot(ctx.Frame);
        return BlueMageHealing.SelectHeal(ctx.Frame, party, emergencyOnly: ctx.WaxingLeft > 0) is { } heal
            ? heal
            : ResolverResult.NoDecision;
    }

    private static ResolverResult RaiseRule(in BlueMageGcdContext ctx) =>
        ctx.HealEnabled && ctx.WaxingLeft == 0 && BlueMageHealing.SelectRaiseGcd(ctx.Frame) is { } raise
            ? raise
            : ResolverResult.NoDecision;

    private static ResolverResult GobskinRule(in BlueMageGcdContext ctx) =>
        ctx.ShouldUseGobskin
            ? IntentBuild.Gcd(Gobskin.Key, ActionTarget.Self)
            : ResolverResult.NoDecision;

    // 终战终极针斩杀（需用户开启开关）。
    private static ResolverResult FinalStingRule(in BlueMageGcdContext ctx) =>
        ctx.FinalStingEnabled
        && ctx.FightRemainingMs <= FinalStingWindowMs
        && !HasStatus(ctx.Frame, BrushWithDeathStatus)
            ? TryCastTargeted(in ctx, FinalSting, MeleeRange)
            : ResolverResult.NoDecision;

    // 群怪冻结 + 超振动连携。
    private static ResolverResult UltravibrationRule(in BlueMageGcdContext ctx) =>
        !ctx.Frame.AoeDisabled && ctx.Aoe
        && IsTargetInSelfAoe(ctx.Frame, in ctx.Target, UltravibrationRadius)
        && HasAnyDeepFreeze(ctx.Frame)
            ? TryCastSelf(in ctx, Ultravibration)
            : ResolverResult.NoDecision;

    // 怒发冲冠快照魔法吐息 / 必灭之炎（月之笛外优先准备，避免在月之笛内读增益）。
    private static ResolverResult BristleDotRule(in BlueMageGcdContext ctx) =>
        ctx.WaxingLeft == 0
        && (ctx.NeedsBreath || ctx.NeedsMortalFlame)
            ? TryEvaluateBristle(in ctx, requireNoTingle: true)
            : ResolverResult.NoDecision;

    private static ResolverResult BreathOfMagicRule(in BlueMageGcdContext ctx) =>
        ctx.NeedsBreath ? TryCastSelf(in ctx, BreathOfMagic) : ResolverResult.NoDecision;

    private static ResolverResult MortalFlameRule(in BlueMageGcdContext ctx) =>
        ctx.NeedsMortalFlame ? TryCastTargeted(in ctx, MortalFlame) : ResolverResult.NoDecision;

    // 月之笛前用口笛为渔叉三段增伤（30 秒持续时间可完整覆盖月之笛）。
    private static ResolverResult WhistleOpenerRule(in BlueMageGcdContext ctx) =>
        ctx.WaxingLeft == 0 && ctx.CanOpenMoonFlute && ctx.TripleReadySoon
        && !ctx.HarmonizeActive && !ctx.HarmonizePending && !ctx.BristleActive
            ? TryCastSelf(in ctx, Whistle)
            : ResolverResult.NoDecision;

    private static ResolverResult MoonFluteRule(in BlueMageGcdContext ctx) =>
        ctx.CanOpenMoonFlute
            ? IntentBuild.Gcd(MoonFlute.Key, ActionTarget.Self)
            : ResolverResult.NoDecision;

    private static ResolverResult WaxingDebuffRule(in BlueMageGcdContext ctx) =>
        TryEvaluateDebuff(in ctx, blockOffGuardWhenPeculiarActive: false);

    private static ResolverResult WaxingTripleTridentRule(in BlueMageGcdContext ctx) =>
        TryEvaluateTripleTrident(
            in ctx,
            allowWhistle: false,
            allowTingle: ctx.WaxingLeft >= 7_000 && !ctx.HarmonizeActive && !ctx.BristleActive);

    // 穿甲散弹蓄有两层以上且 120s 超级能力技已泻出时，优先用短读条魔法打开能力技插槽，避免连续 2s 硬读条挤掉四连窗口。
    private static ResolverResult WaxingSurpanakhaWeaveRule(in BlueMageGcdContext ctx)
    {
        if (ctx.WaxingLeft < 3_500 || ctx.SwiftcastActive || ctx.Frame.AoeDisabled)
            return ResolverResult.NoDecision;

        var needWeaveSlot = IsTargetInSelfAoe(ctx.Frame, in ctx.Target, SurpanakhaRadius)
            && Ready(ctx.Frame, Surpanakha)
            && (FrameQuery.Action(ctx.Frame, Surpanakha.Key)?.CurrentCharges ?? 0) >= 2
            && !(IsTargetInSelfAoe(ctx.Frame, in ctx.Target, NightbloomRadius) && Ready(ctx.Frame, Nightbloom) && !ctx.DotBlacklisted)
            && !(IsTargetInSelfAoe(ctx.Frame, in ctx.Target, BothEndsRadius) && Ready(ctx.Frame, BothEnds)
                && (!IsSpellAvailable(ctx.Frame, Nightbloom) || ctx.DotBlacklisted || ctx.FightEnding))
            && !(IsTargetInSelfAoe(ctx.Frame, in ctx.Target, SeaShantyRadius) && Ready(ctx.Frame, SeaShanty))
            && !(IsTargetInSelfAoe(ctx.Frame, in ctx.Target, BeingMortalRadius) && Ready(ctx.Frame, BeingMortal));
        if (!needWeaveSlot)
            return ResolverResult.NoDecision;

        if (!ctx.HarmonizeActive && TryCastTargeted(in ctx, WingedReprobation) is { Outcome: ResolverOutcome.Execute } winged)
            return winged;
        if (!ctx.HarmonizeActive && TryCastTargeted(in ctx, SharpenedKnife, MeleeRange) is { Outcome: ResolverOutcome.Execute } knife)
            return knife;
        return TryCastTargeted(in ctx, SonicBoom);
    }

    private static ResolverResult WaxingMatraMagicRule(in BlueMageGcdContext ctx) =>
        !ctx.HoldBurst ? TryCastTargeted(in ctx, MatraMagic) : ResolverResult.NoDecision;

    private static ResolverResult WaxingRoseOfDestructionRule(in BlueMageGcdContext ctx) =>
        TryCastTargeted(in ctx, RoseOfDestruction);

    private static ResolverResult WaxingMagicHammerRule(in BlueMageGcdContext ctx) =>
        TryCastTargeted(in ctx, MagicHammer);

    private static ResolverResult WaxingBristleTormentRule(in BlueMageGcdContext ctx) =>
        ctx.WaxingLeft >= 5_000 && ctx.NeedsSongOfTorment
            ? TryEvaluateBristle(in ctx, requireNoTingle: false)
            : ResolverResult.NoDecision;

    private static ResolverResult WaxingSongOfTormentRule(in BlueMageGcdContext ctx) =>
        ctx.NeedsSongOfTorment ? TryCastTargeted(in ctx, SongOfTorment) : ResolverResult.NoDecision;

    private static ResolverResult ColdFogRule(in BlueMageGcdContext ctx) =>
        HasStatus(ctx.Frame, TouchOfFrostStatus) ? TryCastSelf(in ctx, ColdFog) : ResolverResult.NoDecision;

    private static ResolverResult ConvictionMarcatoRule(in BlueMageGcdContext ctx) =>
        HasStatus(ctx.Frame, WingedRedemptionStatus) ? TryCastTargeted(in ctx, ConvictionMarcato) : ResolverResult.NoDecision;

    private static ResolverResult DebuffRule(in BlueMageGcdContext ctx) =>
        ctx.MoonFluteSoon ? ResolverResult.NoDecision : TryEvaluateDebuff(in ctx, blockOffGuardWhenPeculiarActive: true);

    private static ResolverResult MatraMagicRule(in BlueMageGcdContext ctx) =>
        !ctx.MoonFluteSoon && !ctx.HoldBurst
        && (!ctx.MoonFluteEnabled || !IsSpellAvailable(ctx.Frame, MoonFlute) || ctx.FightEnding)
            ? TryCastTargeted(in ctx, MatraMagic)
            : ResolverResult.NoDecision;

    private static ResolverResult TripleTridentRule(in BlueMageGcdContext ctx)
    {
        if (ctx.MoonFluteSoon
            || (ctx.MoonFluteEnabled && IsSpellAvailable(ctx.Frame, MoonFlute)
                && !ctx.FightEnding && CooldownRemaining(ctx.Frame, Nightbloom) <= 25_000))
        {
            return ResolverResult.NoDecision;
        }

        return TryEvaluateTripleTrident(in ctx, allowWhistle: true, allowTingle: !ctx.FightEnding);
    }

    private static ResolverResult RoseOfDestructionRule(in BlueMageGcdContext ctx) =>
        !ctx.MoonFluteSoon || ctx.FightEnding || ctx.DowntimeImminent
            ? TryCastTargeted(in ctx, RoseOfDestruction)
            : ResolverResult.NoDecision;

    private static ResolverResult WingedReprobationRule(in BlueMageGcdContext ctx) =>
        TryCastTargeted(in ctx, WingedReprobation);

    private static ResolverResult SongOfTormentRule(in BlueMageGcdContext ctx)
    {
        if (!ctx.NeedsSongOfTorment)
            return ResolverResult.NoDecision;

        if (TryEvaluateBristle(in ctx, requireNoTingle: true) is { Outcome: ResolverOutcome.Execute } bristle)
            return bristle;

        return TryCastTargeted(in ctx, SongOfTorment);
    }

    private static ResolverResult MagicHammerRule(in BlueMageGcdContext ctx) =>
        ctx.Frame.Player.CurrentMp < 8_500 || !ctx.MoonFluteSoon
            ? TryCastTargeted(in ctx, MagicHammer)
            : ResolverResult.NoDecision;

    private static ResolverResult CandyCaneRule(in BlueMageGcdContext ctx) =>
        ctx.Frame.Player.CurrentMp < 8_000
            ? TryCastTargeted(in ctx, CandyCane)
            : ResolverResult.NoDecision;

    // 2+ 目标顺劈 / 群体填充（220p + 50% 溅射 = 330p > 单体 220p）。
    private static ResolverResult AoeFillerRule(in BlueMageGcdContext ctx)
    {
        if (ctx.Frame.AoeDisabled || !ctx.Cleave2 || (ctx.EvalMode == GcdEvalMode.Execute && ctx.SwiftcastPending))
            return ResolverResult.NoDecision;

        if (IsTargetInSelfAoe(ctx.Frame, in ctx.Target, RamsVoiceRadius) && ctx.CanCast(RamsVoice))
            return IntentBuild.Gcd(RamsVoice.Key, ActionTarget.Self);
        if (IsTargetInSelfAoe(ctx.Frame, in ctx.Target, HydroPullRadius) && ctx.CanCast(HydroPull))
            return IntentBuild.Gcd(HydroPull.Key, ActionTarget.Self);
        if (TryCastTargeted(in ctx, Blaze) is { Outcome: ResolverOutcome.Execute } blaze)
            return blaze;
        if (ctx.Aoe && TryCastTargeted(in ctx, Tingle, TingleRange) is { Outcome: ResolverOutcome.Execute } tingle)
            return tingle;

        return ResolverResult.NoDecision;
    }

    // 禁读条/移动中或无损瞬发前瞻窗内的瞬发填充（哥布林乱拳）。
    private static ResolverResult CannotHardcastFillerRule(in BlueMageGcdContext ctx) =>
        !(ctx.EvalMode == GcdEvalMode.Execute && ctx.SwiftcastPending)
        && (ctx.CannotHardcastWithoutSwiftcast || ctx.EvalMode == GcdEvalMode.ForecastLosslessInstant)
            ? TryCastTargeted(in ctx, GoblinPunch, MeleeRange)
            : ResolverResult.NoDecision;

    // 单体填充：强力守护时哥布林乱拳，否则近战锋利菜刀 / 远程音爆 / 基础水炮。
    // 禁读条且无即刻咏唱或仅评估无损瞬发时已在上一条收口，不向下落到普通读条填充。
    private static ResolverResult SingleFillerRule(in BlueMageGcdContext ctx)
    {
        if (ctx.CannotHardcastWithoutSwiftcast
            || ctx.EvalMode == GcdEvalMode.ForecastLosslessInstant
            || (ctx.EvalMode == GcdEvalMode.Execute && ctx.SwiftcastPending))
            return ResolverResult.NoDecision;

        if (HasStatus(ctx.Frame, MightyGuardStatus)
            && TryCastTargeted(in ctx, GoblinPunch, MeleeRange) is { Outcome: ResolverOutcome.Execute } guardPunch)
        {
            return guardPunch;
        }

        if (ctx.ReserveMpForRestore)
            return ResolverResult.NoDecision;

        if (TryCastTargeted(in ctx, SharpenedKnife, MeleeRange) is { Outcome: ResolverOutcome.Execute } knife)
            return knife;
        if (TryCastTargeted(in ctx, SonicBoom) is { Outcome: ResolverOutcome.Execute } sonic)
            return sonic;
        if (TryCastTargeted(in ctx, GoblinPunch, MeleeRange) is { Outcome: ResolverOutcome.Execute } punch)
            return punch;
        return TryCastTargeted(in ctx, WaterCannon);
    }

    private static ResolverResult TryCastTargeted(in BlueMageGcdContext ctx, in ActionCatalogEntry action, float range = AttackRange) =>
        ctx.CanCast(in action, ctx.Native) && ctx.CanReachTarget(in action, range)
            ? IntentBuild.Gcd(action.Key)
            : ResolverResult.NoDecision;

    private static ResolverResult TryCastSelf(in BlueMageGcdContext ctx, in ActionCatalogEntry action) =>
        ctx.CanCast(in action)
            ? IntentBuild.Gcd(action.Key, ActionTarget.Self)
            : ResolverResult.NoDecision;

    private static ResolverResult TryEvaluateBristle(in BlueMageGcdContext ctx, bool requireNoTingle) =>
        !ctx.BristleActive
        && !ctx.BristlePending
        && !ctx.HarmonizeActive
        && (!requireNoTingle || !ctx.TingleActive)
            ? TryCastSelf(in ctx, Bristle)
            : ResolverResult.NoDecision;

    private static ResolverResult TryEvaluateDebuff(in BlueMageGcdContext ctx, bool blockOffGuardWhenPeculiarActive)
    {
        var hasOffGuard = TargetStatusRemaining(ctx.Frame, ctx.Target.ObjectId, OffGuardStatus) > 0;
        var hasPeculiar = TargetStatusRemaining(ctx.Frame, ctx.Target.ObjectId, PeculiarLightStatus) > 0;
        if (hasOffGuard
            || (blockOffGuardWhenPeculiarActive && hasPeculiar)
            || FrameQuery.RecentlyUsedAction(ctx.Frame, OffGuard.Key, StatusLandGuardMs)
            || FrameQuery.RecentlyUsedAction(ctx.Frame, PeculiarLight.Key, StatusLandGuardMs))
        {
            return ResolverResult.NoDecision;
        }

        if (ctx.Cleave2 && !ctx.Frame.AoeDisabled
            && !hasPeculiar
            && IsTargetInSelfAoe(ctx.Frame, in ctx.Target, PeculiarLightRadius)
            && ctx.CanCast(PeculiarLight))
        {
            return IntentBuild.Gcd(PeculiarLight.Key, ActionTarget.Self);
        }

        return TryCastTargeted(in ctx, OffGuard);
    }

    private static ResolverResult TryEvaluateTripleTrident(in BlueMageGcdContext ctx, bool allowWhistle, bool allowTingle)
    {
        if (ctx.HoldBurst
            || !ctx.CanCast(TripleTrident, ctx.Native)
            || !ctx.CanReachTarget(TripleTrident, MeleeRange))
        {
            return ResolverResult.NoDecision;
        }

        if (allowWhistle
            && !ctx.HarmonizeActive && !ctx.HarmonizePending && !ctx.BristleActive && !ctx.FightEnding
            && ctx.CanCast(Whistle))
        {
            return IntentBuild.Gcd(Whistle.Key, ActionTarget.Self);
        }

        if (allowTingle
            && !ctx.TingleActive && !ctx.TinglePending
            && ctx.CanCast(Tingle, ctx.Native) && ctx.CanReachTarget(Tingle, TingleRange))
        {
            return IntentBuild.Gcd(Tingle.Key);
        }

        return IntentBuild.Gcd(TripleTrident.Key);
    }
}
