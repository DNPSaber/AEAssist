namespace AEAssist4.CombatRoutine.Contracts;

/// <summary>
/// 职业时间轴计划构建器：在 <see cref="ITimelineJobScript.Configure"/> 中声明脚本覆盖的阶段、
/// 运行期标志/整数、阶段本地爆发允许/禁止时段，以及各阶段事件/机制/帧监听。
/// </summary>
public interface ITimelineJobPlan
{
    /// <summary>声明本脚本覆盖的阶段 ID 列表（无阶段图副本可使用 <c>"*"</c> 或 <c>"global"</c>）。</summary>
    ITimelineJobPlan Phases(params string[] phaseIds);

    /// <summary>声明一个归属单次战斗 run 的布尔标志及其默认值。</summary>
    ITimelineJobPlan DeclareFlag(string name, bool defaultValue = false);

    /// <summary>声明一个归属单次战斗 run 的 64 位整数状态及其默认值。</summary>
    ITimelineJobPlan DeclareInt(string name, long defaultValue = 0);

    /// <summary>声明一个用户可配置的受控时间轴策略选项（用于策略路线/减伤方案切换）。</summary>
    ITimelineJobPlan DeclareOption(string key, string label, string defaultValue, params string[] allowedValues);

    /// <summary>声明一个带说明文本的用户可配置受控时间轴策略选项。</summary>
    ITimelineJobPlan DeclareOption(string key, string label, string description, string defaultValue, string[] allowedValues)
        => DeclareOption(key, label, defaultValue, allowedValues);

    /// <summary>在指定阶段内声明一段允许自动爆发的阶段本地时间窗 <c>[startMs, endMs)</c>。</summary>
    ITimelineJobPlan AllowBurstWindow(string phaseId, long startMs, long endMs);

    /// <summary>在指定阶段内声明一段禁止/暂缓自动爆发的阶段本地时间窗 <c>[startMs, endMs)</c>。</summary>
    ITimelineJobPlan HoldBurstWindow(string phaseId, long startMs, long endMs);

    /// <summary>按副本事件 ID 监听机制响应，支持锚点（起始/命中）、提前量与触发窗口宽度。</summary>
    ITimelineWatchBuilder OnMechanic(
        string eventId,
        TimelineAnchor anchor = TimelineAnchor.Start,
        long leadMs = 0,
        long windowMs = 2000);

    /// <summary>在指定阶段内按副本事件 ID 监听机制响应。</summary>
    ITimelineWatchBuilder OnMechanic(
        string phaseId,
        string eventId,
        TimelineAnchor anchor = TimelineAnchor.Start,
        long leadMs = 0,
        long windowMs = 2000);

    /// <summary>按语义锚点（阶段 ID + 技能 ID + 阶段内第 N 次出现）监听机制响应。</summary>
    ITimelineWatchBuilder OnMechanic(
        string phaseId,
        uint actionId,
        int occurrence = 1,
        TimelineAnchor anchor = TimelineAnchor.Start,
        long leadMs = 0,
        long windowMs = 2000);

    /// <summary>监听进入指定阶段的时刻（每进入一次触发一次）。</summary>
    ITimelineWatchBuilder OnPhaseEnter(string phaseId);

    /// <summary>监听指定阶段内流逝时间进入 <c>[offsetMs, offsetMs + windowMs)</c> 窗口。</summary>
    ITimelineWatchBuilder AtPhaseTime(string phaseId, long offsetMs, long windowMs = 2000);

    /// <summary>监听开怪倒计时进入 <c>[remainingMs - windowMs, remainingMs]</c> 触发窗口（不推进战斗阶段时钟）。</summary>
    ITimelineWatchBuilder OnCountdown(long remainingMs, long windowMs = 500);

    /// <summary>监听开怪前导初始化时机（倒计时开始或进战首帧执行一次）。</summary>
    ITimelineWatchBuilder OnPullInit();

    /// <summary>在指定阶段内监听作用域目标获得或满足层数/剩余时间条件的指定状态。</summary>
    ITimelineWatchBuilder OnStatusApplied(
        string phaseId,
        uint statusId,
        TimelineStatusScope scope = TimelineStatusScope.Player,
        int minStacks = 1,
        long minRemainingMs = 0);

    /// <summary>监听作用域目标移除指定状态（跨阶段生效）。</summary>
    ITimelineWatchBuilder OnStatusRemoved(
        uint statusId,
        TimelineStatusScope scope = TimelineStatusScope.Player);

    /// <summary>在指定阶段内监听作用域目标移除指定状态。</summary>
    ITimelineWatchBuilder OnStatusRemoved(
        string phaseId,
        uint statusId,
        TimelineStatusScope scope = TimelineStatusScope.Player);

    /// <summary>在指定阶段内监听 Boss 施放指定技能（开始读条或完成读条，可选第 N 次出现）。</summary>
    ITimelineWatchBuilder OnBossCast(
        string phaseId,
        uint actionId,
        TimelineCastStage stage = TimelineCastStage.Start,
        int occurrence = 0);

    /// <summary>在指定阶段内监听匹配指定种类、技能 ID 与施放者 DataId 的实时战斗事件。</summary>
    ITimelineWatchBuilder OnCombatEvent(
        string phaseId,
        CombatEventKind kind,
        uint actionId = 0,
        uint? actorDataId = null,
        int occurrence = 0);

    /// <summary>在指定阶段活跃期间的每个已发布战斗帧执行。</summary>
    ITimelineWatchBuilder OnPhaseFrame(string phaseId);
}

/// <summary>单条时间轴监听链的终端动作配置构建器。</summary>
public interface ITimelineWatchBuilder
{
    /// <summary>附加作者说明文本（用于诊断与 Gantt 视图展示，不影响运行行为）。</summary>
    ITimelineWatchBuilder Note(string text);

    /// <summary>附加双语作者说明文本（中文与英文，用于诊断与 Studio/Gantt 多语言展示，不影响运行行为）。</summary>
    ITimelineWatchBuilder Note(string zhCn, string en) => Note(zhCn);

    /// <summary>限定本条监听仅在玩家处于指定队内位置之一时触发（可与 <see cref="Note(string)"/> 任意组合）。</summary>
    ITimelineWatchBuilder ForPositions(params PartyPosition[] positions) => this;

    /// <summary>限定本条监听仅在玩家处于指定队内位置位掩码内时触发。</summary>
    ITimelineWatchBuilder ForPositions(PartyPositionMask positions) => this;

    /// <summary>派发无参命名命令，并可继续链式配置 <see cref="ITimelineCommandConfirmBuilder.Confirm"/>。</summary>
    ITimelineCommandConfirmBuilder UseCommand(string commandName);

    /// <summary>派发单参数命名命令，并可继续链式配置 <see cref="ITimelineCommandConfirmBuilder.Confirm"/>。</summary>
    ITimelineCommandConfirmBuilder UseCommand(string commandName, string argName, TimelineValue argValue);

    /// <summary>派发多命名参数命令，并可继续链式配置 <see cref="ITimelineCommandConfirmBuilder.Confirm"/>。</summary>
    ITimelineCommandConfirmBuilder UseCommand(string commandName, params (string Name, TimelineValue Value)[] args);

    /// <summary>触发已声明的设置变更（<c>mutationKey</c>）。</summary>
    void ApplyMutation(string mutationKey);

    /// <summary>触发已声明的热键（<c>hotkeyKey</c>）。</summary>
    void UseHotkey(string hotkeyKey);

    /// <summary>开启爆发暂缓，支持最大时长上限与阶段边界自动释放。</summary>
    void HoldBurst(long maxDurationMs = 60_000, bool phaseBound = false);

    /// <summary>释放爆发暂缓。</summary>
    void ReleaseBurst();

    /// <summary>绑定一次性方法组回调（<see cref="TimelineActionCallback"/>）。</summary>
    void Run(TimelineActionCallback handler);

    /// <summary>绑定持续轮询方法组回调（<see cref="TimelinePollingCallback"/>），直至返回 <see langword="true"/> 或阶段退出。</summary>
    void Poll(TimelinePollingCallback handler);
}

/// <summary>紧随 <see cref="ITimelineWatchBuilder.UseCommand(string)"/> 之后的命令执行确认配置构建器。</summary>
public interface ITimelineCommandConfirmBuilder
{
    /// <summary>在触发窗口有效期内若命令派发被拒绝（如冷却尚未转好），节流重试直至接受或窗口结束。</summary>
    ITimelineCommandConfirmBuilder RetryUntilWindowEnd() => this;

    /// <summary>要求在超时窗口内确认指定 <c>actionKey</c> 已落地执行，并可选绑定阶段边界。</summary>
    void Confirm(string actionKey, long timeoutMs = 4000, bool phaseBound = true);
}
