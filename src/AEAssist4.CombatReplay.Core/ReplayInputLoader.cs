using System.Globalization;
using System.Text;
using System.Text.Json;
using AEAssist4.CombatRoutine.Contracts;

namespace AEAssist4.CombatReplay;

/// <summary>
/// 回放输入解析层：
/// 1. 100% 兼容加载标准 <see cref="FflogsCachedFightBundle"/> JSON 及可选 <c>.replay-augment.json</c> 增补文件；
/// 2. 直接导入标准 <c>combat-log-v1</c> <c>.jsonl</c> 战斗日志并转为统一 <see cref="ReplayFightTimeline"/>，
///    实现 FFLogs 与本地真机日志双输入通路闭环。
/// </summary>
public static class ReplayInputLoader
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
    };

    /// <summary>从磁盘读取 FFLogs 缓存 JSON 与可选增补 JSON 并构建统一时间线。</summary>
    public static ReplayFightTimeline LoadFromFflogsFiles(string fflogsPath, string? augmentPath = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(fflogsPath);
        var fflogsJson = File.ReadAllText(fflogsPath, Encoding.UTF8);
        string? augmentJson = null;
        if (!string.IsNullOrWhiteSpace(augmentPath) && File.Exists(augmentPath))
            augmentJson = File.ReadAllText(augmentPath, Encoding.UTF8);
        return LoadFromFflogsJson(fflogsJson, augmentJson);
    }

    /// <summary>从内存 FFLogs 缓存 JSON 字符串与可选增补 JSON 构建统一时间线。</summary>
    public static ReplayFightTimeline LoadFromFflogsJson(string fflogsJson, string? augmentJson = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(fflogsJson);
        var bundle = JsonSerializer.Deserialize<FflogsCachedFightBundle>(fflogsJson, JsonOptions)
            ?? throw new FormatException("Failed to deserialize FflogsCachedFightBundle JSON.");

        ReplayAugmentDocument? augment = null;
        if (!string.IsNullOrWhiteSpace(augmentJson))
        {
            augment = JsonSerializer.Deserialize<ReplayAugmentDocument>(augmentJson, JsonOptions)
                ?? throw new FormatException("Failed to deserialize ReplayAugmentDocument JSON.");
        }

        return BuildFromFflogs(bundle, augment);
    }

    /// <summary>从反序列化后的 <see cref="FflogsCachedFightBundle"/> 与可选增补文档构建统一时间线。</summary>
    public static ReplayFightTimeline BuildFromFflogs(FflogsCachedFightBundle bundle, ReplayAugmentDocument? augment = null)
    {
        ArgumentNullException.ThrowIfNull(bundle);

        var startTime = bundle.StartTime;
        var coordScale = ResolveCoordinateScale(bundle, augment);
        var defaultBossHitbox = augment?.BossHitboxRadiusYalms is > 0f and var hb ? hb : 4.0f;

        // 识别本场事件中真正活跃出现的 ActorId：真实 FFLogs 报告的 masterData.actors 会包含
        // 整份报告所有 Pull 的历史玩家（如 UWU 多拉本达 4,900+ 演员）及 Unknown/LimitBreak 虚拟演员。
        var activeInEvents = new HashSet<long>();
        for (var i = 0; i < bundle.Events.Count; i++)
        {
            var ev = bundle.Events[i];
            if (ev.SourceId.HasValue) activeInEvents.Add(ev.SourceId.Value);
            if (ev.TargetId.HasValue) activeInEvents.Add(ev.TargetId.Value);
        }

        var hasActiveValidPlayers = false;
        if (activeInEvents.Count > 0)
        {
            for (var i = 0; i < bundle.Actors.Count; i++)
            {
                var a = bundle.Actors[i];
                if (string.Equals(a.Type, "Player", StringComparison.OrdinalIgnoreCase)
                    && activeInEvents.Contains(a.Id)
                    && ParseJobId(a.SubType) != default)
                {
                    hasActiveValidPlayers = true;
                    break;
                }
            }
        }

        var actorBuilders = new Dictionary<long, ActorTrackBuilder>();
        var playerActors = new List<FflogsEncounterActor>();

        for (var i = 0; i < bundle.Actors.Count; i++)
        {
            var a = bundle.Actors[i];
            if (!string.Equals(a.Type, "Player", StringComparison.OrdinalIgnoreCase))
                continue;
            if (hasActiveValidPlayers && (!activeInEvents.Contains(a.Id) || ParseJobId(a.SubType) == default))
                continue;
            playerActors.Add(a);
        }

        var assignedPositions = AssignPartyPositions(playerActors, augment?.PartyAssignments);

        HashSet<long>? augmentEntityIds = null;
        if (augment is { InitialEntities.Count: > 0 })
        {
            augmentEntityIds = new HashSet<long>(augment.InitialEntities.Count);
            for (var i = 0; i < augment.InitialEntities.Count; i++)
                augmentEntityIds.Add(augment.InitialEntities[i].ActorId);
        }

        var friendlyExcludedActorIds = new HashSet<long>();
        for (var i = 0; i < bundle.Actors.Count; i++)
        {
            var a = bundle.Actors[i];
            var isPlayer = string.Equals(a.Type, "Player", StringComparison.OrdinalIgnoreCase);
            var isPet = string.Equals(a.Type, "Pet", StringComparison.OrdinalIgnoreCase);
            var isLimitBreak = string.Equals(a.SubType, "LimitBreak", StringComparison.OrdinalIgnoreCase);
            if (isPet || isLimitBreak)
                friendlyExcludedActorIds.Add(a.Id);
            if (isPet)
                continue;
            if (isPlayer && hasActiveValidPlayers && (!activeInEvents.Contains(a.Id) || ParseJobId(a.SubType) == default))
                continue;
            if (!isPlayer && activeInEvents.Count > 0 && !activeInEvents.Contains(a.Id)
                && (augmentEntityIds is null || !augmentEntityIds.Contains(a.Id)))
                continue;

            var entityKind = isPlayer
                ? ReplayEntityKind.Player
                : (string.Equals(a.Type, "Boss", StringComparison.OrdinalIgnoreCase)
                    || string.Equals(a.SubType, "Boss", StringComparison.OrdinalIgnoreCase)
                    ? ReplayEntityKind.Boss
                    : ReplayEntityKind.Helper);

            var jobId = isPlayer ? ParseJobId(a.SubType) : default;
            var role = isPlayer ? ResolveJobRole(jobId) : JobRole.None;
            var partyPos = isPlayer && assignedPositions.TryGetValue(a.Id, out var pp) ? pp : PartyPosition.None;

            actorBuilders[a.Id] = new ActorTrackBuilder
            {
                ActorId = a.Id,
                ObjectId = AllocateObjectId(a.Id, entityKind),
                DataId = isPlayer ? 0u : (uint)Math.Max(0L, a.GameId),
                Name = string.IsNullOrWhiteSpace(a.Name) ? $"Actor_{a.Id}" : a.Name!,
                Kind = entityKind,
                JobId = jobId,
                Role = role,
                PartyPosition = partyPos,
                HitboxRadiusYalms = entityKind == ReplayEntityKind.Boss ? defaultBossHitbox : 0.5f,
                MaxHp = entityKind == ReplayEntityKind.Player ? 100_000u : 10_000_000u,
                InitialTargetable = entityKind is ReplayEntityKind.Player or ReplayEntityKind.Boss,
                SpawnAtMs = 0L,
            };
        }

        // 合并增补初始实体（如 P1 拘束器 EventObj 或固定坐标 Boss/Helper）。
        if (augment is not null)
        {
            for (var i = 0; i < augment.InitialEntities.Count; i++)
            {
                var spec = augment.InitialEntities[i];
                var kind = ParseEntityKind(spec.Kind);
                if (!actorBuilders.TryGetValue(spec.ActorId, out var builder))
                {
                    builder = new ActorTrackBuilder
                    {
                        ActorId = spec.ActorId,
                        ObjectId = AllocateObjectId(spec.ActorId, kind),
                        DataId = spec.DataId,
                        Name = string.IsNullOrWhiteSpace(spec.Name) ? $"Entity_{spec.ActorId}" : spec.Name!,
                        Kind = kind,
                        HitboxRadiusYalms = spec.HitboxRadius > 0f ? spec.HitboxRadius : (kind == ReplayEntityKind.Boss ? defaultBossHitbox : 1.5f),
                        MaxHp = kind == ReplayEntityKind.EventObj ? 0u : (kind == ReplayEntityKind.Boss ? 10_000_000u : 100_000u),
                        InitialTargetable = spec.IsTargetable,
                        HasExplicitAugmentTargetability = true,
                        SpawnAtMs = Math.Max(0L, spec.SpawnAtMs),
                        PresentAtStart = Math.Max(0L, spec.SpawnAtMs) <= 0,
                        DespawnAtMs = spec.DespawnAtMs,
                    };
                    actorBuilders[spec.ActorId] = builder;
                }
                else
                {
                    if (spec.DataId != 0u)
                        builder.DataId = spec.DataId;
                    builder.SpawnAtMs = Math.Max(0L, spec.SpawnAtMs);
                    if (builder.SpawnAtMs <= 0)
                        builder.PresentAtStart = true;
                    if (spec.DespawnAtMs.HasValue)
                        builder.DespawnAtMs = spec.DespawnAtMs;
                    builder.InitialTargetable = spec.IsTargetable;
                    builder.HasExplicitAugmentTargetability = true;
                    if (spec.HitboxRadius > 0f)
                        builder.HitboxRadiusYalms = spec.HitboxRadius;
                }

                builder.AddWaypoint(new ReplayActorWaypoint(
                    Math.Max(0L, spec.SpawnAtMs),
                    spec.X,
                    spec.Z,
                    spec.Facing,
                    spec.IsTargetable));
            }
        }

        var timelineEvents = new List<ReplayTimelineEvent>(bundle.Events.Count + (augment?.Events.Count ?? 0));
        var seq = 0;
        long maxEventMs = Math.Max(0L, bundle.DurationMs);
        byte initialWeatherId = 1;
        var hasInitialWeather = false;

        // 提取 FFLogs 事件流与所有 Actor 坐标采样点。
        var sortedFflogs = bundle.Events
            .Where(e => e.Timestamp >= startTime && (bundle.EndTime <= startTime || e.Timestamp <= bundle.EndTime))
            .OrderBy(e => e.Timestamp)
            .ToArray();

        var facingScale = DetectFacingScale(sortedFflogs);

        for (var i = 0; i < sortedFflogs.Length; i++)
        {
            var e = sortedFflogs[i];
            var atMs = Math.Max(0L, e.Timestamp - startTime);
            if (atMs > maxEventMs)
                maxEventMs = atMs;

            // 更新来源/目标血量与位置轨迹点。
            var scaledX = e.ResolvedX.HasValue ? e.ResolvedX.Value * coordScale : (float?)null;
            var scaledZ = e.ResolvedPlaneZ.HasValue ? e.ResolvedPlaneZ.Value * coordScale : (float?)null;
            var facingRad = NormalizeFacing(e.ResolvedFacing, facingScale);

            if (e.SourceId is { } srcId && actorBuilders.TryGetValue(srcId, out var srcBuilder))
            {
                if (e.ResolvedSourceMaxHp is > 0 and var srcMaxHp)
                    srcBuilder.MaxHp = (uint)Math.Min(uint.MaxValue, srcMaxHp);
                if (scaledX.HasValue && scaledZ.HasValue)
                {
                    srcBuilder.AddWaypoint(new ReplayActorWaypoint(
                        atMs,
                        scaledX.Value,
                        scaledZ.Value,
                        facingRad ?? srcBuilder.LastFacing,
                        srcBuilder.LastTargetable,
                        e.ResolvedSourceHp));
                }
            }

            if (e.TargetId is { } tgtId && actorBuilders.TryGetValue(tgtId, out var tgtBuilder))
            {
                if (e.ResolvedTargetMaxHp is > 0 and var tgtMaxHp)
                    tgtBuilder.MaxHp = (uint)Math.Min(uint.MaxValue, tgtMaxHp);
                if (e.TargetResources?.X is { } tx && e.TargetResources?.Y is { } ty)
                {
                    tgtBuilder.AddWaypoint(new ReplayActorWaypoint(
                        atMs,
                        tx * coordScale,
                        ty * coordScale,
                        NormalizeFacing(e.TargetResources.Facing, facingScale) ?? tgtBuilder.LastFacing,
                        tgtBuilder.LastTargetable,
                        e.ResolvedTargetHp));
                }
            }

            var typeLower = e.Type.Trim().ToLowerInvariant();
            if (typeLower is "weather" or "weatherchange" || e.WeatherId is > 0)
            {
                var weather = e.WeatherId ?? (byte)Math.Clamp(e.ResolvedAbilityId, 1u, 255u);
                if (atMs == 0L && !hasInitialWeather)
                {
                    initialWeatherId = weather;
                    hasInitialWeather = true;
                }

                timelineEvents.Add(WithHp(new ReplayTimelineEvent
                {
                    Sequence = ++seq,
                    AtMs = atMs,
                    Kind = ReplayTimelineEventKind.WeatherChanged,
                    SourceActorId = e.SourceId ?? 0L,
                    AuxValue = weather,
                }, e));
                continue;
            }

            var srcDataId = e.SourceId is { } sId && actorBuilders.TryGetValue(sId, out var sb) ? sb.DataId : 0u;
            if (typeLower is "begincast" or "cast" or "damage")
            {
                if (e.SourceId is { } caSrcId && actorBuilders.TryGetValue(caSrcId, out var caSrc))
                    caSrc.RecordCombatAction(atMs);
                if (e.TargetId is { } caTgtId && actorBuilders.TryGetValue(caTgtId, out var caTgt))
                    caTgt.RecordCombatAction(atMs);
            }
            switch (typeLower)
            {
                case "begincast":
                    if (e.ResolvedAbilityId != 0u && !(e.SourceId is { } bcSrc && friendlyExcludedActorIds.Contains(bcSrc)))
                    {
                        timelineEvents.Add(WithHp(new ReplayTimelineEvent
                        {
                            Sequence = ++seq,
                            AtMs = atMs,
                            Kind = ReplayTimelineEventKind.CastStarted,
                            SourceActorId = e.SourceId ?? 0L,
                            TargetActorId = e.TargetId,
                            SourceDataId = srcDataId,
                            ActionId = e.ResolvedAbilityId,
                            X = scaledX,
                            Z = scaledZ,
                            FacingRad = facingRad,
                            CastDurationMs = e.Duration is > 0 ? e.Duration : 3_000L,
                            Label = e.ResolvedAbilityName,
                        }, e));
                    }
                    break;

                case "cast":
                    if (e.ResolvedAbilityId != 0u && !(e.SourceId is { } cSrc && friendlyExcludedActorIds.Contains(cSrc)))
                    {
                        timelineEvents.Add(WithHp(new ReplayTimelineEvent
                        {
                            Sequence = ++seq,
                            AtMs = atMs,
                            Kind = ReplayTimelineEventKind.ActionEffect,
                            SourceActorId = e.SourceId ?? 0L,
                            TargetActorId = e.TargetId,
                            SourceDataId = srcDataId,
                            ActionId = e.ResolvedAbilityId,
                            AuxValue = e.ResolvedExtraAbilityId,
                            X = scaledX,
                            Z = scaledZ,
                            FacingRad = facingRad,
                            Label = e.ResolvedAbilityName,
                        }, e));
                    }
                    break;

                case "applybuff":
                case "applydebuff":
                case "applybuffstack":
                case "applydebuffstack":
                    if (e.ResolvedAbilityId != 0u)
                    {
                        timelineEvents.Add(WithHp(new ReplayTimelineEvent
                        {
                            Sequence = ++seq,
                            AtMs = atMs,
                            Kind = ReplayTimelineEventKind.StatusApplied,
                            SourceActorId = e.SourceId ?? 0L,
                            TargetActorId = e.TargetId ?? e.SourceId,
                            SourceDataId = srcDataId,
                            ActionId = e.ResolvedAbilityId,
                            AuxValue = 1u,
                            DurationMs = e.Duration is > 0 ? e.Duration : 15_000L,
                            Label = e.ResolvedAbilityName,
                        }, e));
                    }
                    break;

                case "removebuff":
                case "removedebuff":
                    if (e.ResolvedAbilityId != 0u)
                    {
                        timelineEvents.Add(WithHp(new ReplayTimelineEvent
                        {
                            Sequence = ++seq,
                            AtMs = atMs,
                            Kind = ReplayTimelineEventKind.StatusRemoved,
                            SourceActorId = e.SourceId ?? 0L,
                            TargetActorId = e.TargetId ?? e.SourceId,
                            SourceDataId = srcDataId,
                            ActionId = e.ResolvedAbilityId,
                            Label = e.ResolvedAbilityName,
                        }, e));
                    }
                    break;

                case "damage":
                    if (e.ResolvedAbilityId != 0u)
                    {
                        timelineEvents.Add(WithHp(new ReplayTimelineEvent
                        {
                            Sequence = ++seq,
                            AtMs = atMs,
                            Kind = ReplayTimelineEventKind.Damage,
                            SourceActorId = e.SourceId ?? 0L,
                            TargetActorId = e.TargetId,
                            SourceDataId = srcDataId,
                            ActionId = e.ResolvedAbilityId,
                            Amount = e.Amount ?? 0L,
                            X = scaledX,
                            Z = scaledZ,
                            Label = e.ResolvedAbilityName,
                        }, e));
                    }
                    break;

                case "death":
                    if (e.TargetId is { } deadId && actorBuilders.TryGetValue(deadId, out var deadActor))
                        deadActor.DeathAtMs ??= atMs;

                    timelineEvents.Add(WithHp(new ReplayTimelineEvent
                    {
                        Sequence = ++seq,
                        AtMs = atMs,
                        Kind = ReplayTimelineEventKind.Death,
                        SourceActorId = e.SourceId ?? 0L,
                        TargetActorId = e.TargetId ?? e.SourceId,
                        SourceDataId = srcDataId,
                        ActionId = e.ResolvedAbilityId,
                    }, e));
                    break;

                case "targetabilityupdate":
                    if (e.TargetId is { } targId && actorBuilders.TryGetValue(targId, out var targActor))
                    {
                        var isTargetable = (e.Targetable ?? 1L) != 0L;
                        targActor.RecordTargetabilityUpdate(atMs, isTargetable);
                        targActor.LastTargetable = isTargetable;
                        if (targActor.Waypoints.Count > 0)
                        {
                            var lastWp = targActor.Waypoints[^1];
                            targActor.AddWaypoint(lastWp with { AtMs = atMs, IsTargetable = isTargetable });
                        }
                    }

                    timelineEvents.Add(WithHp(new ReplayTimelineEvent
                    {
                        Sequence = ++seq,
                        AtMs = atMs,
                        Kind = ReplayTimelineEventKind.TargetabilityChanged,
                        SourceActorId = e.SourceId ?? 0L,
                        TargetActorId = e.TargetId,
                        AuxValue = (uint)(e.Targetable ?? 1L),
                    }, e));
                    break;

                case "tether":
                    timelineEvents.Add(WithHp(new ReplayTimelineEvent
                    {
                        Sequence = ++seq,
                        AtMs = atMs,
                        Kind = ReplayTimelineEventKind.Tether,
                        SourceActorId = e.SourceId ?? 0L,
                        TargetActorId = e.TargetId,
                        SourceDataId = srcDataId,
                        ActionId = e.ResolvedAbilityId,
                        AuxValue = e.ResolvedExtraAbilityId,
                        X = scaledX,
                        Z = scaledZ,
                        FacingRad = facingRad,
                        Label = e.ResolvedAbilityName,
                    }, e));
                    break;
            }
        }

        // 合并增补客户端私有事件（MapEffect / Headmarker / Tether / NpcYell / EventObjSpawn 等）。
        if (augment is not null)
        {
            for (var i = 0; i < augment.Events.Count; i++)
            {
                var ae = augment.Events[i];
                var atMs = Math.Max(0L, ae.AtMs);
                if (atMs > maxEventMs)
                    maxEventMs = atMs;

                var kindLower = ae.Kind.Trim().ToLowerInvariant();
                if (kindLower == "actormove")
                {
                    if (actorBuilders.TryGetValue(ae.SourceActorId, out var moved) && ae.X.HasValue && ae.Z.HasValue)
                    {
                        moved.AddWaypoint(new ReplayActorWaypoint(
                            atMs,
                            ae.X.Value,
                            ae.Z.Value,
                            ae.Facing ?? moved.LastFacing,
                            moved.LastTargetable));
                    }
                    continue;
                }

                if (kindLower == "eventobjspawn")
                {
                    if (!actorBuilders.TryGetValue(ae.SourceActorId, out var eo))
                    {
                        eo = new ActorTrackBuilder
                        {
                            ActorId = ae.SourceActorId,
                            ObjectId = AllocateObjectId(ae.SourceActorId, ReplayEntityKind.EventObj),
                            DataId = ae.SourceDataId != 0u ? ae.SourceDataId : ae.ActionOrIconId,
                            Name = string.IsNullOrWhiteSpace(ae.Label) ? $"EventObj_{ae.SourceActorId}" : ae.Label!,
                            Kind = ReplayEntityKind.EventObj,
                            HitboxRadiusYalms = 1.5f,
                            MaxHp = 0u,
                            InitialTargetable = false,
                            SpawnAtMs = atMs,
                        };
                        actorBuilders[ae.SourceActorId] = eo;
                    }
                    else
                    {
                        eo.SpawnAtMs = Math.Min(eo.SpawnAtMs, atMs);
                    }

                    if (ae.X.HasValue && ae.Z.HasValue)
                        eo.AddWaypoint(new ReplayActorWaypoint(atMs, ae.X.Value, ae.Z.Value, ae.Facing ?? 0f, IsTargetable: false));
                }
                else if (kindLower == "eventobjdespawn")
                {
                    if (actorBuilders.TryGetValue(ae.SourceActorId, out var eo))
                        eo.DespawnAtMs = atMs;
                }
                else if (ae.X.HasValue && ae.Z.HasValue && actorBuilders.TryGetValue(ae.SourceActorId, out var srcMoved))
                {
                    srcMoved.AddWaypoint(new ReplayActorWaypoint(
                        atMs,
                        ae.X.Value,
                        ae.Z.Value,
                        ae.Facing ?? srcMoved.LastFacing,
                        srcMoved.LastTargetable));
                }

                var parsedKind = ParseTimelineEventKind(ae.Kind);
                var dataId = ae.SourceDataId != 0u
                    ? ae.SourceDataId
                    : (actorBuilders.TryGetValue(ae.SourceActorId, out var b) ? b.DataId : 0u);

                timelineEvents.Add(new ReplayTimelineEvent
                {
                    Sequence = ++seq,
                    AtMs = atMs,
                    Kind = parsedKind,
                    SourceActorId = ae.SourceActorId,
                    TargetActorId = ae.TargetActorId,
                    SourceDataId = dataId,
                    ActionId = ae.ActionOrIconId,
                    AuxValue = ae.AuxValue,
                    X = ae.X,
                    Z = ae.Z,
                    FacingRad = ae.Facing,
                    CastDurationMs = ae.CastDurationMs,
                    DurationMs = ae.DurationMs,
                    MapEffectIndex = ae.MapEffectIndex,
                    MapEffectState = ae.MapEffectState,
                    IsUnavoidable = ae.IsUnavoidable,
                    Label = ae.Label,
                });
            }
        }

        timelineEvents.Sort(static (a, b) =>
        {
            var cmp = a.AtMs.CompareTo(b.AtMs);
            return cmp != 0 ? cmp : a.Sequence.CompareTo(b.Sequence);
        });

        var hitRules = new Dictionary<uint, ReplayActionHitRule>();
        if (augment is not null)
        {
            for (var i = 0; i < augment.HitRules.Count; i++)
                hitRules[augment.HitRules[i].ActionId] = augment.HitRules[i];
        }

        var territoryId = augment?.TerritoryId ?? bundle.TerritoryId ?? ResolveTerritoryFromEncounterId(bundle.EncounterId);
        var fightKey = string.IsNullOrWhiteSpace(bundle.ReportCode)
            ? $"fight_{bundle.FightId}"
            : $"{bundle.ReportCode}_{bundle.FightId}";

        var actorTracks = actorBuilders.Values
            .OrderBy(b => b.Kind)
            .ThenBy(b => (int)b.PartyPosition)
            .ThenBy(b => b.ActorId)
            .Select(b =>
            {
                b.ApplyDeferredTargetability();
                return b.Build();
            })
            .ToArray();

        return new ReplayFightTimeline
        {
            SourceKind = ReplayInputSourceKind.FflogsBundle,
            FightKey = fightKey,
            ReportCode = bundle.ReportCode,
            FightId = bundle.FightId,
            EncounterId = bundle.EncounterId,
            TerritoryId = territoryId,
            ModuleKeyHint = augment?.ModuleKey,
            DutyName = bundle.EncounterName,
            DurationMs = Math.Max(maxEventMs, bundle.DurationMs),
            InitialWeatherId = initialWeatherId,
            Actors = actorTracks,
            Events = timelineEvents,
            HitRules = hitRules,
        };
    }

    /// <summary>从磁盘读取标准 <c>combat-log-v1</c> <c>.jsonl</c> 文件并转为统一时间线。</summary>
    public static ReplayFightTimeline LoadFromCombatLogFile(string jsonlPath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(jsonlPath);
        var text = File.ReadAllText(jsonlPath, Encoding.UTF8);
        return LoadFromCombatLogJsonl(text, Path.GetFileNameWithoutExtension(jsonlPath));
    }

    /// <summary>从标准 <c>combat-log-v1</c> <c>.jsonl</c> 文本流解析并构建统一时间线。</summary>
    public static ReplayFightTimeline LoadFromCombatLogJsonl(string jsonlContent, string? fallbackFightKey = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(jsonlContent);

        var actorBuilders = new Dictionary<long, ActorTrackBuilder>();
        var events = new List<ReplayTimelineEvent>(256);
        var hitRules = new Dictionary<uint, ReplayActionHitRule>();

        var fightKey = fallbackFightKey ?? "combat_log_replay";
        var reportCode = string.Empty;
        var fightId = 1;
        var encounterId = 0;
        uint territoryId = 0u;
        string? moduleKeyHint = null;
        string? dutyName = null;
        long durationMs = 0L;
        byte initialWeatherId = 1;
        var seq = 0;

        using var reader = new StringReader(jsonlContent);
        string? line;
        while ((line = reader.ReadLine()) is not null)
        {
            var trimmed = line.Trim();
            if (trimmed.Length == 0)
                continue;

            using var doc = JsonDocument.Parse(trimmed);
            var root = doc.RootElement;
            if (!root.TryGetProperty("ev", out var evProp))
                continue;

            var evName = evProp.GetString() ?? string.Empty;
            var atMs = Math.Max(0L, GetInt64(root, "t", 0L));
            if (atMs > durationMs)
                durationMs = atMs;

            var hasD = root.TryGetProperty("d", out var d) && d.ValueKind == JsonValueKind.Object;

            switch (evName)
            {
                case "combat.start":
                    if (hasD)
                    {
                        territoryId = GetUInt32(d, "territoryId", territoryId);
                        fightKey = GetString(d, "fightId") ?? fightKey;
                        reportCode = GetString(d, "reportCode") ?? reportCode;
                        encounterId = (int)GetInt64(d, "encounterId", encounterId);
                        moduleKeyHint = GetString(d, "moduleKey") ?? moduleKeyHint;
                        dutyName = GetString(d, "dutyName") ?? dutyName;
                        var declaredDur = GetInt64(d, "durationMs", 0L);
                        if (declaredDur > durationMs)
                            durationMs = declaredDur;
                        var weatherVal = GetUInt32(d, "weatherId", 0u);
                        if (weatherVal > 0u)
                            initialWeatherId = (byte)Math.Min(255u, weatherVal);
                    }
                    break;

                case "combat.end":
                    if (hasD)
                    {
                        var endDur = GetInt64(d, "durationMs", 0L);
                        if (endDur > durationMs)
                            durationMs = endDur;
                    }
                    break;

                case "enc.target_seen":
                    if (hasD)
                    {
                        var actorId = GetInt64(d, "actorId", 0L);
                        var dataId = GetUInt32(d, "dataId", 0u);
                        if (actorId == 0L)
                            actorId = dataId != 0u ? (long)dataId : -(actorBuilders.Count + 1);

                        var entityKindStr = GetString(d, "entityKind");
                        var kind = !string.IsNullOrWhiteSpace(entityKindStr)
                            ? ParseEntityKind(entityKindStr)
                            : ReplayEntityKind.Boss;

                        var partyPos = ParsePartyPosition(GetString(d, "partyPos"));
                        var jobId = ParseJobId(GetString(d, "jobId"));
                        var role = kind == ReplayEntityKind.Player ? ResolveJobRole(jobId) : JobRole.None;
                        var spawnAt = GetInt64(d, "spawnAtMs", atMs);
                        var despawnAt = GetNullableInt64(d, "despawnAtMs");
                        var hitbox = GetFloat(d, "hitboxRadius", kind == ReplayEntityKind.Boss ? 4.0f : (kind == ReplayEntityKind.EventObj ? 1.5f : 0.5f));
                        var maxHp = GetUInt32(d, "maxHp", kind == ReplayEntityKind.Player ? 100_000u : 10_000_000u);
                        var isTargetable = GetBool(d, "isTargetable", kind is ReplayEntityKind.Player or ReplayEntityKind.Boss);

                        if (!actorBuilders.TryGetValue(actorId, out var builder))
                        {
                            builder = new ActorTrackBuilder
                            {
                                ActorId = actorId,
                                ObjectId = GetUInt64(d, "objectId", AllocateObjectId(actorId, kind)),
                                DataId = dataId,
                                Name = GetString(d, "name") ?? $"Entity_{actorId}",
                                Kind = kind,
                                JobId = jobId,
                                Role = role,
                                PartyPosition = partyPos,
                                HitboxRadiusYalms = hitbox,
                                MaxHp = maxHp,
                                InitialTargetable = isTargetable,
                                SpawnAtMs = Math.Max(0L, spawnAt),
                                PresentAtStart = Math.Max(0L, spawnAt) <= 0,
                                DespawnAtMs = despawnAt,
                            };
                            actorBuilders[actorId] = builder;
                        }
                        else if (spawnAt <= 0)
                        {
                            builder.PresentAtStart = true;
                        }

                        var x = GetNullableFloat(d, "x");
                        var z = GetNullableFloat(d, "z");
                        if (x.HasValue && z.HasValue)
                        {
                            builder.AddWaypoint(new ReplayActorWaypoint(
                                Math.Max(0L, spawnAt),
                                x.Value,
                                z.Value,
                                GetFloat(d, "facing", 0f),
                                isTargetable));
                        }
                    }
                    break;

                case "enc.weather":
                    if (hasD)
                    {
                        var nextWeather = GetUInt32(d, "next", 1u);
                        events.Add(new ReplayTimelineEvent
                        {
                            Sequence = ++seq,
                            AtMs = atMs,
                            Kind = ReplayTimelineEventKind.WeatherChanged,
                            AuxValue = nextWeather,
                        });
                    }
                    break;

                case "frame.actors":
                    if (hasD && d.TryGetProperty("actors", out var arr) && arr.ValueKind == JsonValueKind.Array)
                    {
                        foreach (var item in arr.EnumerateArray())
                        {
                            var aId = GetInt64(item, "id", 0L);
                            if (aId == 0L || !actorBuilders.TryGetValue(aId, out var ab))
                                continue;

                            var ax = GetNullableFloat(item, "x");
                            var az = GetNullableFloat(item, "z");
                            if (ax.HasValue && az.HasValue)
                            {
                                ab.AddWaypoint(new ReplayActorWaypoint(
                                    atMs,
                                    ax.Value,
                                    az.Value,
                                    GetFloat(item, "f", ab.LastFacing),
                                    GetBool(item, "tgt", ab.LastTargetable),
                                    GetNullableInt64(item, "hp")));
                            }
                        }
                    }
                    break;

                case "enc.hit_rule":
                    if (hasD)
                    {
                        var actionId = GetUInt32(d, "actionId", 0u);
                        if (actionId != 0u)
                        {
                            var kindStr = GetString(d, "kind") ?? nameof(ReplayHitRuleKind.FromActiveHazards);
                            _ = Enum.TryParse<ReplayHitRuleKind>(kindStr, ignoreCase: true, out var rk);
                            hitRules[actionId] = new ReplayActionHitRule
                            {
                                ActionId = actionId,
                                Kind = rk,
                                OuterRadius = GetFloat(d, "outerRadius", 0f),
                                InnerRadiusOrHalfWidth = GetFloat(d, "innerRadiusOrHalfWidth", 0f),
                                CenterX = GetNullableFloat(d, "centerX"),
                                CenterZ = GetNullableFloat(d, "centerZ"),
                                ActionName = GetString(d, "actionName"),
                            };
                        }
                    }
                    break;

                case "enc.event":
                    if (hasD)
                    {
                        var kindStr = GetString(d, "kind") ?? string.Empty;
                        if (string.IsNullOrWhiteSpace(kindStr))
                            break;

                        var parsedKind = ParseTimelineEventKind(kindStr);
                        var srcActorId = d.TryGetProperty("actorId", out _)
                            ? GetInt64(d, "actorId", 0L)
                            : GetInt64(d, "sourceActorId", 0L);
                        var tgtActorId = d.TryGetProperty("targetId", out _)
                            ? GetNullableInt64(d, "targetId")
                            : GetNullableInt64(d, "targetActorId");
                        var srcDataId = GetUInt32(d, "sourceDataId", 0u);
                        var actionId = GetUInt32(d, "actionId", 0u);
                        var auxVal = d.TryGetProperty("aux", out _)
                            ? GetUInt32(d, "aux", 0u)
                            : GetUInt32(d, "auxValue", 0u);
                        var ex = GetNullableFloat(d, "x");
                        var ez = GetNullableFloat(d, "z");
                        var ef = GetNullableFloat(d, "facing");

                        if (parsedKind == ReplayTimelineEventKind.Death
                            && tgtActorId is { } deadId
                            && actorBuilders.TryGetValue(deadId, out var deadBuilder))
                        {
                            deadBuilder.DeathAtMs ??= atMs;
                        }

                        events.Add(new ReplayTimelineEvent
                        {
                            Sequence = ++seq,
                            AtMs = atMs,
                            Kind = parsedKind,
                            SourceActorId = srcActorId,
                            TargetActorId = tgtActorId,
                            SourceDataId = srcDataId,
                            ActionId = actionId,
                            AuxValue = auxVal,
                            X = ex,
                            Z = ez,
                            FacingRad = ef,
                            CastDurationMs = GetNullableInt64(d, "castDurationMs"),
                            DurationMs = GetNullableInt64(d, "durationMs"),
                            MapEffectIndex = (byte)GetUInt32(d, "mapEffectIndex", 0u),
                            MapEffectState = GetUInt32(d, "mapEffectState", 0u),
                            IsUnavoidable = GetBool(d, "isUnavoidable", false),
                            Amount = GetInt64(d, "amount", 0L),
                            SourceHp = GetNullableInt64(d, "sourceHp") ?? GetNullableInt64(d, "sourceHitPoints"),
                            SourceMaxHp = GetNullableInt64(d, "sourceMaxHp") ?? GetNullableInt64(d, "sourceMaxHitPoints"),
                            TargetHp = GetNullableInt64(d, "targetHp") ?? GetNullableInt64(d, "targetHitPoints"),
                            TargetMaxHp = GetNullableInt64(d, "targetMaxHp") ?? GetNullableInt64(d, "targetMaxHitPoints"),
                            Label = GetString(d, "label"),
                        });
                    }
                    break;
            }
        }

        events.Sort(static (a, b) =>
        {
            var cmp = a.AtMs.CompareTo(b.AtMs);
            return cmp != 0 ? cmp : a.Sequence.CompareTo(b.Sequence);
        });

        var tracks = actorBuilders.Values
            .OrderBy(b => b.Kind)
            .ThenBy(b => (int)b.PartyPosition)
            .ThenBy(b => b.ActorId)
            .Select(b => b.Build())
            .ToArray();

        return new ReplayFightTimeline
        {
            SourceKind = ReplayInputSourceKind.CombatLogV1,
            FightKey = fightKey,
            ReportCode = reportCode,
            FightId = fightId,
            EncounterId = encounterId,
            TerritoryId = territoryId,
            ModuleKeyHint = moduleKeyHint,
            DutyName = dutyName,
            DurationMs = durationMs,
            InitialWeatherId = initialWeatherId,
            Actors = tracks,
            Events = events,
            HitRules = hitRules,
        };
    }

    /// <summary>按小队站位提供默认代表职业 ID。</summary>
    public static JobId DefaultJobForPosition(PartyPosition pos) => pos switch
    {
        PartyPosition.MT => JobId.Paladin,
        PartyPosition.ST => JobId.Warrior,
        PartyPosition.H1 => JobId.WhiteMage,
        PartyPosition.H2 => JobId.Scholar,
        PartyPosition.D1 => JobId.Dragoon,
        PartyPosition.D2 => JobId.Ninja,
        PartyPosition.D3 => JobId.Bard,
        PartyPosition.D4 => JobId.BlackMage,
        _ => JobId.Dragoon,
    };

    /// <summary>由职业 ID 推导标准战斗职能。</summary>
    public static JobRole ResolveJobRole(JobId jobId) => jobId switch
    {
        JobId.Paladin or JobId.Warrior or JobId.DarkKnight or JobId.Gunbreaker
            or JobId.Gladiator or JobId.Marauder => JobRole.Tank,
        JobId.WhiteMage or JobId.Scholar or JobId.Astrologian or JobId.Sage
            or JobId.Conjurer => JobRole.Healer,
        JobId.Monk or JobId.Dragoon or JobId.Ninja or JobId.Samurai or JobId.Reaper or JobId.Viper
            or JobId.Pugilist or JobId.Lancer or JobId.Rogue => JobRole.MeleeDps,
        JobId.Bard or JobId.Machinist or JobId.Dancer or JobId.Archer => JobRole.RangedDps,
        JobId.BlackMage or JobId.Summoner or JobId.RedMage or JobId.Pictomancer or JobId.BlueMage
            or JobId.Thaumaturge or JobId.Arcanist => JobRole.MagicDps,
        _ => JobRole.MeleeDps,
    };

    /// <summary>将职业代码/枚举名（如 <c>Paladin</c>、<c>DRG</c>、<c>BlackMage</c>）解析为 <see cref="JobId"/>。</summary>
    public static JobId ParseJobId(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
            return default;

        var trimmed = raw.Trim();
        if (Enum.TryParse<JobId>(trimmed, ignoreCase: true, out var parsed))
            return parsed;

        return trimmed.ToUpperInvariant() switch
        {
            "PLD" => JobId.Paladin,
            "WAR" => JobId.Warrior,
            "DRK" => JobId.DarkKnight,
            "GNB" => JobId.Gunbreaker,
            "WHM" => JobId.WhiteMage,
            "SCH" => JobId.Scholar,
            "AST" => JobId.Astrologian,
            "SGE" => JobId.Sage,
            "MNK" => JobId.Monk,
            "DRG" => JobId.Dragoon,
            "NIN" => JobId.Ninja,
            "SAM" => JobId.Samurai,
            "RPR" => JobId.Reaper,
            "VPR" => JobId.Viper,
            "BRD" => JobId.Bard,
            "MCH" => JobId.Machinist,
            "DNC" => JobId.Dancer,
            "BLM" => JobId.BlackMage,
            "SMN" => JobId.Summoner,
            "RDM" => JobId.RedMage,
            "PCT" => JobId.Pictomancer,
            "BLU" => JobId.BlueMage,
            _ => default,
        };
    }

    /// <summary>解析标准小队位置字符串（MT..D4）。</summary>
    public static PartyPosition ParsePartyPosition(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
            return PartyPosition.None;

        return Enum.TryParse<PartyPosition>(raw.Trim(), ignoreCase: true, out var parsed)
            ? parsed
            : PartyPosition.None;
    }

    private static float ResolveCoordinateScale(FflogsCachedFightBundle bundle, ReplayAugmentDocument? augment)
    {
        if (augment?.CoordinateScale is > 0f and var explicitScale)
            return explicitScale;

        for (var i = 0; i < bundle.Events.Count; i++)
        {
            var e = bundle.Events[i];
            var x = e.ResolvedX;
            var z = e.ResolvedPlaneZ;
            if ((x.HasValue && MathF.Abs(x.Value) > 500f) || (z.HasValue && MathF.Abs(z.Value) > 500f))
                return 0.01f;
        }

        return 1.0f;
    }

    private static float DetectFacingScale(IReadOnlyList<FflogsEncounterEvent> events)
    {
        for (var i = 0; i < events.Count; i++)
        {
            var e = events[i];
            if (e.ResolvedFacing is { } f && float.IsFinite(f) && MathF.Abs(f) > MathF.Tau)
                return 0.01f;
            if (e.TargetResources?.Facing is { } tf && float.IsFinite(tf) && MathF.Abs(tf) > MathF.Tau)
                return 0.01f;
        }

        return 1.0f;
    }

    private static float? NormalizeFacing(float? raw, float facingScale)
    {
        if (!raw.HasValue || !float.IsFinite(raw.Value))
            return null;

        return raw.Value * facingScale;
    }

    private static Dictionary<long, PartyPosition> AssignPartyPositions(
        List<FflogsEncounterActor> players,
        Dictionary<long, string>? explicitMap)
    {
        var result = new Dictionary<long, PartyPosition>();
        var used = new HashSet<PartyPosition>();

        // 1. 优先应用增补文件与 Actor 自身显式标注。
        for (var i = 0; i < players.Count; i++)
        {
            var p = players[i];
            var hint = explicitMap is not null && explicitMap.TryGetValue(p.Id, out var m)
                ? m
                : p.PartyPositionHint;
            var pos = ParsePartyPosition(hint);
            if (pos != PartyPosition.None && used.Add(pos))
                result[p.Id] = pos;
        }

        // 2. 按职能确定性分配剩余小队站位。
        PartyPosition[] tankOrder = [PartyPosition.MT, PartyPosition.ST];
        PartyPosition[] healerOrder = [PartyPosition.H1, PartyPosition.H2];
        PartyPosition[] meleeOrder = [PartyPosition.D1, PartyPosition.D2];
        PartyPosition[] rangedOrder = [PartyPosition.D3, PartyPosition.D4];
        PartyPosition[] magicOrder = [PartyPosition.D4, PartyPosition.D3];
        PartyPosition[] allOrder =
        [
            PartyPosition.MT, PartyPosition.ST,
            PartyPosition.H1, PartyPosition.H2,
            PartyPosition.D1, PartyPosition.D2,
            PartyPosition.D3, PartyPosition.D4,
        ];

        for (var i = 0; i < players.Count; i++)
        {
            var p = players[i];
            if (result.ContainsKey(p.Id))
                continue;

            var role = ResolveJobRole(ParseJobId(p.SubType));
            var preferred = role switch
            {
                JobRole.Tank => tankOrder,
                JobRole.Healer => healerOrder,
                JobRole.MeleeDps => meleeOrder,
                JobRole.RangedDps => rangedOrder,
                JobRole.MagicDps => magicOrder,
                _ => allOrder,
            };

            var assigned = TryPickFirstFree(preferred, used);
            if (assigned == PartyPosition.None)
                assigned = TryPickFirstFree(allOrder, used);
            if (assigned != PartyPosition.None)
                result[p.Id] = assigned;
        }

        return result;
    }

    private static PartyPosition TryPickFirstFree(PartyPosition[] order, HashSet<PartyPosition> used)
    {
        for (var i = 0; i < order.Length; i++)
        {
            if (used.Add(order[i]))
                return order[i];
        }

        return PartyPosition.None;
    }

    private static ulong AllocateObjectId(long actorId, ReplayEntityKind kind)
    {
        var baseOffset = kind switch
        {
            ReplayEntityKind.Player => 0x1000_0000UL,
            ReplayEntityKind.Boss => 0x4000_0000UL,
            ReplayEntityKind.Helper => 0x4100_0000UL,
            ReplayEntityKind.EventObj => 0x5000_0000UL,
            _ => 0x6000_0000UL,
        };

        var positive = actorId >= 0 ? (ulong)actorId : (ulong)(-actorId) + 0x0080_0000UL;
        return baseOffset + positive;
    }

    private static uint ResolveTerritoryFromEncounterId(int encounterId) => encounterId switch
    {
        1060 => 733u, // UCOB (FFLogs v2 encounterId)
        280 => 733u,  // UCOB (ContentFinderCondition / GroupId)
        1061 => 777u, // UWU
        1062 => 887u, // TEA
        1065 => 968u, // DSR / DSW
        1068 => 1122u, // TOP
        1079 => 1238u, // FRU
        _ => 0u,
    };

    private static ReplayEntityKind ParseEntityKind(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
            return ReplayEntityKind.EventObj;

        return raw.Trim().ToLowerInvariant() switch
        {
            "player" => ReplayEntityKind.Player,
            "boss" => ReplayEntityKind.Boss,
            "helper" or "npc" or "battlenpc" => ReplayEntityKind.Helper,
            "eventobj" => ReplayEntityKind.EventObj,
            _ => ReplayEntityKind.EventObj,
        };
    }

    private static ReplayTimelineEventKind ParseTimelineEventKind(string raw) => raw.Trim().ToLowerInvariant() switch
    {
        "caststarted" or "begincast" => ReplayTimelineEventKind.CastStarted,
        "actioneffect" or "cast" => ReplayTimelineEventKind.ActionEffect,
        "statusapplied" or "applybuff" or "applydebuff" => ReplayTimelineEventKind.StatusApplied,
        "statusremoved" or "removebuff" or "removedebuff" => ReplayTimelineEventKind.StatusRemoved,
        "headmarker" or "icon" => ReplayTimelineEventKind.Headmarker,
        "tether" => ReplayTimelineEventKind.Tether,
        "npcyell" or "yell" => ReplayTimelineEventKind.NpcYell,
        "mapeffect" => ReplayTimelineEventKind.MapEffect,
        "eventobjspawn" or "actorcreated" => ReplayTimelineEventKind.EventObjSpawn,
        "eventobjdespawn" or "actordestroyed" => ReplayTimelineEventKind.EventObjDespawn,
        "playactiontimeline" => ReplayTimelineEventKind.PlayActionTimeline,
        "weatherchanged" or "weather" => ReplayTimelineEventKind.WeatherChanged,
        "targetabilitychanged" or "targetabilityupdate" => ReplayTimelineEventKind.TargetabilityChanged,
        "damage" => ReplayTimelineEventKind.Damage,
        "death" => ReplayTimelineEventKind.Death,
        _ => ReplayTimelineEventKind.ActionEffect,
    };

    private static string? GetString(JsonElement obj, string prop) =>
        obj.TryGetProperty(prop, out var el) && el.ValueKind == JsonValueKind.String ? el.GetString() : null;

    private static long GetInt64(JsonElement obj, string prop, long fallback)
    {
        if (!obj.TryGetProperty(prop, out var el))
            return fallback;
        if (el.ValueKind == JsonValueKind.Number && el.TryGetInt64(out var v))
            return v;
        if (el.ValueKind == JsonValueKind.String && long.TryParse(el.GetString(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var sv))
            return sv;
        return fallback;
    }

    private static long? GetNullableInt64(JsonElement obj, string prop)
    {
        if (!obj.TryGetProperty(prop, out var el) || el.ValueKind == JsonValueKind.Null)
            return null;
        if (el.ValueKind == JsonValueKind.Number && el.TryGetInt64(out var v))
            return v;
        return null;
    }

    private static uint GetUInt32(JsonElement obj, string prop, uint fallback)
    {
        if (!obj.TryGetProperty(prop, out var el))
            return fallback;
        if (el.ValueKind == JsonValueKind.Number && el.TryGetUInt32(out var v))
            return v;
        if (el.ValueKind == JsonValueKind.Number && el.TryGetInt64(out var lv) && lv >= 0)
            return (uint)Math.Min(uint.MaxValue, lv);
        return fallback;
    }

    private static ulong GetUInt64(JsonElement obj, string prop, ulong fallback)
    {
        if (!obj.TryGetProperty(prop, out var el))
            return fallback;
        if (el.ValueKind == JsonValueKind.Number && el.TryGetUInt64(out var v))
            return v;
        return fallback;
    }

    private static float GetFloat(JsonElement obj, string prop, float fallback)
    {
        if (!obj.TryGetProperty(prop, out var el))
            return fallback;
        if (el.ValueKind == JsonValueKind.Number && el.TryGetSingle(out var v) && float.IsFinite(v))
            return v;
        return fallback;
    }

    private static float? GetNullableFloat(JsonElement obj, string prop)
    {
        if (!obj.TryGetProperty(prop, out var el) || el.ValueKind == JsonValueKind.Null)
            return null;
        if (el.ValueKind == JsonValueKind.Number && el.TryGetSingle(out var v) && float.IsFinite(v))
            return v;
        return null;
    }

    private static bool GetBool(JsonElement obj, string prop, bool fallback)
    {
        if (!obj.TryGetProperty(prop, out var el))
            return fallback;
        if (el.ValueKind == JsonValueKind.True)
            return true;
        if (el.ValueKind == JsonValueKind.False)
            return false;
        return fallback;
    }

    private sealed class ActorTrackBuilder
    {
        public long ActorId { get; init; }
        public ulong ObjectId { get; init; }
        public uint DataId { get; set; }
        public string Name { get; init; } = string.Empty;
        public ReplayEntityKind Kind { get; init; }
        public JobId JobId { get; init; }
        public JobRole Role { get; init; }
        public PartyPosition PartyPosition { get; init; }
        public float HitboxRadiusYalms { get; set; }
        public uint MaxHp { get; set; }
        public bool InitialTargetable { get; set; }
        public bool HasExplicitAugmentTargetability { get; set; }
        public long SpawnAtMs { get; set; }
        public bool PresentAtStart { get; set; }
        public long? DespawnAtMs { get; set; }
        public long? DeathAtMs { get; set; }
        public long? FirstTargetabilityUpdateMs { get; private set; }
        public bool FirstTargetabilityUpdateValue { get; private set; }
        public long? FirstCombatActionMs { get; private set; }
        private bool? _lastTargetable;
        public float LastFacing { get; private set; }
        public bool LastTargetable { get => _lastTargetable ?? InitialTargetable; set => _lastTargetable = value; }
        public List<ReplayActorWaypoint> Waypoints { get; } = [];

        public void RecordTargetabilityUpdate(long atMs, bool isTargetable)
        {
            if (FirstTargetabilityUpdateMs.HasValue)
                return;
            FirstTargetabilityUpdateMs = atMs;
            FirstTargetabilityUpdateValue = isTargetable;
        }

        public void RecordCombatAction(long atMs)
        {
            if (!FirstCombatActionMs.HasValue || atMs < FirstCombatActionMs.Value)
                FirstCombatActionMs = atMs;
        }

        /// <summary>
        /// 若非玩家 Boss/Helper 首次 targetabilityupdate 为可选中且晚于 5s，且此前无 begincast/cast/damage 事件，
        /// 则将其初始状态及该时刻之前的轨迹点修正为不可选中（避免 P2–P5 Boss 在 P1 被误选）。
        /// </summary>
        public void ApplyDeferredTargetability()
        {
            if (Kind is not (ReplayEntityKind.Boss or ReplayEntityKind.Helper)
                || HasExplicitAugmentTargetability
                || FirstTargetabilityUpdateMs is not { } firstTuMs
                || firstTuMs <= 5_000L
                || !FirstTargetabilityUpdateValue)
            {
                return;
            }

            if (FirstCombatActionMs is { } firstActMs && firstActMs < firstTuMs)
                return;

            InitialTargetable = false;
            Waypoints.Sort(static (a, b) => a.AtMs.CompareTo(b.AtMs));
            for (var i = 0; i < Waypoints.Count; i++)
            {
                if (Waypoints[i].AtMs < firstTuMs)
                    Waypoints[i] = Waypoints[i] with { IsTargetable = false };
            }

            if (Waypoints.Count > 0 && Waypoints[0].AtMs >= firstTuMs)
            {
                var earliest = Waypoints[0];
                Waypoints.Insert(0, new ReplayActorWaypoint(
                    Math.Max(0L, firstTuMs - 1L),
                    earliest.X,
                    earliest.Z,
                    earliest.FacingRad,
                    IsTargetable: false));
            }
        }

        public void AddWaypoint(ReplayActorWaypoint wp)
        {
            LastFacing = wp.FacingRad;
            LastTargetable = wp.IsTargetable;
            if (Waypoints.Count > 0 && Waypoints[^1].AtMs == wp.AtMs)
                Waypoints[^1] = wp;
            else
                Waypoints.Add(wp);
        }

        public ReplayActorTrack Build()
        {
            Waypoints.Sort(static (a, b) => a.AtMs.CompareTo(b.AtMs));
            return new ReplayActorTrack
            {
                ActorId = ActorId,
                ObjectId = ObjectId,
                DataId = DataId,
                Name = Name,
                Kind = Kind,
                JobId = JobId,
                Role = Role,
                PartyPosition = PartyPosition,
                HitboxRadiusYalms = HitboxRadiusYalms,
                MaxHp = MaxHp,
                InitialTargetable = InitialTargetable,
                SpawnAtMs = SpawnAtMs,
                PresentAtStart = PresentAtStart,
                DespawnAtMs = DespawnAtMs,
                DeathAtMs = DeathAtMs,
                Waypoints = Waypoints.ToArray(),
            };
        }
    }

    private static ReplayTimelineEvent WithHp(ReplayTimelineEvent timelineEvent, FflogsEncounterEvent source)
    {
        if (source.ResolvedSourceHp is null
            && source.ResolvedSourceMaxHp is null
            && source.ResolvedTargetHp is null
            && source.ResolvedTargetMaxHp is null)
            return timelineEvent;

        return timelineEvent with
        {
            SourceHp = source.ResolvedSourceHp,
            SourceMaxHp = source.ResolvedSourceMaxHp,
            TargetHp = source.ResolvedTargetHp,
            TargetMaxHp = source.ResolvedTargetMaxHp,
        };
    }

}
