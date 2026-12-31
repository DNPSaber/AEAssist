using System.Numerics;
using AEAssist4.Mechanics;
using Xunit;

namespace AEAssist4.Mechanics.Tests;

/// <summary>
/// Issue #399 回归测试：验证常驻无读条顺劈与持久破洞不再使用假短寿命滚动 EndSec 诱发 SIPP 原地无限等待。
/// </summary>
public sealed class Issue399MeleeCleaveReEngageRegressionTests
{
    private const ulong PlayerId = 268566687UL;
    private const ulong TankId = 268543879UL;
    private const ulong BossId = 1073786527UL;

    private sealed class TestModule(ArenaBoundsSpec bounds) : EncounterModule(bounds)
    {
        protected override void OnInitializeComponents() { }
    }

    [Fact]
    public void PersistentCleave_UsesLongHorizonAndSolverFlanksIntoMeleeRangeWithoutWaiting()
    {
        // T1109 迦巴勒幻想图书馆老三 D053EverlivingBibliotaph 真实日志坐标。
        var arenaCenter = new Vector2(377.8f, -59.7f);
        var bossPos = new Vector2(377.432f, -59.739f);
        var playerPos = new Vector2(386.966f, -58.082f);
        var tankPos = new Vector2(382.315f, -59.983f);
        const float bossHitbox = 2.85f;
        const float playerHitbox = 0.5f;
        const float combinedHitbox = bossHitbox + playerHitbox;
        const float meleeReach = 2.40f;
        const float nowSec = 37.32f;

        var module = new TestModule(ArenaBoundsSpec.Circle(arenaCenter, 24.5f));
        var cleave = new Cleave(module, 3532u, HazardShape.Cone, 7.5f, 0.785f, activeOnlyDuringCast: false, enemyOids: [0xE84u]);

        var player = new EncounterActor
        {
            EntityId = PlayerId,
            DataId = 0u,
            PositionYalms = new Vector3(playerPos.X, 0f, playerPos.Y),
            FacingRad = -1.5f,
            IsPlayer = true,
            IsDead = false
        };
        var tank = new EncounterActor
        {
            EntityId = TankId,
            DataId = 0u,
            PositionYalms = new Vector3(tankPos.X, 0f, tankPos.Y),
            FacingRad = -1.5f,
            IsDead = false
        };
        var boss = new EncounterActor
        {
            EntityId = BossId,
            DataId = 0xE84u,
            PositionYalms = new Vector3(bossPos.X, 0f, bossPos.Y),
            FacingRad = 1.245f,
            TargetId = TankId,
            IsHostile = true,
            IsDead = false
        };
        var world = new EncounterWorldView
        {
            NowSec = nowSec,
            Player = player,
            PlayerSlot = 3,
            HasPrimaryBoss = true,
            PrimaryBoss = boss,
            Party = [tank, player],
            Actors = [boss, tank, player]
        };

        var sink = new RecordingMechanicSink();
        cleave.Emit(in world, sink);
        var spec = Assert.Single(sink.Hazards);
        Assert.True(spec.EndSec >= nowSec + 60f, $"Expected persistent cleave EndSec >= {nowSec + 60f}, got {spec.EndSec}.");

        var primitive = spec.ToPrimitive();
        var ws = new SolverWorkspace();
        var solver = new HybridAvoidanceSolver();
        var domain = WalkableDomain.FromArena(ArenaBounds.CreateCircle(arenaCenter, 24.5f));
        var combatValue = CombatValueField.CreateMelee(
            bossPos,
            combinedHitbox,
            boss.FacingRad,
            PositionalSide.Any,
            meleeReachYalms: meleeReach);
        var goal = GoalSpec.CreateMeleeTargetRing(bossPos, minRangeYalms: 1.5f, maxRangeYalms: combinedHitbox + meleeReach);
        var playerState = new SolverPlayerState
        {
            Position = playerPos,
            MoveSpeedYalmsPerSec = 6.0f
        };
        var cfg = SolverConfig.Default;
        var res = solver.Solve(
            ws,
            in domain,
            [primitive],
            HardConstraintBuffer.FromGoal(in goal),
            in combatValue,
            in playerState,
            nowSec,
            in cfg,
            ReadOnlySpan<HazardPrimitive>.Empty,
            MobilityOptionBuffer.Empty);

        Assert.True(res.NeedsMove, $"Expected melee ninja at {playerPos} outside front cleave to flank into melee range instead of freezing.");
        Assert.False(res.HasSippWait, "Expected solver not to emit a bogus SIPP wait against persistent auto-attack cleave.");
        Assert.True(
            Vector2.Distance(res.TargetPoint, bossPos) <= combinedHitbox + meleeReach + 0.05f,
            $"Expected target {res.TargetPoint} inside melee ring <= {combinedHitbox + meleeReach + 0.05f:F2}y, dist={Vector2.Distance(res.TargetPoint, bossPos):F2}y.");
        Assert.True(res.TargetMinHazardSdf >= 0f, $"Expected safe target outside cleave, got minSdf={res.TargetMinHazardSdf:F3}.");
    }

    [Fact]
    public void TileGridBrokenTileVoidzone_UsesLongHorizonWhileWarningRemainsFinite()
    {
        const float nowSec = 10.5f;
        var module = new TestModule(ArenaBoundsSpec.Rect(Vector2.Zero, 20f, 20f));
        var tileCfg = TileGridMapEffectConfig.CreateCustomCells(
            ArenaBoundsSpec.Rect(Vector2.Zero, 20f, 20f),
            [new TileGridCellDef(1, Vector2.Zero, 5f, 5f), new TileGridCellDef(2, new Vector2(10f, 0f), 5f, 5f)],
            brokenStates: [0x00020001u],
            warnStates: [0x00200010u],
            warnLeadTimeSec: 3.0f,
            applyBrokenAsCutouts: false,
            emitBrokenAsVoidzone: true,
            emitWarnAsHazard: true);
        var tileGrid = new TileGridMapEffectComponent(module, in tileCfg);
        tileGrid.OnMapEffect(new MapEffectEvent { Index = 1, State = 0x00200010u, ObservedAtSec = 10.0f });
        tileGrid.OnMapEffect(new MapEffectEvent { Index = 2, State = 0x00020001u, ObservedAtSec = 10.0f });

        var sink = new RecordingMechanicSink();
        var world = new EncounterWorldView
        {
            NowSec = nowSec,
            Player = new EncounterActor { EntityId = PlayerId, PositionYalms = new Vector3(-10f, 0f, 0f), IsPlayer = true },
            PlayerSlot = 0
        };
        tileGrid.Emit(in world, sink);
        Assert.Equal(2, sink.Hazards.Count);

        var warnHz = Assert.Single(sink.Hazards, h => h.OriginXZ == Vector2.Zero);
        var brokenHz = Assert.Single(sink.Hazards, h => h.OriginXZ == new Vector2(10f, 0f));
        Assert.InRange(warnHz.EndSec, 12.9f, 13.1f);
        Assert.True(brokenHz.EndSec >= nowSec + 60f, $"Expected persistent broken tile EndSec >= {nowSec + 60f}, got {brokenHz.EndSec}.");
    }
}
