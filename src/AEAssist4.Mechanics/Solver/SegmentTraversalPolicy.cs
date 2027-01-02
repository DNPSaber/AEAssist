namespace AEAssist4.Mechanics;

/// <summary>危险原语在给定移动线段时间窗内的时序分类。</summary>
internal enum HazardTimingClass : byte
{
    /// <summary>已结束，不与线段时间窗重叠。</summary>
    Inactive = 0,
    /// <summary>线段起点已进入快照缓冲窗。</summary>
    ActiveAtStart = 1,
    /// <summary>线段途中跨入延迟快照缓冲窗。</summary>
    DelayedSnapshot = 2,
    /// <summary>无离散快照的常驻规避原语。</summary>
    Continuous = 3,
    /// <summary>反转安全区原语（内外符号反转）。</summary>
    InvertedSafeZone = 4,
    /// <summary>尚未进入快照缓冲窗的未来危险。</summary>
    FutureAfterSegment = 5
}

/// <summary>
/// 线段通行安全校验策略值对象（取代 <see cref="AnalyticRefiner.IsSegmentClear(SolverWorkspace, in WalkableDomain, System.Numerics.Vector2, System.Numerics.Vector2, float, float, in SolverConfig, in SegmentTraversalPolicy)"/> 的散装布尔与掩码参数）。
/// </summary>
internal readonly record struct SegmentTraversalPolicy
{
    /// <summary>要求线段终点本身可行走（默认 true）。</summary>
    public bool RequireEndWalkable { get; init; } = true;
    /// <summary>允许自当前站位出发在途中跨入延迟快照缓冲窗并单调脱出。</summary>
    public bool AllowDelayedSnapshotEscape { get; init; }
    /// <summary>允许在有限时长危险内做非单调脱出（只要终点彻底脱出且未过期）。</summary>
    public bool AllowNonMonotonicFiniteExit { get; init; }
    /// <summary>贴近弧形边界逃离静态圆危险时放宽单调性的原语索引（-1 表示无）。</summary>
    public int BoundaryExitCircle { get; init; } = -1;
    /// <summary>位移滑步持续秒数（非 null 时启用 0 容差与滑步激活点校验）。</summary>
    public float? SlideDurationSec { get; init; }
    /// <summary>允许在快照缓冲窗前先直线穿过静态未来 AoE。</summary>
    public bool AllowPreActiveCrossing { get; init; }
    /// <summary>要求途中跨入的延迟快照危险在段尾前彻底脱出（默认 true）。</summary>
    public bool RequireExitDelayedByEnd { get; init; } = true;
    /// <summary>允许延迟逃生的危险原语位掩码（默认全部）。</summary>
    public ulong AllowedDelayedHazardMask { get; init; } = ulong.MaxValue;
    /// <summary>允许在障碍域绕行期间于缓冲窗前非单调脱出的掩码。</summary>
    public ulong ObstacleDetourDelayedMask { get; init; }
    /// <summary>起点处于缓冲窗内时是否强制在真实快照 StartSec 前脱出。</summary>
    public bool EnforceCushionStartDeadline { get; init; }

    /// <summary>默认严格通行策略构造函数。</summary>
    public SegmentTraversalPolicy()
    {
    }

    /// <summary>默认严格通行策略。</summary>
    public static readonly SegmentTraversalPolicy Strict = new();

    /// <summary>允许延迟快照脱出的常用策略。</summary>
    public static SegmentTraversalPolicy DelayedEscape(
        bool allowPreActiveCrossing = false,
        bool requireEndWalkable = true,
        bool allowNonMonotonicFiniteExit = false,
        ulong obstacleDetourDelayedMask = 0UL) => new()
    {
        RequireEndWalkable = requireEndWalkable,
        AllowDelayedSnapshotEscape = true,
        AllowPreActiveCrossing = allowPreActiveCrossing,
        AllowNonMonotonicFiniteExit = allowNonMonotonicFiniteExit,
        ObstacleDetourDelayedMask = obstacleDetourDelayedMask
    };

    /// <summary>多段走廊拉直步策略。</summary>
    public static SegmentTraversalPolicy CorridorStep(
        bool requireEndWalkable,
        bool allowDelayedSnapshotEscape,
        bool allowPreActiveCrossing,
        bool requireExitDelayedByEnd,
        ulong allowedDelayedHazardMask,
        ulong obstacleDetourDelayedMask,
        bool enforceCushionStartDeadline) => new()
    {
        RequireEndWalkable = requireEndWalkable,
        AllowDelayedSnapshotEscape = allowDelayedSnapshotEscape,
        AllowPreActiveCrossing = allowPreActiveCrossing,
        RequireExitDelayedByEnd = requireExitDelayedByEnd,
        AllowedDelayedHazardMask = allowedDelayedHazardMask,
        ObstacleDetourDelayedMask = obstacleDetourDelayedMask,
        EnforceCushionStartDeadline = enforceCushionStartDeadline
    };

    /// <summary>贴墙静态圆逃生策略。</summary>
    public static SegmentTraversalPolicy BoundaryCircleExit(int circleHazardIndex) => new()
    {
        BoundaryExitCircle = circleHazardIndex
    };

    /// <summary>滑步/冲刺位移策略（启用 0 容差与滑步激活点校验）。</summary>
    public static SegmentTraversalPolicy Slide(float slideDurationSec, bool allowDelayedSnapshotEscape = true) => new()
    {
        AllowDelayedSnapshotEscape = allowDelayedSnapshotEscape,
        SlideDurationSec = slideDurationSec
    };

    /// <summary>将危险原语归类为线段起止时间窗内的时序类别。</summary>
    public static HazardTimingClass Classify(
        in HazardPrimitive hazard,
        float startTimeSec,
        float endTimeSec,
        float snapshotCushionSec)
    {
        if (hazard.EndSec <= startTimeSec)
            return HazardTimingClass.Inactive;
        if (hazard.StartSec - snapshotCushionSec > endTimeSec)
            return HazardTimingClass.FutureAfterSegment;
        if (hazard.IsInvertedSafeZone)
            return HazardTimingClass.InvertedSafeZone;
        if (hazard.IsContinuousAvoidance)
            return HazardTimingClass.Continuous;
        if (hazard.StartSec - snapshotCushionSec <= startTimeSec)
            return HazardTimingClass.ActiveAtStart;
        return HazardTimingClass.DelayedSnapshot;
    }
}
