using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Jobs.Beastmaster;
using AEAssist4.Jobs;
using AEAssist4.Jobs.Dancer;

namespace AEAssist4.CombatRoutine;

/// <summary>
/// 全职业 PvE 位移技能画像与零堆分配查询引擎（覆盖全部 21 个常规 PvE 战斗职业 + 青魔/驯兽师共 23 职业及弓箭手基础职业）。
/// 所有数据核对自 <c>AEAssist4.Jobs</c> 7.x 技能表与真实 FFXIV 运动学物理特性。
/// </summary>
public static class JobMobilityProfile
{
    /// <summary>黑魔纹实体 DataId。</summary>
    public const uint LeyLinesAnchorDataId = JobStationCatalog.LeyLinesAnchorDataId;

    /// <summary>镰刀地狱之门实体 DataId。</summary>
    public const uint HellsGateAnchorDataId = JobStationCatalog.HellsGateAnchorDataId;

    /// <summary>黑魔纹状态 ID。</summary>
    public const uint LeyLinesStatusId = JobStationCatalog.LeyLinesStatusId;

    /// <summary>镰刀门槛（回归预备）状态 ID。</summary>
    public const uint ThresholdStatusId = JobStationCatalog.ThresholdStatusId;

    /// <summary>忍者月影雷兽预备状态 ID。</summary>
    public const uint RaijuReadyStatusId = JobStationCatalog.RaijuReadyStatusId;

    /// <summary>召唤火神宠爱状态 ID。</summary>
    public const uint IfritsFavorStatusId = JobStationCatalog.IfritsFavorStatusId;

    private static readonly JobId[] StandardPvEJobList =
    [
        // 坦克 (4)
        JobId.Paladin,
        JobId.Warrior,
        JobId.DarkKnight,
        JobId.Gunbreaker,
        // 近战 (6)
        JobId.Monk,
        JobId.Dragoon,
        JobId.Ninja,
        JobId.Samurai,
        JobId.Reaper,
        JobId.Viper,
        // 远敏 (3)
        JobId.Bard,
        JobId.Machinist,
        JobId.Dancer,
        // 法系 (4)
        JobId.BlackMage,
        JobId.Summoner,
        JobId.RedMage,
        JobId.Pictomancer,
        // 治疗 (4)
        JobId.WhiteMage,
        JobId.Scholar,
        JobId.Astrologian,
        JobId.Sage,
    ];

    private static readonly JobId[] AllCombatJobList =
    [
        JobId.Paladin,
        JobId.Warrior,
        JobId.DarkKnight,
        JobId.Gunbreaker,
        JobId.Monk,
        JobId.Dragoon,
        JobId.Ninja,
        JobId.Samurai,
        JobId.Reaper,
        JobId.Viper,
        JobId.Bard,
        JobId.Machinist,
        JobId.Dancer,
        JobId.BlackMage,
        JobId.Summoner,
        JobId.RedMage,
        JobId.Pictomancer,
        JobId.WhiteMage,
        JobId.Scholar,
        JobId.Astrologian,
        JobId.Sage,
        JobId.BlueMage,
        JobId.Beastmaster,
    ];

    // ─────────────────────────── 坦克 (4) ───────────────────────────

    private static readonly JobMobilityAbilitySpec[] PaladinAbilities =
    [
        new(
            ActionId: 16461u,
            Job: JobId.Paladin,
            AsciiName: "Intervene",
            UnlockLevel: 66,
            RecastMs: 30_000,
            BaseMaxCharges: 2,
            CastRangeYalms: 20f,
            TravelDistanceYalms: 20f,
            IsFixedDistance: false,
            TargetMode: MobilityTargetMode.TargetEnemy,
            Kinematics: MobilityKinematicsKind.SlideDash,
            AnimationLockMs: 800,
            DealsDamage: true,
            BasePotency: 150,
            Tier: MobilityTier.Tier2Damaging,
            Usage: MobilityUsageFlags.ReEngage | MobilityUsageFlags.Evade),
    ];

    private static readonly JobMobilityAbilitySpec[] WarriorAbilities =
    [
        new(
            ActionId: 7386u,
            Job: JobId.Warrior,
            AsciiName: "Onslaught",
            UnlockLevel: 62,
            RecastMs: 30_000,
            BaseMaxCharges: 2,
            CastRangeYalms: 20f,
            TravelDistanceYalms: 20f,
            IsFixedDistance: false,
            TargetMode: MobilityTargetMode.TargetEnemy,
            Kinematics: MobilityKinematicsKind.SlideDash,
            AnimationLockMs: 800,
            DealsDamage: true,
            BasePotency: 150,
            Tier: MobilityTier.Tier2Damaging,
            Usage: MobilityUsageFlags.ReEngage | MobilityUsageFlags.Evade,
            EnhancedChargesLevel: 88,
            EnhancedMaxCharges: 3),
        new(
            ActionId: 25753u,
            Job: JobId.Warrior,
            AsciiName: "Primal Rend",
            UnlockLevel: 90,
            RecastMs: 2_500,
            BaseMaxCharges: 1,
            CastRangeYalms: 20f,
            TravelDistanceYalms: 20f,
            IsFixedDistance: false,
            TargetMode: MobilityTargetMode.TargetEnemy,
            Kinematics: MobilityKinematicsKind.SlideDash,
            AnimationLockMs: 1_150,
            DealsDamage: true,
            BasePotency: 700,
            Tier: MobilityTier.Tier2Damaging,
            Usage: MobilityUsageFlags.ReEngage,
            IsGcd: true,
            RequiredStatusId: 2624u),
    ];

    // 7.x 暗影步为零威力高仇恨目标突进；归入 Tier 1（常规保留 1 层充能防抽干返场/乱仇恨）。
    private static readonly JobMobilityAbilitySpec[] DarkKnightAbilities =
    [
        new(
            ActionId: 36926u,
            Job: JobId.DarkKnight,
            AsciiName: "Shadowstride",
            UnlockLevel: 54,
            RecastMs: 30_000,
            BaseMaxCharges: 2,
            CastRangeYalms: 20f,
            TravelDistanceYalms: 20f,
            IsFixedDistance: false,
            TargetMode: MobilityTargetMode.TargetEnemy,
            Kinematics: MobilityKinematicsKind.SlideDash,
            AnimationLockMs: 800,
            DealsDamage: false,
            BasePotency: 0,
            Tier: MobilityTier.Tier1Conditional,
            Usage: MobilityUsageFlags.ReEngage | MobilityUsageFlags.Evade,
            GeneratesEnmity: true,
            DefaultMinReserveCharges: 1),
    ];

    // 7.x 弹道为零威力高仇恨目标突进；归入 Tier 1（常规保留 1 层充能）。
    private static readonly JobMobilityAbilitySpec[] GunbreakerAbilities =
    [
        new(
            ActionId: 36934u,
            Job: JobId.Gunbreaker,
            AsciiName: "Trajectory",
            UnlockLevel: 56,
            RecastMs: 30_000,
            BaseMaxCharges: 2,
            CastRangeYalms: 20f,
            TravelDistanceYalms: 20f,
            IsFixedDistance: false,
            TargetMode: MobilityTargetMode.TargetEnemy,
            Kinematics: MobilityKinematicsKind.SlideDash,
            AnimationLockMs: 800,
            DealsDamage: false,
            BasePotency: 0,
            Tier: MobilityTier.Tier1Conditional,
            Usage: MobilityUsageFlags.ReEngage | MobilityUsageFlags.Evade,
            GeneratesEnmity: true,
            DefaultMinReserveCharges: 1),
    ];

    // ─────────────────────────── 近战 (6) ───────────────────────────

    private static readonly JobMobilityAbilitySpec[] MonkAbilities =
    [
        new(
            ActionId: 25762u,
            Job: JobId.Monk,
            AsciiName: "Thunderclap",
            UnlockLevel: 35,
            RecastMs: 30_000,
            BaseMaxCharges: 2,
            CastRangeYalms: 20f,
            TravelDistanceYalms: 20f,
            IsFixedDistance: false,
            TargetMode: MobilityTargetMode.TargetEnemyOrAlly,
            Kinematics: MobilityKinematicsKind.SlideDash,
            AnimationLockMs: 800,
            DealsDamage: false,
            BasePotency: 0,
            Tier: MobilityTier.Tier0PureUtility,
            Usage: MobilityUsageFlags.Evade | MobilityUsageFlags.ReEngage | MobilityUsageFlags.AllySnap,
            EnhancedChargesLevel: 84,
            EnhancedMaxCharges: 3),
    ];

    private static readonly JobMobilityAbilitySpec[] DragoonAbilities =
    [
        new(
            ActionId: 94u,
            Job: JobId.Dragoon,
            AsciiName: "Elusive Jump",
            UnlockLevel: 35,
            RecastMs: 30_000,
            BaseMaxCharges: 1,
            CastRangeYalms: 0f,
            TravelDistanceYalms: 15f,
            IsFixedDistance: true,
            TargetMode: MobilityTargetMode.SelfBackward,
            Kinematics: MobilityKinematicsKind.SlideDash,
            AnimationLockMs: 800,
            DealsDamage: false,
            BasePotency: 0,
            Tier: MobilityTier.Tier0PureUtility,
            Usage: MobilityUsageFlags.Evade | MobilityUsageFlags.Backstep,
            RequiresPreFacing: true,
            IsBackward: true,
            AllowManualClipGcd: true),
        new(
            ActionId: 36951u,
            Job: JobId.Dragoon,
            AsciiName: "Winged Glide",
            UnlockLevel: 45,
            RecastMs: 60_000,
            BaseMaxCharges: 1,
            CastRangeYalms: 20f,
            TravelDistanceYalms: 20f,
            IsFixedDistance: false,
            TargetMode: MobilityTargetMode.TargetEnemy,
            Kinematics: MobilityKinematicsKind.SlideDash,
            AnimationLockMs: 800,
            DealsDamage: false,
            BasePotency: 0,
            Tier: MobilityTier.Tier0PureUtility,
            Usage: MobilityUsageFlags.ReEngage | MobilityUsageFlags.Evade,
            EnhancedChargesLevel: 84,
            EnhancedMaxCharges: 2),
        new(
            ActionId: 96u,
            Job: JobId.Dragoon,
            AsciiName: "Dragonfire Dive",
            UnlockLevel: 50,
            RecastMs: 120_000,
            BaseMaxCharges: 1,
            CastRangeYalms: 20f,
            TravelDistanceYalms: 20f,
            IsFixedDistance: false,
            TargetMode: MobilityTargetMode.TargetEnemy,
            Kinematics: MobilityKinematicsKind.SlideDash,
            AnimationLockMs: 800,
            DealsDamage: true,
            BasePotency: 500,
            Tier: MobilityTier.Tier2Damaging,
            Usage: MobilityUsageFlags.ReEngage),
        new(
            ActionId: 16480u,
            Job: JobId.Dragoon,
            AsciiName: "Stardiver",
            UnlockLevel: 80,
            RecastMs: 30_000,
            BaseMaxCharges: 1,
            CastRangeYalms: 20f,
            TravelDistanceYalms: 20f,
            IsFixedDistance: false,
            TargetMode: MobilityTargetMode.TargetEnemy,
            Kinematics: MobilityKinematicsKind.SlideDash,
            AnimationLockMs: 800,
            DealsDamage: true,
            BasePotency: 840,
            Tier: MobilityTier.Tier2Damaging,
            Usage: MobilityUsageFlags.ReEngage,
            RequiresLifeOfTheDragon: true),
    ];

    private static readonly JobMobilityAbilitySpec[] NinjaAbilities =
    [
        // 缩地为地面瞬移（Blink），跳过沿途普通地面 AoE，仍需落点安全与台面边界校验。
        new(
            ActionId: 2262u,
            Job: JobId.Ninja,
            AsciiName: "Shukuchi",
            UnlockLevel: 40,
            RecastMs: 60_000,
            BaseMaxCharges: 1,
            CastRangeYalms: 20f,
            TravelDistanceYalms: 20f,
            IsFixedDistance: false,
            TargetMode: MobilityTargetMode.GroundTarget,
            Kinematics: MobilityKinematicsKind.Blink,
            AnimationLockMs: 800,
            DealsDamage: false,
            BasePotency: 0,
            Tier: MobilityTier.Tier0PureUtility,
            Usage: MobilityUsageFlags.Evade | MobilityUsageFlags.ReEngage,
            EnhancedChargesLevel: 74,
            EnhancedMaxCharges: 2),
        new(
            ActionId: 25777u,
            Job: JobId.Ninja,
            AsciiName: "Forked Raiju",
            UnlockLevel: 90,
            RecastMs: 2_500,
            BaseMaxCharges: 1,
            CastRangeYalms: 20f,
            TravelDistanceYalms: 20f,
            IsFixedDistance: false,
            TargetMode: MobilityTargetMode.TargetEnemy,
            Kinematics: MobilityKinematicsKind.SlideDash,
            AnimationLockMs: 800,
            DealsDamage: true,
            BasePotency: 700,
            Tier: MobilityTier.Tier2Damaging,
            Usage: MobilityUsageFlags.ReEngage,
            IsGcd: true,
            RequiredStatusId: RaijuReadyStatusId),
    ];

    private static readonly JobMobilityAbilitySpec[] SamuraiAbilities =
    [
        new(
            ActionId: 7492u,
            Job: JobId.Samurai,
            AsciiName: "Gyoten",
            UnlockLevel: 54,
            RecastMs: 5_000,
            BaseMaxCharges: 1,
            CastRangeYalms: 20f,
            TravelDistanceYalms: 20f,
            IsFixedDistance: false,
            TargetMode: MobilityTargetMode.TargetEnemy,
            Kinematics: MobilityKinematicsKind.SlideDash,
            AnimationLockMs: 800,
            DealsDamage: true,
            BasePotency: 100,
            Tier: MobilityTier.Tier2Damaging,
            Usage: MobilityUsageFlags.ReEngage | MobilityUsageFlags.Evade,
            RequiredGaugeCost: 10),
        new(
            ActionId: 7493u,
            Job: JobId.Samurai,
            AsciiName: "Yaten",
            UnlockLevel: 56,
            RecastMs: 10_000,
            BaseMaxCharges: 1,
            CastRangeYalms: 5f,
            TravelDistanceYalms: 10f,
            IsFixedDistance: true,
            TargetMode: MobilityTargetMode.TargetEnemy,
            Kinematics: MobilityKinematicsKind.SlideDash,
            AnimationLockMs: 800,
            DealsDamage: true,
            BasePotency: 100,
            Tier: MobilityTier.Tier2Damaging,
            Usage: MobilityUsageFlags.Backstep | MobilityUsageFlags.Evade,
            IsBackward: true,
            RequiredGaugeCost: 10),
    ];

    private static readonly JobMobilityAbilitySpec[] ReaperAbilities =
    [
        new(
            ActionId: 24401u,
            Job: JobId.Reaper,
            AsciiName: "Hell's Ingress",
            UnlockLevel: 20,
            RecastMs: 20_000,
            BaseMaxCharges: 1,
            CastRangeYalms: 0f,
            TravelDistanceYalms: 15f,
            IsFixedDistance: true,
            TargetMode: MobilityTargetMode.SelfForward,
            Kinematics: MobilityKinematicsKind.SlideDash,
            AnimationLockMs: 800,
            DealsDamage: false,
            BasePotency: 0,
            Tier: MobilityTier.Tier0PureUtility,
            Usage: MobilityUsageFlags.Evade | MobilityUsageFlags.ReEngage,
            RequiresPreFacing: true,
            AllowManualClipGcd: true,
            SharedRecastGroup: 5),
        new(
            ActionId: 24402u,
            Job: JobId.Reaper,
            AsciiName: "Hell's Egress",
            UnlockLevel: 20,
            RecastMs: 20_000,
            BaseMaxCharges: 1,
            CastRangeYalms: 0f,
            TravelDistanceYalms: 15f,
            IsFixedDistance: true,
            TargetMode: MobilityTargetMode.SelfBackward,
            Kinematics: MobilityKinematicsKind.SlideDash,
            AnimationLockMs: 800,
            DealsDamage: false,
            BasePotency: 0,
            Tier: MobilityTier.Tier0PureUtility,
            Usage: MobilityUsageFlags.Evade | MobilityUsageFlags.Backstep,
            RequiresPreFacing: true,
            IsBackward: true,
            AllowManualClipGcd: true,
            SharedRecastGroup: 5),
        // 回归为瞬移返回地狱之门锚点（Blink），依赖门槛状态 2595 与己方地狱之门实体 0x4C3。
        new(
            ActionId: 24403u,
            Job: JobId.Reaper,
            AsciiName: "Regress",
            UnlockLevel: 74,
            RecastMs: 1_000,
            BaseMaxCharges: 1,
            CastRangeYalms: 30f,
            TravelDistanceYalms: 30f,
            IsFixedDistance: false,
            TargetMode: MobilityTargetMode.AnchorReturn,
            Kinematics: MobilityKinematicsKind.Blink,
            AnimationLockMs: 800,
            DealsDamage: false,
            BasePotency: 0,
            Tier: MobilityTier.Tier1Conditional,
            Usage: MobilityUsageFlags.ReturnToAnchor | MobilityUsageFlags.Evade | MobilityUsageFlags.ReEngage,
            OwnedAnchorDataId: HellsGateAnchorDataId,
            RequiredStatusId: ThresholdStatusId,
            SharedRecastGroup: 2),
    ];

    private static readonly JobMobilityAbilitySpec[] ViperAbilities =
    [
        new(
            ActionId: 34646u,
            Job: JobId.Viper,
            AsciiName: "Slither",
            UnlockLevel: 40,
            RecastMs: 30_000,
            BaseMaxCharges: 2,
            CastRangeYalms: 20f,
            TravelDistanceYalms: 20f,
            IsFixedDistance: false,
            TargetMode: MobilityTargetMode.TargetEnemyOrAlly,
            Kinematics: MobilityKinematicsKind.SlideDash,
            AnimationLockMs: 800,
            DealsDamage: false,
            BasePotency: 0,
            Tier: MobilityTier.Tier0PureUtility,
            Usage: MobilityUsageFlags.Evade | MobilityUsageFlags.ReEngage | MobilityUsageFlags.AllySnap,
            EnhancedChargesLevel: 84,
            EnhancedMaxCharges: 3),
    ];

    // ─────────────────────────── 远敏 (3) ───────────────────────────

    private static readonly JobMobilityAbilitySpec[] BardAbilities =
    [
        new(
            ActionId: 112u,
            Job: JobId.Bard,
            AsciiName: "Repelling Shot",
            UnlockLevel: 15,
            RecastMs: 30_000,
            BaseMaxCharges: 1,
            CastRangeYalms: 15f,
            TravelDistanceYalms: 10f,
            IsFixedDistance: true,
            TargetMode: MobilityTargetMode.TargetEnemy,
            Kinematics: MobilityKinematicsKind.SlideDash,
            AnimationLockMs: 800,
            DealsDamage: false,
            BasePotency: 0,
            Tier: MobilityTier.Tier0PureUtility,
            Usage: MobilityUsageFlags.Backstep | MobilityUsageFlags.Evade,
            IsBackward: true),
    ];

    private static readonly JobMobilityAbilitySpec[] DancerAbilities =
    [
        new(
            ActionId: DancerJobFacts.EnAvantId,
            Job: JobId.Dancer,
            AsciiName: "En Avant",
            UnlockLevel: DancerJobFacts.EnAvantLevel,
            RecastMs: 30_000,
            BaseMaxCharges: 1,
            CastRangeYalms: 0f,
            TravelDistanceYalms: 10f,
            IsFixedDistance: true,
            TargetMode: MobilityTargetMode.SelfForward,
            Kinematics: MobilityKinematicsKind.SlideDash,
            AnimationLockMs: 800,
            DealsDamage: false,
            BasePotency: 0,
            Tier: MobilityTier.Tier0PureUtility,
            Usage: MobilityUsageFlags.Evade | MobilityUsageFlags.ReEngage,
            EnhancedChargesLevel: DancerJobFacts.EnAvantThreeChargesLevel,
            EnhancedMaxCharges: 3,
            RequiresPreFacing: true,
            AllowManualClipGcd: true),
    ];

    // ─────────────────────────── 治疗 (4) ───────────────────────────

    private static readonly JobMobilityAbilitySpec[] WhiteMageAbilities =
    [
        new(
            ActionId: 37008u,
            Job: JobId.WhiteMage,
            AsciiName: "Aetherial Shift",
            UnlockLevel: 40,
            RecastMs: 60_000,
            BaseMaxCharges: 1,
            CastRangeYalms: 0f,
            TravelDistanceYalms: 15f,
            IsFixedDistance: true,
            TargetMode: MobilityTargetMode.SelfForward,
            Kinematics: MobilityKinematicsKind.SlideDash,
            AnimationLockMs: 800,
            DealsDamage: false,
            BasePotency: 0,
            Tier: MobilityTier.Tier0PureUtility,
            Usage: MobilityUsageFlags.Evade | MobilityUsageFlags.ReEngage,
            RequiresPreFacing: true,
            AllowManualClipGcd: true),
    ];

    private static readonly JobMobilityAbilitySpec[] SageAbilities =
    [
        new(
            ActionId: 24295u,
            Job: JobId.Sage,
            AsciiName: "Icarus",
            UnlockLevel: 40,
            RecastMs: 45_000,
            BaseMaxCharges: 1,
            CastRangeYalms: 25f,
            TravelDistanceYalms: 25f,
            IsFixedDistance: false,
            TargetMode: MobilityTargetMode.TargetEnemyOrAlly,
            Kinematics: MobilityKinematicsKind.SlideDash,
            AnimationLockMs: 800,
            DealsDamage: false,
            BasePotency: 0,
            Tier: MobilityTier.Tier0PureUtility,
            Usage: MobilityUsageFlags.Evade | MobilityUsageFlags.ReEngage | MobilityUsageFlags.AllySnap),
    ];

    // ─────────────────────────── 法系 (4) ───────────────────────────

    // 实际 FFXIV 服务端物理中，以太步与魔纹步均为高速直线滑行（穿越地火/死区/死亡墙会触发判定），如实归类为 SlideDash。
    private static readonly JobMobilityAbilitySpec[] BlackMageAbilities =
    [
        new(
            ActionId: 155u,
            Job: JobId.BlackMage,
            AsciiName: "Aetherial Manipulation",
            UnlockLevel: 50,
            RecastMs: 10_000,
            BaseMaxCharges: 1,
            CastRangeYalms: 25f,
            TravelDistanceYalms: 25f,
            IsFixedDistance: false,
            TargetMode: MobilityTargetMode.TargetAlly,
            Kinematics: MobilityKinematicsKind.SlideDash,
            AnimationLockMs: 800,
            DealsDamage: false,
            BasePotency: 0,
            Tier: MobilityTier.Tier1Conditional,
            Usage: MobilityUsageFlags.Evade | MobilityUsageFlags.AllySnap),
        new(
            ActionId: 7419u,
            Job: JobId.BlackMage,
            AsciiName: "Between the Lines",
            UnlockLevel: 62,
            RecastMs: 3_000,
            BaseMaxCharges: 1,
            CastRangeYalms: 25f,
            TravelDistanceYalms: 25f,
            IsFixedDistance: false,
            TargetMode: MobilityTargetMode.AnchorReturn,
            Kinematics: MobilityKinematicsKind.SlideDash,
            AnimationLockMs: 800,
            DealsDamage: false,
            BasePotency: 0,
            Tier: MobilityTier.Tier1Conditional,
            Usage: MobilityUsageFlags.ReturnToAnchor | MobilityUsageFlags.Evade,
            OwnedAnchorDataId: LeyLinesAnchorDataId,
            RequiredStatusId: LeyLinesStatusId),
    ];

    private static readonly JobMobilityAbilitySpec[] SummonerAbilities =
    [
        new(
            ActionId: 25835u,
            Job: JobId.Summoner,
            AsciiName: "Crimson Cyclone",
            UnlockLevel: 86,
            RecastMs: 2_500,
            BaseMaxCharges: 1,
            CastRangeYalms: 25f,
            TravelDistanceYalms: 25f,
            IsFixedDistance: false,
            TargetMode: MobilityTargetMode.TargetEnemy,
            Kinematics: MobilityKinematicsKind.SlideDash,
            AnimationLockMs: 800,
            DealsDamage: true,
            BasePotency: 520,
            Tier: MobilityTier.Tier2Damaging,
            Usage: MobilityUsageFlags.ReEngage,
            IsGcd: true,
            RequiredStatusId: IfritsFavorStatusId),
    ];

    private static readonly JobMobilityAbilitySpec[] RedMageAbilities =
    [
        new(
            ActionId: 7506u,
            Job: JobId.RedMage,
            AsciiName: "Corps-a-corps",
            UnlockLevel: 6,
            RecastMs: 35_000,
            BaseMaxCharges: 2,
            CastRangeYalms: 25f,
            TravelDistanceYalms: 25f,
            IsFixedDistance: false,
            TargetMode: MobilityTargetMode.TargetEnemy,
            Kinematics: MobilityKinematicsKind.SlideDash,
            AnimationLockMs: 800,
            DealsDamage: true,
            BasePotency: 130,
            Tier: MobilityTier.Tier2Damaging,
            Usage: MobilityUsageFlags.ReEngage | MobilityUsageFlags.Evade,
            SharedRecastGroup: 11),
        new(
            ActionId: 7515u,
            Job: JobId.RedMage,
            AsciiName: "Displacement",
            UnlockLevel: 40,
            RecastMs: 35_000,
            BaseMaxCharges: 2,
            CastRangeYalms: 5f,
            TravelDistanceYalms: 15f,
            IsFixedDistance: true,
            TargetMode: MobilityTargetMode.TargetEnemy,
            Kinematics: MobilityKinematicsKind.SlideDash,
            AnimationLockMs: 800,
            DealsDamage: true,
            BasePotency: 180,
            Tier: MobilityTier.Tier2Damaging,
            Usage: MobilityUsageFlags.Backstep | MobilityUsageFlags.Evade,
            IsBackward: true,
            SharedRecastGroup: 10),
    ];

    private static readonly JobMobilityAbilitySpec[] PictomancerAbilities =
    [
        new(
            ActionId: 34684u,
            Job: JobId.Pictomancer,
            AsciiName: "Smudge",
            UnlockLevel: 20,
            RecastMs: 20_000,
            BaseMaxCharges: 1,
            CastRangeYalms: 0f,
            TravelDistanceYalms: 15f,
            IsFixedDistance: true,
            TargetMode: MobilityTargetMode.SelfForward,
            Kinematics: MobilityKinematicsKind.SlideDash,
            AnimationLockMs: 800,
            DealsDamage: false,
            BasePotency: 0,
            Tier: MobilityTier.Tier0PureUtility,
            Usage: MobilityUsageFlags.Evade | MobilityUsageFlags.ReEngage,
            RequiresPreFacing: true,
            AllowManualClipGcd: true),
    ];

    // ─────────────────────────── 限定职业 ───────────────────────────

    private static readonly JobMobilityAbilitySpec[] BlueMageAbilities =
    [
        new(
            ActionId: 11401u,
            Job: JobId.BlueMage,
            AsciiName: "Loom",
            UnlockLevel: 1,
            RecastMs: 2_500,
            BaseMaxCharges: 1,
            CastRangeYalms: 15f,
            TravelDistanceYalms: 15f,
            IsFixedDistance: false,
            TargetMode: MobilityTargetMode.GroundTarget,
            Kinematics: MobilityKinematicsKind.Blink,
            AnimationLockMs: 600,
            DealsDamage: false,
            BasePotency: 0,
            Tier: MobilityTier.Tier1Conditional,
            Usage: MobilityUsageFlags.Evade,
            CastTimeMs: 1_000,
            IsGcd: true,
            RequiredMpCost: 200u),
        new(
            ActionId: 18325u,
            Job: JobId.BlueMage,
            AsciiName: "J Kick",
            UnlockLevel: 1,
            RecastMs: 60_000,
            BaseMaxCharges: 1,
            CastRangeYalms: 25f,
            TravelDistanceYalms: 25f,
            IsFixedDistance: false,
            TargetMode: MobilityTargetMode.TargetEnemy,
            Kinematics: MobilityKinematicsKind.SlideDash,
            AnimationLockMs: 800,
            DealsDamage: true,
            BasePotency: 300,
            Tier: MobilityTier.Tier2Damaging,
            Usage: MobilityUsageFlags.ReEngage,
            SharedRecastGroup: 7,
            RequiredMpCost: 300u),
        new(
            ActionId: 11389u,
            Job: JobId.BlueMage,
            AsciiName: "Flying Frenzy",
            UnlockLevel: 1,
            RecastMs: 2_500,
            BaseMaxCharges: 1,
            CastRangeYalms: 20f,
            TravelDistanceYalms: 20f,
            IsFixedDistance: false,
            TargetMode: MobilityTargetMode.TargetEnemy,
            Kinematics: MobilityKinematicsKind.SlideDash,
            AnimationLockMs: 800,
            DealsDamage: true,
            BasePotency: 150,
            Tier: MobilityTier.Tier2Damaging,
            Usage: MobilityUsageFlags.ReEngage,
            CastTimeMs: 1_000,
            IsGcd: true,
            RequiredMpCost: 200u),
    ];

    private static readonly JobMobilityAbilitySpec[] BeastmasterAbilities =
    [
        new(
            ActionId: 44893u,
            Job: JobId.Beastmaster,
            AsciiName: "Shield Charge",
            UnlockLevel: 24,
            RecastMs: 60_000,
            BaseMaxCharges: 1,
            CastRangeYalms: 20f,
            TravelDistanceYalms: 20f,
            IsFixedDistance: false,
            TargetMode: MobilityTargetMode.TargetEnemy,
            Kinematics: MobilityKinematicsKind.SlideDash,
            AnimationLockMs: 800,
            DealsDamage: true,
            BasePotency: 150,
            Tier: MobilityTier.Tier2Damaging,
            Usage: MobilityUsageFlags.ReEngage | MobilityUsageFlags.Evade),
        new(
            ActionId: 44930u,
            Job: JobId.Beastmaster,
            AsciiName: "Brutal Rage",
            UnlockLevel: BeastmasterJobFacts.MaxLevel,
            RecastMs: BeastmasterJobFacts.InstinctualRecastMs,
            BaseMaxCharges: 1,
            CastRangeYalms: BeastmasterJobFacts.UpgradedInstinctualRange,
            TravelDistanceYalms: BeastmasterJobFacts.UpgradedInstinctualRange,
            IsFixedDistance: false,
            TargetMode: MobilityTargetMode.TargetEnemy,
            Kinematics: MobilityKinematicsKind.SlideDash,
            AnimationLockMs: 800,
            DealsDamage: true,
            BasePotency: BeastmasterJobFacts.UpgradedInstinctualPotency,
            Tier: MobilityTier.Tier2Damaging,
            Usage: MobilityUsageFlags.ReEngage,
            IsGcd: true,
            SharedRecastGroup: BeastmasterJobFacts.InstinctualRecastGroup,
            RequiredGaugeCost: BeastmasterJobFacts.TpCap),
        new(
            ActionId: 44931u,
            Job: JobId.Beastmaster,
            AsciiName: "Hawkish Talons",
            UnlockLevel: BeastmasterJobFacts.MaxLevel,
            RecastMs: BeastmasterJobFacts.InstinctualRecastMs,
            BaseMaxCharges: 1,
            CastRangeYalms: BeastmasterJobFacts.UpgradedInstinctualRange,
            TravelDistanceYalms: BeastmasterJobFacts.UpgradedInstinctualRange,
            IsFixedDistance: false,
            TargetMode: MobilityTargetMode.TargetEnemy,
            Kinematics: MobilityKinematicsKind.SlideDash,
            AnimationLockMs: 800,
            DealsDamage: true,
            BasePotency: BeastmasterJobFacts.UpgradedInstinctualPotency,
            Tier: MobilityTier.Tier2Damaging,
            Usage: MobilityUsageFlags.ReEngage,
            IsGcd: true,
            SharedRecastGroup: BeastmasterJobFacts.InstinctualRecastGroup,
            RequiredGaugeCost: BeastmasterJobFacts.TpCap),
    ];

    /// <summary>解析玩家生效等级：等级同步时按同步等级封顶，避免按未同步等级误判技能解锁与充能上限。</summary>
    internal static byte EffectivePlayerLevel(in CombatFrame frame, byte fallback = 100)
    {
        var raw = frame.Player.Level;
        if (frame.Encounter.IsLevelSynced == true && frame.Encounter.SyncedLevel is > 0 and var synced)
            return raw is > 0 ? Math.Min(raw.Value, synced) : synced;
        return raw ?? fallback;
    }

    /// <summary>全部 21 个标准 PvE 战斗职业列表（零堆分配只读切片）。</summary>
    public static ReadOnlySpan<JobId> StandardPvEJobs => StandardPvEJobList;

    /// <summary>全部 23 个 PvE 战斗职业列表（含青魔法师与驯兽师，零堆分配只读切片）。</summary>
    public static ReadOnlySpan<JobId> AllCombatJobs => AllCombatJobList;

    /// <summary>判断职业是否已纳入全职业 PvE 位移画像覆盖范围（含无原生位移的机工/学者/占星/驯兽师）。</summary>
    public static bool IsKnownPvEJob(JobId job) => job switch
    {
        JobId.Paladin or JobId.Warrior or JobId.DarkKnight or JobId.Gunbreaker
            or JobId.Monk or JobId.Dragoon or JobId.Ninja or JobId.Samurai or JobId.Reaper or JobId.Viper
            or JobId.Bard or JobId.Machinist or JobId.Dancer
            or JobId.BlackMage or JobId.Summoner or JobId.RedMage or JobId.Pictomancer
            or JobId.WhiteMage or JobId.Scholar or JobId.Astrologian or JobId.Sage
            or JobId.BlueMage or JobId.Beastmaster => true,
        _ => false,
    };

    /// <summary>零堆分配获取指定职业的全部静态位移能力定义（无原生位移的职业如机工/学者/占星返回空切片）。</summary>
    public static ReadOnlySpan<JobMobilityAbilitySpec> ForJob(JobId job) => job switch
    {
        JobId.Paladin => PaladinAbilities,
        JobId.Warrior => WarriorAbilities,
        JobId.DarkKnight => DarkKnightAbilities,
        JobId.Gunbreaker => GunbreakerAbilities,
        JobId.Monk => MonkAbilities,
        JobId.Dragoon => DragoonAbilities,
        JobId.Ninja => NinjaAbilities,
        JobId.Samurai => SamuraiAbilities,
        JobId.Reaper => ReaperAbilities,
        JobId.Viper => ViperAbilities,
        JobId.Bard or JobId.Archer => BardAbilities,
        JobId.Dancer => DancerAbilities,
        JobId.WhiteMage => WhiteMageAbilities,
        JobId.BlackMage => BlackMageAbilities,
        JobId.Summoner => SummonerAbilities,
        JobId.RedMage => RedMageAbilities,
        JobId.Pictomancer => PictomancerAbilities,
        JobId.Sage => SageAbilities,
        JobId.BlueMage => BlueMageAbilities,
        JobId.Beastmaster => BeastmasterAbilities,
        // 机工士、学者、占星术士无原生位移技能（仅使用通用冲刺）。
        _ => ReadOnlySpan<JobMobilityAbilitySpec>.Empty,
    };

    internal static uint ResolveReservedDashActionId(JobId? job, IRotationCallbackHost? rotation)
    {
        if (job is not (JobId.Paladin or JobId.Warrior or JobId.DarkKnight or JobId.Gunbreaker)
            || rotation?.SettingsValues is not { } settings
            || !settings.TryGetValue(MobilitySettingKeys.ReserveDash, out var toggle)
            || toggle is not { Kind: SettingValueKind.Bool, Bool: true })
            return 0;

        // 切职时旧包可能尚未卸载，只读取当前职业的设置。四坦的首项均为本职目标突进。
        var jobs = rotation.SupportedJobs;
        for (var i = 0; i < jobs.Count; i++)
            if (jobs[i] == job)
                return ForJob(job.Value)[0].ActionId;
        return 0;
    }

    /// <summary>O(1) 零堆分配按 ActionId 查询位移能力静态画像。</summary>
    public static bool TryGetAbility(uint actionId, out JobMobilityAbilitySpec spec)
    {
        switch (actionId)
        {
            case 16461u:
                spec = PaladinAbilities[0];
                return true;
            case 7386u:
                spec = WarriorAbilities[0];
                return true;
            case 25753u:
                spec = WarriorAbilities[1];
                return true;
            case 36926u:
                spec = DarkKnightAbilities[0];
                return true;
            case 36934u:
                spec = GunbreakerAbilities[0];
                return true;
            case 25762u:
                spec = MonkAbilities[0];
                return true;
            case 94u:
                spec = DragoonAbilities[0];
                return true;
            case 36951u:
                spec = DragoonAbilities[1];
                return true;
            case 96u:
                spec = DragoonAbilities[2];
                return true;
            case 16480u:
                spec = DragoonAbilities[3];
                return true;
            case 2262u:
                spec = NinjaAbilities[0];
                return true;
            case 25777u:
                spec = NinjaAbilities[1];
                return true;
            case 7492u:
                spec = SamuraiAbilities[0];
                return true;
            case 7493u:
                spec = SamuraiAbilities[1];
                return true;
            case 24401u:
                spec = ReaperAbilities[0];
                return true;
            case 24402u:
                spec = ReaperAbilities[1];
                return true;
            case 24403u:
                spec = ReaperAbilities[2];
                return true;
            case 34646u:
                spec = ViperAbilities[0];
                return true;
            case 112u:
                spec = BardAbilities[0];
                return true;
            case 16010u:
                spec = DancerAbilities[0];
                return true;
            case 37008u:
                spec = WhiteMageAbilities[0];
                return true;
            case 155u:
                spec = BlackMageAbilities[0];
                return true;
            case 7419u:
                spec = BlackMageAbilities[1];
                return true;
            case 25835u:
                spec = SummonerAbilities[0];
                return true;
            case 7506u:
                spec = RedMageAbilities[0];
                return true;
            case 7515u:
                spec = RedMageAbilities[1];
                return true;
            case 34684u:
                spec = PictomancerAbilities[0];
                return true;
            case 24295u:
                spec = SageAbilities[0];
                return true;
            case 11401u:
                spec = BlueMageAbilities[0];
                return true;
            case 18325u:
                spec = BlueMageAbilities[1];
                return true;
            case 11389u:
                spec = BlueMageAbilities[2];
                return true;
            case 44893u:
                spec = BeastmasterAbilities[0];
                return true;
            case 44930u:
                spec = BeastmasterAbilities[1];
                return true;
            case 44931u:
                spec = BeastmasterAbilities[2];
                return true;
            default:
                spec = default;
                return false;
        }
    }

    /// <summary>
    /// 零堆分配查询指定职业在给定等级、实时冷却/充能/状态与策略租约下的全部已授权可用位移能力，
    /// 按授权分级（Tier 0 优先）与剩余充能降序写入 <paramref name="destination"/>，返回写入条目数。
    /// </summary>
    public static int QueryAvailable(
        JobId job,
        byte playerLevel,
        long nowMs,
        MobilityUsageFlags requestedUsage,
        MobilityExecutionPolicy policy,
        MobilityUrgency urgency,
        in MobilityLease lease,
        ReadOnlySpan<JobMobilityActionRuntime> runtimeStates,
        ReadOnlySpan<uint> activePlayerStatusIds,
        in JobMobilityEnvironmentState environment,
        Span<JobMobilityAbilityCandidate> destination,
        byte chargesAlreadySpentOnLease = 0,
        bool assumeReadyWhenUnlisted = false)
    {
        if (destination.IsEmpty || policy == MobilityExecutionPolicy.Disabled || environment.IsNoMovementActive)
            return 0;

        var abilities = ForJob(job);
        if (abilities.IsEmpty)
            return 0;

        var count = 0;
        for (var i = 0; i < abilities.Length; i++)
        {
            ref readonly var spec = ref abilities[i];
            if (playerLevel < spec.UnlockLevel)
                continue;

            var maxCharges = spec.ResolveMaxCharges(playerLevel);
            if (!TryResolveRuntimeState(
                    spec.ActionId,
                    maxCharges,
                    runtimeStates,
                    assumeReadyWhenUnlisted,
                    out var availableCharges,
                    out var cooldownRemainingMs,
                    out var isUnlockedAndReady))
            {
                continue;
            }

            var preconditionsMet = ArePreconditionsMet(in spec, activePlayerStatusIds, in environment);
            var auth = MobilityLeaseArbiter.Evaluate(
                actionId: spec.ActionId,
                tier: spec.Tier,
                actionSupportedUsage: spec.Usage,
                requestedUsage: requestedUsage,
                policy: policy,
                urgency: urgency,
                availableCharges: availableCharges,
                maxCharges: maxCharges,
                isUnlockedAndReady: isUnlockedAndReady,
                preconditionsMet: preconditionsMet,
                lease: in lease,
                nowMs: nowMs,
                defaultMinReserveCharges: spec.DefaultMinReserveCharges,
                chargesAlreadySpentOnLease: chargesAlreadySpentOnLease);

            if (!auth.IsAllowed)
                continue;

            var candidate = new JobMobilityAbilityCandidate(spec, availableCharges, maxCharges, cooldownRemainingMs, auth);
            InsertOrdered(destination, ref count, in candidate);
        }

        return count;
    }

    /// <summary>
    /// 直接从当帧 <see cref="CombatFrame"/> 零堆分配查询已授权可用位移能力列表并按优先级写入 <paramref name="destination"/>。
    /// </summary>
    public static int QueryAvailable(
        in CombatFrame frame,
        MobilityUsageFlags requestedUsage,
        MobilityExecutionPolicy policy,
        MobilityUrgency urgency,
        in MobilityLease lease,
        Span<JobMobilityAbilityCandidate> destination,
        byte chargesAlreadySpentOnLease = 0,
        bool assumeReadyWhenUnlisted = false,
        bool? hasSafeAllyTargetOverride = null)
    {
        if (destination.IsEmpty
            || policy == MobilityExecutionPolicy.Disabled
            || frame.Player.JobId is not { } job
            || frame.Player.IsDead == true
            || frame.WorldHints.ImminentSpecialMode == WorldSpecialMode.NoMovement)
        {
            return 0;
        }

        var abilities = ForJob(job);
        if (abilities.IsEmpty)
            return 0;

        var playerLevel = EffectivePlayerLevel(in frame, 100);
        var nowMs = frame.Header.SampledAtMs;
        var playerId = frame.Player.ObjectId;
        var actionStates = frame.ActionStates.Span;
        var statuses = frame.Statuses.Span;
        var entities = frame.Entities.Span;
        var party = frame.Party.Span;

        var hasValidEnemyTarget = HasValidHostileTarget(in frame, entities);
        var hasSafeAlly = hasSafeAllyTargetOverride ?? HasAliveOtherPartyMember(party, playerId);
        var hasLeyLinesAnchor = HasOwnedEntity(entities, playerId, LeyLinesAnchorDataId);
        var hasHellsGateAnchor = HasOwnedEntity(entities, playerId, HellsGateAnchorDataId);
        var hasLifeOfTheDragon = frame.JobGauge is { Kind: JobGaugeKind.Dragoon, Dragoon: { } dragoonGauge }
            && (dragoonGauge.IsLifeOfTheDragonActive || dragoonGauge.LifeOfTheDragonRemainingMs > 0);
        var samuraiKenki = frame.JobGauge is { Kind: JobGaugeKind.Samurai, Samurai: { } samuraiGauge }
            ? samuraiGauge.Kenki
            : (byte)0;
        var currentMp = frame.Player.CurrentMp ?? 10_000u;
        var isMoving = frame.Player.IsMoving == true;

        var env = new JobMobilityEnvironmentState(
            HasValidEnemyTarget: hasValidEnemyTarget,
            HasSafeAllyTarget: hasSafeAlly,
            HasSelfStationAnchor: hasLeyLinesAnchor,
            HasHellsGateAnchor: hasHellsGateAnchor,
            IsNoMovementActive: false,
            HasLifeOfTheDragon: hasLifeOfTheDragon,
            SamuraiKenki: samuraiKenki,
            CurrentMp: currentMp,
            PlayerIsMoving: isMoving)
        {
            BeastmasterTp = frame.JobGauge?.Beastmaster?.TpGauge ?? 0
        };

        var count = 0;
        for (var i = 0; i < abilities.Length; i++)
        {
            ref readonly var spec = ref abilities[i];
            if (playerLevel < spec.UnlockLevel)
                continue;

            var maxCharges = spec.ResolveMaxCharges(playerLevel);
            if (!TryResolveFrameActionState(
                    spec.ActionId,
                    maxCharges,
                    actionStates,
                    assumeReadyWhenUnlisted,
                    out var availableCharges,
                    out var cooldownRemainingMs,
                    out var isUnlockedAndReady,
                    out var actionMaxCharges))
            {
                continue;
            }

            var preconditionsMet = AreFramePreconditionsMet(in spec, playerId, statuses, in env);
            var auth = MobilityLeaseArbiter.Evaluate(
                actionId: spec.ActionId,
                tier: spec.Tier,
                actionSupportedUsage: spec.Usage,
                requestedUsage: requestedUsage,
                policy: policy,
                urgency: urgency,
                availableCharges: availableCharges,
                maxCharges: actionMaxCharges,
                isUnlockedAndReady: isUnlockedAndReady,
                preconditionsMet: preconditionsMet,
                lease: in lease,
                nowMs: nowMs,
                defaultMinReserveCharges: spec.DefaultMinReserveCharges,
                chargesAlreadySpentOnLease: chargesAlreadySpentOnLease);

            if (!auth.IsAllowed)
                continue;

            var candidate = new JobMobilityAbilityCandidate(spec, availableCharges, actionMaxCharges, cooldownRemainingMs, auth);
            InsertOrdered(destination, ref count, in candidate);
        }

        return count;
    }

    private static bool TryResolveRuntimeState(
        uint actionId,
        byte defaultMaxCharges,
        ReadOnlySpan<JobMobilityActionRuntime> runtimeStates,
        bool assumeReadyWhenUnlisted,
        out byte availableCharges,
        out long cooldownRemainingMs,
        out bool isUnlockedAndReady)
    {
        for (var i = 0; i < runtimeStates.Length; i++)
        {
            ref readonly var rt = ref runtimeStates[i];
            if (rt.ActionId != actionId)
                continue;

            availableCharges = rt.CurrentCharges;
            cooldownRemainingMs = Math.Max(0L, rt.CooldownRemainingMs);
            isUnlockedAndReady = rt.IsUnlocked
                && rt.IsUsable
                && rt.HasSufficientResource
                && rt.CurrentCharges > 0;
            return true;
        }

        if (assumeReadyWhenUnlisted)
        {
            availableCharges = defaultMaxCharges;
            cooldownRemainingMs = 0L;
            isUnlockedAndReady = defaultMaxCharges > 0;
            return true;
        }

        availableCharges = 0;
        cooldownRemainingMs = 0L;
        isUnlockedAndReady = false;
        return false;
    }

    // 无原生动作服务的离线调度只信任帧内确认的多余充能；未知充能不能靠技能已就绪来推断。
    internal static bool HasSpareDashCharge(in CombatFrame frame) =>
        TryResolveFrameActionState(frame.ReservedDashActionId, 0, frame.ActionStates.Span, false,
            out var charges, out _, out var ready, out _) && ready && charges > 1;

    private static bool TryResolveFrameActionState(
        uint actionId,
        byte defaultMaxCharges,
        ReadOnlySpan<ActionStateSnapshot> actionStates,
        bool assumeReadyWhenUnlisted,
        out byte availableCharges,
        out long cooldownRemainingMs,
        out bool isUnlockedAndReady,
        out byte resolvedMaxCharges)
    {
        for (var i = 0; i < actionStates.Length; i++)
        {
            ref readonly var st = ref actionStates[i];
            if (st.CanonicalId != actionId && st.ResolvedId != actionId)
                continue;

            if (st.Availability != Availability.Available)
            {
                availableCharges = 0;
                cooldownRemainingMs = 0L;
                isUnlockedAndReady = false;
                resolvedMaxCharges = defaultMaxCharges;
                return false;
            }

            resolvedMaxCharges = st.MaximumCharges is > 0 ? st.MaximumCharges.Value : defaultMaxCharges;
            cooldownRemainingMs = Math.Max(0L, st.CooldownRemainingMs ?? 0L);

            if (st.CurrentCharges.HasValue)
            {
                availableCharges = st.CurrentCharges.Value;
            }
            else if (st.IsOffCooldown.HasValue)
            {
                availableCharges = st.IsOffCooldown.Value ? (byte)1 : (byte)0;
            }
            else
            {
                availableCharges = cooldownRemainingMs <= 0L ? (byte)1 : (byte)0;
            }

            var unlocked = st.IsUnlocked ?? true;
            var usable = st.IsUsable ?? true;
            var resourceOk = st.IsResourceSufficient ?? true;
            isUnlockedAndReady = unlocked && usable && resourceOk && availableCharges > 0;
            return true;
        }

        if (assumeReadyWhenUnlisted)
        {
            availableCharges = defaultMaxCharges;
            cooldownRemainingMs = 0L;
            isUnlockedAndReady = defaultMaxCharges > 0;
            resolvedMaxCharges = defaultMaxCharges;
            return true;
        }

        availableCharges = 0;
        cooldownRemainingMs = 0L;
        isUnlockedAndReady = false;
        resolvedMaxCharges = defaultMaxCharges;
        return false;
    }

    private static bool ArePreconditionsMet(
        in JobMobilityAbilitySpec spec,
        ReadOnlySpan<uint> activePlayerStatusIds,
        in JobMobilityEnvironmentState env)
    {
        if (!AreEnvironmentConditionsMet(in spec, in env))
            return false;

        if (spec.RequiredStatusId != 0u && !ContainsStatusId(activePlayerStatusIds, spec.RequiredStatusId))
            return false;

        return true;
    }

    private static bool AreFramePreconditionsMet(
        in JobMobilityAbilitySpec spec,
        ulong playerObjectId,
        ReadOnlySpan<StatusSnapshot> statuses,
        in JobMobilityEnvironmentState env)
    {
        if (!AreEnvironmentConditionsMet(in spec, in env))
            return false;

        if (spec.RequiredStatusId != 0u && !PlayerHasStatus(statuses, playerObjectId, spec.RequiredStatusId))
            return false;

        return true;
    }

    private static bool AreEnvironmentConditionsMet(in JobMobilityAbilitySpec spec, in JobMobilityEnvironmentState env)
    {
        if (env.IsNoMovementActive)
            return false;

        if (spec.CastTimeMs > 0 && env.PlayerIsMoving)
            return false;

        if (spec.RequiredMpCost > 0u && env.CurrentMp < spec.RequiredMpCost)
            return false;

        if (spec.RequiredGaugeCost > 0 && spec.Job == JobId.Samurai && env.SamuraiKenki < spec.RequiredGaugeCost)
            return false;

        if (spec.Job == JobId.Beastmaster && env.BeastmasterTp < spec.RequiredGaugeCost)
            return false;

        if (spec.RequiresLifeOfTheDragon && !env.HasLifeOfTheDragon)
            return false;

        switch (spec.TargetMode)
        {
            case MobilityTargetMode.TargetEnemy:
                if (!env.HasValidEnemyTarget)
                    return false;
                break;

            case MobilityTargetMode.TargetAlly:
                if (!env.HasSafeAllyTarget)
                    return false;
                break;

            case MobilityTargetMode.TargetEnemyOrAlly:
                if (!env.HasValidEnemyTarget && !env.HasSafeAllyTarget)
                    return false;
                break;

            case MobilityTargetMode.AnchorReturn:
                if (spec.OwnedAnchorDataId == LeyLinesAnchorDataId && !env.HasSelfStationAnchor)
                    return false;
                if (spec.OwnedAnchorDataId == HellsGateAnchorDataId && !env.HasHellsGateAnchor)
                    return false;
                break;
        }

        return true;
    }

    private static bool ContainsStatusId(ReadOnlySpan<uint> statusIds, uint requiredStatusId)
    {
        for (var i = 0; i < statusIds.Length; i++)
        {
            if (statusIds[i] == requiredStatusId)
                return true;
        }

        return false;
    }

    private static bool PlayerHasStatus(ReadOnlySpan<StatusSnapshot> statuses, ulong playerObjectId, uint requiredStatusId)
    {
        for (var i = 0; i < statuses.Length; i++)
        {
            ref readonly var st = ref statuses[i];
            if (st.TargetObjectId == playerObjectId && st.StatusId == requiredStatusId)
                return true;
        }

        return false;
    }

    private static bool HasValidHostileTarget(in CombatFrame frame, ReadOnlySpan<EntitySnapshot> entities)
    {
        if (frame.CurrentTarget.ObjectId is not { } targetId || targetId == 0UL)
            return false;

        for (var i = 0; i < entities.Length; i++)
        {
            ref readonly var entity = ref entities[i];
            if (entity.ObjectId == targetId)
                return entity.IsHostile == true && entity.IsDead != true && entity.IsTargetable != false;
        }

        return false;
    }

    private static bool HasAliveOtherPartyMember(ReadOnlySpan<PartyMemberSnapshot> party, ulong playerObjectId)
    {
        for (var i = 0; i < party.Length; i++)
        {
            ref readonly var member = ref party[i];
            if (member.ObjectId != 0UL
                && member.ObjectId != playerObjectId
                && member.IsDead != true
                && member.IsTargetable != false)
            {
                return true;
            }
        }

        return false;
    }

    private static bool HasOwnedEntity(ReadOnlySpan<EntitySnapshot> entities, ulong ownerObjectId, uint dataId)
    {
        for (var i = 0; i < entities.Length; i++)
        {
            ref readonly var entity = ref entities[i];
            if (entity.DataId == dataId && (entity.OwnerObjectId == ownerObjectId || entity.OwnerObjectId is null))
                return true;
        }

        return false;
    }

    // 零堆分配原位插入排序：Tier 升序（纯位移优先）→ 租约放行优先（UsedLease）→ 可用充能降序 → 冷却升序 → ActionId 升序。
    private static void InsertOrdered(
        Span<JobMobilityAbilityCandidate> destination,
        ref int count,
        in JobMobilityAbilityCandidate item)
    {
        var insertAt = count;
        for (var i = 0; i < count; i++)
        {
            if (ComparePriority(in item, in destination[i]) < 0)
            {
                insertAt = i;
                break;
            }
        }

        if (insertAt >= destination.Length)
            return;

        var limit = count < destination.Length ? count : destination.Length - 1;
        for (var j = limit; j > insertAt; j--)
            destination[j] = destination[j - 1];

        destination[insertAt] = item;
        if (count < destination.Length)
            count++;
    }

    private static int ComparePriority(in JobMobilityAbilityCandidate a, in JobMobilityAbilityCandidate b)
    {
        var tierCmp = ((byte)a.Spec.Tier).CompareTo((byte)b.Spec.Tier);
        if (tierCmp != 0)
            return tierCmp;

        var leaseCmp = (a.Authorization.UsedLease ? 0 : 1).CompareTo(b.Authorization.UsedLease ? 0 : 1);
        if (leaseCmp != 0)
            return leaseCmp;

        var chargesCmp = b.AvailableCharges.CompareTo(a.AvailableCharges);
        if (chargesCmp != 0)
            return chargesCmp;

        var recastCmp = a.Spec.RecastMs.CompareTo(b.Spec.RecastMs);
        if (recastCmp != 0)
            return recastCmp;

        return a.Spec.ActionId.CompareTo(b.Spec.ActionId);
    }
}
