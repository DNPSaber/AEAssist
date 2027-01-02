using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;

namespace AEAssist4.Mechanics;

/// <summary>
/// 跨副本通用的「击退读条结束后在途保活（Post-Cast Knockback Hold）」追踪器（纯库、零 Dalamud/Core 依赖、热路径零堆分配）：
/// 覆盖 FFXIV 读条结束（CastFinished）到服务器实际位移生效之间的 ~0.5–0.8s 应用延迟，
/// 防止求解器在击退逆像提前消失后驱使角色向外狂奔、随后再被击退推出场地触碰即死圈。
/// </summary>
public sealed class PostCastKnockbackHoldTracker
{
    /// <summary>单帧最多跟踪与保活的击退槽位数量（与宿主击退缓冲容量对齐）。</summary>
    public const int MaxKnockbacks = 8;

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

    private readonly TrackedLiveKnockback[] _trackedLiveKnockbacks = new TrackedLiveKnockback[MaxKnockbacks];
    private readonly TrackedLiveKnockback[] _currentLiveKnockbacks = new TrackedLiveKnockback[MaxKnockbacks];
    private readonly PostCastKnockbackEntry[] _postCastKnockbacks = new PostCastKnockbackEntry[MaxKnockbacks];
    private int _trackedLiveKnockbackCount;
    private int _currentLiveCount;
    private float _lastKnockbackTrackNowSec = float.NegativeInfinity;
    private uint _lastKnockbackTrackTerritoryId;

    /// <summary>清空全部在途保活状态与帧间活跃击退快照。</summary>
    public void Reset()
    {
        ClearTrackedAndPostCastState();
        ClearCurrentLive();
    }

    /// <summary>清空本帧待提交的活跃击退暂存列表（在每帧收集 <see cref="RecordCurrentLive"/> 前调用）。</summary>
    public void ClearCurrentLive()
    {
        if (_currentLiveCount > 0)
        {
            Array.Clear(_currentLiveKnockbacks, 0, _currentLiveCount);
            _currentLiveCount = 0;
        }
    }

    /// <summary>记录本帧仍处于活跃阶段的本地击退及是否已被防击退/免疫豁免。</summary>
    public void RecordCurrentLive(in KinematicsSpec spec, bool wasExempt)
    {
        if (_currentLiveCount < _currentLiveKnockbacks.Length)
        {
            _currentLiveKnockbacks[_currentLiveCount++] = new TrackedLiveKnockback
            {
                Spec = spec,
                WasExempt = wasExempt
            };
        }
    }

    /// <summary>
    /// 推进读条结束后的击退保活状态机，并将仍需保活的 <see cref="HazardKind.KnockbackPreImage"/> 写入目标缓冲。
    /// </summary>
    /// <param name="arena">当前场地边界。</param>
    /// <param name="playerXZ">玩家当前水平坐标 XZ。</param>
    /// <param name="nowSec">当前逻辑时刻（秒）。</param>
    /// <param name="territoryId">当前区域 TerritoryId（切区时重置状态）。</param>
    /// <param name="inCombat">是否处于战斗中。</param>
    /// <param name="isDead">本地玩家是否死亡。</param>
    /// <param name="hasAntiKnockbackImmunity">本地玩家当前是否已观测到防击退免疫 Buff。</param>
    /// <param name="events">本帧战斗事件切片（零分配匹配 CastFinished/ActionEffect/CastCancelled）。</param>
    /// <param name="hazardDest">接收新发射保活危险原语的切片（自索引 0 起写入）。</param>
    /// <param name="actionIdDest">与 <paramref name="hazardDest"/> 一一对应的 ActionId 切片（自索引 0 起写入）。</param>
    /// <param name="hasActiveUnexemptLocalKb">若本帧存在任意活跃的未豁免保活击退则为 true。</param>
    /// <returns>本帧实际写入 <paramref name="hazardDest"/> 与 <paramref name="actionIdDest"/> 的条目数量。</returns>
    public int UpdateAndEmitHazards(
        in ArenaBounds arena,
        Vector2 playerXZ,
        float nowSec,
        uint territoryId,
        bool inCombat,
        bool isDead,
        bool hasAntiKnockbackImmunity,
        ReadOnlySpan<CombatEvent> events,
        Span<HazardPrimitive> hazardDest,
        Span<uint> actionIdDest,
        out bool hasActiveUnexemptLocalKb)
    {
        hasActiveUnexemptLocalKb = false;

        // 脱战、死亡、无界场地、切区或时钟回退时立刻清空在途保活状态。
        if (!inCombat
            || isDead
            || arena.IsUnbounded
            || territoryId != _lastKnockbackTrackTerritoryId
            || (float.IsFinite(_lastKnockbackTrackNowSec) && nowSec < _lastKnockbackTrackNowSec - 0.1f))
        {
            ClearTrackedAndPostCastState();
            if (inCombat && !isDead && !arena.IsUnbounded)
                RecordLiveKnockbacks(nowSec, territoryId);
            ClearCurrentLive();
            return 0;
        }

        var currentLive = _currentLiveKnockbacks.AsSpan(0, _currentLiveCount);

        // 1. 晋升上一帧活跃但本帧刚结束的未豁免击退。
        for (var i = 0; i < _trackedLiveKnockbackCount; i++)
        {
            ref readonly var prev = ref _trackedLiveKnockbacks[i];
            if (prev.WasExempt)
                continue;
            if (ContainsMatchingKnockback(currentLive, in prev.Spec))
                continue;
            if (prev.Spec.ImmuneCanNegate && hasAntiKnockbackImmunity)
                continue;
            if (HasMatchingEvent(events, CombatEventKind.CastCancelled, in prev.Spec))
                continue;

            var hasFinishOrEffect = HasMatchingEvent(events, CombatEventKind.CastFinished, in prev.Spec)
                || HasMatchingEvent(events, CombatEventKind.ActionEffect, in prev.Spec);
            if (!hasFinishOrEffect && (prev.Spec.EndSec - nowSec) > PostCastKnockbackMissingGraceSec)
                continue;

            ActivatePostCastHold(in prev.Spec, playerXZ, nowSec);
        }

        // 2. 维护活跃保活条目、检测高速击退位移早停，并输出保活逆像危险。
        var emitted = 0;
        var emitCap = Math.Min(hazardDest.Length, actionIdDest.Length);
        for (var slot = 0; slot < _postCastKnockbacks.Length; slot++)
        {
            ref var entry = ref _postCastKnockbacks[slot];
            if (!entry.Active)
                continue;

            var shouldClear = nowSec >= entry.ExpiresAtSec
                || ContainsMatchingKnockback(currentLive, in entry.Spec)
                || HasMatchingEvent(events, CombatEventKind.CastCancelled, in entry.Spec)
                || (entry.OriginalImmuneCanNegate && hasAntiKnockbackImmunity)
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
            if (emitted < emitCap)
            {
                var holdPrim = holdPreImage.ToHazardPrimitive(in arena, id: unchecked(PostCastKnockbackHazardIdBase ^ (uint)slot));
                hazardDest[emitted] = holdPrim;
                actionIdDest[emitted] = entry.Spec.ActionId;
                emitted++;
            }
            hasActiveUnexemptLocalKb = true;
        }

        // 3. 刷新本帧活跃击退跟踪快照并清空暂存列表。
        RecordLiveKnockbacks(nowSec, territoryId);
        ClearCurrentLive();
        return emitted;
    }

    private void ClearTrackedAndPostCastState()
    {
        Array.Clear(_trackedLiveKnockbacks, 0, _trackedLiveKnockbacks.Length);
        Array.Clear(_postCastKnockbacks, 0, _postCastKnockbacks.Length);
        _trackedLiveKnockbackCount = 0;
        _lastKnockbackTrackNowSec = float.NegativeInfinity;
        _lastKnockbackTrackTerritoryId = 0u;
    }

    private void RecordLiveKnockbacks(float nowSec, uint territoryId)
    {
        var count = Math.Min(_currentLiveCount, _trackedLiveKnockbacks.Length);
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
