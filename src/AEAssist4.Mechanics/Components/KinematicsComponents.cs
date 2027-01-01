using System.Numerics;

namespace AEAssist4.Mechanics;

/// <summary>击退/吸引（Knockback）组件（支持最多 4 并发来源、径向/定向/左右分裂/反向拉扯、安全墙线段、停墙与作用范围门控）。</summary>
public sealed class Knockback : EncounterComponent
{
    /// <summary>最大并发击退来源槽位数。</summary>
    public const int MaxSources = 4;

    private struct KnockbackSource
    {
        public ulong CasterId;
        public Vector2 OriginXZ;
        public float DirectionRad;
        public float StartSec;
        public float EndSec;
    }

    private readonly KnockbackSource[] _sources = new KnockbackSource[MaxSources];
    private int _count;
    private SafeWallSegmentBuffer8 _safeWalls;
    private byte _safeWallCount;

    /// <summary>构造击退/吸引组件。</summary>
    public Knockback(
        EncounterModule module,
        uint actionId,
        float distanceYalms,
        bool isRadial = true,
        bool ignoreImmunity = false,
        bool isDrawIn = false,
        float? fixedDirectionRad = null,
        bool isSplitLeftRight = false,
        Vector2? fixedOriginXZ = null,
        SafeWallSegment[]? safeWalls = null,
        bool stopAtWall = false,
        bool stopAfterWall = false,
        float minDistanceYalms = 0f,
        bool isPerpendicularPull = false,
        HazardSpec? scopeShape = null,
        float scopeRectLengthYalms = 0f,
        float scopeRectHalfWidthYalms = 0f)
        : base(module)
    {
        ActionId = actionId;
        DistanceYalms = MathF.Max(0.5f, distanceYalms);
        IsRadial = !isSplitLeftRight && isRadial;
        IsSplitLeftRight = isSplitLeftRight;
        IgnoreImmunity = ignoreImmunity;
        IsDrawIn = isDrawIn;
        FixedDirectionRad = fixedDirectionRad;
        FixedOriginXZ = fixedOriginXZ;
        StopAtWall = stopAtWall;
        StopAfterWall = stopAfterWall;
        MinDistanceYalms = MathF.Max(0f, minDistanceYalms);
        IsPerpendicularPull = isPerpendicularPull;
        ScopeShape = scopeShape;
        ScopeRectLengthYalms = MathF.Max(0f, scopeRectLengthYalms);
        ScopeRectHalfWidthYalms = MathF.Max(0f, scopeRectHalfWidthYalms);

        if (safeWalls is not null)
            SetSafeWalls(safeWalls);
    }

    /// <summary>击退动作 ID。</summary>
    public uint ActionId { get; }
    /// <summary>击退距离。</summary>
    public float DistanceYalms { get; }
    /// <summary>是否为径向击退（false = 定向击退）。</summary>
    public bool IsRadial { get; }
    /// <summary>是否为左右分裂定向击退（+90° / -90°）。</summary>
    public bool IsSplitLeftRight { get; }
    /// <summary>是否无视防击退免疫。</summary>
    public bool IgnoreImmunity { get; }
    /// <summary>是否为吸引。</summary>
    public bool IsDrawIn { get; }
    /// <summary>可选固定定向击退方向弧度（优先于施法旋转角）。</summary>
    public float? FixedDirectionRad { get; }
    /// <summary>可选固定击退原点/分界线锚点（优先于施法者与地面坐标）。</summary>
    public Vector2? FixedOriginXZ { get; }
    /// <summary>碰场地边缘是否停下。</summary>
    public bool StopAtWall { get; }
    /// <summary>穿过墙体后是否立刻终止位移。</summary>
    public bool StopAfterWall { get; }
    /// <summary>最小击退距离（yalms）。</summary>
    public float MinDistanceYalms { get; }
    /// <summary>是否为反向/垂直拉扯（<c>DirBackward</c>）。</summary>
    public bool IsPerpendicularPull { get; }
    /// <summary>可选作用范围限制形状。</summary>
    public HazardSpec? ScopeShape { get; }
    /// <summary>可选按施法位置与朝向自动生成的矩形作用范围前向长度（&gt; 0 时优先于固定 <see cref="ScopeShape"/>）。</summary>
    public float ScopeRectLengthYalms { get; }
    /// <summary>可选按施法位置与朝向自动生成的矩形作用范围半宽。</summary>
    public float ScopeRectHalfWidthYalms { get; }
    /// <summary>已配置安全墙线段数量（0..8）。</summary>
    public int SafeWallCount => _safeWallCount;
    /// <summary>当前活跃击退来源数量。</summary>
    public int ActiveSourceCount => _count;

    /// <summary>设置安全墙阻挡线段列表（最多 8 条，零堆分配）。</summary>
    public void SetSafeWalls(ReadOnlySpan<SafeWallSegment> segments)
    {
        var count = Math.Min(segments.Length, 8);
        _safeWalls = default;
        for (var i = 0; i < count; i++)
            _safeWalls[i] = segments[i];
        _safeWallCount = (byte)count;
    }

    /// <summary>清空安全墙阻挡线段。</summary>
    public void ClearSafeWalls()
    {
        _safeWalls = default;
        _safeWallCount = 0;
    }

    /// <inheritdoc />
    public override void Reset()
    {
        Array.Clear(_sources, 0, _count);
        _count = 0;
    }

    /// <inheritdoc />
    public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
    {
        if (cast.ActionId != ActionId)
            return;

        var origin = FixedOriginXZ ?? (cast.HasLocation ? cast.LocationXZ : caster.PosXZ);
        var dir = FixedDirectionRad ?? cast.RotationRad;
        var endSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 4f;

        for (var i = 0; i < _count; i++)
        {
            if (_sources[i].CasterId == caster.EntityId)
            {
                _sources[i].OriginXZ = origin;
                _sources[i].DirectionRad = dir;
                _sources[i].StartSec = nowSec;
                _sources[i].EndSec = endSec;
                return;
            }
        }
        if (_count >= MaxSources)
            return;
        _sources[_count++] = new KnockbackSource
        {
            CasterId = caster.EntityId,
            OriginXZ = origin,
            DirectionRad = dir,
            StartSec = nowSec,
            EndSec = endSec
        };
    }

    /// <inheritdoc />
    public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
    {
        if (cast.ActionId != ActionId)
            return;
        RemoveByCaster(caster.EntityId);
    }

    /// <inheritdoc />
    public override void OnCastCancelled(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
    {
        if (cast.ActionId != ActionId)
            return;
        RemoveByCaster(caster.EntityId);
    }

    /// <inheritdoc />
    public override void OnActorDeath(in EncounterActor actor, float nowSec) => RemoveByCaster(actor.EntityId);

    /// <inheritdoc />
    public override void OnActorDestroyed(in EncounterActor actor, float nowSec) => RemoveByCaster(actor.EntityId);

    /// <inheritdoc />
    public override void Update(in EncounterWorldView world)
    {
        for (var i = _count - 1; i >= 0; i--)
        {
            ref var s = ref _sources[i];
            if (s.CasterId != 0UL && world.TryFindActor(s.CasterId, out var actor) && actor.IsCasting && actor.CastActionId == ActionId)
            {
                if (!FixedOriginXZ.HasValue && actor.HasCastLocation)
                    s.OriginXZ = actor.CastLocationXZ;
                if (!FixedDirectionRad.HasValue && float.IsFinite(actor.CastRotationRad))
                    s.DirectionRad = actor.CastRotationRad;
                if (actor.CastRemainingSec > 0.05f)
                    s.EndSec = MathF.Max(s.EndSec, world.NowSec + actor.CastRemainingSec);
            }
            if (world.NowSec > s.EndSec + 0.1f)
                RemoveAt(i);
        }
    }

    /// <inheritdoc />
    public override void RegisterOwnedIds(IMechanicSink sink)
    {
        if (ActionId != 0u)
            sink.RegisterOwnedActionId(ActionId);
    }

    /// <inheritdoc />
    public override void Emit(in EncounterWorldView world, IMechanicSink sink)
    {
        for (var i = 0; i < _count; i++)
        {
            ref readonly var s = ref _sources[i];
            var scope = ScopeRectLengthYalms > 0f && ScopeRectHalfWidthYalms > 0f
                ? HazardSpec.Rect(
                    s.OriginXZ,
                    s.DirectionRad,
                    ScopeRectLengthYalms,
                    ScopeRectHalfWidthYalms,
                    s.StartSec,
                    s.EndSec,
                    backLengthYalms: 0f,
                    actionId: ActionId)
                : ScopeShape;
            sink.SubmitKinematicsOverride(new KinematicsSpec
            {
                Kind = KinematicsKind.Knockback,
                ActionId = ActionId,
                SourceEntityId = s.CasterId,
                OriginXZ = s.OriginXZ,
                DirectionRad = s.DirectionRad,
                DistanceYalms = IsDrawIn ? -DistanceYalms : DistanceYalms,
                StartSec = s.StartSec,
                EndSec = s.EndSec,
                IsRadial = IsRadial,
                IsSplitLeftRight = IsSplitLeftRight,
                ImmuneCanNegate = !IgnoreImmunity,
                TargetPartyMask = PartyBitMask.All8,
                StopAtWall = StopAtWall,
                StopAfterWall = StopAfterWall,
                MinDistanceYalms = MinDistanceYalms,
                IsPerpendicularPull = IsPerpendicularPull,
                SafeWalls = _safeWalls,
                SafeWallCount = _safeWallCount,
                ScopeShape = scope
            });
        }
    }

    private void RemoveByCaster(ulong casterId)
    {
        for (var i = _count - 1; i >= 0; i--)
        {
            if (_sources[i].CasterId == casterId || casterId == 0UL)
                RemoveAt(i);
        }
    }

    private void RemoveAt(int index)
    {
        var remaining = _count - index - 1;
        if (remaining > 0) Array.Copy(_sources, index + 1, _sources, index, remaining);
        _sources[--_count] = default;
    }
}

/// <summary>强制移动（ForcedMarch）组件（支持最多 4 段连续 Debuff 队列及停墙语义）。</summary>
public sealed class ForcedMarch : EncounterComponent
{
    /// <summary>最大并发/串联强制移动段数。</summary>
    public const int MaxPendingMarches = 4;

    private struct MarchEntry
    {
        public uint StatusId;
        public float DirectionOffsetRad;
        public float StartSec;
        public float EndSec;
    }

    private readonly MarchEntry[] _marches = new MarchEntry[MaxPendingMarches];
    private int _count;

    /// <summary>构造强制移动组件。</summary>
    public ForcedMarch(
        EncounterModule module,
        uint forwardStatusId,
        uint backwardStatusId = 0u,
        uint leftStatusId = 0u,
        uint rightStatusId = 0u,
        float marchDistanceYalms = 12f,
        bool stopAtWall = false,
        bool stopAfterWall = false)
        : base(module)
    {
        ForwardStatusId = forwardStatusId;
        BackwardStatusId = backwardStatusId;
        LeftStatusId = leftStatusId;
        RightStatusId = rightStatusId;
        MarchDistanceYalms = MathF.Max(1f, marchDistanceYalms);
        StopAtWall = stopAtWall;
        StopAfterWall = stopAfterWall;
    }

    /// <summary>向前状态 ID。</summary>
    public uint ForwardStatusId { get; }
    /// <summary>向后状态 ID。</summary>
    public uint BackwardStatusId { get; }
    /// <summary>向左状态 ID。</summary>
    public uint LeftStatusId { get; }
    /// <summary>向右状态 ID。</summary>
    public uint RightStatusId { get; }
    /// <summary>移动距离。</summary>
    public float MarchDistanceYalms { get; }
    /// <summary>碰墙是否停下。</summary>
    public bool StopAtWall { get; }
    /// <summary>穿墙后是否终止。</summary>
    public bool StopAfterWall { get; }
    /// <summary>当前待执行强制移动段数。</summary>
    public int PendingCount => _count;

    /// <inheritdoc />
    public override void Reset()
    {
        Array.Clear(_marches, 0, _count);
        _count = 0;
    }

    /// <inheritdoc />
    public override void OnStatusGain(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
    {
        if (!actor.IsLocalPlayer)
            return;
        if (ForwardStatusId != 0u && status.StatusId == ForwardStatusId) Enqueue(status.StatusId, 0f, nowSec, status.RemainingSec);
        else if (BackwardStatusId != 0u && status.StatusId == BackwardStatusId) Enqueue(status.StatusId, MathF.PI, nowSec, status.RemainingSec);
        else if (LeftStatusId != 0u && status.StatusId == LeftStatusId) Enqueue(status.StatusId, MathF.PI * 0.5f, nowSec, status.RemainingSec);
        else if (RightStatusId != 0u && status.StatusId == RightStatusId) Enqueue(status.StatusId, -MathF.PI * 0.5f, nowSec, status.RemainingSec);
    }

    /// <inheritdoc />
    public override void OnStatusLose(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
    {
        if (!actor.IsLocalPlayer)
            return;
        for (var i = _count - 1; i >= 0; i--)
        {
            if (_marches[i].StatusId == status.StatusId)
                RemoveAt(i);
        }
    }

    /// <inheritdoc />
    public override void Update(in EncounterWorldView world)
    {
        for (var i = _count - 1; i >= 0; i--)
        {
            if (world.TryGetStatus(world.Player.EntityId, _marches[i].StatusId, out var status)
                && status.RemainingSec > 0f)
            {
                _marches[i].EndSec = world.NowSec + status.RemainingSec;
            }
            if (world.NowSec > _marches[i].EndSec + 0.25f)
                RemoveAt(i);
        }
    }

    /// <inheritdoc />
    public override void Emit(in EncounterWorldView world, IMechanicSink sink)
    {
        if (_count == 0)
            return;

        // 选择最早到期的强制移动段进行朝向求解。
        var earliestIdx = 0;
        for (var i = 1; i < _count; i++)
        {
            if (_marches[i].EndSec < _marches[earliestIdx].EndSec)
                earliestIdx = i;
        }

        ref readonly var m = ref _marches[earliestIdx];
        var optimalFacingRad = SolveOptimalFacingRad(in world, m.DirectionOffsetRad, MarchDistanceYalms, StopAtWall || StopAfterWall);
        sink.SubmitKinematicsOverride(new KinematicsSpec
        {
            Kind = KinematicsKind.ForcedMarch,
            OriginXZ = world.Player.PosXZ,
            DirectionRad = optimalFacingRad,
            MarchDirectionOffsetRad = m.DirectionOffsetRad,
            SolveOptimalFacing = true,
            DistanceYalms = MarchDistanceYalms,
            StartSec = m.StartSec,
            EndSec = m.EndSec,
            StopAtWall = StopAtWall,
            StopAfterWall = StopAfterWall,
            TargetPartyMask = world.PlayerSlot >= 0 ? PartyBitMask.FromSlot(world.PlayerSlot) : PartyBitMask.All8
        });
    }

    /// <summary>求解保持强制移动终点与路径落在场地边界内的最优玩家朝向弧度（零堆分配）。</summary>
    public static float SolveOptimalFacingRad(in EncounterWorldView world, float directionOffsetRad, float marchDistanceYalms, bool stopAtWall = false)
    {
        var arena = world.Arena.ToArenaBounds();
        return SolveOptimalFacingRad(
            world.Player.PosXZ,
            world.Player.FacingRad,
            in arena,
            directionOffsetRad,
            marchDistanceYalms,
            ReadOnlySpan<HazardPrimitive>.Empty,
            world.NowSec,
            safetyMarginYalms: 0.5f,
            stopAtWall: stopAtWall);
    }

    /// <summary>求解同时满足场地边界与避开活跃 AoE 危险的最优强制移动玩家朝向弧度（零堆分配）。</summary>
    public static float SolveOptimalFacingRad(
        in EncounterWorldView world,
        float directionOffsetRad,
        float marchDistanceYalms,
        ReadOnlySpan<HazardPrimitive> activeHazards,
        float evalSec,
        float safetyMarginYalms = 0.5f,
        bool stopAtWall = false)
    {
        var arena = world.Arena.ToArenaBounds();
        return SolveOptimalFacingRad(
            world.Player.PosXZ,
            world.Player.FacingRad,
            in arena,
            directionOffsetRad,
            marchDistanceYalms,
            activeHazards,
            evalSec,
            safetyMarginYalms,
            stopAtWall);
    }

    /// <summary>求解同时满足场地边界与避开活跃 AoE 危险的最优强制移动玩家朝向弧度（零堆分配）。</summary>
    public static float SolveOptimalFacingRad(
        Vector2 pos,
        float currentFacing,
        in ArenaBounds arena,
        float directionOffsetRad,
        float marchDistanceYalms,
        ReadOnlySpan<HazardPrimitive> activeHazards,
        float evalSec,
        float safetyMarginYalms = 0.5f,
        bool stopAtWall = false)
    {
        var domain = WalkableDomain.FromArena(arena);
        return SolveOptimalFacingRad(
            pos,
            currentFacing,
            in domain,
            directionOffsetRad,
            marchDistanceYalms,
            activeHazards,
            evalSec,
            safetyMarginYalms,
            stopAtWall);
    }

    /// <summary>求解同时满足组合可行走域（含动态地面网格与在线学习即死边界）及避开活跃 AoE 危险的最优强制移动玩家朝向弧度（零堆分配）。</summary>
    public static float SolveOptimalFacingRad(
        Vector2 pos,
        float currentFacing,
        in WalkableDomain domain,
        float directionOffsetRad,
        float marchDistanceYalms,
        ReadOnlySpan<HazardPrimitive> activeHazards,
        float evalSec,
        float safetyMarginYalms = 0.5f,
        bool stopAtWall = false)
    {
        var normCurrent = MechanicsMath.NormalizeSignedAngle(float.IsFinite(currentFacing) ? currentFacing : 0f);
        var hasBoundary = domain.HasWalkableConstraint;
        if (!hasBoundary && activeHazards.IsEmpty)
            return normCurrent;

        var dist = MathF.Max(0.5f, marchDistanceYalms);
        var marchDurationSec = Math.Clamp(dist / 6f, 0.5f, 4f);
        var bestFacing = normCurrent;
        var bestScore = float.NegativeInfinity;
        var hasGridOrCorridor = domain.FloorGrid is { HasData: true } || domain.CorridorPatch is not null;
        var startWalkable = hasBoundary && domain.ContainsWalkable(pos, evalSec);
        const int SampleCount = 24;

        for (var i = 0; i < SampleCount; i++)
        {
            var deltaAng = (MechanicsMath.TwoPi / SampleCount) * i;
            var candFacing = MechanicsMath.NormalizeSignedAngle(normCurrent + deltaAng);
            var marchDir = MechanicsMath.DirectionFromFacing(candFacing + directionOffsetRad);
            var landing = pos + (marchDir * dist);
            var clampedDist = dist;
            if (stopAtWall && hasBoundary)
            {
                if (!domain.Arena.IsUnbounded
                    && domain.Arena.TryRaycastExit(pos, marchDir, clampedDist, out var arenaExitDist, out var arenaExitPt, applyPlayerInset: true))
                {
                    landing = arenaExitPt;
                    clampedDist = MathF.Max(0f, arenaExitDist);
                }
                if (!domain.LearnedDeathwall.IsUnbounded
                    && domain.LearnedDeathwall.TryRaycastExit(pos, marchDir, clampedDist, out var dwExitDist, out var dwExitPt, applyPlayerInset: true)
                    && dwExitDist < clampedDist)
                {
                    landing = dwExitPt;
                    clampedDist = MathF.Max(0f, dwExitDist);
                }
                if (hasGridOrCorridor && startWalkable && !domain.ContainsWalkable(landing, evalSec))
                {
                    var lo = 0f;
                    var hi = 1f;
                    for (var iter = 0; iter < 8; iter++)
                    {
                        var mid = 0.5f * (lo + hi);
                        var probe = Vector2.Lerp(pos, landing, mid);
                        if (domain.ContainsWalkable(probe, evalSec))
                            lo = mid;
                        else
                            hi = mid;
                    }
                    landing = Vector2.Lerp(pos, landing, lo);
                    clampedDist *= lo;
                }
            }

            var endSdf = hasBoundary ? EvaluateWalkableDomainSdf(in domain, landing, evalSec) : 10f;

            // 检查中段采样，防止路径穿过场地中间空洞、动态地面缺口或即死边界。
            var pathMinSdf = endSdf;
            if (hasBoundary)
            {
                for (var s = 1; s <= 4; s++)
                {
                    var pt = pos + (marchDir * (clampedDist * (s * 0.2f)));
                    var segSdf = EvaluateWalkableDomainSdf(in domain, pt, evalSec);
                    if (segSdf < pathMinSdf)
                        pathMinSdf = segSdf;
                }
            }

            var turnPenalty = MathF.Abs(MechanicsMath.AngleDelta(normCurrent, candFacing)) * 0.15f;
            var score = pathMinSdf - turnPenalty;
            if (pathMinSdf >= 0f && endSdf >= 0f)
                score += 300f;

            if (!activeHazards.IsEmpty)
            {
                var landingHazardSdf = EvaluateMinHazardSdfInWindow(activeHazards, landing, evalSec, evalSec + marchDurationSec);
                var pathHazardSdf = landingHazardSdf;
                for (var s = 1; s <= 3; s++)
                {
                    var pt = pos + (marchDir * (clampedDist * (s * 0.25f)));
                    var segTime = evalSec + (marchDurationSec * (s * 0.25f));
                    var segHazardSdf = EvaluateMinHazardSdfInWindow(activeHazards, pt, MathF.Max(evalSec, segTime - 0.25f), segTime + 0.25f);
                    if (segHazardSdf < pathHazardSdf)
                        pathHazardSdf = segHazardSdf;
                }

                if (landingHazardSdf >= safetyMarginYalms)
                    score += 150f;
                if (pathHazardSdf >= safetyMarginYalms)
                    score += 40f;
                if (float.IsFinite(landingHazardSdf))
                    score += MathF.Min(3f, landingHazardSdf) * 2f;
            }

            if (score > bestScore)
            {
                bestScore = score;
                bestFacing = candFacing;
            }
        }

        return bestFacing;
    }

    private static float EvaluateWalkableDomainSdf(in WalkableDomain domain, Vector2 pt, float evalSec)
    {
        var sdf = domain.Arena.IsUnbounded ? 10f : domain.Arena.SignedDistanceInside(pt, applyPlayerInset: true);
        if (!domain.LearnedDeathwall.IsUnbounded)
            sdf = MathF.Min(sdf, domain.LearnedDeathwall.SignedDistanceInside(pt, applyPlayerInset: true));
        if ((domain.FloorGrid is { HasData: true } || domain.CorridorPatch is not null)
            && !domain.ContainsWalkable(pt, evalSec))
        {
            sdf = MathF.Min(sdf, -10f);
        }
        return sdf;
    }

    private static float EvaluateMinHazardSdfInWindow(ReadOnlySpan<HazardPrimitive> hazards, Vector2 pointXZ, float startSec, float endSec)
    {
        var minSdf = float.PositiveInfinity;
        var spanEnd = MathF.Max(startSec, endSec);
        for (var i = 0; i < hazards.Length; i++)
        {
            ref readonly var h = ref hazards[i];
            if (h.DangerWeight <= 0f || h.EndSec <= startSec || h.StartSec > spanEnd)
                continue;
            var winStart = MathF.Max(startSec, h.StartSec);
            var winEnd = MathF.Min(spanEnd, h.EndSec);
            var sdf = HazardSweep.EvaluateMinSdf(in h, pointXZ, winStart, winEnd);
            if (float.IsNaN(sdf))
                return float.NegativeInfinity;
            if (sdf < minSdf)
                minSdf = sdf;
        }
        return minSdf;
    }

    private void Enqueue(uint statusId, float offsetRad, float nowSec, float remainingSec)
    {
        var endSec = nowSec + MathF.Max(0.5f, remainingSec);
        for (var i = 0; i < _count; i++)
        {
            if (_marches[i].StatusId == statusId)
            {
                _marches[i].DirectionOffsetRad = offsetRad;
                _marches[i].StartSec = nowSec;
                _marches[i].EndSec = endSec;
                return;
            }
        }
        if (_count >= MaxPendingMarches)
            return;
        _marches[_count++] = new MarchEntry
        {
            StatusId = statusId,
            DirectionOffsetRad = offsetRad,
            StartSec = nowSec,
            EndSec = endSec
        };
    }

    private void RemoveAt(int index)
    {
        var remaining = _count - index - 1;
        if (remaining > 0) Array.Copy(_marches, index + 1, _marches, index, remaining);
        _marches[--_count] = default;
    }
}

/// <summary>凝视背对（Gaze）组件（支持最多 8 并发施法、动态眼位与读条尾同步、作用距离限制及弱点朝向偏移）。</summary>
public sealed class Gaze : EncounterComponent
{
    /// <summary>最大并发凝视施法数量。</summary>
    public const int MaxCasts = 8;
    /// <summary>客户端读条结束后的服务端凝视快照宽限期（秒），与禁弧失效余量对齐。</summary>
    public const float PostCastGraceSec = 0.25f;
    // 与 MemApiCombatFrameSnapshotSource.NpcCastFinishDelaySeconds 对齐，用于扣除 NPC 读条尾延迟。
    private const float NpcCastFinishDelaySec = 0.30f;
    private const float ActiveCastHardTimeoutSec = 1.50f;

    private struct GazeEntry
    {
        public ulong SourceEntityId;
        public Vector2 OriginXZ;
        public bool HasCastLocation;
        public bool HasExactEndSec;
        public bool HasNpcCastDelay;
        public bool CastFinished;
        public float StartSec;
        public float EndSec;
    }

    private readonly GazeEntry[] _casts = new GazeEntry[MaxCasts];
    private int _count;

    /// <summary>构造凝视组件。</summary>
    public Gaze(
        EncounterModule module,
        uint actionId,
        bool invertLookAt = false,
        float rangeYalms = 0f,
        float forwardOffsetRad = 0f)
        : base(module)
    {
        ActionId = actionId;
        InvertLookAt = invertLookAt;
        RangeYalms = MathF.Max(0f, rangeYalms);
        ForwardOffsetRad = forwardOffsetRad;
    }

    /// <summary>凝视动作 ID。</summary>
    public uint ActionId { get; }
    /// <summary>是否反向直视。</summary>
    public bool InvertLookAt { get; }
    /// <summary>凝视最大作用距离（yalms，0 表示无限制）。</summary>
    public float RangeYalms { get; }
    /// <summary>参考朝向偏移弧度（用于开放弱点朝向对齐等机制）。</summary>
    public float ForwardOffsetRad { get; }
    /// <summary>当前活跃凝视数量。</summary>
    public int ActiveCount => _count;

    /// <inheritdoc />
    public override void Reset()
    {
        Array.Clear(_casts, 0, _count);
        _count = 0;
    }

    /// <inheritdoc />
    public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
    {
        if (cast.ActionId != ActionId)
            return;

        var origin = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
        float endSec;
        bool hasExact;
        var hasNpcCastDelay = false;
        if (cast.EndSec > nowSec)
        {
            hasNpcCastDelay = caster.CastTotalSec > 0.05f && cast.EndSec > nowSec + caster.CastTotalSec + 0.02f;
            endSec = hasNpcCastDelay ? MathF.Max(nowSec, cast.EndSec - NpcCastFinishDelaySec) : cast.EndSec;
            hasExact = true;
        }
        else if (caster.CastTotalSec > 0.05f)
        {
            endSec = nowSec + caster.CastTotalSec;
            hasExact = true;
        }
        else
        {
            endSec = nowSec + 4f;
            hasExact = false;
        }
        for (var i = 0; i < _count; i++)
        {
            if (_casts[i].SourceEntityId == caster.EntityId)
            {
                _casts[i].OriginXZ = origin;
                _casts[i].HasCastLocation = cast.HasLocation;
                _casts[i].HasExactEndSec = hasExact;
                _casts[i].HasNpcCastDelay = hasNpcCastDelay;
                _casts[i].CastFinished = false;
                _casts[i].StartSec = nowSec;
                _casts[i].EndSec = endSec;
                return;
            }
        }
        if (_count >= MaxCasts)
            return;
        _casts[_count++] = new GazeEntry
        {
            SourceEntityId = caster.EntityId,
            OriginXZ = origin,
            HasCastLocation = cast.HasLocation,
            HasExactEndSec = hasExact,
            HasNpcCastDelay = hasNpcCastDelay,
            CastFinished = false,
            StartSec = nowSec,
            EndSec = endSec
        };
    }

    /// <inheritdoc />
    public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
    {
        if (cast.ActionId != ActionId)
            return;
        // 客户端 CastFinished 可能早于服务端凝视判定，不立即删除；锚定完成时刻并保留 PostCastGraceSec 宽限期由 Update 清理。
        for (var i = 0; i < _count; i++)
        {
            if (_casts[i].SourceEntityId == caster.EntityId || caster.EntityId == 0UL)
            {
                _casts[i].EndSec = nowSec;
                _casts[i].CastFinished = true;
            }
        }
    }

    /// <inheritdoc />
    public override void OnCastCancelled(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
    {
        if (cast.ActionId != ActionId)
            return;
        RemoveByCaster(caster.EntityId);
    }

    /// <inheritdoc />
    public override void OnActorDeath(in EncounterActor actor, float nowSec) => RemoveByCaster(actor.EntityId);

    /// <inheritdoc />
    public override void OnActorDestroyed(in EncounterActor actor, float nowSec) => RemoveByCaster(actor.EntityId);

    /// <inheritdoc />
    public override void Update(in EncounterWorldView world)
    {
        for (var i = _count - 1; i >= 0; i--)
        {
            ref var g = ref _casts[i];
            var activelyCasting = false;
            if (g.SourceEntityId != 0UL && world.TryFindActor(g.SourceEntityId, out var actor))
            {
                if (actor.IsCasting && actor.CastActionId == ActionId)
                {
                    activelyCasting = true;
                    if (actor.HasCastLocation)
                    {
                        g.OriginXZ = actor.CastLocationXZ;
                        g.HasCastLocation = true;
                    }
                    else if (!g.HasCastLocation)
                    {
                        g.OriginXZ = actor.PosXZ;
                    }
                    if (actor.CastRemainingSec > 0.05f)
                    {
                        if (!g.HasExactEndSec)
                        {
                            var hasNpcDelay = actor.CastTotalSec > 0.05f && actor.CastRemainingSec > actor.CastTotalSec + 0.02f;
                            var rem = hasNpcDelay ? MathF.Max(0f, actor.CastRemainingSec - NpcCastFinishDelaySec) : actor.CastRemainingSec;
                            g.EndSec = world.NowSec + rem;
                            g.HasExactEndSec = true;
                            g.HasNpcCastDelay = hasNpcDelay;
                        }
                        else if (g.HasNpcCastDelay)
                        {
                            var rem = actor.CastRemainingSec - NpcCastFinishDelaySec;
                            if (rem > 0.05f)
                                g.EndSec = MathF.Max(g.EndSec, world.NowSec + rem);
                        }
                        else
                        {
                            g.EndSec = MathF.Max(g.EndSec, world.NowSec + actor.CastRemainingSec);
                        }
                    }
                }
                else if (!g.HasCastLocation)
                {
                    g.OriginXZ = actor.PosXZ;
                }
            }
            var expireAt = activelyCasting && !g.CastFinished
                ? g.EndSec + ActiveCastHardTimeoutSec
                : g.EndSec + PostCastGraceSec;
            if (world.NowSec > expireAt)
                RemoveAt(i);
        }
    }

    /// <inheritdoc />
    public override void RegisterOwnedIds(IMechanicSink sink)
    {
        if (ActionId != 0u)
            sink.RegisterOwnedActionId(ActionId);
    }

    /// <inheritdoc />
    public override void Emit(in EncounterWorldView world, IMechanicSink sink)
    {
        for (var i = 0; i < _count; i++)
        {
            ref readonly var g = ref _casts[i];
            if (RangeYalms > 0f && Vector2.DistanceSquared(world.Player.PosXZ, g.OriginXZ) > RangeYalms * RangeYalms)
                continue;

            var emitEndSec = !g.CastFinished && world.NowSec > g.EndSec ? world.NowSec : g.EndSec;
            sink.SubmitKinematicsOverride(new KinematicsSpec
            {
                Kind = KinematicsKind.Gaze,
                OriginXZ = g.OriginXZ,
                DirectionRad = ForwardOffsetRad,
                DistanceYalms = RangeYalms,
                StartSec = g.StartSec,
                EndSec = emitEndSec,
                ActionId = ActionId,
                SourceEntityId = g.SourceEntityId,
                ExtraParam = InvertLookAt ? 1 : 0,
                TargetPartyMask = PartyBitMask.All8
            });
        }
    }

    private void RemoveByCaster(ulong casterId)
    {
        for (var i = _count - 1; i >= 0; i--)
        {
            if (_casts[i].SourceEntityId == casterId || casterId == 0UL)
                RemoveAt(i);
        }
    }

    private void RemoveAt(int index)
    {
        var remaining = _count - index - 1;
        if (remaining > 0) Array.Copy(_casts, index + 1, _casts, index, remaining);
        _casts[--_count] = default;
    }
}
