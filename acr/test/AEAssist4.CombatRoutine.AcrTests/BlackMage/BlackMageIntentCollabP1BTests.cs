using System.Numerics;
using System.Reflection;
using System.Runtime.Loader;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Jobs.BlackMage;
using AEAssist4.Simulator.Mocks;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests;

/// <summary>
/// 黑魔法师 P1-B 双向协作协议测试：
/// 覆盖 <see cref="MovementPlanIntent"/> 目标可选中感知预算、跨上天被动回复扣减、
/// 无有效目标瞬发屏蔽、k=2..3 滑步链调度、连续位移瞬发承诺与热路径 0 B 堆分配。
/// </summary>
public sealed class BlackMageIntentCollabP1BTests
{
    private const string PackageFolder = "BlackMageAI";
    private const string PackageAssembly = "BlackMageAI.dll";
    private const ulong DummyId = 10;
    private const ulong AllyId = 20;

    [Fact]
    public void OverlapsUntargetableSegment_SetsZeroInstantReserve()
    {
        var blm = LoadBlackMageReflective();
        var channel = new RecordingCommitmentChannel();
        var policy = blm.CreatePolicy(null, channel);
        var gauge = new BlackMageGauge(
            PolyglotStacks: 1,
            UmbralIceStacks: 0,
            AstralFireStacks: 3,
            UmbralHearts: 2,
            AstralSoulStacks: 2,
            EnochianRemainingMs: 12_000,
            IsParadoxActive: false,
            InUmbralIce: false,
            InAstralFire: true,
            IsEnochianActive: true);

        var plan = MovementPlanIntent.Create(
            nextUntargetableInMs: 0,
            nextUntargetableDurationMs: 25_000,
            horizonMs: 30_000,
            targetabilityFlags: TargetabilityFlags.HasValidTarget | TargetabilityFlags.UntargetableSoon,
            intentFlags: MovementIntentFlags.IsAvailable,
            segments:
            [
                new MovementSegment
                {
                    StartEarliestMs = 500,
                    DeadlineMs = 15_000,
                    DistanceYalms = 24f,
                    MaxSingleStopMs = 0,
                    Probability = 1.0f,
                    Flags = MovementSegmentFlags.OverlapsUntargetable | MovementSegmentFlags.ContinuousRequired,
                },
            ]);

        var frame = BuildFrame(
            gauge,
            mp: 10_000,
            statuses: [],
            worldHints: new WorldHints
            {
                IsAvailable = true,
                IsPositionSafe = true,
                CasterMobility = new CasterMobilityHints
                {
                    Flags = CasterMobilityFlags.IsAvailable | CasterMobilityFlags.HasStochasticPrior,
                    Regime = CasterMovementRegime.TurretHold,
                    StochasticMoveProb = 0.9f,
                    StochasticMoveDemandCvarGcds = 4.0f,
                    ExpectedInstantDemandMeanGcds = 3.0f,
                },
                MovementPlan = plan,
            });

        blm.InvokeObserve(policy, frame);
        var lease = blm.GetProperty(blm.CaptureSnapshot(blm.GetTracker(policy), frame), "TurretLease")!;
        Assert.Equal(0, blm.GetIntProp(lease, "CachedInstantFloor"));
        Assert.Equal(0, blm.GetIntProp(lease, "CachedPolyFloor"));
        Assert.False(blm.GetBoolProp(lease, "ReserveBlocksGreedySwift"));
        Assert.False(blm.GetBoolProp(lease, "ReserveBlocksGreedyTriple"));
        Assert.True(blm.GetBoolProp(lease, "PlanAllDowntime"));
    }

    [Fact]
    public void PostDowntimeSegment_SubtractsPassiveCdAndPolyglotRegenAcrossDowntime()
    {
        var blm = LoadBlackMageReflective();
        var channel = new RecordingCommitmentChannel();
        var policy = blm.CreatePolicy(null, channel);
        var gauge = new BlackMageGauge(
            PolyglotStacks: 0,
            UmbralIceStacks: 3,
            AstralFireStacks: 0,
            UmbralHearts: 3,
            AstralSoulStacks: 0,
            EnochianRemainingMs: 28_000,
            IsParadoxActive: false,
            InUmbralIce: true,
            InAstralFire: false,
            IsEnochianActive: true);

        // 上天 45s：保星极/灵极状态可回复 1.5 通晓；即刻 40s CD 回满 1 发；三连 60s CD 未满（差 15s）不计。
        // 上天后连续位移 60y（10s / 2.5s = 4 GCD 需求），扣除 1.5 + 1.0 = 2.5 -> 净需求 ceil(1.5) = 2 GCD。
        var plan = MovementPlanIntent.Create(
            nextUntargetableInMs: 2_000,
            nextUntargetableDurationMs: 45_000,
            horizonMs: 60_000,
            targetabilityFlags: TargetabilityFlags.HasValidTarget | TargetabilityFlags.UntargetableSoon,
            intentFlags: MovementIntentFlags.IsAvailable,
            segments:
            [
                new MovementSegment
                {
                    StartEarliestMs = 47_500,
                    DeadlineMs = 58_000,
                    DistanceYalms = 60f,
                    MaxSingleStopMs = 0,
                    Probability = 1.0f,
                    Flags = MovementSegmentFlags.ContinuousRequired,
                },
            ]);

        var frame = BuildFrame(
            gauge,
            mp: 10_000,
            statuses: [],
            worldHints: new WorldHints
            {
                IsAvailable = true,
                IsPositionSafe = true,
                MovementPlan = plan,
            },
            gcdDurationMs: 2_500,
            actionOverride: state =>
            {
                if (state.ActionKey == BlackMageActions.Swiftcast.Key)
                    return state with { IsUsable = false, IsOffCooldown = false, CooldownDurationMs = 40_000, CooldownRemainingMs = 40_000 };
                if (state.ActionKey == BlackMageActions.Triplecast.Key)
                    return state with { CurrentCharges = 0, MaximumCharges = 2, IsUsable = false, IsOffCooldown = false, CooldownDurationMs = 60_000, CooldownRemainingMs = 60_000, NextChargeRemainingMs = 60_000 };
                return state;
            });

        blm.InvokeObserve(policy, frame);
        var lease = blm.GetProperty(blm.CaptureSnapshot(blm.GetTracker(policy), frame), "TurretLease")!;
        Assert.Equal(2, blm.GetIntProp(lease, "CachedInstantFloor"));

        // 对照组：若未保持元素（IsEnochianActive = false），通晓无回复，只剩即刻 1.0 -> 净需求 ceil(3.0) = 3 GCD。
        var noAspectGauge = gauge with { IsEnochianActive = false, InUmbralIce = false, UmbralIceStacks = 0 };
        var noAspectFrame = BuildFrame(
            noAspectGauge,
            mp: 10_000,
            statuses: [],
            worldHints: frame.WorldHints,
            gcdDurationMs: 2_500,
            actionOverride: state =>
            {
                if (state.ActionKey == BlackMageActions.Swiftcast.Key)
                    return state with { IsUsable = false, IsOffCooldown = false, CooldownDurationMs = 40_000, CooldownRemainingMs = 40_000 };
                if (state.ActionKey == BlackMageActions.Triplecast.Key)
                    return state with { CurrentCharges = 0, MaximumCharges = 2, IsUsable = false, IsOffCooldown = false, CooldownDurationMs = 60_000, CooldownRemainingMs = 60_000, NextChargeRemainingMs = 60_000 };
                return state;
            });
        var noAspectPolicy = blm.CreatePolicy(null, new RecordingCommitmentChannel());
        blm.InvokeObserve(noAspectPolicy, noAspectFrame);
        var noAspectLease = blm.GetProperty(blm.CaptureSnapshot(blm.GetTracker(noAspectPolicy), noAspectFrame), "TurretLease")!;
        Assert.Equal(3, blm.GetIntProp(noAspectLease, "CachedInstantFloor"));
    }

    [Fact]
    public void NoValidTarget_MasksTargetRequiringInstantsFromCommitment()
    {
        var blm = LoadBlackMageReflective();
        var channel = new RecordingCommitmentChannel();
        var policy = blm.CreatePolicy(null, channel);
        var gauge = new BlackMageGauge(
            PolyglotStacks: 3,
            UmbralIceStacks: 0,
            AstralFireStacks: 3,
            UmbralHearts: 0,
            AstralSoulStacks: 6,
            EnochianRemainingMs: 12_000,
            IsParadoxActive: true,
            InUmbralIce: false,
            InAstralFire: true,
            IsEnochianActive: true);
        var statuses = new[]
        {
            new StatusSnapshot(1, BlackMageJobFacts.FirestarterStatus, 1, 20_000, 0),
            new StatusSnapshot(1, BlackMageJobFacts.ThunderheadStatus, 1, 20_000, 0),
        };

        // 1. 有有效目标：3 通晓 + 1 悖论 + 1 火苗 + 1 雷 + 1 绝望 = 7；三连(0 充能) + 即刻(CD) = 0 -> 共 7。
        var validTargetFrame = BuildFrame(
            gauge,
            mp: 800,
            statuses: statuses,
            worldHints: new WorldHints
            {
                IsAvailable = true,
                MovementPlan = new MovementPlanIntent
                {
                    IntentFlags = MovementIntentFlags.IsAvailable,
                    TargetabilityFlags = TargetabilityFlags.HasValidTarget,
                    HorizonMs = 15_000,
                },
            },
            actionOverride: state =>
            {
                if (state.ActionKey == BlackMageActions.Swiftcast.Key)
                    return state with { IsUsable = false, IsOffCooldown = false, CooldownDurationMs = 40_000, CooldownRemainingMs = 30_000 };
                if (state.ActionKey == BlackMageActions.Triplecast.Key)
                    return state with { CurrentCharges = 0, MaximumCharges = 2, IsUsable = false, IsOffCooldown = false, CooldownDurationMs = 60_000, CooldownRemainingMs = 30_000 };
                return state;
            });

        blm.InvokeObserve(policy, validTargetFrame);
        Assert.True(channel.TryGetLatest(validTargetFrame.Header.SampledAtMs, out var withTarget));
        Assert.Equal((byte)7, withTarget.AvailableInstantGcds);

        // 2. 无有效目标：屏蔽异言/悖论/火苗/雷/绝望 -> AvailableInstantGcds == 0 且对应摘要位全清零。
        var noTargetFrame = validTargetFrame with
        {
            WorldHints = validTargetFrame.WorldHints with
            {
                MovementPlan = new MovementPlanIntent
                {
                    IntentFlags = MovementIntentFlags.IsAvailable,
                    TargetabilityFlags = TargetabilityFlags.CurrentlyUntargetable,
                    HorizonMs = 15_000,
                },
            },
        };

        blm.InvokeObserve(policy, noTargetFrame);
        Assert.True(channel.TryGetLatest(noTargetFrame.Header.SampledAtMs, out var withoutTarget));
        Assert.Equal((byte)0, withoutTarget.AvailableInstantGcds);
        Assert.Equal((byte)0, withoutTarget.InstantGcdBreakdown);
    }

    [Fact]
    public void NonUrgentMediumDistanceSegment_SchedulesSlidecastChainWithoutBurningInstants()
    {
        var blm = LoadBlackMageReflective();
        var channel = new RecordingCommitmentChannel();
        var policy = blm.CreatePolicy(null, channel);
        var gauge = new BlackMageGauge(
            PolyglotStacks: 1,
            UmbralIceStacks: 0,
            AstralFireStacks: 3,
            UmbralHearts: 2,
            AstralSoulStacks: 2,
            EnochianRemainingMs: 12_000,
            IsParadoxActive: false,
            InUmbralIce: false,
            InAstralFire: true,
            IsEnochianActive: true);

        // 12y / 6y/s = 2000ms，MaxSingleStopMs = 1600ms >= 1550ms(F4 2000 - 450)；
        // gcd=2500ms 时每发 F4 免费移动 950ms -> k = ceil(2000/950) = 3，零瞬发消耗。
        var plan = MovementPlanIntent.Create(
            nextUntargetableInMs: -1,
            nextUntargetableDurationMs: 0,
            horizonMs: 15_000,
            targetabilityFlags: TargetabilityFlags.HasValidTarget,
            intentFlags: MovementIntentFlags.IsAvailable,
            segments:
            [
                new MovementSegment
                {
                    StartEarliestMs = 0,
                    DeadlineMs = 10_000,
                    DistanceYalms = 12f,
                    MaxSingleStopMs = 1_600,
                    Probability = 1.0f,
                    Flags = MovementSegmentFlags.None,
                },
            ]);

        var frame = BuildFrame(
            gauge,
            mp: 10_000,
            statuses: [],
            worldHints: new WorldHints
            {
                IsAvailable = true,
                IsPositionSafe = true,
                MovementPlan = plan,
            },
            gcdDurationMs: 2_500);

        blm.InvokeObserve(policy, frame);
        var lease = blm.GetProperty(blm.CaptureSnapshot(blm.GetTracker(policy), frame), "TurretLease")!;
        Assert.Equal(0, blm.GetIntProp(lease, "CachedInstantFloor"));
        Assert.True(blm.GetBoolProp(lease, "PlanUsesSlidecastChain"));
        var chainK = blm.GetByteProp(lease, "PlanSlidecastChainK");
        Assert.InRange(chainK, (byte)2, (byte)3);

        Assert.True(channel.TryGetLatest(frame.Header.SampledAtMs, out var commitment));
        Assert.True(commitment.IsValid);
        Assert.True(commitment.RequestSlidecastAdvance);
        Assert.True(commitment.NeedStopBeforeNextCast);
        Assert.Equal(2_000, commitment.PlannedNextCastMs);
        Assert.Equal(60, commitment.StopFlushMarginMs);
    }

    [Fact]
    public void ContinuousRequiredSegment_CommitsInstantGcdWithoutStop()
    {
        var blm = LoadBlackMageReflective();
        var channel = new RecordingCommitmentChannel();
        var policy = blm.CreatePolicy(null, channel);
        var gauge = new BlackMageGauge(
            PolyglotStacks: 2,
            UmbralIceStacks: 0,
            AstralFireStacks: 3,
            UmbralHearts: 2,
            AstralSoulStacks: 2,
            EnochianRemainingMs: 12_000,
            IsParadoxActive: false,
            InUmbralIce: false,
            InAstralFire: true,
            IsEnochianActive: true);

        var plan = MovementPlanIntent.Create(
            nextUntargetableInMs: -1,
            nextUntargetableDurationMs: 0,
            horizonMs: 15_000,
            targetabilityFlags: TargetabilityFlags.HasValidTarget,
            intentFlags: MovementIntentFlags.IsAvailable,
            segments:
            [
                new MovementSegment
                {
                    StartEarliestMs = 0,
                    DeadlineMs = 6_000,
                    DistanceYalms = 18f,
                    MaxSingleStopMs = 0,
                    Probability = 1.0f,
                    Flags = MovementSegmentFlags.ContinuousRequired,
                },
            ]);

        var frame = BuildFrame(
            gauge,
            mp: 10_000,
            statuses: [],
            worldHints: new WorldHints
            {
                IsAvailable = true,
                IsPositionSafe = true,
                MovementPlan = plan,
            },
            gcdDurationMs: 2_500);

        blm.InvokeObserve(policy, frame);
        Assert.True(channel.TryGetLatest(frame.Header.SampledAtMs, out var commitment));
        Assert.True(commitment.IsValid);
        Assert.Equal(0, commitment.PlannedNextCastMs);
        Assert.False(commitment.NeedStopBeforeNextCast);
        Assert.False(commitment.RequestSlidecastAdvance);
    }

    [Fact]
    public void Stage0ContinuousFlag_WithPlannedInstantPhysicalSlack_StabilizesWithoutOscillation()
    {
        var blm = LoadBlackMageReflective();
        var channel = new RecordingCommitmentChannel();
        var policy = blm.CreatePolicy(null, channel);
        var gauge = new BlackMageGauge(
            PolyglotStacks: 2,
            UmbralIceStacks: 0,
            AstralFireStacks: 3,
            UmbralHearts: 2,
            AstralSoulStacks: 2,
            EnochianRemainingMs: 12_000,
            IsParadoxActive: false,
            InUmbralIce: false,
            InAstralFire: true,
            IsEnochianActive: true);

        var plan = MovementPlanIntent.Create(
            nextUntargetableInMs: -1,
            nextUntargetableDurationMs: 0,
            horizonMs: 15_000,
            targetabilityFlags: TargetabilityFlags.HasValidTarget,
            intentFlags: MovementIntentFlags.IsAvailable,
            segments:
            [
                new MovementSegment
                {
                    StartEarliestMs = 0,
                    DeadlineMs = 4_350,
                    DistanceYalms = 8.5f,
                    MaxSingleStopMs = 0,
                    Probability = 1.0f,
                    Flags = MovementSegmentFlags.ContinuousRequired,
                },
            ]);

        // 1. PlannedInstant 且物理余量充足（4350 - ceil(8.5/6*1000) - 350 = 2583ms >= 1550ms）-> 允许滑步链，避免 PlannedInstant/TurretHold 90Hz 振荡。
        var framePlannedInstant = BuildFrame(
            gauge,
            mp: 10_000,
            statuses: [],
            worldHints: new WorldHints
            {
                IsAvailable = true,
                IsPositionSafe = true,
                MovementPlan = plan,
                CasterMobility = new CasterMobilityHints
                {
                    Flags = CasterMobilityFlags.IsAvailable,
                    Regime = CasterMovementRegime.PlannedInstant,
                },
            },
            gcdDurationMs: 2_500);

        blm.InvokeObserve(policy, framePlannedInstant);
        Assert.True(channel.TryGetLatest(framePlannedInstant.Header.SampledAtMs, out var stabilized));
        Assert.True(stabilized.IsValid);
        Assert.Equal(2_000, stabilized.PlannedNextCastMs);
        Assert.True(stabilized.RequestSlidecastAdvance);

        // 2. Regime = EmergencyBreak -> 必须严格保持 PlannedNextCastMs == 0。
        var frameEmergency = framePlannedInstant with
        {
            WorldHints = framePlannedInstant.WorldHints with
            {
                CasterMobility = new CasterMobilityHints
                {
                    Flags = CasterMobilityFlags.IsAvailable,
                    Regime = CasterMovementRegime.EmergencyBreak,
                },
            },
        };
        var escapeChannel = new RecordingCommitmentChannel();
        var escapePolicy = blm.CreatePolicy(null, escapeChannel);
        blm.InvokeObserve(escapePolicy, frameEmergency);
        Assert.True(escapeChannel.TryGetLatest(frameEmergency.Header.SampledAtMs, out var escapeCommit));
        Assert.Equal(0, escapeCommit.PlannedNextCastMs);

        // 3. RequiresSprint == true -> 必须严格保持 PlannedNextCastMs == 0。
        var sprintPlan = MovementPlanIntent.Create(
            nextUntargetableInMs: -1,
            nextUntargetableDurationMs: 0,
            horizonMs: 15_000,
            targetabilityFlags: TargetabilityFlags.HasValidTarget,
            intentFlags: MovementIntentFlags.IsAvailable,
            segments:
            [
                new MovementSegment
                {
                    StartEarliestMs = 0,
                    DeadlineMs = 4_350,
                    DistanceYalms = 8.5f,
                    MaxSingleStopMs = 0,
                    Probability = 1.0f,
                    Flags = MovementSegmentFlags.ContinuousRequired | MovementSegmentFlags.RequiresSprint,
                },
            ]);
        var frameSprint = framePlannedInstant with
        {
            WorldHints = framePlannedInstant.WorldHints with { MovementPlan = sprintPlan },
        };
        var sprintChannel = new RecordingCommitmentChannel();
        var sprintPolicy = blm.CreatePolicy(null, sprintChannel);
        blm.InvokeObserve(sprintPolicy, frameSprint);
        Assert.True(sprintChannel.TryGetLatest(frameSprint.Header.SampledAtMs, out var sprintCommit));
        Assert.Equal(0, sprintCommit.PlannedNextCastMs);
    }

    [Fact]
    public void GcdOgcdAndCommitmentPublishing_AllocateZeroBytes()
    {
        var blm = LoadBlackMageReflective();
        var channel = new RecordingCommitmentChannel();
        var policy = blm.CreatePolicy(null, channel);
        var gauge = new BlackMageGauge(
            PolyglotStacks: 1,
            UmbralIceStacks: 0,
            AstralFireStacks: 3,
            UmbralHearts: 2,
            AstralSoulStacks: 2,
            EnochianRemainingMs: 12_000,
            IsParadoxActive: false,
            InUmbralIce: false,
            InAstralFire: true,
            IsEnochianActive: true);

        var plan = MovementPlanIntent.Create(
            nextUntargetableInMs: 25_000,
            nextUntargetableDurationMs: 10_000,
            horizonMs: 40_000,
            targetabilityFlags: TargetabilityFlags.HasValidTarget | TargetabilityFlags.UntargetableSoon,
            intentFlags: MovementIntentFlags.IsAvailable,
            segments:
            [
                new MovementSegment
                {
                    StartEarliestMs = 500,
                    DeadlineMs = 10_000,
                    DistanceYalms = 12f,
                    MaxSingleStopMs = 1_600,
                    Probability = 1.0f,
                    Flags = MovementSegmentFlags.None,
                },
            ]);

        var frame = BuildFrame(
            gauge,
            mp: 10_000,
            statuses: [new StatusSnapshot(1, BlackMageJobFacts.LeyLinesStatus, 1, 15_000, 0)],
            worldHints: new WorldHints
            {
                IsAvailable = true,
                IsPositionSafe = true,
                MovementPlan = plan,
            },
            gcdDurationMs: 2_500);

        ICombatFrame boxedFrame = frame;
        var gcdFn = blm.BindGcd(policy);
        var ogcdFn = blm.BindOgcd(policy);

        // 预热 JIT 与单帧缓存。
        for (var i = 0; i < 64; i++)
        {
            blm.InvokeObserve(policy, boxedFrame);
            gcdFn(boxedFrame, null);
            ogcdFn(boxedFrame, null);
        }

        var before = GC.GetAllocatedBytesForCurrentThread();
        for (var i = 0; i < 1_000; i++)
        {
            gcdFn(boxedFrame, null);
            ogcdFn(boxedFrame, null);
        }
        var allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        Assert.Equal(0L, allocated);
        Assert.True(channel.PublishCount >= 2_000);
    }

    private static CombatFrame BuildFrame(
        BlackMageGauge gauge,
        uint mp,
        StatusSnapshot[] statuses,
        WorldHints worldHints,
        long? gcdDurationMs = 2_380,
        Func<ActionStateSnapshot, ActionStateSnapshot>? actionOverride = null)
    {
        var harness = new HeadlessCombatHarness { NowMs = 5_000 };
        harness.Player = new PlayerSnapshot(
            1, JobId.BlackMage, 100, Vector3.Zero, 0f, 100_000, 100_000, mp, 10_000,
            IsMoving: false, IsCasting: false, CastActionId: null, CastRemainingMs: null,
            IsDead: false, InCombat: true, CurrentTargetObjectId: DummyId)
        {
            HitboxRadiusYalms = 0.5f,
        };
        harness.CurrentTarget = new CurrentTargetSnapshot(DummyId);
        harness.Gauge = new(JobGaugeKind.BlackMage, 1, null) { BlackMage = gauge };
        harness.Encounter = new EncounterSnapshot(true, 5_000, null, 1, 1, DutyState.InProgress, 1, false, true, false, 100);
        harness.Entities.Clear();
        harness.Entities.Add(new EntitySnapshot(
            DummyId, 1, CombatEntityCategory.Hostile, new Vector3(0, 0, 10), 0.5f, 0f,
            false, false, null, null, true, true, false, true, 10_000_000, 10_000_000, 0, 0, null));
        harness.Entities.Add(new EntitySnapshot(
            AllyId, 2, CombatEntityCategory.Friendly, new Vector3(12, 0, 0), 0.5f, 0f,
            false, false, null, null, true, false, false, true, 100_000, 100_000, 10_000, 10_000, null));
        harness.Statuses.Clear();
        harness.Statuses.AddRange(statuses);
        harness.ConfigureActions(BlackMageActions.Catalog.Entries.Select(ActionSamplerEntry.FromCatalogEntry).ToArray());

        CombatFrame captured = default;
        Assert.True(harness.Publish(frame => captured = frame));

        if (actionOverride is not null)
        {
            var arr = captured.ActionStates.ToArray();
            for (var i = 0; i < arr.Length; i++)
                arr[i] = actionOverride(arr[i]);
            captured = captured with { ActionStates = arr };
        }

        return captured with
        {
            WorldHints = worldHints,
            ExecutionWindow = new ExecutionWindow(
                GcdCycle: 1,
                GcdDurationMs: gcdDurationMs,
                GcdRemainingMs: 0,
                GcdQueueOpenMs: 500,
                AnimationLockRemainingMs: 0,
                EstimatedLatencyMs: 50,
                SafetyMarginMs: 100,
                WeaveLockBudgetMs: 600,
                WeavesThatFit: 2,
                AllowedWeaves: 2,
                ConfirmedWeaveCount: 0,
                SubmittedWeaveReservations: 0,
                SubmittedReservations: 0,
                RemainingWeaveCapacity: 2,
                CanSubmitGcd: true,
                OgcdQueueOpen: true,
                CanSubmitOgcd: true,
                SecondHalfOpen: false,
                ClosedForCycle: false),
        };
    }

    private static BlmReflectiveHandle LoadBlackMageReflective()
    {
        var path = Path.Combine(RepositoryRoots.OutputRoot(), "Output", RepositoryRoots.Configuration, "ACR", PackageFolder, PackageAssembly);
        Assert.True(File.Exists(path), $"Built package assembly not found: {path}");
        var asm = AssemblyLoadContext.Default.LoadFromAssemblyPath(path);
        return new BlmReflectiveHandle(asm);
    }

    private sealed class RecordingCommitmentChannel : ICasterMoveCommitmentChannel
    {
        private CasterMoveCommitment _latest;
        private long _sampledAtMs = long.MinValue;
        private bool _hasValue;

        public int PublishCount { get; private set; }

        public void Publish(in CasterMoveCommitment commitment, long sampledAtMs)
        {
            _latest = commitment;
            _sampledAtMs = sampledAtMs;
            _hasValue = true;
            PublishCount++;
        }

        public bool TryGetLatest(long nowMs, out CasterMoveCommitment commitment)
        {
            if (!_hasValue || nowMs < _sampledAtMs)
            {
                commitment = default;
                return false;
            }

            commitment = _latest;
            return true;
        }

        public void Clear()
        {
            _latest = default;
            _sampledAtMs = long.MinValue;
            _hasValue = false;
        }
    }

    [Fact]
    public void WindowCandidatesAndOutlook_ZeroHeapAllocationAfterWarmup()
    {
        using var fixture = new BlmWindowFixture();
        var gauge = new BlackMageGauge(0, 0, 3, 2, 0, 20_000, false, false, true, true);
        // 1. 受限窗口（读条上限 1500ms）走候选产出路径。
        var constrainedFrame = BlmWindowFixture.BuildFrame(
            gauge,
            mp: 8_000,
            moving: false,
            worldHints: new WorldHints { IsAvailable = true, MaxCastTimeMs = 1_500 },
            canSubmitGcd: true);
        // 2. 排队窗关闭但剩余 <= 500ms 的硬读条帧，触发纯前瞻中的 CombatFrame with 与 PlannedGcdPlan.Create。
        var openOutlookFrame = BlmWindowFixture.BuildFrame(
            gauge,
            mp: 8_000,
            moving: false,
            canSubmitGcd: false);
        var outlookFrame = openOutlookFrame with
        {
            ExecutionWindow = openOutlookFrame.ExecutionWindow with { GcdRemainingMs = 400, CanSubmitGcd = false },
        };

        ICombatFrame boxedConstrainedFrame = constrainedFrame;
        ICombatFrame boxedOutlookFrame = outlookFrame;

        fixture.Observe(boxedConstrainedFrame);
        // 预热 JIT 与单帧缓存。
        _ = fixture.Proxy.BuildCandidates(boxedConstrainedFrame, BlmWindowFixture.WindowResolverKey, BlmWindowFixture.Epoch);
        var warmupOutlook = fixture.Proxy.InvokeOutlook(boxedOutlookFrame, BlmWindowFixture.Epoch);
        Assert.Equal(OutlookInvocationOutcome.Plan, warmupOutlook.Outcome);
        Assert.Equal(1, warmupOutlook.Plan.Gcd.Count);

        var beforeCand = GC.GetAllocatedBytesForCurrentThread();
        for (var i = 0; i < 64; i++)
            _ = fixture.Proxy.BuildCandidates(boxedConstrainedFrame, BlmWindowFixture.WindowResolverKey, BlmWindowFixture.Epoch);
        var candAlloc = GC.GetAllocatedBytesForCurrentThread() - beforeCand;
        Assert.Equal(0L, candAlloc);

        var beforeOutlook = GC.GetAllocatedBytesForCurrentThread();
        for (var i = 0; i < 64; i++)
            _ = fixture.Proxy.InvokeOutlook(boxedOutlookFrame, BlmWindowFixture.Epoch);
        var outlookAlloc = GC.GetAllocatedBytesForCurrentThread() - beforeOutlook;
        Assert.Equal(0L, outlookAlloc);
    }

    private sealed class BlmReflectiveHandle
    {
        private readonly Type _policyType;
        private readonly Type _trackerType;
        private readonly MethodInfo _observeMethod;
        private readonly MethodInfo _gcdMethod;
        private readonly MethodInfo _ogcdMethod;
        private readonly MethodInfo _captureSnapshotMethod;
        private readonly PropertyInfo _trackerProp;

        public BlmReflectiveHandle(Assembly asm)
        {
            _policyType = asm.GetType("AEAssist.ACR.BlackMageAI.BlackMagePolicy", throwOnError: true)!;
            _trackerType = asm.GetType("AEAssist.ACR.BlackMageAI.BlackMageTracker", throwOnError: true)!;
            _observeMethod = _policyType.GetMethod("Observe", BindingFlags.Public | BindingFlags.Instance)!;
            _gcdMethod = _policyType.GetMethod("Gcd", [typeof(ICombatFrame), typeof(ICallbackContext)])!;
            _ogcdMethod = _policyType.GetMethod("Ogcd", [typeof(ICombatFrame), typeof(ICallbackContext)])!;
            _captureSnapshotMethod = _trackerType.GetMethod("CaptureSnapshot", BindingFlags.Public | BindingFlags.Instance)!;
            _trackerProp = _policyType.GetProperty("Tracker", BindingFlags.NonPublic | BindingFlags.Instance)!;
        }

        public object CreatePolicy(ICombatTimeline? timeline, ICasterMoveCommitmentChannel? channel) =>
            Activator.CreateInstance(_policyType, [timeline, channel])!;

        public object GetTracker(object policy) => _trackerProp.GetValue(policy)!;

        public object CaptureSnapshot(object tracker, ICombatFrame frame) =>
            _captureSnapshotMethod.Invoke(tracker, [frame])!;

        public void InvokeObserve(object policy, ICombatFrame frame) =>
            _observeMethod.Invoke(policy, [frame]);

        public Func<ICombatFrame, ICallbackContext?, ResolverResult> BindGcd(object policy) =>
            (Func<ICombatFrame, ICallbackContext?, ResolverResult>)_gcdMethod.CreateDelegate(
                typeof(Func<ICombatFrame, ICallbackContext?, ResolverResult>), policy);

        public Func<ICombatFrame, ICallbackContext?, ResolverResult> BindOgcd(object policy) =>
            (Func<ICombatFrame, ICallbackContext?, ResolverResult>)_ogcdMethod.CreateDelegate(
                typeof(Func<ICombatFrame, ICallbackContext?, ResolverResult>), policy);

        public object? GetProperty(object target, string name) =>
            target.GetType().GetProperty(name, BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(target);

        public bool GetBoolProp(object target, string name) => (bool)GetProperty(target, name)!;

        public int GetIntProp(object target, string name) => (int)GetProperty(target, name)!;

        public byte GetByteProp(object target, string name) => (byte)GetProperty(target, name)!;
    }
}
