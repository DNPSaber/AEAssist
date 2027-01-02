using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using Xunit;

namespace AEAssist4.Mechanics.Tests;

/// <summary>
/// Issue #506 回归测试（伊甸希望乐园 觉醒之章 2 末日虚无切后四只倪克斯向中心收敛）：
/// 1. 复现日志真实场地与坐标下 Voidzone 追踪移动实体缺少线速度导致被南侧小怪一路推向 Boss 脚下并吃满四连易伤；
/// 2. 校验 Voidzone 对移动实体自动估计线速度且不破坏静态毒池与 MoveHintLength 胶囊既有语义；
/// 3. 校验移动圆正面逼近时求解器优先侧步让道而非沿速度方向直推；
/// 4. 校验被四个重叠圆形包围（t=35.246s 真实坐标）时求解器从对角圆交点脱困，而非停死在圆簇中心。
/// </summary>
public sealed class Issue506MovingVoidzoneAvoidanceTests
{
    private const uint OidNyx = 10509u;
    private const ulong PlayerId = 0x1000_0001UL;
    private const ulong NyxNorthId = 1073771661UL;
    private const ulong NyxWestId = 1073771662UL;
    private const ulong NyxSouthId = 1073771663UL;
    private const ulong NyxEastId = 1073771664UL;

    private static readonly Vector2 BossCenter = new(99.901f, 100.45f);
    private static readonly ArenaBoundsSpec E2NArenaSpec = ArenaBoundsSpec.Rect(new Vector2(100f, 100f), 15f, 20f, 0f);
    private static readonly ArenaBounds E2NArena = ArenaBounds.CreateRect(new Vector2(100f, 100f), 15f, 20f, 0f);

    private static readonly (ulong EntityId, Vector2 SpawnXZ, float FacingRad)[] LogNyxWave =
    [
        (NyxNorthId, new Vector2(100.137f, 85.463f), -0.015f),
        (NyxWestId, new Vector2(84.916f, 100.238f), 1.556f),
        (NyxSouthId, new Vector2(99.691f, 115.459f), 3.127f),
        (NyxEastId, new Vector2(114.900f, 100.600f), -1.586f)
    ];

    private static Vector2 ComputeNyxPos(Vector2 spawnXZ, float facingRad, float nowSec, float moveStartSec = 31.45f, float speedYps = 3.05f)
    {
        var elapsed = MathF.Max(0f, nowSec - moveStartSec);
        return spawnXZ + (MechanicsMath.DirectionFromFacing(facingRad) * (speedYps * elapsed));
    }

    private static EncounterWorldView BuildWorld(Vector2 playerPos, float nowSec, EncounterActor[] actors) =>
        new()
        {
            NowSec = nowSec,
            Player = new EncounterActor
            {
                EntityId = PlayerId,
                PositionYalms = new Vector3(playerPos.X, 0f, playerPos.Y),
                IsPlayer = true,
                IsLocalPlayer = true,
                Role = JobRole.MagicDps
            },
            PlayerSlot = 0,
            Actors = actors
        };

    [Fact]
    public void MovingVoidzone_FourConvergingNyx_RealLogTrajectory_EscapesToSafeQuadrantInsteadOfBossCenter()
    {
        // 复现战斗日志 20270102_022842_T850_BLM_0001：末日虚无切结束后玩家位于 (99.232, 104.134)，
        // 四只倪克斯于 t=28.23s 刷新在四正方向 ±15y，t=31.45s 起以 ~3.05 y/s 直线朝 Boss 收敛并在 t=36.5s 穿过中心。
        foreach (var cfg in new[] { SolverConfig.Default, SolverConfig.CasterTurret })
        {
            var module = new TestEncounterModule(E2NArenaSpec);
            var voidzone = new Voidzone(module, radiusYalms: 4f, entityDataId: OidNyx, dropActionId: 0u);
            var sink = new RecordingMechanicSink();
            var domain = WalkableDomain.FromArena(E2NArena);
            var solver = new HybridAvoidanceSolver();
            var ws = new SolverWorkspace();

            var playerPos = new Vector2(99.232f, 104.134f);
            const float spawnSec = 28.23f;
            const float dt = 0.1f;

            // t=28.23s 四只倪克斯刷新（OnActorCreated）。
            var actors = new EncounterActor[LogNyxWave.Length];
            for (var i = 0; i < LogNyxWave.Length; i++)
            {
                var (eid, pos, facing) = LogNyxWave[i];
                actors[i] = new EncounterActor
                {
                    EntityId = eid,
                    DataId = OidNyx,
                    PositionYalms = new Vector3(pos.X, 0f, pos.Y),
                    FacingRad = facing,
                    IsHostile = true
                };
                voidzone.OnActorCreated(in actors[i], spawnSec);
            }

            var minDistToAnyNyx = float.PositiveInfinity;
            var minDistToBossDuringConvergence = float.PositiveInfinity;
            var unavoidableFrames = 0;
            var worstNyxAtSec = 0f;
            var worstPlayerPos = playerPos;
            var maxStepCount = 92; // 28.23s -> 37.43s

            for (var step = 0; step <= maxStepCount; step++)
            {
                var nowSec = spawnSec + (step * dt);
                for (var i = 0; i < LogNyxWave.Length; i++)
                {
                    var (eid, spawnXZ, facing) = LogNyxWave[i];
                    var pos = ComputeNyxPos(spawnXZ, facing, nowSec);
                    actors[i] = new EncounterActor
                    {
                        EntityId = eid,
                        DataId = OidNyx,
                        PositionYalms = new Vector3(pos.X, 0f, pos.Y),
                        FacingRad = facing,
                        IsHostile = true
                    };
                }

                var world = BuildWorld(playerPos, nowSec, actors);
                voidzone.Update(in world);
                sink.Clear();
                voidzone.Emit(in world, sink);

                var hazards = new HazardPrimitive[sink.Hazards.Count];
                for (var i = 0; i < sink.Hazards.Count; i++)
                    hazards[i] = sink.Hazards[i].ToPrimitive();

                var playerState = new SolverPlayerState
                {
                    Position = playerPos,
                    MoveSpeedYalmsPerSec = 6.0f
                };
                var res = solver.Solve(ws, in domain, hazards, GoalSpec.None(), in playerState, nowSec, in cfg);

                if (res.Tier == SolveTier.Unavoidable)
                    unavoidableFrames++;

                if (res.NeedsMove && res.MovePermittedNow)
                {
                    var delta = res.NextWaypoint - playerPos;
                    var dist = delta.Length();
                    var maxStep = 6.0f * dt;
                    playerPos = dist <= maxStep ? res.NextWaypoint : playerPos + ((delta / dist) * maxStep);
                }

                // 检查玩家与四只倪克斯实时位置以及 Boss 中心的距离。
                for (var i = 0; i < actors.Length; i++)
                {
                    var d = Vector2.Distance(playerPos, actors[i].PosXZ);
                    if (d < minDistToAnyNyx)
                    {
                        minDistToAnyNyx = d;
                        worstNyxAtSec = nowSec;
                        worstPlayerPos = playerPos;
                    }
                }

                if (nowSec is >= 34.5f and <= 36.8f)
                {
                    var bossDist = Vector2.Distance(playerPos, BossCenter);
                    if (bossDist < minDistToBossDuringConvergence)
                        minDistToBossDuringConvergence = bossDist;
                }
            }

            Assert.True(
                minDistToAnyNyx >= 4.0f,
                $"Player was pushed into Nyx range (minDist={minDistToAnyNyx:F2}y at t={worstNyxAtSec:F2}s, pos={worstPlayerPos}, unavoidable={unavoidableFrames}, minBossDist={minDistToBossDuringConvergence:F2}y, turret={cfg.TurretModeEnabled}).");
            Assert.True(
                minDistToBossDuringConvergence >= 3.0f,
                $"Player was dragged toward Boss center during Nyx convergence (minBossDist={minDistToBossDuringConvergence:F2}y, finalPos={playerPos}, turret={cfg.TurretModeEnabled}).");
            Assert.Equal(0, unavoidableFrames);
        }
    }

    [Fact]
    public void Voidzone_MovingEntity_EstimatesLinearVelocity_WhileStaticEntityAndCapsuleHintKeepExistingSemantics()
    {
        var module = new TestEncounterModule(E2NArenaSpec);

        // 1. 正例：无 moveHintLength 的移动实体在连续位移后自动发射 IsMovingOrRotating + LinearVelocity。
        var movingVz = new Voidzone(module, radiusYalms: 4f, entityDataId: OidNyx, dropActionId: 0u);
        var sink = new RecordingMechanicSink();
        var pos0 = new Vector2(99.691f, 115.459f);
        var vel = new Vector2(0f, -3.05f);
        var actor = new EncounterActor
        {
            EntityId = NyxSouthId,
            DataId = OidNyx,
            PositionYalms = new Vector3(pos0.X, 0f, pos0.Y),
            FacingRad = 3.127f
        };
        movingVz.OnActorCreated(in actor, 28.23f);

        // 先静止 0.5s：速度必须保持静态。
        for (var i = 1; i <= 5; i++)
        {
            var t = 28.23f + (i * 0.1f);
            var world = BuildWorld(new Vector2(99.2f, 104.1f), t, [actor]);
            movingVz.Update(in world);
            sink.Clear();
            movingVz.Emit(in world, sink);
            var spec = Assert.Single(sink.Hazards);
            Assert.False(spec.IsMovingOrRotating, $"Stationary Nyx must stay static at t={t:F2}.");
            Assert.Equal(Vector2.Zero, spec.LinearVelocity);
        }

        // 开始以 -3.05 y/s 向北移动 0.6s：必须检测出准确线速度与有界时间窗。
        for (var i = 1; i <= 6; i++)
        {
            var t = 31.45f + (i * 0.1f);
            var p = pos0 + (vel * (i * 0.1f));
            actor = actor with { PositionYalms = new Vector3(p.X, 0f, p.Y) };
            var world = BuildWorld(new Vector2(99.2f, 104.1f), t, [actor]);
            movingVz.Update(in world);
            sink.Clear();
            movingVz.Emit(in world, sink);
        }

        var movingSpec = Assert.Single(sink.Hazards);
        Assert.Equal(HazardShape.Circle, movingSpec.Shape);
        Assert.True(movingSpec.IsMovingOrRotating, "Moving Voidzone entity must emit IsMovingOrRotating=true.");
        Assert.InRange(movingSpec.LinearVelocity.Y, -3.5f, -2.5f);
        Assert.InRange(MathF.Abs(movingSpec.LinearVelocity.X), 0f, 0.3f);
        Assert.Equal(32.05f, movingSpec.MotionRefSec, precision: 2);
        Assert.True(movingSpec.EndSec - movingSpec.StartSec is >= 6.0f and <= 15.0f,
            $"Moving Voidzone hazard window should be bounded (got {movingSpec.EndSec - movingSpec.StartSec:F2}s).");

        // 停止移动后应迅速归零回到静态语义。
        for (var i = 1; i <= 6; i++)
        {
            var t = 32.05f + (i * 0.1f);
            var world = BuildWorld(new Vector2(99.2f, 104.1f), t, [actor]);
            movingVz.Update(in world);
            sink.Clear();
            movingVz.Emit(in world, sink);
        }

        var stoppedSpec = Assert.Single(sink.Hazards);
        Assert.False(stoppedSpec.IsMovingOrRotating, "Stopped entity must clear IsMovingOrRotating.");
        Assert.Equal(Vector2.Zero, stoppedSpec.LinearVelocity);

        // 2. 反例 A：从未移动的静态实体保持原有静态圆形与 +3600s 持久视界。
        var staticVz = new Voidzone(module, radiusYalms: 5f, entityDataId: 2001001u, dropActionId: 0u);
        var staticActor = new EncounterActor { EntityId = 0x5000_0001UL, DataId = 2001001u, PositionYalms = new Vector3(105f, 0f, 105f) };
        staticVz.OnActorCreated(in staticActor, 10f);
        var staticWorld = BuildWorld(new Vector2(100f, 100f), 12f, [staticActor]);
        staticVz.Update(in staticWorld);
        sink.Clear();
        staticVz.Emit(in staticWorld, sink);
        var staticSpec = Assert.Single(sink.Hazards);
        Assert.Equal(HazardShape.Circle, staticSpec.Shape);
        Assert.False(staticSpec.IsMovingOrRotating);
        Assert.Equal(Vector2.Zero, staticSpec.LinearVelocity);
        Assert.Equal(3610f, staticSpec.EndSec, precision: 1);

        // 3. 反例 B：显式配置 MoveHintLength 的组件继续保留 Capsule 胶囊语义。
        var capsuleVz = new Voidzone(module, radiusYalms: 3f, entityDataId: OidNyx, dropActionId: 0u, moveHintLength: 4f);
        capsuleVz.OnActorCreated(in actor, 30f);
        for (var i = 1; i <= 4; i++)
        {
            var t = 30f + (i * 0.1f);
            var p = pos0 + (vel * (i * 0.1f));
            var movingActor = actor with { PositionYalms = new Vector3(p.X, 0f, p.Y) };
            var w = BuildWorld(new Vector2(99.2f, 104.1f), t, [movingActor]);
            capsuleVz.Update(in w);
            sink.Clear();
            capsuleVz.Emit(in w, sink);
        }

        var capsuleSpec = Assert.Single(sink.Hazards);
        Assert.Equal(HazardShape.Capsule, capsuleSpec.Shape);
    }

    [Fact]
    public void HybridAvoidanceSolver_MovingCircleApproachingHeadOn_SidestepsLaterallyInsteadOfSnowplowing()
    {
        var domain = WalkableDomain.FromArena(E2NArena);
        var solver = new HybridAvoidanceSolver();
        var ws = new SolverWorkspace();
        const float nowSec = 32.5f;

        // 单个半径 4y 移动圆从南侧 (100, 111) 以 (0, -3.05) 直奔玩家 (99.4, 104.1) 而来。
        var movingNyx = HazardPrimitive.CreateCircle(
            origin: new Vector2(100f, 111f),
            radiusYalms: 4f,
            startSec: nowSec,
            endSec: nowSec + 8f,
            id: 1001u,
            dangerWeight: 5f,
            isMoving: true,
            linearVelocity: new Vector2(0f, -3.05f),
            motionRefSec: nowSec);

        var player = new SolverPlayerState
        {
            Position = new Vector2(99.4f, 104.1f),
            MoveSpeedYalmsPerSec = 6.0f
        };
        var res = solver.Solve(ws, in domain, [movingNyx], GoalSpec.None(), in player, nowSec, SolverConfig.Default);

        Assert.True(res.NeedsMove, "Solver must move proactively out of approaching moving circle corridor.");
        Assert.Equal(SolveTier.L0Analytic, res.Tier);
        Assert.Equal(0, res.ExpandedSippNodes);
        Assert.True(
            MathF.Abs(res.TargetPoint.X - 100f) >= 4.25f,
            $"Solver should sidestep laterally out of the moving corridor, got target={res.TargetPoint}.");
        Assert.True(res.TargetMinHazardSdf >= 0f, $"Target must be safe over horizon, got minSdf={res.TargetMinHazardSdf:F3}.");
    }

    [Fact]
    public void HybridAvoidanceSolver_SurroundedByFourOverlappingCircles_EscapesDiagonallyOutOfCloverleaf()
    {
        // 日志 t=35.246s 真实受击帧坐标：玩家位于 (99.781, 100.575)，四个半径 4y 的圆从四正方向包围覆盖中心，
        // 但四个对角象限均存在明确安全点；修复前求解器滞留于 (99.840, 100.577)（dist=0.059, sdf=-0.323）。
        var domain = WalkableDomain.FromArena(E2NArena);
        var solver = new HybridAvoidanceSolver();
        var ws = new SolverWorkspace();
        const float nowSec = 35.246f;

        HazardPrimitive[] hazards =
        [
            HazardPrimitive.CreateCircle(new Vector2(99.839f, 104.251f), 4f, 28.23f, 3628.23f, id: 1073765762u, dangerWeight: 5f),
            HazardPrimitive.CreateCircle(new Vector2(96.100f, 100.385f), 4f, 28.23f, 3628.23f, id: 1073765763u, dangerWeight: 5f),
            HazardPrimitive.CreateCircle(new Vector2(103.702f, 100.500f), 4f, 28.23f, 3628.23f, id: 1073765789u, dangerWeight: 5f),
            HazardPrimitive.CreateCircle(new Vector2(99.950f, 96.649f), 4f, 28.23f, 3628.23f, id: 1073765760u, dangerWeight: 5f)
        ];

        var playerPos = new Vector2(99.781f, 100.575f);
        var player = new SolverPlayerState
        {
            Position = playerPos,
            MoveSpeedYalmsPerSec = 6.0f
        };
        var res = solver.Solve(ws, in domain, hazards, GoalSpec.None(), in player, nowSec, SolverConfig.Default);

        Assert.True(res.NeedsMove, "Player trapped at center of 4 overlapping circles must move out.");
        Assert.True(
            res.TargetMinHazardSdf >= 0f,
            $"Solver stayed inside 4-circle overlap instead of escaping to diagonal safe spot: target={res.TargetPoint}, dist={Vector2.Distance(playerPos, res.TargetPoint):F3}, minSdf={res.TargetMinHazardSdf:F3}.");
        Assert.True(
            Vector2.Distance(playerPos, res.TargetPoint) >= 3.0f,
            $"Escape target must leave center cloverleaf, got target={res.TargetPoint} (dist={Vector2.Distance(playerPos, res.TargetPoint):F3}).");
    }

    [Fact]
    public void Voidzone_HighFpsBurstyNetworkUpdates_EstimatesExactVelocityWithoutOverestimationOrJitter()
    {
        // 模拟真机 60Hz 渲染帧 + 100ms 网络分包位置跳变：确认速度估计精准且零堆分配。
        var module = new TestEncounterModule(E2NArenaSpec);
        var vz = new Voidzone(module, radiusYalms: 4f, entityDataId: OidNyx, dropActionId: 0u);
        var sink = new RecordingMechanicSink();
        var pos0 = new Vector2(99.691f, 115.459f);
        var vel = new Vector2(0f, -3.05f);
        var actor = new EncounterActor
        {
            EntityId = NyxSouthId,
            DataId = OidNyx,
            PositionYalms = new Vector3(pos0.X, 0f, pos0.Y),
            FacingRad = 3.127f
        };
        var actors = new[] { actor };
        vz.OnActorCreated(in actor, 30.0f);

        // 60Hz 步进 1.2s（72 帧），仅每 6 帧（100ms）更新一次位置（模拟服务器位置包节拍）。
        const float frameDt = 1f / 60f;
        var curPos = pos0;
        for (var f = 1; f <= 72; f++)
        {
            var nowSec = 30.0f + (f * frameDt);
            if (f % 6 == 0)
                curPos = pos0 + (vel * (f * frameDt));
            actors[0] = actor with { PositionYalms = new Vector3(curPos.X, 0f, curPos.Y) };
            var world = BuildWorld(new Vector2(99.2f, 104.1f), nowSec, actors);
            vz.Update(in world);
            sink.Clear();
            vz.Emit(in world, sink);
        }

        var spec = Assert.Single(sink.Hazards);
        Assert.True(spec.IsMovingOrRotating);
        Assert.InRange(spec.LinearVelocity.Y, -3.35f, -2.75f);
        Assert.InRange(MathF.Abs(spec.LinearVelocity.X), 0f, 0.1f);

        // 热路径零堆分配校验：预热后连续 60 帧 Update + Emit 必须严格 0 B 堆分配。
        var allocWorld = BuildWorld(new Vector2(99.2f, 104.1f), 31.22f, actors);
        vz.Update(in allocWorld);
        vz.Emit(in allocWorld, NoOpMechanicSink.Instance);
        var beforeAlloc = GC.GetAllocatedBytesForCurrentThread();
        for (var f = 1; f <= 60; f++)
        {
            var t = 31.22f + (f * frameDt);
            var p = pos0 + (vel * (t - 30.0f));
            actors[0] = actor with { PositionYalms = new Vector3(p.X, 0f, p.Y) };
            var w = BuildWorld(new Vector2(99.2f, 104.1f), t, actors);
            vz.Update(in w);
            vz.Emit(in w, NoOpMechanicSink.Instance);
        }
        Assert.Equal(0L, GC.GetAllocatedBytesForCurrentThread() - beforeAlloc);

        // 单帧大跨度瞬移（如重定位 15y）不得触发假匀速外推。
        var teleportPos = pos0 + (vel * 2.22f) + new Vector2(15f, 0f);
        actors[0] = actor with { PositionYalms = new Vector3(teleportPos.X, 0f, teleportPos.Y) };
        var tpWorld = BuildWorld(new Vector2(99.2f, 104.1f), 32.32f, actors);
        vz.Update(in tpWorld);
        sink.Clear();
        vz.Emit(in tpWorld, sink);
        var tpSpec = Assert.Single(sink.Hazards);
        Assert.False(tpSpec.IsMovingOrRotating, "Single-frame teleport must clear velocity instead of extrapolating.");
    }

    [Fact]
    public void Voidzone_NonFiniteInputDeathAndAbsentEntity_MaintainCleanMotionStateAndRefSec()
    {
        var module = new TestEncounterModule(E2NArenaSpec);
        var vz = new Voidzone(module, radiusYalms: 4f, entityDataId: OidNyx, dropActionId: 0u);
        var sink = new RecordingMechanicSink();
        var pos0 = new Vector2(99.691f, 115.459f);
        var vel = new Vector2(0f, -3.05f);
        var actor = new EncounterActor
        {
            EntityId = NyxSouthId,
            DataId = OidNyx,
            PositionYalms = new Vector3(pos0.X, 0f, pos0.Y),
            FacingRad = 3.127f
        };
        vz.OnActorCreated(in actor, 30.0f);

        // 1. 建立正常运动状态。
        for (var i = 1; i <= 4; i++)
        {
            var t = 30.0f + (i * 0.1f);
            var p = pos0 + (vel * (i * 0.1f));
            actor = actor with { PositionYalms = new Vector3(p.X, 0f, p.Y) };
            var w = BuildWorld(new Vector2(99.2f, 104.1f), t, [actor]);
            vz.Update(in w);
        }
        sink.Clear();
        vz.Emit(BuildWorld(new Vector2(99.2f, 104.1f), 30.4f, [actor]), sink);
        Assert.True(Assert.Single(sink.Hazards).IsMovingOrRotating);

        // 2. 暂缺 0.10s（< 0.30s 宽限）：保留速度且 MotionRefSec 锚定最后实测时刻 30.4s，不漂移位置基准。
        var absentWorld = BuildWorld(new Vector2(99.2f, 104.1f), 30.5f, Array.Empty<EncounterActor>());
        vz.Update(in absentWorld);
        sink.Clear();
        vz.Emit(in absentWorld, sink);
        var absentSpec = Assert.Single(sink.Hazards);
        Assert.True(absentSpec.IsMovingOrRotating);
        Assert.Equal(30.4f, absentSpec.MotionRefSec, precision: 2);

        // 3. 非有限坐标 NaN 不污染槽位，后续正常帧可恢复速度追踪。
        var nanActor = actor with { PositionYalms = new Vector3(float.NaN, 0f, float.NaN) };
        var nanWorld = BuildWorld(new Vector2(99.2f, 104.1f), 30.6f, [nanActor]);
        vz.Update(in nanWorld);
        sink.Clear();
        vz.Emit(in nanWorld, sink);
        var afterNanSpec = Assert.Single(sink.Hazards);
        Assert.False(afterNanSpec.IsMovingOrRotating);
        Assert.True(float.IsFinite(afterNanSpec.OriginXZ.X) && float.IsFinite(afterNanSpec.OriginXZ.Y));

        for (var i = 1; i <= 4; i++)
        {
            var t = 30.6f + (i * 0.1f);
            var p = pos0 + (vel * (0.4f + (i * 0.1f)));
            actor = actor with { PositionYalms = new Vector3(p.X, 0f, p.Y) };
            var w = BuildWorld(new Vector2(99.2f, 104.1f), t, [actor]);
            vz.Update(in w);
        }
        sink.Clear();
        vz.Emit(BuildWorld(new Vector2(99.2f, 104.1f), 31.0f, [actor]), sink);
        Assert.True(Assert.Single(sink.Hazards).IsMovingOrRotating, "Slot must recover cleanly after non-finite sample.");

        // 4. 实体死亡时立即清零速度，不继续外推尸体 0.3s。
        var deadActor = actor with { IsDead = true };
        vz.OnActorDeath(in deadActor, 31.05f);
        var deadWorld = BuildWorld(new Vector2(99.2f, 104.1f), 31.05f, [deadActor]);
        vz.Update(in deadWorld);
        sink.Clear();
        vz.Emit(in deadWorld, sink);
        var deadSpec = Assert.Single(sink.Hazards);
        Assert.False(deadSpec.IsMovingOrRotating, "Dead entity must immediately stop velocity extrapolation.");
        Assert.Equal(Vector2.Zero, deadSpec.LinearVelocity);
    }

    [Fact]
    public void MovingVoidzone_BlmWithActiveLeyLines_LeavesLeyLinesCleanlyBeforeFourNyxConverge()
    {
        // 复现日志真实状态：黑魔在 (99.232, 104.134) 脚下开启黑魔纹（status 737, r=2.85y），
        // 四只倪克斯收敛时必须果断离开黑魔纹撤入安全象限，而非固守黑魔纹被推向 Boss 中心。
        var module = new TestEncounterModule(E2NArenaSpec);
        var voidzone = new Voidzone(module, radiusYalms: 4f, entityDataId: OidNyx, dropActionId: 0u);
        var sink = new RecordingMechanicSink();
        var domain = WalkableDomain.FromArena(E2NArena);
        var solver = new HybridAvoidanceSolver();
        var ws = new SolverWorkspace();
        var cfg = SolverConfig.CasterTurret;

        var leyLinesCenter = new Vector2(99.232f, 104.134f);
        var valueZones = default(SpatialValueZoneSet);
        valueZones.TryAdd(new SpatialValueZone
        {
            ZoneTagId = 737u,
            Layer = ZonePriorityLayer.SelfAnchor,
            Shape = ZoneShapeKind.Circle,
            CenterXZ = leyLinesCenter,
            Param1 = 2.85f,
            LeaveCliffPenalty = 50f,
            ExpireAtSec = 46f,
            Flags = ZoneFlags.IsPrimarySelfAnchor | ZoneFlags.SampleBoundaryRing | ZoneFlags.IntersectActiveHazards | ZoneFlags.SuppressExtraClearance,
            BoundarySampleCount = 8
        });

        var playerPos = leyLinesCenter;
        const float spawnSec = 28.23f;
        const float dt = 0.1f;
        var actors = new EncounterActor[LogNyxWave.Length];
        for (var i = 0; i < LogNyxWave.Length; i++)
        {
            var (eid, pos, facing) = LogNyxWave[i];
            actors[i] = new EncounterActor
            {
                EntityId = eid,
                DataId = OidNyx,
                PositionYalms = new Vector3(pos.X, 0f, pos.Y),
                FacingRad = facing,
                IsHostile = true
            };
            voidzone.OnActorCreated(in actors[i], spawnSec);
        }

        var minDistToAnyNyx = float.PositiveInfinity;
        var unavoidableFrames = 0;
        for (var step = 0; step <= 92; step++)
        {
            var nowSec = spawnSec + (step * dt);
            for (var i = 0; i < LogNyxWave.Length; i++)
            {
                var (eid, spawnXZ, facing) = LogNyxWave[i];
                var pos = ComputeNyxPos(spawnXZ, facing, nowSec);
                actors[i] = new EncounterActor
                {
                    EntityId = eid,
                    DataId = OidNyx,
                    PositionYalms = new Vector3(pos.X, 0f, pos.Y),
                    FacingRad = facing,
                    IsHostile = true
                };
            }

            var world = BuildWorld(playerPos, nowSec, actors);
            voidzone.Update(in world);
            sink.Clear();
            voidzone.Emit(in world, sink);

            var hazards = new HazardPrimitive[sink.Hazards.Count];
            for (var i = 0; i < sink.Hazards.Count; i++)
                hazards[i] = sink.Hazards[i].ToPrimitive();

            var playerState = new SolverPlayerState
            {
                Position = playerPos,
                MoveSpeedYalmsPerSec = 6.0f,
                ValueZones = valueZones
            };
            var res = solver.Solve(ws, in domain, hazards, GoalSpec.None(), in playerState, nowSec, in cfg);
            if (res.Tier == SolveTier.Unavoidable)
                unavoidableFrames++;
            if (res.NeedsMove && res.MovePermittedNow)
            {
                var delta = res.NextWaypoint - playerPos;
                var dist = delta.Length();
                var maxStep = 6.0f * dt;
                playerPos = dist <= maxStep ? res.NextWaypoint : playerPos + ((delta / dist) * maxStep);
            }

            for (var i = 0; i < actors.Length; i++)
            {
                var d = Vector2.Distance(playerPos, actors[i].PosXZ);
                if (d < minDistToAnyNyx)
                    minDistToAnyNyx = d;
            }
        }

        Assert.True(minDistToAnyNyx >= 4.0f, $"BLM with Ley Lines entered Nyx radius (minDist={minDistToAnyNyx:F2}y, pos={playerPos}, unavoidable={unavoidableFrames}).");
        Assert.Equal(0, unavoidableFrames);
    }
}
