using System.Numerics;
using System.Text.Json;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Mechanics;

/// <summary>
/// M8S（啸剑 / Howling Blade，Territory 1263，CFC 1026）机制回归测试：
/// 覆盖 ChampionsCircuit 月环旋转矩阵符号修正、TerrestrialTitans 四十字与 Towerfall 逐拥有者清理、
/// TerrestrialRage/Moonbeams ReplaceLine 保留多克隆真实读条、碎岛传送门与 ImmobileSuit 门控、
/// MillennialDecay/TacticalPack 双向连线与 Alpha 坦克扇形保活、P2 超紫射线/地裂/双重风暴/八连嚎叫及外部攻略挂载。
/// </summary>
public sealed class M8sMechanicsTests
{
    private const uint TerritoryM8s = 1263u;
    private const uint CfcM8s = 1026u;

    private const uint OidBoss = 0x4727u;
    private const uint OidBossP2 = 0x472Eu;
    private const uint OidGleamingFang1 = 0x472Du;
    private const uint OidMoonlitShadow = 0x4729u;
    private const uint OidWolfOfWind1 = 0x472Au;
    private const uint OidWolfOfWind2 = 0x472Bu;
    private const uint OidWolfOfStone2 = 0x4731u;
    private const uint OidFontOfWindAether = 0x4755u;
    private const uint OidFontOfEarthAether = 0x4756u;
    private const uint OidWindVoidzone = 0x1EBD8Fu;

    private const uint AidTerrestrialTitans = 41925u;
    private const uint AidTowerfall = 41926u;
    private const uint AidFangedCrossing = 41943u;
    private const uint AidMoonbeamsBite1 = 41922u;
    private const uint AidMoonbeamsBite2 = 41923u;
    private const uint AidTrackingTremors = 41915u;
    private const uint AidProwlingGale = 41910u;
    private const uint AidStalkingStone = 41956u;
    private const uint AidAlphaStone = 41954u;
    private const uint AidPhaseChangePull = 43053u;
    private const uint AidHerosBlowVisual = 42081u;
    private const uint AidUltraviolentRay = 42077u;
    private const uint AidTwofoldTempestVisual1 = 42097u;
    private const uint AidTwofoldTempestRect = 42099u;
    private const uint AidChampionsCircuitCW = 42103u;
    private const uint AidChampionsCircuitCCW = 42104u;
    private const uint AidChampionsCircuitDonutFirst = 42106u;
    private const uint AidChampionsCircuitConeFirst = 42108u;
    private const uint AidChampionsCircuitDonutRest = 42111u;
    private const uint AidHowlingEightFirst1 = 43523u;
    private const uint AidHowlingEightFirst2 = 43524u;
    private const uint AidHowlingEightRest1 = 42133u;

    private const uint SidImmobileSuit = 2578u;
    private const uint SidBind = 2518u;
    private const uint SidWindpack = 4389u;
    private const uint SidWindborneEnd = 4392u;
    private const uint SidMagicVulnerabilityUp = 2941u;

    private const uint IconTrackingTremors = 316u;
    private const uint IconStalkingStoneWind = 23u;
    private const uint IconUltraviolentRay = 14u;

    private const uint TetherWindsOfDecayBad = 57u;
    private const uint TetherWindtether = 336u;
    private const uint TetherTwofoldTempest = 84u;

    private const ulong BossId = 0x4000_0001UL;
    private const ulong MtId = 0x1000_0001UL;
    private const ulong StId = 0x1000_0002UL;
    private const ulong H1Id = 0x1000_0003UL;
    private const ulong H2Id = 0x1000_0004UL;
    private const ulong D1Id = 0x1000_0005UL;
    private const ulong D2Id = 0x1000_0006UL;
    private const ulong D3Id = 0x1000_0007UL;
    private const ulong D4Id = 0x1000_0008UL;

    private static readonly Vector2[] PlatformCenters =
    [
        new(100f, 117.5f),
        new(83.357f, 105.408f),
        new(89.714f, 85.842f),
        new(110.286f, 85.842f),
        new(116.643f, 105.408f)
    ];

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

    private static EncounterScriptLoadResult LoadM8sScript(out string tempCacheDir)
    {
        tempCacheDir = Path.Combine(Path.GetTempPath(), $"ae4_m8s_test_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempCacheDir);
        var scriptPath = Path.Combine(FindRepoRoot(), "data", "packs", "_official", "duties", "m8s", "scripts", "M8sEncounterScript.cs");
        var compiler = new EncounterScriptCompiler();
        var loaded = compiler.CompileFromFiles([scriptPath], tempCacheDir);
        Assert.True(loaded.Succeeded, $"M8S script compile failed: {loaded.ErrorSummary}");
        Assert.NotNull(loaded.Script);
        return loaded;
    }

    private static (DutyStrategiesDocument Strat, DutyWaymarksDocument Waymarks) AttachM8sStrategies(EncounterModule module)
    {
        var root = FindRepoRoot();
        var stratPath = Path.Combine(root, "data", "packs", "_official", "duties", "m8s", "strategies.json");
        var wmPath = Path.Combine(root, "data", "packs", "_official", "duties", "m8s", "waymarks.json");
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

    private static EncounterActor MakeBoss(uint dataId, Vector2 posXZ) => new()
    {
        EntityId = BossId,
        DataId = dataId,
        PartySlot = -1,
        IsHostile = true,
        IsTargetable = true,
        InCombat = true,
        PositionYalms = new Vector3(posXZ.X, 0f, posXZ.Y)
    };

    private static EncounterActor[] MakeParty8(int selfSlot, Vector2 mtPos, Vector2 stPos, Vector2 h1Pos, Vector2 d1Pos) =>
    [
        new EncounterActor { EntityId = MtId, PartySlot = 0, PartyPosition = PartyPosition.MT, Role = JobRole.Tank, IsPlayer = true, IsLocalPlayer = selfSlot == 0, PositionYalms = new Vector3(mtPos.X, 0f, mtPos.Y) },
        new EncounterActor { EntityId = StId, PartySlot = 1, PartyPosition = PartyPosition.ST, Role = JobRole.Tank, IsPlayer = true, IsLocalPlayer = selfSlot == 1, PositionYalms = new Vector3(stPos.X, 0f, stPos.Y) },
        new EncounterActor { EntityId = H1Id, PartySlot = 2, PartyPosition = PartyPosition.H1, Role = JobRole.Healer, IsPlayer = true, IsLocalPlayer = selfSlot == 2, PositionYalms = new Vector3(h1Pos.X, 0f, h1Pos.Y) },
        new EncounterActor { EntityId = H2Id, PartySlot = 3, PartyPosition = PartyPosition.H2, Role = JobRole.Healer, IsPlayer = true, IsLocalPlayer = selfSlot == 3, PositionYalms = new Vector3(105f, 0f, 100f) },
        new EncounterActor { EntityId = D1Id, PartySlot = 4, PartyPosition = PartyPosition.D1, Role = JobRole.MeleeDps, IsPlayer = true, IsLocalPlayer = selfSlot == 4, PositionYalms = new Vector3(d1Pos.X, 0f, d1Pos.Y) },
        new EncounterActor { EntityId = D2Id, PartySlot = 5, PartyPosition = PartyPosition.D2, Role = JobRole.MeleeDps, IsPlayer = true, IsLocalPlayer = selfSlot == 5, PositionYalms = new Vector3(95f, 0f, 105f) },
        new EncounterActor { EntityId = D3Id, PartySlot = 6, PartyPosition = PartyPosition.D3, Role = JobRole.RangedDps, IsPlayer = true, IsLocalPlayer = selfSlot == 6, PositionYalms = new Vector3(95f, 0f, 95f) },
        new EncounterActor { EntityId = D4Id, PartySlot = 7, PartyPosition = PartyPosition.D4, Role = JobRole.MagicDps, IsPlayer = true, IsLocalPlayer = selfSlot == 7, PositionYalms = new Vector3(105f, 0f, 95f) }
    ];

    private static EncounterWorldView BuildWorld(float nowSec, EncounterActor boss, EncounterActor[] party, int selfSlot, ArenaBoundsSpec arena, EncounterActor[]? extraActors = null)
    {
        EncounterActor[] actors = extraActors is { Length: > 0 } ? [boss, .. party, .. extraActors] : [boss, .. party];
        return new EncounterWorldView
        {
            NowSec = nowSec,
            TerritoryId = TerritoryM8s,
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

    private static List<HazardPrimitive> FindHazardsByActions(EncounterMechanicSink sink, uint aid1, uint aid2)
    {
        var result = new List<HazardPrimitive>();
        var hazards = sink.Hazards;
        var meta = sink.HazardMeta;
        for (var i = 0; i < hazards.Length; i++)
        {
            if (meta[i].ActionId == aid1 || meta[i].ActionId == aid2)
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

    private static void ActivateP2AllPlatformsAndPortals(EncounterModule module, float nowSec)
    {
        for (var idx = 0x16; idx <= 0x1A; idx++)
            module.DispatchMapEffect(new MapEffectEvent { Index = (byte)idx, State = 0x00020001u, ObservedAtSec = nowSec });
        for (var idx = 0x02; idx <= 0x0B; idx++)
            module.DispatchMapEffect(new MapEffectEvent { Index = (byte)idx, State = 0x00020001u, ObservedAtSec = nowSec });
    }

    [Fact]
    public void M8sChampionsCircuit_DonutRotatesCorrectlyOnPlatforms_CWAndCCW()
    {
        using var loaded = LoadM8sScript(out var cacheDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var boss = MakeBoss(OidBossP2, new Vector2(100f, 100f));
            var party = MakeParty8(0, PlatformCenters[0], PlatformCenters[1], PlatformCenters[2], PlatformCenters[3]);

            // Clockwise: Platform 0 (100, 117.5) -> Platform 1 (83.357, 105.408) -> Platform 2 (89.714, 85.842).
            module.DispatchCastStarted(in boss, new ActorCastInfo { ActionId = AidChampionsCircuitCW, EndSec = 15f }, 10f);
            module.DispatchCastStarted(in boss, new ActorCastInfo { ActionId = AidChampionsCircuitDonutFirst, HasLocation = true, LocationXZ = PlatformCenters[0], EndSec = 18f }, 10f);
            module.DispatchCastStarted(in boss, new ActorCastInfo { ActionId = AidChampionsCircuitConeFirst, HasLocation = true, LocationXZ = new Vector2(100f, 100f), RotationRad = 0f, EndSec = 18f }, 10f);

            var sinkW1 = RunEmit(module, BuildWorld(12f, boss, party, 0, module.CurrentBounds));
            var futureDonut = Assert.Single(sinkW1.FutureHazards.ToArray(), h => h.Kind == HazardKind.Donut);
            Assert.True(Vector2.Distance(futureDonut.Origin, PlatformCenters[1]) < 0.05f,
                $"CW Future Donut must land on Platform 1 {PlatformCenters[1]}, got {futureDonut.Origin}.");

            // Wave 1 finishes -> Wave 2 active Donut must land on Platform 1.
            module.DispatchCastFinished(in boss, new ActorCastInfo { ActionId = AidChampionsCircuitDonutFirst, HasLocation = true, LocationXZ = PlatformCenters[0], EndSec = 18f }, 18f);
            var sinkW2 = RunEmit(module, BuildWorld(18.5f, boss, party, 0, module.CurrentBounds));
            var activeW2Donut = Assert.Single(sinkW2.Hazards.ToArray(), h => h.Kind == HazardKind.Donut);
            Assert.True(Vector2.Distance(activeW2Donut.Origin, PlatformCenters[1]) < 0.05f,
                $"CW Wave 2 Donut must land on Platform 1 {PlatformCenters[1]}, got {activeW2Donut.Origin}.");

            // Wave 2 finishes -> Wave 3 active Donut must land on Platform 2.
            module.DispatchCastFinished(in boss, new ActorCastInfo { ActionId = AidChampionsCircuitDonutRest, HasLocation = true, LocationXZ = PlatformCenters[1], EndSec = 22.4f }, 22.4f);
            var sinkW3 = RunEmit(module, BuildWorld(23f, boss, party, 0, module.CurrentBounds));
            var activeW3Donut = Assert.Single(sinkW3.Hazards.ToArray(), h => h.Kind == HazardKind.Donut);
            Assert.True(Vector2.Distance(activeW3Donut.Origin, PlatformCenters[2]) < 0.05f,
                $"CW Wave 3 Donut must land on Platform 2 {PlatformCenters[2]}, got {activeW3Donut.Origin}.");

            // Counter-clockwise: Platform 0 -> Platform 4 (116.643, 105.408).
            module.ResetRun();
            module.DispatchCastStarted(in boss, new ActorCastInfo { ActionId = AidChampionsCircuitCCW, EndSec = 45f }, 40f);
            module.DispatchCastStarted(in boss, new ActorCastInfo { ActionId = AidChampionsCircuitDonutFirst, HasLocation = true, LocationXZ = PlatformCenters[0], EndSec = 48f }, 40f);
            module.DispatchCastFinished(in boss, new ActorCastInfo { ActionId = AidChampionsCircuitDonutFirst, HasLocation = true, LocationXZ = PlatformCenters[0], EndSec = 48f }, 48f);

            var sinkCcw = RunEmit(module, BuildWorld(48.5f, boss, party, 0, module.CurrentBounds));
            var ccwW2Donut = Assert.Single(sinkCcw.Hazards.ToArray(), h => h.Kind == HazardKind.Donut);
            Assert.True(Vector2.Distance(ccwW2Donut.Origin, PlatformCenters[4]) < 0.05f,
                $"CCW Wave 2 Donut must land on Platform 4 {PlatformCenters[4]}, got {ccwW2Donut.Origin}.");
        }
        finally
        {
            TryDeleteTempDir(cacheDir);
        }
    }

    [Fact]
    public void M8sTerrestrialTitans_PreservesAllFourCrosses_ClearsPerOwner_AndTowerfallReplacesPredictionsRegardlessOfCount()
    {
        using var loaded = LoadM8sScript(out var cacheDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var boss = MakeBoss(OidBoss, new Vector2(100f, 100f));
            var party = MakeParty8(0, new Vector2(100f, 95f), new Vector2(100f, 105f), new Vector2(95f, 100f), new Vector2(105f, 100f));

            var fangs = new[]
            {
                new EncounterActor { EntityId = 0x5101UL, DataId = OidGleamingFang1, PositionYalms = new Vector3(92f, 0f, 92f) },
                new EncounterActor { EntityId = 0x5102UL, DataId = OidGleamingFang1, PositionYalms = new Vector3(108f, 0f, 92f) },
                new EncounterActor { EntityId = 0x5103UL, DataId = OidGleamingFang1, PositionYalms = new Vector3(92f, 0f, 108f) },
                new EncounterActor { EntityId = 0x5104UL, DataId = OidGleamingFang1, PositionYalms = new Vector3(108f, 0f, 108f) }
            };

            // All 4 adds cast AidFangedCrossing simultaneously -> must preserve all 4 crosses.
            for (var i = 0; i < fangs.Length; i++)
            {
                module.DispatchCastStarted(in fangs[i], new ActorCastInfo
                {
                    ActionId = AidFangedCrossing,
                    LocationXZ = fangs[i].PosXZ,
                    RotationRad = 0f,
                    EndSec = 15f
                }, 10f);
            }
            var sink4 = RunEmit(module, BuildWorld(11f, boss, party, 0, module.CurrentBounds, fangs));
            Assert.Equal(4, FindHazardsByAction(sink4, AidFangedCrossing).Count);

            // Finishing 1 add removes ONLY that add's cross (3 remain).
            module.DispatchCastFinished(in fangs[0], new ActorCastInfo { ActionId = AidFangedCrossing, EndSec = 15f }, 15f);
            var sink3 = RunEmit(module, BuildWorld(15.1f, boss, party, 0, module.CurrentBounds, fangs));
            Assert.Equal(3, FindHazardsByAction(sink3, AidFangedCrossing).Count);

            // Only 1 AidTerrestrialTitans spawns 2 predictions (count=2 != 4); real AidTowerfall casts must cleanly replace predictions.
            module.ResetRun();
            var pillar1 = new EncounterActor { EntityId = 0x5201UL, PositionYalms = new Vector3(93f, 0f, 100f) };
            var pillar2 = new EncounterActor { EntityId = 0x5202UL, PositionYalms = new Vector3(107f, 0f, 100f) };
            module.DispatchCastStarted(in pillar1, new ActorCastInfo { ActionId = AidTerrestrialTitans, LocationXZ = pillar1.PosXZ, RotationRad = 0f, EndSec = 24f }, 20f);
            module.DispatchCastFinished(in pillar1, new ActorCastInfo { ActionId = AidTerrestrialTitans, EndSec = 24f }, 24f);

            module.DispatchCastStarted(in pillar1, new ActorCastInfo { ActionId = AidTowerfall, LocationXZ = pillar1.PosXZ, RotationRad = 0f, EndSec = 32f }, 28f);
            module.DispatchCastStarted(in pillar2, new ActorCastInfo { ActionId = AidTowerfall, LocationXZ = pillar2.PosXZ, RotationRad = MathF.PI, EndSec = 32f }, 28f);
            var sinkTf = RunEmit(module, BuildWorld(29f, boss, party, 0, module.CurrentBounds));
            Assert.Equal(2, FindHazardsByAction(sinkTf, AidTowerfall).Count);

            module.DispatchCastFinished(in pillar1, new ActorCastInfo { ActionId = AidTowerfall, EndSec = 32f }, 32f);
            var sinkTf1 = RunEmit(module, BuildWorld(32.1f, boss, party, 0, module.CurrentBounds));
            Assert.Single(FindHazardsByAction(sinkTf1, AidTowerfall));
        }
        finally
        {
            TryDeleteTempDir(cacheDir);
        }
    }

    [Fact]
    public void M8sTerrestrialRageAndMoonbeams_ReplaceLine_PreservesAllFourRealClones()
    {
        using var loaded = LoadM8sScript(out var cacheDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var boss = MakeBoss(OidBoss, new Vector2(100f, 100f));
            var party = MakeParty8(0, new Vector2(100f, 95f), new Vector2(100f, 105f), new Vector2(95f, 100f), new Vector2(105f, 100f));

            var clones = new[]
            {
                new EncounterActor { EntityId = 0x5301UL, DataId = OidMoonlitShadow, FacingRad = 0f, PositionYalms = new Vector3(100f, 0f, 88f) },
                new EncounterActor { EntityId = 0x5302UL, DataId = OidMoonlitShadow, FacingRad = MathF.PI * 0.5f, PositionYalms = new Vector3(88f, 0f, 100f) },
                new EncounterActor { EntityId = 0x5303UL, DataId = OidMoonlitShadow, FacingRad = MathF.PI, PositionYalms = new Vector3(100f, 0f, 112f) },
                new EncounterActor { EntityId = 0x5304UL, DataId = OidMoonlitShadow, FacingRad = -MathF.PI * 0.5f, PositionYalms = new Vector3(112f, 0f, 100f) }
            };

            // Emit model-state predictions for clone 1..4, then real casts for clone 1..4 (plus verify without predictions too).
            for (var i = 0; i < clones.Length; i++)
                module.DispatchActorModelStateChanged(in clones[i], 0, 6, 10f);

            for (var i = 0; i < clones.Length; i++)
            {
                module.DispatchCastStarted(in clones[i], new ActorCastInfo
                {
                    ActionId = i % 2 == 0 ? AidMoonbeamsBite1 : AidMoonbeamsBite2,
                    LocationXZ = clones[i].PosXZ,
                    RotationRad = clones[i].FacingRad,
                    EndSec = 18f + i * 2f
                }, 14f);
            }

            var sink = RunEmit(module, BuildWorld(15f, boss, party, 0, module.CurrentBounds, clones));
            var moonHazards = FindHazardsByActions(sink, AidMoonbeamsBite1, AidMoonbeamsBite2);
            Assert.Equal(4, moonHazards.Count);

            // Also verify 4 real casts arriving with ZERO prior predictions don't overwrite each other.
            module.ResetRun();
            for (var i = 0; i < clones.Length; i++)
            {
                module.DispatchCastStarted(in clones[i], new ActorCastInfo
                {
                    ActionId = AidMoonbeamsBite1,
                    LocationXZ = clones[i].PosXZ,
                    RotationRad = clones[i].FacingRad,
                    EndSec = 30f + i * 2f
                }, 25f);
            }
            var sinkNoPred = RunEmit(module, BuildWorld(26f, boss, party, 0, module.CurrentBounds, clones));
            Assert.Equal(4, FindHazardsByAction(sinkNoPred, AidMoonbeamsBite1).Count);
        }
        finally
        {
            TryDeleteTempDir(cacheDir);
        }
    }

    [Fact]
    public void M8sArenaAndTeleporters_FiltersDestroyedIslandPortals_AndGatesOnImmobileSuit()
    {
        using var loaded = LoadM8sScript(out var cacheDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var boss = MakeBoss(OidBossP2, new Vector2(100f, 100f));
            ActivateP2AllPlatformsAndPortals(module, 10f);

            var party = MakeParty8(0, PlatformCenters[1], PlatformCenters[2], PlatformCenters[3], PlatformCenters[4]);
            var sinkAll = RunEmit(module, BuildWorld(11f, boss, party, 0, module.CurrentBounds));
            Assert.Equal(10, sinkAll.Affordances.Length);

            // Destroy Platform 0 (MapEffect 0x16 state 0x00080004) -> all portals touching Island 0 must be suppressed.
            module.DispatchMapEffect(new MapEffectEvent { Index = 0x16, State = 0x00080004u, ObservedAtSec = 12f });
            var sinkDestroyed = RunEmit(module, BuildWorld(12.5f, boss, party, 0, module.CurrentBounds));
            Assert.True(sinkDestroyed.Affordances.Length < 10);
            Assert.DoesNotContain(sinkDestroyed.Affordances.ToArray(), a => a.FromIslandId == 0 || a.ToIslandId == 0);

            // ImmobileSuit on local player -> 0 portal affordances emitted (prevents pathfinder planning unusable jump).
            module.DispatchStatusGain(in party[0], new ActorStatusEvent { StatusId = SidImmobileSuit, RemainingSec = 3f }, 13f);
            var sinkImmobile = RunEmit(module, BuildWorld(13.5f, boss, party, 0, module.CurrentBounds));
            Assert.Empty(sinkImmobile.Affordances.ToArray());
        }
        finally
        {
            TryDeleteTempDir(cacheDir);
        }
    }

    [Fact]
    public void M8sMillennialDecayAndTacticalPack_BidirectionalTethers_TremorsClear_AndAlphaConesIndependent()
    {
        using var loaded = LoadM8sScript(out var cacheDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var boss = MakeBoss(OidBoss, new Vector2(100f, 100f));
            var wolf1 = new EncounterActor { EntityId = 0x5401UL, DataId = OidWolfOfWind1, PartySlot = -1, IsHostile = true, PositionYalms = new Vector3(90f, 0f, 100f) };
            var party = MakeParty8(4, new Vector2(100f, 92f), new Vector2(100f, 108f), new Vector2(96f, 100f), new Vector2(108f, 100f));

            // 1) MillennialDecay: Player -> Wolf reverse tether must still bind CoupledBand & forbid tower soak.
            module.DispatchTethered(in party[4], new ActorTetherEvent { TetherId = TetherWindsOfDecayBad, TargetEntityId = wolf1.EntityId }, 10f);
            module.DispatchCastStarted(in boss, new ActorCastInfo { ActionId = AidProwlingGale, LocationXZ = new Vector2(100f, 90f), EndSec = 18f }, 11f);
            var sinkDecay = RunEmit(module, BuildWorld(12f, boss, party, 4, module.CurrentBounds, [wolf1]));
            Assert.Contains(sinkDecay.CoupledBands.ToArray(), b => b.PartnerEntityId == wolf1.EntityId);
            Assert.Single(sinkDecay.SlotAssignments.ToArray());
            Assert.True(sinkDecay.SlotAssignments[0].Slots[0].ForbiddenPartyMask.Has(4));

            // 2) TrackingTremors clears after 8 EventCast hits.
            module.DispatchEventIcon(in party[2], IconTrackingTremors, H1Id, 20f);
            var sinkTrBefore = RunEmit(module, BuildWorld(21f, boss, party, 4, module.CurrentBounds, [wolf1]));
            Assert.True(sinkTrBefore.HasGoal);
            for (var hit = 0; hit < 8; hit++)
                module.DispatchEventCast(in boss, new ActorCastInfo { ActionId = AidTrackingTremors, TargetEntityId = H1Id }, 22f + hit * 0.6f);
            var sinkTrAfter = RunEmit(module, BuildWorld(27f, boss, party, 4, module.CurrentBounds, [wolf1]));
            Assert.False(sinkTrAfter.HasGoal, "TrackingTremors must clear after 8 EventCast hits.");

            // 3) TacticalPack: Wolf -> Player reverse tether sets _windpack; AlphaStone tank cone persists after StalkingStone resolves; wrong-element orb avoided.
            module.ResetRun();
            var windWolf = new EncounterActor { EntityId = 0x5501UL, DataId = OidWolfOfWind2, PartySlot = -1, IsHostile = true, PositionYalms = new Vector3(92f, 0f, 100f) };
            var stoneWolf = new EncounterActor { EntityId = 0x5502UL, DataId = OidWolfOfStone2, PartySlot = -1, IsHostile = true, PositionYalms = new Vector3(108f, 0f, 100f) };
            var earthOrb = new EncounterActor { EntityId = 0x5503UL, DataId = OidFontOfEarthAether, PartySlot = -1, PositionYalms = new Vector3(102f, 0f, 106f) };
            var partyD1 = MakeParty8(4, new Vector2(108f, 94f), new Vector2(92f, 106f), new Vector2(100f, 100f), new Vector2(104f, 100f));

            // Reverse direction: WindWolf -> D1 and WindWolf -> MT.
            module.DispatchTethered(in windWolf, new ActorTetherEvent { TetherId = TetherWindtether, TargetEntityId = D1Id }, 30f);
            module.DispatchTethered(in windWolf, new ActorTetherEvent { TetherId = TetherWindtether, TargetEntityId = MtId }, 30f);
            module.DispatchStatusGain(in partyD1[4], new ActorStatusEvent { StatusId = SidWindborneEnd, RemainingSec = 7f }, 30.5f);
            module.DispatchEventIcon(in boss, IconStalkingStoneWind, D1Id, 31f);

            // Resolve DPS StalkingStone immediately -> AlphaStone tank cone must STILL be emitted!
            module.DispatchEventCast(in stoneWolf, new ActorCastInfo { ActionId = AidStalkingStone, TargetEntityId = D1Id }, 33f);
            var sinkPack = RunEmit(module, BuildWorld(33.5f, boss, partyD1, 4, module.CurrentBounds, [windWolf, stoneWolf, earthOrb]));
            Assert.Contains(sinkPack.PriorityTargets.ToArray(), pt => pt.DataId == OidWolfOfStone2 && pt.Kind == PriorityTargetKind.FocusAdd);
            Assert.Contains(sinkPack.ForbiddenTargets.ToArray(), pt => pt.DataId == OidWolfOfWind2 && pt.Kind == PriorityTargetKind.Forbidden);
            Assert.Contains(FindHazardsByAction(sinkPack, AidAlphaStone), h => h.Kind == HazardKind.Cone);
            Assert.Contains(sinkPack.Hazards.ToArray(), h => h.Kind == HazardKind.Circle && Vector2.Distance(h.Origin, earthOrb.PosXZ) < 0.1f);
        }
        finally
        {
            TryDeleteTempDir(cacheDir);
        }
    }

    [Fact]
    public void M8sP2Core_Twofold_HowlingEight_OwnedIds_AndExternalStrategies()
    {
        using var loaded = LoadM8sScript(out var cacheDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var (stratDoc, wmDoc) = AttachM8sStrategies(module);
            Assert.Equal("m8s", stratDoc.DutyKey);
            Assert.Equal("m8s", wmDoc.DutyKey);
            Assert.Equal(CfcM8s, wmDoc.MapId);
            Assert.Equal(3, stratDoc.Strategies.Count);
            Assert.Equal(3, wmDoc.Presets.Count);
            foreach (var p in stratDoc.Strategies)
            {
                Assert.Equal(8, p.RolePriorityOrder.Distinct().Count());
                Assert.Contains(wmDoc.Presets, w => w.StrategyId == p.StrategyId && w.MapId == CfcM8s);
            }

            var boss = MakeBoss(OidBossP2, new Vector2(100f, 100f));
            ActivateP2AllPlatformsAndPortals(module, 10f);

            // 1) Owned IDs include PhaseChangePull (43053) and HerosBlowVisual (42081).
            var partyMt = MakeParty8(0, PlatformCenters[0], PlatformCenters[1], PlatformCenters[2], PlatformCenters[3]);
            var sinkOwned = RunEmit(module, BuildWorld(11f, boss, partyMt, 0, module.CurrentBounds));
            Assert.Contains(AidPhaseChangePull, sinkOwned.EngineOwnedActionIds.ToArray());
            Assert.Contains(AidHerosBlowVisual, sinkOwned.EngineOwnedActionIds.ToArray());

            // 2) UltraviolentRay gives distinct 1-per-platform anchors to marked MT vs ST.
            module.DispatchEventIcon(in boss, IconUltraviolentRay, MtId, 12f);
            module.DispatchEventIcon(in boss, IconUltraviolentRay, StId, 12f);
            var sinkUvMt = RunEmit(module, BuildWorld(13f, boss, partyMt, 0, module.CurrentBounds));
            var partySt = MakeParty8(1, PlatformCenters[0], PlatformCenters[1], PlatformCenters[2], PlatformCenters[3]);
            var sinkUvSt = RunEmit(module, BuildWorld(13f, boss, partySt, 1, module.CurrentBounds));
            Assert.True(sinkUvMt.HasGoal && sinkUvSt.HasGoal);
            Assert.NotEqual(sinkUvMt.Goal.TargetPosition, sinkUvSt.Goal.TargetPosition);

            // 3) TwofoldTempest: wave 1 EventCast keeps wave 2 active; voidzone removed by position; courier gets empty platform goal.
            module.ResetRun();
            ActivateP2AllPlatformsAndPortals(module, 20f);
            var vz0 = new EncounterActor { EntityId = 0x5601UL, DataId = OidWindVoidzone, PositionYalms = new Vector3(PlatformCenters[0].X, 0f, PlatformCenters[0].Y) };
            var vz2 = new EncounterActor { EntityId = 0x5602UL, DataId = OidWindVoidzone, PositionYalms = new Vector3(PlatformCenters[2].X, 0f, PlatformCenters[2].Y) };
            module.DispatchActorCreated(in vz0, 21f);
            module.DispatchActorCreated(in vz2, 21.1f);
            module.DispatchActorEState(in vz2, 0x004, 21.5f); // Removes vz2, NOT vz0!
            module.DispatchCastStarted(in boss, new ActorCastInfo { ActionId = AidTwofoldTempestVisual1, EndSec = 28f }, 21f);
            module.DispatchEventCast(in boss, new ActorCastInfo { ActionId = AidTwofoldTempestRect }, 28.2f); // Wave 1 of 4
            module.DispatchTethered(in boss, new ActorTetherEvent { TetherId = TetherTwofoldTempest, TargetEntityId = MtId }, 28.5f);

            var sinkTf = RunEmit(module, BuildWorld(29f, boss, partyMt, 0, module.CurrentBounds));
            Assert.Contains(sinkTf.Hazards.ToArray(), h => h.Kind == HazardKind.Circle && Vector2.Distance(h.Origin, PlatformCenters[0]) < 0.1f);
            Assert.DoesNotContain(sinkTf.Hazards.ToArray(), h => h.Kind == HazardKind.Circle && Vector2.Distance(h.Origin, PlatformCenters[2]) < 0.1f);
            Assert.True(sinkTf.HasGoal, "TwofoldTempest tether courier must get empty-platform drop goal.");
            Assert.True(Vector2.Distance(sinkTf.Goal.TargetPosition, PlatformCenters[0]) > 5f, "Courier must avoid platform with active voidzone.");

            // 4) HowlingEight: wave 2 timeout does NOT desync wave index; default has MT soak wave 2, cn_moogle has ST soak wave 2; non-soaker gets next-platform goal.
            module.ResetRun();
            ActivateP2AllPlatformsAndPortals(module, 40f);
            module.ApplyStrategySelection(new DutyStrategySelection { StrategyId = "default" });
            module.DispatchCastStarted(in boss, new ActorCastInfo { ActionId = AidHowlingEightFirst1, HasLocation = true, LocationXZ = PlatformCenters[0], EndSec = 45f }, 41f);
            module.DispatchCastStarted(in boss, new ActorCastInfo { ActionId = AidHowlingEightRest1, HasLocation = true, LocationXZ = PlatformCenters[1], EndSec = 52f }, 48f); // Wave 2
            // Simulate timeout at t=54s, then follow-up hit on SAME Platform 1 (must stay Wave 2, NOT increment to Wave 3!).
            _ = RunEmit(module, BuildWorld(54f, boss, partyMt, 0, module.CurrentBounds));
            module.DispatchCastStarted(in boss, new ActorCastInfo { ActionId = AidHowlingEightFirst2, HasLocation = true, LocationXZ = PlatformCenters[1], EndSec = 56f }, 54.5f);

            var sinkH8MtDefault = RunEmit(module, BuildWorld(55f, boss, partyMt, 0, module.CurrentBounds));
            Assert.Equal(GoalHintKind.SoakDisk, sinkH8MtDefault.LastGoalHintKind);
            var sinkH8StDefault = RunEmit(module, BuildWorld(55f, boss, partySt, 1, module.CurrentBounds));
            Assert.Equal(GoalHintKind.PointAnchor, sinkH8StDefault.LastGoalHintKind); // Non-soaker proactively rotates to next platform.

            // Switch to cn_moogle ("81128_st_first"): on Wave 2, ST soaks and MT rotates!
            module.ApplyStrategySelection(new DutyStrategySelection { StrategyId = "cn_moogle" });
            var sinkH8StCn = RunEmit(module, BuildWorld(55f, boss, partySt, 1, module.CurrentBounds));
            Assert.Equal(GoalHintKind.SoakDisk, sinkH8StCn.LastGoalHintKind);
        }
        finally
        {
            TryDeleteTempDir(cacheDir);
        }
    }
}
