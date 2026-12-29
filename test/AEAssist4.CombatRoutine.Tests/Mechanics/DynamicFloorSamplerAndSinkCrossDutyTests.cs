using System.Numerics;
using System.Text.Json;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Config;
using AEAssist4.Framework.MemApi;
using AEAssist4.Jobs;
using AEAssist4.Mechanics;
using AEAssist4.Simulator.Mocks;
using Xunit;
using MechanicsIComputeClock = AEAssist4.Mechanics.IComputeClock;

namespace AEAssist4.CombatRoutine.Tests.Mechanics;

/// <summary>
/// 跨副本动态地面采样、接收槽语义映射与验证器接线回归测试：
/// 1) <see cref="EncounterMechanicSink"/> 正确映射 <see cref="GoalHintKind.StayOutside"/> / <see cref="GoalHintKind.FollowNpc"/>；
/// 2) <see cref="EncounterMechanicSink"/> 对 CoupledBand / CloneProjection / DebuffWave 使用快照 StartSec 与 DeterministicStatic；
/// 3) <see cref="DynamicFloorSampler"/> 超大型有限场地（40y×100y）按玩家位置滚动锚定并保留重叠区；
/// 4) <see cref="DynamicFloorSampler"/> 击退/跳板滞空期间不以空中 Y 清空网格，真实落地新高度平面后才重置；
/// 5) <see cref="EncounterPerceptionPipeline"/> 将活跃危险传给 <see cref="ArenaPhysicsValidator"/> 9 参重载以豁免超 16 洞降级 Voidzone。
/// </summary>
public sealed class DynamicFloorSamplerAndSinkCrossDutyTests
{
    [Fact]
    public void EncounterMechanicSink_MapsStayOutsideAndFollowNpcWithoutPointAnchorInversion()
    {
        var sink = new EncounterMechanicSink();
        sink.BeginFrame(10.0f);

        sink.SubmitGoal(new GoalHintSpec
        {
            Kind = GoalHintKind.StayOutside,
            TargetXZ = new Vector2(100f, 100f),
            RadiusYalms = 15f,
            Weight = 5f,
            StartSec = 10f,
            EndSec = 15f,
            IsMandatory = true
        });
        Assert.True(sink.HasGoal);
        Assert.Equal(GoalKind.StayOutside, sink.Goal.Kind);
        Assert.Equal(new Vector2(100f, 100f), sink.Goal.TargetPosition);
        Assert.Equal(15f, sink.Goal.MinRangeYalms, 3);
        Assert.False(sink.Goal.IsSatisfiedAt(new Vector2(100f, 100f)));
        Assert.True(sink.Goal.IsSatisfiedAt(new Vector2(115.5f, 100f)));

        sink.BeginFrame(11.0f);
        sink.SubmitGoal(new GoalHintSpec
        {
            Kind = GoalHintKind.FollowNpc,
            TargetXZ = new Vector2(104f, 98f),
            DeadbandYalms = 2.5f,
            Weight = 0.5f,
            IsMandatory = false
        });
        Assert.Equal(GoalKind.NpcOracleGoal, sink.Goal.Kind);
        Assert.Equal(2.5f, sink.Goal.DeadbandYalms, 3);
    }

    [Fact]
    public void EncounterMechanicSink_CoupledBandCloneAndDebuffWave_UseSnapshotStartSecAndDeterministicStatic()
    {
        var sink = new EncounterMechanicSink();
        sink.BeginFrame(10.0f);

        sink.SubmitCoupledBand(new CoupledBandSpec
        {
            RuleId = 1u,
            Kind = CoupledBandKind.PairDistanceBand,
            PartnerEntityId = 42UL,
            AnchorXZ = new Vector2(100f, 100f),
            MinDistanceYalms = 12f,
            StartSec = 10.0f,
            EndSec = 15.0f,
            Weight = 8f
        });
        sink.SubmitCoupledBand(new CoupledBandSpec
        {
            RuleId = 2u,
            Kind = CoupledBandKind.AllyCrystalMinkowski,
            PartnerEntityId = 43UL,
            AnchorXZ = new Vector2(104f, 100f),
            ExclusionRadiusYalms = 4f,
            StartSec = 10.0f,
            EndSec = 15.0f,
            Weight = 4f
        });
        sink.SubmitCloneProjection(new CloneProjectionSpec
        {
            CloneEntityId = 500UL,
            SourceEntityId = 100UL,
            OriginXZ = new Vector2(96f, 100f),
            Shape = HazardShape.Circle,
            Param1 = 5f,
            ResolveAtSec = 14.0f
        });
        sink.SubmitDebuffWave(new DebuffWaveSpec
        {
            WaveId = 2u,
            StatusId = 999u,
            AffectedPartyMask = PartyBitMask.FromSlot(0),
            TargetXZ = new Vector2(106f, 100f),
            RadiusYalms = 5f,
            ResolveAtSec = 14.5f,
            RequiresSpread = true
        });
        // 即将结算（<= 0.35s）的瞬时危险保持 StartSec = nowSec。
        sink.SubmitCloneProjection(new CloneProjectionSpec
        {
            CloneEntityId = 501UL,
            SourceEntityId = 100UL,
            OriginXZ = new Vector2(100f, 104f),
            Shape = HazardShape.Circle,
            Param1 = 5f,
            ResolveAtSec = 10.2f
        });

        Assert.Equal(5, sink.Hazards.Length);
        for (var i = 0; i < 5; i++)
            Assert.Equal(HazardCertainty.DeterministicStatic, sink.Hazards[i].Certainty);

        // PairDistanceBand（持续锁链）立即自 nowSec 生效，避免紧急投影跳过；非持续 AllyCrystalMinkowski 保持快照窗。
        Assert.InRange(sink.Hazards[0].StartSec, 9.99f, 10.01f);
        Assert.InRange(sink.Hazards[1].StartSec, 14.64f, 14.66f);
        Assert.InRange(sink.Hazards[2].StartSec, 13.64f, 13.66f);
        Assert.InRange(sink.Hazards[3].StartSec, 14.14f, 14.16f);
        Assert.InRange(sink.Hazards[4].StartSec, 9.99f, 10.01f);
    }

    [Fact]
    public void DynamicFloorSampler_OversizedBoundedArena_RollsAnchorToCoverPlayerOnFarPlatform()
    {
        var collision = new MultiPlaneCollision { ActivePlaneY = 0f, HasFloor = true };
        var grid = new DynamicFloorGrid();
        var clock = new StepClock();
        var sampler = new DynamicFloorSampler(collision, grid, clock);

        // M4S TransitionBounds: Rect((100, 130), halfW=20, halfL=50) -> Z 跨度 100y [80..180]。
        var transitionArena = ArenaBounds.CreateRect(new Vector2(100f, 130f), 20f, 50f);

        // 1. 玩家在北侧 P1 平台 (100, 95) 时，网格应覆盖 P1 并将其扫描为 Walkable/Reachable。
        var p1Pos = new Vector3(100f, 0f, 95f);
        for (var i = 0; i < 20; i++)
        {
            clock.ElapsedMs = 1_000L + (i * 50L);
            var frame = BuildFrame(clock.ElapsedMs, p1Pos);
            sampler.UpdateFrame(in frame, in transitionArena, p1Pos, clock.ElapsedMs / 1000f, "m4s", "p1", false, false);
        }
        Assert.Equal(DynamicFloorCellState.Walkable, grid.GetCellState(new Vector2(100f, 95f)));
        Assert.Equal(FloorReachability.Reachable, grid.GetReachability(new Vector2(100f, 95f)));

        // 2. 玩家移动至南侧 P2 平台 (100, 170)（距中心 40y，超静态 30y 半径），网格必须滚动覆盖 P2 并扫描为 Walkable/Reachable。
        var p2Pos = new Vector3(100f, 0f, 170f);
        for (var i = 0; i < 20; i++)
        {
            clock.ElapsedMs += 50L;
            var frame = BuildFrame(clock.ElapsedMs, p2Pos);
            sampler.UpdateFrame(in frame, in transitionArena, p2Pos, clock.ElapsedMs / 1000f, "m4s", "p2", false, false);
        }
        Assert.Equal(DynamicFloorCellState.Walkable, grid.GetCellState(new Vector2(100f, 170f)));
        Assert.Equal(FloorReachability.Reachable, grid.GetReachability(new Vector2(100f, 170f)));
    }

    [Fact]
    public void DynamicFloorSampler_MidAirElevationSpike_DoesNotWipeGridUntilGroundedOnNewElevation()
    {
        var collision = new MultiPlaneCollision { ActivePlaneY = 0f, HasFloor = true };
        var grid = new DynamicFloorGrid();
        var clock = new StepClock();
        var sampler = new DynamicFloorSampler(collision, grid, clock);
        var arena = ArenaBounds.CreateRect(new Vector2(100f, 100f), 15f, 15f);

        // 1. 玩家立于 Y = 0 地面完成首轮扫描。
        var groundPos = new Vector3(100f, 0f, 100f);
        for (var i = 0; i < 20; i++)
        {
            clock.ElapsedMs = 1_000L + (i * 50L);
            var frame = BuildFrame(clock.ElapsedMs, groundPos);
            sampler.UpdateFrame(in frame, in arena, groundPos, clock.ElapsedMs / 1000f, "ex74", "p1", false, false);
        }
        Assert.True(grid.HasCompletedInitialScan);
        Assert.Equal(0f, grid.AnchorElevationY, 3);
        var walkableBeforeJump = grid.WalkableCellCount;
        Assert.True(walkableBeforeJump > 100);

        // 2. 跳板/击退抛飞至空中 Y = +5.0（脚下 2y 内无地面）：严禁清空网格或把地面标成 Blocked。
        var midAirPos = new Vector3(100f, 5.0f, 100f);
        clock.ElapsedMs += 50L;
        var airFrame = BuildFrame(clock.ElapsedMs, midAirPos);
        sampler.UpdateFrame(in airFrame, in arena, midAirPos, clock.ElapsedMs / 1000f, "ex74", "p1", false, false);
        Assert.True(grid.HasCompletedInitialScan);
        Assert.Equal(0f, grid.AnchorElevationY, 3);
        Assert.Equal(walkableBeforeJump, grid.WalkableCellCount);

        // 3. 真实落地到下方新平台 Y = -10.0（脚下有实心地面 Y = -10.0）：触发网格重置并重新扫描新平面。
        collision.ActivePlaneY = -10.0f;
        var lowerPlatformPos = new Vector3(100f, -10.0f, 100f);
        for (var i = 0; i < 20; i++)
        {
            clock.ElapsedMs += 50L;
            var frame = BuildFrame(clock.ElapsedMs, lowerPlatformPos);
            sampler.UpdateFrame(in frame, in arena, lowerPlatformPos, clock.ElapsedMs / 1000f, "ex74", "p2", false, false);
        }
        Assert.Equal(-10.0f, grid.AnchorElevationY, 3);
        Assert.Equal(DynamicFloorCellState.Walkable, grid.GetCellState(new Vector2(100f, 100f)));
    }

    [Fact]
    public void EncounterPerceptionPipeline_PassesDegradedTileVoidzonesToArenaPhysicsValidator()
    {
        var tempDir = Path.Combine(Path.GetTempPath(), "ae4-tile-vz-pipe-" + Guid.NewGuid().ToString("N"));
        var scriptDir = Path.Combine(tempDir, "duties", "tile_vz_test", "scripts");
        Directory.CreateDirectory(scriptDir);
        const uint territoryId = 9971u;
        try
        {
            var manifest = new DutyManifest
            {
                Entries =
                [
                    new DutyManifestEntry
                    {
                        DutyKey = "tile_vz_test",
                        TerritoryId = territoryId,
                        HasCustomScript = true,
                        ScriptDirectory = "duties/tile_vz_test/scripts"
                    }
                ]
            };
            var manifestDir = Path.Combine(tempDir, "global", "duties");
            Directory.CreateDirectory(manifestDir);
            File.WriteAllText(Path.Combine(manifestDir, "manifest.json"), JsonSerializer.Serialize(manifest));
            File.WriteAllText(Path.Combine(scriptDir, "TileVzTestEncounterScript.cs"),
                $$"""
                using System.Numerics;
                using AEAssist4.Mechanics;
                namespace AEAssist4.Duties.TileVzTest;
                public sealed class TileVzTestEncounterScript : EncounterModule, IEncounterScript
                {
                    public string DutyKey => "tile_vz_test";
                    public uint TerritoryId => {{territoryId}}u;
                    public TileVzTestEncounterScript() : base(ArenaBoundsSpec.Rect(new Vector2(100f, 100f), 10f, 10f))
                        => RegisterComponents();
                    protected override void OnInitializeComponents() => RegisterComponents();
                    private void RegisterComponents() => ActivatePersistentComponent(new DegradedVzComponent(this));
                    protected override EncounterStateMachine BuildStateMachine()
                    {
                        var b = new EncounterStateMachineBuilder();
                        b.Phase("P1", p => p.Timeout(1u, 999f, "idle"));
                        return b.Build();
                    }
                    public void ApplyStrategy(DutyStrategySelection? selection) => ApplyStrategySelection(selection);
                    private sealed class DegradedVzComponent(EncounterModule m) : EncounterComponent(m)
                    {
                        public override void Reset() { }
                        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
                        {
                            sink.SubmitHazard(HazardSpec.Rect(new Vector2(100f, 100f), 0f, 5f, 5f, world.NowSec, world.NowSec + 2f,
                                backLengthYalms: 5f, certainty: HazardCertainty.DeterministicStatic, id: 0x7100_0001u));
                        }
                    }
                }
                """);

            var config = new Configuration();
            config.Mechanics.Enabled = true;
            config.Mechanics.ControlMovement = true;
            config.Mechanics.CustomDutiesDirectory = tempDir;

            var clock = new StepClock();
            using var host = new EncounterHost(config, computeClock: clock);
            Assert.True(host.PrewarmTerritoryForReplay(territoryId, TimeSpan.FromSeconds(30)));

            // 模拟 (100,100) 附近 5×5 区域地面塌陷（被 0x7100_0001 降级 Voidzone 覆盖），玩家立于外侧实心区 (108,108)。
            var collision = new HoleCollision(new Vector2(100f, 100f), holeHalfExtent: 4.5f);
            var grid = new DynamicFloorGrid();
            var sampler = new DynamicFloorSampler(collision, grid, clock);
            var validator = new ArenaPhysicsValidator();
            var sensor = new AutoHazardSensor(new MockMemApiData());
            var pipeline = new EncounterPerceptionPipeline(
                config, host, sensor,
                dynamicFloorSampler: sampler,
                arenaPhysicsValidator: validator);

            var playerPos = new Vector3(108f, 0f, 108f);
            for (var i = 0; i < 60; i++)
            {
                clock.ElapsedMs = 1_000L + (i * 100L);
                var frame = BuildFrame(clock.ElapsedMs, playerPos, territoryId: territoryId, inCombat: true, inBossBattle: true);
                pipeline.EnsurePerceivedForFrame(in frame);
            }

            Assert.True(grid.HasCompletedInitialScan);
            Assert.True(grid.BlockedCellCount >= 3);
            Assert.Equal(0, validator.MismatchCount);
        }
        finally
        {
            try { Directory.Delete(tempDir, recursive: true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
        }
    }

    private static CombatFrame BuildFrame(
        long nowMs,
        Vector3 playerPos,
        uint territoryId = 1200u,
        bool inCombat = true,
        bool inBossBattle = true) =>
        new()
        {
            Header = new CombatFrameHeader(nowMs, territoryId, 1UL),
            Player = new PlayerSnapshot
            {
                ObjectId = 1001UL,
                JobId = JobId.BlackMage,
                Role = JobRole.MagicDps,
                InCombat = inCombat,
                PositionYalms = playerPos,
                FacingRadians = 0f
            },
            Encounter = new EncounterSnapshot
            {
                TerritoryId = territoryId,
                InCombat = inCombat,
                InBossBattle = inBossBattle,
                CombatElapsedMs = nowMs
            }
        };

    private sealed class StepClock : MechanicsIComputeClock
    {
        public long ElapsedMs { get; set; } = 1_000L;
        public long ElapsedMicroseconds => ElapsedMs * 1_000L;
    }

    private sealed class MultiPlaneCollision : IMemApiCollision
    {
        public bool IsAvailable => true;
        public float ActivePlaneY { get; set; }
        public bool HasFloor { get; set; } = true;

        public bool TryRaycast(Vector3 origin, Vector3 direction, float maxDistance, out CollisionRaycastHit hit)
        {
            hit = default;
            return false;
        }

        public bool TryProbeFloor(
            Vector2 worldXZ,
            float referenceY,
            out CollisionRaycastHit hit,
            float probeUpYalms = 1.5f,
            float maxDropYalms = 4.0f,
            float minNormalY = 0.7f)
        {
            hit = default;
            if (!HasFloor)
                return false;
            var topY = referenceY + probeUpYalms;
            var bottomY = referenceY - maxDropYalms;
            if (ActivePlaneY < bottomY || ActivePlaneY > topY)
                return false;
            hit = new CollisionRaycastHit(new Vector3(worldXZ.X, ActivePlaneY, worldXZ.Y), Vector3.UnitY, topY - ActivePlaneY, 0x2000UL);
            return true;
        }

        public bool TryProbeHorizontalBarrier(
            Vector2 fromXZ,
            Vector2 toXZ,
            float referenceY,
            out CollisionRaycastHit hit,
            float waistHeightYalms = 0.9f)
        {
            hit = default;
            return false;
        }
    }

    private sealed class HoleCollision(Vector2 holeCenter, float holeHalfExtent) : IMemApiCollision
    {
        public bool IsAvailable => true;
        public bool TryRaycast(Vector3 origin, Vector3 direction, float maxDistance, out CollisionRaycastHit hit) { hit = default; return false; }

        public bool TryProbeFloor(
            Vector2 worldXZ,
            float referenceY,
            out CollisionRaycastHit hit,
            float probeUpYalms = 1.5f,
            float maxDropYalms = 4.0f,
            float minNormalY = 0.7f)
        {
            hit = default;
            if (MathF.Abs(worldXZ.X - holeCenter.X) <= holeHalfExtent && MathF.Abs(worldXZ.Y - holeCenter.Y) <= holeHalfExtent)
                return false;
            hit = new CollisionRaycastHit(new Vector3(worldXZ.X, 0f, worldXZ.Y), Vector3.UnitY, referenceY + probeUpYalms, 0x2000UL);
            return true;
        }

        public bool TryProbeHorizontalBarrier(Vector2 fromXZ, Vector2 toXZ, float referenceY, out CollisionRaycastHit hit, float waistHeightYalms = 0.9f)
        {
            hit = default;
            return false;
        }
    }
}
