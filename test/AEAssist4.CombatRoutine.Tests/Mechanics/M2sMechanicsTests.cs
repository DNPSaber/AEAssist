using System.Numerics;
using System.Text.Json;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Mechanics;

/// <summary>
/// M2S (Honey B. Lovely, Territory 1228, CFC 988) mechanics regression tests:
/// covers Rotten Heart 16s Pair-1 classification and 4-burst reset, Beat 3 Defamation outer-wall
/// anchor + tower-soaker avoidance, Alarm Pheromones Charge1/2 + OidGroupbee predictions + Mario Kart,
/// Poison Sting edge-drop goal, Beat 1 0-heart tower priority, Heartsick self-carrier forbidden-ally
/// hazards, Sweetheart velocity lead, SimpleAoe explicit CN Lumina durations, and external strategies/waymarks.
/// </summary>
public sealed class M2sMechanicsTests
{
    private const uint TerritoryM2s = 1228u;
    private const uint CfcM2s = 988u;
    private const uint OidBoss = 0x422Du;
    private const uint OidGroupbee = 0x422Eu;
    private const uint OidSweetheart = 0x422Fu;
    private const uint OidPoisonStingVoidzone = 0x1EBAA1u;

    private const uint AidHoneyBLiveBeat1 = 39972u;
    private const uint AidHoneyBLiveBeat3 = 39974u;
    private const uint AidHoneyBLiveBeat3BigBurst = 37302u;
    private const uint AidFracture = 37283u;
    private const uint AidLoveseekerAoe = 39806u;
    private const uint AidHeartStruck = 37287u;
    private const uint AidHeartsick = 37280u;
    private const uint AidSweetheartTouch = 37285u;
    private const uint AidBlindingLoveCharge1 = 37264u;
    private const uint AidBlindingLoveCharge2 = 37265u;
    private const uint AidPoisonStingAoe = 37267u;
    private const uint AidRottenHeartAoe = 37330u;
    private const uint AidRottenHeartBigBurst = 37291u;

    private const uint SidHearts0 = 3922u;
    private const uint SidHearts1 = 3923u;
    private const uint SidHearts2 = 3924u;
    private const uint SidHearts3 = 3925u;
    private const uint SidPoisonNPop = 3934u;
    private const uint SidBeelovedVenomA = 3932u;
    private const uint SidBeelovedVenomB = 3933u;

    private const uint IconHeartsick = 517u;
    private const uint IconPoisonSting = 234u;

    private const ulong BossId = 0x4000_0001UL;
    private const ulong Bee1Id = 0x4000_0021UL;
    private const ulong Bee2Id = 0x4000_0022UL;
    private const ulong SweetheartId = 0x4000_0031UL;
    private const ulong VoidzoneId = 0x4000_0041UL;
    private const ulong MtId = 0x1000_0001UL;
    private const ulong StId = 0x1000_0002UL;
    private const ulong H1Id = 0x1000_0003UL;
    private const ulong H2Id = 0x1000_0004UL;
    private const ulong D1Id = 0x1000_0005UL;
    private const ulong D2Id = 0x1000_0006UL;
    private const ulong D3Id = 0x1000_0007UL;
    private const ulong D4Id = 0x1000_0008UL;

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

    private static EncounterScriptLoadResult LoadM2sScript(out string tempCacheDir)
    {
        tempCacheDir = Path.Combine(Path.GetTempPath(), $"ae4_m2s_test_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempCacheDir);
        var scriptPath = Path.Combine(FindRepoRoot(), "data", "packs", "_official", "duties", "m2s", "scripts", "M2sEncounterScript.cs");
        var compiler = new EncounterScriptCompiler();
        var loaded = compiler.CompileFromFiles([scriptPath], tempCacheDir);
        Assert.True(loaded.Succeeded, $"M2S script compile failed: {loaded.ErrorSummary}");
        Assert.NotNull(loaded.Script);
        return loaded;
    }

    private static (DutyStrategiesDocument Strat, DutyWaymarksDocument Waymarks) AttachM2sStrategies(EncounterModule module)
    {
        var root = FindRepoRoot();
        var stratPath = Path.Combine(root, "data", "packs", "_official", "duties", "m2s", "strategies.json");
        var wmPath = Path.Combine(root, "data", "packs", "_official", "duties", "m2s", "waymarks.json");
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
            // Ignore transient temp cleanup failures.
        }
    }

    private static EncounterActor MakeBoss(Vector2 posXZ) => new()
    {
        EntityId = BossId,
        DataId = OidBoss,
        PartySlot = -1,
        IsHostile = true,
        IsTargetable = true,
        InCombat = true,
        PositionYalms = new Vector3(posXZ.X, 0f, posXZ.Y)
    };

    private static EncounterActor[] MakeParty8(int selfSlot, Vector2? mtPos = null)
    {
        var mt = mtPos ?? new Vector2(100f, 94f);
        return
        [
            new EncounterActor { EntityId = MtId, PartySlot = 0, PartyPosition = PartyPosition.MT, Role = JobRole.Tank, IsPlayer = true, IsLocalPlayer = selfSlot == 0, PositionYalms = new Vector3(mt.X, 0f, mt.Y) },
            new EncounterActor { EntityId = StId, PartySlot = 1, PartyPosition = PartyPosition.ST, Role = JobRole.Tank, IsPlayer = true, IsLocalPlayer = selfSlot == 1, PositionYalms = new Vector3(100f, 0f, 106f) },
            new EncounterActor { EntityId = H1Id, PartySlot = 2, PartyPosition = PartyPosition.H1, Role = JobRole.Healer, IsPlayer = true, IsLocalPlayer = selfSlot == 2, PositionYalms = new Vector3(92f, 0f, 100f) },
            new EncounterActor { EntityId = H2Id, PartySlot = 3, PartyPosition = PartyPosition.H2, Role = JobRole.Healer, IsPlayer = true, IsLocalPlayer = selfSlot == 3, PositionYalms = new Vector3(108f, 0f, 100f) },
            new EncounterActor { EntityId = D1Id, PartySlot = 4, PartyPosition = PartyPosition.D1, Role = JobRole.MeleeDps, IsPlayer = true, IsLocalPlayer = selfSlot == 4, PositionYalms = new Vector3(96f, 0f, 104f) },
            new EncounterActor { EntityId = D2Id, PartySlot = 5, PartyPosition = PartyPosition.D2, Role = JobRole.MeleeDps, IsPlayer = true, IsLocalPlayer = selfSlot == 5, PositionYalms = new Vector3(104f, 0f, 104f) },
            new EncounterActor { EntityId = D3Id, PartySlot = 6, PartyPosition = PartyPosition.D3, Role = JobRole.RangedDps, IsPlayer = true, IsLocalPlayer = selfSlot == 6, PositionYalms = new Vector3(94f, 0f, 94f) },
            new EncounterActor { EntityId = D4Id, PartySlot = 7, PartyPosition = PartyPosition.D4, Role = JobRole.MagicDps, IsPlayer = true, IsLocalPlayer = selfSlot == 7, PositionYalms = new Vector3(106f, 0f, 94f) }
        ];
    }

    private static EncounterWorldView BuildWorld(
        float nowSec,
        EncounterActor boss,
        EncounterActor[] party,
        int selfSlot,
        ArenaBoundsSpec arena,
        EncounterActor[]? extraActors = null,
        EncounterStatus[]? statuses = null)
    {
        EncounterActor[] actors = extraActors is { Length: > 0 } ? [boss, .. party, .. extraActors] : [boss, .. party];
        return new EncounterWorldView
        {
            NowSec = nowSec,
            TerritoryId = TerritoryM2s,
            Player = party[selfSlot],
            PlayerSlot = selfSlot,
            PrimaryBoss = boss,
            HasPrimaryBoss = true,
            Party = party,
            Actors = actors,
            Statuses = statuses ?? [],
            Arena = arena
        };
    }

    private static EncounterMechanicSink RunEmit(EncounterModule module, in EncounterWorldView world)
    {
        var sink = new EncounterMechanicSink();
        sink.BeginFrame(world.NowSec);
        module.Update(in world);
        module.Emit(in world, sink);
        return sink;
    }

    private static List<HazardPrimitive> FindHazardsByAction(EncounterMechanicSink sink, uint actionId)
    {
        var list = new List<HazardPrimitive>();
        var hazards = sink.Hazards;
        var meta = sink.Hazards;
        for (var i = 0; i < hazards.Length; i++)
        {
            if (meta[i].ActionId == actionId)
                list.Add(hazards[i]);
        }
        return list;
    }

    [Fact]
    public void M2sRottenHeart_Classifies16SecPair1DistinctFrom26SecPair2_AndResetsAfter4Bursts()
    {
        using var loaded = LoadM2sScript(out var cacheDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var boss = MakeBoss(new Vector2(100f, 100f));
            var partyMt = MakeParty8(0);

            // Pair 1 = 16.0s (MT Alpha + D1 Beta); Pair 2 = 26.5s (ST Alpha + D2 Beta);
            // Pair 3 = 41.0s (H1 Alpha + D3 Beta); Pair 4 = 55.0s (H2 Alpha + D4 Beta).
            module.DispatchStatusGain(in partyMt[0], new ActorStatusEvent { StatusId = SidBeelovedVenomA, RemainingSec = 16.0f }, 10f);
            module.DispatchStatusGain(in partyMt[4], new ActorStatusEvent { StatusId = SidBeelovedVenomB, RemainingSec = 16.0f }, 10f);
            module.DispatchStatusGain(in partyMt[1], new ActorStatusEvent { StatusId = SidBeelovedVenomA, RemainingSec = 26.5f }, 10f);
            module.DispatchStatusGain(in partyMt[5], new ActorStatusEvent { StatusId = SidBeelovedVenomB, RemainingSec = 26.5f }, 10f);
            module.DispatchStatusGain(in partyMt[2], new ActorStatusEvent { StatusId = SidBeelovedVenomA, RemainingSec = 41.0f }, 10f);
            module.DispatchStatusGain(in partyMt[6], new ActorStatusEvent { StatusId = SidBeelovedVenomB, RemainingSec = 41.0f }, 10f);
            module.DispatchStatusGain(in partyMt[3], new ActorStatusEvent { StatusId = SidBeelovedVenomA, RemainingSec = 55.0f }, 10f);
            module.DispatchStatusGain(in partyMt[7], new ActorStatusEvent { StatusId = SidBeelovedVenomB, RemainingSec = 55.0f }, 10f);

            var sinkMt = RunEmit(module, BuildWorld(11f, boss, partyMt, 0, module.CurrentBounds));
            var band = Assert.Single(sinkMt.CoupledBands.ToArray());
            Assert.Equal(D1Id, band.PartnerEntityId);

            // D2 (Order 2 Beta), D3 (Order 3 Beta), D4 (Order 4 Beta) must all be avoided as wrong-order opposite polarity!
            var wrongOpp = FindHazardsByAction(sinkMt, AidRottenHeartAoe);
            Assert.Equal(3, wrongOpp.Count);
            Assert.Contains(wrongOpp, h => h.OwnerEntityId == D2Id);

            // After 4 debounced bursts, _active must reset completely.
            module.DispatchEventCast(in boss, new ActorCastInfo { ActionId = AidRottenHeartBigBurst }, 20f);
            module.DispatchEventCast(in boss, new ActorCastInfo { ActionId = AidRottenHeartBigBurst }, 30f);
            module.DispatchEventCast(in boss, new ActorCastInfo { ActionId = AidRottenHeartBigBurst }, 40f);
            module.DispatchEventCast(in boss, new ActorCastInfo { ActionId = AidRottenHeartBigBurst }, 50f);

            var sinkAfter = RunEmit(module, BuildWorld(51f, boss, partyMt, 0, module.CurrentBounds));
            Assert.Empty(sinkAfter.CoupledBands.ToArray());
            Assert.Empty(FindHazardsByAction(sinkAfter, AidRottenHeartAoe));
        }
        finally
        {
            TryDeleteTempDir(cacheDir);
        }
    }

    [Fact]
    public void M2sBeat3Defamation_CarrierGetsOuterWallAnchor_AndAvoidsAll4TowerSoakers()
    {
        using var loaded = LoadM2sScript(out var cacheDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            AttachM2sStrategies(module);
            module.ApplyStrategySelection(new DutyStrategySelection { StrategyId = "default" });

            var boss = MakeBoss(new Vector2(100f, 100f));
            var partyMt = MakeParty8(0);

            module.DispatchCastStarted(in boss, new ActorCastInfo { ActionId = AidHoneyBLiveBeat3, EndSec = 14f }, 10f);
            // Wave 1 carriers = Supports (18s), Wave 2 carriers / Wave 1 tower soakers = DPS (38s).
            for (var i = 0; i < 4; i++)
                module.DispatchStatusGain(in partyMt[i], new ActorStatusEvent { StatusId = SidPoisonNPop, RemainingSec = 18f }, 15f);
            for (var i = 4; i < 8; i++)
                module.DispatchStatusGain(in partyMt[i], new ActorStatusEvent { StatusId = SidPoisonNPop, RemainingSec = 38f }, 15f);

            // Start 4 inner intercardinal Fracture towers (r=8y).
            module.DispatchCastStarted(in boss, new ActorCastInfo { ActionId = AidFracture, HasLocation = true, LocationXZ = new Vector2(106f, 94f), EndSec = 25f }, 18f);
            module.DispatchCastStarted(in boss, new ActorCastInfo { ActionId = AidFracture, HasLocation = true, LocationXZ = new Vector2(106f, 106f), EndSec = 25f }, 18f);
            module.DispatchCastStarted(in boss, new ActorCastInfo { ActionId = AidFracture, HasLocation = true, LocationXZ = new Vector2(94f, 106f), EndSec = 25f }, 18f);
            module.DispatchCastStarted(in boss, new ActorCastInfo { ActionId = AidFracture, HasLocation = true, LocationXZ = new Vector2(94f, 94f), EndSec = 25f }, 18f);

            var sinkCarrier = RunEmit(module, BuildWorld(20f, boss, partyMt, 0, module.CurrentBounds));

            // 1) Carrier receives mandatory outer-wall anchor (~18.5y from center).
            Assert.True(sinkCarrier.HasGoal);
            Assert.Equal(GoalHintKind.PointAnchor, sinkCarrier.LastGoalHintKind);
            var distFromCenter = Vector2.Distance(sinkCarrier.Goal.TargetPosition, new Vector2(100f, 100f));
            Assert.True(distFromCenter >= 17.5f && distFromCenter <= 19.5f, $"Expected outer wall anchor (~18.5y), got dist={distFromCenter:F2} at {sinkCarrier.Goal.TargetPosition}.");

            // 2) Carrier emits 14y avoidance circles on BOTH the other 3 carriers AND all 4 tower soakers (7 total!).
            var bigBurstHaz = FindHazardsByAction(sinkCarrier, AidHoneyBLiveBeat3BigBurst);
            Assert.Equal(7, bigBurstHaz.Count);
            Assert.Contains(bigBurstHaz, h => h.OwnerEntityId == D1Id && MathF.Abs(h.Param1 - 14f) < 0.1f);
            Assert.Contains(bigBurstHaz, h => h.OwnerEntityId == D4Id && MathF.Abs(h.Param1 - 14f) < 0.1f);

            // 3) Switching strategy to game8 ("intercardinal") shifts anchor cleanly when towers are cardinal.
            module.ResetRun();
            module.ApplyStrategySelection(new DutyStrategySelection { StrategyId = "game8" });
            module.DispatchCastStarted(in boss, new ActorCastInfo { ActionId = AidHoneyBLiveBeat3, EndSec = 14f }, 10f);
            module.DispatchStatusGain(in partyMt[0], new ActorStatusEvent { StatusId = SidPoisonNPop, RemainingSec = 18f }, 15f);
            module.DispatchCastStarted(in boss, new ActorCastInfo { ActionId = AidFracture, HasLocation = true, LocationXZ = new Vector2(100f, 92f), EndSec = 25f }, 18f);
            var sinkGame8 = RunEmit(module, BuildWorld(20f, boss, partyMt, 0, module.CurrentBounds));
            Assert.True(sinkGame8.HasGoal);
            Assert.True(sinkGame8.Goal.TargetPosition.X > 105f && sinkGame8.Goal.TargetPosition.Y < 95f,
                $"Game8 intercardinal MT spot should be NE, got {sinkGame8.Goal.TargetPosition}.");
        }
        finally
        {
            TryDeleteTempDir(cacheDir);
        }
    }

    [Fact]
    public void M2sAlarmPheromones_Charge1And2_GroupbeePredictions_AndPoisonStingEdgeDrop()
    {
        using var loaded = LoadM2sScript(out var cacheDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            AttachM2sStrategies(module);
            module.ApplyStrategySelection(new DutyStrategySelection { StrategyId = "default" });

            var boss = MakeBoss(new Vector2(100f, 100f));
            var partyMt = MakeParty8(0, mtPos: new Vector2(100f, 88f));

            // 1) AidBlindingLoveCharge1 (37264u) and Charge2 (37265u) emit 45x5 Rect hazards and clear on finish.
            var bee1 = new EncounterActor { EntityId = Bee1Id, DataId = OidGroupbee, IsHostile = true, FacingRad = 0f, PositionYalms = new Vector3(100f, 0f, 80f) };
            var bee2 = new EncounterActor { EntityId = Bee2Id, DataId = OidGroupbee, IsHostile = true, FacingRad = MathF.PI, PositionYalms = new Vector3(100f, 0f, 120f) };

            // Before Charge starts, live OidGroupbee actors emit predictive FutureHazards + Mario Kart perimeter goal!
            var sinkPre = RunEmit(module, BuildWorld(10f, boss, partyMt, 0, module.CurrentBounds, [bee1, bee2]));
            Assert.Equal(2, sinkPre.FutureHazards.Length);
            Assert.True(sinkPre.HasGoal, "Live OidGroupbee actors should emit Mario Kart perimeter bait goal.");
            Assert.True(sinkPre.Goal.TargetPosition.X > 100f, "Default CW Mario Kart from North should move East (+X).");

            // CN Moogle switches Mario Kart direction to CCW (West -X from North).
            module.ApplyStrategySelection(new DutyStrategySelection { StrategyId = "cn_moogle" });
            var sinkPreCcw = RunEmit(module, BuildWorld(10f, boss, partyMt, 0, module.CurrentBounds, [bee1, bee2]));
            Assert.True(sinkPreCcw.Goal.TargetPosition.X < 100f, "CN Moogle CCW Mario Kart from North should move West (-X).");

            // Active Charge1 & Charge2 casts emit deterministic 45x5 Rect hazards.
            module.DispatchCastStarted(in bee1, new ActorCastInfo { ActionId = AidBlindingLoveCharge1, HasLocation = true, LocationXZ = new Vector2(100f, 120f), EndSec = 16.3f }, 11f);
            module.DispatchCastStarted(in bee2, new ActorCastInfo { ActionId = AidBlindingLoveCharge2, HasLocation = true, LocationXZ = new Vector2(100f, 80f), EndSec = 16.3f }, 11f);
            var sinkCharges = RunEmit(module, BuildWorld(12f, boss, partyMt, 0, module.CurrentBounds, [bee1, bee2]));
            Assert.Single(FindHazardsByAction(sinkCharges, AidBlindingLoveCharge1));
            Assert.Single(FindHazardsByAction(sinkCharges, AidBlindingLoveCharge2));

            module.DispatchCastFinished(in bee1, new ActorCastInfo { ActionId = AidBlindingLoveCharge1, HasLocation = true, LocationXZ = new Vector2(100f, 120f), EndSec = 16.3f }, 16.3f);
            var sinkAfterC1 = RunEmit(module, BuildWorld(16.4f, boss, partyMt, 0, module.CurrentBounds));
            Assert.Empty(FindHazardsByAction(sinkAfterC1, AidBlindingLoveCharge1));

            // 2) Poison Sting icon (234u) gives marked local player mandatory outer-edge drop goal avoiding existing voidzone.
            module.ResetRun();
            var existingPuddle = new EncounterActor { EntityId = VoidzoneId, DataId = OidPoisonStingVoidzone, PositionYalms = new Vector3(100f, 0f, 82.5f) };
            module.DispatchActorCreated(in existingPuddle, 20f);
            module.DispatchEventIcon(in partyMt[0], IconPoisonSting, MtId, 21f);
            var sinkSting = RunEmit(module, BuildWorld(22f, boss, partyMt, 0, module.CurrentBounds, [existingPuddle]));
            Assert.True(sinkSting.HasGoal, "Marked Poison Sting target must receive edge-drop goal.");
            Assert.Equal(GoalHintKind.PointAnchor, sinkSting.LastGoalHintKind);
            var edgeDist = Vector2.Distance(sinkSting.Goal.TargetPosition, new Vector2(100f, 100f));
            Assert.True(edgeDist >= 16.5f, $"Poison Sting drop must be near arena edge, got r={edgeDist:F2}.");
            Assert.True(Vector2.Distance(sinkSting.Goal.TargetPosition, existingPuddle.PosXZ) >= 6f, "Edge drop must avoid existing voidzone.");

            module.DispatchEventCast(in boss, new ActorCastInfo { ActionId = AidPoisonStingAoe, TargetEntityId = MtId }, 27f);
            var sinkStingCleared = RunEmit(module, BuildWorld(27.5f, boss, partyMt, 0, module.CurrentBounds, [existingPuddle]));
            Assert.False(sinkStingCleared.HasGoal);
        }
        finally
        {
            TryDeleteTempDir(cacheDir);
        }
    }

    [Fact]
    public void M2sBeat1ZeroHeartPriority_HeartsickSelfAvoidsForbidden_AndSweetheartVelocityLead()
    {
        using var loaded = LoadM2sScript(out var cacheDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            AttachM2sStrategies(module);
            module.ApplyStrategySelection(new DutyStrategySelection { StrategyId = "default" });

            var boss = MakeBoss(new Vector2(100f, 100f));
            var partyMt = MakeParty8(0);

            // 1) Beat 1: 4 players at 0 hearts (slots 0..3), 3 at 1-2 hearts (slots 4..6), 1 at 3 hearts (slot 7).
            module.DispatchCastStarted(in boss, new ActorCastInfo { ActionId = AidHoneyBLiveBeat1, EndSec = 14f }, 10f);
            var heartStatuses = new[]
            {
                new EncounterStatus { TargetEntityId = MtId, StatusId = SidHearts0, RemainingSec = 60f },
                new EncounterStatus { TargetEntityId = StId, StatusId = SidHearts0, RemainingSec = 60f },
                new EncounterStatus { TargetEntityId = H1Id, StatusId = SidHearts0, RemainingSec = 60f },
                new EncounterStatus { TargetEntityId = H2Id, StatusId = SidHearts0, RemainingSec = 60f },
                new EncounterStatus { TargetEntityId = D1Id, StatusId = SidHearts1, RemainingSec = 60f },
                new EncounterStatus { TargetEntityId = D2Id, StatusId = SidHearts1, RemainingSec = 60f },
                new EncounterStatus { TargetEntityId = D3Id, StatusId = SidHearts2, RemainingSec = 60f },
                new EncounterStatus { TargetEntityId = D4Id, StatusId = SidHearts3, RemainingSec = 60f }
            };
            module.DispatchCastStarted(in boss, new ActorCastInfo { ActionId = AidFracture, HasLocation = true, LocationXZ = new Vector2(95f, 100f), EndSec = 22f }, 15f);
            module.DispatchCastStarted(in boss, new ActorCastInfo { ActionId = AidFracture, HasLocation = true, LocationXZ = new Vector2(105f, 100f), EndSec = 22f }, 15f);

            var sinkZeroPrio = RunEmit(module, BuildWorld(16f, boss, partyMt, 0, module.CurrentBounds, statuses: heartStatuses));
            var towersDef = Assert.Single(sinkZeroPrio.SlotAssignments.ToArray());
            Assert.False(towersDef.Slots[0].ForbiddenPartyMask.Has(0), "0-heart MT must be eligible.");
            Assert.True(towersDef.Slots[0].ForbiddenPartyMask.Has(4), "1-heart D1 must be deprioritized when enough 0-heart players exist.");
            Assert.True(towersDef.Slots[0].ForbiddenPartyMask.Has(7), "3-heart D4 must be forbidden.");

            // Under cn_moogle (any_under_3), 1-heart D1 is eligible while 3-heart D4 stays forbidden.
            module.ApplyStrategySelection(new DutyStrategySelection { StrategyId = "cn_moogle" });
            var sinkAnyUnder3 = RunEmit(module, BuildWorld(16f, boss, partyMt, 0, module.CurrentBounds, statuses: heartStatuses));
            var towersCn = Assert.Single(sinkAnyUnder3.SlotAssignments.ToArray());
            Assert.False(towersCn.Slots[0].ForbiddenPartyMask.Has(4));
            Assert.True(towersCn.Slots[0].ForbiddenPartyMask.Has(7));

            // 2) Heartsick self-carrier (MT) must emit avoidance hazard on 3-heart forbidden ally (D4)!
            module.DispatchEventIcon(in partyMt[0], IconHeartsick, MtId, 17f);
            var sinkSick = RunEmit(module, BuildWorld(18f, boss, partyMt, 0, module.CurrentBounds, statuses: heartStatuses));
            var sickHaz = FindHazardsByAction(sinkSick, AidHeartsick);
            Assert.Contains(sickHaz, h => h.OwnerEntityId == D4Id && MathF.Abs(h.Param1 - 6f) < 0.1f);

            // 3) Moving Sweetheart emits velocity-led Rect hazard extending along +X velocity!
            var shT0 = new EncounterActor { EntityId = SweetheartId, DataId = OidSweetheart, FacingRad = MathF.PI * 0.5f, PositionYalms = new Vector3(100f, 0f, 100f) };
            var shT1 = new EncounterActor { EntityId = SweetheartId, DataId = OidSweetheart, FacingRad = MathF.PI * 0.5f, PositionYalms = new Vector3(103f, 0f, 100f) };
            _ = RunEmit(module, BuildWorld(18.0f, boss, partyMt, 0, module.CurrentBounds, [shT0], heartStatuses));
            var sinkSh = RunEmit(module, BuildWorld(18.5f, boss, partyMt, 0, module.CurrentBounds, [shT1], heartStatuses));
            var shHaz = Assert.Single(FindHazardsByAction(sinkSh, AidSweetheartTouch));
            Assert.Equal(HazardKind.Rect, shHaz.Kind);
            Assert.True(shHaz.Param1 > 4.0f, $"Expected velocity-led length > 4y at 6y/s, got {shHaz.Param1:F2}.");

            // Consumed Sweetheart clears immediately on EventCast 37285 even while still alive.
            module.DispatchEventCast(in shT1, new ActorCastInfo { ActionId = AidSweetheartTouch, TargetEntityId = MtId }, 18.6f);
            var sinkShConsumed = RunEmit(module, BuildWorld(18.7f, boss, partyMt, 0, module.CurrentBounds, [shT1], heartStatuses));
            Assert.Empty(FindHazardsByAction(sinkShConsumed, AidSweetheartTouch));
        }
        finally
        {
            TryDeleteTempDir(cacheDir);
        }
    }

    [Fact]
    public void M2sExternalStrategiesWaymarks_AndSimpleAoeExplicitLuminaDurations()
    {
        using var loaded = LoadM2sScript(out var cacheDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var (stratDoc, wmDoc) = AttachM2sStrategies(module);

            Assert.Equal("m2s", stratDoc.DutyKey);
            Assert.Equal("m2s", wmDoc.DutyKey);
            Assert.Equal(CfcM2s, wmDoc.MapId);
            Assert.Equal(3, stratDoc.Strategies.Count);
            Assert.Equal(3, wmDoc.Presets.Count);
            foreach (var p in stratDoc.Strategies)
            {
                Assert.Equal(8, p.RolePriorityOrder.Distinct().Count());
                Assert.Contains(wmDoc.Presets, w => w.StrategyId == p.StrategyId && w.MapId == CfcM2s);
            }

            // Explicit CN Lumina defaultDurationSec: LoveseekerAoe = 4.0s, HeartStruck = 3.0s.
            var boss = MakeBoss(new Vector2(100f, 100f));
            var party = MakeParty8(0);
            module.DispatchCastStarted(in boss, new ActorCastInfo { ActionId = AidLoveseekerAoe, HasLocation = true, LocationXZ = new Vector2(100f, 100f), EndSec = 0f }, 10f);
            module.DispatchCastStarted(in boss, new ActorCastInfo { ActionId = AidHeartStruck, HasLocation = true, LocationXZ = new Vector2(108f, 100f), EndSec = 0f }, 10f);
            var sink = RunEmit(module, BuildWorld(10.5f, boss, party, 0, module.CurrentBounds));

            var love = Assert.Single(FindHazardsByAction(sink, AidLoveseekerAoe));
            var struck = Assert.Single(FindHazardsByAction(sink, AidHeartStruck));
            Assert.Equal(14.0f, love.EndSec, precision: 2);
            Assert.Equal(13.0f, struck.EndSec, precision: 2);
        }
        finally
        {
            TryDeleteTempDir(cacheDir);
        }
    }
}
