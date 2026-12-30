using System.Numerics;
using System.Text.Json;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Mechanics;

/// <summary>
/// M3S（野蛮轰炸机 / Brute Bomber，Territory 1230，CFC 990）机制回归测试：
/// 覆盖 BarbarousBarrage StateNS 侧向拆分/State 过滤/Wave 3 击退耦合 MurderousMist、
/// TagTeam 强制安全槽内锚点、Fusefield 临期破死锁与魔法易伤跟踪、FinalFusedown 跨波次分散与剩余时间/Imminent 回退、
/// InfernalSpin 瞬发推进防停转、LariatCombo 缺坐标重同步、OwnedIds 注册及外部攻略/标点挂载。
/// </summary>
public sealed class M3sMechanicsTests
{
    private const uint TerritoryM3s = 1230u;
    private const uint CfcM3s = 990u;
    private const uint OidLitFuse = 0x42C7u;
    private const uint OidSinisterSpark = 0x42CAu;

    private const uint AidBrutalImpact = 37925u;
    private const uint AidDopingDraught1 = 37895u;
    private const uint AidKnuckleSandwich = 37923u;
    private const uint AidBarbarousBarrage = 37883u;
    private const uint AidBarbarousBarrageExplosion4 = 38542u;
    private const uint AidBarbarousBarrageExplosion2 = 37884u;
    private const uint AidBarbarousBarrageMurderousMist = 37886u;
    private const uint AidLariatComboFirstRR = 39656u;
    private const uint AidLariatComboFirstRAoe = 39664u;
    private const uint AidTagTeamFirstRAoe = 39732u;
    private const uint AidTagTeamFirstLAoe = 39733u;
    private const uint AidFusesOfFuryMurderousMist = 39895u;
    private const uint AidFinalFusedownSelfDestructShort = 37889u;
    private const uint AidFinalFusedownExplosionShort = 37892u;
    private const uint AidManaExplosion = 37875u;
    private const uint AidInfernalSpinFirstCW = 37916u;
    private const uint AidInfernalSpinFirstAoe = 39855u;
    private const uint AidSpecialBombarianSpecialEnrage = 37940u;

    private const uint SidFutureSelfDestructShort = 4015u;
    private const uint SidImminentSelfDestructShort = 4017u;
    private const uint SidFutureExplosionShort = 4024u;
    private const uint SidFutureExplosionLong = 4025u;
    private const uint SidImminentExplosionShort = 4026u;
    private const uint SidBombarium = 4020u;
    private const uint SidMagicVulnerabilityUp = 2941u;

    private const uint TetherFusefield = 273u;
    private const uint TetherChainDeathmatch = 274u;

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

    private static EncounterScriptLoadResult LoadM3sScript(out string tempCacheDir)
    {
        tempCacheDir = Path.Combine(Path.GetTempPath(), $"ae4_m3s_test_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempCacheDir);
        var scriptPath = Path.Combine(FindRepoRoot(), "data", "packs", "_official", "duties", "m3s", "scripts", "M3sEncounterScript.cs");
        var compiler = new EncounterScriptCompiler();
        var loaded = compiler.CompileFromFiles([scriptPath], tempCacheDir);
        Assert.True(loaded.Succeeded, $"M3S script compile failed: {loaded.ErrorSummary}");
        Assert.NotNull(loaded.Script);
        return loaded;
    }

    private static (DutyStrategiesDocument Strat, DutyWaymarksDocument Waymarks) AttachM3sStrategies(EncounterModule module)
    {
        var root = FindRepoRoot();
        var stratPath = Path.Combine(root, "data", "packs", "_official", "duties", "m3s", "strategies.json");
        var wmPath = Path.Combine(root, "data", "packs", "_official", "duties", "m3s", "waymarks.json");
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
        DataId = 0x42D7u,
        PartySlot = -1,
        IsHostile = true,
        IsTargetable = true,
        InCombat = true,
        PositionYalms = new Vector3(posXZ.X, 0f, posXZ.Y)
    };

    private static EncounterActor[] MakeParty8(int selfSlot, Vector2? mtPos = null, Vector2? d4Pos = null) =>
    [
        new EncounterActor { EntityId = MtId, PartySlot = 0, PartyPosition = PartyPosition.MT, Role = JobRole.Tank, IsPlayer = true, IsLocalPlayer = selfSlot == 0, PositionYalms = new Vector3((mtPos ?? new Vector2(100f, 92f)).X, 0f, (mtPos ?? new Vector2(100f, 92f)).Y) },
        new EncounterActor { EntityId = StId, PartySlot = 1, PartyPosition = PartyPosition.ST, Role = JobRole.Tank, IsPlayer = true, IsLocalPlayer = selfSlot == 1, PositionYalms = new Vector3(100f, 0f, 108f) },
        new EncounterActor { EntityId = H1Id, PartySlot = 2, PartyPosition = PartyPosition.H1, Role = JobRole.Healer, IsPlayer = true, IsLocalPlayer = selfSlot == 2, PositionYalms = new Vector3(92f, 0f, 100f) },
        new EncounterActor { EntityId = H2Id, PartySlot = 3, PartyPosition = PartyPosition.H2, Role = JobRole.Healer, IsPlayer = true, IsLocalPlayer = selfSlot == 3, PositionYalms = new Vector3(108f, 0f, 100f) },
        new EncounterActor { EntityId = D1Id, PartySlot = 4, PartyPosition = PartyPosition.D1, Role = JobRole.MeleeDps, IsPlayer = true, IsLocalPlayer = selfSlot == 4, PositionYalms = new Vector3(95f, 0f, 95f) },
        new EncounterActor { EntityId = D2Id, PartySlot = 5, PartyPosition = PartyPosition.D2, Role = JobRole.MeleeDps, IsPlayer = true, IsLocalPlayer = selfSlot == 5, PositionYalms = new Vector3(105f, 0f, 105f) },
        new EncounterActor { EntityId = D3Id, PartySlot = 6, PartyPosition = PartyPosition.D3, Role = JobRole.RangedDps, IsPlayer = true, IsLocalPlayer = selfSlot == 6, PositionYalms = new Vector3(95f, 0f, 105f) },
        new EncounterActor { EntityId = D4Id, PartySlot = 7, PartyPosition = PartyPosition.D4, Role = JobRole.MagicDps, IsPlayer = true, IsLocalPlayer = selfSlot == 7, PositionYalms = new Vector3((d4Pos ?? new Vector2(105f, 95f)).X, 0f, (d4Pos ?? new Vector2(105f, 95f)).Y) }
    ];

    private static EncounterWorldView BuildWorld(float nowSec, EncounterActor boss, EncounterActor[] party, int selfSlot, ArenaBoundsSpec arena, EncounterActor[]? extraActors = null)
    {
        EncounterActor[] actors = extraActors is { Length: > 0 } ? [boss, .. party, .. extraActors] : [boss, .. party];
        return new EncounterWorldView
        {
            NowSec = nowSec,
            TerritoryId = TerritoryM3s,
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
    public void M3sBarbarousBarrage_StateNS_SplitsLaterally_FiltersState_AndCouplesWave3KbToMurderousMist()
    {
        using var loaded = LoadM3sScript(out var cacheDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var boss = MakeBoss(new Vector2(100f, 100f));
            var party = MakeParty8(0);

            // 1) Non-active MapEffect state (e.g. cleanup 0x00080004u) must NOT trigger Barbarous Barrage.
            module.DispatchMapEffect(new MapEffectEvent { Index = 0x0E, State = 0x00080004u, ObservedAtSec = 5f });
            var sinkIgnored = RunEmit(module, BuildWorld(5.5f, boss, party, 0, module.CurrentBounds));
            Assert.Empty(sinkIgnored.SlotAssignments.ToArray());

            // 2) Valid StateNS (0x0E, 0x00020001u) -> Wave 2 corners must split laterally N->NW/NE, S->SW/SE (11y, never 24.6y cross).
            module.DispatchMapEffect(new MapEffectEvent { Index = 0x0E, State = 0x00020001u, ObservedAtSec = 10f });
            module.DispatchEventCast(in boss, new ActorCastInfo { ActionId = AidBarbarousBarrageExplosion4 }, 20f);
            var sinkCorners = RunEmit(module, BuildWorld(20.5f, boss, party, 0, module.CurrentBounds));
            var sa = Assert.Single(sinkCorners.SlotAssignments.ToArray());
            Assert.Equal(AidBarbarousBarrage, sa.RuleId);
            Assert.Equal((byte)4, sa.SlotCount);

            // Corner 0 = NW (89,89), Corner 1 = SW (89,111), Corner 2 = NE (111,89), Corner 3 = SE (111,111).
            Assert.Equal(PartyPositionMask.MT | PartyPositionMask.D1, sa.Slots[0].AllowedPositions);
            Assert.Equal(PartyPositionMask.ST | PartyPositionMask.D2, sa.Slots[1].AllowedPositions);
            Assert.Equal(PartyPositionMask.H1 | PartyPositionMask.D3, sa.Slots[2].AllowedPositions);
            Assert.Equal(PartyPositionMask.H2 | PartyPositionMask.D4, sa.Slots[3].AllowedPositions);

            // 3) Wave 3 center KB (15y) coupled with MurderousMist facing South (0 rad -> safe wedge is North, -Z).
            module.DispatchCastStarted(in boss, new ActorCastInfo { ActionId = AidBarbarousBarrageMurderousMist, LocationXZ = new Vector2(100f, 100f), RotationRad = 0f, EndSec = 27f }, 22f);
            module.DispatchEventCast(in boss, new ActorCastInfo { ActionId = AidBarbarousBarrageExplosion2 }, 23f);
            var sinkCenter = RunEmit(module, BuildWorld(23.5f, boss, party, 0, module.CurrentBounds));
            var saCenter = Assert.Single(sinkCenter.SlotAssignments.ToArray());
            Assert.Equal((byte)1, saCenter.SlotCount);
            var anchor = saCenter.Slots[0].AnchorXZ;
            // Anchor must stay inside 4y center tower AND offset toward North (-Z) safe wedge.
            Assert.True(Vector2.Distance(anchor, new Vector2(100f, 100f)) <= 4f, $"Anchor {anchor} must stay inside 4y center tower.");
            Assert.True(anchor.Y < 100f, $"Anchor {anchor} must offset North (-Z) behind South-facing MurderousMist.");

            // Simulate 15y radial knockback from center (100,100) through anchor -> landing must stay inside [85..115] arena!
            var kbDir = Vector2.Normalize(anchor - new Vector2(100f, 100f));
            var landing = anchor + kbDir * 15f;
            Assert.True(module.CurrentBounds.ToArenaBounds().ContainsPlayer(landing),
                $"Wave 3 15y knockback landing {landing} must remain inside the 30x30 arena.");
        }
        finally
        {
            TryDeleteTempDir(cacheDir);
        }
    }

    [Fact]
    public void M3sTagTeam_MandatorySafeLaneGoal_StaysInsideArena_MyClone_AndOutsideOtherCloneAndMist()
    {
        using var loaded = LoadM3sScript(out var cacheDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var boss = MakeBoss(new Vector2(100f, 100f));
            var party = MakeParty8(0, mtPos: new Vector2(100f, 100f));

            // Clone 1 at West edge (85, 100) facing East (+X, pi/2), Right cleave -> lateral offset -pi/2 -> South (+Z) by 12y -> origin (85, 112), halfW 17 => Z in [95..129].
            // Clone 2 at North edge (100, 85) facing South (+Z, 0), Left cleave -> lateral offset +pi/2 -> East (+X) by 12y -> origin (112, 85), halfW 17 => X in [95..129].
            var clone1 = new EncounterActor { EntityId = 0x5001UL, IsHostile = true, PositionYalms = new Vector3(85f, 0f, 100f) };
            var clone2 = new EncounterActor { EntityId = 0x5002UL, IsHostile = true, PositionYalms = new Vector3(100f, 0f, 85f) };

            module.DispatchTethered(in clone1, new ActorTetherEvent { TetherId = TetherChainDeathmatch, TargetEntityId = MtId }, 10f);
            module.DispatchCastStarted(in clone1, new ActorCastInfo
            {
                ActionId = AidTagTeamFirstRAoe,
                HasLocation = true,
                LocationXZ = new Vector2(85f, 100f),
                RotationRad = MathF.PI * 0.5f,
                EndSec = 16.1f
            }, 10f);
            module.DispatchCastStarted(in clone2, new ActorCastInfo
            {
                ActionId = AidTagTeamFirstLAoe,
                HasLocation = true,
                LocationXZ = new Vector2(100f, 85f),
                RotationRad = 0f,
                EndSec = 16.1f
            }, 10f);

            var sink = RunEmit(module, BuildWorld(11f, boss, party, 0, module.CurrentBounds, [clone1, clone2]));
            Assert.True(sink.HasGoal, "Tethered player must receive Chain Deathmatch safe-lane goal.");
            Assert.True(sink.GoalIsMandatory, "Chain Deathmatch safe-lane goal must be mandatory.");
            var target = sink.Goal.TargetPosition;
            Assert.True(module.CurrentBounds.ToArenaBounds().ContainsPlayer(target),
                $"Tag Team safe-lane target {target} must lie inside the 30x30 arena.");
            // Inside clone 1's lane (Z >= 95) and outside clone 2's lane (X < 95).
            Assert.True(target.Y >= 95f, $"Target {target} must lie inside my clone's lane (Z >= 95).");
            Assert.True(target.X < 95f, $"Target {target} must lie outside the other clone's lane (X < 95).");

            // Clone 2 hazard uses delayed StartSec.
            var otherHaz = Assert.Single(FindHazardsByAction(sink, AidTagTeamFirstLAoe));
            Assert.True(otherHaz.StartSec >= 15.7f, $"Expected delayed StartSec, got {otherHaz.StartSec}.");
        }
        finally
        {
            TryDeleteTempDir(cacheDir);
        }
    }

    [Fact]
    public void M3sFusefield_EmergencyExpiryOverridesRankDeadlock_AndMagicVulnUpBlocksDoublePop()
    {
        using var loaded = LoadM3sScript(out var cacheDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var boss = MakeBoss(new Vector2(100f, 100f));
            var spark1 = new EncounterActor { EntityId = 0x6001UL, DataId = OidSinisterSpark, PositionYalms = new Vector3(100f, 0f, 94f) };
            var spark2 = new EncounterActor { EntityId = 0x6002UL, DataId = OidSinisterSpark, PositionYalms = new Vector3(106f, 0f, 100f) };
            var partyD4 = MakeParty8(7, mtPos: new Vector2(100f, 90f), d4Pos: new Vector2(108f, 100f));

            // Activate Fusefield center voidzone + Bombarium order 1 on both MT (rank 0) and D4 (rank 7).
            module.DispatchMapEffect(new MapEffectEvent { Index = 0x13, State = 0x00200010u, ObservedAtSec = 10f });
            module.DispatchStatusGain(in partyD4[0], new ActorStatusEvent { StatusId = SidBombarium, RemainingSec = 20f }, 10f);
            module.DispatchStatusGain(in partyD4[7], new ActorStatusEvent { StatusId = SidBombarium, RemainingSec = 20f }, 10f);
            module.DispatchTethered(in spark1, new ActorTetherEvent { TetherId = TetherFusefield, TargetEntityId = MtId }, 10f);
            module.DispatchTethered(in spark2, new ActorTetherEvent { TetherId = TetherFusefield, TargetEntityId = D4Id }, 10f);

            // 1) At t=12s (18s left on Bombarium): MT has higher rank -> D4 waits (no SoakDisk goal).
            var sinkWait = RunEmit(module, BuildWorld(12f, boss, partyD4, 7, module.CurrentBounds, [spark1, spark2]));
            Assert.False(sinkWait.HasGoal, "Lower-priority D4 must wait while MT is pending with plenty of time left.");

            // 2) At t=26s (4s left < 5.5s emergency threshold): D4 MUST override rank deadlock and pop spark!
            var sinkEmergency = RunEmit(module, BuildWorld(26f, boss, partyD4, 7, module.CurrentBounds, [spark1, spark2]));
            Assert.True(sinkEmergency.HasGoal, "Emergency expiry (<5.5s) must override hardcoded rank deadlock.");
            Assert.Equal(GoalHintKind.SoakDisk, sinkEmergency.LastGoalHintKind);
            Assert.True(sinkEmergency.GoalIsMandatory);

            // 3) Magic Vulnerability Up (2941u) blocks non-emergency pop even after MT pops at t=14s (and 2.7s later is still blocked!).
            module.ResetRun();
            module.DispatchMapEffect(new MapEffectEvent { Index = 0x13, State = 0x00200010u, ObservedAtSec = 10f });
            module.DispatchStatusGain(in partyD4[7], new ActorStatusEvent { StatusId = SidBombarium, RemainingSec = 20f }, 10f);
            module.DispatchTethered(in spark2, new ActorTetherEvent { TetherId = TetherFusefield, TargetEntityId = D4Id }, 10f);
            module.DispatchEventCast(in spark1, new ActorCastInfo { ActionId = AidManaExplosion }, 14f);
            module.DispatchStatusGain(in partyD4[7], new ActorStatusEvent { StatusId = SidMagicVulnerabilityUp, RemainingSec = 3.0f }, 14f);

            var sinkBlocked = RunEmit(module, BuildWorld(16.7f, boss, partyD4, 7, module.CurrentBounds, [spark2]));
            Assert.False(sinkBlocked.HasGoal, "Active 3.0s Magic Vulnerability Up / 3.1s window must block double-pop at +2.7s.");

            module.DispatchStatusLose(in partyD4[7], new ActorStatusEvent { StatusId = SidMagicVulnerabilityUp }, 17.0f);
            var sinkSafe = RunEmit(module, BuildWorld(17.2f, boss, partyD4, 7, module.CurrentBounds, [spark2]));
            Assert.True(sinkSafe.HasGoal, "Once Magic Vulnerability Up clears and >3.1s passes, D4 must pop.");
        }
        finally
        {
            TryDeleteTempDir(cacheDir);
        }
    }

    [Fact]
    public void M3sFinalFusedown_AvoidsOppositeWavePlayers_HonorsRemainingSec_AndSupportsImminentFallback()
    {
        using var loaded = LoadM3sScript(out var cacheDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var boss = MakeBoss(new Vector2(100f, 100f));
            var partyShortSelf = MakeParty8(0); // MT is Wave 1 Short carrier.

            // Wave 1 Short (MT, ST, H1, H2) with custom RemainingSec=8.5f; Wave 2 Long (D1, D2, D3, D4).
            for (var i = 0; i < 4; i++)
                module.DispatchStatusGain(in partyShortSelf[i], new ActorStatusEvent { StatusId = SidFutureExplosionShort, RemainingSec = 8.5f }, 10f);
            for (var i = 4; i < 8; i++)
                module.DispatchStatusGain(in partyShortSelf[i], new ActorStatusEvent { StatusId = SidFutureExplosionLong, RemainingSec = 13.5f }, 10f);

            // 1) Local player IS a Wave 1 Short carrier -> must emit 6y avoidance hazards on ALL 7 other alive players (including 4 Long players!).
            var sinkShort = RunEmit(module, BuildWorld(12f, boss, partyShortSelf, 0, module.CurrentBounds));
            var shortHazards = FindHazardsByAction(sinkShort, AidFinalFusedownExplosionShort);
            Assert.Equal(7, shortHazards.Count);
            // RemainingSec=8.5f at t=10s -> EndSec == 18.5f (NOT hardcoded 22.2f!).
            Assert.True(MathF.Abs(shortHazards[0].EndSec - 18.5f) < 0.05f, $"Expected EndSec=18.5 from RemainingSec, got {shortHazards[0].EndSec}.");

            // 2) Local player is Wave 2 Long (D1, slot 4) -> must emit 6y avoidance hazards on the 4 Wave 1 Short carriers.
            var partyLongSelf = MakeParty8(4);
            var sinkLong = RunEmit(module, BuildWorld(12f, boss, partyLongSelf, 4, module.CurrentBounds));
            var longHazards = FindHazardsByAction(sinkLong, AidFinalFusedownExplosionShort);
            Assert.Equal(4, longHazards.Count);

            // 3) Imminent fallback when Future status was missed (bomb + player spread).
            module.ResetRun();
            var bomb = new EncounterActor { EntityId = 0x7001UL, DataId = OidLitFuse, PositionYalms = new Vector3(92f, 0f, 92f) };
            module.DispatchStatusGain(in bomb, new ActorStatusEvent { StatusId = SidImminentSelfDestructShort, RemainingSec = 4.5f }, 20f);
            module.DispatchStatusGain(in partyShortSelf[0], new ActorStatusEvent { StatusId = SidImminentExplosionShort, RemainingSec = 4.5f }, 20f);
            var sinkImminent = RunEmit(module, BuildWorld(21f, boss, partyShortSelf, 0, module.CurrentBounds, [bomb]));
            var bombHaz = Assert.Single(FindHazardsByAction(sinkImminent, AidFinalFusedownSelfDestructShort));
            Assert.True(MathF.Abs(bombHaz.EndSec - 24.5f) < 0.05f);
            Assert.Equal(7, FindHazardsByAction(sinkImminent, AidFinalFusedownExplosionShort).Count);
        }
        finally
        {
            TryDeleteTempDir(cacheDir);
        }
    }

    [Fact]
    public void M3sInfernalSpin_AdvancesOnInstantEventCast_WithDebounce_AndDelayedStartSec()
    {
        using var loaded = LoadM3sScript(out var cacheDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var boss = MakeBoss(new Vector2(100f, 100f));
            var party = MakeParty8(0);

            module.DispatchCastStarted(in boss, new ActorCastInfo
            {
                ActionId = AidInfernalSpinFirstCW,
                HasLocation = true,
                LocationXZ = new Vector2(100f, 100f),
                RotationRad = 0f,
                EndSec = 15.5f
            }, 10f);

            var sink0 = RunEmit(module, BuildWorld(11f, boss, party, 0, module.CurrentBounds));
            var cone0 = Assert.Single(FindHazardsByAction(sink0, AidInfernalSpinFirstAoe));
            Assert.Equal(0f, cone0.FacingRadians, 3);
            Assert.True(cone0.StartSec >= 15.6f, $"Expected delayed StartSec, got {cone0.StartSec}.");

            // Instant EventCast advances facing by -45 deg without needing OnCastFinished.
            module.DispatchEventCast(in boss, new ActorCastInfo { ActionId = AidInfernalSpinFirstAoe }, 16.0f);
            // Duplicate OnCastFinished 0.05s later must be debounced (no double step!).
            module.DispatchCastFinished(in boss, new ActorCastInfo { ActionId = AidInfernalSpinFirstAoe }, 16.05f);

            var sink1 = RunEmit(module, BuildWorld(16.1f, boss, party, 0, module.CurrentBounds));
            var cone1 = Assert.Single(FindHazardsByAction(sink1, AidInfernalSpinFirstAoe));
            Assert.Equal(-MathF.PI * 0.25f, cone1.FacingRadians, 3);
        }
        finally
        {
            TryDeleteTempDir(cacheDir);
        }
    }

    [Fact]
    public void M3sLariatComboResync_AndOwnedHintIds_AreComplete()
    {
        using var loaded = LoadM3sScript(out var cacheDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var boss = MakeBoss(new Vector2(100f, 100f));
            var party = MakeParty8(0);

            // Lariat Combo with HasLocation=false does not degenerate, and resyncs exact cast on FirstRAoe.
            module.DispatchCastStarted(in boss, new ActorCastInfo { ActionId = AidLariatComboFirstRR, HasLocation = false, RotationRad = MathF.PI * 0.5f, EndSec = 14.9f }, 10f);
            module.DispatchCastStarted(in boss, new ActorCastInfo { ActionId = AidLariatComboFirstRAoe, HasLocation = true, LocationXZ = new Vector2(85f, 100f), RotationRad = MathF.PI * 0.5f, EndSec = 16.2f }, 10.1f);
            var sink = RunEmit(module, BuildWorld(11f, boss, party, 0, module.CurrentBounds));
            var rect = Assert.Single(FindHazardsByAction(sink, AidLariatComboFirstRAoe));
            Assert.Equal(16.2f, rect.EndSec, 2);
            Assert.True(rect.StartSec >= 15.8f);

            // Verify OwnedActionIds include BrutalImpact, DopingDraught1, SpecialBombarianSpecialEnrage, MurderousMist.
            var owned = sink.EngineOwnedActionIds.ToArray();
            Assert.Contains(AidBrutalImpact, owned);
            Assert.Contains(AidDopingDraught1, owned);
            Assert.Contains(AidSpecialBombarianSpecialEnrage, owned);
            Assert.Contains(AidBarbarousBarrageMurderousMist, owned);
        }
        finally
        {
            TryDeleteTempDir(cacheDir);
        }
    }

    [Fact]
    public void M3sExternalStrategiesAndWaymarks_ValidSchema_AndSwitchesKnuckleBarrageAndFusefield()
    {
        using var loaded = LoadM3sScript(out var cacheDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var (stratDoc, wmDoc) = AttachM3sStrategies(module);

            Assert.Equal("m3s", stratDoc.DutyKey);
            Assert.Equal("m3s", wmDoc.DutyKey);
            Assert.Equal(CfcM3s, wmDoc.MapId);
            Assert.Equal(3, stratDoc.Strategies.Count);
            Assert.Equal(3, wmDoc.Presets.Count);
            foreach (var p in stratDoc.Strategies)
            {
                Assert.Equal(8, p.RolePriorityOrder.Distinct().Count());
                Assert.Contains(wmDoc.Presets, w => w.StrategyId == p.StrategyId && w.MapId == CfcM3s);
            }

            var boss = MakeBoss(new Vector2(100f, 100f));
            var partySt = MakeParty8(1); // ST local player

            // Knuckle Sandwich on MT: default ("shared") -> ST stacks on MT; cn_moogle ("invuln") -> ST avoids 6y circle.
            module.DispatchCastStarted(in boss, new ActorCastInfo { ActionId = AidKnuckleSandwich, TargetEntityId = MtId, EndSec = 15f }, 10f);

            module.ApplyStrategySelection(new DutyStrategySelection { StrategyId = "default" });
            var sinkShared = RunEmit(module, BuildWorld(11f, boss, partySt, 1, module.CurrentBounds));
            Assert.True(sinkShared.HasGoal);
            Assert.Equal(GoalHintKind.StackOnAlly, sinkShared.LastGoalHintKind);

            module.ApplyStrategySelection(new DutyStrategySelection { StrategyId = "cn_moogle" });
            var sinkInvuln = RunEmit(module, BuildWorld(11f, boss, partySt, 1, module.CurrentBounds));
            Assert.False(sinkInvuln.HasGoal);
            Assert.Contains(FindHazardsByAction(sinkInvuln, AidKnuckleSandwich), h => h.Kind == HazardKind.Circle);

            // Barbarous Barrage StateNS corner split switches between default ("adjacent") and cn_moogle ("mirror_cw").
            module.ResetRun();
            module.DispatchMapEffect(new MapEffectEvent { Index = 0x0E, State = 0x00020001u, ObservedAtSec = 10f });
            module.DispatchEventCast(in boss, new ActorCastInfo { ActionId = AidBarbarousBarrageExplosion4 }, 20f);

            module.ApplyStrategySelection(new DutyStrategySelection { StrategyId = "cn_moogle" });
            var sinkMirror = RunEmit(module, BuildWorld(20.5f, boss, partySt, 1, module.CurrentBounds));
            var saMirror = Assert.Single(sinkMirror.SlotAssignments.ToArray());
            Assert.Equal(PartyPositionMask.H1 | PartyPositionMask.D3, saMirror.Slots[0].AllowedPositions);
            Assert.Equal(PartyPositionMask.MT | PartyPositionMask.D1, saMirror.Slots[2].AllowedPositions);
        }
        finally
        {
            TryDeleteTempDir(cacheDir);
        }
    }
}
