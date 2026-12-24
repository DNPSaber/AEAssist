namespace AEAssist4.Simulation;

// 状态时间轴（只读诊断）：按精确事件边界升序记录状态施加/刷新/移除。默认关闭（零分配）；开启时 `Reset` 仅清空记录并保留开关。
public sealed partial class SimulatedCombatWorld
{
    // 容量只是初始值；诊断模式不承诺零分配，只承诺"关着时零分配"。
    private const int StatusTimelineCapacity = 4_096;

    private List<DiagnosticStatusEvent>? _statusTimeline;

    /// <summary>这一场记录下来的状态时间轴，按 `AtMs` 升序；同一毫秒保持记录顺序。没打开诊断时是空表。</summary>
    public IReadOnlyList<DiagnosticStatusEvent> StatusTimeline =>
        _statusTimeline ?? (IReadOnlyList<DiagnosticStatusEvent>)Array.Empty<DiagnosticStatusEvent>();

    /// <summary>诊断是否打开。报告层用它区分"世界没记"与"世界记了但为空"。</summary>
    public bool IsStatusTimelineEnabled => _statusTimeline is not null;

    /// <summary>
    /// 打开状态时间轴（只在 setup 阶段调用）。重复打开是 no-op；`Reset` 清空已记录的事件但保持打开。
    /// </summary>
    public void EnableStatusTimeline() => _statusTimeline ??= new List<DiagnosticStatusEvent>(StatusTimelineCapacity);

    /// <summary>关掉状态时间轴并丢掉已记录的事件（回到"不分配"的默认形态）。</summary>
    public void DisableStatusTimeline() => _statusTimeline = null;

    // 记一条"此刻"发生的变化。关着时这一句只是一个 null 判断，不分配。
    private void RecordStatusChange(DiagnosticStatusChange change, uint statusId, ulong targetObjectId, long? remainingMs) =>
        InsertStatusEvent(new DiagnosticStatusEvent(_clock.ElapsedMs, statusId, targetObjectId, change, remainingMs));

    // 记一条"指定时刻"发生的变化（到期移除用：边界不一定是这一段末尾）。
    private void RecordStatusChangeAt(long atMs, DiagnosticStatusChange change, uint statusId, ulong targetObjectId,
        long? remainingMs) =>
        InsertStatusEvent(new DiagnosticStatusEvent(atMs, statusId, targetObjectId, change, remainingMs));

    // 按时刻插入（同一毫秒插在既有同刻事件之后，保持记录顺序）。到期边可能早于本步已记录的事件，
    // 所以不能只 `Add`；插入排序让 `StatusTimeline` 的"按发生顺序"是真的，消费者不必再 sort。
    private void InsertStatusEvent(in DiagnosticStatusEvent entry)
    {
        var timeline = _statusTimeline;
        if (timeline is null)
            return;
        if (timeline.Count >= MaxDamageLogEntries)
            timeline.RemoveRange(0, MaxDamageLogEntries / 4);
        var position = timeline.Count;
        while (position > 0 && timeline[position - 1].AtMs > entry.AtMs)
            position--;
        if (position == timeline.Count)
            timeline.Add(entry);
        else
            timeline.Insert(position, entry);
    }

    // 切换场景仅清空事件记录，保留开启状态。
    private void ClearStatusTimeline() => _statusTimeline?.Clear();
}
