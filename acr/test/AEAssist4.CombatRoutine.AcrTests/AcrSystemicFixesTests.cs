using System.Numerics;
using System.Reflection;
using System.Runtime.Loader;
using AEAssist4.ACR.Common;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Jobs.Beastmaster;
using AEAssist4.Jobs.DarkKnight;
using AEAssist4.Jobs.Gunbreaker;
using AEAssist4.Jobs.Machinist;
using AEAssist4.Jobs.Monk;
using AEAssist4.Jobs.Samurai;
using AEAssist4.Jobs.Warrior;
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
