using System.Numerics;
using AEAssist4.CombatReplay.Data;
using AEAssist4.CombatRoutine;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Jobs;
using AEAssist4.Simulation;

namespace AEAssist4.CombatReplay.Engine;

/// <summary>Accounts for submitted actions, mitigation and persistent fields.</summary>
public sealed partial class TriEngineReplayRunner
{
    private sealed partial class ReplaySession
    {
        private readonly Dictionary<uint, long> _activeSelfMitExpireMs = new();
        private int _lastMitUseLogCursor;
        private readonly StatusSnapshot[] _worldStatusCopyBuf = new StatusSnapshot[SimulatedCombatWorld.StatusCapacity];

        private int _lastUseDetailLogCursor;
        private int _lastMoveInterruptCount;
        private int _displacementActionsApplied;
        private int _wastedDisplacements;
        private int _sprintActivations;
        private float _sprintBuffRemSec;
        private float _sprintCooldownRemSec;

        private int _actionsInRaidBuff;
        private int _realGcdCount;
        private double _prevWorldWeightedPotency;
        private double _customWeightedPotency;

        private LeyLinesFieldState _leyLines;
        private HellsGateFieldState _hellsGate;

        private void RecordHostFrame(ref Frame frame)
        {
            if (_timelineStaged)
            {
                var tlStatus = _combatService.TimelineStatus;
                if (frame.ElapsedMs <= _stepMs)
                {
                    if (!_timelineLoaded
                        && (tlStatus.LoadOutcome == EncounterTimelineLoadOutcome.Loaded
                            || _combatTimelineService.Current is not null))
                    {
                        _timelineLoaded = true;
                    }

                    if (!_isEncounterOnly && _timelineLoaded && !_timelineScriptLoaded
                        && tlStatus.ScriptState is TimelineScriptRuntimeState.Active or TimelineScriptRuntimeState.Tripped)
                    {
                        _timelineScriptLoaded = true;
                    }
                }

                if (frame.ElapsedMs == _stepMs && (!_timelineLoaded || (!_isEncounterOnly && !_timelineScriptLoaded)))
                {
                    Console.Error.WriteLine(
                        $"[CombatReplay] Timeline status at {frame.ElapsedMs}ms: active='{_combatService.ActiveTimelineName}' "
                        + $"outcome={tlStatus.LoadOutcome} scriptState={tlStatus.ScriptState} "
                        + $"dir='{tlStatus.TimelinesRootDirectory}' diag='{tlStatus.LastDiagnostic}' "
                        + $"trip='{tlStatus.ScriptTripReason}' candidates={_combatService.TimelineCandidates.Count} "
                        + $"headerTerr={_world.TerritoryId}");
                }

                if (_timelineScriptLoaded && !_timelineScriptTripped
                    && tlStatus.ScriptState == TimelineScriptRuntimeState.Tripped)
                {
                    _timelineScriptTripped = true;
                }
            }

            frame.FrameRaidBuffMult = RaidBuffCatalog.ComputeCombinedMultiplier(_filteredRaidBuffs, frame.ElapsedMs, out _);
            var framePotionMult = _world.HasPlayerStatus(StatusPotion) ? PotionDamageMultiplier : 1.0f;
            var deltaSelfWeighted = _world.TotalWeightedPotency - _prevWorldWeightedPotency;
            if (deltaSelfWeighted > 0.0)
                _customWeightedPotency += deltaSelfWeighted * frame.FrameRaidBuffMult * framePotionMult;
            _prevWorldWeightedPotency = _world.TotalWeightedPotency;
        }

        private void RecordActions(ref Frame frame)
        {
            // (d) 统计 ACR 动作（基于 JobCatalog 真实 GCD 判定）、黑魔纹/地狱之门空间账本与位移回写。
            frame.UsedActionThisTick = false;
            while (_lastUseDetailLogCursor < _world.UseActionDetailLog.Count)
            {
                var useRec = _world.UseActionDetailLog[_lastUseDetailLogCursor++];
                var usedActionId = useRec.ActionId;
                var targetObjectId = useRec.TargetObjectId;
                frame.UsedActionThisTick = true;
                if (targetObjectId != 0UL)
                    _fourAxis.RecordPlayerActionHitOnTarget(targetObjectId, frame.ElapsedMs);
                var inBuff = frame.FrameRaidBuffMult > 1.001f;
                if (inBuff)
                    _actionsInRaidBuff++;

                var isGcd = _gcdActionIds.Contains(usedActionId);
                if (isGcd)
                    _realGcdCount++;

                var barDurationMs = isGcd && _gcdRecastByActionId.TryGetValue(usedActionId, out var rMs) ? rMs : 600L;
                _substituteCastBars.Add(new GanttBarItem(frame.ElapsedMs, frame.ElapsedMs + barDurationMs, $"Action {usedActionId}", usedActionId, isGcd ? "gcd" : "ogcd", inBuff));

                if (DefensiveActionMap.TryGet(usedActionId, out var defSpec))
                {
                    _timelineBars.Add(new GanttBarItem(frame.ElapsedMs, frame.ElapsedMs + defSpec.DurationMs, defSpec.Name, usedActionId, defSpec.Category.ToString(), true));
                    if (defSpec.Category == DefensiveActionCategory.Sprint && _sprintCooldownRemSec <= 0f)
                    {
                        _sprintActivations++;
                        _fourAxis.RecordSprintTriggered();
                        _sprintBuffRemSec = SprintDurationSec;
                        _sprintCooldownRemSec = SprintCooldownSec;
                        if (!_world.HasPlayerStatus(SharedCombatFacts.SprintStatusId))
                            _world.ApplyPlayerStatus(SharedCombatFacts.SprintStatusId, (long)(SprintDurationSec * 1000f));
                    }
                }

                var curXZ = new Vector2(_playerPos.X, _playerPos.Z);
                if (usedActionId == ActionLeyLines)
                {
                    _leyLines.Active = true;
                    _leyLines.CenterXZ = curXZ;
                    _leyLines.PlacedAtMs = frame.ElapsedMs;
                    _leyLines.ExpiresAtMs = frame.ElapsedMs + LeyLinesDurationMs;
                    _leyLines.HasSeenStatus = _world.HasPlayerStatus(StatusLeyLines);
                }
                else if (usedActionId == ActionRetrace && _leyLines.Active)
                {
                    _leyLines.CenterXZ = curXZ;
                }
                else if (usedActionId is ActionHellsIngress or ActionHellsEgress)
                {
                    _hellsGate.Active = true;
                    _hellsGate.CenterXZ = curXZ;
                    _hellsGate.ExpiresAtMs = frame.ElapsedMs + HellsGateDurationMs;
                }

                if (ActionDisplacementCatalog.TryGet(usedActionId, out var dispSpec))
                {
                    Vector2 nextXZ;
                    if (dispSpec.Kind == DisplacementKind.GroundTarget)
                    {
                        Vector2? groundXZ = useRec.HasTargetLocation
                            ? new Vector2(useRec.TargetLocation.X, useRec.TargetLocation.Z)
                            : null;
                        nextXZ = ActionDisplacementCatalog.ApplyGroundTargetDisplacement(dispSpec, curXZ, groundXZ, _playerFacing);
                    }
                    else if (dispSpec.Kind == DisplacementKind.GapCloseToAlly)
                    {
                        Vector2? allyXZ = _allyLiveXZ.TryGetValue(targetObjectId, out var foundAlly) ? foundAlly : null;
                        nextXZ = ActionDisplacementCatalog.ApplyAllyOrLeyLinesDisplacement(dispSpec, curXZ, allyXZ, leyLinesCenterXZ: null);
                    }
                    else if (dispSpec.Kind == DisplacementKind.GapCloseToEnemyOrAlly)
                    {
                        if (_allyLiveXZ.TryGetValue(targetObjectId, out var foundAlly))
                        {
                            var allySpec = dispSpec with { Kind = DisplacementKind.GapCloseToAlly };
                            nextXZ = ActionDisplacementCatalog.ApplyAllyOrLeyLinesDisplacement(in allySpec, curXZ, foundAlly, leyLinesCenterXZ: null);
                        }
                        else if (TryResolveSimEntityTarget(_simEntities, targetObjectId, out var targetXZ, out var targetHitbox))
                        {
                            nextXZ = ActionDisplacementCatalog.ApplyDisplacement(dispSpec, curXZ, _playerFacing, targetXZ, targetHitbox);
                        }
                        else
                        {
                            nextXZ = ActionDisplacementCatalog.ApplyDisplacement(dispSpec, curXZ, _playerFacing, frame.BossPosXZ, frame.BossHitbox);
                        }
                    }
                    else if (dispSpec.Kind == DisplacementKind.GapCloseToTarget)
                    {
                        if (TryResolveSimEntityTarget(_simEntities, targetObjectId, out var targetXZ, out var targetHitbox))
                            nextXZ = ActionDisplacementCatalog.ApplyDisplacement(dispSpec, curXZ, _playerFacing, targetXZ, targetHitbox);
                        else
                            nextXZ = ActionDisplacementCatalog.ApplyDisplacement(dispSpec, curXZ, _playerFacing, frame.BossPosXZ, frame.BossHitbox);
                    }
                    else if (dispSpec.Kind == DisplacementKind.TeleportToLeyLines)
                    {
                        nextXZ = _leyLines.Active
                            ? ActionDisplacementCatalog.ApplyAllyOrLeyLinesDisplacement(dispSpec, curXZ, allyXZ: null, _leyLines.CenterXZ)
                            : curXZ;
                    }
                    else if (dispSpec.Kind == DisplacementKind.TeleportToAnchor)
                    {
                        if (usedActionId == ActionRegress && _hellsGate.Active)
                        {
                            nextXZ = ActionDisplacementCatalog.ApplyAllyOrLeyLinesDisplacement(dispSpec, curXZ, allyXZ: null, _hellsGate.CenterXZ);
                            _hellsGate.Active = false;
                        }
                        else
                        {
                            nextXZ = curXZ;
                        }
                    }
                    else if (dispSpec.Kind == DisplacementKind.RelocateLeyLines)
                    {
                        nextXZ = curXZ;
                    }
                    else
                    {
                        nextXZ = ActionDisplacementCatalog.ApplyDisplacement(dispSpec, curXZ, _playerFacing, frame.BossPosXZ, frame.BossHitbox);
                    }

                    var d = Vector2.Distance(curXZ, nextXZ);
                    if (d > 0.05f)
                    {
                        _playerPos = new Vector3(nextXZ.X, 0f, nextXZ.Y);
                        _totalMoveDistance += d;
                        _displacementActionsApplied++;
                        var landedInHazard = IsInsideActiveHazard(_previousHazards, frame.NowSec, nextXZ)
                            || (_perceptionSink is not null && _physicsSim.CheckDashSweepCollision(curXZ, nextXZ, _perceptionSink, frame.NowSec));
                        if (landedInHazard)
                            _wastedDisplacements++;
                        var mobilityTier = JobMobilityProfile.TryGetAbility(usedActionId, out var mobSpec)
                            ? mobSpec.Tier
                            : MobilityTier.Tier1Conditional;
                        _fourAxis.RecordMobilityAction(mobilityTier, d, landedInHazard, nextXZ.X, nextXZ.Y);
                        _mockMovement?.Stop();
                        _world.SetPlayer(_world.Player with { PositionYalms = _playerPos, FacingRadians = _playerFacing });
                        _quantizer.RecordClientSample(_simNowMs, nextXZ, _playerFacing, isMoving: false, forceExplicitTeleport: true);
                    }
                }
            }

            // 维护黑魔纹 3.0y 空间加速状态（仅在进出切换时施加/移除，避免每帧刷爆事件队列）。
            if (_leyLines.Active)
            {
                if (_world.HasPlayerStatus(StatusLeyLines))
                    _leyLines.HasSeenStatus = true;

                var expired = frame.ElapsedMs >= _leyLines.ExpiresAtMs
                    || (_leyLines.HasSeenStatus && !_world.HasPlayerStatus(StatusLeyLines))
                    || (frame.ElapsedMs > _leyLines.PlacedAtMs + SimulatedCombatWorld.StatusLandDelayMs + 200L && !_world.HasPlayerStatus(StatusLeyLines));
                if (expired)
                {
                    _leyLines.Active = false;
                    if (_world.HasPlayerStatus(StatusCircleOfPower))
                        _world.RemovePlayerStatus(StatusCircleOfPower);
                }
                else
                {
                    if (frame.ElapsedMs > 0L)
                        _leyLines.TotalActiveMs += _stepMs;
                    var inCircle = Vector2.Distance(new Vector2(_playerPos.X, _playerPos.Z), _leyLines.CenterXZ) <= LeyLinesRadiusYalms;
                    if (inCircle)
                    {
                        if (!_world.HasPlayerStatus(StatusCircleOfPower))
                            _world.ApplyPlayerStatus(StatusCircleOfPower, Math.Max(50L, _leyLines.ExpiresAtMs - frame.ElapsedMs));
                        if (frame.ElapsedMs > 0L)
                            _leyLines.TotalHasteInCircleMs += _stepMs;
                    }
                    else if (_world.HasPlayerStatus(StatusCircleOfPower))
                    {
                        _world.RemovePlayerStatus(StatusCircleOfPower);
                    }
                }
            }

            if (_world.MoveInterruptedCastCount > _lastMoveInterruptCount)
            {
                _lastMoveInterruptCount = _world.MoveInterruptedCastCount;
                _adjudicator.RecordCastInterrupt(frame.ElapsedMs, new Vector2(_playerPos.X, _playerPos.Z), frame.GhostXZ, "Movement interrupted cast outside slidecast window");
            }
        }
    }

    private static void UpdateSelfMitigationWindow(
        SimulatedCombatWorld world,
        Dictionary<uint, long> activeSelfMitExpireMs,
        ref int lastUseLogCursor,
        long elapsedMs)
    {
        while (lastUseLogCursor < world.UseLog.Count)
        {
            var (atMs, actionId) = world.UseLog[lastUseLogCursor++];
            if (!DefensiveActionMap.TryGet(actionId, out var spec))
                continue;
            if (spec.Category is DefensiveActionCategory.PersonalMitigation
                or DefensiveActionCategory.PartyMitigation
                or DefensiveActionCategory.TargetDebuffMitigation)
            {
                var exp = atMs + spec.DurationMs;
                if (!activeSelfMitExpireMs.TryGetValue(actionId, out var prev) || exp > prev)
                    activeSelfMitExpireMs[actionId] = exp;
            }
        }

        if (activeSelfMitExpireMs.Count > 0)
        {
            List<uint>? expired = null;
            foreach (var kv in activeSelfMitExpireMs)
            {
                if (kv.Value < elapsedMs)
                    (expired ??= []).Add(kv.Key);
            }
            if (expired is not null)
            {
                for (var i = 0; i < expired.Count; i++)
                    activeSelfMitExpireMs.Remove(expired[i]);
            }
        }
    }

    private static bool HasActiveMitigation(
        SimulatedCombatWorld world,
        StatusSnapshot[] statusBuf,
        ulong selfObjectId,
        Dictionary<uint, long> activeSelfMitExpireMs,
        long elapsedMs)
    {
        if (activeSelfMitExpireMs.Count > 0)
        {
            foreach (var kv in activeSelfMitExpireMs)
            {
                if (elapsedMs <= kv.Value)
                    return true;
            }
        }

        if (world.TryCopyStatuses(statusBuf, out var count))
        {
            var targetId = world.CurrentTargetObjectId ?? 0UL;
            for (var i = 0; i < count; i++)
            {
                var st = statusBuf[i];
                if (st.TargetObjectId == selfObjectId && DefensiveActionMap.IsPlayerMitigationStatus(st.StatusId))
                    return true;
                if (targetId != 0UL && st.TargetObjectId == targetId && DefensiveActionMap.IsTargetDebuffMitigationStatus(st.StatusId))
                    return true;
            }
        }

        return false;
    }

    private static bool HasActiveKnockbackImmunity(
        SimulatedCombatWorld world,
        StatusSnapshot[] statusBuf,
        ulong selfObjectId)
    {
        if (world.TryCopyStatuses(statusBuf, out var count))
        {
            for (var i = 0; i < count; i++)
            {
                var st = statusBuf[i];
                if (st.TargetObjectId == selfObjectId && DefensiveActionMap.IsKnockbackImmunityStatus(st.StatusId))
                    return true;
            }
        }

        return false;
    }

    private struct LeyLinesFieldState
    {
        public bool Active;
        public Vector2 CenterXZ;
        public long PlacedAtMs;
        public long ExpiresAtMs;
        public bool HasSeenStatus;
        public long TotalActiveMs;
        public long TotalHasteInCircleMs;
    }

    private struct HellsGateFieldState
    {
        public bool Active;
        public Vector2 CenterXZ;
        public long ExpiresAtMs;
    }
}
