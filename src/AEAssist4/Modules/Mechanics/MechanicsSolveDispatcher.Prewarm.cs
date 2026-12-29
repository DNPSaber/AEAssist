using System.Diagnostics.CodeAnalysis;
using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Framework.Log;

namespace AEAssist4.Mechanics;

/// <summary>
/// <see cref="MechanicsSolveDispatcher"/> 的进本后台 JIT 预热分部：
/// 在进本瞬间于后台线程使用一次性隔离局部工作区执行合成纯数学 L0/L1/L2 求解与实时护栏求值，
/// 消除首次进战斗首帧（~299ms）的冷 JIT 编译抖动；全程零共享状态突变、零 Dalamud/MemApi 调用。
/// </summary>
public sealed partial class MechanicsSolveDispatcher
{
    private int _solverPrewarmStarted;
    private int _solverPrewarmCompleted;
    private Task? _solverPrewarmTask;

    /// <summary>一次性后台求解器 JIT 预热是否已完成（仅供诊断与单测观测）。</summary>
    internal bool IsSolverPrewarmed => Volatile.Read(ref _solverPrewarmCompleted) != 0;

    /// <summary>当前或最近一次求解器 JIT 预热任务（仅供确定性单测等待）。</summary>
    internal Task? SolverPrewarmTaskForTest => Volatile.Read(ref _solverPrewarmTask);

    /// <summary>
    /// 幂等地在后台线程预热战术求解管线（L0/L1/L2 与 <see cref="SyncRealtimeGuard"/>）的 JIT 代码路径。
    /// 使用完全隔离的局部 <see cref="TacticalPipelineKernel"/>、<see cref="TacticalInputSlot"/>、
    /// <see cref="CommittedTrajectoryPlan"/> 与 <see cref="SyncRealtimeGuard"/>，绝不触碰活跃求解状态或游戏内存。
    /// </summary>
    [SuppressMessage("AEAssist4", "AEAS0010",
        Justification = "One-shot background JIT warmup of pure-math tactical solver on duty entry using throwaway local workspace and zero shared state.")]
    public void PrewarmSolverAsync()
    {
        if (_disposed)
            return;

        if (Interlocked.CompareExchange(ref _solverPrewarmStarted, 1, 0) != 0)
            return;

        var clock = _computeClock;
        var task = Task.Run(() =>
        {
            try
            {
                RunSyntheticSolverWarmup(clock);
                Volatile.Write(ref _solverPrewarmCompleted, 1);
            }
            catch (Exception ex)
            {
                CoreLogger.Warning($"Mechanics solver JIT prewarm failed: {ex.Message}");
            }
        });
        Volatile.Write(ref _solverPrewarmTask, task);
    }

    private static void RunSyntheticSolverWarmup(IComputeClock clock)
    {
        var kernel = new TacticalPipelineKernel(clock);
        var guard = new SyncRealtimeGuard();
        var slot = new TacticalInputSlot();
        var plan = new CommittedTrajectoryPlan();
        var cancel = default(SolveCancellationToken);

        var arenaCenter = new Vector2(100f, 100f);
        var arena = ArenaBounds.CreateRect(arenaCenter, 19.5f, 19.5f, 0f);
        var domain = WalkableDomain.FromArena(arena);
        var latency = LatencyBudgetModel.Default;
        var config = SolverConfig.Default;
        var meleeValueField = new CombatValueField
        {
            IsActive = true,
            RangeProfile = CombatRangeProfile.Melee,
            HasCombatTarget = true,
            TargetPositionXZ = arenaCenter,
            TargetFacingRad = 0f,
            TargetHitboxRadiusYalms = 3.0f,
            MeleeReachYalms = CombatValueField.DefaultMeleeReachYalms,
            RangedMaxRangeYalms = CombatValueField.DefaultRangedMaxRangeYalms,
            MinPreferredRangeYalms = 1.0f,
            MoveDistanceWeight = 1.0f,
            OutOfRangeSlopeWeight = 2.0f,
            OutOfRangeCliffPenalty = CombatValueField.DefaultMeleeOutOfRangeCliff,
            DesiredPositional = PositionalSide.Rear,
            BasePositionalWeight = CombatValueField.DefaultMeleePositionalWeight
        };
        var meleeGoal = GoalSpec.CreateMeleeTargetRing(arenaCenter, 1.0f, 6.0f);

        // Pass 1：带圆/矩形活跃危险 + 未来前瞻危险 + 凝视禁区弧 + 近战价值场的完整 L0/L1/L2 与护栏路径。
        slot.Clear();
        slot.Epoch = 1UL;
        slot.Generation = 1L;
        slot.NowSec = 1.0f;
        slot.InputSampledAtMs = 1_000L;
        slot.SelfPositionXZ = new Vector2(100f, 106f);
        slot.SelfVelocityXZ = Vector2.Zero;
        slot.SelfFacingRad = 0f;
        slot.MoveSpeedYalmsPerSec = 6.0f;
        slot.ArenaSummary = new TacticalArenaSummary
        {
            Arena = arena,
            HasCorridorPatch = false,
            HasFloorGrid = false,
            LearnedDeathwall = ArenaBounds.CreateUnbounded()
        };
        slot.Goal = meleeGoal;
        slot.CombatValue = meleeValueField;
        slot.LatencyBudget = latency;
        slot.SolverConfig = config;
        slot.Hazards[0] = HazardPrimitive.CreateCircle(new Vector2(100f, 107f), 5.5f, 0.5f, 3.5f, id: 1u);
        slot.Hazards[1] = HazardPrimitive.CreateRect(new Vector2(96f, 100f), 0f, 18f, 3.5f, 18f, 0.8f, 4.0f, id: 2u);
        slot.HazardCount = 2;
        slot.FutureHazards[0] = HazardPrimitive.CreateCircle(new Vector2(107f, 100f), 5.0f, 2.8f, 5.5f, id: 3u);
        slot.FutureHazardCount = 1;
        slot.ForbiddenArcs[0] = new ForbiddenFacingArc
        {
            CenterAngleRad = 0f,
            HalfAngleRad = 0.7853982f,
            ActivateAtSec = 0.8f,
            ExpireAtSec = 2.5f
        };
        slot.ForbiddenArcCount = 1;

        kernel.Solve(slot, plan, ref cancel);

        var guardInput1 = new RealtimeGuardInput
        {
            CurrentEpoch = 1UL,
            SampledAtMs = 1_000L,
            NowSec = 1.0f,
            SelfPositionXZ = slot.SelfPositionXZ,
            SelfFacingRad = slot.SelfFacingRad,
            MoveSpeedYalmsPerSec = slot.MoveSpeedYalmsPerSec,
            LatencyBudget = latency,
            WalkableDomain = domain,
            Goal = meleeGoal,
            SolverConfig = config
        };
        _ = guard.Evaluate(
            in guardInput1,
            slot.Hazards.AsSpan(0, slot.HazardCount),
            slot.ForbiddenArcs.AsSpan(0, slot.ForbiddenArcCount),
            plan);

        // Pass 2：零危险近战回贴路径（对应 E1N 首帧 L2AnalyticRefined 热路径）。
        slot.Clear();
        slot.Epoch = 2UL;
        slot.Generation = 2L;
        slot.NowSec = 2.0f;
        slot.InputSampledAtMs = 2_000L;
        slot.SelfPositionXZ = new Vector2(100f, 112f);
        slot.SelfVelocityXZ = Vector2.Zero;
        slot.SelfFacingRad = 0f;
        slot.MoveSpeedYalmsPerSec = 6.0f;
        slot.ArenaSummary = new TacticalArenaSummary
        {
            Arena = arena,
            HasCorridorPatch = false,
            HasFloorGrid = false,
            LearnedDeathwall = ArenaBounds.CreateUnbounded()
        };
        slot.Goal = meleeGoal;
        slot.CombatValue = meleeValueField;
        slot.LatencyBudget = latency;
        slot.SolverConfig = config;
        slot.HazardCount = 0;

        kernel.Solve(slot, plan, ref cancel);

        var guardInput2 = new RealtimeGuardInput
        {
            CurrentEpoch = 2UL,
            SampledAtMs = 2_000L,
            NowSec = 2.0f,
            SelfPositionXZ = slot.SelfPositionXZ,
            SelfFacingRad = slot.SelfFacingRad,
            MoveSpeedYalmsPerSec = slot.MoveSpeedYalmsPerSec,
            LatencyBudget = latency,
            WalkableDomain = domain,
            Goal = meleeGoal,
            SolverConfig = config
        };
        _ = guard.Evaluate(
            in guardInput2,
            ReadOnlySpan<HazardPrimitive>.Empty,
            ReadOnlySpan<ForbiddenFacingArc>.Empty,
            plan);
    }
}
