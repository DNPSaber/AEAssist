using System.Numerics;

namespace AEAssist4.Mechanics;

/// <summary>L1 粗栅格单元状态（按版本号懒清零）。</summary>
public struct CoarseCell
{
    /// <summary>最近初始化该格的帧代数。</summary>
    public uint Generation;
    /// <summary>与本粗格相交的危险原语位图。</summary>
    public ulong HazardMask;
    /// <summary>64-bit 时空安全位图（每 bit = 0.25s）。</summary>
    public ulong SafeTimeMask;
    /// <summary>是否与可行走域相交。</summary>
    public bool IsWalkable;
    /// <summary>是否存在原语部分覆盖/多原语联合覆盖。</summary>
    public bool IsAmbiguous;
    /// <summary>连续安全区间个数。</summary>
    public byte IntervalCount;
    /// <summary>是否已完成区间压缩。</summary>
    public bool IntervalsBuilt;
}

/// <summary>单格连续安全时间区间。</summary>
public readonly record struct SafeInterval(float StartSec, float EndSec);

/// <summary>SIPP 搜索状态节点。</summary>
public struct SippNode
{
    /// <summary>节点所属搜索代数。</summary>
    public uint SearchGeneration;
    /// <summary>粗格索引。</summary>
    public int CellIndex;
    /// <summary>安全区间编号。</summary>
    public byte IntervalId;
    /// <summary>最早合法进入时间。</summary>
    public float ArrivalTimeSec;
    /// <summary>离开前驱节点时刻。</summary>
    public float DepartFromParentSec;
    /// <summary>累计代价 g。</summary>
    public float GCost;
    /// <summary>启发估计总代价 f = g + h。</summary>
    public float FCost;
    /// <summary>父节点索引。</summary>
    public int ParentNodeIndex;
    /// <summary>是否已闭合。</summary>
    public bool Closed;
}

/// <summary>二叉最小堆条目。</summary>
public readonly record struct OpenHeapEntry(int NodeIndex, float FCost);

/// <summary>窄缝验证失败后封禁的粗格边。</summary>
public readonly record struct BlockedCellEdge(int FromCell, int ToCell);

/// <summary>混合求解器预分配可复用工作区（零 GC 懒清零）。</summary>
public sealed class SolverWorkspace
{
    /// <summary>最大活跃危险原语数。</summary>
    public const int MaxHazards = 64;
    /// <summary>最大未来前瞻危险原语数（供 Stage +1/+2 联合优化复用）。</summary>
    public const int MaxFutureHazards = 32;
    /// <summary>最大粗栅格单元数。</summary>
    public const int MaxCells = 2048;
    /// <summary>单格最大连续安全区间数。</summary>
    public const int MaxIntervalsPerCell = 8;
    /// <summary>最大 SIPP 节点数。</summary>
    public const int MaxSippNodes = 4096;
    /// <summary>最大开放堆容量。</summary>
    public const int MaxOpenHeap = 4096;
    /// <summary>最大走廊长度。</summary>
    public const int MaxCorridorLength = 256;
    /// <summary>最大精修航点数。</summary>
    public const int MaxWaypoints = 64;
    /// <summary>最大窄缝封边数。</summary>
    public const int MaxBlockedEdges = 32;

    internal readonly HazardPrimitive[] Hazards = new HazardPrimitive[MaxHazards];
    internal readonly HazardPrimitive[] FutureHazards = new HazardPrimitive[MaxFutureHazards];
    internal readonly CoarseCell[] Cells = new CoarseCell[MaxCells];
    internal readonly SafeInterval[] CellIntervals = new SafeInterval[MaxCells * MaxIntervalsPerCell];
    internal readonly SippNode[] SippNodes = new SippNode[MaxSippNodes];
    internal readonly int[] CellIntervalNodeIndex = new int[MaxCells * MaxIntervalsPerCell];
    internal readonly uint[] CellIntervalNodeGen = new uint[MaxCells * MaxIntervalsPerCell];
    internal readonly OpenHeapEntry[] OpenHeap = new OpenHeapEntry[MaxOpenHeap];
    internal readonly int[] CorridorCells = new int[MaxCorridorLength];
    internal readonly float[] CorridorArrivalTimes = new float[MaxCorridorLength];
    internal readonly float[] CorridorDepartTimes = new float[MaxCorridorLength];
    internal readonly Vector2[] Waypoints = new Vector2[MaxWaypoints];
    internal readonly float[] WaypointArriveTimes = new float[MaxWaypoints];
    internal readonly float[] WaypointDepartTimes = new float[MaxWaypoints];
    internal readonly TrajectoryMoveMode[] WaypointModes = new TrajectoryMoveMode[MaxWaypoints];
    internal readonly BlockedCellEdge[] BlockedEdges = new BlockedCellEdge[MaxBlockedEdges];

    /// <summary>当前帧粗栅格代数。</summary>
    public uint CellGeneration { get; private set; }
    /// <summary>当前 SIPP 搜索代数。</summary>
    public uint SearchGeneration { get; private set; }
    /// <summary>当前活跃原语数。</summary>
    public int ActiveHazardCount { get; internal set; }
    /// <summary>当前未来前瞻原语数。</summary>
    public int ActiveFutureHazardCount { get; internal set; }
    /// <summary>粗栅格列数。</summary>
    public int GridCols { get; internal set; }
    /// <summary>粗栅格行数。</summary>
    public int GridRows { get; internal set; }
    /// <summary>粗栅格左下角原点。</summary>
    public Vector2 GridOrigin { get; internal set; }
    /// <summary>粗栅格步长。</summary>
    public float GridResolution { get; internal set; }
    /// <summary>输出航点数。</summary>
    public int WaypointCount { get; internal set; }
    /// <summary>L1 走廊长度。</summary>
    public int CorridorLength { get; internal set; }

    internal int BlockedEdgeCount { get; set; }
    internal int OpenHeapCount { get; set; }
    internal int SippNodeCount { get; set; }

    /// <summary>只读精修航点序列。</summary>
    public ReadOnlySpan<Vector2> RefinedWaypoints => Waypoints.AsSpan(0, WaypointCount);
    /// <summary>只读精修航点相对到达时刻（秒）。</summary>
    public ReadOnlySpan<float> RefinedWaypointArriveTimes => WaypointArriveTimes.AsSpan(0, WaypointCount);
    /// <summary>只读精修航点相对离开时刻（秒）。</summary>
    public ReadOnlySpan<float> RefinedWaypointDepartTimes => WaypointDepartTimes.AsSpan(0, WaypointCount);
    /// <summary>只读精修航点移动模式。</summary>
    public ReadOnlySpan<TrajectoryMoveMode> RefinedWaypointModes => WaypointModes.AsSpan(0, WaypointCount);
    /// <summary>只读活跃危险原语。</summary>
    public ReadOnlySpan<HazardPrimitive> ActiveHazards => Hazards.AsSpan(0, ActiveHazardCount);
    /// <summary>只读未来前瞻危险原语。</summary>
    public ReadOnlySpan<HazardPrimitive> ActiveFutureHazards => FutureHazards.AsSpan(0, ActiveFutureHazardCount);

    internal void SetSingleWaypoint(
        Vector2 point,
        float arriveRelSec,
        float departRelSec,
        TrajectoryMoveMode mode = TrajectoryMoveMode.Run)
    {
        Waypoints[0] = point;
        WaypointArriveTimes[0] = arriveRelSec;
        WaypointDepartTimes[0] = MathF.Max(arriveRelSec, departRelSec);
        WaypointModes[0] = mode;
        WaypointCount = 1;
    }

    /// <summary>零分配拷贝 L1 粗栅格 SIPP 走廊单元中心点（XZ）。</summary>
    public int CopyCorridorCenters(Span<Vector2> destination)
    {
        if (destination.IsEmpty || CorridorLength <= 0 || GridCols <= 0 || GridResolution <= 0f)
            return 0;

        var count = Math.Min(CorridorLength, destination.Length);
        var halfRes = GridResolution * 0.5f;
        for (var i = 0; i < count; i++)
        {
            var cellIdx = CorridorCells[i];
            if ((uint)cellIdx >= MaxCells)
                return i;
            var cx = cellIdx % GridCols;
            var cz = cellIdx / GridCols;
            destination[i] = new Vector2(
                GridOrigin.X + (cx * GridResolution) + halfRes,
                GridOrigin.Y + (cz * GridResolution) + halfRes);
        }

        return count;
    }

    internal void BeginFrame()
    {
        if (CellGeneration == uint.MaxValue)
        {
            Array.Clear(Cells);
            CellGeneration = 0;
        }
        CellGeneration++;
        ActiveHazardCount = 0;
        ActiveFutureHazardCount = 0;
        WaypointCount = 0;
        CorridorLength = 0;
        BlockedEdgeCount = 0;
    }

    internal void BeginSippSearch()
    {
        if (SearchGeneration == uint.MaxValue)
        {
            Array.Clear(CellIntervalNodeGen);
            SearchGeneration = 0;
        }
        SearchGeneration++;
        OpenHeapCount = 0;
        SippNodeCount = 0;
    }

    internal void HeapPush(int nodeIndex, float fCost)
    {
        if (OpenHeapCount >= MaxOpenHeap)
            return;
        var i = OpenHeapCount++;
        OpenHeap[i] = new OpenHeapEntry(nodeIndex, fCost);
        while (i > 0)
        {
            var parent = (i - 1) >> 1;
            if (OpenHeap[parent].FCost <= OpenHeap[i].FCost)
                break;
            (OpenHeap[parent], OpenHeap[i]) = (OpenHeap[i], OpenHeap[parent]);
            i = parent;
        }
    }

    internal OpenHeapEntry HeapPop()
    {
        var top = OpenHeap[0];
        var last = --OpenHeapCount;
        if (last > 0)
        {
            OpenHeap[0] = OpenHeap[last];
            var i = 0;
            while (true)
            {
                var left = (i << 1) + 1;
                if (left >= last)
                    break;
                var right = left + 1;
                var smallest = (right < last && OpenHeap[right].FCost < OpenHeap[left].FCost) ? right : left;
                if (OpenHeap[i].FCost <= OpenHeap[smallest].FCost)
                    break;
                (OpenHeap[i], OpenHeap[smallest]) = (OpenHeap[smallest], OpenHeap[i]);
                i = smallest;
            }
        }
        return top;
    }

    internal void AddBlockedEdge(int fromCell, int toCell)
    {
        if (BlockedEdgeCount < MaxBlockedEdges)
            BlockedEdges[BlockedEdgeCount++] = new BlockedCellEdge(fromCell, toCell);
    }

    internal bool IsEdgeBlocked(int fromCell, int toCell)
    {
        for (var i = 0; i < BlockedEdgeCount; i++)
        {
            var e = BlockedEdges[i];
            if ((e.FromCell == fromCell && e.ToCell == toCell)
                || (e.FromCell == toCell && e.ToCell == fromCell)
                || (e.FromCell == -1 && e.ToCell == toCell))
                return true;
        }
        return false;
    }
}
