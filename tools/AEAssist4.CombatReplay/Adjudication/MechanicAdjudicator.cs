using System.Numerics;
using AEAssist4.CombatReplay.Data;
using AEAssist4.CombatReplay.Engine;

namespace AEAssist4.CombatReplay.Adjudication;

/// <summary>
/// 零伤害四维裁判与 <c>HumanGhost</c> 对照器：
/// 在完全不依赖暴击/直击随机数与 Boss 血量耦合的前提下，
/// 客观结算机制生存硬门禁、减伤/防击退精准度、循环 Uptime（含零方差团辅加权威力）及相对真人的量化差值。
/// </summary>
public sealed class MechanicAdjudicator
{
    private readonly List<AnomalyMarker> _anomalies = [];
    private readonly List<ReplayHitEvent> _hitEvents = [];

    private int _unplannedHits;
    private int _fatalViolations;
    private int _coopViolations;
    private int _independentGroundTruthHits;
    private int _unmodeledGroundTruthHits;
    private float _minSafetyMarginYalms = float.MaxValue;
    private double _minSafetyMarginMs = double.MaxValue;

    private int _mitigationEvents;
    private int _mitigationCovered;
    private int _knockbackEvents;
    private int _knockbackImmuneCovered;
    private long _maxPhaseDriftMs;

    /// <summary>累计异常与关键事件标记。</summary>
    public IReadOnlyList<AnomalyMarker> Anomalies => _anomalies;

    /// <summary>累计受击判定事件。</summary>
    public IReadOnlyList<ReplayHitEvent> HitEvents => _hitEvents;

    /// <summary>记录一次空间危险判定（非预期受击 / 惊险擦边）。</summary>
    public void RecordHazardCheck(
        long atMs,
        string? phaseId,
        uint actionId,
        string? actionName,
        uint sourceDataId,
        bool isUnavoidable,
        bool wasHit,
        bool isFatal,
        Vector2 serverPlayerXZ,
        Vector2 ghostXZ,
        float safetyMarginYalms,
        double safetyMarginMs,
        string reason)
    {
        var safeMarginYalms = float.IsFinite(safetyMarginYalms) ? safetyMarginYalms : 0f;
        var safeMarginMs = double.IsFinite(safetyMarginMs) ? safetyMarginMs : 0.0;
        if (float.IsFinite(safetyMarginYalms) && safetyMarginYalms < _minSafetyMarginYalms)
            _minSafetyMarginYalms = safetyMarginYalms;
        if (double.IsFinite(safetyMarginMs) && safetyMarginMs < _minSafetyMarginMs)
            _minSafetyMarginMs = safetyMarginMs;

        _hitEvents.Add(new ReplayHitEvent
        {
            AtMs = atMs,
            PhaseId = phaseId,
            ActionId = actionId,
            ActionName = actionName,
            SourceDataId = sourceDataId,
            IsUnavoidable = isUnavoidable,
            WasHit = wasHit,
            ServerPlayerX = float.IsFinite(serverPlayerXZ.X) ? serverPlayerXZ.X : 0f,
            ServerPlayerZ = float.IsFinite(serverPlayerXZ.Y) ? serverPlayerXZ.Y : 0f,
            SafetyMarginYalms = safeMarginYalms,
            SafetyMarginMs = safeMarginMs,
            Reason = reason,
        });

        if (wasHit && !isUnavoidable)
        {
            _unplannedHits++;
            if (isFatal)
                _fatalViolations++;

            _anomalies.Add(new AnomalyMarker(
                atMs,
                isFatal ? "fatal-hit" : "unplanned-hit",
                isFatal ? "fatal" : "error",
                $"{actionName ?? $"Action {actionId}"}: {reason} (margin={safetyMarginYalms:F2}y)",
                serverPlayerXZ.X,
                serverPlayerXZ.Y,
                ghostXZ.X,
                ghostXZ.Y));
        }
    }

    /// <summary>记录一次独立 Lumina 读条几何基准捕获的空间受击（不改变 <see cref="FourDimScorecard.UnplannedHits"/> 口径）。</summary>
    public void RecordIndependentGroundTruthHit(
        long atMs,
        uint actionId,
        string? actionName,
        bool modeledInHazards,
        Vector2 serverPlayerXZ,
        Vector2 ghostXZ,
        float signedDistanceYalms,
        string shapeLabel)
    {
        _independentGroundTruthHits++;
        if (!modeledInHazards)
            _unmodeledGroundTruthHits++;

        _anomalies.Add(new AnomalyMarker(
            atMs,
            modeledInHazards ? "ground-truth-hit" : "unmodeled-ground-truth-hit",
            modeledInHazards ? "info" : "warn",
            $"{actionName ?? $"Action {actionId}"}: GT {shapeLabel} (modeled={modeledInHazards}, sdf={signedDistanceYalms:F2}y)",
            serverPlayerXZ.X,
            serverPlayerXZ.Y,
            ghostXZ.X,
            ghostXZ.Y));
    }

    /// <summary>记录一次多人协作违例（如分散炸队友）。</summary>
    public void RecordCoopViolation(long atMs, string summary, Vector2 playerXZ, Vector2 ghostXZ, bool isFatal = false)
    {
        _coopViolations++;
        if (isFatal)
            _fatalViolations++;
        _anomalies.Add(new AnomalyMarker(atMs, "coop-violation", isFatal ? "fatal" : "warn", summary, playerXZ.X, playerXZ.Y, ghostXZ.X, ghostXZ.Y));
    }

    /// <summary>记录一次死刑/全屏伤害结算帧的减伤覆盖评估。</summary>
    public void RecordMitigationCheck(long atMs, uint actionId, string? actionName, bool covered, Vector2 playerXZ, Vector2 ghostXZ)
    {
        _mitigationEvents++;
        if (covered)
            _mitigationCovered++;
        else
            _anomalies.Add(new AnomalyMarker(atMs, "mitigation-miss", "warn", $"Missing mitigation on {actionName ?? actionId.ToString()}", playerXZ.X, playerXZ.Y, ghostXZ.X, ghostXZ.Y));
    }

    /// <summary>记录一次击退机制结算帧的防击退免疫评估。</summary>
    public void RecordKnockbackCheck(long atMs, uint actionId, bool hadImmunity, Vector2 playerXZ, Vector2 ghostXZ)
    {
        _knockbackEvents++;
        if (hadImmunity)
            _knockbackImmuneCovered++;
        else
            _anomalies.Add(new AnomalyMarker(atMs, "knockback-exposed", "info", $"No knockback immunity on action {actionId}", playerXZ.X, playerXZ.Y, ghostXZ.X, ghostXZ.Y));
    }

    /// <summary>记录一次因滑步窗外移动造成的读条打断标记。</summary>
    public void RecordCastInterrupt(long atMs, Vector2 playerXZ, Vector2 ghostXZ, string summary)
    {
        _anomalies.Add(new AnomalyMarker(atMs, "cast-interrupt", "warn", summary, playerXZ.X, playerXZ.Y, ghostXZ.X, ghostXZ.Y));
    }

    /// <summary>记录阶段同步偏差。</summary>
    public void RecordPhaseSyncDrift(long driftMs)
    {
        var abs = Math.Abs(driftMs);
        if (abs > _maxPhaseDriftMs)
            _maxPhaseDriftMs = abs;
    }

    /// <summary>累计非预期可躲避受击次数。</summary>
    public int UnplannedHits => _unplannedHits;

    /// <summary>累计致死违例次数。</summary>
    public int FatalViolations => _fatalViolations;

    /// <summary>累计多人协作违例次数。</summary>
    public int CoopViolations => _coopViolations;

    /// <summary>当前是否已触发致死违例。</summary>
    public bool HasFatalViolation => _fatalViolations > 0;

    /// <summary>生存硬门禁是否通过（零非预期受击、零致死违例且零协作违例）。</summary>
    public bool PassedSurvivalGate => _unplannedHits == 0 && _fatalViolations == 0 && _coopViolations == 0;

    /// <summary>生成最终四维评分卡与 <see cref="HumanGhostComparison"/>。</summary>
    public (FourDimScorecard Scorecard, HumanGhostComparison GhostDiff) Finalize(
        SubstitutionDecision substitution,
        double activeDurationSec,
        double bossTargetableSec,
        int totalActionsUsed,
        int totalGcdCount,
        double totalBasePotency,
        double totalWeightedPotency,
        int castInterrupts,
        double positionalHitRate,
        int outOfRangeFailures,
        long outOfRangeLossMs,
        int displacementActionsApplied,
        double totalMoveDistanceYalms,
        int sprintActivations,
        double actionsInRaidBuffRatio,
        double? actualGcdUptime = null,
        int unforcedCastInterrupts = 0,
        int wastedDisplacements = 0,
        double stationaryTimeRatio = 0.0,
        double leyLinesSpatialHasteEfficiency = 1.0,
        double slidecastCoverageRatio = 1.0)
    {
        var safeActiveSec = double.IsFinite(activeDurationSec) ? Math.Max(0.1, activeDurationSec) : 0.1;
        var safeTargetableSec = double.IsFinite(bossTargetableSec) ? Math.Max(0.1, bossTargetableSec) : 0.1;
        var safeBasePotency = double.IsFinite(totalBasePotency) ? totalBasePotency : 0.0;
        var safeWeightedPotency = double.IsFinite(totalWeightedPotency) ? totalWeightedPotency : 0.0;
        var safePosHitRate = double.IsFinite(positionalHitRate) ? positionalHitRate : 0.0;
        var safeMoveDist = double.IsFinite(totalMoveDistanceYalms) ? totalMoveDistanceYalms : 0.0;
        var safeBuffRatio = double.IsFinite(actionsInRaidBuffRatio) ? actionsInRaidBuffRatio : 0.0;
        var safeStationary = double.IsFinite(stationaryTimeRatio) ? Math.Clamp(stationaryTimeRatio, 0.0, 1.0) : 0.0;
        var safeLlEff = double.IsFinite(leyLinesSpatialHasteEfficiency) ? Math.Clamp(leyLinesSpatialHasteEfficiency, 0.0, 1.0) : 1.0;
        var safeSlidecast = double.IsFinite(slidecastCoverageRatio) ? Math.Clamp(slidecastCoverageRatio, 0.0, 1.0) : 1.0;
        var gcdUptime = actualGcdUptime.HasValue && double.IsFinite(actualGcdUptime.Value)
            ? Math.Clamp(actualGcdUptime.Value, 0.0, 1.0)
            : Math.Clamp(totalGcdCount * 2.5 / safeTargetableSec, 0.0, 1.0);

        var scorecard = new FourDimScorecard
        {
            UnplannedHits = _unplannedHits,
            FatalViolations = _fatalViolations,
            CoopViolations = _coopViolations,
            MinSafetyMarginYalms = _minSafetyMarginYalms == float.MaxValue || !float.IsFinite(_minSafetyMarginYalms) ? 0f : _minSafetyMarginYalms,
            MinSafetyMarginMs = _minSafetyMarginMs == double.MaxValue || !double.IsFinite(_minSafetyMarginMs) ? 0.0 : _minSafetyMarginMs,
            MitigationCoverageRate = _mitigationEvents > 0 ? (double)_mitigationCovered / _mitigationEvents : 1.0,
            KnockbackImmunityRate = _knockbackEvents > 0 ? (double)_knockbackImmuneCovered / _knockbackEvents : 1.0,
            PhaseSyncDriftMs = _maxPhaseDriftMs,
            MitigationEventCount = _mitigationEvents,
            ActiveGcdUptime = gcdUptime,
            TotalActionsUsed = totalActionsUsed,
            TotalGcdCount = totalGcdCount,
            EffectivePotencyPerSec = safeWeightedPotency / safeActiveSec,
            TotalBasePotency = safeBasePotency,
            TotalWeightedPotency = safeWeightedPotency,
            CastInterrupts = castInterrupts,
            PositionalHitRate = safePosHitRate,
            OutOfRangeFailures = outOfRangeFailures,
            OutOfRangeLossMs = outOfRangeLossMs,
            DisplacementActionsApplied = displacementActionsApplied,
            TotalMoveDistanceYalms = safeMoveDist,
            SprintActivations = sprintActivations,
            ActionsInRaidBuffRatio = safeBuffRatio,
            UnforcedCastInterrupts = unforcedCastInterrupts,
            WastedDisplacements = wastedDisplacements,
            StationaryTimeRatio = safeStationary,
            LeyLinesSpatialHasteEfficiency = safeLlEff,
            SlidecastCoverageRatio = safeSlidecast,
            IndependentGroundTruthHits = _independentGroundTruthHits,
            UnmodeledGroundTruthHits = _unmodeledGroundTruthHits,
        };

        var ghost = substitution.Ghost;
        var scopeNote = substitution.Fidelity switch
        {
            SubstitutionFidelity.ExactJob => "ExactJob (full rotation + spatial parity)",
            SubstitutionFidelity.SameSubRole => "SameSubRole cross-job (uptime + raidbuff parity)",
            SubstitutionFidelity.SameRole => "SameRole cross-job (role uptime parity)",
            _ => substitution.IsCrossJob ? "Explicit cross-job" : "Explicit exact-job",
        };

        var ghostDiff = new HumanGhostComparison
        {
            Fidelity = substitution.Fidelity,
            IsCrossJob = substitution.IsCrossJob,
            GhostJob = ghost.JobId.ToString(),
            SubstituteJob = substitution.SubstituteJobId.ToString(),
            DeltaGcdCount = totalGcdCount - ghost.EstimatedGcdCount,
            DeltaUptimePct = (gcdUptime - ghost.EstimatedUptimeRatio) * 100.0,
            DeltaBurstInRaidBuffPct = (actionsInRaidBuffRatio - ghost.CastsInRaidBuffRatio) * 100.0,
            DeltaTravelDistanceYalms = totalMoveDistanceYalms - ghost.TotalMoveDistanceYalms,
            ComparisonScopeNote = scopeNote,
        };

        return (scorecard, ghostDiff);
    }
}
