using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;

namespace AEAssist4.Mechanics;

/// <summary>阶段编排评估所处的决策阶段。</summary>
public enum ChoreographyStage : byte
{
    /// <summary>当前无激活的编排提示。</summary>
    None = 0,
    /// <summary>软预站位漂移阶段（严格服从读条、黑魔纹与攻击环零 DPS 损失原则）。</summary>
    SoftDrift = 1,
    /// <summary>已触及动态不可逆点（PONR），升级为硬目标承诺。</summary>
    HardCommit = 2,
    /// <summary>多分支极小极大预站位阶段。</summary>
    BranchMinimax = 3,
    /// <summary>主动礼让交权给运行时动态传感器或已激活危险。</summary>
    YieldedToRuntimeSensor = 4
}

/// <summary>阶段编排规划器单帧输入快照（纯值类型，零堆分配）。</summary>
public readonly struct PhaseChoreographyInput
{
    /// <summary>当前逻辑时间（秒）。</summary>
    public float NowSec { get; init; }
    /// <summary>当前战斗总耗时（毫秒）。</summary>
    public long CombatElapsedMs { get; init; }
    /// <summary>当前时间轴阶段 ID（可选）。</summary>
    public string? TimelinePhaseId { get; init; }
    /// <summary>当前时间轴阶段已耗时（毫秒）。</summary>
    public long TimelinePhaseElapsedMs { get; init; }
    /// <summary>当前副本脚本阶段 ID（回退匹配用）。</summary>
    public string? EncounterStageId { get; init; }
    /// <summary>本地玩家当前 8 人职能位。</summary>
    public PartyPosition LocalPartyPosition { get; init; }
    /// <summary>本地玩家当前 XZ 坐标。</summary>
    public Vector2 PlayerXZ { get; init; }
    /// <summary>本地玩家当前移动速度（yalms/s）。</summary>
    public float MoveSpeedYalmsPerSec { get; init; }
    /// <summary>网络判定快照缓冲（秒）。</summary>
    public float SnapshotCushionSec { get; init; }
    /// <summary>安全边距阈值（yalms）。</summary>
    public float SafetyMarginYalms { get; init; }
    /// <summary>场地几何中心 XZ 坐标。</summary>
    public Vector2 ArenaCenterXZ { get; init; }
    /// <summary>是否存在有效战斗目标（目标相对坐标系使用）。</summary>
    public bool HasTarget { get; init; }
    /// <summary>战斗目标 XZ 坐标。</summary>
    public Vector2 TargetXZ { get; init; }
    /// <summary>战斗目标朝向弧度（游戏约定 <c>(sin f, cos f)</c>）。</summary>
    public float TargetFacingRad { get; init; }
    /// <summary>战斗目标目标圈半径（yalms）。</summary>
    public float TargetHitboxRadiusYalms { get; init; }
    /// <summary>运行时传感器是否已下发动态槽位或硬目标。</summary>
    public bool HasDynamicSlotOrGoal { get; init; }
    /// <summary>运行时动态分支掩码（非 0 表示传感器正在管理随机分支）。</summary>
    public byte ActiveDynamicBranchMask { get; init; }
    /// <summary>当前是否存在生效中或即将生效的静止/热病（NoMovement/Pyretic）窗口（命中时必须交权，禁止驱动走位）。</summary>
    public bool IsStillnessActiveOrImminent { get; init; }
}

/// <summary>阶段编排规划器单帧输出（纯值类型，零堆分配）。</summary>
public readonly struct PhaseChoreographyEvaluation
{
    /// <summary>当前决策阶段。</summary>
    public ChoreographyStage Stage { get; init; }
    /// <summary>匹配的编排提示 ID（无匹配时为空串）。</summary>
    public string CueId { get; init; }
    /// <summary>解析后的目标世界 XZ 坐标（固定锚点模式有效）。</summary>
    public Vector2 ResolvedAnchorXZ { get; init; }
    /// <summary>到达容差半径（yalms）。</summary>
    public float ToleranceYalms { get; init; }
    /// <summary>距离机制结算的剩余秒数。</summary>
    public float TimeToResolveSec { get; init; }
    /// <summary>当前软漂移线性插值权重。</summary>
    public float EffectiveSoftWeight { get; init; }
    /// <summary>硬承诺阶段生成的点位目标（仅 <see cref="ChoreographyStage.HardCommit"/> 有效）。</summary>
    public GoalSpec HardGoal { get; init; }
    /// <summary>分支极小极大安全区缓冲（仅 <see cref="ChoreographyStage.BranchMinimax"/> 有效）。</summary>
    public BranchSafeRegionBuffer8 BranchRegions { get; init; }
    /// <summary>有效分支位掩码。</summary>
    public byte BranchMask { get; init; }
}

/// <summary>
/// 声明式阶段编排规划器（零堆分配）：
/// 将攻略 JSON 预烘焙的编排提示在热路径上映射为软预站位场、动态不可逆点硬目标或多分支极小极大区域，
/// 并在检测到运行时动态槽位、交权动作 ID 或危险覆盖时立即主动交权。
/// </summary>
public static class PhaseChoreographyPlanner
{
    private const float HazardProbeLookaheadSec = 0.6f;
    private const float FutureHazardProbeLookaheadSec = 6.0f;

    /// <summary>评估当前帧生效的阶段编排决策（零堆分配）。</summary>
    public static PhaseChoreographyEvaluation Evaluate(
        DutyStrategyRuntime? strategy,
        in PhaseChoreographyInput input,
        in WalkableDomain domain,
        ReadOnlySpan<HazardPrimitive> activeHazards,
        ReadOnlySpan<uint> activeActionIds = default,
        ReadOnlySpan<HazardPrimitive> futureHazards = default)
    {
        if (strategy is null || !strategy.HasChoreographyCues || input.LocalPartyPosition == PartyPosition.None)
            return default;

        var cues = strategy.ChoreographyCues;
        var timelinePhaseHash = string.IsNullOrWhiteSpace(input.TimelinePhaseId)
            ? 0UL
            : MechanicsMath.Fnv1a64(input.TimelinePhaseId.AsSpan().Trim());
        var encounterStageHash = string.IsNullOrWhiteSpace(input.EncounterStageId)
            ? 0UL
            : MechanicsMath.Fnv1a64(input.EncounterStageId.AsSpan().Trim());

        var bestIdx = -1;
        var bestTtr = float.PositiveInfinity;
        var bestAssign = default(BakedChoreographyAssignment);

        for (var i = 0; i < cues.Length; i++)
        {
            ref readonly var cue = ref cues[i];
            float elapsedSec;
            if (cue.PhaseIdHash == 0UL)
            {
                elapsedSec = input.CombatElapsedMs * 0.001f;
            }
            else if (timelinePhaseHash != 0UL && cue.PhaseIdHash == timelinePhaseHash)
            {
                elapsedSec = input.TimelinePhaseElapsedMs * 0.001f;
            }
            else if (encounterStageHash != 0UL && cue.PhaseIdHash == encounterStageHash)
            {
                elapsedSec = input.CombatElapsedMs * 0.001f;
            }
            else
            {
                continue;
            }

            var ttr = cue.ResolveOffsetSec - elapsedSec;
            if (ttr > cue.PreMoveLeadSec || ttr < -cue.HoldAfterResolveSec)
                continue;

            if (!cue.TryFindAssignment(input.LocalPartyPosition, out var assign))
                continue;

            // 优先选择最近即将结算的正 ttr 提示；若均已过结算时刻则选择最接近 0 的活跃保持窗。
            var isBetter = bestIdx < 0
                || (ttr >= 0f && (bestTtr < 0f || ttr < bestTtr))
                || (ttr < 0f && bestTtr < 0f && ttr > bestTtr);
            if (isBetter)
            {
                bestIdx = i;
                bestTtr = ttr;
                bestAssign = assign;
            }
        }

        if (bestIdx < 0)
            return default;

        ref readonly var activeCue = ref cues[bestIdx];

        // 运行时传感器交权闸门：动态槽位/目标、静止/热病窗口或匹配交权动作 ID 时立即让权。
        if (activeCue.YieldOnDynamicSlot && (input.HasDynamicSlotOrGoal || input.ActiveDynamicBranchMask != 0))
            return Yielded(activeCue.Id, bestTtr);

        if (input.IsStillnessActiveOrImminent)
            return Yielded(activeCue.Id, bestTtr);

        if (activeCue.HandoffActionIdCount > 0)
        {
            for (var h = 0; h < activeHazards.Length; h++)
            {
                if (activeCue.ContainsHandoffActionId(activeHazards[h].Id))
                    return Yielded(activeCue.Id, bestTtr);
            }

            for (var a = 0; a < activeActionIds.Length; a++)
            {
                var actionId = activeActionIds[a];
                if (actionId != 0u && activeCue.ContainsHandoffActionId(actionId))
                    return Yielded(activeCue.Id, bestTtr);
            }
        }

        if (activeCue.Kind == ChoreographyCueKind.BranchMinimax)
            return EvaluateBranchMinimax(in activeCue, in bestAssign, bestTtr, in input, in domain, activeHazards, futureHazards);

        var anchor = bestAssign.Anchors[0];
        if (!TryResolveAnchorXZ(in anchor, in input, out var anchorXZ))
            return Yielded(activeCue.Id, bestTtr);

        if (!IsAnchorWalkableAndSafe(anchorXZ, in input, in domain, activeHazards, futureHazards, bestTtr))
            return Yielded(activeCue.Id, bestTtr);

        var distBeyondTol = MathF.Max(0f, Vector2.Distance(input.PlayerXZ, anchorXZ) - anchor.ToleranceYalms);
        var speed = MathF.Max(3.0f, input.MoveSpeedYalmsPerSec);
        var walkTimeNeededSec = (distBeyondTol / speed) + MathF.Max(0f, input.SnapshotCushionSec) + 0.25f;
        var effectivePonrSec = Math.Clamp(
            MathF.Max(activeCue.HardCommitLeadSec, walkTimeNeededSec),
            activeCue.HardCommitLeadSec,
            activeCue.PreMoveLeadSec);

        if (bestTtr > effectivePonrSec)
        {
            var span = MathF.Max(0.05f, activeCue.PreMoveLeadSec - effectivePonrSec);
            var progress = Math.Clamp((activeCue.PreMoveLeadSec - bestTtr) / span, 0f, 1f);
            var softWeight = activeCue.SoftStartWeight + ((activeCue.SoftPeakWeight - activeCue.SoftStartWeight) * progress);

            return new PhaseChoreographyEvaluation
            {
                Stage = ChoreographyStage.SoftDrift,
                CueId = activeCue.Id,
                ResolvedAnchorXZ = anchorXZ,
                ToleranceYalms = anchor.ToleranceYalms,
                TimeToResolveSec = bestTtr,
                EffectiveSoftWeight = softWeight
            };
        }

        var hardGoal = GoalSpec.CreatePointAnchor(
            anchorXZ,
            MathF.Max(0.35f, anchor.ToleranceYalms),
            anchorWeight: 4.0f) with
        {
            DeadlineSec = input.NowSec + MathF.Max(0.10f, bestTtr)
        };

        return new PhaseChoreographyEvaluation
        {
            Stage = ChoreographyStage.HardCommit,
            CueId = activeCue.Id,
            ResolvedAnchorXZ = anchorXZ,
            ToleranceYalms = anchor.ToleranceYalms,
            TimeToResolveSec = bestTtr,
            HardGoal = hardGoal
        };
    }

    private static PhaseChoreographyEvaluation EvaluateBranchMinimax(
        in BakedChoreographyCue cue,
        in BakedChoreographyAssignment assign,
        float ttr,
        in PhaseChoreographyInput input,
        in WalkableDomain domain,
        ReadOnlySpan<HazardPrimitive> activeHazards,
        ReadOnlySpan<HazardPrimitive> futureHazards)
    {
        Span<Vector2> validCenters = stackalloc Vector2[8];
        Span<float> validTols = stackalloc float[8];
        var validCount = 0;

        for (var i = 0; i < assign.AnchorCount && i < 8; i++)
        {
            var anchor = assign.Anchors[i];
            if (!TryResolveAnchorXZ(in anchor, in input, out var pt))
                continue;
            if (!IsAnchorWalkableAndSafe(pt, in input, in domain, activeHazards, futureHazards, ttr))
                continue;
            validCenters[validCount] = pt;
            validTols[validCount] = anchor.ToleranceYalms;
            validCount++;
        }

        if (validCount < 2)
            return Yielded(cue.Id, ttr);

        var regions = default(BranchSafeRegionBuffer8);
        byte mask = 0;
        var prob = 1f / validCount;
        var resolveIn = MathF.Max(0.15f, ttr);

        for (var i = 0; i < validCount; i++)
        {
            regions[i] = new BranchSafeRegion
            {
                BranchId = (byte)i,
                IsValid = true,
                SlidecastAllowanceSteps = 2,
                SafeCenterXZ = validCenters[i],
                SafeRadiusYalms = validTols[i],
                Probability = prob,
                ResolveInSec = resolveIn
            };
            mask |= (byte)(1 << i);
        }

        return new PhaseChoreographyEvaluation
        {
            Stage = ChoreographyStage.BranchMinimax,
            CueId = cue.Id,
            TimeToResolveSec = ttr,
            BranchRegions = regions,
            BranchMask = mask
        };
    }

    private static bool TryResolveAnchorXZ(
        in BakedAnchorSpec anchor,
        in PhaseChoreographyInput input,
        out Vector2 worldXZ)
    {
        if (anchor.Frame == ChoreographyReferenceFrame.ArenaWorld)
        {
            worldXZ = new Vector2(anchor.X, anchor.Z);
            return float.IsFinite(worldXZ.X) && float.IsFinite(worldXZ.Y);
        }

        Vector2 originXZ;
        Vector2 refNorth;
        var isTargetFrame = false;

        switch (anchor.Frame)
        {
            case ChoreographyReferenceFrame.ArenaCenter:
                originXZ = input.ArenaCenterXZ;
                refNorth = MechanicsMath.TrueNorthXZ;
                break;

            case ChoreographyReferenceFrame.Waymark:
                if (!anchor.HasResolvedWaymark)
                {
                    worldXZ = default;
                    return false;
                }
                originXZ = new Vector2(anchor.WaymarkWorldX, anchor.WaymarkWorldZ);
                refNorth = MechanicsMath.TrueNorthXZ;
                break;

            case ChoreographyReferenceFrame.TargetTrueNorth:
                if (!input.HasTarget)
                {
                    worldXZ = default;
                    return false;
                }
                originXZ = input.TargetXZ;
                refNorth = MechanicsMath.TrueNorthXZ;
                isTargetFrame = true;
                break;

            case ChoreographyReferenceFrame.TargetRelative:
                if (!input.HasTarget)
                {
                    worldXZ = default;
                    return false;
                }
                originXZ = input.TargetXZ;
                refNorth = MechanicsMath.NormalizeOrDefault(
                    MechanicsMath.DirectionFromFacing(input.TargetFacingRad),
                    MechanicsMath.TrueNorthXZ);
                isTargetFrame = true;
                break;

            default:
                worldXZ = default;
                return false;
        }

        var refEast = new Vector2(-refNorth.Y, refNorth.X);
        var (sinCw, cosCw) = MathF.SinCos(anchor.ClockwiseRad);
        var effRadius = isTargetFrame && anchor.HasHitboxOffset
            ? MathF.Max(0.5f, MathF.Max(0f, input.TargetHitboxRadiusYalms) + anchor.HitboxOffsetYalms)
            : anchor.RadiusYalms;

        worldXZ = originXZ
            + (effRadius * ((cosCw * refNorth) + (sinCw * refEast)))
            + (anchor.X * refEast)
            + (anchor.Z * (-refNorth));
        return float.IsFinite(worldXZ.X) && float.IsFinite(worldXZ.Y);
    }

    private static bool IsAnchorWalkableAndSafe(
        Vector2 anchorXZ,
        in PhaseChoreographyInput input,
        in WalkableDomain domain,
        ReadOnlySpan<HazardPrimitive> activeHazards,
        ReadOnlySpan<HazardPrimitive> futureHazards,
        float ttrSec)
    {
        if (!domain.ContainsWalkable(anchorXZ, input.NowSec))
            return false;

        var futureHorizon = MathF.Max(FutureHazardProbeLookaheadSec, MathF.Min(MathF.Max(0f, ttrSec), FutureHazardProbeLookaheadSec));
        if (ttrSec > 0f && !domain.ContainsWalkable(anchorXZ, input.NowSec + MathF.Min(ttrSec, FutureHazardProbeLookaheadSec)))
            return false;

        var activeProbeEnd = input.NowSec + HazardProbeLookaheadSec;
        if (HasHazardOverlapInWindow(activeHazards, anchorXZ, input.NowSec, activeProbeEnd, input.SafetyMarginYalms, cushionSec: 0f))
            return false;

        if (!futureHazards.IsEmpty)
        {
            var futureProbeEnd = input.NowSec + futureHorizon;
            var cushion = MathF.Max(0f, input.SnapshotCushionSec);
            if (HasHazardOverlapInWindow(futureHazards, anchorXZ, input.NowSec, futureProbeEnd, input.SafetyMarginYalms, cushion))
                return false;
        }

        return true;
    }

    private static bool HasHazardOverlapInWindow(
        ReadOnlySpan<HazardPrimitive> hazards,
        Vector2 anchorXZ,
        float nowSec,
        float probeEndSec,
        float safetyMarginYalms,
        float cushionSec)
    {
        for (var h = 0; h < hazards.Length; h++)
        {
            ref readonly var hz = ref hazards[h];
            if (hz.Kind == HazardKind.KnockbackPreImage || hz.DangerWeight <= 0f)
                continue;
            if (hz.EndSec < nowSec || (hz.StartSec - cushionSec) > probeEndSec)
                continue;
            var tStart = MathF.Max(nowSec, hz.StartSec);
            var tEnd = MathF.Min(probeEndSec, hz.EndSec);
            if (hz.IsMovingOrRotating && tEnd > tStart + 1e-4f)
            {
                if (HazardSweep.EvaluateMinSdf(in hz, anchorXZ, tStart, tEnd, safetyMarginYalms) < safetyMarginYalms)
                    return true;
            }
            else if (hz.SignedDistanceAt(anchorXZ, tStart) < safetyMarginYalms)
            {
                return true;
            }
        }
        return false;
    }

    private static PhaseChoreographyEvaluation Yielded(string cueId, float ttr) => new()
    {
        Stage = ChoreographyStage.YieldedToRuntimeSensor,
        CueId = cueId,
        TimeToResolveSec = ttr
    };
}
