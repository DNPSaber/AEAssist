using System.Numerics;
using System.Text.Json;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Config;
using AEAssist4.Framework.MemApi;
using AEAssist4.Mechanics;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Mechanics.HostWiring;

/// <summary>
/// 7 类未消费机制信号透传测试：验证定向格挡、坦克换仇、打断、驱散、抬血检定、通用减伤与抬血掩码
/// 经 <see cref="EncounterMechanicSink"/>、<see cref="MechanicsCoordinator"/> 与 <see cref="MechanicsWorldHintsChannel"/>
/// 稳定透传至 <see cref="WorldHints"/>，并核对定向格挡期间与面向/攻击提示的配合。
/// </summary>
public sealed class MechanicSignalsPropagationTests
{
    private const ulong PlayerId = 3001UL;
    private const ulong BossId = 4001UL;

    private sealed class ZeroClock : IComputeClock
    {
        public long ElapsedMicroseconds => 0L;
    }

    private sealed class EmptyGeometryData : IMemApiData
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
    public void AllSevenMechanicSignalsPropagateThroughCoordinatorChannelAndWorldHints()
    {
        const uint territoryId = 9942u;
        var tempDir = Path.Combine(Path.GetTempPath(), "ae4-signals-wire-" + Guid.NewGuid().ToString("N"));
        var scriptDir = Path.Combine(tempDir, "scripts", "signals_wire");
        Directory.CreateDirectory(scriptDir);
        try
        {
            WriteSignalsScript(tempDir, scriptDir, territoryId);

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
                new AutoHazardSensor(new EmptyGeometryData()),
                dispatcher,
                channel,
                new MechanicsUnplannedHitTracker());

            // 1. 玩家站在面向南(+Z, facing=0) Boss 的正前方 (0, +4)：定向格挡生效且须抑制朝目标攻击，近战默认目标应偏向背面。
            var frontFrame = MakeFrame(10_000L, territoryId, playerPos: new Vector3(0f, 0f, 4f), bossFacingRad: 0f);
            coord.OnCombatFrame(in frontFrame, isCombatPaused: false, isCombatStopped: false);

            Assert.True(channel.IsMechanicsSolverActive);
            var hints = channel.LatestOutput.WorldHints;
            Assert.True(hints.IsAvailable);
            Assert.Equal(4_000L, hints.NextDirectionalParryInMs);
            Assert.Equal(3_500L, hints.NextTankSwapInMs);
            Assert.Equal(2_000L, hints.NextInterruptInMs);
            Assert.Equal(2_500L, hints.NextDispelInMs);
            Assert.Equal(5_000L, hints.NextHealCheckInMs);
            Assert.Equal(3_000L, hints.NextMitigationInMs);
            Assert.Equal(0b0011_0000UL, hints.HealCheckPlayersMask);
            Assert.True(hints.DirectionalParryActive);
            Assert.True(hints.HasPendingHealCheck);
            Assert.True(hints.ShouldCleansePlayers);
            // 定向格挡不得污染凝视/背对专用的 ForbiddenDirectionsActive。
            Assert.False(hints.ForbiddenDirectionsActive);
            Assert.True(channel.LatestOutput.SuppressTargetFacingActions);
            // 通用减伤信号应兜底注入 RaidwideAtMs 供宿主自动减伤消费。
            Assert.Equal(13_000L, channel.LatestOutput.RaidwideAtMs);

            // 通道属性同步暴露所有 7 类信号。
            Assert.Equal(4_000L, channel.NextDirectionalParryInMs);
            Assert.Equal(3_500L, channel.NextTankSwapInMs);
            Assert.Equal(2_000L, channel.NextInterruptInMs);
            Assert.Equal(2_500L, channel.NextDispelInMs);
            Assert.Equal(5_000L, channel.NextHealCheckInMs);
            Assert.Equal(3_000L, channel.NextMitigationInMs);
            Assert.Equal(0b0011_0000UL, channel.HealCheckPlayersMask);

            // 近战在定向格挡期间应被引导至背面扇区以绕开正面格挡。
            Assert.Equal(GoalKind.PositionalSector, coord.LastEffectiveGoal.Kind);
            Assert.Equal(PositionalSide.Rear, coord.LastEffectiveGoal.DesiredPositional);

            // 2. 玩家绕至 Boss 背后 (0, -4)：定向格挡提示仍保留，但不再抑制对目标攻击，且不污染凝视禁向标志。
            var rearFrame = MakeFrame(10_100L, territoryId, playerPos: new Vector3(0f, 0f, -4f), bossFacingRad: 0f);
            coord.OnCombatFrame(in rearFrame, isCombatPaused: false, isCombatStopped: false);
            Assert.True(channel.LatestOutput.WorldHints.DirectionalParryActive);
            Assert.False(channel.LatestOutput.WorldHints.ForbiddenDirectionsActive);
            Assert.False(channel.LatestOutput.SuppressTargetFacingActions);

            // 3. 停用通道后所有信号安全归零/清空。
            channel.Deactivate();
            Assert.Null(channel.NextDirectionalParryInMs);
            Assert.Null(channel.NextTankSwapInMs);
            Assert.Null(channel.NextInterruptInMs);
            Assert.Null(channel.NextDispelInMs);
            Assert.Null(channel.NextHealCheckInMs);
            Assert.Null(channel.NextMitigationInMs);
            Assert.Equal(0UL, channel.HealCheckPlayersMask);
        }
        finally
        {
            if (Directory.Exists(tempDir))
                Directory.Delete(tempDir, recursive: true);
        }
    }

    [Fact]
    public void DirectionalParryAndGazeForbiddenDirectionsRemainIndependent()
    {
        var result = new SolverResult { NeedsMove = false, PlanNeedsMove = false };

        // 仅定向格挡（无凝视）：DirectionalParryActive 为真，ForbiddenDirectionsActive 必须保持为假；
        // 正面弧段抑制朝目标动作，背面不抑制。
        var parryFrontCtx = MechanicsSolverHintsContext.Create(sampledAtMs: 20_000L, isMovingToSafety: false) with
        {
            NextDirectionalParryInSec = 3.0f,
            IsPlayerInDirectionalParryArc = true,
            ForbiddenDirectionsActive = false
        };
        var parryFrontOut = MechanicsSolverHintsAdapter.Convert(in result, in parryFrontCtx, ReadOnlySpan<TrajectorySegment>.Empty);
        Assert.True(parryFrontOut.WorldHints.DirectionalParryActive);
        Assert.False(parryFrontOut.WorldHints.ForbiddenDirectionsActive);
        Assert.True(parryFrontOut.SuppressTargetFacingActions);

        var parryRearCtx = parryFrontCtx with { IsPlayerInDirectionalParryArc = false };
        var parryRearOut = MechanicsSolverHintsAdapter.Convert(in result, in parryRearCtx, ReadOnlySpan<TrajectorySegment>.Empty);
        Assert.True(parryRearOut.WorldHints.DirectionalParryActive);
        Assert.False(parryRearOut.WorldHints.ForbiddenDirectionsActive);
        Assert.False(parryRearOut.SuppressTargetFacingActions);

        // 凝视与定向格挡同时生效时：二者各自独立为真。
        var gazeAndParryCtx = parryRearCtx with { ForbiddenDirectionsActive = true };
        var gazeAndParryOut = MechanicsSolverHintsAdapter.Convert(in result, in gazeAndParryCtx, ReadOnlySpan<TrajectorySegment>.Empty);
        Assert.True(gazeAndParryOut.WorldHints.DirectionalParryActive);
        Assert.True(gazeAndParryOut.WorldHints.ForbiddenDirectionsActive);
    }

    private static CombatFrame MakeFrame(long nowMs, uint territoryId, Vector3 playerPos, float bossFacingRad)
    {
        var boss = new EntitySnapshot(
            BossId, 1001u, CombatEntityCategory.Hostile, Vector3.Zero, 3.0f, bossFacingRad,
            false, false, null, null, true, true, false, true, 1_000_000u, 1_000_000u, 0u, 0u, null)
        {
            IsBoss = true
        };
        return new CombatFrame
        {
            Header = new CombatFrameHeader(nowMs, territoryId, 1UL),
            Encounter = new EncounterSnapshot { TerritoryId = territoryId, DutyState = DutyState.InProgress, InCombat = true, IsPvp = false },
            Player = new PlayerSnapshot(PlayerId, JobId.Samurai, 100, playerPos, 0f, 100_000u, 100_000u, 10_000u, 10_000u, InCombat: true, IsDead: false) { Role = JobRole.MeleeDps },
            CurrentTarget = new CurrentTargetSnapshot(BossId),
            Entities = new[] { boss }
        };
    }

    private static void WriteSignalsScript(string tempDir, string scriptDir, uint territoryId)
    {
        var manifest = new DutyManifest
        {
            Entries =
            [
                new DutyManifestEntry
                {
                    DutyKey = "signals_wire",
                    TerritoryId = territoryId,
                    HasCustomScript = true,
                    ScriptDirectory = "scripts/signals_wire"
                }
            ]
        };
        var manifestDir = Path.Combine(tempDir, "global", "duties");
        Directory.CreateDirectory(manifestDir);
        File.WriteAllText(Path.Combine(manifestDir, "manifest.json"), JsonSerializer.Serialize(manifest));
        File.WriteAllText(Path.Combine(scriptDir, "SignalsWireScript.cs"), $$"""
            using AEAssist4.Mechanics;

            namespace TestSignalsWireScripts;

            public sealed class SignalsWireScript : EncounterModule, IEncounterScript
            {
                public string DutyKey => "signals_wire";
                public uint TerritoryId => {{territoryId}}u;

                public SignalsWireScript() : base(ArenaBoundsSpec.Rect(Vector2.Zero, 20f, 20f)) => RegisterComponents();
                protected override void OnInitializeComponents() => RegisterComponents();
                private void RegisterComponents() => ActivatePersistentComponent(new HintEmitter(this));

                protected override EncounterStateMachine BuildStateMachine()
                {
                    var b = new EncounterStateMachineBuilder();
                    b.Phase("P1", p => p.Timeout(1u, 999f, "idle"));
                    return b.Build();
                }

                public void ApplyStrategy(DutyStrategySelection? selection) => ApplyStrategySelection(selection);

                private sealed class HintEmitter(EncounterModule module) : EncounterComponent(module)
                {
                    public override void Reset() { }
                    public override void Emit(in EncounterWorldView world, IMechanicSink sink)
                    {
                        var now = world.NowSec;
                        sink.SubmitCombatHint(new CombatHintSpec { Kind = CombatHintKind.DirectionalParry, TriggerAtSec = now + 4.0f, HintCode = "parry" });
                        sink.SubmitCombatHint(new CombatHintSpec { Kind = CombatHintKind.TankSwap, TriggerAtSec = now + 3.5f, HintCode = "swap" });
                        sink.SubmitCombatHint(new CombatHintSpec { Kind = CombatHintKind.Interrupt, TriggerAtSec = now + 2.0f, HintCode = "int" });
                        sink.SubmitCombatHint(new CombatHintSpec { Kind = CombatHintKind.Dispel, TriggerAtSec = now + 2.5f, HintCode = "dispel" });
                        sink.SubmitCombatHint(new CombatHintSpec { Kind = CombatHintKind.HealCheck, TriggerAtSec = now + 5.0f, TargetPartyMask = new PartyBitMask(0b0011_0000u), HintCode = "heal" });
                        sink.SubmitCombatHint(new CombatHintSpec { Kind = CombatHintKind.Mitigation, TriggerAtSec = now + 3.0f, HintCode = "mit" });
                        sink.SubmitCombatHint(new CombatHintSpec { Kind = CombatHintKind.Cleanse, TriggerAtSec = now + 1.0f, TargetPartyMask = new PartyBitMask(0b0000_0001u), HintCode = "cleanse" });
                    }
                }
            }
            """);
    }
}
