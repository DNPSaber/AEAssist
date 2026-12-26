namespace AEAssist4.CombatRoutine.Contracts;

/// <summary>时间轴对读条职业炮台站桩与微调移动的软引导策略。</summary>
public enum TimelineTurretHoldMode : byte
{
    /// <summary>默认：遵循求解器自身判定。</summary>
    Default = 0,
    /// <summary>优先原地站桩，避免无致命风险时的提前走位。</summary>
    PreferStay = 1,
    /// <summary>允许通过读条末尾滑步逐步向引导点推进。</summary>
    AllowSlidecast = 2,
    /// <summary>建议尽快移动到位（不覆盖宿主硬安全边界）。</summary>
    ImmediateMove = 3,
}

/// <summary>时间轴对自动选敌切换时机的策略提示。</summary>
public enum TimelineTargetSwitchPolicy : byte
{
    /// <summary>默认：遵循宿主常规选敌切换策略。</summary>
    Default = 0,
    /// <summary>等待当前读条结束后再切换目标。</summary>
    WaitCastEnd = 1,
    /// <summary>炮台惰性切目标：优先保留当前可输出且在射程内的目标。</summary>
    LazyTurret = 2,
    /// <summary>立即切换至新目标。</summary>
    Immediate = 3,
}

/// <summary>
/// 宿主提供给受控职业时间轴脚本回调的运行时上下文：
/// 读面仅暴露阶段快照、不可变副本轴、声明标志/整数、ACR 命名事实与战斗耗时；
/// 写面全部在宿主侧缓冲，并按白名单与声明表校验后在安全时机生效。
/// </summary>
public interface ITimelineJobContext
{
    /// <summary>当前阶段状态机快照。</summary>
    TimelinePhaseState PhaseState { get; }

    /// <summary>当前生效的副本时间轴快照；未绑定副本轴时为 null。</summary>
    TimelineSchedule? Schedule { get; }

    /// <summary>当前战斗已流逝毫秒数（不可用时为 0）。</summary>
    long CombatElapsedMs { get; }

    /// <summary>当前生效的本地玩家队内位置标记（允许战斗中临时切换，下一帧生效）。</summary>
    PartyPosition PartyPosition => PartyPosition.None;

    /// <summary>当前时间轴解释器专属的单局跨阶段黑板只读视图（未绑定时为 null）。</summary>
    ITimelineBlackboardRead? Blackboard => null;

    /// <summary>读取当前 run 中通过 <c>DeclareFlag</c> 声明的布尔标志值。</summary>
    bool GetFlag(string name);

    /// <summary>读取当前 run 中通过 <c>DeclareInt</c> 声明的整数状态值。</summary>
    long GetInt(string name);

    /// <summary>读取当前生效的用户可配时间轴策略选项值（未声明时返回空字符串）。</summary>
    string GetOption(string key) => string.Empty;

    /// <summary>检查当前生效的用户可配时间轴策略选项值是否等于指定值（序号比较）。</summary>
    bool GetOptionEquals(string key, string value)
        => string.Equals(GetOption(key), value, StringComparison.Ordinal);

    /// <summary>读取当前 Rotation 写入的命名事实。</summary>
    bool TryGetFact(string name, out TimelineValue value);

    /// <summary>写入当前 run 中已声明的布尔标志值。</summary>
    void SetFlag(string name, bool value);

    /// <summary>写入当前 run 中已声明的整数状态值。</summary>
    void SetInt(string name, long value);

    /// <summary>缓冲调用当前 Rotation 声明的命名命令（<c>commandName</c>）。</summary>
    void InvokeCommand(string commandName);

    /// <summary>缓冲调用当前 Rotation 声明的命名命令并传入单个参数。</summary>
    void InvokeCommand(string commandName, string argName, TimelineValue argValue)
        => InvokeCommand(commandName, (argName, argValue));

    /// <summary>缓冲调用当前 Rotation 声明的命名命令并传入多个命名参数（自定义实现若未覆写此重载，默认实现会丢弃参数）。</summary>
    void InvokeCommand(string commandName, params (string Name, TimelineValue Value)[] args)
        => InvokeCommand(commandName);

    /// <summary>缓冲触发当前 Rotation 声明的设置变更（<c>mutationKey</c>）。</summary>
    void ApplyMutation(string mutationKey);

    /// <summary>缓冲触发当前 Rotation 声明的热键（<c>hotkeyKey</c>）。</summary>
    void InvokeHotkey(string hotkeyKey);

    /// <summary>缓冲暂缓自动爆发，可选设置最大持续毫秒数及是否绑定当前阶段边界。</summary>
    void HoldBurst(long maxDurationMs = 60_000, bool phaseBound = false);

    /// <summary>缓冲释放由脚本或时间轴持有的爆发暂缓。</summary>
    void ReleaseBurst();

    /// <summary>暂缓宿主自动选敌（默认绑定当前阶段边界，切阶段自动恢复）。</summary>
    void SuspendAutoTarget(bool phaseBound = true) { }

    /// <summary>立即恢复被时间轴暂缓的宿主自动选敌。</summary>
    void ResumeAutoTarget() { }

    /// <summary>临时覆写宿主自动选敌优先级（传 <see cref="TimelineTargetPriority.Default"/> 恢复默认；默认绑定当前阶段边界）。</summary>
    void SetTargetSelectorPriority(TimelineTargetPriority priority, bool phaseBound = true) { }

    /// <summary>向宿主自动选敌仲裁槽提交受控独占目标请求（遵循存活/可选/无敌安全校验，默认 1500ms 过期且切阶段自动清零）。</summary>
    void RequestTarget(ulong entityObjectId, long ttlMs = 1500) { }

    /// <summary>向炮台引导通道提交预站位锚点（默认容差 1.5y、默认 TTL 10000ms、绑定当前阶段边界）。</summary>
    void SetTurretPrePosition(float x, float z, float toleranceYalms = 1.5f, float maxDetourYalms = 0f, long ttlMs = 10_000, bool phaseBound = true) { }

    /// <summary>清除当前由时间轴提交的炮台预站位锚点引导。</summary>
    void ClearTurretPrePosition() { }

    /// <summary>向炮台引导通道提交站桩/微调移动软策略引导（默认 TTL 15000ms、绑定当前阶段边界）。</summary>
    void SetTurretHoldPolicy(TimelineTurretHoldMode mode, long ttlMs = 15_000, bool phaseBound = true) { }

    /// <summary>向宿主位移租约通道签发阶段受控的位移授权租约（默认 5000ms、绑定当前阶段边界）。</summary>
    void GrantMobilityLease(
        uint actionId = 0u,
        int validWindowMs = 5_000,
        byte maxChargesToConsume = 1,
        byte minChargesToReserve = 0,
        MobilityUsageFlags allowedUsage = MobilityUsageFlags.All,
        bool allowEarlyDamaging = false,
        bool allowLastCharge = false,
        bool phaseBound = true) { }

    /// <summary>向宿主位移租约通道撤销非紧急位移调度权（默认 5000ms、绑定当前阶段边界；MandatoryHard 救命越权不受影响）。</summary>
    void RevokeMobilityLease(uint actionId = 0u, int validWindowMs = 5_000, bool phaseBound = true) { }

    /// <summary>向炮台引导通道提交以太步推荐队友偏好掩码引导（默认 TTL 15000ms、绑定当前阶段边界）。</summary>
    void SetPreferredAmAllies(PartyPositionMask preferredMask, bool preferClosestInMask = true, long ttlMs = 15_000, bool phaseBound = true) { }

    /// <summary>向近战身位与真北引导通道声明真北充能保留约束（默认保留 1 层、绑定当前阶段边界）。</summary>
    void ReserveTrueNorth(byte minCharges = 1, long untilPhaseOffsetMs = 0, ushort priorityPotency = 100, bool phaseBound = true) { }

    /// <summary>向近战身位与真北引导通道声明已知的近战身位锁定窗口（由全局真北规划器在窗内首个身位 GCD 前动态择机触发，默认绑定当前阶段边界）。</summary>
    void PlanTrueNorthWindow(
        long startOffsetMs,
        long durationMs,
        PositionalLockMode mode = PositionalLockMode.AnyLocked,
        byte requiredCharges = 1,
        ushort potencyWeight = 100,
        bool phaseBound = true) { }

    /// <summary>向近战身位与真北引导通道提交自动真北策略覆写（默认 TTL 15000ms、绑定当前阶段边界）。</summary>
    void SetTrueNorthPolicy(TimelineTrueNorthPolicy mode, long ttlMs = 15_000, bool phaseBound = true) { }

    /// <summary>设置宿主自动选敌切换时机策略（默认绑定当前阶段边界）。</summary>
    void SetTargetSwitchPolicy(TimelineTargetSwitchPolicy policy, float maxRangeYalms = 0f, bool phaseBound = true) { }

    /// <summary>直接请求宿主在指定时间内背对当前目标（只写朝向、不提交动作；0 立即停止）。</summary>
    void FaceAway(long durationMs = FrameworkHostCommands.FaceAwayDefaultDurationMs) { }

    /// <summary>立即停止由时间轴发起的手动背对租约。</summary>
    void StopFaceAway() { }

    /// <summary>发送限流受控的宿主原生界面提示（不经过游戏聊天命令解析器）。</summary>
    void Notify(string message, TimelineNotifyKind kind = TimelineNotifyKind.Toast) { }

    /// <summary>记录限流的信息日志。</summary>
    void LogInfo(string message);

    /// <summary>记录限流的告警日志。</summary>
    void LogWarning(string message);
}
