using System.Text.Json;
using AEAssist4.CombatRoutine;
using AEAssist4.CombatRoutine.Contracts;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Mechanics;

/// <summary>
/// B07 预报投影与 forecast v1 融合验收：同事件跨源去重（5.5s 重叠只计一次、多段保留）、31→30s 预算边界唤醒重算、
/// 缺视界/未知尾段不许可、容量溢出 Truncated 不截断原护栏、哈希/槽位/未知字段/歧义整份隔离且保留 v4 与现场提示、
/// 同名阶段重入/对象代次/来源切换、短视界 ≤6s 与计划 ≤60s、以及投影经 B04 会话代理进入 DecisionView。
/// </summary>
public sealed class EncounterForecastFusionTests
{
    private const string PhaseOne = "p1";

    // ── 1) 5.5s 重叠同事件只计一次 + 多段保留 + 现场修正时刻 ──

    [Fact]
    public void OverlappingFiveAndHalfSecondEventIsCountedOnceAndMultiHitSegmentsStayDistinguishable()
    {
        var input = Input(
            sampledAtMs: 10_000,
            coverage: [Cov(ForecastPartition.Movement, 0, 60_000)],
            windows:
            [
                // 轴：同一事件（EventId=42）两段命中，5.5s 与 7.5s。
                Move(eventId: 42, occurrence: 0, source: ForecastSourceKind.Timeline, start: 5_500, end: 7_000, deadline: 6_500, distance: 8f),
                Move(eventId: 42, occurrence: 1, source: ForecastSourceKind.Timeline, start: 7_500, end: 9_000, deadline: 8_500, distance: 8f),
                // 现场读条把第 0 段修正到 6.2s：应与轴第 0 段合并为一次，不得重复计预算。
                Move(eventId: 42, occurrence: 0, source: ForecastSourceKind.LiveCast, start: 6_200, end: 7_700, deadline: 7_200, distance: 8f),
            ]);
        var projection = EncounterForecastProjector.Project(in input);
        var view = projection.View;

        Assert.True(view.WindowCount == 2);
        Assert.Equal(1, projection.DedupedWindows);
        Assert.False(projection.CapacityOverflow);
        Assert.True(view.TryGetWindow(0, out var first));
        Assert.True(view.TryGetWindow(1, out var second));
        Assert.Equal(42, first.EventId);
        Assert.Equal(0, first.Occurrence);
        Assert.Equal(ForecastSourceKind.LiveCast, first.Source);
        Assert.Equal(6_200, first.StartOffsetMs);
        Assert.Equal(42, second.EventId);
        Assert.Equal(1, second.Occurrence);
        Assert.Equal(ForecastSourceKind.Timeline, second.Source);
        Assert.Equal(7_500, second.StartOffsetMs);

        // 完整事件键含 dutyKey/run/phaseVisit/eventId/occurrence/kind/affectedSubject。
        var key0 = view.EventKeyOf(in first);
        var key1 = view.EventKeyOf(in second);
        Assert.Equal("fixture", key0.DutyKey);
        Assert.Equal(1, key0.Run);
        Assert.Equal(3, key0.PhaseVisit);
        Assert.Equal(42, key0.EventId);
        Assert.Equal(0, key0.Occurrence);
        Assert.Equal(ForecastWindowKind.Move, key0.Kind);
        Assert.Equal(0UL, key0.AffectedSubject);
        Assert.NotEqual(key0, key1);

        // 5.5s 原时刻因现场修正而不再受限；6.2s 修正时刻只计一次且为现场来源。
        var atAxis = view.Query(new ForecastQuery { Partition = ForecastPartition.Movement, AtMs = 15_500, BudgetMs = -1 });
        Assert.Equal(ForecastAnswer.Allowed, atAxis.Answer);
        var atCorrected = view.Query(new ForecastQuery { Partition = ForecastPartition.Movement, AtMs = 16_200, BudgetMs = -1 });
        Assert.Equal(ForecastAnswer.Blocked, atCorrected.Answer);
        Assert.Equal(ForecastSourceKind.LiveCast, atCorrected.Source);
        Assert.Equal(1, atCorrected.MatchedWindows);
        Assert.Equal(16_200, atCorrected.NextBlockingAtMs);

        // 同动作下一次独立命中仍可见，且与第 0 段可区分。
        var atSecondHit = view.Query(new ForecastQuery { Partition = ForecastPartition.Movement, AtMs = 18_000, BudgetMs = -1 });
        Assert.Equal(ForecastAnswer.Blocked, atSecondHit.Answer);
        Assert.Equal(1, atSecondHit.MatchedWindows);
        Assert.Equal(ForecastWindowKind.Move, second.Kind);

        // 来源切换：同一事件键现场分支优先；按来源过滤可分别观察。
        var byLive = view.Query(new ForecastQuery { Partition = ForecastPartition.Movement, AtMs = 16_200, BudgetMs = -1, Source = ForecastSourceKind.LiveCast });
        Assert.Equal(ForecastAnswer.Blocked, byLive.Answer);
        var byAxisAtCorrected = view.Query(new ForecastQuery { Partition = ForecastPartition.Movement, AtMs = 16_200, BudgetMs = -1, Source = ForecastSourceKind.Timeline });
        Assert.Equal(ForecastAnswer.Allowed, byAxisAtCorrected.Answer);
        var byAxisAtAxis = view.Query(new ForecastQuery { Partition = ForecastPartition.Movement, AtMs = 15_500, BudgetMs = -1, Source = ForecastSourceKind.Timeline });
        Assert.Equal(ForecastAnswer.Allowed, byAxisAtAxis.Answer);
    }

    // ── 2) 31→30s 预算边界：即使无事件也在唤醒点重算、下一次有效决策可见 ──

    [Fact]
    public void CacheWakesAtBudgetBoundaryEvenWithoutNewEvents()
    {
        var inputAtZero = Input(
            sampledAtMs: 0,
            contentRevision: 7,
            coverage: [Cov(ForecastPartition.Movement, 0, 60_000)],
            windows: [Move(eventId: 1, occurrence: 0, source: ForecastSourceKind.ForecastAnnotation, start: 31_000, end: 33_000, deadline: 33_000)]);
        var first = EncounterForecastProjector.Project(in inputAtZero);
        Assert.Equal(1_000, first.View.NextWakeAtMs);
        Assert.Equal(ForecastAnswer.Allowed, first.View.Query(ForecastPartition.Movement, 0));

        var cache = new EncounterForecastCache();
        Assert.False(cache.TryGet(7, 1, 3, 0UL, PartyPosition.D4, 0, 0, out _));
        cache.Store(7, 1, 3, 0UL, PartyPosition.D4, 0, in first);
        Assert.Equal(1, cache.BuildCount);

        // 0.5s：同一标量键命中缓存；尚未到 30s 预算（剩余 30.5s），不产生移动需求。
        Assert.True(cache.TryGet(7, 1, 3, 0UL, PartyPosition.D4, 0, 500, out var cached));
        Assert.Equal(1, cache.HitCount);
        Assert.Equal(ForecastAnswer.Allowed, cached.View.Query(ForecastPartition.Movement, 500));

        // 1.0s：到达 nextWakeAtMs，即使事件/资源全无变化也必须重算；31s 需求已进入 30s 预算。
        Assert.False(cache.TryGet(7, 1, 3, 0UL, PartyPosition.D4, 0, 1_000, out _));
        var inputAtOneSecond = Input(
            sampledAtMs: 1_000,
            contentRevision: 7,
            coverage: [Cov(ForecastPartition.Movement, -1_000, 59_000)],
            windows: [Move(eventId: 1, occurrence: 0, source: ForecastSourceKind.ForecastAnnotation, start: 30_000, end: 32_000, deadline: 32_000)]);
        var rebuilt = EncounterForecastProjector.Project(in inputAtOneSecond);
        cache.Store(7, 1, 3, 0UL, PartyPosition.D4, 0, in rebuilt);
        Assert.Equal(2, cache.BuildCount);
        var atOneSecond = rebuilt.View.Query(new ForecastQuery { Partition = ForecastPartition.Movement, AtMs = 1_000 });
        Assert.Equal(ForecastAnswer.Blocked, atOneSecond.Answer);
        Assert.Equal(1, atOneSecond.MatchedWindows);
        Assert.Equal(31_000, atOneSecond.NextBlockingAtMs);

        // 窗口结束后不再保留过期需求（覆盖完整且无窗口 → 允许）。
        var afterWindow = rebuilt.View.Query(new ForecastQuery { Partition = ForecastPartition.Movement, AtMs = 35_000, BudgetMs = -1 });
        Assert.Equal(ForecastAnswer.Allowed, afterWindow.Answer);
    }

    [Fact]
    public void RuntimeRecomputesAtWakeForPhaseRelativeAnnotationWithoutNewEvents()
    {
        var (schedule, annotation, _) = BuildAnnotatedSchedule(
            """
            {
              "schemaVersion": 1, "dutyKey": "fixture", "encounterId": "fixture", "encounterHash": "__HASH__",
              "coverage": [{"phaseId":"p1","kind":"move","slots":["D4"],"startMs":0,"endMs":60000}],
              "windows": [{"id":"late-cross","phaseId":"p1","kind":"move","slots":["D4"],"startMs":31000,"endMs":35000,"deadlineMs":33000,"distanceYalms":8,"continuous":true}]
            }
            """);
        var runtime = new EncounterForecastRuntime();

        var atZero = Frame(sampledAtMs: 0, partyPosition: PartyPosition.D4);
        runtime.Resolve(atZero, schedule, new TimelinePhaseState(PhaseOne, 0, 0), 1, default, annotation, 11, out var view0, out var constraints0);
        Assert.True(constraints0.IsAvailable);
        Assert.Equal(1_000, view0.NextWakeAtMs);
        Assert.Equal(ForecastAnswer.Allowed, view0.Query(ForecastPartition.Movement, 0));
        Assert.Equal(1, runtime.BuildCount);

        // 0.5s：标量键一致且未到唤醒点 → 缓存命中，不重算。
        var halved = Frame(sampledAtMs: 500, partyPosition: PartyPosition.D4);
        runtime.Resolve(halved, schedule, new TimelinePhaseState(PhaseOne, 500, 0), 1, default, annotation, 11, out var viewHalf, out _);
        Assert.Equal(1, runtime.BuildCount);
        Assert.Equal(1, runtime.HitCount);
        Assert.Equal(ForecastAnswer.Allowed, viewHalf.Query(ForecastPartition.Movement, 500));

        // 1.0s：唤醒点到达，即使无新事件也重算；31s 需求进入 30s 预算，下一次有效决策可见。
        var atOne = Frame(sampledAtMs: 1_000, partyPosition: PartyPosition.D4);
        runtime.Resolve(atOne, schedule, new TimelinePhaseState(PhaseOne, 1_000, 0), 1, default, annotation, 11, out var view1, out _);
        Assert.Equal(2, runtime.BuildCount);
        Assert.Equal(1_000, view1.SampledAtMs);
        Assert.Equal(30_000, view1.GetWindow(0).StartOffsetMs);
        var blocked = view1.Query(new ForecastQuery { Partition = ForecastPartition.Movement, AtMs = 1_000 });
        Assert.Equal(ForecastAnswer.Blocked, blocked.Answer);
        Assert.Equal(31_000, blocked.NextBlockingAtMs);

        // 同名阶段重入（TransitionCount 递增）换代：不沿用旧访问的预测；缓存键含 phaseVisit，必须重算。
        var reentered = Frame(sampledAtMs: 1_100, partyPosition: PartyPosition.D4);
        runtime.Resolve(reentered, schedule, new TimelinePhaseState(PhaseOne, 0, 1), 1, default, annotation, 11, out var viewReentered, out _);
        Assert.Equal(3, runtime.BuildCount);
        Assert.Equal(1, viewReentered.PhaseVisit);
        Assert.True(viewReentered.MatchesGeneration(1, 1, PhaseOne));
        Assert.Equal(ForecastAnswer.Unknown, viewReentered.QueryGeneration(ForecastPartition.Movement, 1_100, 1, 0, PhaseOne).Answer);
        var staleVisit = view1.QueryGeneration(ForecastPartition.Movement, 1_100, 1, 1, PhaseOne);
        Assert.Equal(ForecastAnswer.Unknown, staleVisit.Answer);
        Assert.True(staleVisit.GenerationMismatch);

        // run 换代（团灭/重进）清空会话缓存，旧视图不得被套用。
        runtime.Resolve(reentered, schedule, new TimelinePhaseState(PhaseOne, 0, 1), 2, default, annotation, 11, out var viewNewRun, out _);
        Assert.Equal(4, runtime.BuildCount);
        Assert.Equal(2, viewNewRun.RunGeneration);
        Assert.Equal(ForecastAnswer.Unknown, view1.QueryGeneration(ForecastPartition.Movement, 1_100, 2, 1, PhaseOne).Answer);
    }

    // ── 3) 缺视界与未知尾段：不臆造长期、不发放肯定许可 ──

    [Fact]
    public void MissingHorizonAndUnknownTailNeverGrantPermission()
    {
        // 只有 24s 覆盖：20s 预算可肯定，30s 预算因缺视界未知；两者都不能宣称 60s 安全。
        var partialHorizon = Input(
            sampledAtMs: 1_000,
            coverage: [Cov(ForecastPartition.Movement, 0, 24_000)],
            windows: []);
        var view = EncounterForecastProjector.Project(in partialHorizon).View;
        Assert.Equal(ForecastCoverage.Known, view.GetCoverage(ForecastPartition.Movement));
        var within = view.Query(new ForecastQuery { Partition = ForecastPartition.Movement, AtMs = 1_000, BudgetMs = 20_000 });
        Assert.Equal(ForecastAnswer.Allowed, within.Answer);
        Assert.Equal(25_000, within.DeadlineMs);
        var beyondHorizon = view.Query(new ForecastQuery { Partition = ForecastPartition.Movement, AtMs = 1_000 });
        Assert.Equal(ForecastAnswer.Unknown, beyondHorizon.Answer);
        Assert.Equal(25_000, beyondHorizon.DeadlineMs);

        // 未声明覆盖：空 -> 未知（不是"无移动"）；仅单个有效窗口能提供正向需求，窗口外仍未知。
        var uncoveredEmpty = EncounterForecastProjector.Project(Input(sampledAtMs: 0, windows: [])).View;
        Assert.Equal(ForecastCoverage.Unknown, uncoveredEmpty.GetCoverage(ForecastPartition.Movement));
        Assert.Equal(ForecastAnswer.Unknown, uncoveredEmpty.Query(ForecastPartition.Movement, 0));

        var singleWindow = EncounterForecastProjector.Project(Input(
            sampledAtMs: 0,
            windows: [Move(eventId: 5, occurrence: 0, source: ForecastSourceKind.ForecastAnnotation, start: 16_000, end: 21_000, deadline: 19_000)])).View;
        Assert.Equal(ForecastCoverage.Unknown, singleWindow.GetCoverage(ForecastPartition.Movement));
        var onWindow = singleWindow.Query(new ForecastQuery { Partition = ForecastPartition.Movement, AtMs = 18_000, BudgetMs = -1 });
        Assert.Equal(ForecastAnswer.Blocked, onWindow.Answer);
        Assert.Equal(ForecastSourceKind.ForecastAnnotation, onWindow.Source);
        Assert.Equal(ForecastAnswer.Unknown, singleWindow.Query(new ForecastQuery { Partition = ForecastPartition.Movement, AtMs = 30_000, BudgetMs = -1 }).Answer);

        // 明确完整覆盖且无条目才可报告"没有计划移动需求"，但仍不代表几何安全。
        var coveredEmpty = EncounterForecastProjector.Project(Input(
            sampledAtMs: 0,
            coverage: [Cov(ForecastPartition.Movement, 0, 60_000)],
            windows: [])).View;
        Assert.Equal(ForecastAnswer.Allowed, coveredEmpty.Query(ForecastPartition.Movement, 0));
        Assert.Equal(ForecastAnswer.Unknown, coveredEmpty.Query(ForecastPartition.Hazard, 0));

        // 计划窗口不超过 60s：59s 在可证视界内（60s 预算可见），60.001s 的需求被排除、不产生肯定或否定证据。
        var longPlan = EncounterForecastProjector.Project(Input(
            sampledAtMs: 0,
            coverage: [Cov(ForecastPartition.Movement, 0, 60_000)],
            windows:
            [
                Move(eventId: 60, occurrence: 0, source: ForecastSourceKind.Timeline, start: 59_000, end: 59_500, deadline: 59_200),
                Move(eventId: 61, occurrence: 0, source: ForecastSourceKind.Timeline, start: 60_001, end: 60_500, deadline: 60_200),
            ])).View;
        Assert.Equal(1, longPlan.WindowCount);
        Assert.Equal(59_000, longPlan.GetWindow(0).StartOffsetMs);
        Assert.Equal(29_000, longPlan.NextWakeAtMs);
        Assert.Equal(ForecastAnswer.Allowed, longPlan.Query(new ForecastQuery { Partition = ForecastPartition.Movement, AtMs = 0, BudgetMs = 30_000 }).Answer);
        Assert.Equal(ForecastAnswer.Blocked, longPlan.Query(new ForecastQuery { Partition = ForecastPartition.Movement, AtMs = 0, BudgetMs = 60_000 }).Answer);
    }

    // ── 4) 短视界 ≤6s 几何、CanHardcastAt/IsTargetableAt、多目标停手与硬禁止优先 ──

    [Fact]
    public void ShortGeometryHorizonHardProhibitionAndTargetabilityQuerySemantics()
    {
        Assert.Equal(6_000, ForecastLimits.ShortHorizonMs);
        Assert.Equal(60_000, ForecastLimits.PlanHorizonMs);
        Assert.Equal(64, ForecastLimits.MaxWindows);
        Assert.Equal(8, ForecastLimits.MaxSiteBranchesPerGroup);
        Assert.Equal(30_000, ForecastLimits.MovementBudgetMs);

        var input = Input(
            sampledAtMs: 0,
            run: 2,
            phaseVisit: 5,
            coverage:
            [
                Cov(ForecastPartition.Movement, 0, 60_000),
                Cov(ForecastPartition.Station, 0, 60_000),
                Cov(ForecastPartition.Hazard, 0, 6_000),
                Cov(ForecastPartition.Targetable, 0, 6_000),
            ],
            windows:
            [
                Hazard(eventId: 70, source: ForecastSourceKind.Timeline, start: 4_000, end: 5_000),
                TargetUntargetable(eventId: 71, subject: 7UL, source: ForecastSourceKind.Timeline, start: 2_000, end: 4_000),
                Move(eventId: 72, occurrence: 0, source: ForecastSourceKind.ForecastAnnotation, start: 3_000, end: 4_000, deadline: 3_500),
            ]);
        var projection = EncounterForecastProjector.Project(in input);
        var view = projection.View;

        // 读条：硬危险/移动阻挡区间内受限；Known 短期证据内允许；超过 6s 或覆盖不足未知。
        Assert.Equal(ForecastAnswer.Blocked, view.CanHardcastAt(4_200, 500, out var blockedCast));
        Assert.Equal(ForecastAnswer.Blocked, blockedCast.Answer);
        Assert.Equal(ForecastSourceKind.Timeline, blockedCast.Source);
        Assert.Equal(ForecastAnswer.Blocked, view.CanHardcastAt(2_900, 500));
        Assert.Equal(ForecastAnswer.Allowed, view.CanHardcastAt(0, 1_500));
        Assert.Equal(ForecastAnswer.Allowed, view.CanHardcastAt(5_000, 1_000));
        Assert.Equal(ForecastAnswer.Unknown, view.CanHardcastAt(5_000, 1_500));
        Assert.Equal(ForecastAnswer.Unknown, view.CanHardcastAt(0, 0));
        Assert.False(view.ActionLocked);

        // 可选中性必须带目标；主目标不可选中不解释为全局停手；未知目标/未知覆盖不发放允许。
        Assert.Equal(ForecastAnswer.Blocked, view.IsTargetableAt(7UL, 2_500, out var primaryEvidence));
        Assert.Equal(ForecastSourceKind.Timeline, primaryEvidence.Source);
        Assert.Equal(ForecastAnswer.Allowed, view.IsTargetableAt(8UL, 2_500));
        Assert.Equal(ForecastAnswer.Unknown, view.IsTargetableAt(0UL, 2_500));
        Assert.Equal(ForecastAnswer.Unknown, view.IsTargetableAt(7UL, 6_500));

        // 硬禁止优先于未知与许可：没有危险覆盖时，已知硬危险窗口仍返回受限；未知不作为允许。
        var noCoverage = EncounterForecastProjector.Project(Input(
            sampledAtMs: 0,
            windows: [Hazard(eventId: 80, source: ForecastSourceKind.Timeline, start: 1_000, end: 2_000)])).View;
        Assert.Equal(ForecastCoverage.Unknown, noCoverage.GetCoverage(ForecastPartition.Hazard));
        Assert.Equal(ForecastAnswer.Blocked, noCoverage.Query(ForecastPartition.Hazard, 1_500));
        Assert.Equal(ForecastAnswer.Unknown, noCoverage.Query(ForecastPartition.Hazard, 3_000));
        Assert.Equal(ForecastAnswer.Unknown, noCoverage.CanHardcastAt(3_000, 500));

        // 软驻留偏好不得覆盖硬危险/移动：Station 查询受限。
        Assert.Equal(ForecastAnswer.Blocked, view.Query(ForecastPartition.Station, 4_200));
        Assert.Equal(ForecastAnswer.Blocked, view.Query(ForecastPartition.Station, 3_500));
        Assert.Equal(ForecastAnswer.Allowed, view.Query(new ForecastQuery { Partition = ForecastPartition.Station, AtMs = 0, BudgetMs = -1 }).Answer);

        // 过期/早于采样时点一律未知。
        Assert.Equal(ForecastAnswer.Unknown, view.Query(ForecastPartition.Hazard, 6_000));
        Assert.Equal(ForecastAnswer.Unknown, view.Query(ForecastPartition.Hazard, -1));
        Assert.Equal(ForecastCoverage.Unknown, view.GetCoverage((ForecastPartition)99));
    }

    [Fact]
    public void GenerationAndObjectFiltersRejectStalePredictions()
    {
        var input = Input(
            sampledAtMs: 0,
            run: 3,
            phaseVisit: 9,
            coverage: [Cov(ForecastPartition.Movement, 0, 60_000)],
            windows: [Move(eventId: 5, occurrence: 0, source: ForecastSourceKind.Timeline, start: 5_000, end: 6_000, deadline: 5_500)]);
        var view = EncounterForecastProjector.Project(in input).View;

        Assert.True(view.MatchesGeneration(3, 9, PhaseOne));
        Assert.False(view.MatchesGeneration(4, 9, PhaseOne));
        Assert.False(view.MatchesGeneration(3, 10, PhaseOne));
        Assert.False(view.MatchesGeneration(3, 9, "p2"));

        var same = view.QueryGeneration(ForecastPartition.Movement, 5_500, 3, 9, PhaseOne);
        Assert.Equal(ForecastAnswer.Blocked, same.Answer);
        Assert.False(same.GenerationMismatch);

        // 同名阶段重入换代（phaseVisit 变化）或换 run 后，旧代查询必须未知且不得套用。
        var staleVisit = view.QueryGeneration(ForecastPartition.Movement, 5_500, 3, 10, PhaseOne);
        Assert.Equal(ForecastAnswer.Unknown, staleVisit.Answer);
        Assert.True(staleVisit.GenerationMismatch);
        var staleRun = view.QueryGeneration(ForecastPartition.Movement, 5_500, 4, 9, PhaseOne);
        Assert.Equal(ForecastAnswer.Unknown, staleRun.Answer);
        Assert.True(staleRun.GenerationMismatch);

        // 对象过滤：非目标分区的对象限定窗口（disengage 目标 7）不匹配其他对象/全员查询。
        var objectScoped = EncounterForecastProjector.Project(Input(
            sampledAtMs: 0,
            coverage: [Cov(ForecastPartition.Movement, 0, 60_000)],
            windows: [Disengage(eventId: 6, subject: 7UL, source: ForecastSourceKind.ForecastAnnotation, start: 9_000, end: 10_000, minRange: 3f, maxRange: 12f)])).View;
        Assert.Equal(ForecastAnswer.Blocked, objectScoped.Query(new ForecastQuery { Partition = ForecastPartition.Movement, AtMs = 9_500, BudgetMs = -1, SubjectId = 7UL }).Answer);
        Assert.Equal(ForecastAnswer.Allowed, objectScoped.Query(new ForecastQuery { Partition = ForecastPartition.Movement, AtMs = 9_500, BudgetMs = -1, SubjectId = 8UL }).Answer);
        Assert.Equal(ForecastAnswer.Allowed, objectScoped.Query(new ForecastQuery { Partition = ForecastPartition.Movement, AtMs = 9_500, BudgetMs = -1, SubjectId = 0UL }).Answer);
    }

    // ── 5) 容量溢出与现场分支上限：标 Truncated、保留近端硬限制、不截断原护栏输入 ──

    [Fact]
    public void ReadOnlyForecastScansStopAtTheDeclaredCountOrBufferEnd()
    {
        const int last = ForecastLimits.MaxWindows - 1;
        ForecastWindowBuffer64 buffer = default;
        buffer[last] = new ForecastWindow
        {
            Kind = ForecastWindowKind.Move,
            Source = ForecastSourceKind.Timeline,
            StartOffsetMs = 100,
            EndOffsetMs = 700
        };
        var windows = new ForecastWindowList(in buffer, last);
        var partial = new EncounterForecastView
        {
            IsAvailable = true,
            Windows = windows,
            HazardCoverage = ForecastCoverage.Known,
            HazardEvidenceEndMs = 2_000
        };

        var sampled = partial with { SampledAtMs = 100 };
        var past = sampled.Query(new ForecastQuery { Partition = ForecastPartition.Movement, AtMs = 99 });
        Assert.Equal(ForecastAnswer.Unknown, past.Answer);
        Assert.True(past.IsExpired);

        Assert.False(partial.TryGetWindow(last, out _));
        Assert.Equal(ForecastAnswer.Unknown, partial.Query(ForecastPartition.Movement, 200));
        Assert.Equal(ForecastAnswer.Allowed, partial.CanHardcastAt(200, 300));

        var full = partial with { Windows = windows with { Count = byte.MaxValue } };
        Assert.Equal(ForecastLimits.MaxWindows, full.WindowCount);
        Assert.Equal(ForecastWindowKind.Move, full.GetWindow(last).Kind);
        Assert.False(full.TryGetWindow(last + 1, out _));
        Assert.Equal(ForecastAnswer.Blocked, full.Query(ForecastPartition.Movement, 200));
        Assert.Equal(ForecastAnswer.Blocked, full.CanHardcastAt(200, 300, out var evidence));
        Assert.Equal(1, evidence.MatchedWindows);
        Assert.Equal(700, evidence.DeadlineMs);
        Assert.Equal(ForecastAnswer.Allowed, full.CanHardcastAt(700, 300));
        Assert.Equal(ForecastAnswer.Allowed, partial.CanHardcastAt(200, 300));
    }

    [Fact]
    public void CapacityOverflowMarksTruncatedAndNeverAllowsWhileKeepingOriginalInputs()
    {
        var windows = new List<ForecastInputWindow>(71);
        windows.Add(Hazard(eventId: 900, source: ForecastSourceKind.Timeline, start: 100, end: 900));
        for (var index = 0; index < 70; index++)
        {
            windows.Add(Move(
                eventId: index + 1,
                occurrence: 0,
                source: ForecastSourceKind.ForecastAnnotation,
                start: 1_000 + index * 500,
                end: 1_400 + index * 500,
                deadline: 1_200 + index * 500));
        }

        var input = Input(
            sampledAtMs: 0,
            coverage:
            [
                Cov(ForecastPartition.Movement, 0, 60_000),
                Cov(ForecastPartition.Station, 0, 60_000),
                Cov(ForecastPartition.Hazard, 0, 6_000),
            ],
            windows: windows);
        var projection = EncounterForecastProjector.Project(in input);
        var view = projection.View;

        Assert.True(projection.CapacityOverflow);
        Assert.Equal(7, projection.DroppedWindows);
        Assert.Equal(ForecastLimits.MaxWindows, view.WindowCount);
        Assert.True(input.Windows.Count == 71); // 原护栏输入未被截断/改写
        Assert.True(windows.Count == 71);

        // 受影响分区 Truncated 且不发放肯定许可；未受影响分区保持 Known。
        Assert.Equal(ForecastCoverage.Truncated, view.GetCoverage(ForecastPartition.Movement));
        Assert.Equal(ForecastCoverage.Known, view.GetCoverage(ForecastPartition.Hazard));
        Assert.Equal(ForecastCoverage.Known, view.GetCoverage(ForecastPartition.Station));

        // 保近端硬限制：硬危险仍保留并可阻断读条。
        Assert.True(view.TryGetWindow(0, out var firstWindow));
        Assert.Equal(ForecastWindowKind.Hazard, firstWindow.Kind);
        Assert.True(firstWindow.IsHard);
        Assert.Equal(ForecastAnswer.Blocked, view.CanHardcastAt(200, 300));
        Assert.Equal(ForecastAnswer.Allowed, view.CanHardcastAt(0, 50));

        // 被截断区间的非命中去向必须是 Unknown（即便覆盖声明原本完整），不能因未命中窗口而允许。
        var truncatedMiss = view.Query(new ForecastQuery { Partition = ForecastPartition.Movement, AtMs = 45_000, BudgetMs = -1 });
        Assert.Equal(ForecastAnswer.Unknown, truncatedMiss.Answer);
        Assert.Equal(ForecastCoverage.Truncated, truncatedMiss.Coverage);
        // 仍在缓冲区内的近端窗口依旧可报告受限（正面需求不被截断丢弃）。
        var nearDemand = view.Query(new ForecastQuery { Partition = ForecastPartition.Movement, AtMs = 1_200, BudgetMs = -1 });
        Assert.Equal(ForecastAnswer.Blocked, nearDemand.Answer);

        // 同组现场分支最多 8 个：超出部分丢弃并标记 Station Truncated。
        var branchWindows = new List<ForecastInputWindow>();
        for (var index = 0; index < 10; index++)
        {
            branchWindows.Add(new ForecastInputWindow
            {
                Source = ForecastSourceKind.SiteBranch,
                Kind = ForecastWindowKind.Station,
                EventId = 500 + index,
                Occurrence = 0,
                StartOffsetMs = 0,
                EndOffsetMs = 5_000,
                DeadlineOffsetMs = 0,
                Probability = 1f,
                BranchGroup = 77
            });
        }

        var branchInput = Input(sampledAtMs: 0, coverage: [Cov(ForecastPartition.Station, 0, 60_000)], windows: branchWindows);
        var branchProjection = EncounterForecastProjector.Project(in branchInput);
        Assert.True(branchProjection.CapacityOverflow);
        Assert.Equal(2, branchProjection.DroppedWindows);
        Assert.Equal(8, branchProjection.View.WindowCount);
        Assert.Equal(ForecastCoverage.Truncated, branchProjection.View.GetCoverage(ForecastPartition.Station));
        Assert.True(branchInput.Windows.Count == 10);
        Assert.Equal(ForecastAnswer.Unknown, branchProjection.View.Query(ForecastPartition.Station, 0));
    }

    // ── 6) forecast v1 伴随文件：解析、绑定、隔离与合法 v4 无 forecast 通过 ──

    [Fact]
    public void ForecastDocumentParserAcceptsValidV1AndRejectsUnknownFieldsVersionsAndMalformedFields()
    {
        const string valid = """
            {
              "schemaVersion": 1, "dutyKey": "fixture", "encounterId": "fixture",
              "encounterHash": "0123456789abcdef",
              "coverage": [{"phaseId":"p1","kind":"move","slots":["D4"],"startMs":0,"endMs":24000}],
              "windows": [
                {"id":"cross","phaseId":"p1","kind":"move","slots":["D4"],"startMs":16000,"endMs":21000,"deadlineMs":19000,"distanceYalms":8,"continuous":true},
                {"id":"out","phaseId":"p1","kind":"disengage","slots":["*"],"startMs":2000,"endMs":3000,"minRangeYalms":3,"maxRangeYalms":10,"targetKey":"boss"},
                {"id":"stay","phaseId":"p1","kind":"station","slots":["D4","H1"],"startMs":0,"endMs":6000,"anchorKey":"anchor.a"}
              ]
            }
            """;
        Assert.True(EncounterForecastDocument.TryParse(valid, out var annotation, out var issues, "fixture.forecast.json"));
        Assert.NotNull(annotation);
        Assert.Empty(issues);
        Assert.Single(annotation!.Coverage);
        Assert.Equal(ForecastWindowKind.Move, annotation.Windows[0].Kind);
        Assert.Equal(16_000, annotation.Windows[0].StartMs);
        Assert.Equal(19_000, annotation.Windows[0].DeadlineMs);
        Assert.True(annotation.Windows[1].Slots == PartyPositionMask.All);
        Assert.Equal(PartyPositionMask.D4 | PartyPositionMask.H1, annotation.Windows[2].Slots);
        Assert.True(annotation.ContentRevision > 0);
        Assert.Equal(annotation.ContentRevision, EncounterForecastDocument.TryParse(valid, out var again, out _, "fixture") ? again!.ContentRevision : -1);
        Assert.True(annotation.AppliesToStrategy("any"));

        static void AssertRejected(string json, string expectedCode)
        {
            Assert.False(EncounterForecastDocument.TryParse(json, out var parsed, out var found, "bad.forecast.json"));
            Assert.Null(parsed);
            Assert.Contains(found, issue => issue.IsError && issue.Code == expectedCode);
        }

        AssertRejected(valid.Replace("\"schemaVersion\": 1", "\"schemaVersion\": 2", StringComparison.Ordinal), "FORECAST-UNKNOWN-VERSION");
        AssertRejected(valid.Replace("\"schemaVersion\": 1,", "\"schemaVersion\": 1, \"extra\": true,", StringComparison.Ordinal), "FORECAST-UNKNOWN-FIELD");
        AssertRejected(valid.Replace("\"distanceYalms\":8,", "\"distanceYalms\":8, \"bogus\":1,", StringComparison.Ordinal), "FORECAST-UNKNOWN-FIELD");
        AssertRejected(valid.Replace("\"slots\":[\"D4\"],\"startMs\":16000", "\"slots\":[],\"startMs\":16000", StringComparison.Ordinal), "FORECAST-INVALID-SLOT");
        AssertRejected(valid.Replace("\"slots\":[\"D4\"],\"startMs\":16000", "\"slots\":[\"D9\"],\"startMs\":16000", StringComparison.Ordinal), "FORECAST-INVALID-SLOT");
        AssertRejected(valid.Replace("\"deadlineMs\":19000", "\"deadlineMs\":22000", StringComparison.Ordinal), "FORECAST-RANGE");
        AssertRejected(valid.Replace("\"startMs\":16000,\"endMs\":21000", "\"startMs\":21000,\"endMs\":16000", StringComparison.Ordinal), "FORECAST-RANGE");
        AssertRejected(valid.Replace("\"minRangeYalms\":3,\"maxRangeYalms\":10", "\"minRangeYalms\":12,\"maxRangeYalms\":10", StringComparison.Ordinal), "FORECAST-RANGE");
        AssertRejected(valid.Replace("\"id\":\"cross\"", "\"id\":\"out\"", StringComparison.Ordinal), "FORECAST-DUPLICATE-ID");
        AssertRejected(valid.Replace("\"phaseId\":\"p1\",\"kind\":\"station\"", "\"phaseId\":\"p1\",\"kind\":\"teleport\"", StringComparison.Ordinal), "FORECAST-RANGE");
        AssertRejected(valid.Replace("\"continuous\":true", "\"continuous\":true, \"moveDemand\":{}", StringComparison.Ordinal), "FORECAST-UNKNOWN-FIELD");

        Assert.False(EncounterForecastDocument.TryParse("{}", out _, out var missing, "empty"));
        Assert.NotEmpty(missing);
        Assert.False(EncounterForecastDocument.TryParse("not json", out _, out var invalidJson, "bad"));
        Assert.Contains(invalidJson, issue => issue.Code == "FORECAST-JSON");
    }

    [Fact]
    public void CompanionFileLoadsAndBindsToSelectedEncounterAxisWithoutChangingScheduleHash()
    {
        using var dir = new TemporaryDirectory();
        var encounterPath = WriteEncounter(dir.Path, "m10s", includePhase: true);
        var hash = HashOfEncounterFile(encounterPath);
        var forecastPath = WriteForecast(dir.Path, "m10s", """
            {
              "schemaVersion": 1, "dutyKey": "m10s", "encounterId": "m10s", "encounterHash": "__HASH__",
              "coverage": [{"phaseId":"p1","kind":"move","slots":["D4"],"startMs":0,"endMs":60000}],
              "windows": [{"id":"cross","phaseId":"p1","kind":"move","slots":["D4"],"startMs":16000,"endMs":21000,"deadlineMs":19000,"distanceYalms":8,"continuous":true}]
            }
            """, hash);

        var loaded = LoadEncounter(encounterPath);
        Assert.Equal(EncounterTimelineLoadOutcome.Loaded, loaded.Outcome);
        Assert.NotNull(loaded.Publication?.Schedule);
        Assert.NotNull(loaded.Publication!.ForecastAnnotation);
        Assert.Equal(forecastPath, loaded.Publication.ForecastSourcePath);
        Assert.Null(loaded.Publication.ForecastIsolationReason);
        Assert.True(loaded.Publication.ForecastContentRevision > 0);

        // forecast 不进入 TimelineScheduleHash，也不作为轴候选。
        var schedule = loaded.Publication.Schedule!;
        Assert.Equal(hash, TimelineScheduleHash.Of(schedule));
        Assert.DoesNotContain(new EncounterTimelineLoader().FindCandidates(dir.Path, 1323, "blm"), candidate => candidate.FilePath.EndsWith(".forecast.json", StringComparison.OrdinalIgnoreCase));

        // 绑定到当前所选副本轴与槽位：D4 可见需求，其他槽位无覆盖/无窗口（未知，不错误放行）。
        var runtime = new EncounterForecastRuntime();
        runtime.Resolve(Frame(sampledAtMs: 0, partyPosition: PartyPosition.D4), schedule, new TimelinePhaseState(PhaseOne, 0, 0), 1, default, loaded.Publication.ForecastAnnotation, loaded.Publication.ForecastContentRevision, out var d4View, out _);
        Assert.True(d4View.IsAvailable);
        Assert.Equal(ForecastCoverage.Known, d4View.GetCoverage(ForecastPartition.Movement));
        Assert.Equal(ForecastAnswer.Blocked, d4View.Query(new ForecastQuery { Partition = ForecastPartition.Movement, AtMs = 17_000, BudgetMs = -1 }).Answer);
        Assert.Equal("m10s", d4View.DutyKey);

        var runtimeH1 = new EncounterForecastRuntime();
        runtimeH1.Resolve(Frame(sampledAtMs: 0, partyPosition: PartyPosition.H1), schedule, new TimelinePhaseState(PhaseOne, 0, 0), 1, default, loaded.Publication.ForecastAnnotation, loaded.Publication.ForecastContentRevision, out var h1View, out _);
        Assert.Equal(ForecastCoverage.Unknown, h1View.GetCoverage(ForecastPartition.Movement));
        Assert.Equal(ForecastAnswer.Unknown, h1View.Query(new ForecastQuery { Partition = ForecastPartition.Movement, AtMs = 17_000, BudgetMs = -1 }).Answer);

        // 合法 v4 无 forecast：照常加载，不产生隔离原因。
        File.Delete(forecastPath);
        var withoutForecast = LoadEncounter(encounterPath);
        Assert.Equal(EncounterTimelineLoadOutcome.Loaded, withoutForecast.Outcome);
        Assert.Null(withoutForecast.Publication!.ForecastAnnotation);
        Assert.Null(withoutForecast.Publication.ForecastIsolationReason);
        Assert.Equal(hash, TimelineScheduleHash.Of(withoutForecast.Publication.Schedule!));
    }

    [Fact]
    public void MismatchedOrMalformedCompanionIsIsolatedAsWholeWhileV4AndSiteHintsRemain()
    {
        using var dir = new TemporaryDirectory();
        var encounterPath = WriteEncounter(dir.Path, "m10s", includePhase: true);
        var hash = HashOfEncounterFile(encounterPath);
        var originalEncounterHash = TimelineScheduleHash.Of(ReadSchedule(encounterPath));

        // 哈希失配：整份隔离；v4 轴照常加载，现场提示照常投影。
        WriteForecast(dir.Path, "m10s", """
            {
              "schemaVersion": 1, "dutyKey": "m10s", "encounterId": "m10s", "encounterHash": "deadbeef00000000",
              "coverage": [{"phaseId":"p1","kind":"move","slots":["D4"],"startMs":0,"endMs":60000}],
              "windows": [{"id":"cross","phaseId":"p1","kind":"move","slots":["D4"],"startMs":16000,"endMs":21000,"deadlineMs":19000,"distanceYalms":8,"continuous":true}]
            }
            """, hash);
        var mismatch = LoadEncounter(encounterPath);
        Assert.Equal(EncounterTimelineLoadOutcome.Loaded, mismatch.Outcome);
        Assert.NotNull(mismatch.Publication?.Schedule);
        Assert.Null(mismatch.Publication!.ForecastAnnotation);
        Assert.Contains("FORECAST-HASH-MISMATCH", mismatch.Publication.ForecastIsolationReason, StringComparison.Ordinal);
        Assert.Contains("m10s.forecast.json", mismatch.Publication.ForecastSourcePath!, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(originalEncounterHash, TimelineScheduleHash.Of(mismatch.Publication.Schedule!));

        // v4 + 现场提示保留：注解被隔离后，WorldHints 的分段停手仍进入同一投影并优先于未知。
        var hintsFrame = Frame(
            sampledAtMs: 0,
            partyPosition: PartyPosition.D4,
            worldHints: new WorldHints
            {
                IsAvailable = true,
                NextDowntimeInMs = 2_000,
                NextDowntimeEndInMs = 5_000,
                NextRaidwideInMs = 3_000,
                NextTankBusterInMs = null,
                NextPersonalDamageInMs = null
            });
        var runtime = new EncounterForecastRuntime();
        runtime.Resolve(hintsFrame, mismatch.Publication.Schedule, new TimelinePhaseState(PhaseOne, 0, 0), 1, default, mismatch.Publication.ForecastAnnotation, mismatch.Publication.ForecastContentRevision, out var view, out var constraints);
        Assert.True(view.IsAvailable);
        Assert.True(constraints.IsAvailable);
        var hintsDowntime = view.Query(new ForecastQuery { Partition = ForecastPartition.Hazard, AtMs = 2_500 });
        Assert.Equal(ForecastAnswer.Blocked, hintsDowntime.Answer);
        Assert.Equal(ForecastSourceKind.Downtime, hintsDowntime.Source);
        Assert.Equal(ForecastCoverage.Unknown, view.GetCoverage(ForecastPartition.Movement));
        Assert.Equal(ForecastAnswer.Unknown, view.Query(ForecastPartition.Movement, 17_000));

        // 未知字段：整份隔离并记录原因，v4 保持加载。
        WriteForecast(dir.Path, "m10s", """
            {
              "schemaVersion": 1, "dutyKey": "m10s", "encounterId": "m10s", "encounterHash": "__HASH__",
              "coverage": [],
              "windows": [{"id":"x","phaseId":"p1","kind":"move","slots":["D4"],"startMs":1000,"endMs":2000,"deadlineMs":1500,"distanceYalms":4,"continuous":false}],
              "semantics": {"extra": true}
            }
            """, hash);
        var unknownField = LoadEncounter(encounterPath);
        Assert.Equal(EncounterTimelineLoadOutcome.Loaded, unknownField.Outcome);
        Assert.NotNull(unknownField.Publication?.Schedule);
        Assert.Null(unknownField.Publication!.ForecastAnnotation);
        Assert.Contains("FORECAST-UNKNOWN-FIELD", unknownField.Publication.ForecastIsolationReason, StringComparison.Ordinal);

        // 错误槽位（非法 token）与未知阶段：整份隔离。
        WriteForecast(dir.Path, "m10s", """
            {
              "schemaVersion": 1, "dutyKey": "m10s", "encounterId": "m10s", "encounterHash": "__HASH__",
              "coverage": [], "windows": [{"id":"x","phaseId":"p1","kind":"move","slots":["D9"],"startMs":1000,"endMs":2000,"deadlineMs":1500,"distanceYalms":4,"continuous":false}]
            }
            """, hash);
        var badSlot = LoadEncounter(encounterPath);
        Assert.Null(badSlot.Publication!.ForecastAnnotation);
        Assert.Contains("FORECAST-INVALID-SLOT", badSlot.Publication.ForecastIsolationReason, StringComparison.Ordinal);

        WriteForecast(dir.Path, "m10s", """
            {
              "schemaVersion": 1, "dutyKey": "m10s", "encounterId": "m10s", "encounterHash": "__HASH__",
              "coverage": [], "windows": [{"id":"x","phaseId":"p9","kind":"move","slots":["D4"],"startMs":1000,"endMs":2000,"deadlineMs":1500,"distanceYalms":4,"continuous":false}]
            }
            """, hash);
        var badPhase = LoadEncounter(encounterPath);
        Assert.Null(badPhase.Publication!.ForecastAnnotation);
        Assert.Contains("FORECAST-UNKNOWN-PHASE", badPhase.Publication.ForecastIsolationReason, StringComparison.Ordinal);

        // 未知版本：整份隔离。
        WriteForecast(dir.Path, "m10s", """
            {
              "schemaVersion": 2, "dutyKey": "m10s", "encounterId": "m10s", "encounterHash": "__HASH__",
              "coverage": [], "windows": []
            }
            """, hash);
        var badVersion = LoadEncounter(encounterPath);
        Assert.Null(badVersion.Publication!.ForecastAnnotation);
        Assert.Contains("FORECAST-UNKNOWN-VERSION", badVersion.Publication.ForecastIsolationReason, StringComparison.Ordinal);

        // 移除坏注解后下一代恢复干净：旧隔离信息不黏在新轴上（按旧轴运行）。
        File.Delete(Path.Combine(dir.Path, "m10s.forecast.json"));
        var healed = LoadEncounter(encounterPath);
        Assert.Equal(EncounterTimelineLoadOutcome.Loaded, healed.Outcome);
        Assert.Null(healed.Publication!.ForecastAnnotation);
        Assert.Null(healed.Publication.ForecastIsolationReason);
    }

    [Fact]
    public void AmbiguousCandidatesAndStrategyOrDutyMismatchFollowBindingRules()
    {
        using var dir = new TemporaryDirectory();
        var encounterPath = WriteEncounter(dir.Path, "m10s", includePhase: true);
        var hash = HashOfEncounterFile(encounterPath);
        var schedule = ReadSchedule(encounterPath);
        const string bodyA = """
            {
              "schemaVersion": 1, "dutyKey": "m10s", "encounterId": "m10s", "encounterHash": "__HASH__",
              "coverage": [], "windows": [{"id":"a","phaseId":"p1","kind":"move","slots":["D4"],"startMs":1000,"endMs":2000,"deadlineMs":1500,"distanceYalms":4,"continuous":false}]
            }
            """;
        const string bodyB = """
            {
              "schemaVersion": 1, "dutyKey": "m10s", "encounterId": "m10s", "encounterHash": "__HASH__",
              "coverage": [], "windows": [{"id":"b","phaseId":"p1","kind":"move","slots":["D4"],"startMs":3000,"endMs":4000,"deadlineMs":3500,"distanceYalms":6,"continuous":true}]
            }
            """;
        var pathA = WriteForecast(dir.Path, "amb-a", bodyA, hash);
        var pathB = WriteForecast(dir.Path, "amb-b", bodyB, hash);
        var pathA2 = WriteForecast(dir.Path, "amb-a2", bodyA, hash);
        var loader = new EncounterForecastLoader();

        // 两份不同内容候选 → 歧义，整份隔离。
        var ambiguous = loader.BindCandidates([pathA, pathB], schedule, "m10s", "m10s");
        Assert.True(ambiguous.Isolated);
        Assert.Null(ambiguous.Annotation);
        Assert.Contains("ambiguous", ambiguous.IsolationReason!, StringComparison.OrdinalIgnoreCase);

        // 两份指向同一内容 → 去重为一份，可用。
        var deduped = loader.BindCandidates([pathA, pathA2], schedule, "m10s", "m10s");
        Assert.False(deduped.Isolated);
        Assert.NotNull(deduped.Annotation);
        Assert.Null(deduped.IsolationReason);

        // dutyKey 映射不符 → 整份隔离。
        var dutyMismatch = loader.BindCandidates([pathA], schedule, "m10s", "other-duty");
        Assert.True(dutyMismatch.Isolated);
        Assert.Contains("FORECAST-DUTY-MISMATCH", dutyMismatch.IsolationReason, StringComparison.Ordinal);

        // strategyId 不匹配 → 不适用（非隔离、非错误），匹配时生效。
        var strategyPath = WriteForecast(dir.Path, "strat", """
            {
              "schemaVersion": 1, "dutyKey": "m10s", "encounterId": "m10s", "encounterHash": "__HASH__", "strategyId": "alpha",
              "coverage": [], "windows": [{"id":"a","phaseId":"p1","kind":"move","slots":["D4"],"startMs":1000,"endMs":2000,"deadlineMs":1500,"distanceYalms":4,"continuous":false}]
            }
            """, hash);
        var notApplicable = loader.BindCandidates([strategyPath], schedule, "m10s", "m10s", strategyId: "beta");
        Assert.False(notApplicable.Isolated);
        Assert.Null(notApplicable.Annotation);
        Assert.Contains("FORECAST-STRATEGY-MISMATCH", notApplicable.IsolationReason, StringComparison.Ordinal);
        var applicable = loader.BindCandidates([strategyPath], schedule, "m10s", "m10s", strategyId: "alpha");
        Assert.False(applicable.Isolated);
        Assert.NotNull(applicable.Annotation);

        // 显式清单候选与同目录伴随内容一致 → 去重；内容不同 → 歧义隔离。
        var companion = WriteForecast(dir.Path, "m10s", bodyA.Replace("__HASH__", hash, StringComparison.Ordinal), hash, replaceHash: false);
        var sameAsCompanion = WriteForecast(dir.Path, "m10s-extra", bodyA, hash);
        var loadedDedup = new EncounterForecastLoader().LoadCompanion(encounterPath, schedule, "m10s", manifestCandidates: [sameAsCompanion, companion]);
        Assert.False(loadedDedup.Isolated);
        Assert.NotNull(loadedDedup.Annotation);
        var conflict = new EncounterForecastLoader().LoadCompanion(encounterPath, schedule, "m10s", manifestCandidates: [pathB]);
        Assert.True(conflict.Isolated);
        Assert.Contains("ambiguous", conflict.IsolationReason!, StringComparison.OrdinalIgnoreCase);
    }

    // ── 7) 现场来源融合：时间轴阶段窗口/事件 + 现场读条修正 + CasterMobility 概率/驻留 + HP 退场边 ──

    [Fact]
    public void TimelinePhaseWindowsEventsAndLiveCastFuseWithSiteHints()
    {
        // 阶段 p1：2s 后目标无敌 3s；8s 后行动锁 2s；15s 处有 Raidwide 事件（动作 100）。
        var phase = new TimelinePhase(
            PhaseOne,
            "P1",
            entryTrigger: null,
            windows:
            [
                new TimelinePhaseScript(2_000, 3_000, TimelineWindowFlags.Untargetable),
                new TimelinePhaseScript(8_000, 2_000, TimelineWindowFlags.ActionLocked),
            ],
            events:
            [
                new TimelineEncounterEvent("rw-1", 15_000, 100, "Raidwide", 0, 0, TimelineEncounterEventKind.Raidwide, TimelineDamageType.Magical, TimelineEventSeverity.High, PhaseOne),
            ],
            transitions: [],
            syncPoints: []);
        var schedule = new TimelineSchedule(120_000, [], [], [], []).WithPhaseGraph(new TimelinePhaseGraph(PhaseOne, [phase]));

        // 无现场读条：轴事件投影为只读伤害信息，不生成个人走位，也不阻断读条。
        var scene = new List<EntitySnapshot>();
        var noCast = CollectorFrame(scene, new WorldHints
        {
            IsAvailable = true,
            CasterMobility = new CasterMobilityHints
            {
                Flags = CasterMobilityFlags.IsAvailable | CasterMobilityFlags.HasStochasticPrior,
                StochasticMoveProb = 0.4f,
                TimeUntilMandatoryMoveMs = 3_000,
                RequiredMoveDurationMs = 2_000,
                StochasticStationDwellProb = 0.8f,
                StochasticWindowHorizonMs = 5_000,
                ExpectedSafeDwellAtCurrentMs = 4_000,
                UpcomingMoveDeadlineMs = 4_500
            }
        });
        var input = EncounterForecastSourceCollector.Collect(noCast, schedule, new TimelinePhaseState(PhaseOne, 0, 0), 1, default, annotation: null, contentRevision: 5, dutyKey: "fixture");
        var projection = EncounterForecastProjector.Project(in input);
        var view = projection.View;
        Assert.True(view.IsAvailable);

        // 时间轴阶段窗口：目标无敌（硬）与行动锁（硬）分别保持种类语义。
        var targetableAt = 2_500L;
        Assert.Equal(ForecastAnswer.Blocked, view.IsTargetableAt(7UL, targetableAt, out var targetEvidence));
        Assert.Equal(ForecastSourceKind.Timeline, targetEvidence.Source);
        var hazardEvidence = view.Query(new ForecastQuery { Partition = ForecastPartition.Hazard, AtMs = 8_500 });
        Assert.Equal(ForecastAnswer.Blocked, hazardEvidence.Answer);
        Assert.Equal(ForecastSourceKind.Timeline, hazardEvidence.Source);
        Assert.Equal(ForecastAnswer.Unknown, view.IsTargetableAt(7UL, 1_000)); // 无 Targetable 覆盖，不空放行

        // 轴 Raidwide 事件只读投影为 Damage，不生成 Move 需求、不阻断读条。
        var damageWindows = new List<ForecastWindow>();
        for (var index = 0; index < view.Windows.Count; index++)
        {
            var window = view.GetWindow(index);
            if (window.Kind == ForecastWindowKind.Damage)
                damageWindows.Add(window);
        }

        var damage = Assert.Single(damageWindows);
        Assert.Equal(15_000, damage.StartOffsetMs);
        Assert.False(damage.IsHard);
        Assert.Equal(ForecastSourceKind.Timeline, damage.Source);
        for (var index = 0; index < view.Windows.Count; index++)
            Assert.False(view.GetWindow(index).Kind == ForecastWindowKind.Move && view.GetWindow(index).Source == ForecastSourceKind.Timeline);

        // CasterMobility：概率与 20s 驻留字段保留；20s 字段没有被当作连续 20s 覆盖。
        var moveWindows = new List<ForecastWindow>();
        var stationWindows = new List<ForecastWindow>();
        for (var index = 0; index < view.Windows.Count; index++)
        {
            var window = view.GetWindow(index);
            if (window.Source != ForecastSourceKind.CasterMobility)
                continue;
            if (window.Kind == ForecastWindowKind.Move)
                moveWindows.Add(window);
            else if (window.Kind == ForecastWindowKind.Station)
                stationWindows.Add(window);
        }

        Assert.Contains(moveWindows, window => Math.Abs(window.Probability - 0.4f) < 0.0001f && window.StartOffsetMs == 3_000);
        var station = Assert.Single(stationWindows);
        Assert.Equal(5_000, station.EndOffsetMs);
        Assert.True(station.EndOffsetMs < 20_000);
        Assert.Equal(ForecastCoverage.Unknown, view.GetCoverage(ForecastPartition.Station));
        Assert.Equal(ForecastAnswer.Unknown, view.Query(new ForecastQuery { Partition = ForecastPartition.Station, AtMs = 0, BudgetMs = -1 }).Answer);

        // 现场读条在同一事件键上修正命中时刻：与轴事件合并只计一次，来源切换为 LiveCast。
        scene.Add(new EntitySnapshot(
            ObjectId: 99UL,
            DataId: 2000u,
            Category: CombatEntityCategory.Hostile,
            PositionYalms: null,
            HitboxRadiusYalms: null,
            FacingRadians: null,
            IsMoving: null,
            IsCasting: true,
            CastActionId: 100u,
            CastRemainingMs: 14_800,
            IsTargetable: true,
            IsHostile: true,
            IsDead: false,
            InCombat: true,
            CurrentHp: 100,
            MaxHp: 100,
            CurrentMp: null,
            MaxMp: null,
            CurrentTargetObjectId: null) { IsBoss = true });
        var liveFrame = CollectorFrame(scene, default);
        var liveInput = EncounterForecastSourceCollector.Collect(liveFrame, schedule, new TimelinePhaseState(PhaseOne, 0, 0), 1, default, annotation: null, contentRevision: 5, dutyKey: "fixture");
        var liveProjection = EncounterForecastProjector.Project(in liveInput);
        var liveView = liveProjection.View;
        Assert.Equal(1, liveProjection.DedupedWindows);
        var liveDamage = new List<ForecastWindow>();
        for (var index = 0; index < liveView.Windows.Count; index++)
        {
            var window = liveView.GetWindow(index);
            if (window.Kind == ForecastWindowKind.Damage)
                liveDamage.Add(window);
        }

        var corrected = Assert.Single(liveDamage);
        Assert.Equal(ForecastSourceKind.LiveCast, corrected.Source);
        Assert.Equal(14_800, corrected.StartOffsetMs);
        Assert.Equal("fixture", liveView.DutyKey);

        // HP 退场边：短视界内硬停手，持续时间未知只到 6s 证据期限；不臆造 60s。
        var hpExit = new TimelineDowntimeForecast
        {
            IsValid = true,
            DowntimeAtMs = 2_500,
            Source = TimelineDowntimeForecastSource.HpThreshold,
            TargetPhaseId = "p2"
        };
        var hpInput = EncounterForecastSourceCollector.Collect(noCast, schedule, new TimelinePhaseState(PhaseOne, 0, 0), 1, hpExit, annotation: null, contentRevision: 5, dutyKey: "fixture");
        var hpView = EncounterForecastProjector.Project(in hpInput).View;
        var hpBlocked = hpView.Query(new ForecastQuery { Partition = ForecastPartition.Hazard, AtMs = 3_000 });
        Assert.Equal(ForecastAnswer.Blocked, hpBlocked.Answer);
        Assert.Equal(ForecastSourceKind.HpExit, hpBlocked.Source);
        Assert.Equal(6_000, hpBlocked.DeadlineMs);
        var hpExitWindow = default(ForecastWindow);
        for (var index = 0; index < hpView.Windows.Count; index++)
        {
            var candidate = hpView.GetWindow(index);
            if (candidate.Source == ForecastSourceKind.HpExit)
                hpExitWindow = candidate;
        }
        Assert.Equal(ForecastWindowKind.Downtime, hpExitWindow.Kind);
        Assert.True(hpExitWindow.IsHard);
        Assert.True(hpExitWindow.EndUnknown);
        Assert.Equal(6_000, hpExitWindow.EndOffsetMs);

        // 框架禁读条与当前目标不可选中：现场硬限制，未知不放宽。
        var holdFrame = Frame(sampledAtMs: 0, partyPosition: PartyPosition.D4, holdCasts: true);
        var holdView = EncounterForecastProjector.Project(EncounterForecastSourceCollector.Collect(holdFrame, schedule: null, new TimelinePhaseState(null, 0, 0), 1, default, annotation: null, contentRevision: 0, dutyKey: null)).View;
        Assert.True(holdView.CastsHeld);
        Assert.Equal(ForecastAnswer.Blocked, holdView.CanHardcastAt(0, 500));
    }

    // ── 8) 投影经 B04 会话代理进入 DecisionView.Forecast/Constraints（BuildCandidates/InvokeOutlook） ──

    [Fact]
    public void ProjectionIsReadableThroughBuildCandidatesAndInvokeOutlook()
    {
        var identity = new RotationIdentity(new("test"), new("v3"));
        var probe = new ProxyProbe();
        using var proxy = CreateProxy(identity, probe);
        var projection = EncounterForecastProjector.Project(Input(
            sampledAtMs: 1_000,
            contentRevision: 13,
            coverage: [Cov(ForecastPartition.Movement, 0, 60_000), Cov(ForecastPartition.Hazard, 0, 6_000)],
            windows:
            [
                Move(eventId: 5, occurrence: 0, source: ForecastSourceKind.Timeline, start: 5_500, end: 7_000, deadline: 6_500, distance: 8f),
                Hazard(eventId: 6, source: ForecastSourceKind.Timeline, start: 4_000, end: 5_000),
            ]));
        var source = new TestForecastSource { Forecast = projection.View, Constraints = projection.Constraints };
        proxy.AttachForecastSource(source);
        var frame = Frame(sampledAtMs: 1_000, partyPosition: PartyPosition.D4);

        var build = proxy.BuildCandidates(frame, "Gcd:main", 17);
        Assert.Equal(CandidateBuildOutcome.NoCandidates, build.Outcome);
        var buildView = Assert.Single(probe.BuildViews);
        Assert.True(buildView.Forecast.IsAvailable);
        Assert.Equal(13, buildView.Forecast.ContentRevision);
        Assert.Equal(ForecastCoverage.Known, buildView.Forecast.GetCoverage(ForecastPartition.Movement));
        Assert.Equal(ForecastCoverage.Known, buildView.Forecast.GetCoverage(ForecastPartition.Hazard));
        Assert.Equal(ForecastAnswer.Blocked, buildView.Forecast.Query(ForecastPartition.Movement, 6_500, 0UL, ForecastSourceKind.Timeline, out var evidence));
        Assert.Equal(8_000, evidence.DeadlineMs);
        Assert.Equal(ForecastAnswer.Blocked, buildView.Forecast.CanHardcastAt(5_500, 500));
        Assert.True(buildView.Constraints.IsAvailable);
        Assert.Equal(4_000, buildView.Constraints.MaxStationaryMs);
        Assert.Equal(4_000, buildView.Constraints.MaxCastTimeMs);

        var outlook = proxy.InvokeOutlook(frame, 23);
        Assert.Equal(OutlookInvocationOutcome.Plan, outlook.Outcome);
        var outlookView = Assert.Single(probe.OutlookViews);
        Assert.True(outlookView.Forecast.IsAvailable);
        Assert.Equal(13, outlookView.Forecast.ContentRevision);
        Assert.Equal(ForecastAnswer.Blocked, outlookView.Forecast.Query(ForecastPartition.Movement, 6_500));
        Assert.Equal(2, source.Calls);
    }

    // ── 测试辅助 ──

    private static EncounterForecastInput Input(
        long sampledAtMs = 0,
        long run = 1,
        long phaseVisit = 3,
        string phaseId = PhaseOne,
        string dutyKey = "fixture",
        long contentRevision = 1,
        bool enabled = true,
        IReadOnlyList<ForecastCoverageInterval>? coverage = null,
        IReadOnlyList<ForecastInputWindow>? windows = null)
        => new()
        {
            SampledAtMs = sampledAtMs,
            RunGeneration = run,
            PhaseVisit = phaseVisit,
            PhaseId = phaseId,
            DutyKey = dutyKey,
            StrategyId = null,
            PartySlot = PartyPosition.D4,
            ContentRevision = contentRevision,
            ProjectionEnabled = enabled,
            Windows = windows ?? [],
            Coverage = coverage ?? []
        };

    private static ForecastCoverageInterval Cov(ForecastPartition partition, long start, long end) => new(partition, start, end);

    private static ForecastInputWindow Move(
        int eventId,
        int occurrence,
        ForecastSourceKind source,
        long start,
        long end,
        long deadline,
        float distance = 4f,
        bool isHard = false,
        ulong subject = 0UL,
        int branchGroup = 0)
        => new()
        {
            Source = source,
            Kind = ForecastWindowKind.Move,
            EventId = eventId,
            Occurrence = occurrence,
            AffectedSubject = subject,
            StartOffsetMs = start,
            EndOffsetMs = end,
            DeadlineOffsetMs = deadline,
            DistanceYalms = distance,
            Probability = 1f,
            Continuous = true,
            IsHard = isHard,
            BranchGroup = branchGroup
        };

    private static ForecastInputWindow Hazard(int eventId, ForecastSourceKind source, long start, long end, bool isHard = true)
        => new()
        {
            Source = source,
            Kind = ForecastWindowKind.Hazard,
            EventId = eventId,
            Occurrence = 0,
            StartOffsetMs = start,
            EndOffsetMs = end,
            DeadlineOffsetMs = start,
            Probability = 1f,
            IsHard = isHard
        };

    private static ForecastInputWindow TargetUntargetable(int eventId, ulong subject, ForecastSourceKind source, long start, long end)
        => new()
        {
            Source = source,
            Kind = ForecastWindowKind.TargetUntargetable,
            EventId = eventId,
            AffectedSubject = subject,
            StartOffsetMs = start,
            EndOffsetMs = end,
            DeadlineOffsetMs = start,
            Probability = 1f,
            IsHard = true
        };

    private static ForecastInputWindow Disengage(int eventId, ulong subject, ForecastSourceKind source, long start, long end, float minRange, float maxRange)
        => new()
        {
            Source = source,
            Kind = ForecastWindowKind.Disengage,
            EventId = eventId,
            AffectedSubject = subject,
            StartOffsetMs = start,
            EndOffsetMs = end,
            DeadlineOffsetMs = start,
            MinRangeYalms = minRange,
            MaxRangeYalms = maxRange,
            Probability = 1f
        };

    private static CombatFrame Frame(
        long sampledAtMs,
        PartyPosition partyPosition,
        WorldHints worldHints = default,
        bool holdCasts = false,
        ulong? currentTarget = null,
        params EntitySnapshot[] entities)
        => new()
        {
            Header = new CombatFrameHeader(sampledAtMs, 0u, 1UL, 0),
            Player = new PlayerSnapshot(1UL, JobId.BlackMage, 100, null, null, 10_000, 10_000, 10_000, 10_000) { PartyPosition = partyPosition },
            CurrentTarget = new CurrentTargetSnapshot(currentTarget),
            Entities = entities,
            Encounter = new EncounterSnapshot { InCombat = true, CombatElapsedMs = sampledAtMs, IsPvp = false },
            WorldHints = worldHints,
            HoldCasts = holdCasts
        };

    private static ICombatFrame CollectorFrame(List<EntitySnapshot> entities, WorldHints worldHints)
        => Frame(sampledAtMs: 0, partyPosition: PartyPosition.D4, worldHints: worldHints, entities: entities.ToArray());

    private static string WriteEncounter(string root, string id, bool includePhase)
    {
        var path = Path.Combine(root, id + ".encounter.json");
        var json = includePhase
            ? $$"""
                {
                  "schemaVersion": 4,
                  "kind": "encounter",
                  "id": "{{id}}",
                  "territoryId": 1323,
                  "schedule": {
                    "lengthMs": 120000,
                    "phaseGraph": {
                      "initialPhaseId": "p1",
                      "phases": [ { "id": "p1" } ]
                    }
                  }
                }
                """
            : $$$"""{"schemaVersion":4,"kind":"encounter","id":"{{{id}}}","schedule":{"lengthMs":60000}}""";
        File.WriteAllText(path, json);
        return path;
    }

    private static string HashOfEncounterFile(string encounterPath)
    {
        using var doc = JsonDocument.Parse(File.ReadAllText(encounterPath));
        return TimelineScheduleHash.Of(TimelineScheduleReader.Read(doc.RootElement.GetProperty("schedule"), encounterPath));
    }

    private static TimelineSchedule ReadSchedule(string encounterPath)
    {
        using var doc = JsonDocument.Parse(File.ReadAllText(encounterPath));
        return TimelineScheduleReader.Read(doc.RootElement.GetProperty("schedule"), encounterPath);
    }

    private static string WriteForecast(string root, string slug, string json, string hash, bool replaceHash = true)
    {
        var path = Path.Combine(root, slug + ".forecast.json");
        File.WriteAllText(path, replaceHash ? json.Replace("__HASH__", hash, StringComparison.Ordinal) : json);
        return path;
    }

    private static EncounterTimelineLoadResult LoadEncounter(string encounterPath) =>
        new EncounterTimelineLoader().Load(
            encounterPath,
            PackageSessionKey.Create("blm"),
            new HashSet<string>(StringComparer.Ordinal),
            new HashSet<string>(StringComparer.Ordinal),
            new HashSet<string>(StringComparer.Ordinal),
            new HashSet<string>(StringComparer.Ordinal),
            new HashSet<string>(StringComparer.Ordinal));

    private static (TimelineSchedule Schedule, EncounterForecastAnnotation Annotation, int PhaseElapsed) BuildAnnotatedSchedule(string forecastJson)
    {
        using var dir = new TemporaryDirectory();
        var encounterPath = WriteEncounter(dir.Path, "fixture", includePhase: true);
        var hash = HashOfEncounterFile(encounterPath);
        var schedule = ReadSchedule(encounterPath);
        var path = WriteForecast(dir.Path, "fixture", forecastJson, hash);
        var loaded = new EncounterForecastLoader().LoadCompanion(encounterPath, schedule, "fixture");
        Assert.False(loaded.Isolated, loaded.IsolationReason);
        Assert.NotNull(loaded.Annotation);
        Assert.Equal(path, loaded.SourcePath);
        return (schedule, loaded.Annotation!, 0);
    }

    // ── 会话代理最小夹具（B04 公开面：BuildCandidates/InvokeOutlook） ──

    private static PackageRotationProxy CreateProxy(RotationIdentity identity, ProxyProbe probe)
    {
        var registry = new PackageInvocationRegistry();
        var session = PackageSessionKey.Create("b07-" + Guid.NewGuid().ToString("N"));
        registry.RegisterSession(session, static () => { });
        var catalog = new ActionCatalog([new ActionCatalogEntry(new("gcd-a"), ActionKind.Gcd, 100, ActionTargetCompatibility.Any, false)]);
        var metadata = new RotationMetadata(
            identity,
            "B07",
            "Tests",
            [JobId.BlackMage],
            1,
            100,
            "Combat",
            ResolverRegistrations: [new("Gcd:main", ResolverLane.Gcd)],
            Commands: [],
            ActionCatalog: catalog)
        {
            ContractVersion = 3,
        };
        var buildId = registry.Register(session, PackageCallbackKind.CandidateBuild, (CandidateBuildCallback)probe.Build);
        var acceptedId = registry.Register(session, PackageCallbackKind.CandidateAccepted, (CandidateAcceptedCallback)probe.Accepted);
        var callbacks = new PackageCallbackMap
        {
            Resolvers = new(StringComparer.Ordinal),
            Commands = new(StringComparer.Ordinal),
            Plans = new(StringComparer.Ordinal),
            CandidateBuilds = new(StringComparer.Ordinal) { ["Gcd:main"] = buildId },
            CandidateAccepted = new(StringComparer.Ordinal) { ["Gcd:main"] = acceptedId },
            Outlook = registry.Register(session, PackageCallbackKind.Outlook, (OutlookCallback)probe.Outlook),
        };
        return new PackageRotationProxy(registry, session, metadata, callbacks, new RotationFactStore([], new TimelineInterpreter()));
    }

    private sealed class TestForecastSource : IEncounterForecastSource
    {
        public EncounterForecastView Forecast { get; set; }
        public ActionConstraintView Constraints { get; set; }
        public int Calls { get; private set; }

        public void ResolveDecisionForecast(ICombatFrame frame, long epoch, out EncounterForecastView forecast, out ActionConstraintView constraints)
        {
            Calls++;
            forecast = Forecast;
            constraints = Constraints;
        }
    }

    private sealed class ProxyProbe
    {
        public List<DecisionView> BuildViews { get; } = [];
        public List<DecisionView> OutlookViews { get; } = [];

        public void Build(ICombatFrame frame, in DecisionView view, ref CandidateWriter writer)
        {
            BuildViews.Add(view);
        }

        public void Accepted(in AcceptedCandidate accepted) { }

        public OutlookPlan Outlook(ICombatFrame frame, in DecisionView view)
        {
            OutlookViews.Add(view);
            return new OutlookPlan
            {
                HorizonMs = 300,
                Gcd = PlannedGcdPlan.Create([new PlannedGcdStep { ActionKey = new ActionCatalogKey("gcd-a"), Target = ActionTarget.Self, CastTimeMs = 0 }])
            };
        }
    }
}
