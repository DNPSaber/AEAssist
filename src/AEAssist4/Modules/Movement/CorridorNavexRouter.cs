using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.Movement;

/// <summary>地面导航空间查询委托组（零分配值类型，避免在内部方法间层层透传 4 个独立委托）。</summary>
internal readonly record struct CorridorNavQueries(
    Func<Vector3, Vector3, bool>? HasLineOfSight,
    Func<Vector3, bool>? IsPointWalkable,
    Func<Vector3, Vector3, bool>? IsConnected,
    Func<Vector3, Vector3?>? NearestWalkablePoint)
{
    /// <summary>无 Navex 空间查询时的空集合。</summary>
    public static CorridorNavQueries None => default;
}

/// <summary>
/// 3D 走廊、高低差与拐角视线绕障路由器：
/// 封装地面视线防抖、高低差滞回、Navex 混合路由迟滞、锚点锁存、失败绕角点黑名单、拴绳连通钳位与走廊 AoE 路径安全校验。
/// </summary>
internal sealed class CorridorNavexRouter
{
    private const float NavexHeightDeltaExitYalms = CombatPositioningController.NavexHeightDeltaThresholdYalms * 0.75f;
    private const float LosSnapMaxHorizontalYalms = 4.0f;
    private const int MaxFailedLosDestinations = 8;
    private const float FailedLosDestMatchRadiusYalms = 1.5f;
    private const float FailedLosDestClearTargetMoveYalms = 2.0f;
    private static readonly float[] LosEscapeRingOffsetsYalms = [1.5f, 3.5f, 6.5f];

    private readonly Vector3[] _failedLosDestinations = new Vector3[MaxFailedLosDestinations];
    private int _failedLosDestCount;
    private int _failedLosDestWriteIdx;
    private Vector3 _failedLosAnchorPos;
    private bool _hasFailedLosAnchorPos;

    private bool _preferNavexActive;
    private bool _elevationOverrideActive;
    private float _losClearSinceSec = float.NegativeInfinity;
    private bool _hasObservedGroundLosClear;
    private float _groundLosBlockedSinceSec = float.NegativeInfinity;
    private float _groundLosClearSinceSec = float.NegativeInfinity;
    private bool _debouncedGroundLosBlocked;
    private bool _hasLockedNavexDest;
    private bool _lockedNavexWasLosBlocked;
    private Vector3 _lockedNavexDest;
    private ulong _lockedNavexAnchorId;
    private Vector3 _lockedNavexAnchorPos;
    private bool _hasLastSafeStandAngle;
    private float _lastSafeStandAngleRad;

    /// <summary>复位全部路由与防抖状态。</summary>
    public void ResetAll()
    {
        ClearMovementLatches();
        _elevationOverrideActive = false;
        _losClearSinceSec = float.NegativeInfinity;
        _hasObservedGroundLosClear = false;
        _groundLosBlockedSinceSec = float.NegativeInfinity;
        _groundLosClearSinceSec = float.NegativeInfinity;
        _debouncedGroundLosBlocked = false;
        ClearFailedLosDestinations();
    }

    /// <summary>切换目标时复位单目标防抖、高低差滞回与失败落点记录。</summary>
    public void ResetForTargetSwitch()
    {
        ClearLockedNavex();
        _hasLastSafeStandAngle = false;
        _elevationOverrideActive = false;
        _hasObservedGroundLosClear = false;
        _groundLosBlockedSinceSec = float.NegativeInfinity;
        _groundLosClearSinceSec = float.NegativeInfinity;
        _debouncedGroundLosBlocked = false;
        _losClearSinceSec = float.NegativeInfinity;
        ClearFailedLosDestinations();
    }

    /// <summary>清除移动与 Navex 锁存，保留单目标视线防抖与绕障失败记忆（供礼让平面机制与停稳使用）。</summary>
    public void ClearMovementLatches()
    {
        _preferNavexActive = false;
        ClearLockedNavex();
        _hasLastSafeStandAngle = false;
        _lastSafeStandAngleRad = 0f;
    }

    /// <summary>清除已锁定的 Navex 目标点。</summary>
    public void ClearLockedNavex()
    {
        _hasLockedNavexDest = false;
        _lockedNavexWasLosBlocked = false;
        _lockedNavexDest = Vector3.Zero;
        _lockedNavexAnchorId = 0UL;
        _lockedNavexAnchorPos = Vector3.Zero;
    }

    /// <summary>更新带防抖的地面视线通畅判定（新目标首次受阻 0ms 生效；既往通畅目标须持续受阻 >= 0.25s，恢复清晰 >= 0.35s）。</summary>
    public bool UpdateDebouncedGroundLos(bool rawGroundLosClear, float nowSec)
    {
        if (rawGroundLosClear)
        {
            _hasObservedGroundLosClear = true;
            _groundLosBlockedSinceSec = float.NegativeInfinity;
            if (_debouncedGroundLosBlocked)
            {
                if (float.IsNegativeInfinity(_groundLosClearSinceSec))
                    _groundLosClearSinceSec = nowSec;
                if ((nowSec - _groundLosClearSinceSec) >= CombatPositioningController.NavexLosClearExitHoldSec)
                {
                    _debouncedGroundLosBlocked = false;
                    _groundLosClearSinceSec = float.NegativeInfinity;
                }
            }
            return !_debouncedGroundLosBlocked;
        }

        _groundLosClearSinceSec = float.NegativeInfinity;
        if (_debouncedGroundLosBlocked)
            return false;

        if (!_hasObservedGroundLosClear)
        {
            _debouncedGroundLosBlocked = true;
            return false;
        }

        if (float.IsNegativeInfinity(_groundLosBlockedSinceSec))
            _groundLosBlockedSinceSec = nowSec;

        if ((nowSec - _groundLosBlockedSinceSec) >= CombatPositioningController.GroundLosBlockedDebounceSec)
        {
            _debouncedGroundLosBlocked = true;
            return false;
        }

        return true;
    }

    /// <summary>维护视线受阻时的失败寻路落点黑名单，防止重复乒乓。</summary>
    public void UpdateFailedLosTracking(bool losClear, Vector3 targetPos, in CombatPositioningNavexFeedback navexFeedback)
    {
        if (losClear)
        {
            ClearFailedLosDestinations();
            return;
        }

        if (_hasFailedLosAnchorPos
            && HorizontalDistance(targetPos, _failedLosAnchorPos) >= FailedLosDestClearTargetMoveYalms)
        {
            ClearFailedLosDestinations();
        }

        if (navexFeedback.HasPathFailure
            && navexFeedback.CurrentDestination is { } failedNavDest
            && IsFinite(failedNavDest))
        {
            RecordFailedLosDestination(failedNavDest, targetPos);
        }
    }

    /// <summary>判定当前目标是否存在需 3D Navex 爬坡的显著高度差（带 2.0y 进入 / 1.5y 退出滞回，并过滤平面场地内浮空/外墙首领）。</summary>
    public bool UpdateElevationObstacle(Vector3 playerPos, Vector3 targetPos, bool losClear, in CorridorNavQueries nav)
    {
        var threshold = _elevationOverrideActive
            ? NavexHeightDeltaExitYalms
            : CombatPositioningController.NavexHeightDeltaThresholdYalms;
        if (MathF.Abs(targetPos.Y - playerPos.Y) <= threshold)
        {
            _elevationOverrideActive = false;
            return false;
        }

        if (losClear && nav.IsPointWalkable is not null && !nav.IsPointWalkable(targetPos))
        {
            var snapped = nav.NearestWalkablePoint?.Invoke(targetPos);
            if (snapped is null || !IsFinite(snapped.Value) || MathF.Abs(snapped.Value.Y - playerPos.Y) <= threshold)
            {
                _elevationOverrideActive = false;
                return false;
            }
        }

        _elevationOverrideActive = true;
        return true;
    }

    /// <summary>更新直行与 Navex 寻路的混合路由迟滞（&gt;10.5y 或高差 &gt;2.0y 或无视线进 Navex；&lt;7.5y 且高差 &lt;=1.5y 且视线清晰 &gt;=0.35s 退直行）。</summary>
    public bool UpdatePreferNavexHysteresis(
        float moveHorizontalDist,
        float heightDelta,
        bool groundLosClear,
        bool feedbackLosBlocked,
        float nowSec)
    {
        if (!groundLosClear || feedbackLosBlocked)
        {
            _losClearSinceSec = float.NegativeInfinity;
            _preferNavexActive = true;
            return true;
        }

        if (float.IsNegativeInfinity(_losClearSinceSec))
            _losClearSinceSec = nowSec;

        if (_preferNavexActive)
        {
            if (moveHorizontalDist < CombatPositioningController.NavexExitDistanceYalms
                && heightDelta <= NavexHeightDeltaExitYalms
                && (nowSec - _losClearSinceSec) >= CombatPositioningController.NavexLosClearExitHoldSec)
            {
                _preferNavexActive = false;
            }
        }
        else if (moveHorizontalDist > CombatPositioningController.NavexEnterDistanceYalms
            || heightDelta > CombatPositioningController.NavexHeightDeltaThresholdYalms)
        {
            _preferNavexActive = true;
        }

        return _preferNavexActive;
    }

    /// <summary>在视线受阻时选择目标侧可行走、连通且未失败的 3D Navex 绕角落点。</summary>
    public Vector3 ResolveLosBlockedDestination(
        Vector3 playerPos,
        Vector3 targetPos,
        float combinedHitbox,
        ReadOnlySpan<PartyMemberSnapshot> party,
        ulong playerId,
        ReadOnlySpan<HazardPrimitive> activeHazards,
        in CorridorNavQueries nav,
        in CombatPositioningNavexFeedback navexFeedback,
        float nowSec,
        float hazardMargin)
    {
        var alreadyNearTarget = HorizontalDistance(playerPos, targetPos) <= MathF.Max(1.2f, combinedHitbox + 0.5f);
        if (!alreadyNearTarget && !IsFailedLosDestination(targetPos))
        {
            var directTarget = ResolveWalkableTargetOrSnap(playerPos, targetPos, in nav);
            if (directTarget is { } validDirect
                && !IsFailedLosDestination(validDirect)
                && (activeHazards.Length == 0 || !IsPointInsideAnyHazard(activeHazards, new Vector2(validDirect.X, validDirect.Z), nowSec, hazardMargin)))
            {
                return validDirect;
            }
        }

        const int AngleSamples = 8;
        var foundWithLos = false;
        var bestLosScore = float.PositiveInfinity;
        var bestLosDest = targetPos;
        var foundConnected = false;
        var bestConnectedScore = float.PositiveInfinity;
        var bestConnectedDest = targetPos;

        for (var r = 0; r < LosEscapeRingOffsetsYalms.Length; r++)
        {
            var radius = combinedHitbox + LosEscapeRingOffsetsYalms[r];
            for (var i = 0; i < AngleSamples; i++)
            {
                var angle = (MathF.PI * 2f * i) / AngleSamples;
                var cand = new Vector3(
                    targetPos.X + (MathF.Cos(angle) * radius),
                    targetPos.Y,
                    targetPos.Z + (MathF.Sin(angle) * radius));

                if ((alreadyNearTarget || navexFeedback.HasPathFailure || _failedLosDestCount > 0)
                    && HorizontalDistance(playerPos, cand) < 1.25f)
                {
                    continue;
                }
                if (IsFailedLosDestination(cand)
                    || (nav.IsPointWalkable is not null && !nav.IsPointWalkable(cand))
                    || (nav.IsConnected is not null && !nav.IsConnected(playerPos, cand))
                    || (activeHazards.Length > 0 && IsPointInsideAnyHazard(activeHazards, new Vector2(cand.X, cand.Z), nowSec, hazardMargin)))
                {
                    continue;
                }

                var distToPlayer = HorizontalDistance(playerPos, cand);
                if (nav.HasLineOfSight is null || nav.HasLineOfSight(cand, targetPos))
                {
                    if (distToPlayer < bestLosScore)
                    {
                        bestLosScore = distToPlayer;
                        bestLosDest = cand;
                        foundWithLos = true;
                    }
                }
                else if (distToPlayer < bestConnectedScore)
                {
                    bestConnectedScore = distToPlayer;
                    bestConnectedDest = cand;
                    foundConnected = true;
                }
            }
        }

        if (foundWithLos)
            return bestLosDest;
        if (foundConnected)
            return bestConnectedDest;

        // 目标悬空或贴台边不可达：回退至更靠近目标且连通的存活坦克队友位置。
        for (var i = 0; i < party.Length; i++)
        {
            ref readonly var m = ref party[i];
            if (m.ObjectId == 0UL || m.ObjectId == playerId || m.IsDead == true
                || CombatPositioningController.ResolveEffectiveRole(m.JobId, m.Role) != JobRole.Tank
                || m.PositionYalms is not { } tankPos || !IsFinite(tankPos))
            {
                continue;
            }

            if (HorizontalDistance(tankPos, targetPos) + 1.0f < HorizontalDistance(playerPos, targetPos)
                && HorizontalDistance(playerPos, tankPos) > 1.25f
                && !IsFailedLosDestination(tankPos)
                && (nav.IsPointWalkable is null || nav.IsPointWalkable(tankPos))
                && (nav.IsConnected is null || nav.IsConnected(playerPos, tankPos)))
            {
                return tankPos;
            }
        }

        return targetPos;
    }

    /// <summary>按当前节点拴绳半径钳位落点，校验可行走性与连通性，且在视线受阻或走廊一波流追击交战目标时绝不钳回射程外或已失败落点。</summary>
    public Vector3 ApplyLeashClamp(
        Vector3 playerPos,
        Vector3 desiredDest,
        bool losClear,
        in CombatPositioningDutyContext dutyContext,
        in CorridorNavQueries nav,
        Vector3? engagedTargetPos = null,
        float engagedMaxAttackRangeYalms = 0f)
    {
        if (dutyContext.LeashRadiusYalms <= 0f || !IsFinite(dutyContext.AnchorPosition))
            return desiredDest;

        var clamped = ClampToRadius(desiredDest, dutyContext.AnchorPosition, dutyContext.LeashRadiusYalms);
        if (Vector3.DistanceSquared(clamped, desiredDest) <= 1e-4f)
            return desiredDest;

        // 非首领走廊持战期追击已被一波流拉出旧锚点拴绳的交战目标时，若钳位会把玩家拦在攻击射程外则放行原落点，避免卡在旧路点 25y 边沿打不到怪。
        var targetPos = engagedTargetPos.GetValueOrDefault();
        var allowBeyondCorridorLeash = dutyContext.IsNonBossCombatHold
            && engagedTargetPos.HasValue
            && IsFinite(targetPos)
            && engagedMaxAttackRangeYalms > 0f;
        var desiredWithinRange = allowBeyondCorridorLeash
            && HorizontalDistance(desiredDest, targetPos) <= engagedMaxAttackRangeYalms + 0.5f;

        if (IsLeashCandidateValid(playerPos, clamped, losClear, in nav)
            && (!desiredWithinRange || HorizontalDistance(clamped, targetPos) <= engagedMaxAttackRangeYalms + 0.5f))
        {
            return clamped;
        }

        var snapped = nav.NearestWalkablePoint?.Invoke(clamped);
        if (snapped is { } validSnapped
            && IsFinite(validSnapped)
            && HorizontalDistance(validSnapped, dutyContext.AnchorPosition) <= dutyContext.LeashRadiusYalms + 1.5f
            && IsLeashCandidateValid(playerPos, validSnapped, losClear, in nav)
            && (!desiredWithinRange || HorizontalDistance(validSnapped, targetPos) <= engagedMaxAttackRangeYalms + 0.5f))
        {
            return validSnapped;
        }

        if (desiredWithinRange)
        {
            var resolved = ResolveWalkableTargetOrSnap(playerPos, desiredDest, in nav);
            return resolved ?? desiredDest;
        }

        return losClear ? clamped : desiredDest;
    }

    /// <summary>Navex 寻路期间锁定稳定落点，仅在锚点明显位移、寻路失败或落点不再安全时重算。</summary>
    public Vector3 ResolveLockedNavexDestination(
        Vector3 playerPos,
        ulong anchorId,
        Vector3 anchorPos,
        Vector3 freshDest,
        bool isLosBlocked,
        in CombatPositioningNavexFeedback navexFeedback,
        in CombatPositioningDutyContext dutyContext,
        ReadOnlySpan<HazardPrimitive> activeHazards,
        float nowSec,
        float hazardMargin)
    {
        // 已到达旧落点但仍需接近时，使用当前站位需求。微小锚点位移也可能让旧落点留在射程外。
        var reached = navexFeedback.Status == MacroNavigationStatus.Arrived
            && navexFeedback.CurrentDestination == _lockedNavexDest;
        if (_hasLockedNavexDest && !reached
            && _lockedNavexAnchorId == anchorId
            && _lockedNavexWasLosBlocked == isLosBlocked
            && !navexFeedback.HasPathFailure)
        {
            var arrivedWhileBlocked = isLosBlocked && HorizontalDistance(playerPos, _lockedNavexDest) <= 1.0f;
            var anchorMovedSq = HorizontalDistanceSquared(anchorPos, _lockedNavexAnchorPos);
            var anchorHeightDelta = MathF.Abs(anchorPos.Y - _lockedNavexAnchorPos.Y);
            var withinLeash = dutyContext.LeashRadiusYalms <= 0f
                || !IsFinite(dutyContext.AnchorPosition)
                || HorizontalDistance(_lockedNavexDest, dutyContext.AnchorPosition) <= dutyContext.LeashRadiusYalms + 0.5f;
            var destSafe = activeHazards.Length == 0
                || !IsPointInsideAnyHazard(activeHazards, new Vector2(_lockedNavexDest.X, _lockedNavexDest.Z), nowSec, hazardMargin);

            if (!arrivedWhileBlocked
                && anchorMovedSq < CombatPositioningController.NavexAnchorRecomputeMoveYalms * CombatPositioningController.NavexAnchorRecomputeMoveYalms
                && anchorHeightDelta <= 1.0f
                && (isLosBlocked || withinLeash || dutyContext.IsNonBossCombatHold)
                && destSafe)
            {
                return _lockedNavexDest;
            }
        }

        _hasLockedNavexDest = true;
        _lockedNavexWasLosBlocked = isLosBlocked;
        _lockedNavexDest = freshDest;
        _lockedNavexAnchorId = anchorId;
        _lockedNavexAnchorPos = anchorPos;
        return freshDest;
    }

    /// <summary>当目标点位于走廊不可行走或断连区时，尝试改用可行走目标本体或其同层最近吸附点。</summary>
    public static Vector3? ResolveWalkableTargetOrSnap(Vector3 playerPos, Vector3 targetPos, in CorridorNavQueries nav)
    {
        var walkable = nav.IsPointWalkable is null || nav.IsPointWalkable(targetPos);
        var connected = nav.IsConnected is null || nav.IsConnected(playerPos, targetPos);
        if (walkable && connected)
            return targetPos;

        var snappedOpt = nav.NearestWalkablePoint?.Invoke(targetPos);
        if (snappedOpt is { } snapped
            && IsFinite(snapped)
            && HorizontalDistance(snapped, targetPos) <= LosSnapMaxHorizontalYalms
            && (nav.IsConnected is null || nav.IsConnected(playerPos, snapped)))
        {
            return snapped;
        }

        return null;
    }

    /// <summary>校验走廊接敌落点与路径线段是否避开已知 AoE；若被覆盖则在安全环上搜索绕行落点并刷新 Navex 路由。</summary>
    public bool TryEnsureSafeDestination(
        ReadOnlySpan<HazardPrimitive> activeHazards,
        Vector3 playerPos,
        Vector3 targetPos,
        float combinedHitbox,
        ulong navexAnchorId,
        Vector3 navexAnchorPos,
        bool groundLosClear,
        bool feedbackLosBlocked,
        in CombatPositioningDutyContext dutyContext,
        in CorridorNavQueries nav,
        float nowSec,
        float prefMargin,
        float hardMargin,
        ref Vector3 desiredDest,
        ref bool preferNavex,
        bool requiresVerifiedPath = false)
    {
        if (activeHazards.Length == 0)
        {
            _hasLastSafeStandAngle = false;
            return true;
        }

        var playerXZ = new Vector2(playerPos.X, playerPos.Z);
        var destXZ = new Vector2(desiredDest.X, desiredDest.Z);
        var isPathSafe = !preferNavex
            ? IsDestinationAndSegmentSafe(activeHazards, playerXZ, destXZ, nowSec, prefMargin)
            : (!IsPointInsideAnyHazard(activeHazards, destXZ, nowSec, prefMargin)
                && (!groundLosClear || IsDestinationAndSegmentSafe(activeHazards, playerXZ, destXZ, nowSec, prefMargin)));
        if (isPathSafe)
        {
            _hasLastSafeStandAngle = false;
            return true;
        }

        var ringRadius = MathF.Max(combinedHitbox + 1.0f, HorizontalDistance(targetPos, desiredDest));
        var checkSegment = !preferNavex || groundLosClear;
        if (!TryFindSafeStandPoint(activeHazards, playerPos, targetPos, ringRadius, in dutyContext, nowSec, prefMargin, checkSegment, nav.IsPointWalkable, out var safeDest, out var chosenAngle)
            && !(hardMargin < prefMargin - 1e-3f
                && TryFindSafeStandPoint(activeHazards, playerPos, targetPos, ringRadius, in dutyContext, nowSec, hardMargin, checkSegment, nav.IsPointWalkable, out safeDest, out chosenAngle)))
        {
            return false;
        }

        desiredDest = safeDest;
        _hasLastSafeStandAngle = true;
        _lastSafeStandAngleRad = chosenAngle;

        var safeDist = HorizontalDistance(playerPos, desiredDest);
        var safeHeightDelta = MathF.Abs(desiredDest.Y - playerPos.Y);
        var safeLosClear = nav.HasLineOfSight is null || nav.HasLineOfSight(playerPos, desiredDest);
        preferNavex = requiresVerifiedPath
            || UpdatePreferNavexHysteresis(safeDist, safeHeightDelta, safeLosClear && groundLosClear, feedbackLosBlocked, nowSec);
        if (preferNavex)
        {
            _hasLockedNavexDest = true;
            _lockedNavexDest = desiredDest;
            _lockedNavexAnchorId = navexAnchorId;
            _lockedNavexAnchorPos = navexAnchorPos;
        }

        return true;
    }

    /// <summary>沿玩家至锚点连线计算距离锚点中心 <paramref name="desiredCenterDistance"/> 的理想站位点。</summary>
    public static Vector3 ComputeStandPoint(Vector3 playerPos, Vector3 anchorPos, float desiredCenterDistance)
    {
        var dx = playerPos.X - anchorPos.X;
        var dz = playerPos.Z - anchorPos.Z;
        var lenSq = (dx * dx) + (dz * dz);
        if (lenSq < 1e-6f)
            return anchorPos;

        var len = MathF.Sqrt(lenSq);
        if (len <= desiredCenterDistance)
            return playerPos;

        var scale = desiredCenterDistance / len;
        return new Vector3(anchorPos.X + (dx * scale), anchorPos.Y, anchorPos.Z + (dz * scale));
    }

    /// <summary>将点在 XZ 平面上钳位到指定圆心与最大半径内。</summary>
    public static Vector3 ClampToRadius(Vector3 point, Vector3 center, float maxRadius)
    {
        var dx = point.X - center.X;
        var dz = point.Z - center.Z;
        var lenSq = (dx * dx) + (dz * dz);
        if (lenSq <= maxRadius * maxRadius || lenSq < 1e-6f)
            return point;

        var scale = maxRadius / MathF.Sqrt(lenSq);
        return new Vector3(center.X + (dx * scale), point.Y, center.Z + (dz * scale));
    }

    /// <summary>按 0.5y 步长细采样校验起点至目标点线段是否全程避开活跃危险原语。</summary>
    public static bool IsDestinationAndSegmentSafe(
        ReadOnlySpan<HazardPrimitive> hazards,
        Vector2 startXZ,
        Vector2 destXZ,
        float nowSec,
        float marginYalms)
    {
        var dist = Vector2.Distance(startXZ, destXZ);
        var steps = Math.Clamp((int)MathF.Ceiling(dist / 0.5f), 2, 48);
        for (var s = 1; s <= steps; s++)
        {
            if (IsPointInsideAnyHazard(hazards, Vector2.Lerp(startXZ, destXZ, s / (float)steps), nowSec, marginYalms))
                return false;
        }
        return true;
    }

    /// <summary>判定 XZ 平面点是否落入任一当前活跃的危险原语安全外扩半径内。</summary>
    public static bool IsPointInsideAnyHazard(
        ReadOnlySpan<HazardPrimitive> hazards,
        Vector2 pointXZ,
        float nowSec,
        float marginYalms)
    {
        for (var i = 0; i < hazards.Length; i++)
        {
            ref readonly var h = ref hazards[i];
            if (h.DangerWeight <= 0f || h.EndSec <= nowSec)
                continue;
            if (h.SignedDistanceAt(pointXZ, MathF.Max(nowSec, h.StartSec)) < marginYalms)
                return true;
        }
        return false;
    }

    /// <summary>XZ 平面欧氏距离。</summary>
    public static float HorizontalDistance(Vector3 a, Vector3 b) => MathF.Sqrt(HorizontalDistanceSquared(a, b));

    /// <summary>XZ 平面欧氏距离平方。</summary>
    public static float HorizontalDistanceSquared(Vector3 a, Vector3 b)
    {
        var dx = a.X - b.X;
        var dz = a.Z - b.Z;
        return (dx * dx) + (dz * dz);
    }

    /// <summary>校验三维向量各分量是否为有限浮点数。</summary>
    public static bool IsFinite(Vector3 v) => float.IsFinite(v.X) && float.IsFinite(v.Y) && float.IsFinite(v.Z);

    private bool IsLeashCandidateValid(Vector3 playerPos, Vector3 candidate, bool losClear, in CorridorNavQueries nav) =>
        (nav.IsPointWalkable is null || nav.IsPointWalkable(candidate))
        && (nav.IsConnected is null || nav.IsConnected(playerPos, candidate))
        && (losClear || (HorizontalDistance(playerPos, candidate) > 1.25f && !IsFailedLosDestination(candidate)));

    private void ClearFailedLosDestinations()
    {
        _failedLosDestCount = 0;
        _failedLosDestWriteIdx = 0;
        _hasFailedLosAnchorPos = false;
        _failedLosAnchorPos = Vector3.Zero;
    }

    private void RecordFailedLosDestination(Vector3 failedDest, Vector3 targetPos)
    {
        _failedLosAnchorPos = targetPos;
        _hasFailedLosAnchorPos = true;

        var matchSq = FailedLosDestMatchRadiusYalms * FailedLosDestMatchRadiusYalms;
        for (var i = 0; i < _failedLosDestCount; i++)
        {
            if (HorizontalDistanceSquared(_failedLosDestinations[i], failedDest) <= matchSq)
                return;
        }

        _failedLosDestinations[_failedLosDestWriteIdx] = failedDest;
        _failedLosDestWriteIdx = (_failedLosDestWriteIdx + 1) % MaxFailedLosDestinations;
        if (_failedLosDestCount < MaxFailedLosDestinations)
            _failedLosDestCount++;
    }

    private bool IsFailedLosDestination(Vector3 candidate)
    {
        var matchSq = FailedLosDestMatchRadiusYalms * FailedLosDestMatchRadiusYalms;
        for (var i = 0; i < _failedLosDestCount; i++)
        {
            if (HorizontalDistanceSquared(_failedLosDestinations[i], candidate) <= matchSq)
                return true;
        }
        return false;
    }

    private bool TryFindSafeStandPoint(
        ReadOnlySpan<HazardPrimitive> hazards,
        Vector3 playerPos,
        Vector3 targetPos,
        float ringRadius,
        in CombatPositioningDutyContext dutyContext,
        float nowSec,
        float marginYalms,
        bool checkSegment,
        Func<Vector3, bool>? isPointWalkable,
        out Vector3 safeDest,
        out float chosenAngleRad)
    {
        const int Samples = 8;
        const float AngleStickinessBonusYalms = 1.5f;
        const float AngleStickinessWindowRad = 0.45f;

        var playerXZ = new Vector2(playerPos.X, playerPos.Z);
        var bestScore = float.PositiveInfinity;
        var found = false;
        safeDest = default;
        chosenAngleRad = 0f;

        for (var i = 0; i < Samples; i++)
        {
            var angle = (MathF.PI * 2f * i) / Samples;
            var cand = new Vector3(
                targetPos.X + (MathF.Cos(angle) * ringRadius),
                targetPos.Y,
                targetPos.Z + (MathF.Sin(angle) * ringRadius));
            var clampToAnchor = dutyContext.LeashRadiusYalms > 0f
                && IsFinite(dutyContext.AnchorPosition)
                && (!dutyContext.IsNonBossCombatHold
                    || HorizontalDistance(targetPos, dutyContext.AnchorPosition) <= dutyContext.LeashRadiusYalms + ringRadius);
            if (clampToAnchor)
                cand = ClampToRadius(cand, dutyContext.AnchorPosition, dutyContext.LeashRadiusYalms);

            var candXZ = new Vector2(cand.X, cand.Z);
            var safe = checkSegment
                ? IsDestinationAndSegmentSafe(hazards, playerXZ, candXZ, nowSec, marginYalms)
                : !IsPointInsideAnyHazard(hazards, candXZ, nowSec, marginYalms);
            if (!safe || (isPointWalkable is not null && !isPointWalkable(cand)))
                continue;

            var score = Vector2.Distance(playerXZ, candXZ);
            if (_hasLastSafeStandAngle && AngularDistanceRad(angle, _lastSafeStandAngleRad) <= AngleStickinessWindowRad)
                score = MathF.Max(0f, score - AngleStickinessBonusYalms);

            if (score < bestScore)
            {
                bestScore = score;
                safeDest = cand;
                chosenAngleRad = angle;
                found = true;
            }
        }

        return found;
    }

    private static float AngularDistanceRad(float a, float b)
    {
        var diff = (a - b) % (MathF.PI * 2f);
        if (diff > MathF.PI)
            diff -= MathF.PI * 2f;
        else if (diff < -MathF.PI)
            diff += MathF.PI * 2f;
        return MathF.Abs(diff);
    }
}
