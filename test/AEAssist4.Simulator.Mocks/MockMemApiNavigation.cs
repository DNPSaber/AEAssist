using System.Numerics;
using AEAssist4.Framework.MemApi;
using AEAssist4.Simulation;

namespace AEAssist4.Simulator.Mocks;

/// <summary>
/// IMemApiNavigation 的离线模拟实现：支持可配置可行走边界、圆形障碍物、自定义路径规划器、异步规划延迟与 <see cref="SessionEpoch"/> 递增。
/// </summary>
public sealed class MockMemApiNavigation(SimulatedCombatWorld world) : IMemApiNavigation
{
    private readonly record struct CircleObstacle(Vector3 Center, float Radius);

    private readonly List<CircleObstacle> _obstacles = [];
    private readonly Dictionary<ulong, NavigationPlanInfo> _plans = [];
    private readonly Dictionary<ulong, (Vector3 Destination, IReadOnlyList<Vector3>? Waypoints)> _pendingResults = [];
    private readonly SimulatedCombatWorld _world = world;
    private ulong _nextPlanId = 1;

    /// <summary>模拟 Navex 插件是否加载可用（置 false 测试零异常降级）。</summary>
    public bool IsAvailable { get; set; } = true;

    /// <summary>当前地图导航网格会话纪元。</summary>
    public long SessionEpoch { get; set; } = 1;

    /// <summary>地面导航网格是否就绪。</summary>
    public bool IsGroundReady { get; set; } = true;

    /// <summary>可选矩形可行走区域最小坐标（XZ）；为 null 时默认不限制边界。</summary>
    public Vector2? WalkableMinXZ { get; set; }

    /// <summary>可选矩形可行走区域最大坐标（XZ）；为 null 时默认不限制边界。</summary>
    public Vector2? WalkableMaxXZ { get; set; }

    /// <summary>可选自定义可行走谓词（返回 false 视为不可行走）。</summary>
    public Func<Vector3, bool>? WalkablePredicate { get; set; }

    /// <summary>可选自定义路径规划器（返回路点列表；返回 null 视为规划失败）。</summary>
    public Func<Vector3, Vector3, IReadOnlyList<Vector3>?>? CustomPathPlanner { get; set; }

    /// <summary>累计发出的空间查询次数（用于测试限流与局部缓存命中率）。</summary>
    public int SpatialQueryCount { get; private set; }

    /// <summary>累计成功创建纯规划计划的次数。</summary>
    public int PlanCreateCount { get; private set; }

    /// <summary>累计释放计划的次数。</summary>
    public int PlanReleaseCount { get; private set; }

    /// <summary>当前仍保留在模拟计划存储中的未释放计划数。</summary>
    public int ActivePlanCount => _plans.Count;

    /// <summary>置 true 时 <see cref="PlanCreate"/> 返回 Planning 状态，需显式调用 <see cref="CompletePendingPlan"/> 或 <see cref="FailPendingPlan"/>。</summary>
    public bool DeferPlanCompletion { get; set; }

    /// <summary>递增会话纪元以模拟切图或 NavMesh 重建。</summary>
    public long BumpSessionEpoch() => ++SessionEpoch;

    /// <summary>添加一个圆形不可行走障碍物。</summary>
    public void AddObstacleCircle(Vector3 center, float radius) =>
        _obstacles.Add(new CircleObstacle(center, MathF.Max(0f, radius)));

    /// <summary>清空全部模拟障碍物。</summary>
    public void ClearObstacles() => _obstacles.Clear();

    public bool QueryGroundContains(Vector3 point, float halfExtentY = 2.0f)
    {
        if (!IsAvailable || !IsGroundReady)
            return false;

        SpatialQueryCount++;
        return IsPointWalkable(point);
    }

    public Vector3? QueryGroundNearestPoint(Vector3 point, Vector3 halfExtents)
    {
        if (!IsAvailable || !IsGroundReady)
            return null;

        SpatialQueryCount++;
        if (IsPointWalkable(point))
            return point;

        var candidate = point;
        if (WalkableMinXZ is { } min && WalkableMaxXZ is { } max)
        {
            candidate = new Vector3(
                Math.Clamp(candidate.X, min.X, max.X),
                candidate.Y,
                Math.Clamp(candidate.Z, min.Y, max.Y));
        }

        // Push out of overlapping circular obstacles (multi-pass for clusters).
        for (var pass = 0; pass < 4; pass++)
        {
            var moved = false;
            for (var i = 0; i < _obstacles.Count; i++)
            {
                var obs = _obstacles[i];
                var dx = candidate.X - obs.Center.X;
                var dz = candidate.Z - obs.Center.Z;
                var distSq = dx * dx + dz * dz;
                if (distSq < obs.Radius * obs.Radius)
                {
                    var dist = MathF.Sqrt(distSq);
                    var nx = dist > 1e-5f ? dx / dist : 1f;
                    var nz = dist > 1e-5f ? dz / dist : 0f;
                    candidate = new Vector3(
                        obs.Center.X + nx * (obs.Radius + 0.1f),
                        candidate.Y,
                        obs.Center.Z + nz * (obs.Radius + 0.1f));
                    moved = true;
                }
            }
            if (!moved)
                break;
        }

        var diff = Vector3.Abs(candidate - point);
        if (diff.X <= halfExtents.X && diff.Y <= halfExtents.Y && diff.Z <= halfExtents.Z && IsPointWalkable(candidate))
            return candidate;

        return null;
    }

    public bool QueryGroundIsConnected(Vector3 from, Vector3 to)
    {
        if (!IsAvailable || !IsGroundReady)
            return false;

        if (_obstacles.Count > 0 || WalkablePredicate is not null)
            return QueryGroundHasLineOfSight(from, to);

        SpatialQueryCount++;
        return IsPointWalkable(from) && IsPointWalkable(to);
    }

    public bool QueryGroundHasLineOfSight(Vector3 from, Vector3 to)
    {
        if (!IsAvailable || !IsGroundReady)
            return false;

        SpatialQueryCount++;
        if (!IsPointWalkable(from) || !IsPointWalkable(to))
            return false;

        var dist = Vector3.Distance(from, to);
        var steps = Math.Max(2, (int)MathF.Ceiling(dist / 0.5f));
        for (var i = 1; i < steps; i++)
        {
            var t = (float)i / steps;
            var sample = Vector3.Lerp(from, to, t);
            if (!IsPointWalkable(sample))
                return false;
        }

        return true;
    }

    public ulong PlanCreate(Vector3 from, Vector3 to, NavigationMoveMode mode = NavigationMoveMode.Ground, float tolerance = 0.25f)
    {
        if (!IsAvailable || !IsGroundReady)
            return 0UL;

        PlanCreateCount++;
        var planId = _nextPlanId++;
        var waypoints = BuildWaypoints(from, to);
        if (DeferPlanCompletion)
        {
            _pendingResults[planId] = (to, waypoints);
            _plans[planId] = new NavigationPlanInfo(
                NavigationPlanState.Planning,
                PathStatus: -1,
                CurrentStep: 0,
                TotalSteps: 0,
                CurrentAction: 0,
                Destination: to,
                Waypoints: Array.Empty<Vector3>());
            return planId;
        }

        if (waypoints is null)
        {
            _plans[planId] = new NavigationPlanInfo(
                NavigationPlanState.PlanFailed,
                PathStatus: -1,
                CurrentStep: 0,
                TotalSteps: 0,
                CurrentAction: 0,
                Destination: to,
                Waypoints: Array.Empty<Vector3>());
            return planId;
        }

        _plans[planId] = new NavigationPlanInfo(
            NavigationPlanState.Ready,
            PathStatus: 1,
            CurrentStep: 0,
            TotalSteps: waypoints.Count,
            CurrentAction: 0,
            Destination: to,
            Waypoints: waypoints);
        return planId;
    }

    public bool PlanCancel(ulong planId)
    {
        if (!IsAvailable || planId == 0 || !_plans.TryGetValue(planId, out var info))
            return false;

        _pendingResults.Remove(planId);
        _plans[planId] = info with { State = NavigationPlanState.Canceled };
        return true;
    }

    public NavigationPlanInfo? PlanGetInfo(ulong planId)
    {
        if (!IsAvailable || planId == 0 || !_plans.TryGetValue(planId, out var info))
            return null;
        return info;
    }

    public void PlanRelease(ulong planId)
    {
        if (planId == 0)
            return;

        PlanReleaseCount++;
        _pendingResults.Remove(planId);
        _plans.Remove(planId);
    }

    /// <summary>测试辅助：将处于 <see cref="NavigationPlanState.Planning"/> 的延迟计划推进为 Ready 或 PlanFailed。</summary>
    public bool CompletePendingPlan(ulong planId)
    {
        if (!IsAvailable || planId == 0 || !_plans.TryGetValue(planId, out var info) || info.State != NavigationPlanState.Planning)
            return false;

        if (!_pendingResults.Remove(planId, out var pending))
            return false;

        if (pending.Waypoints is null)
        {
            _plans[planId] = new NavigationPlanInfo(
                NavigationPlanState.PlanFailed,
                PathStatus: -1,
                CurrentStep: 0,
                TotalSteps: 0,
                CurrentAction: 0,
                Destination: pending.Destination,
                Waypoints: Array.Empty<Vector3>());
            return true;
        }

        _plans[planId] = new NavigationPlanInfo(
            NavigationPlanState.Ready,
            PathStatus: 1,
            CurrentStep: 0,
            TotalSteps: pending.Waypoints.Count,
            CurrentAction: 0,
            Destination: pending.Destination,
            Waypoints: pending.Waypoints);
        return true;
    }

    /// <summary>测试辅助：将处于 <see cref="NavigationPlanState.Planning"/> 的延迟计划标记为规划失败。</summary>
    public bool FailPendingPlan(ulong planId, int pathStatus = -1)
    {
        if (!IsAvailable || planId == 0 || !_plans.TryGetValue(planId, out var info) || info.State != NavigationPlanState.Planning)
            return false;

        _pendingResults.Remove(planId);
        _plans[planId] = info with
        {
            State = NavigationPlanState.PlanFailed,
            PathStatus = pathStatus,
            CurrentStep = 0,
            TotalSteps = 0,
            Waypoints = Array.Empty<Vector3>()
        };
        return true;
    }

    private IReadOnlyList<Vector3>? BuildWaypoints(Vector3 from, Vector3 to)
    {
        if (CustomPathPlanner is not null)
            return CustomPathPlanner(from, to);

        if (!IsPointWalkable(to))
            return null;

        return [from, to];
    }

    private bool IsPointWalkable(Vector3 point)
    {
        if (!float.IsFinite(point.X) || !float.IsFinite(point.Y) || !float.IsFinite(point.Z))
            return false;

        if (WalkableMinXZ is { } min && (point.X < min.X || point.Z < min.Y))
            return false;
        if (WalkableMaxXZ is { } max && (point.X > max.X || point.Z > max.Y))
            return false;

        for (var i = 0; i < _obstacles.Count; i++)
        {
            var obs = _obstacles[i];
            var dx = point.X - obs.Center.X;
            var dz = point.Z - obs.Center.Z;
            if (dx * dx + dz * dz < obs.Radius * obs.Radius)
                return false;
        }

        return WalkablePredicate is null || WalkablePredicate(point);
    }
}
