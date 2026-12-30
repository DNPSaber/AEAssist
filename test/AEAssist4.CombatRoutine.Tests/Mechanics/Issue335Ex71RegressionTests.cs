using System.Numerics;
using System.Text.Json;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Mechanics;

/// <summary>
/// Issue #335 regression tests for Queen Eternal (Extreme) (ex71 / Territory 1243),
/// reproducing all four combat-log symptoms, the Wind-to-Earth tower phase-gate misfire,
/// GravityRay untether linger, DivideAndConquer target matching, Raidwide hints, and arena geometry.
/// </summary>
public sealed class Issue335Ex71RegressionTests
{
    private const uint OidBossP1 = 0x4677u;
    private const uint OidTwister = 0x467Cu;
    private const uint DirectorArenaUpdateId = 0x8000000Du;

    private const ulong BossId = 1073744259UL;
    private const ulong MtId = 268621309UL; // WAR (G1)
    private const ulong StId = 268606282UL; // PLD (G2)
    private const ulong H1Id = 268573672UL; // H1  (G1)
    private const ulong H2Id = 268609327UL; // SGE (G2)
    private const ulong D1Id = 268827877UL; // SAM (G1)
    private const ulong D2Id = 268573787UL; // NIN (G2)
    private const ulong D3Id = 268557189UL; // BRD (G1, local player)
    private const ulong D4Id = 268718723UL; // BLM (G2)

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

    private static EncounterScriptLoadResult LoadEx71Script(out string tempCacheDir)
    {
        tempCacheDir = Path.Combine(Path.GetTempPath(), $"ae4_ex71_i335_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempCacheDir);
        var scriptPath = Path.Combine(FindRepoRoot(), "data", "packs", "_official", "duties", "ex71", "scripts", "Ex71EncounterScript.cs");
        var compiler = new EncounterScriptCompiler();
        var loaded = compiler.CompileFromFiles([scriptPath], tempCacheDir);
        Assert.True(loaded.Succeeded, $"Ex71 script compile failed: {loaded.ErrorSummary}");
        Assert.NotNull(loaded.Script);
        return loaded;
    }

    private static (DutyStrategiesDocument Strat, DutyWaymarksDocument Waymarks) AttachEx71Strategies(EncounterModule module)
    {
        var root = FindRepoRoot();
        var stratPath = Path.Combine(root, "data", "packs", "_official", "duties", "ex71", "strategies.json");
        var wmPath = Path.Combine(root, "data", "packs", "_official", "duties", "ex71", "waymarks.json");
        var stratDoc = JsonSerializer.Deserialize(File.ReadAllText(stratPath), MechanicsJsonContext.Default.DutyStrategiesDocument);
        var wmDoc = JsonSerializer.Deserialize(File.ReadAllText(wmPath), MechanicsJsonContext.Default.DutyWaymarksDocument);
        Assert.NotNull(stratDoc);
        Assert.NotNull(wmDoc);
        module.AttachExternalStrategyCatalog(new DutyStrategyCatalog(stratDoc!.Strategies), wmDoc);
        return (stratDoc, wmDoc!);
    }

    private static void TryDeleteTempDir(string path)
    {
        try
        {
            if (Directory.Exists(path))
                Directory.Delete(path, recursive: true);
        }
        catch
        {
            // Ignore transient cleanup failure.
        }
    }

    private static EncounterActor CreateBoss(Vector2? posXZ = null)
    {
        var p = posXZ ?? new Vector2(100f, 80f);
        return new EncounterActor
        {
            EntityId = BossId,
            DataId = OidBossP1,
            IsHostile = true,
            PositionYalms = new Vector3(p.X, 0f, p.Y)
        };
    }

    private static EncounterActor[] BuildParty(
        Vector2 d3Pos,
        Vector2? mtPos = null,
        Vector2? stPos = null,
        Vector2? h1Pos = null,
        Vector2? h2Pos = null,
        Vector2? d1Pos = null,
        Vector2? d2Pos = null,
        Vector2? d4Pos = null)
    {
        var mt = mtPos ?? new Vector2(88f, 94f);
        var st = stPos ?? new Vector2(110f, 90f);
        var h1 = h1Pos ?? new Vector2(86f, 95f);
        var h2 = h2Pos ?? new Vector2(108f, 90f);
        var d1 = d1Pos ?? new Vector2(88f, 96f);
        var d2 = d2Pos ?? new Vector2(110f, 92f);
        var d4 = d4Pos ?? new Vector2(111f, 91f);
        return
        [
            new EncounterActor { EntityId = MtId, PartySlot = 0, PartyPosition = PartyPosition.MT, Role = JobRole.Tank, PositionYalms = new Vector3(mt.X, 0f, mt.Y) },
            new EncounterActor { EntityId = StId, PartySlot = 1, PartyPosition = PartyPosition.ST, Role = JobRole.Tank, PositionYalms = new Vector3(st.X, 0f, st.Y) },
            new EncounterActor { EntityId = H1Id, PartySlot = 2, PartyPosition = PartyPosition.H1, Role = JobRole.Healer, PositionYalms = new Vector3(h1.X, 0f, h1.Y) },
            new EncounterActor { EntityId = H2Id, PartySlot = 3, PartyPosition = PartyPosition.H2, Role = JobRole.Healer, PositionYalms = new Vector3(h2.X, 0f, h2.Y) },
            new EncounterActor { EntityId = D1Id, PartySlot = 4, PartyPosition = PartyPosition.D1, Role = JobRole.MeleeDps, PositionYalms = new Vector3(d1.X, 0f, d1.Y) },
            new EncounterActor { EntityId = D2Id, PartySlot = 5, PartyPosition = PartyPosition.D2, Role = JobRole.MeleeDps, PositionYalms = new Vector3(d2.X, 0f, d2.Y) },
            new EncounterActor { EntityId = D3Id, PartySlot = 6, PartyPosition = PartyPosition.D3, Role = JobRole.RangedDps, IsLocalPlayer = true, PositionYalms = new Vector3(d3Pos.X, 0f, d3Pos.Y) },
            new EncounterActor { EntityId = D4Id, PartySlot = 7, PartyPosition = PartyPosition.D4, Role = JobRole.MagicDps, PositionYalms = new Vector3(d4.X, 0f, d4.Y) }
        ];
    }

    private static EncounterWorldView BuildView(
        EncounterModule module,
        EncounterActor boss,
        EncounterActor[] party,
        float nowSec,
        EncounterActor[]? extraActors = null,
        int selfIdx = 6)
    {
        EncounterActor[] actors = extraActors is null
            ? [boss, .. party]
            : [boss, .. party, .. extraActors];
        return new EncounterWorldView
        {
            NowSec = nowSec,
            Player = party[selfIdx],
            PlayerSlot = party[selfIdx].PartySlot,
            PrimaryBoss = boss,
            HasPrimaryBoss = true,
            Party = party,
            Actors = actors,
            Statuses = [],
            Arena = module.CurrentBounds,
            RunState = module.RunState
        };
    }

    private static EncounterMechanicSink RunEmit(EncounterModule module, in EncounterWorldView view)
    {
        module.Update(in view);
        var sink = new EncounterMechanicSink();
        sink.BeginFrame(view.NowSec);
        module.Emit(in view, sink);
        return sink;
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
    public void Symptom1_AethertitheAndRetribute_GroupSideHint_FixedH1_WindupIgnored_AndBootRuleFixed()
    {
        using var loaded = LoadEx71Script(out var cacheDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var boss = CreateBoss();
            // Fight 2 00:29.378: D3 slightly east of midline at (100.13, 99.77); H2 physically closer than H1.
            var party = BuildParty(
                d3Pos: new Vector2(100.13f, 99.77f),
                h1Pos: new Vector2(88.0f, 94.0f),
                h2Pos: new Vector2(104.5f, 95.0f));

            module.DispatchCastStarted(in boss, new ActorCastInfo { ActionId = 40972u, EndSec = 15.1f }, 12.2f);
            // 0x02000100 windup must NOT spawn a cone hazard yet.
            module.DispatchMapEffect(new MapEffectEvent { Index = 0x00, State = 0x02000100u, ObservedAtSec = 15.1f });
            var windupView = BuildView(module, boss, party, 15.2f);
            var windupSink = RunEmit(module, in windupView);
            Assert.Equal(0, windupSink.Hazards.Length);
            Assert.True(Contains(windupSink.EngineOwnedActionIds, 40972u));
            Assert.True(Contains(windupSink.EngineOwnedActionIds, 40973u));
            Assert.True(Contains(windupSink.EngineOwnedActionIds, 40977u));
            Assert.True(Contains(windupSink.EngineOwnedHeadmarkerIds, 555u)); // IconAtomicRay

            // 0x08000100 center cone must emit cone hazard AND a soft G1 West side hint for D3.
            module.DispatchMapEffect(new MapEffectEvent { Index = 0x00, State = 0x08000100u, ObservedAtSec = 29.38f });
            var coneView = BuildView(module, boss, party, 29.50f);
            var coneSink = RunEmit(module, in coneView);
            Assert.True(coneSink.Hazards.Length >= 1);
            Assert.True(coneSink.HasGoal);
            Assert.Equal(GoalKind.PointAnchor, coneSink.Goal.Kind);
            Assert.True(coneSink.Goal.TargetPosition.X < 100f, $"Expected G1 West hint (X < 100), got {coneSink.Goal.TargetPosition}.");

            // After cone resolves, Retribute must bind D3 to H1 (G1), NOT the physically closer H2 (G2).
            module.DispatchEventCast(in boss, new ActorCastInfo { ActionId = 40975u }, 34.50f);
            var retView = BuildView(module, boss, party, 35.23f);
            var retSink = RunEmit(module, in retView);
            Assert.True(retSink.HasGoal);
            Assert.Equal(GoalKind.SoakCorridor, retSink.Goal.Kind);
            Assert.Equal(H1Id, retSink.Goal.TargetEntityId);

            // AbsoluteAuthority Boot stack must use RuleId 41031u, RoleBalancedPairStack, and light-party masks.
            module.DispatchEventIcon(in boss, 161u, MtId, 200.0f);
            module.DispatchEventIcon(in boss, 161u, StId, 200.0f);
            var aaParty = BuildParty(d3Pos: new Vector2(100f, 95f), mtPos: new Vector2(88f, 95f), stPos: new Vector2(112f, 95f));
            var aaView = BuildView(module, boss, aaParty, 201.0f);
            var aaSink = RunEmit(module, in aaView);
            Assert.True(aaSink.SlotAssignments.Length >= 1);
            var bootSpec = aaSink.SlotAssignments[0];
            Assert.Equal(41031u, bootSpec.RuleId);
            Assert.Equal(SlotAssignmentMode.RoleBalancedPairStack, bootSpec.Mode);
            Assert.Equal(2, bootSpec.SlotCount);
            Assert.NotEqual(PartyPositionMask.All, bootSpec.Slots[0].AllowedPositions);
            Assert.NotEqual(PartyPositionMask.All, bootSpec.Slots[1].AllowedPositions);
        }
        finally
        {
            TryDeleteTempDir(cacheDir);
        }
    }

    [Fact]
    public void Symptom2_WindTwisters_Registers326And40999_HighWeight_StableId_AndCachesPulsedTwisters()
    {
        using var loaded = LoadEx71Script(out var cacheDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var boss = CreateBoss();
            var party = BuildParty(d3Pos: new Vector2(99.42f, 92.594f));

            // Twister 18044 pulses 40999 without appearing in world.Actors snapshot (Fight 1 exact coordinates).
            var twNw = new EncounterActor { EntityId = 1073744314UL, DataId = OidTwister, PositionYalms = new Vector3(95.118f, 0f, 88.242f) };
            var twSe = new EncounterActor { EntityId = 1073744313UL, DataId = OidTwister, PositionYalms = new Vector3(105.949f, 0f, 97.097f) };
            module.DispatchEventCast(in twNw, new ActorCastInfo { ActionId = 40999u }, 78.54f);
            module.DispatchEventCast(in twSe, new ActorCastInfo { ActionId = 40999u }, 78.54f);

            var viewNoTwisterActor = BuildView(module, boss, party, 79.06f);
            var sink = RunEmit(module, in viewNoTwisterActor);
            Assert.True(Contains(sink.EngineOwnedHeadmarkerIds, 326u));
            Assert.True(Contains(sink.EngineOwnedActionIds, 40999u));

            var twisterCount = 0;
            uint nwIdFirst = 0u;
            for (var i = 0; i < sink.Hazards.Length; i++)
            {
                if (sink.HazardMeta[i].ActionId == 40999u)
                {
                    twisterCount++;
                    Assert.True(sink.Hazards[i].DangerWeight >= 4.5f, $"Twister dangerWeight must be >= 4.5f, got {sink.Hazards[i].DangerWeight}.");
                    if (Vector2.Distance(sink.Hazards[i].Origin, new Vector2(95.118f, 88.242f)) < 0.1f)
                        nwIdFirst = sink.Hazards[i].Id;
                }
            }
            Assert.Equal(2, twisterCount);
            Assert.NotEqual(0u, nwIdFirst);

            // Live actor ID must stay identical regardless of array ordering.
            var viewOrderA = BuildView(module, boss, party, 79.20f, extraActors: [twNw, twSe]);
            var sinkA = RunEmit(module, in viewOrderA);
            var viewOrderB = BuildView(module, boss, party, 79.25f, extraActors: [twSe, twNw]);
            var sinkB = RunEmit(module, in viewOrderB);
            uint idA = 0u, idB = 0u;
            for (var i = 0; i < sinkA.Hazards.Length; i++)
                if (Vector2.Distance(sinkA.Hazards[i].Origin, new Vector2(95.118f, 88.242f)) < 0.1f) idA = sinkA.Hazards[i].Id;
            for (var i = 0; i < sinkB.Hazards.Length; i++)
                if (Vector2.Distance(sinkB.Hazards[i].Origin, new Vector2(95.118f, 88.242f)) < 0.1f) idB = sinkB.Hazards[i].Id;
            Assert.Equal(idA, idB);
            Assert.Equal(nwIdFirst, idA);
        }
        finally
        {
            TryDeleteTempDir(cacheDir);
        }
    }

    [Fact]
    public void Symptom2_CriticalPhaseGate_WindLegitimateForceDoesNotSpawnEarthTowers()
    {
        using var loaded = LoadEx71Script(out var cacheDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var boss = CreateBoss();
            var party = BuildParty(d3Pos: new Vector2(95.0f, 92.5f));

            // Enter Wind phase (0x02) and cast LegitimateForce (40990).
            module.DispatchDirectorUpdate(new DirectorUpdateEvent { UpdateId = DirectorArenaUpdateId, Param1 = 0x02u, ObservedAtSec = 60.5f });
            module.DispatchCastStarted(in boss, new ActorCastInfo { ActionId = 40990u, EndSec = 86.3f }, 78.3f);
            // After cleave ends (86.8s), Wind phase MUST NOT emit Earth tower SlotAssignment (71500).
            var windAfterCleave = BuildView(module, boss, party, 86.86f);
            var windSink = RunEmit(module, in windAfterCleave);
            for (var i = 0; i < windSink.SlotAssignments.Length; i++)
                Assert.NotEqual(71500u, windSink.SlotAssignments[i].RuleId);

            // Enter Earth phase (0x04) and cast LegitimateForce (40990) -> Wave 1 towers MUST emit with G1/G2 masks.
            module.DispatchDirectorUpdate(new DirectorUpdateEvent { UpdateId = DirectorArenaUpdateId, Param1 = 0x04u, ObservedAtSec = 140.0f });
            module.DispatchCastStarted(in boss, new ActorCastInfo { ActionId = 40990u, EndSec = 148.0f }, 141.0f);
            var earthAfterCleave = BuildView(module, boss, party, 148.5f);
            var earthSink = RunEmit(module, in earthAfterCleave);
            Assert.True(earthSink.SlotAssignments.Length >= 1);
            var towerRule = earthSink.SlotAssignments[0];
            Assert.Equal(71500u, towerRule.RuleId);
            Assert.Equal(8, towerRule.SlotCount);
            for (var i = 0; i < towerRule.SlotCount; i++)
                Assert.NotEqual(PartyPositionMask.All, towerRule.Slots[i].AllowedPositions);
        }
        finally
        {
            TryDeleteTempDir(cacheDir);
        }
    }

    [Fact]
    public void Symptom3_EarthMeteor_FlyingPlayerStaysMid_TargetEntityIdResolved_AndPerPlayerClear()
    {
        using var loaded = LoadEx71Script(out var cacheDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var boss = CreateBoss();
            var party = BuildParty(d3Pos: new Vector2(100.515f, 94.986f));

            // D3 gains Gravitational Anomaly (3770) -> flying player resolves 41008 mid, NOT boulder drop on platform.
            module.DispatchStatusGain(in party[6], new ActorStatusEvent { StatusId = 3770u, RemainingSec = 20f }, 200.0f);
            // Send headmarker 559 with actor = boss and targetEntityId = D3 (Cat 34 source vs recipient contract).
            module.DispatchEventIcon(in boss, 559u, D3Id, 206.5f);

            var viewMid = BuildView(module, boss, party, 206.6f);
            var sinkMid = RunEmit(module, in viewMid);
            Assert.True(Contains(sinkMid.EngineOwnedActionIds, 41000u));
            Assert.True(Contains(sinkMid.EngineOwnedActionIds, 41002u));
            Assert.True(Contains(sinkMid.EngineOwnedActionIds, 41006u));
            Assert.True(Contains(sinkMid.EngineOwnedActionIds, 41009u));
            Assert.True(sinkMid.HasGoal);
            Assert.True(MathF.Abs(sinkMid.Goal.TargetPosition.X - 100f) < 1f, $"Flying D3 must stay mid, got {sinkMid.Goal.TargetPosition}.");
            Assert.False(sinkMid.GoalIsMandatory);

            // A single non-flying meteor drop (41007 on WAR) must NOT wipe D3's active meteor goal.
            var boulderActor = new EncounterActor { EntityId = 1073744393UL, DataId = 0x467Du, PositionYalms = new Vector3(88.73f, 0f, 95.68f) };
            module.DispatchEventCast(in boulderActor, new ActorCastInfo { ActionId = 41007u, TargetEntityId = MtId }, 207.0f);
            var partyOnPlat = BuildParty(d3Pos: new Vector2(92.0f, 94.0f));
            var viewOnPlat = BuildView(module, boss, partyOnPlat, 207.1f);
            var sinkOnPlat = RunEmit(module, in viewOnPlat);
            Assert.True(sinkOnPlat.HasGoal);
            Assert.True(sinkOnPlat.GoalIsMandatory, "Flying D3 on a side platform must get mandatory return-to-mid goal.");
            Assert.True(MathF.Abs(sinkOnPlat.Goal.TargetPosition.X - 100f) < 1f);
        }
        finally
        {
            TryDeleteTempDir(cacheDir);
        }
    }

    [Fact]
    public void Symptom4_WeightyBlow_SequentialBoulders_SelectsRow3BeforeRow4_AndCoordinateRemovalFallback()
    {
        using var loaded = LoadEx71Script(out var cacheDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var boss = CreateBoss();
            // Exact Fight 2 boulder placements (41007).
            var w1 = new EncounterActor { EntityId = 1073744395UL, DataId = 0x467Du, PositionYalms = new Vector3(89.227f, 0f, 87.448f) };
            var w2 = new EncounterActor { EntityId = 1073744387UL, DataId = 0x467Du, PositionYalms = new Vector3(94.604f, 0f, 87.269f) };
            var w3 = new EncounterActor { EntityId = 1073744385UL, DataId = 0x467Du, PositionYalms = new Vector3(95.345f, 0f, 96.217f) };
            var w4 = new EncounterActor { EntityId = 1073744393UL, DataId = 0x467Du, PositionYalms = new Vector3(88.731f, 0f, 95.677f) };
            var e3 = new EncounterActor { EntityId = 1073744391UL, DataId = 0x467Du, PositionYalms = new Vector3(110.606f, 0f, 94.206f) };
            var e4 = new EncounterActor { EntityId = 1073744399UL, DataId = 0x467Du, PositionYalms = new Vector3(105.362f, 0f, 93.326f) };

            module.DispatchEventCast(in w1, new ActorCastInfo { ActionId = 41007u, TargetEntityId = D1Id }, 212.68f);
            module.DispatchEventCast(in w2, new ActorCastInfo { ActionId = 41007u, TargetEntityId = D1Id }, 219.80f);
            module.DispatchEventCast(in w3, new ActorCastInfo { ActionId = 41007u, TargetEntityId = MtId }, 219.80f);
            module.DispatchEventCast(in w4, new ActorCastInfo { ActionId = 41007u, TargetEntityId = MtId }, 212.68f);
            module.DispatchEventCast(in e3, new ActorCastInfo { ActionId = 41007u, TargetEntityId = StId }, 219.80f);
            module.DispatchEventCast(in e4, new ActorCastInfo { ActionId = 41007u, TargetEntityId = StId }, 212.68f);

            module.DispatchCastStarted(in boss, new ActorCastInfo { ActionId = 41011u, EndSec = 226.71f }, 221.77f);
            // Break #1 by matching ID, break #2 using mismatched caster ID (tests coordinate fallback).
            module.DispatchEventCast(in w1, new ActorCastInfo { ActionId = 41010u }, 227.33f);
            var w2AltId = new EncounterActor { EntityId = 999999999UL, DataId = 0x467Du, PositionYalms = new Vector3(94.60f, 0f, 87.27f) };
            module.DispatchEventCast(in w2AltId, new ActorCastInfo { ActionId = 41010u }, 230.43f);

            // At 230.43s, player is at (95.02, 89.72): MUST shelter behind Row 3 (95.345, 96.217), NOT Row 4 (88.731, 95.677).
            var party = BuildParty(d3Pos: new Vector2(95.02f, 89.72f));
            var view = BuildView(module, boss, party, 230.50f);
            var sink = RunEmit(module, in view);

            var foundLos = false;
            for (var i = 0; i < sink.Hazards.Length; i++)
            {
                if (sink.Hazards[i].Kind == HazardKind.LineOfSight)
                {
                    foundLos = true;
                    Assert.Equal(1, sink.Hazards[i].LoSBlockerCount);
                    var bPos = sink.Hazards[i].LoSBlockers[0].CenterXZ;
                    Assert.True(Vector2.Distance(bPos, new Vector2(95.345f, 96.217f)) < 0.05f, $"Expected Row 3 boulder (95.345, 96.217), got {bPos}.");
                }
            }
            Assert.True(foundLos, "Expected active WeightyBlow LineOfSight shelter hazard.");
        }
        finally
        {
            TryDeleteTempDir(cacheDir);
        }
    }

    [Fact]
    public void BonusBugs_GravityRayUntetherLinger_DivideAndConquer_AndRaidwideHints()
    {
        using var loaded = LoadEx71Script(out var cacheDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var ecs = Assert.IsAssignableFrom<EcsEncounterModule>(module);
            var boss = CreateBoss();
            var party = BuildParty(d3Pos: new Vector2(107.4f, 100.1f));

            // 1) GravityRay untether lingers 0.5s so 41005 hit 260ms after untether stays covered.
            module.DispatchTethered(in party[4], new ActorTetherEvent { TetherId = 17u, TargetEntityId = BossId }, 192.27f);
            module.DispatchTethered(in party[5], new ActorTetherEvent { TetherId = 17u, TargetEntityId = BossId }, 192.27f);
            module.DispatchUntethered(in party[4], new ActorTetherEvent { TetherId = 17u, TargetEntityId = BossId }, 200.09f);

            var rayDuringLinger = BuildView(module, boss, party, 200.35f);
            var lingerSink = RunEmit(module, in rayDuringLinger);
            var rayCountDuring = 0;
            for (var i = 0; i < lingerSink.Hazards.Length; i++)
                if (lingerSink.HazardMeta[i].ActionId == 41005u) rayCountDuring++;
            Assert.Equal(2, rayCountDuring);

            // Non-matching 41005 cast must NOT delete D2's ray; D1's untethered ray expires after +0.5s linger (200.59s).
            module.DispatchEventCast(in boss, new ActorCastInfo { ActionId = 41005u, TargetEntityId = 123456UL }, 200.36f);
            var afterMismatch = BuildView(module, boss, party, 200.65f);
            var expiredSink = RunEmit(module, in afterMismatch);
            var rayCountAfter = 0;
            for (var i = 0; i < expiredSink.Hazards.Length; i++)
                if (expiredSink.HazardMeta[i].ActionId == 41005u) rayCountAfter++;
            Assert.Equal(1, rayCountAfter);

            // 2) DivideAndConquer matches bait target and locks target-directed facing.
            var helper = new EncounterActor { EntityId = 1073744284UL, DataId = 9020u, PositionYalms = new Vector3(100f, 0f, 80f) };
            module.DispatchEventIcon(in helper, 521u, D3Id, 123.38f);
            module.DispatchEventCast(in helper, new ActorCastInfo { ActionId = 40984u, TargetEntityId = D3Id, RotationRad = 0f }, 126.48f);
            var dacView = BuildView(module, boss, party, 126.55f);
            var dacSink = RunEmit(module, in dacView);
            var expectedFacing = MechanicsMath.FacingBetween(new Vector2(100f, 80f), party[6].PosXZ);
            var matchedDac = false;
            for (var i = 0; i < dacSink.Hazards.Length; i++)
            {
                if (dacSink.HazardMeta[i].ActionId == 30505u)
                {
                    matchedDac = true;
                    Assert.True(MathF.Abs(dacSink.Hazards[i].FacingRadians - expectedFacing) < 0.05f);
                }
            }
            Assert.True(matchedDac);

            // 3) Raidwide hints registered for 41035 and 41049.
            var has41035 = false;
            var has41049 = false;
            foreach (var hint in ecs.Blueprint.CombatHints)
            {
                if (hint.Kind == CombatHintKind.Raidwide && hint.ActionId == 41035u) has41035 = true;
                if (hint.Kind == CombatHintKind.Raidwide && hint.ActionId == 41049u) has41049 = true;
            }
            Assert.True(has41035, "Expected Raidwide hint for 41035.");
            Assert.True(has41049, "Expected Raidwide hint for 41049.");
            Assert.True(Contains(expiredSink.EngineOwnedActionIds, 41035u));
        }
        finally
        {
            TryDeleteTempDir(cacheDir);
        }
    }

    [Fact]
    public void ArenaGeometry_WindXCrossContains94047_AndEarth2SouthEdgeContains102739()
    {
        using var loaded = LoadEx71Script(out var cacheDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);

            // Wind X-cross (Fight 1 01:06.207 solid floor at (94.047, 89.47)).
            module.DispatchDirectorUpdate(new DirectorUpdateEvent { UpdateId = DirectorArenaUpdateId, Param1 = 0x02u, ObservedAtSec = 60.5f });
            var windArena = module.CurrentBounds.ToArenaBounds();
            Assert.True(windArena.ContainsRawPoint(new Vector2(94.047f, 89.47f)), "Wind 45-deg X-cross must contain solid floor (94.047, 89.47).");
            Assert.False(windArena.ContainsRawPoint(new Vector2(90.0f, 92.5f)), "Wind west recess (90.0, 92.5) must be void.");

            // Earth 1 (full square) -> Earth 2 (split platforms with relaxed south edge Z <= 103).
            module.DispatchDirectorUpdate(new DirectorUpdateEvent { UpdateId = DirectorArenaUpdateId, Param1 = 0x04u, ObservedAtSec = 150f });
            module.DispatchDirectorUpdate(new DirectorUpdateEvent { UpdateId = DirectorArenaUpdateId, Param1 = 0x04u, ObservedAtSec = 320f });
            var earthArena = module.CurrentBounds.ToArenaBounds();
            Assert.True(earthArena.ContainsRawPoint(new Vector2(88.0f, 102.739f)), "Earth2 south edge must contain (88.0, 102.739).");
            Assert.False(earthArena.ContainsRawPoint(new Vector2(100.0f, 94.0f)), "Earth2 center void (100, 94) must be outside.");
        }
        finally
        {
            TryDeleteTempDir(cacheDir);
        }
    }

    [Fact]
    public void Wave2P0_RaisedTribute_Emits80x8LineStack_SkipsSelfGoal_AndIceDartAvoidsLine()
    {
        using var loaded = LoadEx71Script(out var cacheDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var boss = CreateBoss(new Vector2(100f, 80f));
            var party = BuildParty(d3Pos: new Vector2(100f, 98f), mtPos: new Vector2(100f, 106f));

            // 1. RaisedTribute (Icon 524) on MT -> D3 must get 80x8 (halfW=4) LineStack (SoakCorridor) from boss through MT.
            module.DispatchEventIcon(in boss, 524u, MtId, 260.0f);
            var allyView = BuildView(module, boss, party, 261.0f);
            var allySink = RunEmit(module, in allyView);
            Assert.True(allySink.HasGoal);
            Assert.True(allySink.GoalIsMandatory);
            Assert.Equal(GoalKind.SoakCorridor, allySink.Goal.Kind);
            Assert.Equal(MtId, allySink.Goal.TargetEntityId);
            Assert.Equal(4f, allySink.Goal.MaxRangeYalms, precision: 2);
            Assert.Equal(80f, allySink.Goal.CorridorLengthYalms, precision: 2);
            Assert.True(Vector2.Distance(allySink.Goal.TargetPosition, boss.PosXZ) < 0.05f);

            // 2. When D3 also carries TetherIceDart (89), D3 must NOT stack in RaisedTribute and instead gets an 80x4 rect hazard to avoid it.
            module.DispatchTethered(in party[6], new ActorTetherEvent { TetherId = 89u, TargetEntityId = BossId }, 261.1f);
            var dartView = BuildView(module, boss, party, 261.5f);
            var dartSink = RunEmit(module, in dartView);
            Assert.False(dartSink.HasGoal);
            var hasRtLineHazard = false;
            for (var i = 0; i < dartSink.Hazards.Length; i++)
            {
                if (dartSink.HazardMeta[i].ActionId == 41024u && dartSink.Hazards[i].Kind == HazardKind.Rect)
                    hasRtLineHazard = true;
            }
            Assert.True(hasRtLineHazard, "IceDart carrier must get an 80x4 Rect hazard for RaisedTribute (41024).");

            // 3. When RaisedTribute targets local player (D3), must NOT emit a self-goal.
            module.DispatchEventCast(in boss, new ActorCastInfo { ActionId = 41023u, TargetEntityId = D3Id }, 262.0f);
            module.DispatchEventIcon(in boss, 524u, D3Id, 265.0f);
            var selfView = BuildView(module, boss, party, 266.0f);
            var selfSink = RunEmit(module, in selfView);
            Assert.False(selfSink.HasGoal, "RaisedTribute target must not receive a self-chasing goal.");
        }
        finally
        {
            TryDeleteTempDir(cacheDir);
        }
    }

    [Fact]
    public void Wave2P0_IceDart_TracksMultipleTargetsAndClearsPerTarget()
    {
        using var loaded = LoadEx71Script(out var cacheDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var boss = CreateBoss();
            var party = BuildParty(d3Pos: new Vector2(100f, 98f), mtPos: new Vector2(88f, 90f), stPos: new Vector2(112f, 90f));

            module.DispatchTethered(in party[0], new ActorTetherEvent { TetherId = 89u, TargetEntityId = BossId }, 250.0f);
            module.DispatchTethered(in party[1], new ActorTetherEvent { TetherId = 89u, TargetEntityId = BossId }, 250.0f);

            var bothView = BuildView(module, boss, party, 251.0f);
            var bothSink = RunEmit(module, in bothView);
            var dartHazards = 0;
            for (var i = 0; i < bothSink.Hazards.Length; i++)
            {
                if (bothSink.HazardMeta[i].ActionId == 41023u)
                    dartHazards++;
            }
            Assert.Equal(2, dartHazards);

            // Clearing MT's IceDart must NOT wipe ST's IceDart.
            module.DispatchEventCast(in boss, new ActorCastInfo { ActionId = 41023u, TargetEntityId = MtId }, 253.0f);
            var oneView = BuildView(module, boss, party, 253.2f);
            var oneSink = RunEmit(module, in oneView);
            var remaining = 0;
            ulong remainingOwner = 0UL;
            for (var i = 0; i < oneSink.Hazards.Length; i++)
            {
                if (oneSink.HazardMeta[i].ActionId == 41023u)
                {
                    remaining++;
                    remainingOwner = oneSink.Hazards[i].OwnerEntityId;
                }
            }
            Assert.Equal(1, remaining);
            Assert.Equal(StId, remainingOwner);
        }
        finally
        {
            TryDeleteTempDir(cacheDir);
        }
    }

    [Fact]
    public void Wave2P0_LawsOfIce_Simultaneous8PlayerIconsPreservesLocalPlayerFreezing()
    {
        using var loaded = LoadEx71Script(out var cacheDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var boss = CreateBoss();
            var party = BuildParty(d3Pos: new Vector2(100f, 95f));

            // Dispatch Icon 554 to local player FIRST, then 7 allies in the same frame via boss source.
            module.DispatchEventIcon(in boss, 554u, D3Id, 240.0f);
            for (var i = 0; i < party.Length; i++)
            {
                if (party[i].EntityId != D3Id)
                    module.DispatchEventIcon(in boss, 554u, party[i].EntityId, 240.0f);
            }

            var view = BuildView(module, boss, party, 240.2f);
            var sink = RunEmit(module, in view);
            Assert.Equal(WorldSpecialMode.Freezing, sink.ImminentSpecialMode);
        }
        finally
        {
            TryDeleteTempDir(cacheDir);
        }
    }

    [Fact]
    public void Wave2P0_AbsoluteAuthority_PerCastKindClear_AndMultiHeelAvoidsFlare()
    {
        using var loaded = LoadEx71Script(out var cacheDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var boss = CreateBoss();
            // Place Flare carrier H2 very close to D3, and non-Flare Heel holder D1 slightly further.
            var party = BuildParty(
                d3Pos: new Vector2(100f, 95f),
                mtPos: new Vector2(85f, 85f),
                stPos: new Vector2(110f, 96f),
                h1Pos: new Vector2(90f, 96f),
                h2Pos: new Vector2(101f, 95f),
                d1Pos: new Vector2(96f, 95f),
                d2Pos: new Vector2(108f, 98f));

            module.DispatchStatusGain(in party[0], new ActorStatusEvent { StatusId = 4186u, RemainingSec = 10f }, 360.0f); // MT Flare
            module.DispatchStatusGain(in party[3], new ActorStatusEvent { StatusId = 4186u, RemainingSec = 10f }, 360.0f); // H2 Flare
            module.DispatchStatusGain(in party[2], new ActorStatusEvent { StatusId = 4187u, RemainingSec = 10f }, 360.0f); // H1 Boot
            module.DispatchStatusGain(in party[1], new ActorStatusEvent { StatusId = 4187u, RemainingSec = 10f }, 360.0f); // ST Boot

            // First Flare resolves on MT -> H2 Flare AND both Boots (H1/ST) MUST survive!
            module.DispatchEventCast(in boss, new ActorCastInfo { ActionId = 41030u, TargetEntityId = MtId }, 365.0f);
            var afterMtFlareView = BuildView(module, boss, party, 365.2f);
            var afterMtFlareSink = RunEmit(module, in afterMtFlareView);
            var flareHazardCount = 0;
            for (var i = 0; i < afterMtFlareSink.Hazards.Length; i++)
                if (afterMtFlareSink.HazardMeta[i].ActionId == 41030u) flareHazardCount++;
            Assert.Equal(1, flareHazardCount);
            Assert.True(afterMtFlareSink.SlotAssignments.Length >= 1);
            Assert.Equal(41031u, afterMtFlareSink.SlotAssignments[0].RuleId);
            Assert.Equal(2, afterMtFlareSink.SlotAssignments[0].SlotCount);

            // First Boot resolves on H1 -> ST Boot AND H2 Flare MUST survive!
            module.DispatchEventCast(in boss, new ActorCastInfo { ActionId = 41031u, TargetEntityId = H1Id }, 365.5f);
            var afterH1BootView = BuildView(module, boss, party, 365.6f);
            var afterH1BootSink = RunEmit(module, in afterH1BootView);
            var flareStillThere = false;
            for (var i = 0; i < afterH1BootSink.Hazards.Length; i++)
                if (afterH1BootSink.HazardMeta[i].ActionId == 41030u) flareStillThere = true;
            Assert.True(flareStillThere, "Clearing one Boot must not wipe remaining Flare.");
            Assert.True(afterH1BootSink.HasGoal && afterH1BootSink.Goal.TargetEntityId == StId);

            // Clear remaining Boot, then apply Heel (4188) to both D1 and D2 while H2 still holds Flare.
            module.DispatchEventCast(in boss, new ActorCastInfo { ActionId = 41031u, TargetEntityId = StId }, 366.0f);
            module.DispatchStatusGain(in party[4], new ActorStatusEvent { StatusId = 4188u, RemainingSec = 5f }, 366.1f); // D1 Heel
            module.DispatchStatusGain(in party[5], new ActorStatusEvent { StatusId = 4188u, RemainingSec = 5f }, 366.1f); // D2 Heel
            var heelView = BuildView(module, boss, party, 366.2f);
            var heelSink = RunEmit(module, in heelView);
            Assert.True(heelSink.HasGoal);
            Assert.Equal(D1Id, heelSink.Goal.TargetEntityId);
            Assert.NotEqual(H2Id, heelSink.Goal.TargetEntityId);

            // If local player carries Flare (view as H2, selfIdx=3), must get StayOutside, NOT Heel StackOnAlly!
            var flareSelfView = BuildView(module, boss, party, 366.2f, selfIdx: 3);
            var flareSelfSink = RunEmit(module, in flareSelfView);
            Assert.True(flareSelfSink.HasGoal);
            Assert.Equal(GoalKind.StayOutside, flareSelfSink.Goal.Kind);
        }
        finally
        {
            TryDeleteTempDir(cacheDir);
        }
    }

    [Fact]
    public void Wave2P0_DivideAndConquer_PartyMemberIconSourceFallsBackToPrimaryBoss()
    {
        using var loaded = LoadEx71Script(out var cacheDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var boss = CreateBoss(new Vector2(100f, 80f));
            var party = BuildParty(d3Pos: new Vector2(110f, 95f));

            // Dispatch Icon 521 where actor is the party member (D3), NOT the boss!
            module.DispatchEventIcon(in party[6], 521u, D3Id, 120.0f);
            var view = BuildView(module, boss, party, 120.2f);
            var sink = RunEmit(module, in view);

            var expectedFacing = MechanicsMath.FacingBetween(boss.PosXZ, party[6].PosXZ);
            var foundBait = false;
            for (var i = 0; i < sink.Hazards.Length; i++)
            {
                if (sink.HazardMeta[i].ActionId == 40984u)
                {
                    foundBait = true;
                    Assert.True(Vector2.Distance(sink.Hazards[i].Origin, boss.PosXZ) < 0.05f, "Bait origin must fall back to primary boss when icon actor is a party member.");
                    Assert.True(MathF.Abs(sink.Hazards[i].FacingRadians - expectedFacing) < 0.05f);
                }
            }
            Assert.True(foundBait);
        }
        finally
        {
            TryDeleteTempDir(cacheDir);
        }
    }

    [Fact]
    public void Wave2P1_EarthTowers_BidirectionalGravityRay_IceBridgeFallback_OwnedIds_AndSimpleAoeDurations()
    {
        using var loaded = LoadEx71Script(out var cacheDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var ecs = Assert.IsAssignableFrom<EcsEncounterModule>(module);
            var boss = CreateBoss();
            var party = BuildParty(d3Pos: new Vector2(88f, 95f), d1Pos: new Vector2(110f, 92f));

            // 1. SimpleAoe explicit CN Lumina defaultDurationSec
            var dur41027 = 0f;
            var dur41046 = 0f;
            foreach (var a in ecs.Blueprint.Actions)
            {
                if (a.ActionId == 41027u) dur41027 = a.DefaultDurationSec;
                if (a.ActionId == 41046u) dur41046 = a.DefaultDurationSec;
            }
            Assert.Equal(4.0f, dur41027, precision: 2);
            Assert.Equal(5.0f, dur41046, precision: 2);

            // 2. Earth Wave 1 towers: IsSingleSoakerTowerSet=true, MinSoakers=1, MaxSoakers=1 + bidirectional GravityRay (boss->D1)
            module.DispatchDirectorUpdate(new DirectorUpdateEvent { UpdateId = DirectorArenaUpdateId, Param1 = 0x04u, ObservedAtSec = 140f });
            module.DispatchCastStarted(in boss, new ActorCastInfo { ActionId = 41000u, EndSec = 158f }, 141f);
            module.DispatchTethered(in boss, new ActorTetherEvent { TetherId = 17u, TargetEntityId = D1Id }, 142f);
            var earthView = BuildView(module, boss, party, 143f);
            var earthSink = RunEmit(module, in earthView);
            Assert.True(earthSink.SlotAssignments.Length >= 1);
            var towerSpec = earthSink.SlotAssignments[0];
            Assert.Equal(71500u, towerSpec.RuleId);
            Assert.True(towerSpec.IsSingleSoakerTowerSet);
            Assert.Equal(1, towerSpec.Slots[0].MinSoakers);
            Assert.Equal(1, towerSpec.Slots[0].MaxSoakers);
            var foundRay = false;
            for (var i = 0; i < earthSink.Hazards.Length; i++)
                if (earthSink.HazardMeta[i].ActionId == 41005u && earthSink.Hazards[i].OwnerEntityId == D1Id) foundRay = true;
            Assert.True(foundRay, "Bidirectional TetherGravityRay (boss->D1) must emit GravityRay cone targeting D1.");

            // 3. All newly registered owned IDs present
            uint[] expectedOwnedActions = [40979u, 40981u, 40983u, 40995u, 41003u, 41013u, 41021u, 41025u, 41026u, 41028u, 41042u, 41045u, 41050u];
            foreach (var aid in expectedOwnedActions)
                Assert.True(Contains(earthSink.EngineOwnedActionIds, aid), $"Expected owned ActionId {aid}.");
            Assert.True(Contains(earthSink.EngineOwnedHeadmarkerIds, 218u), "Expected owned IconProsecutionOfWar (218).");

            // 4. Ice bridge connectivity: when both West bridges (0x04/0x05) are destroyed, Rush safe spot for West player stays on West island!
            module.DispatchDirectorUpdate(new DirectorUpdateEvent { UpdateId = DirectorArenaUpdateId, Param1 = 0x08u, ObservedAtSec = 250f });
            module.DispatchMapEffect(new MapEffectEvent { Index = 0x04, State = 0x00800004u, ObservedAtSec = 251f });
            module.DispatchMapEffect(new MapEffectEvent { Index = 0x05, State = 0x00800004u, ObservedAtSec = 251f });
            var icePillar = new EncounterActor { EntityId = 5555UL, DataId = 0x467Fu, PositionYalms = new Vector3(88f, 0f, 108f) };
            module.DispatchCastStarted(in icePillar, new ActorCastInfo { ActionId = 41015u, EndSec = 262f }, 252f);
            module.DispatchTethered(in icePillar, new ActorTetherEvent { TetherId = 57u, TargetEntityId = D3Id }, 252.5f);
            var iceView = BuildView(module, boss, party, 253f, extraActors: [icePillar]);
            var iceSink = RunEmit(module, in iceView);
            Assert.True(iceSink.HasGoal);
            Assert.True(iceSink.Goal.TargetPosition.X <= 92f, $"Broken West bridges must keep West player's Rush goal on West island (X<=92), got {iceSink.Goal.TargetPosition}.");
        }
        finally
        {
            TryDeleteTempDir(cacheDir);
        }
    }

    [Fact]
    public void Wave2Strategies_Ex71StrategiesAndWaymarks_ValidSchema_AndRuntimeOptions()
    {
        using var loaded = LoadEx71Script(out var cacheDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var (stratDoc, wmDoc) = AttachEx71Strategies(module);

            Assert.Equal("ex71", stratDoc.DutyKey);
            Assert.Equal(1017u, wmDoc.MapId);
            Assert.Equal(3, stratDoc.Strategies.Count);
            Assert.Equal(3, wmDoc.Presets.Count);

            foreach (var p in stratDoc.Strategies)
            {
                Assert.Equal(8, p.RolePriorityOrder.Count);
                Assert.Equal(8, p.RolePriorityOrder.Distinct().Count());
                var preset = wmDoc.Presets.First(w => string.Equals(w.StrategyId, p.StrategyId, StringComparison.OrdinalIgnoreCase));
                Assert.Equal(1017u, preset.MapId);
                foreach (var cue in p.Choreography)
                {
                    foreach (var assign in cue.Assignments)
                    {
                        if (assign.Anchor is not null && string.Equals(assign.Anchor.Frame, "Waymark", StringComparison.OrdinalIgnoreCase))
                            Assert.True(preset.Marks.ContainsKey(assign.Anchor.Waymark!), $"Missing waymark {assign.Anchor.Waymark} in preset {p.StrategyId}.");
                    }
                }
            }

            // Switch to game8 (groups.sides=g1_east, earth.towers=clock_priority) -> Aethertithe G1 hint moves East!
            var ecs = Assert.IsAssignableFrom<EcsEncounterModule>(module);
            var boss = CreateBoss();
            var party = BuildParty(d3Pos: new Vector2(100f, 95f));
            ecs.ApplyStrategy(new DutyStrategySelection { StrategyId = "game8" });
            module.DispatchCastStarted(in boss, new ActorCastInfo { ActionId = 40972u, EndSec = 15f }, 12f);
            module.DispatchMapEffect(new MapEffectEvent { Index = 0x00, State = 0x08000100u, ObservedAtSec = 29f });
            var game8View = BuildView(module, boss, party, 29.5f);
            var game8Sink = RunEmit(module, in game8View);
            Assert.True(game8Sink.HasGoal);
            Assert.True(game8Sink.Goal.TargetPosition.X > 100f, $"Under game8 (g1_east), D3 (G1) hint must move East (X>100), got {game8Sink.Goal.TargetPosition}.");

            // Earth towers under game8 (clock_priority) open AllowedPositions to All.
            module.DispatchDirectorUpdate(new DirectorUpdateEvent { UpdateId = DirectorArenaUpdateId, Param1 = 0x04u, ObservedAtSec = 140f });
            module.DispatchCastStarted(in boss, new ActorCastInfo { ActionId = 41000u, EndSec = 158f }, 141f);
            var earthGame8View = BuildView(module, boss, party, 143f);
            var earthGame8Sink = RunEmit(module, in earthGame8View);
            Assert.True(earthGame8Sink.SlotAssignments.Length >= 1);
            Assert.Equal(PartyPositionMask.All, earthGame8Sink.SlotAssignments[0].Slots[0].AllowedPositions);
        }
        finally
        {
            TryDeleteTempDir(cacheDir);
        }
    }
}
