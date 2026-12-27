using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.CombatRoutine.Tests.Collaboration.Coverage;
using AEAssist4.Mechanics;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests;

/// <summary>
/// B12 分支视界来源（Mechanics 侧）：真实求解器从参与随机需求计算的分支有效区间求共同可证视界（交集，不放大）；
/// 未知/无分支保持 0；经生产提示通道/适配器透传到 <see cref="CasterMobilityHints.StochasticWindowHorizonMs"/>；
/// 外部先验与求解器同时存在保守取 min；黑魔只在真实视界覆盖充分时放宽保守，未知/无分支/单分支未知不放松。
/// </summary>
public sealed class BlackMageHorizonSourceTests
{
    private const float PlayerSpeedYps = 6.0f;

    private static SolverResult SolveWithBranches(params (float ResolveInSec, float Probability)[] branches)
    {
        var arena = WalkableDomain.FromArena(ArenaBounds.CreateCircle(Vector2.Zero, 20f));
        var solver = new HybridAvoidanceSolver();
        var workspace = new SolverWorkspace();
        var player = new SolverPlayerState
        {
            Position = Vector2.Zero,
            MoveSpeedYalmsPerSec = PlayerSpeedYps,
            EffectiveGcdSec = 2.5f,
        };
        var config = SolverConfig.CasterTurret;
        BranchSafeRegionBuffer8 buffer = default;
        byte mask = 0;
        for (var i = 0; i < branches.Length; i++)
        {
            buffer[i] = new BranchSafeRegion
            {
                BranchId = (byte)i,
                IsValid = true,
                SlidecastAllowanceSteps = 1,
                SafeCenterXZ = new Vector2(i % 2 == 0 ? -8f : 8f, (i / 2) * 3f),
                SafeRadiusYalms = 1.5f,
                Probability = branches[i].Probability,
                ResolveInSec = branches[i].ResolveInSec,
            };
            mask |= (byte)(1 << i);
        }

        ReadOnlySpan<BranchSafeRegion> regions = buffer;
        return solver.Solve(
            workspace,
            in arena,
            ReadOnlySpan<HazardPrimitive>.Empty,
            GoalSpec.None(),
            in player,
            nowSec: 0f,
            in config,
            computeClock: null,
            regions,
            activeBranchMask: mask,
            resolvedBranchId: 0);
    }

    private static MechanicsSolverHintsContext BranchContext(bool externalPrior = false, int externalHorizonMs = 0) =>
        MechanicsSolverHintsContext.Create(sampledAtMs: 5_000L, isMovingToSafety: false) with
        {
            IsTurretMode = true,
            SolvedNowSec = 0f,
            HasActiveModule = true,
            TargetabilityFlags = TargetabilityFlags.HasValidTarget,
            MovementPlanHorizonMs = 15_000,
            HasStochasticPrior = externalPrior,
            StochasticMoveProb = externalPrior ? 0.5f : 0f,
            StochasticMoveDistanceP95Yalms = externalPrior ? 2.0f : 0f,
            StochasticMoveDemandCvarGcds = externalPrior ? 0.5f : 0f,
            StochasticStationDwellProb = externalPrior ? 0.9f : 0f,
            ExpectedInstantDemandMeanGcds = externalPrior ? 0.2f : 0f,
            StochasticWindowHorizonMs = externalHorizonMs,
        };

    [Fact]
    public void BranchHorizons_CommonProvableWindow_IsIntersectionNotMaxOrInfinite()
    {
        // 5s 与 6s 两个分支共同覆盖只到 5s：取交集 5000ms，不取 max 6000，更不填 long.MaxValue。
        var result = SolveWithBranches((5f, 0.5f), (6f, 0.5f));
        Assert.True(result.HasStochasticPrior);
        Assert.Equal(5_000, result.StochasticWindowHorizonMs);

        // 非整秒与小数保守向下取整：3.25s 与 4.75s → 3250ms。
        var fractional = SolveWithBranches((3.25f, 0.6f), (4.75f, 0.4f));
        Assert.True(fractional.HasStochasticPrior);
        Assert.Equal(3_250, fractional.StochasticWindowHorizonMs);
    }

    [Fact]
    public void BranchWithUnknownOrMissingWindow_KeepsHorizonUnknown()
    {
        // 参与计算的分支任一未声明有效窗口（ResolveInSec<=0）→ 共同可证视界未知 = 0，不能用另一分支的 5s。
        var unknown = SolveWithBranches((5f, 0.5f), (0f, 0.5f));
        Assert.True(unknown.HasStochasticPrior);
        Assert.Equal(0, unknown.StochasticWindowHorizonMs);

        var negative = SolveWithBranches((5f, 0.5f), (-1f, 0.5f));
        Assert.True(negative.HasStochasticPrior);
        Assert.Equal(0, negative.StochasticWindowHorizonMs);

        // 无分支（旧单分支路径）：无先验且视界 0，不伪造窗口。
        var noBranches = SolveWithBranches();
        Assert.False(noBranches.HasStochasticPrior);
        Assert.Equal(0, noBranches.StochasticWindowHorizonMs);
    }

    [Fact]
    public void Adapter_PropagatesSolverHorizon_AndConservativeMergeWithExternalPrior()
    {
        // 仅求解器结果（分支共同视界 5000）→ 原样透传。
        var solverOnly = SolveWithBranches((5f, 0.5f), (6f, 0.5f));
        var fromSolver = MechanicsSolverHintsAdapter.Convert(in solverOnly, BranchContext());
        Assert.True(fromSolver.WorldHints.CasterMobility.HasStochasticPrior);
        Assert.Equal(5_000, fromSolver.WorldHints.CasterMobility.StochasticWindowHorizonMs);

        // 仅外部先验（求解器无分支）→ 用外部声明视界；未声明时为 0。
        var stationary = SolveWithBranches();
        var fromExternal = MechanicsSolverHintsAdapter.Convert(in stationary, BranchContext(externalPrior: true, externalHorizonMs: 3_000));
        Assert.True(fromExternal.WorldHints.CasterMobility.HasStochasticPrior);
        Assert.Equal(3_000, fromExternal.WorldHints.CasterMobility.StochasticWindowHorizonMs);
        var externalUnknown = MechanicsSolverHintsAdapter.Convert(in stationary, BranchContext(externalPrior: true, externalHorizonMs: 0));
        Assert.Equal(0, externalUnknown.WorldHints.CasterMobility.StochasticWindowHorizonMs);

        // 外部 3000 + 求解器 5000 → 共同覆盖取 min = 3000（不放大为 5000）。
        var merged = MechanicsSolverHintsAdapter.Convert(in solverOnly, BranchContext(externalPrior: true, externalHorizonMs: 3_000));
        Assert.Equal(3_000, merged.WorldHints.CasterMobility.StochasticWindowHorizonMs);

        // 同时存在但任一方未声明窗口 → 不能证明共同覆盖 = 0（不取另一方的 5000/3000）。
        var mergedUnknownExternal = MechanicsSolverHintsAdapter.Convert(in solverOnly, BranchContext(externalPrior: true, externalHorizonMs: 0));
        Assert.Equal(0, mergedUnknownExternal.WorldHints.CasterMobility.StochasticWindowHorizonMs);
        var stationaryNoPrior = stationary with { HasStochasticPrior = false };
        var mergedUnknownSolver = MechanicsSolverHintsAdapter.Convert(in stationaryNoPrior, BranchContext(externalPrior: true, externalHorizonMs: 3_000));
        Assert.Equal(3_000, mergedUnknownSolver.WorldHints.CasterMobility.StochasticWindowHorizonMs);
        var knownSolverUnknownExternal = MechanicsSolverHintsAdapter.Convert(in solverOnly, BranchContext(externalPrior: false, externalHorizonMs: 0));
        Assert.Equal(5_000, knownSolverUnknownExternal.WorldHints.CasterMobility.StochasticWindowHorizonMs);
    }

    [Fact]
    public void SolverDerivedHorizon_ReachesBlm_AndRelaxesOnlyWhenCommonWindowProvable()
    {
        var blm = BlmReflectiveHandle.Load();
        try
        {
            blm.ResetTuning();

            // 有真实窗口（共同 5s）：生产通道 → 适配器 → 帧 → 黑魔；覆盖充分 → 放宽保守（ReserveConservative=false）。
            var knownScenario = new SolverHintScenario(SolveWithBranches((5f, 0.5f), (6f, 0.5f)), BranchContext());
            var knownApplied = BlmCoverageHarness.ApplyProductionHints(BlmCoverageHarness.BuildPlanFrame(), knownScenario);
            Assert.True(knownApplied.ChannelActive && knownApplied.ProviderActive);
            var knownMob = knownApplied.Frame.WorldHints.CasterMobility;
            Assert.True(knownMob.HasStochasticPrior);
            Assert.Equal(5_000, knownMob.StochasticWindowHorizonMs);
            var knownPolicy = blm.CreatePolicy();
            blm.InvokeObserve(knownPolicy, knownApplied.Frame);
            var knownLease = blm.ReadLease(knownPolicy, knownApplied.Frame);
            Assert.True(knownLease.ConservativeBlocked == false, "真实共同视界覆盖充分时应放宽保守阻断");
            Assert.True(ReadReserveCoverageKnown(knownPolicy, knownApplied.Frame));

            // 参与分支之一未知窗口：求解器给出 0 → 黑魔按未知处理，保持保守阻断（不以另一分支的 6s 放宽）。
            var unknownScenario = new SolverHintScenario(SolveWithBranches((6f, 0.5f), (0f, 0.5f)), BranchContext());
            var unknownApplied = BlmCoverageHarness.ApplyProductionHints(BlmCoverageHarness.BuildPlanFrame(), unknownScenario);
            Assert.True(unknownApplied.Frame.WorldHints.CasterMobility.HasStochasticPrior);
            Assert.Equal(0, unknownApplied.Frame.WorldHints.CasterMobility.StochasticWindowHorizonMs);
            var unknownPolicy = blm.CreatePolicy();
            blm.InvokeObserve(unknownPolicy, unknownApplied.Frame);
            var unknownLease = blm.ReadLease(unknownPolicy, unknownApplied.Frame);
            Assert.True(unknownLease.ConservativeBlocked, "分支窗口未知时不得放宽保守");
            Assert.False(ReadReserveCoverageKnown(unknownPolicy, unknownApplied.Frame));

            // 无分支无先验：视界 0、无先验 → 保持既有未知保守降级（B02a 原断言口径）。
            var noneScenario = BlmCoverageHarness.SolveStationary();
            var noneApplied = BlmCoverageHarness.ApplyProductionHints(BlmCoverageHarness.BuildPlanFrame(), noneScenario);
            Assert.Equal(0, noneApplied.Frame.WorldHints.CasterMobility.StochasticWindowHorizonMs);
            Assert.False(noneApplied.Frame.WorldHints.CasterMobility.HasStochasticPrior);
            var nonePolicy = blm.CreatePolicy();
            blm.InvokeObserve(nonePolicy, noneApplied.Frame);
            var noneLease = blm.ReadLease(nonePolicy, noneApplied.Frame);
            Assert.True(noneLease.ConservativeBlocked);
        }
        finally
        {
            blm.ResetTuning();
        }
    }

    /// <summary>经反射读取追踪器快照的 ReserveCoverageKnown（ACR 包经反射访问，宿主 InternalsVisibleTo 不覆盖本工程）。</summary>
    private static bool ReadReserveCoverageKnown(object policy, ICombatFrame frame)
    {
        const System.Reflection.BindingFlags Flags = System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance;
        var tracker = policy.GetType().GetProperty("Tracker", Flags)!.GetValue(policy)!;
        var snapshot = tracker.GetType().GetMethod("CaptureSnapshot", Flags)!.Invoke(tracker, [frame])!;
        var lease = snapshot.GetType().GetProperty("TurretLease", Flags)!.GetValue(snapshot)!;
        return (bool)lease.GetType().GetProperty("ReserveCoverageKnown", Flags)!.GetValue(lease)!;
    }
}
