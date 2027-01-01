using AEAssist4.CombatRoutine.Contracts;

namespace AEAssist4.CombatReplay;

/// <summary>Resolves actor instances and normalizes FFLogs events.</summary>
public static partial class ReplayInputLoader
{
    private sealed partial class FflogsReader
    {
        private long ResolveEffectiveActorId(long baseId, long? rawInstance)
        {
            var inst = rawInstance ?? 0L;
            if (inst <= 1L)
                return baseId;

            if (!_actorBuilders.TryGetValue(baseId, out var baseBuilder))
                return baseId;

            if (baseBuilder.Kind == ReplayEntityKind.Player)
                return baseId;

            var key = (baseId, inst);
            if (_instanceActorIds.TryGetValue(key, out var existingId))
                return existingId;

            while (_actorBuilders.ContainsKey(_nextInstanceActorId) && _nextInstanceActorId > long.MinValue)
                _nextInstanceActorId--;
            var syntheticId = _nextInstanceActorId;
            if (_nextInstanceActorId > long.MinValue)
                _nextInstanceActorId--;

            _actorBuilders[syntheticId] = new ActorTrackBuilder
            {
                ActorId = syntheticId,
                ObjectId = _objectIds.Next(baseBuilder.Kind),
                DataId = baseBuilder.DataId,
                Name = $"{baseBuilder.Name} #{inst}",
                Kind = baseBuilder.Kind,
                JobId = baseBuilder.JobId,
                Role = baseBuilder.Role,
                PartyPosition = PartyPosition.None,
                HitboxRadiusYalms = baseBuilder.HitboxRadiusYalms,
                MaxHp = baseBuilder.MaxHp,
                InitialTargetable = baseBuilder.InitialTargetable,
                SpawnAtMs = 0L,
            };
            _instanceActorIds[key] = syntheticId;
            _baseActorIdByEffectiveId[syntheticId] = baseId;

            if (_friendlyExcludedActorIds.Contains(baseId))
                _friendlyExcludedActorIds.Add(syntheticId);

            return syntheticId;
        }

        private void ReadCombatEvents()
        {
            _timelineEvents = new List<ReplayTimelineEvent>(_sortedFflogs.Count + _augmentEvents.Count);
            _maxEventMs = Math.Max(0L, bundle.DurationMs);
            _hasInitialWeather = false;

            _facingScale = DetectFacingScale(_sortedFflogs);

            for (var i = 0; i < _sortedFflogs.Count; i++)
            {
                var e = _sortedFflogs[i];
                var atMs = Math.Max(0L, SaturatingSubtract(e.Timestamp, _startTime));
                if (atMs > _maxEventMs)
                    _maxEventMs = atMs;

                var effSourceId = e.SourceId is { } rawSrcId ? ResolveEffectiveActorId(rawSrcId, e.SourceInstance) : (long?)null;
                var effTargetId = e.TargetId is { } rawTgtId ? ResolveEffectiveActorId(rawTgtId, e.TargetInstance) : (long?)null;

                if (effSourceId is { } obsSrcId && _actorBuilders.TryGetValue(obsSrcId, out var obsSrc))
                    obsSrc.RecordObserved(atMs);
                if (effTargetId is { } obsTgtId && _actorBuilders.TryGetValue(obsTgtId, out var obsTgt))
                    obsTgt.RecordObserved(atMs);

                // 更新来源/目标血量与位置轨迹点。
                var scaledX = SanitizeFiniteScaled(e.ResolvedX, _coordScale);
                var scaledZ = SanitizeFiniteScaled(e.ResolvedPlaneZ, _coordScale);
                var facingRad = NormalizeFacing(e.ResolvedFacing, _facingScale);

                if (effSourceId is { } srcId && _actorBuilders.TryGetValue(srcId, out var srcBuilder))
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

                if (effTargetId is { } tgtId && _actorBuilders.TryGetValue(tgtId, out var tgtBuilder))
                {
                    if (e.ResolvedTargetMaxHp is > 0 and var tgtMaxHp)
                        tgtBuilder.MaxHp = (uint)Math.Min(uint.MaxValue, tgtMaxHp);
                    var scaledTx = SanitizeFiniteScaled(e.TargetResources?.X, _coordScale);
                    var scaledTy = SanitizeFiniteScaled(e.TargetResources?.Y, _coordScale);
                    if (scaledTx.HasValue && scaledTy.HasValue)
                    {
                        tgtBuilder.AddWaypoint(new ReplayActorWaypoint(
                            atMs,
                            scaledTx.Value,
                            scaledTy.Value,
                            NormalizeFacing(e.TargetResources!.Facing, _facingScale) ?? tgtBuilder.LastFacing,
                            tgtBuilder.LastTargetable,
                            e.ResolvedTargetHp));
                    }
                }

                var typeSpan = (e.Type ?? string.Empty).AsSpan().Trim();
                if (EqualsIgnoreCase(typeSpan, "weather") || EqualsIgnoreCase(typeSpan, "weatherchange") || e.WeatherId is > 0)
                {
                    var weather = e.WeatherId ?? (byte)Math.Clamp(e.ResolvedAbilityId, 1u, 255u);
                    if (atMs == 0L && !_hasInitialWeather)
                    {
                        _initialWeatherId = weather;
                        _hasInitialWeather = true;
                    }

                    _timelineEvents.Add(WithHp(new ReplayTimelineEvent
                    {
                        Sequence = ++_seq,
                        AtMs = atMs,
                        Kind = ReplayTimelineEventKind.WeatherChanged,
                        SourceActorId = effSourceId ?? 0L,
                        AuxValue = weather,
                    }, e));
                    continue;
                }

                var srcDataId = effSourceId is { } sId && _actorBuilders.TryGetValue(sId, out var sb) ? sb.DataId : 0u;
                var isBeginCast = EqualsIgnoreCase(typeSpan, "begincast");
                var isCast = EqualsIgnoreCase(typeSpan, "cast");
                var isDamage = EqualsIgnoreCase(typeSpan, "damage");
                var isCalcDamage = EqualsIgnoreCase(typeSpan, "calculateddamage");
                var isHeal = EqualsIgnoreCase(typeSpan, "heal");
                var isApplyBuff = EqualsIgnoreCase(typeSpan, "applybuff") || EqualsIgnoreCase(typeSpan, "applybuffstack");
                if (isBeginCast || isCast || isDamage)
                {
                    if (effSourceId is { } caSrcId && _actorBuilders.TryGetValue(caSrcId, out var caSrc))
                        caSrc.RecordCombatAction(atMs);
                    if (effTargetId is { } caTgtId && _actorBuilders.TryGetValue(caTgtId, out var caTgt))
                        caTgt.RecordCombatAction(atMs);
                }

                if (effSourceId is { } relSrcId && effTargetId is { } relTgtId
                    && _actorBuilders.TryGetValue(relSrcId, out var relSrc)
                    && _actorBuilders.TryGetValue(relTgtId, out var relTgt))
                {
                    if (isDamage || isCalcDamage)
                    {
                        if (relSrc.Kind == ReplayEntityKind.Player && relTgt.Kind == ReplayEntityKind.Helper)
                        {
                            relTgt.TookPlayerDamage = true;
                            _fightHasPlayerDamageEvents = true;
                        }
                        else if (relSrc.Kind == ReplayEntityKind.Helper && relTgt.Kind == ReplayEntityKind.Player)
                        {
                            relSrc.DealtDamageToPlayer = true;
                        }
                        else if (relSrc.Kind != ReplayEntityKind.Player && relTgt.Kind == ReplayEntityKind.Helper)
                        {
                            relTgt.TookNpcDamage = true;
                        }
                        else if (relSrc.Kind == ReplayEntityKind.Player && relTgt.Kind == ReplayEntityKind.Boss)
                        {
                            _fightHasPlayerDamageEvents = true;
                        }
                    }
                    else if ((isHeal || isApplyBuff) && relSrc.Kind == ReplayEntityKind.Player && relTgt.Kind == ReplayEntityKind.Helper)
                    {
                        relTgt.ReceivedPlayerHealOrBuff = true;
                    }
                    else if ((isBeginCast || isCast) && relSrc.Kind == ReplayEntityKind.Helper && relTgt.Kind == ReplayEntityKind.Player)
                    {
                        relSrc.CastHostileAtPlayer = true;
                    }
                }

                var isExcludedAllianceSrc = _excludedAlliancePlayerIds is not null
                    && effSourceId is { } exSrcId
                    && _excludedAlliancePlayerIds.Contains(exSrcId);
                var isExcludedAllianceTgt = _excludedAlliancePlayerIds is not null
                    && effTargetId is { } exTgtId
                    && _excludedAlliancePlayerIds.Contains(exTgtId);

                if (isBeginCast)
                {
                    if (e.ResolvedAbilityId != 0u && !(effSourceId is { } bcSrc && _friendlyExcludedActorIds.Contains(bcSrc)))
                    {
                        _timelineEvents.Add(WithHp(new ReplayTimelineEvent
                        {
                            Sequence = ++_seq,
                            AtMs = atMs,
                            Kind = ReplayTimelineEventKind.CastStarted,
                            SourceActorId = effSourceId ?? 0L,
                            TargetActorId = isExcludedAllianceTgt ? null : effTargetId,
                            SourceDataId = srcDataId,
                            ActionId = e.ResolvedAbilityId,
                            X = scaledX,
                            Z = scaledZ,
                            FacingRad = facingRad,
                            CastDurationMs = e.Duration is > 0 ? e.Duration : 3_000L,
                            Label = e.ResolvedAbilityName,
                        }, e));
                    }
                }
                else if (isCast)
                {
                    if (e.ResolvedAbilityId != 0u && !(effSourceId is { } cSrc && _friendlyExcludedActorIds.Contains(cSrc)))
                    {
                        _timelineEvents.Add(WithHp(new ReplayTimelineEvent
                        {
                            Sequence = ++_seq,
                            AtMs = atMs,
                            Kind = ReplayTimelineEventKind.ActionEffect,
                            SourceActorId = effSourceId ?? 0L,
                            TargetActorId = isExcludedAllianceTgt ? null : effTargetId,
                            SourceDataId = srcDataId,
                            ActionId = e.ResolvedAbilityId,
                            AuxValue = e.ResolvedExtraAbilityId,
                            X = scaledX,
                            Z = scaledZ,
                            FacingRad = facingRad,
                            Label = e.ResolvedAbilityName,
                        }, e));
                    }
                }
                else if (EqualsIgnoreCase(typeSpan, "applybuff")
                    || EqualsIgnoreCase(typeSpan, "applydebuff")
                    || EqualsIgnoreCase(typeSpan, "applybuffstack")
                    || EqualsIgnoreCase(typeSpan, "applydebuffstack"))
                {
                    if (e.ResolvedAbilityId != 0u && !isExcludedAllianceSrc && !isExcludedAllianceTgt)
                    {
                        _timelineEvents.Add(WithHp(new ReplayTimelineEvent
                        {
                            Sequence = ++_seq,
                            AtMs = atMs,
                            Kind = ReplayTimelineEventKind.StatusApplied,
                            SourceActorId = effSourceId ?? 0L,
                            TargetActorId = effTargetId ?? effSourceId,
                            SourceDataId = srcDataId,
                            ActionId = NormalizeFflogsStatusId(e.ResolvedAbilityId),
                            AuxValue = e.Stack is > 0 ? e.Stack.Value : 1u,
                            DurationMs = e.Duration is > 0 ? e.Duration : 15_000L,
                            Label = e.ResolvedAbilityName,
                        }, e));
                    }
                }
                else if (EqualsIgnoreCase(typeSpan, "removebuff") || EqualsIgnoreCase(typeSpan, "removedebuff"))
                {
                    if (e.ResolvedAbilityId != 0u && !isExcludedAllianceSrc && !isExcludedAllianceTgt)
                    {
                        _timelineEvents.Add(WithHp(new ReplayTimelineEvent
                        {
                            Sequence = ++_seq,
                            AtMs = atMs,
                            Kind = ReplayTimelineEventKind.StatusRemoved,
                            SourceActorId = effSourceId ?? 0L,
                            TargetActorId = effTargetId ?? effSourceId,
                            SourceDataId = srcDataId,
                            ActionId = NormalizeFflogsStatusId(e.ResolvedAbilityId),
                            Label = e.ResolvedAbilityName,
                        }, e));
                    }
                }
                else if (isDamage)
                {
                    if (e.ResolvedAbilityId != 0u && !isExcludedAllianceSrc && !isExcludedAllianceTgt)
                    {
                        _timelineEvents.Add(WithHp(new ReplayTimelineEvent
                        {
                            Sequence = ++_seq,
                            AtMs = atMs,
                            Kind = ReplayTimelineEventKind.Damage,
                            SourceActorId = effSourceId ?? 0L,
                            TargetActorId = effTargetId,
                            SourceDataId = srcDataId,
                            ActionId = e.ResolvedAbilityId,
                            Amount = e.Amount ?? 0L,
                            X = scaledX,
                            Z = scaledZ,
                            Label = e.ResolvedAbilityName,
                        }, e));
                    }
                }
                else if (EqualsIgnoreCase(typeSpan, "death"))
                {
                    if (!isExcludedAllianceSrc && !isExcludedAllianceTgt)
                    {
                        if (effTargetId is { } deadId && _actorBuilders.TryGetValue(deadId, out var deadActor))
                            deadActor.DeathAtMs ??= atMs;

                        _timelineEvents.Add(WithHp(new ReplayTimelineEvent
                        {
                            Sequence = ++_seq,
                            AtMs = atMs,
                            Kind = ReplayTimelineEventKind.Death,
                            SourceActorId = effSourceId ?? 0L,
                            TargetActorId = effTargetId ?? effSourceId,
                            SourceDataId = srcDataId,
                            ActionId = e.ResolvedAbilityId,
                        }, e));
                    }
                }
                else if (EqualsIgnoreCase(typeSpan, "targetabilityupdate"))
                {
                    var isTargetable = (e.Targetable ?? 1L) != 0L;
                    if (effTargetId is { } targId && _actorBuilders.TryGetValue(targId, out var targActor))
                    {
                        targActor.RecordTargetabilityUpdate(atMs, isTargetable);
                        if (targActor.TryGetLatestWaypointAtOrBefore(atMs, out var prevWp))
                            targActor.AddWaypoint(prevWp with { AtMs = atMs, IsTargetable = isTargetable });
                    }

                    _timelineEvents.Add(WithHp(new ReplayTimelineEvent
                    {
                        Sequence = ++_seq,
                        AtMs = atMs,
                        Kind = ReplayTimelineEventKind.TargetabilityChanged,
                        SourceActorId = effSourceId ?? 0L,
                        TargetActorId = effTargetId,
                        AuxValue = isTargetable ? 1u : 0u,
                    }, e));
                }
                else if (EqualsIgnoreCase(typeSpan, "headmarker"))
                {
                    var markerId = e.MarkerId ?? e.ResolvedAbilityId;
                    if (markerId != 0u && !isExcludedAllianceSrc && !isExcludedAllianceTgt)
                    {
                        // FFLogs v2 headmarker 事件将被点名玩家放在 sourceID（targetID 常为 -1）；sourceID<=0 时回退至有效 targetID。
                        var headmarkerTargetId = effSourceId is > 0 ? effSourceId : (effTargetId is > 0 ? effTargetId : null);
                        _timelineEvents.Add(WithHp(new ReplayTimelineEvent
                        {
                            Sequence = ++_seq,
                            AtMs = atMs,
                            Kind = ReplayTimelineEventKind.Headmarker,
                            SourceActorId = effSourceId ?? 0L,
                            TargetActorId = headmarkerTargetId,
                            SourceDataId = srcDataId,
                            ActionId = markerId,
                            AuxValue = markerId,
                            X = scaledX,
                            Z = scaledZ,
                            FacingRad = facingRad,
                            Label = e.ResolvedAbilityName,
                        }, e));
                    }
                }
                else if (EqualsIgnoreCase(typeSpan, "tether"))
                {
                    if (!isExcludedAllianceSrc && !isExcludedAllianceTgt)
                    {
                        _timelineEvents.Add(WithHp(new ReplayTimelineEvent
                        {
                            Sequence = ++_seq,
                            AtMs = atMs,
                            Kind = ReplayTimelineEventKind.Tether,
                            SourceActorId = effSourceId ?? 0L,
                            TargetActorId = effTargetId,
                            SourceDataId = srcDataId,
                            ActionId = e.ResolvedAbilityId,
                            AuxValue = e.TetherId ?? e.ResolvedExtraAbilityId,
                            X = scaledX,
                            Z = scaledZ,
                            FacingRad = facingRad,
                            Label = e.ResolvedAbilityName,
                        }, e));
                    }
                }
            }
        }

        private void ReadAugment()
        {
            // 合并增补客户端私有事件（MapEffect / Headmarker / Tether / NpcYell / EventObjSpawn 等）。
            for (var i = 0; i < _augmentEvents.Count; i++)
            {
                var ae = _augmentEvents[i];
                if (ae is null)
                    continue;

                var atMs = Math.Max(0L, ae.AtMs);
                if (atMs > _maxEventMs)
                    _maxEventMs = atMs;

                var aeX = SanitizeFinite(ae.X);
                var aeZ = SanitizeFinite(ae.Z);
                var aeFacing = SanitizeFinite(ae.Facing);

                var kindSpan = (ae.Kind ?? string.Empty).AsSpan().Trim();
                if (EqualsIgnoreCase(kindSpan, "actormove"))
                {
                    if (_actorBuilders.TryGetValue(ae.SourceActorId, out var moved) && aeX.HasValue && aeZ.HasValue)
                    {
                        moved.AddWaypoint(new ReplayActorWaypoint(
                            atMs,
                            aeX.Value,
                            aeZ.Value,
                            aeFacing ?? moved.LastFacing,
                            moved.LastTargetable));
                    }
                    continue;
                }

                if (EqualsIgnoreCase(kindSpan, "eventobjspawn"))
                {
                    if (!_actorBuilders.TryGetValue(ae.SourceActorId, out var eo))
                    {
                        eo = new ActorTrackBuilder
                        {
                            ActorId = ae.SourceActorId,
                            ObjectId = _objectIds.Next(ReplayEntityKind.EventObj),
                            DataId = ae.SourceDataId != 0u ? ae.SourceDataId : ae.ActionOrIconId,
                            Name = string.IsNullOrWhiteSpace(ae.Label) ? $"EventObj_{ae.SourceActorId}" : ae.Label!,
                            Kind = ReplayEntityKind.EventObj,
                            HitboxRadiusYalms = 1.5f,
                            MaxHp = 0u,
                            InitialTargetable = false,
                            SpawnAtMs = atMs,
                        };
                        _actorBuilders[ae.SourceActorId] = eo;
                    }
                    else
                    {
                        eo.SpawnAtMs = Math.Min(eo.SpawnAtMs, atMs);
                    }

                    if (aeX.HasValue && aeZ.HasValue)
                        eo.AddWaypoint(new ReplayActorWaypoint(atMs, aeX.Value, aeZ.Value, aeFacing ?? 0f, IsTargetable: false));
                }
                else if (EqualsIgnoreCase(kindSpan, "eventobjdespawn"))
                {
                    if (_actorBuilders.TryGetValue(ae.SourceActorId, out var eo))
                        eo.DespawnAtMs = atMs;
                }
                else if (aeX.HasValue && aeZ.HasValue && _actorBuilders.TryGetValue(ae.SourceActorId, out var srcMoved))
                {
                    srcMoved.AddWaypoint(new ReplayActorWaypoint(
                        atMs,
                        aeX.Value,
                        aeZ.Value,
                        aeFacing ?? srcMoved.LastFacing,
                        srcMoved.LastTargetable));
                }

                if (_actorBuilders.TryGetValue(ae.SourceActorId, out var augSrc))
                    augSrc.RecordObserved(atMs);
                if (ae.TargetActorId is { } augTgtId && _actorBuilders.TryGetValue(augTgtId, out var augTgt))
                    augTgt.RecordObserved(atMs);

                if (TryParseTimelineEventKind(kindSpan) is not { } parsedKind)
                    continue;

                var dataId = ae.SourceDataId != 0u
                    ? ae.SourceDataId
                    : (_actorBuilders.TryGetValue(ae.SourceActorId, out var b) ? b.DataId : 0u);

                _timelineEvents.Add(new ReplayTimelineEvent
                {
                    Sequence = ++_seq,
                    AtMs = atMs,
                    Kind = parsedKind,
                    SourceActorId = ae.SourceActorId,
                    TargetActorId = ae.TargetActorId,
                    SourceDataId = dataId,
                    ActionId = ae.ActionOrIconId,
                    AuxValue = ae.AuxValue,
                    X = aeX,
                    Z = aeZ,
                    FacingRad = aeFacing,
                    CastDurationMs = ae.CastDurationMs,
                    DurationMs = ae.DurationMs,
                    MapEffectIndex = ae.MapEffectIndex,
                    MapEffectState = ae.MapEffectState,
                    IsUnavoidable = ae.IsUnavoidable,
                    Label = ae.Label,
                });
            }

            _timelineEvents.Sort(static (a, b) =>
            {
                var cmp = a.AtMs.CompareTo(b.AtMs);
                return cmp != 0 ? cmp : a.Sequence.CompareTo(b.Sequence);
            });
        }
    }
}
