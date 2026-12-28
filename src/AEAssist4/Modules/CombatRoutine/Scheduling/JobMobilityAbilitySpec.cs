using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Jobs.Dancer;

namespace AEAssist4.CombatRoutine;

/// <summary>
/// 单个 PvE 位移技能的完整静态画像（等级、冷却、充能、距离、目标模式、运动学轨迹、硬直、威力与授权分级）。
/// </summary>
public readonly record struct JobMobilityAbilitySpec(
    uint ActionId,
    JobId Job,
    string AsciiName,
    byte UnlockLevel,
    int RecastMs,
    byte BaseMaxCharges,
    float CastRangeYalms,
    float TravelDistanceYalms,
    bool IsFixedDistance,
    MobilityTargetMode TargetMode,
    MobilityKinematicsKind Kinematics,
    int AnimationLockMs,
    bool DealsDamage,
    int BasePotency,
    MobilityTier Tier,
    MobilityUsageFlags Usage,
    byte EnhancedChargesLevel = 0,
    byte EnhancedMaxCharges = 0,
    int CastTimeMs = 0,
    bool IsGcd = false,
    bool RequiresPreFacing = false,
    bool IsBackward = false,
    bool GeneratesEnmity = false,
    bool AllowManualClipGcd = false,
    uint OwnedAnchorDataId = 0,
    uint RequiredStatusId = 0,
    ushort SharedRecastGroup = 0,
    byte DefaultMinReserveCharges = 0,
    byte RequiredGaugeCost = 0,
    uint RequiredMpCost = 0,
    bool RequiresLifeOfTheDragon = false)
{
    /// <summary>是否必须校验整条起止线段安全（SlideDash 为 true，Blink 为 false）。</summary>
    public bool RequiresSegmentSafety => Kinematics == MobilityKinematicsKind.SlideDash;

    /// <summary>是否必须校验落点安全与台面合法性（所有位移恒为 true）。</summary>
    public bool RequiresDestinationSafety => true;

    /// <summary>是否接受敌方单位作为目标。</summary>
    public bool AcceptsEnemyTarget => TargetMode is MobilityTargetMode.TargetEnemy or MobilityTargetMode.TargetEnemyOrAlly;

    /// <summary>是否接受友方单位作为目标。</summary>
    public bool AcceptsAllyTarget => TargetMode is MobilityTargetMode.TargetAlly or MobilityTargetMode.TargetEnemyOrAlly;

    /// <summary>是否依赖已放置的场地锚点（如黑魔纹或地狱之门）。</summary>
    public bool RequiresAnchorObject => TargetMode == MobilityTargetMode.AnchorReturn && OwnedAnchorDataId != 0u;

    /// <summary>是否属于瞬移传送类位移（Blink）。</summary>
    public bool IsBlink => Kinematics == MobilityKinematicsKind.Blink;

    /// <summary>按当前角色等级解析实际最大充能层数。</summary>
    public byte ResolveMaxCharges(byte playerLevel)
    {
        if (EnhancedChargesLevel > 0 && EnhancedMaxCharges > BaseMaxCharges && playerLevel >= EnhancedChargesLevel)
            return EnhancedMaxCharges;
        if (ActionId == DancerJobFacts.EnAvantId && playerLevel >= DancerJobFacts.EnAvantTwoChargesLevel)
            return 2;
        return BaseMaxCharges;
    }
}
