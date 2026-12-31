using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Mechanics;

/// <summary>
/// Issue #356 / #358 极恩欧（ex75 / Territory 1362）D3 实战坐标复现回归测试：
/// 覆盖 P2 踩塔西/东从北到南与空八分区扇形引导、无强制死斗时禁打他人死斗小怪、
/// 接球顺时针双人职能分组与防提前跳球、P3 核心熔毁避开无之漩涡桥接安全点、
/// 4+4 集束波动固定东西分摊（不跟死/乱跑奶妈）以及 2+2 扩散波动固定 MT+D3 西北搭档。
/// </summary>
public sealed class Issue356And358Ex75RegressionTests
{
    private const uint OidEnuo = 0x4DC1u;
    private const uint OidVoidVacuum = 0x4DC4u;
    private const uint OidVoidSoakSmall = 0x4DC5u;
    private const uint OidVoidSoakLarge = 0x4DC6u;
    private const uint OidLoomingShadow = 0x4DC7u;
    private const uint OidAggressiveShadow = 0x4DC9u;

    private const ulong SelfD3Id = 268557189UL; // BRD/MCH D3 (LP1)
    private const ulong MtId = 268727204UL;     // MT (LP1)
    private const ulong StId = 268609533UL;     // WAR ST (LP2)
    private const ulong H1Id = 268548181UL;     // H1 (LP1)
    private const ulong H2Id = 268560237UL;     // H2 (LP2)
    private const ulong D1Id = 268678072UL;     // D1 (LP1)
    private const ulong D2Id = 268816884UL;     // D2 (LP2)
    private const ulong D4Id = 268583962UL;     // D4 (LP2)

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

    private static EncounterScriptLoadResult LoadEx75Script(out string tempCacheDir)
    {
        tempCacheDir = Path.Combine(Path.GetTempPath(), $"ae4_ex75_i356_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempCacheDir);
        var repoRoot = FindRepoRoot();
        var scriptPath = Path.Combine(repoRoot, "data", "packs", "_official", "duties", "ex75", "scripts", "Ex75EncounterScript.cs");
        var compiler = new EncounterScriptCompiler();
        var loaded = compiler.CompileFromFiles([scriptPath], tempCacheDir);
        Assert.True(loaded.Succeeded, $"Ex75 script compile failed: {loaded.ErrorSummary}");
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
            // Ignore transient temp cleanup failures.
        }
    }

    private static EncounterActor[] BuildD3Party(
        Vector2 selfD3Pos,
        Vector2 mtPos,
        Vector2 stPos,
        Vector2 h1Pos,
        Vector2 h2Pos,
        Vector2 d1Pos,
        Vector2 d2Pos,
        Vector2 d4Pos,
        bool h1Dead = false) =>
    [
        new EncounterActor { EntityId = MtId, PartySlot = 0, PartyPosition = PartyPosition.MT, Role = JobRole.Tank, PositionYalms = new Vector3(mtPos.X, 0f, mtPos.Y) },
        new EncounterActor { EntityId = StId, PartySlot = 1, PartyPosition = PartyPosition.ST, Role = JobRole.Tank, PositionYalms = new Vector3(stPos.X, 0f, stPos.Y) },
        new EncounterActor { EntityId = H1Id, PartySlot = 2, PartyPosition = PartyPosition.H1, Role = JobRole.Healer, IsDead = h1Dead, PositionYalms = new Vector3(h1Pos.X, 0f, h1Pos.Y) },
        new EncounterActor { EntityId = H2Id, PartySlot = 3, PartyPosition = PartyPosition.H2, Role = JobRole.Healer, PositionYalms = new Vector3(h2Pos.X, 0f, h2Pos.Y) },
        new EncounterActor { EntityId = D1Id, PartySlot = 4, PartyPosition = PartyPosition.D1, Role = JobRole.MeleeDps, PositionYalms = new Vector3(d1Pos.X, 0f, d1Pos.Y) },
        new EncounterActor { EntityId = D2Id, PartySlot = 5, PartyPosition = PartyPosition.D2, Role = JobRole.MeleeDps, PositionYalms = new Vector3(d2Pos.X, 0f, d2Pos.Y) },
        new EncounterActor { EntityId = SelfD3Id, PartySlot = 6, PartyPosition = PartyPosition.D3, Role = JobRole.RangedDps, IsLocalPlayer = true, PositionYalms = new Vector3(selfD3Pos.X, 0f, selfD3Pos.Y) },
        new EncounterActor { EntityId = D4Id, PartySlot = 7, PartyPosition = PartyPosition.D4, Role = JobRole.MagicDps, PositionYalms = new Vector3(d4Pos.X, 0f, d4Pos.Y) }
    ];

    private static SlotMemberState[] BuildSlotMembersForD3(EncounterActor[] party)
    {
        var members = new SlotMemberState[party.Length];
        var self = party[6];
        members[0] = new SlotMemberState
        {
            EntityId = self.EntityId,
            PartySlotIndex = self.PartySlot,
            PartyPosition = self.PartyPosition,
            Role = self.Role,
            PositionXZ = self.PosXZ,
            IsAlive = !self.IsDead,
            MoveSpeedYalmsPerSec = 6f,
            IsSelf = true
        };
        var idx = 1;
        for (var i = 0; i < party.Length; i++)
        {
            if (i == 6)
                continue;
            var p = party[i];
            members[idx++] = new SlotMemberState
            {
                EntityId = p.EntityId,
                PartySlotIndex = p.PartySlot,
                PartyPosition = p.PartyPosition,
                Role = p.Role,
                PositionXZ = p.PosXZ,
                IsAlive = !p.IsDead,
                MoveSpeedYalmsPerSec = 6f,
                IsSelf = false
            };
        }
        return members;
    }

    [Fact]
    public void S1_P2EmptyShadowTowers_WestEastNorthToSouth_AssignsD3ToWestSouthWithoutOccupancyJump()
    {
        // Reproduces BRD3 Wave 2 (203.15s) and MCH6 Wave 1 (176.70s):
        // West towers [WSW(76.9,109.5), SSW(90.4,123.1)] -> D1 North, D3 South;
        // East towers [ENE(123.1,90.4), SSE(109.5,123.1)] -> D2 North, D4 South.
        using var loaded = LoadEx75Script(out var cacheDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var shadow = new EncounterActor { EntityId = 1073763449UL, DataId = OidLoomingShadow, IsHostile = true, PositionYalms = new Vector3(100f, 0f, 100f) };
            var party = BuildD3Party(
                selfD3Pos: new Vector2(106.0f, 115.8f),
                mtPos: new Vector2(78.6f, 88.9f),
                stPos: new Vector2(110.9f, 98.4f),
                h1Pos: new Vector2(91.4f, 106.5f),
                h2Pos: new Vector2(118.0f, 109.7f),
                d1Pos: new Vector2(92.6f, 88.7f),
                d2Pos: new Vector2(104.7f, 88.9f),
                d4Pos: new Vector2(109.2f, 96.4f));

            var towerCoords = new[]
            {
                new Vector2(76.9f, 109.5f),  // WSW (West North -> D1)
                new Vector2(90.4f, 123.1f),  // SSW (West South -> D3)
                new Vector2(123.1f, 90.4f),  // ENE (East North -> D2)
                new Vector2(109.5f, 123.1f)  // SSE (East South -> D4)
            };
            var casters = new EncounterActor[4];
            for (var i = 0; i < 4; i++)
            {
                casters[i] = new EncounterActor { EntityId = 4000UL + (ulong)i, DataId = 9020u, PositionYalms = new Vector3(towerCoords[i].X, 0f, towerCoords[i].Y) };
                module.DispatchCastStarted(in casters[i], new ActorCastInfo
                {
                    ActionId = 50013u,
                    HasLocation = true,
                    LocationXZ = towerCoords[i],
                    EndSec = 209.85f
                }, 203.15f);
            }
            // 4 Supports receive HM721.
            module.DispatchEventIcon(in party[0], 721u, MtId, 203.24f);
            module.DispatchEventIcon(in party[1], 721u, StId, 203.24f);
            module.DispatchEventIcon(in party[2], 721u, H1Id, 203.24f);
            module.DispatchEventIcon(in party[3], 721u, H2Id, 203.24f);

            var view = new EncounterWorldView
            {
                NowSec = 203.26f,
                Player = party[6],
                PlayerSlot = 6,
                PrimaryBoss = shadow,
                HasPrimaryBoss = true,
                Party = party,
                Actors = [shadow, .. party, .. casters],
                Arena = ArenaBoundsSpec.Circle(new Vector2(100f, 100f), 40f),
                RunState = module.RunState
            };
            module.Update(in view);
            var sink = new EncounterMechanicSink();
            sink.BeginFrame(view.NowSec);
            module.Emit(in view, sink);

            Assert.Equal(1, sink.SlotAssignments.Length);
            var spec = sink.SlotAssignments[0];
            Assert.Equal(50013u, spec.RuleId);
            Assert.False(spec.IsSingleSoakerTowerSet);

            var solver = new CombinatorialSlotSolver();
            var res = solver.Solve(in spec, DutyStrategyRuntime.Default, BuildSlotMembersForD3(party), view.NowSec);
            Assert.True(res.SelfSlotIndex >= 0);
            Assert.True(Vector2.Distance(new Vector2(90.4f, 123.1f), res.SelfAnchorXZ) < 0.1f,
                $"D3 must soak West-South tower SSW (90.4,123.1), got {res.SelfAnchorXZ}.");
        }
        finally
        {
            TryDeleteTempDir(cacheDir);
        }
    }

    [Fact]
    public void S1_P2EmptyShadowCones_AssignsD3ToEmptyWestSouthOctantAndHoldsSteadyAfterTowerFinish()
    {
        // Reproduces BRD3 Wave 1 (177.29s HM721 arriving 20ms before 177.31s towers, towers finishing at 184.21s before 184.66s cones):
        // Towers at WNW(292.5), SSW(202.5), SSE(157.5), ESE(112.5) -> Empty West octants are NNW(337.5)=D1 and WSW(247.5)=D3.
        using var loaded = LoadEx75Script(out var cacheDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var shadow = new EncounterActor { EntityId = 1073763449UL, DataId = OidLoomingShadow, IsHostile = true, PositionYalms = new Vector3(100f, 0f, 100f) };
            var party = BuildD3Party(
                selfD3Pos: new Vector2(90.4f, 99.6f),
                mtPos: new Vector2(93.4f, 89.8f),
                stPos: new Vector2(105.7f, 88.3f),
                h1Pos: new Vector2(90.9f, 99.6f),
                h2Pos: new Vector2(110.3f, 104.0f),
                d1Pos: new Vector2(92.3f, 95.1f),
                d2Pos: new Vector2(111.1f, 101.3f),
                d4Pos: new Vector2(107.5f, 107.6f));

            // 1. HM721 arrives 20ms BEFORE 50013 CastStarted -> must wait briefly for towers rather than flashing a wrong spot.
            module.DispatchEventIcon(in party[4], 721u, D1Id, 177.29f);
            module.DispatchEventIcon(in party[5], 721u, D2Id, 177.29f);
            module.DispatchEventIcon(in party[6], 721u, SelfD3Id, 177.29f);
            module.DispatchEventIcon(in party[7], 721u, D4Id, 177.29f);

            var viewBeforeTowers = new EncounterWorldView
            {
                NowSec = 177.295f,
                Player = party[6],
                PlayerSlot = 6,
                PrimaryBoss = shadow,
                HasPrimaryBoss = true,
                Party = party,
                Actors = [shadow, .. party],
                Arena = ArenaBoundsSpec.Circle(new Vector2(100f, 100f), 40f),
                RunState = module.RunState
            };
            module.Update(in viewBeforeTowers);
            var sinkBefore = new EncounterMechanicSink();
            sinkBefore.BeginFrame(viewBeforeTowers.NowSec);
            module.Emit(in viewBeforeTowers, sinkBefore);
            Assert.Equal(0, sinkBefore.SlotAssignments.Length);

            // 2. 4 towers spawn at 177.31s -> D3 must be assigned empty West-South octant WSW (247.5 deg: X < 90, Z > 103).
            var towerCoords = new[]
            {
                new Vector2(76.9f, 90.4f),   // WNW (oct 6)
                new Vector2(90.4f, 123.1f),  // SSW (oct 4)
                new Vector2(109.5f, 123.1f), // SSE (oct 3)
                new Vector2(123.1f, 109.5f)  // ESE (oct 2)
            };
            var casters = new EncounterActor[4];
            for (var i = 0; i < 4; i++)
            {
                casters[i] = new EncounterActor { EntityId = 4100UL + (ulong)i, DataId = 9020u, PositionYalms = new Vector3(towerCoords[i].X, 0f, towerCoords[i].Y) };
                module.DispatchCastStarted(in casters[i], new ActorCastInfo
                {
                    ActionId = 50013u,
                    HasLocation = true,
                    LocationXZ = towerCoords[i],
                    EndSec = 184.01f
                }, 177.31f);
            }

            var viewWithTowers = viewBeforeTowers with { NowSec = 177.33f, Actors = [shadow, .. party, .. casters] };
            module.Update(in viewWithTowers);
            var sinkWithTowers = new EncounterMechanicSink();
            sinkWithTowers.BeginFrame(viewWithTowers.NowSec);
            module.Emit(in viewWithTowers, sinkWithTowers);

            Assert.Equal(1, sinkWithTowers.SlotAssignments.Length);
            var coneSpec = sinkWithTowers.SlotAssignments[0];
            Assert.Equal(50038u, coneSpec.RuleId);

            var solver = new CombinatorialSlotSolver();
            var solvedBefore = solver.Solve(in coneSpec, DutyStrategyRuntime.Default, BuildSlotMembersForD3(party), viewWithTowers.NowSec);
            Assert.True(solvedBefore.SelfSlotIndex >= 0);
            Assert.True(solvedBefore.SelfAnchorXZ.X < 90f && solvedBefore.SelfAnchorXZ.Y > 103f,
                $"D3 cone bait must be empty WSW octant ~(87.1,105.4), got {solvedBefore.SelfAnchorXZ}.");

            // 3. Towers finish at 184.21s while 50038 cones still resolve at 184.66s -> cone anchor must NOT jump!
            for (var i = 0; i < 4; i++)
                module.DispatchCastFinished(in casters[i], new ActorCastInfo { ActionId = 50013u }, 184.21f);

            var viewAfterTowers = viewWithTowers with { NowSec = 184.25f };
            module.Update(in viewAfterTowers);
            var sinkAfterTowers = new EncounterMechanicSink();
            sinkAfterTowers.BeginFrame(viewAfterTowers.NowSec);
            module.Emit(in viewAfterTowers, sinkAfterTowers);

            Assert.Equal(1, sinkAfterTowers.SlotAssignments.Length);
            var solvedAfter = solver.Solve(in sinkAfterTowers.SlotAssignments[0], DutyStrategyRuntime.Default, BuildSlotMembersForD3(party), viewAfterTowers.NowSec);
            Assert.True(Vector2.Distance(solvedBefore.SelfAnchorXZ, solvedAfter.SelfAnchorXZ) < 0.05f,
                $"Cone anchor jumped after tower finish: {solvedBefore.SelfAnchorXZ} -> {solvedAfter.SelfAnchorXZ}.");
        }
        finally
        {
            TryDeleteTempDir(cacheDir);
        }
    }

    [Fact]
    public void S2_P2Gauntlet_WhenLocalPlayerHasNoForcedDuel_StillForbidsOtherPlayersDuelAdds()
    {
        // Reproduces BRD3 185.84s: local player baited HM721 cones (no 5357..5364) while 4 allies spawned 5365..5372 adds.
        using var loaded = LoadEx75Script(out var cacheDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var party = BuildD3Party(
                new Vector2(90f, 100f), new Vector2(95f, 95f), new Vector2(105f, 95f), new Vector2(95f, 105f),
                new Vector2(105f, 105f), new Vector2(92f, 98f), new Vector2(108f, 98f), new Vector2(108f, 102f));
            var add1 = new EncounterActor { EntityId = 1073763444UL, DataId = OidAggressiveShadow, IsHostile = true, PositionYalms = new Vector3(109.6f, 0f, 123.1f) };
            var add2 = new EncounterActor { EntityId = 1073763442UL, DataId = OidAggressiveShadow, IsHostile = true, PositionYalms = new Vector3(90.4f, 0f, 123.1f) };

            module.DispatchStatusGain(in party[0], new ActorStatusEvent { StatusId = 5357u, RemainingSec = 25f }, 185.84f);
            module.DispatchStatusGain(in add1, new ActorStatusEvent { StatusId = 5365u, RemainingSec = 25f }, 185.84f);
            module.DispatchStatusGain(in party[1], new ActorStatusEvent { StatusId = 5359u, RemainingSec = 25f }, 185.84f);
            module.DispatchStatusGain(in add2, new ActorStatusEvent { StatusId = 5367u, RemainingSec = 25f }, 185.84f);

            var view = new EncounterWorldView
            {
                NowSec = 186.25f,
                Player = party[6],
                PlayerSlot = 6,
                Party = party,
                Actors = [.. party, add1, add2],
                Arena = ArenaBoundsSpec.Circle(new Vector2(100f, 100f), 40f),
                RunState = module.RunState
            };
            module.Update(in view);
            var sink = new EncounterMechanicSink();
            sink.BeginFrame(view.NowSec);
            module.Emit(in view, sink);

            var forbidden = sink.ForbiddenTargets.ToArray();
            Assert.Contains(forbidden, p => p.EntityId == add1.EntityId && p.Kind == PriorityTargetKind.Forbidden);
            Assert.Contains(forbidden, p => p.EntityId == add2.EntityId && p.Kind == PriorityTargetKind.Forbidden);
        }
        finally
        {
            TryDeleteTempDir(cacheDir);
        }
    }

    [Fact]
    public void S3_GazeOfTheVoidOrbs_AssignsD3ToClockOrder3CwFromBigOrbInBothWavesAndPreArmsVuln()
    {
        // Reproduces BRD3 Wave 2 (419.66s):
        // FAST: Big=SW(225), H1H2=N(0), D1D2=NE(45), D3D4=SE(135)
        // SLOW: Big=W(270),  H1H2=NW(315), D1D2=E(90), D3D4=S(180)
        using var loaded = LoadEx75Script(out var cacheDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var boss = new EncounterActor { EntityId = 1073763343UL, DataId = OidEnuo, IsHostile = true, PositionYalms = new Vector3(100f, 0f, 100f) };
            var party = BuildD3Party(
                selfD3Pos: new Vector2(107.1f, 107.5f),
                mtPos: new Vector2(93f, 105f),
                stPos: new Vector2(93f, 107f),
                h1Pos: new Vector2(100f, 92f),
                h2Pos: new Vector2(101f, 92f),
                d1Pos: new Vector2(107f, 93f),
                d2Pos: new Vector2(108f, 93f),
                d4Pos: new Vector2(108f, 108f));

            var orbFastBig = new EncounterActor { EntityId = 847UL, DataId = OidVoidSoakLarge, PositionYalms = new Vector3(85.9f, 0f, 114.1f) }; // SW 225
            var orbFastN   = new EncounterActor { EntityId = 843UL, DataId = OidVoidSoakSmall, PositionYalms = new Vector3(100.0f, 0f, 80.0f) }; // N 0 (order 1)
            var orbFastNe  = new EncounterActor { EntityId = 842UL, DataId = OidVoidSoakSmall, PositionYalms = new Vector3(114.1f, 0f, 85.9f) }; // NE 45 (order 2)
            var orbFastSe  = new EncounterActor { EntityId = 839UL, DataId = OidVoidSoakSmall, PositionYalms = new Vector3(114.1f, 0f, 114.1f) }; // SE 135 (order 3 -> D3+D4!)

            var orbSlowBig = new EncounterActor { EntityId = 846UL, DataId = OidVoidSoakLarge, PositionYalms = new Vector3(80.0f, 0f, 100.0f) }; // W 270
            var orbSlowNw  = new EncounterActor { EntityId = 845UL, DataId = OidVoidSoakSmall, PositionYalms = new Vector3(85.9f, 0f, 85.9f) }; // NW 315 (order 1)
            var orbSlowE   = new EncounterActor { EntityId = 840UL, DataId = OidVoidSoakSmall, PositionYalms = new Vector3(120.0f, 0f, 100.0f) }; // E 90 (order 2)
            var orbSlowS   = new EncounterActor { EntityId = 838UL, DataId = OidVoidSoakSmall, PositionYalms = new Vector3(100.0f, 0f, 120.0f) }; // S 180 (order 3 -> D3+D4!)

            EncounterActor[] allOrbs = [orbFastBig, orbFastN, orbFastNe, orbFastSe, orbSlowBig, orbSlowNw, orbSlowE, orbSlowS];
            foreach (var o in new[] { orbFastBig, orbFastN, orbFastNe, orbFastSe })
                module.DispatchTethered(in o, new ActorTetherEvent { TetherId = 407u, TargetEntityId = boss.EntityId }, 419.66f);
            foreach (var o in new[] { orbSlowBig, orbSlowNw, orbSlowE, orbSlowS })
                module.DispatchTethered(in o, new ActorTetherEvent { TetherId = 406u, TargetEntityId = boss.EntityId }, 419.66f);

            // 1. FAST wave: D3 must target SE (114.1, 114.1), NOT N (100, 80)!
            var viewFast = new EncounterWorldView
            {
                NowSec = 421.81f,
                Player = party[6],
                PlayerSlot = 6,
                PrimaryBoss = boss,
                HasPrimaryBoss = true,
                Party = party,
                Actors = [boss, .. party, .. allOrbs],
                Arena = module.CurrentBounds,
                RunState = module.RunState
            };
            module.Update(in viewFast);
            var sinkFast = new EncounterMechanicSink();
            sinkFast.BeginFrame(viewFast.NowSec);
            module.Emit(in viewFast, sinkFast);

            Assert.Equal(1, sinkFast.SlotAssignments.Length);
            Assert.Equal((byte)1, sinkFast.SlotAssignments[0].SlotCount);
            // D4 尚远：先在 SE 球内侧 4y 安全候点 (111.3, 111.3) 等待队友，并附带本球防提前触碰小圈（共 7 个他组圈 + 1 个防触碰小圈）。
            var expectedStageSe = new Vector2(114.1f, 114.1f) - (Vector2.Normalize(new Vector2(14.1f, 14.1f)) * 4.0f);
            Assert.True(Vector2.Distance(expectedStageSe, sinkFast.SlotAssignments[0].Slots[0].AnchorXZ) < 0.25f,
                $"D3 FAST orb must stage 4y inward on SE ray ({expectedStageSe}), got {sinkFast.SlotAssignments[0].Slots[0].AnchorXZ}.");
            var fastHazards = sinkFast.Hazards.ToArray();
            Assert.Equal(8, fastHazards.Length);
            Assert.Equal(7, fastHazards.Count(h => h.Param1 >= 6.0f));
            Assert.Single(fastHazards, h => h.Param1 < 4.0f && Vector2.Distance(h.Origin, new Vector2(114.1f, 114.1f)) < 0.2f);

            // 2. FAST SE pops at 424.02s right next to D3 -> 20ms before StatusApplied 2941, D3 must NOT spike to SLOW S orb.
            var d3AtSe = party[6] with { PositionYalms = new Vector3(110.5f, 0f, 110.5f) };
            var partyAtSe = (EncounterActor[])party.Clone();
            partyAtSe[6] = d3AtSe;
            var viewBeforePop = viewFast with { NowSec = 424.00f, Player = d3AtSe, Party = partyAtSe };
            module.Update(in viewBeforePop);
            module.DispatchEventCast(in orbFastSe, new ActorCastInfo { ActionId = 50006u, HasLocation = true, LocationXZ = new Vector2(110.8f, 110.8f) }, 424.02f);

            var viewGap = viewBeforePop with { NowSec = 424.03f };
            module.Update(in viewGap);
            var sinkGap = new EncounterMechanicSink();
            sinkGap.BeginFrame(viewGap.NowSec);
            module.Emit(in viewGap, sinkGap);
            Assert.Equal(0, sinkGap.SlotAssignments.Length);

            // 3. Real StatusApplied 2941 (4.92s) arrives at 424.04s -> expires at 428.96s -> SLOW S (100,120) becomes D3's soak target!
            module.DispatchStatusGain(in d3AtSe, new ActorStatusEvent { StatusId = 2941u, RemainingSec = 4.92f }, 424.04f);
            var viewSlow = viewBeforePop with { NowSec = 429.10f };
            module.Update(in viewSlow);
            var sinkSlow = new EncounterMechanicSink();
            sinkSlow.BeginFrame(viewSlow.NowSec);
            module.Emit(in viewSlow, sinkSlow);

            Assert.Equal(1, sinkSlow.SlotAssignments.Length);
            Assert.True(Vector2.Distance(new Vector2(100.0f, 116.0f), sinkSlow.SlotAssignments[0].Slots[0].AnchorXZ) < 0.25f,
                $"D3 SLOW orb must stage 4y inward on S ray (100,116) waiting for D4, NOT NW (85.9,85.9); got {sinkSlow.SlotAssignments[0].Slots[0].AnchorXZ}.");
        }
        finally
        {
            TryDeleteTempDir(cacheDir);
        }
    }

    [Fact]
    public void S5_P3Meltdown_BridgesVacuumDashToDetonationAndShiftsCenterAnchorOutOfInnerVacuum()
    {
        // Reproduces BRD3 P3 Meltdown (390.61s..396.65s):
        // 8 Void Vacuums dash via 49995..49997 (ending 393.81s) including inner vacuum at (105.6, 97.3) (6.2y from center, radius 7y!).
        // 50001 casts at 395.20s -> ActionEffect at 396.65s (during Meltdown SID 4562 freeze!).
        using var loaded = LoadEx75Script(out var cacheDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var boss = new EncounterActor { EntityId = 1073763343UL, DataId = OidEnuo, IsHostile = true, PositionYalms = new Vector3(100f, 0f, 100f) };
            var party = BuildD3Party(
                new Vector2(99.4f, 105.7f), new Vector2(100f, 103f), new Vector2(100f, 103f), new Vector2(100f, 103f),
                new Vector2(100f, 103f), new Vector2(100f, 103f), new Vector2(100f, 103f), new Vector2(100f, 103f));

            var vacCoords = new[]
            {
                new Vector2(82.0f, 100.0f),
                new Vector2(112.1f, 102.1f),
                new Vector2(105.6f, 97.3f), // Inner vacuum covering (100,100) within 7y!
                new Vector2(92.9f, 89.9f),
                new Vector2(112.7f, 112.7f),
                new Vector2(97.9f, 112.1f),
                new Vector2(100.0f, 82.0f),
                new Vector2(89.9f, 107.0f)
            };
            var vacActors = new EncounterActor[8];
            for (var i = 0; i < 8; i++)
            {
                vacActors[i] = new EncounterActor { EntityId = 759UL + (ulong)i, DataId = OidVoidVacuum, PositionYalms = new Vector3(100f, 0f, 100f) };
                module.DispatchCastStarted(in vacActors[i], new ActorCastInfo
                {
                    ActionId = i == 2 ? 49995u : 49996u,
                    HasLocation = true,
                    LocationXZ = vacCoords[i],
                    EndSec = 393.81f
                }, 390.61f);
            }
            module.DispatchCastStarted(in boss, new ActorCastInfo { ActionId = 50040u, EndSec = 395.31f }, 390.61f);

            // 1. At 394.59s (AFTER 49995..49997 CastFinished at 394.09s, BEFORE 50001 CastStarted at 395.20s):
            //    All 8 Void Vacuum hazards MUST stay continuously active (zero blind gap!), AND Meltdown bait anchor must be shifted >= 7.8y away from every vacuum!
            for (var i = 0; i < 8; i++)
                module.DispatchCastFinished(in vacActors[i], new ActorCastInfo { ActionId = i == 2 ? 49995u : 49996u }, 394.09f);

            var viewGap = new EncounterWorldView
            {
                NowSec = 394.59f,
                Player = party[6],
                PlayerSlot = 6,
                PrimaryBoss = boss,
                HasPrimaryBoss = true,
                Party = party,
                Actors = [boss, .. party, .. vacActors],
                Arena = module.CurrentBounds,
                RunState = module.RunState
            };
            module.Update(in viewGap);
            var sinkGap = new EncounterMechanicSink();
            sinkGap.BeginFrame(viewGap.NowSec);
            module.Emit(in viewGap, sinkGap);

            Assert.Equal(8, sinkGap.Hazards.Length);
            Assert.True(sinkGap.HasGoal && sinkGap.GoalIsMandatory);
            var baitPos = sinkGap.Goal.TargetPosition;
            for (var i = 0; i < 8; i++)
            {
                var dist = Vector2.Distance(baitPos, vacCoords[i]);
                Assert.True(dist >= 7.5f, $"P3 Meltdown bait anchor {baitPos} overlaps vacuum {i} at {vacCoords[i]} (dist={dist:F2}y).");
            }
            Assert.True(Vector2.Distance(baitPos, new Vector2(100f, 100f)) <= 6.6f,
                $"Shifted P3 Meltdown bait anchor {baitPos} should remain close to center.");

            // 2. When 50001 starts at 395.20s and resolves at 396.65s, hazards resync and then clear cleanly.
            for (var i = 0; i < 8; i++)
            {
                module.DispatchCastStarted(in vacActors[i], new ActorCastInfo
                {
                    ActionId = 50001u,
                    HasLocation = true,
                    LocationXZ = vacCoords[i],
                    EndSec = 396.40f
                }, 395.20f);
            }
            var viewDet = viewGap with { NowSec = 395.50f };
            module.Update(in viewDet);
            var sinkDet = new EncounterMechanicSink();
            sinkDet.BeginFrame(viewDet.NowSec);
            module.Emit(in viewDet, sinkDet);
            Assert.Equal(8, sinkDet.Hazards.Length);

            for (var i = 0; i < 8; i++)
                module.DispatchEventCast(in vacActors[i], new ActorCastInfo { ActionId = 50001u, HasLocation = true, LocationXZ = vacCoords[i] }, 396.65f);
            var viewDone = viewGap with { NowSec = 396.70f };
            module.Update(in viewDone);
            var sinkDone = new EncounterMechanicSink();
            sinkDone.BeginFrame(viewDone.NowSec);
            module.Emit(in viewDone, sinkDone);
            Assert.Equal(0, sinkDone.Hazards.Length);
        }
        finally
        {
            TryDeleteTempDir(cacheDir);
        }
    }

    [Fact]
    public void S6_S7_DenseAndAiryEmptiness_D3UsesFixedWestAndFixedNwMtPairRegardlessOfHealerState()
    {
        // Reproduces Issue #356 (BRD3 52.33s H1 dead, H2 on East; 489.06s wandering H1)
        // AND Issue #358 (MCH6 52.09s Airy Emptiness 2+2: D3 must pair with MT at NW, NOT go to H1 at SW!).
        using var loaded = LoadEx75Script(out var cacheDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var boss = new EncounterActor { EntityId = 1073763343UL, DataId = OidEnuo, IsHostile = true, PositionYalms = new Vector3(100f, 0f, 100f) };

            // 1. Dense Emptiness (50033) with H1 DEAD and H2 on East: D3 (LP1) must stay on fixed West (94, 100), NOT run to H2 on East!
            var partyH1Dead = BuildD3Party(
                selfD3Pos: new Vector2(91.4f, 91.3f),
                mtPos: new Vector2(98.3f, 94.9f),
                stPos: new Vector2(100.0f, 105.4f),
                h1Pos: new Vector2(90.6f, 100.4f),
                h2Pos: new Vector2(113.1f, 98.6f),
                d1Pos: new Vector2(95.8f, 100.0f),
                d2Pos: new Vector2(105.8f, 100.5f),
                d4Pos: new Vector2(96.0f, 98.8f),
                h1Dead: true);

            module.DispatchCastStarted(in boss, new ActorCastInfo { ActionId = 50033u, EndSec = 57.03f }, 52.33f);
            var viewDense = new EncounterWorldView
            {
                NowSec = 52.40f,
                Player = partyH1Dead[6],
                PlayerSlot = 6,
                PrimaryBoss = boss,
                HasPrimaryBoss = true,
                Party = partyH1Dead,
                Actors = [boss, .. partyH1Dead],
                Arena = module.CurrentBounds,
                RunState = module.RunState
            };
            module.Update(in viewDense);
            var sinkDense = new EncounterMechanicSink();
            sinkDense.BeginFrame(viewDense.NowSec);
            module.Emit(in viewDense, sinkDense);

            Assert.True(sinkDense.HasGoal && sinkDense.GoalIsMandatory);
            Assert.True(Vector2.Distance(new Vector2(94.0f, 100.0f), sinkDense.Goal.TargetPosition) < 0.1f,
                $"D3 Dense Emptiness must use fixed West (94,100) even when H1 is dead, got {sinkDense.Goal.TargetPosition}.");
            Assert.Equal(1, sinkDense.Hazards.Length);
            Assert.True(sinkDense.Hazards[0].SignedDistance(new Vector2(94.0f, 100.0f)) > 0f);
            Assert.True(sinkDense.Hazards[0].SignedDistance(new Vector2(106.0f, 100.0f)) < 0f);

            // 2. Airy Emptiness (50032, Issue #358): D3 pairs with MT at fixed NW (95.76, 95.76), NOT H1 at SW (95.0, 104.9)!
            module.DispatchEventCast(in boss, new ActorCastInfo { ActionId = 50035u }, 57.33f);
            var partyAiry = BuildD3Party(
                selfD3Pos: new Vector2(95.2f, 96.5f),
                mtPos: new Vector2(96.8f, 94.8f),
                stPos: new Vector2(102.6f, 103.0f),
                h1Pos: new Vector2(95.0f, 104.9f),
                h2Pos: new Vector2(105.8f, 96.1f),
                d1Pos: new Vector2(95.2f, 105.7f),
                d2Pos: new Vector2(103.2f, 104.1f),
                d4Pos: new Vector2(106.3f, 94.7f));

            module.DispatchCastStarted(in boss, new ActorCastInfo { ActionId = 50032u, EndSec = 122.54f }, 117.84f);
            var viewAiry = viewDense with { NowSec = 117.90f, Player = partyAiry[6], Party = partyAiry, Actors = [boss, .. partyAiry] };
            module.Update(in viewAiry);
            var sinkAiry = new EncounterMechanicSink();
            sinkAiry.BeginFrame(viewAiry.NowSec);
            module.Emit(in viewAiry, sinkAiry);

            Assert.True(sinkAiry.HasGoal && sinkAiry.GoalIsMandatory);
            Assert.True(sinkAiry.Goal.TargetPosition.X < 96.5f && sinkAiry.Goal.TargetPosition.Y < 96.5f,
                $"Issue #358: D3 Airy Emptiness must pair with MT at fixed NW ~(95.76,95.76), NOT H1 at SW; got {sinkAiry.Goal.TargetPosition}.");
            Assert.Equal(3, sinkAiry.Hazards.Length);
            // SW (H1+D1), NE (H2+D4), SE (ST+D2) must all be hazards while NW (MT+D3) is safe.
            Assert.True(sinkAiry.Hazards.ToArray().All(h => h.SignedDistance(sinkAiry.Goal.TargetPosition) > 0f));
            Assert.Contains(sinkAiry.Hazards.ToArray(), h => h.SignedDistance(new Vector2(95.0f, 105.0f)) < 0f);
        }
        finally
        {
            TryDeleteTempDir(cacheDir);
        }
    }
}
