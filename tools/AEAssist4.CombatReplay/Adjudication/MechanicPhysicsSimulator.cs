using System.Globalization;
using System.Numerics;
using AEAssist4.Mechanics;

namespace AEAssist4.CombatReplay.Adjudication;

/// <summary>
/// 机制物理仿真器：
/// 在无头回放中真实应用 <see cref="EncounterMechanicSink"/> 发射的击退/吸引（<see cref="EncounterMechanicSink.Knockbacks"/>）、
/// 强制移动（<see cref="EncounterMechanicSink.ForcedMarches"/>）与冰面滑行（<see cref="EncounterMechanicSink.ThinIces"/>）位移，
/// 并对突进/位移技能执行中段扫描碰撞检测（静态致死危险区、瞬移屏障与场地边界）。
/// </summary>
public sealed class MechanicPhysicsSimulator
{
    private const float ResolveWindowGraceSec = 0.10f;
    private const float DashTransitResolveHorizonSec = 0.40f;
    private const float DashLethalWeightThreshold = 1.5f;
    private const float ArenaOutOfBoundsToleranceYalms = 0.50f;

    private readonly HashSet<int> _appliedEvents = [];

    /// <summary>重置已应用物理事件的去重表。</summary>
    public void Reset()
    {
        _appliedEvents.Clear();
    }

    /// <summary>
    /// 在当前仿真帧检查并应用到达结算时刻的击退、强制移动或冰面滑行位移（每起事件严格去重仅生效一次）。
    /// </summary>
    public bool TryApplyKnockbackAndSlide(
        float nowSec,
        float dtSec,
        bool hasKbImmunity,
        EncounterMechanicSink sink,
        ref Vector2 playerPosXZ,
        out string? appliedReason)
    {
        appliedReason = null;
        if (sink is null || !float.IsFinite(nowSec) || !IsFinite(playerPosXZ))
            return false;

        var effectiveDt = float.IsFinite(dtSec) && dtSec > 0f ? dtSec : 0.017f;

        // 1. 击退与径向吸引。
        var knockbacks = sink.Knockbacks;
        for (var i = 0; i < knockbacks.Length; i++)
        {
            ref readonly var kb = ref knockbacks[i];
            if (!float.IsFinite(kb.EndSec) || kb.EndSec <= 0f)
                continue;
            if (!IsCrossingResolveTime(nowSec, effectiveDt, kb.EndSec))
                continue;
            if (hasKbImmunity && kb.ImmuneCanNegate)
                continue;

            var key = HashCode.Combine(
                1,
                kb.ActionId,
                kb.SourceEntityId,
                kb.IsRadial,
                QuantizeHalfSec(kb.EndSec),
                (int)MathF.Round(kb.DistanceYalms * 2f));
            if (!_appliedEvents.Add(key))
                continue;

            var preImage = kb.ToKnockbackPreImage();
            var landing = preImage.ComputeLandingPoint(playerPosXZ);
            if (!IsFinite(landing))
                continue;

            if ((kb.StopAtWall || kb.StopAfterWall) && sink.HasArenaBounds && !sink.ArenaBounds.IsUnbounded)
            {
                var move = landing - playerPosXZ;
                var moveDist = move.Length();
                if (moveDist > 1e-5f)
                {
                    var moveDir = move / moveDist;
                    if (sink.ArenaBounds.TryRaycastExit(playerPosXZ, moveDir, moveDist, out _, out var exitPt, applyPlayerInset: true))
                        landing = exitPt;
                    else if (sink.ArenaBounds.SignedDistanceInside(landing, applyPlayerInset: true) < 0f)
                        landing = sink.ArenaBounds.ClampInside(landing, applyPlayerInset: true);
                }
            }

            if (Vector2.DistanceSquared(playerPosXZ, landing) <= 1e-6f)
                continue;

            playerPosXZ = landing;
            appliedReason = string.Create(
                CultureInfo.InvariantCulture,
                $"knockback(action={kb.ActionId},radial={kb.IsRadial},dist={kb.DistanceYalms:F1}y)");
            return true;
        }

        // 2. 强制移动（ForcedMarch）。
        var marches = sink.ForcedMarches;
        for (var i = 0; i < marches.Length; i++)
        {
            ref readonly var fm = ref marches[i];
            if (!float.IsFinite(fm.EndSec) || fm.EndSec <= 0f || !float.IsFinite(fm.DistanceYalms) || fm.DistanceYalms <= 0.05f)
                continue;
            if (!IsCrossingResolveTime(nowSec, effectiveDt, fm.EndSec))
                continue;

            var key = HashCode.Combine(
                2,
                fm.ActionId,
                QuantizeHalfSec(fm.EndSec),
                (int)MathF.Round(fm.DistanceYalms * 2f));
            if (!_appliedEvents.Add(key))
                continue;

            var dir = MechanicsMath.DirectionFromFacing(fm.DirectionRad);
            var landing = ComputeLinearSlideLanding(playerPosXZ, dir, fm.DistanceYalms, fm.StopAtWall || fm.StopAfterWall, sink);
            if (!IsFinite(landing) || Vector2.DistanceSquared(playerPosXZ, landing) <= 1e-6f)
                continue;

            playerPosXZ = landing;
            appliedReason = string.Create(
                CultureInfo.InvariantCulture,
                $"forced-march(dist={fm.DistanceYalms:F1}y,dir={fm.DirectionRad:F2}rad)");
            return true;
        }

        // 3. 冰面滑行（ThinIce）。
        var thinIces = sink.ThinIces;
        for (var i = 0; i < thinIces.Length; i++)
        {
            ref readonly var ti = ref thinIces[i];
            if (!float.IsFinite(ti.EndSec) || ti.EndSec <= 0f || !float.IsFinite(ti.DistanceYalms) || ti.DistanceYalms <= 0.05f)
                continue;
            if (!IsCrossingResolveTime(nowSec, effectiveDt, ti.EndSec))
                continue;

            var key = HashCode.Combine(
                3,
                ti.ActionId,
                QuantizeHalfSec(ti.EndSec),
                (int)MathF.Round(ti.DistanceYalms * 2f));
            if (!_appliedEvents.Add(key))
                continue;

            var dir = MechanicsMath.DirectionFromFacing(ti.DirectionRad);
            var landing = ComputeLinearSlideLanding(playerPosXZ, dir, ti.DistanceYalms, ti.StopAtWall || ti.StopAfterWall, sink);
            if (!IsFinite(landing) || Vector2.DistanceSquared(playerPosXZ, landing) <= 1e-6f)
                continue;

            playerPosXZ = landing;
            appliedReason = string.Create(
                CultureInfo.InvariantCulture,
                $"thin-ice(dist={ti.DistanceYalms:F1}y,dir={ti.DirectionRad:F2}rad)");
            return true;
        }

        return false;
    }

    /// <summary>
    /// 对突进/位移线段 <paramref name="fromXZ"/> 到 <paramref name="toXZ"/> 执行多点扫掠碰撞校验：
    /// 命中活跃瞬移屏障、即将结算或高危静态危险原语或穿越场地深渊/边界时返回 <c>true</c>。
    /// </summary>
    public bool CheckDashSweepCollision(
        Vector2 fromXZ,
        Vector2 toXZ,
        EncounterMechanicSink sink,
        float nowSec)
    {
        if (sink is null || !IsFinite(fromXZ) || !IsFinite(toXZ) || !float.IsFinite(nowSec))
            return false;

        var dist = Vector2.Distance(fromXZ, toXZ);
        var steps = Math.Clamp((int)MathF.Ceiling(dist), 4, 24);
        var hazards = sink.Hazards;
        var hasArena = sink.HasArenaBounds && !sink.ArenaBounds.IsUnbounded;

        for (var s = 0; s <= steps; s++)
        {
            var t = s / (float)steps;
            var pt = Vector2.Lerp(fromXZ, toXZ, t);
            var isEndpoint = s == steps;

            if (hasArena && sink.ArenaBounds.SignedDistanceInside(pt, applyPlayerInset: true) < -ArenaOutOfBoundsToleranceYalms)
            {
                if (!IsOnAnyWalkableIsland(sink.PlatformIslands, pt, nowSec))
                    return true;
            }

            for (var i = 0; i < hazards.Length; i++)
            {
                ref readonly var h = ref hazards[i];
                if (h.Certainty != HazardCertainty.DeterministicStatic)
                    continue;
                if (h.Kind == HazardKind.KnockbackPreImage || h.DangerWeight <= 0f)
                    continue;

                var hasActiveBlinkBarrier = h.BlinkBarrier.IsDefined
                    && nowSec >= h.BlinkBarrier.StartSec
                    && nowSec <= h.BlinkBarrier.EndSec;
                var isActiveNow = nowSec >= h.StartSec && nowSec <= h.EndSec;

                if (!hasActiveBlinkBarrier && !isActiveNow)
                    continue;

                // 途经中段仅拦阻显式瞬移屏障、即死/高危静态地板或处于突进耗时窗内即将判定的 AoE；落点直接拦阻一切活跃静态危险。
                if (!isEndpoint && !hasActiveBlinkBarrier && h.DangerWeight < DashLethalWeightThreshold && (h.EndSec - nowSec) > DashTransitResolveHorizonSec)
                    continue;

                var sdf = h.SignedDistanceAt(pt, nowSec);
                if (float.IsFinite(sdf) && sdf < 0f)
                    return true;
            }
        }

        return false;
    }

    private static Vector2 ComputeLinearSlideLanding(
        Vector2 originXZ,
        Vector2 dirUnit,
        float distanceYalms,
        bool stopAtWall,
        EncounterMechanicSink sink)
    {
        var landing = originXZ + (dirUnit * distanceYalms);
        if (stopAtWall && sink.HasArenaBounds && !sink.ArenaBounds.IsUnbounded)
        {
            if (sink.ArenaBounds.TryRaycastExit(originXZ, dirUnit, distanceYalms, out _, out var exitPt, applyPlayerInset: true))
                return exitPt;
            if (sink.ArenaBounds.SignedDistanceInside(landing, applyPlayerInset: true) < 0f)
                return sink.ArenaBounds.ClampInside(landing, applyPlayerInset: true);
        }

        return landing;
    }

    private static bool IsOnAnyWalkableIsland(ReadOnlySpan<PlatformIslandSpec> islands, Vector2 posXZ, float nowSec)
    {
        for (var i = 0; i < islands.Length; i++)
        {
            ref readonly var island = ref islands[i];
            if (!island.IsWalkableAt(nowSec))
                continue;
            var bounds = island.Bounds.ToArenaBounds();
            if (!bounds.IsUnbounded && bounds.SignedDistanceInside(posXZ, applyPlayerInset: true) >= -ArenaOutOfBoundsToleranceYalms)
                return true;
        }

        return false;
    }

    private static bool IsCrossingResolveTime(float nowSec, float effectiveDt, float resolveAtSec) =>
        nowSec >= resolveAtSec - effectiveDt - 1e-4f && nowSec <= resolveAtSec + ResolveWindowGraceSec;

    private static int QuantizeHalfSec(float sec) =>
        float.IsFinite(sec) ? (int)MathF.Round(sec * 2f) : 0;

    private static bool IsFinite(Vector2 v) => float.IsFinite(v.X) && float.IsFinite(v.Y);
}
