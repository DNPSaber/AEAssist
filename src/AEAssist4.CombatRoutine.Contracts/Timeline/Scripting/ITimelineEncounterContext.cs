namespace AEAssist4.CombatRoutine.Contracts;

/// <summary>受控副本机制感知脚本的回调委托（稳态热路径应避免托管堆分配）。</summary>
public delegate void TimelineEncounterSensorCallback(in CombatFrame frame, ITimelineEncounterContext context);

/// <summary>
/// 宿主提供给受控副本感知脚本回调的运行时上下文（严格职业无关，不暴露命令/设置/热键/爆发控制接口）：
/// 读写面仅限阶段快照、不可变副本轴、战斗耗时与本脚本声明的变量、标志和整数状态。
/// </summary>
public interface ITimelineEncounterContext
{
    /// <summary>当前阶段状态机快照。</summary>
    TimelinePhaseState PhaseState { get; }

    /// <summary>当前生效的副本时间轴快照；未绑定副本轴时为 null。</summary>
    TimelineSchedule? Schedule { get; }

    /// <summary>当前战斗已流逝毫秒数（不可用时为 0）。</summary>
    long CombatElapsedMs { get; }

    /// <summary>当前时间轴解释器专属的单局跨阶段黑板（随 Run 代次变化清空；未绑定时为 null）。</summary>
    ITimelineBlackboard? Blackboard => null;

    /// <summary>读取当前 run 中已声明的时间轴变量值。</summary>
    string GetVariable(string name);

    /// <summary>写入当前 run 中已声明的时间轴变量值（必须属于声明时指定的允许值域）。</summary>
    void SetVariable(string name, string value);

    /// <summary>读取当前 run 中通过 <c>DeclareFlag</c> 声明的布尔标志值。</summary>
    bool GetFlag(string name);

    /// <summary>写入当前 run 中已声明的布尔标志值。</summary>
    void SetFlag(string name, bool value);

    /// <summary>读取当前 run 中通过 <c>DeclareInt</c> 声明的整数状态值。</summary>
    long GetInt(string name);

    /// <summary>写入当前 run 中已声明的整数状态值。</summary>
    void SetInt(string name, long value);

    /// <summary>记录限流的信息日志。</summary>
    void LogInfo(string message);

    /// <summary>记录限流的告警日志。</summary>
    void LogWarning(string message);
}
