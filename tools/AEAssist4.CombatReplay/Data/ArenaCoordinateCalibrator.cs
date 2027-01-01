using System.Numerics;
using AEAssist4.CombatReplay.Waymarks;

namespace AEAssist4.CombatReplay.Data;

/// <summary>
/// FFLogs 坐标系两级自动标定器：
/// 1. 不依赖场地标点：自动检测 <c>100x</c> 缩放并基于全员去极值质心与已知绝本/高难标准场地中心对齐平移；
/// 2. 若存在可选场地标点，仅用于输出 <see cref="ArenaCalibrationReport.WaymarkCrossCheckErrorYalms"/> 偏差校验值，绝不作为前置依赖。
/// </summary>
public static class ArenaCoordinateCalibrator
{
    private static readonly Dictionary<string, Vector2> KnownArenaCenters = new(StringComparer.OrdinalIgnoreCase)
    {
        ["ucob"] = new(0f, 0f),
        ["uwu"] = new(100f, 100f),
        ["tea"] = new(100f, 100f),
        ["dsr"] = new(100f, 100f),
        ["dsw1"] = new(100f, 100f),
        ["dsw2"] = new(100f, 100f),
        ["top"] = new(100f, 100f),
        ["fru"] = new(100f, 100f),
        ["dmu"] = new(100f, 100f),
        ["dmad"] = new(100f, 100f),
        ["m1s"] = new(100f, 100f),
        ["m2s"] = new(100f, 100f),
        ["m3s"] = new(100f, 100f),
        ["m4s"] = new(100f, 100f),
        ["m5s"] = new(100f, 100f),
        ["m6s"] = new(100f, 100f),
        ["m7s"] = new(100f, 100f),
        ["m8s"] = new(100f, 100f),
        ["m9s"] = new(100f, 100f),
        ["m10s"] = new(100f, 100f),
        ["m11s"] = new(100f, 100f),
        ["m12s"] = new(100f, 100f),
        ["ex70a"] = new(100f, 100f),
        ["ex70b"] = new(100f, 100f),
        ["ex71"] = new(100f, 100f),
        ["ex72"] = new(100f, 100f),
        ["ex73"] = new(100f, 100f),
        ["ex74"] = new(100f, 100f),
        ["ex75"] = new(100f, 100f),
        ["ex_mh"] = new(100f, 100f),
        ["ch01"] = new(100f, 100f),
        ["q1"] = new(-600f, -300f),
        ["un5"] = new(0f, 0f),
    };

    private static readonly Dictionary<uint, Vector2> KnownTerritoryCenters = new()
    {
        [733u] = new(0f, 0f),
        [777u] = new(100f, 100f),
        [887u] = new(100f, 100f),
        [968u] = new(100f, 100f),
        [1122u] = new(100f, 100f),
        [1196u] = new(100f, 100f),
        [1201u] = new(100f, 100f),
        [1226u] = new(100f, 100f),
        [1228u] = new(100f, 100f),
        [1230u] = new(100f, 100f),
        [1232u] = new(100f, 100f),
        [1238u] = new(100f, 100f),
        [1241u] = new(100f, 100f),
        [1243u] = new(100f, 100f),
        [1257u] = new(100f, 100f),
        [1259u] = new(100f, 100f),
        [1261u] = new(100f, 100f),
        [1263u] = new(100f, 100f),
        [1271u] = new(100f, 100f),
        [1296u] = new(100f, 100f),
        [1306u] = new(100f, 100f),
        [1308u] = new(100f, 100f),
        [1311u] = new(-600f, -300f),
        [1321u] = new(100f, 100f),
        [1323u] = new(100f, 100f),
        [1325u] = new(100f, 100f),
        [1327u] = new(100f, 100f),
        [1362u] = new(100f, 100f),
        [1363u] = new(100f, 100f),
        [1372u] = new(0f, 0f),
    };

    /// <summary>尝试按副本键或 TerritoryId 解析已知标准场地中心。</summary>
    public static bool TryResolveKnownCenter(string? encounterKey, uint territoryId, out Vector2 center)
    {
        if (!string.IsNullOrWhiteSpace(encounterKey) && KnownArenaCenters.TryGetValue(encounterKey, out center))
            return true;
        if (territoryId != 0 && KnownTerritoryCenters.TryGetValue(territoryId, out center))
            return true;
        center = default;
        return false;
    }

    /// <summary>按副本键或 TerritoryId 解析标准场地中心；未知时返回 (100, 100)。</summary>
    public static Vector2 ResolveKnownCenter(string? encounterKey, uint territoryId)
        => TryResolveKnownCenter(encounterKey, territoryId, out var center) ? center : new Vector2(100f, 100f);

    /// <summary>
    /// 对给定 <see cref="ReplayFightTimeline"/> 执行无标点强依赖的自动缩放+平移标定，并返回新时间线与标定报告。
    /// </summary>
    public static (ReplayFightTimeline CalibratedTimeline, ArenaCalibrationReport Report) Calibrate(
        ReplayFightTimeline timeline,
        string? encounterKey = null,
        WaymarkPresetDocument? optionalWaymarks = null)
    {
        ArgumentNullException.ThrowIfNull(timeline);

        var xs = new List<float>(256);
        var zs = new List<float>(256);
        var earlyXs = new List<float>(128);
        var earlyZs = new List<float>(128);
        var playerXs = new List<float>(192);
        var playerZs = new List<float>(192);
        var rawPoints = new List<Vector2>(256);
        foreach (var actor in timeline.Actors)
        {
            if (actor.Kind is not (ReplayEntityKind.Player or ReplayEntityKind.Boss))
                continue;
            var isPlayer = actor.Kind == ReplayEntityKind.Player;
            foreach (var wp in actor.Waypoints)
            {
                if (!float.IsFinite(wp.X) || !float.IsFinite(wp.Z))
                    continue;
                if (wp.X == 0f && wp.Z == 0f && actor.Waypoints.Count > 1)
                    continue;
                xs.Add(wp.X);
                zs.Add(wp.Z);
                rawPoints.Add(new Vector2(wp.X, wp.Z));
                if (wp.AtMs <= 60_000L)
                {
                    earlyXs.Add(wp.X);
                    earlyZs.Add(wp.Z);
                }
                if (isPlayer)
                {
                    playerXs.Add(wp.X);
                    playerZs.Add(wp.Z);
                }
            }
        }

        var hasKnownCenter = TryResolveKnownCenter(encounterKey ?? timeline.ModuleKeyHint, timeline.TerritoryId, out var targetCenter);
        if (!hasKnownCenter)
            targetCenter = new Vector2(100f, 100f);
        if (xs.Count == 0)
        {
            var emptyReport = new ArenaCalibrationReport
            {
                CoordScale = 1.0f,
                TargetCenterX = targetCenter.X,
                TargetCenterZ = targetCenter.Y,
                Confidence = 0f,
                Source = "no-samples",
                SampleCount = 0,
            };
            return (timeline, emptyReport);
        }

        xs.Sort();
        zs.Sort();

        // 计算去极值 (P10..P90) 质心与跨度。
        var rawCentroidX = TrimmedMean(xs, 0.1f);
        var rawCentroidZ = TrimmedMean(zs, 0.1f);
        var spanX = Percentile(xs, 0.95f) - Percentile(xs, 0.05f);
        var spanZ = Percentile(zs, 0.95f) - Percentile(zs, 0.05f);
        var maxSpan = MathF.Max(spanX, spanZ);

        // 先计算开场 60s 跨度，避免多场地原生副本（如 1048 究极神兵双场地）因总跨度 > 400y 被误缩 100 倍。
        var earlySpan = maxSpan;
        if (earlyXs.Count >= 2)
        {
            earlyXs.Sort();
            earlyZs.Sort();
            earlySpan = MathF.Max(
                Percentile(earlyXs, 0.95f) - Percentile(earlyXs, 0.05f),
                Percentile(earlyZs, 0.95f) - Percentile(earlyZs, 0.05f));
        }
        else if (earlyXs.Count == 1)
        {
            earlySpan = 0f;
        }

        // FFLogs v2 坐标有时以厘米级 ×100 导出（例如 10000 对应 100y，或 UCOB 中心 0 附近开场跨度 2000~4000）。
        // 避免将真实 yalm 大型走廊/双场地原生本及远离原点的原生副本（如 q1 中心 (-600,-300)）误缩 100 倍。
        var rawCenter = new Vector2(rawCentroidX, rawCentroidZ);
        var farFromTarget = !hasKnownCenter || Vector2.Distance(rawCenter, targetCenter) > 100f;
        var shouldScaleDown = (farFromTarget && (MathF.Abs(rawCentroidX) > 2000f || MathF.Abs(rawCentroidZ) > 2000f))
            || (maxSpan > 400f && (earlySpan > 400f || (maxSpan > 1500f && !HasCompactNativeClusters(rawPoints))));
        var scale = shouldScaleDown ? 0.01f : 1.0f;

        var scaledCx = rawCentroidX * scale;
        var scaledCz = rawCentroidZ * scale;

        // 计算开场 60s（玩家+Boss，缺失时回退为全量玩家）及纯玩家去极值质心，
        // 避免多场地转场或 Boss 场外驻留导致原生坐标被误平移。
        Vector2? earlyCenter = null;
        if (earlyXs.Count > 0)
            earlyCenter = new Vector2(TrimmedMean(earlyXs, 0.1f) * scale, TrimmedMean(earlyZs, 0.1f) * scale);

        Vector2? playerCenter = null;
        if (playerXs.Count > 0)
        {
            playerXs.Sort();
            playerZs.Sort();
            playerCenter = new Vector2(TrimmedMean(playerXs, 0.1f) * scale, TrimmedMean(playerZs, 0.1f) * scale);
            earlyCenter ??= playerCenter;
        }

        // 当原始质心明显接近已知中心（误差 <= 12y），或原生比例下开场/纯玩家质心接近已知中心（<= 25y）时保留原生坐标不强行微平移；
        // 当质心落在 (0,0) 而标准中心在 (100,100)（或相反）时自动平移对齐。
        var deltaToTarget = new Vector2(targetCenter.X - scaledCx, targetCenter.Y - scaledCz);
        var distToTarget = deltaToTarget.Length();
        var keepNative = distToTarget <= 12f
            || (scale >= 0.5f && hasKnownCenter
                && ((earlyCenter.HasValue && Vector2.Distance(earlyCenter.Value, targetCenter) <= 25f)
                    || (playerCenter.HasValue && Vector2.Distance(playerCenter.Value, targetCenter) <= 25f)));
        float offsetX = 0f;
        float offsetZ = 0f;
        var source = "native";
        float confidence;

        if (keepNative)
        {
            confidence = Math.Clamp(1f - distToTarget / 24f, 0.65f, 1f);
            source = scale < 0.5f ? "scaled-100x-native" : "native";
        }
        else if (!hasKnownCenter)
        {
            // 未知副本（含 100x 缩回与原生比例）均保留真实 FFXIV 世界坐标，不强行平移至 (100,100)。
            targetCenter = new Vector2(scaledCx, scaledCz);
            confidence = Math.Clamp(xs.Count / 120f, 0.5f, 0.9f);
            source = scale < 0.5f ? "scaled-100x-native" : "native";
        }
        else
        {
            offsetX = deltaToTarget.X;
            offsetZ = deltaToTarget.Y;
            confidence = Math.Clamp(xs.Count / 120f, 0.4f, 0.9f);
            source = scale < 0.5f ? "scaled-100x-recentered" : "recentered-centroid";
        }

        // 若存在可选场地标点，仅作偏差交叉核验，不改变无标点主路径。
        float? waymarkErr = null;
        if (optionalWaymarks is { HasAnyActive: true } && optionalWaymarks.TryComputeCentroidXZ() is var (wx, wz))
        {
            var calCx = scaledCx + offsetX;
            var calCz = scaledCz + offsetZ;
            waymarkErr = Vector2.Distance(new Vector2(calCx, calCz), new Vector2(wx, wz));
        }

        var report = new ArenaCalibrationReport
        {
            CoordScale = scale,
            RawCentroidX = rawCentroidX,
            RawCentroidZ = rawCentroidZ,
            OffsetX = offsetX,
            OffsetZ = offsetZ,
            TargetCenterX = targetCenter.X,
            TargetCenterZ = targetCenter.Y,
            Confidence = confidence,
            Source = source,
            WaymarkCrossCheckErrorYalms = waymarkErr,
            SampleCount = xs.Count,
        };

        if (MathF.Abs(scale - 1f) < 1e-5f && MathF.Abs(offsetX) < 1e-4f && MathF.Abs(offsetZ) < 1e-4f)
            return (timeline, report);

        var calibratedActors = new List<ReplayActorTrack>(timeline.Actors.Count);
        foreach (var actor in timeline.Actors)
        {
            var newWps = new ReplayActorWaypoint[actor.Waypoints.Count];
            for (var i = 0; i < actor.Waypoints.Count; i++)
            {
                var wp = actor.Waypoints[i];
                newWps[i] = wp with
                {
                    X = wp.X * scale + offsetX,
                    Z = wp.Z * scale + offsetZ,
                };
            }

            calibratedActors.Add(new ReplayActorTrack
            {
                ActorId = actor.ActorId,
                ObjectId = actor.ObjectId,
                DataId = actor.DataId,
                Name = actor.Name,
                Kind = actor.Kind,
                JobId = actor.JobId,
                Role = actor.Role,
                PartyPosition = actor.PartyPosition,
                HitboxRadiusYalms = actor.HitboxRadiusYalms,
                MaxHp = actor.MaxHp,
                InitialTargetable = actor.InitialTargetable,
                SpawnAtMs = actor.SpawnAtMs,
                DespawnAtMs = actor.DespawnAtMs,
                DeathAtMs = actor.DeathAtMs,
                Waypoints = newWps,
            });
        }

        var calibratedEvents = new List<ReplayTimelineEvent>(timeline.Events.Count);
        foreach (var ev in timeline.Events)
        {
            calibratedEvents.Add(ev with
            {
                X = ev.X.HasValue ? ev.X.Value * scale + offsetX : null,
                Z = ev.Z.HasValue ? ev.Z.Value * scale + offsetZ : null,
            });
        }

        Dictionary<uint, ReplayActionHitRule> calibratedHitRules;
        if (timeline.HitRules.Count == 0)
        {
            calibratedHitRules = new Dictionary<uint, ReplayActionHitRule>();
        }
        else
        {
            calibratedHitRules = new Dictionary<uint, ReplayActionHitRule>(timeline.HitRules.Count);
            foreach (var kv in timeline.HitRules)
            {
                var rule = kv.Value;
                calibratedHitRules[kv.Key] = rule with
                {
                    OuterRadius = rule.OuterRadius * scale,
                    // Cone 的 InnerRadiusOrHalfWidth 为弧度半角，不参与长度缩放。
                    InnerRadiusOrHalfWidth = rule.Kind == ReplayHitRuleKind.Cone
                        ? rule.InnerRadiusOrHalfWidth
                        : rule.InnerRadiusOrHalfWidth * scale,
                    CenterX = rule.CenterX.HasValue ? rule.CenterX.Value * scale + offsetX : null,
                    CenterZ = rule.CenterZ.HasValue ? rule.CenterZ.Value * scale + offsetZ : null,
                };
            }
        }

        var calibratedTimeline = new ReplayFightTimeline
        {
            SourceKind = timeline.SourceKind,
            FightKey = timeline.FightKey,
            ReportCode = timeline.ReportCode,
            FightId = timeline.FightId,
            EncounterId = timeline.EncounterId,
            TerritoryId = timeline.TerritoryId,
            ModuleKeyHint = timeline.ModuleKeyHint,
            DutyName = timeline.DutyName,
            DurationMs = timeline.DurationMs,
            InitialWeatherId = timeline.InitialWeatherId,
            RecordedPhaseStartMs = timeline.RecordedPhaseStartMs,
            RecordedLiveDecisions = timeline.RecordedLiveDecisions,
            Actors = calibratedActors,
            Events = calibratedEvents,
            HitRules = calibratedHitRules,
        };

        return (calibratedTimeline, report);
    }

    private static bool HasCompactNativeClusters(List<Vector2> points)
    {
        const float ClusterAssignRadiusSq = 180f * 180f;
        const float MaxClusterSpan = 300f;
        const int MaxClusters = 8;

        if (points.Count == 0)
            return false;

        Span<float> minX = stackalloc float[MaxClusters];
        Span<float> maxX = stackalloc float[MaxClusters];
        Span<float> minZ = stackalloc float[MaxClusters];
        Span<float> maxZ = stackalloc float[MaxClusters];
        Span<Vector2> anchors = stackalloc Vector2[MaxClusters];
        var count = 0;

        for (var i = 0; i < points.Count; i++)
        {
            var p = points[i];
            var matched = -1;
            for (var c = 0; c < count; c++)
            {
                if (Vector2.DistanceSquared(p, anchors[c]) <= ClusterAssignRadiusSq)
                {
                    matched = c;
                    break;
                }
            }

            if (matched < 0)
            {
                if (count >= MaxClusters)
                    return false;
                minX[count] = maxX[count] = p.X;
                minZ[count] = maxZ[count] = p.Y;
                anchors[count] = p;
                count++;
            }
            else
            {
                if (p.X < minX[matched]) minX[matched] = p.X;
                if (p.X > maxX[matched]) maxX[matched] = p.X;
                if (p.Y < minZ[matched]) minZ[matched] = p.Y;
                if (p.Y > maxZ[matched]) maxZ[matched] = p.Y;
                if ((maxX[matched] - minX[matched]) > MaxClusterSpan
                    || (maxZ[matched] - minZ[matched]) > MaxClusterSpan)
                    return false;
            }
        }

        return count >= 2;
    }

    private static float TrimmedMean(List<float> sorted, float trimRatio)
    {
        var count = sorted.Count;
        var trim = (int)(count * trimRatio);
        if (trim * 2 >= count)
            return sorted[count >> 1];

        double sum = 0.0;
        var n = 0;
        for (var i = trim; i < count - trim; i++)
        {
            sum += sorted[i];
            n++;
        }

        return (float)(sum / n);
    }

    private static float Percentile(List<float> sorted, float p)
    {
        if (sorted.Count == 1)
            return sorted[0];
        var idx = Math.Clamp(p, 0f, 1f) * (sorted.Count - 1);
        var lo = (int)MathF.Floor(idx);
        var hi = Math.Min(lo + 1, sorted.Count - 1);
        var frac = idx - lo;
        return sorted[lo] * (1f - frac) + sorted[hi] * frac;
    }
}
