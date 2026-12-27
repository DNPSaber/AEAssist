namespace AEAssist4.CombatRoutine.Tests.Collaboration.Coverage;

/// <summary>
/// 黑魔 B02a 样本的覆盖声明与变体名：每个机会在运行前声明要触发的条件、应观察结果与禁止结果，
/// 并明确哪些机会当前代码可证明、哪些只能作为未验证门槛留给 B04/B11/B12。
/// </summary>
public static class BlmCoverageExpectations
{
    public const int Seed = 1;

    // ── 角色机动分支：真实 PlannedInstant 多 GCD 移动提示 → 三连咏唱 ──
    public const string CaseMobilityProduction = "blm-mobility-production";
    public const string CaseMobilityDirect = "blm-mobility-direct";
    public const string OpportunityMobility = "blm.mobility.multi-gcd-triplecast";
    public const string OpportunityMobilityDirect = "blm.mobility.multi-gcd-triplecast.direct";

    // ── 保守门控 / 无轴未知降级 ──
    public const string CaseConservative = "blm-conservative-production";
    public const string OpportunityConservative = "blm.unknown.live-mechanics-conservative";
    public const string CaseNoAxis = "blm-no-axis";
    public const string OpportunityNoAxis = "blm.unknown.no-axis-conservative";

    // ── 有/无完整移动先验：放宽 / 保留 / 撤回 ──
    public const string CasePlanCoverage = "blm-reserve-plan-coverage";
    public const string OpportunityRelax = "blm.reserve.relax-under-complete-prior";
    public const string OpportunityKeep = "blm.reserve.keep-without-complete-prior";
    public const string OpportunityWithdraw = "blm.reserve.withdraw-rearms";

    // ── 变体名 ──
    public const string VariantProductionSolver = "production-solver";
    public const string VariantDirectInjected = "direct-injected";
    public const string VariantSyntheticOnly = "synthetic-only";
    public const string VariantRevokedBranch = "revoked-branch";
    public const string VariantHintsRemoved = "hints-removed";
    public const string VariantDummyTarget = "dummy-target";
    public const string VariantNoAxis = "no-axis-no-prior";
    public const string VariantRelax = "relax-all-downtime";
    public const string VariantKeep = "keep-partial-prior";
    public const string VariantWithdraw = "withdraw-prior";

    // 结果令牌（写进观察结果，供禁止结果与报告对照）。
    public const string ResultTriplecast = "triplecast";
    public const string ResultSwiftcast = "swiftcast";
    public const string ResultNoDecision = "no-decision";
    public const string ResultConservativeBlocked = "conservative-reserve-blocked";
    public const string ResultConservativeReleased = "conservative-reserve-released";
    public const string ResultConservativeBlockedButGreedySpent = "conservative-reserve-blocked-but-greedy-spent";
    public const string ResultUnknownDegradationHit = "unknown-conservative-degradation-hit";
    public const string ResultUnknownDegradationMissed = "unknown-degradation-missed";
    public const string ResultRelaxed = "plan-all-downtime-relaxed";
    public const string ResultRelaxFailed = "reserve-blocks-still-armed";
    public const string ResultKept = "reserve-blocks-armed-with-demand";
    public const string ResultKeepFailed = "reserve-unexpectedly-unblocked";
    public const string ResultWithdrawRearmed = "withdraw-rearms-conservative-blocks";
    public const string ResultWithdrawLeftRelaxed = "withdraw-left-relaxed";

    /// <summary>当前代码可实际运行并判定的机会（正/负对照）。</summary>
    public static IReadOnlyList<CoverageExpectation> Active { get; } =
    [
        new(CaseMobilityProduction, OpportunityMobility, CoverageObserverKind.ProductionSensedJobConsumption,
            "有效帧 + 玩家移动中 + 生产求解/提示通道给出 PlannedInstant 且移动跨多 GCD 的 CasterMobility + Swiftcast/Triplecast 就绪 + 无现成无损瞬发",
            ResultTriplecast,
            [ResultSwiftcast]),
        new(CaseMobilityDirect, OpportunityMobilityDirect, CoverageObserverKind.DirectHintInjection,
            "同一机动条件，但 WorldHints/CasterMobility 由测试直接构造（只证明职业侧消费）",
            ResultTriplecast,
            [ResultSwiftcast]),
        new(CaseConservative, OpportunityConservative, CoverageObserverKind.ProductionSensedJobConsumption,
            "非木桩有效敌对目标且 InCombat + 生产感知 CasterMobility.IsAvailable + 无随机先验/移动计划 + TurretMode=Conservative",
            ResultConservativeBlocked,
            [ResultConservativeReleased, ResultConservativeBlockedButGreedySpent]),
        new(CaseNoAxis, OpportunityNoAxis, CoverageObserverKind.ProductionSensedJobConsumption,
            "无时间轴（timeline=null）+ 仅生产感知 CasterMobility.IsAvailable（无 MovementPlan、无随机先验、StochasticWindowHorizonMs=0 即视界未知）+ 非木桩",
            ResultUnknownDegradationHit,
            [ResultUnknownDegradationMissed]),
        new(CasePlanCoverage, OpportunityRelax, CoverageObserverKind.ProductionSensedJobConsumption,
            "生产求解移动计划存在且全部非零概率移动段与不可选中窗口重叠（AllDowntime）；非木桩；无时间轴",
            ResultRelaxed,
            [ResultRelaxFailed]),
        new(CasePlanCoverage, OpportunityKeep, CoverageObserverKind.ProductionSensedJobConsumption,
            "生产求解移动计划存在且含可选中移动段（非 AllDowntime）；保守模式；非木桩；无时间轴",
            ResultKept,
            [ResultKeepFailed]),
        new(CasePlanCoverage, OpportunityWithdraw, CoverageObserverKind.ProductionSensedJobConsumption,
            "同一策略先收到 AllDowntime 计划（可放宽），再撤回计划但保留生产感知（无计划无先验），保守门控必须重新生效",
            ResultWithdrawRearmed,
            [ResultWithdrawLeftRelaxed]),
    ];

    /// <summary>
    /// 当前 HEAD 没有 B04/B11/B12 新协作 ABI、新覆盖计数器、P95 距离与随机窗口填充、承诺撤回语义；
    /// 这些门槛故意声明但无观察者能触发，查询门禁时必须为未验证而非通过。
    /// </summary>
    public static IReadOnlyList<CoverageExpectation> FutureUnverified { get; } =
    [
        new("blm-future-p95", "blm.forecast.p95-distance-demand", CoverageObserverKind.ProductionSensedJobConsumption,
            "StochasticMoveDistanceP95Yalms 被生产赋值并与 CVaR/均值在重叠窗口取 max（需 B12）",
            "p95-demand-merged",
            ["p95-ignored"]),
        new("blm-future-horizon", "blm.forecast.stochastic-window-horizon", CoverageObserverKind.ProductionSensedJobConsumption,
            "生产求解器/时间轴引导源写入 StochasticWindowHorizonMs，越界按未知处理（需 B12）",
            "stochastic-horizon-populated",
            ["horizon-treated-as-infinite"]),
        new("blm-future-withdrawal", "blm.mobility.forecast-withdrawal-commitment", CoverageObserverKind.ProductionSensedJobConsumption,
            "候选未获选/被拒/撤回后 CasterMoveCommitment 撤销且不写提交状态（需 B11 + B04 候选 ABI）",
            "commitment-withdrawn-without-state-write",
            ["commitment-stale", "state-written-before-accept"]),
        new("blm-future-abi", "blm.collaboration.v3-coverage-counters", CoverageObserverKind.ProductionSensedJobConsumption,
            "v3 ABI 暴露来源/代次/覆盖/拒绝原因计数器，可按机会直接读取（需 B04）",
            "v3-counter-confirmed",
            ["no-counter"]),
    ];

    /// <summary>本轮可运行样本 + 未验证门槛的完整声明集合。</summary>
    public static IReadOnlyList<CoverageExpectation> All { get; } = [.. Active, .. FutureUnverified];
}
