using System.Numerics;
using System.Reflection;
using System.Runtime.Loader;
using AEAssist4.CombatRoutine;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Framework.MemApi;
using AEAssist4.Jobs.BlackMage;
using AEAssist4.Mechanics;
using AEAssist4.Simulator.Mocks;
using Xunit;
using ContractErrorCode = AEAssist4.CombatRoutine.Contracts.ErrorCode;

namespace AEAssist4.CombatRoutine.Tests;

/// <summary>
/// B12 黑魔受限窗口候选/纯前瞻测试夹具：加载真实 BlackMageAI 包并冻结，按宿主 RotationManager 同口径把
/// resolver / 候选 build+accepted / outlook / update 回调注册进真实 PackageRotationProxy；帧由 HeadlessCombatHarness 构造。
/// 候选/受理/前瞻全部走真实代理与真实 handler，policy 实例从真实候选委托取得（仅用于读取 tracker 快照断言）。
/// </summary>
internal sealed class BlmWindowFixture : IDisposable
{
    public const string PackageFolder = "BlackMageAI";
    public const string PackageAssembly = "BlackMageAI.dll";
    public const string RotationKey = "AEAssist.ACR.BlackMageAI::ai.blm";
    public const string WindowResolverKey = "Gcd:blackmage-gcd-window";
    public const string LegacyGcdResolverKey = "Gcd:blackmage-gcd";
    public const ulong DummyId = 10;
    public const long Epoch = 1;

    private readonly Assembly _assembly;

    public BlmWindowFixture(int contractVersion = 3)
    {
        var path = Path.Combine(RepositoryRoots.OutputRoot(), "Output", RepositoryRoots.Configuration, "ACR", PackageFolder, PackageAssembly);
        Assert.True(File.Exists(path), $"Built package assembly not found: {path}");
        _assembly = AssemblyLoadContext.Default.LoadFromAssemblyPath(path);
        var packageType = _assembly.GetTypes()
            .Single(t => typeof(IRoutinePackage).IsAssignableFrom(t) && !t.IsAbstract && !t.IsInterface);
        var package = (IRoutinePackage)Activator.CreateInstance(packageType)!;
        var info = Assert.Single(package.GetRotations());
        Frozen = package.CreateRotation(info.RotationId).Freeze();

        Registry = new PackageInvocationRegistry();
        Session = PackageSessionKey.Create("blm-b12-" + Guid.NewGuid().ToString("N"));
        Registry.RegisterSession(Session, static () => { });

        var resolvers = new Dictionary<string, CallbackId>(StringComparer.Ordinal);
        foreach (var kv in Frozen.ResolverHandlers)
            resolvers[kv.Key] = Registry.Register(Session, PackageCallbackKind.Resolve, kv.Value);
        var commands = new Dictionary<string, CallbackId>(StringComparer.Ordinal);
        foreach (var kv in Frozen.CommandHandlers)
            commands[kv.Key] = Registry.Register(Session, PackageCallbackKind.NamedCommand, kv.Value);
        var plans = new Dictionary<string, CallbackId>(StringComparer.Ordinal);
        foreach (var plan in Frozen.Plans)
        {
            if (plan.Callback is { } callback)
                plans[plan.Key] = Registry.Register(Session, PackageCallbackKind.PlanStep, callback);
        }
        CallbackId? enter = Frozen.Enter is null ? null : Registry.Register(Session, PackageCallbackKind.Enter, Frozen.Enter);
        CallbackId? exit = Frozen.Exit is null ? null : Registry.Register(Session, PackageCallbackKind.Exit, Frozen.Exit);
        CallbackId? update = Frozen.Update is null ? null : Registry.Register(Session, PackageCallbackKind.Update, Frozen.Update);
        CallbackId? events = Frozen.Events is null ? null : Registry.Register(Session, PackageCallbackKind.ExecutionEvent, Frozen.Events);
        var candidateBuilds = new Dictionary<string, CallbackId>(StringComparer.Ordinal);
        var candidateAccepted = new Dictionary<string, CallbackId>(StringComparer.Ordinal);
        foreach (var registration in Frozen.CandidateRegistrations)
        {
            candidateBuilds[registration.ResolverKey] = Registry.Register(Session, PackageCallbackKind.CandidateBuild, registration.Build);
            candidateAccepted[registration.ResolverKey] = Registry.Register(Session, PackageCallbackKind.CandidateAccepted, registration.Accepted);
        }
        CallbackId? outlook = Frozen.Outlook is null ? null : Registry.Register(Session, PackageCallbackKind.Outlook, Frozen.Outlook);

        var callbacks = new PackageCallbackMap
        {
            Resolvers = resolvers,
            Commands = commands,
            Plans = plans,
            Enter = enter,
            Exit = exit,
            Update = update,
            ExecutionEvent = events,
            CandidateBuilds = candidateBuilds,
            CandidateAccepted = candidateAccepted,
            Outlook = outlook,
        };
        var metadata = new RotationMetadata(
            new RotationIdentity(package.PackageId, info.RotationId),
            info.Name,
            info.Author,
            info.SupportedJobs,
            info.MinLevel,
            info.MaxLevel,
            info.Kind,
            Frozen.Resolvers,
            Frozen.Plans,
            Frozen.Commands,
            Frozen.ActionCatalog)
        {
            ContentKind = info.ContentKind,
            ContractVersion = contractVersion,
        };
        var facts = new RotationFactStore(Frozen.Facts, new TimelineInterpreter());
        Proxy = new PackageRotationProxy(Registry, Session, metadata, callbacks, facts);
        Policy = Frozen.CandidateRegistrations.Single(r => r.ResolverKey == WindowResolverKey).Build.Target!;
    }

    public FrozenRotation Frozen { get; }
    public PackageInvocationRegistry Registry { get; }
    public PackageSessionKey Session { get; }
    public PackageRotationProxy Proxy { get; }
    public object Policy { get; }
    public long NowMs { get; set; } = 5_000;

    public void Dispose()
    {
        Proxy.Dispose();
        Registry.Close(Session);
    }

    /// <summary>真实包的构造帧：100 级黑魔、可攻击目标、可配置 gauge/MP/移动/提示/动作覆盖/执行历史。</summary>
    public static CombatFrame BuildFrame(
        BlackMageGauge gauge,
        uint mp,
        bool moving = false,
        StatusSnapshot[]? statuses = null,
        WorldHints worldHints = default,
        long nowMs = 5_000,
        long? combatElapsedMs = null,
        Func<ActionStateSnapshot, ActionStateSnapshot>? actionOverride = null,
        bool canSubmitGcd = true,
        bool canSubmitOgcd = false,
        ExecutionHistory history = default,
        bool targetIsDummy = false)
    {
        var harness = new HeadlessCombatHarness { NowMs = nowMs };
        harness.Player = new PlayerSnapshot(
            1, JobId.BlackMage, 100, Vector3.Zero, 0f, 100_000, 100_000, mp, 10_000,
            IsMoving: moving, IsCasting: false, CastActionId: null, CastRemainingMs: null,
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
            false, false, null, null, true, true, false, true, 10_000_000, 10_000_000, 0, 0, null, IsDummy: targetIsDummy));
        harness.Statuses.Clear();
        if (statuses is not null)
            harness.Statuses.AddRange(statuses);
        harness.ConfigureActions(BlackMageActions.Catalog.Entries.Select(ActionSamplerEntry.FromCatalogEntry).ToArray());

        CombatFrame captured = default;
        Assert.True(harness.Publish(frame => captured = frame));

        // HeadlessCombatHarness 默认 ActionState.CastTimeMs=0（读条为 0 会被当作瞬发）；黑魔行为测试按真实动作补读条剖面：
        // 已知固有无损瞬发为 0，其余按 2000ms 读条（半读条由策略按 AF3/UI3 换算）。
        var profile = captured.ActionStates.ToArray();
        for (var i = 0; i < profile.Length; i++)
            profile[i] = BaseCastProfile(profile[i]);
        captured = captured with { ActionStates = profile };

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
            ExecutionHistory = history,
            ExecutionWindow = new ExecutionWindow(
                GcdCycle: 1,
                GcdDurationMs: 2_400,
                GcdRemainingMs: canSubmitGcd ? 0 : 1_200,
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

    private static ActionStateSnapshot BaseCastProfile(ActionStateSnapshot state) => state with
    {
        CastTimeMs = state.ActionKey.Value is "xenoglossy" or "foul" or "paradox" or "despair" or "scathe" or "umbral-soul"
            or "high-thunder" or "high-thunder-ii"
                ? 0
                : 2_000,
    };

    public void Observe(ICombatFrame frame) => Proxy.OnUpdate(frame, Epoch);

    public ResolverResult LegacyGcd(ICombatFrame frame) => Proxy.Resolve(frame, LegacyGcdResolverKey, Epoch);

    public void Accept(CombatFrame frame, AcceptedCandidate accepted) =>
        Assert.True(Proxy.NotifyCandidateAccepted(WindowResolverKey, in accepted));

    public object Snapshot(ICombatFrame frame)
    {
        const BindingFlags Flags = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance;
        var tracker = Policy.GetType().GetProperty("Tracker", Flags)!.GetValue(Policy)!;
        return tracker.GetType().GetMethod("CaptureSnapshot", Flags)!.Invoke(tracker, [frame])!;
    }

    public bool SnapshotBool(string property, ICombatFrame frame) => (bool)SnapshotProperty(property, frame)!;

    public long SnapshotLong(string property, ICombatFrame frame) => (long)SnapshotProperty(property, frame)!;

    public int SnapshotInt(string property, ICombatFrame frame) => (int)SnapshotProperty(property, frame)!;

    public uint SnapshotUInt(string property, ICombatFrame frame) => (uint)SnapshotProperty(property, frame)!;

    public object? SnapshotProperty(string property, ICombatFrame frame) =>
        Snapshot(frame).GetType().GetProperty(property, BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(Snapshot(frame));

    public string ElementTransition(ICombatFrame frame) => SnapshotProperty("ElementTransition", frame)!.ToString()!;

    /// <summary>真实求解器分支先验：分支中心位于 ±8y，ResolveInSec 为各分支有效区间终点（0/负=未声明）。</summary>
    public static SolverResult SolveBranches(params (float ResolveInSec, float Probability)[] branches)
    {
        var arena = WalkableDomain.FromArena(ArenaBounds.CreateCircle(Vector2.Zero, 20f));
        var solver = new HybridAvoidanceSolver();
        var workspace = new SolverWorkspace();
        var player = new SolverPlayerState
        {
            Position = Vector2.Zero,
            MoveSpeedYalmsPerSec = 6.0f,
            EffectiveGcdSec = 2.5f,
        };
        var config = SolverConfig.CasterTurret;
        BranchSafeRegionBuffer8 buffer = default;
        byte mask = 0;
        for (var i = 0; i < branches.Length; i++)
        {
            buffer[i] = new BranchSafeRegion
            {
                BranchId = (byte)i,
                IsValid = true,
                SlidecastAllowanceSteps = 1,
                SafeCenterXZ = new Vector2(i % 2 == 0 ? -8f : 8f, (i / 2) * 3f),
                SafeRadiusYalms = 1.5f,
                Probability = branches[i].Probability,
                ResolveInSec = branches[i].ResolveInSec,
            };
            mask |= (byte)(1 << i);
        }

        ReadOnlySpan<BranchSafeRegion> regions = buffer;
        return solver.Solve(
            workspace,
            in arena,
            ReadOnlySpan<HazardPrimitive>.Empty,
            GoalSpec.None(),
            in player,
            nowSec: 0f,
            in config,
            computeClock: null,
            regions,
            activeBranchMask: mask,
            resolvedBranchId: 0);
    }

    /// <summary>适配上下文：外部先验可选；StochasticWindowHorizonMs=0 表示外部未声明窗口。</summary>
    public static MechanicsSolverHintsContext CreateBranchContext(bool externalPrior = false, int externalHorizonMs = 0) =>
        MechanicsSolverHintsContext.Create(sampledAtMs: 5_000L, isMovingToSafety: false) with
        {
            IsTurretMode = true,
            SolvedNowSec = 0f,
            HasActiveModule = true,
            TargetabilityFlags = TargetabilityFlags.HasValidTarget,
            MovementPlanHorizonMs = 15_000,
            HasStochasticPrior = externalPrior,
            StochasticMoveProb = externalPrior ? 0.5f : 0f,
            StochasticMoveDistanceP95Yalms = externalPrior ? 2.0f : 0f,
            StochasticMoveDemandCvarGcds = externalPrior ? 0.5f : 0f,
            StochasticStationDwellProb = externalPrior ? 0.9f : 0f,
            ExpectedInstantDemandMeanGcds = externalPrior ? 0.2f : 0f,
            StochasticWindowHorizonMs = externalHorizonMs,
        };
}

/// <summary>最小 IActionExecutionHost：真实调度候选路径下记录 Freeze/Validate/Request 与动作，不触原生请求。</summary>
internal sealed class BlmExecutionHost : IActionExecutionHost, IExactActionExecutionHost
{
    public bool Accept { get; set; } = true;
    public uint ActualIdOverride { get; set; }
    public ulong TargetId { get; set; } = BlmWindowFixture.DummyId;
    public int FreezeCalls { get; private set; }
    public int ValidateCalls { get; private set; }
    public int Requests { get; private set; }
    public List<string> RequestedKeys { get; } = [];
    public ActionIntent LastIntent { get; private set; }

    public FrozenSubmission Freeze(ActionIntent intent, CombatFrame frame)
    {
        FreezeCalls++;
        LastIntent = intent;
        var actualId = ActualIdOverride != 0
            ? ActualIdOverride
            : BlackMageActions.Catalog.TryGetEntry(intent.ActionKey, out var entry) ? entry.CanonicalId : 0u;
        return new FrozenSubmission(ContractErrorCode.None, actualId, ResolvedActionTarget.ForObjectId(TargetId));
    }

    public ContractErrorCode ValidateLive(ActionIntent intent, uint actualId, ResolvedActionTarget target)
    {
        ValidateCalls++;
        return ContractErrorCode.None;
    }

    public bool Request(ActionIntent intent, uint actualId, ResolvedActionTarget target)
    {
        Requests++;
        RequestedKeys.Add(intent.ActionKey.Value);
        return Accept;
    }

    public bool RequestExactAction(ActionIntent intent, uint actualId, ResolvedActionTarget target) =>
        Request(intent, actualId, target);

    public void ReportExactActionIdChanged(ActionIntent intent, uint expectedId, uint observedId, ResolvedActionTarget target) { }

    public CandidateRangePreview PreviewCandidateRange(uint actualId, ResolvedActionTarget target) => CandidateRangePreview.InRange;

    public void PublishCandidateEngageNeed(ulong targetObjectId, CandidateEngageNeedKind kind, long atMs) { }
}

internal static class BlmWindowScheduler
{
    public static ActionExecutionResult Execute(
        CombatScheduler scheduler,
        BlmExecutionHost host,
        CombatFrame frame,
        PackageRotationProxy proxy,
        long nowMs,
        ulong actorId = 1,
        float gcdRemainingMs = 0f,
        float gcdDurationMs = 2_400f,
        long gcdCycle = 1)
    {
        var state = new ExecutionHostState(
            NowMs: nowMs,
            ActorId: actorId,
            GcdRemainingMs: gcdRemainingMs,
            GcdDurationMs: gcdDurationMs,
            AnimationLockMs: 0f,
            IsCasting: false,
            GcdCycle: gcdCycle);
        return scheduler.ExecuteFrame(frame, state, host, proxy, enabled: true, paused: false);
    }
}
