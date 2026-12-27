namespace AEAssist4.DutyFlow;

/// <summary>
/// 深层迷宫 5×5 房间拓扑位标记（对齐 <c>InstanceContentDeepDungeon.MapData</c> 单字节布局）。
/// </summary>
[Flags]
public enum DeepDungeonRoomFlags : byte
{
    /// <summary>无连通、未探索。</summary>
    None = 0,

    /// <summary>北向通道开放（<c>row - 1</c>）。</summary>
    ConnectionN = 1 << 0,

    /// <summary>南向通道开放（<c>row + 1</c>）。</summary>
    ConnectionS = 1 << 1,

    /// <summary>西向通道开放（<c>col - 1</c>）。</summary>
    ConnectionW = 1 << 2,

    /// <summary>东向通道开放（<c>col + 1</c>）。</summary>
    ConnectionE = 1 << 3,

    /// <summary>再生之石碑（Cairn of Return）所在房间。</summary>
    Return = 1 << 4,

    /// <summary>转移之石碑（Cairn of Passage）所在房间。</summary>
    Passage = 1 << 5,

    /// <summary>起始房间。</summary>
    Home = 1 << 6,

    /// <summary>已揭露/已探索房间。</summary>
    Revealed = 1 << 7
}

/// <summary>
/// 深层迷宫 25 格（5×5）BFS 房间寻路器：
/// 使用固定可复用缓冲区实现零堆分配最短房间序列搜索，支持双向通道校验、显式封锁墙壁掩码与石碑目标定位。
/// </summary>
public sealed class DeepDungeonFloorPathfinder
{
    /// <summary>网格边长（5 格）。</summary>
    public const int GridSize = 5;

    /// <summary>房间总数（25 格）。</summary>
    public const int RoomCount = GridSize * GridSize;

    private const byte AllConnectionsMask =
        (byte)(DeepDungeonRoomFlags.ConnectionN
             | DeepDungeonRoomFlags.ConnectionS
             | DeepDungeonRoomFlags.ConnectionW
             | DeepDungeonRoomFlags.ConnectionE);

    // 可复用 BFS 缓冲区，稳态寻路零堆分配。
    private readonly int[] _queue = new int[RoomCount];
    private readonly int[] _parent = new int[RoomCount];
    private readonly bool[] _visited = new bool[RoomCount];
    private readonly byte[] _scratchPath = new byte[RoomCount];

    /// <summary>
    /// 查找从 <paramref name="startRoom"/> 到 <paramref name="targetRoom"/> 的最短房间序列（含起点与终点），
    /// 结果写入 <paramref name="outputPath"/>；不可达或参数非法时返回 false 且 <paramref name="pathLength"/> 为 0。
    /// </summary>
    /// <param name="roomFlags">25 字节房间标记（按行主序 <c>row * 5 + col</c>）。</param>
    /// <param name="startRoom">起始房间索引（0..24）。</param>
    /// <param name="targetRoom">目标房间索引（0..24）。</param>
    /// <param name="outputPath">输出缓冲区（建议长度至少 25）。</param>
    /// <param name="pathLength">实际写入的房间数量。</param>
    /// <param name="blockedWallMasks">可选的每房间封锁方向掩码（使用 <see cref="DeepDungeonRoomFlags.ConnectionN"/> 等方向位表示该方向墙壁被封锁）。</param>
    public bool TryFindShortestPath(
        ReadOnlySpan<byte> roomFlags,
        int startRoom,
        int targetRoom,
        Span<byte> outputPath,
        out int pathLength,
        ReadOnlySpan<byte> blockedWallMasks = default)
    {
        pathLength = 0;
        if (roomFlags.Length < RoomCount
            || startRoom is < 0 or >= RoomCount
            || targetRoom is < 0 or >= RoomCount
            || outputPath.Length == 0)
        {
            return false;
        }

        if (startRoom == targetRoom)
        {
            outputPath[0] = (byte)startRoom;
            pathLength = 1;
            return true;
        }

        Array.Clear(_visited, 0, RoomCount);
        Array.Fill(_parent, -1);

        var head = 0;
        var tail = 0;
        _queue[tail++] = startRoom;
        _visited[startRoom] = true;

        var found = false;
        while (head < tail)
        {
            var current = _queue[head++];
            if (current == targetRoom)
            {
                found = true;
                break;
            }

            var currentFlags = roomFlags[current];
            var currentBlocked = blockedWallMasks.Length >= RoomCount ? blockedWallMasks[current] : (byte)0;
            var row = current / GridSize;
            var col = current % GridSize;

            // 北（row - 1）
            if (row > 0)
                TryEnqueue(roomFlags, blockedWallMasks, current, current - GridSize, currentFlags, currentBlocked, DeepDungeonRoomFlags.ConnectionN, DeepDungeonRoomFlags.ConnectionS, ref tail);
            // 南（row + 1）
            if (row < GridSize - 1)
                TryEnqueue(roomFlags, blockedWallMasks, current, current + GridSize, currentFlags, currentBlocked, DeepDungeonRoomFlags.ConnectionS, DeepDungeonRoomFlags.ConnectionN, ref tail);
            // 西（col - 1）
            if (col > 0)
                TryEnqueue(roomFlags, blockedWallMasks, current, current - 1, currentFlags, currentBlocked, DeepDungeonRoomFlags.ConnectionW, DeepDungeonRoomFlags.ConnectionE, ref tail);
            // 东（col + 1）
            if (col < GridSize - 1)
                TryEnqueue(roomFlags, blockedWallMasks, current, current + 1, currentFlags, currentBlocked, DeepDungeonRoomFlags.ConnectionE, DeepDungeonRoomFlags.ConnectionW, ref tail);
        }

        if (!found)
            return false;

        // 反向回溯到暂存区，再正序拷贝进 outputPath。
        var count = 0;
        for (var node = targetRoom; node != -1; node = _parent[node])
            _scratchPath[count++] = (byte)node;

        if (outputPath.Length < count)
            return false;

        for (var i = 0; i < count; i++)
            outputPath[i] = _scratchPath[count - 1 - i];

        pathLength = count;
        return true;
    }

    /// <summary>查找从起点到转移之石碑（Passage）房间的最短路径。</summary>
    public bool TryFindPathToPassage(
        ReadOnlySpan<byte> roomFlags,
        int startRoom,
        Span<byte> outputPath,
        out int pathLength,
        ReadOnlySpan<byte> blockedWallMasks = default)
    {
        var target = FindFirstRoomWithFlag(roomFlags, DeepDungeonRoomFlags.Passage);
        if (target < 0)
        {
            pathLength = 0;
            return false;
        }

        return TryFindShortestPath(roomFlags, startRoom, target, outputPath, out pathLength, blockedWallMasks);
    }

    /// <summary>查找从起点到再生之石碑（Return）房间的最短路径。</summary>
    public bool TryFindPathToReturn(
        ReadOnlySpan<byte> roomFlags,
        int startRoom,
        Span<byte> outputPath,
        out int pathLength,
        ReadOnlySpan<byte> blockedWallMasks = default)
    {
        var target = FindFirstRoomWithFlag(roomFlags, DeepDungeonRoomFlags.Return);
        if (target < 0)
        {
            pathLength = 0;
            return false;
        }

        return TryFindShortestPath(roomFlags, startRoom, target, outputPath, out pathLength, blockedWallMasks);
    }

    /// <summary>定位首个携带指定标记位的房间索引；未找到时返回 -1。</summary>
    public static int FindFirstRoomWithFlag(ReadOnlySpan<byte> roomFlags, DeepDungeonRoomFlags flag)
    {
        var mask = (byte)flag;
        var limit = Math.Min(roomFlags.Length, RoomCount);
        for (var i = 0; i < limit; i++)
        {
            if ((roomFlags[i] & mask) != 0)
                return i;
        }

        return -1;
    }

    /// <summary>依据 <see cref="DeepDungeonRoomFlags"/> 统计某个房间的开放邻接方向数。</summary>
    public static int CountOpenDoors(byte flags) =>
        BitOperationsCount(flags & AllConnectionsMask);

    private void TryEnqueue(
        ReadOnlySpan<byte> roomFlags,
        ReadOnlySpan<byte> blockedWallMasks,
        int current,
        int neighbor,
        byte currentFlags,
        byte currentBlocked,
        DeepDungeonRoomFlags outFlag,
        DeepDungeonRoomFlags backFlag,
        ref int tail)
    {
        if (_visited[neighbor])
            return;

        var outMask = (byte)outFlag;
        var backMask = (byte)backFlag;

        // 任一侧显式封锁该方向墙壁，或双向任一侧未开放连通，则视为不可通行。
        if ((currentBlocked & outMask) != 0)
            return;
        if (blockedWallMasks.Length >= RoomCount && (blockedWallMasks[neighbor] & backMask) != 0)
            return;
        if ((currentFlags & outMask) == 0 || (roomFlags[neighbor] & backMask) == 0)
            return;

        _visited[neighbor] = true;
        _parent[neighbor] = current;
        _queue[tail++] = neighbor;
    }

    private static int BitOperationsCount(int mask)
    {
        var count = 0;
        while (mask != 0)
        {
            count += mask & 1;
            mask >>= 1;
        }

        return count;
    }
}
