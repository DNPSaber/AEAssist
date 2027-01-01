using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;

namespace AEAssist4.Mechanics;

/// <summary>
/// <see cref="CombatObjectiveBuilder"/> 的跨副本通用「击退读条结束后在途保活（Post-Cast Knockback Hold）」分部：
/// 覆盖 FFXIV 读条结束（CastFinished）到服务器实际位移生效之间的 ~0.5–0.8s 应用延迟，
/// 防止求解器在击退逆像提前消失后驱使角色向外狂奔、随后再被击退推出场地触碰即死圈。
/// </summary>
public sealed partial class CombatObjectiveBuilder
{
    private const float PostCastKnockbackHoldMaxSec = 0.85f;
    private const float PostCastKnockbackMissingGraceSec = 0.75f;
    private const float PostCastKnockbackMotionSpeedThresholdYps = 11.5f;
    private const float PostCastKnockbackStepMinYalms = 0.20f;
    private const float PostCastKnockbackCumSpeedThresholdYps = 9.5f;
    private const uint PostCastKnockbackHazardIdBase = 0x4B42_0100u;

    private struct TrackedLiveKnockback
    {
        public KinematicsSpec Spec;
        public bool WasExempt;
    }

    private struct PostCastKnockbackEntry
    {
        public bool Active;
        public KinematicsSpec Spec;
        public bool OriginalImmuneCanNegate;
        public float EnteredAtSec;
        public float ExpiresAtSec;
        public Vector2 AnchorPlayerPosXZ;
        public Vector2 LastPlayerPosXZ;
        public float LastSampleSec;
    }

    private readonly TrackedLiveKnockback[] _trackedLiveKnockbacks = new TrackedLiveKnockback[EncounterMechanicSink.MaxKnockbacks];
    private readonly TrackedLiveKnockback[] _currentLiveKnockbacks = new TrackedLiveKnockback[EncounterMechanicSink.MaxKnockbacks];
    private readonly PostCastKnockbackEntry[] _postCastKnockbacks = new PostCastKnockbackEntry[EncounterMechanicSink.MaxKnockbacks];
    private int _trackedLiveKnockbackCount;
    private float _lastKnockbackTrackNowSec = float.NegativeInfinity;
    private uint _lastKnockbackTrackTerritoryId;

    private void ClearKnockbackHoldState()
    {
        ClearTrackedAndPostCastState();
        Array.Clear(_currentLiveKnockbacks, 0, _currentLiveKnockbacks.Length);
    }

    private void ClearTrackedAndPostCastState()
    {
        Array.Clear(_trackedLiveKnockbacks, 0, _trackedLiveKnockbacks.Length);
        Array.Clear(_postCastKnockbacks, 0, _postCastKnockbacks.Length);
        _trackedLiveKnockbackCount = 0;
        _lastKnockbackTrackNowSec = float.NegativeInfinity;
        _lastKnockbackTrackTerritoryId = 0u;
    }

    private void UpdatePostCastKnockbackHold(
        in CombatFrame frame,
        in PerceptionFrameSnapshot perception,
        int currentLiveCount,
        ref int mergedCount,
        ref bool hasActiveUnexemptLocalKb)
    {
        var nowSec = perception.NowSec;
        var territoryId = frame.Header.TerritoryId;
        var arena = perception.Arena;
        var playerXZ = perception.PlayerXZ;

        // 脱战、死亡、无界场地、切区或时钟回退时立刻清空在途保活状态。
        var isDead = frame.Player.IsDead == true;
        if (!perception.InCombat
            || isDead
            || arena.IsUnbounded
            || territoryId != _lastKnockbackTrackTerritoryId
            || (float.IsFinite(_lastKnockbackTrackNowSec) && nowSec < _lastKnockbackTrackNowSec - 0.1f))
        {
            ClearTrackedAndPostCastState();
            if (perception.InCombat && !isDead && !arena.IsUnbounded)
            {
                RecordLiveKnockbacks(currentLiveCount, nowSec, territoryId);
            }
            return;
        }

        var events = frame.Events.Events.Span;

        // 1. 晋升上一帧活跃但本帧刚结束的未豁免击退。
        for (var i = 0; i < _trackedLiveKnockbackCount; i++)
        {
            ref readonly var prev = ref _trackedLiveKnockbacks[i];
            if (prev.WasExempt)
                continue;
            if (ContainsMatchingKnockback(_currentLiveKnockbacks.AsSpan(0, currentLiveCount), in prev.Spec))
                continue;
            if (prev.Spec.ImmuneCanNegate && perception.HasAntiKnockbackImmunity)
                continue;
            if (HasMatchingEvent(events, CombatEventKind.CastCancelled, in prev.Spec))
                continue;

            var hasFinishOrEffect = HasMatchingEvent(events, CombatEventKind.CastFinished, in prev.Spec)
                || HasMatchingEvent(events, CombatEventKind.ActionEffect, in prev.Spec);
            if (!hasFinishOrEffect && (prev.Spec.EndSec - nowSec) > PostCastKnockbackMissingGraceSec)
                continue;

            ActivatePostCastHold(in prev.Spec, playerXZ, nowSec);
        }

        // 2. 维护活跃保活条目、检测高速击退位移早停，并写入 _mergedHazards。
        for (var slot = 0; slot < _postCastKnockbacks.Length; slot++)
        {
            ref var entry = ref _postCastKnockbacks[slot];
            if (!entry.Active)
                continue;

            var shouldClear = nowSec >= entry.ExpiresAtSec
                || ContainsMatchingKnockback(_currentLiveKnockbacks.AsSpan(0, currentLiveCount), in entry.Spec)
                || HasMatchingEvent(events, CombatEventKind.CastCancelled, in entry.Spec)
                || (entry.OriginalImmuneCanNegate && perception.HasAntiKnockbackImmunity)
                || HasObservedKnockbackDisplacement(in entry, playerXZ, nowSec);

            if (shouldClear)
            {
                entry = default;
                continue;
            }

            entry.LastPlayerPosXZ = playerXZ;
            entry.LastSampleSec = nowSec;

            var holdPreImage = entry.Spec.ToKnockbackPreImage() with
            {
                ImpactSec = nowSec,
                EndSec = entry.ExpiresAtSec,
                CanBePreventedByAntiKnockback = false
            };
            if (mergedCount < _mergedHazards.Length)
            {
                var holdPrim = holdPreImage.ToHazardPrimitive(in arena, id: unchecked(PostCastKnockbackHazardIdBase ^ (uint)slot));
                _mergedHazards[mergedCount] = holdPrim;
                _mergedHazardMeta[mergedCount] = new HazardMetadata(entry.Spec.ActionId, holdPrim.Id, HazardSourceKind.Declarative);
                mergedCount++;
            }
            hasActiveUnexemptLocalKb = true;
        }

        // 3. 刷新本帧活跃击退跟踪快照。
        RecordLiveKnockbacks(currentLiveCount, nowSec, territoryId);
    }

    private void RecordLiveKnockbacks(int currentLiveCount, float nowSec, uint territoryId)
    {
        var count = Math.Min(currentLiveCount, _trackedLiveKnockbacks.Length);
        for (var i = 0; i < count; i++)
            _trackedLiveKnockbacks[i] = _currentLiveKnockbacks[i];
        _trackedLiveKnockbackCount = count;
        _lastKnockbackTrackNowSec = nowSec;
        _lastKnockbackTrackTerritoryId = territoryId;
    }

    private void ActivatePostCastHold(in KinematicsSpec spec, Vector2 playerXZ, float nowSec)
    {
        if (!float.IsFinite(spec.DistanceYalms) || MathF.Abs(spec.DistanceYalms) < 0.1f)
            return;

        var existingSlot = -1;
        var emptySlot = -1;
        for (var i = 0; i < _postCastKnockbacks.Length; i++)
        {
            if (_postCastKnockbacks[i].Active)
            {
                if (AreKnockbacksMatching(in _postCastKnockbacks[i].Spec, in spec))
                {
                    existingSlot = i;
                    break;
                }
            }
            else if (emptySlot < 0)
            {
                emptySlot = i;
            }
        }

        var slot = existingSlot >= 0 ? existingSlot : emptySlot;
        if (slot < 0)
            return;

        var expiresAt = nowSec + PostCastKnockbackHoldMaxSec;
        _postCastKnockbacks[slot] = new PostCastKnockbackEntry
        {
            Active = true,
            Spec = spec with
            {
                StartSec = nowSec,
                EndSec = expiresAt,
                ImmuneCanNegate = false
            },
            OriginalImmuneCanNegate = spec.ImmuneCanNegate,
            EnteredAtSec = nowSec,
            ExpiresAtSec = expiresAt,
            AnchorPlayerPosXZ = playerXZ,
            LastPlayerPosXZ = playerXZ,
            LastSampleSec = nowSec
        };
    }

    private static bool ContainsMatchingKnockback(ReadOnlySpan<TrackedLiveKnockback> list, in KinematicsSpec target)
    {
        for (var i = 0; i < list.Length; i++)
        {
            if (AreKnockbacksMatching(in list[i].Spec, in target))
                return true;
        }
        return false;
    }

    private static bool AreKnockbacksMatching(in KinematicsSpec a, in KinematicsSpec b)
    {
        if (a.ActionId != b.ActionId)
            return false;
        if (a.ActionId != 0u)
            return a.SourceEntityId == b.SourceEntityId;
        return a.SourceEntityId == b.SourceEntityId
            && Vector2.DistanceSquared(a.OriginXZ, b.OriginXZ) < 1.0f;
    }

    private static bool HasMatchingEvent(ReadOnlySpan<CombatEvent> events, CombatEventKind kind, in KinematicsSpec spec)
    {
        if (spec.ActionId == 0u)
            return false;
        for (var i = 0; i < events.Length; i++)
        {
            ref readonly var ev = ref events[i];
            if (ev.Kind != kind || ev.ActionId != spec.ActionId)
                continue;
            if (spec.SourceEntityId == 0UL || ev.ActorObjectId == spec.SourceEntityId)
                return true;
        }
        return false;
    }

    private static bool HasObservedKnockbackDisplacement(in PostCastKnockbackEntry entry, Vector2 playerXZ, float nowSec)
    {
        if (!TryResolveExpectedPushDirection(in entry, playerXZ, out var pushDir))
            return false;

        var dt = nowSec - entry.LastSampleSec;
        if (dt > 1e-4f && dt <= 0.25f)
        {
            var stepProj = Vector2.Dot(playerXZ - entry.LastPlayerPosXZ, pushDir);
            if (stepProj >= PostCastKnockbackStepMinYalms && (stepProj / dt) >= PostCastKnockbackMotionSpeedThresholdYps)
                return true;
        }

        var elapsed = nowSec - entry.EnteredAtSec;
        if (elapsed >= 0.10f)
        {
            var cumProj = Vector2.Dot(playerXZ - entry.AnchorPlayerPosXZ, pushDir);
            var minCum = MathF.Min(MathF.Abs(entry.Spec.DistanceYalms) * 0.45f, 3.0f);
            if (cumProj >= minCum && (cumProj / elapsed) >= PostCastKnockbackCumSpeedThresholdYps)
                return true;
        }

        return false;
    }

    private static bool TryResolveExpectedPushDirection(in PostCastKnockbackEntry entry, Vector2 playerXZ, out Vector2 pushDir)
    {
        ref readonly var spec = ref entry.Spec;
        if (spec.IsSplitLeftRight)
        {
            pushDir = KnockbackPreImage.ResolveSplitLeftRightDirection(spec.OriginXZ, spec.DirectionRad, entry.LastPlayerPosXZ);
            return true;
        }

        if (!spec.IsRadial)
        {
            var dir = MechanicsMath.DirectionFromFacing(spec.DirectionRad);
            if (spec.DistanceYalms < 0f || spec.IsPerpendicularPull)
                dir = -dir;
            var len = dir.Length();
            if (len > 1e-5f)
            {
                pushDir = dir / len;
                return true;
            }
            pushDir = Vector2.Zero;
            return false;
        }

        var radial = entry.LastPlayerPosXZ - spec.OriginXZ;
        var radialLen = radial.Length();
        if (radialLen >= KnockbackPreImage.AmbiguousRadialOriginRadiusYalms)
        {
            var dir = radial / radialLen;
            if (spec.DistanceYalms < 0f || spec.IsPerpendicularPull)
                dir = -dir;
            pushDir = dir;
            return true;
        }

        var fallback = playerXZ - entry.AnchorPlayerPosXZ;
        var fallbackLen = fallback.Length();
        if (fallbackLen > 1e-4f)
        {
            pushDir = fallback / fallbackLen;
            return true;
        }

        pushDir = Vector2.Zero;
        return false;
    }
}
