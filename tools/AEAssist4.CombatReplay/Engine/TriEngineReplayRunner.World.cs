using System.Numerics;
using AEAssist4.CombatReplay.Adjudication;
using AEAssist4.CombatReplay.Data;
using AEAssist4.CombatReplay.Evaluation;
using AEAssist4.Mechanics;
using AEAssist4.Simulation;
using AEAssist4.Simulator.Mocks;

namespace AEAssist4.CombatReplay.Engine;

/// <summary>Advances the simulated clock and keeps the ghost and player synchronized.</summary>
public sealed partial class TriEngineReplayRunner
{
    private sealed partial class ReplaySession
    {
        private readonly MechanicAdjudicator _adjudicator = new();
        private readonly FourAxisMetricsTracker _fourAxis = new();
        private readonly MechanicPhysicsSimulator _physicsSim = new();
        private readonly CoopGroupingAdjudicator _coopAdjudicator = new();

        private Vector2 _prevGhostXZ;
        private bool _hasPrevArenaBounds;
        private Vector2 _prevArenaCenterXZ;
        private bool _hasPendingArenaTeleport;

        private void PrepareBuffers()
        {
            var trackLiveParity = _options.DiffLive || _timeline.RecordedLiveDecisions.Count > 0;
            _liveParityComparator = trackLiveParity ? new LiveParityComparator() : null;

            var arenaCenterXZ = new Vector2(_tape.Calibration.TargetCenterX, _tape.Calibration.TargetCenterZ);
            _estimatedArenaRadius = EstimateArenaRadiusYalms(_worldTracks, _allyTracks, arenaCenterXZ);

            _traceFrames = _options.CaptureFrameTrace
                ? new List<TriReplayFrameSnapshot>((int)(_totalDurationMs / _stepMs / Math.Max(1, _options.TraceSampleEveryTicks)) + 4)
                : null;

            _lastCancelledCastCount = _world.CancelledCastCount;

            _helperActivityByActor = BuildHelperActivityIndex(_worldTracks, _timeline.Events);

            _prevGhostXZ = _startXZ;

            _sampledWorldTracks = new List<(
                ReplayActorTrack Track,
                Vector2 PositionXZ,
                float Facing,
                bool Moving,
                bool AliveAndTargetable,
                bool Dead,
                bool IsCasting,
                uint CastActionId,
                long CastEndAtMs,
                long CastTotalMs,
                Vector2? CastLocationXZ,
                float? CastRotationRad,
                ulong? CastTargetObjectId,
                bool IsHostile,
                bool InCombat,
                int Tier)>(Math.Min(_worldTracks.Count, 64));
        }

        private void AdvanceWorld(ref Frame frame)
        {
            _tickIndex++;
            _simNowMs = BaseSimTimeMs + frame.ElapsedMs;
            _clock.SetNowMs(_simNowMs);
            var prevTickPosXZ = new Vector2(_playerPos.X, _playerPos.Z);
            frame.Moved = false;
            if (frame.ElapsedMs > 0L)
            {
                _world.Advance(_stepMs);
                _playerPos = _world.Player.PositionYalms;
                _playerFacing = _world.Player.FacingRadians;
                var walkedDist = Vector2.Distance(prevTickPosXZ, new Vector2(_playerPos.X, _playerPos.Z));
                if (walkedDist > 0.001f)
                    _totalMoveDistance += walkedDist;
                frame.Moved = walkedDist > 0.005f || _world.Player.IsMoving;
            }
            _quantizer.RecordClientSample(_simNowMs, new Vector2(_playerPos.X, _playerPos.Z), _playerFacing, frame.Moved);

            PruneExpired(_activeCasts, _activeStatuses, frame.ElapsedMs, _world, _completedCastSnapshots, _lastKnownActorPosXZ, _lastKnownActorFacing);
            if (_sprintCooldownRemSec > 0f)
                _sprintCooldownRemSec = MathF.Max(0f, _sprintCooldownRemSec - _stepSec);
            if (_sprintBuffRemSec > 0f)
                _sprintBuffRemSec = MathF.Max(0f, _sprintBuffRemSec - _stepSec);
        }

        private void SampleSelf(ref Frame frame)
        {
            // (b) 采样 8 人站位与 Boss 位姿并同步至 SimulatedCombatWorld。
            frame.GhostXZ = _startXZ;
            frame.GhostFacing = _startFacing;
            if (_selfTrack is not null)
                SparseTrajectoryReconstructor.SamplePoseClamped(_selfTrack, frame.ElapsedMs, out frame.GhostXZ, out frame.GhostFacing, out _, out _, out _);

            if (frame.ElapsedMs > 0L && ShouldSyncGhostArenaTeleport(_prevGhostXZ, frame.GhostXZ))
            {
                ApplyServerForcedArenaTeleport(
                    frame.GhostXZ,
                    frame.GhostFacing,
                    _simNowMs,
                    frame.ElapsedMs * 0.001f,
                    _world,
                    _mockMovement,
                    _quantizer,
                    _coopAdjudicator,
                    ref _playerPos,
                    ref _playerFacing);
                _hasPendingArenaTeleport = false;
            }
            _prevGhostXZ = frame.GhostXZ;

            frame.ServerNowXZ = _quantizer.GetServerStateAt(_simNowMs).PositionXZ;
            UpdateSelfMitigationWindow(_world, _activeSelfMitExpireMs, ref _lastMitUseLogCursor, frame.ElapsedMs);
            frame.PlayerHasMitigation = HasActiveMitigation(_world, _worldStatusCopyBuf, _selfObjectId, _activeSelfMitExpireMs, frame.ElapsedMs);
            frame.PlayerKbImmune = HasActiveKnockbackImmunity(_world, _worldStatusCopyBuf, _selfObjectId);

            frame.TraceActors = _traceFrames is not null && (_tickIndex % Math.Max(1, _options.TraceSampleEveryTicks) == 0)
                ? new List<ReplayActorFramePose>(16)
                : null;

            _simEntities.Clear();
            _simParty.Clear();
            _allyLiveXZ.Clear();
        }
    }

    private static void ApplyServerForcedArenaTeleport(
        Vector2 targetXZ,
        float targetFacing,
        long simNowMs,
        float nowSec,
        SimulatedCombatWorld world,
        MockMemApiMovement? mockMovement,
        ClientPositionPacketQuantizer quantizer,
        CoopGroupingAdjudicator coopAdjudicator,
        ref Vector3 playerPos,
        ref float playerFacing)
    {
        playerPos = new Vector3(targetXZ.X, 0f, targetXZ.Y);
        playerFacing = targetFacing;

        if (mockMovement is not null)
        {
            var prevLock = mockMovement.SimulatedMovementLock;
            if (prevLock)
                mockMovement.SimulatedMovementLock = false;
            var movedViaMock = mockMovement.TrySetPosition(playerPos);
            if (!movedViaMock)
                mockMovement.Stop();
            if (prevLock)
                mockMovement.SimulatedMovementLock = true;
        }

        world.SetPlayer(world.Player with
        {
            PositionYalms = playerPos,
            FacingRadians = playerFacing,
            IsMoving = false,
        });
        quantizer.RecordClientSample(simNowMs, targetXZ, playerFacing, isMoving: false, forceExplicitTeleport: true);
        coopAdjudicator.NotifyArenaTransition(nowSec);
    }

    private static float EstimateArenaRadiusYalms(
        IReadOnlyList<ReplayActorTrack> worldTracks,
        IReadOnlyList<ReplayActorTrack> allyTracks,
        Vector2 arenaCenterXZ)
    {
        var maxDist = 0f;
        for (var i = 0; i < allyTracks.Count; i++)
        {
            var tr = allyTracks[i];
            var samples = tr.Waypoints;
            for (var s = 0; s < samples.Count; s++)
            {
                var d = Vector2.Distance(new Vector2(samples[s].X, samples[s].Z), arenaCenterXZ);
                if (float.IsFinite(d) && d > maxDist)
                    maxDist = d;
            }
        }

        if (maxDist <= 1f)
        {
            for (var i = 0; i < worldTracks.Count; i++)
            {
                var samples = worldTracks[i].Waypoints;
                for (var s = 0; s < samples.Count; s++)
                {
                    var d = Vector2.Distance(new Vector2(samples[s].X, samples[s].Z), arenaCenterXZ);
                    if (float.IsFinite(d) && d > maxDist)
                        maxDist = d;
                }
            }
        }

        return Math.Clamp(maxDist, 15f, 35f);
    }
}
