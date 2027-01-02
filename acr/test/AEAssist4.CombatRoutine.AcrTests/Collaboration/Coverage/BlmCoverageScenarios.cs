using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Jobs.BlackMage;

namespace AEAssist4.CombatRoutine.Tests.Collaboration.Coverage;

/// <summary>
/// 把真实帧/提示/包决策/追踪器快照翻译成 §8.1 的四态观察。所有判定只读生产输入与可观察输出，
/// 不读取 B04/B11 尚不存在的覆盖计数器；追踪器储备字段是现有测试同款的公开快照面。
/// </summary>
internal static class BlmCoverageScenarios
{
    /// <summary>GCD 输出签名（输出侧/rPPS 代理）：仅由 GCD resolver 的可观察动作决定，不因 oGCD 分支被撤下而改。</summary>
    public static string GcdOutputSignature(FrozenRotation frozen, CombatFrame frame)
    {
        var result = BlmCoverageHarness.Invoke(frozen, frame, BlmCoverageHarness.GcdResolverKey);
        return result.Outcome == ResolverOutcome.Execute
            ? $"gcd:{result.Intent.ActionKey.Value}"
            : $"gcd:none:{result.Outcome}";
    }

    /// <summary>机动分支观察：真实 PlannedInstant 多 GCD 移动提示下，BLM 是否真的选了 Triplecast。</summary>
    public static CoverageObservation ObserveMobility(
        string caseId,
        string opportunityId,
        string variant,
        CoverageObserverKind observer,
        CombatFrame frame,
        ResolverResult ogcd,
        string sourceDetail,
        int frameIndex = 0,
        string? token = null)
    {
        var hints = frame.WorldHints;
        var mob = hints.CasterMobility;
        var gcdMs = frame.ExecutionWindow.GcdDurationMs;
        var playerMoving = frame.Player.IsMoving == true;
        var hasTarget = false;
        if (frame.Player.CurrentTargetObjectId is { } targetId)
        {
            foreach (var entity in frame.Entities.Span)
            {
                if (entity.ObjectId == targetId && entity.IsDead != true)
                {
                    hasTarget = true;
                    break;
                }
            }
        }
        var triple = FrameQuery.Action(frame, BlackMageActions.Triplecast.Key);
        var swift = FrameQuery.Action(frame, BlackMageActions.Swiftcast.Key);
        var tripleReady = triple is { IsUsable: true, CurrentCharges: > 0 } t && t.IsOffCooldown != false;
        var swiftReady = swift is { IsUsable: true } s && s.IsOffCooldown != false;
        var hasReadyLosslessInstant = HasReadyLosslessInstant(frame);

        var inputsSupplied = hints.IsAvailable && mob.IsAvailable && playerMoving && hasTarget && tripleReady && swiftReady;
        var singleInstantReachYalms = gcdMs * 0.001f * BlmCoverageHarness.PlayerMoveSpeedYps;
        var moveIsMultiGcd = mob.RequiredMoveDurationMs > gcdMs
            || (mob.RequiredMoveDistanceYalms > 0f && mob.RequiredMoveDistanceYalms > singleInstantReachYalms);
        var conditionMet = inputsSupplied
            && mob.Regime == CasterMovementRegime.PlannedInstant
            && moveIsMultiGcd
            && !hasReadyLosslessInstant;

        var triggered = ogcd.Outcome == ResolverOutcome.Execute
            && ogcd.Intent.ActionKey == BlackMageActions.Triplecast.Key;
        var observedResult = ogcd.Outcome != ResolverOutcome.Execute
            ? BlmCoverageExpectations.ResultNoDecision
            : ogcd.Intent.ActionKey.Value;
        var resultMatched = triggered && ogcd.Intent.OgcdWeavePolicy >= OgcdWeavePolicy.AllowIdle;

        var detail = $"{sourceDetail}; regime={mob.Regime}; moveDurationMs={mob.RequiredMoveDurationMs}; "
            + $"moveDistanceYalms={mob.RequiredMoveDistanceYalms:F2}; planSegments={hints.MovementPlan.SegmentCount}; "
            + $"moving={playerMoving}; targetDummy={IsTargetDummy(frame)}; allowIdleOgcd={ogcd.Intent.OgcdWeavePolicy >= OgcdWeavePolicy.AllowIdle}";

        return new CoverageObservation(
            caseId,
            variant,
            BlmCoverageExpectations.Seed,
            observer,
            opportunityId,
            token ?? $"{variant}:frame{frameIndex}",
            frameIndex,
            inputsSupplied,
            conditionMet,
            triggered,
            resultMatched,
            observedResult,
            detail);
    }

    /// <summary>保守门控观察：非木桩有效目标 + 生产感知 CasterMobility + 无计划/无先验时，储备是否阻断贪心瞬发。</summary>
    public static CoverageObservation ObserveConservative(
        string caseId,
        string opportunityId,
        string variant,
        CoverageObserverKind observer,
        CombatFrame frame,
        BlmTurretLeaseObservation lease,
        ResolverResult ogcd,
        string sourceDetail,
        bool noAxis = false,
        int frameIndex = 0,
        string? token = null)
    {
        var hints = frame.WorldHints;
        var mob = hints.CasterMobility;
        var plan = hints.MovementPlan;
        var targetDummy = IsTargetDummy(frame);
        var hasTarget = frame.Player.CurrentTargetObjectId is not null;
        var hintsAvailable = hints.IsAvailable && mob.IsAvailable;
        var greedySpent = ogcd.Outcome == ResolverOutcome.Execute
            && (ogcd.Intent.ActionKey == BlackMageActions.Swiftcast.Key || ogcd.Intent.ActionKey == BlackMageActions.Triplecast.Key);
        var blocked = lease.ConservativeBlocked;
        var noPlan = !plan.CurrentlyUntargetable && plan.SegmentCount == 0;

        var inputsSupplied = hintsAvailable && hasTarget && frame.Encounter.InCombat == true;
        if (noAxis)
            inputsSupplied = inputsSupplied
                && noPlan
                && !mob.HasStochasticPrior
                && mob.StochasticWindowHorizonMs == 0;

        var conditionMet = inputsSupplied
            && !targetDummy
            && mob.Regime != CasterMovementRegime.EmergencyBreak
            && !lease.PlanAllDowntime;

        string observedResult;
        bool triggered;
        bool resultMatched;
        if (noAxis)
        {
            triggered = blocked;
            observedResult = blocked
                ? BlmCoverageExpectations.ResultUnknownDegradationHit
                : BlmCoverageExpectations.ResultUnknownDegradationMissed;
            resultMatched = conditionMet && blocked && !greedySpent;
        }
        else
        {
            triggered = blocked;
            observedResult = blocked
                ? (greedySpent
                    ? BlmCoverageExpectations.ResultConservativeBlockedButGreedySpent
                    : BlmCoverageExpectations.ResultConservativeBlocked)
                : BlmCoverageExpectations.ResultConservativeReleased;
            resultMatched = conditionMet && blocked && !greedySpent;
        }

        var detail = $"{sourceDetail}; regime={mob.Regime}; hasStochasticPrior={mob.HasStochasticPrior}; "
            + $"stochasticHorizonMs={mob.StochasticWindowHorizonMs}; planAvailable={plan.IsAvailable}; planSegments={plan.SegmentCount}; "
            + $"targetDummy={targetDummy}; combat={frame.Encounter.InCombat}; lease=[floor={lease.CachedInstantFloor}, "
            + $"polyFloor={lease.CachedPolyFloor}, blocksSwift={lease.ReserveBlocksGreedySwift}, blocksTriple={lease.ReserveBlocksGreedyTriple}, "
            + $"planAllDowntime={lease.PlanAllDowntime}, turretMode={lease.TurretMode}]; ogcd={observedResult}; noAxis={noAxis}";

        return new CoverageObservation(
            caseId,
            variant,
            BlmCoverageExpectations.Seed,
            observer,
            opportunityId,
            token ?? $"{variant}:frame{frameIndex}",
            frameIndex,
            inputsSupplied,
            conditionMet,
            triggered,
            resultMatched,
            observedResult,
            detail);
    }

    /// <summary>AllDowntime 完整移动先验 → 可放宽（储备清零且不再阻断贪心即刻）。</summary>
    public static CoverageObservation ObserveRelax(
        string variant,
        CombatFrame frame,
        BlmTurretLeaseObservation lease,
        string sourceDetail,
        int frameIndex = 0)
    {
        var hints = frame.WorldHints;
        var mob = hints.CasterMobility;
        var plan = hints.MovementPlan;
        var inputsSupplied = hints.IsAvailable && mob.IsAvailable && plan.IsAvailable && plan.SegmentCount > 0
            && frame.Player.CurrentTargetObjectId is not null && !IsTargetDummy(frame);
        var conditionMet = inputsSupplied && lease.PlanAllDowntime;
        var triggered = conditionMet
            && lease.CachedInstantFloor == 0
            && !lease.ReserveBlocksGreedySwift
            && !lease.ReserveBlocksGreedyTriple;
        var observedResult = triggered
            ? BlmCoverageExpectations.ResultRelaxed
            : BlmCoverageExpectations.ResultRelaxFailed;
        var detail = $"{sourceDetail}; planSegments={plan.SegmentCount}; untargetableInMs={plan.NextUntargetableInMs}; "
            + $"lease=[floor={lease.CachedInstantFloor}, blocksSwift={lease.ReserveBlocksGreedySwift}, blocksTriple={lease.ReserveBlocksGreedyTriple}, planAllDowntime={lease.PlanAllDowntime}]";
        return new CoverageObservation(
            BlmCoverageExpectations.CasePlanCoverage,
            variant,
            BlmCoverageExpectations.Seed,
            CoverageObserverKind.ProductionSensedJobConsumption,
            BlmCoverageExpectations.OpportunityRelax,
            $"{variant}:frame{frameIndex}",
            frameIndex,
            inputsSupplied,
            conditionMet,
            triggered,
            triggered,
            observedResult,
            detail);
    }

    /// <summary>存在可选中移动段（非 AllDowntime）→ 必须保留：需求快照非零且仍阻断贪心三连。</summary>
    public static CoverageObservation ObserveKeep(
        string variant,
        CombatFrame frame,
        BlmTurretLeaseObservation lease,
        string sourceDetail,
        int frameIndex = 0)
    {
        var hints = frame.WorldHints;
        var mob = hints.CasterMobility;
        var plan = hints.MovementPlan;
        var inputsSupplied = hints.IsAvailable && mob.IsAvailable && plan.IsAvailable && plan.SegmentCount > 0
            && frame.Player.CurrentTargetObjectId is not null && !IsTargetDummy(frame);
        var conditionMet = inputsSupplied && !lease.PlanAllDowntime;
        var triggered = conditionMet
            && lease.CachedInstantFloor > 0
            && lease.ReserveBlocksGreedyTriple;
        var observedResult = triggered
            ? BlmCoverageExpectations.ResultKept
            : BlmCoverageExpectations.ResultKeepFailed;
        var detail = $"{sourceDetail}; planSegments={plan.SegmentCount}; lease=[floor={lease.CachedInstantFloor}, "
            + $"blocksSwift={lease.ReserveBlocksGreedySwift}, blocksTriple={lease.ReserveBlocksGreedyTriple}, planAllDowntime={lease.PlanAllDowntime}]";
        return new CoverageObservation(
            BlmCoverageExpectations.CasePlanCoverage,
            variant,
            BlmCoverageExpectations.Seed,
            CoverageObserverKind.ProductionSensedJobConsumption,
            BlmCoverageExpectations.OpportunityKeep,
            $"{variant}:frame{frameIndex}",
            frameIndex,
            inputsSupplied,
            conditionMet,
            triggered,
            triggered,
            observedResult,
            detail);
    }

    /// <summary>先给完整 AllDowntime 计划，再在同一策略上撤回计划（保留生产感知）→ 保守门控必须重新生效。</summary>
    public static CoverageObservation ObserveWithdraw(
        string variant,
        CombatFrame relaxFrame,
        BlmTurretLeaseObservation relaxLease,
        CombatFrame withdrawnFrame,
        BlmTurretLeaseObservation withdrawnLease,
        string sourceDetail,
        int frameIndex = 1)
    {
        var relaxMob = relaxFrame.WorldHints.CasterMobility;
        var withdrawnMob = withdrawnFrame.WorldHints.CasterMobility;
        var withdrawnPlan = withdrawnFrame.WorldHints.MovementPlan;
        var inputsSupplied = relaxMob.IsAvailable
            && relaxFrame.WorldHints.IsAvailable
            && withdrawnFrame.WorldHints.IsAvailable
            && withdrawnMob.IsAvailable
            && relaxLease.PlanAllDowntime
            && !withdrawnPlan.CurrentlyUntargetable
            && withdrawnPlan.SegmentCount == 0
            && !IsTargetDummy(withdrawnFrame);
        var conditionMet = inputsSupplied
            && withdrawnMob.Regime == CasterMovementRegime.TurretHold
            && !withdrawnMob.HasStochasticPrior;
        var triggered = conditionMet
            && withdrawnLease.ReserveBlocksGreedySwift
            && withdrawnLease.ReserveBlocksGreedyTriple;
        var observedResult = triggered
            ? BlmCoverageExpectations.ResultWithdrawRearmed
            : BlmCoverageExpectations.ResultWithdrawLeftRelaxed;
        var detail = $"{sourceDetail}; before=[planAllDowntime={relaxLease.PlanAllDowntime}, floor={relaxLease.CachedInstantFloor}, "
            + $"blocksSwift={relaxLease.ReserveBlocksGreedySwift}, blocksTriple={relaxLease.ReserveBlocksGreedyTriple}]; "
            + $"after=[planSegments={withdrawnPlan.SegmentCount}, floor={withdrawnLease.CachedInstantFloor}, blocksSwift={withdrawnLease.ReserveBlocksGreedySwift}, "
            + $"blocksTriple={withdrawnLease.ReserveBlocksGreedyTriple}, planAllDowntime={withdrawnLease.PlanAllDowntime}]";
        return new CoverageObservation(
            BlmCoverageExpectations.CasePlanCoverage,
            variant,
            BlmCoverageExpectations.Seed,
            CoverageObserverKind.ProductionSensedJobConsumption,
            BlmCoverageExpectations.OpportunityWithdraw,
            $"{variant}:window1",
            frameIndex,
            inputsSupplied,
            conditionMet,
            triggered,
            triggered,
            observedResult,
            detail);
    }

    public static bool IsTargetDummy(CombatFrame frame)
    {
        if (frame.Player.CurrentTargetObjectId is not { } targetId)
            return false;
        foreach (var entity in frame.Entities.Span)
        {
            if (entity.ObjectId == targetId)
                return entity.IsDummy == true;
        }
        return false;
    }

    private static bool HasReadyLosslessInstant(CombatFrame frame)
    {
        var gauge = frame.JobGauge?.BlackMage;
        if (gauge is { PolyglotStacks: > 0 } || gauge is { IsParadoxActive: true })
            return true;
        foreach (var status in frame.Statuses.Span)
        {
            if (status.TargetObjectId == frame.Player.ObjectId
                && (status.StatusId == BlackMageJobFacts.FirestarterStatus
                    || status.StatusId == BlackMageJobFacts.ThunderheadStatus))
                return true;
        }
        return false;
    }
}
