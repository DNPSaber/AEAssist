namespace AEAssist4.CombatRoutine.Contracts;

/// <summary>机制监听锚点：从机制事件起始时刻或判定命中时刻起算提前量。</summary>
public enum TimelineAnchor : byte
{
    /// <summary>机制事件起始时刻（<c>OffsetMs</c>）。</summary>
    Start = 0,

    /// <summary>机制实际判定命中时刻（<c>ImpactAtMs</c>）。</summary>
    Impact = 1,
}

/// <summary>状态监听的目标作用域。</summary>
public enum TimelineStatusScope : byte
{
    /// <summary>本地玩家自身。</summary>
    Player = 0,

    /// <summary>玩家当前选中目标。</summary>
    CurrentTarget = 1,

    /// <summary>Boss 实体。</summary>
    Boss = 2,

    /// <summary>任一小队成员（含本地玩家）。</summary>
    AnyParty = 3,
}

/// <summary>时间轴脚本向宿主自动选敌下发的选敌优先级覆写模式。</summary>
public enum TimelineTargetPriority : byte
{
    /// <summary>恢复使用宿主用户配置的默认选敌优先级。</summary>
    Default = 0,

    /// <summary>优先选择最近敌对目标。</summary>
    Nearest = 1,

    /// <summary>优先选择最大血量最高目标。</summary>
    HighestMaxHp = 2,

    /// <summary>优先选择最大血量最低目标。</summary>
    LowestMaxHp = 3,

    /// <summary>优先选择当前血量最高目标（适用于双目标修血/高血转火）。</summary>
    HighestCurrentHp = 4,

    /// <summary>优先选择当前血量最低目标（适用于残血斩杀）。</summary>
    LowestCurrentHp = 5,
}

/// <summary>受控时间轴原生界面提示级别。</summary>
public enum TimelineNotifyKind : byte
{
    /// <summary>常规原生浮层/Toast 提示。</summary>
    Toast = 0,

    /// <summary>高优先级告警提示。</summary>
    Warning = 1,
}

/// <summary>受控职业时间轴脚本的一次性动作/判定回调委托（稳态热路径应避免托管堆分配）。</summary>
public delegate void TimelineActionCallback(in CombatFrame frame, ITimelineJobContext context);

/// <summary>受控职业时间轴脚本的持续轮询回调委托；返回 <see langword="true"/> 表示轮询已满足条件并结束本次监听。</summary>
public delegate bool TimelinePollingCallback(in CombatFrame frame, ITimelineJobContext context);
