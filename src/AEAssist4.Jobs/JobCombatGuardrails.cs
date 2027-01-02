using AEAssist4.CombatRoutine.Contracts;

namespace AEAssist4.Jobs;

/// <summary>零拷贝帧谓词委托（按 <c>in</c> 引用传递约 800B 的 <see cref="CombatFrame"/>，避免热路径值拷贝）。</summary>
public delegate bool CombatFramePredicate(in CombatFrame frame);

/// <summary>描述宿主护栏、远程接敌距离与必插追击保护所需的职业静态规则；所有委托必须为无捕获静态方法以保持热路径零分配。</summary>
public sealed class JobCombatGuardrails
{
    /// <summary>无特殊护栏要求的默认实例。</summary>
    public static readonly JobCombatGuardrails Default = new();

    /// <summary>会因宿主共通技能而破坏循环的状态 ID（如忍者结印、舞者大小舞步）。</summary>
    public ReadOnlyMemory<uint> DisruptiveStatusIds { get; init; } = ReadOnlyMemory<uint>.Empty;

    /// <summary>基于量谱判定当前是否处于会被宿主共通技能打断的状态（仅允许无捕获静态委托）。</summary>
    public CombatFramePredicate? IsActionDisruptiveFromGauge { get; init; }

    /// <summary>基于量谱判定当前是否应延后非紧急宿主共通技能（仅允许无捕获静态委托）。</summary>
    public CombatFramePredicate? ShouldDeferNonUrgentUtilityFromGauge { get; init; }

    /// <summary>远程职业在常规接敌与 Boss 战贴近时的有效最大射程（米）；为空表示沿用职能基础射程。</summary>
    public float? EffectiveRangedEngageMaxYalms { get; init; }

    /// <summary>远程职业常规接敌停止距离（米）；为空时由宿主按默认迟滞边距计算。</summary>
    public float? EffectiveRangedEngageStopYalms { get; init; }

    /// <summary>近身型远程职业在多目标 AoE 场景下进入贴近的距离（米）。</summary>
    public float? RangedAoeCloseEnterYalms { get; init; }

    /// <summary>近身型远程职业在多目标 AoE 场景下停止贴近的距离（米）。</summary>
    public float? RangedAoeCloseStopYalms { get; init; }

    /// <summary>近身型远程职业启用多目标 AoE 贴近逻辑的最低等级。</summary>
    public int RangedAoeMinLevel { get; init; }

    /// <summary>该职业是否启用必插追击能力技保护（如蝰蛇蛇尾/祖灵传承）。</summary>
    public bool HasMandatoryFollowupOgcdGuard { get; init; }
}
