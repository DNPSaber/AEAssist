using System.Numerics;
using System.Reflection;
using System.Runtime.Loader;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Jobs.DarkKnight;
using AEAssist4.Jobs.Gunbreaker;
using AEAssist4.Jobs.Monk;
using AEAssist4.Jobs.Ninja;
using AEAssist4.Jobs.Paladin;
using AEAssist4.Jobs.Reaper;
using AEAssist4.Jobs.Samurai;
using AEAssist4.Jobs.Viper;
using AEAssist4.Jobs.Warrior;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests;

/// <summary>
/// 离圈（3.0y–4.5y / 8.0y）AoE 回退与连击续段回归测试：
/// 验证 9 个近战/坦克 ACR 在单目标离圈时不把单 Boss 当成怪群误打低威 AoE，
/// 且 2 目标离圈时静止放行、快速贴近近战圈时暂缓交出 AoE 锁死 GCD。
/// </summary>
public sealed class OutOfMeleeAoeRegressionTests
{
    private const ulong PlayerId = 1;
    private const ulong BossId = 10;
    private const ulong AddId = 11;

    // Boss 位于原点（hitbox=1.0），玩家位于 (0, 0, -5.3)（hitbox=0.5，朝向 +Z）：
    // hitbox 净距 = 5.3 - 1.0 - 0.5 = 3.8y（超出 3.0y 近战圈），而 5.0y 自身圆（中心距 <= 6.0）仍能命中目标。
    private const float OutOfMeleePlayerZ = -5.3f;

    [Fact]
    public void SamuraiOutOfMeleeSingleTargetDoesNotUseAoeAndApproachingHoldsTwoTargetAoe()
    {
        using var loaded = LoadAcr("SamuraiAI", "SamuraiAI.dll");
        var gauge = new JobGaugePayload(JobGaugeKind.Samurai, 1, null)
        {
            Samurai = new SamuraiGauge(Kenki: 0, MeditationStacks: 0, Sen: SamuraiSen.None, Kaeshi: SamuraiKaeshi.None),
        };
        StatusSnapshot[] baseBuffs =
        [
            new(PlayerId, SamuraiJobFacts.FugetsuStatus, PlayerId, 30_000, 1),
            new(PlayerId, SamuraiJobFacts.FukaStatus, PlayerId, 30_000, 1),
        ];

        // 1a. 单体普通连击离圈 3.8y：禁止回退风光/风雅/满月/樱花。
        var normalFrame = BuildFrame(
            JobId.Samurai, loaded.Frozen.ActionCatalog, gauge,
            playerZ: OutOfMeleePlayerZ, enemyCount: 1, statuses: baseBuffs);
        var normalGcd = EvaluateLane(loaded.Frozen, ResolverLane.Gcd, normalFrame);
        AssertNotAnyAction(normalGcd,
            SamuraiActions.Fuko.Key, SamuraiActions.Fuga.Key,
            SamuraiActions.Mangetsu.Key, SamuraiActions.Oka.Key,
            SamuraiActions.TenkaGoken.Key, SamuraiActions.TendoGoken.Key);

        // 1b. 携带风光连击段面对单 Boss 离圈 3.8y：禁止续打满月/樱花。
        var carryComboFrame = BuildFrame(
            JobId.Samurai, loaded.Frozen.ActionCatalog, gauge,
            playerZ: OutOfMeleePlayerZ, enemyCount: 1, statuses: baseBuffs,
            combo: new ComboSnapshot(SamuraiActions.Fuko.CanonicalId, 20_000));
        var carryGcd = EvaluateLane(loaded.Frozen, ResolverLane.Gcd, carryComboFrame);
        AssertNotAnyAction(carryGcd,
            SamuraiActions.Mangetsu.Key, SamuraiActions.Oka.Key,
            SamuraiActions.Fuko.Key, SamuraiActions.Fuga.Key);

        // 1c. 明镜止水期间单 Boss 离圈 3.8y：禁止用明镜层数打群体满月/樱花。
        var meikyoFrame = BuildFrame(
            JobId.Samurai, loaded.Frozen.ActionCatalog, gauge,
            playerZ: OutOfMeleePlayerZ, enemyCount: 1,
            statuses: [.. baseBuffs, new(PlayerId, SamuraiJobFacts.MeikyoShisuiStatus, PlayerId, 15_000, 3)]);
        var meikyoGcd = EvaluateLane(loaded.Frozen, ResolverLane.Gcd, meikyoFrame);
        AssertNotAnyAction(meikyoGcd,
            SamuraiActions.Mangetsu.Key, SamuraiActions.Oka.Key,
            SamuraiActions.Fuko.Key, SamuraiActions.Fuga.Key);

        // 1d. 2 目标离圈 3.8y：静止时放行风光；满剑气静止时放行九天。
        var twoTargetStationary = BuildFrame(
            JobId.Samurai, loaded.Frozen.ActionCatalog, gauge,
            playerZ: OutOfMeleePlayerZ, enemyCount: 2, statuses: baseBuffs);
        var stationaryGcd = EvaluateLane(loaded.Frozen, ResolverLane.Gcd, twoTargetStationary);
        Assert.Equal(ResolverOutcome.Execute, stationaryGcd.Outcome);
        Assert.Equal(SamuraiActions.Fuko.Key, stationaryGcd.Intent.ActionKey);

        var fullKenkiGauge = new JobGaugePayload(JobGaugeKind.Samurai, 1, null)
        {
            Samurai = new SamuraiGauge(Kenki: 100, MeditationStacks: 0, Sen: SamuraiSen.None, Kaeshi: SamuraiKaeshi.None),
        };
        ActionCatalogKey[] samBurstOnCd =
        [
            SamuraiActions.Ikishoten.Key, SamuraiActions.Senei.Key, SamuraiActions.Guren.Key,
            SamuraiActions.MeikyoShisui.Key, SamuraiActions.Shoha.Key, SamuraiActions.Zanshin.Key,
            SamuraiActions.Gyoten.Key, SamuraiActions.Yaten.Key, SamuraiActions.Hagakure.Key,
            SamuraiActions.Potion.Key,
        ];
        var stationaryOgcdFrame = BuildFrame(
            JobId.Samurai, loaded.Frozen.ActionCatalog, fullKenkiGauge,
            playerZ: OutOfMeleePlayerZ, enemyCount: 2, statuses: baseBuffs,
            disabledActions: samBurstOnCd, canSubmitGcd: false, canSubmitOgcd: true);
        var stationaryOgcd = EvaluateLane(loaded.Frozen, ResolverLane.Ogcd, stationaryOgcdFrame);
        Assert.Equal(ResolverOutcome.Execute, stationaryOgcd.Outcome);
        Assert.Equal(SamuraiActions.Kyuten.Key, stationaryOgcd.Intent.ActionKey);

        // 单 Boss 离圈 3.8y 且满剑气：禁止把 25 剑气浪费在单目标低威九天上。
        var singleBossOgcdFrame = BuildFrame(
            JobId.Samurai, loaded.Frozen.ActionCatalog, fullKenkiGauge,
            playerZ: OutOfMeleePlayerZ, enemyCount: 1, statuses: baseBuffs,
            disabledActions: samBurstOnCd, canSubmitGcd: false, canSubmitOgcd: true);
        var singleBossOgcd = EvaluateLane(loaded.Frozen, ResolverLane.Ogcd, singleBossOgcdFrame);
        AssertNotAnyAction(singleBossOgcd, SamuraiActions.Kyuten.Key);

        // 1e. 2 目标正高速贴近（5.4y -> 4.6y -> 3.8y，200ms 内接近速度 8y/s，ETA=0.10s <= 0.85s）：暂缓风光与九天。
        using var approachingLoaded = LoadAcr("SamuraiAI", "SamuraiAI.dll");
        var approachingGcdFrame = FeedApproachFrames(
            approachingLoaded.Frozen, JobId.Samurai, fullKenkiGauge,
            enemyCount: 2, statuses: baseBuffs, disabledActions: samBurstOnCd,
            z1: -6.9f, z2: -6.1f, z3: OutOfMeleePlayerZ);
        var approachingGcd = EvaluateLane(approachingLoaded.Frozen, ResolverLane.Gcd, approachingGcdFrame);
        AssertNotAnyAction(approachingGcd,
            SamuraiActions.Fuko.Key, SamuraiActions.Fuga.Key,
            SamuraiActions.Mangetsu.Key, SamuraiActions.Oka.Key);

        var approachingOgcdFrame = approachingGcdFrame with
        {
            ExecutionWindow = approachingGcdFrame.ExecutionWindow with { CanSubmitGcd = false, CanSubmitOgcd = true },
        };
        var approachingOgcd = EvaluateLane(approachingLoaded.Frozen, ResolverLane.Ogcd, approachingOgcdFrame);
        AssertNotAnyAction(approachingOgcd, SamuraiActions.Kyuten.Key);

        // 1f. 2 目标持明镜止水高速贴近（5.4y -> 3.8y）：暂缓满月/樱花，避免浪费明镜层数。
        using var approachingMeikyoLoaded = LoadAcr("SamuraiAI", "SamuraiAI.dll");
        StatusSnapshot[] meikyoBuffs =
        [
            .. baseBuffs,
            new(PlayerId, SamuraiJobFacts.MeikyoShisuiStatus, PlayerId, 15_000, 3),
        ];
        var approachingMeikyoFrame = FeedApproachFrames(
            approachingMeikyoLoaded.Frozen, JobId.Samurai, gauge,
            enemyCount: 2, statuses: meikyoBuffs, disabledActions: [],
            z1: -6.9f, z2: -6.1f, z3: OutOfMeleePlayerZ);
        var approachingMeikyoGcd = EvaluateLane(approachingMeikyoLoaded.Frozen, ResolverLane.Gcd, approachingMeikyoFrame);
        AssertNotAnyAction(approachingMeikyoGcd,
            SamuraiActions.Mangetsu.Key, SamuraiActions.Oka.Key,
            SamuraiActions.Fuko.Key, SamuraiActions.Fuga.Key);
    }

    [Fact]
    public void MonkOutOfMeleeSingleTargetDoesNotUseAoeAndApproachingHoldsTwoTargetAoe()
    {
        using var loaded = LoadAcr("MonkAI", "MonkAI.dll");
        var gauge = new JobGaugePayload(JobGaugeKind.Monk, 1, null)
        {
            Monk = new MonkGauge(
                Chakra: 5,
                BeastChakra1: MonkBeastChakra.None,
                BeastChakra2: MonkBeastChakra.None,
                BeastChakra3: MonkBeastChakra.None,
                Nadi: MonkNadi.None,
                OpoOpoFury: 0,
                RaptorFury: 0,
                CoeurlFury: 0,
                BlitzRemainingMs: 0),
        };
        ActionCatalogKey[] unavailableProcs =
        [
            MonkActions.FiresReply.Key, MonkActions.WindsReply.Key,
            MonkActions.MasterfulBlitz.Key, MonkActions.SixSidedStar.Key,
        ];

        // 2a. 常规身形单 Boss 离圈 3.8y：禁止回退破坏神冲/四面脚/地烈劲。
        var normalFrame = BuildFrame(
            JobId.Monk, loaded.Frozen.ActionCatalog, gauge,
            playerZ: OutOfMeleePlayerZ, enemyCount: 1,
            statuses: [new(PlayerId, MonkJobFacts.OpoOpoFormStatus, PlayerId, 20_000, 1)],
            disabledActions: unavailableProcs);
        var normalGcd = EvaluateLane(loaded.Frozen, ResolverLane.Gcd, normalFrame);
        AssertNotAnyAction(normalGcd,
            MonkActions.ArmOfTheDestroyer.Key, MonkActions.FourPointFury.Key, MonkActions.Rockbreaker.Key);

        // 2b. 震脚期间单 Boss 离圈 3.8y：禁止消耗震脚层数打 AoE。
        var pbFrame = BuildFrame(
            JobId.Monk, loaded.Frozen.ActionCatalog, gauge,
            playerZ: OutOfMeleePlayerZ, enemyCount: 1,
            statuses: [new(PlayerId, MonkJobFacts.PerfectBalanceStatus, PlayerId, 15_000, 3)],
            disabledActions: unavailableProcs);
        var pbGcd = EvaluateLane(loaded.Frozen, ResolverLane.Gcd, pbFrame);
        AssertNotAnyAction(pbGcd,
            MonkActions.ArmOfTheDestroyer.Key, MonkActions.FourPointFury.Key, MonkActions.Rockbreaker.Key);

        // 2c. 2 目标离圈 3.8y：静止时放行破坏神冲，贴近中暂缓。
        var twoTargetStationary = BuildFrame(
            JobId.Monk, loaded.Frozen.ActionCatalog, gauge,
            playerZ: OutOfMeleePlayerZ, enemyCount: 2,
            statuses: [new(PlayerId, MonkJobFacts.OpoOpoFormStatus, PlayerId, 20_000, 1)],
            disabledActions: unavailableProcs);
        var stationaryGcd = EvaluateLane(loaded.Frozen, ResolverLane.Gcd, twoTargetStationary);
        Assert.Equal(ResolverOutcome.Execute, stationaryGcd.Outcome);
        Assert.Equal(MonkActions.ArmOfTheDestroyer.Key, stationaryGcd.Intent.ActionKey);

        using var approachingLoaded = LoadAcr("MonkAI", "MonkAI.dll");
        var approachingFrame = FeedApproachFrames(
            approachingLoaded.Frozen, JobId.Monk, gauge,
            enemyCount: 2,
            statuses: [new(PlayerId, MonkJobFacts.OpoOpoFormStatus, PlayerId, 20_000, 1)],
            disabledActions: unavailableProcs,
            z1: -6.9f, z2: -6.1f, z3: OutOfMeleePlayerZ);
        var approachingGcd = EvaluateLane(approachingLoaded.Frozen, ResolverLane.Gcd, approachingFrame);
        AssertNotAnyAction(approachingGcd,
            MonkActions.ArmOfTheDestroyer.Key, MonkActions.FourPointFury.Key, MonkActions.Rockbreaker.Key);

        // 2d. 单 Boss 离圈 3.8y 满 5 斗气（oGCD 通道）：禁止立刻把 5 斗气砸在单目标 160 威力空鸣拳/万象斗气圈上。
        ActionCatalogKey[] monkBurstsOnCd =
        [
            .. unavailableProcs,
            MonkActions.Brotherhood.Key, MonkActions.RiddleOfFire.Key,
            MonkActions.RiddleOfWind.Key, MonkActions.PerfectBalance.Key,
            MonkActions.TrueNorth.Key, MonkActions.Potion.Key,
        ];
        var singleBossOgcdFrame = BuildFrame(
            JobId.Monk, loaded.Frozen.ActionCatalog, gauge,
            playerZ: OutOfMeleePlayerZ, enemyCount: 1,
            statuses: [new(PlayerId, MonkJobFacts.OpoOpoFormStatus, PlayerId, 20_000, 1)],
            disabledActions: monkBurstsOnCd,
            canSubmitGcd: false, canSubmitOgcd: true);
        var singleBossOgcd = EvaluateLane(loaded.Frozen, ResolverLane.Ogcd, singleBossOgcdFrame);
        AssertNotAnyAction(singleBossOgcd, MonkActions.HowlingFist.Key);

        // 2e. 2 目标静止离圈 3.8y 满 5 斗气（oGCD 通道）：允许交出双目标空鸣拳/万象斗气圈；高速贴近（5.4y -> 3.8y）时暂缓空鸣拳与空开爆发。
        var twoTargetStationaryOgcdFrame = BuildFrame(
            JobId.Monk, loaded.Frozen.ActionCatalog, gauge,
            playerZ: OutOfMeleePlayerZ, enemyCount: 2,
            statuses: [new(PlayerId, MonkJobFacts.OpoOpoFormStatus, PlayerId, 20_000, 1)],
            disabledActions: monkBurstsOnCd,
            canSubmitGcd: false, canSubmitOgcd: true);
        var twoTargetStationaryOgcd = EvaluateLane(loaded.Frozen, ResolverLane.Ogcd, twoTargetStationaryOgcdFrame);
        Assert.Equal(ResolverOutcome.Execute, twoTargetStationaryOgcd.Outcome);
        Assert.Equal(MonkActions.HowlingFist.Key, twoTargetStationaryOgcd.Intent.ActionKey);

        var approachingOgcdFrame = approachingFrame with
        {
            ExecutionWindow = approachingFrame.ExecutionWindow with { CanSubmitGcd = false, CanSubmitOgcd = true },
        };
        var approachingOgcd = EvaluateLane(approachingLoaded.Frozen, ResolverLane.Ogcd, approachingOgcdFrame);
        AssertNotAnyAction(approachingOgcd,
            MonkActions.HowlingFist.Key, MonkActions.Brotherhood.Key,
            MonkActions.RiddleOfFire.Key, MonkActions.PerfectBalance.Key);
    }

    [Fact]
    public void ViperOutOfMeleeSingleTargetDoesNotUseAoeAndApproachingHoldsTwoTargetAoe()
    {
        using var loaded = LoadAcr("ViperAI", "ViperAI.dll");
        var gauge = new JobGaugePayload(JobGaugeKind.Viper, 1, null)
        {
            Viper = new ViperGauge(
                RattlingCoilStacks: 0,
                SerpentOffering: 0,
                AnguineTribute: 0,
                DreadCombo: ViperDreadCombo.None,
                SerpentCombo: ViperSerpentCombo.None),
        };
        StatusSnapshot[] buffs =
        [
            new(PlayerId, ViperJobFacts.HuntersInstinctStatus, PlayerId, 30_000, 1),
            new(PlayerId, ViperJobFacts.SwiftscaledStatus, PlayerId, 30_000, 1),
        ];
        ActionCatalogKey[] unavailableProcs =
        [
            ViperActions.UncoiledFury.Key, ViperActions.Reawaken.Key,
            ViperActions.FirstGeneration.Key, ViperActions.SecondGeneration.Key,
            ViperActions.ThirdGeneration.Key, ViperActions.FourthGeneration.Key,
            ViperActions.Ouroboros.Key,
        ];
        ActionCatalogKey[] viperAoeKeys =
        [
            ViperActions.SteelMaw.Key, ViperActions.ReavingMaw.Key,
            ViperActions.HuntersBite.Key, ViperActions.SwiftskinsBite.Key,
            ViperActions.JaggedMaw.Key, ViperActions.BloodiedMaw.Key,
            ViperActions.Vicepit.Key, ViperActions.HuntersDen.Key, ViperActions.SwiftskinsDen.Key,
        ];

        // 3a. 单 Boss 离圈 3.8y、无飞蛇之尾：禁止误打范围连击或强碎灵蝰。
        var singleFrame = BuildFrame(
            JobId.Viper, loaded.Frozen.ActionCatalog, gauge,
            playerZ: OutOfMeleePlayerZ, enemyCount: 1,
            statuses: buffs, disabledActions: unavailableProcs);
        var singleGcd = EvaluateLane(loaded.Frozen, ResolverLane.Gcd, singleFrame);
        AssertNotAnyAction(singleGcd, viperAoeKeys);

        // 3b. 2 目标离圈 3.8y：静止时放行范围技能，快速贴近中暂缓。
        var twoTargetStationary = BuildFrame(
            JobId.Viper, loaded.Frozen.ActionCatalog, gauge,
            playerZ: OutOfMeleePlayerZ, enemyCount: 2,
            statuses: buffs, disabledActions: unavailableProcs);
        var stationaryGcd = EvaluateLane(loaded.Frozen, ResolverLane.Gcd, twoTargetStationary);
        Assert.Equal(ResolverOutcome.Execute, stationaryGcd.Outcome);
        Assert.Contains(stationaryGcd.Intent.ActionKey, viperAoeKeys);

        using var approachingLoaded = LoadAcr("ViperAI", "ViperAI.dll");
        var approachingFrame = FeedApproachFrames(
            approachingLoaded.Frozen, JobId.Viper, gauge,
            enemyCount: 2, statuses: buffs, disabledActions: unavailableProcs,
            z1: -6.9f, z2: -6.1f, z3: OutOfMeleePlayerZ);
        var approachingGcd = EvaluateLane(approachingLoaded.Frozen, ResolverLane.Gcd, approachingFrame);
        AssertNotAnyAction(approachingGcd, viperAoeKeys);
    }

    [Fact]
    public void DarkKnightOutOfMeleeSingleTargetDoesNotUseAoeAndAllowsTwoTargetQuietus()
    {
        using var loaded = LoadAcr("DarkKnightAI", "DarkKnightAI.dll");
        ActionCatalogKey[] unavailableProcs = [DarkKnightActions.Disesteem.Key];
        ActionCatalogKey[] drkAoeGcds =
        [
            DarkKnightActions.Impalement.Key, DarkKnightActions.Quietus.Key,
            DarkKnightActions.Unleash.Key, DarkKnightActions.StalwartSoul.Key,
        ];

        // 4a. 血乱 3 层单 Boss 离圈 3.8y：禁止把血乱层数浪费在穿刺。
        var deliriumGauge = new JobGaugePayload(JobGaugeKind.DarkKnight, 1, null)
        {
            DarkKnight = new DarkKnightGauge(0, false, 30_000, 0, DarkKnightDeliriumStep.ScarletDelirium),
        };
        var deliriumFrame = BuildFrame(
            JobId.DarkKnight, loaded.Frozen.ActionCatalog, deliriumGauge,
            playerZ: OutOfMeleePlayerZ, enemyCount: 1,
            statuses: [new(PlayerId, DarkKnightJobFacts.Delirium3836Status, PlayerId, 12_000, 3)],
            disabledActions: unavailableProcs);
        AssertNotAnyAction(EvaluateLane(loaded.Frozen, ResolverLane.Gcd, deliriumFrame), drkAoeGcds);

        // 4b. 满暗血 100 单 Boss 离圈 3.8y：禁止回退寂灭。
        var fullBloodGauge = new JobGaugePayload(JobGaugeKind.DarkKnight, 1, null)
        {
            DarkKnight = new DarkKnightGauge(100, false, 30_000, 0, DarkKnightDeliriumStep.ScarletDelirium),
        };
        var fullBloodFrame = BuildFrame(
            JobId.DarkKnight, loaded.Frozen.ActionCatalog, fullBloodGauge,
            playerZ: OutOfMeleePlayerZ, enemyCount: 1,
            disabledActions: unavailableProcs);
        AssertNotAnyAction(EvaluateLane(loaded.Frozen, ResolverLane.Gcd, fullBloodFrame), drkAoeGcds);

        // 4c. 携带释放连击段面对单 Boss 离圈 3.8y：禁止续打刚魂。
        var carryComboFrame = BuildFrame(
            JobId.DarkKnight, loaded.Frozen.ActionCatalog, deliriumGauge,
            playerZ: OutOfMeleePlayerZ, enemyCount: 1,
            combo: new ComboSnapshot(DarkKnightActions.Unleash.CanonicalId, 20_000),
            disabledActions: unavailableProcs);
        AssertNotAnyAction(EvaluateLane(loaded.Frozen, ResolverLane.Gcd, carryComboFrame), drkAoeGcds);

        // 4d. 2 目标满暗血离圈 3.8y：正常允许交出寂灭。
        var twoTargetFrame = BuildFrame(
            JobId.DarkKnight, loaded.Frozen.ActionCatalog, fullBloodGauge,
            playerZ: OutOfMeleePlayerZ, enemyCount: 2,
            disabledActions: unavailableProcs);
        var twoTargetGcd = EvaluateLane(loaded.Frozen, ResolverLane.Gcd, twoTargetFrame);
        Assert.Equal(ResolverOutcome.Execute, twoTargetGcd.Outcome);
        Assert.Equal(DarkKnightActions.Quietus.Key, twoTargetGcd.Intent.ActionKey);
    }

    [Fact]
    public void GunbreakerOutOfMeleeSingleTargetDoesNotUseAoeAndAllowsTwoTargetFatedCircle()
    {
        using var loaded = LoadAcr("GunbreakerAI", "GunbreakerAI.dll");
        ActionCatalogKey[] unavailableProcs =
        [
            GunbreakerActions.DoubleDown.Key, GunbreakerActions.SonicBreak.Key,
            GunbreakerActions.ReignOfBeasts.Key, GunbreakerActions.NobleBlood.Key,
            GunbreakerActions.LionHeart.Key, GunbreakerActions.GnashingFang.Key,
            GunbreakerActions.SavageClaw.Key, GunbreakerActions.WickedTalon.Key,
        ];
        ActionCatalogKey[] gnbAoeGcds =
        [
            GunbreakerActions.FatedCircle.Key, GunbreakerActions.DemonSlice.Key,
            GunbreakerActions.DemonSlaughter.Key,
        ];

        // 5a. 满晶壤 + 无情期间单 Boss 离圈 3.8y：禁止回退命运之环。
        var fullAmmoGauge = new JobGaugePayload(JobGaugeKind.Gunbreaker, 1, null)
        {
            Gunbreaker = new GunbreakerGauge(Ammo: 3, AmmoComboStep: 0),
        };
        var fullAmmoFrame = BuildFrame(
            JobId.Gunbreaker, loaded.Frozen.ActionCatalog, fullAmmoGauge,
            playerZ: OutOfMeleePlayerZ, enemyCount: 1,
            statuses: [new(PlayerId, GunbreakerJobFacts.NoMercyStatus, PlayerId, 15_000, 1)],
            disabledActions: unavailableProcs);
        AssertNotAnyAction(EvaluateLane(loaded.Frozen, ResolverLane.Gcd, fullAmmoFrame), gnbAoeGcds);

        // 5b. 携带恶魔切连击段面对单 Boss 离圈 3.8y：禁止续打恶魔杀。
        var zeroAmmoGauge = new JobGaugePayload(JobGaugeKind.Gunbreaker, 1, null)
        {
            Gunbreaker = new GunbreakerGauge(Ammo: 0, AmmoComboStep: 0),
        };
        var carryComboFrame = BuildFrame(
            JobId.Gunbreaker, loaded.Frozen.ActionCatalog, zeroAmmoGauge,
            playerZ: OutOfMeleePlayerZ, enemyCount: 1,
            combo: new ComboSnapshot(GunbreakerActions.DemonSlice.CanonicalId, 20_000),
            disabledActions: unavailableProcs);
        AssertNotAnyAction(EvaluateLane(loaded.Frozen, ResolverLane.Gcd, carryComboFrame), gnbAoeGcds);

        // 5c. 2 目标满晶壤离圈 3.8y：正常允许交出命运之环。
        var twoTargetFrame = BuildFrame(
            JobId.Gunbreaker, loaded.Frozen.ActionCatalog, fullAmmoGauge,
            playerZ: OutOfMeleePlayerZ, enemyCount: 2,
            statuses: [new(PlayerId, GunbreakerJobFacts.NoMercyStatus, PlayerId, 15_000, 1)],
            disabledActions: unavailableProcs);
        var twoTargetGcd = EvaluateLane(loaded.Frozen, ResolverLane.Gcd, twoTargetFrame);
        Assert.Equal(ResolverOutcome.Execute, twoTargetGcd.Outcome);
        Assert.Equal(GunbreakerActions.FatedCircle.Key, twoTargetGcd.Intent.ActionKey);
    }

    [Fact]
    public void ReaperOutOfMeleeSingleTargetDoesNotUseGuillotineOrApproachingWhorl()
    {
        using var loaded = LoadAcr("ReaperAI", "ReaperAI.dll");
        var gauge = new JobGaugePayload(JobGaugeKind.Reaper, 1, null)
        {
            Reaper = new ReaperGauge(Soul: 0, Shroud: 0, VoidShroud: 0, LemureShroud: 0, EnshroudedRemainingMs: 0),
        };
        ActionCatalogKey[] unavailableProcs =
        [
            ReaperActions.SoulSlice.Key, ReaperActions.SoulScythe.Key,
            ReaperActions.PlentifulHarvest.Key, ReaperActions.HarvestMoon.Key,
            ReaperActions.Soulsow.Key, ReaperActions.Communio.Key,
            ReaperActions.Perfectio.Key,
        ];
        ActionCatalogKey[] rprAoeGcds =
        [
            ReaperActions.Guillotine.Key, ReaperActions.ExecutionersGuillotine.Key,
            ReaperActions.WhorlOfDeath.Key, ReaperActions.SpinningScythe.Key,
            ReaperActions.NightmareScythe.Key, ReaperActions.GrimReaping.Key,
        ];

        // 6a. 处刑者状态下单 Boss 离圈 4.5y（处于 8y 扇形内）：禁止打处刑者断首/断首。
        var execFrame = BuildFrame(
            JobId.Reaper, loaded.Frozen.ActionCatalog, gauge,
            playerZ: -6.0f, enemyCount: 1,
            statuses:
            [
                new(BossId, ReaperJobFacts.DeathsDesignStatus, PlayerId, 25_000, 1),
                new(PlayerId, ReaperJobFacts.ExecutionerStatus, PlayerId, 20_000, 1),
            ],
            disabledActions: unavailableProcs);
        AssertNotAnyAction(EvaluateLane(loaded.Frozen, ResolverLane.Gcd, execFrame), rprAoeGcds);

        // 6b. 已有死亡烙印时单 Boss 离圈 3.8y：禁止打旋转镰/噩梦镰/死亡之涡。
        var normalFrame = BuildFrame(
            JobId.Reaper, loaded.Frozen.ActionCatalog, gauge,
            playerZ: OutOfMeleePlayerZ, enemyCount: 1,
            statuses: [new(BossId, ReaperJobFacts.DeathsDesignStatus, PlayerId, 25_000, 1)],
            disabledActions: unavailableProcs);
        AssertNotAnyAction(EvaluateLane(loaded.Frozen, ResolverLane.Gcd, normalFrame), rprAoeGcds);

        // 6c. 缺少死亡烙印但正在快速贴近（6.0y -> 5.2y -> 4.4y）：暂缓死亡之涡，待进圈直接打死亡之影。
        using var approachingWhorlLoaded = LoadAcr("ReaperAI", "ReaperAI.dll");
        var approachingWhorlFrame = FeedApproachFrames(
            approachingWhorlLoaded.Frozen, JobId.Reaper, gauge,
            enemyCount: 1, statuses: [], disabledActions: unavailableProcs,
            z1: -7.5f, z2: -6.7f, z3: -5.9f);
        AssertNotAnyAction(EvaluateLane(approachingWhorlLoaded.Frozen, ResolverLane.Gcd, approachingWhorlFrame), rprAoeGcds);

        // 6d. 2 目标处刑者离圈 4.5y：静止时放行处刑者断首，贴近中暂缓。
        StatusSnapshot[] twoTargetExecStatuses =
        [
            new(BossId, ReaperJobFacts.DeathsDesignStatus, PlayerId, 25_000, 1),
            new(AddId, ReaperJobFacts.DeathsDesignStatus, PlayerId, 25_000, 1),
            new(PlayerId, ReaperJobFacts.ExecutionerStatus, PlayerId, 20_000, 1),
        ];
        var twoTargetStationary = BuildFrame(
            JobId.Reaper, loaded.Frozen.ActionCatalog, gauge,
            playerZ: -6.0f, enemyCount: 2,
            statuses: twoTargetExecStatuses,
            disabledActions: unavailableProcs);
        var stationaryGcd = EvaluateLane(loaded.Frozen, ResolverLane.Gcd, twoTargetStationary);
        Assert.Equal(ResolverOutcome.Execute, stationaryGcd.Outcome);
        Assert.Equal(ReaperActions.ExecutionersGuillotine.Key, stationaryGcd.Intent.ActionKey);

        using var approachingExecLoaded = LoadAcr("ReaperAI", "ReaperAI.dll");
        var approachingExecFrame = FeedApproachFrames(
            approachingExecLoaded.Frozen, JobId.Reaper, gauge,
            enemyCount: 2, statuses: twoTargetExecStatuses, disabledActions: unavailableProcs,
            z1: -7.5f, z2: -6.7f, z3: -5.9f);
        AssertNotAnyAction(EvaluateLane(approachingExecLoaded.Frozen, ResolverLane.Gcd, approachingExecFrame), rprAoeGcds);
    }

    [Fact]
    public void PaladinOutOfMeleeSingleTargetDoesNotUseCarriedOverProminenceOrSingleTargetHolyCircle()
    {
        using var loaded = LoadAcr("PaladinAI", "PaladinAI.dll");
        var gauge = new JobGaugePayload(JobGaugeKind.Paladin, 1, null)
        {
            Paladin = new PaladinGauge(Oath: 50),
        };
        ActionCatalogKey[] unavailableProcs =
        [
            PaladinActions.Confiteor.Key, PaladinActions.BladeOfFaith.Key,
            PaladinActions.BladeOfTruth.Key, PaladinActions.BladeOfValor.Key,
            PaladinActions.GoringBlade.Key, PaladinActions.Atonement.Key,
            PaladinActions.Supplication.Key, PaladinActions.Sepulchre.Key,
        ];
        ActionCatalogKey[] pldAoeGcds =
        [
            PaladinActions.Prominence.Key, PaladinActions.TotalEclipse.Key, PaladinActions.HolyCircle.Key,
        ];

        // 7a. 携带全蚀斩连击面对单 Boss 离圈 3.8y（有目标）：禁止续打日珥斩。
        var carryWithTarget = BuildFrame(
            JobId.Paladin, loaded.Frozen.ActionCatalog, gauge,
            playerZ: OutOfMeleePlayerZ, enemyCount: 1,
            combo: new ComboSnapshot(PaladinActions.TotalEclipse.CanonicalId, 20_000),
            disabledActions: unavailableProcs);
        AssertNotAnyAction(EvaluateLane(loaded.Frozen, ResolverLane.Gcd, carryWithTarget), pldAoeGcds);

        // 7b. 携带全蚀斩连击面对单 Boss 离圈 3.8y（目标清空）：禁止续打日珥斩。
        var carryNoTarget = BuildFrame(
            JobId.Paladin, loaded.Frozen.ActionCatalog, gauge,
            playerZ: OutOfMeleePlayerZ, enemyCount: 1,
            hasCurrentTarget: false,
            combo: new ComboSnapshot(PaladinActions.TotalEclipse.CanonicalId, 20_000),
            disabledActions: unavailableProcs);
        AssertNotAnyAction(EvaluateLane(loaded.Frozen, ResolverLane.Gcd, carryNoTarget), pldAoeGcds);

        // 7c. 神圣魔法效果提高激活、目标清空且仅 1 个敌人在 5y 圈内：禁止误打圣环。
        var divineMightNoTarget = BuildFrame(
            JobId.Paladin, loaded.Frozen.ActionCatalog, gauge,
            playerZ: OutOfMeleePlayerZ, enemyCount: 1,
            hasCurrentTarget: false,
            statuses: [new(PlayerId, PaladinJobFacts.DivineMightStatus, PlayerId, 20_000, 1)],
            disabledActions: unavailableProcs);
        AssertNotAnyAction(EvaluateLane(loaded.Frozen, ResolverLane.Gcd, divineMightNoTarget), pldAoeGcds);

        // 7d. 安魂祈祷激活、目标清空且仅 1 个敌人在 5y 圈内：禁止误打圣环。
        var reqNoTarget = BuildFrame(
            JobId.Paladin, loaded.Frozen.ActionCatalog, gauge,
            playerZ: OutOfMeleePlayerZ, enemyCount: 1,
            hasCurrentTarget: false,
            statuses: [new(PlayerId, PaladinJobFacts.RequiescatStatus, PlayerId, 20_000, 4)],
            disabledActions: unavailableProcs);
        AssertNotAnyAction(EvaluateLane(loaded.Frozen, ResolverLane.Gcd, reqNoTarget), pldAoeGcds);
    }

    [Fact]
    public void WarriorOutOfMeleeSingleTargetDoesNotUseCarriedOverTempestOrOrogeny()
    {
        using var loaded = LoadAcr("WarriorAI", "WarriorAI.dll");
        var gauge = new JobGaugePayload(JobGaugeKind.Warrior, 1, null)
        {
            Warrior = new WarriorGauge(Beast: 0),
        };
        StatusSnapshot[] tempestBuff = [new(PlayerId, WarriorJobFacts.TempestStatus, PlayerId, 30_000, 1)];

        // 8a. 携带超压斧连击且红斩充足时面对单 Boss 离圈 3.8y：禁止续打秘银暴风。
        var carryComboFrame = BuildFrame(
            JobId.Warrior, loaded.Frozen.ActionCatalog, gauge,
            playerZ: OutOfMeleePlayerZ, enemyCount: 1,
            statuses: tempestBuff,
            combo: new ComboSnapshot(WarriorActions.Overpower.CanonicalId, 20_000));
        AssertNotAnyAction(EvaluateLane(loaded.Frozen, ResolverLane.Gcd, carryComboFrame),
            WarriorActions.Tempest.Key, WarriorActions.Overpower.Key);

        // 8b. 能力技窗口单 Boss 离圈 3.8y：禁止回退群山隆起。
        ActionCatalogKey[] warOgcdDisabled =
        [
            WarriorActions.Burst.Key, WarriorActions.Infuriate.Key,
            WarriorActions.Onslaught.Key, WarriorActions.Wrath.Key,
            WarriorActions.Potion.Key,
        ];
        var singleOgcdFrame = BuildFrame(
            JobId.Warrior, loaded.Frozen.ActionCatalog, gauge,
            playerZ: OutOfMeleePlayerZ, enemyCount: 1,
            statuses: tempestBuff, disabledActions: warOgcdDisabled,
            canSubmitGcd: false, canSubmitOgcd: true);
        AssertNotAnyAction(EvaluateLane(loaded.Frozen, ResolverLane.Ogcd, singleOgcdFrame), WarriorActions.Orogeny.Key);

        // 8c. 2 目标能力技窗口离圈 3.8y：正常允许交出群山隆起。
        var twoTargetOgcdFrame = BuildFrame(
            JobId.Warrior, loaded.Frozen.ActionCatalog, gauge,
            playerZ: OutOfMeleePlayerZ, enemyCount: 2,
            statuses: tempestBuff, disabledActions: warOgcdDisabled,
            canSubmitGcd: false, canSubmitOgcd: true);
        var twoTargetOgcd = EvaluateLane(loaded.Frozen, ResolverLane.Ogcd, twoTargetOgcdFrame);
        Assert.Equal(ResolverOutcome.Execute, twoTargetOgcd.Outcome);
        Assert.Equal(WarriorActions.Orogeny.Key, twoTargetOgcd.Intent.ActionKey);
    }

    [Fact]
    public void NinjaOutOfMeleeSingleTargetDoesNotUseCarriedOverHakkeAndApproachingHoldsTwoTargetAoe()
    {
        using var loaded = LoadAcr("NinjaAI", "NinjaAI.dll");
        var gauge = new JobGaugePayload(JobGaugeKind.Ninja, 1, null)
        {
            Ninja = new NinjaGauge(Ninki: 0, Kazematoi: 0),
        };
        ActionCatalogKey[] mudraAndProcsDisabled =
        [
            NinjaActions.Ten.Key, NinjaActions.Chi.Key, NinjaActions.Jin.Key,
            NinjaActions.Ninjutsu.Key, NinjaActions.PhantomKamaitachi.Key,
            NinjaActions.ForkedRaiju.Key, NinjaActions.FleetingRaiju.Key,
        ];

        // 9a. 携带血雨飞花连击面对单 Boss 离圈 3.8y：禁止续打八卦无刃杀。
        var carryComboFrame = BuildFrame(
            JobId.Ninja, loaded.Frozen.ActionCatalog, gauge,
            playerZ: OutOfMeleePlayerZ, enemyCount: 1,
            combo: new ComboSnapshot(NinjaActions.DeathBlossom.CanonicalId, 20_000),
            disabledActions: mudraAndProcsDisabled);
        AssertNotAnyAction(EvaluateLane(loaded.Frozen, ResolverLane.Gcd, carryComboFrame),
            NinjaActions.HakkeMujinsatsu.Key, NinjaActions.DeathBlossom.Key);

        // 9b. 2 目标离圈 3.8y：静止时放行血雨飞花，贴近中暂缓。
        var twoTargetStationary = BuildFrame(
            JobId.Ninja, loaded.Frozen.ActionCatalog, gauge,
            playerZ: OutOfMeleePlayerZ, enemyCount: 2,
            disabledActions: mudraAndProcsDisabled);
        var stationaryGcd = EvaluateLane(loaded.Frozen, ResolverLane.Gcd, twoTargetStationary);
        Assert.Equal(ResolverOutcome.Execute, stationaryGcd.Outcome);
        Assert.Equal(NinjaActions.DeathBlossom.Key, stationaryGcd.Intent.ActionKey);

        using var approachingLoaded = LoadAcr("NinjaAI", "NinjaAI.dll");
        var approachingFrame = FeedApproachFrames(
            approachingLoaded.Frozen, JobId.Ninja, gauge,
            enemyCount: 2, statuses: [], disabledActions: mudraAndProcsDisabled,
            z1: -6.9f, z2: -6.1f, z3: OutOfMeleePlayerZ);
        AssertNotAnyAction(EvaluateLane(approachingLoaded.Frozen, ResolverLane.Gcd, approachingFrame),
            NinjaActions.DeathBlossom.Key, NinjaActions.HakkeMujinsatsu.Key);
    }

    private static CombatFrame FeedApproachFrames(
        FrozenRotation frozen,
        JobId job,
        JobGaugePayload gauge,
        int enemyCount,
        StatusSnapshot[] statuses,
        ActionCatalogKey[] disabledActions,
        float z1,
        float z2,
        float z3)
    {
        var lifecycle = new LifecycleContext(1, default);
        var f1 = BuildFrame(job, frozen.ActionCatalog, gauge, z1, enemyCount,
            sampledAtMs: 5_000, isMoving: true, statuses: statuses, disabledActions: disabledActions);
        frozen.Update?.Invoke(f1, lifecycle);

        var f2 = BuildFrame(job, frozen.ActionCatalog, gauge, z2, enemyCount,
            sampledAtMs: 5_100, isMoving: true, statuses: statuses, disabledActions: disabledActions);
        frozen.Update?.Invoke(f2, lifecycle);

        var f3 = BuildFrame(job, frozen.ActionCatalog, gauge, z3, enemyCount,
            sampledAtMs: 5_200, isMoving: true, statuses: statuses, disabledActions: disabledActions);
        frozen.Update?.Invoke(f3, lifecycle);
        return f3;
    }

    private static void AssertNotAnyAction(ResolverResult result, params ActionCatalogKey[] forbiddenKeys)
    {
        if (result.Outcome != ResolverOutcome.Execute)
            return;

        foreach (var forbidden in forbiddenKeys)
            Assert.NotEqual(forbidden, result.Intent.ActionKey);
    }

    private static CombatFrame BuildFrame(
        JobId job,
        ActionCatalog catalog,
        JobGaugePayload gauge,
        float playerZ,
        int enemyCount,
        long sampledAtMs = 5_000,
        bool isMoving = false,
        bool hasCurrentTarget = true,
        ComboSnapshot? combo = null,
        StatusSnapshot[]? statuses = null,
        ActionCatalogKey[]? disabledActions = null,
        bool canSubmitGcd = true,
        bool canSubmitOgcd = false)
    {
        var playerPos = new Vector3(0f, 0f, playerZ);
        var harness = new HeadlessCombatHarness { NowMs = sampledAtMs };
        harness.Player = new PlayerSnapshot(
            PlayerId, job, 100, playerPos, 0f, 100_000, 100_000, 10_000, 10_000,
            IsMoving: isMoving, IsCasting: false, CastActionId: null, CastRemainingMs: null,
            IsDead: false, InCombat: true, CurrentTargetObjectId: hasCurrentTarget ? BossId : null)
        {
            HitboxRadiusYalms = 0.5f,
            Combo = combo,
        };
        harness.CurrentTarget = new CurrentTargetSnapshot(hasCurrentTarget ? BossId : null);
        harness.Encounter = new EncounterSnapshot(
            true, sampledAtMs, null, 1200, 1, DutyState.InProgress, 1, false, true, false, 100)
        {
            DutyMode = CombatDutyMode.HighEnd,
            IsHighEndDuty = true,
            InBossBattle = true,
        };
        harness.Entities.Clear();
        harness.Entities.Add(HostileEntity(BossId, Vector3.Zero, isBoss: true));
        if (enemyCount >= 2)
            harness.Entities.Add(HostileEntity(AddId, new Vector3(0.5f, 0f, 0f), isBoss: false));

        harness.Party.Clear();
        harness.Party.Add(new PartyMemberSnapshot(1, PlayerId, job, 100, 100_000, 100_000, 10_000, 10_000, false)
        {
            PositionYalms = playerPos,
            HitboxRadiusYalms = 0.5f,
            IsTargetable = true,
        });
        harness.ConfigureActions(catalog.Entries.Select(static e =>
            new ActionSamplerEntry(e.Key, e.CanonicalId, (byte)e.Kind, (byte)e.TargetCompatibility, e.RequiresReplacementResolution)).ToArray());

        CombatFrame captured = default;
        Assert.True(harness.Publish(frame => captured = frame));

        var disabledSet = disabledActions is { Length: > 0 } ? new HashSet<ActionCatalogKey>(disabledActions) : null;
        var entryMap = catalog.Entries.ToDictionary(static e => e.Key);
        var states = captured.ActionStates.ToArray();
        for (var i = 0; i < states.Length; i++)
        {
            var entry = entryMap[states[i].ActionKey];
            var isDisabled = disabledSet is not null && disabledSet.Contains(entry.Key);
            states[i] = states[i] with
            {
                ResolvedId = entry.CanonicalId,
                IsUnlocked = true,
                IsUsable = !isDisabled,
                IsOffCooldown = !isDisabled,
                CooldownRemainingMs = isDisabled ? 60_000 : 0,
                CurrentCharges = isDisabled ? (byte)0 : (byte)1,
                MaximumCharges = 1,
                NextChargeRemainingMs = isDisabled ? 60_000 : 0,
                CastTimeMs = 0,
                // 保持原生目标可达未知，让 TargetQuery.CanReach 严格按碰撞箱几何距离裁决。
                NativeAcceptedTargetObjectId = null,
            };
        }

        return captured with
        {
            ActionStates = states,
            Statuses = statuses ?? [],
            StatusIndex = default,
            JobGauge = gauge,
            AoeDisabled = false,
            ExecutionWindow = captured.ExecutionWindow with
            {
                CanSubmitGcd = canSubmitGcd,
                CanSubmitOgcd = canSubmitOgcd,
                GcdRemainingMs = canSubmitGcd ? 0 : 1_800,
                GcdDurationMs = 2_500,
                EstimatedLatencyMs = 50,
                SafetyMarginMs = 50,
            },
        };
    }

    private static EntitySnapshot HostileEntity(ulong objectId, Vector3 position, bool isBoss) =>
        new EntitySnapshot(
            objectId, (uint)objectId, CombatEntityCategory.Hostile, position, 1.0f, 0f,
            false, false, null, null,
            IsTargetable: true, IsHostile: true, IsDead: false, InCombat: true,
            10_000_000, 10_000_000, 0, 0, null)
        {
            IsBoss = isBoss,
            IsDummy = false,
        };

    private static ResolverResult EvaluateLane(
        FrozenRotation frozen,
        ResolverLane lane,
        CombatFrame frame,
        IReadOnlyDictionary<string, SettingValue>? settings = null)
    {
        var context = new ResolverContext(1, default, settings);
        for (var i = 0; i < frozen.Resolvers.Count; i++)
        {
            var reg = frozen.Resolvers[i];
            if (reg.Lane != lane)
                continue;

            var result = frozen.ResolverHandlers[reg.Key](frame, context);
            if (result.Outcome != ResolverOutcome.NoDecision)
                return result;
        }

        return ResolverResult.NoDecision;
    }

    private static LoadedAcr LoadAcr(string folder, string assemblyName)
    {
        var packageDir = Path.Combine(RepositoryRoots.OutputRoot(), "Output", RepositoryRoots.Configuration, "ACR", folder);
        var assemblyPath = Path.Combine(packageDir, assemblyName);
        Assert.True(File.Exists(assemblyPath), $"Built package assembly not found: {assemblyPath}");

        var alc = new AcrLoadContext(packageDir);
        try
        {
            var assembly = alc.LoadEntry(assemblyPath);
            var packageType = assembly.GetTypes()
                .Single(t => typeof(IRoutinePackage).IsAssignableFrom(t) && !t.IsAbstract && !t.IsInterface);
            var package = (IRoutinePackage)Activator.CreateInstance(packageType)!;
            var info = Assert.Single(package.GetRotations());
            var rotation = package.CreateRotation(info.RotationId);
            var frozen = rotation.Freeze();
            return new LoadedAcr(package, frozen, alc);
        }
        catch
        {
            alc.Unload();
            throw;
        }
    }

    /// <summary>已装载 ACR 包及可回收上下文句柄。</summary>
    private sealed class LoadedAcr(IRoutinePackage package, FrozenRotation frozen, AssemblyLoadContext alc) : IDisposable
    {
        public FrozenRotation Frozen { get; } = frozen;

        public void Dispose()
        {
            if (package is ICombatRoutinePackageHost hostAware)
                hostAware.Stop();
            alc.Unload();
        }
    }

    /// <summary>可回收测试包加载上下文：优先从宿主共享上下文解析契约，从包目录加载包内依赖。</summary>
    private sealed class AcrLoadContext(string packageDir) : AssemblyLoadContext(isCollectible: true)
    {
        public Assembly LoadEntry(string assemblyPath)
        {
            using var stream = File.OpenRead(assemblyPath);
            return LoadFromStream(stream);
        }

        protected override Assembly? Load(AssemblyName assemblyName)
        {
            var shared = Default.Assemblies.FirstOrDefault(a =>
                string.Equals(a.GetName().Name, assemblyName.Name, StringComparison.OrdinalIgnoreCase));
            if (shared is not null)
                return shared;

            var local = Path.Combine(packageDir, $"{assemblyName.Name}.dll");
            if (File.Exists(local))
            {
                using var stream = File.OpenRead(local);
                return LoadFromStream(stream);
            }

            return null;
        }
    }
}
