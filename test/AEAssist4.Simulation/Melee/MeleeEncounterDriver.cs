using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Jobs;

namespace AEAssist4.Simulation.Melee;

/// <summary>
/// 职业无关的近战副本交互驱动器：配合 <see cref="SimulatedCombatWorld"/> 模拟近战追击移动目标、
/// 贴背/侧交界角主动打身位、真人反应延迟、机制锁身位、Boss 转向与周期远离窗口，并汇总贴身率与身位结算指标。
/// </summary>
public sealed class MeleeEncounterDriver
{
    private const float ArrivalThresholdYalms = 0.05f;
    private const float HalfPi = MathF.PI * 0.5f;
    private const float DegToRad = MathF.PI / 180f;
    // 冲刺（Sprint）移速倍率（战斗中 +30%）。
    private const float SprintSpeedMultiplier = 1.3f;
    // 贴背/侧 135° 交界线的安全裕量角度：背面 145°、侧面 125°，切换仅需跨过 20° 小步微调。
    private const float CornerRearAngleRadians = 145f * DegToRad;
    private const float CornerFlankAngleRadians = 125f * DegToRad;

    private readonly SimulatedCombatWorld _world;
    private readonly MeleeEncounterScenario _scenario;
    private readonly Dictionary<ulong, float> _baseTargetFacing = new(8);
    private readonly HashSet<ulong> _facingOverridden = new(8);
    private DeterministicSimRng _rng;

    private byte _committedSector;
    private byte _pendingSector;
    private long _pendingSectorSinceMs = -1;
    private long _pendingSectorDelayMs;
    private float _committedBossFacing;
    private float _pendingBossFacing;
    private long _pendingBossFacingSinceMs = -1;
    private long _pendingBossFacingDelayMs;
    private bool _hasObservedFacing;
    private float _currentAngleOffsetNoiseRad;
    private float _currentRadialNoiseYalms;
    private float _currentSpeedFactor = 1f;
    private long _hesitateUntilMs = -1;

    /// <summary>已统计的可输出步数（目标可选中且玩家未被锁行动）。</summary>
    public int ActiveTicks { get; private set; }

    /// <summary>可输出步中玩家处于近战有效射程内的步数。</summary>
    public int InMeleeRangeTicks { get; private set; }

    /// <summary>可输出步中玩家处于移动状态的步数。</summary>
    public int MovingTicks { get; private set; }

    /// <summary>近战贴身率（无有效步时为 1.0）。</summary>
    public double MeleeUptimeRatio => ActiveTicks > 0 ? (double)InMeleeRangeTicks / ActiveTicks : 1.0;

    /// <summary>移动占比（无有效步时为 0.0）。</summary>
    public double MovingRatio => ActiveTicks > 0 ? (double)MovingTicks / ActiveTicks : 0.0;

    /// <summary>
    /// 绑定模拟世界与近战场景，并自动开启世界的 <see cref="SimulatedCombatWorld.EnforcePositionals"/> 开关。
    /// </summary>
    public MeleeEncounterDriver(SimulatedCombatWorld world, MeleeEncounterScenario scenario)
    {
        ArgumentNullException.ThrowIfNull(world);
        ArgumentNullException.ThrowIfNull(scenario);
        if (!float.IsFinite(scenario.MoveSpeedYalmsPerSec) || scenario.MoveSpeedYalmsPerSec < 0f)
            throw new ArgumentOutOfRangeException(nameof(scenario), "MoveSpeedYalmsPerSec must be finite and non-negative.");
        if (!float.IsFinite(scenario.PreferredRangeOffsetYalms) || scenario.PreferredRangeOffsetYalms < 0f)
            throw new ArgumentOutOfRangeException(nameof(scenario), "PreferredRangeOffsetYalms must be finite and non-negative.");
        if (scenario.ReactionDelayMs < 0)
            throw new ArgumentOutOfRangeException(nameof(scenario), "ReactionDelayMs must be non-negative.");
        scenario.Imperfection.Validate();

        _world = world;
        _scenario = scenario;
        _rng = new DeterministicSimRng(scenario.MovementSeed);
        _committedSector = scenario.DefaultSector;
        _pendingSector = scenario.DefaultSector;
        _world.EnforcePositionals = true;
        if (!scenario.Imperfection.IsIdeal)
            SampleSegmentEfficiency();
    }

    /// <summary>
    /// 推进一次近战移动与 Boss 转向步（建议在 <see cref="SimulatedCombatWorld.Advance"/> 之后、帧评估之前调用）。
    /// </summary>
    /// <param name="stepMs">本步推进时长（毫秒，必须大于 0）。</param>
    /// <param name="desiredPositional">
    /// 当前期望站立的身位（<see cref="JobActionPositional"/> 常量，由宿主 <c>MeleePositionalAdvisor</c>、ACR <c>melee.desired_positional</c> 或测试显式传入）；
    /// 仅在 <see cref="MeleeEncounterScenario.FollowDesiredPositional"/> 为 <c>true</c> 且未受机制锁定时生效；
    /// 传入 <see cref="JobActionPositional.None"/> 时保持当前已站立扇区，避免无身位技能期间来回抖动。
    /// </param>
    public void Step(long stepMs, byte desiredPositional = JobActionPositional.None)
    {
        if (stepMs <= 0)
            throw new ArgumentOutOfRangeException(nameof(stepMs), "stepMs must be positive.");

        var elapsedMs = _world.CombatElapsedMs;
        if (_world.CurrentTargetObjectId is not { } targetId
            || !_world.TryReadLiveEntity(targetId, out var target)
            || target.IsTargetable != true
            || target.PositionYalms is not { } targetPos)
        {
            SetPlayerStationary();
            return;
        }

        var targetFacing = ApplyBossFacingEvent(targetId, target.FacingRadians ?? 0f, elapsedMs);
        var perceivedFacing = ResolvePerceivedFacing(targetFacing, elapsedMs);
        var player = _world.Player;

        if (_world.IsPlayerActionLocked)
        {
            SetPlayerStationary();
            return;
        }

        var playerPos = player.PositionYalms;
        var nextPos = playerPos;
        var isMoving = false;

        var activeDisengage = FindActiveDisengage(elapsedMs);
        var activeForcedSector = FindActiveForcedSector(elapsedMs);
        var activeOrbit = FindActiveOrbit(elapsedMs);
        var hasTrueNorth = _world.HasPlayerStatus(JobActionPositional.TrueNorthStatusId);
        var effectiveDesired = hasTrueNorth ? JobActionPositional.None : desiredPositional;
        var hasActiveDesired = _scenario.FollowDesiredPositional
            && effectiveDesired is JobActionPositional.Rear or JobActionPositional.Flank;
        var targetHitbox = target.HitboxRadiusYalms ?? 0f;
        var curDx = playerPos.X - targetPos.X;
        var curDz = playerPos.Z - targetPos.Z;
        var curCenterDist = MathF.Sqrt((curDx * curDx) + (curDz * curDz));
        var curHitboxDist = MathF.Max(0f, curCenterDist - (player.HitboxRadiusYalms + targetHitbox));
        var sprintMultiplier = _world.HasPlayerStatus(SharedCombatFacts.SprintStatusId) ? SprintSpeedMultiplier : 1f;
        var effectiveSpeed = _scenario.MoveSpeedYalmsPerSec <= 0f
            ? 0f
            : MathF.Max(0.1f, _scenario.MoveSpeedYalmsPerSec * _currentSpeedFactor * sprintMultiplier);
        var maxStep = effectiveSpeed * (stepMs / 1000f);

        if (activeOrbit is { } orbit && activeDisengage is null)
        {
            var orbitRadius = targetHitbox + player.HitboxRadiusYalms + _scenario.PreferredRangeOffsetYalms;
            var currentAngle = Geometry.TryBearing(targetPos, playerPos, out var curBearing)
                ? curBearing
                : NormalizeRadians(targetFacing + MathF.PI);
            var deltaAngle = orbit.AngularSpeedRadiansPerSec * (stepMs / 1000f);
            var nextAngle = NormalizeRadians(currentAngle + deltaAngle);
            var orbitPos = new Vector3(
                targetPos.X + MathF.Sin(nextAngle) * orbitRadius,
                targetPos.Y,
                targetPos.Z + MathF.Cos(nextAngle) * orbitRadius);

            var odx = orbitPos.X - playerPos.X;
            var odz = orbitPos.Z - playerPos.Z;
            var odist = MathF.Sqrt((odx * odx) + (odz * odz));
            if (odist > 0f && maxStep > 0f)
            {
                if (odist <= maxStep)
                {
                    nextPos = orbitPos;
                }
                else
                {
                    var scale = maxStep / odist;
                    nextPos = new Vector3(playerPos.X + odx * scale, orbitPos.Y, playerPos.Z + odz * scale);
                }

                isMoving = true;
            }
        }
        else
        {
            // 持有真北且已在近战范围内且无强制机制时，真实玩家不会为身位无谓跑动。
            var skipRoutinePositionalForTrueNorth = hasTrueNorth
                && activeDisengage is null
                && activeForcedSector is null
                && curHitboxDist <= _scenario.MeleeRangeYalms;

            var shouldNavigate = !skipRoutinePositionalForTrueNorth
                && (_scenario.ChaseBoss
                    || activeDisengage is not null
                    || activeForcedSector is not null
                    || hasActiveDesired);

            if (shouldNavigate)
            {
                byte targetSector;
                var hugCorner = false;
                if (activeForcedSector is { } forced)
                {
                    // 机制锁身位强制站进目标扇区中心（正面 0° / 侧面 90° / 背面 180°），不受贴角走位覆盖。
                    targetSector = forced.Sector;
                    _committedSector = forced.Sector;
                    _pendingSector = forced.Sector;
                    _pendingSectorSinceMs = -1;
                }
                else if (_scenario.FollowDesiredPositional)
                {
                    var requested = hasActiveDesired
                        ? effectiveDesired
                        : (_committedSector is JobActionPositional.Rear or JobActionPositional.Flank
                            ? _committedSector
                            : _scenario.DefaultSector);
                    targetSector = ResolvePerceivedSector(requested, elapsedMs);
                    hugCorner = _scenario.HugPositionalCorner;
                }
                else
                {
                    targetSector = _scenario.DefaultSector;
                }

                var navFacing = activeForcedSector is not null ? targetFacing : perceivedFacing;
                var desiredAngle = ResolveDesiredAngle(targetPos, navFacing, playerPos, targetSector, hugCorner);
                var rangeOffset = activeDisengage?.DistanceYalms ?? _scenario.PreferredRangeOffsetYalms;
                if (activeForcedSector is null && activeDisengage is null && !_scenario.Imperfection.IsIdeal)
                {
                    desiredAngle = NormalizeRadians(desiredAngle + _currentAngleOffsetNoiseRad);
                    rangeOffset = MathF.Max(0f, rangeOffset + _currentRadialNoiseYalms);
                }

                var desiredRadius = targetHitbox + player.HitboxRadiusYalms + rangeOffset;
                var desiredPos = new Vector3(
                    targetPos.X + MathF.Sin(desiredAngle) * desiredRadius,
                    targetPos.Y,
                    targetPos.Z + MathF.Cos(desiredAngle) * desiredRadius);

                var dx = desiredPos.X - playerPos.X;
                var dz = desiredPos.Z - playerPos.Z;
                var dist = MathF.Sqrt((dx * dx) + (dz * dz));

                // 常规身位微调尊重 500ms 滑步窗，避免打断团契/居合等近战读条；机制远离与强锁身位仍立即移动。
                var holdingForCast = _scenario.RespectSlidecastWindow
                    && activeDisengage is null
                    && activeForcedSector is null
                    && curHitboxDist <= _scenario.MeleeRangeYalms
                    && _world.CastingActionId != 0
                    && _world.CastRemainingMs is > SimulatedCombatWorld.SlidecastWindowMs;

                // 非机制强锁且处于真人短暂停顿窗口内时暂缓迈步。
                var hesitating = activeForcedSector is null && activeDisengage is null && elapsedMs < _hesitateUntilMs;
                if (!holdingForCast && !hesitating && dist > ArrivalThresholdYalms && maxStep > 0f)
                {
                    if (dist <= maxStep)
                    {
                        nextPos = desiredPos;
                        isMoving = false;
                    }
                    else
                    {
                        var scale = maxStep / dist;
                        nextPos = new Vector3(playerPos.X + dx * scale, desiredPos.Y, playerPos.Z + dz * scale);
                        isMoving = true;
                    }
                }
            }
        }

        var faceToTarget = Geometry.TryBearing(nextPos, targetPos, out var bearing) ? bearing : player.FacingRadians;
        _world.SetPlayer(player with
        {
            PositionYalms = nextPos,
            FacingRadians = faceToTarget,
            IsMoving = isMoving
        });

        ActiveTicks++;
        if (isMoving)
            MovingTicks++;

        var finalDx = nextPos.X - targetPos.X;
        var finalDz = nextPos.Z - targetPos.Z;
        var centerDist = MathF.Sqrt((finalDx * finalDx) + (finalDz * finalDz));
        var hitboxDist = MathF.Max(0f, centerDist - (player.HitboxRadiusYalms + (target.HitboxRadiusYalms ?? 0f)));
        if (hitboxDist <= _scenario.MeleeRangeYalms)
            InMeleeRangeTicks++;
    }

    /// <summary>生成当前世界的近战模拟综合报告。</summary>
    public MeleeEncounterReport BuildReport()
    {
        var activeSeconds = _world.ActiveMs > 0 ? _world.ActiveMs / 1000.0 : _world.CombatElapsedMs / 1000.0;
        var rPps = activeSeconds > 0 ? _world.TotalRatedPotency / activeSeconds : 0.0;
        var supportBuffShare = _world.TotalPotency > 0 ? _world.PotencyInSupportWindow / _world.TotalPotency : 0.0;
        return new MeleeEncounterReport(
            _scenario.Name,
            activeSeconds,
            rPps,
            _world.TotalPotency,
            _world.PositionalPenaltyPotency,
            _world.PositionalAttempts,
            _world.PositionalHits,
            _world.PositionalMisses,
            _world.PositionalTrueNorthSaves,
            _world.TrueNorthCasts,
            _world.TrueNorthWastedCasts,
            MeleeUptimeRatio,
            MovingRatio,
            supportBuffShare,
            _world.PartyBuffDamage);
    }

    private byte ResolvePerceivedSector(byte requestedSector, long elapsedMs)
    {
        var hasReactionModel = _scenario.ReactionDelayMs > 0 || !_scenario.Imperfection.IsIdeal;
        if (!hasReactionModel || requestedSector == _committedSector)
        {
            _committedSector = requestedSector;
            _pendingSector = requestedSector;
            _pendingSectorSinceMs = -1;
            return _committedSector;
        }

        if (_pendingSector != requestedSector || _pendingSectorSinceMs < 0)
        {
            _pendingSector = requestedSector;
            _pendingSectorSinceMs = elapsedMs;
            _pendingSectorDelayMs = SampleReactionDelayMs();
            if (_pendingSectorDelayMs > 0)
                return _committedSector;
        }

        if (elapsedMs - _pendingSectorSinceMs >= _pendingSectorDelayMs)
        {
            _committedSector = requestedSector;
            _pendingSectorSinceMs = -1;
            SampleTransitionNoise(elapsedMs);
        }

        return _committedSector;
    }

    private float ResolvePerceivedFacing(float actualFacing, long elapsedMs)
    {
        if (!_hasObservedFacing)
        {
            _hasObservedFacing = true;
            _committedBossFacing = actualFacing;
            _pendingBossFacing = actualFacing;
            _pendingBossFacingSinceMs = -1;
            return actualFacing;
        }

        var hasReactionModel = _scenario.ReactionDelayMs > 0 || !_scenario.Imperfection.IsIdeal;
        if (!hasReactionModel
            || (Geometry.TryShortestTurn(_committedBossFacing, actualFacing, out var committedTurn) && MathF.Abs(committedTurn) < 1e-3f))
        {
            _committedBossFacing = actualFacing;
            _pendingBossFacing = actualFacing;
            _pendingBossFacingSinceMs = -1;
            return _committedBossFacing;
        }

        if (_pendingBossFacingSinceMs < 0
            || !Geometry.TryShortestTurn(_pendingBossFacing, actualFacing, out var pendingTurn)
            || MathF.Abs(pendingTurn) >= 1e-3f)
        {
            _pendingBossFacing = actualFacing;
            _pendingBossFacingSinceMs = elapsedMs;
            _pendingBossFacingDelayMs = SampleReactionDelayMs();
            if (_pendingBossFacingDelayMs > 0)
                return _committedBossFacing;
        }

        if (elapsedMs - _pendingBossFacingSinceMs >= _pendingBossFacingDelayMs)
        {
            _committedBossFacing = actualFacing;
            _pendingBossFacingSinceMs = -1;
            SampleTransitionNoise(elapsedMs);
        }

        return _committedBossFacing;
    }

    private long SampleReactionDelayMs()
    {
        var jitter = _scenario.Imperfection.ReactionJitterMs;
        if (jitter <= 0)
            return _scenario.ReactionDelayMs;

        var offset = (long)Math.Round(_rng.NextBellFloat() * jitter);
        return Math.Max(0L, _scenario.ReactionDelayMs + offset);
    }

    private void SampleTransitionNoise(long elapsedMs)
    {
        var imperfection = _scenario.Imperfection;
        if (imperfection.IsIdeal)
            return;

        if (imperfection.AngleNoiseDegrees > 0f)
            _currentAngleOffsetNoiseRad = _rng.NextBellFloat() * imperfection.AngleNoiseDegrees * DegToRad;

        if (imperfection.RadialNoiseYalms > 0f)
            _currentRadialNoiseYalms = _rng.NextBellFloat() * imperfection.RadialNoiseYalms;

        SampleSegmentEfficiency();

        if (imperfection.HesitationProbability > 0.0
            && imperfection.HesitationDurationMs > 0
            && _rng.NextUnitDouble() < imperfection.HesitationProbability)
        {
            var duration = (long)Math.Round((0.5 + (_rng.NextUnitDouble() * 0.5)) * imperfection.HesitationDurationMs);
            _hesitateUntilMs = Math.Max(_hesitateUntilMs, elapsedMs + duration);
        }
    }

    private void SampleSegmentEfficiency()
    {
        var variance = _scenario.Imperfection.SpeedVarianceRatio;
        _currentSpeedFactor = variance <= 0f ? 1f : MathF.Max(0.1f, 1f + (_rng.NextBellFloat() * variance));
    }

    private void SetPlayerStationary()
    {
        if (_world.Player.IsMoving)
            _world.SetPlayer(_world.Player with { IsMoving = false });
    }

    private float ApplyBossFacingEvent(ulong targetId, float currentFacing, long elapsedMs)
    {
        var delta = FindActiveBossFacingDelta(elapsedMs);
        if (delta is null)
        {
            if (_facingOverridden.Remove(targetId) && _baseTargetFacing.TryGetValue(targetId, out var restored))
            {
                _world.TrySetEntityFacing(targetId, restored);
                return restored;
            }

            _baseTargetFacing[targetId] = currentFacing;
            return currentFacing;
        }

        if (!_baseTargetFacing.TryGetValue(targetId, out var baseFacing))
        {
            baseFacing = currentFacing;
            _baseTargetFacing[targetId] = baseFacing;
        }

        var adjusted = NormalizeRadians(baseFacing + delta.Value);
        _facingOverridden.Add(targetId);
        _world.TrySetEntityFacing(targetId, adjusted);
        return adjusted;
    }

    private float? FindActiveBossFacingDelta(long elapsedMs)
    {
        var events = _scenario.BossFacingEvents;
        for (var i = 0; i < events.Count; i++)
        {
            var ev = events[i];
            if (elapsedMs >= ev.StartMs && elapsedMs < ev.EndMs)
                return ev.FacingDeltaRadians;
        }

        return null;
    }

    private ForcedSectorWindow? FindActiveForcedSector(long elapsedMs)
    {
        var windows = _scenario.ForcedSectors;
        for (var i = 0; i < windows.Count; i++)
        {
            var window = windows[i];
            if (elapsedMs >= window.StartMs && elapsedMs < window.EndMs)
                return window;
        }

        return null;
    }

    private DisengageWindow? FindActiveDisengage(long elapsedMs)
    {
        var windows = _scenario.DisengageWindows;
        for (var i = 0; i < windows.Count; i++)
        {
            var window = windows[i];
            if (elapsedMs >= window.StartMs && elapsedMs < window.EndMs)
                return window;
        }

        return null;
    }

    private ForcedOrbitWindow? FindActiveOrbit(long elapsedMs)
    {
        var windows = _scenario.ForcedOrbits;
        for (var i = 0; i < windows.Count; i++)
        {
            var window = windows[i];
            if (elapsedMs >= window.StartMs && elapsedMs < window.EndMs)
                return window;
        }

        return null;
    }

    private static float ResolveDesiredAngle(Vector3 targetPos, float targetFacing, Vector3 playerPos, byte sector, bool hugCorner)
    {
        if (sector == JobActionPositional.Front)
            return NormalizeRadians(targetFacing);

        var sideSign = ResolveCloserSideSign(targetPos, targetFacing, playerPos);
        if (sector == JobActionPositional.Rear)
        {
            return hugCorner
                ? NormalizeRadians(targetFacing + (sideSign * CornerRearAngleRadians))
                : NormalizeRadians(targetFacing + MathF.PI);
        }

        if (sector == JobActionPositional.Flank)
        {
            var offset = hugCorner ? CornerFlankAngleRadians : HalfPi;
            return NormalizeRadians(targetFacing + (sideSign * offset));
        }

        return NormalizeRadians(targetFacing + MathF.PI);
    }

    private static float ResolveCloserSideSign(Vector3 targetPos, float targetFacing, Vector3 playerPos)
    {
        if (Geometry.TryBearing(targetPos, playerPos, out var currentBearing)
            && Geometry.TryShortestTurn(targetFacing, currentBearing, out var turn)
            && turn < 0f)
        {
            return -1f;
        }

        return 1f;
    }

    private static float NormalizeRadians(float radians)
    {
        var wrapped = (radians + MathF.PI) % (2f * MathF.PI);
        if (wrapped < 0f)
            wrapped += 2f * MathF.PI;
        return wrapped - MathF.PI;
    }
}
