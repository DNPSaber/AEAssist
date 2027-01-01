using System.Numerics;
using AEAssist4.CombatReplay.Adjudication;
using AEAssist4.CombatReplay.Evaluation;
using AEAssist4.CombatRoutine.Contracts;

namespace AEAssist4.CombatReplay.Engine;

/// <summary>Applies movement physics and records live parity and uptime.</summary>
public sealed partial class TriEngineReplayRunner
{
    private sealed partial class ReplaySession
    {
        private LiveParityComparator? _liveParityComparator;

        private double _totalMoveDistance;
        private double _bossTargetableSec;
        private long _outOfRangeLossMs;

        private long _stationaryFrames;
        private long _totalFrames;
        private long _hazardActiveFrames;
        private long _harnessSuppressedMoveFrames;
        private int _lastCancelledCastCount;
        private int _lastInterruptCountForUptime;
        private int _lastUseTargetLogForUptime;
        private double _unsettledCastTargetableMs;
        private double _committedGcdActiveMs;
        private long _slidecastSteps;

        private void ApplyMovement(ref Frame frame)
        {
            // (e) 由单一宿主 DI 的 MovementService + MovementArbiter + MockMemApiMovement 独占步进；
            // 此处仅施加机制物理（击退/滑冰/强移）、执行多人协作裁决、记录危险快照与真机一致度对照。
            frame.MoveTargetX = null;
            frame.MoveTargetZ = null;
            var isEmergencyInterrupt = false;
            if (_options.EnableTrust)
            {
                if (_perceptionSink is not null)
                {
                    if (_perceptionSink.HasArenaBounds && !_perceptionSink.ArenaBounds.IsUnbounded)
                    {
                        var arenaBounds = _perceptionSink.ArenaBounds;
                        var arenaCenter = arenaBounds.Center;
                        var currentPlayerXZ = new Vector2(_playerPos.X, _playerPos.Z);
                        if (_hasPrevArenaBounds
                            && TryResolveDisjointArenaTeleportDestination(
                                _prevArenaCenterXZ,
                                currentPlayerXZ,
                                frame.GhostXZ,
                                in arenaBounds,
                                frame.NowSec,
                                out var disjointTeleportXZ))
                        {
                            ApplyServerForcedArenaTeleport(
                                disjointTeleportXZ,
                                frame.GhostFacing,
                                _simNowMs,
                                frame.NowSec,
                                _world,
                                _mockMovement,
                                _quantizer,
                                _coopAdjudicator,
                                ref _playerPos,
                                ref _playerFacing);
                            _hasPendingArenaTeleport = false;
                        }
                        else
                        {
                            if (_hasPrevArenaBounds && Vector2.Distance(_prevArenaCenterXZ, arenaCenter) > ArenaCenterRelocationEpsilonYalms)
                                _hasPendingArenaTeleport = true;

                            if (_hasPendingArenaTeleport)
                            {
                                if (ShouldSyncArenaBoundsTeleport(currentPlayerXZ, frame.GhostXZ, in arenaBounds))
                                {
                                    ApplyServerForcedArenaTeleport(
                                        frame.GhostXZ,
                                        frame.GhostFacing,
                                        _simNowMs,
                                        frame.NowSec,
                                        _world,
                                        _mockMovement,
                                        _quantizer,
                                        _coopAdjudicator,
                                        ref _playerPos,
                                        ref _playerFacing);
                                    _hasPendingArenaTeleport = false;
                                }
                                else if (Vector2.Distance(currentPlayerXZ, arenaCenter) <= ServerArenaTeleportThresholdYalms)
                                {
                                    _hasPendingArenaTeleport = false;
                                }
                            }
                        }

                        _hasPrevArenaBounds = true;
                        _prevArenaCenterXZ = arenaCenter;
                    }
                    else
                    {
                        _hasPrevArenaBounds = false;
                        _hasPendingArenaTeleport = false;
                    }

                    var physXZ = new Vector2(_playerPos.X, _playerPos.Z);
                    if (_physicsSim.TryApplyKnockbackAndSlide(frame.NowSec, _stepSec, frame.PlayerKbImmune, _perceptionSink, ref physXZ, out _))
                    {
                        var kbDist = Vector2.Distance(new Vector2(_playerPos.X, _playerPos.Z), physXZ);
                        _playerPos = new Vector3(physXZ.X, _playerPos.Y, physXZ.Y);
                        _totalMoveDistance += kbDist;
                        _mockMovement?.Stop();
                        _world.SetPlayer(_world.Player with { PositionYalms = _playerPos });
                        _quantizer.RecordClientSample(_simNowMs, physXZ, _playerFacing, isMoving: false, forceExplicitTeleport: true);
                    }

                    var coopServerPosXZ = _quantizer.GetServerStateAt(_simNowMs).PositionXZ;
                    _coopAdjudicator.EvaluateTick(
                        frame.NowSec,
                        _stepSec,
                        coopServerPosXZ,
                        frame.GhostXZ,
                        _allyPosBuf.AsSpan(0, frame.AllyAliveCount),
                        _allyIdBuf.AsSpan(0, frame.AllyAliveCount),
                        _allySlotBuf.AsSpan(0, frame.AllyAliveCount),
                        _allyPartyPosBuf.AsSpan(0, frame.AllyAliveCount),
                        _selfObjectId,
                        frame.SelfWorldSlot,
                        _subPos,
                        _perceptionSink,
                        _adjudicator);
                }

                var micro = _coordinator.LatestMicroRequest;
                var hintsOut = _hintsChannel.LatestOutput;
                isEmergencyInterrupt = IsEmergencyCastInterrupt(
                    hintsOut.ForceCancelCast,
                    hintsOut.WorldHints.CasterMobility.Regime);
                if (micro.IsActive)
                {
                    var curXZ = new Vector2(_playerPos.X, _playerPos.Z);
                    var dstXZ = new Vector2(micro.TargetPoint3D.X, micro.TargetPoint3D.Z);
                    frame.MoveTargetX = dstXZ.X;
                    frame.MoveTargetZ = dstXZ.Y;
                    if (Vector2.Distance(curXZ, dstXZ) > 0.35f && _mockMovement is { IsOverrideActive: false })
                        _harnessSuppressedMoveFrames++;
                }

                var minKeepMs = frame.ElapsedMs - HazardHistoryRetentionMs;
                var keepIdx = 0;
                for (var hi = 0; hi < _hazardHistory.Count; hi++)
                {
                    if (_hazardHistory[hi].AtMs >= minKeepMs)
                        _hazardHistory[keepIdx++] = _hazardHistory[hi];
                }
                if (keepIdx < _hazardHistory.Count)
                    _hazardHistory.RemoveRange(keepIdx, _hazardHistory.Count - keepIdx);

                _previousHazards.Clear();
                if (_coordinator.TryGetSnapshot(out var radarSnap))
                {
                    for (var h = 0; h < radarSnap.HazardCount; h++)
                    {
                        var hzItem = (radarSnap.Hazards[h].Primitive, radarSnap.Hazards[h].ActionId, radarSnap.Hazards[h].RuleId);
                        _previousHazards.Add(hzItem);
                        _hazardHistory.Add((frame.ElapsedMs, hzItem.Primitive, hzItem.ActionId, hzItem.RuleId));
                    }
                }
            }

            for (var h = 0; h < _previousHazards.Count; h++)
            {
                var hz = _previousHazards[h].Primitive;
                if (frame.NowSec >= hz.StartSec - 0.15f && frame.NowSec <= hz.EndSec + 0.15f)
                {
                    _hazardActiveFrames++;
                    break;
                }
            }

            _totalFrames++;
            if (!frame.Moved)
            {
                _stationaryFrames++;
            }
            else if (_world.CurrentCastingActionId() != 0
                && _world.CastRemainingMs is { } remCastMs
                && remCastMs <= _world.EffectiveSlidecastWindowMs)
            {
                _slidecastSteps++;
            }

            _world.NextMoveInterruptIsEmergency = isEmergencyInterrupt;

            if (_liveParityComparator is not null)
            {
                _liveParityComparator.RecordLivePlayerPosition(frame.ElapsedMs, frame.GhostXZ);
                Vector2? simGoalXZ = frame.MoveTargetX.HasValue && frame.MoveTargetZ.HasValue
                    ? new Vector2(frame.MoveTargetX.Value, frame.MoveTargetZ.Value)
                    : (_perceptionSink is { HasGoal: true } ? _perceptionSink.Goal.TargetPosition : null);
                var slotDebugCount = _options.EnableTrust ? _coordinator.CopySlotDebugEntries(_slotDebugBuf) : 0;
                int? simAssignedSlot = slotDebugCount > 0 && _slotDebugBuf[0].SelfSlotIndex >= 0
                    ? _slotDebugBuf[0].SelfSlotIndex
                    : null;
                var simPhaseName = !string.IsNullOrEmpty(_encounterHost.ActiveStageId)
                    ? _encounterHost.ActiveStageId
                    : _encounterHost.ActiveDutyKey;
                _liveParityComparator.RecordSimulatedFrame(
                    frame.ElapsedMs,
                    new Vector2(_playerPos.X, _playerPos.Z),
                    simGoalXZ,
                    simAssignedSlot,
                    simPhaseName,
                    _adjudicator.UnplannedHits);
            }
        }

        private void TrackUptime(ref Frame frame)
        {
            var gcdCompletedThisTick = false;
            while (_lastUseTargetLogForUptime < _world.UseTargetLog.Count)
            {
                var (_, usedId, _) = _world.UseTargetLog[_lastUseTargetLogForUptime++];
                if (_gcdActionIds.Contains(usedId))
                    gcdCompletedThisTick = true;
            }

            if (gcdCompletedThisTick)
            {
                _committedGcdActiveMs += _unsettledCastTargetableMs;
                _unsettledCastTargetableMs = 0.0;
            }

            if (_world.MoveInterruptedCastCount > _lastInterruptCountForUptime
                || _world.CancelledCastCount > _lastCancelledCastCount)
            {
                _lastInterruptCountForUptime = _world.MoveInterruptedCastCount;
                _lastCancelledCastCount = _world.CancelledCastCount;
                _unsettledCastTargetableMs = 0.0;
            }

            var bossTargetableNow = frame.PrimaryBoss is not null && frame.PrimaryBossTargetable && frame.BossPosXZ.HasValue;
            var isMeleeRole = _subRole is JobRole.MeleeDps or JobRole.Tank;
            var outOfMeleeNow = false;
            var gcdActiveNow = false;
            if (bossTargetableNow)
            {
                _bossTargetableSec += _stepSec;
                var distToBoss = Vector2.Distance(new Vector2(_playerPos.X, _playerPos.Z), frame.BossPosXZ!.Value);
                var beyondMeleeReach = distToBoss > frame.BossHitbox + DefaultBossMeleeBonus;
                if (_subRole == JobRole.MeleeDps && beyondMeleeReach)
                    _outOfRangeLossMs += _stepMs;
                if (isMeleeRole && beyondMeleeReach)
                    outOfMeleeNow = true;

                var curCastActionId = _world.CurrentCastingActionId();
                if (curCastActionId != 0 && _gcdActionIds.Contains(curCastActionId))
                {
                    _unsettledCastTargetableMs += _stepMs;
                    gcdActiveNow = true;
                }
                else if (_world.GetRemainingGCDMs() > 0f)
                {
                    _committedGcdActiveMs += _stepMs;
                    gcdActiveNow = true;
                }
            }

            var frameWorldHints = _options.EnableTrust ? _hintsChannel.LatestOutput.WorldHints : default;
            var requireStayStill = frameWorldHints.ImminentSpecialMode is WorldSpecialMode.NoMovement or WorldSpecialMode.Pyretic;
            var actedWhilePyretic = frameWorldHints.ImminentSpecialMode == WorldSpecialMode.Pyretic && frame.UsedActionThisTick;
            var requireLookAway = frameWorldHints.ForbiddenDirectionsActive && frame.BossPosXZ.HasValue && _frameActionEffects.Count > 0;
            _fourAxis.RecordFrame(new FourAxisFrameSample(
                AtMs: frame.ElapsedMs,
                StepMs: _stepMs,
                PlayerX: _playerPos.X,
                PlayerZ: _playerPos.Z,
                PlayerFacingRad: _playerFacing,
                BossTargetable: bossTargetableNow,
                GcdActiveThisFrame: gcdActiveNow,
                IsMeleeRole: isMeleeRole,
                OutOfMeleeRange: outOfMeleeNow,
                SprintActive: _sprintBuffRemSec > 0f,
                RequireStayStill: requireStayStill,
                StayStillWindowId: 0L,
                ActedWhileStayStill: actedWhilePyretic,
                RequireLookAway: requireLookAway,
                GazeOriginX: frame.BossPosXZ?.X ?? 0f,
                GazeOriginZ: frame.BossPosXZ?.Y ?? 0f,
                GazeHalfConeRad: FourAxisMetricsTracker.DefaultGazeHalfConeRad,
                LookAwayWindowId: 0L,
                ExplicitLookAwayViolated: false,
                CurrentTargetObjectId: _world.CurrentTargetObjectId));
        }
    }
}
