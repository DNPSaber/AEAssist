using AEAssist4.ACR.Common;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Jobs.Summoner;
using static AEAssist.ACR.SummonerAI.SummonerPolicy;
using static AEAssist4.Jobs.Summoner.SummonerActions;
using static AEAssist4.Jobs.Summoner.SummonerJobFacts;

namespace AEAssist.ACR.SummonerAI;

/// <summary>召唤师 GCD 分层优先级规则表（自顶向下静态求值，热路径零堆分配）。</summary>
internal static class SummonerGcdRules
{
    /// <summary>战前与拉怪阶段 GCD 优先级规则表。</summary>
    public static readonly PriorityRule<SummonerContext>[] PrecombatRules =
    [
        new("smn.gcd.precombat-carbuncle", PrecombatCarbuncle),
        new("smn.gcd.precombat-opening-attack", PrecombatOpeningAttack),
    ];

    /// <summary>亚灵神显现阶段 GCD 优先级规则表。</summary>
    public static readonly PriorityRule<SummonerContext>[] DemiRules =
    [
        new("smn.gcd.demi-gcd", DemiGcd),
    ];

    /// <summary>临期资源抢救 GCD 优先级规则表。</summary>
    public static readonly PriorityRule<SummonerContext>[] UrgentProcRules =
    [
        new("smn.gcd.urgent-ruin4", UrgentRuinIV),
    ];

    /// <summary>三蛮神奥义与属性以太消耗 GCD 优先级规则表。</summary>
    public static readonly PriorityRule<SummonerContext>[] PrimalAndGemRules =
    [
        new("smn.gcd.crimson-strike", CrimsonStrikeRule),
        new("smn.gcd.crimson-cyclone", CrimsonCycloneRule),
        new("smn.gcd.slipstream", SlipstreamRule),
        new("smn.gcd.ruin4-in-buff", RuinIVInBuffRule),
        new("smn.gcd.attuned-gem", AttunedGem),
        new("smn.gcd.primal-summon", PrimalSummon),
    ];

    /// <summary>毁绝与常规基础填充 GCD 优先级规则表。</summary>
    public static readonly PriorityRule<SummonerContext>[] FillerRules =
    [
        new("smn.gcd.ruin4", RuinIVRule),
        new("smn.gcd.aoe-filler", AoeFiller),
        new("smn.gcd.ruin-filler", RuinFiller),
    ];

    private static readonly PriorityPhase<SummonerContext>[] Phases =
    [
        PriorityPhase<SummonerContext>.Table(
            static (in SummonerContext ctx) => ctx.IsPrecombat && !ctx.IsCountdown,
            PrecombatRules),
        PriorityPhase<SummonerContext>.Rule(
            "smn.gcd.carbuncle",
            Carbuncle,
            static (in SummonerContext ctx) => !ctx.IsPrecombat),
        PriorityPhase<SummonerContext>.Table(
            static (in SummonerContext ctx) => !ctx.IsPrecombat && ctx.HasTarget && ctx.Gauge.SummonRemainingMs > 0,
            DemiRules),
        PriorityPhase<SummonerContext>.Table(
            static (in SummonerContext ctx) => !ctx.IsPrecombat && ctx.HasTarget,
            UrgentProcRules),
        PriorityPhase<SummonerContext>.Rule(
            "smn.gcd.demi-summon",
            DemiSummon,
            static (in SummonerContext ctx) => !ctx.IsPrecombat && ctx.HasTarget),
        PriorityPhase<SummonerContext>.Rule(
            "smn.gcd.endgame-rollout",
            EndgameRollout,
            static (in SummonerContext ctx) => !ctx.IsPrecombat && ctx.HasTarget && ctx.Gauge.SummonRemainingMs <= 0),
        PriorityPhase<SummonerContext>.Rule(
            "smn.gcd.urgent-attunement",
            UrgentAttunement,
            static (in SummonerContext ctx) => !ctx.IsPrecombat && ctx.HasTarget),
        PriorityPhase<SummonerContext>.Table(
            static (in SummonerContext ctx) => !ctx.IsPrecombat && ctx.HasTarget,
            PrimalAndGemRules),
        PriorityPhase<SummonerContext>.Table(
            static (in SummonerContext ctx) => !ctx.IsPrecombat && ctx.HasTarget,
            FillerRules),
    ];

    /// <summary>在给定单帧上下文中评估 GCD 动作，并返回命中规则 ID。</summary>
    public static ResolverResult Evaluate(in SummonerContext ctx, out string? matchedRuleId)
    {
        if ((!ctx.Forecast && !ctx.Frame.ExecutionWindow.CanSubmitGcd) || !ctx.HasState)
        {
            matchedRuleId = null;
            return ResolverResult.NoDecision;
        }

        return PriorityChain.EvaluatePhases<SummonerContext>(Phases, in ctx, out matchedRuleId);
    }

    private static ResolverResult PrecombatCarbuncle(in SummonerContext ctx) =>
        !ctx.Gauge.HasCarbuncle && ctx.Gauge.SummonRemainingMs <= 0
        && ctx.Frame.Encounter.DutyState != DutyState.Complete
        && ctx.Frame.Encounter.IsBetweenAreas != true
        && SettingQuery.ReadBoolOrDefault(ctx.CallbackContext, SummonerSettings.AutoCarbuncle, true)
        && !ctx.CannotHardcast && Ready(ctx.Frame, SummonCarbuncle)
            ? SelfGcd(SummonCarbuncle)
            : ResolverResult.NoDecision;

    private static ResolverResult PrecombatOpeningAttack(in SummonerContext ctx)
    {
        if (!TryAttackTarget(ctx.Frame, null, out var target, out var native))
            return ResolverResult.NoDecision;

        var hits5 = CircleHits(ctx.Frame, target, SplashRadius, null);
        var aoeFiller = hits5 >= (ctx.Level is >= RuinIIILevel and < TriDisasterLevel or >= EnhancedPotencyLevel ? 4 : 3);

        if (ctx.CanCast)
        {
            if (aoeFiller && TryReadyResolvedAny(ctx.Frame, Outburst, native, forecast: false, out _))
                return Hit(Outburst);
            if (TryReadyResolvedAny(ctx.Frame, Ruin, native, forecast: false, out _))
                return Hit(Ruin);
        }

        if (ctx.Gauge.Attunement > 0
            && PickAttunedGemGcd(ctx.Frame, ctx.Level, ctx.Gauge.AttunementType, hits5, ctx.CannotHardcast, ctx.Swift, native, forecast: false) is { Outcome: ResolverOutcome.Execute } gem)
            return gem;

        if (ctx.Gauge.Attunement == 0 && ctx.Gauge.SummonRemainingMs <= 0)
        {
            if (TryReadyResolvedAny(ctx.Frame, SummonTopaz, native, forecast: false, out _))
                return Hit(SummonTopaz);
            if (TryReadyResolvedAny(ctx.Frame, SummonEmerald, native, forecast: false, out _))
                return Hit(SummonEmerald);
            if (TryReadyResolvedAny(ctx.Frame, SummonRuby, native, forecast: false, out _))
                return Hit(SummonRuby);
        }

        if (Ready(ctx.Frame, RuinIV, native))
            return Hit(RuinIV);

        if (target.InCombat == true && ctx.Level >= SummonBahamutLevel)
        {
            if (PickDemiSummon(ctx.Frame, ctx.Level, native, forecast: false) is { Outcome: ResolverOutcome.Execute } demi)
                return demi;
        }

        if (FrameQuery.Action(ctx.Frame, Ruin.Key)?.CastTimeMs is 0
            && TryReadyResolvedAny(ctx.Frame, Ruin, native, forecast: false, out _))
            return Hit(Ruin);

        return ResolverResult.NoDecision;
    }

    // 宝石兽未同行时优先补召。
    private static ResolverResult Carbuncle(in SummonerContext ctx)
    {
        var canSummon = ctx.IsForecastLosslessInstant
            ? FrameQuery.Action(ctx.Frame, SummonCarbuncle.Key)?.CastTimeMs is 0
            : ctx.CanCast;
        return !ctx.Gauge.HasCarbuncle && ctx.Gauge.SummonRemainingMs <= 0 && ctx.Gauge.Attunement == 0
            && canSummon
            && Ready(ctx.Frame, SummonCarbuncle, forecast: ctx.Forecast)
                ? SelfGcd(SummonCarbuncle)
                : ResolverResult.NoDecision;
    }

    // 1. 亚灵神显现期间：优先打出全部亚灵神脉冲/核爆。
    private static ResolverResult DemiGcd(in SummonerContext ctx) =>
        ctx.Gauge.SummonRemainingMs > 0 && ctx.Level >= DreadwyrmTranceLevel
        && PickDemiGcd(ctx.Frame, ctx.Hits5, ctx.Hits8, ctx.NativeTarget, ctx.Forecast) is { Outcome: ResolverOutcome.Execute } demiGcd
            ? demiGcd
            : ResolverResult.NoDecision;

    // 2. 临期毁绝（含即将在停机期间过期），避免超时浪费。
    private static ResolverResult UrgentRuinIV(in SummonerContext ctx)
    {
        var urgentProcMs = (long)Math.Round(SummonerTuning.Active.UrgentProcMs);
        var downtimeDumpMs = (long)Math.Round(SummonerTuning.Active.DowntimeDumpMs);
        var furtherRuinLeft = Remaining(ctx.Frame, FurtherRuinStatus);
        var demiCd = DemiCooldown(ctx.Frame);
        var procUrgentBeforeDowntime = furtherRuinLeft > 0
            && (ctx.Policy.NoTargetBeforeProcExpires(ctx.NowMs, furtherRuinLeft, ctx.Frame.ExecutionWindow.GcdRemainingMs ?? 0)
                || (ctx.NextDowntimeInMs is > 0 && ctx.NextDowntimeInMs <= downtimeDumpMs && furtherRuinLeft <= 25_000));
        var expiresBeforeFightEnd = furtherRuinLeft > 0 && furtherRuinLeft <= urgentProcMs
            && (ctx.FightRemainingMs == long.MaxValue || furtherRuinLeft <= ctx.FightRemainingMs);
        var dumpBeforeNextDemi = furtherRuinLeft > 0 && demiCd <= 2_500
            && furtherRuinLeft <= demiCd + DemiDurationMs + 1_500;
        return (expiresBeforeFightEnd || procUrgentBeforeDowntime || dumpBeforeNextDemi)
            && Ready(ctx.Frame, RuinIV, ctx.NativeTarget, ctx.Forecast)
            ? Hit(RuinIV)
            : ResolverResult.NoDecision;
    }

    // 3. 60 秒亚灵神就绪：不因未打完的三神奥义或属性以太延后，仅在停手/时间轴爆发窗/副本残血时让位。
    private static ResolverResult DemiSummon(in SummonerContext ctx)
    {
        var demiDowntimeHoldMs = (long)Math.Round(SummonerTuning.Active.DemiDowntimeHoldMs);
        var holdDemiForDowntime = ctx.NextDowntimeInMs is > 0 && ctx.NextDowntimeInMs <= demiDowntimeHoldMs;
        var timelineHold = ctx.EffectiveTimelineBurstHold
            && !ctx.Frame.BurstDisabled
            && ctx.EffectiveNextAllowedBurstInMs <= 6_000
            && ctx.EffectiveNextAllowedBurstInMs > 1_500;
        if (!ctx.Frame.IsProactiveAttack
            && ctx.Gauge.SummonRemainingMs <= 0
            && !holdDemiForDowntime
            && !timelineHold
            && !ctx.HoldLongBurst
            && ctx.FightRemainingMs > 3_000
            && PickDemiSummon(ctx.Frame, ctx.Level, ctx.NativeTarget, ctx.Forecast) is { Outcome: ResolverOutcome.Execute } summonDemi)
        {
            return summonDemi;
        }

        return ResolverResult.NoDecision;
    }

    // 3a. 终战或停手前 <= EndgameSearchMaxGcds 个 GCD 窗：栈上确定性微前瞻择优，避免长咏唱打不完或误开低收益蛮神。
    private static ResolverResult EndgameRollout(in SummonerContext ctx)
    {
        if (ctx.Gauge.SummonRemainingMs > 0)
            return ResolverResult.NoDecision;

        var rawWindow = Math.Min(ctx.FightRemainingMs, ctx.NextDowntimeInMs);
        if (rawWindow >= long.MaxValue / 2)
            return ResolverResult.NoDecision;

        var mini = SummonerMicroRollout.FromContext(in ctx);
        if (!SummonerMicroRollout.TryPickEndgameAction(in mini, out var action))
            return ResolverResult.NoDecision;

        return action switch
        {
            SummonerMicroAction.SummonTitan => Hit(SummonTopaz),
            SummonerMicroAction.SummonGaruda => Hit(SummonEmerald),
            SummonerMicroAction.SummonIfrit => Hit(SummonRuby),
            SummonerMicroAction.TopazGem => PickAttunedGemGcd(ctx.Frame, ctx.Level, SummonerAttunement.Titan, ctx.Hits5, ctx.CannotHardcast, ctx.Swift, ctx.NativeTarget, ctx.Forecast) ?? ResolverResult.NoDecision,
            SummonerMicroAction.EmeraldGem => PickAttunedGemGcd(ctx.Frame, ctx.Level, SummonerAttunement.Garuda, ctx.Hits5, ctx.CannotHardcast, ctx.Swift, ctx.NativeTarget, ctx.Forecast) ?? ResolverResult.NoDecision,
            SummonerMicroAction.RubyGem => PickAttunedGemGcd(ctx.Frame, ctx.Level, SummonerAttunement.Ifrit, ctx.Hits5, ctx.CannotHardcast, ctx.Swift, ctx.NativeTarget, ctx.Forecast) ?? ResolverResult.NoDecision,
            SummonerMicroAction.Slipstream => Hit(Slipstream),
            SummonerMicroAction.CrimsonCyclone => Hit(CrimsonCyclone),
            SummonerMicroAction.CrimsonStrike => Hit(CrimsonStrike),
            SummonerMicroAction.RuinIV => Hit(RuinIV),
            SummonerMicroAction.OutburstFiller => TryReadyResolvedAny(ctx.Frame, Outburst, ctx.NativeTarget, ctx.Forecast, out _) ? Hit(Outburst) : ResolverResult.NoDecision,
            SummonerMicroAction.RuinFiller => TryReadyResolvedAny(ctx.Frame, Ruin, ctx.NativeTarget, ctx.Forecast, out _) ? Hit(Ruin) : ResolverResult.NoDecision,
            _ => ResolverResult.NoDecision,
        };
    }

    // 3b. 亚灵神未就绪时抢救临期属性以太，避免超时浪费。
    private static ResolverResult UrgentAttunement(in SummonerContext ctx)
    {
        var urgentAttunementMs = (long)Math.Round(SummonerTuning.Active.UrgentAttunementMs);
        if (ctx.Gauge.Attunement <= 0 || ctx.Gauge.AttunementRemainingMs <= 0 || ctx.Gauge.AttunementRemainingMs > urgentAttunementMs)
            return ResolverResult.NoDecision;

        if (ctx.Gauge.AttunementType == SummonerAttunement.Ifrit && !CanCompleteTimedCast(in ctx, RubyRite.Key, RubyCastMs))
            return ResolverResult.NoDecision;

        return PickAttunedGemGcd(ctx.Frame, ctx.Level, ctx.Gauge.AttunementType, ctx.Hits5, ctx.CannotHardcast, ctx.Swift, ctx.NativeTarget, ctx.Forecast) is { Outcome: ResolverOutcome.Execute } urgentGem
            ? urgentGem
            : ResolverResult.NoDecision;
    }

    // 4a. 蛮神奥义：深红强袭（近战追击二段）。
    private static ResolverResult CrimsonStrikeRule(in SummonerContext ctx) =>
        ctx.CanSpendCrimsonStrikeNow ? Hit(CrimsonStrike) : ResolverResult.NoDecision;

    // 4b. 蛮神奥义：深红旋风。
    private static ResolverResult CrimsonCycloneRule(in SummonerContext ctx) =>
        CanUseCrimsonCyclone(ctx.Frame, ctx.Target, ctx.Gauge, ctx.NativeTarget, ctx.Forecast, ctx.Moving, ctx.CallbackContext)
            ? Hit(CrimsonCyclone)
            : ResolverResult.NoDecision;

    // 4c. 蛮神奥义：螺旋气流。
    private static ResolverResult SlipstreamRule(in SummonerContext ctx)
    {
        var slipstreamAllowed = ctx.IsForecastLosslessInstant
            ? FrameQuery.Action(ctx.Frame, Slipstream.Key)?.CastTimeMs is 0 && ctx.SlipstreamWindowValid
            : ctx.SlipstreamSafe;
        return slipstreamAllowed && Ready(ctx.Frame, Slipstream, ctx.NativeTarget, ctx.Forecast)
            ? Hit(Slipstream)
            : ResolverResult.NoDecision;
    }

    // 4c-2. 团辅尾窗高威瞬发毁绝抢先于较低威力宝石耀打出。
    private static ResolverResult RuinIVInBuffRule(in SummonerContext ctx) =>
        SummonerMicroRollout.ShouldPrioritizeRuinIVInBuff(in ctx) ? Hit(RuinIV) : ResolverResult.NoDecision;

    // 4d. 属性以太消耗（在召唤下一位蛮神前兑现，避免覆写）。
    private static ResolverResult AttunedGem(in SummonerContext ctx)
    {
        if (ctx.Gauge.Attunement <= 0)
            return ResolverResult.NoDecision;

        if (ctx.Gauge.AttunementType == SummonerAttunement.Ifrit && !CanCompleteTimedCast(in ctx, RubyRite.Key, RubyCastMs))
            return ResolverResult.NoDecision;

        return PickAttunedGemGcd(ctx.Frame, ctx.Level, ctx.Gauge.AttunementType, ctx.Hits5, ctx.CannotHardcast, ctx.Swift, ctx.NativeTarget, ctx.Forecast) is { Outcome: ResolverOutcome.Execute } gemGcd
            ? gemGcd
            : ResolverResult.NoDecision;
    }

    // 5. 召唤下一位蛮神（团辅/爆发药/双目标且站定安全时优先火神，其余常规顺序泰坦 -> 迦楼罗 -> 伊弗利特）。
    private static ResolverResult PrimalSummon(in SummonerContext ctx) =>
        ctx.Gauge.Attunement == 0 && ctx.Gauge.SummonRemainingMs <= 0
        && !ctx.HoldForSlipstream && !ctx.HoldForCrimsonStrike
        && PickPrimalSummon(ctx.Frame, ctx.NativeTarget, ctx.Forecast, ctx.PreferIfritFirst) is { Outcome: ResolverOutcome.Execute } primalSummon
            ? primalSummon
            : ResolverResult.NoDecision;

    // 6. 毁绝（移动垫步、团辅期、终战/停手倾泻，或在下次能量吸收前防溢出）。
    private static ResolverResult RuinIVRule(in SummonerContext ctx)
    {
        if (!Ready(ctx.Frame, RuinIV, ctx.NativeTarget, ctx.Forecast))
            return ResolverResult.NoDecision;

        if (ctx.SearingPending)
            return ResolverResult.NoDecision;

        ref readonly var tune = ref SummonerTuning.Active;
        var searingLeft = Remaining(ctx.Frame, SearingLightStatus);
        var raidBuffLeft = ctx.Policy.GetRaidBuffRemainingMs(ctx.Frame, ctx.Target.ObjectId);
        var demiWaitSearingMs = (long)Math.Round(tune.DemiWaitForSearingMaxMs);
        var waitForSearing = searingLeft == 0
            && !ctx.Pack.IsDungeonTrash
            && !ctx.Frame.BurstDisabled
            && !ctx.FightEnding
            && !ctx.DowntimeImminent
            && !ctx.TimelineBurstHold
            && !ctx.DowntimeBurstHold
            && ctx.Level >= SearingLightLevel
            && !ctx.WaitForAllySearing
            && ctx.SearingCd is > 0 && ctx.SearingCd <= demiWaitSearingMs
            && raidBuffLeft > ctx.SearingCd + 2_500;
        if (waitForSearing && !ctx.CannotHardcast)
            return ResolverResult.NoDecision;

        var inBuff = searingLeft > 0 || raidBuffLeft > 0 || ctx.MedicatedRemainingMs is > 0 and <= 4_000;
        var edCooldown = FrameQuery.Action(ctx.Frame, EnergyDrain.Key)?.CooldownRemainingMs ?? 0;
        var edDumpMs = (long)Math.Round(tune.Ruin4EdDumpMs);
        var demiCd = DemiCooldown(ctx.Frame);
        return ctx.CannotHardcast || inBuff || ctx.FightEnding || ctx.DowntimeImminent
            || demiCd <= 3_000 || edCooldown <= edDumpMs
            || ctx.Gauge is { IsTitanReady: false, IsGarudaReady: false, IsIfritReady: false, Attunement: 0 }
            ? Hit(RuinIV)
            : ResolverResult.NoDecision;
    }

    // 7/8a. 基础填充（群体）：74–93 级三重灾祸三目标合计 360，超过毁荡的 300/310；94 级毁荡升至 400。
    private static ResolverResult AoeFiller(in SummonerContext ctx)
    {
        if (ctx.IsForecastLosslessInstant || !ctx.CanCast)
            return ResolverResult.NoDecision;

        if (!CanCompleteTimedCast(in ctx, Outburst.Key, NormalCastMs))
            return ResolverResult.NoDecision;

        var aoeFiller = ctx.Hits5 >= (ctx.Level is >= RuinIIILevel and < TriDisasterLevel or >= EnhancedPotencyLevel ? 4 : 3);
        return aoeFiller && TryReadyResolvedAny(ctx.Frame, Outburst, ctx.NativeTarget, ctx.Forecast, out _)
            ? Hit(Outburst)
            : ResolverResult.NoDecision;
    }

    // 7/8b. 基础填充（单体）：毁灭系；无损瞬发前瞻时仅放行明确 0ms 读条（如毁坏 II），保留对 null 的安全门控。
    private static ResolverResult RuinFiller(in SummonerContext ctx)
    {
        var canRuin = ctx.IsForecastLosslessInstant
            ? FrameQuery.Action(ctx.Frame, Ruin.Key)?.CastTimeMs is 0
            : ctx.CanCast && CanCompleteTimedCast(in ctx, Ruin.Key, NormalCastMs);
        return canRuin && TryReadyResolvedAny(ctx.Frame, Ruin, ctx.NativeTarget, ctx.Forecast, out _)
            ? Hit(Ruin)
            : ResolverResult.NoDecision;
    }

    private static bool CanCompleteTimedCast(in SummonerContext ctx, ActionCatalogKey key, int fallbackCastMs)
    {
        if (ctx.Swift)
            return true;

        var castMs = FrameQuery.Action(ctx.Frame, key)?.CastTimeMs ?? fallbackCastMs;
        if (castMs <= 0)
            return true;

        var rawWindow = Math.Min(ctx.FightRemainingMs, ctx.NextDowntimeInMs);
        if (rawWindow >= long.MaxValue / 2)
            return true;

        var gcdRem = ctx.Forecast ? Math.Max(0, ctx.Frame.ExecutionWindow.GcdRemainingMs ?? 0) : 0;
        return rawWindow - gcdRem > castMs + 150;
    }

    internal static ResolverResult? PickDemiGcd(ICombatFrame frame, int hits5, int hits8, ulong? native, bool forecast)
    {
        if (hits8 >= 3 && Ready(frame, UmbralFlare, native, forecast))
            return Hit(UmbralFlare);
        if (Ready(frame, UmbralImpulse, native, forecast))
            return Hit(UmbralImpulse);

        if (hits8 >= 3 && Ready(frame, BrandOfPurgatory, native, forecast))
            return Hit(BrandOfPurgatory);
        if (Ready(frame, FountainOfFire, native, forecast))
            return Hit(FountainOfFire);

        if (hits5 >= 3 && Ready(frame, AstralFlare, native, forecast))
            return Hit(AstralFlare);
        if (Ready(frame, AstralImpulse, native, forecast))
            return Hit(AstralImpulse);

        return null;
    }

    internal static ResolverResult? PickDemiSummon(ICombatFrame frame, byte level, ulong? native, bool forecast)
    {
        if (level >= SolarBahamutLevel && Ready(frame, SummonSolarBahamut, native, forecast))
            return Hit(SummonSolarBahamut);
        if (level >= SummonPhoenixLevel && Ready(frame, SummonPhoenix, native, forecast))
            return Hit(SummonPhoenix);
        if (level >= SummonBahamutLevel && Ready(frame, SummonBahamut, native, forecast))
            return Hit(SummonBahamut);
        if (level >= DreadwyrmTranceLevel && Ready(frame, DreadwyrmTrance, forecast: forecast))
            return SelfGcd(DreadwyrmTrance);
        if (level >= AetherchargeLevel && Ready(frame, Aethercharge, forecast: forecast))
            return SelfGcd(Aethercharge);
        return null;
    }

    internal static ResolverResult? PickPrimalSummon(ICombatFrame frame, ulong? native, bool forecast, bool preferIfritFirst = false)
    {
        if (preferIfritFirst && TryReadyResolvedAny(frame, SummonRuby, native, forecast, out _))
            return Hit(SummonRuby);
        // 泰坦全瞬发且自带山崩；常规顺序泰坦 -> 迦楼罗 -> 伊弗利特。
        if (TryReadyResolvedAny(frame, SummonTopaz, native, forecast, out _))
            return Hit(SummonTopaz);
        if (TryReadyResolvedAny(frame, SummonEmerald, native, forecast, out _))
            return Hit(SummonEmerald);
        if (TryReadyResolvedAny(frame, SummonRuby, native, forecast, out _))
            return Hit(SummonRuby);
        return null;
    }

    internal static ResolverResult? PickAttunedGemGcd(ICombatFrame frame, byte level, SummonerAttunement type,
        int hits5, bool cannotHardcast, bool swift, ulong? native, bool forecast)
    {
        // 两目标迸裂弱于对应单体。72–73 级绿宝石仪式 220 仍高于三目标迸裂 210。
        var emeraldRiteOnly = type == SummonerAttunement.Garuda && level is >= RiteLevel and < TriDisasterLevel;
        var aoe = hits5 >= (emeraldRiteOnly ? 4 : 3);
        switch (type)
        {
            case SummonerAttunement.Titan:
                if (aoe)
                {
                    if (Ready(frame, TopazCatastrophe, native, forecast)) return Hit(TopazCatastrophe);
                    if (Ready(frame, TopazDisaster, native, forecast)) return Hit(TopazDisaster);
                    if (Ready(frame, TopazOutburst, native, forecast)) return Hit(TopazOutburst);
                }
                if (Ready(frame, TopazRite, native, forecast)) return Hit(TopazRite);
                if (Ready(frame, TopazRuinIII, native, forecast)) return Hit(TopazRuinIII);
                if (Ready(frame, TopazRuinII, native, forecast)) return Hit(TopazRuinII);
                if (Ready(frame, TopazRuin, native, forecast)) return Hit(TopazRuin);
                return null;

            case SummonerAttunement.Garuda:
                if (aoe)
                {
                    if (Ready(frame, EmeraldCatastrophe, native, forecast)) return Hit(EmeraldCatastrophe);
                    if (Ready(frame, EmeraldDisaster, native, forecast)) return Hit(EmeraldDisaster);
                    if (Ready(frame, EmeraldOutburst, native, forecast)) return Hit(EmeraldOutburst);
                }
                if (Ready(frame, EmeraldRite, native, forecast)) return Hit(EmeraldRite);
                if (Ready(frame, EmeraldRuinIII, native, forecast)) return Hit(EmeraldRuinIII);
                if (Ready(frame, EmeraldRuinII, native, forecast)) return Hit(EmeraldRuinII);
                if (Ready(frame, EmeraldRuin, native, forecast)) return Hit(EmeraldRuin);
                return null;

            case SummonerAttunement.Ifrit:
                if (cannotHardcast && !swift)
                {
                    if (Ready(frame, RuinIV, native, forecast))
                        return Hit(RuinIV);
                    return null;
                }
                if (aoe)
                {
                    if (Ready(frame, RubyCatastrophe, native, forecast)) return Hit(RubyCatastrophe);
                    if (Ready(frame, RubyDisaster, native, forecast)) return Hit(RubyDisaster);
                    if (Ready(frame, RubyOutburst, native, forecast)) return Hit(RubyOutburst);
                }
                if (Ready(frame, RubyRite, native, forecast)) return Hit(RubyRite);
                if (Ready(frame, RubyRuinIII, native, forecast)) return Hit(RubyRuinIII);
                if (Ready(frame, RubyRuinII, native, forecast)) return Hit(RubyRuinII);
                if (Ready(frame, RubyRuin, native, forecast)) return Hit(RubyRuin);
                return null;

            default:
                return null;
        }
    }

    internal static bool CanUseCrimsonCyclone(ICombatFrame frame, EntitySnapshot target, SummonerGauge gauge,
        ulong? native, bool forecast, bool moving, ICallbackContext? context)
    {
        if (frame.IsProactiveAttack
            || frame.WorldHints.IsDashSafe == false
            || frame.WorldHints.ImminentSpecialMode == WorldSpecialMode.NoMovement
            || !SettingQuery.ReadBoolOrDefault(context, SummonerSettings.AutoCrimsonCyclone, true))
            return false;

        if (moving && SettingQuery.ReadBoolOrDefault(context, SummonerSettings.HoldCrimsonCycloneWhileMoving, true))
        {
            var urgentProcMs = (long)Math.Round(SummonerTuning.Active.UrgentProcMs);
            var urgentAttunementMs = (long)Math.Round(SummonerTuning.Active.UrgentAttunementMs);
            var ifritFavorLeft = Remaining(frame, IfritsFavorStatus);
            var urgent = (ifritFavorLeft > 0 && ifritFavorLeft <= urgentProcMs)
                || (gauge.Attunement > 0 && gauge.AttunementType == SummonerAttunement.Ifrit
                    && gauge.AttunementRemainingMs > 0 && gauge.AttunementRemainingMs <= urgentAttunementMs);
            if (!urgent)
                return false;
        }

        if (SettingQuery.ReadBoolOrDefault(context, SummonerSettings.CrimsonCycloneMeleeOnly, false)
            && !CanReachMelee(frame, target))
            return false;

        if (!DamageDashRangeGuard.Allows(frame, FrameQuery.HitboxDistanceYalms(frame.Player, target)))
            return false;

        return TargetQuery.CanReach(frame, CrimsonCyclone.Key, target.ObjectId,
                FrameQuery.HitboxDistanceYalms(frame.Player, target) is not > AttackRange)
            && Ready(frame, CrimsonCyclone, native, forecast);
    }
}
