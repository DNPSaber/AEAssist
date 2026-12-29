using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;
using Xunit;

namespace AEAssist4.Mechanics.Tests;

/// <summary>
/// 8 人讨伐（E1N）复盘引出的跨副本共性回归测试：
/// 覆盖长读条大范围危险动态视界、CleaveComponent 常驻顺劈与主坦防转头、
/// L0Analytic ↔ L2AnalyticRefined(Wait) 双核 250ms 乒乓抑制、
/// BaitAwayComponent 自身定向拉离人群软引导，以及 Voidzone 零点/重复/实体接管去重。
/// </summary>
public sealed class E01TrialMechanicsRegressionTests
{
    private const ulong SelfId = 0x1000_0001UL;
    private const ulong Ally1Id = 0x1000_0002UL;
    private const ulong Ally2Id = 0x1000_0003UL;
    private const ulong BossId = 0x4000_0001UL;
    private const ulong AddId = 0x4000_0002UL;

    private sealed class TestRectModule : EncounterModule
    {
        public TestRectModule(ArenaBoundsSpec bounds) : base(bounds) { }

        protected override EncounterStateMachine BuildStateMachine()
        {
            var b = new EncounterStateMachineBuilder();
            b.Phase("P1", p => p.Timeout(1u, 999f, "idle"));
            return b.Build();
        }
    }

    private static EncounterWorldView BuildWorld(
        EncounterModule module,
        float nowSec,
        EncounterActor self,
        EncounterActor[] party,
        EncounterActor[] actors,
        EncounterActor boss) => new()
        {
            NowSec = nowSec,
            Arena = module.CurrentBounds,
            Player = self,
            PlayerSlot = 0,
            Party = party,
            Actors = actors,
            HasPrimaryBoss = true,
            PrimaryBoss = boss
        };

    // ── 1. 长读条大范围危险动态视界（E1N 15779 净土之光 10.2s 读条） ──

    [Fact]
    public void LongCastDeterministicHazardExpandsHorizonEarlyForE1nPureLightWithoutBreakingCasterSlidecast()
    {
        var solver = new HybridAvoidanceSolver();
        var workspace = new SolverWorkspace();
        var domain = WalkableDomain.FromArena(ArenaBounds.CreateRect(new Vector2(100f, 100f), 19.5f, 19.5f));
        var goal = GoalSpec.None();

        // 1a. E1N t=74.53s：Boss (113,87) 朝向 -0.7854 读条 10.2s Rect(60, 30)，玩家在 (111.0, 90.4) 必须立即逃往 Boss 背后而非前 3.8s L0Stay。
        const float t1 = 74.53f;
        var bossOrigin1 = new Vector2(113.0f, 87.0f);
        const float castRot1 = -0.7853982f;
        var pureLight1 = HazardPrimitive.CreateRect(
            bossOrigin1,
            castRot1,
            lengthYalms: 60f,
            halfWidthYalms: 30f,
            backLengthYalms: 0f,
            startSec: t1 + 9.85f,
            endSec: t1 + 10.20f,
            certainty: HazardCertainty.DeterministicStatic,
            id: 15779u,
            dangerWeight: 3f);

        var player1 = SolverPlayerState.Standing(new Vector2(111.0f, 90.4f), moveSpeedYalmsPerSec: 6.0f);
        var res1 = solver.Solve(workspace, in domain, [pureLight1], in goal, in player1, t1, SolverConfig.Default);

        Assert.NotEqual(SolveTier.L0Stay, res1.Tier);
        Assert.True(res1.NeedsMove);
        Assert.True(res1.TargetMinHazardSdf >= 0f);
        var forward1 = MechanicsMath.DirectionFromFacing(castRot1);
        Assert.True(Vector2.Dot(res1.TargetPoint - bossOrigin1, forward1) < 0f);

        // 1b. E1N t=134.88s：Boss (87,113) 朝向 +2.3562 剩余 ~7.6s，玩家在 (90.46, 110.56) 同样不得输出 L0Stay。
        solver.ResetHysteresis();
        const float t2 = 134.88f;
        var bossOrigin2 = new Vector2(87.0f, 113.0f);
        const float castRot2 = 2.3561945f;
        var pureLight2 = HazardPrimitive.CreateRect(
            bossOrigin2,
            castRot2,
            lengthYalms: 60f,
            halfWidthYalms: 30f,
            backLengthYalms: 0f,
            startSec: 142.16f,
            endSec: 142.51f,
            certainty: HazardCertainty.DeterministicStatic,
            id: 15779u,
            dangerWeight: 3f);

        var player2 = SolverPlayerState.Standing(new Vector2(90.46f, 110.56f), moveSpeedYalmsPerSec: 6.0f);
        var res2 = solver.Solve(workspace, in domain, [pureLight2], in goal, in player2, t2, SolverConfig.Default);

        Assert.NotEqual(SolveTier.L0Stay, res2.Tier);
        Assert.True(res2.NeedsMove);
        Assert.True(res2.TargetMinHazardSdf >= 0f);

        // 1c. 读条职业滑步与防提前断条保护（#328 守卫）：宽裕时间充足时感知危险但绝不打断正在读的条。
        solver.ResetHysteresis();
        var castingPlayer = new SolverPlayerState
        {
            Position = new Vector2(111.0f, 90.4f),
            MoveSpeedYalmsPerSec = 6.0f,
            IsCasting = true,
            RemainingCastSec = 1.8f,
            CurrentCastTotalSec = 2.5f,
            SlidecastWindowActive = false,
            EffectiveGcdSec = 2.5f
        };
        var resCaster = solver.Solve(workspace, in domain, [pureLight1], in goal, in castingPlayer, t1, SolverConfig.CasterTurret);
        Assert.True(resCaster.PlanNeedsMove);
        Assert.False(resCaster.MustInterruptCast);
        Assert.False(resCaster.NeedsMove);
        Assert.True(resCaster.Regime is CasterMovementRegime.TurretHold or CasterMovementRegime.SlidecastRatchet);

        // 1d. 已站在安全区背后的玩家保持 L0Stay，不产生无谓移动。
        solver.ResetHysteresis();
        var safePlayer = SolverPlayerState.Standing(new Vector2(117.0f, 83.0f), moveSpeedYalmsPerSec: 6.0f);
        var resSafe = solver.Solve(workspace, in domain, [pureLight1], in goal, in safePlayer, t1, SolverConfig.Default);
        Assert.Equal(SolveTier.L0Stay, resSafe.Tier);
        Assert.False(resSafe.NeedsMove);
    }

    // ── 2. CleaveComponent 常驻顺劈：主坦不转头/不刷死刑、非主坦避开、无仇恨不发圈、activeWhileCasting 门控 ──

    [Fact]
    public void CleaveComponentContinuousModeProtectsMtAvoidsForNonMtIgnoresUntargetedAndHonorsActiveWhileCasting()
    {
        var module = new TestRectModule(ArenaBoundsSpec.Rect(new Vector2(100f, 100f), 19.5f, 19.5f));
        var cleave = new CleaveComponent(
            module,
            actionId: 15782u,
            HazardShape.Cone,
            param1: 15f,
            param2: 0.785f,
            activeOnlyDuringCast: false,
            enemyOids: [0x249Au],
            originAtTarget: false,
            activeWhileCasting: false);

        var self = new EncounterActor { EntityId = SelfId, PositionYalms = new Vector3(105f, 0f, 100f), Role = JobRole.Tank, PartySlot = 0 };
        var mtAlly = new EncounterActor { EntityId = Ally1Id, PositionYalms = new Vector3(100f, 0f, 94f), Role = JobRole.Tank, PartySlot = 1 };
        var boss = new EncounterActor { EntityId = BossId, DataId = 0x2499u, PositionYalms = new Vector3(100f, 0f, 100f), IsHostile = true };
        var sink = new RecordingMechanicSink();

        // 2a. 目标为队友（非主坦视角）：发射顺劈扇形供非主坦规避。
        var addTargetingAlly = new EncounterActor
        {
            EntityId = AddId,
            DataId = 0x249Au,
            PositionYalms = new Vector3(100f, 0f, 100f),
            TargetId = Ally1Id,
            IsHostile = true,
            IsTargetable = true
        };
        cleave.Emit(BuildWorld(module, 190f, self, [self, mtAlly], [boss, addTargetingAlly], boss), sink);
        var hz = Assert.Single(sink.Hazards);
        Assert.Equal(15782u, hz.ActionId);
        Assert.Equal(HazardShape.Cone, hz.Shape);
        Assert.Equal(190f, hz.StartSec, precision: 2);

        // 2b. 目标为本机（主坦视角）：绝不发射顺劈危险区防拉转小怪，也不对常驻平A顺劈每帧刷高危死刑提示。
        sink.Clear();
        var addTargetingSelf = addTargetingAlly with { TargetId = SelfId };
        cleave.Emit(BuildWorld(module, 190.5f, self, [self, mtAlly], [boss, addTargetingSelf], boss), sink);
        Assert.Empty(sink.Hazards);
        Assert.Empty(sink.CombatHints);

        // 2c. 尚未有仇恨目标（TargetId == 0，如刚刷新未接仇）：绝不发幽灵扇形。
        sink.Clear();
        var untargetedAdd = addTargetingAlly with { TargetId = 0UL };
        cleave.Emit(BuildWorld(module, 180f, self, [self, mtAlly], [boss, untargetedAdd], boss), sink);
        Assert.Empty(sink.Hazards);

        // 2d. activeWhileCasting: false 时，小怪正在读条期间暂停发射顺劈。
        sink.Clear();
        var castingAdd = addTargetingAlly with { IsCasting = true, CastActionId = 15783u };
        cleave.Emit(BuildWorld(module, 198f, self, [self, mtAlly], [boss, castingAdd], boss), sink);
        Assert.Empty(sink.Hazards);

        // 2e. 咏唱型顺劈（activeOnlyDuringCast: true）点名主坦时仍正确发出死刑提示且不强制主坦躲避。
        sink.Clear();
        var castCleave = new CleaveComponent(module, actionId: 9001u, HazardShape.Cone, 15f, 0.785f, activeOnlyDuringCast: true);
        castCleave.OnCastStarted(in addTargetingSelf, new ActorCastInfo { ActionId = 9001u, EndSec = 205f }, nowSec: 200f);
        castCleave.Emit(BuildWorld(module, 201f, self, [self, mtAlly], [boss, addTargetingSelf], boss), sink);
        Assert.Empty(sink.Hazards);
        var tbHint = Assert.Single(sink.CombatHints);
        Assert.Equal(CombatHintKind.TankBuster, tbHint.Kind);
        Assert.Equal(9001u, tbHint.ActionOrStatusId);
    }

    // ── 3. L0Analytic ↔ L2AnalyticRefined(Wait) 双核 250ms 乒乓回归（E1N t=125.6s 八射线+失乐园） ──

    [Fact]
    public void DualKernelExternalCommitmentPreservesWaitStateAndPreventsL0L2PingPongDuringStaggeredRays()
    {
        var syncSolver = new HybridAvoidanceSolver();
        var asyncSolver = new HybridAvoidanceSolver();
        var syncWs = new SolverWorkspace();
        var asyncWs = new SolverWorkspace();
        var domain = WalkableDomain.FromArena(ArenaBounds.CreateRect(new Vector2(100f, 100f), 19.5f, 19.5f));
        var goal = GoalSpec.None();
        var hard = HardConstraintBuffer.Empty;
        var combatValue = CombatValueField.CreateMelee(
            targetPosXZ: new Vector2(100f, 100f),
            targetHitboxRadiusYalms: 4.0f);

        // 模拟 E1N t=125.62s：第一波 4 条 15774 射线即将于 126.15s 结束（诱发 Aftermath Wait），
        // 同时第二波 4 条 15774 射线 + 脚下 15776 红圈于 126.99s 判定（remSec <= 1.37s）。
        var playerPos = new Vector2(105.5f, 97.5f);
        var speed = 6.0f;
        var hasCommitted = false;
        var committedXZ = Vector2.Zero;
        var committedSec = 0f;
        var committedHasWait = false;
        var committedTier = SolveTier.None;
        var modeSwitches = 0;
        var prevHadWait = false;
        var hadPrevMove = false;
        var startPos = playerPos;

        for (var step = 0; step < 6; step++)
        {
            var nowSec = 125.62f + (step * 0.25f);
            HazardPrimitive[] hazards =
            [
                // 即将结束的第一波射线（Aftermath 诱饵，126.15s 结束）
                HazardPrimitive.CreateRect(new Vector2(100f, 80.5f), 0f, 60f, 2f, 0f, 125.80f, 126.15f, id: 157741u, dangerWeight: 2f),
                HazardPrimitive.CreateRect(new Vector2(80.5f, 100f), MathF.PI * 0.5f, 60f, 2f, 0f, 125.80f, 126.15f, id: 157742u, dangerWeight: 2f),
                HazardPrimitive.CreateRect(new Vector2(103f, 80.5f), 0f, 60f, 2f, 0f, 125.80f, 126.15f, id: 157743u, dangerWeight: 2f),
                HazardPrimitive.CreateRect(new Vector2(80.5f, 95f), MathF.PI * 0.5f, 60f, 2f, 0f, 125.80f, 126.15f, id: 157744u, dangerWeight: 2f),
                // 第二波紧迫射线 + 玩家脚下 15776 红圈（126.99s 判定）
                HazardPrimitive.CreateRect(new Vector2(105.5f, 80.5f), 0f, 60f, 2f, 0f, 126.64f, 126.99f, id: 157745u, dangerWeight: 2f),
                HazardPrimitive.CreateRect(new Vector2(80.5f, 97.5f), MathF.PI * 0.5f, 60f, 2f, 0f, 126.64f, 126.99f, id: 157746u, dangerWeight: 2f),
                HazardPrimitive.CreateRect(new Vector2(110f, 80.5f), 0f, 60f, 2f, 0f, 126.64f, 126.99f, id: 157747u, dangerWeight: 2f),
                HazardPrimitive.CreateRect(new Vector2(80.5f, 104f), MathF.PI * 0.5f, 60f, 2f, 0f, 126.64f, 126.99f, id: 157748u, dangerWeight: 2f),
                HazardPrimitive.CreateCircle(new Vector2(105.5f, 97.5f), 6f, 126.64f, 126.99f, id: 15776u, dangerWeight: 2f)
            ];

            // 交替模拟同步核与异步核通过外部权威承诺同步状态。
            var activeSolver = (step % 2 == 0) ? syncSolver : asyncSolver;
            var activeWs = (step % 2 == 0) ? syncWs : asyncWs;
            if (hasCommitted)
            {
                activeSolver.ApplyExternalCommitment(
                    hasSafeTarget: true,
                    safeTargetXZ: committedXZ,
                    safeTargetSec: committedSec,
                    safeTargetHasWait: committedHasWait,
                    safeTargetTier: committedTier);
            }

            var player = SolverPlayerState.Standing(playerPos, speed);
            var res = activeSolver.Solve(activeWs, in domain, hazards, in hard, in combatValue, in player, nowSec, SolverConfig.Default);

            var curHadWait = res.HasSippWait || res.UsedAftermathCandidate;
            if (res.PlanNeedsMove && res.Tier is SolveTier.L0Analytic or SolveTier.L1CoarseSipp or SolveTier.L2AnalyticRefined)
            {
                if (hadPrevMove && curHadWait != prevHadWait)
                    modeSwitches++;
                hadPrevMove = true;
                prevHadWait = curHadWait;

                hasCommitted = true;
                committedXZ = res.TargetPoint;
                committedSec = nowSec;
                committedHasWait = curHadWait;
                committedTier = res.Tier;
            }

            // 推进玩家位移（非等待帧按 6 y/s 朝向 NextWaypoint 推进 0.25s）。
            if (res.NeedsMove && !curHadWait)
            {
                var delta = res.NextWaypoint - playerPos;
                var d = delta.Length();
                var move = MathF.Min(d, speed * 0.25f);
                if (d > 1e-4f)
                    playerPos += (delta / d) * move;
            }
        }

        // 绝不得在 L0Analytic 与 L2(Wait) 间反复乒乓（最多允许单向切换 <= 1 次），且玩家已有效移出脚下 6y 红圈。
        Assert.True(modeSwitches <= 1, $"Unexpected wait/non-wait ping-pong switches: {modeSwitches}");
        Assert.True(Vector2.Distance(playerPos, startPos) > 5.0f, $"Player stalled at {playerPos}");
    }

    // ── 4. BaitAwayComponent 自身定向引导拉离人群 + E1N 17639 连线计时 ──

    [Fact]
    public void BaitAwayComponentGuidesSelfDirectionalBeamAwayFromPartyWithoutMandatoryConflictAndHonorsE1n17639Timing()
    {
        var module = new TestRectModule(ArenaBoundsSpec.Rect(new Vector2(100f, 100f), 19.5f, 19.5f));
        var bait = new BaitAwayComponent(
            module,
            HazardShape.Rect,
            param1: 100f,
            param2: 3f,
            actionId: 17639u,
            iconId: 172u,
            tetherId: 17u,
            isTankBuster: true,
            defaultDurationSec: 8.5f);

        var boss = new EncounterActor { EntityId = BossId, DataId = 0x2499u, PositionYalms = new Vector3(100f, 0f, 100f), HitboxRadius = 4f, IsHostile = true };
        var self = new EncounterActor { EntityId = SelfId, PositionYalms = new Vector3(100f, 0f, 106f), Role = JobRole.Tank, PartySlot = 0 };
        var allyInBeam = new EncounterActor { EntityId = Ally1Id, PositionYalms = new Vector3(100.5f, 0f, 112f), Role = JobRole.RangedDps, PartySlot = 1 };
        var allySafeSide = new EncounterActor { EntityId = Ally2Id, PositionYalms = new Vector3(92f, 0f, 100f), Role = JobRole.Healer, PartySlot = 2 };
        var sink = new RecordingMechanicSink();

        // 4a. Player -> Boss 反向连线（Tether 17）+ 头标 172 于 t=48.8s 触发。
        bait.OnTethered(in self, new ActorTetherEvent { TetherId = 17u, TargetEntityId = BossId }, nowSec: 48.8f);
        bait.OnEventIcon(in self, iconId: 172u, targetEntityId: SelfId, nowSec: 48.8f);

        // t=55.5s（距连线 6.7s，仍未结算）：必须仍在有效期、发出死刑提示，且因为队友在激光路径上，给出非强制偏转软目标。
        var worldHitAlly = BuildWorld(module, 55.5f, self, [self, allyInBeam, allySafeSide], [boss, self, allyInBeam, allySafeSide], boss);
        bait.Update(in worldHitAlly);
        bait.Emit(in worldHitAlly, sink);

        Assert.Single(sink.CombatHints, h => h.Kind == CombatHintKind.TankBuster && h.ActionOrStatusId == 17639u);
        var pullGoal = Assert.Single(sink.Goals);
        Assert.Equal(GoalHintKind.PointAnchor, pullGoal.Kind);
        Assert.False(pullGoal.IsMandatory);
        // 建议点对应激光方向不得再扫到 allyInBeam 或 allySafeSide。
        var newForward = MechanicsMath.DirectionFromFacing(MechanicsMath.FacingBetween(boss.PosXZ, pullGoal.TargetXZ));
        var d1 = allyInBeam.PosXZ - boss.PosXZ;
        var perp1 = MathF.Abs((d1.X * newForward.Y) - (d1.Y * newForward.X));
        Assert.True(Vector2.Dot(d1, newForward) < 0f || perp1 > 3.5f);

        // 4b. 若激光方向上无队友，绝不发射多余移动目标。
        sink.Clear();
        var selfSafeAngle = self with { PositionYalms = new Vector3(106f, 0f, 100f) };
        var worldClear = BuildWorld(module, 55.6f, selfSafeAngle, [selfSafeAngle, allyInBeam, allySafeSide], [boss, selfSafeAngle, allyInBeam, allySafeSide], boss);
        bait.Emit(in worldClear, sink);
        Assert.Empty(sink.Goals);

        // 4c. 真实激光结算 ActionEffect(17639) 到达后立即清空（17636 不会误清）。
        bait.OnCastFinished(in boss, new ActorCastInfo { ActionId = 17636u }, nowSec: 55.65f);
        sink.Clear();
        bait.Emit(in worldClear, sink);
        Assert.Single(sink.CombatHints);

        bait.OnEventCast(in boss, new ActorCastInfo { ActionId = 17639u, TargetEntityId = SelfId }, nowSec: 55.70f);
        sink.Clear();
        bait.Emit(in worldClear, sink);
        Assert.Empty(sink.CombatHints);
    }

    // ── 5. Voidzone 防越界 (0,0) 污染、同点去重与 EObj 接管清理 ──

    [Fact]
    public void VoidzoneRejectsOutOfArenaZeroDropDeduplicatesDropsAndSupersedesDropWithEntityZone()
    {
        var module = new TestRectModule(ArenaBoundsSpec.Rect(new Vector2(100f, 100f), 19.5f, 19.5f));
        var vz = new VoidzoneComponent(module, radiusYalms: 5f, entityDataId: 2010656u, dropActionId: 17640u, despawnEventState: 7);
        var boss = new EncounterActor { EntityId = BossId, PositionYalms = new Vector3(100f, 0f, 100f), IsHostile = true };
        var self = new EncounterActor { EntityId = SelfId, PositionYalms = new Vector3(100f, 0f, 105f), PartySlot = 0 };

        // 5a. (100,100) 场地上收到 (0,0) 污染坐标：必须拒绝，不生成幽灵毒池。
        vz.OnEventCast(in boss, new ActorCastInfo { ActionId = 17640u, HasLocation = true, LocationXZ = Vector2.Zero }, nowSec: 32.9f);
        Assert.Equal(0, vz.ZoneCount);

        // 5b. 场内有效落点 + 同点重复投放：去重保持 1 个。
        vz.OnEventCast(in boss, new ActorCastInfo { ActionId = 17640u, HasLocation = true, LocationXZ = new Vector2(106f, 102f) }, nowSec: 33.0f);
        vz.OnEventCast(in boss, new ActorCastInfo { ActionId = 17640u, HasLocation = true, LocationXZ = new Vector2(106.1f, 102.1f) }, nowSec: 33.0f);
        Assert.Equal(1, vz.ZoneCount);

        // 5c. 真实 EObj 2010656 生成后接管并清理同位置旧投放区，总数仍为 1（不双建）。
        var eobj = new EncounterActor
        {
            EntityId = 0xE000_0000UL,
            DataId = 2010656u,
            PositionYalms = new Vector3(106.2f, 0f, 102.0f),
            EventState = 0
        };
        vz.Update(BuildWorld(module, 33.1f, self, [self], [boss, eobj], boss));
        Assert.Equal(1, vz.ZoneCount);

        // 5d. EObj 以 EventState=7 消失后彻底归零（无残留 30s 假投放池）。
        var eobjDespawn = eobj with { EventState = 7 };
        vz.Update(BuildWorld(module, 59.6f, self, [self], [boss, eobjDespawn], boss));
        Assert.Equal(0, vz.ZoneCount);
    }
}
