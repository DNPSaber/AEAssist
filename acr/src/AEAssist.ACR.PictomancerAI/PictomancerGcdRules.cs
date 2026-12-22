using AEAssist4.ACR.Common;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Jobs.Pictomancer;
using static AEAssist.ACR.PictomancerAI.PictomancerPolicy;
using static AEAssist4.Jobs.Pictomancer.PictomancerActions;
using static AEAssist4.Jobs.Pictomancer.PictomancerJobFacts;

namespace AEAssist.ACR.PictomancerAI;

/// <summary>绘灵法师 GCD 分层优先级规则表（自顶向下静态求值，热路径零堆分配）。</summary>
internal static class PictomancerGcdRules
{
    /// <summary>战前与拉怪阶段 GCD 优先级规则表。</summary>
    public static readonly PriorityRule<PictomancerContext>[] PrecombatRules =
    [
        new("pct.gcd.precombat-combat-opening", PrecombatCombatOpening),
        new("pct.gcd.precombat-paint", PrecombatPaint),
        new("pct.gcd.precombat-opening", PrecombatOpening),
    ];

    /// <summary>战中停机（无有效可攻击目标）画布预绘规则表。</summary>
    public static readonly PriorityRule<PictomancerContext>[] DowntimeRules =
    [
        new("pct.gcd.downtime-landscape", DowntimeLandscape),
        new("pct.gcd.downtime-creature", DowntimeCreature),
        new("pct.gcd.downtime-weapon", DowntimeWeapon),
    ];

    /// <summary>临期预备技能抢救规则表。</summary>
    public static readonly PriorityRule<PictomancerContext>[] UrgentProcRules =
    [
        new("pct.gcd.urgent-prism", UrgentPrism),
        new("pct.gcd.urgent-rainbow", UrgentRainbow),
    ];

    /// <summary>星空窗口内 GCD 优先级规则表。</summary>
    public static readonly PriorityRule<PictomancerContext>[] StarryRules =
    [
        new("pct.gcd.starry-rainbow", StarryRainbow),
        new("pct.gcd.starry-instant-opener", StarryInstantOpener),
        new("pct.gcd.starry-burst-hammer", StarryBurstHammer),
        new("pct.gcd.starry-potion-hammer", StarryPotionHammer),
        new("pct.gcd.starry-prism-early", StarryPrismEarly),
        new("pct.gcd.starry-swift-rainbow-finisher", SwiftRainbowFinisher),
        new("pct.gcd.starry-aoe-holy", StarryAoeHoly),
        new("pct.gcd.starry-comet", StarryComet),
        new("pct.gcd.starry-subtractive-filler", StarrySubtractiveFiller),
        new("pct.gcd.starry-prism", StarryPrism),
        new("pct.gcd.starry-moving-hammer", StarryMovingHammer),
        new("pct.gcd.starry-accelerated-holy", StarryAcceleratedHoly),
        new("pct.gcd.starry-accelerated-filler", StarryAcceleratedFiller),
        new("pct.gcd.starry-hammer", StarryHammer),
        new("pct.gcd.starry-holy", StarryHoly),
        new("pct.gcd.starry-filler", StarryFiller),
    ];

    /// <summary>常规战斗阶段 GCD 优先级规则表。</summary>
    public static readonly PriorityRule<PictomancerContext>[] Rules =
    [
        new("pct.gcd.prism", PrismRule),
        new("pct.gcd.rainbow", RainbowRule),
        new("pct.gcd.swift-rainbow-finisher", SwiftRainbowFinisher),
        new("pct.gcd.comet", CometRule),
        new("pct.gcd.cap-creature-paint", CapCreaturePaint),
        new("pct.gcd.urgent-hammer", UrgentHammer),
        new("pct.gcd.paint-landscape", PaintLandscape),
        new("pct.gcd.paint-creature", PaintCreature),
        new("pct.gcd.paint-weapon", PaintWeapon),
        new("pct.gcd.paint-landscape-wait-ally", PaintLandscapeWaitAlly),
        new("pct.gcd.hammer", HammerRule),
        new("pct.gcd.holy", HolyRule),
        new("pct.gcd.filler", FillerRule),
    ];

    private static readonly PriorityPhase<PictomancerContext>[] Phases =
    [
        PriorityPhase<PictomancerContext>.Table(
            static (in PictomancerContext ctx) => ctx.IsPrecombat && !ctx.IsCountdown,
            PrecombatRules),
        PriorityPhase<PictomancerContext>.Table(
            static (in PictomancerContext ctx) => !ctx.IsPrecombat && !ctx.HasTarget && ctx.CanPaint,
            DowntimeRules),
        PriorityPhase<PictomancerContext>.Table(
            static (in PictomancerContext ctx) => !ctx.IsPrecombat && ctx.HasTarget,
            UrgentProcRules),
        PriorityPhase<PictomancerContext>.Table(
            static (in PictomancerContext ctx) => !ctx.IsPrecombat && ctx.HasTarget && ctx.StarryLeft > 0,
            StarryRules),
        PriorityPhase<PictomancerContext>.Table(
            static (in PictomancerContext ctx) => !ctx.IsPrecombat && ctx.HasTarget && ctx.StarryLeft <= 0 && !ctx.StarryPending,
            Rules),
    ];

    /// <summary>在给定单帧上下文中评估 GCD 动作，并返回命中规则 ID。</summary>
    public static ResolverResult Evaluate(in PictomancerContext ctx, out string? matchedRuleId)
    {
        if ((!ctx.Forecast && !ctx.Frame.ExecutionWindow.CanSubmitGcd) || !ctx.HasState)
        {
            matchedRuleId = null;
            return ResolverResult.NoDecision;
        }

        return PriorityChain.EvaluatePhases<PictomancerContext>(Phases, in ctx, out matchedRuleId);
    }

    // 队友已开怪时，能打到就先参战，空画布随后由战斗循环处理。
    private static ResolverResult PrecombatCombatOpening(in PictomancerContext ctx) =>
        ctx.PrecombatHasTarget && ctx.PrecombatTargetInCombat
            ? OpeningAttack(ctx.Frame, ctx.Level, ctx.Gauge, ctx.Target, ctx.NativeTarget)
            : ResolverResult.NoDecision;

    // 战前对自身补画（零伤害画布即使开启 AoeDisabled 也允许绘制；脱战时画作为瞬发，允许移动中补画）。
    private static ResolverResult PrecombatPaint(in PictomancerContext ctx)
    {
        if (ctx.Frame.Encounter.DutyState == DutyState.Complete
            || ctx.Frame.Encounter.IsBetweenAreas == true
            || !SettingQuery.ReadBoolOrDefault(ctx.ResolverContext, PictomancerSettings.AutoPaint, true))
            return ResolverResult.NoDecision;

        if (CreatureMotif(ctx.Gauge, ctx.Level) is { } creature
            && CanPrecombatPaint(in ctx, creature)
            && Ready(ctx.Frame, creature))
            return Paint(creature);
        if ((ctx.Gauge.CanvasFlags & PictomancerCanvasFlags.Weapon) == 0
            && CanPrecombatPaint(in ctx, HammerMotif)
            && Ready(ctx.Frame, HammerMotif))
            return Paint(HammerMotif);
        if (!ctx.Frame.BurstDisabled
            && (ctx.Gauge.CanvasFlags & PictomancerCanvasFlags.Landscape) == 0
            && CanPrecombatPaint(in ctx, StarrySkyMotif)
            && Ready(ctx.Frame, StarrySkyMotif))
            return Paint(StarrySkyMotif);

        return ResolverResult.NoDecision;
    }

    // 绘灵法师脱战时所有画作均为瞬发（0ms 咏唱），允许移动中直接补画；
    // 仅当战斗状态未知且帧上明确报告存在读条时长时，才回退至常规读条门控。
    private static bool CanPrecombatPaint(in PictomancerContext ctx, ActionCatalogEntry motif) =>
        ctx.Frame.Encounter.InCombat == false
        || FrameQuery.Action(ctx.Frame, motif.Key)?.CastTimeMs is <= 0
        || ctx.CanPaint;

    private static ResolverResult PrecombatOpening(in PictomancerContext ctx) =>
        ctx.PrecombatHasTarget && !ctx.PrecombatTargetInCombat
            ? OpeningAttack(ctx.Frame, ctx.Level, ctx.Gauge, ctx.Target, ctx.NativeTarget)
            : ResolverResult.NoDecision;

    // 停机阶段优先补下一次能兑现的画，不消耗当前画布。
    private static ResolverResult DowntimeLandscape(in PictomancerContext ctx) =>
        !ctx.Frame.BurstDisabled && ctx.LandscapeMissing && ctx.StarryLeft == 0
        && ctx.FightRemainingMs >= 14_000 && ctx.RawStarryCd + MotifRecastMs <= ctx.FightRemainingMs
        && Ready(ctx.Frame, StarrySkyMotif, forecast: ctx.Forecast)
            ? Paint(StarrySkyMotif)
            : ResolverResult.NoDecision;

    private static ResolverResult DowntimeCreature(in PictomancerContext ctx) =>
        ctx.CreatureMotif is { } downtimeMotif && ctx.FightRemainingMs >= 5_000
        && Ready(ctx.Frame, downtimeMotif, forecast: ctx.Forecast)
            ? Paint(downtimeMotif)
            : ResolverResult.NoDecision;

    private static ResolverResult DowntimeWeapon(in PictomancerContext ctx) =>
        ctx.WeaponMissing && ctx.HammerLeft == 0 && ctx.FightRemainingMs >= 8_000
        && Ready(ctx.Frame, HammerMotif, forecast: ctx.Forecast)
            ? Paint(HammerMotif)
            : ResolverResult.NoDecision;

    private static ResolverResult UrgentPrism(in PictomancerContext ctx) =>
        Remaining(ctx.Frame, PrismReady) is > 0 and var rem
        && rem <= (long)Math.Round(PictomancerTuning.Active.UrgentProcMs)
        && ctx.IsPrismReady
            ? Hit(Prism)
            : ResolverResult.NoDecision;

    private static ResolverResult UrgentRainbow(in PictomancerContext ctx) =>
        Remaining(ctx.Frame, RainbowReady) is > 0 and var rem
        && rem <= (long)Math.Round(PictomancerTuning.Active.UrgentProcMs)
        && ctx.IsRainbowReady
            ? Hit(Rainbow)
            : ResolverResult.NoDecision;

    // 幻景耗尽后立即打瞬发彩虹和重锤，让短复唱占据团辅的后半段。
    private static ResolverResult StarryRainbow(in PictomancerContext ctx) =>
        ctx.IsRainbowReady ? Hit(Rainbow) : ResolverResult.NoDecision;

    // 未满 100 级（没有天星棱光的瞬发窗口）时，星空内先用已预备的重锤或白圣把减色混合插进去：
    // 加速读条后的剩余 GCD 窗口按宿主安全余量插不进能力技，继续硬读普通三色会让五层幻景整段空转。
    private static ResolverResult StarryInstantOpener(in PictomancerContext ctx)
    {
        if (!ctx.NeedsStarryPaletteWeave)
            return ResolverResult.NoDecision;
        if (ctx.Hammer is { } hammer)
            return Hit(hammer);
        if (ctx.IsHolyReady)
            return Hit(Holy);
        // 能力技插槽还开着：让出 GCD 队列，让减色混合先插进去；
        // GCD 已进排队窗口但还没转好：先不排普通三色，等它转好让空闲减色混合插在下一个 GCD 前。
        return ctx.Frame.ExecutionWindow.CanSubmitOgcd || ctx.Frame.ExecutionWindow.GcdRemainingMs is > 0
            ? ResolverResult.StopLane
            : ResolverResult.NoDecision;
    }

    // 星空内通常先消耗加速层；若再打一发加速魔法就会掉锤，先保住剩余锤击。
    private static ResolverResult StarryBurstHammer(in PictomancerContext ctx)
    {
        if (ctx.Hammer is not { } burstHammer)
            return ResolverResult.NoDecision;

        var followUps = ctx.Level < HammerComboLevel || burstHammer == Polish ? 0 : burstHammer == Brush ? 1 : 2;
        var delayMs = NormalRecastMs * HyperphantasiaSpeed + followUps * NormalRecastMs;
        return !ctx.IsAccelerated || ctx.HammerLeft <= delayMs
            ? Hit(burstHammer)
            : ResolverResult.NoDecision;
    }

    // 星空内爆发药待饮且尚未进减色时，用不消耗幻景层数的重锤（2.5s 复唱）打开爆发药 + 减色双插窗口。
    private static ResolverResult StarryPotionHammer(in PictomancerContext ctx) =>
        ctx.WantsPotionWeaveWindow && !ctx.HasSubtracting && ctx.Hammer is { } potionHammer
            ? Hit(potionHammer)
            : ResolverResult.NoDecision;

    private static ResolverResult StarryPrismEarly(in PictomancerContext ctx) =>
        ctx.IsPrismReady
        && !(ctx.IsCometReady && ctx.WantsPotionWeaveWindow)
        && (Remaining(ctx.Frame, PrismReady) <= SubtractiveRecastMs
            || !ctx.HasSubtracting
            || PictomancerTuning.Active.PrismBeforeSubtractiveInStarry >= 0.5)
            ? Hit(Prism)
            : ResolverResult.NoDecision;

    // 终战或长停手前最后 1 个 GCD：即刻瞬发彩虹点滴（1000p，不依赖 RainbowReady）。
    private static ResolverResult SwiftRainbowFinisher(in PictomancerContext ctx) =>
        ctx.HasSwift
        && ctx.IsFinalGcdForSwiftRainbow
        && Ready(ctx.Frame, Rainbow, ctx.NativeTarget, ctx.Forecast)
            ? Hit(Rainbow)
            : ResolverResult.NoDecision;

    private static ResolverResult StarryAoeHoly(in PictomancerContext ctx) =>
        ctx.Aoe && ctx.IsAccelerated && ctx.IsHolyReady && (!ctx.HasSubtracting || ctx.Gauge.Paint >= 2)
            ? Hit(Holy)
            : ResolverResult.NoDecision;

    private static ResolverResult StarryComet(in PictomancerContext ctx) =>
        ctx.IsCometReady && (!ctx.HasSubtracting
            || ctx.IsFinishingSubtractive && ctx.Gauge.Paint == PaintCap
            || !ctx.ReadyFiller
            || PictomancerMicroRollout.ShouldUseCometEarlyInStarry(in ctx))
            ? Hit(Comet)
            : ResolverResult.NoDecision;

    private static ResolverResult StarrySubtractiveFiller(in PictomancerContext ctx) =>
        ctx.HasSubtracting && ctx.ReadyFiller ? Hit(ctx.Filler) : ResolverResult.NoDecision;

    private static ResolverResult StarryPrism(in PictomancerContext ctx) =>
        ctx.IsPrismReady ? Hit(Prism) : ResolverResult.NoDecision;

    // 星空加速期移动且无即刻时，优先打不消耗幻景层数的瞬发重锤保住高威加速魔法。
    private static ResolverResult StarryMovingHammer(in PictomancerContext ctx) =>
        PictomancerTuning.Active.LongMoveInstantThreshold >= 0.5
        && ctx.IsAccelerated && ctx.CannotHardcast && !ctx.HasSwift && ctx.Hammer is { } movingHammer
            ? Hit(movingHammer)
            : ResolverResult.NoDecision;

    private static ResolverResult StarryAcceleratedHoly(in PictomancerContext ctx) =>
        ctx.IsAccelerated && ctx.IsHolyReady && (ctx.Cleave2 || ctx.CannotHardcast && !ctx.HasSwift)
            ? Hit(Holy)
            : ResolverResult.NoDecision;

    private static ResolverResult StarryAcceleratedFiller(in PictomancerContext ctx) =>
        ctx.IsAccelerated && !ctx.PalettePending && ctx.ReadyFiller ? Hit(ctx.Filler) : ResolverResult.NoDecision;

    private static ResolverResult StarryHammer(in PictomancerContext ctx) =>
        ctx.Hammer is { } instantHammer ? Hit(instantHammer) : ResolverResult.NoDecision;

    private static ResolverResult StarryHoly(in PictomancerContext ctx) =>
        ctx.IsHolyReady && (ctx.Cleave2 || ctx.CannotHardcast && !ctx.HasSwift || ctx.Filler != Blue && ctx.Filler != AreaBlue)
            ? Hit(Holy)
            : ResolverResult.NoDecision;

    private static ResolverResult StarryFiller(in PictomancerContext ctx) =>
        !ctx.PalettePending && ctx.ReadyFiller ? Hit(ctx.Filler) : ResolverResult.NoDecision;

    private static ResolverResult PrismRule(in PictomancerContext ctx) =>
        ctx.IsPrismReady ? Hit(Prism) : ResolverResult.NoDecision;

    private static ResolverResult RainbowRule(in PictomancerContext ctx) =>
        ctx.IsRainbowReady ? Hit(Rainbow) : ResolverResult.NoDecision;

    private static ResolverResult CometRule(in PictomancerContext ctx) =>
        ctx.IsCometReady && (ctx.WaitForAllyStarry || ctx.FightEnding || ctx.RaidBuffEnding || ctx.MedicatedEnding || ctx.PaletteCapping
            || (ctx.CannotHardcast || !ctx.ReserveComet || ctx.InHighBuff || (ctx.MedicatedLeft > 0 && !ctx.ReserveComet) || ctx.Cleave2 && ctx.Gauge.Paint == PaintCap)
            && (!ctx.HasSubtracting || ctx.CannotHardcast || ctx.Gauge.Paint == PaintCap || ctx.Gauge.Palette >= PaletteCost))
            ? Hit(Comet)
            : ResolverResult.NoDecision;

    private static ResolverResult CapCreaturePaint(in PictomancerContext ctx) =>
        ctx.CanPaint && !ctx.FightEnding && !ctx.HoldPaintBeforeDowntime && !ctx.HoldDungeonBurst && !ctx.CannotHardcast && !ctx.HammerUrgent
        && ctx.CreatureMotif is { } capCreature
        && ctx.FightRemainingMs >= 5_000 && Ready(ctx.Frame, capCreature, forecast: ctx.Forecast)
        && PictomancerMicroRollout.CanPaintCreatureCapSafely(in ctx)
            ? Paint(capCreature)
            : ResolverResult.NoDecision;

    private static ResolverResult UrgentHammer(in PictomancerContext ctx) =>
        ctx.Hammer is { } urgentHammer && (ctx.WaitForAllyStarry || ctx.FightEnding || ctx.CannotHardcast || ctx.HammerUrgent || ctx.Aoe
            || ctx.FillerHammer || (ctx.InHighBuff || ctx.MedicatedEnding) && !ctx.ReserveWeapon)
            ? Hit(urgentHammer)
            : ResolverResult.NoDecision;

    private static ResolverResult PaintLandscape(in PictomancerContext ctx) =>
        ctx.CanPaint && !ctx.FightEnding && !ctx.HoldDungeonBurst
        && !ctx.WaitForAllyStarry && ctx.PrepareLandscape
        && (ctx.StarryCd <= (long)Math.Round(PictomancerTuning.Active.StarryLeadMs) || !ctx.HasSubtracting)
            ? Paint(StarrySkyMotif)
            : ResolverResult.NoDecision;

    private static ResolverResult PaintCreature(in PictomancerContext ctx) =>
        ctx.CanPaint && !ctx.HoldPaintBeforeDowntime && !ctx.HoldDungeonBurst
        && ctx.CreatureMotif is { } creature && ctx.FightRemainingMs >= 5_000
        && Ready(ctx.Frame, creature, forecast: ctx.Forecast)
        && (ctx.CanFinishCreaturePortraitInFightEnd
            || (!ctx.FightEnding
                && ShouldPaintCreature(ctx.Frame, ctx.Gauge, ctx.Level, ctx.RawStarryCd, ctx.StarryCd, ctx.Aoe, ctx.HasSubtracting, ctx.IsOpening)))
            ? Paint(creature)
            : ResolverResult.NoDecision;

    private static ResolverResult PaintWeapon(in PictomancerContext ctx) =>
        ctx.CanPaint && !ctx.FightEnding && !ctx.HoldPaintBeforeDowntime && !ctx.HoldDungeonBurst
        && ctx.WeaponMissing && ctx.HammerLeft == 0 && ctx.FightRemainingMs >= 8_000
        && Ready(ctx.Frame, HammerMotif, forecast: ctx.Forecast)
        && (ctx.ReserveWeapon || ctx.WaitForAllyStarry || ctx.Aoe || ctx.FillerHammer
            || ctx.Frame.BurstDisabled
            || (ctx.CannotHardcast && ctx.HasSwift && (PictomancerTuning.Active.LongMoveInstantThreshold < 0.5 || Ready(ctx.Frame, HammerMuse)))
            || ctx.Level < HammerComboLevel && !ctx.HasSubtracting)
            ? Paint(HammerMotif)
            : ResolverResult.NoDecision;

    private static ResolverResult PaintLandscapeWaitAlly(in PictomancerContext ctx) =>
        ctx.CanPaint && !ctx.FightEnding && !ctx.HoldPaintBeforeDowntime && !ctx.HoldDungeonBurst
        && ctx.WaitForAllyStarry && ctx.PrepareLandscape && !ctx.HasSubtracting
            ? Paint(StarrySkyMotif)
            : ResolverResult.NoDecision;

    private static ResolverResult HammerRule(in PictomancerContext ctx) =>
        ctx.Hammer is { } availableHammer && !ctx.HasSubtracting && !ctx.ReserveWeapon
            ? Hit(availableHammer)
            : ResolverResult.NoDecision;

    private static ResolverResult HolyRule(in PictomancerContext ctx)
    {
        if (!ctx.IsHolyReady)
            return ResolverResult.NoDecision;

        var fillerCastMs = FrameQuery.Action(ctx.Frame, ctx.Filler.Key)?.CastTimeMs ?? 0;
        var windowRemMs = ctx.EffectiveWindowRemainingMs;
        var windowClip = windowRemMs < long.MaxValue / 2 && fillerCastMs > 0 && fillerCastMs >= windowRemMs - 200;
        var paintWouldOvercap = ctx.Cleave2 && ctx.Gauge.Paint == PaintCap && (ctx.Filler == Blue || ctx.Filler == AreaBlue
            || ctx.Filler == Magenta || ctx.Filler == AreaMagenta);

        return paintWouldOvercap || (ctx.CannotHardcast && !ctx.HasSwift)
            || ctx.NeedsInstantWeaveForHighSpeed
            || ctx.Aoe && (ctx.Gauge.Paint >= 2 || !ctx.HasSubtracting)
            || ctx.Cleave2 && !ctx.HasSubtracting && (ctx.Gauge.Paint >= 2 || ctx.Gauge.Palette < PaletteCost)
            || windowClip || ctx.FightRemainingMs <= 3_500
            ? Hit(Holy)
            : ResolverResult.NoDecision;
    }

    private static ResolverResult FillerRule(in PictomancerContext ctx) =>
        !ctx.PalettePending && ctx.ReadyFiller ? Hit(ctx.Filler) : ResolverResult.NoDecision;

    private static ResolverResult OpeningAttack(
        ICombatFrame frame, byte level, PictomancerGauge gauge, in EntitySnapshot target, ulong? native)
    {
        var targetId = target.ObjectId;
        var withinAttackRange = FrameQuery.HitboxDistanceYalms(frame.Player, target) is <= AttackRange;

        if (Remaining(frame, PrismReady) > 0 && CanHit(frame, Prism, targetId, native, withinAttackRange))
            return Hit(Prism);

        if (HammerSpell(frame, level, Remaining(frame, Hammer), native, forecast: false) is { } hammer
            && CanHit(frame, hammer, targetId, native, withinAttackRange))
            return Hit(hammer);

        var aoe = CircleHits(frame, target, null) >= 3;
        var color = Color(frame, level, aoe, subtracting: HasStatus(frame, Subtractive));
        if ((!FrameQuery.CannotHardcast(frame) || Remaining(frame, Swift) > 0)
            && CanHit(frame, color, targetId, native, withinAttackRange))
            return Hit(color);

        var pigment = HasStatus(frame, Monochrome) ? Comet : Holy;
        if (gauge.Paint > 0 && CanHit(frame, pigment, targetId, native, withinAttackRange))
            return Hit(pigment);
        if (Remaining(frame, RainbowReady) > 0 && CanHit(frame, Rainbow, targetId, native, withinAttackRange))
            return Hit(Rainbow);

        return ResolverResult.NoDecision;
    }

    private static bool CanHit(ICombatFrame frame, in ActionCatalogEntry action, ulong targetId, ulong? native, bool withinAttackRange) =>
        Ready(frame, action, native)
        && TargetQuery.CanReach(frame, action.Key, targetId, withinAttackRange);
}
