using System.Numerics;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.Loader;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Jobs.BlackMage;
using AEAssist4.Simulator.Mocks;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests;

/// <summary>
/// 黑魔法师移动承诺滞回与 <see cref="CasterMoveCommitment.PlanEpoch"/> 回归测试：
/// 校验 20 字节布局、90Hz 振荡抑制、瞬发消耗/起读/读条完成/EmergencyBreak 立即穿透、Reset 复位与热路径 0 B 分配。
/// </summary>
public sealed class BlackMageCommitmentHysteresisTests
{
    private const string PackageFolder = "BlackMageAI";
    private const string PackageAssembly = "BlackMageAI.dll";
    private const ulong DummyId = 10;

    private const CasterMoveCommitmentFlags StopAndSlidecast =
        CasterMoveCommitmentFlags.IsValid
        | CasterMoveCommitmentFlags.NeedStopBeforeNextCast
        | CasterMoveCommitmentFlags.RequestSlidecastAdvance;

    private const CasterMoveCommitmentFlags MoveInstant = CasterMoveCommitmentFlags.IsValid;

    [Fact]
    public void StructLayout_IsExact20Bytes()
    {
        Assert.Equal(20, Marshal.SizeOf<CasterMoveCommitment>());
        Assert.Equal(20, Unsafe.SizeOf<CasterMoveCommitment>());
        Assert.Equal(16, (int)Marshal.OffsetOf<CasterMoveCommitment>("<PlanEpoch>k__BackingField"));
    }

    [Fact]
    public void RefreshCommitment_Holds90HzOscillationAndTransitionsAfterDwell()
    {
        var blm = LoadBlackMageReflective();
        var tracker = blm.CreateTracker();
        var gauge = new BlackMageGauge(
            PolyglotStacks: 2,
            UmbralIceStacks: 0,
            AstralFireStacks: 3,
            UmbralHearts: 2,
            AstralSoulStacks: 0,
            EnochianRemainingMs: 12_000,
            IsParadoxActive: false,
            InUmbralIce: false,
            InAstralFire: true,
            IsEnochianActive: true);

        var slidecastFrame = BuildPlanFrame(gauge, 10_000L, continuous: false);
        var continuousFrame = BuildPlanFrame(gauge, 10_011L, continuous: true);

        var first = blm.RefreshCommitment(tracker, slidecastFrame, playerBuffs: 0, dotRemainingMs: 20_000L, hasAttackTarget: true);
        Assert.True(first.IsValid);
        Assert.True(first.NeedStopBeforeNextCast);
        Assert.True(first.RequestSlidecastAdvance);
        Assert.Equal(2_000, first.PlannedNextCastMs);
        Assert.Equal(1, first.PlanEpoch);
        Assert.False(first.HysteresisHeld);

        // 220ms 驻留窗内 90Hz 交替翻转：保持代次 1 与刹停滑步承诺，仅抖动帧标 HysteresisHeld。
        for (var i = 1; i <= 18; i++)
        {
            var now = 10_000L + (i * 11L);
            var isContinuous = (i & 1) == 1;
            var frame = BuildPlanFrame(gauge, now, continuous: isContinuous);
            var c = blm.RefreshCommitment(tracker, frame, playerBuffs: 0, dotRemainingMs: 20_000L, hasAttackTarget: true);
            Assert.Equal(1, c.PlanEpoch);
            Assert.True(c.NeedStopBeforeNextCast);
            Assert.True(c.RequestSlidecastAdvance);
            Assert.Equal(2_000, c.PlannedNextCastMs);
            Assert.Equal(isContinuous, c.HysteresisHeld);
        }

        // 超过 220ms 驻留窗后提交连续瞬发位移，代次递增到 2。
        var afterDwellFrame = BuildPlanFrame(gauge, 10_220L, continuous: true);
        var committed = blm.RefreshCommitment(tracker, afterDwellFrame, playerBuffs: 0, dotRemainingMs: 20_000L, hasAttackTarget: true);
        Assert.Equal(2, committed.PlanEpoch);
        Assert.False(committed.NeedStopBeforeNextCast);
        Assert.False(committed.RequestSlidecastAdvance);
        Assert.Equal(0, committed.PlannedNextCastMs);
        Assert.False(committed.HysteresisHeld);

        // 复位后代次清零，下次刷新从代次 1 开始。
        blm.Reset(tracker);
        Assert.Equal(0, blm.GetCommitmentPlanEpoch(tracker));
        var fresh = blm.RefreshCommitment(tracker, BuildPlanFrame(gauge, 10_250L, continuous: true), 0, 20_000L, true);
        Assert.Equal(1, fresh.PlanEpoch);
        Assert.False(fresh.NeedStopBeforeNextCast);
        Assert.False(fresh.HysteresisHeld);
    }

    [Fact]
    public void ApplyCommitmentHysteresis_ImmediateTransitionsAndCountdownDoNotBreakOrChurnEpoch()
    {
        var blm = LoadBlackMageReflective();
        var tracker = blm.CreateTracker();

        var stop = new CasterMoveCommitment
        {
            PlannedNextCastMs = 2_000,
            StopFlushMarginMs = 60,
            AvailableInstantGcds = 3,
            Flags = StopAndSlidecast,
        };
        var move = new CasterMoveCommitment
        {
            PlannedNextCastMs = 0,
            StopFlushMarginMs = 60,
            AvailableInstantGcds = 3,
            Flags = MoveInstant,
        };

        // 1. 初始提交 -> epoch 1。
        var c0 = blm.ApplyHysteresis(tracker, stop, nowMs: 1_000L, isCasting: false, castActionId: 0u, isEmergency: false);
        Assert.Equal(1, c0.PlanEpoch);

        // 2. 瞬发消耗（3 -> 2）立即穿透驻留窗 -> epoch 2。
        var moveSpent = move with { AvailableInstantGcds = 2 };
        var c1 = blm.ApplyHysteresis(tracker, moveSpent, nowMs: 1_011L, isCasting: false, castActionId: 0u, isEmergency: false);
        Assert.Equal(2, c1.PlanEpoch);
        Assert.False(c1.NeedStopBeforeNextCast);
        Assert.False(c1.HysteresisHeld);

        // 3. 读条开始立即穿透驻留窗 -> epoch 3，且读条倒计时不递增代次。
        var castStart = stop with { AvailableInstantGcds = 2, PlannedNextCastMs = 1_900 };
        var c2 = blm.ApplyHysteresis(tracker, castStart, nowMs: 1_022L, isCasting: true, castActionId: 152u, isEmergency: false);
        Assert.Equal(3, c2.PlanEpoch);
        Assert.True(c2.NeedStopBeforeNextCast);
        Assert.False(c2.HysteresisHeld);

        var castTick = stop with { AvailableInstantGcds = 2, PlannedNextCastMs = 1_650 };
        var c3 = blm.ApplyHysteresis(tracker, castTick, nowMs: 1_050L, isCasting: true, castActionId: 152u, isEmergency: false);
        Assert.Equal(3, c3.PlanEpoch);
        Assert.Equal(1_650, c3.PlannedNextCastMs);
        Assert.False(c3.HysteresisHeld);

        // 4. 读条完成立即穿透驻留窗 -> epoch 4。
        var c4 = blm.ApplyHysteresis(tracker, moveSpent, nowMs: 1_080L, isCasting: false, castActionId: 0u, isEmergency: false);
        Assert.Equal(4, c4.PlanEpoch);
        Assert.False(c4.NeedStopBeforeNextCast);

        // 5. EmergencyBreak 立即穿透驻留窗 -> epoch 5。
        var c5 = blm.ApplyHysteresis(tracker, castStart, nowMs: 1_090L, isCasting: false, castActionId: 0u, isEmergency: true);
        Assert.Equal(5, c5.PlanEpoch);
        Assert.True(c5.NeedStopBeforeNextCast);
    }

    [Fact]
    public void ApplyCommitmentHysteresis_ZeroHeapAllocation()
    {
        var blm = LoadBlackMageReflective();
        var tracker = blm.CreateTracker();
        var apply = blm.BindApplyHysteresis(tracker);

        var stop = new CasterMoveCommitment
        {
            PlannedNextCastMs = 2_000,
            StopFlushMarginMs = 60,
            AvailableInstantGcds = 2,
            Flags = StopAndSlidecast,
        };
        var move = new CasterMoveCommitment
        {
            PlannedNextCastMs = 0,
            StopFlushMarginMs = 60,
            AvailableInstantGcds = 2,
            Flags = MoveInstant,
        };

        // 预热。
        _ = apply(stop, 1_000L, false, 0u, false);
        _ = apply(move, 1_011L, false, 0u, false);

        var before = GC.GetAllocatedBytesForCurrentThread();
        var held = 0;
        for (var i = 0; i < 1_000; i++)
        {
            var res = apply((i & 1) == 0 ? stop : move, 2_000L + i, false, 0u, false);
            if (res.HysteresisHeld)
                held++;
        }
        var allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        Assert.True(held > 0);
        Assert.Equal(0L, allocated);
    }

    [Fact]
    public void Observe_EmergencyBreakBypassesHysteresisAndCombatEndResetsEpoch()
    {
        var blm = LoadBlackMageReflective();
        var tracker = blm.CreateTracker();
        var gauge = new BlackMageGauge(
            PolyglotStacks: 2,
            UmbralIceStacks: 0,
            AstralFireStacks: 3,
            UmbralHearts: 2,
            AstralSoulStacks: 0,
            EnochianRemainingMs: 12_000,
            IsParadoxActive: false,
            InUmbralIce: false,
            InAstralFire: true,
            IsEnochianActive: true);

        // 先提交刹停滑步承诺（epoch 1）。
        var stopFrame = BuildPlanFrame(gauge, 20_000L, continuous: false);
        blm.Observe(tracker, stopFrame, hasAttackTarget: true);
        var c1 = blm.GetLatestCommitment(tracker);
        Assert.True(c1.IsValid);
        Assert.True(c1.NeedStopBeforeNextCast);
        Assert.Equal(1, c1.PlanEpoch);

        // 50ms 后升级为 EmergencyBreak：即使在 220ms 驻留窗内也必须立即穿透。
        var emergencyFrame = (CombatFrame)BuildPlanFrame(gauge, 20_050L, continuous: true);
        emergencyFrame = emergencyFrame with
        {
            WorldHints = emergencyFrame.WorldHints with
            {
                CasterMobility = new CasterMobilityHints
                {
                    Flags = CasterMobilityFlags.IsAvailable,
                    Regime = CasterMovementRegime.EmergencyBreak,
                },
            },
        };
        blm.Observe(tracker, emergencyFrame, hasAttackTarget: true);
        var c2 = blm.GetLatestCommitment(tracker);
        Assert.Equal(2, c2.PlanEpoch);
        Assert.False(c2.NeedStopBeforeNextCast);
        Assert.False(c2.HysteresisHeld);

        // 脱战时应立即复位滞回代次（从 2 归零后按新帧从代次 1 起算，且不保持旧的滞回锁定）。
        var oocFrame = (CombatFrame)BuildPlanFrame(gauge, 20_100L, continuous: true);
        oocFrame = oocFrame with
        {
            Encounter = oocFrame.Encounter with { InCombat = false },
            WorldHints = default,
        };
        blm.Observe(tracker, oocFrame, hasAttackTarget: false);
        var oocCommitment = blm.GetLatestCommitment(tracker);
        Assert.False(oocCommitment.HysteresisHeld);
        Assert.True(blm.GetCommitmentPlanEpoch(tracker) <= 1);
    }

    private static ICombatFrame BuildPlanFrame(BlackMageGauge gauge, long nowMs, bool continuous)
    {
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
                    DeadlineMs = continuous ? 6_000 : 10_000,
                    DistanceYalms = continuous ? 18f : 12f,
                    MaxSingleStopMs = continuous ? 0 : 1_600,
                    Probability = 1.0f,
                    Flags = continuous ? MovementSegmentFlags.ContinuousRequired : MovementSegmentFlags.None,
                },
            ]);

        var harness = new HeadlessCombatHarness { NowMs = nowMs };
        harness.Player = new PlayerSnapshot(
            1, JobId.BlackMage, 100, Vector3.Zero, 0f, 50_000, 50_000, 10_000, 10_000,
            IsMoving: false, IsCasting: false, CastActionId: null, CastRemainingMs: null,
            IsDead: false, InCombat: true, CurrentTargetObjectId: DummyId)
        {
            HitboxRadiusYalms = 0.5f,
        };
        harness.CurrentTarget = new CurrentTargetSnapshot(DummyId);
        harness.Gauge = new(JobGaugeKind.BlackMage, 1, null) { BlackMage = gauge };
        harness.Encounter = new EncounterSnapshot(true, nowMs, null, 1, 1, DutyState.InProgress, 1, false, true, false, 100);
        harness.Entities.Clear();
        harness.Entities.Add(new EntitySnapshot(
            DummyId, 541, CombatEntityCategory.Hostile, new Vector3(0, 0, 10), 2f, 0f,
            false, false, null, null, true, true, false, true, 10_000_000, 10_000_000, 0, 0, null));
        harness.ConfigureActions(BlackMageActions.Catalog.Entries.Select(ActionSamplerEntry.FromCatalogEntry).ToArray());

        CombatFrame captured = default;
        Assert.True(harness.Publish(frame => captured = frame));
        return captured with
        {
            WorldHints = new WorldHints
            {
                IsAvailable = true,
                IsPositionSafe = true,
                MovementPlan = plan,
            },
            ExecutionWindow = new ExecutionWindow(
                GcdCycle: 1,
                GcdDurationMs: 2_500,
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

    private static BlmTrackerReflectiveHandle LoadBlackMageReflective()
    {
        var path = Path.Combine(RepositoryRoots.OutputRoot(), "Output", RepositoryRoots.Configuration, "ACR", PackageFolder, PackageAssembly);
        Assert.True(File.Exists(path), $"Built package assembly not found: {path}");
        var asm = AssemblyLoadContext.Default.LoadFromAssemblyPath(path);
        return new BlmTrackerReflectiveHandle(asm);
    }

    private delegate CasterMoveCommitment ApplyHysteresisDelegate(
        in CasterMoveCommitment raw,
        long nowMs,
        bool isCasting,
        uint castActionId,
        bool isEmergency);

    private sealed class BlmTrackerReflectiveHandle
    {
        private readonly Type _trackerType;
        private readonly MethodInfo _refreshMethod;
        private readonly MethodInfo _applyMethod;
        private readonly MethodInfo _observeMethod;
        private readonly MethodInfo _resetMethod;
        private readonly PropertyInfo _epochProp;
        private readonly PropertyInfo _latestCommitmentProp;

        public BlmTrackerReflectiveHandle(Assembly asm)
        {
            _trackerType = asm.GetType("AEAssist.ACR.BlackMageAI.BlackMageTracker", throwOnError: true)!;
            _refreshMethod = _trackerType.GetMethod("RefreshCommitment", BindingFlags.NonPublic | BindingFlags.Instance)!;
            _applyMethod = _trackerType.GetMethod("ApplyCommitmentHysteresis", BindingFlags.NonPublic | BindingFlags.Instance)!;
            _observeMethod = _trackerType.GetMethod("Observe", BindingFlags.Public | BindingFlags.Instance)!;
            _resetMethod = _trackerType.GetMethod("Reset", BindingFlags.Public | BindingFlags.Instance)!;
            _epochProp = _trackerType.GetProperty("CommitmentPlanEpoch", BindingFlags.NonPublic | BindingFlags.Instance)!;
            _latestCommitmentProp = _trackerType.GetProperty("LatestCommitment", BindingFlags.NonPublic | BindingFlags.Instance)!;
        }

        public object CreateTracker() => Activator.CreateInstance(_trackerType, nonPublic: true)!;

        public void Observe(object tracker, ICombatFrame frame, bool hasAttackTarget) =>
            _observeMethod.Invoke(tracker, [frame, hasAttackTarget, null, (byte)0, 0L, false]);

        public CasterMoveCommitment GetLatestCommitment(object tracker) =>
            (CasterMoveCommitment)_latestCommitmentProp.GetValue(tracker)!;

        public CasterMoveCommitment RefreshCommitment(
            object tracker,
            ICombatFrame frame,
            byte playerBuffs,
            long dotRemainingMs,
            bool hasAttackTarget) =>
            (CasterMoveCommitment)_refreshMethod.Invoke(tracker, [frame, playerBuffs, dotRemainingMs, hasAttackTarget])!;

        public CasterMoveCommitment ApplyHysteresis(
            object tracker,
            in CasterMoveCommitment raw,
            long nowMs,
            bool isCasting,
            uint castActionId,
            bool isEmergency) =>
            BindApplyHysteresis(tracker)(in raw, nowMs, isCasting, castActionId, isEmergency);

        public ApplyHysteresisDelegate BindApplyHysteresis(object tracker) =>
            (ApplyHysteresisDelegate)_applyMethod.CreateDelegate(typeof(ApplyHysteresisDelegate), tracker);

        public void Reset(object tracker) => _resetMethod.Invoke(tracker, null);

        public int GetCommitmentPlanEpoch(object tracker) => (int)_epochProp.GetValue(tracker)!;
    }
}
