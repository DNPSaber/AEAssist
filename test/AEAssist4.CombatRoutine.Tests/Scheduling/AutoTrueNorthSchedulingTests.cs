using System.Numerics;
using AEAssist4.Actions;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Config;
using AEAssist4.Framework.MemApi;
using AEAssist4.Jobs;
using AEAssist4.Jobs.Samurai;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests;

/// <summary>验证方案 C 下宿主自动真北总开关广播、post-ACR 兜底及自管近战 ACR 让权行为。</summary>
public sealed class AutoTrueNorthSchedulingTests
{
    private const ulong PlayerId = 1;
    private const ulong EnemyId = 10;

    [Fact]
    public void UnmanagedMeleeRotationReceivesHostTrueNorthInLateWeaveWhenOutsideRequiredSector()
    {
        var settings = new CombatRoutineSettings { AutoTrueNorth = true };
        var scheduler = CreateScheduler(settings, trueNorthReady: true, out _);
        var executor = new HarnessExecutionHost();
        var rotation = new StubMeleeRotation(managesAutoTrueNorth: false, desiredPositional: JobActionPositional.Rear);

        scheduler.ExecuteFrame(
            BuildFrame(enemyFacingRadians: -MathF.PI * 0.5f),
            State(nowMs: 10_000, gcdRemainingMs: 800),
            executor,
            rotation,
            enabled: true,
            paused: false);

        Assert.True(rotation.LastAutoTrueNorthEnabled);
        var attempt = Assert.Single(scheduler.Attempts);
        Assert.Equal(JobActionPositional.TrueNorthActionId, attempt.ActualId);
        Assert.Equal(1, executor.Requests);
    }

    [Fact]
    public void UnmanagedExternalMeleeRotationWithoutFactUsesHostLayer3Lookahead()
    {
        var settings = new CombatRoutineSettings { AutoTrueNorth = true };
        var scheduler = CreateScheduler(settings, trueNorthReady: true, out _);
        var executor = new HarnessExecutionHost();
        // 不发布 melee.desired_positional，仅靠宿主 Layer 3 前瞻（武士阵风后下一发月光为背面）。
        var rotation = new StubMeleeRotation(managesAutoTrueNorth: false, desiredPositional: null);

        var frame = BuildFrame(
            jobId: JobId.Samurai,
            enemyFacingRadians: -MathF.PI * 0.5f,
            comboLastActionId: SamuraiActions.Jinpu.CanonicalId);

        scheduler.ExecuteFrame(
            frame,
            State(nowMs: 10_000, gcdRemainingMs: 800),
            executor,
            rotation,
            enabled: true,
            paused: false);

        var attempt = Assert.Single(scheduler.Attempts);
        Assert.Equal(JobActionPositional.TrueNorthActionId, attempt.ActualId);
        Assert.Equal(1, executor.Requests);
    }

    [Fact]
    public void HostFallbackYieldsWhenRotationManagesAutoTrueNorthOrReturnsAnOgcd()
    {
        var settings = new CombatRoutineSettings { AutoTrueNorth = true };
        var managedScheduler = CreateScheduler(settings, trueNorthReady: true, out _);
        var managedExecutor = new HarnessExecutionHost();
        var managedRotation = new StubMeleeRotation(managesAutoTrueNorth: true, desiredPositional: JobActionPositional.Rear);

        managedScheduler.ExecuteFrame(
            BuildFrame(enemyFacingRadians: -MathF.PI * 0.5f),
            State(nowMs: 10_000, gcdRemainingMs: 800),
            managedExecutor,
            managedRotation,
            enabled: true,
            paused: false);

        Assert.True(managedRotation.LastAutoTrueNorthEnabled);
        Assert.Empty(managedScheduler.Attempts);
        Assert.Equal(0, managedExecutor.Requests);

        var busyScheduler = CreateScheduler(settings, trueNorthReady: true, out _);
        var busyExecutor = new HarnessExecutionHost();
        var busyRotation = new StubMeleeRotation(
            managesAutoTrueNorth: false,
            desiredPositional: JobActionPositional.Rear,
            ogcdDecision: ResolverResult.Execute(new ActionIntent(
                new ActionCatalogKey("custom-ogcd"),
                ActionKind.Ogcd,
                ActionLane.Ogcd,
                ActionTarget.Self)));

        busyScheduler.ExecuteFrame(
            BuildFrame(enemyFacingRadians: -MathF.PI * 0.5f),
            State(nowMs: 10_000, gcdRemainingMs: 800),
            busyExecutor,
            busyRotation,
            enabled: true,
            paused: false);

        Assert.DoesNotContain(busyScheduler.Attempts, a => a.ActualId == JobActionPositional.TrueNorthActionId);
    }

    [Theory]
    [InlineData(false, -MathF.PI * 0.5f, 800, 2.5f, false, false, null)]   // 总开关关闭
    [InlineData(true, MathF.PI * 0.5f, 800, 2.5f, false, false, null)]     // 已站背面（正确扇区）
    [InlineData(true, -MathF.PI * 0.5f, 1_500, 2.5f, false, false, null)]  // 早段 GCD
    [InlineData(true, -MathF.PI * 0.5f, 800, 6.0f, false, false, null)]    // 超出近战射程
    [InlineData(true, -MathF.PI * 0.5f, 800, 2.5f, true, false, null)]     // 全向目标
    [InlineData(true, -MathF.PI * 0.5f, 800, 2.5f, false, true, null)]     // 已持有真北状态
    [InlineData(true, -MathF.PI * 0.5f, 800, 2.5f, false, false, 1_000L)]  // 停手临近 (< 1500ms)
    public void HostFallbackSkipsTrueNorthWhenGuardsBlock(
        bool autoTrueNorth,
        float enemyFacingRadians,
        float gcdRemainingMs,
        float enemyDistanceX,
        bool isOmnidirectional,
        bool hasTrueNorthStatus,
        long? nextDowntimeInMs)
    {
        var settings = new CombatRoutineSettings { AutoTrueNorth = autoTrueNorth };
        var scheduler = CreateScheduler(settings, trueNorthReady: true, out _);
        var executor = new HarnessExecutionHost();
        var rotation = new StubMeleeRotation(managesAutoTrueNorth: false, desiredPositional: JobActionPositional.Rear);

        var frame = BuildFrame(
            enemyFacingRadians: enemyFacingRadians,
            enemyDistanceX: enemyDistanceX,
            isOmnidirectional: isOmnidirectional,
            hasTrueNorthStatus: hasTrueNorthStatus,
            nextDowntimeInMs: nextDowntimeInMs);

        scheduler.ExecuteFrame(
            frame,
            State(nowMs: 10_000, gcdRemainingMs: gcdRemainingMs),
            executor,
            rotation,
            enabled: true,
            paused: false);

        Assert.Equal(autoTrueNorth, rotation.LastAutoTrueNorthEnabled);
        Assert.Empty(scheduler.Attempts);
        Assert.Equal(0, executor.Requests);
    }

    [Theory]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public void HostPropagatesDungeonSaveBurstSettingToCombatFrame(bool settingEnabled, bool expectedDisabled)
    {
        var settings = new CombatRoutineSettings { DungeonSaveBurst = settingEnabled };
        var scheduler = CreateScheduler(settings, trueNorthReady: false, out _);
        var executor = new HarnessExecutionHost();
        var rotation = new StubMeleeRotation(managesAutoTrueNorth: false, desiredPositional: JobActionPositional.Rear);

        scheduler.ExecuteFrame(
            BuildFrame(enemyFacingRadians: -MathF.PI * 0.5f),
            State(nowMs: 10_000, gcdRemainingMs: 800),
            executor,
            rotation,
            enabled: true,
            paused: false);

        Assert.Equal(expectedDisabled, scheduler.LastFrame.DungeonSaveBurstDisabled);
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, true)]
    public void HostPropagatesAutoPotionToCombatFrame(
        bool autoPotion,
        bool expectedPotionEnabled)
    {
        var settings = new CombatRoutineSettings
        {
            AutoPotion = autoPotion,
        };
        var scheduler = CreateScheduler(settings, trueNorthReady: false, out _);
        var executor = new HarnessExecutionHost();
        var rotation = new StubMeleeRotation(managesAutoTrueNorth: false, desiredPositional: JobActionPositional.Rear);

        scheduler.ExecuteFrame(
            BuildFrame(enemyFacingRadians: -MathF.PI * 0.5f),
            State(nowMs: 10_000, gcdRemainingMs: 800),
            executor,
            rotation,
            enabled: true,
            paused: false);

        Assert.Equal(expectedPotionEnabled, scheduler.LastFrame.AutoPotionEnabled);
    }

    [Fact]
    public void HostFallbackRespectsInFlightSubmissionAnd1500msHistoryDebounce()
    {
        var settings = new CombatRoutineSettings { AutoTrueNorth = true };
        var scheduler = CreateScheduler(settings, trueNorthReady: true, out var frameworkActions);
        var executor = new HarnessExecutionHost();
        var rotation = new StubMeleeRotation(managesAutoTrueNorth: false, desiredPositional: JobActionPositional.Rear);

        // 1. 在途提交期间不重发第二发真北。
        scheduler.ExecuteFrame(
            BuildFrame(nowMs: 10_000, enemyFacingRadians: -MathF.PI * 0.5f),
            State(nowMs: 10_000, gcdRemainingMs: 800),
            executor,
            rotation,
            enabled: true,
            paused: false);
        Assert.Single(scheduler.Attempts);

        scheduler.ExecuteFrame(
            BuildFrame(nowMs: 10_300, enemyFacingRadians: -MathF.PI * 0.5f),
            State(nowMs: 10_300, gcdRemainingMs: 800),
            executor,
            rotation,
            enabled: true,
            paused: false);
        Assert.Single(scheduler.Attempts);

        // 2. 服务端确认但状态尚未落地时：800ms 后仍在 1500ms 防抖期内拒发；1600ms 后放行。
        var confirmedHistory = new ExecutionHistory(new ExecutionHistoryEntry[]
        {
            new(
                1,
                new AttemptId(1, 1),
                null,
                new ActionCatalogKey("host.action.true-north"),
                JobActionPositional.TrueNorthActionId,
                PlayerId,
                null,
                null,
                10_000,
                ExecutionHistoryState.Confirmed,
                ExecutionEvidenceKind.RequestAccepted)
        });
        var lateWindow = new ExecutionWindow(
            GcdCycle: 1,
            GcdDurationMs: 2_500,
            GcdRemainingMs: 700,
            GcdQueueOpenMs: 500,
            AnimationLockRemainingMs: 0,
            EstimatedLatencyMs: 50,
            SafetyMarginMs: 100,
            WeaveLockBudgetMs: 600,
            WeavesThatFit: 1,
            AllowedWeaves: 2,
            ConfirmedWeaveCount: 0,
            SubmittedWeaveReservations: 0,
            SubmittedReservations: 0,
            RemainingWeaveCapacity: 1,
            CanSubmitGcd: false,
            OgcdQueueOpen: true,
            CanSubmitOgcd: true,
            SecondHalfOpen: false,
            ClosedForCycle: false);

        var debouncedFrame = BuildFrame(nowMs: 10_800, enemyFacingRadians: -MathF.PI * 0.5f) with
        {
            ExecutionWindow = lateWindow,
            ExecutionHistory = confirmedHistory
        };
        Assert.Null(frameworkActions.SelectTrueNorth(in debouncedFrame, JobActionPositional.Rear));

        var expiredDebounceFrame = BuildFrame(nowMs: 11_600, enemyFacingRadians: -MathF.PI * 0.5f) with
        {
            ExecutionWindow = lateWindow,
            ExecutionHistory = confirmedHistory
        };
        var choice = frameworkActions.SelectTrueNorth(in expiredDebounceFrame, JobActionPositional.Rear);
        Assert.NotNull(choice);
        Assert.Equal(JobActionPositional.TrueNorthActionId, choice.Value.ActionId);
    }

    [Fact]
    public void EmergencyTrueNorthRescuesManagedHighPotencyMeleeBetween550And750Ms()
    {
        var settings = new CombatRoutineSettings { AutoTrueNorth = true };
        var scheduler = CreateScheduler(settings, trueNorthReady: true, out _);
        var executor = new HarnessExecutionHost();
        var rotation = new StubMeleeRotation(managesAutoTrueNorth: true, desiredPositional: JobActionPositional.Rear);

        scheduler.ExecuteFrame(
            BuildFrame(jobId: JobId.Samurai, enemyFacingRadians: -MathF.PI * 0.5f),
            State(nowMs: 10_000, gcdRemainingMs: 600),
            executor,
            rotation,
            enabled: true,
            paused: false);

        var attempt = Assert.Single(scheduler.Attempts);
        Assert.Equal(JobActionPositional.TrueNorthActionId, attempt.ActualId);
        Assert.Equal(1, executor.Requests);
    }

    [Theory]
    [InlineData(JobId.Dragoon, 600, -MathF.PI * 0.5f, false)]   // 龙骑 40 威力不微卡
    [InlineData(JobId.Samurai, 500, -MathF.PI * 0.5f, false)]   // 低于 550ms 物理保护线
    [InlineData(JobId.Samurai, 600, MathF.PI * 0.5f, true)]     // 当前身位正确（即使脚下危险区）不推测性微卡
    public void EmergencyTrueNorthRespectsJobThresholdLowerBoundAndActualWrongSector(
        JobId jobId,
        float gcdRemainingMs,
        float enemyFacingRadians,
        bool unsafePosition)
    {
        var settings = new CombatRoutineSettings { AutoTrueNorth = true };
        var scheduler = CreateScheduler(settings, trueNorthReady: true, out _);
        var executor = new HarnessExecutionHost();
        var rotation = new StubMeleeRotation(managesAutoTrueNorth: true, desiredPositional: JobActionPositional.Rear);

        var frame = BuildFrame(jobId: jobId, enemyFacingRadians: enemyFacingRadians);
        if (unsafePosition)
        {
            frame = frame with
            {
                WorldHints = new WorldHints { IsAvailable = true, IsPositionSafe = false, MaxCastTimeMs = 400 }
            };
        }

        scheduler.ExecuteFrame(
            frame,
            State(nowMs: 10_000, gcdRemainingMs: gcdRemainingMs),
            executor,
            rotation,
            enabled: true,
            paused: false);

        Assert.Empty(scheduler.Attempts);
        Assert.Equal(0, executor.Requests);
    }

    [Fact]
    public void EmergencyTrueNorthIgnoresUnreadableGcdSentinel()
    {
        var settings = new CombatRoutineSettings { AutoTrueNorth = true };
        var scheduler = CreateScheduler(settings, trueNorthReady: true, out _);
        var executor = new HarnessExecutionHost();
        var rotation = new StubMeleeRotation(managesAutoTrueNorth: true, desiredPositional: JobActionPositional.Rear);

        scheduler.ExecuteFrame(
            BuildFrame(jobId: JobId.Samurai, enemyFacingRadians: -MathF.PI * 0.5f),
            State(nowMs: 10_000, gcdRemainingMs: 600, gcdDurationMs: 0),
            executor,
            rotation,
            enabled: true,
            paused: false);

        Assert.Empty(scheduler.Attempts);
        Assert.Equal(0, executor.Requests);
    }

    [Fact]
    public void PlannerDirectedTrueNorth_PreemptsRegularAcrOgcdForUnmanagedMelee_WhileYieldingToGcdAndManagedAcr()
    {
        var settings = new CombatRoutineSettings { AutoTrueNorth = true };
        var earlyWeaveHints = new WorldHints
        {
            IsAvailable = true,
            MeleePositional = new MeleePositionalFeedback
            {
                TargetObjectId = EnemyId,
                Flags = MeleePositionalFeedbackFlags.IsAvailable | MeleePositionalFeedbackFlags.TrueNorthActiveOrCommitted,
                EffectiveDesiredSide = JobActionPositional.Rear,
                TrueNorthDirective = TrueNorthDirectiveMode.EarlyWeaveNow
            }
        };

        // 1. 未声明 ManagesAutoTrueNorth() 的近战（如龙骑/外部近战）在爆发拥挤返回常规 oGCD 时，规划器 EarlyWeaveNow 必须优先抢出真北！
        var unmanagedScheduler = CreateScheduler(settings, trueNorthReady: true, out _);
        var unmanagedExecutor = new HarnessExecutionHost();
        var busyOgcdRotation = new StubMeleeRotation(
            managesAutoTrueNorth: false,
            desiredPositional: JobActionPositional.Rear,
            ogcdDecision: ResolverResult.Execute(new ActionIntent(
                new ActionCatalogKey("drg-burst-ogcd"),
                ActionKind.Ogcd,
                ActionLane.Ogcd,
                ActionTarget.Self)));

        unmanagedScheduler.ExecuteFrame(
            BuildFrame(jobId: JobId.Dragoon, enemyFacingRadians: -MathF.PI * 0.5f, worldHintsOverride: earlyWeaveHints),
            State(nowMs: 10_000, gcdRemainingMs: 1_500),
            unmanagedExecutor,
            busyOgcdRotation,
            enabled: true,
            paused: false);

        var tnAttempt = Assert.Single(unmanagedScheduler.Attempts);
        Assert.Equal(JobActionPositional.TrueNorthActionId, tnAttempt.ActualId);

        // 2. 当常规 resolver 给出 GCD 时，宿主真北绝不可抢占 GCD 窗口！
        var gcdScheduler = CreateScheduler(settings, trueNorthReady: true, out _);
        var gcdExecutor = new HarnessExecutionHost();
        var gcdRotation = new StubMeleeRotation(
            managesAutoTrueNorth: false,
            desiredPositional: JobActionPositional.Rear,
            gcdDecision: ResolverResult.Execute(new ActionIntent(
                new ActionCatalogKey("drg-gcd"),
                ActionKind.Gcd,
                ActionLane.Gcd,
                ActionTarget.ForObjectId(EnemyId))));

        gcdScheduler.ExecuteFrame(
            BuildFrame(jobId: JobId.Dragoon, enemyFacingRadians: -MathF.PI * 0.5f, worldHintsOverride: earlyWeaveHints),
            State(nowMs: 10_000, gcdRemainingMs: 200),
            gcdExecutor,
            gcdRotation,
            enabled: true,
            paused: false);

        Assert.DoesNotContain(gcdScheduler.Attempts, a => a.ActualId == JobActionPositional.TrueNorthActionId);

        // 3. 已声明 ManagesAutoTrueNorth() 的近战：宿主绝不抢占其常规 oGCD！
        var managedScheduler = CreateScheduler(settings, trueNorthReady: true, out _);
        var managedExecutor = new HarnessExecutionHost();
        var managedBusyRotation = new StubMeleeRotation(
            managesAutoTrueNorth: true,
            desiredPositional: JobActionPositional.Rear,
            ogcdDecision: ResolverResult.Execute(new ActionIntent(
                new ActionCatalogKey("sam-burst-ogcd"),
                ActionKind.Ogcd,
                ActionLane.Ogcd,
                ActionTarget.Self)));

        managedScheduler.ExecuteFrame(
            BuildFrame(jobId: JobId.Samurai, enemyFacingRadians: -MathF.PI * 0.5f, worldHintsOverride: earlyWeaveHints),
            State(nowMs: 10_000, gcdRemainingMs: 1_500),
            managedExecutor,
            managedBusyRotation,
            enabled: true,
            paused: false);

        Assert.DoesNotContain(managedScheduler.Attempts, a => a.ActualId == JobActionPositional.TrueNorthActionId);
    }

    [Theory]
    [InlineData(CombatDutyMode.Auto, true, false)]
    [InlineData(CombatDutyMode.HighEnd, false, false)]
    [InlineData(CombatDutyMode.Auto, false, true)]
    [InlineData(CombatDutyMode.Casual, true, true)]
    public void DisableAutoActionsInHighEndSuppressesManagedAndHostFallbackTrueNorthInHighEndMode(
        CombatDutyMode dutyMode,
        bool encounterIsHighEnd,
        bool expectedActive)
    {
        var settings = new CombatRoutineSettings
        {
            AutoTrueNorth = true,
            DisableAutoActionsInHighEnd = true,
            DutyMode = dutyMode,
        };
        var baseFrame = BuildFrame(enemyFacingRadians: -MathF.PI * 0.5f);
        var frame = baseFrame with { Encounter = baseFrame.Encounter with { IsHighEndDuty = encounterIsHighEnd } };

        // 未自管真北的近战：高难下不触发宿主兜底，且帧视图广播 AutoTrueNorthEnabled = false。
        var unmanagedScheduler = CreateScheduler(settings, trueNorthReady: true, out _);
        var unmanagedExecutor = new HarnessExecutionHost();
        var unmanagedRotation = new StubMeleeRotation(managesAutoTrueNorth: false, desiredPositional: JobActionPositional.Rear);
        unmanagedScheduler.ExecuteFrame(frame, State(nowMs: 10_000, gcdRemainingMs: 800), unmanagedExecutor, unmanagedRotation, enabled: true, paused: false);

        Assert.Equal(expectedActive, unmanagedRotation.LastAutoTrueNorthEnabled);
        if (expectedActive)
            Assert.Single(unmanagedScheduler.Attempts, a => a.ActualId == JobActionPositional.TrueNorthActionId);
        else
            Assert.Empty(unmanagedScheduler.Attempts);

        // 自管真北的近战：高难下收到 AutoTrueNorthEnabled = false。
        var managedScheduler = CreateScheduler(settings, trueNorthReady: true, out _);
        var managedExecutor = new HarnessExecutionHost();
        var managedRotation = new StubMeleeRotation(managesAutoTrueNorth: true, desiredPositional: JobActionPositional.Rear);
        managedScheduler.ExecuteFrame(frame, State(nowMs: 10_000, gcdRemainingMs: 800), managedExecutor, managedRotation, enabled: true, paused: false);

        Assert.Equal(expectedActive, managedRotation.LastAutoTrueNorthEnabled);
    }

    private static CombatScheduler CreateScheduler(
        CombatRoutineSettings settings,
        bool trueNorthReady,
        out FrameworkActionDecision frameworkActions)
    {
        var actions = DispatchProxyStub.Create<IMemApiAction>((method, args) => method.Name switch
        {
            nameof(IMemApiAction.IsUnlocked) => (uint)args![0]! == JobActionPositional.TrueNorthActionId,
            nameof(IMemApiAction.IsLevelEnough) => (uint)args![0]! == JobActionPositional.TrueNorthActionId,
            nameof(IMemApiAction.IsReady) => trueNorthReady && (uint)args![0]! == JobActionPositional.TrueNorthActionId,
            nameof(IMemApiAction.CheckActionChange) => (uint)args![0]!,
            nameof(IMemApiAction.CheckActionRange) => ActionRangeCheck.Ok,
            _ => DispatchProxyStub.Default(method.ReturnType)
        });
        frameworkActions = new FrameworkActionDecision(settings, actions);
        return new CombatScheduler(settings, aoeActions: null, diagnosticsEnabled: false,
            frameworkActionDecision: frameworkActions, actions: actions);
    }

    private static ExecutionHostState State(long nowMs, float gcdRemainingMs, float gcdDurationMs = 2_500) =>
        new(nowMs, PlayerId, gcdRemainingMs, gcdDurationMs, 0, false,
            LatencyMs: 50, SafetyMarginMs: 100, WeaveLockBudgetMs: 600);

    private static CombatFrame BuildFrame(
        long nowMs = 10_000,
        JobId jobId = JobId.Dragoon,
        float enemyFacingRadians = 0f,
        float enemyDistanceX = 2.5f,
        bool isOmnidirectional = false,
        bool hasTrueNorthStatus = false,
        long? nextDowntimeInMs = null,
        uint comboLastActionId = 0,
        WorldHints? worldHintsOverride = null)
    {
        StatusSnapshot[] statuses = hasTrueNorthStatus
            ? [new StatusSnapshot(PlayerId, JobActionPositional.TrueNorthStatusId, PlayerId, 5_000, 1)]
            : [];
        return new CombatFrame
        {
            Header = new(nowMs, 1, 1),
            Player = new(PlayerId, jobId, 100, Vector3.Zero, 0f, 100_000, 100_000, 10_000, 10_000,
                IsMoving: false, IsDead: false, InCombat: true)
            {
                Role = JobRole.MeleeDps,
                HitboxRadiusYalms = 0.5f,
                Combo = comboLastActionId != 0 ? new ComboSnapshot(comboLastActionId, 15_000) : null,
            },
            CurrentTarget = new(EnemyId),
            Encounter = new() { InCombat = true, IsPvp = false },
            Statuses = statuses,
            WorldHints = worldHintsOverride
                ?? (nextDowntimeInMs is { } dt
                    ? new WorldHints { IsAvailable = true, NextDowntimeInMs = dt }
                    : default),
            Entities = new[]
            {
                CombatRoutineServiceFixture.Friendly(PlayerId, 0) with { PositionYalms = Vector3.Zero, HitboxRadiusYalms = 0.5f },
                CombatRoutineServiceFixture.Enemy(EnemyId, 100) with
                {
                    PositionYalms = new Vector3(enemyDistanceX, 0f, 0f),
                    FacingRadians = enemyFacingRadians,
                    HitboxRadiusYalms = 0.5f,
                    InCombat = true,
                    IsOmnidirectional = isOmnidirectional,
                }
            },
        };
    }

    private sealed class StubMeleeRotation(
        bool managesAutoTrueNorth,
        byte? desiredPositional,
        ResolverResult? ogcdDecision = null,
        ResolverResult? gcdDecision = null) : IRotationCallbackHost
    {
        private readonly ResolverRegistration[] _registrations = BuildRegistrations(gcdDecision, ogcdDecision);

        private static ResolverRegistration[] BuildRegistrations(ResolverResult? gcd, ResolverResult? ogcd)
        {
            if (gcd is not null && ogcd is not null)
                return [new("Gcd:stub-gcd", ResolverLane.Gcd), new("Ogcd:stub-ogcd", ResolverLane.Ogcd)];
            if (gcd is not null)
                return [new("Gcd:stub-gcd", ResolverLane.Gcd)];
            if (ogcd is not null)
                return [new("Ogcd:stub-ogcd", ResolverLane.Ogcd)];
            return [];
        }

        public string Name => "StubMelee";
        public string Author => "Tests";
        public bool ManagesAutoTrueNorth => managesAutoTrueNorth;
        public bool LastAutoTrueNorthEnabled { get; private set; }
        public IReadOnlyList<ResolverRegistration> ResolverRegistrations => _registrations;

        public void OnUpdate(ICombatFrame frame, long epoch) => LastAutoTrueNorthEnabled = frame.AutoTrueNorthEnabled;
        public byte? TryReadDesiredPositional() => desiredPositional;
        public ResolverResult Resolve(ICombatFrame frame, string resolverKey, long epoch)
        {
            LastAutoTrueNorthEnabled = frame.AutoTrueNorthEnabled;
            if (resolverKey == "Gcd:stub-gcd")
                return gcdDecision ?? ResolverResult.NoDecision;
            return ogcdDecision ?? ResolverResult.NoDecision;
        }

        public void Dispose() { }
    }
}
