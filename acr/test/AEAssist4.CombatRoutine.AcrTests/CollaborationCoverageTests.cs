using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.CombatRoutine.Tests.Collaboration.Coverage;
using AEAssist4.Jobs.BlackMage;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests;

/// <summary>
/// B02a 覆盖与分支触发验证：按 caseId/variant/seed/opportunityId 记录输入未供给/条件不成立/已触发/结果匹配，
/// 区分直接注入提示与生产感知后职业消费。正例走真实求解器 → 提示通道/提供方 → 真实 BLM 包；
/// 木桩化、移除提示、撤销分支均由同一个覆盖门禁拦下（即使 GCD 输出代理不变）；无轴负例必须命中未知保守降级。
/// </summary>
[Collection(CoreLoggerSinkCollection.Name)]
public sealed class CollaborationCoverageTests
{
    private const int Seed = BlmCoverageExpectations.Seed;

    [Fact]
    public void ProductionSensedMobility_MultiGcdMove_HitsTriplecastBranch()
    {
        var blm = BlmReflectiveHandle.Load();
        try
        {
            blm.ResetTuning();
            var observer = new CollaborationCoverageObserver(BlmCoverageExpectations.Active);
            var scenario = BlmCoverageHarness.SolveForcedMove(overlapUntargetable: false);
            var frame = BlmCoverageHarness.BuildMobilityFrame(moving: true);
            var applied = BlmCoverageHarness.ApplyProductionHints(frame, scenario);

            // 生产感知证据：求解器真实计算 → 通道发布 → CompositeWorldHintsProvider 合并进帧。
            Assert.True(applied.ChannelActive);
            Assert.True(applied.ProviderActive);
            Assert.True(applied.Output.IsExclusive);
            Assert.True(scenario.Result.NeedsMove || scenario.Result.PlanNeedsMove, $"solver did not demand a move: tier={scenario.Result.Tier}, regime={scenario.Result.Regime}");
            var mob = applied.Frame.WorldHints.CasterMobility;
            Assert.True(mob.IsAvailable);
            Assert.Equal(CasterMovementRegime.PlannedInstant, mob.Regime);
            Assert.True(
                mob.RequiredMoveDurationMs > 2_500 || mob.RequiredMoveDistanceYalms > 15f,
                $"expected a multi-GCD move hint from the solver, got durationMs={mob.RequiredMoveDurationMs}, distanceYalms={mob.RequiredMoveDistanceYalms:F2}, tier={scenario.Result.Tier}");

            var frozen = BlmCoverageHarness.LoadFrozenRotation();
            var ogcd = BlmCoverageHarness.Invoke(frozen, applied.Frame, BlmCoverageHarness.OgcdResolverKey);
            observer.Observe(BlmCoverageScenarios.ObserveMobility(
                BlmCoverageExpectations.CaseMobilityProduction,
                BlmCoverageExpectations.OpportunityMobility,
                BlmCoverageExpectations.VariantProductionSolver,
                CoverageObserverKind.ProductionSensedJobConsumption,
                applied.Frame,
                ogcd,
                "HybridAvoidanceSolver→MechanicsWorldHintsChannel→CompositeWorldHintsProvider"));

            Assert.Equal(ResolverOutcome.Execute, ogcd.Outcome);
            Assert.Equal(BlackMageActions.Triplecast.Key, ogcd.Intent.ActionKey);
            Assert.True(ogcd.Intent.AllowIdleOgcd);
            observer.AssertPassed(
                BlmCoverageExpectations.CaseMobilityProduction,
                BlmCoverageExpectations.VariantProductionSolver,
                Seed,
                BlmCoverageExpectations.OpportunityMobility);
        }
        finally
        {
            blm.ResetTuning();
        }
    }

    [Fact]
    public void DirectInjectedHints_ConfirmJobConsumption_ButSyntheticOnlyIsNotEndToEnd()
    {
        var observer = new CollaborationCoverageObserver(BlmCoverageExpectations.Active);

        // 直接注入层：测试手写提示，只证明职业侧消费；单独声明为 DirectHintInjection 观察者可以通过。
        var directFrame = BlmCoverageHarness.BuildMobilityFrame(moving: true, directHints: BlmCoverageHarness.DirectMobilityHints());
        var directFrozen = BlmCoverageHarness.LoadFrozenRotation();
        var directOgcd = BlmCoverageHarness.Invoke(directFrozen, directFrame, BlmCoverageHarness.OgcdResolverKey);
        Assert.Equal(ResolverOutcome.Execute, directOgcd.Outcome);
        Assert.Equal(BlackMageActions.Triplecast.Key, directOgcd.Intent.ActionKey);
        observer.Observe(BlmCoverageScenarios.ObserveMobility(
            BlmCoverageExpectations.CaseMobilityDirect,
            BlmCoverageExpectations.OpportunityMobilityDirect,
            BlmCoverageExpectations.VariantDirectInjected,
            CoverageObserverKind.DirectHintInjection,
            directFrame,
            directOgcd,
            "test-constructed WorldHints/CasterMobilityHints"));
        observer.AssertPassed(
            BlmCoverageExpectations.CaseMobilityDirect,
            BlmCoverageExpectations.VariantDirectInjected,
            Seed,
            BlmCoverageExpectations.OpportunityMobilityDirect);

        // 同一份合成注入证据冒充端到端（生产观察者要求）：必须未验证拦下，不能算成功。
        observer.Observe(BlmCoverageScenarios.ObserveMobility(
            BlmCoverageExpectations.CaseMobilityProduction,
            BlmCoverageExpectations.OpportunityMobility,
            BlmCoverageExpectations.VariantSyntheticOnly,
            CoverageObserverKind.DirectHintInjection,
            directFrame,
            directOgcd,
            "synthetic-only: WorldHints hand-built by test"));
        var syntheticGate = observer.GateFor(
            BlmCoverageExpectations.CaseMobilityProduction,
            BlmCoverageExpectations.VariantSyntheticOnly,
            Seed,
            BlmCoverageExpectations.OpportunityMobility);
        Assert.False(syntheticGate.Passed);
        Assert.Equal(CoverageVerdict.Unverified, syntheticGate.Verdict);
        Assert.Contains("观察者不匹配", syntheticGate.Reason, StringComparison.Ordinal);
        var syntheticFailure = Assert.Throws<CoverageGateException>(() => observer.AssertPassed(
            BlmCoverageExpectations.CaseMobilityProduction,
            BlmCoverageExpectations.VariantSyntheticOnly,
            Seed,
            BlmCoverageExpectations.OpportunityMobility));
        Assert.Equal(CoverageVerdict.Unverified, syntheticFailure.Result.Verdict);

        // 反向：生产感知证据也不能冒充“直接注入”这一层的声明，证明观察者身份确实参与判定。
        var scenario = BlmCoverageHarness.SolveForcedMove(overlapUntargetable: false);
        var productionFrame = BlmCoverageHarness.ApplyProductionHints(BlmCoverageHarness.BuildMobilityFrame(moving: true), scenario).Frame;
        var productionFrozen = BlmCoverageHarness.LoadFrozenRotation();
        var productionOgcd = BlmCoverageHarness.Invoke(productionFrozen, productionFrame, BlmCoverageHarness.OgcdResolverKey);
        observer.Observe(BlmCoverageScenarios.ObserveMobility(
            BlmCoverageExpectations.CaseMobilityDirect,
            BlmCoverageExpectations.OpportunityMobilityDirect,
            BlmCoverageExpectations.VariantProductionSolver,
            CoverageObserverKind.ProductionSensedJobConsumption,
            productionFrame,
            productionOgcd,
            "solver-derived hints recorded against the direct-injection expectation"));
        var reverseGate = observer.GateFor(
            BlmCoverageExpectations.CaseMobilityDirect,
            BlmCoverageExpectations.VariantProductionSolver,
            Seed,
            BlmCoverageExpectations.OpportunityMobilityDirect);
        Assert.False(reverseGate.Passed);
        Assert.Equal(CoverageVerdict.Unverified, reverseGate.Verdict);
    }

    [Fact]
    public void RevokedMobilityBranch_FailsCoverageGate_EvenWhenGcdOutputProxyUnchanged()
    {
        var observer = new CollaborationCoverageObserver(BlmCoverageExpectations.Active);
        var scenario = BlmCoverageHarness.SolveForcedMove(overlapUntargetable: false);
        var frame = BlmCoverageHarness.ApplyProductionHints(BlmCoverageHarness.BuildMobilityFrame(moving: true), scenario).Frame;

        // 正例：真实包 Ogcd 分支在 PlannerInstant 多 GCD 移动下选择 Triplecast。
        var positiveFrozen = BlmCoverageHarness.LoadFrozenRotation();
        var positiveGcd = BlmCoverageScenarios.GcdOutputSignature(BlmCoverageHarness.LoadFrozenRotation(), frame);
        var positiveOgcd = BlmCoverageHarness.Invoke(positiveFrozen, frame, BlmCoverageHarness.OgcdResolverKey);
        Assert.Equal(ResolverOutcome.Execute, positiveOgcd.Outcome);
        Assert.Equal(BlackMageActions.Triplecast.Key, positiveOgcd.Intent.ActionKey);
        observer.Observe(BlmCoverageScenarios.ObserveMobility(
            BlmCoverageExpectations.CaseMobilityProduction,
            BlmCoverageExpectations.OpportunityMobility,
            BlmCoverageExpectations.VariantProductionSolver,
            CoverageObserverKind.ProductionSensedJobConsumption,
            frame,
            positiveOgcd,
            "solver-derived hints; production Ogcd branch"));
        observer.AssertPassed(
            BlmCoverageExpectations.CaseMobilityProduction,
            BlmCoverageExpectations.VariantProductionSolver,
            Seed,
            BlmCoverageExpectations.OpportunityMobility);

        // 撤销分支：同一真实包只把 Ogcd resolver 换成 NoDecision；输入/条件不变，输出侧 GCD 决策不变。
        var revokedFrozen = BlmCoverageHarness.RevokeResolver(BlmCoverageHarness.LoadFrozenRotation(), BlmCoverageHarness.OgcdResolverKey);
        var revokedGcd = BlmCoverageScenarios.GcdOutputSignature(BlmCoverageHarness.LoadFrozenRotation(), frame);
        var revokedOgcd = BlmCoverageHarness.Invoke(revokedFrozen, frame, BlmCoverageHarness.OgcdResolverKey);
        Assert.Equal(ResolverOutcome.NoDecision, revokedOgcd.Outcome);
        Assert.Equal(positiveGcd, revokedGcd);

        observer.Observe(BlmCoverageScenarios.ObserveMobility(
            BlmCoverageExpectations.CaseMobilityProduction,
            BlmCoverageExpectations.OpportunityMobility,
            BlmCoverageExpectations.VariantRevokedBranch,
            CoverageObserverKind.ProductionSensedJobConsumption,
            frame,
            revokedOgcd,
            "test-side revoked Ogcd resolver (NoDecision); same production hints/frame"));
        var revokedGate = observer.GateFor(
            BlmCoverageExpectations.CaseMobilityProduction,
            BlmCoverageExpectations.VariantRevokedBranch,
            Seed,
            BlmCoverageExpectations.OpportunityMobility);
        Assert.False(revokedGate.Passed);
        Assert.Equal(CoverageVerdict.Failed, revokedGate.Verdict);
        Assert.Equal(CoverageState.ConditionMetNotTriggered, revokedGate.State);
        Assert.Contains("未执行应有分支", revokedGate.Reason, StringComparison.Ordinal);
        var revokedFailure = Assert.Throws<CoverageGateException>(() => observer.AssertPassed(
            BlmCoverageExpectations.CaseMobilityProduction,
            BlmCoverageExpectations.VariantRevokedBranch,
            Seed,
            BlmCoverageExpectations.OpportunityMobility));
        Assert.Equal(CoverageVerdict.Failed, revokedFailure.Result.Verdict);

        // 移除提示：输入未供给 → 未验证拦下（同一门禁，不放行）。
        var noHintsFrame = BlmCoverageHarness.BuildMobilityFrame(moving: true);
        var noHintFrozen = BlmCoverageHarness.LoadFrozenRotation();
        var noHintOgcd = BlmCoverageHarness.Invoke(noHintFrozen, noHintsFrame, BlmCoverageHarness.OgcdResolverKey);
        var noHintGcd = BlmCoverageScenarios.GcdOutputSignature(BlmCoverageHarness.LoadFrozenRotation(), noHintsFrame);
        observer.Observe(BlmCoverageScenarios.ObserveMobility(
            BlmCoverageExpectations.CaseMobilityProduction,
            BlmCoverageExpectations.OpportunityMobility,
            BlmCoverageExpectations.VariantHintsRemoved,
            CoverageObserverKind.ProductionSensedJobConsumption,
            noHintsFrame,
            noHintOgcd,
            "WorldHints removed (default); production hints absent"));
        var noHintGate = observer.GateFor(
            BlmCoverageExpectations.CaseMobilityProduction,
            BlmCoverageExpectations.VariantHintsRemoved,
            Seed,
            BlmCoverageExpectations.OpportunityMobility);
        Assert.False(noHintGate.Passed);
        Assert.Equal(CoverageVerdict.Unverified, noHintGate.Verdict);
        Assert.Equal(CoverageState.InputNotSupplied, noHintGate.State);
        Assert.Equal(positiveGcd, noHintGcd);
    }

    [Fact]
    public void StubbedTargetAndRemovedHints_BlockCoverageGate_EvenWhenGcdOutputUnchanged()
    {
        var blm = BlmReflectiveHandle.Load();
        try
        {
            blm.ResetTuning();
            var observer = new CollaborationCoverageObserver(BlmCoverageExpectations.Active);
            var scenario = BlmCoverageHarness.SolveStationary();

            // 正例：非木桩 + 生产感知 CasterMobility（TurretHold、无计划/无先验）→ 保守门控命中，贪心瞬发被保留。
            var nonDummyFrame = BlmCoverageHarness.BuildConservativeFrame(targetIsDummy: false);
            var applied = BlmCoverageHarness.ApplyProductionHints(nonDummyFrame, scenario);
            Assert.True(applied.ChannelActive && applied.ProviderActive);
            Assert.True(applied.Frame.WorldHints.CasterMobility.IsAvailable);
            Assert.Equal(CasterMovementRegime.TurretHold, applied.Frame.WorldHints.CasterMobility.Regime);
            var policy = blm.CreatePolicy();
            blm.InvokeObserve(policy, applied.Frame);
            var lease = blm.ReadLease(policy, applied.Frame);
            var ogcd = blm.InvokeOgcd(policy, applied.Frame);
            Assert.True(lease.ConservativeBlocked, $"expected conservative gate to block greedy instants, got swift={lease.ReserveBlocksGreedySwift}, triple={lease.ReserveBlocksGreedyTriple}");
            Assert.NotEqual(BlackMageActions.Swiftcast.Key, ogcd.Intent.ActionKey);
            Assert.NotEqual(BlackMageActions.Triplecast.Key, ogcd.Intent.ActionKey);
            observer.Observe(BlmCoverageScenarios.ObserveConservative(
                BlmCoverageExpectations.CaseConservative,
                BlmCoverageExpectations.OpportunityConservative,
                BlmCoverageExpectations.VariantProductionSolver,
                CoverageObserverKind.ProductionSensedJobConsumption,
                applied.Frame,
                lease,
                ogcd,
                "HybridAvoidanceSolver(no hazard→TurretHold)→MechanicsWorldHintsChannel→CompositeWorldHintsProvider"));
            observer.AssertPassed(
                BlmCoverageExpectations.CaseConservative,
                BlmCoverageExpectations.VariantProductionSolver,
                Seed,
                BlmCoverageExpectations.OpportunityConservative);

            // 故意木桩化：同一提示、同一帧、同一动作表，仅把目标实体 IsDummy 置 true。
            var dummyFrame = BlmCoverageHarness.BuildConservativeFrame(targetIsDummy: true);
            var dummyApplied = BlmCoverageHarness.ApplyProductionHints(dummyFrame, scenario);
            var dummyPolicy = blm.CreatePolicy();
            blm.InvokeObserve(dummyPolicy, dummyApplied.Frame);
            var dummyLease = blm.ReadLease(dummyPolicy, dummyApplied.Frame);
            var dummyOgcd = blm.InvokeOgcd(dummyPolicy, dummyApplied.Frame);
            Assert.False(dummyLease.ConservativeBlocked, "dummy target must not satisfy the live-mechanics conservative opportunity");
            observer.Observe(BlmCoverageScenarios.ObserveConservative(
                BlmCoverageExpectations.CaseConservative,
                BlmCoverageExpectations.OpportunityConservative,
                BlmCoverageExpectations.VariantDummyTarget,
                CoverageObserverKind.ProductionSensedJobConsumption,
                dummyApplied.Frame,
                dummyLease,
                dummyOgcd,
                "same production hints/frame; target entity IsDummy=true"));
            var dummyGate = observer.GateFor(
                BlmCoverageExpectations.CaseConservative,
                BlmCoverageExpectations.VariantDummyTarget,
                Seed,
                BlmCoverageExpectations.OpportunityConservative);
            Assert.False(dummyGate.Passed);
            Assert.Equal(CoverageVerdict.Unverified, dummyGate.Verdict);
            Assert.Equal(CoverageState.ConditionNotMet, dummyGate.State);
            var dummyFailure = Assert.Throws<CoverageGateException>(() => observer.AssertPassed(
                BlmCoverageExpectations.CaseConservative,
                BlmCoverageExpectations.VariantDummyTarget,
                Seed,
                BlmCoverageExpectations.OpportunityConservative));
            Assert.Equal(CoverageVerdict.Unverified, dummyFailure.Result.Verdict);

            // 移除提示：无生产感知 → 输入未供给 → 未验证拦下。
            var noHintsFrame = BlmCoverageHarness.BuildConservativeFrame(targetIsDummy: false);
            var noHintPolicy = blm.CreatePolicy();
            blm.InvokeObserve(noHintPolicy, noHintsFrame);
            var noHintLease = blm.ReadLease(noHintPolicy, noHintsFrame);
            var noHintOgcd = blm.InvokeOgcd(noHintPolicy, noHintsFrame);
            Assert.False(noHintLease.ConservativeBlocked);
            observer.Observe(BlmCoverageScenarios.ObserveConservative(
                BlmCoverageExpectations.CaseConservative,
                BlmCoverageExpectations.OpportunityConservative,
                BlmCoverageExpectations.VariantHintsRemoved,
                CoverageObserverKind.ProductionSensedJobConsumption,
                noHintsFrame,
                noHintLease,
                noHintOgcd,
                "WorldHints removed (default); production sensing absent"));
            var noHintGate = observer.GateFor(
                BlmCoverageExpectations.CaseConservative,
                BlmCoverageExpectations.VariantHintsRemoved,
                Seed,
                BlmCoverageExpectations.OpportunityConservative);
            Assert.False(noHintGate.Passed);
            Assert.Equal(CoverageVerdict.Unverified, noHintGate.Verdict);
            Assert.Equal(CoverageState.InputNotSupplied, noHintGate.State);

            // 输出代理不变对照：GCD 决策签名在非木桩与木桩样本之间一致（木桩只撤掉保守门控机会，不改变该帧输出）。
            var nonDummyGcd = BlmCoverageScenarios.GcdOutputSignature(BlmCoverageHarness.LoadFrozenRotation(), applied.Frame);
            var dummyGcd = BlmCoverageScenarios.GcdOutputSignature(BlmCoverageHarness.LoadFrozenRotation(), dummyApplied.Frame);
            Assert.Equal(nonDummyGcd, dummyGcd);
        }
        finally
        {
            blm.ResetTuning();
        }
    }

    [Fact]
    public void NoAxisNegative_WithoutPrior_MustHitUnknownConservativeDegradation()
    {
        var blm = BlmReflectiveHandle.Load();
        try
        {
            blm.ResetTuning();
            var observer = new CollaborationCoverageObserver(BlmCoverageExpectations.Active);
            var scenario = BlmCoverageHarness.SolveStationary();
            var frame = BlmCoverageHarness.BuildConservativeFrame();
            var applied = BlmCoverageHarness.ApplyProductionHints(frame, scenario);

            // 无轴：策略由真实包在未注入 ICombatTimeline 时创建；提示仅来自生产感知的 CasterMobility，
            // 无 MovementPlan 段、无随机先验、StochasticWindowHorizonMs=0（未知视界）→ 必须命中保守未知降级。
            var policy = blm.CreatePolicy();
            blm.InvokeObserve(policy, applied.Frame);
            var lease = blm.ReadLease(policy, applied.Frame);
            var ogcd = blm.InvokeOgcd(policy, applied.Frame);
            Assert.True(applied.ChannelActive && applied.ProviderActive);
            Assert.True(applied.Frame.WorldHints.CasterMobility.IsAvailable);
            Assert.Equal(0, applied.Frame.WorldHints.CasterMobility.StochasticWindowHorizonMs);
            Assert.False(applied.Frame.WorldHints.CasterMobility.HasStochasticPrior);
            Assert.Equal(0, applied.Frame.WorldHints.MovementPlan.SegmentCount);
            Assert.True(lease.ConservativeBlocked, "no-axis sample must hit the unknown conservative degradation");
            observer.Observe(BlmCoverageScenarios.ObserveConservative(
                BlmCoverageExpectations.CaseNoAxis,
                BlmCoverageExpectations.OpportunityNoAxis,
                BlmCoverageExpectations.VariantNoAxis,
                CoverageObserverKind.ProductionSensedJobConsumption,
                applied.Frame,
                lease,
                ogcd,
                "no ICombatTimeline (no axis); HybridAvoidanceSolver(TurretHold,no hazard)→channel→provider; no plan/prior; StochasticWindowHorizonMs=0",
                noAxis: true));
            var gate = observer.GateFor(
                BlmCoverageExpectations.CaseNoAxis,
                BlmCoverageExpectations.VariantNoAxis,
                Seed,
                BlmCoverageExpectations.OpportunityNoAxis);
            Assert.True(gate.Passed, gate.Reason);
            Assert.Equal(CoverageState.ResultMatched, gate.State);

            // 负对照：无轴且移除生产感知 → 未知降级无法被观察/命中，必须未验证拦下，不能凭“没有报警”放行。
            var withoutHints = BlmCoverageHarness.BuildConservativeFrame();
            var noHintPolicy = blm.CreatePolicy();
            blm.InvokeObserve(noHintPolicy, withoutHints);
            var noHintLease = blm.ReadLease(noHintPolicy, withoutHints);
            var noHintOgcd = blm.InvokeOgcd(noHintPolicy, withoutHints);
            observer.Observe(BlmCoverageScenarios.ObserveConservative(
                BlmCoverageExpectations.CaseNoAxis,
                BlmCoverageExpectations.OpportunityNoAxis,
                BlmCoverageExpectations.VariantHintsRemoved,
                CoverageObserverKind.ProductionSensedJobConsumption,
                withoutHints,
                noHintLease,
                noHintOgcd,
                "no axis and no production hints: unknown degradation is not observable",
                noAxis: true));
            var missedGate = observer.GateFor(
                BlmCoverageExpectations.CaseNoAxis,
                BlmCoverageExpectations.VariantHintsRemoved,
                Seed,
                BlmCoverageExpectations.OpportunityNoAxis);
            Assert.False(missedGate.Passed);
            Assert.Equal(CoverageVerdict.Unverified, missedGate.Verdict);
            Assert.Equal(CoverageState.InputNotSupplied, missedGate.State);
        }
        finally
        {
            blm.ResetTuning();
        }
    }

    [Fact]
    public void CompletePriorRelaxes_PartialPriorKeeps_WithdrawnPriorRearmsConservativeGate()
    {
        var blm = BlmReflectiveHandle.Load();
        try
        {
            blm.ResetTuning();
            var observer = new CollaborationCoverageObserver(BlmCoverageExpectations.Active);

            // 一次可放宽：真实求解移动段与不可选中窗口重叠 → 适配器标 OverlapsUntargetable → BLM 判 AllDowntime → 储备清零、不再阻断贪心即刻。
            var relaxScenario = BlmCoverageHarness.SolveForcedMove(overlapUntargetable: true);
            var relaxApplied = BlmCoverageHarness.ApplyProductionHints(BlmCoverageHarness.BuildPlanFrame(), relaxScenario);
            var relaxPlan = relaxApplied.Frame.WorldHints.MovementPlan;
            Assert.True(relaxPlan.IsAvailable);
            Assert.True(relaxPlan.SegmentCount > 0);
            Assert.True((relaxPlan.GetSegment(0).Flags & MovementSegmentFlags.OverlapsUntargetable) != 0);
            var relaxPolicy = blm.CreatePolicy();
            blm.InvokeObserve(relaxPolicy, relaxApplied.Frame);
            var relaxLease = blm.ReadLease(relaxPolicy, relaxApplied.Frame);
            Assert.True(relaxLease.PlanAllDowntime, "expected complete untargetable-overlapping prior to mark plan all-downtime");
            observer.Observe(BlmCoverageScenarios.ObserveRelax(
                BlmCoverageExpectations.VariantRelax,
                relaxApplied.Frame,
                relaxLease,
                "solver forced move + untargetable window → adapter OverlapsUntargetable → AllDowntime"));
            observer.AssertPassed(
                BlmCoverageExpectations.CasePlanCoverage,
                BlmCoverageExpectations.VariantRelax,
                Seed,
                BlmCoverageExpectations.OpportunityRelax);

            // 一次必须保留：移动段可选中（非 AllDowntime）→ 需求快照非零且仍阻断贪心三连。
            var keepScenario = BlmCoverageHarness.SolveForcedMove(overlapUntargetable: false);
            var keepApplied = BlmCoverageHarness.ApplyProductionHints(BlmCoverageHarness.BuildPlanFrame(), keepScenario);
            var keepPolicy = blm.CreatePolicy();
            blm.InvokeObserve(keepPolicy, keepApplied.Frame);
            var keepLease = blm.ReadLease(keepPolicy, keepApplied.Frame);
            Assert.False(keepLease.PlanAllDowntime);
            Assert.True(keepLease.CachedInstantFloor > 0, $"expected non-zero instant demand snapshot, got {keepLease.CachedInstantFloor}");
            Assert.True(keepLease.ReserveBlocksGreedyTriple);
            observer.Observe(BlmCoverageScenarios.ObserveKeep(
                BlmCoverageExpectations.VariantKeep,
                keepApplied.Frame,
                keepLease,
                "solver forced move without untargetable overlap → targetable movement segment → keep reserve"));
            observer.AssertPassed(
                BlmCoverageExpectations.CasePlanCoverage,
                BlmCoverageExpectations.VariantKeep,
                Seed,
                BlmCoverageExpectations.OpportunityKeep);

            // 一次撤回：同一策略先收到 AllDowntime 计划而放宽，再撤回计划但保留生产感知 → 保守门控重新生效。
            var withdrawPolicy = blm.CreatePolicy();
            blm.InvokeObserve(withdrawPolicy, relaxApplied.Frame);
            var beforeLease = blm.ReadLease(withdrawPolicy, relaxApplied.Frame);
            var stationaryScenario = BlmCoverageHarness.SolveStationary();
            var withdrawnApplied = BlmCoverageHarness.ApplyProductionHints(BlmCoverageHarness.BuildPlanFrame(), stationaryScenario);
            blm.InvokeObserve(withdrawPolicy, withdrawnApplied.Frame);
            var afterLease = blm.ReadLease(withdrawPolicy, withdrawnApplied.Frame);
            Assert.True(beforeLease.PlanAllDowntime && !beforeLease.ReserveBlocksGreedyTriple, "withdraw setup must start relaxed");
            Assert.True(afterLease.ReserveBlocksGreedySwift && afterLease.ReserveBlocksGreedyTriple, "withdrawn prior must re-arm conservative reserve");
            Assert.Equal(0, withdrawnApplied.Frame.WorldHints.MovementPlan.SegmentCount);
            Assert.True(withdrawnApplied.Frame.WorldHints.CasterMobility.IsAvailable, "withdrawal keeps production sensing active; only the movement plan is withdrawn");
            observer.Observe(BlmCoverageScenarios.ObserveWithdraw(
                BlmCoverageExpectations.VariantWithdraw,
                relaxApplied.Frame,
                beforeLease,
                withdrawnApplied.Frame,
                afterLease,
                "same policy: AllDowntime plan first, then solver no-hazard → plan withdrawn while CasterMobility sensing remains"));
            observer.AssertPassed(
                BlmCoverageExpectations.CasePlanCoverage,
                BlmCoverageExpectations.VariantWithdraw,
                Seed,
                BlmCoverageExpectations.OpportunityWithdraw);
        }
        finally
        {
            blm.ResetTuning();
        }
    }

    [Fact]
    public void FutureCollaborationGates_AreUnverifiedNotPassed()
    {
        var observer = new CollaborationCoverageObserver(BlmCoverageExpectations.All);
        Assert.NotEmpty(BlmCoverageExpectations.FutureUnverified);
        foreach (var expectation in BlmCoverageExpectations.FutureUnverified)
        {
            var gate = observer.GateFor(expectation.CaseId, "unobserved", Seed, expectation.OpportunityId);
            Assert.False(gate.Passed);
            Assert.Equal(CoverageVerdict.Unverified, gate.Verdict);
            Assert.Equal(CoverageState.InputNotSupplied, gate.State);
            Assert.Contains("未观测到声明机会", gate.Reason, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void CoverageStates_DistinguishInputConditionTriggerAndResult()
    {
        var observer = new CollaborationCoverageObserver([BlmCoverageExpectations.Active[0]]);
        var probe = new CoverageObservation(
            BlmCoverageExpectations.CaseMobilityProduction,
            "states",
            Seed,
            CoverageObserverKind.ProductionSensedJobConsumption,
            BlmCoverageExpectations.OpportunityMobility,
            "window-1",
            0,
            InputSupplied: true,
            ConditionMet: true,
            Triggered: true,
            ResultMatched: true,
            BlmCoverageExpectations.ResultTriplecast,
            "state probe");

        // 输入未供给 → 未验证。
        observer.Observe(probe with
        {
            Variant = "input-missing",
            InputSupplied = false,
            ConditionMet = false,
            Triggered = false,
            ResultMatched = false,
            ObservedResult = BlmCoverageExpectations.ResultNoDecision,
        });
        var missingGate = observer.GateFor(BlmCoverageExpectations.CaseMobilityProduction, "input-missing", Seed, BlmCoverageExpectations.OpportunityMobility);
        Assert.Equal(CoverageVerdict.Unverified, missingGate.Verdict);
        Assert.Equal(CoverageState.InputNotSupplied, missingGate.State);

        // 条件不成立（如无合法目标/木桩）→ 未验证，不能凭结果为零通过。
        observer.Observe(probe with
        {
            Variant = "condition-not-met",
            ConditionMet = false,
            Triggered = false,
            ResultMatched = false,
            ObservedResult = BlmCoverageExpectations.ResultNoDecision,
        });
        var conditionGate = observer.GateFor(BlmCoverageExpectations.CaseMobilityProduction, "condition-not-met", Seed, BlmCoverageExpectations.OpportunityMobility);
        Assert.Equal(CoverageVerdict.Unverified, conditionGate.Verdict);
        Assert.Equal(CoverageState.ConditionNotMet, conditionGate.State);

        // 已触发但结果错误（选中被禁止的 Swiftcast）→ 失败。
        observer.Observe(probe with
        {
            Variant = "triggered-wrong-result",
            Triggered = true,
            ResultMatched = false,
            ObservedResult = BlmCoverageExpectations.ResultSwiftcast,
        });
        var wrongGate = observer.GateFor(BlmCoverageExpectations.CaseMobilityProduction, "triggered-wrong-result", Seed, BlmCoverageExpectations.OpportunityMobility);
        Assert.Equal(CoverageVerdict.Failed, wrongGate.Verdict);
        Assert.Equal(CoverageState.Triggered, wrongGate.State);
        Assert.Contains("命中禁止结果", wrongGate.Reason, StringComparison.Ordinal);

        // 已触发且结果匹配 → 通过。
        observer.Observe(probe with { Variant = "result-matched" });
        var matchedGate = observer.GateFor(BlmCoverageExpectations.CaseMobilityProduction, "result-matched", Seed, BlmCoverageExpectations.OpportunityMobility);
        Assert.Equal(CoverageVerdict.Passed, matchedGate.Verdict);
        Assert.Equal(CoverageState.ResultMatched, matchedGate.State);
    }

    [Fact]
    public void OpportunityCounting_DeduplicatesRepeatedFramesInSameWindow()
    {
        var observer = new CollaborationCoverageObserver([BlmCoverageExpectations.Active[0]]);
        var token = "window-42";
        var observation = new CoverageObservation(
            BlmCoverageExpectations.CaseMobilityProduction,
            "dedupe",
            Seed,
            CoverageObserverKind.ProductionSensedJobConsumption,
            BlmCoverageExpectations.OpportunityMobility,
            token,
            0,
            InputSupplied: true,
            ConditionMet: true,
            Triggered: true,
            ResultMatched: true,
            BlmCoverageExpectations.ResultTriplecast,
            "first frame");
        observer.Observe(observation);
        observer.Observe(observation with { FrameIndex = 1, Detail = "same window second frame" });
        var gate = observer.GateFor(BlmCoverageExpectations.CaseMobilityProduction, "dedupe", Seed, BlmCoverageExpectations.OpportunityMobility);
        Assert.True(gate.Passed);
        Assert.NotNull(gate.Record);
        Assert.Equal(1, gate.Record!.OpportunityCount);
        Assert.Equal(2, gate.Record.FrameCount);

        // 第二个真正独立的窗口是第二个机会，也必须被匹配；帧数仍只作分母。
        observer.Observe(observation with { OpportunityToken = "window-43", FrameIndex = 2, Detail = "second window" });
        var twoWindowGate = observer.GateFor(BlmCoverageExpectations.CaseMobilityProduction, "dedupe", Seed, BlmCoverageExpectations.OpportunityMobility);
        Assert.True(twoWindowGate.Passed);
        Assert.Equal(2, twoWindowGate.Record!.OpportunityCount);
        Assert.Equal(3, twoWindowGate.Record.FrameCount);
    }
}
