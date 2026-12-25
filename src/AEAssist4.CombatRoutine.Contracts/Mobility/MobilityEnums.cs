namespace AEAssist4.CombatRoutine.Contracts;

/// <summary>位移技能在机制避险规划器中的授权分级。</summary>
public enum MobilityTier : byte
{
    /// <summary>Tier 0：零威力纯位移，无特殊前置资源/仇恨约束，默认允许规划器自动规划与施放。</summary>
    Tier0PureUtility = 0,

    /// <summary>Tier 1：条件位移或受限资源位移（依赖队友/锚点/前置状态/仇恨充能阈值），按安全规则使用。</summary>
    Tier1Conditional = 1,

    /// <summary>Tier 2：带威力突进或后跳，保守默认仅在 ACR 签发租约或 MandatoryHard 救命危局时允许规划器调度。</summary>
    Tier2Damaging = 2,
}

/// <summary>位移技能的战术用途位掩码。</summary>
[Flags]
public enum MobilityUsageFlags : byte
{
    /// <summary>无用途。</summary>
    None = 0,

    /// <summary>躲避危险机制或抢占安全点。</summary>
    Evade = 1 << 0,

    /// <summary>返场突进以快速恢复攻击距离。</summary>
    ReEngage = 1 << 1,

    /// <summary>远离目标或沿自身反方向后撤。</summary>
    Backstep = 1 << 2,

    /// <summary>返回己方场地锚点（如黑魔纹、地狱之门）。</summary>
    ReturnToAnchor = 1 << 3,

    /// <summary>向安全队友吸附位移（如以太步、伊卡洛斯、雷鸣脚、蛇行）。</summary>
    AllySnap = 1 << 4,

    /// <summary>全部用途组合。</summary>
    All = Evade | ReEngage | Backstep | ReturnToAnchor | AllySnap,
}

/// <summary>位移技能的目标解析模式。</summary>
public enum MobilityTargetMode : byte
{
    /// <summary>自身当前朝向前冲（固定距离，需先面向目标方向）。</summary>
    SelfForward = 0,

    /// <summary>自身当前朝向后跳（固定距离，需先反面转向）。</summary>
    SelfBackward = 1,

    /// <summary>以敌方单位为目标突进或相对敌方目标后撤。</summary>
    TargetEnemy = 2,

    /// <summary>以友方/小队成员为目标位移（如黑魔以太步）。</summary>
    TargetAlly = 3,

    /// <summary>地面选点传送（如忍者缩地、青魔绒绒织）。</summary>
    GroundTarget = 4,

    /// <summary>返回己方场地锚点（如魔纹步、地狱回归）。</summary>
    AnchorReturn = 5,

    /// <summary>同时接受敌方或友方单位作为位移目标（如武僧雷鸣脚、蝰蛇蛇行、贤者伊卡洛斯）。</summary>
    TargetEnemyOrAlly = 6,
}

/// <summary>位移技能的运动学轨迹类别（用于区分起止线段安全校验与仅落点安全校验）。</summary>
public enum MobilityKinematicsKind : byte
{
    /// <summary>直线滑步/冲刺/后跳：角色沿起止线段高速掠过，必须校验整条线段不穿死区、地火、死亡墙或镂空洞。</summary>
    SlideDash = 0,

    /// <summary>瞬移传送（如忍者缩地、镰刀回归、青魔绒绒织）：跳过沿途普通地面危险，但仍须校验落点安全、台面合法性与死亡墙约束。</summary>
    Blink = 1,
}

/// <summary>机制避险规划器调度位移技能的全局授权策略。</summary>
public enum MobilityExecutionPolicy : byte
{
    /// <summary>保守默认：Tier 0 自动规划；Tier 1 满足条件与保留规则时规划；Tier 2 仅限有效租约或 MandatoryHard 救命危局。</summary>
    Conservative = 0,

    /// <summary>激进模式（可选开关）：允许规划器在非危局下主动消费满足保留阈值的 Tier 2 位移（仍受运动学安全与主动撤销约束）。</summary>
    Aggressive = 1,

    /// <summary>禁用规划器自动施放任何位移技能（仅保留纯跑动避险或手动触发）。</summary>
    Disabled = 2,
}

/// <summary>机制规划器发起位移请求的紧急程度。</summary>
public enum MobilityUrgency : byte
{
    /// <summary>常规输出/走位优化（返场贴近、减少跑动耗时、保持近战距离）。</summary>
    Routine = 0,

    /// <summary>一般机制避险（存在活跃危险区或软位置目标，优先减少跑动和读条损失）。</summary>
    MechanicAvoidance = 1,

    /// <summary>救命硬危局（徒步已无法在死线前逃离致死伤害或进入必站目标，必须动用位移技能自救）。</summary>
    MandatoryHard = 2,
}

/// <summary>ACR 位移租约标志位掩码。</summary>
[Flags]
public enum MobilityLeaseFlags : byte
{
    /// <summary>无标志（默认未激活，安全降级）。</summary>
    None = 0,

    /// <summary>租约处于激活授权状态。</summary>
    IsActive = 1 << 0,

    /// <summary>允许规划器在常规/非危局窗口提前消费带威力突进或后跳（Tier 2）。</summary>
    AllowEarlyDamagingConsumption = 1 << 1,

    /// <summary>允许消耗至最后一层充能（忽略 <see cref="MobilityLease.MinChargesToReserve"/> 保留约束）。</summary>
    AllowLastCharge = 1 << 2,

    /// <summary>即使租约有效，也仅限 <see cref="MobilityUrgency.MandatoryHard"/> 救命危局使用。</summary>
    AllowEmergencyOnly = 1 << 3,

    /// <summary>ACR 显式撤销规划器的非紧急自动位移调度权（如爆发窗口或连击禁断期）。</summary>
    Revoked = 1 << 4,
}

/// <summary>位移授权仲裁的确定性原因码。</summary>
public enum MobilityAuthorizationReason : byte
{
    /// <summary>策略已禁用自动位移调度。</summary>
    DeniedDisabled = 0,

    /// <summary>技能未解锁、冷却中或充能不足。</summary>
    DeniedNotUnlockedOrUnavailable = 1,

    /// <summary>技能不支持本次请求的战术用途。</summary>
    DeniedUsageMismatch = 2,

    /// <summary>ACR 已显式撤销非紧急位移调度权。</summary>
    DeniedLeaseRevoked = 3,

    /// <summary>保守模式下 Tier 2 带威力位移需要 ACR 租约或 MandatoryHard 救命危局。</summary>
    DeniedTier2RequiresLeaseOrEmergency = 4,

    /// <summary>超出租约允许消耗的充能预算或触及保留充能下限。</summary>
    DeniedChargeBudgetExceeded = 5,

    /// <summary>匹配的 ACR 租约已超出有效时间窗口。</summary>
    DeniedLeaseExpired = 6,

    /// <summary>技能前置条件未满足（如缺少目标、锚点、状态、剑气或受禁移动机制限制）。</summary>
    DeniedConditionNotMet = 7,

    /// <summary>Tier 0 零威力纯位移自动放行。</summary>
    AllowedTier0Auto = 10,

    /// <summary>Tier 1 条件位移在满足前置与保留阈值下放行。</summary>
    AllowedTier1Conditional = 11,

    /// <summary>经 ACR 有效 <see cref="MobilityLease"/> 授权放行。</summary>
    AllowedByLease = 12,

    /// <summary>处于 MandatoryHard 救命危局，越权放行 1 层充能保命。</summary>
    AllowedMandatoryHardOverride = 13,

    /// <summary>激进策略下自动放行带威力位移。</summary>
    AllowedAggressivePolicy = 14,
}
