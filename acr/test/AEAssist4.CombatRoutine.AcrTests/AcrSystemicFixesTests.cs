using System.Numerics;
using System.Reflection;
using System.Runtime.Loader;
using AEAssist4.ACR.Common;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Jobs.Beastmaster;
using AEAssist4.Jobs.Dancer;
using AEAssist4.Jobs.DarkKnight;
using AEAssist4.Jobs.Gunbreaker;
using AEAssist4.Jobs.Machinist;
using AEAssist4.Jobs.Monk;
using AEAssist4.Jobs.Pictomancer;
using AEAssist4.Jobs.Samurai;
using AEAssist4.Jobs.Scholar;
using AEAssist4.Jobs.Viper;
using AEAssist4.Jobs.Warrior;
using AEAssist4.Jobs.WhiteMage;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests;

/// <summary>
/// 跨职业系统性缺陷回归测试：覆盖长臂猿下 5 米自身圆形 AoE 空放、全职业 GCD 拒绝退避、
/// 近战减伤预告遮蔽与实时读条、驯兽师/战士突进距离上限以及帧包装器透传。
/// </summary>
public sealed class AcrSystemicFixesTests
{
    private const ulong PlayerId = 1;
    private const ulong EnemyId = 10;
    private const ulong SecondEnemyId = 11;

    // AoeCircle.Contains 检查圆心距 <= radius + targetHitbox：
    //   在 (0, 0, 6.0) 处 targetHitbox=0.5 → 6.0 > 5.0 + 0.5（在 5y 自身圆外）；
    //   在 (0, 0, 5.5) 处 targetHitbox=0.5 → 5.5 <= 5.0 + 0.5（在 5y 自身圆边界内）。
    private static readonly Vector3 OutsideFiveYalmCircle = new(0f, 0f, 6.0f);
    private static readonly Vector3 InsideFiveYalmCircle = new(0f, 0f, 5.5f);

    [Fact]
    public void GunbreakerBowShockAndDoubleDownRequireTrueFiveYalmCircleUnderExtendedMelee()
    {
        using var loaded = LoadAcr("GunbreakerAI", "GunbreakerAI.dll");
        var catalog = loaded.Frozen.ActionCatalog;
        var gauge = new JobGaugePayload(JobGaugeKind.Gunbreaker, 1, null)
        {
            Gunbreaker = new GunbreakerGauge(Ammo: 3, AmmoComboStep: 0),
        };
        StatusSnapshot[] noMercyBuff =
        [
            new(PlayerId, GunbreakerJobFacts.NoMercyStatus, PlayerId, 18_000, 1),
        ];

        // 1. 弓形冲波（oGCD）：仅开放弓形冲波，目标在 5y 圆外但原生单体近战可达（长臂猿）。
        var bowShockFrame = BuildFrame(
            JobId.Gunbreaker,
            100,
            catalog,
            gauge,
            OutsideFiveYalmCircle,
            statuses: noMercyBuff,
            enabledOnly: [GunbreakerActions.BowShock.Key],
            canSubmitGcd: false,
            canSubmitOgcd: true);
        var longArmBowShock = new CustomCombatFrame(
            bowShockFrame,
            reachability: (key, tid) => tid == EnemyId && key == GunbreakerActions.KeenEdge.Key ? true : null);
        Assert.Equal(ResolverOutcome.NoDecision, EvaluateLane(loaded.Frozen, ResolverLane.Ogcd, longArmBowShock).Outcome);

        var longArmBowShockNoAoe = new CustomCombatFrame(
            bowShockFrame with { AoeDisabled = true },
            reachability: (key, tid) => tid == EnemyId && key == GunbreakerActions.KeenEdge.Key ? true : null);
        Assert.Equal(ResolverOutcome.NoDecision, EvaluateLane(loaded.Frozen, ResolverLane.Ogcd, longArmBowShockNoAoe).Outcome);

        var edgeBowShockFrame = BuildFrame(
            JobId.Gunbreaker,
            100,
            catalog,
            gauge,
            InsideFiveYalmCircle,
            statuses: noMercyBuff,
            enabledOnly: [GunbreakerActions.BowShock.Key],
            canSubmitGcd: false,
            canSubmitOgcd: true);
        var edgeBowShockResult = EvaluateLane(loaded.Frozen, ResolverLane.Ogcd, edgeBowShockFrame);
        Assert.Equal(ResolverOutcome.Execute, edgeBowShockResult.Outcome);
        Assert.Equal(GunbreakerActions.BowShock.Key, edgeBowShockResult.Intent.ActionKey);

        // 2. 倍攻（GCD）：仅开放倍攻，目标在 5y 圆外但原生单体近战可达（长臂猿），不应空放。
        var doubleDownFrame = BuildFrame(
            JobId.Gunbreaker,
            100,
            catalog,
            gauge,
            OutsideFiveYalmCircle,
            statuses: noMercyBuff,
            enabledOnly: [GunbreakerActions.DoubleDown.Key],
            canSubmitGcd: true,
            canSubmitOgcd: false);
        var longArmDoubleDown = new CustomCombatFrame(
            doubleDownFrame,
            reachability: (key, tid) => tid == EnemyId && key == GunbreakerActions.KeenEdge.Key ? true : null);
        Assert.Equal(ResolverOutcome.NoDecision, EvaluateLane(loaded.Frozen, ResolverLane.Gcd, longArmDoubleDown).Outcome);

        var edgeDoubleDownFrame = BuildFrame(
            JobId.Gunbreaker,
            100,
            catalog,
            gauge,
            InsideFiveYalmCircle,
            statuses: noMercyBuff,
            enabledOnly: [GunbreakerActions.DoubleDown.Key],
            canSubmitGcd: true,
            canSubmitOgcd: false);
        var edgeDoubleDownResult = EvaluateLane(loaded.Frozen, ResolverLane.Gcd, edgeDoubleDownFrame);
        Assert.Equal(ResolverOutcome.Execute, edgeDoubleDownResult.Outcome);
        Assert.Equal(GunbreakerActions.DoubleDown.Key, edgeDoubleDownResult.Intent.ActionKey);
    }

    [Fact]
    public void DarkKnightSaltedEarthRequiresTrueFiveYalmCircleUnderExtendedMelee()
    {
        using var loaded = LoadAcr("DarkKnightAI", "DarkKnightAI.dll");
        var catalog = loaded.Frozen.ActionCatalog;
        var gauge = new JobGaugePayload(JobGaugeKind.DarkKnight, 1, null)
        {
            DarkKnight = new DarkKnightGauge(
                Blood: 0,
                HasDarkArts: false,
                DarksideRemainingMs: 30_000,
                ShadowRemainingMs: 0,
                DeliriumStep: DarkKnightDeliriumStep.ScarletDelirium),
        };

        var outFrame = BuildFrame(
            JobId.DarkKnight,
            100,
            catalog,
            gauge,
            OutsideFiveYalmCircle,
            enabledOnly: [DarkKnightActions.SaltedEarth.Key],
            canSubmitGcd: false,
            canSubmitOgcd: true);
        var longArm = new CustomCombatFrame(
            outFrame,
            reachability: (key, tid) => tid == EnemyId && key == DarkKnightActions.HardSlash.Key ? true : null);
        Assert.Equal(ResolverOutcome.NoDecision, EvaluateLane(loaded.Frozen, ResolverLane.Ogcd, longArm).Outcome);

        var longArmNoAoe = new CustomCombatFrame(
            outFrame with { AoeDisabled = true },
            reachability: (key, tid) => tid == EnemyId && key == DarkKnightActions.HardSlash.Key ? true : null);
        Assert.Equal(ResolverOutcome.NoDecision, EvaluateLane(loaded.Frozen, ResolverLane.Ogcd, longArmNoAoe).Outcome);

        var edgeFrame = BuildFrame(
            JobId.DarkKnight,
            100,
            catalog,
            gauge,
            InsideFiveYalmCircle,
            enabledOnly: [DarkKnightActions.SaltedEarth.Key],
            canSubmitGcd: false,
            canSubmitOgcd: true);
        var edgeResult = EvaluateLane(loaded.Frozen, ResolverLane.Ogcd, edgeFrame);
        Assert.Equal(ResolverOutcome.Execute, edgeResult.Outcome);
        Assert.Equal(DarkKnightActions.SaltedEarth.Key, edgeResult.Intent.ActionKey);
    }

    [Fact]
    public void WarriorPrimalWrathRequiresTrueFiveYalmCircleUnderExtendedMelee()
    {
        using var loaded = LoadAcr("WarriorAI", "WarriorAI.dll");
        var catalog = loaded.Frozen.ActionCatalog;
        var gauge = new JobGaugePayload(JobGaugeKind.Warrior, 1, null)
        {
            Warrior = new WarriorGauge(Beast: 0),
        };
        StatusSnapshot[] wrathBuffs =
        [
            new(PlayerId, WarriorJobFacts.TempestStatus, PlayerId, 30_000, 1),
            new(PlayerId, WarriorJobFacts.WrathReadyStatus, PlayerId, 20_000, 1),
        ];

        var outFrame = BuildFrame(
            JobId.Warrior,
            100,
            catalog,
            gauge,
            OutsideFiveYalmCircle,
            statuses: wrathBuffs,
            enabledOnly: [WarriorActions.Wrath.Key],
            canSubmitGcd: false,
            canSubmitOgcd: true);
        var longArm = new CustomCombatFrame(
            outFrame,
            reachability: (key, tid) => tid == EnemyId && key == WarriorActions.HeavySwing.Key ? true : null);
        Assert.Equal(ResolverOutcome.NoDecision, EvaluateLane(loaded.Frozen, ResolverLane.Ogcd, longArm).Outcome);

        var longArmNoAoe = new CustomCombatFrame(
            outFrame with { AoeDisabled = true },
            reachability: (key, tid) => tid == EnemyId && key == WarriorActions.HeavySwing.Key ? true : null);
        Assert.Equal(ResolverOutcome.NoDecision, EvaluateLane(loaded.Frozen, ResolverLane.Ogcd, longArmNoAoe).Outcome);

        var edgeFrame = BuildFrame(
            JobId.Warrior,
            100,
            catalog,
            gauge,
            InsideFiveYalmCircle,
            statuses: wrathBuffs,
            enabledOnly: [WarriorActions.Wrath.Key],
            canSubmitGcd: false,
            canSubmitOgcd: true);
        var edgeResult = EvaluateLane(loaded.Frozen, ResolverLane.Ogcd, edgeFrame);
        Assert.Equal(ResolverOutcome.Execute, edgeResult.Outcome);
        Assert.Equal(WarriorActions.Wrath.Key, edgeResult.Intent.ActionKey);
    }

    [Fact]
    public void MonkSelfCenteredMasterfulBlitzRequiresTrueFiveYalmCircleUnderExtendedMelee()
    {
        using var loaded = LoadAcr("MonkAI", "MonkAI.dll");
        var catalog = loaded.Frozen.ActionCatalog;
        var gauge = new JobGaugePayload(JobGaugeKind.Monk, 1, null)
        {
            Monk = new MonkGauge(
                Chakra: 0,
                BeastChakra1: MonkBeastChakra.OpoOpo,
                BeastChakra2: MonkBeastChakra.OpoOpo,
                BeastChakra3: MonkBeastChakra.OpoOpo,
                Nadi: MonkNadi.None,
                OpoOpoFury: 0,
                RaptorFury: 0,
                CoeurlFury: 0,
                BlitzRemainingMs: 18_000),
        };

        var outFrame = BuildFrame(
            JobId.Monk,
            100,
            catalog,
            gauge,
            OutsideFiveYalmCircle,
            enabledOnly: [MonkActions.MasterfulBlitz.Key, MonkActions.ElixirBurst.Key],
            resolvedOverrides: new Dictionary<ActionCatalogKey, uint>
            {
                [MonkActions.MasterfulBlitz.Key] = MonkJobFacts.ElixirBurstId,
            },
            canSubmitGcd: true,
            canSubmitOgcd: false);
        var longArm = new CustomCombatFrame(
            outFrame,
            reachability: (key, tid) => tid == EnemyId && key == MonkActions.Bootshine.Key ? true : null);
        var outResult = EvaluateLane(loaded.Frozen, ResolverLane.Gcd, longArm);
        Assert.NotEqual(MonkActions.MasterfulBlitz.Key, outResult.Intent.ActionKey);
        Assert.NotEqual(MonkActions.ElixirBurst.Key, outResult.Intent.ActionKey);

        var edgeFrame = BuildFrame(
            JobId.Monk,
            100,
            catalog,
            gauge,
            InsideFiveYalmCircle,
            enabledOnly: [MonkActions.MasterfulBlitz.Key, MonkActions.ElixirBurst.Key],
            resolvedOverrides: new Dictionary<ActionCatalogKey, uint>
            {
                [MonkActions.MasterfulBlitz.Key] = MonkJobFacts.ElixirBurstId,
            },
            canSubmitGcd: true,
            canSubmitOgcd: false);
        var edgeResult = EvaluateLane(loaded.Frozen, ResolverLane.Gcd, edgeFrame);
        Assert.Equal(ResolverOutcome.Execute, edgeResult.Outcome);
        Assert.True(
            edgeResult.Intent.ActionKey == MonkActions.MasterfulBlitz.Key
            || edgeResult.Intent.ActionKey == MonkActions.ElixirBurst.Key);
    }

    [Fact]
    public void ActionReadyQueryAndNonBlmAcrsSkipDeferredHostileGcdAndFallThrough()
    {
        // 1. 直接验证 ActionReadyQuery 退避语义（仅敌对 GCD 且同目标退避；非前瞻生效，前瞻忽略）。
        var samuraiEntry = SamuraiActions.Hakaze;
        var selfEntry = SamuraiActions.Fuko;
        var ogcdEntry = SamuraiActions.Shinten;
        var rawFrame = BuildFrame(
            JobId.Samurai,
            100,
            SamuraiActions.Catalog,
            new JobGaugePayload(JobGaugeKind.Samurai, 1, null)
            {
                Samurai = new SamuraiGauge(0, 0, SamuraiSen.None, SamuraiKaeshi.None),
            },
            new Vector3(0f, 0f, 3f),
            enabledOnly: [samuraiEntry.Key, selfEntry.Key, ogcdEntry.Key]);
        var deferredFrame = new CustomCombatFrame(
            rawFrame,
            gcdDeferred: (key, tid) => key == samuraiEntry.Key && tid == EnemyId);

        Assert.True(ActionReadyQuery.IsGcdRetryDeferred(deferredFrame, samuraiEntry));
        Assert.False(ActionReadyQuery.IsGcdRetryDeferred(deferredFrame, samuraiEntry, SecondEnemyId));
        Assert.False(ActionReadyQuery.IsGcdRetryDeferred(deferredFrame, selfEntry));
        Assert.False(ActionReadyQuery.IsGcdRetryDeferred(deferredFrame, ogcdEntry));
        Assert.False(ActionReadyQuery.IsReady(deferredFrame, samuraiEntry));
        Assert.True(ActionReadyQuery.IsReady(deferredFrame, selfEntry));
        Assert.True(ActionReadyQuery.IsReady(deferredFrame, ogcdEntry));
        Assert.True(ActionReadyQuery.TryReadyResolved(
            deferredFrame,
            FrameQuery.Action(deferredFrame, samuraiEntry.Key),
            samuraiEntry,
            aoeDisabled: false,
            out _,
            ignoreGcdRetryDeferral: true));

        // 2. 验证非黑魔职业（战士）主循环在主选敌对 GCD 被退避时改打其他可用战技，不再死循环。
        using var warLoaded = LoadAcr("WarriorAI", "WarriorAI.dll");
        var warGauge = new JobGaugePayload(JobGaugeKind.Warrior, 1, null)
        {
            Warrior = new WarriorGauge(Beast: 50),
        };
        var warFrame = BuildFrame(
            JobId.Warrior,
            100,
            warLoaded.Frozen.ActionCatalog,
            warGauge,
            new Vector3(0f, 0f, 2.5f),
            statuses: [new(PlayerId, WarriorJobFacts.TempestStatus, PlayerId, 30_000, 1)],
            enabledOnly: [WarriorActions.SingleSpender.Key, WarriorActions.HeavySwing.Key],
            canSubmitGcd: true,
            canSubmitOgcd: false);
        var normalWar = EvaluateLane(warLoaded.Frozen, ResolverLane.Gcd, warFrame);
        Assert.Equal(ResolverOutcome.Execute, normalWar.Outcome);
        Assert.Equal(WarriorActions.SingleSpender.Key, normalWar.Intent.ActionKey);

        var deferredWarFrame = new CustomCombatFrame(
            warFrame,
            gcdDeferred: (key, tid) => key == WarriorActions.SingleSpender.Key && tid == EnemyId);
        var fallbackWar = EvaluateLane(warLoaded.Frozen, ResolverLane.Gcd, deferredWarFrame);
        Assert.Equal(ResolverOutcome.Execute, fallbackWar.Outcome);
        Assert.Equal(WarriorActions.HeavySwing.Key, fallbackWar.Intent.ActionKey);
    }

    [Fact]
    public void MeleeMitigationQuerySkipsTooLateEventsAndRespectsLivePartyDamageCasts()
    {
        var tooLate = new TimelineEncounterEvent(
            "too-late", 1_400, 6001, "EarlyRaidwide", 1_000, 1_000,
            TimelineEncounterEventKind.Raidwide, TimelineDamageType.Magical, TimelineEventSeverity.High);
        var upcoming = new TimelineEncounterEvent(
            "upcoming", 4_500, 6002, "SecondRaidwide", 1_000, 1_000,
            TimelineEncounterEventKind.Raidwide, TimelineDamageType.Magical, TimelineEventSeverity.High);
        var view = new AcrTimelineView();
        view.SetSchedule(new TimelineSchedule(120_000, [], [], [], [], [tooLate, upcoming]));

        var idleFrame = BuildFrame(
            JobId.Samurai,
            100,
            SamuraiActions.Catalog,
            new JobGaugePayload(JobGaugeKind.Samurai, 1, null)
            {
                Samurai = new SamuraiGauge(0, 0, SamuraiSen.None, SamuraiKaeshi.None),
            },
            new Vector3(0f, 0f, 5f));

        // 1. now=2000ms 时 tooLate 仅剩 400ms (< minLeadMs=650)，不能遮蔽 3500ms 后的独立团伤 upcoming。
        Assert.True(MeleeMitigationQuery.TryGetGuaranteedIncomingHitMs(
            idleFrame, view, nowMs: 2_000, minLeadMs: 650, maxLeadMs: 4_000, out var impactMs));
        Assert.Equal(3_500L, impactMs);

        // 2. Boss 实时读条（目标为自身而非玩家）匹配时间轴团伤 6001，以实时剩余 2200ms 为准。
        var castingBoss = HostileEntity(EnemyId, new Vector3(0f, 0f, 5f), isBoss: true) with
        {
            IsCasting = true,
            CastActionId = 6001u,
            CastTargetObjectId = EnemyId,
            CastRemainingMs = 2_200,
        };
        var liveFrame = idleFrame with { Entities = new[] { castingBoss } };
        Assert.True(MeleeMitigationQuery.TryGetGuaranteedIncomingHitMs(
            liveFrame, view, nowMs: 2_000, minLeadMs: 650, maxLeadMs: 4_000, out var liveImpactMs));
        Assert.Equal(2_200L, liveImpactMs);

        // 3. 实时读条已临近落地（400ms < 650ms）时，仍保留后续独立团伤预告 3500ms。
        var lateLiveFrame = idleFrame with { Entities = new[] { castingBoss with { CastRemainingMs = 400 } } };
        Assert.True(MeleeMitigationQuery.TryGetGuaranteedIncomingHitMs(
            lateLiveFrame, view, nowMs: 2_000, minLeadMs: 650, maxLeadMs: 4_000, out var nextImpactMs));
        Assert.Equal(3_500L, nextImpactMs);
    }

    [Fact]
    public void BeastmasterShieldBashAndWarriorPrimalRendRespectDamageDashMaxRange()
    {
        // 1. 驯兽师 ShieldBash（20y 突进）遵守 DamageDashMaxRangeYalms。
        using var bstLoaded = LoadAcr("BeastmasterAI", "BeastmasterAI.dll");
        var bstGauge = new JobGaugePayload(JobGaugeKind.Beastmaster, 1, null)
        {
            Beastmaster = new BeastmasterGauge(
                TpGauge: 0,
                PetTpGauge: 0,
                PetTpAtLastUse: 0,
                ActiveBattlehorn: 1,
                InstinctualComboState: 0,
                CurrentAffinity: BeastmasterAffinity.None,
                ChainCount: 0,
                KinshipState: 0,
                InstinctState: 0),
        };
        // 敌人位于 10y（hitbox 0.5 + 玩家 0.5 → 净距 9.0y）。
        var bstBase = BuildFrame(
            JobId.Beastmaster,
            50,
            bstLoaded.Frozen.ActionCatalog,
            bstGauge,
            new Vector3(0f, 0f, 10f),
            enabledOnly: [BeastmasterActions.ShieldBash.Key],
            canSubmitGcd: false,
            canSubmitOgcd: true);

        var bstBlocked = EvaluateLane(bstLoaded.Frozen, ResolverLane.Ogcd, bstBase with { DamageDashMaxRangeYalms = 5f });
        Assert.Equal(ResolverOutcome.NoDecision, bstBlocked.Outcome);

        var bstAllowed = EvaluateLane(bstLoaded.Frozen, ResolverLane.Ogcd, bstBase with { DamageDashMaxRangeYalms = 12f });
        Assert.Equal(ResolverOutcome.Execute, bstAllowed.Outcome);
        Assert.Equal(BeastmasterActions.ShieldBash.Key, bstAllowed.Intent.ActionKey);

        // 2. 战士 PrimalRend 遵守 DamageDashMaxRangeYalms（目标净距 4.0y，上限 2.0y 时暂缓突进）。
        using var warLoaded = LoadAcr("WarriorAI", "WarriorAI.dll");
        var warGauge = new JobGaugePayload(JobGaugeKind.Warrior, 1, null)
        {
            Warrior = new WarriorGauge(Beast: 0),
        };
        var warBase = BuildFrame(
            JobId.Warrior,
            100,
            warLoaded.Frozen.ActionCatalog,
            warGauge,
            new Vector3(0f, 0f, 5.0f),
            statuses:
            [
                new(PlayerId, WarriorJobFacts.TempestStatus, PlayerId, 30_000, 1),
                new(PlayerId, WarriorJobFacts.RendReadyStatus, PlayerId, 20_000, 1),
            ],
            enabledOnly: [WarriorActions.Rend.Key],
            canSubmitGcd: true,
            canSubmitOgcd: false);

        var warBlocked = EvaluateLane(warLoaded.Frozen, ResolverLane.Gcd, warBase with { DamageDashMaxRangeYalms = 2f });
        Assert.Equal(ResolverOutcome.NoDecision, warBlocked.Outcome);

        var warAllowed = EvaluateLane(warLoaded.Frozen, ResolverLane.Gcd, warBase with { DamageDashMaxRangeYalms = 5f });
        Assert.Equal(ResolverOutcome.Execute, warAllowed.Outcome);
        Assert.Equal(WarriorActions.Rend.Key, warAllowed.Intent.ActionKey);
    }

    [Fact]
    public void FrameWrappersForwardIsGcdRetryDeferred()
    {
        // 1. GcdForecastFrame 透传 IsGcdRetryDeferred。
        var mchCatalog = MachinistActions.Catalog;
        var mchGauge = new JobGaugePayload(JobGaugeKind.Machinist, 1, null)
        {
            Machinist = new MachinistGauge(0, 0, false, false, 0, 0, 0),
        };
        var rollingFrame = BuildFrame(
            JobId.Machinist,
            100,
            mchCatalog,
            mchGauge,
            new Vector3(0f, 0f, 10f),
            canSubmitGcd: false,
            canSubmitOgcd: true);
        var deferredSource = new CustomCombatFrame(
            rollingFrame,
            gcdDeferred: (key, tid) => key == MachinistActions.Drill.Key && tid == EnemyId);

        var forecast = new GcdForecastFrame();
        var prepared = forecast.Prepare(deferredSource, mchCatalog);
        Assert.True(prepared.IsGcdRetryDeferred(MachinistActions.Drill.Key, EnemyId));
        Assert.False(prepared.IsGcdRetryDeferred(MachinistActions.Split.Key, EnemyId));
        forecast.Clear();

        // 2. 机工士开启防溅射（经 MachinistNoSplashFrame 包装）时仍透传 IsGcdRetryDeferred 并回退到可用战技。
        using var mchLoaded = LoadAcr("MachinistAI", "MachinistAI.dll");
        var mchLive = BuildFrame(
            JobId.Machinist,
            100,
            mchLoaded.Frozen.ActionCatalog,
            mchGauge,
            new Vector3(0f, 0f, 10f),
            enabledOnly: [MachinistActions.Drill.Key, MachinistActions.Split.Key],
            canSubmitGcd: true,
            canSubmitOgcd: false);
        mchLive = mchLive with { Player = mchLive.Player with { Combo = new ComboSnapshot(0, 0) } };
        var noSplashSettings = new Dictionary<string, SettingValue>
        {
            ["no-splash"] = SettingValue.FromBool(true),
        };
        var normalMch = EvaluateLane(mchLoaded.Frozen, ResolverLane.Gcd, mchLive, noSplashSettings);
        Assert.Equal(ResolverOutcome.Execute, normalMch.Outcome);
        Assert.Equal(MachinistActions.Drill.Key, normalMch.Intent.ActionKey);

        var deferredMch = new CustomCombatFrame(
            mchLive,
            gcdDeferred: (key, tid) => key == MachinistActions.Drill.Key && tid == EnemyId);
        var mchResult = EvaluateLane(mchLoaded.Frozen, ResolverLane.Gcd, deferredMch, noSplashSettings);
        Assert.Equal(ResolverOutcome.Execute, mchResult.Outcome);
        Assert.Equal(MachinistActions.Split.Key, mchResult.Intent.ActionKey);
    }

    [Fact]
    public void TankDungeonEnmityChecksDeferralAgainstIntendedLooseTarget()
    {
        var spec = new TankEnmitySpec(
            JobId: JobId.Warrior,
            MinLevel: 1,
            MaxLevel: 100,
            AutoPullSettingKey: "auto-pull",
            Melee: WarriorActions.HeavySwing,
            Ranged: WarriorActions.Tomahawk,
            RangedLevel: 15,
            AreaFirst: WarriorActions.Overpower,
            AreaSecond: WarriorActions.Tempest,
            Provoke: WarriorActions.Provoke,
            MeleeRange: WarriorJobFacts.MeleeRange,
            RangedReach: WarriorJobFacts.RangedReach,
            ProvokeRange: 25f,
            CircleRadius: WarriorJobFacts.CircleRadius,
            Accepts: static (entry, id) => WarriorActions.Accepts(entry, id));
        var looseMob = HostileEntity(SecondEnemyId, new Vector3(0f, 0f, 2.5f), isBoss: false);
        var baseFrame = BuildFrame(
            JobId.Warrior,
            100,
            WarriorActions.Catalog,
            new JobGaugePayload(JobGaugeKind.Warrior, 1, null) { Warrior = new WarriorGauge(0) },
            new Vector3(0f, 0f, 10f),
            enabledOnly: [WarriorActions.Tomahawk.Key, WarriorActions.HeavySwing.Key],
            canSubmitGcd: true,
            canSubmitOgcd: false);
        var dungeonFrame = baseFrame with
        {
            Encounter = baseFrame.Encounter with
            {
                IsDungeon = true,
                IsDutyStarted = true,
                IsHighEndDuty = false,
                InBossBattle = false,
                DutyMode = default,
            },
            Entities = new[] { HostileEntity(EnemyId, new Vector3(0f, 0f, 10f), isBoss: false), looseMob },
            EntityIndex = default,
            EnemyList = new EnemyListSnapshot(
                Availability.Available,
                new[]
                {
                    new EnemyListEntry(EnemyId, 100) { HasTopEnmity = true },
                    new EnemyListEntry(SecondEnemyId, 50) { HasTopEnmity = false },
                }),
        };
        var settings = new Dictionary<string, SettingValue> { ["auto-pull"] = SettingValue.FromBool(true) };
        var ctx = new ResolverContext(1, default, settings);

        // 仅当前目标 EnemyId 退避飞斧时，对松脱小怪 SecondEnemyId 仍应正常交飞斧。
        var deferredCurrentOnly = new CustomCombatFrame(
            dungeonFrame,
            reachability: (_, _) => true,
            gcdDeferred: (key, tid) => key == WarriorActions.Tomahawk.Key && tid == EnemyId);
        var rangedResult = TankDungeonEnmity.Gcd(deferredCurrentOnly, ctx, in spec);
        Assert.Equal(ResolverOutcome.Execute, rangedResult.Outcome);
        Assert.Equal(WarriorActions.Tomahawk.Key, rangedResult.Intent.ActionKey);
        Assert.Equal(SecondEnemyId, rangedResult.Intent.Target.Value);

        // 松脱小怪 SecondEnemyId 本身退避飞斧时，回退到对其可用的近战重劈。
        var deferredLooseMob = new CustomCombatFrame(
            dungeonFrame,
            reachability: (_, _) => true,
            gcdDeferred: (key, tid) => key == WarriorActions.Tomahawk.Key && tid == SecondEnemyId);
        var meleeFallback = TankDungeonEnmity.Gcd(deferredLooseMob, ctx, in spec);
        Assert.Equal(ResolverOutcome.Execute, meleeFallback.Outcome);
        Assert.Equal(WarriorActions.HeavySwing.Key, meleeFallback.Intent.ActionKey);
        Assert.Equal(SecondEnemyId, meleeFallback.Intent.Target.Value);
    }

    [Fact]
    public void MachinistOverheatDefersNonLethalMitigationWhenMandatoryWeaveDueAndAllowsUrgentOrLethal()
    {
        using var loaded = LoadAcr("MachinistAI", "MachinistAI.dll");
        var catalog = loaded.Frozen.ActionCatalog;
        var overheatGauge = new JobGaugePayload(JobGaugeKind.Machinist, 1, null)
        {
            Machinist = new MachinistGauge(Heat: 0, Battery: 0, IsOverheated: true, IsRobotActive: false, OverheatRemainingMs: 6_000, RobotRemainingMs: 0, LastSummonBatteryPower: 0),
        };
        var baseFrame = BuildFrame(
            JobId.Machinist,
            100,
            catalog,
            overheatGauge,
            new Vector3(0f, 0f, 10f),
            enabledOnly: [MachinistActions.Tactician.Key, MachinistActions.Gauss.Key],
            canSubmitGcd: false,
            canSubmitOgcd: true);
        var overheatWindow = baseFrame.ExecutionWindow with
        {
            GcdDurationMs = 1_500,
            GcdRemainingMs = 1_200,
            RemainingWeaveCapacity = 1,
            WeaveLockBudgetMs = 600,
            EstimatedLatencyMs = 50,
            SafetyMarginMs = 50,
        };
        var cappedStates = baseFrame.ActionStates.ToArray();
        for (var i = 0; i < cappedStates.Length; i++)
        {
            if (cappedStates[i].ActionKey == MachinistActions.Gauss.Key)
                cappedStates[i] = cappedStates[i] with { CurrentCharges = 3, MaximumCharges = 3, NextChargeRemainingMs = 0 };
        }

        var cappedFrame = baseFrame with { ActionStates = cappedStates, ExecutionWindow = overheatWindow };
        var ctx = new ResolverContext(1, default);

        // 1. 过热 1.5s 单插窗且双炎弹满层即将溢层，距命中 3.5s 可安全延后一拍：非致死策动应让位。
        var deferrableReq = new MitigationRequest(EnemyId, 1001, cappedFrame.Header.SampledAtMs + 3_500);
        Assert.Null(loaded.Frozen.Mitigation!(cappedFrame, ctx, deferrableReq));

        // 2. 距命中仅 1.8s（无法延后一拍）：即使过热溢层也必须立刻交出策动。
        var urgentReq = new MitigationRequest(EnemyId, 1001, cappedFrame.Header.SampledAtMs + 1_800);
        var urgentAction = loaded.Frozen.Mitigation!(cappedFrame, ctx, urgentReq);
        Assert.NotNull(urgentAction);
        Assert.Equal(MachinistActions.Tactician.Key, urgentAction.Value.ActionKey);

        // 3. 致死伤害：即使可延后也不让位，立即交出策动。
        var lethalReq = deferrableReq with { Severity = TimelineEventSeverity.Lethal };
        var lethalAction = loaded.Frozen.Mitigation!(cappedFrame, ctx, lethalReq);
        Assert.NotNull(lethalAction);
        Assert.Equal(MachinistActions.Tactician.Key, lethalAction.Value.ActionKey);

        // 4. 过热但双炎弹/将死未临近溢层且野火在冷却：不延迟策动。
        var safeStates = baseFrame.ActionStates.ToArray();
        for (var i = 0; i < safeStates.Length; i++)
        {
            if (safeStates[i].ActionKey == MachinistActions.Gauss.Key)
                safeStates[i] = safeStates[i] with { CurrentCharges = 1, MaximumCharges = 3, NextChargeRemainingMs = 25_000 };
        }

        var safeFrame = baseFrame with { ActionStates = safeStates, ExecutionWindow = overheatWindow };
        var safeAction = loaded.Frozen.Mitigation!(safeFrame, ctx, deferrableReq);
        Assert.NotNull(safeAction);
        Assert.Equal(MachinistActions.Tactician.Key, safeAction.Value.ActionKey);
    }

    [Fact]
    public void DancerMitigationGuardsShieldSambaAndCuringWaltzWhileDancingUnlessLethal()
    {
        using var loaded = LoadAcr("DancerAI", "DancerAI.dll");
        var catalog = loaded.Frozen.ActionCatalog;
        var dancingGauge = new JobGaugePayload(JobGaugeKind.Dancer, 1, null)
        {
            Dancer = new DancerGauge(Esprit: 0, Feathers: 0, CompletedSteps: 1, IsDancing: true, NextStepActionId: 15999),
        };
        var baseFrame = BuildFrame(
            JobId.Dancer,
            100,
            catalog,
            dancingGauge,
            new Vector3(0f, 0f, 10f),
            enabledOnly: [DancerActions.ShieldSamba.Key, DancerActions.CuringWaltz.Key],
            canSubmitGcd: false,
            canSubmitOgcd: true);
        var injuredDancingFrame = baseFrame with
        {
            Player = baseFrame.Player with { CurrentHp = 50_000, MaxHp = 100_000 },
        };
        var ctx = new ResolverContext(1, default);
        var req = new MitigationRequest(EnemyId, 2001, injuredDancingFrame.Header.SampledAtMs + 1_500);

        // 1. 跳舞中遇非致死伤害：禁止用防守之桑巴/治疗之华尔兹卡 1.0s 舞步。
        Assert.Null(loaded.Frozen.Mitigation!(injuredDancingFrame, ctx, req));

        // 2. 跳舞中遇致死伤害：允许立刻交出防守之桑巴保命。
        var lethalAction = loaded.Frozen.Mitigation!(injuredDancingFrame, ctx, req with { Severity = TimelineEventSeverity.Lethal });
        Assert.NotNull(lethalAction);
        Assert.Equal(DancerActions.ShieldSamba.Key, lethalAction.Value.ActionKey);

        // 3. 非跳舞状态：正常交出防守之桑巴。
        var idleGauge = new JobGaugePayload(JobGaugeKind.Dancer, 1, null)
        {
            Dancer = new DancerGauge(Esprit: 0, Feathers: 0, CompletedSteps: 0, IsDancing: false, NextStepActionId: 0),
        };
        var idleAction = loaded.Frozen.Mitigation!(injuredDancingFrame with { JobGauge = idleGauge }, ctx, req);
        Assert.NotNull(idleAction);
        Assert.Equal(DancerActions.ShieldSamba.Key, idleAction.Value.ActionKey);
    }

    [Fact]
    public void GunbreakerReignComboStepProtectsAgainstOutOfMeleeDoubleDownAndFatedCircle()
    {
        using var loaded = LoadAcr("GunbreakerAI", "GunbreakerAI.dll");
        var catalog = loaded.Frozen.ActionCatalog;
        StatusSnapshot[] noMercyBuff = [new(PlayerId, GunbreakerJobFacts.NoMercyStatus, PlayerId, 18_000, 1)];
        // 两名敌人位于 5.0y 处（hitbox 0.5 + 玩家 0.5 -> 净距 4.0y，处于 3.1-5.0y 自身圆范围但超出 3.0y 单体近战）。
        EntitySnapshot[] twoEnemiesAtFourYalms =
        [
            HostileEntity(EnemyId, new Vector3(0f, 0f, 5.0f), isBoss: true),
            HostileEntity(SecondEnemyId, new Vector3(0.5f, 0f, 5.0f), isBoss: false),
        ];

        foreach (byte step in new byte[] { 3, 4 })
        {
            var reignGauge = new JobGaugePayload(JobGaugeKind.Gunbreaker, 1, null)
            {
                Gunbreaker = new GunbreakerGauge(Ammo: 3, AmmoComboStep: step),
            };
            var frame = BuildFrame(
                JobId.Gunbreaker,
                100,
                catalog,
                reignGauge,
                new Vector3(0f, 0f, 5.0f),
                statuses: noMercyBuff,
                enabledOnly:
                [
                    GunbreakerActions.DoubleDown.Key,
                    GunbreakerActions.FatedCircle.Key,
                    GunbreakerActions.DemonSlice.Key,
                    GunbreakerActions.NobleBlood.Key,
                    GunbreakerActions.LionHeart.Key,
                ],
                canSubmitGcd: true,
                canSubmitOgcd: false) with
            {
                Entities = twoEnemiesAtFourYalms,
                EntityIndex = default,
            };

            var res = EvaluateLane(loaded.Frozen, ResolverLane.Gcd, frame);
            Assert.NotEqual(GunbreakerActions.DoubleDown.Key, res.Intent.ActionKey);
            Assert.NotEqual(GunbreakerActions.FatedCircle.Key, res.Intent.ActionKey);
            Assert.NotEqual(GunbreakerActions.DemonSlice.Key, res.Intent.ActionKey);
        }

        // AmmoComboStep == 0 时同一站位正常放行倍攻。
        var neutralGauge = new JobGaugePayload(JobGaugeKind.Gunbreaker, 1, null)
        {
            Gunbreaker = new GunbreakerGauge(Ammo: 3, AmmoComboStep: 0),
        };
        var normalFrame = BuildFrame(
            JobId.Gunbreaker,
            100,
            catalog,
            neutralGauge,
            new Vector3(0f, 0f, 5.0f),
            statuses: noMercyBuff,
            enabledOnly: [GunbreakerActions.DoubleDown.Key, GunbreakerActions.FatedCircle.Key],
            canSubmitGcd: true,
            canSubmitOgcd: false) with
        {
            Entities = twoEnemiesAtFourYalms,
            EntityIndex = default,
        };
        var normalRes = EvaluateLane(loaded.Frozen, ResolverLane.Gcd, normalFrame);
        Assert.Equal(ResolverOutcome.Execute, normalRes.Outcome);
        Assert.Equal(GunbreakerActions.DoubleDown.Key, normalRes.Intent.ActionKey);
    }

    [Fact]
    public void ViperCountdownPullNeverUsesWrithingSnapWithinMeleeAndMitigationDefersDuringLegacy()
    {
        using var loaded = LoadAcr("ViperAI", "ViperAI.dll");
        var catalog = loaded.Frozen.ActionCatalog;
        var emptyGauge = new JobGaugePayload(JobGaugeKind.Viper, 1, null)
        {
            Viper = new ViperGauge(0, 0, 0, ViperDreadCombo.None, ViperSerpentCombo.None),
        };

        // 1. 倒计时剩余 300ms、近战圈内（净距 2.0y）：禁止用低威力飞蛇之牙开怪。
        var nearCountdownFrame = BuildFrame(
            JobId.Viper,
            100,
            catalog,
            emptyGauge,
            new Vector3(0f, 0f, 3.0f),
            enabledOnly: [ViperActions.WrithingSnap.Key, ViperActions.SteelFangs.Key],
            canSubmitGcd: true,
            canSubmitOgcd: false);
        nearCountdownFrame = nearCountdownFrame with
        {
            Player = nearCountdownFrame.Player with { InCombat = false },
            Encounter = nearCountdownFrame.Encounter with { InCombat = false, CombatElapsedMs = null, CountdownRemainingMs = 300 },
            ExecutionWindow = nearCountdownFrame.ExecutionWindow with { PrePullOpenMs = 300 },
        };
        Assert.Equal(ResolverOutcome.NoDecision, EvaluateLane(loaded.Frozen, ResolverLane.Gcd, nearCountdownFrame).Outcome);

        // 2. 倒计时剩余 300ms、近战圈外（净距 10.0y）：允许飞蛇之牙预拉开怪。
        var farCountdownFrame = nearCountdownFrame with
        {
            Entities = new[] { HostileEntity(EnemyId, new Vector3(0f, 0f, 11.0f), isBoss: true) with { InCombat = false } },
            EntityIndex = default,
        };
        var farPull = EvaluateLane(loaded.Frozen, ResolverLane.Gcd, farCountdownFrame);
        Assert.Equal(ResolverOutcome.Execute, farPull.Outcome);
        Assert.Equal(ViperActions.WrithingSnap.Key, farPull.Intent.ActionKey);
        Assert.True(farPull.Intent.PrePull);

        // 3. 祖灵传承待插窗内通过 MitigationTiming.CanDeferOneGcd 延后非致死牵制，临近命中时立即交出。
        var legacyGauge = new JobGaugePayload(JobGaugeKind.Viper, 1, null)
        {
            Viper = new ViperGauge(0, 0, 3, ViperDreadCombo.None, ViperSerpentCombo.FirstLegacy),
        };
        var legacyFrame = BuildFrame(
            JobId.Viper,
            100,
            catalog,
            legacyGauge,
            new Vector3(0f, 0f, 3.0f),
            enabledOnly: [ViperActions.Feint.Key],
            canSubmitGcd: false,
            canSubmitOgcd: true);
        legacyFrame = legacyFrame with
        {
            ExecutionWindow = legacyFrame.ExecutionWindow with
            {
                GcdDurationMs = 1_500,
                GcdRemainingMs = 1_200,
                RemainingWeaveCapacity = 1,
                WeaveLockBudgetMs = 600,
            },
        };
        var ctx = new ResolverContext(1, default);
        Assert.Null(loaded.Frozen.Mitigation!(legacyFrame, ctx, new MitigationRequest(EnemyId, 3001, legacyFrame.Header.SampledAtMs + 3_500)));
        var urgentFeint = loaded.Frozen.Mitigation!(legacyFrame, ctx, new MitigationRequest(EnemyId, 3001, legacyFrame.Header.SampledAtMs + 1_500));
        Assert.NotNull(urgentFeint);
        Assert.Equal(ViperActions.Feint.Key, urgentFeint.Value.ActionKey);
    }

    [Fact]
    public void WarriorLowLevelBerserkHoldsTomahawkOnBriefDisengageButAllowsLongDisengage()
    {
        using var loaded = LoadAcr("WarriorAI", "WarriorAI.dll");
        var catalog = loaded.Frozen.ActionCatalog;
        var gauge = new JobGaugePayload(JobGaugeKind.Warrior, 1, null) { Warrior = new WarriorGauge(Beast: 0) };
        StatusSnapshot[] berserkBuff =
        [
            new(PlayerId, WarriorJobFacts.BerserkStatus, PlayerId, 12_000, 3),
            new(PlayerId, WarriorJobFacts.TempestStatus, PlayerId, 20_000, 1),
        ];

        // 1. <70 级狂暴激活且短暂离圈至 4.2y（hitbox 0.5+0.5，圆心 5.2y -> 净距 4.2y <= 5.5y）：不交飞斧浪费狂暴层数。
        var briefFrame = BuildFrame(
            JobId.Warrior,
            60,
            catalog,
            gauge,
            new Vector3(0f, 0f, 5.2f),
            statuses: berserkBuff,
            enabledOnly: [WarriorActions.Tomahawk.Key, WarriorActions.HeavySwing.Key],
            canSubmitGcd: true,
            canSubmitOgcd: false);
        Assert.Equal(ResolverOutcome.NoDecision, EvaluateLane(loaded.Frozen, ResolverLane.Gcd, briefFrame).Outcome);

        // 2. 远距离脱圈至 12y 站桩：正常放行飞斧避免空转。
        var farFrame = BuildFrame(
            JobId.Warrior,
            60,
            catalog,
            gauge,
            new Vector3(0f, 0f, 13.0f),
            statuses: berserkBuff,
            enabledOnly: [WarriorActions.Tomahawk.Key, WarriorActions.HeavySwing.Key],
            canSubmitGcd: true,
            canSubmitOgcd: false);
        var farRes = EvaluateLane(loaded.Frozen, ResolverLane.Gcd, farFrame);
        Assert.Equal(ResolverOutcome.Execute, farRes.Outcome);
        Assert.Equal(WarriorActions.Tomahawk.Key, farRes.Intent.ActionKey);
    }

    [Fact]
    public void DyingUntimedDungeonBossHoldsMajorBurstAcrossRepresentativeJobsWithoutAffectingRaidOrDisabledToggle()
    {
        // 1. 绝枪战士（坦克）：4% 血量无时间轴 4 人本首领保留无情，团本或关闭道中留爆发时正常交出。
        AssertDyingDungeonBossHoldsBurst(
            "GunbreakerAI",
            "GunbreakerAI.dll",
            JobId.Gunbreaker,
            new JobGaugePayload(JobGaugeKind.Gunbreaker, 1, null) { Gunbreaker = new GunbreakerGauge(Ammo: 3, AmmoComboStep: 0) },
            [GunbreakerActions.NoMercy.Key],
            GunbreakerActions.NoMercy.Key,
            new Vector3(0f, 0f, 3.0f));

        // 2. 蝰蛇剑士（近战 DPS）：4% 血量无时间轴 4 人本首领保留蛇行之怒。
        AssertDyingDungeonBossHoldsBurst(
            "ViperAI",
            "ViperAI.dll",
            JobId.Viper,
            new JobGaugePayload(JobGaugeKind.Viper, 1, null) { Viper = new ViperGauge(0, 0, 0, ViperDreadCombo.None, ViperSerpentCombo.None) },
            [ViperActions.SerpentsIre.Key],
            ViperActions.SerpentsIre.Key,
            new Vector3(0f, 0f, 3.0f));

        // 3. 机工士（远敏 DPS）：4% 血量无时间轴 4 人本首领保留枪管加热。
        AssertDyingDungeonBossHoldsBurst(
            "MachinistAI",
            "MachinistAI.dll",
            JobId.Machinist,
            new JobGaugePayload(JobGaugeKind.Machinist, 1, null) { Machinist = new MachinistGauge(0, 0, false, false, 0, 0, 0) },
            [MachinistActions.Barrel.Key],
            MachinistActions.Barrel.Key,
            new Vector3(0f, 0f, 10.0f));

        // 4. 绘灵法师（法系 DPS）：4% 血量无时间轴 4 人本首领保留星空构想。
        AssertDyingDungeonBossHoldsBurst(
            "PictomancerAI",
            "PictomancerAI.dll",
            JobId.Pictomancer,
            new JobGaugePayload(JobGaugeKind.Pictomancer, 1, null)
            {
                Pictomancer = new PictomancerGauge(0, 0, PictomancerCanvasFlags.Landscape, PictomancerCreatureFlags.None),
            },
            [PictomancerActions.StarryMuse.Key],
            PictomancerActions.StarryMuse.Key,
            new Vector3(0f, 0f, 10.0f));

        // 5. 学者（治疗）：4% 血量无时间轴 4 人本首领保留连环计。
        AssertDyingDungeonBossHoldsBurst(
            "ScholarAI",
            "ScholarAI.dll",
            JobId.Scholar,
            new JobGaugePayload(JobGaugeKind.Scholar, 1, null) { Scholar = new ScholarGauge(3, 0, 0, ScholarDismissedFairy.None) { HasPet = true } },
            [ScholarActions.ChainStratagem.Key],
            ScholarActions.ChainStratagem.Key,
            new Vector3(0f, 0f, 10.0f));

        // 6. 白魔法师（治疗）：4% 血量无时间轴 4 人本首领保留神速咏唱。
        AssertDyingDungeonBossHoldsBurst(
            "WhiteMageAI",
            "WhiteMageAI.dll",
            JobId.WhiteMage,
            new JobGaugePayload(JobGaugeKind.WhiteMage, 1, null) { WhiteMage = new WhiteMageGauge(0, 0, 0) },
            [WhiteMageActions.Presence.Key],
            WhiteMageActions.Presence.Key,
            new Vector3(0f, 0f, 10.0f));
    }

    private static void AssertDyingDungeonBossHoldsBurst(
        string folder,
        string assemblyName,
        JobId job,
        JobGaugePayload gauge,
        ActionCatalogKey[] enabledOnly,
        ActionCatalogKey expectedBurstKey,
        Vector3 enemyPosition)
    {
        using var loaded = LoadAcr(folder, assemblyName);
        var baseFrame = BuildFrame(
            job,
            100,
            loaded.Frozen.ActionCatalog,
            gauge,
            enemyPosition,
            enabledOnly: enabledOnly,
            canSubmitGcd: false,
            canSubmitOgcd: true);
        var dyingBoss = HostileEntity(EnemyId, enemyPosition, isBoss: true) with
        {
            CurrentHp = 400_000,
            MaxHp = 10_000_000,
        };

        var dungeonEncounter = baseFrame.Encounter with
        {
            IsDungeon = true,
            IsHighEndDuty = false,
            InBossBattle = true,
            DutyMode = default,
        };
        var dyingDungeonFrame = baseFrame with
        {
            Encounter = dungeonEncounter,
            Entities = new[] { dyingBoss },
            EntityIndex = default,
            DungeonSaveBurstDisabled = false,
            ExecutionWindow = baseFrame.ExecutionWindow with { SecondHalfOpen = true },
        };
        Assert.NotEqual(expectedBurstKey, EvaluateLane(loaded.Frozen, ResolverLane.Ogcd, dyingDungeonFrame).Intent.ActionKey);

        // 非 4 人本高难首领在 4% 血量时绝不停爆发。
        var raidBossFrame = dyingDungeonFrame with
        {
            Encounter = baseFrame.Encounter with { IsDungeon = false, IsHighEndDuty = true, InBossBattle = true },
        };
        var raidRes = EvaluateLane(loaded.Frozen, ResolverLane.Ogcd, raidBossFrame);
        Assert.Equal(ResolverOutcome.Execute, raidRes.Outcome);
        Assert.Equal(expectedBurstKey, raidRes.Intent.ActionKey);

        // 4 人本首领但玩家关闭「道中留爆发」时正常交爆发。
        var toggleDisabledFrame = dyingDungeonFrame with { DungeonSaveBurstDisabled = true };
        var toggleRes = EvaluateLane(loaded.Frozen, ResolverLane.Ogcd, toggleDisabledFrame);
        Assert.Equal(ResolverOutcome.Execute, toggleRes.Outcome);
        Assert.Equal(expectedBurstKey, toggleRes.Intent.ActionKey);
    }

    [Theory]
    [InlineData(false, true, 3UL)]
    [InlineData(false, false, null)]
    [InlineData(null, true, 2UL)]
    public void DancerClosedPositionSkipsUnreachablePartners(bool? meleeReachable, bool rangedReachable, ulong? expected)
    {
        using var loaded = LoadAcr("DancerAI", "DancerAI.dll");
        var key = DancerActions.ClosedPosition.Key;
        var melee = new PartyMemberSnapshot(2, 2, JobId.Dragoon, 100, 100, 100, 0, 0, false)
        {
            PositionYalms = new Vector3(2, 0, 0), IsTargetable = true, Role = JobRole.MeleeDps
        };
        var ranged = melee with { Slot = 3, ObjectId = 3, JobId = JobId.Bard, Role = JobRole.RangedDps };
        var frame = BuildFrame(JobId.Dancer, 100, loaded.Frozen.ActionCatalog,
            new JobGaugePayload(JobGaugeKind.Dancer, 1, null) { Dancer = new(0, 0, 0, false, 0) },
            new Vector3(0, 0, 3), enabledOnly: [key], canSubmitGcd: false) with { Party = new[] { melee, ranged } };
        var probe = new CustomCombatFrame(frame, reachability: (action, id) =>
            action != key ? null : id == melee.ObjectId ? meleeReachable : rangedReachable);

        var result = EvaluateLane(loaded.Frozen, ResolverLane.Ogcd, probe);
        Assert.Equal(expected.HasValue ? ResolverOutcome.Execute : ResolverOutcome.NoDecision, result.Outcome);
        if (expected is { } partner)
        {
            Assert.Equal(key, result.Intent.ActionKey);
            Assert.Equal(ActionTarget.ForObjectId(partner), result.Intent.Target);
        }
    }

    private static CombatFrame BuildFrame(
        JobId job,
        byte level,
        ActionCatalog catalog,
        JobGaugePayload gauge,
        Vector3 enemyPosition,
        StatusSnapshot[]? statuses = null,
        ActionCatalogKey[]? enabledOnly = null,
        IReadOnlyDictionary<ActionCatalogKey, uint>? resolvedOverrides = null,
        bool canSubmitGcd = true,
        bool canSubmitOgcd = true)
    {
        var harness = new HeadlessCombatHarness { NowMs = 10_000 };
        harness.Player = new PlayerSnapshot(
            PlayerId, job, level, Vector3.Zero, 0f, 100_000, 100_000, 10_000, 10_000,
            IsMoving: false, IsCasting: false, CastActionId: null, CastRemainingMs: null,
            IsDead: false, InCombat: true, CurrentTargetObjectId: EnemyId)
        {
            HitboxRadiusYalms = 0.5f,
        };
        harness.CurrentTarget = new CurrentTargetSnapshot(EnemyId);
        harness.Encounter = new EncounterSnapshot(
            true, 10_000, null, 1200, 1, DutyState.InProgress, 1, false, true, false, level)
        {
            DutyMode = CombatDutyMode.HighEnd,
            IsHighEndDuty = true,
            InBossBattle = true,
        };
        harness.Entities.Clear();
        harness.Entities.Add(HostileEntity(EnemyId, enemyPosition, isBoss: true));
        harness.Party.Clear();
        harness.Party.Add(new PartyMemberSnapshot(1, PlayerId, job, level, 100_000, 100_000, 10_000, 10_000, false)
        {
            PositionYalms = Vector3.Zero,
            HitboxRadiusYalms = 0.5f,
            IsTargetable = true,
        });
        harness.ConfigureActions(catalog.Entries.Select(static e =>
            new ActionSamplerEntry(e.Key, e.CanonicalId, (byte)e.Kind, (byte)e.TargetCompatibility, e.RequiresReplacementResolution)).ToArray());

        CombatFrame captured = default;
        Assert.True(harness.Publish(frame => captured = frame));

        var entryMap = catalog.Entries.ToDictionary(static e => e.Key);
        var states = captured.ActionStates.ToArray();
        for (var i = 0; i < states.Length; i++)
        {
            var e = entryMap[states[i].ActionKey];
            var isEnabled = enabledOnly is null || Array.IndexOf(enabledOnly, e.Key) >= 0;
            var resolved = resolvedOverrides is not null && resolvedOverrides.TryGetValue(e.Key, out var ov)
                ? ov
                : e.CanonicalId;
            states[i] = states[i] with
            {
                ResolvedId = resolved,
                IsUnlocked = isEnabled,
                IsUsable = isEnabled,
                IsOffCooldown = isEnabled,
                IsResourceSufficient = isEnabled,
                CooldownRemainingMs = isEnabled ? 0 : 30_000,
                CurrentCharges = isEnabled ? (byte)1 : (byte)0,
                MaximumCharges = 1,
                NextChargeRemainingMs = isEnabled ? 0 : 30_000,
                CastTimeMs = 0,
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
        new(
            objectId, (uint)objectId, CombatEntityCategory.Hostile, position, 0.5f, 0f,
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
        ICombatFrame frame,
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

    /// <summary>支持自定义原生可达性与 GCD 退避探针的测试帧包装器。</summary>
    private sealed class CustomCombatFrame(
        CombatFrame inner,
        Func<ActionCatalogKey, ulong, bool?>? reachability = null,
        Func<ActionCatalogKey, ulong, bool>? gcdDeferred = null) : ICombatFrame
    {
        private readonly ICombatFrame _inner = inner;

        public CombatFrameHeader Header => _inner.Header;
        public PlayerSnapshot Player => _inner.Player;
        public CurrentTargetSnapshot CurrentTarget => _inner.CurrentTarget;
        public ReadOnlyMemory<PartyMemberSnapshot> Party => _inner.Party;
        public ReadOnlyMemory<EntitySnapshot> Entities => _inner.Entities;
        public ReadOnlyMemory<StatusSnapshot> Statuses => _inner.Statuses;
        public JobGaugePayload? JobGauge => _inner.JobGauge;
        public ReadOnlyMemory<ActionStateSnapshot> ActionStates => _inner.ActionStates;
        public bool? IsActionTargetReachable(ActionCatalogKey action, ulong targetObjectId) =>
            reachability?.Invoke(action, targetObjectId) ?? _inner.IsActionTargetReachable(action, targetObjectId);
        public bool IsGcdRetryDeferred(ActionCatalogKey action, ulong targetObjectId) =>
            gcdDeferred?.Invoke(action, targetObjectId) ?? _inner.IsGcdRetryDeferred(action, targetObjectId);
        public EncounterSnapshot Encounter => _inner.Encounter;
        public ExecutionWindow ExecutionWindow => _inner.ExecutionWindow;
        public CombatEventBatch Events => _inner.Events;
        public ExecutionHistory ExecutionHistory => _inner.ExecutionHistory;
        public PriorityRequestHistory PriorityRequestHistory => _inner.PriorityRequestHistory;
        public TargetMemorySnapshot TargetMemory => _inner.TargetMemory;
        public ActionStateIndex ActionIndex => _inner.ActionIndex;
        public StatusIndex StatusIndex => _inner.StatusIndex;
        public EntityIndex EntityIndex => _inner.EntityIndex;
        public EnemyListSnapshot EnemyList => _inner.EnemyList;
        public ReadOnlyMemory<BlockedTarget> BlockedTargets => _inner.BlockedTargets;
        public AoeTargetingDecision AoeTargeting => _inner.AoeTargeting;
        public bool AutoMitigationEnabled => _inner.AutoMitigationEnabled;
        public bool AutoPotionEnabled => _inner.AutoPotionEnabled;
        public bool AutoTrueNorthEnabled => _inner.AutoTrueNorthEnabled;
        public bool BurstDisabled => _inner.BurstDisabled;
        public bool AoeDisabled => _inner.AoeDisabled;
        public bool DungeonSaveBurstDisabled => _inner.DungeonSaveBurstDisabled;
        public float? DamageDashMaxRangeYalms => _inner.DamageDashMaxRangeYalms;
        public bool IsProactiveAttack => _inner.IsProactiveAttack;
        public WorldHints WorldHints => _inner.WorldHints;
        public bool HoldCasts => _inner.HoldCasts;
        public bool? HasAnyDispellableStatus => _inner.HasAnyDispellableStatus;
        public FieldWaymarkSnapshot FieldWaymarks => _inner.FieldWaymarks;
        public TargetSignSnapshot TargetSigns => _inner.TargetSigns;
        public long? NextPartyRaidBuffInMs => _inner.NextPartyRaidBuffInMs;
        public bool AnyPartyInterruptReady => _inner.AnyPartyInterruptReady;
    }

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
