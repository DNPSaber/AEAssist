using System.Numerics;
using AEAssist4.Mechanics;

namespace AEAssist4.CombatReplay.Engine;

/// <summary>Matches cast start, completion and impact records.</summary>
public sealed partial class TriEngineReplayRunner
{
    /// <summary>在给定危险列表与评估时刻下计算最差匹配危险原语及 SDF，供回放裁决与单测共用。</summary>
    public static bool TryComputeWorstActiveHazardHit(
        IReadOnlyList<(HazardPrimitive Primitive, uint ActionId, uint RuleId)> hazards,
        uint actionId,
        float? facingRad,
        bool isNonSpatialOrRaidwide,
        float evalSec,
        Vector2 serverPosXZ,
        out HazardPrimitive worst,
        out float worstSdf)
    {
        var hasExplicitActionMatch = false;
        if (actionId != 0u)
        {
            for (var h = 0; h < hazards.Count; h++)
            {
                var item = hazards[h];
                if (IsHazardSkippedInEvaluation(in item.Primitive, item.RuleId))
                    continue;
                if (item.ActionId == actionId)
                {
                    hasExplicitActionMatch = true;
                    break;
                }
            }
        }

        // 仅评估与当前结算时间窗重叠且 ActionId 匹配（或未绑定 ActionId 且临近结算）的有效危险原语，并按评估时刻采样移动/旋转几何。
        var hasAlignedDirectional = false;
        if (facingRad.HasValue)
        {
            var aeFacing = facingRad.Value;
            for (var h = 0; h < hazards.Count; h++)
            {
                var item = hazards[h];
                var hz = item.Primitive;
                if (IsHazardSkippedInEvaluation(in hz, item.RuleId))
                    continue;
                var match = item.ActionId != 0u
                    ? actionId == item.ActionId && evalSec >= hz.StartSec - 0.15f && evalSec <= hz.EndSec + 0.40f && (hz.EndSec - evalSec) <= 0.55f
                    : !hasExplicitActionMatch && !isNonSpatialOrRaidwide && evalSec >= hz.StartSec - 0.15f && evalSec <= hz.EndSec + 0.20f && (hz.EndSec - evalSec) <= 0.55f;
                if (!match)
                    continue;
                var evalHz = hz.IsMovingOrRotating ? hz.AtTime(evalSec) : hz;
                if (evalHz.Kind is HazardKind.Cone or HazardKind.Rect
                    && MathF.Abs(MathF.IEEERemainder(evalHz.FacingRadians - aeFacing, MathF.Tau)) <= 0.40f)
                {
                    hasAlignedDirectional = true;
                    break;
                }
            }
        }

        worstSdf = float.MaxValue;
        worst = default;
        for (var h = 0; h < hazards.Count; h++)
        {
            var item = hazards[h];
            var hz = item.Primitive;
            if (IsHazardSkippedInEvaluation(in hz, item.RuleId))
                continue;
            bool match;
            if (item.ActionId != 0u)
            {
                match = actionId == item.ActionId
                    && evalSec >= hz.StartSec - 0.15f
                    && evalSec <= hz.EndSec + 0.40f
                    && (hz.EndSec - evalSec) <= 0.55f;
            }
            else
            {
                match = !hasExplicitActionMatch
                    && !isNonSpatialOrRaidwide
                    && evalSec >= hz.StartSec - 0.15f
                    && evalSec <= hz.EndSec + 0.20f
                    && (hz.EndSec - evalSec) <= 0.55f;
            }

            if (!match)
                continue;

            var evalHz = hz.IsMovingOrRotating ? hz.AtTime(evalSec) : hz;
            if (hasAlignedDirectional
                && evalHz.Kind is HazardKind.Cone or HazardKind.Rect
                && MathF.Abs(MathF.IEEERemainder(evalHz.FacingRadians - facingRad!.Value, MathF.Tau)) > 0.40f)
            {
                continue;
            }

            var sdf = evalHz.SignedDistance(serverPosXZ);
            if (sdf < worstSdf)
            {
                worstSdf = sdf;
                worst = evalHz;
            }
        }

        return worstSdf != float.MaxValue;
    }

    private static void RecordCompletedCastSnapshot(
        Dictionary<(ulong SourceObjId, uint ActionId), List<CompletedCastSnapshot>> store,
        ulong srcObjId,
        CompletedCastSnapshot snapshot,
        long elapsedMs)
    {
        var key = (srcObjId, snapshot.ActionId);
        if (!store.TryGetValue(key, out var list))
        {
            list = new List<CompletedCastSnapshot>(4);
            store[key] = list;
        }

        var minKeepMs = elapsedMs - 2_000L;
        for (var i = list.Count - 1; i >= 0; i--)
        {
            if (list[i].EndAtMs < minKeepMs)
                list.RemoveAt(i);
        }

        list.Add(snapshot);
    }

    private static bool TryFindCompletedCastSnapshot(
        Dictionary<(ulong SourceObjId, uint ActionId), List<CompletedCastSnapshot>> store,
        ulong srcObjId,
        uint actionId,
        long elapsedMs,
        out CompletedCastSnapshot snapshot)
    {
        snapshot = default;
        if (!store.TryGetValue((srcObjId, actionId), out var list) || list.Count == 0)
            return false;

        var foundInWindow = false;
        var bestWindowEnd = long.MinValue;
        var bestFallbackEnd = long.MinValue;
        var fallbackFound = false;

        for (var i = 0; i < list.Count; i++)
        {
            var s = list[i];
            if (s.EndAtMs <= 0L || s.EndAtMs > elapsedMs)
                continue;

            if (s.EndAtMs < elapsedMs && (elapsedMs - s.EndAtMs) <= CastSnapshotEvaluationWindowMs)
            {
                if (!foundInWindow || s.EndAtMs > bestWindowEnd)
                {
                    foundInWindow = true;
                    bestWindowEnd = s.EndAtMs;
                    snapshot = s;
                }
                continue;
            }

            if (!foundInWindow && (!fallbackFound || s.EndAtMs > bestFallbackEnd))
            {
                fallbackFound = true;
                bestFallbackEnd = s.EndAtMs;
                snapshot = s;
            }
        }

        return foundInWindow || fallbackFound;
    }

    /// <summary>在多条重叠/高频同源读条完成快照中，选取最接近且落入回溯窗口的快照结束时刻（毫秒）。</summary>
    public static long? SelectBestCompletedCastEndAtMs(IReadOnlyList<long> candidateEndAtMs, long elapsedMs)
    {
        long? bestInWindow = null;
        long? bestFallback = null;
        for (var i = 0; i < candidateEndAtMs.Count; i++)
        {
            var end = candidateEndAtMs[i];
            if (end <= 0L || end > elapsedMs)
                continue;

            if (end < elapsedMs && (elapsedMs - end) <= CastSnapshotEvaluationWindowMs)
            {
                if (!bestInWindow.HasValue || end > bestInWindow.Value)
                    bestInWindow = end;
            }
            else if (!bestFallback.HasValue || end > bestFallback.Value)
            {
                bestFallback = end;
            }
        }

        return bestInWindow ?? bestFallback;
    }

    private static Vector2 ResolveCastSnapshotServerPosXZ(
        ClientPositionPacketQuantizer quantizer,
        long snapSimTimeMs,
        Vector2 fallbackServerPosXZ)
    {
        var state = quantizer.GetServerStateAt(snapSimTimeMs);
        return state.HasArrived ? state.PositionXZ : fallbackServerPosXZ;
    }

    private static CompletedCastSnapshot CaptureCompletedCastSnapshot(
        ulong srcObjId,
        in ActiveCastEntry entry,
        ReplayTimelineEvent ae,
        Dictionary<long, ReplayActorTrack> actorById,
        Dictionary<ulong, Vector2> lastKnownActorPosXZ,
        Dictionary<ulong, float> lastKnownActorFacing,
        long elapsedMs)
    {
        var srcPos = lastKnownActorPosXZ.TryGetValue(srcObjId, out var lp)
            ? lp
            : ResolveEventPosition(ae, actorById, elapsedMs);
        var facing = entry.RotationRad
            ?? ae.FacingRad
            ?? (lastKnownActorFacing.TryGetValue(srcObjId, out var lf) ? lf : ResolveEventFacing(ae, actorById, elapsedMs));
        return new CompletedCastSnapshot(
            entry.ActionId,
            srcPos,
            entry.LocationXZ,
            facing,
            entry.TargetObjectId,
            entry.EndAtMs);
    }
}
