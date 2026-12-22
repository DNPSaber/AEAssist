using AEAssist4.Framework.Di;

namespace AEAssist4.DutyFlow;

/// <summary>副本流程跟踪事件类别。</summary>
public enum DutyFlowTraceEventKind : byte
{
    /// <summary>状态切换。</summary>
    State = 0,

    /// <summary>节点推进或进入。</summary>
    Node = 1,

    /// <summary>端口调用结果。</summary>
    Port = 2,

    /// <summary>原子热重载。</summary>
    Reload = 3,

    /// <summary>原地暂停。</summary>
    Pause = 4,

    /// <summary>从暂停恢复。</summary>
    Resume = 5,

    /// <summary>手动中止。</summary>
    Abort = 6,

    /// <summary>手动节点跳转。</summary>
    Jump = 7,

    /// <summary>错误或校验失败。</summary>
    Error = 8
}

/// <summary>单条副本流程运行态跟踪记录。</summary>
public readonly record struct DutyFlowTraceEntry(
    float AtSec,
    DutyCycleState CycleState,
    DutyFlowState FlowState,
    int NodeIndex,
    string NodeId,
    DutyFlowNodeKind NodeKind,
    DutyFlowTraceEventKind EventKind,
    string Detail);

/// <summary>
/// 固定容量（64 条）预分配环形缓冲，记录脱战与战斗内的副本流程状态变迁、控制动作与错误原因。
/// 零后台线程、零墙钟依赖，稳态未发生边沿事件时零堆分配。
/// </summary>
[Service]
public sealed class DutyFlowTraceBuffer
{
    /// <summary>环形缓冲固定容量。</summary>
    public const int Capacity = 64;

    private readonly DutyFlowTraceEntry[] _entries = new DutyFlowTraceEntry[Capacity];
    private int _head;
    private int _count;

    /// <summary>当前缓冲内有效条目数（0..Capacity）。</summary>
    public int Count => _count;

    /// <summary>按时间正序（最旧到最新）读取第 <paramref name="index"/> 条记录。</summary>
    public DutyFlowTraceEntry GetAt(int index)
    {
        if ((uint)index >= (uint)_count)
            throw new ArgumentOutOfRangeException(nameof(index));

        var start = _count == Capacity ? _head : 0;
        return _entries[(start + index) % Capacity];
    }

    /// <summary>写入一条边沿跟踪记录（超出容量后覆盖最旧记录）。</summary>
    public void Push(
        float atSec,
        DutyCycleState cycleState,
        DutyFlowState flowState,
        int nodeIndex,
        string nodeId,
        DutyFlowNodeKind nodeKind,
        DutyFlowTraceEventKind eventKind,
        string detail)
    {
        _entries[_head] = new DutyFlowTraceEntry(
            float.IsFinite(atSec) ? atSec : 0f,
            cycleState,
            flowState,
            nodeIndex,
            nodeId ?? string.Empty,
            nodeKind,
            eventKind,
            detail ?? string.Empty);
        _head = (_head + 1) % Capacity;
        if (_count < Capacity)
            _count++;
    }

    /// <summary>清空全部跟踪记录。</summary>
    public void Clear()
    {
        Array.Clear(_entries, 0, _entries.Length);
        _head = 0;
        _count = 0;
    }

    /// <summary>将尾部最新 <paramref name="maxItems"/> 条记录按时间正序拷入目标缓冲区，返回实际拷贝数量。</summary>
    public int CopyRecent(Span<DutyFlowTraceEntry> destination, int maxItems = Capacity)
    {
        var take = Math.Min(_count, Math.Min(destination.Length, Math.Max(0, maxItems)));
        var startIdx = _count - take;
        for (var i = 0; i < take; i++)
            destination[i] = GetAt(startIdx + i);
        return take;
    }
}
