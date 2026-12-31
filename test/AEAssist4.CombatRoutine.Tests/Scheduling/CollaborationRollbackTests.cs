using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using AEAssist4.CombatRoutine;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Framework.MemApi;
using AEAssist4.Jobs;
using AEAssist4.Mechanics;
using AEAssist4.Movement;
using Xunit;
using static AEAssist4.CombatRoutine.Tests.SchedulerScaffold;
using ContractErrorCode = AEAssist4.CombatRoutine.Contracts.ErrorCode;
using ResolvedActionTarget = AEAssist4.Framework.MemApi.ResolvedActionTarget;

namespace AEAssist4.CombatRoutine.Tests;

/// <summary>
/// B14 能力回滚演练（宿主侧）：在同一输入下逐一关闭新增能力，验证旧行为可恢复、无重复请求/错误放行，
/// 旧 v1/v2 DLL 不重编译仍走旧 Resolve；B05–B11 预算/方向/位移新输入缺省时回退旧保守路径；
/// 以及 B05 作用域复用（每 Update 0 字节）后无跨 Update 状态泄漏。不引入任何生产默认行为改变。
/// </summary>
[Collection(LegacyBinaryCollaborationTests.ProbeCollection)]
public sealed class CollaborationRollbackTests
{
    private const ulong EnemyId = 8;
    private const string TraceKey = "AEASSIST.B04.TRACE";
    private const string WeakKey = "AEASSIST.B04.WEAK";
    private const string V2Folder = "LegacyV2Package";
    private const string V2Resource = "AEAssist4.CombatRoutine.Tests.Assets.legacy-packages.LegacyV2Package.dll";

    // ─────────────────────────── 1) 候选 / Outlook 关闭：旧 Resolve 与单一请求恢复 ───────────────────────────

    [Fact]
    public void CandidatesAndOutlookOffRestoreLegacyResolveWithSingleRequestAndNoNewDiagnostics()
    {
        // A：旧行为对照——v3 包不注册 WithCandidates/WithOutlook（或旧 v2 包）；同一帧输入。
        var legacyRotation = new RollbackRotation(candidatesEnabled: false, outlookEnabled: false);
        var legacyHost = new RollbackHost();
        var legacyScheduler = new CombatScheduler();
        var frame = BuildFrame();
        ExecuteFrame(legacyScheduler, legacyHost, legacyRotation, frame, 100);

        Assert.Equal(1, legacyRotation.OldCalls);
        Assert.Equal(0, legacyRotation.BuildCalls);
        Assert.Equal(0, legacyRotation.OutlookCalls);
        Assert.Equal(1, legacyHost.Requests);
        Assert.Single(legacyScheduler.Attempts);
        Assert.DoesNotContain(legacyScheduler.Diagnostics, d => d.StartsWith("Candidate:", StringComparison.Ordinal));
        Assert.DoesNotContain(legacyScheduler.Diagnostics, d => d.StartsWith("Outlook:", StringComparison.Ordinal));

        // B：同输入只打开候选；授权/正式校验/请求与旧路径等价（同一实际动作、恰好 1 次请求），不回退旧 handler。
        var candidateRotation = new RollbackRotation(candidatesEnabled: true, outlookEnabled: false, batchCount: 1);
        var candidateHost = new RollbackHost();
        var candidateScheduler = new CombatScheduler();
        ExecuteFrame(candidateScheduler, candidateHost, candidateRotation, frame, 100);

        Assert.Equal(0, candidateRotation.OldCalls);
        Assert.Equal(1, candidateRotation.BuildCalls);
        Assert.Equal(0, candidateRotation.OutlookCalls);
        Assert.Equal(1, candidateHost.Requests);
        var legacyAttempt = Assert.Single(legacyScheduler.Attempts);
        var candidateAttempt = Assert.Single(candidateScheduler.Attempts);
        Assert.Equal(legacyAttempt.ActualId, candidateAttempt.ActualId);
        Assert.Equal(legacyAttempt.ActionKey, candidateAttempt.ActionKey);
        Assert.Contains(candidateScheduler.Diagnostics, d => d.StartsWith("Candidate:Selected:Gcd:main:1", StringComparison.Ordinal));
        Assert.Contains(candidateScheduler.Diagnostics, d => d.StartsWith("Candidate:Accepted:Gcd:main:1", StringComparison.Ordinal));

        // C：仅打开 Outlook（候选不注册）——旧 Resolve 仍是唯一选路来源、1 次请求，无候选诊断；
        // 只读预告不建立冻结/不占请求配额（scheduler 默认无 channel 时消费者更看不到预告，旧路径不受影响）。
        var outlookRotation = new RollbackRotation(candidatesEnabled: false, outlookEnabled: true);
        var outlookHost = new RollbackHost();
        var outlookScheduler = new CombatScheduler();
        ExecuteFrame(outlookScheduler, outlookHost, outlookRotation, frame, 100);

        Assert.Equal(1, outlookRotation.OldCalls);
        Assert.Equal(0, outlookRotation.BuildCalls);
        Assert.Equal(1, outlookRotation.OutlookCalls);
        Assert.Equal(1, outlookHost.Requests);
        Assert.Single(outlookScheduler.Attempts);
        Assert.DoesNotContain(outlookScheduler.Diagnostics, d => d.StartsWith("Candidate:", StringComparison.Ordinal));
        Assert.Contains(outlookScheduler.Diagnostics, d => d.StartsWith("Outlook:Preview:action-10:1300:0:500:target=8", StringComparison.Ordinal));
        // 受理硬读条后的排队冻结是既有提交语义（来自实际受理的 GCD，不来自只读预告）：旧行为保持不变。
        Assert.True(outlookScheduler.TryGetPendingQueuedHardcast(100, out var queuedCastMs, out _));
        Assert.Equal(1_300, queuedCastMs);
    }

    // ─────────────────────────── 2) 预报投影/DecisionView.Forecast 关闭：恢复未启用/未知默认 ───────────────────────────

    [Fact]
    public void ForecastSourceOffRestoresDefaultUnknownViewWithoutFakingPermission()
    {
        var frame = BuildFrame();
        var runtime = new EncounterForecastRuntime();
        // 无时间轴/无预报源：Resolve 立即回默认未知，不沿用上一代投影。
        runtime.Resolve(frame, schedule: null, new TimelinePhaseState("p1", 0, 0), 1, default, annotation: null,
            contentRevision: 0, out var view, out var constraints);
        Assert.False(view.IsAvailable);
        Assert.Equal(ForecastCoverage.Unknown, view.GetCoverage(ForecastPartition.Movement));
        Assert.Equal(ForecastCoverage.Unknown, view.GetCoverage(ForecastPartition.Hazard));
        Assert.Equal(ForecastAnswer.Unknown, view.Query(ForecastPartition.Movement, frame.Header.SampledAtMs));
        Assert.Equal(ForecastAnswer.Unknown, view.CanHardcastAt(frame.Header.SampledAtMs, 1_300));
        Assert.Equal(ForecastAnswer.Unknown, view.IsTargetableAt(EnemyId, frame.Header.SampledAtMs));
        Assert.Equal(0, view.NextWakeAtMs);
        Assert.False(constraints.IsAvailable);
        Assert.Null(constraints.MaxCastTimeMs);
        Assert.Null(constraints.MaxStationaryMs);
        Assert.False(constraints.HoldCasts);

        // 投影关闭（ProjectionEnabled=false）同样不伪造任何许可/覆盖。
        var disabledInput = new EncounterForecastInput
        {
            SampledAtMs = 10_000,
            RunGeneration = 1,
            PhaseVisit = 1,
            PhaseId = "p1",
            ProjectionEnabled = false,
            Windows = [new ForecastInputWindow { Kind = ForecastWindowKind.Move, Source = ForecastSourceKind.Timeline, StartOffsetMs = 1_000, EndOffsetMs = 2_000, IsHard = true }],
            Coverage = [new ForecastCoverageInterval(ForecastPartition.Movement, 0, 60_000)],
        };
        var projection = EncounterForecastProjector.Project(in disabledInput);
        Assert.False(projection.View.IsAvailable);
        Assert.Equal(ForecastCoverage.Unknown, projection.View.GetCoverage(ForecastPartition.Movement));
        Assert.Equal(ForecastAnswer.Unknown, projection.View.Query(ForecastPartition.Movement, 10_000));
        Assert.False(projection.Constraints.IsAvailable);
    }

    // ─────────────────────────── 3) B08/B10 新预算/方向输入缺省：旧保守门控恢复 ───────────────────────────

    [Fact]
    public void MissingStationaryBudgetAndFacingSnapshotFallBackToLegacyConservativeGates()
    {
        // B08：仅旧 MaxCastTimeMs（无 MaxStationaryMs）→ 旧保守上限拦截 1300ms 读条。
        var legacyGate = new CastSubmissionGate(holdCasts: false, maxCastTimeMs: 800, maxStationaryMs: null);
        Assert.True(legacyGate.Blocks(ActionKind.Gcd, 1_300, new ActionCatalogKey("action-10"), 10u));
        Assert.True(legacyGate.TryPreviewBlock(ActionKind.Gcd, 1_300, 10u, out var legacyReason));
        Assert.Equal(MotionCastBlockReason.LegacyLimit, legacyReason);

        // 关闭新预算路径（MaxStationaryMs=null）时，旧字段是唯一判据；提供同一 800ms 纯驻留预算时走同源门控。
        var tightBudget = new CastSubmissionGate(holdCasts: false, maxCastTimeMs: null, maxStationaryMs: 800);
        Assert.True(tightBudget.Blocks(ActionKind.Gcd, 1_300, new ActionCatalogKey("action-10"), 10u));
        Assert.True(tightBudget.TryPreviewBlock(ActionKind.Gcd, 1_300, 10u, out var budgetReason));
        Assert.Equal(MotionCastBlockReason.StationaryWindow, budgetReason);
        // 1000ms 纯驻留 - 450ms 已验证滑步 = 900ms ≤ 850ms？不：1300-450=850 ≤ 1000 → 允许。
        var roomyBudget = new CastSubmissionGate(holdCasts: false, maxCastTimeMs: null, maxStationaryMs: 1_000);
        Assert.False(roomyBudget.Blocks(ActionKind.Gcd, 1_300, new ActionCatalogKey("action-10"), 10u));

        // B10：FacingGate 快照不可用（无快照）→ 回退旧 SuppressTargetFacingActions。
        var frame = BuildFrame();
        var oldSuppress = State(100) with { SuppressTargetFacingActions = true, FacingGate = null };
        Assert.True(FacingGateEvaluator.BlocksTargetFacing(in frame, in oldSuppress, ActionTarget.CurrentTarget,
            ResolvedActionTarget.ForObjectId(EnemyId), 0L));
        var oldAllow = State(100) with { SuppressTargetFacingActions = false, FacingGate = null };
        Assert.False(FacingGateEvaluator.BlocksTargetFacing(in frame, in oldAllow, ActionTarget.CurrentTarget,
            ResolvedActionTarget.ForObjectId(EnemyId), 0L));
        // 旧禁向为真但快照未携带任何约束：仍按旧保守阻断（不因空快照放宽）。
        var emptySnapshot = new FacingConstraintSnapshot();
        emptySnapshot.Begin(1f);
        var emptyHost = State(100) with { SuppressTargetFacingActions = true, FacingGate = emptySnapshot };
        Assert.True(FacingGateEvaluator.BlocksTargetFacing(in frame, in emptyHost, ActionTarget.CurrentTarget,
            ResolvedActionTarget.ForObjectId(EnemyId), 0L));
        // 快照不可用 (IsAvailable=false) 同样回退旧禁向。
        var unavailableSnapshot = new FacingConstraintSnapshot();
        unavailableSnapshot.Clear();
        var unavailableHost = State(100) with
        {
            SuppressTargetFacingActions = true,
            FacingGate = unavailableSnapshot,
        };
        Assert.True(FacingGateEvaluator.BlocksTargetFacing(in frame, in unavailableHost, ActionTarget.CurrentTarget,
            ResolvedActionTarget.ForObjectId(EnemyId), 0L));
    }

    // ─────────────────────────── 4) 旧 v2 DLL 不重编译：旧调度路径与旧回调 ───────────────────────────

    [Fact]
    public void LegacyV2DllUnchangedRunsOldSchedulerPathWithNewCapabilitiesAbsent()
    {
        using var root = new TemporaryDirectory();
        var installedPath = InstallLegacyFixture(root.Path, V2Folder, V2Resource);
        var resourceHash = HashOfResource(V2Resource);
        Assert.Equal(resourceHash, HashOfFile(installedPath));

        var trace = new List<string>();
        AppDomain.CurrentDomain.SetData(TraceKey, trace);
        AppDomain.CurrentDomain.SetData(WeakKey, new List<WeakReference>());
        try
        {
            JobId? currentJob = null;
            var client = DispatchProxyStub.Create<IMemApiClient>((method, _) => method.Name switch
            {
                "get_IsLoggedIn" => true,
                "get_CurrentJob" => currentJob,
                _ => DispatchProxyStub.Default(method.ReturnType),
            });
            using var harness = new RotationManagerTestHarness(acrRootDirectory: root.Path, client: client, initialJob: null);
            var manager = harness.Manager;
            manager.ReloadAll();
            var loaded = Assert.Single(manager.Snapshot.LoadedRotations);
            Assert.Equal(2, loaded.ContractVersion);
            currentJob = JobId.Bard;
            Assert.True(manager.SelectRotationByKey("test.legacy.v2::main"));

            // 旧 DLL 的公开协作能力必须全部保持不支持（v2 包即使未重编也不启用任何新路径）。
            var rotation = loaded.Rotation;
            Assert.Equal(2, rotation.ContractVersion);
            Assert.False(rotation.SupportsOutlook);
            Assert.False(rotation.SupportsCandidates("Gcd:legacy-gcd"));
            Assert.Equal(CandidateBuildOutcome.Unsupported, rotation.BuildCandidates(BuildFrame(), "Gcd:legacy-gcd", 1).Outcome);
            Assert.Equal(OutlookInvocationOutcome.Unsupported, rotation.InvokeOutlook(BuildFrame(), 1).Outcome);

            // 真实调度器 + 旧 v2 包（未重编）：走旧 Resolve、恰好 1 次请求/attempt，无任何新能力诊断/冻结。
            var scheduler = new CombatScheduler();
            var host = new RollbackHost();
            var frame = BuildFrame();
            ExecuteFrame(scheduler, host, rotation, frame, 100);

            Assert.Contains("v2.gcd", trace);
            Assert.Equal(1, host.Requests);
            var attempt = Assert.Single(scheduler.Attempts);
            Assert.Equal(10u, attempt.ActualId);
            Assert.DoesNotContain(scheduler.Diagnostics, d => d.StartsWith("Candidate:", StringComparison.Ordinal));
            Assert.DoesNotContain(scheduler.Diagnostics, d => d.StartsWith("Outlook:", StringComparison.Ordinal));
            Assert.False(scheduler.IsPendingQueuedCastActive);

            // 文件内容未变（未重编译）；卸载后旧 ALC 可回收。
            Assert.True(manager.Unload(V2Folder));
            Assert.Equal(resourceHash, HashOfFile(installedPath));
        }
        finally
        {
            AppDomain.CurrentDomain.SetData(TraceKey, null);
            AppDomain.CurrentDomain.SetData(WeakKey, null);
        }
    }

    // ─────────────────────────── 5) B05 作用域池化：复用不泄漏、序号单调、重入不新开配额 ───────────────────────────

    [Fact]
    public void FrameworkUpdateScopeReusesSingleInstancePerThreadWithoutCrossUpdateLeak()
    {
        FrameworkUpdateScope first;
        long firstSequence;
        using (var lease = FrameworkUpdateScope.EnterPipeline())
        {
            first = lease.Scope!;
            firstSequence = first.Sequence;
            Assert.True(first.IsPipelineUpdate);
            Assert.True(first.TryReserveActionRequest(ActionRequestSource.Combat));
            Assert.True(first.TryBeginMovementArbitration());
            var micro = default(MicroMovementRequest);
            var range = default(CombatPositioningRangeFeedback);
            first.PublishCombatMovement(in micro, in range, 100);
            Assert.True(first.TryGetCombatMovement(out _));
            // 重入不开启新配额、不替换发布槽。
            using var nested = FrameworkUpdateScope.EnterPipeline();
            Assert.False(nested.Owns);
            Assert.Same(first, nested.Scope);
            Assert.Equal(firstSequence, nested.Scope!.Sequence);
            Assert.Equal(1, nested.Scope.ActionRequestAttempts);
        }

        // 下一次 Update 复用同一实例但状态全部复位：序号单调递增、配额/裁决/发布槽归零、无跨 Update 泄漏。
        using (var next = FrameworkUpdateScope.EnterPipeline())
        {
            var scope = next.Scope!;
            Assert.Same(first, scope);
            Assert.True(next.Owns);
            Assert.True(scope.Sequence > firstSequence);
            Assert.True(scope.IsPipelineUpdate);
            Assert.Equal(0, scope.ActionRequestAttempts);
            Assert.Equal(default(ActionRequestSource), scope.LastActionRequestSource);
            Assert.Equal(PausedDirectKind.None, scope.PausedDirectChoice);
            Assert.False(scope.MovementArbitrated);
            Assert.False(scope.TryGetCombatMovement(out _));
            Assert.False(scope.TryGetDutyMovement(out _));
            Assert.False(scope.ActionRequestAttempted);
            Assert.True(scope.TryReserveActionRequest(ActionRequestSource.DutyFlowSprint));
            Assert.Equal(1, scope.ActionRequestAttempts);
        }

        // 非管线 Enter 复用同一缓存实例且 IsPipelineUpdate 复位为 false。
        using (var direct = FrameworkUpdateScope.Enter())
        {
            Assert.Same(first, direct.Scope);
            Assert.False(direct.Scope!.IsPipelineUpdate);
            Assert.True(direct.Scope.Sequence > firstSequence + 1);
        }
        Assert.False(FrameworkUpdateScope.IsActive);
        Assert.True(FrameworkUpdateScope.LastIssuedSequence >= firstSequence + 2);
    }

    // ─────────────────────────── 夹具 ───────────────────────────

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
                },
                Encounter = new EncounterSnapshot(true, 0, null, 1, 1, DutyState.InProgress, 0, false, false, false, null) { IsBetweenAreas = false },
            };
        }, null, 100);
        return built;
    }

    private static ActionStateSnapshot StateOf(string key, uint resolvedId, long castMs) => new(
        new ActionCatalogKey(key), Availability.Available, resolvedId, resolvedId, true, true,
        2_500, 0, 1, 1, 0, castMs, 0, 0, 25f, ActionTargetCompatibility.Hostile, true, true);

    private static void ExecuteFrame(CombatScheduler scheduler, RollbackHost host, IRotationCallbackHost rotation, CombatFrame baseFrame, long atMs)
    {
        var frame = baseFrame with { Header = baseFrame.Header with { SampledAtMs = atMs } };
        var state = State(atMs, gcd: 400, duration: 2_500, cycle: 1) with
        {
            HoldCasts = false,
            ManualActionsEnabled = false,
        };
        scheduler.ExecuteFrame(frame, state, host, rotation, enabled: true, paused: false);
    }

    private static ActionCatalog Catalog() => new(
    [
        new(new("action-10"), ActionKind.Gcd, 10, ActionTargetCompatibility.Hostile, false),
        new(new("action-11"), ActionKind.Gcd, 11, ActionTargetCompatibility.Hostile, false),
    ]);

    private static ActionIntent Intent(string key, int id) => new(
        new ActionCatalogKey(key), ActionKind.Gcd, ActionLane.Gcd, ActionTarget.ForObjectId(EnemyId), Source: "rollback-" + id);

    private sealed class RollbackHost : IActionExecutionHost
    {
        public int Requests { get; private set; }
        public int FreezeCalls { get; private set; }
        public int ValidateCalls { get; private set; }

        public FrozenSubmission Freeze(ActionIntent intent, CombatFrame frame)
        {
            FreezeCalls++;
            return new FrozenSubmission(ContractErrorCode.None, 10u, ResolvedActionTarget.ForObjectId(EnemyId));
        }

        public ContractErrorCode ValidateLive(ActionIntent intent, uint actualId, ResolvedActionTarget target)
        {
            ValidateCalls++;
            return ContractErrorCode.None;
        }

        public bool Request(ActionIntent intent, uint actualId, ResolvedActionTarget target)
        {
            Requests++;
            return true;
        }
    }

    private sealed class RollbackRotation : IRotationCallbackHost
    {
        private readonly IReadOnlyList<ResolverRegistration> _registrations = [new("Gcd:main", ResolverLane.Gcd)];
        private readonly ActionCatalog _catalog = Catalog();
        private readonly CandidateBatch _batch;
        private readonly OutlookPlan _plan;

        public RollbackRotation(bool candidatesEnabled, bool outlookEnabled, int batchCount = 1)
        {
            CandidatesEnabled = candidatesEnabled;
            OutlookEnabled = outlookEnabled;
            Span<Candidate> items =
            [
                new Candidate(1, Intent("action-10", 1)),
                new Candidate(2, Intent("action-11", 2)),
            ];
            _batch = CandidateBatch.Create(items[..batchCount]);
            _plan = new OutlookPlan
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
        }

        public bool CandidatesEnabled { get; }
        public bool OutlookEnabled { get; }
        public int OldCalls { get; private set; }
        public int BuildCalls { get; private set; }
        public int OutlookCalls { get; private set; }
        public string Name => "rollback";
        public string Author => "tests";
        public IReadOnlyList<ResolverRegistration> ResolverRegistrations => _registrations;
        public ActionCatalog ActionCatalog => _catalog;
        public bool SupportsCandidates(string resolverKey) => CandidatesEnabled;
        public bool SupportsOutlook => OutlookEnabled;

        public ResolverResult Resolve(ICombatFrame frame, string resolverKey, long epoch)
        {
            OldCalls++;
            return ResolverResult.Execute(Intent("action-10", 1) with { Source = "legacy" });
        }

        public CandidateBuildResult BuildCandidates(ICombatFrame frame, string resolverKey, long epoch)
        {
            BuildCalls++;
            return new(CandidateBuildOutcome.Candidates, _batch);
        }

        public OutlookInvocationResult InvokeOutlook(ICombatFrame frame, long epoch)
        {
            OutlookCalls++;
            return new(OutlookInvocationOutcome.Plan, _plan);
        }

        public bool NotifyCandidateAccepted(string resolverKey, in AcceptedCandidate accepted) => true;

        public void Dispose() { }
    }

    private static string InstallLegacyFixture(string acrRoot, string folder, string resourceName)
    {
        var dir = Path.Combine(acrRoot, folder);
        Directory.CreateDirectory(dir);
        var path = Path.Combine(dir, folder + ".dll");
        using var stream = typeof(CollaborationRollbackTests).Assembly.GetManifestResourceStream(resourceName)
            ?? throw new InvalidOperationException($"Missing embedded legacy package resource '{resourceName}'.");
        using var file = File.Create(path);
        stream.CopyTo(file);
        return path;
    }

    private static string HashOfResource(string resourceName)
    {
        using var stream = typeof(CollaborationRollbackTests).Assembly.GetManifestResourceStream(resourceName)
            ?? throw new InvalidOperationException($"Missing embedded legacy package resource '{resourceName}'.");
        return Convert.ToHexString(SHA256.HashData(stream));
    }

    private static string HashOfFile(string path) => Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path)));
}
