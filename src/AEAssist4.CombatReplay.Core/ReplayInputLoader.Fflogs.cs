using AEAssist4.CombatRoutine.Contracts;

namespace AEAssist4.CombatReplay;

/// <summary>Reads FFLogs actors, tracks and encounter metadata.</summary>
public static partial class ReplayInputLoader
{
    private sealed partial class FflogsReader(FflogsCachedFightBundle bundle, ReplayAugmentDocument? augment)
    {
        private IReadOnlyList<FflogsEncounterActor> _rawActors = null!;
        private IReadOnlyList<ReplayAugmentEntitySpec> _augmentInitialEntities = null!;
        private IReadOnlyList<ReplayAugmentEventSpec> _augmentEvents = null!;
        private IReadOnlyList<ReplayActionHitRule> _augmentHitRules = null!;
        private long _startTime;
        private List<FflogsEncounterEvent> _sortedFflogs = null!;
        private float _coordScale;
        private float _defaultBossHitbox;
        private readonly ObjectIdAllocator _objectIds = new();
        private readonly Dictionary<long, ActorTrackBuilder> _actorBuilders = new();
        private HashSet<long>? _excludedAlliancePlayerIds;
        private readonly HashSet<long> _friendlyExcludedActorIds = new();
        private List<ReplayTimelineEvent> _timelineEvents = null!;
        private int _seq;
        private long _maxEventMs;
        private byte _initialWeatherId = 1;
        private bool _hasInitialWeather;
        private float _facingScale;
        private bool _fightHasPlayerDamageEvents;
        private readonly Dictionary<(long BaseId, long Instance), long> _instanceActorIds = new();
        private readonly Dictionary<long, long> _baseActorIdByEffectiveId = new();
        private long _nextInstanceActorId = -1_000_000L;

        public ReplayFightTimeline Read()
        {
            PrepareEvents();
            ReadActors();
            ReadCombatEvents();
            ReadAugment();
            return BuildTimeline();
        }

        private void PrepareEvents()
        {
            var rawEvents = bundle.Events ?? [];
            _rawActors = bundle.Actors ?? [];
            _augmentInitialEntities = augment?.InitialEntities ?? [];
            _augmentEvents = augment?.Events ?? [];
            _augmentHitRules = augment?.HitRules ?? [];

            _startTime = bundle.StartTime;
            var endTime = bundle.EndTime;
            var hasEndWindow = endTime > _startTime;

            // 单遍筛选战斗窗口事件并排序（同时避免提前扫描窗口外异常坐标或非活跃演员）。
            _sortedFflogs = new List<FflogsEncounterEvent>(rawEvents.Count);
            for (var i = 0; i < rawEvents.Count; i++)
            {
                var ev = rawEvents[i];
                if (ev is null)
                    continue;
                if (ev.Timestamp < _startTime || (hasEndWindow && ev.Timestamp > endTime))
                    continue;
                _sortedFflogs.Add(ev);
            }
            _sortedFflogs.Sort(static (a, b) => a.Timestamp.CompareTo(b.Timestamp));

            _coordScale = ResolveCoordinateScale(_sortedFflogs, augment);
            _defaultBossHitbox = augment?.BossHitboxRadiusYalms is { } hb && float.IsFinite(hb) && hb > 0f ? hb : 4.0f;
        }

        private void ReadActors()
        {
            // 识别本场事件中真正活跃出现的 ActorId：真实 FFLogs 报告的 masterData.actors 会包含
            // 整份报告所有 Pull 的历史玩家（如 UWU 多拉本达 4,900+ 演员）及 Unknown/LimitBreak 虚拟演员。
            var activeInEvents = new HashSet<long>();
            for (var i = 0; i < _sortedFflogs.Count; i++)
            {
                var ev = _sortedFflogs[i];
                if (ev.SourceId.HasValue) activeInEvents.Add(ev.SourceId.Value);
                if (ev.TargetId.HasValue) activeInEvents.Add(ev.TargetId.Value);
            }

            // 先按 Id 去重 Actors（先出现者优先），避免重复 Id 造成 playerActors 与 actorBuilders 元数据错位。
            var uniqueActors = new List<FflogsEncounterActor>(_rawActors.Count);
            var seenActorIds = new HashSet<long>(_rawActors.Count);
            for (var i = 0; i < _rawActors.Count; i++)
            {
                var a = _rawActors[i];
                if (a is not null && seenActorIds.Add(a.Id))
                    uniqueActors.Add(a);
            }

            var hasActiveValidPlayers = false;
            if (activeInEvents.Count > 0)
            {
                for (var i = 0; i < uniqueActors.Count; i++)
                {
                    var a = uniqueActors[i];
                    if (string.Equals(a.Type, "Player", StringComparison.OrdinalIgnoreCase)
                        && activeInEvents.Contains(a.Id)
                        && ParseJobId(a.SubType) != default)
                    {
                        hasActiveValidPlayers = true;
                        break;
                    }
                }
            }

            var playerActors = new List<FflogsEncounterActor>();

            for (var i = 0; i < uniqueActors.Count; i++)
            {
                var a = uniqueActors[i];
                if (!string.Equals(a.Type, "Player", StringComparison.OrdinalIgnoreCase))
                    continue;
                if (hasActiveValidPlayers && (!activeInEvents.Contains(a.Id) || ParseJobId(a.SubType) == default))
                    continue;
                playerActors.Add(a);
            }

            _excludedAlliancePlayerIds = null;
            if (playerActors.Count > 8)
            {
                playerActors = SelectAlliancePartySlice(
                    playerActors,
                    _sortedFflogs,
                    augment?.PartyAssignments,
                    out _excludedAlliancePlayerIds);
            }

            var assignedPositions = AssignPartyPositions(playerActors, augment?.PartyAssignments);

            HashSet<long>? augmentEntityIds = null;
            if (_augmentInitialEntities.Count > 0)
            {
                augmentEntityIds = new HashSet<long>(_augmentInitialEntities.Count);
                for (var i = 0; i < _augmentInitialEntities.Count; i++)
                {
                    if (_augmentInitialEntities[i] is { } spec)
                        augmentEntityIds.Add(spec.ActorId);
                }
            }

            for (var i = 0; i < uniqueActors.Count; i++)
            {
                var a = uniqueActors[i];
                var isPlayer = string.Equals(a.Type, "Player", StringComparison.OrdinalIgnoreCase);
                var isPet = string.Equals(a.Type, "Pet", StringComparison.OrdinalIgnoreCase);
                var isLimitBreak = string.Equals(a.SubType, "LimitBreak", StringComparison.OrdinalIgnoreCase);
                if (isPet || isLimitBreak)
                    _friendlyExcludedActorIds.Add(a.Id);
                if (isPet)
                    continue;
                if (isPlayer && _excludedAlliancePlayerIds is not null && _excludedAlliancePlayerIds.Contains(a.Id))
                {
                    _friendlyExcludedActorIds.Add(a.Id);
                    continue;
                }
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

                _actorBuilders[a.Id] = new ActorTrackBuilder
                {
                    ActorId = a.Id,
                    ObjectId = _objectIds.Next(entityKind),
                    DataId = isPlayer ? 0u : (uint)Math.Clamp(a.GameId, 0L, uint.MaxValue),
                    Name = string.IsNullOrWhiteSpace(a.Name) ? $"Actor_{a.Id}" : a.Name!,
                    Kind = entityKind,
                    JobId = jobId,
                    Role = role,
                    PartyPosition = partyPos,
                    HitboxRadiusYalms = entityKind == ReplayEntityKind.Boss ? _defaultBossHitbox : 0.5f,
                    MaxHp = entityKind == ReplayEntityKind.Player ? 100_000u : 10_000_000u,
                    InitialTargetable = entityKind is ReplayEntityKind.Player or ReplayEntityKind.Boss,
                    SpawnAtMs = 0L,
                };
            }

            // 合并增补初始实体（如 P1 拘束器 EventObj 或固定坐标 Boss/Helper）。
            for (var i = 0; i < _augmentInitialEntities.Count; i++)
            {
                var spec = _augmentInitialEntities[i];
                if (spec is null)
                    continue;

                var parsedKind = string.IsNullOrWhiteSpace(spec.Kind)
                    ? ReplayEntityKind.EventObj
                    : TryParseEntityKind(spec.Kind);
                if (parsedKind is not { } kind)
                    continue;

                var specHitbox = float.IsFinite(spec.HitboxRadius) && spec.HitboxRadius > 0f
                    ? spec.HitboxRadius
                    : (kind == ReplayEntityKind.Boss ? _defaultBossHitbox : 1.5f);
                var spawnAt = Math.Max(0L, spec.SpawnAtMs);

                if (!_actorBuilders.TryGetValue(spec.ActorId, out var builder))
                {
                    builder = new ActorTrackBuilder
                    {
                        ActorId = spec.ActorId,
                        ObjectId = _objectIds.Next(kind),
                        DataId = spec.DataId,
                        Name = string.IsNullOrWhiteSpace(spec.Name) ? $"Entity_{spec.ActorId}" : spec.Name!,
                        Kind = kind,
                        HitboxRadiusYalms = specHitbox,
                        MaxHp = kind == ReplayEntityKind.EventObj ? 0u : (kind == ReplayEntityKind.Boss ? 10_000_000u : 100_000u),
                        InitialTargetable = spec.IsTargetable,
                        HasExplicitAugmentTargetability = true,
                        SpawnAtMs = spawnAt,
                        PresentAtStart = spawnAt <= 0,
                        DespawnAtMs = spec.DespawnAtMs,
                    };
                    _actorBuilders[spec.ActorId] = builder;
                }
                else
                {
                    if (spec.DataId != 0u)
                        builder.DataId = spec.DataId;
                    builder.SpawnAtMs = spawnAt;
                    if (builder.SpawnAtMs <= 0)
                        builder.PresentAtStart = true;
                    if (spec.DespawnAtMs.HasValue)
                        builder.DespawnAtMs = spec.DespawnAtMs;
                    builder.InitialTargetable = spec.IsTargetable;
                    builder.HasExplicitAugmentTargetability = true;
                    if (float.IsFinite(spec.HitboxRadius) && spec.HitboxRadius > 0f)
                        builder.HitboxRadiusYalms = spec.HitboxRadius;
                }

                if (float.IsFinite(spec.X) && float.IsFinite(spec.Z))
                {
                    builder.AddWaypoint(new ReplayActorWaypoint(
                        spawnAt,
                        spec.X,
                        spec.Z,
                        SanitizeFiniteValue(spec.Facing),
                        spec.IsTargetable));
                }
            }
        }

        private ReplayFightTimeline BuildTimeline()
        {
            BackfillCastStartedGeometryFromActionEffects(
                _timelineEvents,
                _actorBuilders,
                _baseActorIdByEffectiveId,
                _objectIds,
                ref _nextInstanceActorId,
                ref _seq);

            var hitRules = new Dictionary<uint, ReplayActionHitRule>();
            for (var i = 0; i < _augmentHitRules.Count; i++)
            {
                if (_augmentHitRules[i] is { } rule)
                    hitRules[rule.ActionId] = rule;
            }

            var territoryId = augment?.TerritoryId ?? bundle.TerritoryId ?? ResolveTerritoryFromEncounterId(bundle.EncounterId);
            var fightKey = string.IsNullOrWhiteSpace(bundle.ReportCode)
                ? $"fight_{bundle.FightId}"
                : $"{bundle.ReportCode}_{bundle.FightId}";

            var actorTracks = _actorBuilders.Values
                .OrderBy(b => b.Kind)
                .ThenBy(b => b.PartyPosition == PartyPosition.None ? int.MaxValue : (int)b.PartyPosition)
                .ThenBy(b => b.ActorId)
                .Select(b =>
                {
                    b.ApplyDeferredSpawn();
                    b.ApplyDeferredTargetability();
                    if (b.Kind == ReplayEntityKind.Helper)
                    {
                        b.IsFriendlyNpc = _fightHasPlayerDamageEvents
                            && !b.TookPlayerDamage
                            && !b.DealtDamageToPlayer
                            && !b.CastHostileAtPlayer
                            && (b.ReceivedPlayerHealOrBuff || b.TookNpcDamage);
                    }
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
                DurationMs = Math.Max(_maxEventMs, bundle.DurationMs),
                RecordedPhaseStartMs = (bundle.PhaseTransitions ?? [])
                    .Where(p => p.StartTime > bundle.StartTime && p.StartTime < bundle.EndTime)
                    .Select(p => p.StartTime - bundle.StartTime)
                    .Distinct().Order().ToArray(),
                InitialWeatherId = _initialWeatherId,
                Actors = actorTracks,
                Events = _timelineEvents,
                HitRules = hitRules,
            };
        }
    }
}
