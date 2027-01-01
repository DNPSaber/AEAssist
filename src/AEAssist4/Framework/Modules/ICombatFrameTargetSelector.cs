using AEAssist4.CombatRoutine.Contracts;

namespace AEAssist4.Framework.Modules;

/// <summary>目标选择器对外暴露的只读运行时状态摘要。</summary>
public readonly record struct TargetSelectorRuntimeState(
    bool IsExternalSuspended,
    bool IsTimelineSuspended,
    string ActiveScene,
    ulong AutomaticTargetObjectId,
    ulong VirtualAttackTargetObjectId,
    bool LastSelectionIsVirtualTarget,
    bool LastSwitchTriggeredByDutyRule,
    string? LastSwitchDutyRuleNameKey,
    TimelineTargetPriority TimelinePriorityOverride)
{
    /// <summary>无活动目标选择器或未评估时的默认只读状态。</summary>
    public static TargetSelectorRuntimeState Empty { get; } = new(
        IsExternalSuspended: false,
        IsTimelineSuspended: false,
        ActiveScene: "None",
        AutomaticTargetObjectId: 0UL,
        VirtualAttackTargetObjectId: 0UL,
        LastSelectionIsVirtualTarget: false,
        LastSwitchTriggeredByDutyRule: false,
        LastSwitchDutyRuleNameKey: null,
        TimelinePriorityOverride: TimelineTargetPriority.Default);
}

// 框架在完整采样后、循环决策前调用的目标选择模块入口。
public interface ICombatFrameTargetSelector
{
    /// <summary>仅在框架线程调用。硬目标已切换且读回确认时返回 true；清除硬目标时 ID 为 0。不得持有帧缓冲。</summary>
    bool TrySelectTarget(in CombatFrame frame, out ulong selectedObjectId);
    /// <summary>AoE 建议独立于硬目标切换结果；清除硬目标时 ID 为 0。</summary>
    bool TrySelectTarget(in CombatFrame frame, IAoeTargetingProvider? aoe, long epoch, out ulong selectedObjectId,
        out AoeTargetingDecision aoeDecision)
    {
        aoeDecision = default;
        return TrySelectTarget(frame, out selectedObjectId);
    }

    /// <summary>由时间轴设置或恢复自动选敌暂缓（可绑定阶段边界）。</summary>
    void SetTimelineAutoTargetSuspended(bool suspended, bool phaseBound) { }

    /// <summary>由外部流程（如副本流程交互/转场阶段）暂缓或恢复自动切目标，不修改用户持久化配置。</summary>
    void SetExternalSuspendAutoTarget(bool suspended) { }

    /// <summary>当前是否处于外部流程暂缓自动切目标状态。</summary>
    bool IsExternalAutoTargetSuspended => false;

    /// <summary>由时间轴覆写自动选敌优先级（传 <see cref="TimelineTargetPriority.Default"/> 恢复默认，可绑定阶段边界）。</summary>
    void SetTimelinePriorityOverride(TimelineTargetPriority priority, bool phaseBound) { }

    /// <summary>由时间轴向选敌仲裁槽提交受控独占目标请求（按绝对单调毫秒过期，切阶段自动清零）。</summary>
    void SetTimelineRequestedTarget(ulong entityObjectId, long expiresAtMs) { }

    /// <summary>设置由时间轴脚本控制的硬目标切换策略（传 <see cref="TimelineTargetSwitchPolicy.Default"/> 恢复默认）。</summary>
    void SetTimelineTargetSwitchPolicy(TimelineTargetSwitchPolicy policy, float maxRangeYalms = 0f, bool phaseBound = true) { }

    /// <summary>阶段切换时清空全部阶段绑定的时间轴选敌覆写与在途目标请求。</summary>
    void ClearTimelinePhaseBoundOverrides() { }

    /// <summary>脱战、重置或卸载时间轴时清空全部时间轴选敌覆写与在途目标请求。</summary>
    void ClearAllTimelineOverrides() { }

    /// <summary>注入当前生效的时间轴日程（供无头测试或显式覆盖使用；默认读取宿主 <c>CombatTimelineService</c>）。</summary>
    void SetTimelineSchedule(TimelineSchedule? schedule) { }

    /// <summary>最近一次目标切换是否由副本专属选敌规则（<c>IDutyTargetRule</c>）介入触发。</summary>
    bool LastSwitchTriggeredByDutyRule => false;

    /// <summary>Active, eligible duty or timeline request that differs from the current target.</summary>
    ulong PendingForcedTargetId => 0;

    void OnSelectionSkipped() { }

    /// <summary>最近一次由副本专属选敌规则触发切换时对应的规则名称本地化键。</summary>
    string? LastSwitchDutyRuleNameKey => null;

    /// <summary>最近一次 <see cref="TrySelectTarget"/> 返回的是否为不改动游戏硬目标的虚拟攻击目标。</summary>
    bool LastSelectionIsVirtualTarget => false;

    /// <summary>当前目标选择器的只读运行时状态摘要。</summary>
    TargetSelectorRuntimeState RuntimeState => TargetSelectorRuntimeState.Empty with
    {
        IsExternalSuspended = IsExternalAutoTargetSuspended,
        LastSelectionIsVirtualTarget = LastSelectionIsVirtualTarget,
        LastSwitchTriggeredByDutyRule = LastSwitchTriggeredByDutyRule,
        LastSwitchDutyRuleNameKey = LastSwitchDutyRuleNameKey,
    };

    /// <summary>令评估节流立即失效，确保下一帧按最新配置重评。</summary>
    void InvalidateEvaluationThrottle() { }

    /// <summary>
    /// 判定实体在当前帧是否因状态伤害门控、副本选敌规则（如强制死斗/死斗独占排除）或机制禁打而被禁止输出；
    /// 供宿主在交付给 ACR/调度器前标记 <see cref="EntitySnapshot.IsInvincible"/>，避免副目标 DoT 与 AoE 误伤免疫目标。
    /// </summary>
    bool IsDamageExcluded(in CombatFrame frame, in EntitySnapshot entity) => false;
}
