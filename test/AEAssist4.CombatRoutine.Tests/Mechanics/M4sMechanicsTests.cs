using System.Numerics;
using System.Text.Json;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Mechanics;

/// <summary>
/// M4S（雷霆魔女 / Wicked Thunder，Territory 1232，CFC 992）机制回归测试：
/// 覆盖 ElectrifyingWitchHunt 双线阵与半宽 8y、Widening/Narrowing 不跳过已引导目标与同步计时、
/// IonCluster 坦克在前人群在后与极性清除、ChainLightning 24 槽按波次分组与超时清理、
/// SunriseSabbath 二波踩塔防覆盖与炮位职能拆分/踩塔人不跳射束、ElectropeEdge 12 格逐格清理与旋转 X 轴平手、
/// Midnight/Twilight 按波次分组、ElectropeTransplant 延迟分散、AetherialConversion 二击前瞻及外部攻略/标点挂载。
/// </summary>
public sealed class M4sMechanicsTests
{
    private const uint TerritoryM4s = 1232u;
    private const uint CfcM4s = 992u;
    private const uint OidBossP1 = 0x43AAu;
    private const uint OidBossP2 = 0x43AEu;
    private const uint OidWickedReplica = 0x43ABu;

    private const uint AidWrathOfZeus = 38383u;
    private const uint AidElectrifyingWitchHuntBurst = 38378u;
    private const uint AidWideningWitchHunt = 38368u;
    private const uint AidWitchHuntAoe = 38372u;
    private const uint AidLightningCageAoe = 38351u;
    private const uint AidLightningCageWitchgleamAoe = 38790u;
    private const uint AidLightningCageSpark2 = 38347u;
    private const uint AidLightningCageSpark3 = 38348u;
    private const uint AidPositronStream = 38360u;
    private const uint AidNegatronStream = 38361u;
    private const uint AidFulminousField = 37118u;
    private const uint AidFulminousFieldRest = 39117u;
    private const uint AidConductionPoint = 39118u;
    private const uint AidAetherialConversionHitLR = 38402u;
    private const uint AidTailThrust1HitL = 38406u;
    private const uint AidTailThrust = 38414u;
    private const uint AidTwilightSidewiseR = 38441u;
    private const uint AidMidnightWickedCannon = 38436u;
    private const uint AidChainLightningAoeFirst = 38426u;
    private const uint AidChainLightningAoeRest = 38427u;
    private const uint AidWickedSpecialCenterAoe = 38417u;
    private const uint AidSunriseSabbath = 39610u;
    private const uint AidSunrisePositron1 = 38437u;
    private const uint AidSunriseNegatron1 = 38438u;
    private const uint AidSoaringSoulpress1 = 38440u;
    private const uint AidSoaringSoulpress2 = 39259u;

    private const uint SidForkedLightning = 587u;
    private const uint SidMarker = 2970u;
    private const uint SidElectricalCondenser = 3999u;
    private const uint SidPositron = 4000u;
    private const uint SidNegatron = 4001u;
    private const uint SidRemoteCurrent = 4002u;

    private const uint TetherChainLightning1 = 279u;

    private const ulong BossId = 0x4000_0001UL;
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

    private static EncounterScriptLoadResult LoadM4sScript(out string tempCacheDir)
    {
        tempCacheDir = Path.Combine(Path.GetTempPath(), $"ae4_m4s_test_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempCacheDir);
        var scriptPath = Path.Combine(FindRepoRoot(), "data", "packs", "_official", "duties", "m4s", "scripts", "M4sEncounterScript.cs");
        var compiler = new EncounterScriptCompiler();
        var loaded = compiler.CompileFromFiles([scriptPath], tempCacheDir);
        Assert.True(loaded.Succeeded, $"M4S script compile failed: {loaded.ErrorSummary}");
        Assert.NotNull(loaded.Script);
        return loaded;
    }

    private static (DutyStrategiesDocument Strat, DutyWaymarksDocument Waymarks) AttachM4sStrategies(EncounterModule module)
    {
        var root = FindRepoRoot();
        var stratPath = Path.Combine(root, "data", "packs", "_official", "duties", "m4s", "strategies.json");
        var wmPath = Path.Combine(root, "data", "packs", "_official", "duties", "m4s", "waymarks.json");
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

    private static EncounterActor MakeBoss(Vector2 posXZ, bool p2 = false) => new()
    {
        EntityId = BossId,
        DataId = p2 ? OidBossP2 : OidBossP1,
        PartySlot = -1,
        IsHostile = true,
        IsTargetable = true,
        InCombat = true,
        PositionYalms = new Vector3(posXZ.X, 0f, posXZ.Y)
    };

    private static EncounterActor[] MakeParty8(int selfSlot, Vector2? center = null, Vector2? mtOverride = null, Vector2? d1Override = null)
    {
        var c = center ?? new Vector2(100f, 100f);
        var mt = mtOverride ?? new Vector2(c.X, c.Y - 6f);
        var d1 = d1Override ?? new Vector2(c.X - 6f, c.Y + 6f);
        return
        [
            new EncounterActor { EntityId = MtId, PartySlot = 0, PartyPosition = PartyPosition.MT, Role = JobRole.Tank, IsPlayer = true, IsLocalPlayer = selfSlot == 0, PositionYalms = new Vector3(mt.X, 0f, mt.Y) },
            new EncounterActor { EntityId = StId, PartySlot = 1, PartyPosition = PartyPosition.ST, Role = JobRole.Tank, IsPlayer = true, IsLocalPlayer = selfSlot == 1, PositionYalms = new Vector3(c.X, 0f, c.Y + 6f) },
            new EncounterActor { EntityId = H1Id, PartySlot = 2, PartyPosition = PartyPosition.H1, Role = JobRole.Healer, IsPlayer = true, IsLocalPlayer = selfSlot == 2, PositionYalms = new Vector3(c.X - 8f, 0f, c.Y) },
            new EncounterActor { EntityId = H2Id, PartySlot = 3, PartyPosition = PartyPosition.H2, Role = JobRole.Healer, IsPlayer = true, IsLocalPlayer = selfSlot == 3, PositionYalms = new Vector3(c.X + 8f, 0f, c.Y) },
            new EncounterActor { EntityId = D1Id, PartySlot = 4, PartyPosition = PartyPosition.D1, Role = JobRole.MeleeDps, IsPlayer = true, IsLocalPlayer = selfSlot == 4, PositionYalms = new Vector3(d1.X, 0f, d1.Y) },
            new EncounterActor { EntityId = D2Id, PartySlot = 5, PartyPosition = PartyPosition.D2, Role = JobRole.MeleeDps, IsPlayer = true, IsLocalPlayer = selfSlot == 5, PositionYalms = new Vector3(c.X + 6f, 0f, c.Y + 6f) },
            new EncounterActor { EntityId = D3Id, PartySlot = 6, PartyPosition = PartyPosition.D3, Role = JobRole.RangedDps, IsPlayer = true, IsLocalPlayer = selfSlot == 6, PositionYalms = new Vector3(c.X - 10f, 0f, c.Y - 6f) },
            new EncounterActor { EntityId = D4Id, PartySlot = 7, PartyPosition = PartyPosition.D4, Role = JobRole.MagicDps, IsPlayer = true, IsLocalPlayer = selfSlot == 7, PositionYalms = new Vector3(c.X + 10f, 0f, c.Y - 6f) }
        ];
    }

    private static EncounterWorldView BuildWorld(float nowSec, EncounterActor boss, EncounterActor[] party, int selfSlot, ArenaBoundsSpec arena, EncounterActor[]? extraActors = null)
    {
        EncounterActor[] actors = extraActors is { Length: > 0 } ? [boss, .. party, .. extraActors] : [boss, .. party];
        return new EncounterWorldView
        {
            NowSec = nowSec,
            TerritoryId = TerritoryM4s,
            Player = party[selfSlot],
            PlayerSlot = selfSlot,
            PrimaryBoss = boss,
            HasPrimaryBoss = true,
            Party = party,
            Actors = actors,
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
        var meta = sink.HazardMeta;
        for (var i = 0; i < hazards.Length; i++)
        {
            if (meta[i].ActionId == actionId)
                list.Add(hazards[i]);
        }
        return list;
    }

    [Fact]
    public void M4sElectrifyingWitchHunt_EmitsBothSimultaneousBursts_WithHalfWidth8_AndNearFarAnchor()
    {
        using var loaded = LoadM4sScript(out var cacheDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var boss = MakeBoss(new Vector2(100f, 100f));
            var caster1 = new EncounterActor { EntityId = 0x5101UL, PositionYalms = new Vector3(88f, 0f, 80f) };
            var caster2 = new EncounterActor { EntityId = 0x5102UL, PositionYalms = new Vector3(112f, 0f, 80f) };
            var party = MakeParty8(0);

            module.DispatchCastStarted(in caster1, new ActorCastInfo { ActionId = AidElectrifyingWitchHuntBurst, HasLocation = true, LocationXZ = new Vector2(88f, 80f), RotationRad = 0f, EndSec = 16f }, 10f);
            module.DispatchCastStarted(in caster2, new ActorCastInfo { ActionId = AidElectrifyingWitchHuntBurst, HasLocation = true, LocationXZ = new Vector2(112f, 80f), RotationRad = 0f, EndSec = 16f }, 10f);

            var sink2 = RunEmit(module, BuildWorld(11f, boss, party, 0, module.CurrentBounds));
            var bursts = FindHazardsByAction(sink2, AidElectrifyingWitchHuntBurst);
            Assert.Equal(2, bursts.Count);
            Assert.NotEqual(bursts[0].Id, bursts[1].Id);
            foreach (var b in bursts)
            {
                Assert.Equal(8f, b.Param2, 2);
                Assert.True(b.StartSec >= 15.6f);
            }

            // Finishing caster1 must preserve caster2.
            module.DispatchEventCast(in caster1, new ActorCastInfo { ActionId = AidElectrifyingWitchHuntBurst, HasLocation = true, LocationXZ = new Vector2(88f, 80f) }, 16f);
            var sink1 = RunEmit(module, BuildWorld(16.05f, boss, party, 0, module.CurrentBounds));
            var rem = Assert.Single(FindHazardsByAction(sink1, AidElectrifyingWitchHuntBurst));
            Assert.Equal(new Vector2(112f, 80f), rem.Origin);

            // Near bait marker (0x2F6) + ForkedLightning on MT -> MT (non-baiter) gets outer anchor, D1 (baiter) gets inner anchor.
            module.DispatchStatusGain(in party[0], new ActorStatusEvent { StatusId = SidForkedLightning, RemainingSec = 6f }, 17f);
            module.DispatchStatusGain(in boss, new ActorStatusEvent { StatusId = SidMarker, ExtraParam = 0x2F6, RemainingSec = 6f }, 17f);

            var sinkMt = RunEmit(module, BuildWorld(18f, boss, party, 0, module.CurrentBounds));
            Assert.True(sinkMt.HasGoal);
            Assert.True(Vector2.Distance(sinkMt.Goal.TargetPosition, new Vector2(100f, 100f)) > 11f, "ForkedLightning holder must stay far on Near bait.");

            var partyD1 = MakeParty8(4);
            var sinkD1 = RunEmit(module, BuildWorld(18f, boss, partyD1, 4, module.CurrentBounds));
            Assert.True(sinkD1.HasGoal);
            Assert.True(Vector2.Distance(sinkD1.Goal.TargetPosition, new Vector2(100f, 100f)) < 6f, "Eligible baiter must stand near on Near bait.");
        }
        finally
        {
            TryDeleteTempDir(cacheDir);
        }
    }

    [Fact]
    public void M4sWideningNarrowingWitchHunt_DoesNotSkipAlreadyBaitedPlayers_AndSyncsStepTimer()
    {
        using var loaded = LoadM4sScript(out var cacheDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var boss = MakeBoss(new Vector2(100f, 100f));

            // Start WideningWitchHunt (EndSec=24 -> step 0 ends at 25.1s) + Near marker (0x2F6).
            module.DispatchCastStarted(in boss, new ActorCastInfo { ActionId = AidWideningWitchHunt, HasLocation = true, LocationXZ = new Vector2(100f, 100f), EndSec = 24f }, 10f);
            module.DispatchStatusGain(in boss, new ActorStatusEvent { StatusId = SidMarker, ExtraParam = 0x2F6, RemainingSec = 10f }, 11f);

            // Simulate MT & ST already hit by step 1 WitchHuntAoe, then step 2 toggles to Far and step 3 back to Near,
            // or simpler: hit MT once (odd cast keeps BaitNear!) while MT stays closest at (100, 98).
            module.DispatchEventCast(in boss, new ActorCastInfo { ActionId = AidWitchHuntAoe, TargetEntityId = MtId }, 25.1f);

            // D1 (slot 4) is local player at (100, 114); MT is still closest at (100, 98).
            var party = MakeParty8(4, mtOverride: new Vector2(100f, 98f), d1Override: new Vector2(100f, 114f));
            var sink = RunEmit(module, BuildWorld(24.5f, boss, party, 4, module.CurrentBounds));

            // Boss ALWAYS hits the 2 closest alive players even if MT was already baited!
            var baits = FindHazardsByAction(sink, AidWitchHuntAoe);
            Assert.Equal(2, baits.Count);
            Assert.Contains(baits, h => Vector2.Distance(h.Origin, new Vector2(100f, 98f)) < 0.1f);
            // Timer synced to _steps[0].EndSec (25.1f), NOT nowSec + remaining + 12.2f (~33.2f).
            Assert.True(MathF.Abs(baits[0].EndSec - 25.1f) < 0.1f, $"Expected synced bait EndSec=25.1, got {baits[0].EndSec}.");
        }
        finally
        {
            TryDeleteTempDir(cacheDir);
        }
    }

    [Fact]
    public void M4sIonCluster_OrdersTankInFrontOfParty_ClearsPolarityOnLose_AndGuidesCurrentAim()
    {
        using var loaded = LoadM4sScript(out var cacheDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var boss = MakeBoss(new Vector2(100f, 80f));

            // MT & D1 both have Positron (1) -> they must take NegatronStream (38361u), with MT closer to boss than D1.
            var partyMt = MakeParty8(0, mtOverride: new Vector2(95f, 92f), d1Override: new Vector2(95f, 102f));
            module.DispatchStatusGain(in partyMt[0], new ActorStatusEvent { StatusId = SidPositron, RemainingSec = 20f }, 10f);
            module.DispatchStatusGain(in partyMt[4], new ActorStatusEvent { StatusId = SidPositron, RemainingSec = 20f }, 10f);

            var streamOrigin = new Vector2(95f, 80f);
            module.DispatchCastStarted(in boss, new ActorCastInfo { ActionId = AidPositronStream, RotationRad = 0f, EndSec = 18f }, 12f);
            var negCaster = new EncounterActor { EntityId = 0x5202UL, PositionYalms = new Vector3(streamOrigin.X, 0f, streamOrigin.Y) };
            module.DispatchCastStarted(in negCaster, new ActorCastInfo { ActionId = AidNegatronStream, RotationRad = 0f, EndSec = 18f }, 12f);

            var sinkMt = RunEmit(module, BuildWorld(13f, boss, partyMt, 0, module.CurrentBounds));
            Assert.True(sinkMt.HasGoal && sinkMt.GoalIsMandatory, "Tank must get mandatory front anchor in opposite stream.");
            var mtGoalY = sinkMt.Goal.TargetPosition.Y;

            // Place MT at her front anchor, check D1 gets mandatory anchor BEHIND MT (greater Y along South-facing stream).
            var partyD1 = MakeParty8(4, mtOverride: sinkMt.Goal.TargetPosition, d1Override: new Vector2(95f, 102f));
            var sinkD1 = RunEmit(module, BuildWorld(13f, boss, partyD1, 4, module.CurrentBounds));
            Assert.True(sinkD1.HasGoal && sinkD1.GoalIsMandatory, "Non-tank must get mandatory rear anchor behind Tank.");
            Assert.True(sinkD1.Goal.TargetPosition.Y > mtGoalY + 2.0f,
                $"Non-tank Y ({sinkD1.Goal.TargetPosition.Y}) must be behind Tank Y ({mtGoalY}) along South stream.");

            // OnStatusLose clears stale polarity -> same-polarity PositronStream hazard disappears.
            module.DispatchStatusLose(in partyMt[0], new ActorStatusEvent { StatusId = SidPositron }, 14f);
            var sinkCleared = RunEmit(module, BuildWorld(14.5f, boss, partyMt, 0, module.CurrentBounds));
            Assert.Empty(FindHazardsByAction(sinkCleared, AidPositronStream));

            // RemoteCurrent holder receives platform-end aiming anchor.
            module.DispatchCastFinished(in boss, new ActorCastInfo { ActionId = AidPositronStream }, 18f);
            module.DispatchCastFinished(in negCaster, new ActorCastInfo { ActionId = AidNegatronStream }, 18f);
            module.DispatchStatusGain(in partyMt[0], new ActorStatusEvent { StatusId = SidRemoteCurrent, RemainingSec = 8f }, 19f);
            var sinkRemote = RunEmit(module, BuildWorld(20f, boss, partyMt, 0, module.CurrentBounds));
            Assert.True(sinkRemote.HasGoal, "RemoteCurrent carrier must receive aiming anchor.");
            Assert.True(sinkRemote.Goal.TargetPosition.Y < 90f, $"Default north_south puts RemoteCurrent North (<90), got {sinkRemote.Goal.TargetPosition}.");
        }
        finally
        {
            TryDeleteTempDir(cacheDir);
        }
    }

    [Fact]
    public void M4sChainLightning_Supports24Entries_WaveGroupsWithoutBleed_ExpiresCleanly_AndBossTether()
    {
        using var loaded = LoadM4sScript(out var cacheDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var boss = MakeBoss(new Vector2(100f, 165f), p2: true);
            module.DispatchActorTargetable(in boss, 1f);
            var party = MakeParty8(0, center: new Vector2(100f, 165f));

            // Spawn 24 sword tethers across 4 waves (6 per wave at t=10, 13, 16, 19); wave 1 uses Boss->Sword tether!
            var swords = new EncounterActor[24];
            for (var w = 0; w < 4; w++)
            {
                for (var s = 0; s < 6; s++)
                {
                    var idx = w * 6 + s;
                    swords[idx] = new EncounterActor
                    {
                        EntityId = 0x6000UL + (ulong)idx,
                        PositionYalms = new Vector3(85f + (s % 2) * 30f, 0f, 155f + (s / 2) * 10f)
                    };
                    if (w == 0)
                        module.DispatchTethered(in boss, new ActorTetherEvent { TetherId = TetherChainLightning1, TargetEntityId = swords[idx].EntityId }, 10f);
                    else
                        module.DispatchTethered(in swords[idx], new ActorTetherEvent { TetherId = TetherChainLightning1, TargetEntityId = BossId }, 10f + w * 3f);
                }
            }

            // At t=11s: Wave 1 (6 active hazards), Wave 2 (6 future hazards).
            var sinkW1 = RunEmit(module, BuildWorld(11f, boss, party, 0, module.CurrentBounds, swords));
            var activeW1 = FindHazardsByAction(sinkW1, AidChainLightningAoeFirst).Count + FindHazardsByAction(sinkW1, AidChainLightningAoeRest).Count;
            Assert.Equal(6, activeW1);
            Assert.Equal(6, sinkW1.FutureHazards.Length);

            // Split-frame cast: 1 Wave 1 sword fires -> remaining 5 Wave 1 active; Wave 2 MUST NOT bleed into active hazards!
            module.DispatchEventCast(in swords[0], new ActorCastInfo { ActionId = AidChainLightningAoeFirst, HasLocation = true, LocationXZ = swords[0].PosXZ }, 12.7f);
            var sinkSplit = RunEmit(module, BuildWorld(12.71f, boss, party, 0, module.CurrentBounds, swords));
            var activeSplit = FindHazardsByAction(sinkSplit, AidChainLightningAoeFirst).Count + FindHazardsByAction(sinkSplit, AidChainLightningAoeRest).Count;
            Assert.Equal(5, activeSplit);

            // Advance past all 4 waves (t=30s) without EventCast -> real expiry clears ALL entries (no infinite +0.5s extension!).
            var sinkExpired = RunEmit(module, BuildWorld(30f, boss, party, 0, module.CurrentBounds, swords));
            Assert.Empty(sinkExpired.Hazards.ToArray());
        }
        finally
        {
            TryDeleteTempDir(cacheDir);
        }
    }

    [Fact]
    public void M4sSunriseSabbath_Wave2PreservesForbiddenOrder2_AssignsCannonRoles_AndWarnsTowerSoaker()
    {
        using var loaded = LoadM4sScript(out var cacheDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var boss = MakeBoss(new Vector2(100f, 165f), p2: true);
            module.DispatchActorTargetable(in boss, 1f);

            var center = new Vector2(100f, 165f);
            var partyOrder1 = MakeParty8(0, center: center);
            // Order 1 (short < 30s): MT (Pos), ST (Neg), D1 (Pos), D2 (Neg).
            // Order 2 (long >= 30s): H1 (Pos), H2 (Neg), D3 (Pos), D4 (Neg).
            module.DispatchStatusGain(in partyOrder1[0], new ActorStatusEvent { StatusId = SidPositron, RemainingSec = 20f }, 10f);
            module.DispatchStatusGain(in partyOrder1[1], new ActorStatusEvent { StatusId = SidNegatron, RemainingSec = 20f }, 10f);
            module.DispatchStatusGain(in partyOrder1[4], new ActorStatusEvent { StatusId = SidPositron, RemainingSec = 20f }, 10f);
            module.DispatchStatusGain(in partyOrder1[5], new ActorStatusEvent { StatusId = SidNegatron, RemainingSec = 20f }, 10f);
            module.DispatchStatusGain(in partyOrder1[2], new ActorStatusEvent { StatusId = SidPositron, RemainingSec = 40f }, 10f);
            module.DispatchStatusGain(in partyOrder1[3], new ActorStatusEvent { StatusId = SidNegatron, RemainingSec = 40f }, 10f);
            module.DispatchStatusGain(in partyOrder1[6], new ActorStatusEvent { StatusId = SidPositron, RemainingSec = 40f }, 10f);
            module.DispatchStatusGain(in partyOrder1[7], new ActorStatusEvent { StatusId = SidNegatron, RemainingSec = 40f }, 10f);

            // Wave 1 birds (0x11D5) -> 2 towers + 4 cannons (2 Negatron 0x2F4 at NW/SE, 2 Positron 0x2F5 at NE/SW).
            var bird1 = new EncounterActor { EntityId = 0x7001UL, DataId = OidWickedReplica, PositionYalms = new Vector3(100f, 0f, 150f), FacingRad = 0f };
            var bird2 = new EncounterActor { EntityId = 0x7002UL, DataId = OidWickedReplica, PositionYalms = new Vector3(85f, 0f, 165f), FacingRad = MathF.PI * 0.5f };
            module.DispatchActorPlayActionTimeline(in bird1, 0x11D5, 11f);
            module.DispatchActorPlayActionTimeline(in bird2, 0x11D5, 11f);

            var cannonNW = new EncounterActor { EntityId = 0x7101UL, DataId = OidWickedReplica, PositionYalms = new Vector3(86f, 0f, 154f) };
            var cannonSE = new EncounterActor { EntityId = 0x7102UL, DataId = OidWickedReplica, PositionYalms = new Vector3(114f, 0f, 176f) };
            var cannonNE = new EncounterActor { EntityId = 0x7103UL, DataId = OidWickedReplica, PositionYalms = new Vector3(114f, 0f, 154f) };
            var cannonSW = new EncounterActor { EntityId = 0x7104UL, DataId = OidWickedReplica, PositionYalms = new Vector3(86f, 0f, 176f) };
            module.DispatchStatusGain(in cannonNW, new ActorStatusEvent { StatusId = SidMarker, ExtraParam = 0x2F4, RemainingSec = 7.6f }, 12f);
            module.DispatchStatusGain(in cannonSE, new ActorStatusEvent { StatusId = SidMarker, ExtraParam = 0x2F4, RemainingSec = 7.6f }, 12f);
            module.DispatchStatusGain(in cannonNE, new ActorStatusEvent { StatusId = SidMarker, ExtraParam = 0x2F5, RemainingSec = 7.6f }, 12f);
            module.DispatchStatusGain(in cannonSW, new ActorStatusEvent { StatusId = SidMarker, ExtraParam = 0x2F5, RemainingSec = 7.6f }, 12f);

            // 1) MT (Order 1, Positron) baits the 2 Negatron cannons (NW & SE) -> must assign Support NW and DPS SE (NOT PartyPositionMask.All!).
            var sinkMtW1 = RunEmit(module, BuildWorld(13f, boss, partyOrder1, 0, module.CurrentBounds));
            var cannonSa = Assert.Single(sinkMtW1.SlotAssignments.ToArray(), s => s.RuleId == AidSunriseSabbath);
            Assert.Equal((byte)2, cannonSa.SlotCount);
            Assert.Equal(PartyGroupHelper.SupportsMask, cannonSa.Slots[0].AllowedPositions);
            Assert.Equal(PartyGroupHelper.DpsMask, cannonSa.Slots[1].AllowedPositions);

            // 2) Tower soaker H1 (Order 2) accidentally standing closest to cannonNW MUST STILL receive cannonNW's beam hazard!
            var partyH1NearCannon = MakeParty8(2, center: center);
            partyH1NearCannon[2] = partyH1NearCannon[2] with { PositionYalms = new Vector3(86.5f, 0f, 154.5f) };
            var sinkH1 = RunEmit(module, BuildWorld(13f, boss, partyH1NearCannon, 2, module.CurrentBounds));
            Assert.Contains(FindHazardsByAction(sinkH1, AidSunriseNegatron1), h => Vector2.Distance(h.Origin, cannonNW.PosXZ) < 0.1f);

            // 3) Resolve Wave 1 -> WickedSpecial -> Wave 2 0x11D5 replays: must keep _towerCount == 2 and forbiddenOrder == 2!
            module.DispatchEventCast(in bird1, new ActorCastInfo { ActionId = AidSoaringSoulpress1, HasLocation = true, LocationXZ = new Vector2(100f, 180f) }, 21f);
            module.DispatchEventCast(in bird2, new ActorCastInfo { ActionId = AidSoaringSoulpress1, HasLocation = true, LocationXZ = new Vector2(115f, 165f) }, 21f);
            module.DispatchEventCast(in cannonNW, new ActorCastInfo { ActionId = AidSunriseNegatron1 }, 21f);
            module.DispatchEventCast(in cannonSE, new ActorCastInfo { ActionId = AidSunriseNegatron1 }, 21f);
            module.DispatchEventCast(in cannonNE, new ActorCastInfo { ActionId = AidSunrisePositron1 }, 21f);
            module.DispatchEventCast(in cannonSW, new ActorCastInfo { ActionId = AidSunrisePositron1 }, 21f);

            module.DispatchEventCast(in boss, new ActorCastInfo { ActionId = AidWickedSpecialCenterAoe }, 25f);
            // Wave 2 birds play 0x11D5 -> must NOT corrupt forbiddenOrder back to 1 or push SlotCount > 2!
            module.DispatchActorPlayActionTimeline(in bird1, 0x11D5, 25.5f);
            module.DispatchActorPlayActionTimeline(in bird2, 0x11D5, 25.5f);

            // Order 1 (MT) must now soak Wave 2 towers with SlotCount==2 and StageIndex==2 (Order 2 forbidden).
            var sinkMtW2 = RunEmit(module, BuildWorld(26f, boss, partyOrder1, 0, module.CurrentBounds));
            var towerSaW2 = Assert.Single(sinkMtW2.SlotAssignments.ToArray(), s => s.RuleId == AidSoaringSoulpress2);
            Assert.Equal((byte)2, towerSaW2.SlotCount);
            Assert.Equal((byte)2, towerSaW2.StageIndex);
            Assert.Equal(PartyGroupHelper.SupportsMask | PartyGroupHelper.DpsMask,
                towerSaW2.Slots[0].AllowedPositions | towerSaW2.Slots[1].AllowedPositions);
        }
        finally
        {
            TryDeleteTempDir(cacheDir);
        }
    }

    [Fact]
    public void M4sElectropeEdge_PreservesRemainingCageCells_BreaksRotatedXTie_AndEmitsAllySparkHazards()
    {
        using var loaded = LoadM4sScript(out var cacheDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var boss = MakeBoss(new Vector2(100f, 100f));
            var party = MakeParty8(0);

            // Pattern 1 cells: (1,4,8,12,16,17,18,19,24,28,33,36) -> rotated E/W where CageTwo1=3(108,84), CageTwo2=35(108,116) share X=108!
            int[] pattern1Cells = [1, 4, 8, 12, 16, 17, 18, 19, 24, 28, 33, 36];
            foreach (var bit in pattern1Cells)
            {
                var pos = new Vector2(84f + 8f * (bit & 7), 84f + 8f * (bit >> 3));
                module.DispatchCastStarted(in boss, new ActorCastInfo { ActionId = AidLightningCageAoe, HasLocation = true, LocationXZ = pos, EndSec = 17f }, 10f);
            }

            // MT & D1: order 1, 2 gleam hits (sum=3 -> Spark2); ST: order 1, 3 gleam hits (sum=4 -> Spark3).
            module.DispatchStatusGain(in party[0], new ActorStatusEvent { StatusId = SidElectricalCondenser, RemainingSec = 20f }, 10f);
            module.DispatchStatusGain(in party[4], new ActorStatusEvent { StatusId = SidElectricalCondenser, RemainingSec = 20f }, 10f);
            module.DispatchStatusGain(in party[1], new ActorStatusEvent { StatusId = SidElectricalCondenser, RemainingSec = 20f }, 10f);
            for (var g = 0; g < 2; g++)
            {
                module.DispatchEventCast(in boss, new ActorCastInfo { ActionId = AidLightningCageWitchgleamAoe, TargetEntityId = MtId }, 10.5f);
                module.DispatchEventCast(in boss, new ActorCastInfo { ActionId = AidLightningCageWitchgleamAoe, TargetEntityId = D1Id }, 10.5f);
            }
            for (var g = 0; g < 3; g++)
                module.DispatchEventCast(in boss, new ActorCastInfo { ActionId = AidLightningCageWitchgleamAoe, TargetEntityId = StId }, 10.5f);

            var sinkFull = RunEmit(module, BuildWorld(11f, boss, party, 0, module.CurrentBounds));
            Assert.Equal(12, FindHazardsByAction(sinkFull, AidLightningCageAoe).Count);

            // X-tie broken by Y: North cell (108,84) -> Supports, South cell (108,116) -> DPS.
            var cageSa = Assert.Single(sinkFull.SlotAssignments.ToArray());
            Assert.Equal(new Vector2(108f, 84f), cageSa.Slots[0].AnchorXZ);
            Assert.Equal(PartyGroupHelper.SupportsMask, cageSa.Slots[0].AllowedPositions);
            Assert.Equal(new Vector2(108f, 116f), cageSa.Slots[1].AnchorXZ);
            Assert.Equal(PartyGroupHelper.DpsMask, cageSa.Slots[1].AllowedPositions);

            // Ally Spark2 (D1, 24x24 -> halfW 12) and Spark3 (ST, 40x40 -> halfW 20) hazards emitted!
            var spark2 = Assert.Single(FindHazardsByAction(sinkFull, AidLightningCageSpark2));
            Assert.Equal(12f, spark2.Param2, 2);
            var spark3 = Assert.Single(FindHazardsByAction(sinkFull, AidLightningCageSpark3));
            Assert.Equal(20f, spark3.Param2, 2);

            // Finishing 1st of 12 LightningCageAoe casts must leave 11 cells active (NOT wipe mask to 0!).
            var firstCellPos = new Vector2(84f + 8f * (pattern1Cells[0] & 7), 84f + 8f * (pattern1Cells[0] >> 3));
            module.DispatchCastFinished(in boss, new ActorCastInfo { ActionId = AidLightningCageAoe, HasLocation = true, LocationXZ = firstCellPos }, 16.9f);
            var sinkAfterOne = RunEmit(module, BuildWorld(16.91f, boss, party, 0, module.CurrentBounds));
            Assert.Equal(11, FindHazardsByAction(sinkAfterOne, AidLightningCageAoe).Count);
        }
        finally
        {
            TryDeleteTempDir(cacheDir);
        }
    }

    [Fact]
    public void M4sSabbathWaves_TransplantDelayedSpreads_AetherialFuture_AndWrathOfZeusOwned()
    {
        using var loaded = LoadM4sScript(out var cacheDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var boss = MakeBoss(new Vector2(100f, 165f), p2: true);
            module.DispatchActorTargetable(in boss, 1f);
            var party = MakeParty8(0, center: new Vector2(100f, 165f));

            // 1) MidnightSabbath: 4 Wave 1 (+8.1s) + 4 Wave 2 (+12.1s); finishing 1 Wave 1 cast leaves 3 active (no Wave 2 bleed!).
            var replicas = new EncounterActor[8];
            for (var i = 0; i < 8; i++)
            {
                replicas[i] = new EncounterActor { EntityId = 0x8000UL + (ulong)i, DataId = OidWickedReplica, PositionYalms = new Vector3(85f + i * 4f, 0f, 155f) };
                module.DispatchActorPlayActionTimeline(in replicas[i], i < 4 ? (ushort)0x11D1 : (ushort)0x11D2, 10f);
            }
            module.DispatchEventCast(in replicas[0], new ActorCastInfo { ActionId = AidMidnightWickedCannon, HasLocation = true, LocationXZ = replicas[0].PosXZ }, 18.0f);
            var sinkMid = RunEmit(module, BuildWorld(18.05f, boss, party, 0, module.CurrentBounds));
            Assert.Equal(3, FindHazardsByAction(sinkMid, AidMidnightWickedCannon).Count);
            Assert.Equal(4, sinkMid.FutureHazards.Length);

            // 2) TwilightSabbath: 2 Wave 1 (+7.1s) + 2 Wave 2 (+15.2s); finishing 1 Wave 1 cast leaves 1 active.
            module.ResetRun();
            var tw1 = new EncounterActor { EntityId = 0x8101UL, DataId = OidWickedReplica, PositionYalms = new Vector3(90f, 0f, 165f) };
            var tw2 = new EncounterActor { EntityId = 0x8102UL, DataId = OidWickedReplica, PositionYalms = new Vector3(110f, 0f, 165f) };
            var tw3 = new EncounterActor { EntityId = 0x8103UL, DataId = OidWickedReplica, PositionYalms = new Vector3(100f, 0f, 155f) };
            module.DispatchActorPlayActionTimeline(in tw1, 0x11D6, 10f);
            module.DispatchActorPlayActionTimeline(in tw2, 0x11D8, 10f);
            module.DispatchActorPlayActionTimeline(in tw3, 0x11D7, 10f);
            module.DispatchEventCast(in tw1, new ActorCastInfo { ActionId = AidTwilightSidewiseR, HasLocation = true, LocationXZ = tw1.PosXZ }, 17.0f);
            var sinkTw = RunEmit(module, BuildWorld(17.05f, boss, party, 0, module.CurrentBounds));
            Assert.Single(FindHazardsByAction(sinkTw, AidTwilightSidewiseR));
            Assert.Single(sinkTw.FutureHazards.ToArray());

            // 3) ElectropeTransplant ConductionPoint spreads use delayed StartSec (_spreadEnd - 0.35f), not full 12s window.
            module.ResetRun();
            module.DispatchCastStarted(in boss, new ActorCastInfo { ActionId = AidFulminousField, HasLocation = true, LocationXZ = new Vector2(100f, 100f), EndSec = 13f }, 10f);
            for (var tick = 0; tick < 8; tick++)
                module.DispatchEventCast(in boss, new ActorCastInfo { ActionId = tick == 0 ? AidFulminousField : AidFulminousFieldRest }, 13f + tick * 0.1f);
            var sinkTrans = RunEmit(module, BuildWorld(14f, boss, party, 0, module.CurrentBounds));
            var spreads = FindHazardsByAction(sinkTrans, AidConductionPoint);
            Assert.Equal(7, spreads.Count);
            Assert.True(spreads[0].StartSec >= 25.0f, $"ConductionPoint spread must use delayed StartSec, got {spreads[0].StartSec}.");

            // 4) AetherialConversion emits Hit 2 as FutureHazard + WrathOfZeus is owned.
            module.ResetRun();
            module.DispatchCastStarted(in boss, new ActorCastInfo { ActionId = AidAetherialConversionHitLR }, 10f);
            module.DispatchCastStarted(in boss, new ActorCastInfo { ActionId = AidTailThrust1HitL, EndSec = 15f }, 10f);
            var sinkAeth = RunEmit(module, BuildWorld(11f, boss, party, 0, module.CurrentBounds));
            var hit1 = Assert.Single(FindHazardsByAction(sinkAeth, AidTailThrust));
            var hit2 = Assert.Single(sinkAeth.FutureHazards.ToArray());
            Assert.Equal(90f, hit1.Origin.X, 1);
            Assert.Equal(110f, hit2.Origin.X, 1);
            Assert.Contains(AidWrathOfZeus, sinkAeth.EngineOwnedActionIds.ToArray());
        }
        finally
        {
            TryDeleteTempDir(cacheDir);
        }
    }

    [Fact]
    public void M4sExternalStrategiesAndWaymarks_ValidSchema_AndSwitchesIonClusterAndSunrise()
    {
        using var loaded = LoadM4sScript(out var cacheDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var (stratDoc, wmDoc) = AttachM4sStrategies(module);

            Assert.Equal("m4s", stratDoc.DutyKey);
            Assert.Equal("m4s", wmDoc.DutyKey);
            Assert.Equal(CfcM4s, wmDoc.MapId);
            Assert.Equal(3, stratDoc.Strategies.Count);
            Assert.Equal(3, wmDoc.Presets.Count);
            foreach (var p in stratDoc.Strategies)
            {
                Assert.Equal(8, p.RolePriorityOrder.Distinct().Count());
                Assert.Contains(wmDoc.Presets, w => w.StrategyId == p.StrategyId && w.MapId == CfcM4s);
            }

            // Switching default ("north_south") vs cn_moogle ("south_north") flips RemoteCurrent aiming end.
            var boss = MakeBoss(new Vector2(100f, 100f));
            var party = MakeParty8(0);
            module.DispatchStatusGain(in party[0], new ActorStatusEvent { StatusId = SidRemoteCurrent, RemainingSec = 8f }, 10f);

            module.ApplyStrategySelection(new DutyStrategySelection { StrategyId = "default" });
            var sinkDef = RunEmit(module, BuildWorld(11f, boss, party, 0, module.CurrentBounds));
            Assert.True(sinkDef.HasGoal && sinkDef.Goal.TargetPosition.Y < 90f);

            module.ApplyStrategySelection(new DutyStrategySelection { StrategyId = "cn_moogle" });
            var sinkCn = RunEmit(module, BuildWorld(11f, boss, party, 0, module.CurrentBounds));
            Assert.True(sinkCn.HasGoal && sinkCn.Goal.TargetPosition.Y > 110f);
        }
        finally
        {
            TryDeleteTempDir(cacheDir);
        }
    }
}
