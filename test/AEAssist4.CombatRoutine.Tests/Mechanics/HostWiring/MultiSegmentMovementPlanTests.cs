using System.Numerics;
using System.Runtime.CompilerServices;
using System.Text.Json;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Config;
using AEAssist4.Framework.MemApi;
using AEAssist4.Mechanics;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Mechanics.HostWiring;

/// <summary>
/// 多段 <see cref="MovementPlanIntent"/> 与 <see cref="MovementSegmentDirections"/> 行为测试：
/// 验证 Stage 0 / +1 / +2 / +3 完整映射、同阶段拐点折叠、长等待分段、方向角约定、ABI 尺寸与热路径零分配。
/// </summary>
[Collection(RuntimePerfCollection.Name)]
public sealed class MultiSegmentMovementPlanTests
{
    private const ulong PlayerId = 2101UL;
    private const ulong BossId = 2201UL;

    private sealed class ZeroClock : IComputeClock
    {
        public long ElapsedMicroseconds => 0L;
    }

    private sealed class EmptyData : IMemApiData
    {
        public string? GetActionName(uint id) => null;
        public bool TryGetActionText(uint id, out string name, out string description, out string macro)
        {
            name = string.Empty;
            description = string.Empty;
            macro = string.Empty;
            return false;
        }
        public string? GetItemName(uint id) => null;
        public IReadOnlyList<PotionItemInfo> GetPotionItems() => [];
        public bool TryGetActionGeometry(uint id, out ActionGeometryInfo info)
        {
            info = default;
            return false;
        }
    }
    [Fact]
    public void BuildMovementPlanMapsUpToFourTrajectoryWavesWithTimesDistancesAndDirections()
    {
        var result = new SolverResult
        {
            NeedsMove = true,
            PlanNeedsMove = true,
            MovePermittedNow = true,
            Regime = CasterMovementRegime.PlannedInstant,
            RequiredMoveDistanceYalms = 6.0f,
            TimeUntilMandatoryMoveSec = 1.5f,
            Tier = SolveTier.L2AnalyticRefined
        };
        var ctx = MechanicsSolverHintsContext.Create(sampledAtMs: 10_000L, isMovingToSafety: true) with
        {
            SolvedNowSec = 10.0f,
            IsTurretMode = true,
            EffectiveMoveSpeedYalmsPerSec = 6.0f,
            NextUntargetableInMs = 8_500,
            NextUntargetableDurationMs = 3_000,
            MovementPlanHorizonMs = 15_000,
            TargetabilityFlags = TargetabilityFlags.HasValidTarget
        };

        // Stage 0 含两段连续折线（应折叠为第 0 波，不挤占后续波次槽位）；
        // Stage 1 (+Z 方向，需冲刺)、Stage 2 (-X 方向，与上天窗口重叠)、Stage 3 (-Z 方向)、Stage 4 (超上限截断)。
        ReadOnlySpan<TrajectorySegment> trajectory =
        [
            new TrajectorySegment
            {
                StartXZ = new Vector2(0f, 0f),
                EndXZ = new Vector2(3f, 0f),
                ArriveAtSec = 10.5f,
                DepartAtSec = 10.5f,
                MoveMode = TrajectoryMoveMode.Run,
                StageIndex = 0,
                DeadlineSec = 12.5f,
                SlackSec = 1.5f
            },
            new TrajectorySegment
            {
                StartXZ = new Vector2(3f, 0f),
                EndXZ = new Vector2(6f, 0f),
                ArriveAtSec = 11.0f,
                DepartAtSec = 11.0f,
                MoveMode = TrajectoryMoveMode.Run,
                StageIndex = 0,
                DeadlineSec = 12.5f,
                SlackSec = 1.5f,
                Flags = TrajectorySegmentFlags.IsTerminalOfStage
            },
            new TrajectorySegment
            {
                StartXZ = new Vector2(6f, 0f),
                EndXZ = new Vector2(6f, 9f),
                ArriveAtSec = 15.5f,
                DepartAtSec = 15.5f,
                MoveMode = TrajectoryMoveMode.Run,
                StageIndex = 1,
                RequiresSprint = true,
                DeadlineSec = 16.0f,
                SlackSec = 0.5f,
                Flags = TrajectorySegmentFlags.IsFutureLookahead | TrajectorySegmentFlags.IsTerminalOfStage
            },
            new TrajectorySegment
            {
                StartXZ = new Vector2(6f, 9f),
                EndXZ = new Vector2(0f, 9f),
                ArriveAtSec = 20.0f,
                DepartAtSec = 20.0f,
                MoveMode = TrajectoryMoveMode.Run,
                StageIndex = 2,
                DeadlineSec = 21.0f,
                SlackSec = 1.0f,
                Flags = TrajectorySegmentFlags.IsFutureLookahead | TrajectorySegmentFlags.IsTerminalOfStage
            },
            new TrajectorySegment
            {
                StartXZ = new Vector2(0f, 9f),
                EndXZ = new Vector2(0f, 5f),
                ArriveAtSec = 23.0f,
                DepartAtSec = 23.0f,
                MoveMode = TrajectoryMoveMode.Run,
                StageIndex = 3,
                DeadlineSec = 24.0f,
                SlackSec = 1.0f,
                Flags = TrajectorySegmentFlags.IsFutureLookahead | TrajectorySegmentFlags.IsTerminalOfStage
            },
            new TrajectorySegment
            {
                StartXZ = new Vector2(0f, 5f),
                EndXZ = new Vector2(4f, 5f),
                ArriveAtSec = 24.5f,
                DepartAtSec = 24.5f,
                MoveMode = TrajectoryMoveMode.Run,
                StageIndex = 4,
                DeadlineSec = 25.0f,
                SlackSec = 0.5f,
                Flags = TrajectorySegmentFlags.IsFutureLookahead | TrajectorySegmentFlags.IsTerminalOfStage
            }
        ];

        var output = MechanicsSolverHintsAdapter.Convert(in result, in ctx, trajectory);
        var plan = output.WorldHints.MovementPlan;
        var dirs = output.WorldHints.MovementDirections;

        Assert.True(plan.IsAvailable);
        Assert.Equal(4, plan.SegmentCount);

        // Wave 0: Stage 0 折叠总距离 6y (+X -> sin=+1, cos=0)
        var s0 = plan.GetSegment(0);
        Assert.Equal(0, s0.StartEarliestMs);
        Assert.Equal(2_500, s0.DeadlineMs);
        Assert.InRange(s0.DistanceYalms, 5.99f, 6.01f);
        Assert.Equal(0, (int)(s0.Flags & MovementSegmentFlags.IsFutureLookahead));
        Assert.True(dirs.TryGetDirectionXZ(0, out var dx0, out var dz0));
        Assert.InRange(dx0, 0.99f, 1.01f);
        Assert.InRange(dz0, -0.01f, 0.01f);

        // Wave 1: Stage +1 距离 9y (+Z -> sin=0, cos=+1), 标记前瞻与冲刺
        var s1 = plan.GetSegment(1);
        Assert.Equal(4_000, s1.StartEarliestMs);
        Assert.Equal(6_000, s1.DeadlineMs);
        Assert.InRange(s1.DistanceYalms, 8.99f, 9.01f);
        Assert.True((s1.Flags & MovementSegmentFlags.IsFutureLookahead) != 0);
        Assert.True((s1.Flags & MovementSegmentFlags.RequiresSprint) != 0);
        Assert.True((s1.Flags & MovementSegmentFlags.ContinuousRequired) != 0);
        Assert.True(dirs.TryGetDirectionXZ(1, out var dx1, out var dz1));
        Assert.InRange(dx1, -0.01f, 0.01f);
        Assert.InRange(dz1, 0.99f, 1.01f);

        // Wave 2: Stage +2 距离 6y (-X -> sin=-1, cos=0), 与 8500..11500ms 上天窗重叠
        var s2 = plan.GetSegment(2);
        Assert.Equal(9_000, s2.StartEarliestMs);
        Assert.Equal(11_000, s2.DeadlineMs);
        Assert.InRange(s2.DistanceYalms, 5.99f, 6.01f);
        Assert.True((s2.Flags & MovementSegmentFlags.OverlapsUntargetable) != 0);
        Assert.True(dirs.TryGetDirectionXZ(2, out var dx2, out var dz2));
        Assert.InRange(dx2, -1.01f, -0.99f);
        Assert.InRange(dz2, -0.01f, 0.01f);

        // Wave 3: Stage +3 距离 4y (-Z -> sin=0, cos=-1)
        var s3 = plan.GetSegment(3);
        Assert.InRange(s3.DistanceYalms, 3.99f, 4.01f);
        Assert.True(dirs.TryGetDirectionXZ(3, out var dx3, out var dz3));
        Assert.InRange(dx3, -0.01f, 0.01f);
        Assert.InRange(dz3, -1.01f, -0.99f);
    }

    [Fact]
    public void WaitSegmentInsideSameStageSplitsWavesAndHotPathAllocatesZeroBytes()
    {
        Assert.Equal(24, Unsafe.SizeOf<MovementSegment>());
        Assert.Equal(112, Unsafe.SizeOf<MovementPlanIntent>());

        var result = new SolverResult { NeedsMove = true, PlanNeedsMove = true, RequiredMoveDistanceYalms = 6f, Tier = SolveTier.L1CoarseSipp };
        var ctx = MechanicsSolverHintsContext.Create(sampledAtMs: 5_000L, isMovingToSafety: true) with { SolvedNowSec = 5.0f };
        ReadOnlySpan<TrajectorySegment> splitByWait =
        [
            new TrajectorySegment { StartXZ = Vector2.Zero, EndXZ = new Vector2(3f, 0f), ArriveAtSec = 5.5f, DepartAtSec = 5.5f, MoveMode = TrajectoryMoveMode.Run, StageIndex = 0, DeadlineSec = 6.5f },
            new TrajectorySegment { StartXZ = new Vector2(3f, 0f), EndXZ = new Vector2(3f, 0f), ArriveAtSec = 5.5f, DepartAtSec = 7.0f, MoveMode = TrajectoryMoveMode.Wait, StageIndex = 0 },
            new TrajectorySegment { StartXZ = new Vector2(3f, 0f), EndXZ = new Vector2(3f, 6f), ArriveAtSec = 8.0f, DepartAtSec = 8.0f, MoveMode = TrajectoryMoveMode.Run, StageIndex = 0, DeadlineSec = 9.0f }
        ];

        // 预热。
        var first = MechanicsSolverHintsAdapter.Convert(in result, in ctx, splitByWait);
        Assert.Equal(2, first.WorldHints.MovementPlan.SegmentCount);
        Assert.Equal(0, first.WorldHints.MovementPlan.GetSegment(0).StartEarliestMs);
        Assert.Equal(2_000, first.WorldHints.MovementPlan.GetSegment(1).StartEarliestMs);

        var before = GC.GetAllocatedBytesForCurrentThread();
        var totalSegs = 0;
        for (var i = 0; i < 500; i++)
        {
            var output = MechanicsSolverHintsAdapter.Convert(in result, in ctx, splitByWait);
            totalSegs += output.WorldHints.MovementPlan.SegmentCount;
        }
        var allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        Assert.Equal(1000, totalSegs);
        Assert.Equal(0L, allocated);
    }

    [Fact]
    public void CoordinatorEndToEndPublishesMultiStageLookaheadIntoWorldHintsMovementPlan()
    {
        const uint territoryId = 9945u;
        var tempDir = Path.Combine(Path.GetTempPath(), "ae4-multiwave-e2e-" + Guid.NewGuid().ToString("N"));
        var scriptDir = Path.Combine(tempDir, "scripts", "multiwave_e2e");
        Directory.CreateDirectory(scriptDir);
        try
        {
            var manifest = new DutyManifest
            {
                Entries =
                [
                    new DutyManifestEntry
                    {
                        DutyKey = "multiwave_e2e",
                        TerritoryId = territoryId,
                        HasCustomScript = true,
                        ScriptDirectory = "scripts/multiwave_e2e"
                    }
                ]
            };
            var manifestDir = Path.Combine(tempDir, "global", "duties");
            Directory.CreateDirectory(manifestDir);
            File.WriteAllText(Path.Combine(manifestDir, "manifest.json"), JsonSerializer.Serialize(manifest));
            File.WriteAllText(Path.Combine(scriptDir, "MultiWaveE2EScript.cs"), $$"""
                using AEAssist4.Mechanics;

                namespace TestMultiWaveScripts;

                public sealed class MultiWaveE2EScript : EncounterModule, IEncounterScript
                {
                    public string DutyKey => "multiwave_e2e";
                    public uint TerritoryId => {{territoryId}}u;

                    public MultiWaveE2EScript() : base(ArenaBoundsSpec.Rect(Vector2.Zero, 20f, 20f)) => RegisterComponents();
                    protected override void OnInitializeComponents() => RegisterComponents();
                    private void RegisterComponents() => ActivatePersistentComponent(new StaggeredHalfRoomEmitter(this));

                    protected override EncounterStateMachine BuildStateMachine()
                    {
                        var b = new EncounterStateMachineBuilder();
                        b.Phase("P1", p => p.Timeout(1u, 999f, "idle"));
                        return b.Build();
                    }

                    public void ApplyStrategy(DutyStrategySelection? selection) => ApplyStrategySelection(selection);

                    private sealed class StaggeredHalfRoomEmitter(EncounterModule module) : EncounterComponent(module)
                    {
                        public override void Reset() { }
                        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
                        {
                            var now = world.NowSec;
                            // 经典钢铁→月环双波组合（均在内核 4.8s 前瞻窗内）：
                            // 波次 0（0..1.8s）：中心半径 6y 钢铁圆，迫使 (+2, 0) 处玩家向外撤出至 r >= 6.25y。
                            var chariot = HazardSpec.Circle(Vector2.Zero, 6.0f, now, now + 1.8f, id: 1u);
                            // 波次 1（3.8..4.6s）：内径 5y 外径 25y 月环，必覆盖波次 0 落点，迫使 Stage +1 折返内圈。
                            var dynamo = HazardSpec.Donut(Vector2.Zero, 5.0f, 25.0f, now + 3.8f, now + 4.6f, id: 2u);
                            sink.SubmitHazard(in chariot);
                            sink.SubmitHazard(in dynamo);
                        }
                    }
                }
                """);

            var config = new Configuration();
            config.Mechanics.Enabled = true;
            config.Mechanics.ControlMovement = true;
            config.Mechanics.AsyncSolverEnabled = false;
            config.Mechanics.CustomDutiesDirectory = tempDir;

            var clock = new ZeroClock();
            using var host = new EncounterHost(config, computeClock: clock);
            Assert.True(host.PrewarmTerritoryForReplay(territoryId, TimeSpan.FromSeconds(30)));
            var channel = new MechanicsWorldHintsChannel();
            using var dispatcher = new MechanicsSolveDispatcher(config, clock);
            using var coord = new MechanicsCoordinator(
                config,
                host,
                new AutoHazardSensor(new EmptyData()),
                dispatcher,
                channel,
                new MechanicsUnplannedHitTracker());

            var boss = new EntitySnapshot(
                BossId, 1001u, CombatEntityCategory.Hostile, Vector3.Zero, 2.0f, 0f,
                false, false, null, null, true, true, false, true, 1_000_000u, 1_000_000u, 0u, 0u, null)
            {
                IsBoss = true
            };
            var frame = new CombatFrame
            {
                Header = new CombatFrameHeader(10_000L, territoryId, 1UL),
                Encounter = new EncounterSnapshot { TerritoryId = territoryId, DutyState = DutyState.InProgress, InCombat = true, IsPvp = false },
                Player = new PlayerSnapshot(PlayerId, JobId.BlackMage, 100, new Vector3(2.0f, 0f, 0f), 0f, 100_000u, 100_000u, 10_000u, 10_000u, InCombat: true, IsDead: false) { Role = JobRole.MagicDps },
                CurrentTarget = new CurrentTargetSnapshot(BossId),
                Entities = new[] { boss }
            };

            coord.OnCombatFrame(in frame, isCombatPaused: false, isCombatStopped: false);

            var plan = channel.LatestOutput.WorldHints.MovementPlan;
            var dirs = channel.LatestOutput.WorldHints.MovementDirections;
            Assert.True(plan.IsAvailable);
            Assert.True(plan.SegmentCount >= 2, $"Expected >= 2 waves (Stage 0 + Stage +1), got {plan.SegmentCount}");
            Assert.True(plan.GetSegment(1).StartEarliestMs > plan.GetSegment(0).StartEarliestMs);
            Assert.True((plan.GetSegment(1).Flags & MovementSegmentFlags.IsFutureLookahead) != 0);
            Assert.True(dirs.TryGetDirectionXZ(0, out var dx0, out var dz0));
            Assert.True(dirs.TryGetDirectionXZ(1, out var dx1, out var dz1));
            // 波次 0 向外撤出钢铁、波次 1 反向折返月环内圈（两段方向点积应为负）。
            Assert.True((dx0 * dx1) + (dz0 * dz1) < -0.5f,
                $"Expected opposing Chariot->Dynamo wave directions, got wave0=({dx0:F2},{dz0:F2}), wave1=({dx1:F2},{dz1:F2})");
        }
        finally
        {
            if (Directory.Exists(tempDir))
                Directory.Delete(tempDir, recursive: true);
        }
    }
}
