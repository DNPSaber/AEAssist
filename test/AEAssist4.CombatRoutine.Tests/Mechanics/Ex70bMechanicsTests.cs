using System.Numerics;
using System.Text.Json;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Mechanics;

/// <summary>
/// Unit tests for Everkeep (Extreme) / Zoraal Ja (ex70b / Territory 1201 / CFC 996),
/// covering BitterWhirlwind 3-hit 5y AoE tankbuster, Duty's Edge instant cue LineStack (4 hits),
/// DrumOfVollok dual-platform knockback aiming & per-target clear, ProjectionOfTurmoil 37773/8y
/// conga-line crossing, ChasmOfVollok per-target clear & tile spread, ForgedTrack tether ownership,
/// explicit CN Lumina SimpleAoe durations, and external strategies/waymarks attachment.
/// </summary>
public sealed class Ex70bMechanicsTests : IDisposable
{
    private const uint OidBoss = 0x42B5u;
    private const uint OidProjectionTurmoil = 0x42BDu;

    private const ulong BossId = 1073745000UL;
    private const ulong HelperId = 1073745001UL;
    private const ulong MtId = 268700001UL;
    private const ulong StId = 268700002UL;
    private const ulong H1Id = 268700003UL;
    private const ulong H2Id = 268700004UL;
    private const ulong D1Id = 268700005UL;
    private const ulong D2Id = 268700006UL;
    private const ulong D3Id = 268700007UL;
    private const ulong D4Id = 268700008UL;

    private readonly TemporaryDirectory _cache = new();
    private readonly EncounterScriptLoadResult _loaded;
    private readonly EncounterModule _module;
    private readonly EcsEncounterModule _ecs;
    private readonly EncounterMechanicSink _sink = new();

    public Ex70bMechanicsTests()
    {
        var root = FindRepoRoot();
        var scriptPath = Path.Combine(root, "data", "packs", "_official", "duties", "ex70b", "scripts", "Ex70bEncounterScript.cs");
        var compiler = new EncounterScriptCompiler();
        _loaded = compiler.CompileFromFiles([scriptPath], _cache.Path);
        Assert.True(_loaded.Succeeded, $"Ex70b script compile failed: {_loaded.ErrorSummary}");
        _module = Assert.IsAssignableFrom<EncounterModule>(_loaded.Script);
        _ecs = Assert.IsAssignableFrom<EcsEncounterModule>(_module);
    }

    public void Dispose()
    {
        _loaded.Dispose();
        _cache.Dispose();
    }

    private static string FindRepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null)
        {
            if (File.Exists(Path.Combine(dir.FullName, "AEAssist4.sln")))
                return dir.FullName;
            dir = dir.Parent;
        }
        throw new DirectoryNotFoundException("Unable to locate repository root (AEAssist4.sln).");
    }

    private (DutyStrategiesDocument Strat, DutyWaymarksDocument Waymarks) AttachEx70bStrategies()
    {
        var root = FindRepoRoot();
        var stratPath = Path.Combine(root, "data", "packs", "_official", "duties", "ex70b", "strategies.json");
        var wmPath = Path.Combine(root, "data", "packs", "_official", "duties", "ex70b", "waymarks.json");
        var stratDoc = JsonSerializer.Deserialize(File.ReadAllText(stratPath), MechanicsJsonContext.Default.DutyStrategiesDocument);
        var wmDoc = JsonSerializer.Deserialize(File.ReadAllText(wmPath), MechanicsJsonContext.Default.DutyWaymarksDocument);
        Assert.NotNull(stratDoc);
        Assert.NotNull(wmDoc);
        _module.AttachExternalStrategyCatalog(new DutyStrategyCatalog(stratDoc!.Strategies), wmDoc);
        return (stratDoc, wmDoc!);
    }

    private static EncounterActor CreateBoss(ulong targetId = MtId, Vector2? posXZ = null)
    {
        var p = posXZ ?? new Vector2(100f, 95f);
        return new EncounterActor
        {
            EntityId = BossId,
            DataId = OidBoss,
            IsHostile = true,
            TargetId = targetId,
            PositionYalms = new Vector3(p.X, 0f, p.Y)
        };
    }

    private static EncounterActor[] BuildParty(
        Vector2? mtPos = null,
        Vector2? stPos = null,
        Vector2? h1Pos = null,
        Vector2? h2Pos = null,
        Vector2? d1Pos = null,
        Vector2? d2Pos = null,
        Vector2? d3Pos = null,
        Vector2? d4Pos = null,
        int localIdx = 4)
    {
        var mt = mtPos ?? new Vector2(100f, 94f);
        var st = stPos ?? new Vector2(102f, 94f);
        var h1 = h1Pos ?? new Vector2(96f, 102f);
        var h2 = h2Pos ?? new Vector2(104f, 102f);
        var d1 = d1Pos ?? new Vector2(98f, 100f);
        var d2 = d2Pos ?? new Vector2(102f, 100f);
        var d3 = d3Pos ?? new Vector2(94f, 104f);
        var d4 = d4Pos ?? new Vector2(106f, 104f);

        return
        [
            new EncounterActor { EntityId = MtId, IsPlayer = true, IsLocalPlayer = localIdx == 0, PartySlot = 0, PartyPosition = PartyPosition.MT, Role = JobRole.Tank, PositionYalms = new Vector3(mt.X, 0f, mt.Y) },
            new EncounterActor { EntityId = StId, IsPlayer = true, IsLocalPlayer = localIdx == 1, PartySlot = 1, PartyPosition = PartyPosition.ST, Role = JobRole.Tank, PositionYalms = new Vector3(st.X, 0f, st.Y) },
            new EncounterActor { EntityId = H1Id, IsPlayer = true, IsLocalPlayer = localIdx == 2, PartySlot = 2, PartyPosition = PartyPosition.H1, Role = JobRole.Healer, PositionYalms = new Vector3(h1.X, 0f, h1.Y) },
            new EncounterActor { EntityId = H2Id, IsPlayer = true, IsLocalPlayer = localIdx == 3, PartySlot = 3, PartyPosition = PartyPosition.H2, Role = JobRole.Healer, PositionYalms = new Vector3(h2.X, 0f, h2.Y) },
            new EncounterActor { EntityId = D1Id, IsPlayer = true, IsLocalPlayer = localIdx == 4, PartySlot = 4, PartyPosition = PartyPosition.D1, Role = JobRole.MeleeDps, PositionYalms = new Vector3(d1.X, 0f, d1.Y) },
            new EncounterActor { EntityId = D2Id, IsPlayer = true, IsLocalPlayer = localIdx == 5, PartySlot = 5, PartyPosition = PartyPosition.D2, Role = JobRole.MeleeDps, PositionYalms = new Vector3(d2.X, 0f, d2.Y) },
            new EncounterActor { EntityId = D3Id, IsPlayer = true, IsLocalPlayer = localIdx == 6, PartySlot = 6, PartyPosition = PartyPosition.D3, Role = JobRole.RangedDps, PositionYalms = new Vector3(d3.X, 0f, d3.Y) },
            new EncounterActor { EntityId = D4Id, IsPlayer = true, IsLocalPlayer = localIdx == 7, PartySlot = 7, PartyPosition = PartyPosition.D4, Role = JobRole.MagicDps, PositionYalms = new Vector3(d4.X, 0f, d4.Y) }
        ];
    }

    private void StepFrame(EncounterActor boss, EncounterActor[] party, int selfIdx, float nowSec, EncounterActor[]? extraActors = null)
    {
        EncounterActor[] actors = extraActors is null
            ? [boss, .. party]
            : [boss, .. party, .. extraActors];
        var view = new EncounterWorldView
        {
            NowSec = nowSec,
            Player = party[selfIdx],
            PlayerSlot = party[selfIdx].PartySlot,
            PrimaryBoss = boss,
            HasPrimaryBoss = true,
            Party = party,
            Actors = actors,
            Statuses = [],
            Arena = _module.CurrentBounds,
            RunState = _module.RunState
        };
        _module.Update(in view);
        _sink.BeginFrame(nowSec);
        _module.Emit(in view, _sink);
    }

    private int FindHazardByActionId(uint actionId)
    {
        for (var i = 0; i < _sink.Hazards.Length; i++)
        {
            if (_sink.HazardMeta[i].ActionId == actionId)
                return i;
        }
        return -1;
    }

    private static bool Contains(ReadOnlySpan<uint> span, uint value)
    {
        for (var i = 0; i < span.Length; i++)
        {
            if (span[i] == value)
                return true;
        }
        return false;
    }

    [Fact]
    public void BitterWhirlwind_OwnsIcon343_Emits5yCircleAcrossAll3Hits_AndTracksTankSwap()
    {
        _module.ResetRun();
        var boss = CreateBoss(targetId: MtId);
        var party = BuildParty(mtPos: new Vector2(96f, 94f), stPos: new Vector2(104f, 94f), d1Pos: new Vector2(100f, 102f));

        // Icon 343u + 39230u cast start on MT
        _module.DispatchEventIcon(in party[0], 343u, MtId, 20f);
        _module.DispatchCastStarted(in boss, new ActorCastInfo { ActionId = 39230u, TargetEntityId = MtId, StartSec = 20f, EndSec = 25f }, 20f);

        // Non-target D1 sees 5y circle AoE hazard around MT + Icon 343u / 39229/39230/39232 owned
        StepFrame(boss, party, selfIdx: 4, nowSec: 21f);
        Assert.True(Contains(_sink.EngineOwnedHeadmarkerIds, 343u));
        Assert.True(Contains(_sink.EngineOwnedActionIds, 39229u));
        Assert.True(Contains(_sink.EngineOwnedActionIds, 39230u));
        Assert.True(Contains(_sink.EngineOwnedActionIds, 39232u));

        var idx1 = FindHazardByActionId(39230u);
        Assert.True(idx1 >= 0);
        Assert.Equal(HazardKind.Circle, _sink.Hazards[idx1].Kind);
        Assert.Equal(5f, _sink.Hazards[idx1].Param1);
        Assert.Equal(new Vector2(96f, 94f), _sink.Hazards[idx1].Origin);
        Assert.Equal(HazardCertainty.DeterministicStatic, _sink.Hazards[idx1].Certainty);
        Assert.True(_sink.Hazards[idx1].StartSec >= _sink.Hazards[idx1].EndSec - 0.36f);

        // MT sees TankBuster hint and no self-hazard
        StepFrame(boss, party, selfIdx: 0, nowSec: 21f);
        Assert.True(FindHazardByActionId(39230u) < 0);
        Assert.True(_sink.NextTankBusterInSec > 0f);
        Assert.True((_sink.TankBusterPlayersMask & (1 << 0)) != 0);

        // Hit 1 resolves (39230u), boss swaps to ST -> 5y hazard MUST persist for hits 2 and 3 centered on ST!
        _module.DispatchEventCast(in boss, new ActorCastInfo { ActionId = 39230u, TargetEntityId = MtId }, 25.0f);
        var bossSwapped = CreateBoss(targetId: StId);
        StepFrame(bossSwapped, party, selfIdx: 4, nowSec: 25.2f);
        var idx2 = FindHazardByActionId(39232u);
        Assert.True(idx2 >= 0, "5y tankbuster hazard disappeared after hit 1 before 39232u hits 2-3.");
        Assert.Equal(new Vector2(104f, 94f), _sink.Hazards[idx2].Origin);

        // Hit 2 resolves (39232u) -> still active for hit 3
        _module.DispatchEventCast(in bossSwapped, new ActorCastInfo { ActionId = 39232u, TargetEntityId = StId }, 26.6f);
        StepFrame(bossSwapped, party, selfIdx: 4, nowSec: 26.8f);
        Assert.True(FindHazardByActionId(39232u) >= 0, "5y tankbuster hazard disappeared after hit 2 before hit 3.");

        // Hit 3 resolves (39232u) -> clears cleanly
        _module.DispatchEventCast(in bossSwapped, new ActorCastInfo { ActionId = 39232u, TargetEntityId = StId }, 28.2f);
        StepFrame(bossSwapped, party, selfIdx: 4, nowSec: 28.3f);
        Assert.True(FindHazardByActionId(39232u) < 0);
    }

    [Fact]
    public void DutysEdge_Instant35567CueActivatesLineStack_AndPersistsAcrossAll4Hits()
    {
        _module.ResetRun();
        var boss = CreateBoss();
        var party = BuildParty(h1Pos: new Vector2(100f, 108f), d1Pos: new Vector2(96f, 100f));

        // 35567u is cast=0.0s (instant OnEventCast only, never OnCastStarted).
        _module.DispatchEventCast(in boss, new ActorCastInfo { ActionId = 35567u, TargetEntityId = H1Id }, 50.0f);
        StepFrame(boss, party, selfIdx: 4, nowSec: 50.2f);

        Assert.True(Contains(_sink.EngineOwnedActionIds, 35567u));
        Assert.True(Contains(_sink.EngineOwnedActionIds, 38055u));
        Assert.True(_sink.HasGoal, "LineStackComponent failed to activate on instant 35567u EventCast.");
        Assert.Equal(H1Id, _sink.Goal.TargetEntityId);

        // Hits 1, 2, 3 of 38055u must keep the 4-hit line stack alive.
        for (var hit = 1; hit <= 3; hit++)
        {
            _module.DispatchEventCast(in boss, new ActorCastInfo { ActionId = 38055u, TargetEntityId = H1Id }, 55.3f + hit * 1.0f);
            StepFrame(boss, party, selfIdx: 4, nowSec: 55.4f + hit * 1.0f);
            Assert.True(_sink.HasGoal, $"Duty's Edge line stack cleared prematurely after hit {hit}/4.");
        }

        // Hit 4 clears the line stack.
        _module.DispatchEventCast(in boss, new ActorCastInfo { ActionId = 38055u, TargetEntityId = H1Id }, 59.3f);
        StepFrame(boss, party, selfIdx: 4, nowSec: 59.4f);
        Assert.False(_sink.HasGoal);
    }

    [Fact]
    public void DrumOfVollok_AimsPartnerOnPlatformSideVector_ClearsPerTarget_AndRespectsStrategyPairs()
    {
        _module.ResetRun();
        AttachEx70bStrategies();
        _ecs.ApplyStrategy(new DutyStrategySelection { StrategyId = "default" });

        var boss = CreateBoss();
        var secondCenter = new Vector2(121.2132f, 78.7868f);
        _module.DispatchMapEffect(new MapEffectEvent { Index = 0x0B, State = 0x00800040u, ObservedAtSec = 90f });

        var mtPos = new Vector2(100f, 100f);
        var expectedDir = Vector2.Normalize(secondCenter - mtPos);
        var expectedAim = mtPos + expectedDir * 2.2f;

        var party = BuildParty(
            mtPos: mtPos,
            stPos: new Vector2(98f, 102f),
            h1Pos: new Vector2(96f, 100f),
            h2Pos: new Vector2(102f, 102f),
            d1Pos: expectedAim);

        _module.DispatchEventIcon(in party[0], 539u, MtId, 100f);
        _module.DispatchEventIcon(in party[1], 539u, StId, 100f);
        _module.DispatchEventIcon(in party[2], 539u, H1Id, 100f);
        _module.DispatchEventIcon(in party[3], 539u, H2Id, 100f);

        StepFrame(boss, party, selfIdx: 4, nowSec: 101f);
        Assert.Equal(1, _sink.SlotAssignments.Length);
        var spec = _sink.SlotAssignments[0];
        Assert.Equal(37775u, spec.RuleId);
        Assert.Equal(4, spec.SlotCount);

        // Slot 0 (MT) anchor MUST be offset ~2.2y toward the second platform, NOT at MT center.
        var slot0 = spec.Slots[0];
        Assert.True(Vector2.Distance(slot0.AnchorXZ, expectedAim) < 0.05f,
            $"Expected platform-side aim {expectedAim}, got {slot0.AnchorXZ}.");
        Assert.True((slot0.AllowedPositions & PartyPositionMask.D1) != PartyPositionMask.None);

        // When D1 stands at the aim spot inside 4y of MT, 25y immune-ignoring radial KB is emitted.
        Assert.True(_sink.NextKnockbackInSec > 0f);

        // 1st 37775u EventCast for MT MUST clear only MT; the remaining 3 stacks MUST persist.
        _module.DispatchEventCast(in boss, new ActorCastInfo { ActionId = 37775u, TargetEntityId = MtId }, 108.0f);
        StepFrame(boss, party, selfIdx: 4, nowSec: 108.05f);
        Assert.Equal(1, _sink.SlotAssignments.Length);
        Assert.Equal(3, _sink.SlotAssignments[0].SlotCount);

        // Game8 strategy (drum.pairs = clock_adjacent) pairs MT with D3 instead of D1.
        _module.ResetRun();
        _ecs.ApplyStrategy(new DutyStrategySelection { StrategyId = "game8" });
        _module.DispatchMapEffect(new MapEffectEvent { Index = 0x0B, State = 0x00800040u, ObservedAtSec = 190f });
        _module.DispatchEventIcon(in party[0], 539u, MtId, 200f);
        _module.DispatchEventIcon(in party[1], 539u, StId, 200f);
        _module.DispatchEventIcon(in party[2], 539u, H1Id, 200f);
        _module.DispatchEventIcon(in party[3], 539u, H2Id, 200f);
        StepFrame(boss, party, selfIdx: 6, nowSec: 201f);
        var game8MtSlot = _sink.SlotAssignments[0].Slots[0];
        Assert.True((game8MtSlot.AllowedPositions & PartyPositionMask.D3) != PartyPositionMask.None);
        Assert.True((game8MtSlot.AllowedPositions & PartyPositionMask.D1) == PartyPositionMask.None);
    }

    [Fact]
    public void ProjectionOfTurmoil_Uses37773And8yRadius_AndGuidesLeadCarrierAcrossLine()
    {
        _module.ResetRun();
        AttachEx70bStrategies();
        _ecs.ApplyStrategy(new DutyStrategySelection { StrategyId = "default" });

        var boss = CreateBoss();
        var party = BuildParty(
            mtPos: new Vector2(100f, 101f), // south of line at Z=96
            d1Pos: new Vector2(100f, 109f),
            h1Pos: new Vector2(102f, 101f));
        var turmoilLine = new EncounterActor
        {
            EntityId = 1073745100UL,
            DataId = OidProjectionTurmoil,
            PositionYalms = new Vector3(100f, 0f, 96f)
        };

        // Both MT (rank 0) and D1 (rank 2) hold SidProjection (4047u).
        _module.DispatchStatusGain(in party[0], new ActorStatusEvent { StatusId = 4047u, RemainingSec = 15f }, 150f);
        _module.DispatchStatusGain(in party[4], new ActorStatusEvent { StatusId = 4047u, RemainingSec = 15f }, 150f);

        // Lead carrier (MT) MUST be guided across Z=96 (to Z < 96) and see 8y 37773u hazard on D1.
        StepFrame(boss, party, selfIdx: 0, nowSec: 151f, extraActors: [turmoilLine]);
        Assert.True(_sink.HasGoal, "Lead turmoil carrier was not guided to cross OidProjectionTurmoil line.");
        Assert.Equal(GoalHintKind.PointAnchor, _sink.LastGoalHintKind);
        Assert.True(_sink.Goal.TargetPosition.Y < 96f, $"Expected target across north of line Z=96, got {_sink.Goal.TargetPosition}.");
        var hazIdx = FindHazardByActionId(37773u);
        Assert.True(hazIdx >= 0, "Expected MightOfVollok (37773u) carrier hazard, not BurningChains (37781u).");
        Assert.Equal(8f, _sink.Hazards[hazIdx].Param1);
        Assert.True(FindHazardByActionId(37781u) < 0);

        // Non-lead carrier (D1) waits with 8y 37773u hazard on MT and no cross-line goal yet.
        StepFrame(boss, party, selfIdx: 4, nowSec: 151f, extraActors: [turmoilLine]);
        Assert.False(_sink.HasGoal);
        Assert.True(FindHazardByActionId(37773u) >= 0);

        // Non-carrier (H1) stacks on lead carrier (MT).
        StepFrame(boss, party, selfIdx: 2, nowSec: 151f, extraActors: [turmoilLine]);
        Assert.True(_sink.HasGoal);
        Assert.Equal(GoalHintKind.StackOnAlly, _sink.LastGoalHintKind);
        Assert.Equal(MtId, _sink.Goal.TargetEntityId);

        // Under cn_moogle (H1 priority rank 0 < MT rank 1), if H1 also has SidProjection, H1 becomes lead carrier.
        _ecs.ApplyStrategy(new DutyStrategySelection { StrategyId = "cn_moogle" });
        _module.DispatchStatusGain(in party[2], new ActorStatusEvent { StatusId = 4047u, RemainingSec = 15f }, 151.5f);
        StepFrame(boss, party, selfIdx: 2, nowSec: 152f, extraActors: [turmoilLine]);
        Assert.True(_sink.HasGoal);
        Assert.Equal(GoalHintKind.PointAnchor, _sink.LastGoalHintKind);
        Assert.True(_sink.Goal.TargetPosition.Y < 96f);
    }

    [Fact]
    public void ChasmOfVollok_ClearsPerTarget_EmitsTileSpreadGuidance_AndDelayedStartSec()
    {
        _module.ResetRun();
        AttachEx70bStrategies();
        _ecs.ApplyStrategy(new DutyStrategySelection { StrategyId = "default" });

        var boss = CreateBoss();
        var party = BuildParty(
            mtPos: new Vector2(100f, 94f),
            h1Pos: new Vector2(94f, 100f),
            d1Pos: new Vector2(100f, 100f));

        _module.DispatchEventIcon(in party[0], 185u, MtId, 120f);
        _module.DispatchEventIcon(in party[2], 185u, H1Id, 120f);
        _module.DispatchEventIcon(in party[4], 185u, D1Id, 120f);

        StepFrame(boss, party, selfIdx: 4, nowSec: 121f);
        Assert.True(_sink.HasGoal, "Expected tile spread PointAnchor for player marked with ChasmOfVollok.");
        Assert.Equal(GoalHintKind.PointAnchor, _sink.LastGoalHintKind);
        var g1WestAnchor = _sink.Goal.TargetPosition;

        var chasmCountBefore = 0;
        for (var i = 0; i < _sink.Hazards.Length; i++)
        {
            if (_sink.HazardMeta[i].ActionId == 37769u)
            {
                chasmCountBefore++;
                Assert.True(_sink.Hazards[i].StartSec >= _sink.Hazards[i].EndSec - 0.36f);
            }
        }
        Assert.Equal(2, chasmCountBefore);

        // Clearing MT's 37769u MUST NOT clear H1's cell hazard!
        _module.DispatchEventCast(in boss, new ActorCastInfo { ActionId = 37769u, TargetEntityId = MtId }, 126.1f);
        StepFrame(boss, party, selfIdx: 4, nowSec: 126.15f);
        var chasmCountAfter = 0;
        for (var i = 0; i < _sink.Hazards.Length; i++)
        {
            if (_sink.HazardMeta[i].ActionId == 37769u)
                chasmCountAfter++;
        }
        Assert.Equal(1, chasmCountAfter);

        // Strategy chasm.spread = g1_east (game8) shifts D1's assigned tile across the platform.
        _ecs.ApplyStrategy(new DutyStrategySelection { StrategyId = "game8" });
        StepFrame(boss, party, selfIdx: 4, nowSec: 126.2f);
        Assert.NotEqual(g1WestAnchor, _sink.Goal.TargetPosition);
    }

    [Fact]
    public void ForgedTrack_OwnsTether86_SimpleAoeUsesExplicitLuminaDurations_AndStrategiesValidate()
    {
        _module.ResetRun();
        var (stratDoc, wmDoc) = AttachEx70bStrategies();
        Assert.Equal("ex70b", stratDoc.DutyKey);
        Assert.Equal(3, stratDoc.Strategies.Count);
        Assert.Equal(996u, wmDoc.MapId);
        Assert.Equal(3, wmDoc.Presets.Count);
        foreach (var s in stratDoc.Strategies)
            Assert.Equal(8, s.RolePriorityOrder.Distinct().Count());

        // Moogle alias resolves cleanly to cn_moogle.
        _ecs.ApplyStrategy(new DutyStrategySelection { StrategyId = "Moogle" });
        Assert.Equal("cn_moogle", _module.ActiveStrategy.StrategyId);

        var boss = CreateBoss();
        var helper = new EncounterActor { EntityId = HelperId, DataId = 9020u, IsHostile = true, PositionYalms = new Vector3(100f, 0f, 100f) };
        var party = BuildParty();

        // Trigger all 6 SimpleAoe casts with EndSec=0 so explicit CN Lumina defaultDurationSec is exercised.
        (uint Aid, float ExpectedDur)[] simpleAoes =
        [
            (37794u, 5.0f),
            (37795u, 16.0f),
            (37796u, 16.0f),
            (37793u, 7.0f),
            (37792u, 7.0f),
            (37791u, 7.3f)
        ];

        for (var i = 0; i < simpleAoes.Length; i++)
        {
            var (aid, expectedDur) = simpleAoes[i];
            var fact = _ecs.Blueprint.Actions.First(a => a.ActionId == aid);
            Assert.Equal(expectedDur, fact.DefaultDurationSec, precision: 2);

            _module.ResetRun();
            _module.DispatchCastStarted(in helper, new ActorCastInfo
            {
                ActionId = aid,
                HasLocation = true,
                LocationXZ = new Vector2(100f, 100f),
                StartSec = 10f,
                EndSec = 0f
            }, 10f);
            StepFrame(boss, party, selfIdx: 4, nowSec: 10.5f, extraActors: [helper]);

            Assert.True(Contains(_sink.EngineOwnedTetherIds, 86u), "TetherForgedTrack (86u) must be owned.");
            var idx = FindHazardByActionId(aid);
            Assert.True(idx >= 0, $"SimpleAoe {aid} did not emit hazard.");
            Assert.InRange(_sink.Hazards[idx].EndSec, 10f + expectedDur - 0.05f, 10f + expectedDur + 0.05f);
        }
    }
}
