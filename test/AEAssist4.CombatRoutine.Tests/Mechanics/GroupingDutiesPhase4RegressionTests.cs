using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Config;
using AEAssist4.Jobs;
using AEAssist4.Mechanics;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Mechanics;

/// <summary>
/// Phase 4 副本分组机制 P0 坐标复现回归测试：
/// 覆盖 1) 多人踩塔（m3s BarbarousBarrage 4/2 人塔与 CombinatorialSlotSolver 零漏人），
/// 2) 双分摊自点名安全（m11s IconStackSpread &amp; m12s P2 Netherwrath），
/// 3) 双向连线追踪与局部断线保留（m8s TowersAndLament &amp; ex72 ThornyVine），
/// 4) fru P2 光之暴走 OnEventIcon targetEntityId 解析与 IsMetadataOnly DebuffWave，
/// 5) top P1 压缩波动炮 LineStack 目标与 P2 联防 GlitchBand 搭档实坐标，
/// 6) uwu P3 泰坦石牢队列与 p10s 万魔殿地狱前坦后队分摊及 2 人塔，
/// 7) EncounterHost 挂载外部 strategies.json 预设与 OptionOverrides 端到端生效。
/// </summary>
public sealed class GroupingDutiesPhase4RegressionTests
{
    private const ulong BossId = 0x4000_0001UL;
    private const ulong MtId = 0x1000_0001UL;
    private const ulong StId = 0x1000_0002UL;
    private const ulong H1Id = 0x1000_0003UL;
    private const ulong H2Id = 0x1000_0004UL;
    private const ulong D1Id = 0x1000_0005UL;
    private const ulong D2Id = 0x1000_0006UL;
    private const ulong D3Id = 0x1000_0007UL;
    private const ulong D4Id = 0x1000_0008UL;

    private static readonly Vector2 ArenaCenter = new(100f, 100f);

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

    private static EncounterScriptLoadResult LoadDutyScript(string dutyKey, string fileName, out string tempCacheDir)
    {
        tempCacheDir = Path.Combine(Path.GetTempPath(), $"ae4_p4_{dutyKey}_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempCacheDir);
        var scriptPath = Path.Combine(FindRepoRoot(), "data", "packs", "_official", "duties", dutyKey, "scripts", fileName);
        var compiler = new EncounterScriptCompiler();
        var loaded = compiler.CompileFromFiles([scriptPath], tempCacheDir);
        Assert.True(loaded.Succeeded, $"Duty script compile failed ({dutyKey}/{fileName}): {loaded.ErrorSummary}");
        Assert.NotNull(loaded.Script);
        return loaded;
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
            // 忽略临时编译缓存清理瞬态异常。
        }
    }

    private static EncounterActor MakeBoss(uint dataId, Vector2 posXZ) => new()
    {
        EntityId = BossId,
        DataId = dataId,
        PartySlot = -1,
        IsHostile = true,
        IsTargetable = true,
        IsDead = false,
        InCombat = true,
        PositionYalms = new Vector3(posXZ.X, 0f, posXZ.Y)
    };

    private static EncounterActor[] MakeStandardParty8(
        int selfSlotIndex,
        Vector2 mtPos,
        Vector2 stPos,
        Vector2 h1Pos,
        Vector2 h2Pos,
        Vector2 d1Pos,
        Vector2 d2Pos,
        Vector2 d3Pos,
        Vector2 d4Pos) =>
    [
        new EncounterActor { EntityId = MtId, PartySlot = 0, PartyPosition = PartyPosition.MT, Role = JobRole.Tank, IsPlayer = true, IsLocalPlayer = selfSlotIndex == 0, PositionYalms = new Vector3(mtPos.X, 0f, mtPos.Y) },
        new EncounterActor { EntityId = StId, PartySlot = 1, PartyPosition = PartyPosition.ST, Role = JobRole.Tank, IsPlayer = true, IsLocalPlayer = selfSlotIndex == 1, PositionYalms = new Vector3(stPos.X, 0f, stPos.Y) },
        new EncounterActor { EntityId = H1Id, PartySlot = 2, PartyPosition = PartyPosition.H1, Role = JobRole.Healer, IsPlayer = true, IsLocalPlayer = selfSlotIndex == 2, PositionYalms = new Vector3(h1Pos.X, 0f, h1Pos.Y) },
        new EncounterActor { EntityId = H2Id, PartySlot = 3, PartyPosition = PartyPosition.H2, Role = JobRole.Healer, IsPlayer = true, IsLocalPlayer = selfSlotIndex == 3, PositionYalms = new Vector3(h2Pos.X, 0f, h2Pos.Y) },
        new EncounterActor { EntityId = D1Id, PartySlot = 4, PartyPosition = PartyPosition.D1, Role = JobRole.MeleeDps, IsPlayer = true, IsLocalPlayer = selfSlotIndex == 4, PositionYalms = new Vector3(d1Pos.X, 0f, d1Pos.Y) },
        new EncounterActor { EntityId = D2Id, PartySlot = 5, PartyPosition = PartyPosition.D2, Role = JobRole.MeleeDps, IsPlayer = true, IsLocalPlayer = selfSlotIndex == 5, PositionYalms = new Vector3(d2Pos.X, 0f, d2Pos.Y) },
        new EncounterActor { EntityId = D3Id, PartySlot = 6, PartyPosition = PartyPosition.D3, Role = JobRole.RangedDps, IsPlayer = true, IsLocalPlayer = selfSlotIndex == 6, PositionYalms = new Vector3(d3Pos.X, 0f, d3Pos.Y) },
        new EncounterActor { EntityId = D4Id, PartySlot = 7, PartyPosition = PartyPosition.D4, Role = JobRole.MagicDps, IsPlayer = true, IsLocalPlayer = selfSlotIndex == 7, PositionYalms = new Vector3(d4Pos.X, 0f, d4Pos.Y) }
    ];

    private static SlotMemberState[] BuildSlotMembers(EncounterActor[] party, int selfSlotIndex)
    {
        var members = new SlotMemberState[party.Length];
        for (var i = 0; i < party.Length; i++)
        {
            var p = party[i];
            members[i] = new SlotMemberState
            {
                EntityId = p.EntityId,
                PartySlotIndex = p.PartySlot,
                PartyPosition = p.PartyPosition,
                Role = p.Role,
                PositionXZ = p.PosXZ,
                IsAlive = !p.IsDead,
                MoveSpeedYalmsPerSec = 6f,
                IsSelf = i == selfSlotIndex
            };
        }
        return members;
    }

    private static EncounterWorldView BuildWorld(
        uint territoryId,
        float nowSec,
        EncounterActor boss,
        EncounterActor[] party,
        int selfSlotIndex,
        ArenaBoundsSpec arena,
        EncounterStatus[]? statuses = null,
        EncounterActor[]? extraActors = null)
    {
        EncounterActor[] actors = extraActors is { Length: > 0 }
            ? [boss, .. party, .. extraActors]
            : [boss, .. party];
        return new EncounterWorldView
        {
            NowSec = nowSec,
            DeltaSec = 0.016f,
            TerritoryId = territoryId,
            PhaseId = "p1",
            Player = party[selfSlotIndex],
            PlayerSlot = party[selfSlotIndex].PartySlot,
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
        module.Update(in world);
        var sink = new EncounterMechanicSink();
        sink.BeginFrame(world.NowSec);
        module.Emit(in world, sink);
        return sink;
    }

    // -------------------------------------------------------------------------
    // Scenario 1: Multi-soaker towers (m3s BarbarousBarrage 4-man & 2-man)
    // -------------------------------------------------------------------------

    [Fact]
    public void Scenario1_M3sBarbarousBarrage_EmitsMultiSoakerCapacitiesAndSolvesAll8WithoutStranding()
    {
        const uint territoryM3s = 1230u;
        const uint aidBarbarousBarrage = 37883u;
        const uint aidBarbarousBarrageExplosion4 = 38542u;

        using var loaded = LoadDutyScript("m3s", "M3sEncounterScript.cs", out var cacheDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var boss = MakeBoss(0x42D7u, ArenaCenter);
            var party = MakeStandardParty8(
                selfSlotIndex: 0,
                mtPos: new Vector2(98f, 92f),
                stPos: new Vector2(102f, 108f),
                h1Pos: new Vector2(96f, 94f),
                h2Pos: new Vector2(104f, 106f),
                d1Pos: new Vector2(98f, 95f),
                d2Pos: new Vector2(102f, 105f),
                d3Pos: new Vector2(95f, 92f),
                d4Pos: new Vector2(105f, 108f));
            var members = BuildSlotMembers(party, selfSlotIndex: 0);
            var arena = ArenaBoundsSpec.Rect(ArenaCenter, 15f, 15f);
            var solver = new CombinatorialSlotSolver();

            // 1) First wave: 2x 4-man N/S towers triggered by MapEffect index 0x0E.
            module.DispatchMapEffect(new MapEffectEvent { Index = 0x0E, State = 0x00020001u, ObservedAtSec = 10.0f });
            var world4 = BuildWorld(territoryM3s, 11.0f, boss, party, 0, arena);
            var sink4 = RunEmit(module, in world4);

            Assert.Equal(1, sink4.SlotAssignments.Length);
            var sa4 = sink4.SlotAssignments[0];
            Assert.Equal(aidBarbarousBarrage, sa4.RuleId);
            Assert.Equal((byte)2, sa4.SlotCount);
            for (var s = 0; s < sa4.SlotCount; s++)
            {
                Assert.Equal((byte)4, sa4.Slots[s].MinSoakers);
                Assert.Equal((byte)4, sa4.Slots[s].MaxSoakers);
            }

            var solved4 = solver.Solve(in sa4, DutyStrategyRuntime.Default, members, nowSec: 11.0f);
            Assert.Equal(8, solved4.AssignmentCount);
            Assert.InRange(solved4.SelfSlotIndex, 0, 1);
            var counts4 = new int[2];
            for (var i = 0; i < solved4.AssignmentCount; i++)
            {
                var entry = solved4.GetAssignment(i);
                Assert.InRange(entry.SlotIndex, 0, 1);
                counts4[entry.SlotIndex]++;
            }
            Assert.Equal(4, counts4[0]);
            Assert.Equal(4, counts4[1]);

            // 2) Second wave: 4x 2-man corner towers triggered by BarbarousBarrageExplosion4 (38542).
            module.DispatchEventCast(in boss, new ActorCastInfo { ActionId = aidBarbarousBarrageExplosion4 }, 20.1f);
            var world2 = BuildWorld(territoryM3s, 20.5f, boss, party, 0, arena);
            var sink2 = RunEmit(module, in world2);

            Assert.Equal(1, sink2.SlotAssignments.Length);
            var sa2 = sink2.SlotAssignments[0];
            Assert.Equal(aidBarbarousBarrage, sa2.RuleId);
            Assert.Equal((byte)4, sa2.SlotCount);
            for (var s = 0; s < sa2.SlotCount; s++)
            {
                Assert.Equal((byte)2, sa2.Slots[s].MinSoakers);
                Assert.Equal((byte)2, sa2.Slots[s].MaxSoakers);
            }

            var solved2 = solver.Solve(in sa2, DutyStrategyRuntime.Default, members, nowSec: 20.5f);
            Assert.Equal(8, solved2.AssignmentCount);
            Assert.InRange(solved2.SelfSlotIndex, 0, 3);
            var counts2 = new int[4];
            for (var i = 0; i < solved2.AssignmentCount; i++)
            {
                var entry = solved2.GetAssignment(i);
                Assert.InRange(entry.SlotIndex, 0, 3);
                counts2[entry.SlotIndex]++;
            }
            for (var s = 0; s < 4; s++)
                Assert.Equal(2, counts2[s]);
        }
        finally
        {
            TryDeleteTempDir(cacheDir);
        }
    }

    // -------------------------------------------------------------------------
    // Scenario 2: Self-carrier double-stack safety (m11s & m12s P2)
    // -------------------------------------------------------------------------

    [Fact]
    public void Scenario2a_M11sIconStackSpread_SelfCarrierAvoidsOtherCarrierAndNeverGoalsOntoOther()
    {
        const uint territoryM11s = 1325u;
        const uint iconCrushingComet = 161u;
        const uint aidCrushingComet = 46101u;

        using var loaded = LoadDutyScript("m11s", "M11sEncounterScript.cs", out var cacheDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var boss = MakeBoss(0x4AE0u, ArenaCenter);
            var selfPos = new Vector2(90f, 100f);
            var otherCarrierPos = new Vector2(110f, 100f);
            // Local player is H1 (slot 2, G1); other concurrent stack carrier is H2 (slot 3, G2).
            var party = MakeStandardParty8(
                selfSlotIndex: 2,
                mtPos: new Vector2(91f, 97f),
                stPos: new Vector2(109f, 97f),
                h1Pos: selfPos,
                h2Pos: otherCarrierPos,
                d1Pos: new Vector2(92f, 102f),
                d2Pos: new Vector2(108f, 102f),
                d3Pos: new Vector2(89f, 101f),
                d4Pos: new Vector2(111f, 101f));
            var arena = ArenaBoundsSpec.Rect(ArenaCenter, 20f, 20f);

            module.DispatchEventIcon(in boss, iconCrushingComet, targetEntityId: H1Id, nowSec: 10.0f);
            module.DispatchEventIcon(in boss, iconCrushingComet, targetEntityId: H2Id, nowSec: 10.0f);

            var world = BuildWorld(territoryM11s, 10.5f, boss, party, 2, arena);
            var sink = RunEmit(module, in world);

            var hasOtherCarrierAvoidance = false;
            for (var i = 0; i < sink.Hazards.Length; i++)
            {
                Assert.NotEqual(H1Id, sink.Hazards[i].OwnerEntityId);
                if (sink.Hazards[i].OwnerEntityId == H2Id && sink.HazardMeta[i].ActionId == aidCrushingComet)
                {
                    Assert.Equal(HazardKind.Circle, sink.Hazards[i].Kind);
                    Assert.True(Vector2.Distance(sink.Hazards[i].Origin, otherCarrierPos) < 0.1f);
                    hasOtherCarrierAvoidance = true;
                }
            }
            Assert.True(hasOtherCarrierAvoidance, "Self-carrier must receive an avoidance hazard around the other stack carrier.");

            // Must not goal onto the other stack carrier (nor overwrite with a stack goal on H2).
            Assert.NotEqual(H2Id, sink.Goal.TargetEntityId);
            Assert.NotEqual(H2Id, sink.ActiveStackGoalTargetId);
            if (sink.HasGoal)
            {
                Assert.True(
                    Vector2.Distance(sink.Goal.TargetPosition, otherCarrierPos) > 6.0f,
                    $"Self-carrier gather goal must stay clear of other carrier, got {sink.Goal.TargetPosition}.");
            }
        }
        finally
        {
            TryDeleteTempDir(cacheDir);
        }
    }

    [Fact]
    public void Scenario2b_M12sP2Netherwrath_SelfCarrierAvoidsOtherCarrierAndNeverGoalsOntoOther()
    {
        const uint territoryM12s = 1327u;
        const uint oidLindwurmP2 = 0x4B02u;
        const uint aidNetherwrathNear = 46382u;

        using var loaded = LoadDutyScript("m12s", "M12sEncounterScript.cs", out var cacheDir);
        try
        {
            var multi = Assert.IsAssignableFrom<MultiBossEncounterScript>(loaded.Script);
            var bossP2 = MakeBoss(oidLindwurmP2, ArenaCenter);
            var selfPos = new Vector2(96f, 100f);
            var otherCarrierPos = new Vector2(104f, 100f);
            // Local player MT (dist 4y) and ST (dist 4y) are the 2 closest players to Boss -> both are NetherwrathNear carriers.
            var party = MakeStandardParty8(
                selfSlotIndex: 0,
                mtPos: selfPos,
                stPos: otherCarrierPos,
                h1Pos: new Vector2(89f, 97f),
                h2Pos: new Vector2(111f, 97f),
                d1Pos: new Vector2(89f, 100f),
                d2Pos: new Vector2(111f, 100f),
                d3Pos: new Vector2(89f, 103f),
                d4Pos: new Vector2(111f, 103f));
            var arena = ArenaBoundsSpec.Circle(ArenaCenter, 20f);

            // Sync active boss stage to P2 Lindwurm.
            var preWorld = BuildWorld(territoryM12s, 9.5f, bossP2, party, 0, arena);
            multi.Update(in preWorld);
            var p2Module = multi.ActiveBossModule;
            Assert.NotNull(p2Module);

            p2Module.DispatchCastStarted(in bossP2, new ActorCastInfo
            {
                ActionId = aidNetherwrathNear,
                StartSec = 10.0f,
                EndSec = 15.0f
            }, 10.0f);

            var world = BuildWorld(territoryM12s, 10.5f, bossP2, party, 0, arena);
            multi.Update(in world);
            var sink = new EncounterMechanicSink();
            sink.BeginFrame(world.NowSec);
            multi.Emit(in world, sink);

            var hasOtherCarrierAvoidance = false;
            for (var i = 0; i < sink.Hazards.Length; i++)
            {
                Assert.NotEqual(MtId, sink.Hazards[i].OwnerEntityId);
                if (sink.Hazards[i].OwnerEntityId == StId && sink.HazardMeta[i].ActionId == aidNetherwrathNear)
                {
                    Assert.Equal(HazardKind.Circle, sink.Hazards[i].Kind);
                    Assert.True(Vector2.Distance(sink.Hazards[i].Origin, otherCarrierPos) < 0.1f);
                    hasOtherCarrierAvoidance = true;
                }
            }
            Assert.True(hasOtherCarrierAvoidance, "Netherwrath self-carrier must receive an avoidance hazard around the second carrier.");

            Assert.NotEqual(StId, sink.Goal.TargetEntityId);
            Assert.NotEqual(StId, sink.ActiveStackGoalTargetId);
            if (sink.HasGoal)
            {
                Assert.True(
                    Vector2.Distance(sink.Goal.TargetPosition, otherCarrierPos) > 6.0f,
                    $"Netherwrath self-carrier goal must stay outside the other carrier's stack radius, got {sink.Goal.TargetPosition}.");
            }
        }
        finally
        {
            TryDeleteTempDir(cacheDir);
        }
    }

    // -------------------------------------------------------------------------
    // Scenario 3: Bidirectional tether tracking (m8s & ex72)
    // -------------------------------------------------------------------------

    [Fact]
    public void Scenario3a_M8sTowersAndLament_TracksPartnerWhenLocalPlayerIsTetherTarget()
    {
        const uint territoryM8s = 1263u;
        const uint tetherBlueChains = 318u;

        using var loaded = LoadDutyScript("m8s", "M8sEncounterScript.cs", out var cacheDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var boss = MakeBoss(0x4727u, ArenaCenter);
            var selfPos = new Vector2(90f, 100f);
            var partnerPos = new Vector2(110f, 100f);
            var party = MakeStandardParty8(
                selfSlotIndex: 2,
                mtPos: new Vector2(100f, 92f),
                stPos: new Vector2(100f, 108f),
                h1Pos: selfPos,
                h2Pos: new Vector2(105f, 95f),
                d1Pos: partnerPos,
                d2Pos: new Vector2(95f, 105f),
                d3Pos: new Vector2(95f, 95f),
                d4Pos: new Vector2(105f, 105f));
            var arena = ArenaBoundsSpec.Circle(ArenaCenter, 12f);

            // Feed tether with D1 as Source and local player H1 as TargetEntityId (not SourceId).
            module.DispatchTethered(in party[4], new ActorTetherEvent
            {
                TetherId = tetherBlueChains,
                TargetEntityId = H1Id
            }, 10.0f);

            var world = BuildWorld(territoryM8s, 10.5f, boss, party, 2, arena);
            var sink = RunEmit(module, in world);

            Assert.Equal(1, sink.CoupledBands.Length);
            var band = sink.CoupledBands[0];
            Assert.Equal(tetherBlueChains, band.RuleId);
            Assert.Equal(CoupledBandKind.PairDistanceBand, band.Kind);
            Assert.Equal(D1Id, band.PartnerEntityId);
            Assert.Equal(partnerPos, band.AnchorXZ);
            Assert.Equal(25f, band.MinDistanceYalms);
        }
        finally
        {
            TryDeleteTempDir(cacheDir);
        }
    }

    [Fact]
    public void Scenario3b_Ex72ThornyVine_TracksReverseTetherAndPreservesSelfPairWhenOtherPairUntethers()
    {
        const uint territoryEx72 = 1271u;
        const uint tetherThornyVine = 18u;

        using var loaded = LoadDutyScript("ex72", "Ex72EncounterScript.cs", out var cacheDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var boss = MakeBoss(0x47C6u, ArenaCenter);
            var selfPos = new Vector2(92f, 100f);
            var partnerPos = new Vector2(108f, 100f);
            var party = MakeStandardParty8(
                selfSlotIndex: 3,
                mtPos: new Vector2(100f, 92f),
                stPos: new Vector2(100f, 108f),
                h1Pos: new Vector2(95f, 95f),
                h2Pos: selfPos,
                d1Pos: new Vector2(100f, 106f),
                d2Pos: new Vector2(105f, 105f),
                d3Pos: new Vector2(95f, 105f),
                d4Pos: partnerPos);
            var arena = ArenaBoundsSpec.Circle(ArenaCenter, 16f);

            // Feed 2 concurrent tethers: self pair (D4 -> H2, local player is TargetId) and another pair (MT -> D1).
            module.DispatchTethered(in party[7], new ActorTetherEvent { TetherId = tetherThornyVine, TargetEntityId = H2Id }, 10.0f);
            module.DispatchTethered(in party[0], new ActorTetherEvent { TetherId = tetherThornyVine, TargetEntityId = D1Id }, 10.0f);

            // Untether ONLY the other pair (MT -> D1).
            module.DispatchUntethered(in party[0], new ActorTetherEvent { TetherId = tetherThornyVine, TargetEntityId = D1Id }, 10.5f);

            var world = BuildWorld(territoryEx72, 11.0f, boss, party, 3, arena);
            var sink = RunEmit(module, in world);

            Assert.Equal(1, sink.CoupledBands.Length);
            var band = sink.CoupledBands[0];
            Assert.Equal(D4Id, band.PartnerEntityId);
            Assert.Equal(partnerPos, band.AnchorXZ);
            Assert.Equal(25f, band.MinDistanceYalms);
        }
        finally
        {
            TryDeleteTempDir(cacheDir);
        }
    }

    // -------------------------------------------------------------------------
    // Scenario 4: fru P2 LightRampant OnEventIcon targetEntityId + metadata DebuffWave
    // -------------------------------------------------------------------------

    [Fact]
    public void Scenario4_FruP2LightRampant_ResolvesBossEventIconTargetAndMetadataDebuffWaveSkipsBogusCenterGoal()
    {
        const uint territoryFru = 1238u;
        const uint aidBmrLightRampant = 40212u;
        const uint aidBmrLuminousHammer = 40218u;
        const uint aidPowerfulLight = 40217u;
        const uint iconLuminousHammer = 0x1A4u;
        const uint sidWeightOfLight = 4159u;

        using var loaded = LoadDutyScript("fru", "FruEncounterScript.cs", out var cacheDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var boss = MakeBoss(0x459Bu, ArenaCenter);
            Assert.Equal(-1, boss.PartySlot);

            var party = MakeStandardParty8(
                selfSlotIndex: 2,
                mtPos: new Vector2(100f, 90f),
                stPos: new Vector2(100f, 110f),
                h1Pos: new Vector2(96f, 100f),
                h2Pos: new Vector2(104f, 100f),
                d1Pos: new Vector2(92f, 95f),
                d2Pos: new Vector2(108f, 95f),
                d3Pos: new Vector2(92f, 105f),
                d4Pos: new Vector2(108f, 105f));
            var arena = ArenaBoundsSpec.Circle(ArenaCenter, 20f);

            // (a) OnEventIcon from Boss (PartySlot = -1) with player targetEntityId resolves local player H1 as puddle baiter.
            module.DispatchCastStarted(in boss, new ActorCastInfo { ActionId = aidBmrLightRampant, StartSec = 10.0f, EndSec = 15.0f }, 10.0f);
            module.DispatchEventIcon(in boss, iconLuminousHammer, targetEntityId: H1Id, nowSec: 10.2f);
            module.DispatchEventIcon(in boss, iconLuminousHammer, targetEntityId: H2Id, nowSec: 10.2f);

            var worldBait = BuildWorld(territoryFru, 11.0f, boss, party, 2, arena);
            var sinkBait = RunEmit(module, in worldBait);

            Assert.True(sinkBait.HasGoal && sinkBait.GoalIsMandatory, "Puddle baiter resolved via Boss OnEventIcon targetEntityId must receive a mandatory bait lane goal.");
            Assert.Equal(GoalHintKind.PointAnchor, sinkBait.LastGoalHintKind);
            Assert.True(
                MathF.Abs(sinkBait.Goal.TargetPosition.X - ArenaCenter.X) >= 14.0f,
                $"Expected outer rim puddle bait lane (|X-100|>=14), got {sinkBait.Goal.TargetPosition}.");

            var hasOtherBaiterHazard = false;
            for (var i = 0; i < sinkBait.Hazards.Length; i++)
            {
                if (sinkBait.Hazards[i].OwnerEntityId == H2Id && sinkBait.HazardMeta[i].ActionId == aidBmrLuminousHammer)
                    hasOtherBaiterHazard = true;
            }
            Assert.True(hasOtherBaiterHazard, "Puddle baiter must receive an avoidance hazard around the other puddle baiter.");

            // (b) Metadata-only SubmitDebuffWave (WeightOfLight on self alone, LR inactive) must NOT emit a bogus ArenaCenter forced stack goal or center spread hazard.
            module.ResetRun();
            module.DispatchStatusGain(in party[2], new ActorStatusEvent { StatusId = sidWeightOfLight, RemainingSec = 8.0f }, 30.0f);

            var worldMeta = BuildWorld(territoryFru, 31.0f, boss, party, 2, arena);
            var sinkMeta = RunEmit(module, in worldMeta);

            Assert.Equal(1, sinkMeta.DebuffWaves.Length);
            Assert.Equal(aidPowerfulLight, sinkMeta.DebuffWaves[0].WaveId);
            Assert.Equal(sidWeightOfLight, sinkMeta.DebuffWaves[0].StatusId);
            Assert.True(sinkMeta.DebuffWaves[0].IsMetadataOnly);
            Assert.False(sinkMeta.HasGoal, "Metadata-only SubmitDebuffWave must not emit a bogus ArenaCenter forced stack goal.");
            Assert.Equal(0, sinkMeta.Hazards.Length);
        }
        finally
        {
            TryDeleteTempDir(cacheDir);
        }
    }

    // -------------------------------------------------------------------------
    // Scenario 5: top P1 CondensedWaveCannonKyrios + P2 EmitGlitchBand AnchorXZ
    // -------------------------------------------------------------------------

    [Fact]
    public void Scenario5_TopP1LineStackGoalAndP2GlitchBandPartnerLiveAnchor()
    {
        const uint territoryTop = 1122u;
        const uint aidPantokrator = 31499u;
        const uint aidCondensedWaveCannonKyrios = 31503u;
        const uint aidPartySynergyM = 31550u;
        const uint aidEfficientBladework = 31526u;
        const uint sidInLine1 = 0xBBCu;
        const uint sidInLine2 = 0xBBDu;
        const uint sidInLine3 = 0xBBEu;
        const uint sidInLine4 = 0xBBFu;
        const uint sidMidGlitch = 3427u;
        const uint iconPartySynergyCircle = 416u;

        using var loaded = LoadDutyScript("top", "TopEncounterScript.cs", out var cacheDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var boss = MakeBoss(15708u, ArenaCenter);
            var h1StackPos = new Vector2(93f, 105f);
            var h2StackPos = new Vector2(107f, 105f);
            var stPartnerPos = new Vector2(113f, 94f);
            var party = MakeStandardParty8(
                selfSlotIndex: 0,
                mtPos: new Vector2(96f, 103f),
                stPos: stPartnerPos,
                h1Pos: h1StackPos,
                h2Pos: h2StackPos,
                d1Pos: new Vector2(90f, 92f),
                d2Pos: new Vector2(110f, 92f),
                d3Pos: new Vector2(94f, 108f),
                d4Pos: new Vector2(106f, 108f));
            var arena = ArenaBoundsSpec.Circle(ArenaCenter, 20f);

            // (a) P1 Pantokrator -> CondensedWaveCannonKyrios (stackOrder=3 on H1 & H2; spreadOrder=1 on D1 & D2; local player MT has order=2).
            module.DispatchCastStarted(in boss, new ActorCastInfo { ActionId = aidPantokrator, StartSec = 10.0f, EndSec = 15.0f }, 10.0f);
            EncounterStatus[] p1Statuses =
            [
                new EncounterStatus { TargetEntityId = D1Id, StatusId = sidInLine1, RemainingSec = 20f },
                new EncounterStatus { TargetEntityId = D2Id, StatusId = sidInLine1, RemainingSec = 20f },
                new EncounterStatus { TargetEntityId = MtId, StatusId = sidInLine2, RemainingSec = 20f },
                new EncounterStatus { TargetEntityId = StId, StatusId = sidInLine2, RemainingSec = 20f },
                new EncounterStatus { TargetEntityId = H1Id, StatusId = sidInLine3, RemainingSec = 20f },
                new EncounterStatus { TargetEntityId = H2Id, StatusId = sidInLine3, RemainingSec = 20f },
                new EncounterStatus { TargetEntityId = D3Id, StatusId = sidInLine4, RemainingSec = 20f },
                new EncounterStatus { TargetEntityId = D4Id, StatusId = sidInLine4, RemainingSec = 20f }
            ];

            var worldP1 = BuildWorld(territoryTop, 11.0f, boss, party, 0, arena, statuses: p1Statuses);
            var sinkP1 = RunEmit(module, in worldP1);

            Assert.True(sinkP1.HasGoal && sinkP1.GoalIsMandatory, "Eligible P1 stacker must receive a mandatory LineStack goal.");
            Assert.Equal(GoalHintKind.LineStack, sinkP1.LastGoalHintKind);
            Assert.Equal(H1Id, sinkP1.ActiveStackGoalTargetId);
            Assert.Equal(H1Id, sinkP1.Goal.TargetEntityId);

            // Same-LP carrier H1 must NOT be emitted as a dodge hazard; opposite-LP carrier H2 gets the avoidance beam.
            var hasOppositeBeam = false;
            for (var i = 0; i < sinkP1.Hazards.Length; i++)
            {
                if (sinkP1.HazardMeta[i].ActionId != aidCondensedWaveCannonKyrios)
                    continue;
                Assert.NotEqual(H1Id, sinkP1.Hazards[i].OwnerEntityId);
                if (sinkP1.Hazards[i].OwnerEntityId == H2Id)
                    hasOppositeBeam = true;
            }
            Assert.True(hasOppositeBeam, "Opposite-LP CondensedWaveCannonKyrios beam should still be avoided.");

            // (b) P2 Party Synergy EmitGlitchBand -> CoupledBand.AnchorXZ equals partner's live position (non-zero).
            module.ResetRun();
            var psCast = new ActorCastInfo { ActionId = aidPartySynergyM, StartSec = 20.0f, EndSec = 25.0f };
            var ebCast = new ActorCastInfo { ActionId = aidEfficientBladework, StartSec = 21.0f, EndSec = 25.0f };
            module.DispatchCastStarted(in boss, in psCast, 20.0f);
            module.DispatchCastStarted(in boss, in ebCast, 21.0f);
            module.DispatchStatusGain(in party[0], new ActorStatusEvent { StatusId = sidMidGlitch, RemainingSec = 20f }, 21.2f);
            module.DispatchEventIcon(in boss, iconPartySynergyCircle, targetEntityId: MtId, nowSec: 21.5f);
            module.DispatchEventIcon(in boss, iconPartySynergyCircle, targetEntityId: StId, nowSec: 21.5f);
            module.DispatchEventCast(in boss, in ebCast, 25.0f);

            var worldP2 = BuildWorld(territoryTop, 26.0f, boss, party, 0, arena);
            var sinkP2 = RunEmit(module, in worldP2);

            Assert.Equal(1, sinkP2.CoupledBands.Length);
            var band = sinkP2.CoupledBands[0];
            Assert.Equal(aidPartySynergyM, band.RuleId);
            Assert.Equal(StId, band.PartnerEntityId);
            Assert.NotEqual(Vector2.Zero, band.AnchorXZ);
            Assert.Equal(stPartnerPos, band.AnchorXZ);
            Assert.Equal(20f, band.MinDistanceYalms);
            Assert.Equal(26f, band.MaxDistanceYalms);
        }
        finally
        {
            TryDeleteTempDir(cacheDir);
        }
    }

    // -------------------------------------------------------------------------
    // Scenario 6: uwu P3 UwuGaolQueueComponent & p10s Harrowing Hell / 2-man towers
    // -------------------------------------------------------------------------

    [Fact]
    public void Scenario6a_UwuP3GaolQueue_BossCastsWithTargetEntityIdAssignThreeDistinctVictimSlots()
    {
        const uint territoryUwu = 777u;
        const uint oidTitan = 0x2217u;
        const uint aidGraniteGaol = 11068u;

        using var loaded = LoadDutyScript("uwu", "UwuEncounterScript.cs", out var cacheDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var titan = MakeBoss(oidTitan, new Vector2(100f, 84f));
            Assert.Equal(-1, titan.PartySlot);

            var party = MakeStandardParty8(
                selfSlotIndex: 2,
                mtPos: new Vector2(100f, 92f),
                stPos: new Vector2(102f, 94f),
                h1Pos: new Vector2(96f, 100f),
                h2Pos: new Vector2(104f, 100f),
                d1Pos: new Vector2(98f, 98f),
                d2Pos: new Vector2(102f, 98f),
                d3Pos: new Vector2(95f, 105f),
                d4Pos: new Vector2(105f, 105f));
            var members = BuildSlotMembers(party, selfSlotIndex: 2);
            var arena = ArenaBoundsSpec.Circle(ArenaCenter, 20f);

            // Feed 3 Granite Gaol casts from Titan (PartySlot = -1) targeting H1, D1, and D3 via TargetEntityId.
            module.DispatchCastStarted(in titan, new ActorCastInfo { ActionId = aidGraniteGaol, TargetEntityId = H1Id, StartSec = 10.0f, EndSec = 17.5f }, 10.0f);
            module.DispatchCastStarted(in titan, new ActorCastInfo { ActionId = aidGraniteGaol, TargetEntityId = D1Id, StartSec = 10.0f, EndSec = 17.5f }, 10.0f);
            module.DispatchCastStarted(in titan, new ActorCastInfo { ActionId = aidGraniteGaol, TargetEntityId = D3Id, StartSec = 10.0f, EndSec = 17.5f }, 10.0f);

            var world = BuildWorld(territoryUwu, 10.5f, titan, party, 2, arena);
            var sink = RunEmit(module, in world);

            Assert.Equal(1, sink.SlotAssignments.Length);
            var sa = sink.SlotAssignments[0];
            Assert.Equal(aidGraniteGaol, sa.RuleId);
            Assert.Equal((byte)3, sa.SlotCount);
            Assert.True(sa.AllowedPartyMask.Has(2) && sa.AllowedPartyMask.Has(4) && sa.AllowedPartyMask.Has(6));
            Assert.False(sa.AllowedPartyMask.Has(0));

            var solver = new CombinatorialSlotSolver();
            var solved = solver.Solve(in sa, DutyStrategyRuntime.Default, members, nowSec: 10.5f);
            Assert.Equal(3, solved.AssignmentCount);

            var usedSlots = new HashSet<int>();
            var assignedVictims = new HashSet<ulong>();
            for (var i = 0; i < solved.AssignmentCount; i++)
            {
                var entry = solved.GetAssignment(i);
                Assert.InRange(entry.SlotIndex, 0, 2);
                Assert.True(usedSlots.Add(entry.SlotIndex), "Each gaol victim must receive a distinct queue slot.");
                assignedVictims.Add(entry.EntityId);
            }
            Assert.Contains(H1Id, assignedVictims);
            Assert.Contains(D1Id, assignedVictims);
            Assert.Contains(D3Id, assignedVictims);
        }
        finally
        {
            TryDeleteTempDir(cacheDir);
        }
    }

    [Fact]
    public void Scenario6b_P10sHarrowingHellEmitsTankFrontAndPartyBehindGoalsAndTower33434Emits2ManSoakers()
    {
        const uint territoryP10s = 1150u;
        const uint oidBoss = 0x3F1Du;
        const uint aidHarrowingHellHit1 = 33424u;
        const uint aidTower2Man = 33434u;

        using var loaded = LoadDutyScript("p10spandaemonium", "P10spandaemoniumEncounterScript.cs", out var cacheDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var boss = MakeBoss(oidBoss, new Vector2(100f, 85f));
            var party = MakeStandardParty8(
                selfSlotIndex: 0,
                mtPos: new Vector2(100f, 92f),
                stPos: new Vector2(101f, 92f),
                h1Pos: new Vector2(98f, 96f),
                h2Pos: new Vector2(102f, 96f),
                d1Pos: new Vector2(97f, 98f),
                d2Pos: new Vector2(103f, 98f),
                d3Pos: new Vector2(96f, 100f),
                d4Pos: new Vector2(104f, 100f));
            var arena = ArenaBoundsSpec.Rect(ArenaCenter, 13f, 15f);

            // (a) Harrowing Hell (33424): must emit tank-front / party-behind stack goals and ZERO full-arena dodge rect hazards.
            module.DispatchCastStarted(in boss, new ActorCastInfo
            {
                ActionId = aidHarrowingHellHit1,
                StartSec = 10.0f,
                EndSec = 11.5f
            }, 10.0f);

            var tankWorld = BuildWorld(territoryP10s, 10.5f, boss, party, 0, arena);
            var tankSink = RunEmit(module, in tankWorld);
            Assert.Equal(0, tankSink.Hazards.Length);
            Assert.True(tankSink.HasGoal && tankSink.GoalIsMandatory);
            Assert.Equal(GoalHintKind.PointAnchor, tankSink.LastGoalHintKind);
            Assert.Equal(new Vector2(100f, 89.5f), tankSink.Goal.TargetPosition);

            var partyParty = MakeStandardParty8(
                selfSlotIndex: 2,
                mtPos: new Vector2(100f, 92f),
                stPos: new Vector2(101f, 92f),
                h1Pos: new Vector2(98f, 96f),
                h2Pos: new Vector2(102f, 96f),
                d1Pos: new Vector2(97f, 98f),
                d2Pos: new Vector2(103f, 98f),
                d3Pos: new Vector2(96f, 100f),
                d4Pos: new Vector2(104f, 100f));
            var partyWorld = BuildWorld(territoryP10s, 10.5f, boss, partyParty, 2, arena);
            var partySink = RunEmit(module, in partyWorld);
            Assert.Equal(0, partySink.Hazards.Length);
            Assert.True(partySink.HasGoal && partySink.GoalIsMandatory);
            Assert.Equal(GoalHintKind.SoakDisk, partySink.LastGoalHintKind);
            Assert.Equal(new Vector2(100f, 94.5f), partySink.Goal.TargetPosition);

            // (b) 2-man towers (33434): 4 towers emit MinSoakers = 2, MaxSoakers = 2 and solve cleanly for all 8 players.
            module.ResetRun();
            Vector2[] towerPositions =
            [
                new(92f, 92f),
                new(108f, 92f),
                new(92f, 108f),
                new(108f, 108f)
            ];
            for (var i = 0; i < towerPositions.Length; i++)
            {
                var caster = new EncounterActor
                {
                    EntityId = 0x5000_0001UL + (ulong)i,
                    PartySlot = -1,
                    PositionYalms = new Vector3(towerPositions[i].X, 0f, towerPositions[i].Y)
                };
                module.DispatchCastStarted(in caster, new ActorCastInfo
                {
                    ActionId = aidTower2Man,
                    HasLocation = true,
                    LocationXZ = towerPositions[i],
                    StartSec = 30.0f,
                    EndSec = 36.0f
                }, 30.0f);
            }

            var towerWorld = BuildWorld(territoryP10s, 31.0f, boss, party, 0, arena);
            var towerSink = RunEmit(module, in towerWorld);

            Assert.Equal(1, towerSink.SlotAssignments.Length);
            var towerSpec = towerSink.SlotAssignments[0];
            Assert.Equal(aidTower2Man, towerSpec.RuleId);
            Assert.Equal((byte)4, towerSpec.SlotCount);
            for (var s = 0; s < towerSpec.SlotCount; s++)
            {
                Assert.Equal((byte)2, towerSpec.Slots[s].MinSoakers);
                Assert.Equal((byte)2, towerSpec.Slots[s].MaxSoakers);
            }

            var solver = new CombinatorialSlotSolver();
            var members = BuildSlotMembers(party, selfSlotIndex: 0);
            var solved = solver.Solve(in towerSpec, DutyStrategyRuntime.Default, members, nowSec: 31.0f);
            Assert.Equal(8, solved.AssignmentCount);
            var towerCounts = new int[4];
            for (var i = 0; i < solved.AssignmentCount; i++)
            {
                var entry = solved.GetAssignment(i);
                Assert.InRange(entry.SlotIndex, 0, 3);
                towerCounts[entry.SlotIndex]++;
            }
            for (var s = 0; s < 4; s++)
                Assert.Equal(2, towerCounts[s]);
        }
        finally
        {
            TryDeleteTempDir(cacheDir);
        }
    }

    // -------------------------------------------------------------------------
    // Scenario 7: External strategies.json catalog mounting via EncounterHost
    // -------------------------------------------------------------------------

    [Fact]
    public void Scenario7_EncounterHostMountsExternalStrategiesJsonOntoEx74AndAppliesPresetAndOverrides()
    {
        const uint territoryEx74 = 1308u;
        const uint aidExpress = 45670u;
        var tempCacheDir = Path.Combine(Path.GetTempPath(), $"ae4_p4_ex74_host_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempCacheDir);
        try
        {
            var config = new Configuration();
            config.Mechanics.Enabled = true;
            config.Mechanics.CustomDutiesDirectory = Path.Combine(FindRepoRoot(), "data", "packs", "_official", "duties");

            // Select non-default "game8" preset and override "p3.electray" -> "cn_lp_rows".
            var selection = config.Mechanics.GetOrCreateEncounterSelection("ex74");
            selection.StrategyId = "game8";
            selection.OptionOverrides["p3.electray"] = "cn_lp_rows";

            using var host = new EncounterHost(config, scriptCacheDirectoryOverride: tempCacheDir);
            Assert.True(host.PrewarmTerritoryForReplay(territoryEx74, TimeSpan.FromSeconds(45)));
            Assert.Equal("ex74", host.ActiveDutyKey);
            Assert.True(host.ActiveStrategies.HasStrategies);
            Assert.True(host.ActiveStrategies.TryGetProfile("game8", out _));
            Assert.Equal("game8", host.ActiveStrategyId);
            Assert.Equal("game8", host.ActiveStrategyRuntime.StrategyId);
            Assert.False(host.ActiveStrategyRuntime.PreferClockwise);
            Assert.Equal("jp_north_kb", host.ActiveStrategyRuntime.GetOption("p1.express"));
            Assert.Equal("cn_lp_rows", host.ActiveStrategyRuntime.GetOption("p3.electray"));

            // Prove Ex74EncounterScript itself consumes the mounted ActiveStrategy end-to-end:
            // Under "game8" (p1.express = "jp_north_kb"), G1 Dead Man's Express anchor is Car1Center + (-4, -6) = (96, 94).
            var sinkGame8 = new EncounterMechanicSink();
            var frame1 = BuildEx74ExpressFrame(nowMs: 1_000L, seq: 1UL, aidExpress, emitCastStartedEvent: true);
            sinkGame8.BeginFrame(1.0f, in frame1);
            Assert.True(host.EvaluateFrame(in frame1, nowSec: 1.0f, runtimeSessionId: 1L, sinkGame8));
            Assert.True(sinkGame8.HasGoal);
            Assert.Equal(GoalHintKind.PointAnchor, sinkGame8.LastGoalHintKind);
            Assert.Equal(new Vector2(96f, 94f), sinkGame8.Goal.TargetPosition);

            // Switch to "default" preset (p1.express = "std_kb"): anchor must shift to Car1Center + (-4.5, -2) = (95.5, 98).
            selection.StrategyId = "default";
            selection.OptionOverrides.Clear();
            host.ApplyCurrentStrategySelection();
            Assert.Equal("default", host.ActiveStrategyRuntime.StrategyId);
            Assert.True(host.ActiveStrategyRuntime.PreferClockwise);
            Assert.Equal("std_kb", host.ActiveStrategyRuntime.GetOption("p1.express"));

            var sinkDefault = new EncounterMechanicSink();
            var frame2 = BuildEx74ExpressFrame(nowMs: 1_100L, seq: 2UL, aidExpress, emitCastStartedEvent: false);
            sinkDefault.BeginFrame(1.1f, in frame2);
            Assert.True(host.EvaluateFrame(in frame2, nowSec: 1.1f, runtimeSessionId: 1L, sinkDefault));
            Assert.True(sinkDefault.HasGoal);
            Assert.Equal(new Vector2(95.5f, 98f), sinkDefault.Goal.TargetPosition);

            // Apply OptionOverride "p1.express" = "jp_north_kb" on top of "default": script reflects override immediately.
            selection.OptionOverrides["p1.express"] = "jp_north_kb";
            host.ApplyCurrentStrategySelection();
            Assert.Equal("default", host.ActiveStrategyRuntime.StrategyId);
            Assert.Equal("jp_north_kb", host.ActiveStrategyRuntime.GetOption("p1.express"));

            var sinkOverride = new EncounterMechanicSink();
            var frame3 = BuildEx74ExpressFrame(nowMs: 1_200L, seq: 3UL, aidExpress, emitCastStartedEvent: false);
            sinkOverride.BeginFrame(1.2f, in frame3);
            Assert.True(host.EvaluateFrame(in frame3, nowSec: 1.2f, runtimeSessionId: 1L, sinkOverride));
            Assert.True(sinkOverride.HasGoal);
            Assert.Equal(new Vector2(96f, 94f), sinkOverride.Goal.TargetPosition);
        }
        finally
        {
            TryDeleteTempDir(tempCacheDir);
        }
    }

    private static CombatFrame BuildEx74ExpressFrame(long nowMs, ulong seq, uint aidExpress, bool emitCastStartedEvent)
    {
        var party = new[]
        {
            MakeFrameMember(0, MtId, JobId.Warrior, JobRole.Tank, new Vector3(100f, 0f, 100f), PartyPosition.MT),
            MakeFrameMember(1, StId, JobId.Paladin, JobRole.Tank, new Vector3(102f, 0f, 100f), PartyPosition.ST),
            MakeFrameMember(2, H1Id, JobId.WhiteMage, JobRole.Healer, new Vector3(98f, 0f, 102f), PartyPosition.H1),
            MakeFrameMember(3, H2Id, JobId.Scholar, JobRole.Healer, new Vector3(102f, 0f, 102f), PartyPosition.H2),
            MakeFrameMember(4, D1Id, JobId.Dragoon, JobRole.MeleeDps, new Vector3(98f, 0f, 104f), PartyPosition.D1),
            MakeFrameMember(5, D2Id, JobId.Reaper, JobRole.MeleeDps, new Vector3(102f, 0f, 104f), PartyPosition.D2),
            MakeFrameMember(6, D3Id, JobId.Bard, JobRole.RangedDps, new Vector3(96f, 0f, 104f), PartyPosition.D3),
            MakeFrameMember(7, D4Id, JobId.Pictomancer, JobRole.MagicDps, new Vector3(104f, 0f, 104f), PartyPosition.D4)
        };
        var boss = new EntitySnapshot(
            ObjectId: BossId,
            DataId: 0x4995u,
            Category: CombatEntityCategory.Hostile,
            PositionYalms: new Vector3(100f, 0f, 85f),
            HitboxRadiusYalms: 5f,
            FacingRadians: 0f,
            IsMoving: false,
            IsCasting: true,
            CastActionId: aidExpress,
            CastRemainingMs: 5_000L,
            IsTargetable: true,
            IsHostile: true,
            IsDead: false,
            InCombat: true,
            CurrentHp: 10_000_000u,
            MaxHp: 10_000_000u,
            CurrentMp: 0u,
            MaxMp: 0u,
            CurrentTargetObjectId: MtId)
        {
            IsBoss = true
        };
        CombatEvent[] events = emitCastStartedEvent
            ? [new CombatEvent(CombatEventKind.CastStarted, BossId, aidExpress, nowMs, 1, 1)]
            : [];

        return new CombatFrame
        {
            Header = new CombatFrameHeader(nowMs, 1308u, seq),
            Encounter = new EncounterSnapshot
            {
                TerritoryId = 1308u,
                DutyState = DutyState.InProgress,
                InCombat = true,
                CombatElapsedMs = nowMs
            },
            Player = new PlayerSnapshot
            {
                ObjectId = MtId,
                JobId = JobId.Warrior,
                Role = JobRole.Tank,
                Level = 100,
                InCombat = true,
                IsDead = false,
                PositionYalms = new Vector3(100f, 0f, 100f),
                PartyPosition = PartyPosition.MT
            },
            Party = party,
            Entities = new[] { boss },
            ActionStates = ReadOnlyMemory<ActionStateSnapshot>.Empty,
            Events = new CombatEventBatch(nowMs - 16L, nowMs, new EventLoss(EventLossKind.Complete, null), events)
        };
    }

    private static PartyMemberSnapshot MakeFrameMember(
        int slot,
        ulong id,
        JobId job,
        JobRole role,
        Vector3 pos,
        PartyPosition resolved) => new(
            Slot: (byte)(slot + 1),
            ObjectId: id,
            JobId: job,
            Level: 100,
            CurrentHp: 100_000u,
            MaxHp: 100_000u,
            CurrentMp: 10_000u,
            MaxMp: 10_000u,
            IsDead: false)
    {
        Role = role,
        PositionYalms = pos,
        IsTargetable = true,
        ResolvedPartyPosition = resolved
    };
}
