using AEAssist4.CombatRoutine;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Framework.MemApi;
using AEAssist4.Jobs;
using AEAssist4.Mechanics;
using Xunit;
using static AEAssist4.CombatRoutine.Tests.SchedulerScaffold;
using ContractErrorCode = AEAssist4.CombatRoutine.Contracts.ErrorCode;
using ResolvedActionTarget = AEAssist4.Framework.MemApi.ResolvedActionTarget;

namespace AEAssist4.CombatRoutine.Tests;

/// <summary>
/// B14 协作新增热路径性能专档（design §8.2 / tasks B14）：
/// ① 三候选最坏分支（3 candidates、1–3 次只读预检后拒绝、4 项非法整批拒绝）；
/// ② 预报投影/查询（hints 融合、常态缓存命中读取、预算唤醒重算）；
/// ③ v3 Outlook 停步预告与在线运动预算重算。
/// 预热 1 万、测量 10 万更新，断言 A（旧行为）/B（启用新能力）「新增稳态分配 0 字节」且测量窗口无 GC；
/// 既有 B07 投影缓存未命中重算的 List/Dictionary 分配只测量记录（不改 B07），不纳入常态零分配断言。
/// A/A 确定性、Release 同机交错 5 轮 P99 中位数与 110% 门槛由
/// `AEAssist4.CombatRoutine.Benchmarks --collaboration-perf` 执行并写入 artifacts/collaboration/b14-performance.json。
/// </summary>
[Collection(RuntimePerfCollection.Name)]
public sealed class CollaborationPerfGateTests
{
    private const ulong EnemyId = 8;
    private const long FrameStepMs = 16;

    // 权威帧数：预热 1 万、测量 10 万。仅允许探索时经环境变量缩小；默认值即验收口径。
    private static readonly int WarmupUpdates = ReadPositive("AE4_B14_WARMUP_UPDATES", 10_000);
    private static readonly int MeasureUpdates = ReadPositive("AE4_B14_MEASURE_UPDATES", 100_000);

    // ─────────────────────────── ① 三候选最坏分支 / 4 项非法整批拒绝 ───────────────────────────

    [Fact]
    public void ThreeCandidateWorstBranchAndFourItemInvalidBatchAddZeroAllocationAndNoGc()
    {
        // 零分配/无 GC 测量关闭诊断（生产默认诊断开启时的记录点见下方小样本与诊断文本断言；两者共用同一无分配记录路径）。
        using var baseline = new CandidateBench(enableCandidates: false, diagnosticsEnabled: false,
            legacyOutcome: LegacyOutcome.StopForFrame);
        using var candidate = new CandidateBench(enableCandidates: true, diagnosticsEnabled: false,
            legacyOutcome: LegacyOutcome.StopForFrame);

        // 生产默认诊断开启：3 候选全被预检跳过（3 次预检 → StopFrame），每 16 帧一次 4 项非法整批拒绝。
        baseline.Run(WarmupUpdates);
        candidate.Run(WarmupUpdates);

        var (aBytes, aGen0, aGen1, aGen2) = MeasureRun(baseline, MeasureUpdates);
        var (bBytes, bGen0, bGen1, bGen2) = MeasureRun(candidate, MeasureUpdates);

        // 新增稳态分配 0 字节：B 与 A 的测量窗口分配完全一致。
        Assert.Equal(aBytes, bBytes);
        Assert.Equal(0, aBytes);
        // 专档无 GC：测量窗口内三代 GC 均不增长。
        Assert.Equal(0, aGen0 + aGen1 + aGen2);
        Assert.Equal(0, bGen0 + bGen1 + bGen2);

        // 行为：候选路径不调用旧 Resolve、不请求、不建 attempt；旧路径仍按旧回调执行。
        Assert.Equal(0, candidate.Rotation.OldCalls);
        Assert.True(candidate.Rotation.BuildCalls >= MeasureUpdates);
        Assert.Equal(0, candidate.Host.Requests);
        Assert.Equal(0, candidate.Host.FreezeCalls);
        Assert.Equal(0, candidate.Host.ValidateCalls);
        Assert.True(baseline.Rotation.OldCalls >= MeasureUpdates);
        Assert.Equal(0, baseline.Host.Requests);

        // 诊断开启时文本与无分配化前完全一致（延迟格式化）；小样本下仍无请求/旧回调。
        using var diagnostic = new CandidateBench(enableCandidates: true, diagnosticsEnabled: true,
            legacyOutcome: LegacyOutcome.StopForFrame);
        diagnostic.Run(32);
        var diagnostics = diagnostic.Scheduler.Diagnostics;
        Assert.Contains(diagnostics, d => d.StartsWith("Candidate:Skipped:Gcd:main:1:TargetOutOfRange", StringComparison.Ordinal));
        Assert.Contains(diagnostics, d => d.StartsWith("Candidate:Skipped:Gcd:main:2:TargetOutOfRange", StringComparison.Ordinal));
        Assert.Contains(diagnostics, d => d.StartsWith("Candidate:Skipped:Gcd:main:3:TargetOutOfRange", StringComparison.Ordinal));
        Assert.Contains(diagnostics, d => d.StartsWith("Candidate:BatchRejected:Gcd:main:CapacityExceeded", StringComparison.Ordinal));
        Assert.DoesNotContain(diagnostics, d => d.Contains("Candidate:Skipped:", StringComparison.Ordinal) && d.Contains("None", StringComparison.Ordinal));
        Assert.Equal(0, diagnostic.Rotation.OldCalls);
        Assert.Equal(0, diagnostic.Host.Requests);
        Assert.Empty(diagnostic.Scheduler.Attempts);
    }

    [Fact]
    public void CandidatePrechecksOneToThreeAndFormalRejectNeverFallBackOrRequest()
    {
        using var candidate = new CandidateBench(enableCandidates: true, diagnosticsEnabled: true,
            legacyOutcome: LegacyOutcome.StopForFrame);

        // 1 次预检：首选通过预检 → 唯一正式校验拒绝（ActionUnavailable）。
        var frame0 = Snapshot(candidate);
        candidate.Step(CandidateMode.OnePrecheckReject, 0);
        var afterOne = Snapshot(candidate);
        Assert.Equal(1, afterOne.Build - frame0.Build);
        Assert.Equal(1, afterOne.Range - frame0.Range);
        Assert.Equal(1, afterOne.Freeze - frame0.Freeze);
        Assert.Equal(1, afterOne.Validate - frame0.Validate);
        Assert.Equal(0, afterOne.Requests);
        Assert.Equal(0, afterOne.OldCalls);
        Assert.Contains(candidate.Scheduler.Diagnostics, d => d.StartsWith("Candidate:Selected:Gcd:main:1", StringComparison.Ordinal));
        Assert.Contains(candidate.Scheduler.Diagnostics, d => d.StartsWith("Error:ActionUnavailable:action-10:candidate-1", StringComparison.Ordinal));

        // 2 次预检：首选超距跳过，次选通过预检 → 正式校验拒绝。
        var frame1 = Snapshot(candidate);
        candidate.Step(CandidateMode.TwoPrecheckReject, 1);
        var afterTwo = Snapshot(candidate);
        Assert.Equal(1, afterTwo.Build - frame1.Build);
        Assert.Equal(2, afterTwo.Range - frame1.Range);
        Assert.Equal(1, afterTwo.Freeze - frame1.Freeze);
        Assert.Equal(1, afterTwo.Validate - frame1.Validate);
        Assert.Equal(0, afterTwo.Requests);
        Assert.Equal(0, afterTwo.OldCalls);
        Assert.Contains(candidate.Scheduler.Diagnostics, d => d.StartsWith("Candidate:Skipped:Gcd:main:1:TargetOutOfRange", StringComparison.Ordinal));
        Assert.Contains(candidate.Scheduler.Diagnostics, d => d.StartsWith("Candidate:Selected:Gcd:main:2", StringComparison.Ordinal));
        Assert.Contains(candidate.Scheduler.Diagnostics, d => d.StartsWith("Error:ActionUnavailable:action-11:candidate-2", StringComparison.Ordinal));

        // 3 次预检：整批环境预检耗尽 → 停帧；无请求、无尝试、不回退旧 handler/低优先规则。
        var frame2 = Snapshot(candidate);
        candidate.Step(CandidateMode.ThreePrecheckReject, 2);
        var afterThree = Snapshot(candidate);
        Assert.Equal(1, afterThree.Build - frame2.Build);
        Assert.Equal(3, afterThree.Range - frame2.Range);
        Assert.Equal(0, afterThree.Freeze - frame2.Freeze);
        Assert.Equal(0, afterThree.Validate - frame2.Validate);
        Assert.Equal(0, afterThree.Requests);
        Assert.Equal(0, afterThree.OldCalls);
        Assert.Empty(candidate.Scheduler.Attempts);

        // 4 项非法批次：整批拒绝，不预检、不选择、不请求、不回退旧 handler。
        var frame3 = Snapshot(candidate);
        candidate.Step(CandidateMode.FourItemInvalidBatch, 3);
        var afterFour = Snapshot(candidate);
        Assert.Equal(1, afterFour.Build - frame3.Build);
        Assert.Equal(0, afterFour.Range - frame3.Range);
        Assert.Equal(0, afterFour.Freeze - frame3.Freeze);
        Assert.Equal(0, afterFour.Validate - frame3.Validate);
        Assert.Equal(0, afterFour.Requests);
        Assert.Equal(0, afterFour.OldCalls);
        Assert.Contains(candidate.Scheduler.Diagnostics, d => d.StartsWith("Candidate:BatchRejected:Gcd:main:CapacityExceeded", StringComparison.Ordinal));

        // 混合 1–2 次预检后唯一正式校验拒绝：A（旧 Resolve 提交后被拒）与 B 新增分配 0。
        // 注：正式拒绝路径的 `OnSubmissionFailed(..., ICombatFrame)` 会把大值类型 CombatFrame 装箱（既有共享路径，
        // A/B 相同，约 1.9KB/次）；该路径只验增量分配 0，不纳入「专档无 GC」的常态零分配口径。
        using var baseline = new CandidateBench(enableCandidates: false, diagnosticsEnabled: false,
            legacyOutcome: LegacyOutcome.ExecuteThenReject);
        using var measured = new CandidateBench(enableCandidates: true, diagnosticsEnabled: false,
            legacyOutcome: LegacyOutcome.ExecuteThenReject);
        baseline.Run(WarmupUpdates, mixedModes: true);
        measured.Run(WarmupUpdates, mixedModes: true);
        var (aBytes, aGen0, aGen1, aGen2) = MeasureMixedRun(baseline, MeasureUpdates);
        var (bBytes, bGen0, bGen1, bGen2) = MeasureMixedRun(measured, MeasureUpdates);
        Assert.Equal(aBytes, bBytes);
        _ = aGen0 + aGen1 + aGen2;
        _ = bGen0 + bGen1 + bGen2;
        Assert.Equal(0, measured.Rotation.OldCalls);
        Assert.Equal(0, measured.Host.Requests);
        Assert.Empty(measured.Scheduler.Attempts);
        Assert.True(measured.Rotation.BuildCalls >= MeasureUpdates);
    }

    // ─────────────────────────── ② 预报投影/查询与预算唤醒重算 ───────────────────────────

    [Fact]
    public void ForecastCacheHitQueryAddsZeroAllocationAndWakeBoundaryRecalcStaysBounded()
    {
        var frame = BuildFrame();
        var now = 10_000L;
        var input = ForecastInput(frame, now);
        var projection = EncounterForecastProjector.Project(in input);
        var view = projection.View;
        Assert.True(view.IsAvailable);
        Assert.True(view.WindowCount > 1, "expect fused downtime + caster mobility windows");
        Assert.True(projection.NextWakeAtMs > now);
        Assert.Equal(ForecastAnswer.Blocked, view.Query(ForecastPartition.Hazard, now + 2_500));

        var defaultView = default(EncounterForecastView);
        // 预热：A=无预报默认视图（旧行为），B=缓存命中只读视图+查询。
        for (var i = 0; i < WarmupUpdates; i++)
        {
            QueryDefault(in defaultView, now + i * FrameStepMs);
            QueryView(in view, now + i * FrameStepMs);
        }

        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();
        var aStart = GC.GetAllocatedBytesForCurrentThread();
        var aG0 = GC.CollectionCount(0);
        var aG1 = GC.CollectionCount(1);
        var aG2 = GC.CollectionCount(2);
        for (var i = 0; i < MeasureUpdates; i++)
            QueryDefault(in defaultView, now + i * FrameStepMs);
        var aBytes = GC.GetAllocatedBytesForCurrentThread() - aStart;
        var aGc = GC.CollectionCount(0) - aG0 + GC.CollectionCount(1) - aG1 + GC.CollectionCount(2) - aG2;

        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();
        var bStart = GC.GetAllocatedBytesForCurrentThread();
        var bG0 = GC.CollectionCount(0);
        var bG1 = GC.CollectionCount(1);
        var bG2 = GC.CollectionCount(2);
        for (var i = 0; i < MeasureUpdates; i++)
            QueryView(in view, now + i * FrameStepMs);
        var bBytes = GC.GetAllocatedBytesForCurrentThread() - bStart;
        var bGc = GC.CollectionCount(0) - bG0 + GC.CollectionCount(1) - bG1 + GC.CollectionCount(2) - bG2;

        // 新预报缓存命中读取/查询：新增稳态分配 0 字节且无 GC。
        Assert.Equal(aBytes, bBytes);
        Assert.Equal(0, aGc);
        Assert.Equal(0, bGc);

        // 预算重算：推进到唤醒点后即使无新事件也重算（31→30s 同口径），重算帧耗时/分配单独测量并记录。
        var recalcCount = 0;
        var recalcInput = ForecastInput(frame, now);
        var recalcProjection = EncounterForecastProjector.Project(in recalcInput);
        var nextWake = recalcProjection.NextWakeAtMs;
        var recalcStart = GC.GetAllocatedBytesForCurrentThread();
        var recalcG0 = GC.CollectionCount(0);
        long recalcBytes = 0;
        for (var i = 1; i <= 2_000; i++)
        {
            var t = now + i * FrameStepMs;
            if (t < nextWake)
                continue;
            recalcCount++;
            recalcInput = ForecastInput(frame, t);
            recalcProjection = EncounterForecastProjector.Project(in recalcInput);
            nextWake = recalcProjection.NextWakeAtMs;
            _ = recalcProjection.View.Query(new ForecastQuery { Partition = ForecastPartition.Movement, AtMs = t, BudgetMs = 30_000 });
        }
        recalcBytes = GC.GetAllocatedBytesForCurrentThread() - recalcStart;
        var recalcGc = GC.CollectionCount(0) - recalcG0;
        Assert.True(recalcCount > 0, "expect at least one wake-boundary recalculation");
        // B07 投影重算当前使用 List/Dictionary：如实记录分配（不伪造 0，不改 B07）；仅常态读取/查询计入零分配门槛。
        Assert.True(recalcBytes > 0, $"expect B07 projection rebuild allocation to be reported, observed {recalcBytes} B over {recalcCount} rebuilds");
    }

    // ─────────────────────────── ③ v3 Outlook 停步预告 + 在线运动预算重算 ───────────────────────────

    [Fact]
    public void OutlookPreviewAndOnlineMotionBudgetRecalcAddZeroAllocationAndNoGc()
    {
        // 零分配/无 GC 测量关闭诊断；预览通道/预告发布/运动预算重算的真实路径不变。
        using var baseline = new OutlookBench(withOutlook: false, diagnosticsEnabled: false);
        using var outlook = new OutlookBench(withOutlook: true, diagnosticsEnabled: false);

        baseline.Run(WarmupUpdates);
        outlook.Run(WarmupUpdates);

        // A：旧行为（无 Outlook，旧 Resolve；只读运动预算旧字段）；B：Outlook 预告 + 同源预算重算每帧执行。
        var (aBytes, aG0, aG1, aG2) = MeasureOutlook(baseline, MeasureUpdates);
        var (bBytes, bG0, bG1, bG2) = MeasureOutlook(outlook, MeasureUpdates);

        Assert.Equal(aBytes, bBytes);
        Assert.Equal(0, aBytes);
        Assert.Equal(0, aG0 + aG1 + aG2);
        Assert.Equal(0, bG0 + bG1 + bG2);

        // Outlook 每帧最多一次只读调用，发布只读预告，不冻结/不请求/不建 attempt。
        Assert.True(outlook.Rotation.OutlookCalls >= MeasureUpdates);
        Assert.True(outlook.Preview.TryGetLatest(outlook.NowMs, out var preview));
        Assert.Equal(1300, preview.CastTimeMs);
        Assert.Equal(500, preview.HorizonMs);
        Assert.Equal(EnemyId, preview.TargetObjectId);
        Assert.False(outlook.Scheduler.IsPendingQueuedCastActive);
        Assert.Equal(0, outlook.Host.Requests);
        Assert.Empty(outlook.Scheduler.Attempts);
        Assert.True(outlook.Rotation.OldCalls >= MeasureUpdates);
        Assert.True(baseline.Rotation.OldCalls >= MeasureUpdates);
        Assert.Equal(0, baseline.Rotation.OutlookCalls);

        // 诊断开启时同输入文本一致（延迟格式化）；仍不冻结/不请求/不建 attempt。
        using var diagnostic = new OutlookBench(withOutlook: true, diagnosticsEnabled: true);
        diagnostic.Run(8);
        Assert.Contains(diagnostic.Scheduler.Diagnostics, d => d.StartsWith("Outlook:Preview:action-10:1300:0:500:target=8", StringComparison.Ordinal));
        Assert.False(diagnostic.Scheduler.IsPendingQueuedCastActive);
        Assert.Equal(0, diagnostic.Host.Requests);
        Assert.Empty(diagnostic.Scheduler.Attempts);

        // 同源在线运动预算重算 + 旧字段保持：纯值零分配、紧张余量给出纯驻留上限。
        var budget = BudgetSnapshot();
        var solverResult = BudgetSolverResult();
        var context = BudgetContext(outlook.NowMs);
        for (var i = 0; i < WarmupUpdates; i++)
            RecomputeBudget(in solverResult, in context, in budget);
        var budgetStart = GC.GetAllocatedBytesForCurrentThread();
        var bg0 = GC.CollectionCount(0);
        for (var i = 0; i < MeasureUpdates; i++)
            RecomputeBudget(in solverResult, in context, in budget);
        var budgetBytes = GC.GetAllocatedBytesForCurrentThread() - budgetStart;
        var budgetGc = GC.CollectionCount(0) - bg0;
        Assert.Equal(0, budgetBytes);
        Assert.Equal(0, budgetGc);
    }

    // ─────────────────────────── 场景夹具 ───────────────────────────

    private static int ReadPositive(string name, int fallback)
    {
        var text = Environment.GetEnvironmentVariable(name);
        if (string.IsNullOrWhiteSpace(text))
            return fallback;
        if (!int.TryParse(text, out var value) || value <= 0)
            throw new InvalidOperationException($"{name} must be a positive integer, got '{text}'.");
        return value;
    }

    private static ActionCatalog BuildCatalog() => new(
    [
        new(new("action-10"), ActionKind.Gcd, 10, ActionTargetCompatibility.Hostile, false),
        new(new("action-11"), ActionKind.Gcd, 11, ActionTargetCompatibility.Hostile, false),
        new(new("action-12"), ActionKind.Gcd, 12, ActionTargetCompatibility.Hostile, false),
    ]);

    private static ActionStateSnapshot StateOf(string key, uint resolvedId, long castMs) => new(
        new ActionCatalogKey(key),
        Availability.Available,
        resolvedId,
        resolvedId,
        true,
        true,
        2_500,
        0,
        1,
        1,
        0,
        castMs,
        0,
        0,
        25f,
        ActionTargetCompatibility.Hostile,
        true,
        true);

    private static CombatFrame BuildFrame()
    {
        CombatFrame built = default;
        WithFrame(frame =>
        {
            built = frame with
            {
                Header = new CombatFrameHeader(frame.Header.SampledAtMs, frame.Header.TerritoryId, 1),
                Player = frame.Player with { JobId = JobId.Bard, InCombat = true },
                CurrentTarget = new(EnemyId),
                Entities = new[] { CombatRoutineServiceFixture.Enemy(EnemyId, 100) },
                EntityIndex = default,
                ActionStates = new[]
                {
                    StateOf("action-10", 10, 1_300),
                    StateOf("action-11", 11, 0),
                    StateOf("action-12", 12, 0),
                },
                Encounter = new EncounterSnapshot(true, 0, null, 1, 1, DutyState.InProgress, 0, false, false, false, null) { IsBetweenAreas = false },
            };
        }, null, 100);
        return built;
    }

    private static ActionIntent CandidateIntent(string key, int id) => new(
        new ActionCatalogKey(key), ActionKind.Gcd, ActionLane.Gcd, ActionTarget.ForObjectId(EnemyId),
        Source: "candidate-" + id);

    private static CandidateBatch ThreeCandidateBatch()
    {
        Span<Candidate> items =
        [
            new Candidate(1, CandidateIntent("action-10", 1)),
            new Candidate(2, CandidateIntent("action-11", 2)),
            new Candidate(3, CandidateIntent("action-12", 3)),
        ];
        return CandidateBatch.Create(items);
    }

    private static CandidateBatch FourItemInvalidBatch()
    {
        // 手动构造 Count=4（绕过 Create 的截断）：宿主补强校验必须整批 CapacityExceeded 拒绝。
        var batch = ThreeCandidateBatch();
        return new CandidateBatch { Count = 4, First = batch.First, Second = batch.Second, Third = batch.Third };
    }

    private static void QueryDefault(in EncounterForecastView view, long atMs)
    {
        _ = view.Query(new ForecastQuery { Partition = ForecastPartition.Movement, AtMs = atMs, BudgetMs = 30_000 });
        _ = view.Query(new ForecastQuery { Partition = ForecastPartition.Hazard, AtMs = atMs });
        _ = view.CanHardcastAt(atMs, 1_300);
        _ = view.IsTargetableAt(EnemyId, atMs);
        _ = view.GetCoverage(ForecastPartition.Movement);
    }

    private static void QueryView(in EncounterForecastView view, long atMs)
    {
        var movement = view.Query(new ForecastQuery { Partition = ForecastPartition.Movement, AtMs = atMs, BudgetMs = 30_000 });
        var hazard = view.Query(new ForecastQuery { Partition = ForecastPartition.Hazard, AtMs = atMs });
        _ = view.CanHardcastAt(atMs, 1_300);
        _ = view.IsTargetableAt(EnemyId, atMs);
        _ = view.GetCoverage(ForecastPartition.Movement);
        if (!movement.GenerationMismatch && !hazard.GenerationMismatch)
        {
            // 结果消费（避免被优化掉）；具体答复由独立断言验证。
            _ = movement.Answer | hazard.Answer;
        }
    }

    private static EncounterForecastInput ForecastInput(CombatFrame frame, long sampledAtMs)
    {
        var hints = new WorldHints
        {
            IsAvailable = true,
            MaxCastTimeMs = 1_500,
            NextDowntimeInMs = 2_000,
            NextDowntimeEndInMs = 5_000,
            NextRaidwideInMs = 3_000,
            NextTankBusterInMs = null,
            NextPersonalDamageInMs = null,
            CasterMobility = new CasterMobilityHints
            {
                Flags = CasterMobilityFlags.IsAvailable | CasterMobilityFlags.HasStochasticPrior,
                TimeUntilMandatoryMoveMs = 3_000,
                RequiredMoveDurationMs = 2_000,
                RequiredMoveDistanceYalms = 8f,
                StochasticMoveProb = 0.8f,
                StochasticStationDwellProb = 0.6f,
                StochasticWindowHorizonMs = 5_000,
                UpcomingMoveDeadlineMs = 4_500,
            },
        };
        return EncounterForecastSourceCollector.Collect(
            frame with { Header = frame.Header with { SampledAtMs = sampledAtMs }, WorldHints = hints },
            schedule: null,
            new TimelinePhaseState("p1", 0, 0),
            runGeneration: 1,
            default,
            annotation: null,
            contentRevision: 1,
            dutyKey: "fixture");
    }

    private static MotionConstraintSnapshot BudgetSnapshot()
    {
        var context = new MotionConstraintContext
        {
            SampledAtMs = 10_000,
            DeadlineAtMs = 11_000,
            DeadlineIsNetSlack = true,
            SafeDwellHereMs = 1_000,
            LegacyMaxCastTimeMs = 2_550,
        };
        return MotionConstraintBudget.Compute(in context);
    }

    private static SolverResult BudgetSolverResult() => new()
    {
        NeedsMove = false,
        TimeUntilMandatoryMoveSec = 1.8f,
        Tier = SolveTier.L0Stay,
    };

    private static MechanicsSolverHintsContext BudgetContext(long sampledAtMs) => new()
    {
        SampledAtMs = sampledAtMs,
        ExpectedSafeDwellAtCurrentMs = 1_000,
        IsTurretMode = true,
    };

    private static void RecomputeBudget(in SolverResult result, in MechanicsSolverHintsContext context, in MotionConstraintSnapshot snapshot)
    {
        _ = MechanicsSolverHintsAdapter.Convert(in result, in context);
        var cast = MotionConstraintBudget.EvaluateCast(in snapshot, new MotionConstraintCastQuery
        {
            CastTimeMs = 1_300,
            SlidecastEligible = true,
            VerifiedSlideMs = 400,
        });
        if (!cast.Allowed)
            throw new InvalidOperationException($"Expected 1300ms cast to fit 1000ms stationary - 400ms credit = 900ms required, got {cast.BlockReason}.");
    }

    private static (long Bytes, int G0, int G1, int G2) MeasureRun(CandidateBench bench, int updates)
    {
        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();
        var before = GC.GetAllocatedBytesForCurrentThread();
        var g0 = GC.CollectionCount(0);
        var g1 = GC.CollectionCount(1);
        var g2 = GC.CollectionCount(2);
        bench.Run(updates);
        return (GC.GetAllocatedBytesForCurrentThread() - before,
            GC.CollectionCount(0) - g0,
            GC.CollectionCount(1) - g1,
            GC.CollectionCount(2) - g2);
    }

    private static (long Bytes, int G0, int G1, int G2) MeasureMixedRun(CandidateBench bench, int updates)
    {
        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();
        var before = GC.GetAllocatedBytesForCurrentThread();
        var g0 = GC.CollectionCount(0);
        var g1 = GC.CollectionCount(1);
        var g2 = GC.CollectionCount(2);
        bench.Run(updates, mixedModes: true);
        return (GC.GetAllocatedBytesForCurrentThread() - before,
            GC.CollectionCount(0) - g0,
            GC.CollectionCount(1) - g1,
            GC.CollectionCount(2) - g2);
    }

    private static (long Bytes, int G0, int G1, int G2) MeasureOutlook(OutlookBench bench, int updates)
    {
        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();
        var before = GC.GetAllocatedBytesForCurrentThread();
        var g0 = GC.CollectionCount(0);
        var g1 = GC.CollectionCount(1);
        var g2 = GC.CollectionCount(2);
        bench.Run(updates);
        return (GC.GetAllocatedBytesForCurrentThread() - before,
            GC.CollectionCount(0) - g0,
            GC.CollectionCount(1) - g1,
            GC.CollectionCount(2) - g2);
    }

    private readonly record struct CandidateCounters(
        int Build, int OldCalls, int Range, int Freeze, int Validate, int Requests);

    private static CandidateCounters Snapshot(CandidateBench bench) => new(
        bench.Rotation.BuildCalls,
        bench.Rotation.OldCalls,
        bench.Host.RangeCalls,
        bench.Host.FreezeCalls,
        bench.Host.ValidateCalls,
        bench.Host.Requests);

    private enum LegacyOutcome
    {
        StopForFrame,
        ExecuteThenReject,
    }

    private enum CandidateMode
    {
        ThreePrecheckReject,
        TwoPrecheckReject,
        OnePrecheckReject,
        FourItemInvalidBatch,
    }

    // 三候选 / 4 项非法批次的真实调度器路径：直接 IRotationCallbackHost 避免 Roslyn 代理开销；
    // 旧行为对照走同一调度器与宿主，仅停用候选能力。
    private sealed class CandidateBench : IDisposable
    {
        private readonly CandidateBatch _three = ThreeCandidateBatch();
        private readonly CandidateBatch _invalid = FourItemInvalidBatch();
        private readonly LegacyOutcome _legacyOutcome;
        private CombatFrame _frame;

        public CandidateBench(bool enableCandidates, bool diagnosticsEnabled, LegacyOutcome legacyOutcome)
        {
            _legacyOutcome = legacyOutcome;
            Scheduler = new CombatScheduler(diagnosticsEnabled);
            Host = new PerfHost();
            Rotation = new PerfRotation(enableCandidates, legacyOutcome, _three);
            _frame = BuildFrame();
            NowMs = 100;
        }

        public CombatScheduler Scheduler { get; }
        public PerfHost Host { get; }
        public PerfRotation Rotation { get; }
        public long NowMs { get; private set; }

        public void Step(CandidateMode mode, long atMs)
        {
            NowMs = atMs;
            Host.Mode = mode switch
            {
                CandidateMode.ThreePrecheckReject => RangeMode.AllOutOfRange,
                CandidateMode.TwoPrecheckReject => RangeMode.FirstOutOfRange,
                CandidateMode.OnePrecheckReject => RangeMode.AllInRange,
                CandidateMode.FourItemInvalidBatch => RangeMode.AllInRange,
                _ => RangeMode.AllInRange,
            };
            Host.RejectValidation = mode is CandidateMode.OnePrecheckReject or CandidateMode.TwoPrecheckReject;
            Rotation.Batch = mode == CandidateMode.FourItemInvalidBatch ? _invalid : _three;
            Rotation.LegacyExecute = mode is CandidateMode.OnePrecheckReject or CandidateMode.TwoPrecheckReject
                || _legacyOutcome == LegacyOutcome.ExecuteThenReject;
            Execute(atMs);
        }

        public void Run(int updates, bool mixedModes = false)
        {
            var start = NowMs + 1;
            for (var i = 0; i < updates; i++)
            {
                var atMs = start + i * FrameStepMs;
                NowMs = atMs;
                if (mixedModes)
                {
                    // 正式拒绝路径（1–2 次预检后唯一正式校验拒绝）：A/B 在同一帧都走到表单拒绝且恰好 1 次请求尝试被拒。
                    var slot = i & 1;
                    var mode = slot == 0 ? CandidateMode.OnePrecheckReject : CandidateMode.TwoPrecheckReject;
                    Host.Mode = mode switch
                    {
                        CandidateMode.TwoPrecheckReject => RangeMode.FirstOutOfRange,
                        _ => RangeMode.AllInRange,
                    };
                    Host.RejectValidation = true;
                    Rotation.Batch = _three;
                    Rotation.LegacyExecute = true;
                }
                else
                {
                    // 最坏分支：3 候选全被预检跳过（3 次预检 → 拒绝/停帧）；每 16 帧一次 4 项非法整批拒绝。
                    var invalid = (i & 15) == 15;
                    Host.Mode = invalid ? RangeMode.AllInRange : RangeMode.AllOutOfRange;
                    Host.RejectValidation = false;
                    Rotation.Batch = invalid ? _invalid : _three;
                    Rotation.LegacyExecute = _legacyOutcome == LegacyOutcome.ExecuteThenReject;
                }
                Execute(atMs);
            }
        }

        private void Execute(long atMs)
        {
            _frame = _frame with { Header = _frame.Header with { SampledAtMs = atMs } };
            var state = State(atMs, gcd: 400, duration: 2_500, cycle: 1) with
            {
                HoldCasts = false,
                ManualActionsEnabled = false,
            };
            Scheduler.ExecuteFrame(_frame, state, Host, Rotation, enabled: true, paused: false);
        }

        public void Dispose() => Rotation.Dispose();
    }

    private enum RangeMode
    {
        AllInRange,
        FirstOutOfRange,
        AllOutOfRange,
    }

    private sealed class PerfHost : IActionExecutionHost
    {
        public RangeMode Mode { get; set; } = RangeMode.AllInRange;
        public bool RejectValidation { get; set; }
        public int RangeCalls { get; private set; }
        public int FreezeCalls { get; private set; }
        public int ValidateCalls { get; private set; }
        public int Requests { get; private set; }

        public FrozenSubmission Freeze(ActionIntent intent, CombatFrame frame)
        {
            FreezeCalls++;
            var id = ParseId(intent.ActionKey.Value);
            return new FrozenSubmission(ContractErrorCode.None, id, ResolvedActionTarget.ForObjectId(EnemyId));
        }

        public ContractErrorCode ValidateLive(ActionIntent intent, uint actualId, ResolvedActionTarget target)
        {
            ValidateCalls++;
            return RejectValidation ? ContractErrorCode.ActionUnavailable : ContractErrorCode.None;
        }

        public bool Request(ActionIntent intent, uint actualId, ResolvedActionTarget target)
        {
            Requests++;
            return true;
        }

        public CandidateRangePreview PreviewCandidateRange(uint actualId, ResolvedActionTarget target)
        {
            RangeCalls++;
            return Mode switch
            {
                RangeMode.AllOutOfRange => CandidateRangePreview.OutOfRange,
                RangeMode.FirstOutOfRange => actualId == 10u ? CandidateRangePreview.OutOfRange : CandidateRangePreview.InRange,
                _ => CandidateRangePreview.InRange,
            };
        }

        private static uint ParseId(string key) => key switch
        {
            "action-10" => 10u,
            "action-11" => 11u,
            "action-12" => 12u,
            _ => 0u,
        };
    }

    private sealed class PerfRotation : IRotationCallbackHost
    {
        private readonly IReadOnlyList<ResolverRegistration> _registrations = [new("Gcd:main", ResolverLane.Gcd)];
        private readonly ActionCatalog _catalog = BuildCatalog();
        private readonly ActionIntent _legacyIntent = CandidateIntent("action-10", 1) with { Source = "legacy" };

        public PerfRotation(bool supportsCandidates, LegacyOutcome legacyOutcome, CandidateBatch initialBatch)
        {
            SupportsCandidatesEnabled = supportsCandidates;
            LegacyOutcome = legacyOutcome;
            Batch = initialBatch;
        }

        public bool SupportsCandidatesEnabled { get; }
        public LegacyOutcome LegacyOutcome { get; }
        public bool LegacyExecute { get; set; }
        public CandidateBatch Batch { get; set; }
        public int BuildCalls { get; private set; }
        public int OldCalls { get; private set; }
        public int OutlookCalls { get; private set; }
        public string Name => "perf";
        public string Author => "tests";
        public IReadOnlyList<ResolverRegistration> ResolverRegistrations => _registrations;
        public ActionCatalog ActionCatalog => _catalog;

        public bool SupportsCandidates(string resolverKey) => SupportsCandidatesEnabled;

        public CandidateBuildResult BuildCandidates(ICombatFrame frame, string resolverKey, long epoch)
        {
            BuildCalls++;
            return new(CandidateBuildOutcome.Candidates, Batch);
        }

        public ResolverResult Resolve(ICombatFrame frame, string resolverKey, long epoch)
        {
            OldCalls++;
            if (!LegacyExecute && LegacyOutcome == LegacyOutcome.StopForFrame)
                return ResolverResult.StopForFrame;
            return ResolverResult.Execute(_legacyIntent);
        }

        public void Dispose() { }
    }

    // ─────────────────────────── Outlook + 在线运动预算 ───────────────────────────

    private sealed class OutlookBench : IDisposable
    {
        private CombatFrame _frame;

        public OutlookBench(bool withOutlook, bool diagnosticsEnabled)
        {
            Preview = new OutlookCastPreviewChannel();
            Scheduler = new CombatScheduler(diagnosticsEnabled, Preview);
            Host = new PerfHost { Mode = RangeMode.AllInRange };
            Rotation = new OutlookRotation(withOutlook);
            _frame = BuildFrame();
            NowMs = 100;
        }

        public CombatScheduler Scheduler { get; }
        public OutlookCastPreviewChannel Preview { get; }
        public PerfHost Host { get; }
        public OutlookRotation Rotation { get; }
        public long NowMs { get; private set; }

        public void Run(int updates)
        {
            var start = NowMs + 1;
            for (var i = 0; i < updates; i++)
            {
                var atMs = start + i * FrameStepMs;
                NowMs = atMs;
                _frame = _frame with { Header = _frame.Header with { SampledAtMs = atMs } };
                var state = State(atMs, gcd: 400, duration: 2_500, cycle: 1) with
                {
                    HoldCasts = false,
                    ManualActionsEnabled = false,
                };
                Scheduler.ExecuteFrame(_frame, state, Host, Rotation, enabled: true, paused: false);
            }
        }

        public void Dispose() => Rotation.Dispose();
    }

    private sealed class OutlookRotation : IRotationCallbackHost
    {
        private readonly IReadOnlyList<ResolverRegistration> _registrations = [new("Gcd:main", ResolverLane.Gcd)];
        private readonly ActionCatalog _catalog = BuildCatalog();
        private readonly OutlookPlan _plan = BuildOutlookPlan();

        public OutlookRotation(bool withOutlook) => WithOutlook = withOutlook;

        public bool WithOutlook { get; }
        public int OutlookCalls { get; private set; }
        public int OldCalls { get; private set; }
        public string Name => "perf-outlook";
        public string Author => "tests";
        public IReadOnlyList<ResolverRegistration> ResolverRegistrations => _registrations;
        public ActionCatalog ActionCatalog => _catalog;
        public bool SupportsOutlook => WithOutlook;

        public ResolverResult Resolve(ICombatFrame frame, string resolverKey, long epoch)
        {
            OldCalls++;
            return ResolverResult.StopForFrame;
        }

        public OutlookInvocationResult InvokeOutlook(ICombatFrame frame, long epoch)
        {
            OutlookCalls++;
            return new(OutlookInvocationOutcome.Plan, _plan);
        }

        private static OutlookPlan BuildOutlookPlan() => new()
        {
            HorizonMs = 500,
            Gcd = PlannedGcdPlan.Create(new[]
            {
                new PlannedGcdStep
                {
                    ActionKey = new ActionCatalogKey("action-10"),
                    Target = ActionTarget.ForObjectId(EnemyId),
                    StartOffsetMs = 0,
                    EffectOffsetMs = 1_300,
                    CastTimeMs = 1_300,
                },
            }),
        };

        public void Dispose() { }
    }
}
