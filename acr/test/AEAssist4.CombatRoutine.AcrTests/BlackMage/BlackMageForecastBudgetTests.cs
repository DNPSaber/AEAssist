using System.Numerics;
using System.Reflection;
using System.Runtime.Loader;
using AEAssist4.CombatRoutine;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Jobs.BlackMage;
using AEAssist4.Mechanics;
using AEAssist4.Simulator.Mocks;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests;

/// <summary>
/// B11 黑魔确定性修正：停手/读条预算单一来源（D1）、瞬发需求合并与保守门控（D2）、
/// P95 距离换算、FRU 脚本下限优先与受理证据门控（D3 部分）。
/// </summary>
public sealed class BlackMageForecastBudgetTests
{
    private const string PackageFolder = "BlackMageAI";
    private const string PackageAssembly = "BlackMageAI.dll";
    private const ulong DummyId = 10;

    private sealed class MutableTimeline : ICombatTimeline
    {
        public TimelineSchedule? Current { get; set; }
        public TimelinePhaseState PhaseState { get; set; }
        public TimelineBurstState BurstState => default;
        public TimelineDowntimeForecast DowntimeForecast { get; set; }
    }

    // ─────────────────────────── D1 停手/读条预算单一来源 ───────────────────────────

    [Fact]
    public void OnlyFightEndKnownAndWorldHintsDowntime_Resolves3000AndDumpsAndCapsCast()
    {
        var blm = LoadBlackMageReflective();
        var timeline = new MutableTimeline { Current = new TimelineSchedule(100_000, [], [], [], []) };
        var policy = blm.CreatePolicy(timeline, null);
        var gaugeWithPoly = new BlackMageGauge(1, 0, 3, 0, 1, 20_000, false, false, true, true);

        static ActionStateSnapshot CastProfile(ActionStateSnapshot state) => state with
        {
            CastTimeMs = state.ActionKey.Value is "xenoglossy" or "foul" or "high-thunder" or "high-thunder-ii"
                or "paradox" or "despair" or "scathe"
                ? 0
                : 2_000
        };

        // 终战时刻已知（FightEndMs=100s）但未给出停手；WorldHints 给出 3000ms 后停手。
        var frame = BuildFrame(
            gaugeWithPoly, mp: 8_000, statuses: [],
            worldHints: new WorldHints { IsAvailable = true, NextDowntimeInMs = 3_000 },
            canSubmitGcd: true, canSubmitOgcd: false, actionOverride: CastProfile);
        blm.InvokeObserve(policy, frame);
        var lease = blm.GetLease(policy, frame);
        Assert.Equal(3_000L, blm.GetLongProp(lease, "ResolvedNextDowntimeInMs"));
        Assert.True(blm.GetBoolProp(lease, "ResolvedUsingWorldDowntime"));

        // 同一预算驱动倾泻：3000ms 停手迫近且来自世界提示 → 优先倾泻通晓。
        var dump = blm.InvokeGcd(policy, frame);
        Assert.Equal(ResolverOutcome.Execute, dump.Outcome);
        Assert.Equal("xenoglossy", dump.Intent.ActionKey.Value);

        // 同一预算驱动读条上限：1500ms 后停手时，2000ms 的炽炎读条放不下，改为瞬发绝望收尾。
        var noPolyGauge = new BlackMageGauge(0, 0, 3, 0, 1, 20_000, false, false, true, true);
        var tightFrame = BuildFrame(
            noPolyGauge, mp: 8_000, statuses: [],
            worldHints: new WorldHints { IsAvailable = true, NextDowntimeInMs = 1_500 },
            canSubmitGcd: true, canSubmitOgcd: false, actionOverride: CastProfile);
        blm.InvokeObserve(policy, tightFrame);
        var tightLease = blm.GetLease(policy, tightFrame);
        Assert.Equal(1_500L, blm.GetLongProp(tightLease, "ResolvedNextDowntimeInMs"));
        var finisher = blm.InvokeGcd(policy, tightFrame);
        Assert.Equal(ResolverOutcome.Execute, finisher.Outcome);
        Assert.Equal("despair", finisher.Intent.ActionKey.Value);
    }

    [Fact]
    public void TimelineAndWorldDowntime_UseEarlierOfBoth()
    {
        var blm = LoadBlackMageReflective();

        // 时间轴 8000ms 后停手，世界提示 3000ms 后停手 → 取 3000（世界提示较早）。
        var timelineLater = new MutableTimeline
        {
            Current = new TimelineSchedule(60_000, [new TimelineSegment(13_000, 17_000, TimelineWindowFlags.Untargetable)], [], [], []),
        };
        var policyA = blm.CreatePolicy(timelineLater, null);
        var frameA = BuildFrame(
            new BlackMageGauge(0, 0, 3, 0, 0, 15_000, false, false, true, true), mp: 8_000, statuses: [],
            worldHints: new WorldHints { IsAvailable = true, NextDowntimeInMs = 3_000 });
        blm.InvokeObserve(policyA, frameA);
        var leaseA = blm.GetLease(policyA, frameA);
        Assert.Equal(3_000L, blm.GetLongProp(leaseA, "ResolvedNextDowntimeInMs"));
        Assert.True(blm.GetBoolProp(leaseA, "ResolvedUsingWorldDowntime"));

        // 时间轴 3000ms 后停手，世界提示 8000ms 后停手 → 取 3000（时间轴较早）。
        var timelineEarlier = new MutableTimeline
        {
            Current = new TimelineSchedule(60_000, [new TimelineSegment(8_000, 12_000, TimelineWindowFlags.Untargetable)], [], [], []),
        };
        var policyB = blm.CreatePolicy(timelineEarlier, null);
        var frameB = BuildFrame(
            new BlackMageGauge(0, 0, 3, 0, 0, 15_000, false, false, true, true), mp: 8_000, statuses: [],
            worldHints: new WorldHints { NextDowntimeInMs = 8_000 }); // IsAvailable=false → 已撤回/不可用提示
        blm.InvokeObserve(policyB, frameB);
        var leaseB = blm.GetLease(policyB, frameB);
        Assert.Equal(3_000L, blm.GetLongProp(leaseB, "ResolvedNextDowntimeInMs"));
        Assert.False(blm.GetBoolProp(leaseB, "ResolvedUsingWorldDowntime"));

        // 两者同时有效且冲突：时间轴 3000、世界 8000 → 3000。
        var frameC = BuildFrame(
            new BlackMageGauge(0, 0, 3, 0, 0, 15_000, false, false, true, true), mp: 8_000, statuses: [],
            worldHints: new WorldHints { IsAvailable = true, NextDowntimeInMs = 8_000 });
        blm.InvokeObserve(policyB, frameC);
        var leaseC = blm.GetLease(policyB, frameC);
        Assert.Equal(3_000L, blm.GetLongProp(leaseC, "ResolvedNextDowntimeInMs"));
        Assert.False(blm.GetBoolProp(leaseC, "ResolvedUsingWorldDowntime"));
    }

    [Theory]
    [InlineData(false, false, long.MaxValue, false)]
    [InlineData(true, false, 8_000, false)]
    [InlineData(false, true, 3_000, true)]
    [InlineData(true, true, 3_000, true)]
    public void FourDowntimeStates_ResolveAndUsingWorldDowntime(
        bool timelineHasDowntime, bool worldHasDowntime, long expectedMs, bool expectedUsingWorld)
    {
        var blm = LoadBlackMageReflective();
        var timeline = new MutableTimeline
        {
            Current = new TimelineSchedule(
                60_000,
                timelineHasDowntime ? [new TimelineSegment(13_000, 17_000, TimelineWindowFlags.Untargetable)] : [],
                [], [], []),
        };
        var policy = blm.CreatePolicy(timeline, null);
        var worldHints = worldHasDowntime
            ? new WorldHints { IsAvailable = true, NextDowntimeInMs = 3_000 }
            : new WorldHints { IsAvailable = true };
        var frame = BuildFrame(
            new BlackMageGauge(0, 0, 3, 0, 0, 15_000, false, false, true, true), mp: 8_000, statuses: [],
            worldHints: worldHints);

        blm.InvokeObserve(policy, frame);
        var lease = blm.GetLease(policy, frame);
        Assert.Equal(expectedMs, blm.GetLongProp(lease, "ResolvedNextDowntimeInMs"));
        Assert.Equal(expectedUsingWorld, blm.GetBoolProp(lease, "ResolvedUsingWorldDowntime"));
    }

    [Fact]
    public void DowntimeUnknown_DoesNotReserveOrTreatAsImmediateStop()
    {
        var blm = LoadBlackMageReflective();
        var policy = blm.CreatePolicy(null, null);
        var gauge = new BlackMageGauge(0, 0, 3, 0, 0, 15_000, false, false, true, true);
        var frame = BuildFrame(
            gauge, mp: 8_000, statuses: [],
            worldHints: new WorldHints { IsAvailable = true },
            actionOverride: state => state with
            {
                CastTimeMs = state.ActionKey.Value is "xenoglossy" or "foul" or "high-thunder" or "high-thunder-ii"
                    or "paradox" or "despair" or "scathe"
                    ? 0
                    : 2_000
            });

        blm.InvokeObserve(policy, frame);
        var lease = blm.GetLease(policy, frame);
        // 未知 = long.MaxValue 哨兵：不追加预留、不当作 0ms 立即停手。
        Assert.Equal(long.MaxValue, blm.GetLongProp(lease, "ResolvedNextDowntimeInMs"));
        Assert.False(blm.GetBoolProp(lease, "ResolvedUsingWorldDowntime"));
        Assert.Equal(0, blm.GetIntProp(lease, "CachedInstantFloor"));
        Assert.False(blm.GetBoolProp(lease, "ReserveBlocksGreedySwift"));
        Assert.False(blm.GetBoolProp(lease, "ReserveBlocksGreedyTriple"));

        // 仍按确定性规则继续打火四，不因未知停手停止行动。
        var gcd = blm.InvokeGcd(policy, frame);
        Assert.Equal(ResolverOutcome.Execute, gcd.Outcome);
        Assert.Equal("fire-iv", gcd.Intent.ActionKey.Value);
    }

    [Fact]
    public void FarDowntime120s_DoesNotConstrainCastsOrBypassPolyglotReserve()
    {
        using var fixture = new BlmWindowFixture();
        var gaugeWithOnePoly = new BlackMageGauge(1, 0, 3, 2, 0, 20_000, false, false, true, true);
        var savePolySettings = new Dictionary<string, SettingValue>
        {
            ["save-polyglot"] = SettingValue.FromBool(true),
        };
        var savePolyCtx = new ResolverContext(BlmWindowFixture.Epoch, default, savePolySettings);

        // 停手在 120s 之外（远超读条约束预算），玩家站定且无世界 MaxCastTimeMs 限制；
        // 带爆发药（非高难单人 soloCasualBurst 置位 dumpForBuff，但 inHighBuff=false）以暴露 bypassPolyReserve。
        var farFrame = BlmWindowFixture.BuildFrame(
            gaugeWithOnePoly,
            mp: 8_000,
            moving: false,
            statuses: [new StatusSnapshot(1, 49u, 1, 20_000, 0)],
            worldHints: new WorldHints { IsAvailable = true, NextDowntimeInMs = 120_000 },
            nowMs: 5_000,
            canSubmitGcd: true) with
        {
            Encounter = new EncounterSnapshot(true, 5_000, null, 1, 1, DutyState.InProgress, 1, false, IsHighEndDuty: false, false, 100),
            Party = new PartyMemberSnapshot[]
            {
                new(1, 1, JobId.BlackMage, 100, 100_000, 100_000, 8_000, 10_000, false),
            },
        };

        fixture.Observe(farFrame);

        // 1. 远期停手不得把帧标记为 CastConstrained（候选通道应产出 0 项）。
        var farBuilt = fixture.Proxy.BuildCandidates(farFrame, BlmWindowFixture.WindowResolverKey, BlmWindowFixture.Epoch);
        Assert.Equal(CandidateBuildOutcome.NoCandidates, farBuilt.Outcome);

        // 2. 远期停手不得绕过用户 SavePolyglot 保留开关：1 层通晓必须保留，继续打火四而非异言。
        var legacyResult = fixture.Frozen.ResolverHandlers[BlmWindowFixture.LegacyGcdResolverKey](farFrame, savePolyCtx);
        Assert.Equal(ResolverOutcome.Execute, legacyResult.Outcome);
        Assert.Equal("fire-iv", legacyResult.Intent.ActionKey.Value);

        // 3. 正对照：当停手真正迫近（3000ms）且来自世界提示时，CastConstrained 生效并产出候选倾泻异言。
        var nearFrame = farFrame with
        {
            WorldHints = new WorldHints { IsAvailable = true, NextDowntimeInMs = 3_000 },
        };
        fixture.Observe(nearFrame);
        var nearBuilt = fixture.Proxy.BuildCandidates(nearFrame, BlmWindowFixture.WindowResolverKey, BlmWindowFixture.Epoch);
        Assert.Equal(CandidateBuildOutcome.Candidates, nearBuilt.Outcome);
        Assert.Equal(1, nearBuilt.Batch.Count);
        Assert.Equal("xenoglossy", nearBuilt.Batch.First.Intent.ActionKey.Value);
    }

    [Fact]
    public void NoTimelineNoPrior_UnknownOrUncovered_StaysConservative()
    {
        var blm = LoadBlackMageReflective();
        var policy = blm.CreatePolicy(null, null);
        var frame = BuildFrame(
            new BlackMageGauge(0, 0, 3, 0, 0, 15_000, false, false, true, true), mp: 8_000, statuses: [],
            worldHints: new WorldHints
            {
                IsAvailable = true,
                IsPositionSafe = true,
                CasterMobility = new CasterMobilityHints
                {
                    Flags = CasterMobilityFlags.IsAvailable,
                    Regime = CasterMovementRegime.TurretHold,
                },
            },
            actionOverride: BlockHigherOgcds,
            canSubmitOgcd: true);

        blm.InvokeObserve(policy, frame);
        var lease = blm.GetLease(policy, frame);
        Assert.True(blm.GetBoolProp(lease, "ReserveConservative"));
        Assert.False(blm.GetBoolProp(lease, "ReserveCoverageKnown"));
        Assert.True(blm.GetBoolProp(lease, "ReserveBlocksGreedySwift"));
        Assert.True(blm.GetBoolProp(lease, "ReserveBlocksGreedyTriple"));
        Assert.Equal(0, blm.GetIntProp(lease, "CachedInstantFloor"));
    }

    [Fact]
    public void ScriptReserveAndLeyLinesHold_KeepFloorAtDowntimeAndFightEnd()
    {
        var blm = LoadBlackMageReflective();
        var gauge = new BlackMageGauge(0, 0, 3, 0, 0, 15_000, false, false, true, true);

        static ActionStateSnapshot BlockHigherOgcdsExceptTranspose(ActionStateSnapshot state) =>
            state.ActionKey.Value is "ley-lines" or "amplifier" or "manafont" or "triplecast" or "swiftcast"
                ? state with { IsUsable = false, IsOffCooldown = false, CurrentCharges = 0, CooldownDurationMs = 120_000, CooldownRemainingMs = 60_000 }
                : state;

        // 模拟 FRU P1 脚本：reserve_instants 3（prefer triple、不允许通晓溢出）+ hold_leylines 22s。
        void ApplyFruLease(BlackMageReflectiveHandle.BlmReflectiveHandle handle, object tracker, long nowMs)
        {
            handle.InvokeTracker(tracker, "SetReserveInstants", nowMs, 3, 24_000L, handle.ParseEnum("BlmReservePrefer", "Triple"), false);
            handle.InvokeTracker(tracker, "HoldLeyLines", nowMs, 22_000L);
        }

        // 1. 停手迫近（2000ms）只放宽自动储备，脚本下限 3 仍保留。
        var downtimePolicy = blm.CreatePolicy(null, null);
        var downtimeFrame = BuildFrame(
            gauge, mp: 8_000, statuses: [],
            worldHints: new WorldHints { IsAvailable = true, NextDowntimeInMs = 2_000 },
            actionOverride: BlockHigherOgcdsExceptTranspose, canSubmitOgcd: true);
        ApplyFruLease(blm, blm.GetTracker(downtimePolicy), downtimeFrame.Header.SampledAtMs);
        blm.InvokeObserve(downtimePolicy, downtimeFrame);
        var downtimeLease = blm.GetLease(downtimePolicy, downtimeFrame);
        Assert.Equal(3, blm.GetIntProp(downtimeLease, "ReserveMinInstants"));
        Assert.Equal(3, blm.GetIntProp(downtimeLease, "CachedInstantFloor"));
        Assert.True(blm.GetBoolProp(downtimeLease, "ReserveBlocksGreedySwift"));
        Assert.True(blm.GetBoolProp(downtimeLease, "ReserveBlocksGreedyTriple"));
        Assert.True(blm.GetBoolProp(downtimeLease, "LeyLinesHeld"));

        // 2. 终战收尾（剩余 5s）同样只放宽自动储备，脚本下限 3 与 hold 仍保留。
        var endingPolicy = blm.CreatePolicy(new MutableTimeline { Current = new TimelineSchedule(10_000, [], [], [], []) }, null);
        var endingFrame = BuildFrame(
            gauge, mp: 8_000, statuses: [], combatElapsedMs: 5_000,
            actionOverride: BlockHigherOgcdsExceptTranspose, canSubmitOgcd: true);
        ApplyFruLease(blm, blm.GetTracker(endingPolicy), endingFrame.Header.SampledAtMs);
        blm.InvokeObserve(endingPolicy, endingFrame);
        var endingLease = blm.GetLease(endingPolicy, endingFrame);
        Assert.Equal(3, blm.GetIntProp(endingLease, "CachedInstantFloor"));
        Assert.True(blm.GetBoolProp(endingLease, "ReserveBlocksGreedySwift"));
        Assert.True(blm.GetBoolProp(endingLease, "ReserveBlocksGreedyTriple"));
        Assert.True(blm.GetBoolProp(endingLease, "LeyLinesHeld"));

        // 3. 正常窗口：hold 阻止自动开纹，脚本下限 3 阻止贪心消费。
        var normalPolicy = blm.CreatePolicy(null, null);
        var normalFrame = BuildFrame(
            gauge, mp: 8_000, statuses: [],
            actionOverride: BlockHigherOgcdsExceptTranspose, canSubmitOgcd: true);
        ApplyFruLease(blm, blm.GetTracker(normalPolicy), normalFrame.Header.SampledAtMs);
        blm.InvokeObserve(normalPolicy, normalFrame);
        var normalLease = blm.GetLease(normalPolicy, normalFrame);
        Assert.True(blm.GetBoolProp(normalLease, "LeyLinesHeld"));
        Assert.Equal(3, blm.GetIntProp(normalLease, "CachedInstantFloor"));
        var normalOgcd = blm.InvokeOgcd(normalPolicy, normalFrame);
        Assert.NotEqual("ley-lines", normalOgcd.Outcome == ResolverOutcome.Execute ? normalOgcd.Intent.ActionKey.Value : null);
    }

    [Fact]
    public void FruScriptCommands_ReserveHoldTeamPreferencesAndRetarget_Preserved()
    {
        var blm = LoadBlackMageReflective();
        var policy = blm.CreatePolicy(null, null);
        var tracker = blm.GetTracker(policy);
        var nowMs = 5_000L;
        blm.InvokeTracker(tracker, "SetReserveInstants", nowMs, 3, 24_000L, blm.ParseEnum("BlmReservePrefer", "Triple"), false);
        blm.InvokeTracker(tracker, "HoldLeyLines", nowMs, 22_000L);
        blm.InvokeTracker(tracker, "SetRetracePolicy", nowMs, blm.ParseEnum("BlmRetraceMode", "PreferMove"), 5_000L, 25_000L);
        blm.InvokeTracker(tracker, "SetAmPolicy", nowMs, blm.ParseEnum("BlmAmMode", "Conservative"), 6.0f, 60_000L);
        blm.InvokeTracker(tracker, "SetTurretMode", nowMs, blm.ParseEnum("BlmTurretMode", "Conservative"), 120_000L);
        blm.InvokeTracker(tracker, "SetAddRetargetMode", nowMs, blm.ParseEnum("BlmAddRetargetMode", "BossOnly"), 120_000L);

        // FRU P1 长停手（45.2s 空窗）+ 已知终战：世界提示不得因 FightEnd 已知被丢弃，也不得被压成短视界。
        var frame = BuildFrame(
            new BlackMageGauge(0, 0, 3, 0, 0, 15_000, false, false, true, true), mp: 8_000, statuses: [],
            worldHints: new WorldHints { IsAvailable = true, NextDowntimeInMs = 45_200 });
        blm.InvokeObserve(policy, frame);
        var lease = blm.GetLease(policy, frame);
        Assert.Equal(45_200L, blm.GetLongProp(lease, "ResolvedNextDowntimeInMs"));
        Assert.True(blm.GetBoolProp(lease, "ResolvedUsingWorldDowntime"));
        Assert.Equal(3, blm.GetIntProp(lease, "ReserveMinInstants"));
        Assert.Equal(3, blm.GetIntProp(lease, "CachedInstantFloor"));
        Assert.True(blm.GetBoolProp(lease, "LeyLinesHeld"));
        Assert.Equal(blm.ParseEnum("BlmRetraceMode", "PreferMove"), blm.GetProp(lease, "RetraceMode"));
        Assert.Equal(blm.ParseEnum("BlmAmMode", "Conservative"), blm.GetProp(lease, "AmMode"));
        Assert.Equal(6.0f, blm.GetSingleProp(lease, "AmMinDistanceYalms"));
        Assert.Equal(blm.ParseEnum("BlmAddRetargetMode", "BossOnly"), blm.GetProp(lease, "AddRetargetMode"));
    }

    // ─────────────────────────── D2 需求合并与保守门控 ───────────────────────────

    [Fact]
    public void PlanAndStochasticOverlap_TakeMaxNotSum()
    {
        var blm = LoadBlackMageReflective();

        // 计划 1 发（15s 视界）+ 随机先验 3 发（20s 视界）→ 重叠取 max = 3，不是 4。
        var planOne = MovementPlanIntent.Create(
            nextUntargetableInMs: -1, nextUntargetableDurationMs: 0, horizonMs: 15_000,
            targetabilityFlags: TargetabilityFlags.HasValidTarget, intentFlags: MovementIntentFlags.IsAvailable,
            segments:
            [
                new MovementSegment
                {
                    StartEarliestMs = 0, DeadlineMs = 8_000, DistanceYalms = 12f,
                    MaxSingleStopMs = 0, Probability = 1f, Flags = MovementSegmentFlags.ContinuousRequired,
                },
            ]);
        var policyOne = blm.CreatePolicy(null, null);
        var frameOne = BuildFrame(
            new BlackMageGauge(0, 0, 3, 0, 0, 15_000, false, false, true, true), mp: 8_000, statuses: [],
            worldHints: new WorldHints
            {
                IsAvailable = true,
                IsPositionSafe = true,
                CasterMobility = StochasticPrior(cvarGcds: 3.0f, meanGcds: 2.0f, horizonMs: 20_000),
                MovementPlan = planOne,
            },
            actionOverride: BlockHigherOgcds);
        blm.InvokeObserve(policyOne, frameOne);
        var leaseOne = blm.GetLease(policyOne, frameOne);
        Assert.True(blm.GetBoolProp(leaseOne, "ReserveCoverageKnown"));
        Assert.Equal(3, blm.GetIntProp(leaseOne, "CachedInstantFloor"));

        // 计划 3 发（36y → 3 发）+ 随机先验 1 发 → 仍取 max = 3，不是 4。
        var planThree = MovementPlanIntent.Create(
            nextUntargetableInMs: -1, nextUntargetableDurationMs: 0, horizonMs: 15_000,
            targetabilityFlags: TargetabilityFlags.HasValidTarget, intentFlags: MovementIntentFlags.IsAvailable,
            segments:
            [
                new MovementSegment
                {
                    StartEarliestMs = 0, DeadlineMs = 10_000, DistanceYalms = 36f,
                    MaxSingleStopMs = 0, Probability = 1f, Flags = MovementSegmentFlags.ContinuousRequired,
                },
            ]);
        var policyThree = blm.CreatePolicy(null, null);
        var frameThree = BuildFrame(
            new BlackMageGauge(0, 0, 3, 0, 0, 15_000, false, false, true, true), mp: 8_000, statuses: [],
            worldHints: new WorldHints
            {
                IsAvailable = true,
                IsPositionSafe = true,
                CasterMobility = StochasticPrior(cvarGcds: 1.0f, meanGcds: 1.0f, horizonMs: 20_000),
                MovementPlan = planThree,
            },
            actionOverride: BlockHigherOgcds);
        blm.InvokeObserve(policyThree, frameThree);
        var leaseThree = blm.GetLease(policyThree, frameThree);
        Assert.True(blm.GetBoolProp(leaseThree, "ReserveCoverageKnown"));
        Assert.Equal(3, blm.GetIntProp(leaseThree, "CachedInstantFloor"));
    }

    [Fact]
    public void ShortPlanAndStochasticTail_MergeMaxAndNeverRelaxWhenTailUnknown()
    {
        var blm = LoadBlackMageReflective();
        var plan = MovementPlanIntent.Create(
            nextUntargetableInMs: -1, nextUntargetableDurationMs: 0, horizonMs: 15_000,
            targetabilityFlags: TargetabilityFlags.HasValidTarget, intentFlags: MovementIntentFlags.IsAvailable,
            segments:
            [
                new MovementSegment
                {
                    StartEarliestMs = 0, DeadlineMs = 8_000, DistanceYalms = 12f,
                    MaxSingleStopMs = 0, Probability = 1f, Flags = MovementSegmentFlags.ContinuousRequired,
                },
            ]);
        // 充足瞬发：3 通晓 + 2 三连充能 + 即刻。
        var abundantGauge = new BlackMageGauge(3, 0, 3, 0, 0, 15_000, false, false, true, true);

        // 随机视界未填充（0）：无法证明随机窗口覆盖尾段 → 按未知保守阻断，且需求取 max(计划 1, 随机 3)=3。
        var unknownPolicy = blm.CreatePolicy(null, null);
        var unknownFrame = BuildFrame(
            abundantGauge, mp: 8_000, statuses: [],
            worldHints: new WorldHints
            {
                IsAvailable = true,
                IsPositionSafe = true,
                CasterMobility = StochasticPrior(cvarGcds: 3.0f, meanGcds: 2.0f, horizonMs: 0),
                MovementPlan = plan,
            },
            actionOverride: BlockHigherOgcds);
        blm.InvokeObserve(unknownPolicy, unknownFrame);
        var unknownLease = blm.GetLease(unknownPolicy, unknownFrame);
        Assert.False(blm.GetBoolProp(unknownLease, "ReserveCoverageKnown"));
        Assert.True(blm.GetBoolProp(unknownLease, "ReserveConservative"));
        Assert.True(blm.GetBoolProp(unknownLease, "ReserveBlocksGreedySwift"));
        Assert.True(blm.GetBoolProp(unknownLease, "ReserveBlocksGreedyTriple"));
        Assert.Equal(3, blm.GetIntProp(unknownLease, "CachedInstantFloor"));

        // 随机视界补齐 20s：短计划 + 更长随机窗口共同覆盖 → 需求 max(1,3)=3 且可放宽保守。
        var coveredPolicy = blm.CreatePolicy(null, null);
        var coveredFrame = BuildFrame(
            abundantGauge, mp: 8_000, statuses: [],
            worldHints: new WorldHints
            {
                IsAvailable = true,
                IsPositionSafe = true,
                CasterMobility = StochasticPrior(cvarGcds: 3.0f, meanGcds: 2.0f, horizonMs: 20_000),
                MovementPlan = plan,
            },
            actionOverride: FullInstants);
        blm.InvokeObserve(coveredPolicy, coveredFrame);
        var coveredLease = blm.GetLease(coveredPolicy, coveredFrame);
        Assert.True(blm.GetBoolProp(coveredLease, "ReserveCoverageKnown"));
        Assert.False(blm.GetBoolProp(coveredLease, "ReserveConservative"));
        Assert.False(blm.GetBoolProp(coveredLease, "ReserveBlocksGreedySwift"));
        Assert.False(blm.GetBoolProp(coveredLease, "ReserveBlocksGreedyTriple"));
        Assert.Equal(3, blm.GetIntProp(coveredLease, "CachedInstantFloor"));
    }

    [Fact]
    public void MissingStochasticWindowHorizon_TreatedAsUnknown_ThenRelaxWhenCovered()
    {
        var blm = LoadBlackMageReflective();
        var gauge = new BlackMageGauge(0, 0, 3, 0, 0, 15_000, false, false, true, true);

        // 先验有效但 StochasticWindowHorizonMs=0（生产当前未赋值）：按未知处理，不放宽保守。
        var unknownPolicy = blm.CreatePolicy(null, null);
        var unknownFrame = BuildFrame(
            gauge, mp: 8_000, statuses: [],
            worldHints: new WorldHints
            {
                IsAvailable = true,
                IsPositionSafe = true,
                CasterMobility = StochasticPrior(cvarGcds: 0f, meanGcds: 0f, horizonMs: 0),
            },
            actionOverride: BlockHigherOgcds);
        blm.InvokeObserve(unknownPolicy, unknownFrame);
        var unknownLease = blm.GetLease(unknownPolicy, unknownFrame);
        Assert.False(blm.GetBoolProp(unknownLease, "ReserveCoverageKnown"));
        Assert.True(blm.GetBoolProp(unknownLease, "ReserveBlocksGreedySwift"));
        Assert.True(blm.GetBoolProp(unknownLease, "ReserveBlocksGreedyTriple"));
        Assert.Equal(0, blm.GetIntProp(unknownLease, "CachedInstantFloor"));

        // 来源补齐 20s 视界且合并需求为 0：覆盖充分 → 放宽保守。
        var coveredPolicy = blm.CreatePolicy(null, null);
        var coveredFrame = BuildFrame(
            gauge, mp: 8_000, statuses: [],
            worldHints: new WorldHints
            {
                IsAvailable = true,
                IsPositionSafe = true,
                CasterMobility = StochasticPrior(cvarGcds: 0f, meanGcds: 0f, horizonMs: 20_000),
            },
            actionOverride: BlockHigherOgcds);
        blm.InvokeObserve(coveredPolicy, coveredFrame);
        var coveredLease = blm.GetLease(coveredPolicy, coveredFrame);
        Assert.True(blm.GetBoolProp(coveredLease, "ReserveCoverageKnown"));
        Assert.False(blm.GetBoolProp(coveredLease, "ReserveConservative"));
        Assert.False(blm.GetBoolProp(coveredLease, "ReserveBlocksGreedySwift"));
        Assert.False(blm.GetBoolProp(coveredLease, "ReserveBlocksGreedyTriple"));
    }

    [Fact]
    public void EarlyDemandAt8s_NotOffsetByRecoveryAfter30sDowntime()
    {
        var blm = LoadBlackMageReflective();
        var plan = MovementPlanIntent.Create(
            nextUntargetableInMs: 30_000,
            nextUntargetableDurationMs: 10_000,
            horizonMs: 60_000,
            targetabilityFlags: TargetabilityFlags.HasValidTarget | TargetabilityFlags.UntargetableSoon,
            intentFlags: MovementIntentFlags.IsAvailable,
            segments:
            [
                new MovementSegment
                {
                    StartEarliestMs = 7_000, DeadlineMs = 9_000, DistanceYalms = 12f,
                    MaxSingleStopMs = 0, Probability = 1f, Flags = MovementSegmentFlags.ContinuousRequired,
                },
            ]);

        // 第 8 秒需求 1 发；第 30 秒起停手 10 秒的被动回复（通晓 3.3+、即刻/三连）不得提前抵扣第 8 秒需求。
        var policy = blm.CreatePolicy(null, null);
        var frame = BuildFrame(
            new BlackMageGauge(0, 0, 3, 0, 0, 15_000, false, false, true, true), mp: 8_000, statuses: [],
            worldHints: new WorldHints
            {
                IsAvailable = true,
                IsPositionSafe = true,
                NextDowntimeInMs = 30_000,
                NextDowntimeEndInMs = 40_000,
                CasterMobility = StochasticPrior(cvarGcds: 1.0f, meanGcds: 1.0f, horizonMs: 20_000),
                MovementPlan = plan,
            },
            actionOverride: BlockHigherOgcds);
        blm.InvokeObserve(policy, frame);
        var lease = blm.GetLease(policy, frame);
        Assert.True(blm.GetBoolProp(lease, "ReserveCoverageKnown"));
        Assert.False(blm.GetBoolProp(lease, "PlanAllDowntime"));
        Assert.Equal(1, blm.GetIntProp(lease, "CachedInstantFloor"));
    }

    [Fact]
    public void P95DistanceAndCvar_TakeMaxAndClampToReserveUpperBound()
    {
        var blm = LoadBlackMageReflective();
        var gauge = new BlackMageGauge(0, 0, 3, 0, 0, 15_000, false, false, true, true);

        // CVaR/均值 blended = ceil(0.7*1 + 0.3*0.4) = 1；P95 18y → 3000ms → ceil(3000/2380) = 2 → 取 max = 2（不是 3）。
        var policyP95 = blm.CreatePolicy(null, null);
        var frameP95 = BuildFrame(
            gauge, mp: 8_000, statuses: [],
            worldHints: new WorldHints
            {
                IsAvailable = true,
                IsPositionSafe = true,
                CasterMobility = StochasticPrior(cvarGcds: 1.0f, meanGcds: 0.4f, horizonMs: 20_000, p95DistanceYalms: 18f),
            },
            actionOverride: BlockHigherOgcds);
        blm.InvokeObserve(policyP95, frameP95);
        Assert.Equal(2, blm.GetIntProp(blm.GetLease(policyP95, frameP95), "CachedInstantFloor"));

        // CVaR/均值需求 3 高于 P95 的 2 → 取 max = 3（不是 5）。
        var policyCvar = blm.CreatePolicy(null, null);
        var frameCvar = BuildFrame(
            gauge, mp: 8_000, statuses: [],
            worldHints: new WorldHints
            {
                IsAvailable = true,
                IsPositionSafe = true,
                CasterMobility = StochasticPrior(cvarGcds: 3.0f, meanGcds: 2.0f, horizonMs: 20_000, p95DistanceYalms: 18f),
            },
            actionOverride: BlockHigherOgcds);
        blm.InvokeObserve(policyCvar, frameCvar);
        Assert.Equal(3, blm.GetIntProp(blm.GetLease(policyCvar, frameCvar), "CachedInstantFloor"));

        // P95 120y → 20000ms → 9 发，但受 StochasticMaxReserveInstants=4 夹限。
        var policyClamp = blm.CreatePolicy(null, null);
        var frameClamp = BuildFrame(
            gauge, mp: 8_000, statuses: [],
            worldHints: new WorldHints
            {
                IsAvailable = true,
                IsPositionSafe = true,
                CasterMobility = StochasticPrior(cvarGcds: 0f, meanGcds: 0f, horizonMs: 20_000, p95DistanceYalms: 120f),
            },
            actionOverride: BlockHigherOgcds);
        blm.InvokeObserve(policyClamp, frameClamp);
        Assert.Equal(4, blm.GetIntProp(blm.GetLease(policyClamp, frameClamp), "CachedInstantFloor"));
    }

    [Fact]
    public void CoverageSufficientAndZeroDemand_AllowsGreedySwiftcast()
    {
        var blm = LoadBlackMageReflective();
        var gauge = new BlackMageGauge(0, 0, 3, 0, 0, 15_000, false, false, true, true);

        static ActionStateSnapshot Blocking(ActionStateSnapshot state) =>
            state.ActionKey.Value is "ley-lines" or "amplifier" or "manafont" or "triplecast"
                ? state with { IsUsable = false, IsOffCooldown = false, CurrentCharges = 0, CooldownDurationMs = 120_000, CooldownRemainingMs = 60_000 }
                : state;

        // 覆盖未知（随机视界 0）：保守阻断，火尾不贪心交即刻。
        var unknownPolicy = blm.CreatePolicy(null, null);
        var unknownFrame = BuildFrame(
            gauge, mp: 0, statuses: [],
            worldHints: new WorldHints
            {
                IsAvailable = true,
                IsPositionSafe = true,
                CasterMobility = StochasticPrior(cvarGcds: 0f, meanGcds: 0f, horizonMs: 0),
            },
            canSubmitGcd: false, canSubmitOgcd: true, actionOverride: Blocking);
        blm.InvokeObserve(unknownPolicy, unknownFrame);
        var blocked = blm.InvokeOgcd(unknownPolicy, unknownFrame);
        Assert.NotEqual("swiftcast", blocked.Outcome == ResolverOutcome.Execute ? blocked.Intent.ActionKey.Value : null);

        // 覆盖充分且合并需求为 0：允许贪心释放 Swiftcast（不因副本战斗/默认 Conservative 档拒绝）。
        var coveredPolicy = blm.CreatePolicy(null, null);
        var coveredFrame = BuildFrame(
            gauge, mp: 0, statuses: [],
            worldHints: new WorldHints
            {
                IsAvailable = true,
                IsPositionSafe = true,
                CasterMobility = StochasticPrior(cvarGcds: 0f, meanGcds: 0f, horizonMs: 20_000),
            },
            canSubmitGcd: false, canSubmitOgcd: true, actionOverride: Blocking);
        blm.InvokeObserve(coveredPolicy, coveredFrame);
        var allowed = blm.InvokeOgcd(coveredPolicy, coveredFrame);
        Assert.Equal(ResolverOutcome.Execute, allowed.Outcome);
        Assert.Equal("swiftcast", allowed.Intent.ActionKey.Value);
    }

    // ─────────────────────────── 撤回 / 不同阶段 / 不同目标提示 ───────────────────────────

    [Fact]
    public void PhaseForecast_WithdrawnOrDifferentPhase_ExcludedAndFallsBackToWorldHint()
    {
        var blm = LoadBlackMageReflective();
        var p1 = new TimelinePhase(
            "p1", null, null, Array.Empty<TimelinePhaseScript>(), Array.Empty<TimelineEncounterEvent>(),
            [new TimelinePhaseTransition("p1-end", TimelinePhaseTrigger.Time(100_000), 3)],
            Array.Empty<TimelinePhaseSyncPoint>());
        var p1End = new TimelinePhase(
            "p1-end", null, null, Array.Empty<TimelinePhaseScript>(), Array.Empty<TimelineEncounterEvent>(),
            Array.Empty<TimelinePhaseTransition>(), Array.Empty<TimelinePhaseSyncPoint>());
        var schedule = new TimelineSchedule(300_000, [], [], [], [], [], new TimelinePhaseGraph("p1", [p1, p1End]));
        var forecast = new TimelineDowntimeForecast
        {
            IsValid = true,
            DowntimeAtMs = 68_000,
            WindowFlags = TimelineWindowFlags.Untargetable,
            Source = TimelineDowntimeForecastSource.HpThreshold,
            TargetPhaseId = "p1-end",
        };
        var timeline = new MutableTimeline
        {
            Current = schedule,
            PhaseState = new TimelinePhaseState("p1", 60_000, 0),
            DowntimeForecast = forecast,
        };
        var policy = blm.CreatePolicy(timeline, null);
        var gauge = new BlackMageGauge(0, 0, 3, 0, 0, 15_000, false, false, true, true);

        // 当前 p1、预测目标 p1-end：预测有效，8000ms 后停手。
        var plain = BuildFrame(gauge, mp: 8_000, statuses: [], nowMs: 60_000, combatElapsedMs: 60_000);
        blm.InvokeObserve(policy, plain);
        var activeLease = blm.GetLease(policy, plain);
        Assert.Equal(8_000L, blm.GetLongProp(activeLease, "ResolvedNextDowntimeInMs"));
        Assert.False(blm.GetBoolProp(activeLease, "ResolvedUsingWorldDowntime"));

        // 撤回预测（IsValid=false/默认）：时间轴回到未知。
        timeline.DowntimeForecast = default;
        blm.InvokeObserve(policy, plain);
        var withdrawnLease = blm.GetLease(policy, plain);
        Assert.Equal(long.MaxValue, blm.GetLongProp(withdrawnLease, "ResolvedNextDowntimeInMs"));

        // 撤回后世界提示仍有效：回退到 3000ms。
        var withWorld = plain with { WorldHints = new WorldHints { IsAvailable = true, NextDowntimeInMs = 3_000 } };
        blm.InvokeObserve(policy, withWorld);
        var worldLease = blm.GetLease(policy, withWorld);
        Assert.Equal(3_000L, blm.GetLongProp(worldLease, "ResolvedNextDowntimeInMs"));
        Assert.True(blm.GetBoolProp(worldLease, "ResolvedUsingWorldDowntime"));

        // 已进入预测目标阶段（p1-end）：旧预测属于不同阶段，必须排除；仍取世界提示 3000。
        timeline.PhaseState = new TimelinePhaseState("p1-end", 60_000, 1);
        timeline.DowntimeForecast = forecast;
        blm.InvokeObserve(policy, withWorld);
        var differentPhaseLease = blm.GetLease(policy, withWorld);
        Assert.Equal(3_000L, blm.GetLongProp(differentPhaseLease, "ResolvedNextDowntimeInMs"));
        Assert.True(blm.GetBoolProp(differentPhaseLease, "ResolvedUsingWorldDowntime"));
    }

    [Fact]
    public void WorldHintForDifferentTarget_ImmediateDowntimeIgnoredWhileTargetStillTargetable()
    {
        var blm = LoadBlackMageReflective();
        var gauge = new BlackMageGauge(0, 0, 3, 0, 0, 15_000, false, false, true, true);

        // 仍有可攻击目标（计划 CurrentlyUntargetable=false + HasValidTarget）：世界提示 0ms 停手属于另一目标/单目标退场。
        var targetablePlan = new MovementPlanIntent
        {
            IntentFlags = MovementIntentFlags.IsAvailable,
            TargetabilityFlags = TargetabilityFlags.HasValidTarget,
            HorizonMs = 15_000,
            NextUntargetableInMs = -1,
        };
        var targetablePolicy = blm.CreatePolicy(null, null);
        var targetableFrame = BuildFrame(
            gauge, mp: 8_000, statuses: [],
            worldHints: new WorldHints
            {
                IsAvailable = true,
                NextDowntimeInMs = 0,
                NextDowntimeEndInMs = 5_000,
                MovementPlan = targetablePlan,
            });
        blm.InvokeObserve(targetablePolicy, targetableFrame);
        var targetableLease = blm.GetLease(targetablePolicy, targetableFrame);
        Assert.Equal(long.MaxValue, blm.GetLongProp(targetableLease, "ResolvedNextDowntimeInMs"));
        Assert.False(blm.GetBoolProp(targetableLease, "ResolvedUsingWorldDowntime"));

        // 全局停手对照：当前无任何可攻击目标 → 0ms 停手成立。
        var untargetablePlan = new MovementPlanIntent
        {
            IntentFlags = MovementIntentFlags.IsAvailable,
            TargetabilityFlags = TargetabilityFlags.CurrentlyUntargetable,
            HorizonMs = 15_000,
            NextUntargetableInMs = 0,
        };
        var untargetablePolicy = blm.CreatePolicy(null, null);
        var untargetableFrame = BuildFrame(
            gauge, mp: 8_000, statuses: [],
            worldHints: new WorldHints
            {
                IsAvailable = true,
                NextDowntimeInMs = 0,
                NextDowntimeEndInMs = 5_000,
                MovementPlan = untargetablePlan,
            });
        blm.InvokeObserve(untargetablePolicy, untargetableFrame);
        var untargetableLease = blm.GetLease(untargetablePolicy, untargetableFrame);
        Assert.Equal(0L, blm.GetLongProp(untargetableLease, "ResolvedNextDowntimeInMs"));
        Assert.True(blm.GetBoolProp(untargetableLease, "ResolvedUsingWorldDowntime"));
    }

    [Fact]
    public void TimelineActionLock_IsGlobalDowntime_WhileSingleTargetExitSkipsToNextWindow()
    {
        var blm = LoadBlackMageReflective();
        var gauge = new BlackMageGauge(0, 0, 3, 0, 0, 15_000, false, false, true, true);
        var targetablePlan = new MovementPlanIntent
        {
            IntentFlags = MovementIntentFlags.IsAvailable,
            TargetabilityFlags = TargetabilityFlags.HasValidTarget,
            HorizonMs = 15_000,
            NextUntargetableInMs = -1,
        };

        // 当前处于行动锁定（自身死亡/行动锁）且仍有可攻击目标：这是全局停手，不按“单目标退场”跳过。
        var actionLockTimeline = new MutableTimeline
        {
            Current = new TimelineSchedule(
                60_000,
                [
                    new TimelineSegment(5_000, 8_000, TimelineWindowFlags.ActionLocked),
                    new TimelineSegment(13_000, 17_000, TimelineWindowFlags.Untargetable),
                ],
                [], [], []),
        };
        var actionLockPolicy = blm.CreatePolicy(actionLockTimeline, null);
        var actionLockFrame = BuildFrame(
            gauge, mp: 8_000, statuses: [], nowMs: 5_000, combatElapsedMs: 5_000,
            worldHints: new WorldHints { IsAvailable = true, MovementPlan = targetablePlan });
        blm.InvokeObserve(actionLockPolicy, actionLockFrame);
        var actionLockLease = blm.GetLease(actionLockPolicy, actionLockFrame);
        Assert.Equal(0L, blm.GetLongProp(actionLockLease, "ResolvedNextDowntimeInMs"));
        Assert.False(blm.GetBoolProp(actionLockLease, "ResolvedUsingWorldDowntime"));

        // 当前主目标不可选中但仍有可攻击目标（单目标退场）：跳到下一段真正停手 13000-5000=8000ms。
        var targetExitTimeline = new MutableTimeline
        {
            Current = new TimelineSchedule(
                60_000,
                [
                    new TimelineSegment(5_000, 8_000, TimelineWindowFlags.Untargetable),
                    new TimelineSegment(13_000, 17_000, TimelineWindowFlags.Untargetable),
                ],
                [], [], []),
        };
        var targetExitPolicy = blm.CreatePolicy(targetExitTimeline, null);
        var targetExitFrame = BuildFrame(
            gauge, mp: 8_000, statuses: [], nowMs: 5_000, combatElapsedMs: 5_000,
            worldHints: new WorldHints { IsAvailable = true, MovementPlan = targetablePlan });
        blm.InvokeObserve(targetExitPolicy, targetExitFrame);
        var targetExitLease = blm.GetLease(targetExitPolicy, targetExitFrame);
        Assert.Equal(8_000L, blm.GetLongProp(targetExitLease, "ResolvedNextDowntimeInMs"));
        Assert.False(blm.GetBoolProp(targetExitLease, "ResolvedUsingWorldDowntime"));
    }

    // ─────────────────────────── D3 部分：受理证据才写提交状态 ───────────────────────────

    [Fact]
    public void UnacceptedOneShotLeyLinesRequest_PersistsUntilObservedUse()
    {
        var blm = LoadBlackMageReflective();
        var policy = blm.CreatePolicy(null, null);
        var tracker = blm.GetTracker(policy);
        var nowMs = 2_000L;
        blm.InvokeTracker(tracker, "RequestLeyLines", nowMs, 5_000L, false);

        static ActionStateSnapshot CastProfile(ActionStateSnapshot state) => state with
        {
            CastTimeMs = state.ActionKey.Value is "xenoglossy" or "foul" or "high-thunder" or "high-thunder-ii"
                or "paradox" or "despair" or "scathe"
                ? 0
                : 2_000
        };
        var gauge = new BlackMageGauge(1, 0, 3, 0, 1, 20_000, false, false, true, true);
        var frame = BuildFrame(gauge, mp: 8_000, statuses: [], canSubmitGcd: false, canSubmitOgcd: true, actionOverride: CastProfile);
        blm.InvokeObserve(policy, frame);
        var decision = blm.InvokeOgcd(policy, frame);
        Assert.Equal(ResolverOutcome.Execute, decision.Outcome);
        Assert.Equal("ley-lines", decision.Intent.ActionKey.Value);

        // resolver 返回 Execute 但尚未获受理证据：一次性请求不被提前清除。
        Assert.True(blm.GetBoolProp(blm.GetLease(policy, frame), "LeyLinesRequested"));

        // 下一帧仍无执行历史/冷却证据（视为拒绝/未受理）：请求继续保留，可重试。
        var nextFrame = BuildFrame(gauge, mp: 8_000, statuses: [], nowMs: 2_050, canSubmitGcd: false, canSubmitOgcd: true, actionOverride: CastProfile);
        blm.InvokeObserve(policy, nextFrame);
        Assert.True(blm.GetBoolProp(blm.GetLease(policy, nextFrame), "LeyLinesRequested"));

        // 被拒绝的终态记录不构成活跃使用：请求仍保留。
        var rejectedFrame = nextFrame with
        {
            ExecutionHistory = new ExecutionHistory(new[]
            {
                new ExecutionHistoryEntry(
                    Sequence: 1, AttemptId: new AttemptId(1, 1), RequestId: null, ActionKey: BlackMageActions.LeyLines.Key,
                    ActualId: BlackMageActions.LeyLines.CanonicalId, ActorObjectId: 1, TargetObjectId: null,
                    TargetLocationYalms: null, OccurredAtMs: 2_000, State: ExecutionHistoryState.Rejected,
                    Evidence: ExecutionEvidenceKind.RequestAccepted),
            }),
        };
        blm.InvokeObserve(policy, rejectedFrame);
        Assert.True(blm.GetBoolProp(blm.GetLease(policy, rejectedFrame), "LeyLinesRequested"));

        // 观测到活跃执行历史（受理/确认证据）：一次性请求释放。
        var acceptedFrame = nextFrame with
        {
            ExecutionHistory = new ExecutionHistory(new[]
            {
                new ExecutionHistoryEntry(
                    Sequence: 2, AttemptId: new AttemptId(1, 2), RequestId: null, ActionKey: BlackMageActions.LeyLines.Key,
                    ActualId: BlackMageActions.LeyLines.CanonicalId, ActorObjectId: 1, TargetObjectId: null,
                    TargetLocationYalms: null, OccurredAtMs: 2_000, State: ExecutionHistoryState.Submitted,
                    Evidence: ExecutionEvidenceKind.RequestAccepted),
            }),
        };
        blm.InvokeObserve(policy, acceptedFrame);
        Assert.False(blm.GetBoolProp(blm.GetLease(policy, acceptedFrame), "LeyLinesRequested"));
    }

    // ─────────────────────────── B12 受限窗口接管：候选/纯前瞻/受理分离 ───────────────────────────

    [Fact]
    public void B12_RestrictedMovingWindow_RealCandidateAndOutlook_ArePureBeforeAccept_AndNonRestrictedFallsBackToOldGcd()
    {
        // 受限移动窗口：AF3 + 移动 + 悖论就绪 → 既有规则链落到 blm.gcd.movement-paradox（需瞬发的移动 GCD）。
        var movingGauge = new BlackMageGauge(0, 0, 3, 0, 0, 15_000, true, false, true, true);
        var movingHints = new WorldHints { IsAvailable = true, IsPositionSafe = true };
        var movingFrame = BlmWindowFixture.BuildFrame(movingGauge, mp: 8_000, moving: true, worldHints: movingHints);
        using var fixture = new BlmWindowFixture();
        fixture.Observe(movingFrame);

        var built = fixture.Proxy.BuildCandidates(movingFrame, BlmWindowFixture.WindowResolverKey, BlmWindowFixture.Epoch);
        Assert.Equal(CandidateBuildOutcome.Candidates, built.Outcome);
        Assert.Equal(1, built.Batch.Count);
        var candidate = built.Batch.First;
        Assert.Equal("paradox", candidate.Intent.ActionKey.Value);
        Assert.Equal(ActionTargetKind.CurrentTarget, candidate.Intent.Target.Kind);
        Assert.True(candidate.Plan is { Count: 1 }, "候选应附单步可信计划");
        Assert.True(candidate.Plan!.Value.TryGetStep(0, out var step));
        Assert.Equal("paradox", step.ActionKey.Value);
        Assert.Equal(0, step.CastTimeMs); // 瞬发由 CastTimeMs=0 表达，不伪造未知读条

        // 未获选：候选构建不写受理记录、不写待生效窗口、不写切态宽限/承诺（旧 TrackPostDecision 未被执行）。
        Assert.Equal(long.MinValue, fixture.SnapshotLong("AcceptedCandidateSubmittedAtMs", movingFrame));
        Assert.Equal(0u, fixture.SnapshotUInt("AcceptedCandidateActualId", movingFrame));
        Assert.False(fixture.SnapshotBool("AcceptedCandidateEffectApplied", movingFrame));
        Assert.Equal(long.MinValue, fixture.SnapshotLong("PendingIceMpGainUntilMs", movingFrame));
        Assert.Equal("None", fixture.ElementTransition(movingFrame));

        // 纯前瞻：下一发是瞬发 → 空计划（不凭空预告硬读条停步），且同样不改变任何状态。
        var outlook = fixture.Proxy.InvokeOutlook(movingFrame, BlmWindowFixture.Epoch);
        Assert.Equal(OutlookInvocationOutcome.NoPlan, outlook.Outcome);
        Assert.False(outlook.HasPlan);
        Assert.Equal(long.MinValue, fixture.SnapshotLong("AcceptedCandidateSubmittedAtMs", movingFrame));

        // 对照旧 Gcd handler：同一帧旧路径同样选悖论（非退化），但候选构建本身没有调用它。
        using (var legacy = new BlmWindowFixture())
        {
            legacy.Observe(movingFrame);
            Assert.Equal("paradox", legacy.LegacyGcd(movingFrame).Intent.ActionKey.Value);
            Assert.Equal(long.MinValue, legacy.SnapshotLong("AcceptedCandidateSubmittedAtMs", movingFrame));
        }

        // 非受限（站桩、无窄读条上限）帧：候选返回 0 项，由既有 blackmage-gcd 继续（回退旧预算/旧优先链）。
        var stationaryGauge = new BlackMageGauge(0, 0, 3, 0, 0, 15_000, false, false, true, true);
        var stationaryFrame = BlmWindowFixture.BuildFrame(
            stationaryGauge, mp: 8_000, moving: false,
            worldHints: new WorldHints { IsAvailable = true, IsPositionSafe = true });
        fixture.Observe(stationaryFrame);
        var nonRestricted = fixture.Proxy.BuildCandidates(stationaryFrame, BlmWindowFixture.WindowResolverKey, BlmWindowFixture.Epoch);
        Assert.Equal(CandidateBuildOutcome.NoCandidates, nonRestricted.Outcome);
        var legacyDecision = fixture.LegacyGcd(stationaryFrame);
        Assert.Equal(ResolverOutcome.Execute, legacyDecision.Outcome);
        Assert.Equal("fire-iv", legacyDecision.Intent.ActionKey.Value);
    }

    [Fact]
    public void B12_RealScheduler_RestrictedWindowCandidate_IsSelectedSubmittedAndAcceptedOnce()
    {
        using var fixture = new BlmWindowFixture();
        var scheduler = new CombatScheduler();
        var host = new BlmExecutionHost();
        var gauge = new BlackMageGauge(0, 0, 3, 0, 0, 15_000, true, false, true, true);
        var frame = BlmWindowFixture.BuildFrame(
            gauge, mp: 8_000, moving: true,
            worldHints: new WorldHints { IsAvailable = true, IsPositionSafe = true });

        var result = BlmWindowScheduler.Execute(scheduler, host, frame, fixture.Proxy, nowMs: 5_000);

        Assert.True(result.Succeeded, $"候选预计提交，实际错误码 {result.ErrorCode}");
        Assert.Equal(1, host.Requests);
        Assert.Equal(new[] { "paradox" }, host.RequestedKeys.ToArray());
        var attempt = Assert.Single(scheduler.Attempts);
        Assert.Equal(BlackMageActions.Paradox.CanonicalId, attempt.ActualId);
        // 仅在受理且记账后写入受理事实（LocalId=1、替换后实际动作、提交时刻）。
        Assert.Equal(5_000L, fixture.SnapshotLong("AcceptedCandidateSubmittedAtMs", frame));
        Assert.Equal(1, fixture.SnapshotInt("AcceptedCandidateLocalId", frame));
        Assert.Equal(BlackMageActions.Paradox.CanonicalId, fixture.SnapshotUInt("AcceptedCandidateActualId", frame));
        Assert.False(fixture.SnapshotBool("AcceptedCandidateEffectApplied", frame));
    }

    [Fact]
    public void B12_RejectedRequest_LeavesNoAcceptedState_AndNextFrameRetriesNormally()
    {
        using var fixture = new BlmWindowFixture();
        var scheduler = new CombatScheduler();
        var host = new BlmExecutionHost { Accept = false };
        var gauge = new BlackMageGauge(0, 0, 3, 0, 0, 15_000, true, false, true, true);
        var hints = new WorldHints { IsAvailable = true, IsPositionSafe = true };
        var firstFrame = BlmWindowFixture.BuildFrame(gauge, mp: 8_000, moving: true, worldHints: hints, nowMs: 5_000);

        var rejected = BlmWindowScheduler.Execute(scheduler, host, firstFrame, fixture.Proxy, nowMs: 5_000);

        Assert.False(rejected.Succeeded);
        Assert.Equal(ErrorCode.RequestNotAccepted, rejected.ErrorCode);
        Assert.Empty(scheduler.Attempts);
        Assert.Equal(1, host.Requests);
        // 被拒请求：未建立受理/待生效状态（没有冻结、没有承诺驱动的后续状态）。
        Assert.Equal(long.MinValue, fixture.SnapshotLong("AcceptedCandidateSubmittedAtMs", firstFrame));
        Assert.Equal(0u, fixture.SnapshotUInt("AcceptedCandidateActualId", firstFrame));
        Assert.Equal(long.MinValue, fixture.SnapshotLong("PendingIceMpGainUntilMs", firstFrame));

        // 下一帧仍按受限窗口重新出候选并请求（无残留压制/冻结），受理后状态才建立。
        host.Accept = true;
        var secondFrame = BlmWindowFixture.BuildFrame(gauge, mp: 8_000, moving: true, worldHints: hints, nowMs: 5_050);
        var accepted = BlmWindowScheduler.Execute(scheduler, host, secondFrame, fixture.Proxy, nowMs: 5_050);
        Assert.True(accepted.Succeeded, $"重试应成功，实际错误码 {accepted.ErrorCode}");
        Assert.Equal(2, host.Requests);
        Assert.Single(scheduler.Attempts);
        Assert.Equal(5_050L, fixture.SnapshotLong("AcceptedCandidateSubmittedAtMs", secondFrame));
    }

    [Fact]
    public void B12_AcceptedCandidate_EstablishesPendingOnlyAfterSubmitted_AndRejectedOrTimedOutClears()
    {
        using var fixture = new BlmWindowFixture();
        // 受限移动窗口 + UI2（未满冰/未满蓝）→ 既有规则链落到 blm.gcd.movement-umbral-soul（旧 resolver 会立刻写待生效回蓝）。
        var gauge = new BlackMageGauge(0, 2, 0, 1, 0, 15_000, false, true, false, true);
        var hints = new WorldHints { IsAvailable = true, IsPositionSafe = true };
        var frame0 = BlmWindowFixture.BuildFrame(gauge, mp: 5_000, moving: true, worldHints: hints, nowMs: 5_000);
        fixture.Observe(frame0);

        var built = fixture.Proxy.BuildCandidates(frame0, BlmWindowFixture.WindowResolverKey, BlmWindowFixture.Epoch);
        Assert.Equal(CandidateBuildOutcome.Candidates, built.Outcome);
        var candidate = built.Batch.First;
        Assert.Equal("umbral-soul", candidate.Intent.ActionKey.Value);
        Assert.Equal(ActionTargetKind.Self, candidate.Intent.Target.Kind);
        Assert.True(candidate.Plan is { Count: 1 } && candidate.Plan!.Value.TryGetStep(0, out var step) && step.CastTimeMs == 0);
        // 候选构建不写待生效窗口；旧 resolver 对照会在同一帧立刻写入（证明候选未走 TrackPostDecision）。
        Assert.Equal(long.MinValue, fixture.SnapshotLong("PendingIceMpGainUntilMs", frame0));
        using (var legacy = new BlmWindowFixture())
        {
            legacy.Observe(frame0);
            Assert.Equal("umbral-soul", legacy.LegacyGcd(frame0).Intent.ActionKey.Value);
            Assert.NotEqual(long.MinValue, legacy.SnapshotLong("PendingIceMpGainUntilMs", frame0));
        }

        // 受理通知：只记录受理事实（受理不等于效果），不建立待生效窗口。
        var attemptId = new AttemptId(1, 1);
        var accepted = new AcceptedCandidate(1, attemptId, BlackMageActions.UmbralSoul.CanonicalId, new FrozenTarget(0, null), 5_000)
        {
            Plan = candidate.Plan,
        };
        fixture.Accept(frame0, accepted);
        Assert.Equal(5_000L, fixture.SnapshotLong("AcceptedCandidateSubmittedAtMs", frame0));
        Assert.Equal(BlackMageActions.UmbralSoul.CanonicalId, fixture.SnapshotUInt("AcceptedCandidateActualId", frame0));
        Assert.False(fixture.SnapshotBool("AcceptedCandidateEffectApplied", frame0));
        Assert.Equal(long.MinValue, fixture.SnapshotLong("PendingIceMpGainUntilMs", frame0));

        // 下一帧执行历史 Submitted：受理后建立一次待生效回蓝窗口（baseline=当前 MP）。
        var submittedHistory = new ExecutionHistory(new[]
        {
            new ExecutionHistoryEntry(
                Sequence: 1, AttemptId: attemptId, RequestId: null, ActionKey: BlackMageActions.UmbralSoul.Key,
                ActualId: BlackMageActions.UmbralSoul.CanonicalId, ActorObjectId: 1, TargetObjectId: 1UL,
                TargetLocationYalms: null, OccurredAtMs: 5_000, State: ExecutionHistoryState.Submitted,
                Evidence: ExecutionEvidenceKind.RequestAccepted),
        });
        var frame1 = BlmWindowFixture.BuildFrame(gauge, mp: 5_000, moving: true, worldHints: hints, nowMs: 5_050, history: submittedHistory);
        fixture.Observe(frame1);
        Assert.True(fixture.SnapshotBool("AcceptedCandidateEffectApplied", frame1));
        Assert.NotEqual(long.MinValue, fixture.SnapshotLong("PendingIceMpGainUntilMs", frame1));
        Assert.True(fixture.SnapshotUInt("PendingIceMpGainAmount", frame1) > 0);
        Assert.Equal(5_000L, fixture.SnapshotLong("AcceptedCandidateSubmittedAtMs", frame1));

        // 超时终态：清理受理记录与该动作的待生效窗口，不再压制后续正常决策。
        var timedOutHistory = new ExecutionHistory(new[]
        {
            new ExecutionHistoryEntry(
                Sequence: 2, AttemptId: attemptId, RequestId: null, ActionKey: BlackMageActions.UmbralSoul.Key,
                ActualId: BlackMageActions.UmbralSoul.CanonicalId, ActorObjectId: 1, TargetObjectId: 1UL,
                TargetLocationYalms: null, OccurredAtMs: 5_080, State: ExecutionHistoryState.TimedOut,
                Evidence: ExecutionEvidenceKind.HostTimeout),
        });
        var frame2 = BlmWindowFixture.BuildFrame(gauge, mp: 5_000, moving: true, worldHints: hints, nowMs: 5_100, history: timedOutHistory);
        fixture.Observe(frame2);
        Assert.Equal(long.MinValue, fixture.SnapshotLong("AcceptedCandidateSubmittedAtMs", frame2));
        Assert.False(fixture.SnapshotBool("AcceptedCandidateEffectApplied", frame2));
        Assert.Equal(long.MinValue, fixture.SnapshotLong("PendingIceMpGainUntilMs", frame2));
        Assert.Equal(0u, fixture.SnapshotUInt("PendingIceMpGainAmount", frame2));
        // 清理后下一帧仍可正常产出候选（未接管后冻结）。
        var again = fixture.Proxy.BuildCandidates(frame2, BlmWindowFixture.WindowResolverKey, BlmWindowFixture.Epoch);
        Assert.Equal(CandidateBuildOutcome.Candidates, again.Outcome);
        Assert.Equal("umbral-soul", again.Batch.First.Intent.ActionKey.Value);

        // 受理后被拒绝（Rejected）同样清理：用新尝试重新受理，再以 Rejected 终态回收。
        var secondAttempt = new AttemptId(1, 2);
        var secondAccepted = new AcceptedCandidate(2, secondAttempt, BlackMageActions.UmbralSoul.CanonicalId, new FrozenTarget(0, null), 5_200)
        {
            Plan = again.Batch.First.Plan,
        };
        var frame3 = BlmWindowFixture.BuildFrame(gauge, mp: 5_000, moving: true, worldHints: hints, nowMs: 5_200);
        fixture.Observe(frame3);
        fixture.Accept(frame3, secondAccepted);
        Assert.Equal(5_200L, fixture.SnapshotLong("AcceptedCandidateSubmittedAtMs", frame3));
        var rejectedHistory = new ExecutionHistory(new[]
        {
            new ExecutionHistoryEntry(
                Sequence: 3, AttemptId: secondAttempt, RequestId: null, ActionKey: BlackMageActions.UmbralSoul.Key,
                ActualId: BlackMageActions.UmbralSoul.CanonicalId, ActorObjectId: 1, TargetObjectId: 1UL,
                TargetLocationYalms: null, OccurredAtMs: 5_180, State: ExecutionHistoryState.Rejected,
                Evidence: ExecutionEvidenceKind.RequestAccepted),
        });
        var frame4 = BlmWindowFixture.BuildFrame(gauge, mp: 5_000, moving: true, worldHints: hints, nowMs: 5_250, history: rejectedHistory);
        fixture.Observe(frame4);
        Assert.Equal(long.MinValue, fixture.SnapshotLong("AcceptedCandidateSubmittedAtMs", frame4));
        Assert.Equal(long.MinValue, fixture.SnapshotLong("PendingIceMpGainUntilMs", frame4));
    }

    [Fact]
    public void B12_ReplacedActualIdAndTarget_UseActualActionForPending_AndGaugeConfirmationClears()
    {
        using var fixture = new BlmWindowFixture();
        // 受限移动窗口 + UI3 满冰 + 火苗 → 既有规则链落到 blm.gcd.movement-firestarter（瞬发火三，切火待生效）。
        var statuses = new[] { new StatusSnapshot(1, BlackMageJobFacts.FirestarterStatus, 1, 20_000, 0) };
        static ActionStateSnapshot BlockTranspose(ActionStateSnapshot state) =>
            state.ActionKey.Value == "transpose"
                ? state with { IsUsable = false, IsOffCooldown = false, CooldownDurationMs = 120_000, CooldownRemainingMs = 60_000 }
                : state;
        var uiGauge = new BlackMageGauge(0, 3, 0, 3, 0, 15_000, false, true, false, true);
        var hints = new WorldHints { IsAvailable = true, IsPositionSafe = true };
        var frame0 = BlmWindowFixture.BuildFrame(
            uiGauge, mp: 10_000, moving: true, statuses: statuses, worldHints: hints, nowMs: 5_000, actionOverride: BlockTranspose);
        fixture.Observe(frame0);

        var built = fixture.Proxy.BuildCandidates(frame0, BlmWindowFixture.WindowResolverKey, BlmWindowFixture.Epoch);
        Assert.Equal(CandidateBuildOutcome.Candidates, built.Outcome);
        var candidate = built.Batch.First;
        Assert.Equal("fire-iii", candidate.Intent.ActionKey.Value);
        Assert.True(candidate.Plan is { Count: 1 } && candidate.Plan!.Value.TryGetStep(0, out var step) && step.CastTimeMs == 0);
        Assert.Equal("None", fixture.ElementTransition(frame0));

        // 替换目标（FrozenTarget=99 而非当前目标 10）且替换实际动作（HighFireII 替代候选 FireIII）：
        // 受理/效果状态按宿主实际动作与目标记录，不按候选原键；目标被替换不导致待生效丢失。
        var attemptId = new AttemptId(2, 7);
        var accepted = new AcceptedCandidate(1, attemptId, BlackMageActions.HighFireII.CanonicalId, new FrozenTarget(99, null), 5_000)
        {
            Plan = candidate.Plan,
        };
        fixture.Accept(frame0, accepted);
        Assert.Equal(BlackMageActions.HighFireII.CanonicalId, fixture.SnapshotUInt("AcceptedCandidateActualId", frame0));

        var submittedHistory = new ExecutionHistory(new[]
        {
            new ExecutionHistoryEntry(
                Sequence: 1, AttemptId: attemptId, RequestId: null, ActionKey: candidate.Intent.ActionKey,
                ActualId: BlackMageActions.HighFireII.CanonicalId, ActorObjectId: 1, TargetObjectId: 99UL,
                TargetLocationYalms: null, OccurredAtMs: 5_000, State: ExecutionHistoryState.Submitted,
                Evidence: ExecutionEvidenceKind.RequestAccepted),
        });
        // 量谱仍显示旧灵极冰（效果尚未落地）：受理后建立“切火待生效”宽限。
        var frame1 = BlmWindowFixture.BuildFrame(
            uiGauge, mp: 10_000, moving: true, worldHints: hints, nowMs: 5_050, history: submittedHistory, actionOverride: BlockTranspose);
        fixture.Observe(frame1);
        Assert.Equal("ToAstralFire", fixture.ElementTransition(frame1));
        Assert.True(fixture.SnapshotLong("ElementTransitionUntilMs", frame1) > 5_050L);

        // 量谱观测到火相（效果确认）：待生效切态清理。
        var afGauge = new BlackMageGauge(0, 0, 3, 0, 0, 15_000, false, false, true, true);
        var frame2 = BlmWindowFixture.BuildFrame(afGauge, mp: 10_000, moving: true, worldHints: hints, nowMs: 5_200, history: submittedHistory);
        fixture.Observe(frame2);
        Assert.Equal("None", fixture.ElementTransition(frame2));
        Assert.Equal(long.MinValue, fixture.SnapshotLong("AcceptedCandidateSubmittedAtMs", frame2));
    }

    [Fact]
    public void B12_ExplicitReserveAndFruScriptCommands_BeatCoveredForecast()
    {
        var blm = LoadBlackMageReflective();
        var gauge = new BlackMageGauge(0, 0, 3, 0, 0, 15_000, false, false, true, true);
        // 覆盖充分的随机先验（真实视界 20s、零需求）：预报可放宽自动保守，但不得降低脚本显式下限/暂缓/偏好。
        var hints = new WorldHints
        {
            IsAvailable = true,
            IsPositionSafe = true,
            CasterMobility = StochasticPrior(cvarGcds: 0f, meanGcds: 0f, horizonMs: 20_000),
        };

        var scriptedPolicy = blm.CreatePolicy(null, null);
        var tracker = blm.GetTracker(scriptedPolicy);
        blm.InvokeTracker(tracker, "SetReserveInstants", 5_000L, 3, 24_000L, blm.ParseEnum("BlmReservePrefer", "Triple"), false);
        blm.InvokeTracker(tracker, "HoldLeyLines", 5_000L, 22_000L);
        blm.InvokeTracker(tracker, "SetRetracePolicy", 5_000L, blm.ParseEnum("BlmRetraceMode", "PreferMove"), 5_000L, 25_000L);
        blm.InvokeTracker(tracker, "SetAmPolicy", 5_000L, blm.ParseEnum("BlmAmMode", "Conservative"), 6.0f, 60_000L);
        blm.InvokeTracker(tracker, "SetAddRetargetMode", 5_000L, blm.ParseEnum("BlmAddRetargetMode", "BossOnly"), 120_000L);
        var scriptedFrame = BuildFrame(
            gauge, mp: 8_000, statuses: [], worldHints: hints,
            canSubmitGcd: false, canSubmitOgcd: true, actionOverride: BlockHigherOgcds);
        blm.InvokeObserve(scriptedPolicy, scriptedFrame);
        var lease = blm.GetLease(scriptedPolicy, scriptedFrame);
        Assert.True(blm.GetBoolProp(lease, "ReserveCoverageKnown"));
        Assert.False(blm.GetBoolProp(lease, "ReserveConservative")); // 仅放宽自动保守
        Assert.Equal(3, blm.GetIntProp(lease, "ReserveMinInstants"));
        Assert.Equal(3, blm.GetIntProp(lease, "CachedInstantFloor")); // 脚本下限优先于预报 0 需求
        Assert.True(blm.GetBoolProp(lease, "ReserveBlocksGreedySwift"));
        Assert.True(blm.GetBoolProp(lease, "ReserveBlocksGreedyTriple"));
        Assert.True(blm.GetBoolProp(lease, "LeyLinesHeld"));
        Assert.Equal(blm.ParseEnum("BlmRetraceMode", "PreferMove"), blm.GetProp(lease, "RetraceMode"));
        Assert.Equal(blm.ParseEnum("BlmAmMode", "Conservative"), blm.GetProp(lease, "AmMode"));
        Assert.Equal(6.0f, blm.GetSingleProp(lease, "AmMinDistanceYalms"));
        Assert.Equal(blm.ParseEnum("BlmAddRetargetMode", "BossOnly"), blm.GetProp(lease, "AddRetargetMode"));

        // 无脚本租约的同帧对照：覆盖充分且需求 0 → 放宽保守、不按预留阻断（证明上面阻断来自显式储备优先）。
        var plainPolicy = blm.CreatePolicy(null, null);
        var plainFrame = BuildFrame(
            gauge, mp: 8_000, statuses: [], worldHints: hints,
            canSubmitGcd: false, canSubmitOgcd: true, actionOverride: BlockHigherOgcds);
        blm.InvokeObserve(plainPolicy, plainFrame);
        var plainLease = blm.GetLease(plainPolicy, plainFrame);
        Assert.True(blm.GetBoolProp(plainLease, "ReserveCoverageKnown"));
        Assert.False(blm.GetBoolProp(plainLease, "ReserveConservative"));
        Assert.Equal(0, blm.GetIntProp(plainLease, "ReserveMinInstants"));
        Assert.Equal(0, blm.GetIntProp(plainLease, "CachedInstantFloor"));
        Assert.False(blm.GetBoolProp(plainLease, "ReserveBlocksGreedySwift"));
        Assert.False(blm.GetBoolProp(plainLease, "ReserveBlocksGreedyTriple"));
    }

    [Fact]
    public void B12_HorizonFromSolverBranches_ControlsCoverage_UnknownOrOverHorizonStaysConservative()
    {
        var blm = LoadBlackMageReflective();
        var gauge = new BlackMageGauge(0, 0, 3, 0, 0, 15_000, false, false, true, true);

        // 求解器分支共同视界 5s（5s 与 6s 取交集，不放大到 6s）→ 透传到 CasterMobilityHints，黑魔据此放宽保守。
        var knownResult = BlmWindowFixture.SolveBranches((5f, 0.5f), (6f, 0.5f));
        Assert.Equal(5_000, knownResult.StochasticWindowHorizonMs);
        var knownHints = MechanicsSolverHintsAdapter.Convert(in knownResult, BlmWindowFixture.CreateBranchContext()).WorldHints;
        Assert.True(knownHints.CasterMobility.HasStochasticPrior);
        Assert.Equal(5_000, knownHints.CasterMobility.StochasticWindowHorizonMs);
        var knownPolicy = blm.CreatePolicy(null, null);
        var knownFrame = BuildFrame(
            gauge, mp: 8_000, statuses: [], worldHints: knownHints, canSubmitGcd: false, canSubmitOgcd: true, actionOverride: BlockHigherOgcds);
        blm.InvokeObserve(knownPolicy, knownFrame);
        var knownLease = blm.GetLease(knownPolicy, knownFrame);
        Assert.True(blm.GetBoolProp(knownLease, "ReserveCoverageKnown"));
        Assert.False(blm.GetBoolProp(knownLease, "ReserveConservative"));

        // 参与分支之一未声明窗口（超视界/不可证）：共同视界 0，不得用另一分支的 6s 放宽 → 保持保守阻断。
        var unknownResult = BlmWindowFixture.SolveBranches((6f, 0.5f), (0f, 0.5f));
        Assert.True(unknownResult.HasStochasticPrior);
        Assert.Equal(0, unknownResult.StochasticWindowHorizonMs);
        var unknownHints = MechanicsSolverHintsAdapter.Convert(in unknownResult, BlmWindowFixture.CreateBranchContext()).WorldHints;
        Assert.Equal(0, unknownHints.CasterMobility.StochasticWindowHorizonMs);
        var unknownPolicy = blm.CreatePolicy(null, null);
        var unknownFrame = BuildFrame(
            gauge, mp: 8_000, statuses: [], worldHints: unknownHints, canSubmitGcd: false, canSubmitOgcd: true, actionOverride: BlockHigherOgcds);
        blm.InvokeObserve(unknownPolicy, unknownFrame);
        var unknownLease = blm.GetLease(unknownPolicy, unknownFrame);
        Assert.False(blm.GetBoolProp(unknownLease, "ReserveCoverageKnown"));
        Assert.True(blm.GetBoolProp(unknownLease, "ReserveConservative"));
        Assert.True(blm.GetBoolProp(unknownLease, "ReserveBlocksGreedySwift"));
        Assert.True(blm.GetBoolProp(unknownLease, "ReserveBlocksGreedyTriple"));

        // 外部先验 3s 与求解器 5s 同时存在：共同覆盖取 min=3s（不放大为 5s）。
        var mergedHints = MechanicsSolverHintsAdapter.Convert(
            in knownResult, BlmWindowFixture.CreateBranchContext(externalPrior: true, externalHorizonMs: 3_000)).WorldHints;
        Assert.Equal(3_000, mergedHints.CasterMobility.StochasticWindowHorizonMs);
        // 外部先验声明但窗口未知（0）+ 求解器 5s：不能证明共同覆盖 → 0 → 黑魔保持保守。
        var conflictedHints = MechanicsSolverHintsAdapter.Convert(
            in knownResult, BlmWindowFixture.CreateBranchContext(externalPrior: true, externalHorizonMs: 0)).WorldHints;
        Assert.Equal(0, conflictedHints.CasterMobility.StochasticWindowHorizonMs);
        var conflictedPolicy = blm.CreatePolicy(null, null);
        var conflictedFrame = BuildFrame(
            gauge, mp: 8_000, statuses: [], worldHints: conflictedHints, canSubmitGcd: false, canSubmitOgcd: true, actionOverride: BlockHigherOgcds);
        blm.InvokeObserve(conflictedPolicy, conflictedFrame);
        var conflictedLease = blm.GetLease(conflictedPolicy, conflictedFrame);
        Assert.False(blm.GetBoolProp(conflictedLease, "ReserveCoverageKnown"));
        Assert.True(blm.GetBoolProp(conflictedLease, "ReserveConservative"));
    }

    [Fact]
    public void B12_WithdrawnOrUnknownHorizon_RearmsConservative_ThenRelaxesWhenRestored()
    {
        var blm = LoadBlackMageReflective();
        var gauge = new BlackMageGauge(0, 0, 3, 0, 0, 15_000, false, false, true, true);
        var policy = blm.CreatePolicy(null, null);

        WorldHints Hints(int horizonMs) => new()
        {
            IsAvailable = true,
            IsPositionSafe = true,
            CasterMobility = StochasticPrior(cvarGcds: 0f, meanGcds: 0f, horizonMs: horizonMs),
        };

        // 覆盖充分：放宽保守。
        var relaxFrame = BuildFrame(gauge, mp: 8_000, statuses: [], worldHints: Hints(20_000), nowMs: 5_000,
            canSubmitGcd: false, canSubmitOgcd: true, actionOverride: BlockHigherOgcds);
        blm.InvokeObserve(policy, relaxFrame);
        var relaxLease = blm.GetLease(policy, relaxFrame);
        Assert.True(blm.GetBoolProp(relaxLease, "ReserveCoverageKnown"));
        Assert.False(blm.GetBoolProp(relaxLease, "ReserveConservative"));
        Assert.False(blm.GetBoolProp(relaxLease, "ReserveBlocksGreedySwift"));
        Assert.False(blm.GetBoolProp(relaxLease, "ReserveBlocksGreedyTriple"));

        // 同一策略下一帧：先验仍在但视界来源撤回/不可证（0）→ 按未知处理，重新保守阻断。
        var withdrawFrame = BuildFrame(gauge, mp: 8_000, statuses: [], worldHints: Hints(0), nowMs: 5_050,
            canSubmitGcd: false, canSubmitOgcd: true, actionOverride: BlockHigherOgcds);
        blm.InvokeObserve(policy, withdrawFrame);
        var withdrawLease = blm.GetLease(policy, withdrawFrame);
        Assert.False(blm.GetBoolProp(withdrawLease, "ReserveCoverageKnown"));
        Assert.True(blm.GetBoolProp(withdrawLease, "ReserveConservative"));
        Assert.True(blm.GetBoolProp(withdrawLease, "ReserveBlocksGreedySwift"));
        Assert.True(blm.GetBoolProp(withdrawLease, "ReserveBlocksGreedyTriple"));

        // 视界恢复：再次放宽（状态可逆，未残留旧保守/旧放宽）。
        var restoredFrame = BuildFrame(gauge, mp: 8_000, statuses: [], worldHints: Hints(20_000), nowMs: 5_100,
            canSubmitGcd: false, canSubmitOgcd: true, actionOverride: BlockHigherOgcds);
        blm.InvokeObserve(policy, restoredFrame);
        var restoredLease = blm.GetLease(policy, restoredFrame);
        Assert.True(blm.GetBoolProp(restoredLease, "ReserveCoverageKnown"));
        Assert.False(blm.GetBoolProp(restoredLease, "ReserveConservative"));
    }

    [Fact]
    public void B12_LegacyV2Path_KeepsOldResolverAndOldBudgetBehavior()
    {
        // 旧 v2 能力检查：候选/纯前瞻不启用；窗口键旧 handler NoDecision，原 blackmage-gcd 路径与旧预算/旧状态写入保持不变。
        using var legacy = new BlmWindowFixture(contractVersion: 2);
        Assert.False(legacy.Proxy.SupportsCandidates(BlmWindowFixture.WindowResolverKey));
        Assert.False(legacy.Proxy.SupportsOutlook);
        var scheduler = new CombatScheduler();
        var host = new BlmExecutionHost();
        var gauge = new BlackMageGauge(0, 2, 0, 1, 0, 15_000, false, true, false, true);
        var frame = BlmWindowFixture.BuildFrame(
            gauge, mp: 5_000, moving: true,
            worldHints: new WorldHints { IsAvailable = true, IsPositionSafe = true });

        var result = BlmWindowScheduler.Execute(scheduler, host, frame, legacy.Proxy, nowMs: 5_000);

        Assert.True(result.Succeeded, $"旧路径应正常提交，实际错误码 {result.ErrorCode}");
        Assert.Equal(new[] { "umbral-soul" }, host.RequestedKeys.ToArray());
        Assert.Single(scheduler.Attempts);
        // 旧 resolver 路径仍按原语义在决策帧立即写待生效回蓝（未受理证据门控的是新候选路径，不改变旧 v1/v2 行为）。
        Assert.NotEqual(long.MinValue, legacy.SnapshotLong("PendingIceMpGainUntilMs", frame));
        Assert.Equal(long.MinValue, legacy.SnapshotLong("AcceptedCandidateSubmittedAtMs", frame));
    }

    // ─────────────────────────── 测试辅助 ───────────────────────────

    private static CasterMobilityHints StochasticPrior(
        float cvarGcds, float meanGcds, int horizonMs, float p95DistanceYalms = 0f) => new()
    {
        Flags = CasterMobilityFlags.IsAvailable | CasterMobilityFlags.HasStochasticPrior,
        Regime = CasterMovementRegime.TurretHold,
        StochasticMoveProb = 0.8f,
        StochasticMoveDemandCvarGcds = cvarGcds,
        ExpectedInstantDemandMeanGcds = meanGcds,
        StochasticMoveDistanceP95Yalms = p95DistanceYalms,
        StochasticWindowHorizonMs = horizonMs,
    };

    private static ActionStateSnapshot BlockHigherOgcds(ActionStateSnapshot state) =>
        state.ActionKey.Value is "manafont" or "amplifier" or "ley-lines" or "triplecast" or "swiftcast"
            ? state with { IsUsable = false, IsOffCooldown = false, CurrentCharges = 0, CooldownDurationMs = 120_000, CooldownRemainingMs = 60_000 }
            : state;

    private static ActionStateSnapshot FullInstants(ActionStateSnapshot state) => state.ActionKey.Value switch
    {
        "triplecast" => state with { CurrentCharges = 2, MaximumCharges = 2, IsUsable = true, IsOffCooldown = true, NextChargeRemainingMs = 0 },
        "swiftcast" => state with { IsUsable = true, IsOffCooldown = true, CooldownRemainingMs = 0 },
        _ => state,
    };

    private static CombatFrame BuildFrame(
        BlackMageGauge gauge,
        uint mp,
        StatusSnapshot[] statuses,
        WorldHints worldHints = default,
        bool canSubmitGcd = true,
        bool canSubmitOgcd = true,
        long nowMs = 5_000,
        long? combatElapsedMs = null,
        Func<ActionStateSnapshot, ActionStateSnapshot>? actionOverride = null)
    {
        var harness = new HeadlessCombatHarness { NowMs = nowMs };
        harness.Player = new PlayerSnapshot(
            1, JobId.BlackMage, 100, Vector3.Zero, 0f, 100_000, 100_000, mp, 10_000,
            IsMoving: false, IsCasting: false, CastActionId: null, CastRemainingMs: null,
            IsDead: false, InCombat: true, CurrentTargetObjectId: DummyId)
        {
            HitboxRadiusYalms = 0.5f,
        };
        harness.CurrentTarget = new CurrentTargetSnapshot(DummyId);
        harness.Gauge = new(JobGaugeKind.BlackMage, 1, null) { BlackMage = gauge };
        harness.Encounter = new EncounterSnapshot(true, combatElapsedMs ?? nowMs, null, 1, 1, DutyState.InProgress, 1, false, true, false, 100);
        harness.Entities.Clear();
        harness.Entities.Add(new EntitySnapshot(
            DummyId, 1, CombatEntityCategory.Hostile, new Vector3(0, 0, 10), 0.5f, 0f,
            false, false, null, null, true, true, false, true, 10_000_000, 10_000_000, 0, 0, null, IsDummy: false));
        harness.Statuses.Clear();
        harness.Statuses.AddRange(statuses);
        harness.ConfigureActions(BlackMageActions.Catalog.Entries.Select(static e =>
            new ActionSamplerEntry(e.Key, e.CanonicalId, (byte)e.Kind, (byte)e.TargetCompatibility, e.RequiresReplacementResolution)).ToArray());

        CombatFrame captured = default;
        Assert.True(harness.Publish(frame => captured = frame));

        if (actionOverride is not null)
        {
            var overridden = captured.ActionStates.ToArray();
            for (var i = 0; i < overridden.Length; i++)
                overridden[i] = actionOverride(overridden[i]);
            captured = captured with { ActionStates = overridden };
        }

        return captured with
        {
            WorldHints = worldHints,
            ExecutionWindow = new ExecutionWindow(
                GcdCycle: 1,
                GcdDurationMs: 2_380,
                GcdRemainingMs: 0,
                GcdQueueOpenMs: 500,
                AnimationLockRemainingMs: 0,
                EstimatedLatencyMs: 50,
                SafetyMarginMs: 100,
                WeaveLockBudgetMs: 600,
                WeavesThatFit: canSubmitOgcd ? 2 : 0,
                AllowedWeaves: canSubmitOgcd ? 2 : 0,
                ConfirmedWeaveCount: 0,
                SubmittedWeaveReservations: 0,
                SubmittedReservations: 0,
                RemainingWeaveCapacity: canSubmitOgcd ? 2 : 0,
                CanSubmitGcd: canSubmitGcd,
                OgcdQueueOpen: canSubmitOgcd,
                CanSubmitOgcd: canSubmitOgcd,
                SecondHalfOpen: false,
                ClosedForCycle: false),
        };
    }

    private static BlackMageReflectiveHandle.BlmReflectiveHandle LoadBlackMageReflective()
    {
        var path = Path.Combine(RepositoryRoots.OutputRoot(), "Output", RepositoryRoots.Configuration, "ACR", PackageFolder, PackageAssembly);
        Assert.True(File.Exists(path), $"Built package assembly not found: {path}");
        var asm = AssemblyLoadContext.Default.LoadFromAssemblyPath(path);
        return new BlackMageReflectiveHandle.BlmReflectiveHandle(asm);
    }
}

/// <summary>黑魔预测预算测试用反射句柄（InternalsVisibleTo 只覆盖生产测试程序集，ACR 包经反射访问）。</summary>
internal static class BlackMageReflectiveHandle
{
    internal sealed class BlmReflectiveHandle
    {
        private readonly Type _policyType;
        private readonly Type _trackerType;
        private readonly MethodInfo _observeMethod;
        private readonly MethodInfo _gcdMethod;
        private readonly MethodInfo _ogcdMethod;
        private readonly MethodInfo _captureSnapshotMethod;
        private readonly PropertyInfo _trackerProp;
        private readonly Dictionary<Type, Dictionary<string, object>> _enumCache = [];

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

        public object CreatePolicy(ICombatTimeline? timeline, object? channel) =>
            Activator.CreateInstance(_policyType, [timeline, channel])!;

        public object GetTracker(object policy) => _trackerProp.GetValue(policy)!;

        public object CaptureSnapshot(object tracker, ICombatFrame frame) =>
            _captureSnapshotMethod.Invoke(tracker, [frame])!;

        public void InvokeObserve(object policy, ICombatFrame frame) =>
            _observeMethod.Invoke(policy, [frame]);

        public ResolverResult InvokeGcd(object policy, ICombatFrame frame) =>
            ((Func<ICombatFrame, ICallbackContext?, ResolverResult>)_gcdMethod.CreateDelegate(
                typeof(Func<ICombatFrame, ICallbackContext?, ResolverResult>), policy))(frame, null);

        public ResolverResult InvokeOgcd(object policy, ICombatFrame frame) =>
            ((Func<ICombatFrame, ICallbackContext?, ResolverResult>)_ogcdMethod.CreateDelegate(
                typeof(Func<ICombatFrame, ICallbackContext?, ResolverResult>), policy))(frame, null);

        public object GetLease(object policy, ICombatFrame frame) =>
            GetProp(CaptureSnapshot(GetTracker(policy), frame), "TurretLease")!;

        public void InvokeTracker(object tracker, string methodName, params object?[] args)
        {
            var methods = _trackerType.GetMethods(BindingFlags.Public | BindingFlags.Instance)
                .Where(m => m.Name == methodName && m.GetParameters().Length == args.Length)
                .ToArray();
            Assert.True(methods.Length > 0, $"Tracker method '{methodName}' with {args.Length} args not found.");
            methods[0].Invoke(tracker, args);
        }

        public object ParseEnum(string enumName, string member)
        {
            var enumType = _policyType.Assembly.GetType($"AEAssist.ACR.BlackMageAI.{enumName}", throwOnError: true)!;
            if (!_enumCache.TryGetValue(enumType, out var members))
            {
                members = new Dictionary<string, object>(StringComparer.Ordinal);
                foreach (var name in Enum.GetNames(enumType))
                    members[name] = Enum.Parse(enumType, name);
                _enumCache[enumType] = members;
            }

            Assert.True(members.TryGetValue(member, out var value), $"Enum member '{enumName}.{member}' not found.");
            return value!;
        }

        public object? GetProp(object target, string name) =>
            target.GetType().GetProperty(name, BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(target);

        public bool GetBoolProp(object target, string name) => (bool)GetProp(target, name)!;

        public int GetIntProp(object target, string name) => (int)GetProp(target, name)!;

        public long GetLongProp(object target, string name) => (long)GetProp(target, name)!;

        public float GetSingleProp(object target, string name) => (float)GetProp(target, name)!;
    }
}
