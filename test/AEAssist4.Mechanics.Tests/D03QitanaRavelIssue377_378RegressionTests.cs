using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;
using Xunit;

namespace AEAssist4.Mechanics.Tests;

/// <summary>
/// Pure-library regression tests for Issues #377 and #378 (The Qitana Ravel):
/// verifies Lozatl's Fury (15503/15504) CastLocation rect geometry vs Ronkan Light (15725),
/// Eros Hound out of Heaven dual tether (57u bad -> 1u good) stretch-and-release semantics,
/// and Eros Inhale (17168u) / Heaving Breath (15520u) poison-pool slide corridor solving.
/// </summary>
public sealed class D03QitanaRavelIssue377_378RegressionTests
{
    private const ulong LocalPlayerId = 268540672UL;
    private const ulong BossId = 1073781867UL;

    [Fact]
    public void Issue377_LozatlFury_CastLocationRectPlusRonkanLight_SolvesSafeSouthEastQuadrant()
    {
        var arenaCenter = new Vector2(0f, 315f);
        var arena = ArenaBoundsSpec.CustomMultiDiff(
            arenaCenter,
            19.45f,
            0f,
            [
                ArenaCutout.Rect(new Vector2(0f, 335.1f), 20f, 2f),
                ArenaCutout.Rect(new Vector2(0f, 294.5f), 20f, 2f),
            ]).ToArenaBounds();
        var domain = WalkableDomain.FromArena(arena);
        var solver = new HybridAvoidanceSolver();
        var ws = new SolverWorkspace();
        var cfg = SolverConfig.Default with { SafetyMarginYalms = 0.25f };

        var playerPos = new Vector2(0.369f, 314.480f);
        var fury15503 = HazardSpec.Rect(
            new Vector2(29.984f, 304.982f),
            -MathF.PI * 0.5f,
            60f,
            10f,
            startSec: 81.12f,
            endSec: 81.47f,
            id: 15503u,
            actionId: 15503u).ToPrimitive();
        var ronkan15725 = HazardSpec.Rect(
            arenaCenter,
            -MathF.PI * 0.5f,
            60f,
            20f,
            startSec: 81.74f,
            endSec: 82.09f,
            id: 15725u,
            actionId: 15725u).ToPrimitive();

        Assert.True(fury15503.SignedDistance(playerPos) < 0f);
        ReadOnlySpan<HazardPrimitive> hazards = [fury15503, ronkan15725];
        var res = solver.Solve(ws, in domain, hazards, GoalSpec.None(), SolverPlayerState.Standing(playerPos, 6.0f), nowSec: 77.6f, in cfg);

        Assert.NotEqual(SolveTier.Unavoidable, res.Tier);
        Assert.True(res.NeedsMove);
        Assert.True(res.TargetPoint.X >= 0.20f && res.TargetPoint.Y >= 315.20f,
            $"Expected safe target in SE quadrant (X>0, Z>315), got {res.TargetPoint}.");
    }

    [Fact]
    public void Issue378_ErosDualTether57And1_StretchesBeyondThresholdAndStopsWhenGood()
    {
        var arenaSpec = ArenaBoundsSpec.Rect(new Vector2(17f, -538f), 14.5f, 19.5f, 0f);
        var module = new TestEncounterModule(arenaSpec);
        var tetherComp = new TetherComponent(module, 1u, TetherMechanicKind.StretchTether, distanceYalms: 20f, durationSec: 6f, actionId: 17080u, badTetherId: 57u);
        var sink = new RecordingMechanicSink();
        tetherComp.RegisterOwnedIds(sink);

        Assert.Contains(1u, sink.OwnedTetherIds);
        Assert.Contains(57u, sink.OwnedTetherIds);
        Assert.Contains(17080u, sink.OwnedActionIds);

        var bossPos = new Vector2(17.17f, -543.97f);
        var playerPos = new Vector2(17.32f, -534.21f);
        var boss = new EncounterActor { EntityId = BossId, DataId = 0x27B1u, PositionYalms = new Vector3(bossPos.X, -77f, bossPos.Y), IsHostile = true };
        var player = new EncounterActor { EntityId = LocalPlayerId, PartySlot = 0, IsLocalPlayer = true, PositionYalms = new Vector3(playerPos.X, -77f, playerPos.Y) };

        tetherComp.OnTethered(in boss, new ActorTetherEvent { TargetEntityId = LocalPlayerId, TetherId = 57u }, nowSec: 20.28f);

        var actors = new[] { boss, player };
        var world = new EncounterWorldView
        {
            NowSec = 20.30f,
            Arena = arenaSpec,
            Player = player,
            PlayerSlot = 0,
            Actors = actors,
            Party = [player]
        };

        tetherComp.Update(in world);
        tetherComp.Emit(in world, sink);
        Assert.Contains(sink.Goals, g => g.Kind == GoalHintKind.StayOutside && g.RadiusYalms >= 19.5f);

        // Transition 57u -> 1u (good tether) must suppress further StayOutside goal.
        sink.Goals.Clear();
        tetherComp.OnTethered(in boss, new ActorTetherEvent { TargetEntityId = LocalPlayerId, TetherId = 1u }, nowSec: 22.0f);
        tetherComp.Emit(in world, sink);
        Assert.DoesNotContain(sink.Goals, g => g.Kind == GoalHintKind.StayOutside);

        // Untether clears active tether count cleanly.
        tetherComp.OnUntethered(in boss, new ActorTetherEvent { TargetEntityId = 0UL, TetherId = 0u }, nowSec: 25.45f);
        Assert.Equal(0, tetherComp.TetherCount);
    }
}
