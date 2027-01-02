using System.Numerics;
using AEAssist4.ACR.Common;
using AEAssist4.CombatRoutine.Contracts;
using Xunit;

namespace AEAssist4.CombatRoutine.AcrTests;

/// <summary>验证 10 个坦克与近战职业共享 <see cref="MeleeEngagementSnapshot.EvaluateRangedFiller"/> 的统一不变量与零堆分配。</summary>
public sealed class MeleeRangedFillerInvariantTests
{
    private const ulong PlayerId = 1UL;
    private const ulong TargetId = 100UL;

    public static TheoryData<JobId, JobRole, long> AllTenMeleeAndTankJobs => new()
    {
        { JobId.DarkKnight, JobRole.Tank, 450L },
        { JobId.Gunbreaker, JobRole.Tank, 450L },
        { JobId.Paladin, JobRole.Tank, 450L },
        { JobId.Warrior, JobRole.Tank, 450L },
        { JobId.Dragoon, JobRole.MeleeDps, 450L },
        { JobId.Monk, JobRole.MeleeDps, 450L },
        { JobId.Ninja, JobRole.MeleeDps, 450L },
        { JobId.Reaper, JobRole.MeleeDps, 450L },
        { JobId.Samurai, JobRole.MeleeDps, 450L },
        { JobId.Viper, JobRole.MeleeDps, 450L },
    };

    [Theory]
    [MemberData(nameof(AllTenMeleeAndTankJobs))]
    public void EvaluateRangedFillerEnforcesUniformHoldAndAllowInvariants(JobId jobId, JobRole role, long baseHoldMs)
    {
        var tracker = new MeleeEngagementTracker();
        var meleeFrame = MakeFrame(jobId, role, nowMs: 1_000, playerZ: 3.0f, moving: false, gcdRemMs: 0);
        var enemy = meleeFrame.Entities.Span[0];
        tracker.Observe(meleeFrame, enemy, 3.0f);

        // 1. 开关关闭 -> Disabled。
        var disabled = tracker.Snapshot.EvaluateRangedFiller(
            meleeFrame, in enemy, new MeleeRangedFillerPolicy(10.0f, long.MaxValue, Enabled: false, BaseHoldMs: baseHoldMs));
        Assert.False(disabled.Allowed);
        Assert.Equal(MeleeRangedFillerHoldReason.Disabled, disabled.Reason);

        // 2. GCD 尚未进入排队提交窗 -> GcdQueueWindow。
        var earlyGcd = MakeFrame(jobId, role, nowMs: 1_100, playerZ: 10.0f, moving: false, gcdRemMs: 800);
        var earlyDecision = tracker.Snapshot.EvaluateRangedFiller(
            earlyGcd, in enemy, new MeleeRangedFillerPolicy(10.0f, long.MaxValue, Enabled: true, BaseHoldMs: baseHoldMs));
        Assert.False(earlyDecision.Allowed);
        Assert.Equal(MeleeRangedFillerHoldReason.GcdQueueWindow, earlyDecision.Reason);

        // 3. 曾贴身后的近圈微退 -> MicroDisengageDebounce；超过 BaseHoldMs 后放行。
        var microRetreat = MakeFrame(jobId, role, nowMs: 1_200, playerZ: 4.5f, moving: false, gcdRemMs: 0);
        tracker.Observe(microRetreat, microRetreat.Entities.Span[0], 3.0f);
        var held = tracker.Snapshot.EvaluateRangedFiller(
            microRetreat, microRetreat.Entities.Span[0], new MeleeRangedFillerPolicy(4.5f, long.MaxValue, Enabled: true, BaseHoldMs: baseHoldMs));
        Assert.False(held.Allowed);
        Assert.Equal(MeleeRangedFillerHoldReason.MicroDisengageDebounce, held.Reason);

        var heldLong = MakeFrame(jobId, role, nowMs: 1_200 + baseHoldMs, playerZ: 4.5f, moving: false, gcdRemMs: 0);
        tracker.Observe(heldLong, heldLong.Entities.Span[0], 3.0f);
        var released = tracker.Snapshot.EvaluateRangedFiller(
            heldLong, heldLong.Entities.Span[0], new MeleeRangedFillerPolicy(4.5f, long.MaxValue, Enabled: true, BaseHoldMs: baseHoldMs));
        Assert.True(released.Allowed);
        Assert.Equal(MeleeRangedFillerHoldReason.None, released.Reason);

        // 4. 即将停手（<= 2000ms）与残血斩杀（<= 1%）立即放行，即使仍在微退窗口内。
        var freshTracker = new MeleeEngagementTracker();
        freshTracker.Observe(meleeFrame, enemy, 3.0f);
        var retreat = MakeFrame(jobId, role, nowMs: 1_100, playerZ: 4.5f, moving: false, gcdRemMs: 0);
        freshTracker.Observe(retreat, retreat.Entities.Span[0], 3.0f);
        var flush = freshTracker.Snapshot.EvaluateRangedFiller(
            retreat, retreat.Entities.Span[0], new MeleeRangedFillerPolicy(4.5f, 1_500, Enabled: true, BaseHoldMs: baseHoldMs));
        Assert.True(flush.Allowed);
        Assert.Equal(MeleeRangedFillerHoldReason.None, flush.Reason);

        var executeEnemy = retreat.Entities.Span[0] with { CurrentHp = 1_000, MaxHp = 100_000 };
        var execute = freshTracker.Snapshot.EvaluateRangedFiller(
            retreat, in executeEnemy, new MeleeRangedFillerPolicy(4.5f, long.MaxValue, Enabled: true, BaseHoldMs: baseHoldMs));
        Assert.True(execute.Allowed);
        Assert.Equal(MeleeRangedFillerHoldReason.None, execute.Reason);

        // 5. 高速贴近目标 -> ApproachingMelee。
        var approachTracker = new MeleeEngagementTracker();
        var far = MakeFrame(jobId, role, nowMs: 2_000, playerZ: 7.0f, moving: true, gcdRemMs: 0);
        approachTracker.Observe(far, far.Entities.Span[0], 3.0f);
        var closer = MakeFrame(jobId, role, nowMs: 2_100, playerZ: 6.0f, moving: true, gcdRemMs: 0);
        approachTracker.Observe(closer, closer.Entities.Span[0], 3.0f);
        var approaching = approachTracker.Snapshot.EvaluateRangedFiller(
            closer, closer.Entities.Span[0], new MeleeRangedFillerPolicy(6.0f, long.MaxValue, Enabled: true, BaseHoldMs: baseHoldMs));
        Assert.False(approaching.Allowed);
        Assert.Equal(MeleeRangedFillerHoldReason.ApproachingMelee, approaching.Reason);
    }

    [Fact]
    public void EvaluateRangedFillerRespectsInitialApproachGraceAndIsZeroAllocation()
    {
        var tracker = new MeleeEngagementTracker();
        var frame = MakeFrame(JobId.Samurai, JobRole.MeleeDps, nowMs: 5_000, playerZ: 8.0f, moving: true, gcdRemMs: 0);
        var enemy = frame.Entities.Span[0];
        tracker.Observe(frame, enemy, 3.0f);

        var policy = new MeleeRangedFillerPolicy(8.0f, long.MaxValue, Enabled: true, MeleeRangeYalms: 3.0f, BaseHoldMs: 450);
        var grace = tracker.Snapshot.EvaluateRangedFiller(frame, in enemy, in policy);
        Assert.False(grace.Allowed);
        Assert.Equal(MeleeRangedFillerHoldReason.InitialApproachGrace, grace.Reason);

        // 预热后测量零堆分配（生产环境经 FrameView 引用类型传参，避免把 CombatFrame 值类型装箱计入方法分配）。
        var snapshot = tracker.Snapshot;
        ICombatFrame ifaceFrame = frame;
        _ = snapshot.EvaluateRangedFiller(ifaceFrame, in enemy, in policy);
        var minAllocated = long.MaxValue;
        for (var round = 0; round < 8; round++)
        {
            var before = GC.GetAllocatedBytesForCurrentThread();
            var decision = snapshot.EvaluateRangedFiller(ifaceFrame, in enemy, in policy);
            minAllocated = Math.Min(minAllocated, GC.GetAllocatedBytesForCurrentThread() - before);
            Assert.False(decision.Allowed);
        }

        Assert.Equal(0L, minAllocated);
    }

    private static CombatFrame MakeFrame(
        JobId jobId,
        JobRole role,
        long nowMs,
        float playerZ,
        bool moving,
        long gcdRemMs)
    {
        var target = new EntitySnapshot(
            TargetId, 500u, CombatEntityCategory.Hostile, Vector3.Zero, 0f, 0f,
            false, false, null, null, true, true, false, true, 100_000u, 100_000u, 0u, 0u, PlayerId);

        return default(CombatFrame) with
        {
            Header = new CombatFrameHeader(nowMs, 1u, 1UL),
            Player = new PlayerSnapshot(
                PlayerId, jobId, 100, new Vector3(0f, 0f, playerZ), 0f,
                100_000u, 100_000u, 10_000u, 10_000u, moving, false, null, null, false, true, TargetId)
            {
                Role = role,
                HitboxRadiusYalms = 0f,
            },
            CurrentTarget = new CurrentTargetSnapshot(TargetId),
            Encounter = default(EncounterSnapshot) with { InCombat = true, DutyState = DutyState.InProgress },
            Entities = new[] { target },
            ExecutionWindow = new ExecutionWindow(
                GcdCycle: 1, GcdDurationMs: 2_500, GcdRemainingMs: gcdRemMs, GcdQueueOpenMs: 500,
                AnimationLockRemainingMs: 0, EstimatedLatencyMs: 50, SafetyMarginMs: 50,
                WeaveLockBudgetMs: 600, WeavesThatFit: 0, AllowedWeaves: 0,
                ConfirmedWeaveCount: 0, SubmittedWeaveReservations: 0, SubmittedReservations: 0,
                RemainingWeaveCapacity: 0, CanSubmitGcd: gcdRemMs <= 500, OgcdQueueOpen: true, CanSubmitOgcd: false,
                SecondHalfOpen: false, ClosedForCycle: false)
        };
    }
}
