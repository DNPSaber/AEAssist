using AEAssist4.ACR.Common;
using AEAssist4.CombatRoutine.Contracts;
using static AEAssist4.Jobs.BlackMage.BlackMageActions;
using static AEAssist4.Jobs.BlackMage.BlackMageJobFacts;

namespace AEAssist.ACR.BlackMageAI;

internal sealed partial class BlackMageTracker
{
    /// <summary>仅将全部脚本标量租约重置为默认值，不破坏战斗元素追踪状态。</summary>
    public void RestoreScriptDefaults()
    {
        _reserveMinInstants = 0;
        _reserveUntilMs = long.MinValue;
        _reservePrefer = BlmReservePrefer.Any;
        _reserveAllowPolyOvercap = true;
        _holdLeyLinesUntilMs = long.MinValue;
        _requestLeyLinesUntilMs = long.MinValue;
        _requestLeyLinesForceOverHold = false;
        _retraceMode = BlmRetraceMode.Auto;
        _retraceMinRemainingMs = -1;
        _retracePolicyUntilMs = long.MinValue;
        _requestRetraceUntilMs = long.MinValue;
        _requestBtlUntilMs = long.MinValue;
        _amMode = BlmAmMode.Auto;
        _amMinDistanceYalms = float.NaN;
        _amPolicyUntilMs = long.MinValue;
        _turretMode = BlmTurretMode.Conservative;
        _turretModeUntilMs = long.MinValue;
        _addRetargetMode = BlmAddRetargetMode.Default;
        _addRetargetUntilMs = long.MinValue;
    }

    public void SetReserveInstants(long nowMs, int minCharges, long durationMs, BlmReservePrefer prefer, bool allowPolyOvercap)
    {
        _reserveMinInstants = minCharges;
        _reserveUntilMs = minCharges > 0 ? nowMs + durationMs : long.MinValue;
        _reservePrefer = prefer;
        _reserveAllowPolyOvercap = allowPolyOvercap;
    }

    public void ReleaseReserve()
    {
        _reserveMinInstants = 0;
        _reserveUntilMs = long.MinValue;
        _reservePrefer = BlmReservePrefer.Any;
        _reserveAllowPolyOvercap = true;
    }

    public void HoldLeyLines(long nowMs, long durationMs) =>
        _holdLeyLinesUntilMs = nowMs + durationMs;

    public void ReleaseLeyLines() =>
        _holdLeyLinesUntilMs = long.MinValue;

    public void RequestLeyLines(long nowMs, long windowMs, bool forceOverHold)
    {
        _requestLeyLinesUntilMs = nowMs + windowMs;
        _requestLeyLinesForceOverHold = forceOverHold;
    }

    public void SetRetracePolicy(long nowMs, BlmRetraceMode mode, long minRemainingMs, long durationMs)
    {
        _retraceMode = mode;
        _retraceMinRemainingMs = minRemainingMs;
        _retracePolicyUntilMs = nowMs + durationMs;
    }

    public void RequestRetrace(long nowMs, long windowMs) =>
        _requestRetraceUntilMs = nowMs + windowMs;

    public void RequestBtl(long nowMs, long windowMs) =>
        _requestBtlUntilMs = nowMs + windowMs;

    public void SetAmPolicy(long nowMs, BlmAmMode mode, float minDistanceYalms, long durationMs)
    {
        _amMode = mode;
        _amMinDistanceYalms = minDistanceYalms;
        _amPolicyUntilMs = nowMs + durationMs;
    }

    public void SetTurretMode(long nowMs, BlmTurretMode mode, long durationMs)
    {
        _turretMode = mode;
        _turretModeUntilMs = nowMs + durationMs;
    }

    public void SetAddRetargetMode(long nowMs, BlmAddRetargetMode mode, long durationMs)
    {
        _addRetargetMode = mode;
        _addRetargetUntilMs = nowMs + durationMs;
    }

    /// <summary>获取当前帧有效的非 Boss 小怪转火模式。</summary>
    public BlmAddRetargetMode GetActiveAddRetargetMode(long nowMs) =>
        _addRetargetUntilMs != long.MinValue && nowMs <= _addRetargetUntilMs
            ? _addRetargetMode
            : BlmAddRetargetMode.Default;

    private void ExpireLeases(long nowMs)
    {
        if (_reserveUntilMs != long.MinValue && nowMs > _reserveUntilMs)
            ReleaseReserve();
        if (_holdLeyLinesUntilMs != long.MinValue && nowMs > _holdLeyLinesUntilMs)
            _holdLeyLinesUntilMs = long.MinValue;
        if (_requestLeyLinesUntilMs != long.MinValue && nowMs > _requestLeyLinesUntilMs)
        {
            _requestLeyLinesUntilMs = long.MinValue;
            _requestLeyLinesForceOverHold = false;
        }
        if (_retracePolicyUntilMs != long.MinValue && nowMs > _retracePolicyUntilMs)
        {
            _retraceMode = BlmRetraceMode.Auto;
            _retraceMinRemainingMs = -1;
            _retracePolicyUntilMs = long.MinValue;
        }
        if (_requestRetraceUntilMs != long.MinValue && nowMs > _requestRetraceUntilMs)
            _requestRetraceUntilMs = long.MinValue;
        if (_requestBtlUntilMs != long.MinValue && nowMs > _requestBtlUntilMs)
            _requestBtlUntilMs = long.MinValue;
        if (_amPolicyUntilMs != long.MinValue && nowMs > _amPolicyUntilMs)
        {
            _amMode = BlmAmMode.Auto;
            _amMinDistanceYalms = float.NaN;
            _amPolicyUntilMs = long.MinValue;
        }
        if (_turretModeUntilMs != long.MinValue && nowMs > _turretModeUntilMs)
        {
            _turretMode = BlmTurretMode.Conservative;
            _turretModeUntilMs = long.MinValue;
        }
        if (_addRetargetUntilMs != long.MinValue && nowMs > _addRetargetUntilMs)
        {
            _addRetargetMode = BlmAddRetargetMode.Default;
            _addRetargetUntilMs = long.MinValue;
        }
    }

    private void UpdateCvarReserveScalars(
        ICombatFrame frame,
        long nowMs,
        AcrTimelineView? timeline,
        byte playerBuffs,
        long dotRemainingMs,
        bool inHighBuff,
        bool hasAttackTarget)
    {
        var level = frame.Player.Level ?? 0;
        var gcdMs = frame.ExecutionWindow.GcdDurationMs is > 0 and var rawGcd
            ? (int)Math.Clamp(rawGcd, 1_500L, 3_000L)
            : 2_500;
        var gauge = frame.JobGauge?.BlackMage;
        var timelineNowMs = TimelineNowMs(frame);
        var downtime = BlackMageDowntimeBudget.Resolve(frame, timeline, timelineNowMs, hasAttackTarget);
        _lastDowntime = downtime;
        var nextDowntimeMs = downtime.NextDowntimeInMs;
        var planEval = EvaluateMovementPlan(frame, level, gauge, playerBuffs, dotRemainingMs, gcdMs, hasAttackTarget, in downtime);
        var mob = frame.WorldHints.CasterMobility;
        var isEmergency = mob.IsAvailable && mob.Regime == CasterMovementRegime.EmergencyBreak;
        var rawCommitment = planEval.Commitment;
        _latestCommitment = ApplyCommitmentHysteresis(
            in rawCommitment,
            nowMs,
            frame.Player.IsCasting == true,
            frame.Player.CastActionId ?? 0u,
            isEmergency);
        _planUsesSlidecastChain = planEval.UsesSlidecastChain;
        _planSlidecastChainK = planEval.SlidecastChainK;
        _planSlidecastCastMs = planEval.PlannedSlidecastCastMs;
        _planAllDowntime = planEval.AllDowntime;

        var scriptReserveMin = _reserveUntilMs != long.MinValue && nowMs <= _reserveUntilMs
            ? _reserveMinInstants
            : 0;
        var hasStoch = mob.IsAvailable && mob.HasStochasticPrior;
        if (hasStoch)
            _lastStochasticWindowSeenMs = nowMs;

        // 上天/全段重叠不可选中窗口：不预留任何瞬发资源。
        if (planEval.HasPlan && planEval.AllDowntime)
        {
            _cachedInstantFloor = 0;
            _cachedPolyFloor = 0;
            _reserveBlocksGreedySwift = false;
            _reserveBlocksGreedyTriple = false;
            _reserveConservative = false;
            _reserveCoverageKnown = true;
            return;
        }

        var fightRemainingMs = timeline is not null ? timeline.FightRemainingMs(frame, timelineNowMs) : long.MaxValue;
        var fightEnding = fightRemainingMs <= Math.Max(10_000L, gcdMs * 5L);
        var downtimeSoon = downtime.IsImminent(gcdMs * 2L) && downtime.AutoRelaxEligible;
        // 终战收尾与停手迫近只放宽自动储备；脚本/人工保留下限（scriptReserveMin）继续参与 rInst 与阻断。
        var autoReserveRelaxed = fightEnding || downtimeSoon;

        var liveMechanicsConservative = mob.IsAvailable
            && _turretMode == BlmTurretMode.Conservative
            && frame.Encounter.InCombat == true
            && !(hasAttackTarget && IsCurrentTargetDummy(frame));

        ref readonly var tune = ref BlackMageTuning.Active;
        var alpha = Math.Clamp(tune.StochasticCvarAlpha, 0.0, 1.0);
        var rMax = Math.Max(0, (int)Math.Round(tune.StochasticMaxReserveInstants));

        int mergedDemand;
        bool coverageKnown;
        if (autoReserveRelaxed)
        {
            mergedDemand = 0;
            coverageKnown = true;
        }
        else
        {
            var stochDemand = BlackMageForecastDemand.ComputeStochasticDemand(in mob, gcdMs, alpha, rMax);
            var movementPlan = frame.WorldHints.MovementPlan;
            mergedDemand = BlackMageForecastDemand.MergeInstantDemand(
                hasPlan: planEval.HasPlan,
                planAllDowntime: false,
                planHorizonMs: movementPlan.IsAvailable ? movementPlan.HorizonMs : 0,
                planDemandGcds: planEval.DemandInstantGcds,
                hasStoch: hasStoch,
                stochHorizonMs: mob.StochasticWindowHorizonMs,
                stochDemandGcds: stochDemand,
                out coverageKnown);
        }

        // 只有随机先验存在且视界来源覆盖充分（或已到终战/停手放宽窗口）才放宽保守；仅移动计划不单独解除保守档。
        var relaxable = autoReserveRelaxed || (hasStoch && coverageKnown);
        var conservative = liveMechanicsConservative && !relaxable;
        var rInst = Math.Max(scriptReserveMin, Math.Min(rMax, mergedDemand));

        var polyglot = gauge?.PolyglotStacks ?? 0;
        var maxPoly = MaxPolyglotForLevel(level);
        var tripleCharges = level >= TriplecastLevel
            ? (int)(FrameQuery.Action(frame, Triplecast.Key)?.CurrentCharges ?? 0)
            : 0;
        var swiftActive = (playerBuffs & BlackMagePolicy.BuffSwiftcast) != 0;
        var tripleActive = (playerBuffs & BlackMagePolicy.BuffTriplecast) != 0;
        var tripleActiveStacks = tripleActive
            ? (playerBuffs & BlackMagePolicy.TriplecastStacksMask) >> BlackMagePolicy.TriplecastStacksShift
            : 0;
        var swiftReady = level >= SwiftcastLevel && !swiftActive && BlackMagePolicy.Ready(frame, Swiftcast);
        var swiftAvail = (swiftActive ? 1 : 0) + (swiftReady ? 1 : 0);
        var tripleStacks = tripleCharges * 3 + tripleActiveStacks;
        var paradoxReady = level >= ParadoxLevel && gauge is { IsParadoxActive: true } ? 1 : 0;
        var f3pReady = (playerBuffs & BlackMagePolicy.BuffFirestarter) != 0 ? 1 : 0;
        var thunderhead = (playerBuffs & BlackMagePolicy.BuffThunderhead) != 0;
        var lowDot = dotRemainingMs <= (long)Math.Round(tune.MoveThunderMaxRemainingMs);
        var thunderUrgent = thunderhead && lowDot ? 1 : 0;
        var nextFireIVCost = (gauge?.UmbralHearts ?? 0) > 0 ? FireIVMpCost : FireIVMpCost * 2;
        var despairReady = level >= FlareStarLevel
            && gauge is { InAstralFire: true } afGauge
            && (frame.Player.CurrentMp ?? 0) >= DespairMinMp
            && ((frame.Player.CurrentMp ?? 0) < nextFireIVCost
                || afGauge.AstralSoulStacks >= AstralSoulCap)
            ? 1
            : 0;
        var nonPolyInstants = tripleStacks + swiftAvail + paradoxReady + f3pReady + thunderUrgent + despairReady;
        var iAvail = polyglot + nonPolyInstants;

        var overcapWindowMs = Math.Max(5_000L, (long)(gcdMs * tune.PolyOvercapWindowGcds));
        var enochianRemMs = gauge?.EnochianRemainingMs ?? 0;
        var polyOvercapping = maxPoly > 0 && polyglot >= maxPoly && enochianRemMs > 0 && enochianRemMs <= overcapWindowMs;
        var endDumpWindowMs = Math.Max(overcapWindowMs, (long)polyglot * gcdMs + gcdMs);
        var dumpForEnd = fightRemainingMs <= endDumpWindowMs
            || (fightEnding && polyglot > 0 && (gauge is not { InAstralFire: true } || (frame.Player.CurrentMp ?? 0) < FireIVMpCost));
        var polyDowntimeMaxMs = (long)Math.Round(tune.PolyDowntimeDumpMaxMs);
        var dumpForDowntime = downtimeSoon
            || (maxPoly > 0
                && polyglot >= maxPoly
                && nextDowntimeMs > 0
                && nextDowntimeMs <= polyDowntimeMaxMs
                && enochianRemMs > 0
                && enochianRemMs <= nextDowntimeMs + 5_000);
        var plan = frame.WorldHints.MovementPlan;
        var inUntargetableWindow = !hasAttackTarget
            || (plan.IsAvailable && plan.CurrentlyUntargetable)
            || nextDowntimeMs == 0;

        var polyCap = Math.Max(0, maxPoly - 1);
        int polyFloor;
        if (inHighBuff || polyOvercapping || dumpForEnd || dumpForDowntime || inUntargetableWindow)
        {
            polyFloor = 0;
        }
        else
        {
            polyFloor = Math.Clamp(mergedDemand - nonPolyInstants, 0, polyCap);
            if (scriptReserveMin > 0 && _reservePrefer == BlmReservePrefer.Xenoglossy)
                polyFloor = Math.Min(polyCap, Math.Max(polyFloor, Math.Min(scriptReserveMin, 2)));
        }

        var dRes = Math.Max(0.0, rInst - iAvail);
        _cachedInstantFloor = rInst;
        _cachedPolyFloor = polyFloor;
        _reserveBlocksGreedySwift = (rInst > 0 && iAvail <= rInst + 1.0) || conservative;
        _reserveBlocksGreedyTriple = dRes > 0.0 || conservative;
        _reserveConservative = conservative;
        _reserveCoverageKnown = coverageKnown;
    }

    private static bool IsCurrentTargetDummy(ICombatFrame frame)
    {
        if (frame.Player.CurrentTargetObjectId is not { } targetId || targetId == 0)
            return false;

        var entities = frame.Entities.Span;
        for (var i = 0; i < entities.Length; i++)
        {
            ref readonly var entity = ref entities[i];
            if (entity.ObjectId == targetId)
                return entity.IsDummy == true;
        }

        return false;
    }
}
