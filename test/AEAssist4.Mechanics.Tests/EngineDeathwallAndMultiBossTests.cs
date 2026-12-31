using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;
using Xunit;

namespace AEAssist4.Mechanics.Tests;

/// <summary>Issue #400 引擎层核心回归测试：同心多阶段防误切、环境源场边 DoT 自学习与无界学习墙紧急返场。</summary>
[Collection(AllocationMeasurementCollection.Name)]
public sealed class EngineDeathwallAndMultiBossTests
{
    private static readonly Vector2 Center = new(100f, 100f);
    private const ulong SelfId = 0x1000_0001UL;
    private const ulong BossId = 0x4000_0001UL;
    private const ulong AddId = 0x4000_0002UL;

    private sealed class StubStageModule : EncounterModule
    {
        public StubStageModule(ArenaBoundsSpec bounds) : base(bounds) { }
        public bool CompleteNow { get; set; }
        public override bool IsEncounterComplete(in EncounterWorldView world) => CompleteNow;
    }

    private sealed class ConcentricOptOutMultiBossScript : MultiBossEncounterScript
    {
        public StubStageModule StageBig { get; } = new(ArenaBoundsSpec.Circle(Center, 24.5f));
        public StubStageModule StageSmall { get; } = new(ArenaBoundsSpec.Circle(Center, 16.014f));

        public override string DutyKey => "synth_carnivale_optout";
        public override uint TerritoryId => 796u;
        protected override bool AllowPositionStageFallback => false;

        public ConcentricOptOutMultiBossScript()
        {
            RegisterBoss(StageBig, 0x2CF8u);
            RegisterBoss(StageSmall, 0x26F9u);
        }
    }

    private sealed class ConcentricDefaultFallbackScript : MultiBossEncounterScript
    {
        public StubStageModule StageA { get; } = new(ArenaBoundsSpec.Circle(Center, 24.5f));
        public StubStageModule StageB { get; } = new(ArenaBoundsSpec.Circle(Center, 16.014f));
        public StubStageModule StageUnique { get; } = new(ArenaBoundsSpec.Circle(new Vector2(200f, 200f), 15f));

        public override string DutyKey => "synth_carnivale_default";
        public override uint TerritoryId => 796u;

        public ConcentricDefaultFallbackScript()
        {
            RegisterBoss(StageA, 0x2CF8u);
            RegisterBoss(StageB, 0x26F9u);
            RegisterBoss(StageUnique, 0x2700u);
        }
    }

    [Fact]
    public void MultiBoss_AllowPositionStageFallbackFalse_SwitchesStrictlyByBossDataId()
    {
        var script = new ConcentricOptOutMultiBossScript();

        // 无存活首领时站在同心 (100,100) 不得误激活 StageBig。
        var noBossFrame = new CombatFrame
        {
            Player = new PlayerSnapshot { ObjectId = SelfId, PositionYalms = new Vector3(100f, 2f, 108f), InCombat = false },
        };
        Assert.Null(script.SyncActiveBoss(in noBossFrame));
        Assert.Equal(-1, script.ActiveBossIndex);

        // Stage15 首领 0x26F9 刷新 -> 精确切至 StageSmall。
        var bossEntity = new EntitySnapshot
        {
            ObjectId = BossId,
            DataId = 0x26F9u,
            Category = CombatEntityCategory.Hostile,
            IsHostile = true,
            IsDead = false,
            PositionYalms = new Vector3(100f, 2f, 100f),
        };
        var withBossFrame = new CombatFrame
        {
            Player = new PlayerSnapshot { ObjectId = SelfId, PositionYalms = new Vector3(100f, 2f, 108f), InCombat = true },
            Entities = new[] { bossEntity },
        };
        Assert.Same(script.StageSmall, script.SyncActiveBoss(in withBossFrame));
        Assert.Equal(1, script.ActiveBossIndex);

        // 战斗中首领短暂消失时保留当前 StageSmall。
        var bossAwayInCombat = new CombatFrame
        {
            Player = new PlayerSnapshot { ObjectId = SelfId, PositionYalms = new Vector3(100f, 2f, 108f), InCombat = true },
        };
        Assert.Same(script.StageSmall, script.SyncActiveBoss(in bossAwayInCombat));
        Assert.Equal(1, script.ActiveBossIndex);

        // 脱战且无首领后释放阶段，不回落激活 StageBig。
        var outOfCombatNoBoss = new CombatFrame
        {
            Player = new PlayerSnapshot { ObjectId = SelfId, PositionYalms = new Vector3(100f, 2f, 108f), InCombat = false },
        };
        Assert.Null(script.SyncActiveBoss(in outOfCombatNoBoss));
        Assert.Equal(-1, script.ActiveBossIndex);
    }

    [Fact]
    public void MultiBoss_DefaultPositionFallback_SkipsAmbiguousConcentricOverlap_AllowsUniqueArena()
    {
        var script = new ConcentricDefaultFallbackScript();

        // (100, 105) 同时落入 StageA (R=24.5) 与 StageB (R=16.014)，存在歧义 -> 跳过回退。
        var ambiguousFrame = new CombatFrame
        {
            Player = new PlayerSnapshot { ObjectId = SelfId, PositionYalms = new Vector3(100f, 0f, 105f), InCombat = false },
        };
        Assert.Null(script.SyncActiveBoss(in ambiguousFrame));
        Assert.Equal(-1, script.ActiveBossIndex);

        // (200, 200) 仅命中 StageUnique -> 正常按位置激活。
        var uniqueFrame = new CombatFrame
        {
            Player = new PlayerSnapshot { ObjectId = SelfId, PositionYalms = new Vector3(200f, 0f, 200f), InCombat = false },
        };
        Assert.Same(script.StageUnique, script.SyncActiveBoss(in uniqueFrame));
        Assert.Equal(2, script.ActiveBossIndex);
    }

    private sealed class AdjacentCorridorOverlapScript : MultiBossEncounterScript
    {
        public StubStageModule CorridorA { get; } = new(ArenaBoundsSpec.Rect(new Vector2(204f, 100f), 60f, 52f));
        public StubStageModule CorridorB { get; } = new(ArenaBoundsSpec.Rect(new Vector2(194f, 28f), 50f, 45f));

        public override string DutyKey => "synth_adjacent_corridors";
        public override uint TerritoryId => 430u;

        public AdjacentCorridorOverlapScript()
        {
            RegisterBoss(CorridorA, 0x1020u);
            RegisterBoss(CorridorB, 0x101Du);
        }
    }

    [Fact]
    public void MultiBoss_DefaultPositionFallback_AllowsNonConcentricAdjacentCorridorOverlap()
    {
        var script = new AdjacentCorridorOverlapScript();

        // (228.8, 68.5) 同时落在相邻走廊 A/B 交界带，但两走廊中心相距 > 72y（非同心）-> 按注册顺序激活 CorridorA。
        var edgeFrame = new CombatFrame
        {
            Player = new PlayerSnapshot { ObjectId = SelfId, PositionYalms = new Vector3(228.8f, 0f, 68.5f), InCombat = false },
        };
        Assert.Same(script.CorridorA, script.SyncActiveBoss(in edgeFrame));
        Assert.Equal(0, script.ActiveBossIndex);
    }

    [Fact]
    public void IsBoundaryDotStatus_CoversVerifiedLuminaBoundaryDotFamilies()
    {
        // Electrocution (incl. Masked Carnivale 288u)
        Assert.True(RuntimeDeathwallLearner.IsBoundaryDotStatus(288u));
        Assert.True(RuntimeDeathwallLearner.IsBoundaryDotStatus(271u));
        Assert.True(RuntimeDeathwallLearner.IsBoundaryDotStatus(1899u));
        Assert.True(RuntimeDeathwallLearner.IsBoundaryDotStatus(2920u));
        Assert.True(RuntimeDeathwallLearner.IsBoundaryDotStatus(4504u));
        // Sibling elemental DoT families: Dropsy / Sludge / Windburn / Burns / Bleed
        Assert.True(RuntimeDeathwallLearner.IsBoundaryDotStatus(289u));
        Assert.True(RuntimeDeathwallLearner.IsBoundaryDotStatus(270u));
        Assert.True(RuntimeDeathwallLearner.IsBoundaryDotStatus(2085u));
        Assert.True(RuntimeDeathwallLearner.IsBoundaryDotStatus(3071u));
        Assert.True(RuntimeDeathwallLearner.IsBoundaryDotStatus(3072u));
        Assert.True(RuntimeDeathwallLearner.IsBoundaryDotStatus(286u));
        Assert.True(RuntimeDeathwallLearner.IsBoundaryDotStatus(3069u));
        Assert.True(RuntimeDeathwallLearner.IsBoundaryDotStatus(4503u));
        // Unrelated buffs/statuses stay false
        Assert.False(RuntimeDeathwallLearner.IsBoundaryDotStatus(50u));   // Sprint
        Assert.False(RuntimeDeathwallLearner.IsBoundaryDotStatus(348u));  // Disseminate
        Assert.False(RuntimeDeathwallLearner.IsBoundaryDotStatus(360u));  // FC Food buff
    }

    [Fact]
    public void EnvironmentElectrocution288_LearnsThroughAutoAttackAndActiveHazard_WhileEnemySourceStillGuarded()
    {
        var learner = new RuntimeDeathwallLearner();
        var unbounded = ArenaBounds.CreateUnbounded();
        var insidePos = new Vector2(102.43f, 108.017f);
        var elecPos = new Vector2(104.87f, 116.07f); // r = 16.792y (exact Issue #400 Fight #2 coordinates)

        // 1. 预热安全样本与 Boss 中心 (100,100)。
        var warm = BuildSoloFrame(1000, insidePos);
        for (var i = 0; i < 4; i++)
            learner.Observe(in warm, in unbounded, null, [], insidePos, 1.0f + i * 0.2f, true, true);
        Assert.False(learner.HasLearnedBounds);

        // 2. 小怪普攻 6497 刚刚命中 (< 0.5s 前)，且玩家仍与瞬时压舱水原语重叠 -> 环境源 288u (actorId=0) 仍必须立即学出电圈边界！
        var autoAtk = new CombatEvent(CombatEventKind.ActionEffect, AddId, 6497u, 91_800, 0, 1, SelfId) { TargetsLocalPlayer = true };
        var fAtk = BuildSoloFrame(91_800, insidePos, events: [autoAtk]);
        learner.Observe(in fAtk, in unbounded, null, [], insidePos, 91.8f, true, true);

        var envElecEv = new CombatEvent(CombatEventKind.StatusApplied, 0UL, 288u, 92_200, 0, 2, SelfId) { TargetsLocalPlayer = true };
        var envElecStatus = new StatusSnapshot(SelfId, 288u, null, 15_000L, 0);
        var overlappingBallast = HazardPrimitive.CreateCircle(elecPos, 2f, 92.0f, 93.0f);
        var fEnvDot = BuildSoloFrame(92_200, elecPos, statuses: [envElecStatus], events: [envElecEv]);

        Assert.True(learner.Observe(in fEnvDot, in unbounded, null, [overlappingBallast], elecPos, 92.2f, true, true));
        Assert.True(learner.HasLearnedBounds);
        Assert.Equal(ArenaBoundsKind.Circle, learner.LearnedBounds.Kind);
        Assert.Equal(100f, learner.LearnedBounds.Center.X, 2);
        Assert.Equal(100f, learner.LearnedBounds.Center.Y, 2);
        var expectedR = Vector2.Distance(elecPos, Center) - RuntimeDeathwallLearner.DefaultSafetyInsetYalms;
        Assert.InRange(learner.LearnedBounds.Param1, expectedR - 0.05f, expectedR + 0.05f);

        // 3. 对照：敌方实体源 DoT (actorId=BossId) 在近期敌方攻击窗口内仍被正确拦截，不误学场边墙。
        var learnerEnemy = new RuntimeDeathwallLearner();
        for (var i = 0; i < 4; i++)
            learnerEnemy.Observe(in warm, in unbounded, null, [], insidePos, 1.0f + i * 0.2f, true, true);
        learnerEnemy.Observe(in fAtk, in unbounded, null, [], insidePos, 91.8f, true, true);

        var enemyDotEv = new CombatEvent(CombatEventKind.StatusApplied, BossId, 288u, 92_200, 0, 3, SelfId) { TargetsLocalPlayer = true };
        var enemyDotStatus = new StatusSnapshot(SelfId, 288u, BossId, 15_000L, 0);
        var fEnemyDot = BuildSoloFrame(92_200, elecPos, statuses: [enemyDotStatus], events: [enemyDotEv]);
        Assert.False(learnerEnemy.Observe(in fEnemyDot, in unbounded, null, [], elecPos, 92.2f, true, true));
        Assert.False(learnerEnemy.HasLearnedBounds);
    }

    [Fact]
    public void EnvironmentDot_RetriesWhileAfflictedOutsideUnlearnedBounds_AndDoesNotShrinkOnceInside()
    {
        var learner = new RuntimeDeathwallLearner();
        var unbounded = ArenaBounds.CreateUnbounded();
        var elecStatus = new StatusSnapshot(SelfId, 288u, null, 15_000L, 0);

        // 首帧处于 r=3y (< MinLearnedRadiusYalms=5y) 获环境 DoT -> 门控拒绝，尚未学会边界。
        var fInner = BuildSoloFrame(1000, Center + new Vector2(0f, 3f), statuses: [elecStatus]);
        Assert.False(learner.Observe(in fInner, in unbounded, null, [], Center + new Vector2(0f, 3f), 1.0f, true, true));
        Assert.False(learner.HasLearnedBounds);

        // 次帧玩家仍带同一 DoT 位于 r=16.8y（无新边沿事件，但 !HasLearnedBounds）-> 重试学习成功！
        var outerPos = new Vector2(104.87f, 116.07f);
        var fOuter = BuildSoloFrame(1500, outerPos, statuses: [elecStatus]);
        Assert.True(learner.Observe(in fOuter, in unbounded, null, [], outerPos, 1.5f, true, true));
        Assert.True(learner.HasLearnedBounds);
        var learnedR = learner.LearnedBounds.Param1;

        // 冷却期后玩家已走回已学安全区内 (r=12y < learnedR) 仍带着残余 DoT -> 不得再次缩圈。
        var safeBackPos = Center + new Vector2(0f, 12f);
        var fBack = BuildSoloFrame(5000, safeBackPos, statuses: [elecStatus]);
        Assert.False(learner.Observe(in fBack, in unbounded, null, [], safeBackPos, 5.0f, true, true));
        Assert.Equal(learnedR, learner.LearnedBounds.Param1, 3);
    }

    [Fact]
    public void HybridAvoidanceSolver_UnboundedArenaWithLearnedDeathwall_UrgentlyInterruptsCastAndReturnsInside()
    {
        var learned = ArenaBounds.CreateCircle(Center, 15.99f);
        var domain = new WalkableDomain(ArenaBounds.CreateUnbounded(), null, null, learned);
        var outsidePos = new Vector2(104.87f, 116.07f); // r = 16.79y > 15.99y
        var player = SolverPlayerState.Standing(outsidePos) with
        {
            IsCasting = true,
            RemainingCastSec = 1.8f,
            SlidecastWindowActive = false,
            MoveSpeedYalmsPerSec = 6.0f,
        };

        var ws = new SolverWorkspace();
        var solver = new HybridAvoidanceSolver();
        var cfg = SolverConfig.Default with { TurretModeEnabled = true };
        var goal = GoalSpec.None();
        var res = solver.Solve(
            ws,
            in domain,
            ReadOnlySpan<HazardPrimitive>.Empty,
            in goal,
            in player,
            nowSec: 93.0f,
            in cfg);

        Assert.True(res.NeedsMove);
        Assert.True(res.MustInterruptCast);
        Assert.True(learned.ContainsPlayer(res.TargetPoint),
            $"Expected target inside learned deathwall (r<=15.49), got ({res.TargetPoint.X:F2},{res.TargetPoint.Y:F2}) r={Vector2.Distance(res.TargetPoint, Center):F2}");
    }

    private static CombatFrame BuildSoloFrame(
        long nowMs,
        Vector2 selfPos,
        StatusSnapshot[]? statuses = null,
        CombatEvent[]? events = null)
    {
        var boss = new EntitySnapshot
        {
            ObjectId = BossId,
            DataId = 0x26F9u,
            Category = CombatEntityCategory.Hostile,
            IsHostile = true,
            IsBoss = true,
            IsDead = false,
            PositionYalms = new Vector3(Center.X, 2f, Center.Y),
        };
        return new CombatFrame
        {
            Header = new CombatFrameHeader(nowMs, 796u, 1UL),
            Player = new PlayerSnapshot
            {
                ObjectId = SelfId,
                PositionYalms = new Vector3(selfPos.X, 2f, selfPos.Y),
                InCombat = true,
                IsDead = false,
            },
            Entities = new[] { boss },
            Statuses = statuses ?? [],
            Events = new CombatEventBatch(nowMs - 50L, nowMs, new EventLoss(EventLossKind.Complete, null), events ?? []),
        };
    }
}
