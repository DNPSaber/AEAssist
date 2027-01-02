using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Config;
using AEAssist4.Framework.Modules;

namespace AEAssist4.TargetSelector;

/// <summary>单帧选敌排序输入参数包，替代多参数重载以消除参数漂移与误传。</summary>
internal readonly ref struct TargetRankRequest
{
    /// <summary>构造选敌排序请求。</summary>
    public TargetRankRequest(in CombatFrame frame, TargetSelectorSettings settings, bool preserveCurrent)
    {
        Frame = frame;
        Settings = settings;
        PreserveCurrent = preserveCurrent;
    }

    /// <summary>当前战斗帧快照。</summary>
    public CombatFrame Frame { get; init; }

    /// <summary>用户选敌配置。</summary>
    public TargetSelectorSettings Settings { get; init; }

    /// <summary>是否保护当前手动选中的有效目标不被同级规则抢切。</summary>
    public bool PreserveCurrent { get; init; }

    /// <summary>可选 AoE 选点提供者。</summary>
    public IAoeTargetingProvider? AoeProvider { get; init; }

    /// <summary>AoE 提供者代次。</summary>
    public long Epoch { get; init; }

    /// <summary>当帧已排除的不可选敌对目标集合。</summary>
    public IReadOnlySet<ulong>? ExcludedTargets { get; init; }

    /// <summary>已解析的场景上下文。</summary>
    public SmartTargetContext? TargetingContext { get; init; }

    /// <summary>是否仅限野外挖宝敌人。</summary>
    public bool TreasureHuntOnly { get; init; }

    /// <summary>当前由选择器自动持有的目标 ID。</summary>
    public ulong? AutomaticTargetId { get; init; }

    /// <summary>时间轴声明的目标关注列表。</summary>
    public IReadOnlyList<TimelineTarget>? TimelineTargets { get; init; }

    /// <summary>时间轴覆写的排序优先级。</summary>
    public TargetSelectorPriority? PriorityOverride { get; init; }

    /// <summary>临时阻挡（无敌或视线遮挡）目标集合。</summary>
    public IReadOnlySet<ulong>? BlockedTargets { get; init; }

    /// <summary>当前玩家处于定向格挡扇区内的目标集合。</summary>
    public IReadOnlySet<ulong>? ParriedTargets { get; init; }

    /// <summary>状态规则提权的目标集合。</summary>
    public IReadOnlySet<ulong>? PreferredTargets { get; init; }

    /// <summary>是否压制时间轴 focus 对当前有效手动目标的覆盖。</summary>
    public bool SuppressTimelineFocusOverride { get; init; }

    /// <summary>当前允许替换锁定目标的副本规则。</summary>
    public IDutyTargetRule? LockedTargetReplacementRule { get; init; }

    /// <summary>高难副本是否仅允许脚本/规则/时间轴声明的选敌切换。</summary>
    public bool ScriptedTargetsOnly { get; init; }

    /// <summary>是否允许在无活动目标或紧急切火时通过脚本蓝图主动获取首领。</summary>
    public bool AllowBossAcquisition { get; init; }
}
