using System.Numerics;
using System.Text.Json;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Mechanics;

/// <summary>
/// M7S（野蛮暴君 / Brute Abombinator，Territory 1261，CFC 1024）机制回归测试：
/// 覆盖 NeoCutouts 裂谷挖空、TetherThornsTakeable(84u) 拦截与超时清理、BrutalSmash 共享坦克锚点与 P2 桥面夹取、
/// Tendrils 单方向预测与交错保留、Unpotted 落点锁存、HurricaneForce 非狂暴提示、Lariat 刷新及外部攻略/标点挂载。
/// </summary>
public sealed class M7sMechanicsTests
{
    private const uint TerritoryM7s = 1261u;
    private const uint CfcM7s = 1024u;
    private const uint OidBoss = 0x4783u;
    private const uint OidWall = 0x4785u;

    private const uint AidNeoBombarianSpecial = 42364u;
    private const uint AidSmashThere = 42336u;
    private const uint AidStrangeSeeds = 42392u;
    private const uint AidTendrilsOfTerrorCross2 = 42394u;
    private const uint AidItCameFromTheDirt = 42362u;
    private const uint AidTheUnpotted = 42363u;
    private const uint AidHurricaneForce = 42348u;
    private const uint AidSpecialBombarianSpecial = 42419u;
    private const uint AidSlaminator = 42414u;
    private const uint AidLashingLariat1 = 42408u;

    private const uint TetherWall = 339u;
    private const uint TetherThornsTakeable = 84u;
    private const uint TetherThornsNonTank = 325u;
    private const uint SidStoneringer = 2056u;

    private const ulong BossId = 0x4000_0001UL;
    private const ulong WallId = 0x4000_0010UL;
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

    private static EncounterScriptLoadResult LoadM7sScript(out string tempCacheDir)
    {
        tempCacheDir = Path.Combine(Path.GetTempPath(), $"ae4_m7s_test_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempCacheDir);
        var scriptPath = Path.Combine(FindRepoRoot(), "data", "packs", "_official", "duties", "m7s", "scripts", "M7sEncounterScript.cs");
        var compiler = new EncounterScriptCompiler();
        var loaded = compiler.CompileFromFiles([scriptPath], tempCacheDir);
        Assert.True(loaded.Succeeded, $"M7S script compile failed: {loaded.ErrorSummary}");
        Assert.NotNull(loaded.Script);
        return loaded;
    }

    private static (DutyStrategiesDocument Strat, DutyWaymarksDocument Waymarks) AttachM7sStrategies(EncounterModule module)
    {
        var root = FindRepoRoot();
        var stratPath = Path.Combine(root, "data", "packs", "_official", "duties", "m7s", "strategies.json");
        var wmPath = Path.Combine(root, "data", "packs", "_official", "duties", "m7s", "waymarks.json");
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
            // Ignore transient temp cache cleanup failures.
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

    private static EncounterActor[] MakeParty8(int selfSlot, Vector2 mtPos, Vector2 stPos, Vector2 d1Pos, Vector2 d2Pos) =>
    [
        new EncounterActor { EntityId = MtId, PartySlot = 0, PartyPosition = PartyPosition.MT, Role = JobRole.Tank, IsPlayer = true, IsLocalPlayer = selfSlot == 0, PositionYalms = new Vector3(mtPos.X, 0f, mtPos.Y) },
        new EncounterActor { EntityId = StId, PartySlot = 1, PartyPosition = PartyPosition.ST, Role = JobRole.Tank, IsPlayer = true, IsLocalPlayer = selfSlot == 1, PositionYalms = new Vector3(stPos.X, 0f, stPos.Y) },
        new EncounterActor { EntityId = H1Id, PartySlot = 2, PartyPosition = PartyPosition.H1, Role = JobRole.Healer, IsPlayer = true, IsLocalPlayer = selfSlot == 2, PositionYalms = new Vector3(96f, 0f, 100f) },
        new EncounterActor { EntityId = H2Id, PartySlot = 3, PartyPosition = PartyPosition.H2, Role = JobRole.Healer, IsPlayer = true, IsLocalPlayer = selfSlot == 3, PositionYalms = new Vector3(104f, 0f, 100f) },
        new EncounterActor { EntityId = D1Id, PartySlot = 4, PartyPosition = PartyPosition.D1, Role = JobRole.MeleeDps, IsPlayer = true, IsLocalPlayer = selfSlot == 4, PositionYalms = new Vector3(d1Pos.X, 0f, d1Pos.Y) },
        new EncounterActor { EntityId = D2Id, PartySlot = 5, PartyPosition = PartyPosition.D2, Role = JobRole.MeleeDps, IsPlayer = true, IsLocalPlayer = selfSlot == 5, PositionYalms = new Vector3(d2Pos.X, 0f, d2Pos.Y) },
        new EncounterActor { EntityId = D3Id, PartySlot = 6, PartyPosition = PartyPosition.D3, Role = JobRole.RangedDps, IsPlayer = true, IsLocalPlayer = selfSlot == 6, PositionYalms = new Vector3(95f, 0f, 105f) },
        new EncounterActor { EntityId = D4Id, PartySlot = 7, PartyPosition = PartyPosition.D4, Role = JobRole.MagicDps, IsPlayer = true, IsLocalPlayer = selfSlot == 7, PositionYalms = new Vector3(105f, 0f, 105f) }
    ];

    private static EncounterWorldView BuildWorld(float nowSec, EncounterActor boss, EncounterActor[] party, int selfSlot, ArenaBoundsSpec arena, EncounterActor[]? extraActors = null)
    {
        EncounterActor[] actors = extraActors is { Length: > 0 } ? [boss, .. party, .. extraActors] : [boss, .. party];
        return new EncounterWorldView
        {
            NowSec = nowSec,
            TerritoryId = TerritoryM7s,
            Player = party[selfSlot],
            PlayerSlot = selfSlot,
            PrimaryBoss = boss,
            HasPrimaryBoss = true,
            Party = party,
            Actors = actors,
            Arena = arena
        };
    }

    private static List<HazardPrimitive> FindHazardsByAction(EncounterMechanicSink sink, uint actionId)
    {
        var result = new List<HazardPrimitive>();
        var hazards = sink.Hazards;
        var meta = sink.HazardMeta;
        for (var i = 0; i < hazards.Length; i++)
        {
            if (meta[i].ActionId == actionId)
                result.Add(hazards[i]);
        }
        return result;
    }

    private static EncounterMechanicSink RunEmit(EncounterModule module, in EncounterWorldView world)
    {
        var sink = new EncounterMechanicSink();
        sink.BeginFrame(world.NowSec);
        module.Update(in world);
        module.Emit(in world, sink);
        return sink;
    }

    [Fact]
    public void M7sNeoCutouts_CutsOutChasmZ30To80_AndPreservesP1AndP2Platforms()
    {
        using var loaded = LoadM7sScript(out var cacheDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var boss = MakeBoss(new Vector2(100f, 100f));
            module.DispatchCastStarted(in boss, new ActorCastInfo
            {
                ActionId = AidNeoBombarianSpecial,
                LocationXZ = new Vector2(100f, 100f),
                EndSec = 18f
            }, 10f);

            var bounds = module.CurrentBounds.ToArenaBounds();
            // P1 platform (Z=80..120) and P2 bridge (X=87.5..112.5, Z=-20..30) stay walkable.
            Assert.True(bounds.ContainsPlayer(new Vector2(100f, 100f)), "P1 center must remain walkable.");
            Assert.True(bounds.ContainsPlayer(new Vector2(100f, 5f)), "P2 bridge center must remain walkable.");

            // Chasm (Z=30..80) and P2 flanks (X<87.5 or X>112.5) must be cut out as unwalkable.
            Assert.False(bounds.ContainsPlayer(new Vector2(100f, 55f)), "Z=30..80 chasm center must be cut out.");
            Assert.False(bounds.ContainsPlayer(new Vector2(95f, 40f)), "Z=40 chasm must be cut out.");
            Assert.False(bounds.ContainsPlayer(new Vector2(83f, 5f)), "Left flank of P2 bridge must be cut out.");
            Assert.False(bounds.ContainsPlayer(new Vector2(117f, 5f)), "Right flank of P2 bridge must be cut out.");

            // Transition to bridge MapEffect(0x00) cleanly switches to P2 bridge rect.
            module.DispatchMapEffect(new MapEffectEvent { Index = 0x00, State = 0x00020001u, ObservedAtSec = 19f });
            Assert.Equal(ArenaShape.Rect, module.CurrentBounds.Shape);
            Assert.Equal(new Vector2(100f, 5f), module.CurrentBounds.CenterXZ);
            Assert.Equal(12.5f, module.CurrentBounds.HalfWidthOrRadius);
            Assert.Equal(25f, module.CurrentBounds.HalfLength);
        }
        finally
        {
            TryDeleteTempDir(cacheDir);
        }
    }

    [Fact]
    public void M7sThornsTakeable84_GuidesTankToIntercept_AvoidsForNonTakers_AndExpiresWithoutUntether()
    {
        using var loaded = LoadM7sScript(out var cacheDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var boss = MakeBoss(new Vector2(100f, 100f));
            var wallPos = new Vector2(80f, 100f);
            var d1Pos = new Vector2(100f, 100f);
            var wall = new EncounterActor
            {
                EntityId = WallId,
                DataId = OidWall,
                PartySlot = -1,
                IsHostile = true,
                PositionYalms = new Vector3(wallPos.X, 0f, wallPos.Y)
            };

            // Wall tethers DPS D1 with takeable tether 84u at t=10s.
            module.DispatchTethered(in wall, new ActorTetherEvent { TetherId = TetherThornsTakeable, TargetEntityId = D1Id }, 10f);

            // 1) Free Tank (MT) receives mandatory PointAnchor at interception midpoint (90, 100).
            var partyMt = MakeParty8(0, new Vector2(100f, 92f), new Vector2(100f, 108f), d1Pos, new Vector2(105f, 102f));
            var worldMt = BuildWorld(11f, boss, partyMt, 0, module.CurrentBounds, [wall]);
            var sinkMt = RunEmit(module, in worldMt);
            Assert.True(sinkMt.HasGoal, "Free tank must get interception goal for TetherThornsTakeable (84u).");
            Assert.Equal(GoalHintKind.PointAnchor, sinkMt.LastGoalHintKind);
            Assert.True(Vector2.Distance(sinkMt.Goal.TargetPosition, new Vector2(90f, 100f)) < 0.1f,
                $"Expected midpoint (90,100), got {sinkMt.Goal.TargetPosition}.");

            // 2) Other non-taker (D2) gets avoidance Rect hazard along the tether line, NOT a TankBuster hint.
            var partyD2 = MakeParty8(5, new Vector2(100f, 92f), new Vector2(100f, 108f), d1Pos, new Vector2(105f, 102f));
            var worldD2 = BuildWorld(11f, boss, partyD2, 5, module.CurrentBounds, [wall]);
            var sinkD2 = RunEmit(module, in worldD2);
            Assert.Contains(FindHazardsByAction(sinkD2, TetherThornsTakeable), h => h.Kind == HazardKind.Rect);
            Assert.Null(sinkD2.NextTankBusterInSec);

            // 3) Advance time past 20s timeout without OnUntethered -> ghost tether must expire cleanly.
            var worldExpired = BuildWorld(35f, boss, partyMt, 0, module.CurrentBounds, [wall]);
            var sinkExpired = RunEmit(module, in worldExpired);
            Assert.False(sinkExpired.HasGoal, "Expired takeable tether must not leak ghost interception goal.");
            Assert.Empty(sinkExpired.CoupledBands.ToArray());

            // 4) Non-tank locked tether (325u) must NOT emit TankBuster hint.
            module.DispatchTethered(in wall, new ActorTetherEvent { TetherId = TetherThornsNonTank, TargetEntityId = D1Id }, 40f);
            var partyD1 = MakeParty8(4, new Vector2(100f, 92f), new Vector2(100f, 108f), d1Pos, new Vector2(105f, 102f));
            var worldD1 = BuildWorld(41f, boss, partyD1, 4, module.CurrentBounds, [wall]);
            var sinkD1 = RunEmit(module, in worldD1);
            Assert.Single(sinkD1.CoupledBands.ToArray());
            Assert.Null(sinkD1.NextTankBusterInSec);
        }
        finally
        {
            TryDeleteTempDir(cacheDir);
        }
    }

    [Fact]
    public void M7sBrutalSmashThere_GivesBothTanksIdenticalSharedAnchor_ClampedInsideP2Bridge()
    {
        using var loaded = LoadM7sScript(out var cacheDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            module.DispatchMapEffect(new MapEffectEvent { Index = 0x00, State = 0x00020001u, ObservedAtSec = 5f });
            var bridgeBounds = module.CurrentBounds;

            var boss = MakeBoss(new Vector2(100f, 15f));
            module.DispatchCastStarted(in boss, new ActorCastInfo
            {
                ActionId = AidSmashThere,
                LocationXZ = boss.PosXZ,
                EndSec = 13f
            }, 10f);

            // Non-tank D1 is currently farthest at (100, -18), while MT is West and ST is East.
            var partyMt = MakeParty8(0, new Vector2(92f, 10f), new Vector2(108f, 10f), new Vector2(100f, -18f), new Vector2(102f, 12f));
            var sinkMt = RunEmit(module, BuildWorld(11f, boss, partyMt, 0, bridgeBounds));

            var partySt = MakeParty8(1, new Vector2(92f, 10f), new Vector2(108f, 10f), new Vector2(100f, -18f), new Vector2(102f, 12f));
            var sinkSt = RunEmit(module, BuildWorld(11f, boss, partySt, 1, bridgeBounds));

            Assert.True(sinkMt.HasGoal);
            Assert.True(sinkSt.HasGoal);
            Assert.Equal(sinkMt.Goal.TargetPosition, sinkSt.Goal.TargetPosition);
            Assert.True(bridgeBounds.ToArenaBounds().ContainsPlayer(sinkMt.Goal.TargetPosition),
                $"Shared tank SmashThere anchor {sinkMt.Goal.TargetPosition} must lie inside P2 bridge bounds.");
        }
        finally
        {
            TryDeleteTempDir(cacheDir);
        }
    }

    [Fact]
    public void M7sTendrils_SingleOrientationPrediction_PreservesStaggeredSeeds_AndDelayedStartSec()
    {
        using var loaded = LoadM7sScript(out var cacheDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var boss = MakeBoss(new Vector2(100f, 100f));
            var party = MakeParty8(4, new Vector2(100f, 92f), new Vector2(100f, 108f), new Vector2(92f, 92f), new Vector2(108f, 108f));

            var caster1 = new EncounterActor { EntityId = 0x5001UL, PositionYalms = new Vector3(92f, 0f, 92f) };
            var caster2 = new EncounterActor { EntityId = 0x5002UL, PositionYalms = new Vector3(108f, 0f, 108f) };

            module.DispatchCastStarted(in caster1, new ActorCastInfo { ActionId = AidStrangeSeeds, TargetEntityId = D1Id, LocationXZ = new Vector2(92f, 92f), EndSec = 14f }, 10f);
            module.DispatchCastStarted(in caster2, new ActorCastInfo { ActionId = AidStrangeSeeds, TargetEntityId = D2Id, LocationXZ = new Vector2(108f, 108f), EndSec = 15f }, 11f);
            module.DispatchCastFinished(in caster1, new ActorCastInfo { ActionId = AidStrangeSeeds, LocationXZ = new Vector2(92f, 92f), EndSec = 14f }, 14f);
            module.DispatchCastFinished(in caster2, new ActorCastInfo { ActionId = AidStrangeSeeds, LocationXZ = new Vector2(108f, 108f), EndSec = 15f }, 15f);

            var sinkPred = RunEmit(module, BuildWorld(15.5f, boss, party, 4, module.CurrentBounds));
            // Single cross prediction per seed (2 total, NOT 4!) with distinct IDs.
            Assert.Equal(2, sinkPred.FutureHazards.Length);
            Assert.NotEqual(sinkPred.FutureHazards[0].Id, sinkPred.FutureHazards[1].Id);

            // Real Tendrils starts only for seed 1 at (92, 92) -> seed 2 prediction at (108, 108) must survive!
            module.DispatchCastStarted(in caster1, new ActorCastInfo
            {
                ActionId = AidTendrilsOfTerrorCross2,
                LocationXZ = new Vector2(92f, 92f),
                RotationRad = 0f,
                EndSec = 20f
            }, 16f);

            var sinkMixed = RunEmit(module, BuildWorld(16.5f, boss, party, 4, module.CurrentBounds));
            Assert.Single(sinkMixed.FutureHazards.ToArray());
            Assert.True(Vector2.Distance(sinkMixed.FutureHazards[0].Origin, new Vector2(108f, 108f)) < 0.5f);
            var realCross = Assert.Single(FindHazardsByAction(sinkMixed, AidTendrilsOfTerrorCross2));
            Assert.True(realCross.StartSec >= 19.6f, $"Instant cross AoE must use delayed StartSec, got {realCross.StartSec}.");
        }
        finally
        {
            TryDeleteTempDir(cacheDir);
        }
    }

    [Fact]
    public void M7sUnpottedOrigin_HurricaneForceNoBogusEnrage_AndLariatRefreshes()
    {
        using var loaded = LoadM7sScript(out var cacheDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var boss = MakeBoss(new Vector2(95f, 95f));
            var party = MakeParty8(0, new Vector2(95f, 90f), new Vector2(100f, 95f), new Vector2(90f, 95f), new Vector2(95f, 100f));

            // 1) AidItCameFromTheDirt captures (95,95); even if boss leaps to (115,115), Unpotted cones originate at (95,95).
            module.DispatchCastStarted(in boss, new ActorCastInfo { ActionId = AidItCameFromTheDirt, HasLocation = true, LocationXZ = new Vector2(95f, 95f), EndSec = 13f }, 10f);
            var bossLeaped = MakeBoss(new Vector2(115f, 115f));
            var sinkUnpotted = RunEmit(module, BuildWorld(11f, bossLeaped, party, 0, module.CurrentBounds));
            var unpottedCones = FindHazardsByAction(sinkUnpotted, AidTheUnpotted);
            Assert.NotEmpty(unpottedCones);
            foreach (var c in unpottedCones)
                Assert.Equal(new Vector2(95f, 95f), c.Origin);

            // 2) AidHurricaneForce emits Interrupt hint ONLY, never bogus SpecialBombarianSpecial enrage hint.
            module.ResetRun();
            module.DispatchCastStarted(in boss, new ActorCastInfo { ActionId = AidHurricaneForce, EndSec = 26f }, 20f);
            var sinkHurr = RunEmit(module, BuildWorld(21f, boss, party, 0, module.CurrentBounds));
            Assert.NotNull(sinkHurr.NextInterruptInSec);
            Assert.Null(sinkHurr.NextRaidwideInSec);
            Assert.DoesNotContain(AidSpecialBombarianSpecial, sinkHurr.KnownRaidwideActionIds.ToArray());

            // 3) Dual Stoneringer refreshes Lariat prediction facing instead of locking on first prediction.
            module.ResetRun();
            var wall = new EncounterActor { EntityId = WallId, DataId = OidWall, FacingRad = 0f, PositionYalms = new Vector3(100f, 0f, 80f) };
            module.DispatchTethered(in wall, new ActorTetherEvent { TetherId = TetherWall, TargetEntityId = BossId }, 30f);
            module.DispatchStatusGain(in boss, new ActorStatusEvent { StatusId = SidStoneringer, ExtraParam = 0x388 }, 30.5f); // -90 deg
            var sinkL1 = RunEmit(module, BuildWorld(31f, boss, party, 0, module.CurrentBounds, [wall]));
            var l1 = Assert.Single(FindHazardsByAction(sinkL1, AidLashingLariat1));
            Assert.True(l1.FacingRadians < 0f);

            module.DispatchStatusGain(in boss, new ActorStatusEvent { StatusId = SidStoneringer, ExtraParam = 0x389 }, 32f); // +90 deg
            var sinkL2 = RunEmit(module, BuildWorld(32.5f, boss, party, 0, module.CurrentBounds, [wall]));
            var l2 = Assert.Single(FindHazardsByAction(sinkL2, AidLashingLariat1));
            Assert.True(l2.FacingRadians > 0f, "Second Stoneringer must refresh Lariat prediction facing.");
        }
        finally
        {
            TryDeleteTempDir(cacheDir);
        }
    }

    [Fact]
    public void M7sExternalStrategiesAndWaymarks_ValidSchema_AndSwitchesSlaminatorSoakMode()
    {
        using var loaded = LoadM7sScript(out var cacheDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var (stratDoc, wmDoc) = AttachM7sStrategies(module);

            Assert.Equal("m7s", stratDoc.DutyKey);
            Assert.Equal("m7s", wmDoc.DutyKey);
            Assert.Equal(CfcM7s, wmDoc.MapId);
            Assert.Equal(3, stratDoc.Strategies.Count);
            Assert.Equal(3, wmDoc.Presets.Count);

            foreach (var p in stratDoc.Strategies)
            {
                Assert.Equal(8, p.RolePriorityOrder.Distinct().Count());
                Assert.Contains(wmDoc.Presets, w => w.StrategyId == p.StrategyId && w.MapId == CfcM7s);
            }

            var boss = MakeBoss(new Vector2(100f, 100f));
            var partyDps = MakeParty8(4, new Vector2(100f, 92f), new Vector2(100f, 108f), new Vector2(96f, 100f), new Vector2(104f, 100f));
            module.DispatchCastStarted(in boss, new ActorCastInfo { ActionId = AidSlaminator, HasLocation = true, LocationXZ = new Vector2(100f, 100f), EndSec = 15f }, 10f);

            // Default strategy ("all8"): Slaminator requires 8 soakers.
            module.ApplyStrategySelection(new DutyStrategySelection { StrategyId = "default" });
            var sinkDefault = RunEmit(module, BuildWorld(11f, boss, partyDps, 4, module.CurrentBounds));
            Assert.Single(sinkDefault.SlotAssignments.ToArray());
            Assert.Equal(8, sinkDefault.SlotAssignments[0].Slots[0].MinSoakers);

            // CN Moogle strategy ("tank_invuln"): non-tank avoids 8y tower circle, tank soaks 1..2.
            module.ApplyStrategySelection(new DutyStrategySelection { StrategyId = "cn_moogle" });
            var sinkCnDps = RunEmit(module, BuildWorld(11f, boss, partyDps, 4, module.CurrentBounds));
            Assert.Contains(FindHazardsByAction(sinkCnDps, AidSlaminator), h => h.Kind == HazardKind.Circle);

            var partyTank = MakeParty8(0, new Vector2(100f, 92f), new Vector2(100f, 108f), new Vector2(96f, 100f), new Vector2(104f, 100f));
            var sinkCnTank = RunEmit(module, BuildWorld(11f, boss, partyTank, 0, module.CurrentBounds));
            Assert.Single(sinkCnTank.SlotAssignments.ToArray());
            Assert.Equal(1, sinkCnTank.SlotAssignments[0].Slots[0].MinSoakers);
            Assert.Equal(2, sinkCnTank.SlotAssignments[0].Slots[0].MaxSoakers);
        }
        finally
        {
            TryDeleteTempDir(cacheDir);
        }
    }
}
