using System.Text.Json;
using AEAssist4.CombatRoutine.Contracts;

namespace AEAssist4.CombatReplay;

/// <summary>Reads combat-log-v1 metadata, decisions and time-ordered events.</summary>
public static partial class ReplayInputLoader
{
    private sealed partial class CombatLogReader(string? fallbackFightKey)
    {
        private readonly ObjectIdAllocator _objectIds = new();
        private readonly Dictionary<long, ActorTrackBuilder> _actorBuilders = new();
        private readonly Dictionary<long, List<ReplayActorWaypoint>> _pendingWaypoints = new();
        private readonly List<ReplayTimelineEvent> _events = new(256);
        private readonly List<(int Sequence, ReplayRecordedLiveDecision Decision)> _recordedLiveDecisions = new();
        private readonly Dictionary<uint, ReplayActionHitRule> _hitRules = new();
        private long _nextSyntheticActorId = -1L;
        private string _fightKey = fallbackFightKey ?? "combat_log_replay";
        private string _reportCode = string.Empty;
        private int _fightId = 1;
        private int _encounterId;
        private uint _territoryId;
        private string? _moduleKeyHint;
        private string? _dutyName;
        private long _durationMs;
        private readonly SortedSet<long> _phaseStarts = [];
        private string? _lastPhase;
        private byte _initialWeatherId = 1;
        private JobId _startJobId;
        private PartyPosition _startPartyPos = PartyPosition.None;
        private long? _firstRealPlayerHitTargetId;
        private long? _firstAnyHitTargetId;
        private int _seq;
        private int _liveDecisionSeq;

        public ReplayFightTimeline Read(TextReader reader)
        {
            var isFirstLine = true;

            string? line;
            while ((line = reader.ReadLine()) is not null)
            {
                if (isFirstLine)
                {
                    isFirstLine = false;
                    line = StripBom(line);
                }

                var trimmed = line.Trim();
                if (trimmed.Length == 0)
                    continue;

                JsonDocument doc;
                try
                {
                    doc = JsonDocument.Parse(trimmed);
                }
                catch (JsonException)
                {
                    continue;
                }

                using (doc)
                {
                    var root = doc.RootElement;
                    if (root.ValueKind != JsonValueKind.Object)
                        continue;

                    if (!root.TryGetProperty("ev", out var evProp) || evProp.ValueKind != JsonValueKind.String)
                        continue;

                    var evName = evProp.GetString() ?? string.Empty;
                    var rawT = GetInt64(root, "t", 0L);
                    var atMs = Math.Max(0L, rawT);
                    if (atMs > _durationMs)
                        _durationMs = atMs;

                    if (!root.TryGetProperty("d", out var d) || d.ValueKind != JsonValueKind.Object)
                        continue;

                    if (rawT >= 0)
                    {
                        var transition = evName is "enc.phase.enter" or "enc.phase.transition" or "trust.phase";
                        var phase = transition
                            ? GetString(d, "toPhase") ?? GetString(d, "phase") ?? GetString(d, "phaseName") ?? GetString(root, "phase")
                            : GetString(root, "phase");
                        if (!string.IsNullOrWhiteSpace(phase) && phase != _lastPhase)
                        {
                            var elapsed = Math.Clamp(GetInt64(root, "pt", 0L), 0L, atMs);
                            var start = transition ? atMs : atMs - elapsed;
                            if (start > 0 && (_lastPhase != null || transition || elapsed > 0))
                                _phaseStarts.Add(start);
                            _lastPhase = phase;
                        }
                    }

                    switch (evName)
                    {
                        case "combat.start":
                            ReadStart(d);
                            break;
                        case "combat.end":
                            {
                                var endDur = GetInt64(d, "durationMs", 0L);
                                if (endDur > _durationMs)
                                    _durationMs = endDur;
                            }
                            break;
                        case "enc.target_seen":
                            ReadTarget(d, atMs);
                            break;
                        case "enc.weather":
                            if (rawT >= 0L)
                            {
                                var nextWeather = GetUInt32(d, "next", 1u);
                                _events.Add(new ReplayTimelineEvent
                                {
                                    Sequence = ++_seq,
                                    AtMs = atMs,
                                    Kind = ReplayTimelineEventKind.WeatherChanged,
                                    AuxValue = nextWeather,
                                });
                            }
                            break;
                        case "frame.actors":
                            if (rawT >= 0L && d.TryGetProperty("actors", out var arr) && arr.ValueKind == JsonValueKind.Array)
                                ReadActors(arr, atMs);
                            break;
                        case "enc.hit_rule":
                            {
                                var actionId = GetUInt32(d, "actionId", 0u);
                                if (actionId != 0u)
                                {
                                    var kindStr = GetString(d, "kind") ?? nameof(ReplayHitRuleKind.FromActiveHazards);
                                    _ = Enum.TryParse<ReplayHitRuleKind>(kindStr, ignoreCase: true, out var rk);
                                    _hitRules[actionId] = new ReplayActionHitRule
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
                            if (rawT >= 0L)
                                ReadEvent(d, atMs);
                            break;
                        case "trust.context":
                            if (string.IsNullOrWhiteSpace(_moduleKeyHint))
                            {
                                var ctxDutyKey = GetString(d, "dutyKey");
                                if (!string.IsNullOrWhiteSpace(ctxDutyKey))
                                    _moduleKeyHint = ctxDutyKey;
                            }
                            break;

                        case "trust.move.plan":
                            if (rawT >= 0L)
                            {
                                _recordedLiveDecisions.Add((++_liveDecisionSeq, new ReplayRecordedLiveDecision(
                                    ElapsedMs: atMs,
                                    EventKind: evName,
                                    TargetX: GetNullableFloat(d, "x") ?? GetNullableFloat(d, "targetX"),
                                    TargetZ: GetNullableFloat(d, "z") ?? GetNullableFloat(d, "targetZ"),
                                    SlotIndex: null,
                                    PhaseName: null,
                                    ActionId: GetNullableUInt32(d, "topHazardActionId") ?? GetNullableUInt32(d, "actionId"),
                                    Reason: GetString(d, "reason") ?? GetString(d, "kind") ?? GetString(root, "msg"))));
                            }
                            break;

                        case "trust.slot.assign":
                            if (rawT >= 0L)
                            {
                                _recordedLiveDecisions.Add((++_liveDecisionSeq, new ReplayRecordedLiveDecision(
                                    ElapsedMs: atMs,
                                    EventKind: evName,
                                    TargetX: GetNullableFloat(d, "x") ?? GetNullableFloat(d, "targetX"),
                                    TargetZ: GetNullableFloat(d, "z") ?? GetNullableFloat(d, "targetZ"),
                                    SlotIndex: GetNullableInt32(d, "slot") ?? GetNullableInt32(d, "slotIndex") ?? GetNullableInt32(d, "playerSlot"),
                                    PhaseName: GetString(d, "phase"),
                                    ActionId: GetNullableUInt32(d, "actionId"),
                                    Reason: GetString(d, "reason") ?? GetString(d, "mechanic") ?? GetString(d, "spot") ?? GetString(root, "msg"))));
                            }
                            break;

                        case "trust.slot.rebind":
                            if (rawT >= 0L)
                            {
                                _recordedLiveDecisions.Add((++_liveDecisionSeq, new ReplayRecordedLiveDecision(
                                    ElapsedMs: atMs,
                                    EventKind: evName,
                                    TargetX: GetNullableFloat(d, "x") ?? GetNullableFloat(d, "targetX"),
                                    TargetZ: GetNullableFloat(d, "z") ?? GetNullableFloat(d, "targetZ"),
                                    SlotIndex: GetNullableInt32(d, "newSlot") ?? GetNullableInt32(d, "slot") ?? GetNullableInt32(d, "slotIndex"),
                                    PhaseName: GetString(d, "phase"),
                                    ActionId: GetNullableUInt32(d, "actionId"),
                                    Reason: GetString(d, "reason") ?? GetString(d, "mechanic") ?? GetString(d, "spot") ?? GetString(root, "msg"))));
                            }
                            break;

                        case "trust.phase":
                            if (rawT >= 0L)
                            {
                                _recordedLiveDecisions.Add((++_liveDecisionSeq, new ReplayRecordedLiveDecision(
                                    ElapsedMs: atMs,
                                    EventKind: evName,
                                    TargetX: null,
                                    TargetZ: null,
                                    SlotIndex: null,
                                    PhaseName: GetString(d, "toPhase") ?? GetString(d, "phase") ?? GetString(d, "phaseName"),
                                    ActionId: null,
                                    Reason: GetString(d, "trigger") ?? GetString(d, "reason") ?? GetString(root, "msg"))));
                            }
                            break;

                        case "trust.hit.unplanned":
                            if (rawT >= 0L)
                            {
                                _recordedLiveDecisions.Add((++_liveDecisionSeq, new ReplayRecordedLiveDecision(
                                    ElapsedMs: atMs,
                                    EventKind: evName,
                                    TargetX: GetNullableFloat(d, "playerX") ?? GetNullableFloat(d, "x"),
                                    TargetZ: GetNullableFloat(d, "playerZ") ?? GetNullableFloat(d, "z"),
                                    SlotIndex: null,
                                    PhaseName: null,
                                    ActionId: GetNullableUInt32(d, "actionId"),
                                    Reason: GetString(d, "mechanicHint") ?? GetString(d, "actionName") ?? GetString(d, "reason") ?? GetString(root, "msg"))));
                            }
                            break;
                    }
                }
            }

            return BuildTimeline();
        }

        private void ReadStart(JsonElement d)
        {
            if (d.TryGetProperty("schemaVersion", out var svProp) && svProp.ValueKind != JsonValueKind.Null)
            {
                var schemaVer = GetInt64(d, "schemaVersion", SupportedCombatLogSchemaVersion);
                if (schemaVer != SupportedCombatLogSchemaVersion)
                {
                    throw new InvalidDataException(
                        $"Unsupported combat-log schema version {schemaVer} (supported: {SupportedCombatLogSchemaVersion}).");
                }
            }

            _territoryId = GetUInt32(d, "territoryId", _territoryId);
            if (d.TryGetProperty("fightId", out var fightIdProp))
            {
                if (fightIdProp.ValueKind == JsonValueKind.String && fightIdProp.GetString() is { Length: > 0 } fk)
                {
                    _fightKey = fk;
                }
                else if (fightIdProp.ValueKind == JsonValueKind.Number && fightIdProp.TryGetInt64(out var numericFightId))
                {
                    _fightId = (int)Math.Clamp(numericFightId, int.MinValue, int.MaxValue);
                    if (fallbackFightKey is null)
                        _fightKey = $"fight_{_fightId}";
                }
            }

            _reportCode = GetString(d, "reportCode") ?? _reportCode;
            var rawEncounterId = GetInt64(d, "encounterId", _encounterId);
            _encounterId = (int)Math.Clamp(rawEncounterId, int.MinValue, int.MaxValue);
            var startModuleKey = GetString(d, "moduleKey");
            if (string.IsNullOrWhiteSpace(startModuleKey))
                startModuleKey = GetString(d, "encounterTimeline");
            if (!string.IsNullOrWhiteSpace(startModuleKey))
                _moduleKeyHint = startModuleKey;
            _dutyName = GetString(d, "dutyName") ?? _dutyName;
            var parsedStartJob = ParseJobId(GetString(d, "jobId"));
            if (parsedStartJob != default)
                _startJobId = parsedStartJob;
            var parsedStartPos = ParsePartyPosition(GetString(d, "partyPosition") ?? GetString(d, "partyPos"));
            if (parsedStartPos != PartyPosition.None)
                _startPartyPos = parsedStartPos;
            var declaredDur = GetInt64(d, "durationMs", 0L);
            if (declaredDur > _durationMs)
                _durationMs = declaredDur;
            var weatherVal = GetUInt32(d, "weatherId", 0u);
            if (weatherVal > 0u)
                _initialWeatherId = (byte)Math.Min(255u, weatherVal);
        }

        private ReplayFightTimeline BuildTimeline()
        {
            _events.Sort(static (a, b) =>
            {
                var cmp = a.AtMs.CompareTo(b.AtMs);
                return cmp != 0 ? cmp : a.Sequence.CompareTo(b.Sequence);
            });

            var hasPlayerActor = false;
            foreach (var b in _actorBuilders.Values)
            {
                if (b.Kind == ReplayEntityKind.Player)
                {
                    hasPlayerActor = true;
                    break;
                }
            }

            // 兼容旧版真机 combat-log-v1（含 combat.start jobId/partyPosition 或 hitsPlayer，但无 frame.actors / 小队 target_seen）。
            if (!hasPlayerActor
                && (_startJobId != default
                    || _startPartyPos != PartyPosition.None
                    || _firstRealPlayerHitTargetId.HasValue
                    || _firstAnyHitTargetId.HasValue))
            {
                var fallbackActorId = _firstRealPlayerHitTargetId ?? _firstAnyHitTargetId ?? 1L;
                var fallbackPos = _startPartyPos != PartyPosition.None ? _startPartyPos : PartyPosition.D1;
                var fallbackJob = _startJobId != default ? _startJobId : DefaultJobForPosition(fallbackPos);

                if (_actorBuilders.TryGetValue(fallbackActorId, out var existingFallback) && !existingFallback.IsLazyStub)
                {
                    fallbackActorId = 1L;
                    while (_actorBuilders.ContainsKey(fallbackActorId) && fallbackActorId < long.MaxValue)
                        fallbackActorId++;
                }

                if (_actorBuilders.TryGetValue(fallbackActorId, out var lazyFallback))
                {
                    lazyFallback.Kind = ReplayEntityKind.Player;
                    lazyFallback.Name = "LocalPlayer";
                    lazyFallback.JobId = fallbackJob;
                    lazyFallback.Role = ResolveJobRole(fallbackJob);
                    lazyFallback.PartyPosition = fallbackPos;
                    lazyFallback.HitboxRadiusYalms = 0.5f;
                    lazyFallback.MaxHp = 100_000u;
                    lazyFallback.InitialTargetable = true;
                    lazyFallback.PresentAtStart = true;
                    lazyFallback.IsLazyStub = false;
                }
                else
                {
                    var fallbackObjId = fallbackActorId > 0L
                        ? unchecked((ulong)fallbackActorId)
                        : _objectIds.Next(ReplayEntityKind.Player);
                    var fallbackBuilder = new ActorTrackBuilder
                    {
                        ActorId = fallbackActorId,
                        ObjectId = fallbackObjId,
                        DataId = 0u,
                        Name = "LocalPlayer",
                        Kind = ReplayEntityKind.Player,
                        JobId = fallbackJob,
                        Role = ResolveJobRole(fallbackJob),
                        PartyPosition = fallbackPos,
                        HitboxRadiusYalms = 0.5f,
                        MaxHp = 100_000u,
                        InitialTargetable = true,
                        SpawnAtMs = 0L,
                        PresentAtStart = true,
                    };

                    if (_pendingWaypoints.Remove(fallbackActorId, out var bufferedPlayerWps) && bufferedPlayerWps.Count > 0)
                    {
                        for (var w = 0; w < bufferedPlayerWps.Count; w++)
                            fallbackBuilder.AddWaypoint(bufferedPlayerWps[w]);
                    }
                    else
                    {
                        ReplayActorWaypoint? seedWp = null;
                        foreach (var b in _actorBuilders.Values)
                        {
                            if (b.Kind == ReplayEntityKind.Boss && b.Waypoints.Count > 0)
                            {
                                seedWp = b.Waypoints[0];
                                break;
                            }
                        }
                        if (seedWp is null)
                        {
                            foreach (var b in _actorBuilders.Values)
                            {
                                if (b.Waypoints.Count > 0)
                                {
                                    seedWp = b.Waypoints[0];
                                    break;
                                }
                            }
                        }
                        if (seedWp is { } wp)
                            fallbackBuilder.AddWaypoint(new ReplayActorWaypoint(0L, wp.X, wp.Z, wp.FacingRad, true));
                    }

                    _actorBuilders[fallbackActorId] = fallbackBuilder;
                }
            }

            var tracks = _actorBuilders.Values
                .OrderBy(b => b.Kind)
                .ThenBy(b => (int)b.PartyPosition)
                .ThenBy(b => b.ActorId)
                .Select(b => b.Build())
                .ToArray();

            ReplayRecordedLiveDecision[] liveDecisions;
            if (_recordedLiveDecisions.Count == 0)
            {
                liveDecisions = [];
            }
            else
            {
                _recordedLiveDecisions.Sort(static (a, b) =>
                {
                    var cmp = a.Decision.ElapsedMs.CompareTo(b.Decision.ElapsedMs);
                    return cmp != 0 ? cmp : a.Sequence.CompareTo(b.Sequence);
                });
                liveDecisions = new ReplayRecordedLiveDecision[_recordedLiveDecisions.Count];
                for (var i = 0; i < _recordedLiveDecisions.Count; i++)
                    liveDecisions[i] = _recordedLiveDecisions[i].Decision;
            }

            return new ReplayFightTimeline
            {
                SourceKind = ReplayInputSourceKind.CombatLogV1,
                FightKey = _fightKey,
                ReportCode = _reportCode,
                FightId = _fightId,
                EncounterId = _encounterId,
                TerritoryId = _territoryId,
                ModuleKeyHint = _moduleKeyHint,
                DutyName = _dutyName,
                DurationMs = _durationMs,
                RecordedPhaseStartMs = _phaseStarts.Where(t => t < _durationMs).ToArray(),
                InitialWeatherId = _initialWeatherId,
                Actors = tracks,
                Events = _events,
                HitRules = _hitRules,
                RecordedLiveDecisions = liveDecisions,
            };
        }
    }
}
