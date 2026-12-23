using System.Numerics;

namespace AEAssist4.Framework.MemApi;

/// <summary>Navex 寻路规划与移动模式（与 Navex IPC 整数约定对齐）。</summary>
public enum NavigationMoveMode : int
{
    /// <summary>混合模式（地面优先，必要时飞行）。</summary>
    Hybrid = 0,
    /// <summary>仅地面寻路。</summary>
    Ground = 1,
    /// <summary>仅飞行寻路。</summary>
    Flight = 2
}

/// <summary>Navex 导航计划执行状态（与 Navex <c>Plan.GetInfo</c> State 0..9 对齐）。</summary>
public enum NavigationPlanState : int
{
    /// <summary>无效或不存在。</summary>
    Invalid = 0,
    /// <summary>后台规划中。</summary>
    Planning = 1,
    /// <summary>规划完成等待执行。</summary>
    Ready = 2,
    /// <summary>正在移动。</summary>
    Moving = 3,
    /// <summary>已暂停。</summary>
    Paused = 4,
    /// <summary>已到达目标。</summary>
    Arrived = 5,
    /// <summary>已取消。</summary>
    Canceled = 6,
    /// <summary>用户手动打断取消。</summary>
    UserCanceled = 7,
    /// <summary>规划失败。</summary>
    PlanFailed = 8,
    /// <summary>卡死中止。</summary>
    StuckAborted = 9
}

/// <summary>Navex 导航计划状态与剩余路点快照。</summary>
public readonly record struct NavigationPlanInfo(
    NavigationPlanState State,
    int PathStatus,
    int CurrentStep,
    int TotalSteps,
    int CurrentAction,
    Vector3? Destination,
    IReadOnlyList<Vector3> Waypoints);

/// <summary>封装 Navex 完整 IPC 能力的寻路导航 MemApi 接口（未安装 Navex 时零异常降级）。</summary>
public interface IMemApiNavigation
{
    /// <summary>Navex 插件当前是否已加载且可用。</summary>
    bool IsAvailable { get; }

    /// <summary>当前地图导航网格会话纪元（切图/重建后递增，用于失效局部地形缓存）；不可用时返回 0。</summary>
    long SessionEpoch { get; }

    /// <summary>当前区域地面导航网格是否已构建就绪；不可用时返回 false。</summary>
    bool IsGroundReady { get; }

    /// <summary>当前正在执行的导航计划 ID；无活跃移动计划或不可用时返回 0。</summary>
    ulong CurrentPlanId { get; }

    /// <summary>最近一次 Navex IPC 调用或通道缺失错误摘要；正常时为空串。</summary>
    string LastIpcError => string.Empty;

    /// <summary>查询坐标是否位于地面可行走网格内；不可用时返回 false。</summary>
    bool QueryGroundContains(Vector3 point, float halfExtentY = 2.0f);

    /// <summary>查询指定搜索半盒内最近的地面可行走点；不可用或无结果时返回 null。</summary>
    Vector3? QueryGroundNearestPoint(Vector3 point, Vector3 halfExtents);

    /// <summary>查询两点在地面网格上是否属于同一连通分量；不可用时返回 false。</summary>
    bool QueryGroundIsConnected(Vector3 from, Vector3 to);

    /// <summary>查询两点在地面网格上是否存在直线可行走视线；不可用时返回 false。</summary>
    bool QueryGroundHasLineOfSight(Vector3 from, Vector3 to);

    /// <summary>异步创建从起点到终点的导航计划，返回计划 ID（失败或不可用返回 0）。</summary>
    ulong PlanCreate(Vector3 from, Vector3 to, NavigationMoveMode mode = NavigationMoveMode.Ground, float tolerance = 0.25f);

    /// <summary>取消指定导航计划；不可用或取消失败返回 false。</summary>
    bool PlanCancel(ulong planId);

    /// <summary>查询指定导航计划的执行状态与剩余路点；计划不存在或不可用时返回 null。</summary>
    NavigationPlanInfo? PlanGetInfo(ulong planId);

    /// <summary>释放指定导航计划占用的资源。</summary>
    void PlanRelease(ulong planId);

    /// <summary>规划并直接移动至目标点，返回计划 ID（失败或不可用返回 0）。</summary>
    ulong MoveTo(Vector3 destination, NavigationMoveMode mode = NavigationMoveMode.Ground, float tolerance = 0.25f);

    /// <summary>开始执行已就绪的导航计划；不可用或执行失败返回 false。</summary>
    bool MoveExecute(ulong planId);

    /// <summary>立即停止当前导航移动。</summary>
    void MoveStop();

    /// <summary>暂停或恢复当前导航移动。</summary>
    void MoveSetPaused(bool paused);
}
