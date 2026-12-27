using System.Numerics;
using System.Reflection;
using System.Runtime.Loader;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.CombatRoutine.Tests;
using AEAssist4.Framework.Modules;
using AEAssist4.Jobs.BlackMage;
using AEAssist4.Mechanics;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Collaboration.Coverage;

/// <summary>BLM 覆盖样本的测试侧驱动：真实求解器 → 提示通道 → CompositeWorldHintsProvider → 真实 BLM 包回调。</summary>
internal static class BlmCoverageHarness
{
    public const string PackageFolder = "BlackMageAI";
    public const string PackageAssembly = "BlackMageAI.dll";
    public const ulong BossId = 10;
    public const string GcdResolverKey = "Gcd:blackmage-gcd";
    public const string OgcdResolverKey = "Ogcd:blackmage-ogcd";
    public const float PlayerMoveSpeedYps = 6.0f;

    public static FrozenRotation LoadFrozenRotation()
    {
        var path = Path.Combine(RepositoryRoots.OutputRoot(), "Output", RepositoryRoots.Configuration, "ACR", PackageFolder, PackageAssembly);
        Assert.True(File.Exists(path), $"Built package assembly not found: {path}");
        var assembly = AssemblyLoadContext.Default.LoadFromAssemblyPath(path);
        var packageType = assembly.GetTypes()
            .Single(t => typeof(IRoutinePackage).IsAssignableFrom(t) && !t.IsAbstract && !t.IsInterface);
        var package = (IRoutinePackage)Activator.CreateInstance(packageType)!;
        var info = Assert.Single(package.GetRotations());
        return package.CreateRotation(info.RotationId).Freeze();
    }

    /// <summary>测试侧撤销分支：复制真实包冻结定义，仅把指定 resolver 换成 NoDecision，模拟该分支被撤下。</summary>
    public static FrozenRotation RevokeResolver(FrozenRotation source, string resolverKey)
    {
        Assert.True(source.ResolverHandlers.ContainsKey(resolverKey), $"Resolver '{resolverKey}' not found in package.");
        var handlers = new Dictionary<string, ResolverCallback>(source.ResolverHandlers, StringComparer.Ordinal)
        {
            [resolverKey] = static (_, _) => ResolverResult.NoDecision,
        };
        return new FrozenRotation(
            source.Resolvers,
            handlers,
            source.Ui,
            source.Plans,
            source.Commands,
            source.CommandHandlers,
            source.Enter,
            source.Exit,
            source.Update,
            source.Events,
            source.Dispose,
            source.ActionCatalog,
            source.CustomUiTabs,
            source.Facts);
    }

    /// <summary>按真实包入口语义调用：先每帧 Update（Observe），再调用指定 resolver。</summary>
    public static ResolverResult Invoke(FrozenRotation frozen, CombatFrame frame, string resolverKey)
    {
        frozen.Update?.Invoke(frame, new LifecycleContext(1, default));
        return frozen.ResolverHandlers[resolverKey](frame, new ResolverContext(1, default));
    }

    public static CombatFrame BuildMobilityFrame(bool moving, bool targetIsDummy = false, WorldHints directHints = default) =>
        BuildFrame(
            MobilityGauge(),
            mp: 8_000,
            moving: moving,
            statuses: [],
            targetIsDummy: targetIsDummy,
            actionOverride: BlockHigherOgcds,
            directHints: directHints);

    public static CombatFrame BuildConservativeFrame(bool targetIsDummy = false, WorldHints directHints = default) =>
        BuildFrame(
            ConservativeGauge(),
            mp: 0,
            moving: false,
            statuses: [],
            targetIsDummy: targetIsDummy,
            actionOverride: ConservativeActionProfile,
            directHints: directHints);

    public static CombatFrame BuildPlanFrame(bool targetIsDummy = false, WorldHints directHints = default) =>
        BuildFrame(
            MobilityGauge(),
            mp: 8_000,
            moving: false,
            statuses: [],
            targetIsDummy: targetIsDummy,
            actionOverride: null,
            directHints: directHints);

    public static BlackMageGauge MobilityGauge() => new(
        PolyglotStacks: 0,
        UmbralIceStacks: 0,
        AstralFireStacks: 3,
        UmbralHearts: 2,
        AstralSoulStacks: 2,
        EnochianRemainingMs: 15_000,
        IsParadoxActive: false,
        InUmbralIce: false,
        InAstralFire: true,
        IsEnochianActive: true);

    public static BlackMageGauge ConservativeGauge() => new(
        PolyglotStacks: 0,
        UmbralIceStacks: 0,
        AstralFireStacks: 3,
        UmbralHearts: 0,
        AstralSoulStacks: 0,
        EnochianRemainingMs: 15_000,
        IsParadoxActive: false,
        InUmbralIce: false,
        InAstralFire: true,
        IsEnochianActive: true);

    /// <summary>直接注入提示（非生产感知）：只用于证明职业侧消费，不算端到端覆盖。</summary>
    public static WorldHints DirectMobilityHints() => new()
    {
        IsAvailable = true,
        IsPositionSafe = true,
        CasterMobility = new CasterMobilityHints
        {
            Flags = CasterMobilityFlags.IsAvailable,
            Regime = CasterMovementRegime.PlannedInstant,
            RequiredMoveDurationMs = 4_000,
            RequiredMoveDistanceYalms = 24.0f,
        },
    };

    public static ActionStateSnapshot MarkInstantsZeroCast(ActionStateSnapshot state) =>
        state with
        {
            CastTimeMs = state.ActionKey == BlackMageActions.Xenoglossy.Key
                || state.ActionKey == BlackMageActions.Foul.Key
                || state.ActionKey == BlackMageActions.Paradox.Key
                || state.ActionKey == BlackMageActions.Despair.Key
                || state.ActionKey == BlackMageActions.HighThunder.Key
                || state.ActionKey == BlackMageActions.HighThunderII.Key
                || state.ActionKey == BlackMageActions.UmbralSoul.Key
                || state.ActionKey == BlackMageActions.Scathe.Key
                    ? 0
                    : 2_000,
        };

    private static ActionStateSnapshot BlockHigherOgcds(ActionStateSnapshot state)
    {
        var blocked = state.ActionKey == BlackMageActions.Amplifier.Key
            || state.ActionKey == BlackMageActions.LeyLines.Key
            || state.ActionKey == BlackMageActions.Manafont.Key
            || state.ActionKey == BlackMageActions.Transpose.Key;
        if (blocked)
            return state with { IsUsable = false, IsOffCooldown = false, CooldownDurationMs = 120_000, CooldownRemainingMs = 60_000 };
        return MarkInstantsZeroCast(state);
    }

    private static ActionStateSnapshot ConservativeActionProfile(ActionStateSnapshot state) => state.ActionKey switch
    {
        var key when key == BlackMageActions.Manafont.Key
            || key == BlackMageActions.LeyLines.Key
            || key == BlackMageActions.Amplifier.Key =>
            state with { IsUsable = false, IsOffCooldown = false, CooldownDurationMs = 120_000, CooldownRemainingMs = 60_000 },
        var key when key == BlackMageActions.Triplecast.Key =>
            state with { CurrentCharges = 2, MaximumCharges = 2, NextChargeRemainingMs = 0 },
        _ => MarkInstantsZeroCast(state),
    };

    private static CombatFrame BuildFrame(
        BlackMageGauge gauge,
        uint mp,
        bool moving,
        StatusSnapshot[] statuses,
        bool targetIsDummy,
        Func<ActionStateSnapshot, ActionStateSnapshot>? actionOverride,
        WorldHints directHints)
    {
        var harness = new HeadlessCombatHarness { NowMs = 5_000 };
        harness.Player = new PlayerSnapshot(
            1, JobId.BlackMage, 100, Vector3.Zero, 0f, 100_000, 100_000, mp, 10_000,
            IsMoving: moving, IsCasting: false, CastActionId: null, CastRemainingMs: null,
            IsDead: false, InCombat: true, CurrentTargetObjectId: BossId)
        {
            HitboxRadiusYalms = 0.5f,
        };
        harness.CurrentTarget = new CurrentTargetSnapshot(BossId);
        harness.Gauge = new(JobGaugeKind.BlackMage, 1, null) { BlackMage = gauge };
        harness.Encounter = new EncounterSnapshot(true, 5_000, null, 1, 1, DutyState.InProgress, 1, false, true, false, 100);
        harness.Entities.Clear();
        harness.Entities.Add(new EntitySnapshot(
            BossId, 1, CombatEntityCategory.Hostile, new Vector3(0, 0, 10), 0.5f, 0f,
            false, false, null, null, true, true, false, true, 10_000_000, 10_000_000, 0, 0, null, IsDummy: targetIsDummy));
        harness.Statuses.Clear();
        harness.Statuses.AddRange(statuses);
        harness.ConfigureActions(BlackMageActions.Catalog.Entries.Select(static e =>
            new ActionSamplerEntry(e.Key, e.CanonicalId, (byte)e.Kind, (byte)e.TargetCompatibility, e.RequiresReplacementResolution)).ToArray());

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
            WorldHints = directHints,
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

    /// <summary>
    /// 生产感知提示链：真实 <see cref="HybridAvoidanceSolver"/> 结果由 <see cref="MechanicsWorldHintsChannel"/>
    /// 转为提示，再经生产 <see cref="CompositeWorldHintsProvider"/> 合并进帧；测试不手写 <c>WorldHints</c>。
    /// </summary>
    public static ProductionHintApplication ApplyProductionHints(CombatFrame frame, in SolverHintScenario scenario)
    {
        var channel = new MechanicsWorldHintsChannel();
        var result = scenario.Result;
        var context = scenario.Context;
        channel.PublishFromSolver(in result, in context);
        var provider = new CompositeWorldHintsProvider(channel, externalFallback: null);
        var active = provider.IsActiveFor(in frame);
        var output = active ? provider.Evaluate(in frame, new WorldHintsReadOptions()) : default;
        return new ProductionHintApplication(
            frame with { WorldHints = output.WorldHints },
            output,
            channel.IsMechanicsSolverActive,
            active,
            result,
            context);
    }

    /// <summary>无危害驻留求解：真实求解器给出 TurretHold 的 CasterMobility，但无移动计划、无随机先验。</summary>
    public static SolverHintScenario SolveStationary()
    {
        var arena = WalkableDomain.FromArena(ArenaBounds.CreateCircle(Vector2.Zero, 20f));
        var solver = new HybridAvoidanceSolver();
        var workspace = new SolverWorkspace();
        var player = new SolverPlayerState { Position = Vector2.Zero, MoveSpeedYalmsPerSec = PlayerMoveSpeedYps, EffectiveGcdSec = 2.5f };
        var config = SolverConfig.CasterTurret;
        ReadOnlySpan<HazardPrimitive> hazards = [];
        var result = solver.Solve(workspace, in arena, hazards, GoalSpec.None(), in player, nowSec: 0f, in config);
        var context = MechanicsSolverHintsContext.Create(sampledAtMs: 5_000L, isMovingToSafety: false) with
        {
            IsTurretMode = true,
            SolvedNowSec = 0f,
            HasActiveModule = true,
            TargetabilityFlags = TargetabilityFlags.HasValidTarget,
            MovementPlanHorizonMs = 15_000,
        };
        return new SolverHintScenario(result, context);
    }

    /// <summary>
    /// 真实圆形危险迫使玩家从场地中心撤到 ~16y 外（超过单 GCD 6y/s × 2.5s 的瞬发覆盖），
    /// 求解器给出 PlannedInstant 的多 GCD 移动提示；可选地把整段移动与不可选中窗口重叠（AllDowntime）。
    /// </summary>
    public static SolverHintScenario SolveForcedMove(bool overlapUntargetable)
    {
        var arena = WalkableDomain.FromArena(ArenaBounds.CreateCircle(Vector2.Zero, 20f));
        var solver = new HybridAvoidanceSolver();
        var workspace = new SolverWorkspace();
        var player = new SolverPlayerState { Position = Vector2.Zero, MoveSpeedYalmsPerSec = PlayerMoveSpeedYps, EffectiveGcdSec = 2.5f };
        var config = SolverConfig.CasterTurret;
        ReadOnlySpan<HazardPrimitive> hazards =
        [
            HazardPrimitive.CreateCircle(origin: Vector2.Zero, radiusYalms: 16f, startSec: 5f, endSec: 10f, id: 1u),
        ];
        var result = solver.Solve(workspace, in arena, hazards, GoalSpec.None(), in player, nowSec: 0f, in config);
        var context = MechanicsSolverHintsContext.Create(sampledAtMs: 5_000L, isMovingToSafety: false) with
        {
            IsTurretMode = true,
            SolvedNowSec = 0f,
            HasActiveModule = true,
            TargetabilityFlags = TargetabilityFlags.HasValidTarget,
            MovementPlanHorizonMs = 15_000,
            NextUntargetableInMs = overlapUntargetable ? 0 : -1,
            NextUntargetableDurationMs = overlapUntargetable ? 30_000 : 0,
        };
        return new SolverHintScenario(result, context);
    }
}

/// <summary>求解器结果与提示适配上下文（真实求解器的值）。</summary>
internal readonly record struct SolverHintScenario(SolverResult Result, MechanicsSolverHintsContext Context);

/// <summary>经生产提示通道/提供方处理后的帧与产物，供观察器区分“直接注入”和“生产感知”。</summary>
internal sealed record ProductionHintApplication(
    CombatFrame Frame,
    WorldHintsFrameOutput Output,
    bool ChannelActive,
    bool ProviderActive,
    SolverResult SolverResult,
    MechanicsSolverHintsContext Context);

/// <summary>从 BLM 追踪器快照读到的保守/储备门控观察值（用于替代尚不存在的 B04 覆盖计数器）。</summary>
internal readonly record struct BlmTurretLeaseObservation(
    int CachedInstantFloor,
    int CachedPolyFloor,
    bool ReserveBlocksGreedySwift,
    bool ReserveBlocksGreedyTriple,
    bool PlanAllDowntime,
    string TurretMode)
{
    public bool ConservativeBlocked => ReserveBlocksGreedySwift && ReserveBlocksGreedyTriple;
}

/// <summary>按现有公开面加载 BLM 包并读取追踪器快照（不依赖宿主 InternalsVisibleTo）。</summary>
internal sealed class BlmReflectiveHandle
{
    private readonly Type _policyType;
    private readonly Type _trackerType;
    private readonly Type _tuningType;
    private readonly PropertyInfo _trackerProp;
    private readonly MethodInfo _observeMethod;
    private readonly MethodInfo _ogcdMethod;
    private readonly MethodInfo _captureSnapshotMethod;
    private readonly MethodInfo _resetTuningMethod;

    private BlmReflectiveHandle(Assembly assembly)
    {
        _policyType = assembly.GetType("AEAssist.ACR.BlackMageAI.BlackMagePolicy", throwOnError: true)!;
        _trackerType = assembly.GetType("AEAssist.ACR.BlackMageAI.BlackMageTracker", throwOnError: true)!;
        _tuningType = assembly.GetType("AEAssist.ACR.BlackMageAI.BlackMageTuning", throwOnError: true)!;
        _trackerProp = _policyType.GetProperty("Tracker", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public)!;
        _observeMethod = _policyType.GetMethod("Observe", [typeof(ICombatFrame)])!;
        _ogcdMethod = _policyType.GetMethod("Ogcd", [typeof(ICombatFrame), typeof(ICallbackContext)])!;
        _captureSnapshotMethod = _trackerType.GetMethod("CaptureSnapshot", [typeof(ICombatFrame)])!;
        _resetTuningMethod = _tuningType.GetMethod("ResetToDefault", BindingFlags.Public | BindingFlags.Static)!;
    }

    public static BlmReflectiveHandle Load()
    {
        var path = Path.Combine(RepositoryRoots.OutputRoot(), "Output", RepositoryRoots.Configuration, "ACR", BlmCoverageHarness.PackageFolder, BlmCoverageHarness.PackageAssembly);
        Assert.True(File.Exists(path), $"Built package assembly not found: {path}");
        var assembly = AssemblyLoadContext.Default.LoadFromAssemblyPath(path);
        return new BlmReflectiveHandle(assembly);
    }

    public object CreatePolicy() => Activator.CreateInstance(_policyType, [(ICombatTimeline?)null])!;

    public void InvokeObserve(object policy, ICombatFrame frame) => _observeMethod.Invoke(policy, [frame]);

    public ResolverResult InvokeOgcd(object policy, ICombatFrame frame) =>
        (ResolverResult)_ogcdMethod.Invoke(policy, [frame, null])!;

    public void ResetTuning() => _resetTuningMethod.Invoke(null, null);

    public BlmTurretLeaseObservation ReadLease(object policy, ICombatFrame frame)
    {
        var tracker = _trackerProp.GetValue(policy)!;
        var snapshot = _captureSnapshotMethod.Invoke(tracker, [frame])!;
        var lease = snapshot.GetType().GetProperty("TurretLease")!.GetValue(snapshot)!;
        var leaseType = lease.GetType();
        return new BlmTurretLeaseObservation(
            CachedInstantFloor: (int)leaseType.GetProperty("CachedInstantFloor")!.GetValue(lease)!,
            CachedPolyFloor: (int)leaseType.GetProperty("CachedPolyFloor")!.GetValue(lease)!,
            ReserveBlocksGreedySwift: (bool)leaseType.GetProperty("ReserveBlocksGreedySwift")!.GetValue(lease)!,
            ReserveBlocksGreedyTriple: (bool)leaseType.GetProperty("ReserveBlocksGreedyTriple")!.GetValue(lease)!,
            PlanAllDowntime: (bool)leaseType.GetProperty("PlanAllDowntime")!.GetValue(lease)!,
            TurretMode: leaseType.GetProperty("TurretMode")!.GetValue(lease)!.ToString()!);
    }
}
