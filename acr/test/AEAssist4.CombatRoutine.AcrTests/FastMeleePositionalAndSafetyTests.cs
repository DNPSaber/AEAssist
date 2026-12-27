using System.Numerics;
using System.Reflection;
using System.Runtime.Loader;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Jobs;
using AEAssist4.Jobs.Monk;
using AEAssist4.Jobs.Ninja;
using AEAssist4.Jobs.Viper;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests;

/// <summary>
/// 武僧、忍者、蝰蛇剑士（fast melee）第二轮跨职业系统性修复回归测试：
/// 覆盖忍者天地人驻留/机制/早断门控、月影雷兽牙拒单退避与防血花清预备、水遁百雷铳排序、
/// 武僧 8 码趋近真北/乾坤斗气弹重置身形/起手命轮计划/金刚周天 15 码检测、
/// 牵制不遮蔽个人减伤、残血非首领小怪止损，以及蝰蛇剑士自管真北/双盘蛇插槽拥挤/祖灵续航/StepSafeMask 翻转。
/// </summary>
public sealed class FastMeleePositionalAndSafetyTests
{
    private const ulong PlayerId = 1;
    private const ulong BossId = 10;
    private const ulong AllyId = 20;
    private const ulong SecondEnemyId = 11;

    [Fact]
    public void NinjaTenChiJinHonorsWorldHintsDwellMovementFreezingAndEarlyCancelDebounce()
    {
        using var loaded = LoadAcr("NinjaAI", "NinjaAI.dll");
        var lifecycle = new LifecycleContext(1, default);
        loaded.Frozen.Enter?.Invoke(lifecycle);

        var gauge = new JobGaugePayload(JobGaugeKind.Ninja, 1, null)
        {
            Ninja = new NinjaGauge(Ninki: 20, Kazematoi: 2),
        };
        ActionCatalogKey[] burstExceptTcj =
        [
            NinjaActions.Mug.Key, NinjaActions.TrickAttack.Key, NinjaActions.Kassatsu.Key,
            NinjaActions.Bunshin.Key, NinjaActions.Assassinate.Key, NinjaActions.TenriJindo.Key,
            NinjaActions.Meisui.Key, NinjaActions.TrueNorth.Key, NinjaActions.Potion.Key,
        ];
        StatusSnapshot[] inBurstStatuses =
        [
            new(BossId, NinjaJobFacts.KunaisBaneDebuffStatus, PlayerId, 12_000, 1),
        ];

        // 1. 充裕安全驻留（>= 3.2s）允许开启天地人。
        var safeHints = new WorldHints
        {
            IsAvailable = true,
            IsPositionSafe = true,
            MaxCastTimeMs = 5_000,
            CasterMobility = new CasterMobilityHints
            {
                Flags = CasterMobilityFlags.IsAvailable,
                ExpectedSafeDwellAtCurrentMs = 5_000,
            },
        };
        var safeFrame = BuildFrame(
            JobId.Ninja, loaded.Frozen.ActionCatalog, gauge,
            playerPos: new Vector3(0f, 0f, -2.5f),
            sampledAtMs: 15_000,
            statuses: inBurstStatuses,
            disabledActions: burstExceptTcj,
            canSubmitGcd: false,
            canSubmitOgcd: true,
            gcdRemainingMs: 1_500,
            worldHints: safeHints);
        loaded.Frozen.Update?.Invoke(safeFrame, lifecycle);
        var safeDecision = EvaluateLane(loaded.Frozen, ResolverLane.Ogcd, safeFrame);
        Assert.Equal(ResolverOutcome.Execute, safeDecision.Outcome);
        Assert.Equal(NinjaActions.TenChiJin.Key, safeDecision.Intent.ActionKey);

        // 2. 脚下不安全 / MaxCastTimeMs < 3.2s / ExpectedSafeDwellAtCurrentMs < 3.2s / 迫近移动段 / Freezing 均阻断天地人。
        WorldHints[] unsafeVariants =
        [
            safeHints with { IsPositionSafe = false },
            safeHints with { MaxCastTimeMs = 2_000 },
            // B08 反例：2900ms 纯驻留 + 400ms 滑步可放行可滑步读条，但天地人 3200ms 定身不享滑步信用，必须继续阻断。
            safeHints with { MaxCastTimeMs = 2_900 },
            safeHints with
            {
                CasterMobility = safeHints.CasterMobility with { ExpectedSafeDwellAtCurrentMs = 2_000 },
            },
            safeHints with
            {
                CasterMobility = safeHints.CasterMobility with { ExpectedSafeDwellAtCurrentMs = 2_900 },
            },
            safeHints with
            {
                MaxCastTimeMs = 2_900,
                MaxStationaryMs = 2_900,
                CasterMobility = safeHints.CasterMobility with { ExpectedSafeDwellAtCurrentMs = 2_900 },
            },
            safeHints with
            {
                MovementPlan = MovementPlanIntent.Create(
                    nextUntargetableInMs: -1,
                    nextUntargetableDurationMs: 0,
                    horizonMs: 10_000,
                    targetabilityFlags: TargetabilityFlags.HasValidTarget,
                    intentFlags: MovementIntentFlags.IsAvailable,
                    segments: [new MovementSegment { StartEarliestMs = 1_500, DeadlineMs = 3_000, DistanceYalms = 3.0f, Probability = 1f }]),
            },
            safeHints with { ImminentSpecialMode = WorldSpecialMode.Freezing },
        ];
        foreach (var blockedHints in unsafeVariants)
        {
            var blockedFrame = safeFrame with { WorldHints = blockedHints };
            loaded.Frozen.Update?.Invoke(blockedFrame, lifecycle);
            AssertNotAction(EvaluateLane(loaded.Frozen, ResolverLane.Ogcd, blockedFrame), NinjaActions.TenChiJin.Key);
        }

        // 3. 天地人未完成第 3 步即提前消失（走位打断）后，2 秒防抖窗内不得立即重开天地人。
        var tcjActiveFrame = BuildFrame(
            JobId.Ninja, loaded.Frozen.ActionCatalog, gauge,
            playerPos: new Vector3(0f, 0f, -2.5f),
            sampledAtMs: 20_000,
            statuses:
            [
                new(BossId, NinjaJobFacts.KunaisBaneDebuffStatus, PlayerId, 12_000, 1),
                new(PlayerId, NinjaJobFacts.TenChiJinStatus, PlayerId, 5_000, 1),
            ],
            disabledActions: burstExceptTcj,
            canSubmitGcd: false,
            canSubmitOgcd: true,
            gcdRemainingMs: 1_500);
        loaded.Frozen.Update?.Invoke(tcjActiveFrame, lifecycle);

        var tcjCancelledFrame = BuildFrame(
            JobId.Ninja, loaded.Frozen.ActionCatalog, gauge,
            playerPos: new Vector3(0f, 0f, -2.5f),
            sampledAtMs: 20_800,
            statuses: inBurstStatuses,
            disabledActions: burstExceptTcj,
            canSubmitGcd: false,
            canSubmitOgcd: true,
            gcdRemainingMs: 1_500);
        loaded.Frozen.Update?.Invoke(tcjCancelledFrame, lifecycle);
        AssertNotAction(EvaluateLane(loaded.Frozen, ResolverLane.Ogcd, tcjCancelledFrame), NinjaActions.TenChiJin.Key);

        // 2 秒早断防抖期结束后恢复允许开启天地人。
        var tcjRecoveredFrame = tcjCancelledFrame with { Header = tcjCancelledFrame.Header with { SampledAtMs = 23_000 } };
        loaded.Frozen.Update?.Invoke(tcjRecoveredFrame, lifecycle);
        var recoveredDecision = EvaluateLane(loaded.Frozen, ResolverLane.Ogcd, tcjRecoveredFrame);
        Assert.Equal(ResolverOutcome.Execute, recoveredDecision.Outcome);
        Assert.Equal(NinjaActions.TenChiJin.Key, recoveredDecision.Intent.ActionKey);
    }

    [Fact]
    public void NinjaForkedRaijuRejectionBackoffAndNoDeathBlossomRaijuWipe()
    {
        using var loaded = LoadAcr("NinjaAI", "NinjaAI.dll");
        var lifecycle = new LifecycleContext(1, default);
        loaded.Frozen.Enter?.Invoke(lifecycle);

        var gauge = new JobGaugePayload(JobGaugeKind.Ninja, 1, null)
        {
            Ninja = new NinjaGauge(Ninki: 20, Kazematoi: 2),
        };
        ActionCatalogKey[] noMudra = [NinjaActions.Ten.Key, NinjaActions.Chi.Key, NinjaActions.Jin.Key, NinjaActions.Ninjutsu.Key];
        StatusSnapshot[] raijuInBurst =
        [
            new(BossId, NinjaJobFacts.KunaisBaneDebuffStatus, PlayerId, 12_000, 1),
            new(PlayerId, NinjaJobFacts.RaijuReadyStatus, PlayerId, 25_000, 2),
        ];

        // 1. 远程 8y 携带雷兽预备且刚被拒绝（dash_blocked）：500ms 退避窗内跳过月影雷兽牙，平稳回落至残影镰鼬/飞刀。
        var rejectedEntry = new ExecutionHistoryEntry(
            Sequence: 5,
            AttemptId: new AttemptId(1, 5),
            RequestId: null,
            ActionKey: NinjaActions.ForkedRaiju.Key,
            ActualId: NinjaActions.ForkedRaiju.CanonicalId,
            ActorObjectId: PlayerId,
            TargetObjectId: BossId,
            TargetLocationYalms: null,
            OccurredAtMs: 4_900,
            State: ExecutionHistoryState.Rejected,
            Evidence: ExecutionEvidenceKind.HostCancellation);
        var rejectedFrame = BuildFrame(
            JobId.Ninja, loaded.Frozen.ActionCatalog, gauge,
            playerPos: new Vector3(0f, 0f, -9.5f), // hitboxDist = 8.0y
            sampledAtMs: 5_000,
            statuses: raijuInBurst,
            disabledActions: noMudra,
            executionHistoryEntries: [rejectedEntry]);
        loaded.Frozen.Update?.Invoke(rejectedFrame, lifecycle);
        var fallbackGcd = EvaluateLane(loaded.Frozen, ResolverLane.Gcd, rejectedFrame);
        Assert.Equal(ResolverOutcome.Execute, fallbackGcd.Outcome);
        Assert.Equal(NinjaActions.ThrowingDagger.Key, fallbackGcd.Intent.ActionKey);

        // 2. 3.5y 处有 2 个 5y 内敌对目标、IsDashSafe=false 拦截月影雷兽牙时，不得用血花五月雨清空雷兽预备（改打飞刀）。
        var twoEnemyUnsafeDashFrame = BuildFrame(
            JobId.Ninja, loaded.Frozen.ActionCatalog, gauge,
            playerPos: new Vector3(0f, 0f, -5.0f), // hitboxDist = 3.5y
            sampledAtMs: 6_000,
            statuses: raijuInBurst,
            disabledActions: noMudra,
            worldHints: new WorldHints { IsAvailable = true, IsDashSafe = false },
            extraEntities:
            [
                new EntitySnapshot(
                    SecondEnemyId, (uint)SecondEnemyId, CombatEntityCategory.Hostile, new Vector3(1.5f, 0f, -3.5f), 1.0f, 0f,
                    false, false, null, null, true, true, false, true,
                    500_000, 500_000, 0, 0, null) { IsBoss = false, IsDummy = false },
            ]);
        loaded.Frozen.Update?.Invoke(twoEnemyUnsafeDashFrame, lifecycle);
        var safeRangedGcd = EvaluateLane(loaded.Frozen, ResolverLane.Gcd, twoEnemyUnsafeDashFrame);
        Assert.Equal(ResolverOutcome.Execute, safeRangedGcd.Outcome);
        Assert.Equal(NinjaActions.ThrowingDagger.Key, safeRangedGcd.Intent.ActionKey);

        // 3. 已处于近战圈内时即使月影雷兽爪暂不可用，也不得用月影雷兽牙贴脸突进。
        var inMeleeFrame = BuildFrame(
            JobId.Ninja, loaded.Frozen.ActionCatalog, gauge,
            playerPos: new Vector3(0f, 0f, -2.5f),
            sampledAtMs: 5_000,
            statuses: raijuInBurst,
            disabledActions: [.. noMudra, NinjaActions.FleetingRaiju.Key]);
        loaded.Frozen.Update?.Invoke(inMeleeFrame, lifecycle);
        AssertNotAction(EvaluateLane(loaded.Frozen, ResolverLane.Gcd, inMeleeFrame), NinjaActions.ForkedRaiju.Key);
    }

    [Fact]
    public void NinjaPreSuitonKunaiSequencingAndDyingNonBossAddGuard()
    {
        using var loaded = LoadAcr("NinjaAI", "NinjaAI.dll");
        var lifecycle = new LifecycleContext(1, default);
        loaded.Frozen.Enter?.Invoke(lifecycle);

        var gauge = new JobGaugePayload(JobGaugeKind.Ninja, 1, null)
        {
            Ninja = new NinjaGauge(Ninki: 20, Kazematoi: 2),
        };

        // 1. 复活/停手后遇团辅（介毒在身、百雷铳已好但尚无忍隐，且有 2 层印）：生杀/梦幻三段/天地人均让位给水遁→百雷铳。
        var preSuitonFrame = BuildFrame(
            JobId.Ninja, loaded.Frozen.ActionCatalog, gauge,
            playerPos: new Vector3(0f, 0f, -2.5f),
            statuses: [new(BossId, NinjaJobFacts.DokumoriDebuffStatus, PlayerId, 18_000, 1)],
            disabledActions: [NinjaActions.Mug.Key, NinjaActions.Bunshin.Key, NinjaActions.Meisui.Key, NinjaActions.TrueNorth.Key, NinjaActions.Potion.Key],
            canSubmitGcd: false,
            canSubmitOgcd: true,
            gcdRemainingMs: 1_500,
            chargeOverrides: new Dictionary<ActionCatalogKey, byte> { [NinjaActions.Ten.Key] = 2 });
        loaded.Frozen.Update?.Invoke(preSuitonFrame, lifecycle);
        var preSuitonOgcd = EvaluateLane(loaded.Frozen, ResolverLane.Ogcd, preSuitonFrame);
        Assert.Equal(ResolverOutcome.NoDecision, preSuitonOgcd.Outcome);

        // 2. 持有天理人道预备与忍隐且百雷铳立即可用时，先打百雷铳（+10%）再打天理人道。
        var tenriYieldFrame = BuildFrame(
            JobId.Ninja, loaded.Frozen.ActionCatalog, gauge,
            playerPos: new Vector3(0f, 0f, -2.5f),
            sampledAtMs: 15_000,
            statuses:
            [
                new(PlayerId, NinjaJobFacts.ShadowWalkerStatus, PlayerId, 15_000, 1),
                new(PlayerId, NinjaJobFacts.TenriJindoReadyStatus, PlayerId, 25_000, 1),
            ],
            disabledActions: [NinjaActions.Mug.Key, NinjaActions.Bunshin.Key, NinjaActions.Potion.Key, NinjaActions.TrueNorth.Key],
            canSubmitGcd: false,
            canSubmitOgcd: true,
            gcdRemainingMs: 1_500);
        loaded.Frozen.Update?.Invoke(tenriYieldFrame, lifecycle);
        var tenriYieldOgcd = EvaluateLane(loaded.Frozen, ResolverLane.Ogcd, tenriYieldFrame);
        Assert.Equal(ResolverOutcome.Execute, tenriYieldOgcd.Outcome);
        Assert.Equal(NinjaActions.TrickAttack.Key, tenriYieldOgcd.Intent.ActionKey);

        // 3. 团本/讨伐残血非首领小怪（5% HP）：不浪费介毒/百雷铳/生杀/天地人/分身及水遁预备。
        var dyingAddFrame = BuildFrame(
            JobId.Ninja, loaded.Frozen.ActionCatalog, gauge,
            playerPos: new Vector3(0f, 0f, -2.5f),
            targetIsBoss: false,
            targetHp: 5_000,
            targetMaxHp: 100_000,
            statuses: [new(PlayerId, NinjaJobFacts.ShadowWalkerStatus, PlayerId, 15_000, 1)],
            disabledActions: [NinjaActions.Potion.Key, NinjaActions.TrueNorth.Key, NinjaActions.Bhavacakra.Key, NinjaActions.HellfrogMedium.Key],
            canSubmitGcd: false,
            canSubmitOgcd: true,
            gcdRemainingMs: 1_500);
        loaded.Frozen.Update?.Invoke(dyingAddFrame, lifecycle);
        var dyingAddOgcd = EvaluateLane(loaded.Frozen, ResolverLane.Ogcd, dyingAddFrame);
        AssertNotAction(dyingAddOgcd, NinjaActions.Mug.Key);
        AssertNotAction(dyingAddOgcd, NinjaActions.TrickAttack.Key);
        AssertNotAction(dyingAddOgcd, NinjaActions.Kassatsu.Key);
        AssertNotAction(dyingAddOgcd, NinjaActions.TenChiJin.Key);
        AssertNotAction(dyingAddOgcd, NinjaActions.Bunshin.Key);
    }

    [Fact]
    public void NinjaPositionalPlanPreservesComboAcrossMudraAndSuppressesPositionalDuringTcj()
    {
        var planChannel = new StubPositionalPlanChannel();
        using var loaded = LoadAcr("NinjaAI", "NinjaAI.dll", planChannel);
        var lifecycle = new LifecycleContext(1, default);
        loaded.Frozen.Enter?.Invoke(lifecycle);

        var gauge = new JobGaugePayload(JobGaugeKind.Ninja, 1, null)
        {
            Ninja = new NinjaGauge(Ninki: 20, Kazematoi: 2),
        };
        ActionCatalogKey[] noMudra = [NinjaActions.Ten.Key, NinjaActions.Chi.Key, NinjaActions.Jin.Key, NinjaActions.Ninjutsu.Key];

        // 1. 天地人期间即使携带绝风连击，Step[0..2] 必须为 None（每步 1.0s），Step[3] 才进入身位预站位。
        var tcjFrame = BuildFrame(
            JobId.Ninja, loaded.Frozen.ActionCatalog, gauge,
            playerPos: new Vector3(0f, 0f, -2.5f),
            combo: new ComboSnapshot(NinjaActions.GustSlash.CanonicalId, 20_000),
            statuses: [new(PlayerId, NinjaJobFacts.TenChiJinStatus, PlayerId, 5_000, 0)],
            disabledActions: noMudra);
        loaded.Frozen.Update?.Invoke(tcjFrame, lifecycle);
        var tcjPlan = planChannel.Current;
        Assert.True(tcjPlan.Count >= 4);
        Assert.Equal(JobActionPositional.None, tcjPlan.GetStep(0).RequiredSide);
        Assert.Equal(JobActionPositional.None, tcjPlan.GetStep(1).RequiredSide);
        Assert.Equal(JobActionPositional.None, tcjPlan.GetStep(2).RequiredSide);
        Assert.True(tcjPlan.GetStep(3).RequiredSide is JobActionPositional.Rear or JobActionPositional.Flank);
        Assert.Equal(3_000, tcjPlan.GetStep(3).EtaMs);

        // 2. 双刃旋连击 + 2 层雷兽预备：Step[0..1] 为雷兽(None)，Step[2] 为绝风(None)，Step[3] 才是身位终结技（不得误推进至 Step[1]）。
        var raijuComboFrame = BuildFrame(
            JobId.Ninja, loaded.Frozen.ActionCatalog, gauge,
            playerPos: new Vector3(0f, 0f, -2.5f),
            combo: new ComboSnapshot(NinjaActions.SpinningEdge.CanonicalId, 20_000),
            statuses: [new(PlayerId, NinjaJobFacts.RaijuReadyStatus, PlayerId, 25_000, 2)],
            disabledActions: noMudra);
        loaded.Frozen.Update?.Invoke(raijuComboFrame, lifecycle);
        var raijuPlan = planChannel.Current;
        Assert.True(raijuPlan.Count >= 4);
        Assert.Equal(JobActionPositional.None, raijuPlan.GetStep(0).RequiredSide);
        Assert.Equal(JobActionPositional.None, raijuPlan.GetStep(1).RequiredSide);
        Assert.Equal(JobActionPositional.None, raijuPlan.GetStep(2).RequiredSide);
        Assert.True(raijuPlan.GetStep(3).RequiredSide is JobActionPositional.Rear or JobActionPositional.Flank);
    }

    [Fact]
    public void MonkAndNinjaMitigationDoNotShadowPersonalMitWithFeintOrMantra()
    {
        var lifecycle = new LifecycleContext(1, default);

        // 1. 武僧：无牵制时选牵制且 IsPreparation=true；有队友牵制或真言在身时仍开启金刚极意；>10s 超前不提前开金刚极意；12y 队友残血触发金刚周天。
        using (var mnk = LoadAcr("MonkAI", "MonkAI.dll"))
        {
            mnk.Frozen.Enter?.Invoke(lifecycle);
            var mnkGauge = new JobGaugePayload(JobGaugeKind.Monk, 1, null)
            {
                Monk = new MonkGauge(0, MonkBeastChakra.None, MonkBeastChakra.None, MonkBeastChakra.None, MonkNadi.None, 0, 0, 0, 0),
            };
            var baseMnkFrame = BuildFrame(
                JobId.Monk, mnk.Frozen.ActionCatalog, mnkGauge,
                playerPos: new Vector3(0f, 0f, -2.5f),
                sampledAtMs: 5_000);
            var req = new MitigationRequest(BossId, 1000, 7_500);

            var feintMit = mnk.Frozen.Mitigation?.Invoke(baseMnkFrame, lifecycle, req);
            Assert.NotNull(feintMit);
            Assert.Equal(MonkActions.Feint.Key, feintMit.Value.ActionKey);
            Assert.True(feintMit.Value.IsPreparation);

            var withFeintAndMantra = baseMnkFrame with
            {
                Statuses = new StatusSnapshot[]
                {
                    new(BossId, MonkJobFacts.FeintStatus, AllyId, 8_000, 1),
                    new(PlayerId, MonkJobFacts.MantraStatus, PlayerId, 12_000, 1),
                },
            };
            var roeMit = mnk.Frozen.Mitigation?.Invoke(withFeintAndMantra, lifecycle, req);
            Assert.NotNull(roeMit);
            Assert.Equal(MonkActions.RiddleOfEarth.Key, roeMit.Value.ActionKey);

            var tooEarlyReq = new MitigationRequest(BossId, 1000, 17_500); // 12.5s > 10s RiddleOfEarthDurationMs
            var mnkFeintOnCd = BuildFrame(
                JobId.Monk, mnk.Frozen.ActionCatalog, mnkGauge,
                playerPos: new Vector3(0f, 0f, -2.5f),
                sampledAtMs: 5_000,
                disabledActions: [MonkActions.Feint.Key]);
            Assert.Null(mnk.Frozen.Mitigation?.Invoke(mnkFeintOnCd, lifecycle, tooEarlyReq));

            // 12y 远端队友血量 60%（超过旧 5y CircleRadius、位于 15y EarthsReplyRadius 内）：主动释放金刚周天。
            var earthsReplyFrame = BuildFrame(
                JobId.Monk, mnk.Frozen.ActionCatalog, mnkGauge,
                playerPos: new Vector3(0f, 0f, -2.5f),
                sampledAtMs: 5_000,
                statuses: [new(PlayerId, MonkJobFacts.EarthsRuminationStatus, PlayerId, 20_000, 1)],
                canSubmitGcd: false,
                canSubmitOgcd: true,
                gcdRemainingMs: 1_200,
                extraPartyMembers:
                [
                    new PartyMemberSnapshot(2, AllyId, JobId.WhiteMage, 100, 60_000, 100_000, 10_000, 10_000, false)
                    {
                        PositionYalms = new Vector3(12f, 0f, -2.5f),
                        HitboxRadiusYalms = 0.5f,
                        IsTargetable = true,
                    },
                ]) with { AutoMitigationEnabled = true };
            mnk.Frozen.Update?.Invoke(earthsReplyFrame, lifecycle);
            var replyOgcd = EvaluateLane(mnk.Frozen, ResolverLane.Ogcd, earthsReplyFrame);
            Assert.Equal(ResolverOutcome.Execute, replyOgcd.Outcome);
            Assert.Equal(MonkActions.EarthsReply.Key, replyOgcd.Intent.ActionKey);
        }

        // 2. 忍者：无牵制时选牵制且 IsPreparation=true；队友牵制覆盖时仍开启残影；>20s 超前不提前开残影。
        using (var nin = LoadAcr("NinjaAI", "NinjaAI.dll"))
        {
            nin.Frozen.Enter?.Invoke(lifecycle);
            var ninGauge = new JobGaugePayload(JobGaugeKind.Ninja, 1, null)
            {
                Ninja = new NinjaGauge(0, 0),
            };
            var baseNinFrame = BuildFrame(
                JobId.Ninja, nin.Frozen.ActionCatalog, ninGauge,
                playerPos: new Vector3(0f, 0f, -2.5f),
                sampledAtMs: 5_000);
            var req = new MitigationRequest(BossId, 1000, 7_500);

            var feintMit = nin.Frozen.Mitigation?.Invoke(baseNinFrame, lifecycle, req);
            Assert.NotNull(feintMit);
            Assert.Equal(NinjaActions.Feint.Key, feintMit.Value.ActionKey);
            Assert.True(feintMit.Value.IsPreparation);

            var withCoMeleeFeint = baseNinFrame with
            {
                Statuses = new StatusSnapshot[] { new(BossId, NinjaJobFacts.FeintStatus, AllyId, 8_000, 1) },
            };
            var shadeMit = nin.Frozen.Mitigation?.Invoke(withCoMeleeFeint, lifecycle, req);
            Assert.NotNull(shadeMit);
            Assert.Equal(NinjaActions.ShadeShift.Key, shadeMit.Value.ActionKey);

            var tooEarlyReq = new MitigationRequest(BossId, 1000, 30_000); // 25s > 20s ShadeShiftDurationMs
            var ninFeintOnCd = BuildFrame(
                JobId.Ninja, nin.Frozen.ActionCatalog, ninGauge,
                playerPos: new Vector3(0f, 0f, -2.5f),
                sampledAtMs: 5_000,
                disabledActions: [NinjaActions.Feint.Key]);
            Assert.Null(nin.Frozen.Mitigation?.Invoke(ninFeintOnCd, lifecycle, tooEarlyReq));
        }
    }

    [Fact]
    public void MonkApproachTrueNorthFiresReplyResetPbOpenerPatternAndDyingAdd()
    {
        var planChannel = new StubPositionalPlanChannel();
        using var loaded = LoadAcr("MonkAI", "MonkAI.dll", planChannel);
        var lifecycle = new LifecycleContext(1, default);
        loaded.Frozen.Enter?.Invoke(lifecycle);

        var coeurlFuryOne = new JobGaugePayload(JobGaugeKind.Monk, 1, null)
        {
            Monk = new MonkGauge(0, MonkBeastChakra.None, MonkBeastChakra.None, MonkBeastChakra.None, MonkNadi.None, 0, 0, 1, 0),
        };
        ActionCatalogKey[] mnkBurstOnCd =
        [
            MonkActions.Brotherhood.Key, MonkActions.RiddleOfFire.Key,
            MonkActions.RiddleOfWind.Key, MonkActions.PerfectBalance.Key,
            MonkActions.Potion.Key, MonkActions.HowlingFist.Key, MonkActions.SteelPeak.Key,
        ];

        // 1. 5.5y 脱离近战且不在 5y 群攻圈内（HasUptime == false），收到 WeaveNow 时仍可通过 8y 趋近相位提前穿插真北。
        var approachFrame = BuildFrame(
            JobId.Monk, loaded.Frozen.ActionCatalog, coeurlFuryOne,
            playerPos: new Vector3(0f, 0f, 7.0f), // hitboxDist = 5.5y
            statuses: [new(PlayerId, MonkJobFacts.CoeurlFormStatus, PlayerId, 20_000, 1)],
            disabledActions: mnkBurstOnCd,
            canSubmitGcd: false,
            canSubmitOgcd: true,
            gcdRemainingMs: 650,
            worldHints: new WorldHints
            {
                IsAvailable = true,
                MeleePositional = new MeleePositionalFeedback
                {
                    TargetObjectId = BossId,
                    Flags = MeleePositionalFeedbackFlags.IsAvailable,
                    TrueNorthDirective = TrueNorthDirectiveMode.WeaveNow,
                    SafeSectorsNowMask = PositionalSectorMask.Front,
                    SafeSectorsAtNextPosMask = PositionalSectorMask.Front,
                    EffectiveDesiredSide = JobActionPositional.Flank,
                },
            });
        loaded.Frozen.Update?.Invoke(approachFrame, lifecycle);
        var approachOgcd = EvaluateLane(loaded.Frozen, ResolverLane.Ogcd, approachFrame);
        Assert.Equal(ResolverOutcome.Execute, approachOgcd.Outcome);
        Assert.Equal(MonkActions.TrueNorth.Key, approachOgcd.Intent.ActionKey);

        // 2. 猛豹身形下 Step[0] 为乾坤斗气弹时，乾坤斗气弹重置身形为无相身形（魔猿），Step[1] 必须为 None 而非虚假猛豹。
        var firesReplyFrame = BuildFrame(
            JobId.Monk, loaded.Frozen.ActionCatalog, coeurlFuryOne,
            playerPos: new Vector3(0f, 0f, -2.5f),
            statuses:
            [
                new(PlayerId, MonkJobFacts.CoeurlFormStatus, PlayerId, 20_000, 1),
                new(PlayerId, MonkJobFacts.RiddleOfFireStatus, PlayerId, 15_000, 1),
                new(PlayerId, MonkJobFacts.FiresRuminationStatus, PlayerId, 15_000, 1),
            ],
            disabledActions: [MonkActions.MasterfulBlitz.Key, MonkActions.WindsReply.Key, MonkActions.SixSidedStar.Key]);
        loaded.Frozen.Update?.Invoke(firesReplyFrame, lifecycle);
        var firesPlan = planChannel.Current;
        Assert.True(firesPlan.Count >= 4);
        Assert.Equal(JobActionPositional.None, firesPlan.GetStep(0).RequiredSide);
        Assert.Equal(JobActionPositional.None, firesPlan.GetStep(1).RequiredSide);
        Assert.Equal(JobActionPositional.None, firesPlan.GetStep(2).RequiredSide);
        Assert.Equal(JobActionPositional.Flank, firesPlan.GetStep(3).RequiredSide);

        // 3. 起手必杀技设为双阴（double-yin）且已有太阴命轮时，第二轮震脚走三同形太阴，Steps[0..2] 不得误报猛豹身位；
        //    设为阳阴（yang-yin）且无命轮时，第一轮震脚走三异形太阳，Steps[0..2] 含侧身位猛豹步。
        var doubleYinSettings = new Dictionary<string, SettingValue>(StringComparer.Ordinal)
        {
            ["opener-blitz"] = SettingValue.FromOptionKey("double-yin"),
        };
        var doubleYinLifecycle = new LifecycleContext(1, default, values: doubleYinSettings);
        var lunarPbGauge = new JobGaugePayload(JobGaugeKind.Monk, 1, null)
        {
            Monk = new MonkGauge(0, MonkBeastChakra.None, MonkBeastChakra.None, MonkBeastChakra.None, MonkNadi.Lunar, 0, 0, 1, 0),
        };
        var doubleYinPbFrame = BuildFrame(
            JobId.Monk, loaded.Frozen.ActionCatalog, lunarPbGauge,
            playerPos: new Vector3(0f, 0f, 6.0f), // dodge so forecast doesn't mask plan logic
            statuses: [new(PlayerId, MonkJobFacts.PerfectBalanceStatus, PlayerId, 15_000, 3)]);
        loaded.Frozen.Update?.Invoke(doubleYinPbFrame, doubleYinLifecycle);
        Assert.Equal(JobActionPositional.None, planChannel.Current.GetStep(0).RequiredSide);
        Assert.Equal(JobActionPositional.None, planChannel.Current.GetStep(1).RequiredSide);
        Assert.Equal(JobActionPositional.None, planChannel.Current.GetStep(2).RequiredSide);

        var yangYinSettings = new Dictionary<string, SettingValue>(StringComparer.Ordinal)
        {
            ["opener-blitz"] = SettingValue.FromOptionKey("yang-yin"),
        };
        var yangYinLifecycle = new LifecycleContext(1, default, values: yangYinSettings);
        var solarPbFrame = BuildFrame(
            JobId.Monk, loaded.Frozen.ActionCatalog, coeurlFuryOne,
            playerPos: new Vector3(0f, 0f, 6.0f),
            statuses: [new(PlayerId, MonkJobFacts.PerfectBalanceStatus, PlayerId, 15_000, 3)]);
        loaded.Frozen.Update?.Invoke(solarPbFrame, yangYinLifecycle);
        Assert.True(
            planChannel.Current.GetStep(0).RequiredSide == JobActionPositional.Flank
            || planChannel.Current.GetStep(1).RequiredSide == JobActionPositional.Flank
            || planChannel.Current.GetStep(2).RequiredSide == JobActionPositional.Flank);

        // 4. 残血非首领小怪（5% HP）且震脚仅 1/2 层未临近溢层时，不浪费震脚充能。
        var dyingAddPbFrame = BuildFrame(
            JobId.Monk, loaded.Frozen.ActionCatalog, coeurlFuryOne,
            playerPos: new Vector3(0f, 0f, -2.5f),
            targetIsBoss: false,
            targetHp: 5_000,
            targetMaxHp: 100_000,
            statuses: [new(PlayerId, MonkJobFacts.RiddleOfFireStatus, PlayerId, 16_000, 1)],
            disabledActions: [MonkActions.Brotherhood.Key, MonkActions.RiddleOfFire.Key, MonkActions.RiddleOfWind.Key, MonkActions.Potion.Key, MonkActions.TrueNorth.Key],
            canSubmitGcd: false,
            canSubmitOgcd: true,
            gcdRemainingMs: 1_200,
            chargeOverrides: new Dictionary<ActionCatalogKey, byte> { [MonkActions.PerfectBalance.Key] = 1 },
            maxChargeOverrides: new Dictionary<ActionCatalogKey, byte> { [MonkActions.PerfectBalance.Key] = 2 },
            nextChargeOverrides: new Dictionary<ActionCatalogKey, long> { [MonkActions.PerfectBalance.Key] = 30_000 });
        loaded.Frozen.Update?.Invoke(dyingAddPbFrame, lifecycle);
        AssertNotAction(EvaluateLane(loaded.Frozen, ResolverLane.Ogcd, dyingAddPbFrame), MonkActions.PerfectBalance.Key);
    }

    [Fact]
    public void ViperManagedTrueNorthWeaveCongestedPlanReawakenContinuationAndStepSafeMaskFlip()
    {
        var planChannel = new StubPositionalPlanChannel();
        using var loaded = LoadAcr("ViperAI", "ViperAI.dll", planChannel);
        var lifecycle = new LifecycleContext(1, default);
        loaded.Frozen.Enter?.Invoke(lifecycle);

        // 1. 蝰蛇剑士声明自管自动真北。
        Assert.True(loaded.Frozen.ManagesAutoTrueNorth);

        StatusSnapshot[] healthyBuffs =
        [
            new(PlayerId, ViperJobFacts.HuntersInstinctStatus, PlayerId, 25_000, 1),
            new(PlayerId, ViperJobFacts.SwiftscaledStatus, PlayerId, 25_000, 1),
        ];

        // 2. 强碎灵蛇预演输出 BurstWeaveCongested + 次拍盘蛇 WeaveCongested；
        //    无强制追击时 EarlyWeaveNow 抢在蛇灵气前穿插真北，有猛袭之牙强制追击时严格先打追击不覆写。
        var viceReadyGauge = new JobGaugePayload(JobGaugeKind.Viper, 1, null)
        {
            Viper = new ViperGauge(0, 0, 0, ViperDreadCombo.None, ViperSerpentCombo.None),
        };
        var earlyFeedback = new MeleePositionalFeedback
        {
            TargetObjectId = BossId,
            Flags = MeleePositionalFeedbackFlags.IsAvailable,
            TrueNorthDirective = TrueNorthDirectiveMode.EarlyWeaveNow,
            SafeSectorsNowMask = PositionalSectorMask.Front,
            SafeSectorsAtNextPosMask = PositionalSectorMask.Front,
            SafeSectorsAtHorizonMask = PositionalSectorMask.Front,
        };
        var viceFrame = BuildFrame(
            JobId.Viper, loaded.Frozen.ActionCatalog, viceReadyGauge,
            playerPos: new Vector3(0f, 0f, 2.5f),
            statuses: healthyBuffs,
            disabledActions:
            [
                ViperActions.Reawaken.Key, ViperActions.UncoiledFury.Key, ViperActions.Potion.Key,
                ViperActions.TwinfangBite.Key, ViperActions.TwinbloodBite.Key,
                ViperActions.TwinfangThresh.Key, ViperActions.TwinbloodThresh.Key,
                ViperActions.UncoiledTwinfang.Key, ViperActions.UncoiledTwinblood.Key,
                ViperActions.DeathRattle.Key, ViperActions.LastLash.Key,
            ],
            canSubmitGcd: false,
            canSubmitOgcd: true,
            gcdRemainingMs: 1_800,
            worldHints: new WorldHints { IsAvailable = true, MeleePositional = earlyFeedback });
        loaded.Frozen.Update?.Invoke(viceFrame, lifecycle);
        Assert.True(planChannel.Current.BurstWeaveCongested);
        Assert.True(planChannel.Current.GetStep(1).IsWeaveCongested);
        Assert.True(planChannel.Current.GetStep(2).IsWeaveCongested);

        var earlyTn = EvaluateLane(loaded.Frozen, ResolverLane.Ogcd, viceFrame);
        Assert.Equal(ResolverOutcome.Execute, earlyTn.Outcome);
        Assert.Equal(ViperActions.TrueNorth.Key, earlyTn.Intent.ActionKey);

        var twinPriorityFrame = BuildFrame(
            JobId.Viper, loaded.Frozen.ActionCatalog,
            new JobGaugePayload(JobGaugeKind.Viper, 1, null)
            {
                Viper = new ViperGauge(0, 0, 0, ViperDreadCombo.HuntersCoil, ViperSerpentCombo.None),
            },
            playerPos: new Vector3(0f, 0f, 2.5f),
            statuses: [.. healthyBuffs, new(PlayerId, ViperJobFacts.HuntersVenomStatus, PlayerId, 20_000, 1)],
            disabledActions:
            [
                ViperActions.TwinfangThresh.Key, ViperActions.TwinbloodThresh.Key,
                ViperActions.UncoiledTwinfang.Key, ViperActions.UncoiledTwinblood.Key,
                ViperActions.DeathRattle.Key, ViperActions.LastLash.Key,
            ],
            canSubmitGcd: false,
            canSubmitOgcd: true,
            gcdRemainingMs: 1_800,
            worldHints: new WorldHints { IsAvailable = true, MeleePositional = earlyFeedback });
        loaded.Frozen.Update?.Invoke(twinPriorityFrame, lifecycle);
        var twinFirst = EvaluateLane(loaded.Frozen, ResolverLane.Ogcd, twinPriorityFrame);
        Assert.Equal(ResolverOutcome.Execute, twinFirst.Outcome);
        Assert.Equal(ViperActions.TwinfangBite.Key, twinFirst.Intent.ActionKey);

        // 3. 祖灵大蛇牙（AnguineTribute == 1）+ 持有猛袭牙连击：不发布空计划，Step[0]=None，Step[1]=Flank（Eta=2550ms）。
        var ouroborosGauge = new JobGaugePayload(JobGaugeKind.Viper, 1, null)
        {
            Viper = new ViperGauge(0, 0, 1, ViperDreadCombo.None, ViperSerpentCombo.None),
        };
        var ouroborosFrame = BuildFrame(
            JobId.Viper, loaded.Frozen.ActionCatalog, ouroborosGauge,
            playerPos: new Vector3(0f, 0f, -2.5f),
            combo: new ComboSnapshot(ViperActions.HuntersSting.CanonicalId, 20_000),
            statuses: [.. healthyBuffs, new(PlayerId, ViperJobFacts.ReawakenedStatus, PlayerId, 15_000, 1)]);
        loaded.Frozen.Update?.Invoke(ouroborosFrame, lifecycle);
        Assert.True(planChannel.Current.Count >= 2);
        Assert.Equal(JobActionPositional.None, planChannel.Current.GetStep(0).RequiredSide);
        Assert.Equal(JobActionPositional.Flank, planChannel.Current.GetStep(1).RequiredSide);
        Assert.Equal(2_550, planChannel.Current.GetStep(1).EtaMs);

        // 4. 飞蛇之尾后 raw GcdDurationMs=2975 仍归一化至 ~2125ms；无疾速时双盘蛇步长使用 3000ms。
        var postUncoiledFrame = BuildFrame(
            JobId.Viper, loaded.Frozen.ActionCatalog, viceReadyGauge,
            playerPos: new Vector3(0f, 0f, 6.0f),
            combo: new ComboSnapshot(ViperActions.SteelFangs.CanonicalId, 20_000),
            statuses: healthyBuffs,
            disabledActions: [ViperActions.Vicewinder.Key, ViperActions.Reawaken.Key, ViperActions.UncoiledFury.Key],
            gcdDurationMs: 2_975);
        loaded.Frozen.Update?.Invoke(postUncoiledFrame, lifecycle);
        var baseStepDelta = planChannel.Current.GetStep(1).EtaMs - planChannel.Current.GetStep(0).EtaMs;
        Assert.InRange(baseStepDelta, 2_000, 2_200);

        var unhastedCoilFrame = BuildFrame(
            JobId.Viper, loaded.Frozen.ActionCatalog,
            new JobGaugePayload(JobGaugeKind.Viper, 1, null)
            {
                Viper = new ViperGauge(0, 0, 0, ViperDreadCombo.Dreadwinder, ViperSerpentCombo.None),
            },
            playerPos: new Vector3(0f, 0f, 6.0f),
            statuses: [],
            gcdDurationMs: 2_500);
        loaded.Frozen.Update?.Invoke(unhastedCoilFrame, lifecycle);
        Assert.Equal(3_000, planChannel.Current.GetStep(1).EtaMs - planChannel.Current.GetStep(0).EtaMs);

        // 5. Dreadwinder 双 buff 健康且 Step[0] 双侧安全但 StepSafeMask 显示 Step[1](侧) 将封锁：主动翻转先打猛袭盘蛇(侧)。
        var dreadFlipFrame = BuildFrame(
            JobId.Viper, loaded.Frozen.ActionCatalog,
            new JobGaugePayload(JobGaugeKind.Viper, 1, null)
            {
                Viper = new ViperGauge(0, 0, 0, ViperDreadCombo.Dreadwinder, ViperSerpentCombo.None),
            },
            playerPos: new Vector3(0f, 0f, -2.5f),
            statuses: healthyBuffs,
            disabledActions: [ViperActions.TwinfangBite.Key, ViperActions.TwinbloodBite.Key, ViperActions.UncoiledTwinfang.Key, ViperActions.UncoiledTwinblood.Key, ViperActions.DeathRattle.Key, ViperActions.LastLash.Key, ViperActions.TwinfangThresh.Key, ViperActions.TwinbloodThresh.Key],
            worldHints: new WorldHints
            {
                IsAvailable = true,
                MeleePositional = new MeleePositionalFeedback
                {
                    TargetObjectId = BossId,
                    Flags = MeleePositionalFeedbackFlags.IsAvailable,
                    SafeSectorsNowMask = PositionalSectorMask.Rear | PositionalSectorMask.Flank,
                    SafeSectorsAtNextPosMask = PositionalSectorMask.Rear | PositionalSectorMask.Flank,
                    StepSafeMask = 0b0000_0001, // Step[0] safe, Step[1] unsafe
                },
            });
        loaded.Frozen.Update?.Invoke(dreadFlipFrame, lifecycle);
        var flippedCoil = EvaluateLane(loaded.Frozen, ResolverLane.Gcd, dreadFlipFrame);
        Assert.Equal(ResolverOutcome.Execute, flippedCoil.Outcome);
        Assert.Equal(ViperActions.HuntersCoil.Key, flippedCoil.Intent.ActionKey);

        // 6. 持有即将过期的二段猛袭牙连击（8s）且祖灵非紧急时，先补完侧击终结技再开祖灵；连击充裕（25s）时直接开祖灵。
        var expiringComboFrame = BuildFrame(
            JobId.Viper, loaded.Frozen.ActionCatalog,
            new JobGaugePayload(JobGaugeKind.Viper, 1, null)
            {
                Viper = new ViperGauge(0, 50, 0, ViperDreadCombo.None, ViperSerpentCombo.None),
            },
            playerPos: new Vector3(0f, 0f, -2.5f),
            combo: new ComboSnapshot(ViperActions.HuntersSting.CanonicalId, 8_000),
            statuses: healthyBuffs,
            disabledActions: [ViperActions.Vicewinder.Key, ViperActions.UncoiledFury.Key, ViperActions.SerpentsIre.Key, ViperActions.TwinfangBite.Key, ViperActions.TwinbloodBite.Key, ViperActions.UncoiledTwinfang.Key, ViperActions.UncoiledTwinblood.Key, ViperActions.DeathRattle.Key, ViperActions.LastLash.Key, ViperActions.TwinfangThresh.Key, ViperActions.TwinbloodThresh.Key]);
        loaded.Frozen.Update?.Invoke(expiringComboFrame, lifecycle);
        var finishFirstGcd = EvaluateLane(loaded.Frozen, ResolverLane.Gcd, expiringComboFrame);
        Assert.Equal(ResolverOutcome.Execute, finishFirstGcd.Outcome);
        Assert.Equal(ViperActions.FlankstingStrike.Key, finishFirstGcd.Intent.ActionKey);

        var ampleComboFrame = expiringComboFrame with
        {
            Player = expiringComboFrame.Player with
            {
                Combo = new ComboSnapshot(ViperActions.HuntersSting.CanonicalId, 25_000),
            },
        };
        loaded.Frozen.Update?.Invoke(ampleComboFrame, lifecycle);
        var directReawakenGcd = EvaluateLane(loaded.Frozen, ResolverLane.Gcd, ampleComboFrame);
        Assert.Equal(ResolverOutcome.Execute, directReawakenGcd.Outcome);
        Assert.Equal(ViperActions.Reawaken.Key, directReawakenGcd.Intent.ActionKey);

        // 7. 团本/讨伐残血非首领小怪（5% HP）：不开启祖灵降临，单目标不交蛇灵气。
        var dyingAddVprFrame = BuildFrame(
            JobId.Viper, loaded.Frozen.ActionCatalog,
            new JobGaugePayload(JobGaugeKind.Viper, 1, null)
            {
                Viper = new ViperGauge(0, 50, 0, ViperDreadCombo.None, ViperSerpentCombo.None),
            },
            playerPos: new Vector3(0f, 0f, -2.5f),
            targetIsBoss: false,
            targetHp: 5_000,
            targetMaxHp: 100_000,
            statuses: healthyBuffs,
            disabledActions: [ViperActions.Vicewinder.Key, ViperActions.UncoiledFury.Key, ViperActions.TwinfangBite.Key, ViperActions.TwinbloodBite.Key, ViperActions.UncoiledTwinfang.Key, ViperActions.UncoiledTwinblood.Key, ViperActions.DeathRattle.Key, ViperActions.LastLash.Key, ViperActions.TwinfangThresh.Key, ViperActions.TwinbloodThresh.Key]);
        loaded.Frozen.Update?.Invoke(dyingAddVprFrame, lifecycle);
        AssertNotAction(EvaluateLane(loaded.Frozen, ResolverLane.Gcd, dyingAddVprFrame), ViperActions.Reawaken.Key);

        var dyingAddVprOgcdFrame = dyingAddVprFrame with
        {
            ExecutionWindow = dyingAddVprFrame.ExecutionWindow with
            {
                CanSubmitGcd = false,
                CanSubmitOgcd = true,
                RemainingWeaveCapacity = 2,
                GcdRemainingMs = 1_500,
            },
        };
        AssertNotAction(EvaluateLane(loaded.Frozen, ResolverLane.Ogcd, dyingAddVprOgcdFrame), ViperActions.SerpentsIre.Key);
    }

    private static void AssertNotAction(ResolverResult result, ActionCatalogKey forbiddenKey)
    {
        if (result.Outcome == ResolverOutcome.Execute)
            Assert.NotEqual(forbiddenKey, result.Intent.ActionKey);
    }

    private static CombatFrame BuildFrame(
        JobId job,
        ActionCatalog catalog,
        JobGaugePayload gauge,
        Vector3 playerPos,
        long sampledAtMs = 5_000,
        ComboSnapshot? combo = null,
        StatusSnapshot[]? statuses = null,
        ActionCatalogKey[]? disabledActions = null,
        bool canSubmitGcd = true,
        bool canSubmitOgcd = false,
        long gcdRemainingMs = 0,
        long gcdDurationMs = 2_500,
        WorldHints worldHints = default,
        bool targetIsBoss = true,
        uint targetHp = 10_000_000,
        uint targetMaxHp = 10_000_000,
        EntitySnapshot[]? extraEntities = null,
        PartyMemberSnapshot[]? extraPartyMembers = null,
        ExecutionHistoryEntry[]? executionHistoryEntries = null,
        IReadOnlyDictionary<ActionCatalogKey, byte>? chargeOverrides = null,
        IReadOnlyDictionary<ActionCatalogKey, byte>? maxChargeOverrides = null,
        IReadOnlyDictionary<ActionCatalogKey, long>? nextChargeOverrides = null)
    {
        var harness = new HeadlessCombatHarness { NowMs = sampledAtMs };
        harness.Player = new PlayerSnapshot(
            PlayerId, job, 100, playerPos, 0f, 100_000, 100_000, 10_000, 10_000,
            IsMoving: false, IsCasting: false, CastActionId: null, CastRemainingMs: null,
            IsDead: false, InCombat: true, CurrentTargetObjectId: BossId)
        {
            HitboxRadiusYalms = 0.5f,
            Combo = combo,
        };
        harness.CurrentTarget = new CurrentTargetSnapshot(BossId);
        harness.Encounter = new EncounterSnapshot(
            true, sampledAtMs, null, 1200, 1, DutyState.InProgress, 1, false, true, false, 100)
        {
            DutyMode = CombatDutyMode.HighEnd,
            IsHighEndDuty = true,
            InBossBattle = true,
        };
        harness.Entities.Clear();
        harness.Entities.Add(new EntitySnapshot(
            BossId, (uint)BossId, CombatEntityCategory.Hostile, Vector3.Zero, 1.0f, 0f,
            false, false, null, null,
            IsTargetable: true, IsHostile: true, IsDead: false, InCombat: true,
            targetHp, targetMaxHp, 0, 0, null)
        {
            IsBoss = targetIsBoss,
            IsDummy = false,
            IsOmnidirectional = false,
        });
        if (extraEntities is not null)
        {
            for (var i = 0; i < extraEntities.Length; i++)
                harness.Entities.Add(extraEntities[i]);
        }

        harness.Party.Clear();
        harness.Party.Add(new PartyMemberSnapshot(1, PlayerId, job, 100, 100_000, 100_000, 10_000, 10_000, false)
        {
            PositionYalms = playerPos,
            HitboxRadiusYalms = 0.5f,
            IsTargetable = true,
        });
        if (extraPartyMembers is not null)
        {
            for (var i = 0; i < extraPartyMembers.Length; i++)
                harness.Party.Add(extraPartyMembers[i]);
        }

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
            var defaultCharges = entry.Key.Value == "true-north" ? (byte)2 : (byte)1;
            var charges = chargeOverrides is not null && chargeOverrides.TryGetValue(entry.Key, out var c)
                ? c
                : (isDisabled ? (byte)0 : defaultCharges);
            var maxCharges = maxChargeOverrides is not null && maxChargeOverrides.TryGetValue(entry.Key, out var mc)
                ? mc
                : defaultCharges;
            var nextChargeMs = nextChargeOverrides is not null && nextChargeOverrides.TryGetValue(entry.Key, out var nc)
                ? nc
                : (isDisabled ? 60_000L : 0L);

            states[i] = states[i] with
            {
                ResolvedId = entry.CanonicalId,
                IsUnlocked = true,
                IsUsable = !isDisabled,
                IsOffCooldown = !isDisabled,
                CooldownRemainingMs = isDisabled ? 60_000 : 0,
                CurrentCharges = charges,
                MaximumCharges = maxCharges,
                NextChargeRemainingMs = nextChargeMs,
                CastTimeMs = 0,
                NativeAcceptedTargetObjectId = null,
            };
        }

        var enemyListEntries = new EnemyListEntry[1 + (extraEntities?.Length ?? 0)];
        enemyListEntries[0] = new EnemyListEntry(BossId, 100);
        if (extraEntities is not null)
        {
            for (var i = 0; i < extraEntities.Length; i++)
                enemyListEntries[i + 1] = new EnemyListEntry(extraEntities[i].ObjectId, 50);
        }

        return captured with
        {
            EnemyList = new EnemyListSnapshot(Availability.Available, enemyListEntries),
            ActionStates = states,
            Statuses = statuses ?? [],
            StatusIndex = default,
            JobGauge = gauge,
            AutoTrueNorthEnabled = true,
            AoeDisabled = false,
            ExecutionHistory = executionHistoryEntries is { Length: > 0 }
                ? new ExecutionHistory(executionHistoryEntries)
                : captured.ExecutionHistory,
            WorldHints = worldHints,
            ExecutionWindow = captured.ExecutionWindow with
            {
                CanSubmitGcd = canSubmitGcd,
                CanSubmitOgcd = canSubmitOgcd,
                RemainingWeaveCapacity = canSubmitOgcd ? 2 : 0,
                GcdRemainingMs = gcdRemainingMs,
                GcdDurationMs = gcdDurationMs,
                WeaveLockBudgetMs = 700,
                EstimatedLatencyMs = 50,
                SafetyMarginMs = 50,
            },
        };
    }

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

    private static LoadedAcr LoadAcr(string folder, string assemblyName, IMeleePositionalPlanChannel? planChannel = null)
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
            if (package is ICombatRoutinePackageHost hostAware && planChannel is not null)
                hostAware.Start(new StubHostAbilities(planChannel));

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

    /// <summary>单测近战前瞻身位计划通道替身。</summary>
    private sealed class StubPositionalPlanChannel : IMeleePositionalPlanChannel
    {
        public MeleePositionalPlan Current { get; private set; }

        public void Publish(in MeleePositionalPlan plan) => Current = plan;

        public void Clear() => Current = MeleePositionalPlan.None;
    }

    /// <summary>向 ACR 包注入身位计划通道的轻量宿主能力替身。</summary>
    private sealed class StubHostAbilities(IMeleePositionalPlanChannel channel) : ICombatRoutineHostAbilities
    {
        public ICombatRoutineHostServices Services { get; } = new StubHostServices(channel);
        public IChatCommandHost Commands => throw new NotSupportedException();
        public IInterPluginHost Ipc => throw new NotSupportedException();
        public IGameChatHost Chat => throw new NotSupportedException();
        public IGameLogHost Log => throw new NotSupportedException();
    }

    /// <summary>按类型返回近战身位计划通道的服务定位替身。</summary>
    private sealed class StubHostServices(IMeleePositionalPlanChannel channel) : ICombatRoutineHostServices
    {
        public T? Get<T>() where T : class => typeof(T) == typeof(IMeleePositionalPlanChannel) ? channel as T : null;
        public object? Get(Type serviceType) => serviceType == typeof(IMeleePositionalPlanChannel) ? channel : null;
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
