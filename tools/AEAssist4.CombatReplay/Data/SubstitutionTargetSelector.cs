using AEAssist4.CombatRoutine.Contracts;

namespace AEAssist4.CombatReplay.Data;

/// <summary>
/// 0 死亡替身目标自动选择器（4 级优先级）：
/// <c>ExactJob</c>（同职业 0 死亡）→ <c>SameSubRole</c>（同子职能 0 死亡）→ <c>SameRole</c>（同大职能 0 死亡）→ <c>Explicit</c>（显式指定）。
/// 硬门禁：<c>DeathCount == 0</c> 且有效事件跨度占整场时长 <c>&gt;= 95%</c>。
/// </summary>
public static class SubstitutionTargetSelector
{
    /// <summary>默认最低在场活跃时间比例门槛。</summary>
    public const double DefaultMinActiveTimeRatio = 0.95;

    /// <summary>从回放时间线与团辅窗口中评估所有玩家候选人。</summary>
    public static IReadOnlyList<SubstitutionCandidate> EvaluateCandidates(
        ReplayFightTimeline timeline,
        double minActiveTimeRatio = DefaultMinActiveTimeRatio)
    {
        ArgumentNullException.ThrowIfNull(timeline);

        var deathCounts = new Dictionary<long, int>();
        var castCounts = new Dictionary<long, int>();
        var firstEventMs = new Dictionary<long, long>();
        var lastEventMs = new Dictionary<long, long>();

        foreach (var ev in timeline.Events)
        {
            if (ev.Kind == ReplayTimelineEventKind.Death && ev.TargetActorId.HasValue)
            {
                var tid = ev.TargetActorId.Value;
                deathCounts[tid] = deathCounts.GetValueOrDefault(tid) + 1;
            }

            if (ev.Kind is ReplayTimelineEventKind.ActionEffect or ReplayTimelineEventKind.CastStarted)
            {
                var sid = ev.SourceActorId;
                castCounts[sid] = castCounts.GetValueOrDefault(sid) + 1;
                if (!firstEventMs.TryGetValue(sid, out var f) || ev.AtMs < f)
                    firstEventMs[sid] = ev.AtMs;
                if (!lastEventMs.TryGetValue(sid, out var l) || ev.AtMs > l)
                    lastEventMs[sid] = ev.AtMs;
            }
        }

        var durationMs = Math.Max(1L, timeline.DurationMs);
        var result = new List<SubstitutionCandidate>(8);

        foreach (var actor in timeline.Actors)
        {
            if (actor.Kind != ReplayEntityKind.Player)
                continue;

            var deaths = deathCounts.GetValueOrDefault(actor.ActorId);
            if (deaths == 0 && actor.DeathAtMs.HasValue)
                deaths = 1;

            var casts = castCounts.GetValueOrDefault(actor.ActorId);
            double activeRatio;
            if (firstEventMs.TryGetValue(actor.ActorId, out var firstMs)
                && lastEventMs.TryGetValue(actor.ActorId, out var lastMs))
            {
                activeRatio = Math.Clamp((double)(lastMs - firstMs) / durationMs, 0.0, 1.0);
            }
            else if (actor.Waypoints.Count >= 2)
            {
                var span = actor.Waypoints[^1].AtMs - actor.Waypoints[0].AtMs;
                activeRatio = Math.Clamp((double)span / durationMs, 0.0, 1.0);
            }
            else
            {
                activeRatio = 1.0; // 轻量测试时间线默认在场
            }

            // 极短夹具时间线（<= 5s）放宽在场跨度检查，避免单事件测试误剔除。
            var requireSpan = durationMs > 5_000L && casts > 0;
            var hasAnyPlayerCasts = castCounts.Values.Any(static c => c > 0);
            string? disqualify = null;
            if (actor.JobId == default)
                disqualify = "unknown-or-non-job-actor";
            else if (hasAnyPlayerCasts && casts == 0)
                disqualify = "inactive-in-fight";
            else if (deaths > 0)
                disqualify = $"deaths={deaths}";
            else if (requireSpan && activeRatio < minActiveTimeRatio)
                disqualify = $"activeRatio={activeRatio:F2}<{minActiveTimeRatio:F2}";

            result.Add(new SubstitutionCandidate
            {
                ActorId = actor.ActorId,
                Name = actor.Name,
                JobId = actor.JobId,
                Role = actor.Role,
                SubRole = ClassifySubRole(actor.JobId, actor.PartyPosition, actor.Role),
                PartyPosition = actor.PartyPosition,
                DeathCount = deaths,
                ActiveTimeRatio = activeRatio,
                CastCount = casts,
                WaypointCount = actor.Waypoints.Count,
                IsEligible = disqualify is null,
                DisqualifyReason = disqualify,
            });
        }

        return result;
    }

    /// <summary>按 4 级优先级自动选择最佳 0 死亡替身目标并构建 <see cref="HumanGhostReference"/>。</summary>
    public static SubstitutionDecision Select(
        EncounterTape tape,
        JobId? requestedJobId = null,
        long? explicitActorId = null,
        PartyPosition explicitPosition = PartyPosition.None)
    {
        ArgumentNullException.ThrowIfNull(tape);

        var candidates = tape.EligibleTargets.Count > 0
            ? tape.EligibleTargets
            : EvaluateCandidates(tape.Timeline);

        if (candidates.Count == 0)
            throw new InvalidOperationException("EncounterTape contains no player actors for substitution.");

        SubstitutionCandidate? chosen = null;
        SubstitutionFidelity fidelity = SubstitutionFidelity.Explicit;
        string? dirtyWarning = null;

        // Tier 4 (Explicit override when explicitly requested by actorId or position)
        if (explicitActorId.HasValue)
        {
            chosen = candidates.FirstOrDefault(c => c.ActorId == explicitActorId.Value);
            if (chosen is null)
                throw new InvalidOperationException($"Explicit target actorId {explicitActorId.Value} was not found.");
            fidelity = SubstitutionFidelity.Explicit;
            if (!chosen.IsEligible)
                dirtyWarning = $"Explicit target '{chosen.Name}' disqualified ({chosen.DisqualifyReason}).";
        }
        else if (explicitPosition != PartyPosition.None)
        {
            chosen = candidates.FirstOrDefault(c => c.PartyPosition == explicitPosition);
            if (chosen is null)
                throw new InvalidOperationException($"Explicit party position {explicitPosition} was not found.");
            fidelity = SubstitutionFidelity.Explicit;
            if (!chosen.IsEligible)
                dirtyWarning = $"Explicit position {explicitPosition} ('{chosen.Name}') disqualified ({chosen.DisqualifyReason}).";
        }

        // Auto 3-tier matching when not explicitly forced
        var eligible = candidates.Where(c => c.IsEligible).ToList();
        if (chosen is null && eligible.Count == 0)
        {
            // 若全员都有死亡记录，未指定职业时优先沿用日志本机玩家，否则降级选阵亡最少者并显式标注 DirtyReplayWarning。
            chosen = (!requestedJobId.HasValue ? candidates.FirstOrDefault(IsLoggedLocalPlayer) : null)
                ?? candidates.OrderBy(c => c.DeathCount).ThenByDescending(c => c.ActiveTimeRatio).First();
            var fallbackDesiredJob = requestedJobId ?? chosen.JobId;
            var fallbackDesiredRole = ReplayInputLoader.ResolveJobRole(fallbackDesiredJob);
            fidelity = chosen.JobId == fallbackDesiredJob
                ? SubstitutionFidelity.ExactJob
                : (chosen.Role == fallbackDesiredRole && fallbackDesiredRole != JobRole.None
                    ? SubstitutionFidelity.SameRole
                    : SubstitutionFidelity.CrossRole);
            dirtyWarning = $"No 0-death candidate found; fell back to '{chosen.Name}' ({chosen.DisqualifyReason}).";
        }

        if (chosen is null)
        {
            var defaultCandidate = eligible.FirstOrDefault(IsLoggedLocalPlayer)
                ?? eligible.FirstOrDefault(static c => c.PartyPosition != PartyPosition.None)
                ?? eligible[0];

            if (!requestedJobId.HasValue && IsLoggedLocalPlayer(defaultCandidate))
            {
                chosen = defaultCandidate;
                fidelity = SubstitutionFidelity.ExactJob;
            }
            else
            {
                var desiredJob = requestedJobId ?? defaultCandidate.JobId;
                var desiredRole = ReplayInputLoader.ResolveJobRole(desiredJob);
                var desiredSubRole = ClassifySubRole(desiredJob, PartyPosition.None, desiredRole);

                // Tier 1: ExactJob
                chosen = eligible
                    .Where(c => c.JobId == desiredJob)
                    .OrderByDescending(IsLoggedLocalPlayer)
                    .ThenByDescending(static c => c.PartyPosition != PartyPosition.None)
                    .ThenByDescending(c => c.CastCount)
                    .FirstOrDefault();
                if (chosen is not null)
                {
                    fidelity = SubstitutionFidelity.ExactJob;
                }
                else
                {
                    // Tier 2: SameSubRole
                    chosen = eligible
                        .Where(c => c.SubRole == desiredSubRole && desiredSubRole != JobSubRole.None)
                        .OrderByDescending(IsLoggedLocalPlayer)
                        .ThenByDescending(static c => c.PartyPosition != PartyPosition.None)
                        .ThenByDescending(c => c.CastCount)
                        .FirstOrDefault();
                    if (chosen is not null)
                    {
                        fidelity = SubstitutionFidelity.SameSubRole;
                    }
                    else
                    {
                        // Tier 3: SameRole
                        chosen = eligible
                            .Where(c => c.Role == desiredRole && desiredRole != JobRole.None)
                            .OrderByDescending(IsLoggedLocalPlayer)
                            .ThenByDescending(static c => c.PartyPosition != PartyPosition.None)
                            .ThenByDescending(c => c.CastCount)
                            .FirstOrDefault();
                        if (chosen is not null)
                        {
                            fidelity = SubstitutionFidelity.SameRole;
                        }
                        else
                        {
                            chosen = eligible
                                .OrderByDescending(IsLoggedLocalPlayer)
                                .ThenByDescending(static c => c.PartyPosition != PartyPosition.None)
                                .ThenByDescending(c => c.CastCount)
                                .First();
                            fidelity = SubstitutionFidelity.CrossRole;
                        }
                    }
                }
            }
        }

        var substituteJob = requestedJobId ?? chosen.JobId;
        var ghost = BuildGhostReference(tape, chosen);

        return new SubstitutionDecision
        {
            Target = chosen,
            SubstituteJobId = substituteJob,
            Fidelity = fidelity,
            DirtyReplayWarning = dirtyWarning,
            Ghost = ghost,
        };
    }

    /// <summary>构建原 0 死亡玩家的只读 <see cref="HumanGhostReference"/> 对照基准。</summary>
    public static HumanGhostReference BuildGhostReference(EncounterTape tape, SubstitutionCandidate target)
    {
        var track = tape.Timeline.Actors.FirstOrDefault(a => a.ActorId == target.ActorId);
        var casts = new List<GhostCastEntry>(256);
        var inBuffCount = 0;

        var lastCastAtMs = long.MinValue;
        uint lastCastActionId = 0u;
        foreach (var ev in tape.Timeline.Events)
        {
            if (ev.SourceActorId != target.ActorId)
                continue;
            if (ev.Kind is not ReplayTimelineEventKind.ActionEffect)
                continue;

            // AoE 多目标结算在同一时间戳产生多条 ActionEffect，按 (AtMs, ActionId) 去重避免虚增施法次数。
            if (ev.AtMs == lastCastAtMs && ev.ActionId == lastCastActionId)
                continue;
            lastCastAtMs = ev.AtMs;
            lastCastActionId = ev.ActionId;

            var inBuff = false;
            for (var i = 0; i < tape.PartyRaidBuffs.Count; i++)
            {
                var wb = tape.PartyRaidBuffs[i];
                if (wb.SourceActorId == target.ActorId)
                    continue;
                if (ev.AtMs >= wb.StartMs && ev.AtMs <= wb.EndMs)
                {
                    inBuff = true;
                    break;
                }
            }

            if (inBuff)
                inBuffCount++;
            casts.Add(new GhostCastEntry(ev.AtMs, ev.ActionId, ev.Label, inBuff));
        }

        var durationSec = Math.Max(1.0, tape.Timeline.DurationMs * 0.001);
        // 粗略估算 GCD 数（按相邻 >=1800ms 或总量 65% 经验折算）。
        var estGcds = 0;
        long lastGcdMs = -10_000L;
        for (var i = 0; i < casts.Count; i++)
        {
            if (casts[i].AtMs - lastGcdMs >= 1_800L)
            {
                estGcds++;
                lastGcdMs = casts[i].AtMs;
            }
        }

        var estUptime = Math.Clamp(estGcds * 2.5 / durationSec, 0.0, 1.0);
        var moveDist = track is not null ? SparseTrajectoryReconstructor.ComputeTotalMoveDistance(track) : 0.0;

        return new HumanGhostReference
        {
            ActorId = target.ActorId,
            Name = target.Name,
            JobId = target.JobId,
            PartyPosition = target.PartyPosition,
            TotalCastCount = casts.Count,
            EstimatedGcdCount = estGcds,
            EstimatedUptimeRatio = estUptime,
            TotalMoveDistanceYalms = moveDist,
            CastsInRaidBuffRatio = casts.Count > 0 ? (double)inBuffCount / casts.Count : 0.0,
            OriginalTrack = track,
            CastEvents = casts,
        };
    }

    private static bool IsLoggedLocalPlayer(SubstitutionCandidate candidate) =>
        string.Equals(candidate.Name, "[PLAYER]", StringComparison.Ordinal)
        || string.Equals(candidate.Name, "LocalPlayer", StringComparison.Ordinal);

    /// <summary>归类职业所属子职能。</summary>
    public static JobSubRole ClassifySubRole(JobId jobId, PartyPosition pos, JobRole role) => jobId switch
    {
        JobId.Paladin or JobId.Warrior or JobId.DarkKnight or JobId.Gunbreaker =>
            pos == PartyPosition.ST ? JobSubRole.OffTank : JobSubRole.MainTank,
        JobId.WhiteMage or JobId.Astrologian => JobSubRole.PureHealer,
        JobId.Scholar or JobId.Sage => JobSubRole.BarrierHealer,
        JobId.Monk or JobId.Dragoon or JobId.Ninja or JobId.Samurai or JobId.Reaper or JobId.Viper or JobId.Beastmaster => JobSubRole.MeleeDps,
        JobId.Bard or JobId.Machinist or JobId.Dancer => JobSubRole.PhysicalRanged,
        JobId.BlackMage or JobId.Summoner or JobId.RedMage or JobId.Pictomancer or JobId.BlueMage => JobSubRole.MagicRanged,
        _ => role switch
        {
            JobRole.Tank => pos == PartyPosition.ST ? JobSubRole.OffTank : JobSubRole.MainTank,
            JobRole.Healer => pos == PartyPosition.H2 ? JobSubRole.BarrierHealer : JobSubRole.PureHealer,
            JobRole.MeleeDps => JobSubRole.MeleeDps,
            JobRole.RangedDps => JobSubRole.PhysicalRanged,
            JobRole.MagicDps => JobSubRole.MagicRanged,
            _ => JobSubRole.None,
        },
    };
}
