using AEAssist4.ACR.Common;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Jobs.Machinist;
using static AEAssist.ACR.MachinistAI.MachinistPolicy;

namespace AEAssist.ACR.MachinistAI;

/// <summary>机工士 GCD 分层优先级规则表（自顶向下静态求值，热路径零堆分配）。</summary>
internal static class MachinistGcdRules
{
    private static readonly PriorityPhaseGuard<MachinistContext> CanEvaluateOverheat =
        static (in MachinistContext ctx) =>
            ctx.CanEvaluateAttackGcd && ctx.IsOverheated && (ctx.Forecast || !ctx.IsLastOverheatStackSpent);

    private static readonly PriorityPhaseGuard<MachinistContext> CanEvaluateAttack =
        static (in MachinistContext ctx) =>
            ctx.CanEvaluateAttackGcd && (ctx.Forecast || !ctx.HyperchargePending);

    /// <summary>过热阶段烈焰弹与自动弩优先级规则表。</summary>
    public static readonly PriorityRule<MachinistContext>[] OverheatBlazingRules =
    [
        new("mch.gcd.overheat", OverheatRule),
    ];

    /// <summary>机械师三大件与全金属爆发优先级规则表。</summary>
    public static readonly PriorityRule<MachinistContext>[] MajorToolRules =
    [
        new("mch.gcd.full-metal", FullMetalRule),
        new("mch.gcd.combo-save", ComboSaveRule),
        new("mch.gcd.full-metal-before-drill", FullMetalBeforeDrillRule),
        new("mch.gcd.tool", ToolRule),
    ];

    /// <summary>常规连击与扇形群攻优先级规则表。</summary>
    public static readonly PriorityRule<MachinistContext>[] ComboAndAoeRules =
    [
        new("mch.gcd.spread", SpreadRule),
        new("mch.gcd.filler", FillerRule),
    ];

    /// <summary>自顶向下分阶段求值的 GCD 优先级阶段表。</summary>
    internal static readonly PriorityPhase<MachinistContext>[] Phases =
    [
        PriorityPhase<MachinistContext>.Rule("mch.gcd.channel-guard", ChannelGuardRule),
        PriorityPhase<MachinistContext>.Table(CanEvaluateOverheat, OverheatBlazingRules),
        PriorityPhase<MachinistContext>.Table(CanEvaluateAttack, MajorToolRules),
        PriorityPhase<MachinistContext>.Table(CanEvaluateAttack, ComboAndAoeRules),
    ];

    /// <summary>按优先级阶段评估机工士 GCD 动作，并返回命中规则 ID。</summary>
    public static ResolverResult Evaluate(in MachinistContext ctx, out string? matchedRuleId) =>
        PriorityChain.EvaluatePhases<MachinistContext>(Phases, in ctx, out matchedRuleId);

    private static ResolverResult ChannelGuardRule(in MachinistContext ctx) =>
        ChannelGuard.HoldIfChannelingOrStarting(ctx.Frame, ChannelGuard.MachinistFlamethrowerStatus, FlamethrowerKey)
        ?? ResolverResult.NoDecision;

    private static ResolverResult OverheatRule(in MachinistContext ctx) =>
        PickOverheatGcd(in ctx, ctx.ForecastMs) is { } heatGcd
            ? IntentBuild.Gcd(heatGcd.Key)
            : ResolverResult.NoDecision;

    private const uint MedicatedStatusId = 49;

    // 全金属预备允许先开空气锚／飞锯的复唱，满层钻头也先消耗；最后一层留作野火第六发。
    // 团辅或爆发药仅剩 <= 2 个 GCD 时立即抢打全金属爆发（900p 必暴直），防止掉出增伤尾窗。
    private static ResolverResult FullMetalRule(in MachinistContext ctx)
    {
        if (!ctx.FullMetal || ctx.HoldFullMetalForSupport)
            return ResolverResult.NoDecision;

        var window = ctx.Frame.ExecutionWindow;
        var raidBuffMs = ctx.SupportWindow.RaidBuffRemainingMs;
        var medicatedMs = FrameQuery.OwnedStatusRemaining(ctx.Frame, ctx.Frame.Player.ObjectId, MedicatedStatusId) ?? 0;
        var tailWindowMs = ctx.NextGcdMs + 2 * ctx.NormalGcdMs;
        var buffTailSqueeze = (raidBuffMs > ctx.NextGcdMs && raidBuffMs <= tailWindowMs)
            || (medicatedMs > ctx.NextGcdMs && medicatedMs <= tailWindowMs);
        return ctx.Coverage.IsPack || ctx.EndDumpFullMetal || buffTailSqueeze
            || !CanDeferFullMetal(in window, ctx.FullMetalRemainingMs, ctx.NextGcdMs)
            ? IntentBuild.Gcd(MachinistActions.FullMetal.Key)
            : ResolverResult.NoDecision;
    }

    private static ResolverResult ComboSaveRule(in MachinistContext ctx) =>
        !ctx.Coverage.IsPack && !ctx.EffectiveReassembled && ctx.FillerReady && ctx.Filler is { } filler
        && ComboExpiresBy(ctx.Frame, ctx.ComboDeadlineMs)
            ? IntentBuild.Gcd(filler.Key)
            : ResolverResult.NoDecision;

    private static ActionCatalogEntry? ResolveTool(in MachinistContext ctx)
    {
        var tool = PickTool(in ctx, ctx.ForecastMs, ctx.EffectiveReassembled);
        // 飞锯后仍有连击第三段时，只允许挪动无独立复唱的掘地。预测与实际选招共用此判断。
        if (tool == MachinistActions.Excavator && !ctx.Coverage.IsPack && !ctx.EffectiveReassembled && !ctx.FullMetal
            && ctx.FillerReady && ctx.Filler == MachinistActions.Clean
            && CanFinishComboBeforeExcavator(in ctx))
            return null;
        return tool;
    }

    private static ResolverResult FullMetalBeforeDrillRule(in MachinistContext ctx)
    {
        if (!ctx.FullMetal || ctx.HoldFullMetalForSupport)
            return ResolverResult.NoDecision;

        var tool = ResolveTool(in ctx);
        return tool is null || (tool == MachinistActions.Drill && !ctx.EffectiveReassembled
            && FrameQuery.Action(ctx.Frame, MachinistActions.Drill.Key)?.CurrentCharges is not >= 2)
            ? IntentBuild.Gcd(MachinistActions.FullMetal.Key)
            : ResolverResult.NoDecision;
    }

    private static ResolverResult ToolRule(in MachinistContext ctx) =>
        ResolveTool(in ctx) is { } tool
            ? IntentBuild.Gcd(tool.Key)
            : ResolverResult.NoDecision;

    private static ResolverResult SpreadRule(in MachinistContext ctx)
    {
        if (!ctx.Coverage.IsPack || !CanUseSpread(ctx.Frame, ctx.EffectiveReassembled))
            return ResolverResult.NoDecision;

        var target = ctx.Attack.Target;
        return TargetQuery.CanReach(ctx.Frame, MachinistActions.Spread.Key, in target, MachinistJobFacts.AoeRangeYalms)
            && ReadyForGcd(ctx.Frame, MachinistActions.Spread, ctx.Attack.NativeTarget, ctx.ForecastMs)
            ? IntentBuild.Gcd(MachinistActions.Spread.Key)
            : ResolverResult.NoDecision;
    }

    private static ResolverResult FillerRule(in MachinistContext ctx)
    {
        if ((!ctx.Forecast && ctx.ReassemblePending) || !ctx.FillerReady || ctx.Filler is not { } filler)
            return ResolverResult.NoDecision;

        // 群攻覆盖变化后，只有能在整备到期前打出工具技时才延后填充。
        var toolDeadlineMs = ctx.ReassembleRemainingMs - ctx.TimingMarginMs;
        if (ctx.Frame.Encounter.InCombat == true && toolDeadlineMs > ctx.NextGcdMs
            && PickTool(in ctx, toolDeadlineMs, reassembled: true) is { } upcomingTool
            && FrameQuery.Action(ctx.Frame, upcomingTool.Key)?.CooldownRemainingMs is > 0)
        {
            return ResolverResult.NoDecision;
        }

        return IntentBuild.Gcd(filler.Key);
    }
}
