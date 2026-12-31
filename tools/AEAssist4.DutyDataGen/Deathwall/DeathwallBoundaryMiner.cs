using System.Numerics;
using AEAssist4.CombatReplay;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyDataGen.Deathwall;

/// <summary>
/// 高难副本场边即死圈离线夹逼挖掘器（复用 <see cref="ReplayFightTimeline"/>）：
/// 按 MapEffect 切分战斗窗口，构造安全正样本点云与多信号过滤后的触墙负样本，
/// 联合拟合圆形/旋转矩形的上下界与置信度，并提炼 MapEffect 场地切换规则。
/// </summary>
public static class DeathwallBoundaryMiner
{
    private const long MapEffectDedupWindowMs = 150L;
    private const long MapEffectBurstMergeWindowMs = 300L;
    private const float MinAcceptSignalScore = 0.65f;
    private const float OutlierTeleportDistYalms = 120f;
    private const float AngleSnapToleranceRad = 4f * MathF.PI / 180f;

    /// <summary>对单场回放时间线执行即死圈夹逼挖掘。</summary>
    public static DeathwallMiningReport Mine(ReplayFightTimeline timeline, DeathwallMiningOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(timeline);
        return Mine([timeline], options);
    }

    /// <summary>对多场同副本回放时间线执行联合夹逼挖掘。</summary>
    public static DeathwallMiningReport Mine(
        IReadOnlyList<ReplayFightTimeline> timelines,
        DeathwallMiningOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(timelines);
        if (timelines.Count == 0)
            throw new ArgumentException("At least one ReplayFightTimeline is required.", nameof(timelines));

        var opts = options ?? new DeathwallMiningOptions();
        var warnings = new List<string>();
        var fightKeys = new List<string>(timelines.Count);
        var rawSegments = new List<RawSegment>();
        var allPositives = new List<Vector2>();
        var bossInitialPositions = new List<Vector2>();

        uint territoryId = 0u;
        string? dutyName = null;
        string? moduleKeyHint = null;

        for (var f = 0; f < timelines.Count; f++)
        {
            var fight = timelines[f];
            if (fight is null)
                continue;

            var fightKey = string.IsNullOrWhiteSpace(fight.FightKey) ? $"fight_{f + 1}" : fight.FightKey;
            fightKeys.Add(fightKey);
            if (territoryId == 0u && fight.TerritoryId != 0u)
                territoryId = fight.TerritoryId;
            if (string.IsNullOrWhiteSpace(dutyName) && !string.IsNullOrWhiteSpace(fight.DutyName))
                dutyName = fight.DutyName;
            if (string.IsNullOrWhiteSpace(moduleKeyHint) && !string.IsNullOrWhiteSpace(fight.ModuleKeyHint))
                moduleKeyHint = fight.ModuleKeyHint;

            foreach (var actor in fight.Actors)
            {
                if (actor.Kind == ReplayEntityKind.Boss && actor.Waypoints.Count > 0)
                {
                    var wp = actor.Waypoints[0];
                    if (IsFinite(wp.X, wp.Z))
                        bossInitialPositions.Add(new Vector2(wp.X, wp.Z));
                }
            }

            var fightSegments = ExtractFightSegments(fight, fightKey, opts, warnings);
            for (var s = 0; s < fightSegments.Count; s++)
            {
                rawSegments.Add(fightSegments[s]);
                allPositives.AddRange(fightSegments[s].PositivePoints);
            }
        }

        // 过滤明显切图/传送瞬移离群点后估算全局场地中心。
        var cleanedAllPositives = FilterGlobalOutliers(allPositives);
        var center = EstimateArenaCenter(cleanedAllPositives, bossInitialPositions, opts, warnings);

        // 先按触发 MapEffectKey 分组做跨场样本汇总（便于同状态多场录像累加收敛）。
        var triggerGroups = new List<TriggerGroup>();
        var triggerGroupByKey = new Dictionary<TriggerGroupKey, TriggerGroup>();
        for (var i = 0; i < rawSegments.Count; i++)
        {
            var seg = rawSegments[i];
            var key = seg.Trigger is { } t ? new TriggerGroupKey(true, t.Index, t.State) : default;
            if (!triggerGroupByKey.TryGetValue(key, out var group))
            {
                group = new TriggerGroup
                {
                    Key = key,
                    IsBaseGroup = !key.HasTrigger,
                };
                triggerGroupByKey[key] = group;
                triggerGroups.Add(group);
            }
            group.Segments.Add(seg);
        }

        // 为每个原始分段执行多信号过滤与候选拟合（使用全局或组内点云参照）。
        foreach (var group in triggerGroups)
        {
            var groupPositives = new List<Vector2>();
            var groupRawNegatives = new List<CandidateNegative>();
            for (var i = 0; i < group.Segments.Count; i++)
            {
                var cleanedPos = FilterSegmentOutliers(group.Segments[i].PositivePoints, center);
                group.Segments[i].CleanedPositivePoints = cleanedPos;
                groupPositives.AddRange(cleanedPos);
                groupRawNegatives.AddRange(group.Segments[i].RawNegatives);
            }

            group.CombinedPositives = groupPositives;
            var groupCenter = EstimateGroupCenter(center, groupPositives, opts);
            group.Center = groupCenter;
            group.Evaluation = EvaluatePointsAndNegatives(groupCenter, groupPositives, groupRawNegatives, opts, warnings);
        }

        // 按几何相似度将触发组合并为最终场地簇（arena_0 固定为初始 BaseArena）。
        var clustersInternal = new List<ClusterBuilder>();
        var triggerGroupToCluster = new Dictionary<TriggerGroupKey, ClusterBuilder>();

        // 全局安全基线：避免短时视觉/机制 MapEffect 片段因玩家未走满全场而被误判为缩圈。
        var globalRef = EvaluatePointsAndNegatives(center, cleanedAllPositives, [], opts, warnings: null);
        var baseGroupRef = triggerGroups.FirstOrDefault(static g => g.IsBaseGroup);
        var baseOuter = baseGroupRef?.Evaluation.Candidate.OuterBoundYalms;

        // 确保首段组优先建立 arena_0。
        triggerGroups.Sort(static (a, b) =>
        {
            if (a.IsBaseGroup != b.IsBaseGroup)
                return a.IsBaseGroup ? -1 : 1;
            if (!a.Key.HasTrigger && !b.Key.HasTrigger)
                return 0;
            var cmpIdx = a.Key.Index.CompareTo(b.Key.Index);
            return cmpIdx != 0 ? cmpIdx : a.Key.State.CompareTo(b.Key.State);
        });

        for (var i = 0; i < triggerGroups.Count; i++)
        {
            var group = triggerGroups[i];
            if (group.CombinedPositives.Count == 0 && !group.IsBaseGroup)
                continue;

            ClusterBuilder? matched = null;
            if (!group.IsBaseGroup)
            {
                if (!HasProvenArenaChange(group, center, in globalRef, baseOuter, opts))
                {
                    // 未证实真实边界变化的触发组归并回基础场地簇，保留其正样本参与全局拟合。
                    matched = clustersInternal[0];
                }
                else
                {
                    for (var c = 0; c < clustersInternal.Count; c++)
                    {
                        if (AreCandidatesEquivalent(clustersInternal[c].Candidate, group.Evaluation.Candidate, opts.MergeToleranceYalms))
                        {
                            matched = clustersInternal[c];
                            break;
                        }
                    }
                }
            }

            if (matched is null)
            {
                matched = new ClusterBuilder
                {
                    ClusterId = $"arena_{clustersInternal.Count}",
                    IsBaseArena = group.IsBaseGroup && clustersInternal.Count == 0,
                    Center = group.Center,
                };
                clustersInternal.Add(matched);
            }

            matched.Groups.Add(group);
            matched.AllPositives.AddRange(group.CombinedPositives);
            for (var s = 0; s < group.Segments.Count; s++)
            {
                matched.Segments.Add(group.Segments[s]);
                matched.AllRawNegatives.AddRange(group.Segments[s].RawNegatives);
            }

            // 更新代表性候选以便后续簇匹配准确。
            var recomputed = EvaluatePointsAndNegatives(matched.Center, matched.AllPositives, matched.AllRawNegatives, opts, null);
            matched.Candidate = recomputed.Candidate;
            matched.AcceptedNegatives = recomputed.AcceptedNegatives;
            triggerGroupToCluster[group.Key] = matched;
        }

        // 若完全没有任何有效段（极罕见空输入），兜底生成一个低置信度默认簇。
        if (clustersInternal.Count == 0)
        {
            var fallback = new MinedBoundsCandidate
            {
                Shape = opts.ShapeHint == DeathwallShapeHint.Rect ? DeathwallGeometryKind.Rect : DeathwallGeometryKind.Circle,
                CenterX = RoundCoord(center.X),
                CenterZ = RoundCoord(center.Y),
                InnerBoundYalms = 0f,
                RecommendedRadiusYalms = 0f,
                Confidence = DeathwallConfidenceLevel.Low,
                ConfidenceReason = "No valid positive player position samples found.",
            };
            clustersInternal.Add(new ClusterBuilder
            {
                ClusterId = "arena_0",
                IsBaseArena = true,
                Center = center,
                Candidate = fallback,
                AcceptedNegatives = [],
            });
            warnings.Add("No valid positive samples extracted from input timelines.");
        }

        // 为每个簇执行最终联合评估并整理输出。
        var finalClusters = new List<MinedArenaCluster>(clustersInternal.Count);
        var clusterById = new Dictionary<string, MinedArenaCluster>(StringComparer.Ordinal);
        foreach (var builder in clustersInternal)
        {
            var finalCenter = EstimateGroupCenter(center, builder.AllPositives, opts);
            var finalEval = EvaluatePointsAndNegatives(finalCenter, builder.AllPositives, builder.AllRawNegatives, opts, warnings);
            builder.Candidate = finalEval.Candidate;
            builder.AcceptedNegatives = finalEval.AcceptedNegatives;

            var cluster = new MinedArenaCluster
            {
                ClusterId = builder.ClusterId,
                IsBaseArena = builder.IsBaseArena,
                SegmentCount = builder.Segments.Count,
                PositiveSampleCount = builder.AllPositives.Count,
                NegativeSampleCount = finalEval.AcceptedNegatives.Count,
                Candidate = finalEval.Candidate,
                NegativeEvidence = finalEval.AcceptedNegatives,
            };
            finalClusters.Add(cluster);
            clusterById[cluster.ClusterId] = cluster;
        }

        // 构建分段明细输出，并绑定所属聚类簇 ID。
        var outputSegments = new List<MinedArenaSegment>(rawSegments.Count);
        var segClusterMap = new Dictionary<RawSegment, string>();
        for (var i = 0; i < rawSegments.Count; i++)
        {
            var seg = rawSegments[i];
            var key = seg.Trigger is { } t ? new TriggerGroupKey(true, t.Index, t.State) : default;
            var clusterId = triggerGroupToCluster.TryGetValue(key, out var cb)
                ? cb.ClusterId
                : finalClusters[0].ClusterId;
            segClusterMap[seg] = clusterId;

            var segEval = EvaluatePointsAndNegatives(
                clusterById[clusterId].Candidate is { } c ? new Vector2(c.CenterX, c.CenterZ) : center,
                seg.CleanedPositivePoints,
                seg.RawNegatives,
                opts,
                warnings: null);

            outputSegments.Add(new MinedArenaSegment
            {
                SegmentId = seg.SegmentId,
                ClusterId = clusterId,
                FightKey = seg.FightKey,
                StartMs = seg.StartMs,
                EndMs = seg.EndMs,
                TriggerMapEffect = seg.Trigger,
                PositiveSampleCount = seg.CleanedPositivePoints.Count,
                RawNegativeCandidateCount = seg.RawNegatives.Count,
                AcceptedNegativeSampleCount = segEval.AcceptedNegatives.Count,
                Candidate = segEval.Candidate,
                NegativeEvidence = segEval.AcceptedNegatives,
            });
        }

        // 提炼 MapEffect 切换规则（基于各场相邻分段实际迁移）。
        var baseCluster = finalClusters[0];
        var transitionCounts = new Dictionary<(byte Index, uint State, string FromId, string ToId), int>();
        var segmentsByFight = new Dictionary<string, List<RawSegment>>(StringComparer.Ordinal);
        for (var i = 0; i < rawSegments.Count; i++)
        {
            var seg = rawSegments[i];
            if (!segmentsByFight.TryGetValue(seg.FightKey, out var list))
            {
                list = [];
                segmentsByFight[seg.FightKey] = list;
            }
            list.Add(seg);
        }

        foreach (var list in segmentsByFight.Values)
        {
            list.Sort(static (a, b) => a.OrderInFight.CompareTo(b.OrderInFight));
            for (var i = 1; i < list.Count; i++)
            {
                var prev = list[i - 1];
                var curr = list[i];
                if (curr.Trigger is not { } trig)
                    continue;

                var fromId = segClusterMap[prev];
                var toId = segClusterMap[curr];
                var transKey = (trig.Index, trig.State, fromId, toId);
                transitionCounts[transKey] = transitionCounts.TryGetValue(transKey, out var cnt) ? cnt + 1 : 1;
            }
        }

        var mapEffectRules = new List<MinedMapEffectRule>(transitionCounts.Count);
        foreach (var kv in transitionCounts.OrderBy(static p => p.Key.Index).ThenBy(static p => p.Key.State).ThenBy(static p => p.Key.FromId, StringComparer.Ordinal))
        {
            var fromCluster = clusterById[kv.Key.FromId];
            var toCluster = clusterById[kv.Key.ToId];
            var kind = ClassifyTransition(fromCluster, toCluster, baseCluster.ClusterId, opts.MergeToleranceYalms);
            mapEffectRules.Add(new MinedMapEffectRule
            {
                Index = kv.Key.Index,
                State = kv.Key.State,
                FromClusterId = kv.Key.FromId,
                ToClusterId = kv.Key.ToId,
                TransitionKind = kind,
                ObservedTransitions = kv.Value,
                CandidateBounds = toCluster.Candidate,
            });
        }

        var dutyKey = !string.IsNullOrWhiteSpace(opts.DutyKeyHint)
            ? opts.DutyKeyHint!.Trim()
            : !string.IsNullOrWhiteSpace(moduleKeyHint)
                ? moduleKeyHint!.Trim()
                : territoryId != 0u
                    ? $"duty_{territoryId}"
                    : "mined_duty";

        var report = new DeathwallMiningReport
        {
            SchemaVersion = 1,
            TerritoryId = territoryId,
            DutyKey = dutyKey,
            DutyName = dutyName,
            InputFightCount = fightKeys.Count,
            FightKeys = fightKeys,
            EstimatedCenterX = RoundCoord(center.X),
            EstimatedCenterZ = RoundCoord(center.Y),
            BaseArena = baseCluster.Candidate,
            Clusters = finalClusters,
            Segments = outputSegments,
            MapEffectRules = mapEffectRules,
            InvariantChecks = ValidateReportBounds(finalClusters),
            Warnings = warnings.Distinct(StringComparer.Ordinal).ToList(),
        };

        return report;
    }

    private static List<RawSegment> ExtractFightSegments(
        ReplayFightTimeline fight,
        string fightKey,
        DeathwallMiningOptions opts,
        List<string> warnings)
    {
        var sortedEvents = fight.Events
            .OrderBy(static e => e.AtMs)
            .ThenBy(static e => e.Sequence)
            .ToList();

        var playersById = new Dictionary<long, ReplayActorTrack>();
        var nonPlayersById = new Dictionary<long, ReplayActorTrack>();
        foreach (var actor in fight.Actors)
        {
            if (actor.Kind == ReplayEntityKind.Player)
                playersById[actor.ActorId] = actor;
            else
                nonPlayersById[actor.ActorId] = actor;
        }

        long maxTimeMs = Math.Max(0L, fight.DurationMs);
        foreach (var ev in sortedEvents)
        {
            if (ev.AtMs > maxTimeMs)
                maxTimeMs = ev.AtMs;
        }
        foreach (var actor in playersById.Values)
        {
            if (actor.Waypoints.Count > 0 && actor.Waypoints[^1].AtMs > maxTimeMs)
                maxTimeMs = actor.Waypoints[^1].AtMs;
        }

        // 1. 按 MapEffect 切分时间窗（相邻 <=150ms 且同 (Index, State) 去重）。
        var boundaries = new List<(long AtMs, MapEffectTriggerSummary Trigger)>();
        var triggerCounts = new Dictionary<MapEffectKey, int>();
        var triggerFirstSeen = new Dictionary<MapEffectKey, long>();

        foreach (var ev in sortedEvents)
        {
            if (ev.Kind != ReplayTimelineEventKind.MapEffect)
                continue;

            if (boundaries.Count > 0)
            {
                var last = boundaries[^1];
                if (last.Trigger.Index == ev.MapEffectIndex
                    && last.Trigger.State == ev.MapEffectState
                    && Math.Abs(ev.AtMs - last.AtMs) <= MapEffectDedupWindowMs)
                {
                    continue;
                }
            }

            var meKey = new MapEffectKey(ev.MapEffectIndex, ev.MapEffectState);
            var count = triggerCounts.TryGetValue(meKey, out var c) ? c + 1 : 1;
            triggerCounts[meKey] = count;
            if (!triggerFirstSeen.TryGetValue(meKey, out var firstMs))
            {
                firstMs = ev.AtMs;
                triggerFirstSeen[meKey] = firstMs;
            }

            boundaries.Add((ev.AtMs, new MapEffectTriggerSummary
            {
                Index = ev.MapEffectIndex,
                State = ev.MapEffectState,
                FirstSeenAtMs = firstMs,
                OccurrenceCount = count,
            }));
        }

        var segments = new List<RawSegment>(boundaries.Count + 1);
        long segStart = 0L;
        MapEffectTriggerSummary? segTrigger = null;
        for (var i = 0; i < boundaries.Count; i++)
        {
            var b = boundaries[i];
            // 并发或间隔 < 300ms 的 MapEffect 合并，避免同毫秒多条机关特效产生极短碎段。
            if (b.AtMs - segStart >= MapEffectBurstMergeWindowMs)
            {
                segments.Add(new RawSegment
                {
                    SegmentId = $"{fightKey}_seg_{segments.Count}",
                    FightKey = fightKey,
                    OrderInFight = segments.Count,
                    StartMs = segStart,
                    EndMs = b.AtMs,
                    Trigger = segTrigger,
                });
                segStart = b.AtMs;
            }
            segTrigger = b.Trigger;
        }

        segments.Add(new RawSegment
        {
            SegmentId = $"{fightKey}_seg_{segments.Count}",
            FightKey = fightKey,
            OrderInFight = segments.Count,
            StartMs = segStart,
            EndMs = Math.Max(segStart, maxTimeMs),
            Trigger = segTrigger,
        });

        // 2. 构建每位玩家的敌方归因攻击窗口与死亡/复活污染区间。
        var attackWindowsByPlayer = new Dictionary<long, List<TimeWindow>>();
        var deathEventsByPlayer = new Dictionary<long, List<long>>();
        var taintedIntervalsByPlayer = new Dictionary<long, List<TimeWindow>>();

        foreach (var playerId in playersById.Keys)
        {
            attackWindowsByPlayer[playerId] = [];
            deathEventsByPlayer[playerId] = [];
            taintedIntervalsByPlayer[playerId] = [];
        }

        foreach (var ev in sortedEvents)
        {
            if (ev.TargetActorId is not { } tgtId || !playersById.ContainsKey(tgtId))
                continue;

            var isEnemySource = ev.SourceActorId != 0L
                && !playersById.ContainsKey(ev.SourceActorId)
                && nonPlayersById.ContainsKey(ev.SourceActorId);

            if (ev.Kind == ReplayTimelineEventKind.Death)
            {
                deathEventsByPlayer[tgtId].Add(ev.AtMs);
                // 尸体保持不可信直到观测到明确复活（血量从 0 恢复或显著位移）。
                var deathEndMs = FindRaiseTimestampMs(playersById[tgtId], ev.AtMs);
                taintedIntervalsByPlayer[tgtId].Add(new TimeWindow(ev.AtMs - 250L, deathEndMs));
            }
            else if (ev.Kind == ReplayTimelineEventKind.ActionEffect && isEnemySource && ev.ActionId != 0u && !opts.ExcludedActionIds.Contains(ev.ActionId))
            {
                attackWindowsByPlayer[tgtId].Add(new TimeWindow(ev.AtMs - 250L, ev.AtMs + opts.RecentAttackWindowMs));
            }
            else if (ev.Kind == ReplayTimelineEventKind.Damage && isEnemySource && ev.ActionId != 0u && !opts.ExcludedActionIds.Contains(ev.ActionId))
            {
                attackWindowsByPlayer[tgtId].Add(new TimeWindow(ev.AtMs - 250L, ev.AtMs + opts.RecentAttackWindowMs));
            }
            else if (ev.Kind == ReplayTimelineEventKind.CastStarted && isEnemySource && !opts.ExcludedActionIds.Contains(ev.ActionId))
            {
                var durMs = ev.CastDurationMs is > 0L ? ev.CastDurationMs.Value : 3000L;
                attackWindowsByPlayer[tgtId].Add(new TimeWindow(ev.AtMs, ev.AtMs + durMs + 500L));
            }
        }

        // 3. 收集候选负样本并按玩家去重。
        var rawCandidatesByPlayer = new Dictionary<long, List<CandidateNegative>>();
        foreach (var ev in sortedEvents)
        {
            if (ev.TargetActorId is not { } tgtId || !playersById.TryGetValue(tgtId, out var player))
                continue;
            if (ev.ActionId != 0u && opts.ExcludedActionIds.Contains(ev.ActionId))
                continue;

            var isRegisteredEnemySource = ev.SourceActorId != 0L && nonPlayersById.ContainsKey(ev.SourceActorId);
            var isEnvironmentalSource = ev.SourceActorId == 0L || (!isRegisteredEnemySource && !playersById.ContainsKey(ev.SourceActorId) && ev.SourceDataId == 0u);
            var hasRecentAttack = HasOverlappingWindow(attackWindowsByPlayer[tgtId], ev.AtMs);

            DeathwallNegativeEvidenceKind? kind = null;
            var reason = string.Empty;

            if (ev.Kind == ReplayTimelineEventKind.StatusApplied)
            {
                var idMatch = ev.ActionId != 0u
                    && (RuntimeDeathwallLearner.IsBoundaryDotStatus(ev.ActionId) || opts.BoundaryDotStatusIds.Contains(ev.ActionId));
                var kwMatch = MatchesBoundaryDotKeyword(ev.Label, opts.BoundaryDotKeywords);
                if ((idMatch || kwMatch) && (isEnvironmentalSource || !hasRecentAttack))
                {
                    kind = DeathwallNegativeEvidenceKind.BoundaryDotStatus;
                    reason = idMatch ? $"status_id:{ev.ActionId}" : $"status_keyword:{ev.Label}";
                }
            }
            else if (ev.Kind == ReplayTimelineEventKind.Damage)
            {
                var isLethal = (player.MaxHp > 0u && ev.Amount >= (long)(player.MaxHp * opts.LethalDamageHpRatioThreshold))
                    || ev.TargetHp == 0L
                    || HasNearbyTimestamp(deathEventsByPlayer[tgtId], ev.AtMs, 500L);
                if (isEnvironmentalSource && isLethal && !hasRecentAttack)
                {
                    kind = DeathwallNegativeEvidenceKind.EnvironmentalLethalDamage;
                    reason = "env_lethal_damage_no_recent_attack";
                }
            }
            else if (ev.Kind == ReplayTimelineEventKind.Death)
            {
                if (!hasRecentAttack)
                {
                    if (isEnvironmentalSource && ev.SourceDataId == 0u)
                    {
                        kind = DeathwallNegativeEvidenceKind.EnvironmentalDeath;
                        reason = "env_death_no_recent_attack";
                    }
                    else
                    {
                        kind = DeathwallNegativeEvidenceKind.UnattributedOuterDeath;
                        reason = "unattributed_death_no_recent_attack";
                    }
                }
            }

            if (kind is not { } evidenceKind)
                continue;

            if (!TryResolvePlayerPosition(player, ev, opts.WaypointMaxStalenessMs, out var posXZ))
            {
                warnings.Add($"Skipped negative candidate at {ev.AtMs}ms in {fightKey} for actor {player.Name}: no fresh coordinate.");
                continue;
            }

            taintedIntervalsByPlayer[tgtId].Add(new TimeWindow(ev.AtMs - 500L, ev.AtMs + 2000L));

            if (!rawCandidatesByPlayer.TryGetValue(tgtId, out var list))
            {
                list = [];
                rawCandidatesByPlayer[tgtId] = list;
            }

            list.Add(new CandidateNegative
            {
                FightKey = fightKey,
                AtMs = ev.AtMs,
                ActorId = player.ActorId,
                ActorName = player.Name,
                Position = posXZ,
                EvidenceKind = evidenceKind,
                ActionId = ev.ActionId,
                Label = ev.Label,
                Amount = ev.Amount,
                HasNoRecentEnemyAttack = !hasRecentAttack,
                BaseReason = reason,
            });
        }

        // 3b. 兼容真机 combat-log-v1：补齐仅体现在 frame.actors CurrentHp (>0 -> 0) 的阵亡负样本。
        foreach (var player in playersById.Values)
        {
            var wps = player.Waypoints;
            long? prevHp = null;
            var prevAtMs = 0L;
            for (var i = 0; i < wps.Count; i++)
            {
                var wp = wps[i];
                if (!wp.CurrentHp.HasValue)
                    continue;

                var currHp = wp.CurrentHp.Value;
                if (prevHp is > 0L && currHp == 0L)
                {
                    if (!HasNearbyTimestamp(deathEventsByPlayer[player.ActorId], wp.AtMs, 1000L))
                    {
                        deathEventsByPlayer[player.ActorId].Add(wp.AtMs);
                        var deathEndMs = FindRaiseTimestampMs(player, wp.AtMs);
                        taintedIntervalsByPlayer[player.ActorId].Add(new TimeWindow(wp.AtMs - 250L, deathEndMs));

                        var hasRecentAttack = HasOverlappingWindow(attackWindowsByPlayer[player.ActorId], wp.AtMs);
                        if (!hasRecentAttack && IsFinite(wp.X, wp.Z))
                        {
                            var deltaMs = wp.AtMs - prevAtMs;
                            var evidenceKind = deltaMs <= 2000L
                                ? DeathwallNegativeEvidenceKind.EnvironmentalDeath
                                : DeathwallNegativeEvidenceKind.UnattributedOuterDeath;
                            taintedIntervalsByPlayer[player.ActorId].Add(new TimeWindow(wp.AtMs - 500L, wp.AtMs + 2000L));

                            if (!rawCandidatesByPlayer.TryGetValue(player.ActorId, out var list))
                            {
                                list = [];
                                rawCandidatesByPlayer[player.ActorId] = list;
                            }

                            list.Add(new CandidateNegative
                            {
                                FightKey = fightKey,
                                AtMs = wp.AtMs,
                                ActorId = player.ActorId,
                                ActorName = player.Name,
                                Position = new Vector2(wp.X, wp.Z),
                                EvidenceKind = evidenceKind,
                                HasNoRecentEnemyAttack = true,
                                BaseReason = "hp_zero_transition_no_recent_attack",
                            });
                        }
                    }
                }

                prevHp = currHp;
                prevAtMs = wp.AtMs;
            }
        }

        // 将去重后的候选负样本分配到对应时间分段。
        foreach (var list in rawCandidatesByPlayer.Values)
        {
            var deduped = DeduplicatePlayerNegatives(list, opts.NegativeDedupWindowMs);
            for (var i = 0; i < deduped.Count; i++)
            {
                var seg = FindSegmentForTimestamp(segments, deduped[i].AtMs);
                seg?.RawNegatives.Add(deduped[i]);
            }
        }

        // 4. 提取正样本点云（按 ResampleIntervalMs 均匀重采样，排除死亡/受墙污染期）。
        var resampleStep = Math.Max(50L, opts.ResampleIntervalMs);
        foreach (var player in playersById.Values)
        {
            var wps = player.Waypoints;
            if (wps.Count == 0)
                continue;

            var tainted = taintedIntervalsByPlayer[player.ActorId];
            var isDeadSpan = false;
            for (var i = 0; i < wps.Count; i++)
            {
                var wp = wps[i];
                if (!IsFinite(wp.X, wp.Z))
                    continue;

                if (wp.CurrentHp == 0L)
                {
                    isDeadSpan = true;
                    continue;
                }
                if (isDeadSpan && wp.CurrentHp is > 0L)
                    isDeadSpan = false;

                if (!isDeadSpan && !HasOverlappingWindow(tainted, wp.AtMs))
                {
                    var seg = FindSegmentForTimestamp(segments, wp.AtMs);
                    // 非首段跳过与触发 MapEffect 完全同毫秒的边界点，防止旧场地尾点污染缩圈段正样本。
                    if (seg is not null && (seg.OrderInFight == 0 || wp.AtMs > seg.StartMs))
                        seg.PositivePoints.Add(new Vector2(wp.X, wp.Z));
                }

                if (i + 1 >= wps.Count)
                    continue;

                var next = wps[i + 1];
                if (!IsFinite(next.X, next.Z))
                    continue;
                if (wp.CurrentHp == 0L || next.CurrentHp == 0L)
                    continue;

                var span = next.AtMs - wp.AtMs;
                if (span <= resampleStep || span > 2000L)
                    continue;

                var a = new Vector2(wp.X, wp.Z);
                var b = new Vector2(next.X, next.Z);
                for (var tMs = wp.AtMs + resampleStep; tMs < next.AtMs; tMs += resampleStep)
                {
                    if (HasOverlappingWindow(tainted, tMs))
                        continue;
                    var alpha = (float)(tMs - wp.AtMs) / span;
                    var p = Vector2.Lerp(a, b, alpha);
                    var seg = FindSegmentForTimestamp(segments, tMs);
                    seg?.PositivePoints.Add(p);
                }
            }
        }

        return segments;
    }

    private static RawSegment? FindSegmentForTimestamp(List<RawSegment> segments, long atMs)
    {
        if (segments.Count == 0)
            return null;

        for (var i = segments.Count - 1; i >= 0; i--)
        {
            if (atMs >= segments[i].StartMs)
                return segments[i];
        }

        return segments[0];
    }

    private static bool TryResolvePlayerPosition(
        ReplayActorTrack player,
        ReplayTimelineEvent ev,
        long maxStalenessMs,
        out Vector2 posXZ)
    {
        var wps = player.Waypoints;
        if (wps.Count > 0)
        {
            var lo = 0;
            var hi = wps.Count - 1;
            while (lo < hi)
            {
                var mid = lo + ((hi - lo) >> 1);
                if (wps[mid].AtMs < ev.AtMs)
                    lo = mid + 1;
                else
                    hi = mid;
            }

            var bestDelta = Math.Abs(wps[lo].AtMs - ev.AtMs);
            if (lo > 0)
                bestDelta = Math.Min(bestDelta, Math.Abs(wps[lo - 1].AtMs - ev.AtMs));

            if (bestDelta <= maxStalenessMs)
            {
                player.SamplePoseAt(ev.AtMs, out posXZ, out _, out _, out _);
                if (IsFinite(posXZ.X, posXZ.Y))
                    return true;
            }
        }

        if (ev.X is { } ex && ev.Z is { } ez && IsFinite(ex, ez))
        {
            posXZ = new Vector2(ex, ez);
            return true;
        }

        posXZ = Vector2.Zero;
        return false;
    }

    private static List<CandidateNegative> DeduplicatePlayerNegatives(List<CandidateNegative> candidates, long dedupWindowMs)
    {
        if (candidates.Count <= 1)
            return candidates;

        candidates.Sort(static (a, b) => a.AtMs.CompareTo(b.AtMs));
        var result = new List<CandidateNegative>(candidates.Count);
        var window = Math.Max(0L, dedupWindowMs);

        for (var i = 0; i < candidates.Count; i++)
        {
            var curr = candidates[i];
            if (result.Count == 0 || curr.AtMs - result[^1].AtMs > window)
            {
                result.Add(curr);
                continue;
            }

            var prev = result[^1];
            if (EvidencePriority(curr.EvidenceKind) > EvidencePriority(prev.EvidenceKind))
                result[^1] = curr;
        }

        return result;
    }

    private static int EvidencePriority(DeathwallNegativeEvidenceKind kind) => kind switch
    {
        DeathwallNegativeEvidenceKind.EnvironmentalDeath => 4,
        DeathwallNegativeEvidenceKind.EnvironmentalLethalDamage => 3,
        DeathwallNegativeEvidenceKind.BoundaryDotStatus => 2,
        _ => 1,
    };

    private static bool MatchesBoundaryDotKeyword(string? label, HashSet<string> keywords)
    {
        if (string.IsNullOrWhiteSpace(label))
            return false;

        foreach (var kw in keywords)
        {
            if (label.Contains(kw, StringComparison.OrdinalIgnoreCase))
                return true;
        }

        return false;
    }

    private static bool HasOverlappingWindow(List<TimeWindow> windows, long atMs)
    {
        for (var i = 0; i < windows.Count; i++)
        {
            if (atMs >= windows[i].StartMs && atMs <= windows[i].EndMs)
                return true;
        }
        return false;
    }

    private static bool HasNearbyTimestamp(List<long> timestamps, long atMs, long toleranceMs)
    {
        for (var i = 0; i < timestamps.Count; i++)
        {
            if (Math.Abs(timestamps[i] - atMs) <= toleranceMs)
                return true;
        }
        return false;
    }

    private static long FindRaiseTimestampMs(ReplayActorTrack player, long deathAtMs)
    {
        var wps = player.Waypoints;
        if (wps.Count == 0)
            return deathAtMs + 2500L;

        player.SamplePoseAt(deathAtMs, out var deathPos, out _, out _, out _);
        var sawZeroHp = false;
        for (var i = 0; i < wps.Count; i++)
        {
            var wp = wps[i];
            if (wp.AtMs < deathAtMs)
                continue;
            if (wp.CurrentHp == 0L)
            {
                sawZeroHp = true;
                continue;
            }
            if (sawZeroHp && wp.CurrentHp is > 0L)
                return wp.AtMs;
            if (wp.AtMs > deathAtMs + 2500L
                && IsFinite(wp.X, wp.Z)
                && Vector2.DistanceSquared(new Vector2(wp.X, wp.Z), deathPos) > 1.0f)
            {
                return wp.AtMs;
            }
        }

        return long.MaxValue;
    }

    private static List<Vector2> FilterGlobalOutliers(List<Vector2> points)
    {
        if (points.Count < 8)
            return points;

        var xs = new float[points.Count];
        var zs = new float[points.Count];
        for (var i = 0; i < points.Count; i++)
        {
            xs[i] = points[i].X;
            zs[i] = points[i].Y;
        }
        Array.Sort(xs);
        Array.Sort(zs);
        var median = new Vector2(xs[xs.Length / 2], zs[zs.Length / 2]);
        var maxDistSq = OutlierTeleportDistYalms * OutlierTeleportDistYalms;

        var cleaned = new List<Vector2>(points.Count);
        for (var i = 0; i < points.Count; i++)
        {
            if (Vector2.DistanceSquared(points[i], median) <= maxDistSq)
                cleaned.Add(points[i]);
        }
        return cleaned.Count > 0 ? cleaned : points;
    }

    private static List<Vector2> FilterSegmentOutliers(List<Vector2> points, Vector2 center)
    {
        if (points.Count < 8)
            return [.. points];

        var dists = new float[points.Count];
        for (var i = 0; i < points.Count; i++)
            dists[i] = Vector2.Distance(points[i], center);
        Array.Sort(dists);
        var medianDist = dists[dists.Length / 2];
        var cap = MathF.Max(OutlierTeleportDistYalms, medianDist * 4.0f + 25f);
        var capSq = cap * cap;

        var cleaned = new List<Vector2>(points.Count);
        for (var i = 0; i < points.Count; i++)
        {
            if (Vector2.DistanceSquared(points[i], center) <= capSq)
                cleaned.Add(points[i]);
        }
        return cleaned.Count > 0 ? cleaned : [.. points];
    }

    private static Vector2 EstimateArenaCenter(
        List<Vector2> positives,
        List<Vector2> bossInitialPositions,
        DeathwallMiningOptions opts,
        List<string> warnings)
    {
        if (opts.CenterOverrideXZ is { } forced && IsFinite(forced.X, forced.Y))
            return forced;

        if (positives.Count == 0)
        {
            if (bossInitialPositions.Count > 0)
            {
                warnings.Add("No positive player points; falling back to initial Boss coordinate as center.");
                return SnapCanonicalCenter(bossInitialPositions[0], bossInitialPositions);
            }
            warnings.Add("No positive player points or Boss coordinate; defaulting center to (100, 100).");
            return new Vector2(100f, 100f);
        }

        var xs = new float[positives.Count];
        var zs = new float[positives.Count];
        for (var i = 0; i < positives.Count; i++)
        {
            xs[i] = positives[i].X;
            zs[i] = positives[i].Y;
        }
        Array.Sort(xs);
        Array.Sort(zs);

        Vector2 rawCenter;
        if (positives.Count >= 20)
        {
            var loX = QuantileSorted(xs, 0.01f);
            var hiX = QuantileSorted(xs, 0.99f);
            var loZ = QuantileSorted(zs, 0.01f);
            var hiZ = QuantileSorted(zs, 0.99f);
            rawCenter = new Vector2((loX + hiX) * 0.5f, (loZ + hiZ) * 0.5f);
        }
        else
        {
            rawCenter = new Vector2((xs[0] + xs[^1]) * 0.5f, (zs[0] + zs[^1]) * 0.5f);
        }

        return SnapCanonicalCenter(rawCenter, bossInitialPositions);
    }

    private static Vector2 EstimateGroupCenter(Vector2 globalCenter, List<Vector2> groupPositives, DeathwallMiningOptions opts)
    {
        if (opts.CenterOverrideXZ is { } forced && IsFinite(forced.X, forced.Y))
            return forced;

        if (groupPositives.Count < 8)
            return globalCenter;

        var xs = new float[groupPositives.Count];
        var zs = new float[groupPositives.Count];
        for (var i = 0; i < groupPositives.Count; i++)
        {
            xs[i] = groupPositives[i].X;
            zs[i] = groupPositives[i].Y;
        }
        Array.Sort(xs);
        Array.Sort(zs);

        var localCenter = groupPositives.Count >= 20
            ? new Vector2((QuantileSorted(xs, 0.01f) + QuantileSorted(xs, 0.99f)) * 0.5f, (QuantileSorted(zs, 0.01f) + QuantileSorted(zs, 0.99f)) * 0.5f)
            : new Vector2((xs[0] + xs[^1]) * 0.5f, (zs[0] + zs[^1]) * 0.5f);

        // 若局部中心与全局中心偏差较小，沿用全局中心避免因单段偏站造成漂移。
        if (Vector2.Distance(localCenter, globalCenter) <= 2.5f)
            return globalCenter;

        return SnapCanonicalCenter(localCenter, []);
    }

    private static Vector2 SnapCanonicalCenter(Vector2 rawCenter, List<Vector2> bossInitialPositions)
    {
        ReadOnlySpan<Vector2> canonicals = [new Vector2(100f, 100f), Vector2.Zero];
        for (var i = 0; i < canonicals.Length; i++)
        {
            var c = canonicals[i];
            if (Vector2.Distance(rawCenter, c) <= 1.5f)
            {
                var bossClose = bossInitialPositions.Count == 0
                    || bossInitialPositions.Any(bp => Vector2.Distance(bp, c) <= 2.0f);
                if (bossClose || Vector2.Distance(rawCenter, c) <= 1.0f)
                    return c;
            }
        }

        return new Vector2(MathF.Round(rawCenter.X, 1), MathF.Round(rawCenter.Y, 1));
    }

    private static EvaluationResult EvaluatePointsAndNegatives(
        Vector2 center,
        List<Vector2> positives,
        List<CandidateNegative> rawNegatives,
        DeathwallMiningOptions opts,
        List<string>? warnings)
    {
        if (positives.Count == 0)
        {
            var empty = new MinedBoundsCandidate
            {
                Shape = opts.ShapeHint == DeathwallShapeHint.Rect ? DeathwallGeometryKind.Rect : DeathwallGeometryKind.Circle,
                CenterX = RoundCoord(center.X),
                CenterZ = RoundCoord(center.Y),
                Confidence = DeathwallConfidenceLevel.Low,
                ConfidenceReason = "Segment has no valid positive position samples.",
            };
            return new EvaluationResult(empty, []);
        }

        // 1. 计算径向统计量。
        var radii = new float[positives.Count];
        for (var i = 0; i < positives.Count; i++)
            radii[i] = Vector2.Distance(positives[i], center);
        Array.Sort(radii);

        var rIn = positives.Count >= 200 ? QuantileSorted(radii, 0.998f) : radii[^1];
        var qOuter = QuantileSorted(radii, Math.Clamp(opts.OuterDistanceQuantile, 0.5f, 0.98f));

        // 2. 计算最小外接旋转矩形（并强制对比 0° 与 45° 经典角度）。
        var rectFit = FitMinimumBoundingRect(positives, center);

        // 3. 多信号联合过滤负样本（同步收集场地内部的潜在挖空洞/裂隙负样本）。
        var accepted = new List<DeathwallNegativeSample>();
        var acceptRaw = new List<CandidateNegative>();
        var interiorNegatives = new List<CandidateNegative>();
        var rawDedup = DeduplicateGlobalNegatives(rawNegatives, opts.NegativeDedupWindowMs);

        for (var i = 0; i < rawDedup.Count; i++)
        {
            var cand = rawDedup[i];
            var rel = cand.Position - center;
            var r = rel.Length();
            var (absU, absV) = ProjectLocalAbs(rel, rectFit.RotationRad);
            var normRect = MathF.Max(
                rectFit.HalfWidth > 0.1f ? absU / rectFit.HalfWidth : 0f,
                rectFit.HalfLength > 0.1f ? absV / rectFit.HalfLength : 0f);

            var isStrictlyInterior = r < rIn * 0.78f && normRect < 0.80f;
            if (isStrictlyInterior
                && cand.HasNoRecentEnemyAttack
                && cand.EvidenceKind is DeathwallNegativeEvidenceKind.EnvironmentalDeath
                    or DeathwallNegativeEvidenceKind.EnvironmentalLethalDamage
                    or DeathwallNegativeEvidenceKind.BoundaryDotStatus)
            {
                interiorNegatives.Add(cand);
            }

            var passesHardGate = opts.ShapeHint == DeathwallShapeHint.Rect
                ? normRect >= 0.82f
                : r >= MathF.Min(qOuter, rIn * 0.85f) || normRect >= 0.88f;

            if (!passesHardGate || (r < rIn * 0.65f && normRect < 0.72f))
                continue;

            var score = 0f;
            var scoreParts = new List<string>(3);

            if (r >= qOuter || normRect >= 0.90f)
            {
                score += 0.40f;
                scoreParts.Add("outer_quantile");
            }
            else if (r >= rIn * 0.85f || normRect >= 0.82f)
            {
                score += 0.25f;
                scoreParts.Add("near_outer");
            }

            if (cand.HasNoRecentEnemyAttack)
            {
                score += 0.30f;
                scoreParts.Add("no_enemy_attack");
            }

            if (cand.EvidenceKind is DeathwallNegativeEvidenceKind.EnvironmentalDeath
                or DeathwallNegativeEvidenceKind.EnvironmentalLethalDamage
                or DeathwallNegativeEvidenceKind.BoundaryDotStatus)
            {
                score += 0.30f;
                scoreParts.Add(cand.EvidenceKind.ToString());
            }
            else
            {
                score += 0.15f;
                scoreParts.Add("unattributed_death");
            }

            if (score < MinAcceptSignalScore)
                continue;

            acceptRaw.Add(cand);
            accepted.Add(new DeathwallNegativeSample
            {
                FightKey = cand.FightKey,
                AtMs = cand.AtMs,
                ActorId = cand.ActorId,
                ActorName = cand.ActorName,
                X = RoundCoord(cand.Position.X),
                Z = RoundCoord(cand.Position.Y),
                RadialDistanceYalms = RoundSize(r),
                LocalAbsU = RoundSize(absU),
                LocalAbsV = RoundSize(absV),
                EvidenceKind = cand.EvidenceKind,
                ActionId = cand.ActionId,
                Label = cand.Label,
                Amount = cand.Amount,
                SignalScore = MathF.Round(score, 2),
                Reason = $"{cand.BaseReason} [{string.Join('+', scoreParts)}]",
            });
        }

        // 4. 判别最终几何形状。
        var shape = DetermineGeometryKind(rIn, rectFit, accepted, opts.ShapeHint);

        MinedBoundsCandidate candidate;
        if (shape == DeathwallGeometryKind.Rect)
        {
            candidate = BuildRectCandidate(center, rIn, rectFit, positives.Count, accepted, opts, warnings);
        }
        else
        {
            candidate = BuildCircleCandidate(center, rIn, positives.Count, accepted, opts, warnings);
        }

        // 5. 检测外边界内部的挖空洞/裂隙（仅当存在强证据内部死区负样本簇时升级为 CustomDiff）。
        var cutouts = DetectInteriorVoidPits(center, positives, interiorNegatives, shape, rIn, rectFit, opts);
        if (cutouts.Count > 0)
        {
            candidate = new MinedBoundsCandidate
            {
                Shape = DeathwallGeometryKind.CustomDiff,
                OuterShape = shape,
                CenterX = candidate.CenterX,
                CenterZ = candidate.CenterZ,
                RotationRad = candidate.RotationRad,
                InnerBoundYalms = candidate.InnerBoundYalms,
                OuterBoundYalms = candidate.OuterBoundYalms,
                RecommendedRadiusYalms = candidate.RecommendedRadiusYalms,
                InnerHalfWidthYalms = candidate.InnerHalfWidthYalms,
                InnerHalfLengthYalms = candidate.InnerHalfLengthYalms,
                OuterHalfWidthYalms = candidate.OuterHalfWidthYalms,
                OuterHalfLengthYalms = candidate.OuterHalfLengthYalms,
                RecommendedHalfWidthYalms = candidate.RecommendedHalfWidthYalms,
                RecommendedHalfLengthYalms = candidate.RecommendedHalfLengthYalms,
                GapYalms = candidate.GapYalms,
                Confidence = candidate.Confidence,
                ConfidenceReason = $"{candidate.ConfidenceReason} Detected {cutouts.Count} interior void cutout(s).",
                InteriorCutouts = cutouts,
            };
        }

        return new EvaluationResult(candidate, accepted);
    }

    private static List<MinedVoidCutout> DetectInteriorVoidPits(
        Vector2 arenaCenter,
        List<Vector2> positives,
        List<CandidateNegative> interiorNegatives,
        DeathwallGeometryKind outerShape,
        float outerRIn,
        RectFitResult rectFit,
        DeathwallMiningOptions opts)
    {
        if (interiorNegatives.Count < 2 || positives.Count < opts.MinPositiveSamplesPerSegment)
            return [];

        var outerMinRadius = outerShape == DeathwallGeometryKind.Rect
            ? MathF.Min(rectFit.HalfWidth, rectFit.HalfLength)
            : outerRIn;
        if (outerMinRadius < 4.0f)
            return [];

        // 按邻近距离（单链接聚类）分组内部死区负样本。
        const float clusterLinkDistSq = 6.5f * 6.5f;
        var visited = new bool[interiorNegatives.Count];
        var cutouts = new List<MinedVoidCutout>();

        for (var i = 0; i < interiorNegatives.Count; i++)
        {
            if (visited[i])
                continue;

            var cluster = new List<CandidateNegative>();
            var queue = new Queue<int>();
            visited[i] = true;
            queue.Enqueue(i);

            while (queue.Count > 0)
            {
                var idx = queue.Dequeue();
                var curr = interiorNegatives[idx];
                cluster.Add(curr);

                for (var j = 0; j < interiorNegatives.Count; j++)
                {
                    if (visited[j])
                        continue;
                    if (Vector2.DistanceSquared(curr.Position, interiorNegatives[j].Position) <= clusterLinkDistSq)
                    {
                        visited[j] = true;
                        queue.Enqueue(j);
                    }
                }
            }

            if (cluster.Count < 2)
                continue;

            var sum = Vector2.Zero;
            for (var c = 0; c < cluster.Count; c++)
                sum += cluster[c].Position;
            var centroid = sum / cluster.Count;

            // 若极靠近场地中心（月环中心洞典型形态），优先吸附到场地中心。
            if (Vector2.Distance(centroid, arenaCenter) <= 2.5f)
                centroid = arenaCenter;

            // 判断负样本簇是圆形洞（月环中心坑）还是拉长裂隙（split-rift）。
            var negPoints = new List<Vector2>(cluster.Count);
            var maxNegR = 0f;
            for (var c = 0; c < cluster.Count; c++)
            {
                var p = cluster[c].Position;
                negPoints.Add(p);
                var d = Vector2.Distance(p, centroid);
                if (d > maxNegR)
                    maxNegR = d;
            }

            var minPosDist = float.PositiveInfinity;
            for (var p = 0; p < positives.Count; p++)
            {
                var d = Vector2.Distance(positives[p], centroid);
                if (d < minPosDist)
                    minPosDist = d;
            }

            var fitRect = FitMinimumBoundingRect(negPoints, centroid);
            var majorHalf = MathF.Max(fitRect.HalfWidth, fitRect.HalfLength);
            var minorHalf = MathF.Max(0.1f, MathF.Min(fitRect.HalfWidth, fitRect.HalfLength));
            var isElongatedRift = cluster.Count >= 3 && majorHalf >= 3.0f && (majorHalf / minorHalf) >= 1.8f;

            if (isElongatedRift)
            {
                var hw = MathF.Max(0.75f, fitRect.HalfWidth + 0.25f);
                var hl = MathF.Max(0.75f, fitRect.HalfLength + 0.25f);
                var cos = MathF.Cos(fitRect.RotationRad);
                var sin = MathF.Sin(fitRect.RotationRad);
                var deepPosInside = 0;
                for (var p = 0; p < positives.Count; p++)
                {
                    var rel = positives[p] - centroid;
                    var u = MathF.Abs((rel.X * cos) + (rel.Y * sin));
                    var v = MathF.Abs((-rel.X * sin) + (rel.Y * cos));
                    if (u < hw * 0.75f && v < hl * 0.75f)
                        deepPosInside++;
                }

                // 若裂隙内部出现大量安全正样本，说明是机制伤害而非真实地形裂隙。
                if (deepPosInside > Math.Max(2, positives.Count / 20))
                    continue;

                var conf = deepPosInside == 0 && cluster.Count >= 4
                    ? DeathwallConfidenceLevel.High
                    : DeathwallConfidenceLevel.Medium;

                cutouts.Add(new MinedVoidCutout
                {
                    Shape = DeathwallGeometryKind.Rect,
                    CenterX = RoundCoord(centroid.X),
                    CenterZ = RoundCoord(centroid.Y),
                    RadiusOrHalfWidthYalms = RoundSize(hw),
                    HalfLengthYalms = RoundSize(hl),
                    RotationRad = fitRect.RotationRad,
                    NegativeSampleCount = cluster.Count,
                    Confidence = conf,
                });
                continue;
            }

            // 圆形内部挖空洞（donut）：要求中心区明显少有安全正样本且未吞并外圈。
            if (!float.IsFinite(minPosDist) || minPosDist < 1.25f)
                continue;

            var maxAllowedRadius = outerMinRadius * 0.80f;
            float recRadius;
            DeathwallConfidenceLevel circleConf;
            if (minPosDist > maxNegR + 1e-3f)
            {
                var midpoint = (maxNegR + minPosDist) * 0.5f;
                var lo = MathF.Max(0.75f, maxNegR);
                var hi = MathF.Min(maxAllowedRadius, minPosDist - 0.1f);
                recRadius = hi >= lo ? Math.Clamp(midpoint, lo, hi) : hi;
                var gap = minPosDist - maxNegR;
                circleConf = cluster.Count >= 3 && gap <= opts.HighConfidenceGapYalms * 2.0f
                    ? DeathwallConfidenceLevel.High
                    : DeathwallConfidenceLevel.Medium;
            }
            else
            {
                // 若存在少量坠落/边缘抖动重叠，回退至最近安全正样本内侧半径。
                recRadius = MathF.Min(maxAllowedRadius, minPosDist - opts.NegativeSafetyInsetYalms);
                if (recRadius < 0.75f)
                    continue;
                circleConf = DeathwallConfidenceLevel.Medium;
            }

            if (recRadius < 0.75f || recRadius > maxAllowedRadius)
                continue;

            var deepPosCount = 0;
            var deepRadSq = (recRadius * 0.8f) * (recRadius * 0.8f);
            for (var p = 0; p < positives.Count; p++)
            {
                if (Vector2.DistanceSquared(positives[p], centroid) < deepRadSq)
                    deepPosCount++;
            }
            if (deepPosCount > Math.Max(1, positives.Count / 40))
                continue;

            cutouts.Add(new MinedVoidCutout
            {
                Shape = DeathwallGeometryKind.Circle,
                CenterX = RoundCoord(centroid.X),
                CenterZ = RoundCoord(centroid.Y),
                RadiusOrHalfWidthYalms = RoundSize(recRadius),
                HalfLengthYalms = 0f,
                RotationRad = 0f,
                NegativeSampleCount = cluster.Count,
                Confidence = circleConf,
            });
        }

        if (cutouts.Count > ArenaBoundsSpec.MaxCutouts)
            cutouts.RemoveRange(ArenaBoundsSpec.MaxCutouts, cutouts.Count - ArenaBoundsSpec.MaxCutouts);

        return cutouts;
    }

    private static List<CandidateNegative> DeduplicateGlobalNegatives(List<CandidateNegative> candidates, long dedupWindowMs)
    {
        if (candidates.Count <= 1)
            return [.. candidates];

        var sorted = candidates
            .OrderBy(static c => c.FightKey, StringComparer.Ordinal)
            .ThenBy(static c => c.ActorId)
            .ThenBy(static c => c.AtMs)
            .ToList();

        var result = new List<CandidateNegative>(sorted.Count);
        var window = Math.Max(0L, dedupWindowMs);
        for (var i = 0; i < sorted.Count; i++)
        {
            var curr = sorted[i];
            if (result.Count == 0
                || !string.Equals(result[^1].FightKey, curr.FightKey, StringComparison.Ordinal)
                || result[^1].ActorId != curr.ActorId
                || curr.AtMs - result[^1].AtMs > window)
            {
                result.Add(curr);
                continue;
            }

            if (EvidencePriority(curr.EvidenceKind) > EvidencePriority(result[^1].EvidenceKind))
                result[^1] = curr;
        }

        return result;
    }

    private static DeathwallGeometryKind DetermineGeometryKind(
        float rIn,
        RectFitResult rectFit,
        List<DeathwallNegativeSample> acceptedNegatives,
        DeathwallShapeHint hint)
    {
        if (hint == DeathwallShapeHint.Circle)
            return DeathwallGeometryKind.Circle;
        if (hint == DeathwallShapeHint.Rect)
            return DeathwallGeometryKind.Rect;

        var maxHalf = MathF.Max(rectFit.HalfWidth, rectFit.HalfLength);
        var minHalf = MathF.Max(0.1f, MathF.Min(rectFit.HalfWidth, rectFit.HalfLength));
        var cornerRatio = maxHalf > 0.1f ? rIn / maxHalf : 1.0f;
        var aspectRatio = maxHalf / minHalf;
        var circleArea = MathF.PI * rIn * rIn;
        var rectArea = 4f * rectFit.HalfWidth * rectFit.HalfLength;

        var rectLikeByPositive = cornerRatio >= 1.18f || (aspectRatio >= 1.25f && rectArea < circleArea * 0.92f);

        // 若有足够负样本，用负样本贴合残差作为决胜判据。
        if (acceptedNegatives.Count >= 2 && rectFit.HalfWidth > 0.5f && rectFit.HalfLength > 0.5f)
        {
            var meanR = 0f;
            var meanSideRatio = 0f;
            for (var i = 0; i < acceptedNegatives.Count; i++)
            {
                var n = acceptedNegatives[i];
                meanR += n.RadialDistanceYalms;
                meanSideRatio += MathF.Max(n.LocalAbsU / rectFit.HalfWidth, n.LocalAbsV / rectFit.HalfLength);
            }
            meanR /= acceptedNegatives.Count;
            meanSideRatio /= acceptedNegatives.Count;

            var circleResidual = 0f;
            var rectResidual = 0f;
            for (var i = 0; i < acceptedNegatives.Count; i++)
            {
                var n = acceptedNegatives[i];
                circleResidual += MathF.Abs(n.RadialDistanceYalms - meanR);
                var s = MathF.Max(n.LocalAbsU / rectFit.HalfWidth, n.LocalAbsV / rectFit.HalfLength);
                rectResidual += MathF.Abs(s - meanSideRatio) * maxHalf;
            }

            if (rectResidual + 0.35f < circleResidual)
                return DeathwallGeometryKind.Rect;
            if (circleResidual + 0.35f < rectResidual)
                return DeathwallGeometryKind.Circle;
        }

        return rectLikeByPositive ? DeathwallGeometryKind.Rect : DeathwallGeometryKind.Circle;
    }

    private static MinedBoundsCandidate BuildCircleCandidate(
        Vector2 center,
        float rIn,
        int positiveCount,
        List<DeathwallNegativeSample> accepted,
        DeathwallMiningOptions opts,
        List<string>? warnings)
    {
        float? rOut = null;
        float? gap = null;
        float recommended;
        var hasOverlap = false;

        if (accepted.Count > 0)
        {
            var minNegR = float.PositiveInfinity;
            for (var i = 0; i < accepted.Count; i++)
            {
                if (accepted[i].RadialDistanceYalms < minNegR)
                    minNegR = accepted[i].RadialDistanceYalms;
            }
            rOut = minNegR;

            if (minNegR > rIn + 1e-3f)
            {
                gap = minNegR - rIn;
                var midpoint = (rIn + minNegR) * 0.5f;
                var insetLimit = minNegR - opts.NegativeSafetyInsetYalms;
                recommended = MathF.Min(midpoint, insetLimit);
                if (insetLimit >= rIn)
                    recommended = MathF.Max(rIn, recommended);
                else
                    recommended = MathF.Max(0.5f, insetLimit);
            }
            else
            {
                gap = 0f;
                hasOverlap = true;
                recommended = MathF.Max(0.5f, minNegR - opts.NegativeSafetyInsetYalms);
                warnings?.Add($"Circle boundary overlap detected: R_out ({minNegR:F2}) <= R_in ({rIn:F2}). Using conservative inset.");
            }
        }
        else
        {
            recommended = rIn;
            warnings?.Add("No accepted negative samples; output is a lower-bound estimate (Low confidence).");
        }

        var (conf, reason) = EvaluateConfidence(positiveCount, accepted.Count, gap, hasOverlap, opts);

        return new MinedBoundsCandidate
        {
            Shape = DeathwallGeometryKind.Circle,
            CenterX = RoundCoord(center.X),
            CenterZ = RoundCoord(center.Y),
            RotationRad = 0f,
            InnerBoundYalms = RoundSize(rIn),
            OuterBoundYalms = rOut.HasValue ? RoundSize(rOut.Value) : null,
            RecommendedRadiusYalms = RoundSize(recommended),
            GapYalms = gap.HasValue ? RoundSize(gap.Value) : null,
            Confidence = conf,
            ConfidenceReason = reason,
        };
    }

    private static MinedBoundsCandidate BuildRectCandidate(
        Vector2 center,
        float rIn,
        RectFitResult rectFit,
        int positiveCount,
        List<DeathwallNegativeSample> accepted,
        DeathwallMiningOptions opts,
        List<string>? warnings)
    {
        var hwIn = rectFit.HalfWidth;
        var hlIn = rectFit.HalfLength;
        float? hwOut = null;
        float? hlOut = null;
        var hasOverlap = false;

        if (accepted.Count > 0)
        {
            var minU = float.PositiveInfinity;
            var minV = float.PositiveInfinity;
            for (var i = 0; i < accepted.Count; i++)
            {
                var n = accepted[i];
                var ratioU = n.LocalAbsU / MathF.Max(hwIn, 1f);
                var ratioV = n.LocalAbsV / MathF.Max(hlIn, 1f);
                if (ratioU >= ratioV)
                    minU = MathF.Min(minU, n.LocalAbsU);
                else
                    minV = MathF.Min(minV, n.LocalAbsV);
            }

            if (float.IsFinite(minU))
                hwOut = minU;
            if (float.IsFinite(minV))
                hlOut = minV;

            // 近似正方形且仅单侧有触墙样本时，对称推导另一侧上界。
            var symmetricNote = false;
            if (MathF.Abs(hwIn - hlIn) <= 1.0f)
            {
                if (hwOut.HasValue && !hlOut.HasValue)
                {
                    hlOut = hwOut.Value;
                    symmetricNote = true;
                }
                else if (hlOut.HasValue && !hwOut.HasValue)
                {
                    hwOut = hlOut.Value;
                    symmetricNote = true;
                }
            }

            if (symmetricNote)
                warnings?.Add("Square rect boundary inferred symmetrically on missing axis from single-axis wall hits.");
        }
        else
        {
            warnings?.Add("No accepted negative samples for rect arena; output is a lower-bound estimate (Low confidence).");
        }

        var (recHw, gapU, overlapU) = BracketAxis(hwIn, hwOut, opts.NegativeSafetyInsetYalms);
        var (recHl, gapV, overlapV) = BracketAxis(hlIn, hlOut, opts.NegativeSafetyInsetYalms);
        hasOverlap = overlapU || overlapV;
        if (hasOverlap)
            warnings?.Add("Rect boundary overlap detected between positive inner bound and negative outer hit.");

        float? gap = null;
        if (gapU.HasValue && gapV.HasValue)
            gap = MathF.Max(gapU.Value, gapV.Value);
        else if (gapU.HasValue)
            gap = gapU.Value;
        else if (gapV.HasValue)
            gap = gapV.Value;

        var (conf, reason) = EvaluateConfidence(positiveCount, accepted.Count, gap, hasOverlap, opts);

        return new MinedBoundsCandidate
        {
            Shape = DeathwallGeometryKind.Rect,
            CenterX = RoundCoord(center.X),
            CenterZ = RoundCoord(center.Y),
            RotationRad = rectFit.RotationRad,
            InnerBoundYalms = RoundSize(rIn),
            OuterBoundYalms = hwOut.HasValue && hlOut.HasValue ? RoundSize(MathF.Max(hwOut.Value, hlOut.Value)) : (hwOut ?? hlOut).HasValue ? RoundSize((hwOut ?? hlOut)!.Value) : null,
            RecommendedRadiusYalms = RoundSize(MathF.Max(recHw, recHl)),
            InnerHalfWidthYalms = RoundSize(hwIn),
            InnerHalfLengthYalms = RoundSize(hlIn),
            OuterHalfWidthYalms = hwOut.HasValue ? RoundSize(hwOut.Value) : null,
            OuterHalfLengthYalms = hlOut.HasValue ? RoundSize(hlOut.Value) : null,
            RecommendedHalfWidthYalms = RoundSize(recHw),
            RecommendedHalfLengthYalms = RoundSize(recHl),
            GapYalms = gap.HasValue ? RoundSize(gap.Value) : null,
            Confidence = conf,
            ConfidenceReason = reason,
        };
    }

    private static (float Recommended, float? Gap, bool Overlap) BracketAxis(float inner, float? outer, float inset)
    {
        if (!outer.HasValue)
            return (inner, null, false);

        var outVal = outer.Value;
        if (outVal > inner + 1e-3f)
        {
            var gap = outVal - inner;
            var midpoint = (inner + outVal) * 0.5f;
            var insetLimit = outVal - inset;
            var rec = MathF.Min(midpoint, insetLimit);
            rec = insetLimit >= inner ? MathF.Max(inner, rec) : MathF.Max(0.5f, insetLimit);
            return (rec, gap, false);
        }

        return (MathF.Max(0.5f, outVal - inset), 0f, true);
    }

    private static (DeathwallConfidenceLevel Level, string Reason) EvaluateConfidence(
        int positiveCount,
        int negativeCount,
        float? gap,
        bool hasOverlap,
        DeathwallMiningOptions opts)
    {
        if (negativeCount == 0 || !gap.HasValue)
            return (DeathwallConfidenceLevel.Low, $"No accepted wall-hit negative samples (positives={positiveCount}); lower bound only.");

        if (positiveCount < opts.MinPositiveSamplesPerSegment)
            return (DeathwallConfidenceLevel.Low, $"Insufficient positive samples ({positiveCount} < {opts.MinPositiveSamplesPerSegment}).");

        if (hasOverlap)
            return (DeathwallConfidenceLevel.Medium, $"Wall hits overlap positive points (positives={positiveCount}, negatives={negativeCount}); conservative inset applied.");

        if (negativeCount >= opts.MinNegativeSamplesForHighConfidence && gap.Value <= opts.HighConfidenceGapYalms + 1e-3f)
            return (DeathwallConfidenceLevel.High, $"Converged gap {gap.Value:F2}y <= {opts.HighConfidenceGapYalms:F2}y with {negativeCount} independent wall hits.");

        if (gap.Value <= opts.MediumConfidenceGapYalms + 1e-3f)
            return (DeathwallConfidenceLevel.Medium, $"Moderate gap {gap.Value:F2}y with {negativeCount} wall hit(s).");

        return (DeathwallConfidenceLevel.Low, $"Wide gap {gap.Value:F2}y > {opts.MediumConfidenceGapYalms:F2}y; collect additional samples.");
    }

    private static RectFitResult FitMinimumBoundingRect(List<Vector2> points, Vector2 center)
    {
        var hull = ComputeConvexHull(points);
        var candidateAngles = new List<float>(hull.Count + 2) { 0f, MathF.PI * 0.25f };
        for (var i = 0; i < hull.Count; i++)
        {
            var a = hull[i];
            var b = hull[(i + 1) % hull.Count];
            var edge = b - a;
            if (edge.LengthSquared() < 1e-4f)
                continue;
            candidateAngles.Add(NormalizeQuarterTurn(MathF.Atan2(edge.Y, edge.X)));
        }

        var bestArea = float.PositiveInfinity;
        var bestAngle = 0f;
        var bestHw = 0f;
        var bestHl = 0f;

        for (var i = 0; i < candidateAngles.Count; i++)
        {
            var angle = candidateAngles[i];
            var cos = MathF.Cos(angle);
            var sin = MathF.Sin(angle);
            var maxU = 0f;
            var maxV = 0f;
            for (var p = 0; p < hull.Count; p++)
            {
                var rel = hull[p] - center;
                var u = MathF.Abs((rel.X * cos) + (rel.Y * sin));
                var v = MathF.Abs((-rel.X * sin) + (rel.Y * cos));
                if (u > maxU) maxU = u;
                if (v > maxV) maxV = v;
            }
            var area = 4f * maxU * maxV;
            if (area < bestArea)
            {
                bestArea = area;
                bestAngle = angle;
                bestHw = maxU;
                bestHl = maxV;
            }
        }

        // 角度规范化：接近 0°/90° 对齐为 0，接近 45° 对齐为 PI/4。
        if (MathF.Abs(bestAngle) <= AngleSnapToleranceRad || MathF.Abs(bestAngle - MathF.PI * 0.5f) <= AngleSnapToleranceRad)
        {
            bestAngle = 0f;
            (bestHw, bestHl) = ComputeHalfExtentsAtAngle(hull, center, 0f);
        }
        else if (MathF.Abs(bestAngle - MathF.PI * 0.25f) <= AngleSnapToleranceRad)
        {
            bestAngle = MathF.PI * 0.25f;
            (bestHw, bestHl) = ComputeHalfExtentsAtAngle(hull, center, bestAngle);
        }

        return new RectFitResult(bestAngle, bestHw, bestHl);
    }

    private static (float HalfWidth, float HalfLength) ComputeHalfExtentsAtAngle(List<Vector2> points, Vector2 center, float angle)
    {
        var cos = MathF.Cos(angle);
        var sin = MathF.Sin(angle);
        var maxU = 0f;
        var maxV = 0f;
        for (var i = 0; i < points.Count; i++)
        {
            var rel = points[i] - center;
            var u = MathF.Abs((rel.X * cos) + (rel.Y * sin));
            var v = MathF.Abs((-rel.X * sin) + (rel.Y * cos));
            if (u > maxU) maxU = u;
            if (v > maxV) maxV = v;
        }
        return (maxU, maxV);
    }

    private static (float AbsU, float AbsV) ProjectLocalAbs(Vector2 rel, float angle)
    {
        var cos = MathF.Cos(angle);
        var sin = MathF.Sin(angle);
        return (MathF.Abs((rel.X * cos) + (rel.Y * sin)), MathF.Abs((-rel.X * sin) + (rel.Y * cos)));
    }

    private static float NormalizeQuarterTurn(float angle)
    {
        var halfPi = MathF.PI * 0.5f;
        while (angle < 0f) angle += halfPi;
        while (angle >= halfPi) angle -= halfPi;
        return angle;
    }

    private static List<Vector2> ComputeConvexHull(List<Vector2> input)
    {
        if (input.Count <= 3)
            return [.. input];

        var sorted = new List<Vector2>(input);
        sorted.Sort(static (a, b) => a.X != b.X ? a.X.CompareTo(b.X) : a.Y.CompareTo(b.Y));

        var lower = new List<Vector2>(sorted.Count);
        for (var i = 0; i < sorted.Count; i++)
        {
            while (lower.Count >= 2 && Cross(lower[^2], lower[^1], sorted[i]) <= 0f)
                lower.RemoveAt(lower.Count - 1);
            lower.Add(sorted[i]);
        }

        var upper = new List<Vector2>(sorted.Count);
        for (var i = sorted.Count - 1; i >= 0; i--)
        {
            while (upper.Count >= 2 && Cross(upper[^2], upper[^1], sorted[i]) <= 0f)
                upper.RemoveAt(upper.Count - 1);
            upper.Add(sorted[i]);
        }

        lower.RemoveAt(lower.Count - 1);
        upper.RemoveAt(upper.Count - 1);
        lower.AddRange(upper);
        return lower.Count > 0 ? lower : [.. input];
    }

    private static float Cross(Vector2 o, Vector2 a, Vector2 b) =>
        ((a.X - o.X) * (b.Y - o.Y)) - ((a.Y - o.Y) * (b.X - o.X));

    private static bool HasProvenArenaChange(
        TriggerGroup group,
        Vector2 globalCenter,
        in EvaluationResult globalRef,
        float? baseOuter,
        DeathwallMiningOptions opts)
    {
        var cand = group.Evaluation.Candidate;
        var globalCand = globalRef.Candidate;
        var acceptedCount = group.Evaluation.AcceptedNegatives.Count;

        // 1. 负样本证实内缩（Shrink）：触墙上界严格小于全局安全内界 - 容差。
        if (acceptedCount > 0)
        {
            var groupOuter = GetEffectiveOuterBound(cand);
            var globalInner = GetEffectiveInnerBound(globalCand);
            if (groupOuter.HasValue && globalInner > 0f && groupOuter.Value < globalInner - opts.MergeToleranceYalms)
                return true;
        }

        // 2. 显著移中心/转场（Relocate）：必须明显超出原场地范围（避免全队某段抱团站角落被误判转场）。
        if (group.CombinedPositives.Count >= opts.MinPositiveSamplesPerSegment
            && Vector2.Distance(group.Center, globalCenter) > MathF.Max(15.0f, GetEffectiveInnerBound(globalCand) * 1.25f))
        {
            return true;
        }
        if (group.CombinedPositives.Count >= opts.MinPositiveSamplesPerSegment && globalCand.InnerBoundYalms > 1f)
        {
            var outsideCount = 0;
            var maxAllowSq = MathF.Pow(globalCand.InnerBoundYalms + 2.0f, 2f);
            for (var i = 0; i < group.CombinedPositives.Count; i++)
            {
                if (Vector2.DistanceSquared(group.CombinedPositives[i], globalCenter) > maxAllowSq)
                    outsideCount++;
            }
            if (outsideCount * 10 >= group.CombinedPositives.Count * 3)
                return true;
        }

        // 3. 负样本证实扩圈（Expand）。
        if (baseOuter.HasValue
            && group.CombinedPositives.Count >= opts.MinPositiveSamplesPerSegment
            && cand.InnerBoundYalms > baseOuter.Value + opts.MergeToleranceYalms)
        {
            return true;
        }

        // 4. 显著形状变化（ShapeChange）。
        if (acceptedCount >= 2 && cand.Shape != globalCand.Shape)
            return true;

        return false;
    }

    private static float? GetEffectiveOuterBound(MinedBoundsCandidate c)
    {
        if (c.Shape == DeathwallGeometryKind.Rect)
        {
            if (c.OuterHalfWidthYalms.HasValue && c.OuterHalfLengthYalms.HasValue)
                return MathF.Min(c.OuterHalfWidthYalms.Value, c.OuterHalfLengthYalms.Value);
            return c.OuterHalfWidthYalms ?? c.OuterHalfLengthYalms;
        }
        return c.OuterBoundYalms;
    }

    private static float GetEffectiveInnerBound(MinedBoundsCandidate c)
    {
        if (c.Shape == DeathwallGeometryKind.Rect)
        {
            var hw = c.InnerHalfWidthYalms ?? c.InnerBoundYalms;
            var hl = c.InnerHalfLengthYalms ?? c.InnerBoundYalms;
            return MathF.Min(hw, hl);
        }
        return c.InnerBoundYalms;
    }

    private static bool AreCandidatesEquivalent(MinedBoundsCandidate a, MinedBoundsCandidate b, float toleranceYalms)
    {
        if (a.Shape != b.Shape)
            return false;
        if ((a.InteriorCutouts?.Count ?? 0) != (b.InteriorCutouts?.Count ?? 0))
            return false;
        if (Vector2.Distance(new Vector2(a.CenterX, a.CenterZ), new Vector2(b.CenterX, b.CenterZ)) > toleranceYalms * 2f)
            return false;

        var effShape = a.OuterShape ?? a.Shape;
        if (effShape == DeathwallGeometryKind.Rect)
        {
            var angleDiff = MathF.Abs(NormalizeQuarterTurn(a.RotationRad) - NormalizeQuarterTurn(b.RotationRad));
            if (angleDiff > AngleSnapToleranceRad * 2f)
                return false;

            var aw = a.RecommendedHalfWidthYalms ?? a.InnerHalfWidthYalms ?? a.RecommendedRadiusYalms;
            var bw = b.RecommendedHalfWidthYalms ?? b.InnerHalfWidthYalms ?? b.RecommendedRadiusYalms;
            var al = a.RecommendedHalfLengthYalms ?? a.InnerHalfLengthYalms ?? a.RecommendedRadiusYalms;
            var bl = b.RecommendedHalfLengthYalms ?? b.InnerHalfLengthYalms ?? b.RecommendedRadiusYalms;
            return MathF.Abs(aw - bw) <= toleranceYalms && MathF.Abs(al - bl) <= toleranceYalms;
        }

        return MathF.Abs(a.RecommendedRadiusYalms - b.RecommendedRadiusYalms) <= toleranceYalms;
    }

    private static MapEffectTransitionKind ClassifyTransition(
        MinedArenaCluster fromCluster,
        MinedArenaCluster toCluster,
        string baseClusterId,
        float toleranceYalms)
    {
        if (string.Equals(fromCluster.ClusterId, toCluster.ClusterId, StringComparison.Ordinal))
            return MapEffectTransitionKind.NoChange;

        if (string.Equals(toCluster.ClusterId, baseClusterId, StringComparison.Ordinal))
            return MapEffectTransitionKind.Reset;

        var a = fromCluster.Candidate;
        var b = toCluster.Candidate;
        if (a.Shape != b.Shape)
            return MapEffectTransitionKind.ShapeChange;

        var areaA = EstimateArea(a);
        var areaB = EstimateArea(b);
        var sizeA = a.Shape == DeathwallGeometryKind.Rect
            ? MathF.Max(a.RecommendedHalfWidthYalms ?? a.RecommendedRadiusYalms, a.RecommendedHalfLengthYalms ?? a.RecommendedRadiusYalms)
            : a.RecommendedRadiusYalms;
        var sizeB = b.Shape == DeathwallGeometryKind.Rect
            ? MathF.Max(b.RecommendedHalfWidthYalms ?? b.RecommendedRadiusYalms, b.RecommendedHalfLengthYalms ?? b.RecommendedRadiusYalms)
            : b.RecommendedRadiusYalms;

        if (MathF.Abs(sizeB - sizeA) <= toleranceYalms && MathF.Abs(areaB - areaA) <= MathF.Max(1f, areaA * 0.05f))
            return MapEffectTransitionKind.NoChange;

        return areaB < areaA ? MapEffectTransitionKind.Shrink : MapEffectTransitionKind.Expand;
    }

    private static float EstimateArea(MinedBoundsCandidate c)
    {
        if (c.Shape == DeathwallGeometryKind.Rect)
        {
            var hw = c.RecommendedHalfWidthYalms ?? c.InnerHalfWidthYalms ?? c.RecommendedRadiusYalms;
            var hl = c.RecommendedHalfLengthYalms ?? c.InnerHalfLengthYalms ?? c.RecommendedRadiusYalms;
            return 4f * hw * hl;
        }
        return MathF.PI * c.RecommendedRadiusYalms * c.RecommendedRadiusYalms;
    }

    private static DeathwallInvariantSummary ValidateReportBounds(List<MinedArenaCluster> clusters)
    {
        var summary = new DeathwallInvariantSummary();
        for (var i = 0; i < clusters.Count; i++)
        {
            var cluster = clusters[i];
            var spec = cluster.Candidate.ToArenaBoundsSpec();

            if (!IsFinite(spec.CenterXZ.X, spec.CenterXZ.Y))
                summary.Errors.Add($"[{cluster.ClusterId}] Non-finite center ({spec.CenterXZ.X}, {spec.CenterXZ.Y}).");
            if (!float.IsFinite(spec.RotationRad))
                summary.Errors.Add($"[{cluster.ClusterId}] Non-finite rotation {spec.RotationRad}.");
            if (!float.IsFinite(spec.HalfWidthOrRadius) || spec.HalfWidthOrRadius <= 0f)
                summary.Errors.Add($"[{cluster.ClusterId}] Non-positive/non-finite HalfWidthOrRadius ({spec.HalfWidthOrRadius}).");
            if (spec.Shape == ArenaShape.Rect && (!float.IsFinite(spec.HalfLength) || spec.HalfLength <= 0f))
                summary.Errors.Add($"[{cluster.ClusterId}] Non-positive/non-finite HalfLength ({spec.HalfLength}).");
            if (spec.Shape == ArenaShape.CustomDiff)
            {
                if (!IsFinite(spec.CutoutCenterXZ.X, spec.CutoutCenterXZ.Y))
                    summary.Errors.Add($"[{cluster.ClusterId}] Non-finite CutoutCenterXZ ({spec.CutoutCenterXZ.X}, {spec.CutoutCenterXZ.Y}).");
                for (var c = 0; c < spec.CutoutCount; c++)
                {
                    var cut = spec.Cutouts[c];
                    if (!IsFinite(cut.CenterXZ.X, cut.CenterXZ.Y) || !float.IsFinite(cut.RotationRad)
                        || !float.IsFinite(cut.Radius) || cut.Radius <= 0f
                        || (cut.IsRect && (!float.IsFinite(cut.HalfLength) || cut.HalfLength <= 0f)))
                    {
                        summary.Errors.Add($"[{cluster.ClusterId}] Invalid interior cutout[{c}].");
                    }
                }
            }

            if (cluster.Candidate.OuterBoundYalms is { } outer && outer < cluster.Candidate.InnerBoundYalms)
                summary.Warnings.Add($"[{cluster.ClusterId}] OuterBoundYalms ({outer:F2}) < InnerBoundYalms ({cluster.Candidate.InnerBoundYalms:F2}); check wall-hit lag or center drift.");
        }

        summary.IsValid = summary.Errors.Count == 0;
        return summary;
    }

    private static float QuantileSorted(float[] sorted, float q)
    {
        if (sorted.Length == 0)
            return 0f;
        if (sorted.Length == 1)
            return sorted[0];

        var pos = Math.Clamp(q, 0f, 1f) * (sorted.Length - 1);
        var lo = (int)MathF.Floor(pos);
        var hi = Math.Min(sorted.Length - 1, lo + 1);
        var t = pos - lo;
        return sorted[lo] + ((sorted[hi] - sorted[lo]) * t);
    }

    private static float RoundCoord(float value) => MathF.Round(value, 2);
    private static float RoundSize(float value) => MathF.Round(value * 20f) * 0.05f;
    private static bool IsFinite(float a, float b) => float.IsFinite(a) && float.IsFinite(b);

    private readonly record struct TimeWindow(long StartMs, long EndMs);
    private readonly record struct TriggerGroupKey(bool HasTrigger, byte Index, uint State);
    private readonly record struct RectFitResult(float RotationRad, float HalfWidth, float HalfLength);
    private readonly record struct EvaluationResult(MinedBoundsCandidate Candidate, List<DeathwallNegativeSample> AcceptedNegatives);

    private sealed class CandidateNegative
    {
        public string FightKey { get; init; } = string.Empty;
        public long AtMs { get; init; }
        public long ActorId { get; init; }
        public string ActorName { get; init; } = string.Empty;
        public Vector2 Position { get; init; }
        public DeathwallNegativeEvidenceKind EvidenceKind { get; init; }
        public uint ActionId { get; init; }
        public string? Label { get; init; }
        public long Amount { get; init; }
        public bool HasNoRecentEnemyAttack { get; init; }
        public string BaseReason { get; init; } = string.Empty;
    }

    private sealed class RawSegment
    {
        public string SegmentId { get; init; } = string.Empty;
        public string FightKey { get; init; } = string.Empty;
        public int OrderInFight { get; init; }
        public long StartMs { get; init; }
        public long EndMs { get; init; }
        public MapEffectTriggerSummary? Trigger { get; init; }
        public List<Vector2> PositivePoints { get; } = [];
        public List<Vector2> CleanedPositivePoints { get; set; } = [];
        public List<CandidateNegative> RawNegatives { get; } = [];
    }

    private sealed class TriggerGroup
    {
        public TriggerGroupKey Key { get; init; }
        public bool IsBaseGroup { get; init; }
        public List<RawSegment> Segments { get; } = [];
        public List<Vector2> CombinedPositives { get; set; } = [];
        public Vector2 Center { get; set; }
        public EvaluationResult Evaluation { get; set; }
    }

    private sealed class ClusterBuilder
    {
        public string ClusterId { get; init; } = string.Empty;
        public bool IsBaseArena { get; init; }
        public Vector2 Center { get; init; }
        public List<TriggerGroup> Groups { get; } = [];
        public List<RawSegment> Segments { get; } = [];
        public List<Vector2> AllPositives { get; } = [];
        public List<CandidateNegative> AllRawNegatives { get; } = [];
        public MinedBoundsCandidate Candidate { get; set; } = new();
        public List<DeathwallNegativeSample> AcceptedNegatives { get; set; } = [];
    }
}
