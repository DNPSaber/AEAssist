namespace AEAssist4.CombatReplay.Engine;

/// <summary>Collects frame traces and finalizes replay metrics.</summary>
public sealed partial class TriEngineReplayRunner
{
    private sealed partial class ReplaySession
    {
        private List<TriReplayFrameSnapshot>? _traceFrames;
        private readonly List<GanttBarItem> _bossTrackBars = new(64);
        private readonly List<GanttBarItem> _timelineBars = new(32);
        private readonly List<GanttBarItem> _substituteCastBars = new(256);

        private long _tickIndex;
        private bool _wipedEarly;
        private long? _wipedAtMs;

        private void CaptureTrace(ref Frame frame)
        {
            if (_traceFrames is not null && frame.TraceActors is not null)
            {
                var traceHazards = new List<ReplayHazardTraceItem>(_previousHazards.Count);
                for (var h = 0; h < _previousHazards.Count; h++)
                {
                    var hz = _previousHazards[h].Primitive;
                    traceHazards.Add(new ReplayHazardTraceItem(hz.Id, hz.Kind.ToString(), hz.Origin.X, hz.Origin.Y, hz.Param1, hz.Param2, hz.FacingRadians));
                }

                _traceFrames.Add(new TriReplayFrameSnapshot
                {
                    AtMs = frame.ElapsedMs,
                    PhaseId = _encounterHost.ActiveDutyKey,
                    ClientX = _playerPos.X,
                    ClientZ = _playerPos.Z,
                    ClientFacingRad = _playerFacing,
                    ServerX = frame.ServerNowXZ.X,
                    ServerZ = frame.ServerNowXZ.Y,
                    GhostX = frame.GhostXZ.X,
                    GhostZ = frame.GhostXZ.Y,
                    GhostFacingRad = frame.GhostFacing,
                    MoveTargetX = frame.MoveTargetX,
                    MoveTargetZ = frame.MoveTargetZ,
                    SprintActive = _sprintBuffRemSec > 0f,
                    KnockbackImmune = frame.PlayerKbImmune,
                    Actors = frame.TraceActors,
                    Hazards = traceHazards,
                });
            }
        }

        private TriEngineReplayReport BuildReport()
        {
            foreach (var ph in _tape.PhaseTransitions)
                _bossTrackBars.Add(new GanttBarItem(ph.AtMs, ph.AtMs + 2_000L, ph.Label, (uint)ph.PhaseId, "phase", true));

            var raidBuffBars = _filteredRaidBuffs
                .Select(static w => new GanttBarItem(w.StartMs, w.EndMs, $"{w.SourcePartyPosition}:{w.Name}", w.StatusId, "raid-buff", true))
                .ToList();

            var ghostBars = _substitution.Ghost.CastEvents
                .Select(static c => new GanttBarItem(c.AtMs, c.AtMs + 1_200L, c.Label ?? $"#{c.ActionId}", c.ActionId, "ghost-cast", c.InRaidBuff))
                .ToList();

            var activeSec = Math.Max(0.1, (_wipedAtMs ?? _totalDurationMs) * 0.001);
            var totalActions = _world.UseTargetLog.Count;
            var inBuffRatio = totalActions > 0 ? (double)_actionsInRaidBuff / totalActions : 0.0;
            var activeGcdMs = _committedGcdActiveMs + _unsettledCastTargetableMs;
            var actualGcdUptime = _bossTargetableSec > 0.0
                ? Math.Clamp(activeGcdMs / (_bossTargetableSec * 1000.0), 0.0, 1.0)
                : 0.0;
            var hazardActiveFrameRatio = _totalFrames > 0
                ? Math.Clamp((double)_hazardActiveFrames / _totalFrames, 0.0, 1.0)
                : 0.0;
            var stationaryTimeRatio = _totalFrames > 0 ? (double)_stationaryFrames / _totalFrames : 1.0;
            var leyLinesHasteEff = _leyLines.TotalActiveMs > 0
                ? Math.Clamp((double)_leyLines.TotalHasteInCircleMs / _leyLines.TotalActiveMs, 0.0, 1.0)
                : 1.0;
            var totalCastMoveEvents = _slidecastSteps + _world.MoveInterruptedCastCount;
            var slidecastCoverageRatio = totalCastMoveEvents > 0
                ? (double)_slidecastSteps / totalCastMoveEvents
                : 1.0;

            var (scorecard, ghostDiff) = _adjudicator.Finalize(
                _substitution,
                activeDurationSec: activeSec,
                bossTargetableSec: _bossTargetableSec,
                totalActionsUsed: totalActions,
                totalGcdCount: _realGcdCount,
                totalBasePotency: _world.TotalPotency,
                totalWeightedPotency: _customWeightedPotency,
                castInterrupts: _world.MoveInterruptedCastCount,
                positionalHitRate: _world.PositionalHitRate,
                outOfRangeFailures: _world.OutOfRangeFailureCount,
                outOfRangeLossMs: _outOfRangeLossMs,
                displacementActionsApplied: _displacementActionsApplied,
                totalMoveDistanceYalms: _totalMoveDistance,
                sprintActivations: _sprintActivations,
                actionsInRaidBuffRatio: inBuffRatio,
                actualGcdUptime: actualGcdUptime,
                unforcedCastInterrupts: _world.UnforcedMoveInterruptedCastCount,
                wastedDisplacements: _wastedDisplacements,
                stationaryTimeRatio: stationaryTimeRatio,
                leyLinesSpatialHasteEfficiency: leyLinesHasteEff,
                slidecastCoverageRatio: slidecastCoverageRatio);

            scorecard = scorecard with
            {
                HazardActiveFrameRatio = hazardActiveFrameRatio,
                HarnessSuppressedMoveFrames = _harnessSuppressedMoveFrames,
            };

            var effectiveModuleKey = !string.IsNullOrWhiteSpace(_encounterHost.ActiveDutyKey)
                ? _encounterHost.ActiveDutyKey
                : (!string.IsNullOrWhiteSpace(_canonicalDutyKey)
                   && !string.Equals(_canonicalDutyKey, "auto", StringComparison.OrdinalIgnoreCase)
                    ? _canonicalDutyKey
                    : _resolvedModuleKey);
            var effectiveEncounterKey = !string.IsNullOrWhiteSpace(_tape.EncounterKey)
                && !string.Equals(_tape.EncounterKey, "unknown", StringComparison.OrdinalIgnoreCase)
                ? _tape.EncounterKey
                : (!string.IsNullOrWhiteSpace(effectiveModuleKey)
                   && !string.Equals(effectiveModuleKey, "auto", StringComparison.OrdinalIgnoreCase)
                   && !string.Equals(effectiveModuleKey, "unknown", StringComparison.OrdinalIgnoreCase)
                    ? effectiveModuleKey
                    : (!string.IsNullOrWhiteSpace(_timeline.ModuleKeyHint)
                        ? _timeline.ModuleKeyHint.Trim()
                        : _tape.EncounterKey));

            var naturalPositionalHits = Math.Max(0, _world.PositionalHits - _world.PositionalTrueNorthSaves);
            var fourAxisReport = _fourAxis.FinalizeReport(
                fightKey: _timeline.FightKey,
                encounterKey: effectiveEncounterKey,
                perspectiveJob: _subJob.ToString(),
                strategyPresetId: _effectivePresetId,
                durationMsOverride: _wipedAtMs ?? _totalDurationMs,
                bossTargetableMsOverride: (long)Math.Round(_bossTargetableSec * 1000.0),
                activeGcdMsOverride: (long)Math.Round(activeGcdMs),
                totalGcdCountOverride: _realGcdCount,
                totalCastInterruptsOverride: _world.MoveInterruptedCastCount,
                involuntaryCastInterruptsOverride: _world.MoveInterruptedCastCount,
                unforcedCastInterruptsOverride: _world.UnforcedMoveInterruptedCastCount,
                positionalAttemptsOverride: _world.PositionalAttempts,
                positionalNaturalHitsOverride: naturalPositionalHits,
                positionalTrueNorthSavesOverride: _world.PositionalTrueNorthSaves);

            _wallSw.Stop();

            var publishDiag = _combatService.Snapshot.PublishDiagnostics;
            if (publishDiag.SkippedEnemyListFault > 0 || publishDiag.PublishedFrames == 0)
            {
                Console.Error.WriteLine(
                    $"[CombatReplay] Warning: frame publishing fault on '{_timeline.FightKey}' " +
                    $"(published={publishDiag.PublishedFrames}, skipped={publishDiag.SkippedFrames}, " +
                    $"skippedEnemyListFault={publishDiag.SkippedEnemyListFault}).");
            }

            return new TriEngineReplayReport
            {
                FightKey = _timeline.FightKey,
                EncounterKey = effectiveEncounterKey,
                ModuleKey = effectiveModuleKey,
                StrategyPresetId = _effectivePresetId,
                WaymarkSource = _waymarkSource,
                HasWaymarks = _hasActiveWaymarks,
                Calibration = _tape.Calibration,
                Fidelity = _tape.Fidelity,
                Substitution = _substitution,
                PublishedFrames = publishDiag.PublishedFrames,
                SkippedFrames = publishDiag.SkippedFrames,
                AcrLoaded = _acrLoaded,
                LoadedRotationId = _loadedRotationId,
                TimelineLoaded = _timelineLoaded,
                TimelineScriptLoaded = _timelineScriptLoaded,
                TimelineScriptTripped = _timelineScriptTripped,
                WipedEarly = _wipedEarly,
                WipedAtMs = _wipedAtMs,
                ElapsedWallMs = _wallSw.ElapsedMilliseconds,
                Scorecard = scorecard,
                GhostComparison = ghostDiff,
                Anomalies = _adjudicator.Anomalies,
                HitEvents = _adjudicator.HitEvents,
                Gantt = new GanttTimelineTrackData
                {
                    BossTrack = _bossTrackBars,
                    RaidBuffTrack = raidBuffBars,
                    TimelineCommandTrack = _timelineBars,
                    SubstituteCastTrack = _substituteCastBars,
                    GhostCastTrack = ghostBars,
                },
                Frames = _traceFrames ?? [],
                FourAxisReport = fourAxisReport,
                LiveParity = _liveParityComparator?.ComputeSummary(_timeline.RecordedLiveDecisions),
                CoopBreakdown = new CoopViolationBreakdown(
                    _coopAdjudicator.TowerViolations,
                    _coopAdjudicator.StackViolations,
                    _coopAdjudicator.SpreadViolations,
                    _coopAdjudicator.TetherViolations,
                    _coopAdjudicator.DeathwallViolations),
            };
        }
    }
}
