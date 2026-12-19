namespace AEAssist4.CombatRoutine.Contracts;

/// <summary>
/// 副本机制感知计划构建器：在 <see cref="ITimelineEncounterScript.Configure"/> 中声明脚本覆盖的阶段、
/// 运行期时间轴变量与标志/整数状态，以及各阶段事件/读条/状态/帧感知监听（严格职业无关）。
/// </summary>
public interface ITimelineEncounterPlan
{
    /// <summary>声明本脚本覆盖的阶段 ID 列表（无阶段图副本可使用 <c>"*"</c> 或 <c>"global"</c>）。</summary>
    ITimelineEncounterPlan Phases(params string[] phaseIds);

    /// <summary>声明一个归属单次战斗 run 的受控字符串变量，指定默认值与允许值域。</summary>
    ITimelineEncounterPlan DeclareVariable(string name, string defaultValue, params string[] allowedValues);

    /// <summary>声明一个归属单次战斗 run 的布尔标志及其默认值。</summary>
    ITimelineEncounterPlan DeclareFlag(string name, bool defaultValue = false);

    /// <summary>声明一个归属单次战斗 run 的 64 位整数状态及其默认值。</summary>
    ITimelineEncounterPlan DeclareInt(string name, long defaultValue = 0);

    /// <summary>监听进入指定阶段的时刻（每进入一次触发一次）。</summary>
    ITimelineEncounterSensorBuilder OnPhaseEnter(string phaseId);

    /// <summary>在指定阶段内监听 Boss 施放指定技能（开始读条或完成读条，可选第 N 次出现）。</summary>
    ITimelineEncounterSensorBuilder OnBossCast(
        string phaseId,
        uint actionId,
        TimelineCastStage stage = TimelineCastStage.Start,
        int occurrence = 0);

    /// <summary>在指定阶段内监听作用域目标获得或满足层数/剩余时间条件的指定状态。</summary>
    ITimelineEncounterSensorBuilder OnStatusApplied(
        string phaseId,
        uint statusId,
        TimelineStatusScope scope = TimelineStatusScope.Boss,
        int minStacks = 1,
        long minRemainingMs = 0);

    /// <summary>在指定阶段内监听匹配指定种类、技能 ID 与施放者 DataId 的实时战斗事件。</summary>
    ITimelineEncounterSensorBuilder OnCombatEvent(
        string phaseId,
        CombatEventKind kind,
        uint actionId = 0,
        uint? actorDataId = null,
        int occurrence = 0);

    /// <summary>在指定阶段活跃期间的每个已发布战斗帧执行。</summary>
    ITimelineEncounterSensorBuilder OnPhaseFrame(string phaseId);
}

/// <summary>单条副本感知监听链的终端配置构建器。</summary>
public interface ITimelineEncounterSensorBuilder
{
    /// <summary>附加作者说明文本（用于诊断与视图展示，不影响运行行为）。</summary>
    ITimelineEncounterSensorBuilder Note(string text);

    /// <summary>附加双语作者说明文本（中文与英文，用于诊断与多语言视图展示，不影响运行行为）。</summary>
    ITimelineEncounterSensorBuilder Note(string zhCn, string en) => Note(zhCn);

    /// <summary>声明式地将指定已声明变量设为指定常量值。</summary>
    void SetVariable(string variableName, string value);

    /// <summary>绑定一次性或每帧感知方法组回调（<see cref="TimelineEncounterSensorCallback"/>）。</summary>
    void Observe(TimelineEncounterSensorCallback callback);
}
