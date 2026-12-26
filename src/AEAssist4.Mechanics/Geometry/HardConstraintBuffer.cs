using System.Numerics;
using System.Runtime.CompilerServices;

namespace AEAssist4.Mechanics;

/// <summary>硬约束优先级档位（用于多硬约束交集不可行时的优先级裁决）。</summary>
public enum HardConstraintPriority : byte
{
    /// <summary>低优先级机制约束（如普通参考站位）。</summary>
    Low = 0,
    /// <summary>常规机制约束（如默认编排槽位）。</summary>
    Normal = 1,
    /// <summary>高优先级机制约束（如分摊、连线、面向或定向格挡约束）。</summary>
    High = 2,
    /// <summary>致命硬约束（如必踩塔、必进安全岛/状态切换，交集冲突时最高保留）。</summary>
    Critical = 3
}

/// <summary>单个机制硬约束条目（零分配纯值类型）。</summary>
public readonly struct HardConstraintEntry
{
    /// <summary>底层几何与状态目标规约。</summary>
    public GoalSpec Goal { get; init; }
    /// <summary>优先级档位（冲突裁决时数值越大越优先保留）。</summary>
    public HardConstraintPriority Priority { get; init; }
    /// <summary>附加禁止朝向弧（如凝视背对或定向格挡扇区；仅 <see cref="HasForbiddenFacingArc"/> 为 true 时生效）。</summary>
    public ForbiddenFacingArc ForbiddenFacingArc { get; init; }
    /// <summary>是否启用 <see cref="ForbiddenFacingArc"/> 面向约束。</summary>
    public bool HasForbiddenFacingArc { get; init; }
    /// <summary>是否要求候选坐标位于禁止扇区之外（如 Boss 定向格挡反击扇区避让）。</summary>
    public bool EnforcePositionOutsideFacingArc { get; init; }
    /// <summary>定向格挡或空间扇区约束的参考来源坐标（仅 <see cref="EnforcePositionOutsideFacingArc"/> 为 true 时生效）。</summary>
    public Vector2 FacingSourcePosition { get; init; }
    /// <summary>稳定约束标识（非 0 时用于去重更新）。</summary>
    public uint Id { get; init; }

    /// <summary>是否为有效非空约束。</summary>
    public bool IsEffective =>
        Goal.Kind != GoalKind.None
        || Goal.HasIslandOrStateRequirement
        || HasForbiddenFacingArc;

    /// <summary>创建基于 <see cref="GoalSpec"/> 的硬约束条目。</summary>
    public static HardConstraintEntry FromGoal(
        in GoalSpec goal,
        HardConstraintPriority priority = HardConstraintPriority.Normal,
        uint id = 0) => new()
    {
        Goal = goal,
        Priority = priority,
        Id = id
    };

    /// <summary>创建凝视背对等角色面向硬约束条目。</summary>
    public static HardConstraintEntry FromForbiddenFacing(
        in ForbiddenFacingArc arc,
        HardConstraintPriority priority = HardConstraintPriority.High,
        uint id = 0) => new()
    {
        Goal = GoalSpec.None(),
        Priority = priority,
        ForbiddenFacingArc = arc,
        HasForbiddenFacingArc = true,
        EnforcePositionOutsideFacingArc = false,
        Id = id
    };

    /// <summary>创建空间定向格挡/扇区避让硬约束条目。</summary>
    public static HardConstraintEntry FromDirectionalParryExclusion(
        Vector2 sourcePositionXZ,
        in ForbiddenFacingArc parryArc,
        HardConstraintPriority priority = HardConstraintPriority.High,
        uint id = 0) => new()
    {
        Goal = GoalSpec.None(),
        Priority = priority,
        ForbiddenFacingArc = parryArc,
        HasForbiddenFacingArc = true,
        EnforcePositionOutsideFacingArc = true,
        FacingSourcePosition = sourcePositionXZ,
        Id = id
    };
}

/// <summary>定长 4 槽硬约束内联缓冲（零堆分配）。</summary>
[InlineArray(4)]
public struct HardConstraintEntryBuffer4
{
    private HardConstraintEntry _element0;
}

/// <summary>
/// 固定 4 槽零分配机制硬约束缓冲：支持多硬约束（如进塔 + 分摊 + 背对/定向格挡）求交集与不可行时的优先级裁决。
/// </summary>
public struct HardConstraintBuffer
{
    /// <summary>固定最大并发硬约束槽位数。</summary>
    public const int MaxConstraints = 4;

    private const float ArcClearancePadRad = 0.08f;

    private HardConstraintEntryBuffer4 _entries;
    private byte _count;

    /// <summary>空硬约束缓冲。</summary>
    public static HardConstraintBuffer Empty => default;

    /// <summary>当前有效硬约束数量（0..4）。</summary>
    public readonly int Count => _count;

    /// <summary>是否不含任何硬约束。</summary>
    public readonly bool IsEmpty => _count == 0;

    /// <summary>按优先级降序读取第 <paramref name="index"/> 条硬约束。</summary>
    public readonly HardConstraintEntry this[int index]
    {
        get
        {
            if ((uint)index >= _count)
                throw new ArgumentOutOfRangeException(nameof(index));
            return _entries[index];
        }
    }

    /// <summary>最高优先级槽位的几何目标（空时返回 <see cref="GoalSpec.None"/>）。</summary>
    public readonly GoalSpec PrimaryGoal
    {
        get
        {
            for (var i = 0; i < _count; i++)
            {
                if (_entries[i].Goal.Kind != GoalKind.None || _entries[i].Goal.HasIslandOrStateRequirement)
                    return _entries[i].Goal;
            }
            return GoalSpec.None();
        }
    }

    /// <summary>全部硬约束中的最早有效截止时刻（秒；无死线返回正无穷）。</summary>
    public readonly float EarliestDeadlineSec
    {
        get
        {
            var earliest = float.PositiveInfinity;
            for (var i = 0; i < _count; i++)
            {
                var d = _entries[i].Goal.DeadlineSec;
                if (d > 0f && float.IsFinite(d) && d < earliest)
                    earliest = d;
            }
            return earliest;
        }
    }

    /// <summary>是否存在任一硬约束带有跨岛或非平面遍历状态要求。</summary>
    public readonly bool HasIslandOrStateRequirement
    {
        get
        {
            for (var i = 0; i < _count; i++)
            {
                if (_entries[i].Goal.HasIslandOrStateRequirement)
                    return true;
            }
            return false;
        }
    }

    /// <summary>是否存在至少一条活跃的空间约束（非空几何目标或空间禁止扇区）。</summary>
    public readonly bool HasSpatialConstraint
    {
        get
        {
            for (var i = 0; i < _count; i++)
            {
                var e = _entries[i];
                if (e.Goal.Kind != GoalKind.None || (e.HasForbiddenFacingArc && e.EnforcePositionOutsideFacingArc))
                    return true;
            }
            return false;
        }
    }

    /// <summary>是否存在至少一条分摊/踩塔圆盘或直线分摊走廊硬约束。</summary>
    public readonly bool HasSoakDiskConstraint
    {
        get
        {
            for (var i = 0; i < _count; i++)
            {
                if (_entries[i].Goal.Kind is GoalKind.SoakDisk or GoalKind.SoakCorridor)
                    return true;
            }
            return false;
        }
    }

    /// <summary>单 <see cref="GoalSpec"/> 向后兼容适配入口。</summary>
    public static HardConstraintBuffer FromGoal(
        in GoalSpec goal,
        HardConstraintPriority priority = HardConstraintPriority.Normal,
        uint id = 0)
    {
        var buffer = Empty;
        if (goal.Kind != GoalKind.None || goal.HasIslandOrStateRequirement)
            buffer.TryAddGoal(in goal, priority, id);
        return buffer;
    }

    /// <summary>向缓冲追加一条硬约束；满槽时按优先级裁决替换更低优先级槽位，并保持按优先级降序排列。</summary>
    public bool TryAdd(in HardConstraintEntry entry)
    {
        if (!entry.IsEffective)
            return false;

        if (entry.Id != 0)
        {
            for (var i = 0; i < _count; i++)
            {
                if (_entries[i].Id == entry.Id)
                {
                    if (entry.Priority >= _entries[i].Priority)
                    {
                        _entries[i] = entry;
                        SortDescendingByPriority();
                        return true;
                    }
                    return false;
                }
            }
        }

        if (_count < MaxConstraints)
        {
            _entries[_count++] = entry;
            SortDescendingByPriority();
            return true;
        }

        var lastIdx = MaxConstraints - 1;
        if (entry.Priority > _entries[lastIdx].Priority)
        {
            _entries[lastIdx] = entry;
            SortDescendingByPriority();
            return true;
        }

        return false;
    }

    /// <summary>追加一条几何目标硬约束。</summary>
    public bool TryAddGoal(in GoalSpec goal, HardConstraintPriority priority = HardConstraintPriority.Normal, uint id = 0) =>
        TryAdd(HardConstraintEntry.FromGoal(in goal, priority, id));

    /// <summary>追加一条凝视背对等角色面向硬约束。</summary>
    public bool TryAddForbiddenFacing(in ForbiddenFacingArc arc, HardConstraintPriority priority = HardConstraintPriority.High, uint id = 0) =>
        TryAdd(HardConstraintEntry.FromForbiddenFacing(in arc, priority, id));

    /// <summary>追加一条空间定向格挡/扇区避让硬约束。</summary>
    public bool TryAddDirectionalParryExclusion(
        Vector2 sourcePositionXZ,
        in ForbiddenFacingArc parryArc,
        HardConstraintPriority priority = HardConstraintPriority.High,
        uint id = 0) =>
        TryAdd(HardConstraintEntry.FromDirectionalParryExclusion(sourcePositionXZ, in parryArc, priority, id));

    /// <summary>清空全部硬约束槽位。</summary>
    public void Clear()
    {
        _count = 0;
    }

    /// <summary>判断给定岛屿与遍历状态是否同时满足所有硬约束的非平面条件。</summary>
    public readonly bool IsStateAndIslandSatisfied(byte currentIslandId, TraversalStateMask activeStateMask)
    {
        for (var i = 0; i < _count; i++)
        {
            if (!_entries[i].Goal.IsStateAndIslandSatisfied(currentIslandId, activeStateMask))
                return false;
        }
        return true;
    }

    /// <summary>判断候选坐标是否同时满足缓冲内全部空间硬约束交集。</summary>
    public readonly bool IsAllSatisfiedAt(Vector2 pos, bool inActiveStationAnchor = false, float nowSec = float.NaN)
    {
        for (var i = 0; i < _count; i++)
        {
            if (!IsEntrySpatiallySatisfiedAt(_entries[i], pos, inActiveStationAnchor, nowSec))
                return false;
        }
        return true;
    }

    /// <summary>统计候选坐标满足的空间硬约束条数。</summary>
    public readonly int CountSatisfiedAt(Vector2 pos, bool inActiveStationAnchor = false, float nowSec = float.NaN)
    {
        var satisfied = 0;
        for (var i = 0; i < _count; i++)
        {
            if (IsEntrySpatiallySatisfiedAt(_entries[i], pos, inActiveStationAnchor, nowSec))
                satisfied++;
        }
        return satisfied;
    }

    /// <summary>计算多约束分层优先级惩罚（交集全满足时严格返回 0；交集不可行时高优先级约束严格压倒低优先级）。</summary>
    public readonly float EvaluatePenalty(Vector2 candidate, bool inActiveStationAnchor = false, float nowSec = float.NaN)
    {
        if (_count == 0)
            return 0f;

        var total = 0f;
        for (var i = 0; i < _count; i++)
        {
            var e = _entries[i];
            if (IsEntrySpatiallySatisfiedAt(in e, candidate, inActiveStationAnchor, nowSec))
            {
                if (e.Goal.EntryRadiusYalms > 0f)
                    total += e.Goal.ComputeInnerPullPenalty(candidate);
                continue;
            }

            var distViolation = ComputeEntryViolationDistance(in e, candidate, inActiveStationAnchor, nowSec);
            GetPriorityPenaltyScale(e.Priority, out var basePenalty, out var slope);
            total += basePenalty + (slope * distViolation);
        }
        return total;
    }

    /// <summary>计算多硬约束对位置 <paramref name="p"/> 的加权解析次梯度（引导 L2 精修走入约束交集）。</summary>
    public readonly Vector2 ComputeGradient(Vector2 p, Vector2 selfPos, bool inActiveStationAnchor = false, float nowSec = float.NaN)
    {
        if (_count == 0)
            return Vector2.Zero;

        var grad = Vector2.Zero;
        for (var i = 0; i < _count; i++)
        {
            var e = _entries[i];
            if (IsEntrySpatiallySatisfiedAt(in e, p, inActiveStationAnchor, nowSec))
            {
                if (e.Goal.EntryRadiusYalms > 0f && e.Goal.ComputeInnerPullPenalty(p) > 0f)
                {
                    var pullGoal = e.Goal with { DistanceWeight = 0f };
                    grad += pullGoal.ComputeGradient(p, selfPos);
                }
                continue;
            }

            GetPriorityPenaltyScale(e.Priority, out _, out var slope);
            if (e.Goal.Kind != GoalKind.None && !e.Goal.IsSatisfiedAt(p, inActiveStationAnchor))
            {
                var goalNoSelfDist = e.Goal with { DistanceWeight = 0f };
                var g = goalNoSelfDist.ComputeGradient(p, selfPos);
                if (g.LengthSquared() > 1e-8f)
                    grad += Vector2.Normalize(g) * slope;
            }

            if (e.HasForbiddenFacingArc && e.EnforcePositionOutsideFacingArc && IsArcActiveAt(e.ForbiddenFacingArc, nowSec))
            {
                var projected = ProjectOutsideFacingArc(p, e.FacingSourcePosition, e.ForbiddenFacingArc);
                var toOut = p - projected;
                var len = toOut.Length();
                if (len > 1e-4f)
                    grad += (toOut / len) * slope;
            }
        }
        return grad;
    }

    /// <summary>计算满足全部活跃凝视禁止弧的最近安全角色朝向（无冲突时保持期望朝向）。</summary>
    public readonly bool TryComputeSafeFacing(float desiredFacingRad, float nowSec, out float safeFacingRad)
    {
        var anyActiveGaze = false;
        for (var i = 0; i < _count; i++)
        {
            var e = _entries[i];
            if (e.HasForbiddenFacingArc && !e.EnforcePositionOutsideFacingArc && IsArcActiveAt(e.ForbiddenFacingArc, nowSec))
            {
                anyActiveGaze = true;
                break;
            }
        }

        if (!anyActiveGaze || IsFacingAllowed(desiredFacingRad, nowSec))
        {
            safeFacingRad = MechanicsMath.NormalizeSignedAngle(desiredFacingRad);
            return true;
        }

        Span<float> candidates = stackalloc float[20];
        var candCount = 0;
        candidates[candCount++] = MechanicsMath.NormalizeSignedAngle(desiredFacingRad + MathF.PI);

        for (var i = 0; i < _count && candCount + 2 <= candidates.Length; i++)
        {
            var e = _entries[i];
            if (!e.HasForbiddenFacingArc || e.EnforcePositionOutsideFacingArc || !IsArcActiveAt(e.ForbiddenFacingArc, nowSec))
                continue;
            var offset = e.ForbiddenFacingArc.HalfAngleRad + ArcClearancePadRad;
            candidates[candCount++] = MechanicsMath.NormalizeSignedAngle(e.ForbiddenFacingArc.CenterAngleRad + offset);
            candidates[candCount++] = MechanicsMath.NormalizeSignedAngle(e.ForbiddenFacingArc.CenterAngleRad - offset);
        }

        for (var k = 0; k < 8 && candCount < candidates.Length; k++)
            candidates[candCount++] = MechanicsMath.NormalizeSignedAngle(-MathF.PI + (k * (MathF.PI * 0.25f)));

        var bestDelta = float.PositiveInfinity;
        var bestAngle = desiredFacingRad;
        var found = false;
        for (var i = 0; i < candCount; i++)
        {
            var a = candidates[i];
            if (!IsFacingAllowed(a, nowSec))
                continue;
            var d = MathF.Abs(MechanicsMath.AngleDelta(desiredFacingRad, a));
            if (d < bestDelta)
            {
                bestDelta = d;
                bestAngle = a;
                found = true;
            }
        }

        safeFacingRad = bestAngle;
        return found;
    }

    /// <summary>判断给定角色朝向是否满足全部活跃凝视背对约束。</summary>
    public readonly bool IsFacingAllowed(float facingRad, float nowSec)
    {
        for (var i = 0; i < _count; i++)
        {
            var e = _entries[i];
            if (!e.HasForbiddenFacingArc || e.EnforcePositionOutsideFacingArc || !IsArcActiveAt(e.ForbiddenFacingArc, nowSec))
                continue;
            if (MathF.Abs(MechanicsMath.AngleDelta(e.ForbiddenFacingArc.CenterAngleRad, facingRad)) < e.ForbiddenFacingArc.HalfAngleRad)
                return false;
        }
        return true;
    }

    /// <summary>向候选缓冲发射多硬约束理想点、两两圆盘交集透镜点以及交替投影（POCS）交集候选点（零堆分配）。</summary>
    public readonly int EmitIntersectionCandidates(Vector2 selfPos, bool inActiveStationAnchor, float nowSec, Span<Vector2> dest)
    {
        if (_count == 0 || dest.IsEmpty)
            return 0;

        var count = 0;

        // 1. 发射各条约束的单目标理想点及禁止扇区两侧安全边缘点。
        for (var i = 0; i < _count && count < dest.Length; i++)
        {
            var e = _entries[i];
            if (e.Goal.Kind != GoalKind.None)
                count += e.Goal.EmitGoalCandidates(selfPos, dest[count..]);

            if (e.HasForbiddenFacingArc && e.EnforcePositionOutsideFacingArc && IsArcActiveAt(e.ForbiddenFacingArc, nowSec))
            {
                EmitArcEdgeCandidates(selfPos, e.FacingSourcePosition, e.ForbiddenFacingArc, dest, ref count);
            }
        }

        if (_count < 2)
            return count;

        // 2. 交替投影（POCS）：分别从自身位置与各约束几何质心出发，收敛至多约束交集内距起点最近点。
        if (count < dest.Length)
            AddUniqueFinite(dest, ref count, ProjectOntoAll(selfPos, inActiveStationAnchor, nowSec));

        var centroid = Vector2.Zero;
        var spatialCenters = 0;
        for (var i = 0; i < _count; i++)
        {
            if (_entries[i].Goal.Kind is not (GoalKind.None or GoalKind.StayOutside))
            {
                centroid += _entries[i].Goal.TargetPosition;
                spatialCenters++;
            }
        }
        if (spatialCenters > 0 && count < dest.Length)
            AddUniqueFinite(dest, ref count, ProjectOntoAll(centroid / spatialCenters, inActiveStationAnchor, nowSec));

        // 3. 两两圆盘/锚点约束解析求交：显式生成交集透镜中点与圆交点，避免两圆心互不在对方圆内时漏解。
        for (var i = 0; i < _count && count < dest.Length; i++)
        {
            var a = _entries[i];
            if (!TryGetDiskRepresentation(in a, inActiveStationAnchor, out var cA, out var rA))
                continue;

            for (var j = i + 1; j < _count && count < dest.Length; j++)
            {
                var b = _entries[j];
                if (!TryGetDiskRepresentation(in b, inActiveStationAnchor, out var cB, out var rB))
                    continue;

                var delta = cB - cA;
                var d = delta.Length();
                if (d <= 1e-4f || d > rA + rB + 0.02f)
                    continue;

                var unit = delta / d;
                var lo = MathF.Max(0f, d - rB);
                var hi = MathF.Min(d, rA);
                if (lo <= hi)
                {
                    var lensMid = cA + (unit * ((lo + hi) * 0.5f));
                    AddUniqueFinite(dest, ref count, ProjectOntoAll(lensMid, inActiveStationAnchor, nowSec));
                }

                if (d > MathF.Abs(rA - rB) + 1e-3f && count < dest.Length)
                {
                    var aDist = ((rA * rA) - (rB * rB) + (d * d)) / (2f * d);
                    var hSq = (rA * rA) - (aDist * aDist);
                    if (hSq > 1e-4f)
                    {
                        var h = MathF.Sqrt(hSq) * 0.85f;
                        var chordMid = cA + (unit * aDist);
                        var perp = new Vector2(-unit.Y, unit.X) * h;
                        AddUniqueFinite(dest, ref count, ProjectOntoAll(chordMid + perp, inActiveStationAnchor, nowSec));
                        AddUniqueFinite(dest, ref count, ProjectOntoAll(chordMid - perp, inActiveStationAnchor, nowSec));
                    }
                }
            }
        }

        return count;
    }

    /// <summary>对任意起始点执行多硬约束交替投影（高优先级约束最后投影，冲突时天然服从高优先级）。</summary>
    public readonly Vector2 ProjectOntoAll(Vector2 seed, bool inActiveStationAnchor, float nowSec)
    {
        var p = seed;
        for (var iter = 0; iter < 4; iter++)
        {
            for (var i = _count - 1; i >= 0; i--)
                p = ProjectOntoEntry(_entries[i], p, inActiveStationAnchor, nowSec);
        }
        return p;
    }

    private void SortDescendingByPriority()
    {
        for (var i = 1; i < _count; i++)
        {
            var key = _entries[i];
            var j = i - 1;
            while (j >= 0 && _entries[j].Priority < key.Priority)
            {
                _entries[j + 1] = _entries[j];
                j--;
            }
            _entries[j + 1] = key;
        }
    }

    private static bool IsArcActiveAt(in ForbiddenFacingArc arc, float nowSec)
    {
        if (arc.HalfAngleRad <= 1e-4f)
            return false;
        if (float.IsNaN(nowSec) || arc.ExpireAtSec <= 0f)
            return true;
        return nowSec >= arc.ActivateAtSec && nowSec <= arc.ExpireAtSec;
    }

    private static bool IsEntrySpatiallySatisfiedAt(in HardConstraintEntry entry, Vector2 pos, bool inActiveStationAnchor, float nowSec)
    {
        if (entry.Goal.Kind != GoalKind.None && !entry.Goal.IsSatisfiedAt(pos, inActiveStationAnchor))
            return false;

        if (entry.HasForbiddenFacingArc && entry.EnforcePositionOutsideFacingArc && IsArcActiveAt(entry.ForbiddenFacingArc, nowSec))
        {
            var delta = pos - entry.FacingSourcePosition;
            if (delta.LengthSquared() <= 1e-6f)
                return false;
            var angle = MechanicsMath.FacingFromDirection(delta);
            if (MathF.Abs(MechanicsMath.AngleDelta(entry.ForbiddenFacingArc.CenterAngleRad, angle)) < entry.ForbiddenFacingArc.HalfAngleRad)
                return false;
        }

        return true;
    }

    private static float ComputeEntryViolationDistance(in HardConstraintEntry entry, Vector2 pos, bool inActiveStationAnchor, float nowSec)
    {
        var v = 0f;
        if (entry.Goal.Kind != GoalKind.None)
        {
            var evalGoal = inActiveStationAnchor && !entry.Goal.IsInActiveStationAnchor
                ? entry.Goal with { IsInActiveStationAnchor = true }
                : entry.Goal;
            v += evalGoal.ComputeRangePenalty(pos) + evalGoal.ComputePositionalPenalty(pos);
        }

        if (entry.HasForbiddenFacingArc && entry.EnforcePositionOutsideFacingArc && IsArcActiveAt(entry.ForbiddenFacingArc, nowSec))
        {
            var delta = pos - entry.FacingSourcePosition;
            var dist = delta.Length();
            if (dist <= 1e-4f)
            {
                v += 2.0f;
            }
            else
            {
                var angle = MechanicsMath.FacingFromDirection(delta);
                var absDiff = MathF.Abs(MechanicsMath.AngleDelta(entry.ForbiddenFacingArc.CenterAngleRad, angle));
                if (absDiff < entry.ForbiddenFacingArc.HalfAngleRad)
                    v += (entry.ForbiddenFacingArc.HalfAngleRad - absDiff) * MathF.Max(1.0f, dist);
            }
        }

        return v;
    }

    private static Vector2 ProjectOntoEntry(in HardConstraintEntry entry, Vector2 p, bool inActiveStationAnchor, float nowSec)
    {
        if (entry.Goal.Kind != GoalKind.None)
        {
            var g = entry.Goal;
            switch (g.Kind)
            {
                case GoalKind.PointAnchor:
                case GoalKind.SoakDisk:
                case GoalKind.NpcOracleGoal:
                {
                    var maxR = g.Kind == GoalKind.PointAnchor && !g.RequiresExactOccupancy
                        ? MathF.Max(g.DeadbandYalms, (inActiveStationAnchor || g.IsInActiveStationAnchor) ? 6.0f : 4.0f)
                        : MathF.Max(g.DeadbandYalms, g.MaxRangeYalms);
                    var safeR = g.Kind == GoalKind.SoakDisk && g.EntryRadiusYalms > 0f
                        ? g.EntryRadiusYalms
                        : MathF.Max(0f, maxR - 0.05f);
                    var delta = p - g.TargetPosition;
                    var len = delta.Length();
                    if (len > safeR && len > 1e-5f)
                        p = g.TargetPosition + ((delta / len) * safeR);
                    break;
                }
                case GoalKind.SoakCorridor:
                {
                    g.ProjectOntoCorridor(p, out var along, out var lateral, out var fwd, out var right);
                    var endBuffer = MathF.Min(0.5f, (g.CorridorLengthYalms - g.MinRangeYalms) * 0.25f);
                    var safeAlong = Math.Clamp(along, g.MinRangeYalms + endBuffer, g.CorridorLengthYalms - endBuffer);
                    var safeHalfW = g.EntryRadiusYalms > 0f
                        ? g.EntryRadiusYalms
                        : MathF.Max(0f, g.MaxRangeYalms - 0.1f);
                    var safeLat = Math.Clamp(lateral, -safeHalfW, safeHalfW);
                    p = g.TargetPosition + (fwd * safeAlong) + (right * safeLat);
                    break;
                }
                case GoalKind.StayOutside:
                {
                    var safeMin = g.MinRangeYalms + 0.35f;
                    var delta = p - g.TargetPosition;
                    var len = delta.Length();
                    if (len < safeMin)
                    {
                        var dir = len > 1e-5f ? delta / len : Vector2.UnitX;
                        p = g.TargetPosition + (dir * safeMin);
                    }
                    break;
                }
                case GoalKind.MeleeTargetRing:
                case GoalKind.RangedCircle:
                case GoalKind.PositionalSector:
                {
                    var delta = p - g.TargetPosition;
                    var len = delta.Length();
                    var safeMax = MathF.Max(g.MinRangeYalms, g.MaxRangeYalms - 0.05f);
                    var clampedR = Math.Clamp(len, g.MinRangeYalms, safeMax);
                    var dir = len > 1e-5f ? delta / len : -HazardPrimitive.DirectionFromFacing(g.TargetFacingRadians);
                    p = g.TargetPosition + (dir * clampedR);

                    if (g.Kind == GoalKind.PositionalSector && g.DesiredPositional != PositionalSide.Any && g.ComputePositionalPenalty(p) > 0.01f)
                    {
                        var rel = MechanicsMath.AngleDelta(g.TargetFacingRadians, MechanicsMath.FacingFromDirection(dir));
                        var sign = rel >= 0f ? 1f : -1f;
                        const float rearCorner = CombatValueField.PositionalCornerAngleRad + CombatValueField.PositionalAngularInsetRad + CombatValueField.PositionalCornerTargetExtraRad;
                        const float flankCorner = CombatValueField.PositionalCornerAngleRad - CombatValueField.PositionalAngularInsetRad - CombatValueField.PositionalCornerTargetExtraRad;
                        var targetAngle = g.TargetFacingRadians + (sign * (g.DesiredPositional == PositionalSide.Rear ? rearCorner : flankCorner));
                        p = g.TargetPosition + (MechanicsMath.DirectionFromFacing(targetAngle) * clampedR);
                    }
                    break;
                }
            }
        }

        if (entry.HasForbiddenFacingArc && entry.EnforcePositionOutsideFacingArc && IsArcActiveAt(entry.ForbiddenFacingArc, nowSec))
        {
            p = ProjectOutsideFacingArc(p, entry.FacingSourcePosition, entry.ForbiddenFacingArc);
        }

        return p;
    }

    private static Vector2 ProjectOutsideFacingArc(Vector2 p, Vector2 source, in ForbiddenFacingArc arc)
    {
        var delta = p - source;
        var dist = delta.Length();
        if (dist <= 1e-4f)
        {
            var away = MechanicsMath.DirectionFromFacing(arc.CenterAngleRad + MathF.PI);
            return source + (away * 1.5f);
        }

        var angle = MechanicsMath.FacingFromDirection(delta);
        var signedDiff = MechanicsMath.AngleDelta(arc.CenterAngleRad, angle);
        if (MathF.Abs(signedDiff) >= arc.HalfAngleRad)
            return p;

        var sign = signedDiff >= 0f ? 1f : -1f;
        var edgeAngle = arc.CenterAngleRad + (sign * (arc.HalfAngleRad + ArcClearancePadRad));
        return source + (MechanicsMath.DirectionFromFacing(edgeAngle) * dist);
    }

    private static void EmitArcEdgeCandidates(
        Vector2 selfPos,
        Vector2 source,
        in ForbiddenFacingArc arc,
        Span<Vector2> dest,
        ref int count)
    {
        var dist = MathF.Max(2.0f, Vector2.Distance(selfPos, source));
        var offset = arc.HalfAngleRad + ArcClearancePadRad;
        AddUniqueFinite(dest, ref count, source + (MechanicsMath.DirectionFromFacing(arc.CenterAngleRad + offset) * dist));
        AddUniqueFinite(dest, ref count, source + (MechanicsMath.DirectionFromFacing(arc.CenterAngleRad - offset) * dist));
        AddUniqueFinite(dest, ref count, source + (MechanicsMath.DirectionFromFacing(arc.CenterAngleRad + MathF.PI) * dist));
    }

    private static bool TryGetDiskRepresentation(in HardConstraintEntry entry, bool inActiveStationAnchor, out Vector2 center, out float radius)
    {
        var g = entry.Goal;
        switch (g.Kind)
        {
            case GoalKind.SoakDisk:
            case GoalKind.PointAnchor:
            case GoalKind.NpcOracleGoal:
                center = g.TargetPosition;
                radius = g.Kind == GoalKind.PointAnchor && !g.RequiresExactOccupancy
                    ? MathF.Max(g.DeadbandYalms, (inActiveStationAnchor || g.IsInActiveStationAnchor) ? 6.0f : 4.0f)
                    : MathF.Max(g.DeadbandYalms, g.MaxRangeYalms);
                return radius > 0.05f;
            case GoalKind.MeleeTargetRing:
            case GoalKind.RangedCircle:
            case GoalKind.PositionalSector:
                center = g.TargetPosition;
                radius = g.MaxRangeYalms;
                return radius > 0.05f;
            default:
                center = Vector2.Zero;
                radius = 0f;
                return false;
        }
    }

    private static void GetPriorityPenaltyScale(HardConstraintPriority priority, out float basePenalty, out float slope)
    {
        switch (priority)
        {
            case HardConstraintPriority.Critical:
                basePenalty = 2500f;
                slope = 80f;
                break;
            case HardConstraintPriority.High:
                basePenalty = 600f;
                slope = 30f;
                break;
            case HardConstraintPriority.Normal:
                basePenalty = 150f;
                slope = 12f;
                break;
            default:
                basePenalty = 40f;
                slope = 4f;
                break;
        }
    }

    private static void AddUniqueFinite(Span<Vector2> dest, ref int count, Vector2 pt)
    {
        if (count >= dest.Length || !float.IsFinite(pt.X) || !float.IsFinite(pt.Y))
            return;
        for (var i = 0; i < count; i++)
        {
            if (Vector2.DistanceSquared(dest[i], pt) <= 0.01f)
                return;
        }
        dest[count++] = pt;
    }
}
