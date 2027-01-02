using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Mechanics;

/// <summary>
/// Issue #488 极恩欧（ex75 / Territory 1362）机工 D3 实战坐标复现回归测试：
/// 1. 混沌激流（50005）：引导从标准起跑点（#7 安全格内圈 r=4.2m）经三阶段穿入 #0 -> #2 安全格，避免滞留外圈吃易伤；
/// 2. 撞球（50006/50007）：非 T 搭档死亡且无人补位时转为避让危险圆防止单人自杀，有补位队友接近时先在安全候点等待；
/// 3. 撞球第二球：易伤 2941 尚未结束时提前移动到下一球危险圆外安全预候点，不再原地等待至 buff 消失；
/// 4. P3 无之膨胀回归（重）波动（49983/49984）：修正外向内激光的 T/非 T 前后站位，确保非 T 站在连线目标内侧而 T 站外侧挡枪。
/// </summary>
public sealed class Issue488Ex75RegressionTests
{
    private const uint OidEnuo = 0x4DC1u;
    private const uint OidVoidSoakSmall = 0x4DC5u;
    private const uint OidVoidSoakLarge = 0x4DC6u;

    private const ulong MtId = 268665835UL;
    private const ulong StId = 268612239UL;
    private const ulong H1Id = 268547724UL;
    private const ulong H2Id = 268619247UL;
    private const ulong D1Id = 268537785UL;
    private const ulong D2Id = 268625106UL;
    private const ulong SelfD3Id = 268557189UL;
    private const ulong D4Id = 268566307UL;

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

    private static EncounterScriptLoadResult LoadEx75Script(out string tempCacheDir)
    {
        tempCacheDir = Path.Combine(Path.GetTempPath(), $"ae4_ex75_i488_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempCacheDir);
        var repoRoot = FindRepoRoot();
        var scriptPath = Path.Combine(repoRoot, "data", "packs", "_official", "duties", "ex75", "scripts", "Ex75EncounterScript.cs");
        var compiler = new EncounterScriptCompiler();
        var loaded = compiler.CompileFromFiles([scriptPath], tempCacheDir);
        Assert.True(loaded.Succeeded, $"Ex75 script compile failed: {loaded.ErrorSummary}");
        Assert.NotNull(loaded.Script);

        var catalog = new DutyDataCatalog();
        var report = catalog.LoadFromDirectory(Path.Combine(repoRoot, "data", "packs", "_official"));
        Assert.True(report.IsSuccess, string.Join(Environment.NewLine, report.Errors));
        Assert.True(catalog.TryGetByDutyKey("ex75", out var bundle));
        bundle.EnsureAssetsLoaded();
        if (loaded.Script is EncounterModule mod)
            mod.AttachExternalStrategyCatalog(bundle.Strategies, bundle.Waymarks);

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
            // Ignore transient cleanup failures.
        }
    }

    private static EncounterActor[] BuildParty(
        Vector2 d3Pos,
        Vector2 mtPos,
        Vector2 stPos,
        Vector2 h1Pos,
        Vector2 h2Pos,
        Vector2 d1Pos,
        Vector2 d2Pos,
        Vector2 d4Pos,
        bool d4Dead = false,
        int localSlot = 6) =>
    [
        new EncounterActor { EntityId = MtId, PartySlot = 0, PartyPosition = PartyPosition.MT, Role = JobRole.Tank, IsLocalPlayer = localSlot == 0, PositionYalms = new Vector3(mtPos.X, 0f, mtPos.Y) },
        new EncounterActor { EntityId = StId, PartySlot = 1, PartyPosition = PartyPosition.ST, Role = JobRole.Tank, IsLocalPlayer = localSlot == 1, PositionYalms = new Vector3(stPos.X, 0f, stPos.Y) },
        new EncounterActor { EntityId = H1Id, PartySlot = 2, PartyPosition = PartyPosition.H1, Role = JobRole.Healer, IsLocalPlayer = localSlot == 2, PositionYalms = new Vector3(h1Pos.X, 0f, h1Pos.Y) },
        new EncounterActor { EntityId = H2Id, PartySlot = 3, PartyPosition = PartyPosition.H2, Role = JobRole.Healer, IsLocalPlayer = localSlot == 3, PositionYalms = new Vector3(h2Pos.X, 0f, h2Pos.Y) },
        new EncounterActor { EntityId = D1Id, PartySlot = 4, PartyPosition = PartyPosition.D1, Role = JobRole.MeleeDps, IsLocalPlayer = localSlot == 4, PositionYalms = new Vector3(d1Pos.X, 0f, d1Pos.Y) },
        new EncounterActor { EntityId = D2Id, PartySlot = 5, PartyPosition = PartyPosition.D2, Role = JobRole.MeleeDps, IsLocalPlayer = localSlot == 5, PositionYalms = new Vector3(d2Pos.X, 0f, d2Pos.Y) },
        new EncounterActor { EntityId = SelfD3Id, PartySlot = 6, PartyPosition = PartyPosition.D3, Role = JobRole.RangedDps, IsLocalPlayer = localSlot == 6, PositionYalms = new Vector3(d3Pos.X, 0f, d3Pos.Y) },
        new EncounterActor { EntityId = D4Id, PartySlot = 7, PartyPosition = PartyPosition.D4, Role = JobRole.MagicDps, IsLocalPlayer = localSlot == 7, IsDead = d4Dead, PositionYalms = new Vector3(d4Pos.X, 0f, d4Pos.Y) }
    ];

    [Theory]
    [InlineData(-MathF.PI * 0.5f, MathF.PI * 0.25f)]  // 0002-CT1: starts at -90 deg, steps +45 deg
    [InlineData(0f, -MathF.PI * 0.25f)]               // Mirrored rotation: starts at 0 deg, steps -45 deg
    public void I488_ChaoticTorrent_GuidesThreeStageInnerCircleFromStandardStartWithoutOutsideTrap(
        float firstRotRad,
        float stepRad)
    {
        using var loaded = LoadEx75Script(out var cacheDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var boss = new EncounterActor { EntityId = 1073768231UL, DataId = OidEnuo, IsHostile = true, PositionYalms = new Vector3(100f, 0f, 100f) };
            var party = BuildParty(
                d3Pos: new Vector2(103.6f, 106.4f), // 0002-CT1 real outer-ring stall position
                mtPos: new Vector2(100f, 96f),
                stPos: new Vector2(100f, 97f),
                h1Pos: new Vector2(99f, 96f),
                h2Pos: new Vector2(101f, 96f),
                d1Pos: new Vector2(98f, 97f),
                d2Pos: new Vector2(102f, 97f),
                d4Pos: new Vector2(100f, 95f));

            var casters = new EncounterActor[10];
            var casts = new ActorCastInfo[10];
            for (var i = 0; i < 10; i++)
            {
                var tStart = 77.20f + (i * 0.38f);
                var rot = MechanicsMath.WrapAngleRad(firstRotRad + (i * stepRad));
                casters[i] = new EncounterActor { EntityId = 2000UL + (ulong)i, DataId = 0x4DC2u, IsHostile = true, PositionYalms = new Vector3(100f, 0f, 100f) };
                casts[i] = new ActorCastInfo { ActionId = 50005u, StartSec = tStart, EndSec = tStart + 6.7f, HasLocation = true, LocationXZ = ArenaCenter, RotationRad = rot };
                module.DispatchCastStarted(in casters[i], in casts[i], tStart);
            }

            // Stage 1 (#0 not yet resolved): anchor must point to #7 safe wedge inner circle r=4.2m.
            var view1 = new EncounterWorldView
            {
                NowSec = 81.5f,
                Player = party[6],
                PlayerSlot = 6,
                PrimaryBoss = boss,
                HasPrimaryBoss = true,
                Party = party,
                Actors = [boss, .. party, .. casters],
                Arena = module.CurrentBounds,
                RunState = module.RunState
            };
            module.Update(in view1);
            var sink1 = new EncounterMechanicSink();
            sink1.BeginFrame(view1.NowSec);
            module.Emit(in view1, sink1);

            var expectedStart = ArenaCenter + (MechanicsMath.DirectionFromFacing(firstRotRad - stepRad) * 4.2f);
            Assert.True(sink1.HasGoal && sink1.GoalIsMandatory);
            Assert.Equal(GoalHintKind.PointAnchor, sink1.LastGoalHintKind);
            Assert.True(Vector2.Distance(expectedStart, sink1.Goal.TargetPosition) < 0.1f,
                $"Stage 1 must guide to #7 start ({expectedStart}), got {sink1.Goal.TargetPosition}.");

            // Stage 2 (#0 resolved): anchor advances into #0 inner circle r=4.2m.
            module.DispatchEventCast(in casters[0], in casts[0], 84.05f);
            var view2 = view1 with { NowSec = 84.10f };
            module.Update(in view2);
            var sink2 = new EncounterMechanicSink();
            sink2.BeginFrame(view2.NowSec);
            module.Emit(in view2, sink2);

            var expectedMid = ArenaCenter + (MechanicsMath.DirectionFromFacing(firstRotRad) * 4.2f);
            Assert.True(sink2.HasGoal && sink2.GoalIsMandatory);
            Assert.True(Vector2.Distance(expectedMid, sink2.Goal.TargetPosition) < 0.1f,
                $"Stage 2 must advance into #0 ({expectedMid}), got {sink2.Goal.TargetPosition}.");

            // Stage 3 (#1 and #2 resolved): anchor moves to #2 inner circle r=4.2m, clear of remaining #3..#9 cones.
            module.DispatchEventCast(in casters[1], in casts[1], 84.49f);
            module.DispatchEventCast(in casters[2], in casts[2], 84.90f);
            var view3 = view1 with { NowSec = 85.00f };
            module.Update(in view3);
            var sink3 = new EncounterMechanicSink();
            sink3.BeginFrame(view3.NowSec);
            module.Emit(in view3, sink3);

            var expectedEnd = ArenaCenter + (MechanicsMath.DirectionFromFacing(firstRotRad + (2f * stepRad)) * 4.2f);
            Assert.True(sink3.HasGoal && sink3.GoalIsMandatory);
            Assert.True(Vector2.Distance(expectedEnd, sink3.Goal.TargetPosition) < 0.1f,
                $"Stage 3 must hold at #2 ({expectedEnd}), got {sink3.Goal.TargetPosition}.");
            foreach (var h in sink3.Hazards.ToArray())
            {
                if (h.Kind == HazardKind.Cone)
                    Assert.True(h.SignedDistance(expectedEnd) > 0f, $"Stage 3 anchor must stay outside remaining cone id={h.Id}.");
            }

            // All cones finished: anchor clears.
            for (var i = 3; i < 10; i++)
                module.DispatchEventCast(in casters[i], in casts[i], 85.30f + (i * 0.35f));
            var viewDone = view1 with { NowSec = 89.5f };
            module.Update(in viewDone);
            var sinkDone = new EncounterMechanicSink();
            sinkDone.BeginFrame(viewDone.NowSec);
            module.Emit(in viewDone, sinkDone);
            Assert.False(sinkDone.HasGoal);
        }
        finally
        {
            TryDeleteTempDir(cacheDir);
        }
    }

    [Fact]
    public void I488_Orbs_DeadPartnerWithoutBackupAvoidsSoloSuicide_AndStagesWhenBackupApproaches()
    {
        // Reproduces 0001 421.017s: D4 BLM dead, D3 MCH assigned CW order 3 orb SE (114.1, 114.1).
        using var loaded = LoadEx75Script(out var cacheDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var boss = new EncounterActor { EntityId = 1073767776UL, DataId = OidEnuo, IsHostile = true, PositionYalms = new Vector3(100f, 0f, 100f) };
            var partyFar = BuildParty(
                d3Pos: new Vector2(97.2f, 98.0f),
                mtPos: new Vector2(103.1f, 102.3f),
                stPos: new Vector2(104.4f, 103.0f),
                h1Pos: new Vector2(106.0f, 100.9f),
                h2Pos: new Vector2(103.2f, 101.9f),
                d1Pos: new Vector2(89.8f, 110.5f),
                d2Pos: new Vector2(103.1f, 95.9f),
                d4Pos: new Vector2(109.8f, 90.3f),
                d4Dead: true);

            var orbBigSw = new EncounterActor { EntityId = 1073768206UL, DataId = OidVoidSoakLarge, PositionYalms = new Vector3(80.0f, 0f, 100.0f) }; // 0: W
            var orbN = new EncounterActor { EntityId = 1073768204UL, DataId = OidVoidSoakSmall, PositionYalms = new Vector3(100.0f, 0f, 80.0f) };     // 1: N
            var orbNe = new EncounterActor { EntityId = 1073768203UL, DataId = OidVoidSoakSmall, PositionYalms = new Vector3(114.1f, 0f, 85.9f) };    // 2: NE
            var orbSe = new EncounterActor { EntityId = 1073768201UL, DataId = OidVoidSoakSmall, PositionYalms = new Vector3(114.1f, 0f, 114.1f) };   // 3: SE (D3+D4)

            EncounterActor[] orbs = [orbBigSw, orbN, orbNe, orbSe];
            foreach (var o in orbs)
                module.DispatchTethered(in o, new ActorTetherEvent { TetherId = 407u, TargetEntityId = boss.EntityId }, 421.02f);

            // 1. D4 dead and no alive ally within 10m of SE orb -> must NOT emit soak slot; SE orb becomes avoid hazard!
            var viewNoBackup = new EncounterWorldView
            {
                NowSec = 421.10f,
                Player = partyFar[6],
                PlayerSlot = 6,
                PrimaryBoss = boss,
                HasPrimaryBoss = true,
                Party = partyFar,
                Actors = [boss, .. partyFar, .. orbs],
                Arena = module.CurrentBounds,
                RunState = module.RunState
            };
            module.Update(in viewNoBackup);
            var sinkNoBackup = new EncounterMechanicSink();
            sinkNoBackup.BeginFrame(viewNoBackup.NowSec);
            module.Emit(in viewNoBackup, sinkNoBackup);

            Assert.Equal(0, sinkNoBackup.SlotAssignments.Length);
            var seHazard = Assert.Single(sinkNoBackup.Hazards.ToArray(), h => Vector2.Distance(h.Origin, new Vector2(114.1f, 114.1f)) < 0.2f);
            Assert.True(seHazard.Param1 >= 6.0f);

            // 2. Alive un-vulned ally (H2) approaches within 8m of SE orb -> D3 stages safely 4y inward with contact avoid ring.
            var partyBackupApproaching = (EncounterActor[])partyFar.Clone();
            partyBackupApproaching[3] = partyFar[3] with { PositionYalms = new Vector3(108.5f, 0f, 108.5f) }; // ~7.9m from SE orb
            var viewApproaching = viewNoBackup with
            {
                NowSec = 421.50f,
                Party = partyBackupApproaching,
                Actors = [boss, .. partyBackupApproaching, .. orbs]
            };
            module.Update(in viewApproaching);
            var sinkApproaching = new EncounterMechanicSink();
            sinkApproaching.BeginFrame(viewApproaching.NowSec);
            module.Emit(in viewApproaching, sinkApproaching);

            Assert.Equal(1, sinkApproaching.SlotAssignments.Length);
            var expectedStageSe = new Vector2(114.1f, 114.1f) - (Vector2.Normalize(new Vector2(14.1f, 14.1f)) * 4.0f);
            Assert.True(Vector2.Distance(expectedStageSe, sinkApproaching.SlotAssignments[0].Slots[0].AnchorXZ) < 0.25f,
                $"With backup approaching, D3 must stage inward at ({expectedStageSe}), got {sinkApproaching.SlotAssignments[0].Slots[0].AnchorXZ}.");
            Assert.Contains(sinkApproaching.Hazards.ToArray(), h => h.Id >= 50106u && h.Id < 50114u && Vector2.Distance(h.Origin, new Vector2(114.1f, 114.1f)) < 0.2f);

            // 3. Backup ally reaches SE orb contact zone -> D3 commits into SE orb center to share safely.
            var partyBackupReady = (EncounterActor[])partyFar.Clone();
            partyBackupReady[3] = partyFar[3] with { PositionYalms = new Vector3(112.0f, 0f, 112.0f) }; // ~2.97m from SE orb
            var viewReady = viewNoBackup with
            {
                NowSec = 422.00f,
                Party = partyBackupReady,
                Actors = [boss, .. partyBackupReady, .. orbs]
            };
            module.Update(in viewReady);
            var sinkReady = new EncounterMechanicSink();
            sinkReady.BeginFrame(viewReady.NowSec);
            module.Emit(in viewReady, sinkReady);

            Assert.Equal(1, sinkReady.SlotAssignments.Length);
            Assert.True(Vector2.Distance(new Vector2(114.1f, 114.1f), sinkReady.SlotAssignments[0].Slots[0].AnchorXZ) < 0.2f);
            Assert.DoesNotContain(sinkReady.Hazards.ToArray(), h => h.Id >= 50106u && h.Id < 50114u);
        }
        finally
        {
            TryDeleteTempDir(cacheDir);
        }
    }

    [Fact]
    public void I488_Orbs_VulnPlayerPrePositionsOutsideNextOrbBeforeDebuffExpires()
    {
        // Reproduces 0001 93.355s..98.371s: D3 gets vuln 2941 after popping fast orb and must pre-stage outside slow orb N (100, 80).
        using var loaded = LoadEx75Script(out var cacheDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var boss = new EncounterActor { EntityId = 1073767776UL, DataId = OidEnuo, IsHostile = true, PositionYalms = new Vector3(100f, 0f, 100f) };
            var party = BuildParty(
                d3Pos: new Vector2(112.9f, 99.9f),
                mtPos: new Vector2(106f, 106f),
                stPos: new Vector2(107f, 107f),
                h1Pos: new Vector2(92f, 100f),
                h2Pos: new Vector2(93f, 100f),
                d1Pos: new Vector2(94f, 94f),
                d2Pos: new Vector2(95f, 94f),
                d4Pos: new Vector2(112.5f, 100.2f));

            var orbFastBig = new EncounterActor { EntityId = 3001UL, DataId = OidVoidSoakLarge, PositionYalms = new Vector3(100f, 0f, 120f) };
            var orbFast1 = new EncounterActor { EntityId = 3002UL, DataId = OidVoidSoakSmall, PositionYalms = new Vector3(80f, 0f, 100f) };
            var orbFast2 = new EncounterActor { EntityId = 3003UL, DataId = OidVoidSoakSmall, PositionYalms = new Vector3(100f, 0f, 80f) };
            var orbFast3 = new EncounterActor { EntityId = 3004UL, DataId = OidVoidSoakSmall, PositionYalms = new Vector3(114.1f, 0f, 99.9f) };

            var orbSlowBig = new EncounterActor { EntityId = 3011UL, DataId = OidVoidSoakLarge, PositionYalms = new Vector3(120f, 0f, 100f) }; // 0: E
            var orbSlow1 = new EncounterActor { EntityId = 3012UL, DataId = OidVoidSoakSmall, PositionYalms = new Vector3(100f, 0f, 120f) };   // 1: S
            var orbSlow2 = new EncounterActor { EntityId = 3013UL, DataId = OidVoidSoakSmall, PositionYalms = new Vector3(80f, 0f, 100f) };    // 2: W
            var orbSlow3 = new EncounterActor { EntityId = 3014UL, DataId = OidVoidSoakSmall, PositionYalms = new Vector3(100f, 0f, 80f) };    // 3: N (D3+D4)

            EncounterActor[] orbs = [orbFastBig, orbFast1, orbFast2, orbFast3, orbSlowBig, orbSlow1, orbSlow2, orbSlow3];
            foreach (var o in new[] { orbFastBig, orbFast1, orbFast2, orbFast3 })
                module.DispatchTethered(in o, new ActorTetherEvent { TetherId = 407u, TargetEntityId = boss.EntityId }, 89.0f);
            foreach (var o in new[] { orbSlowBig, orbSlow1, orbSlow2, orbSlow3 })
                module.DispatchTethered(in o, new ActorTetherEvent { TetherId = 406u, TargetEntityId = boss.EntityId }, 89.0f);

            var viewInit = new EncounterWorldView
            {
                NowSec = 93.30f,
                Player = party[6],
                PlayerSlot = 6,
                PrimaryBoss = boss,
                HasPrimaryBoss = true,
                Party = party,
                Actors = [boss, .. party, .. orbs],
                Arena = module.CurrentBounds,
                RunState = module.RunState
            };
            module.Update(in viewInit);
            module.DispatchEventCast(in orbFast3, new ActorCastInfo { ActionId = 50006u, HasLocation = true, LocationXZ = new Vector2(114.1f, 99.9f) }, 93.335f);
            module.DispatchStatusGain(in party[6], new ActorStatusEvent { StatusId = 2941u, RemainingSec = 5.0f }, 93.355f);

            // While vuln 2941 is active: NO soak slot, but mandatory PointAnchor outside slow orb N danger circle (>= 7.0m from orb center).
            var viewVuln = viewInit with
            {
                NowSec = 94.50f,
                Statuses = [new EncounterStatus { TargetEntityId = SelfD3Id, StatusId = 2941u, SourceEntityId = orbFast3.EntityId, RemainingSec = 3.85f }]
            };
            module.Update(in viewVuln);
            var sinkVuln = new EncounterMechanicSink();
            sinkVuln.BeginFrame(viewVuln.NowSec);
            module.Emit(in viewVuln, sinkVuln);

            Assert.Equal(0, sinkVuln.SlotAssignments.Length);
            Assert.True(sinkVuln.HasGoal && sinkVuln.GoalIsMandatory);
            Assert.Equal(GoalHintKind.PointAnchor, sinkVuln.LastGoalHintKind);
            var slowNPos = new Vector2(100f, 80f);
            var preAnchor = sinkVuln.Goal.TargetPosition;
            Assert.True(Vector2.Distance(preAnchor, slowNPos) >= 7.0f,
                $"Pre-stage anchor must remain strictly outside slow orb danger radius (dist>=7.0m), got {Vector2.Distance(preAnchor, slowNPos):F2}m at {preAnchor}.");
            var slowNHazard = Assert.Single(sinkVuln.Hazards.ToArray(), h => h.Id == 50006u + 7u);
            Assert.True(slowNHazard.SignedDistance(preAnchor) > 0f, "Pre-stage anchor must have positive SDF outside the active vuln hazard circle.");

            // After StatusLose 2941: immediately switches to SlotAssignments.
            module.DispatchStatusLose(in party[6], new ActorStatusEvent { StatusId = 2941u }, 98.371f);
            var viewReady = viewInit with { NowSec = 98.38f, Statuses = ReadOnlySpan<EncounterStatus>.Empty };
            module.Update(in viewReady);
            var sinkReady = new EncounterMechanicSink();
            sinkReady.BeginFrame(viewReady.NowSec);
            module.Emit(in viewReady, sinkReady);

            Assert.Equal(1, sinkReady.SlotAssignments.Length);
        }
        finally
        {
            TryDeleteTempDir(cacheDir);
        }
    }

    [Fact]
    public void I488_NaughtGrows_WildChargePlacesNonTankInsideCarrierBehindTankAndTankOutside()
    {
        // Reproduces 0002 572.07s: Boss (100,100), SGE carrier (96.5, 104.8), emitter outside at (93.1, 108.9).
        using var loaded = LoadEx75Script(out var cacheDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var boss = new EncounterActor { EntityId = 1073768231UL, DataId = OidEnuo, IsHostile = true, PositionYalms = new Vector3(100f, 0f, 100f) };
            var carrierPos = new Vector2(96.5f, 104.8f);
            var carrierDist = Vector2.Distance(carrierPos, ArenaCenter);

            // 1. Single WC 702 as non-Tank (D3 MCH) standing safely at (97.9, 103.4) inside carrier.
            var partyD3 = BuildParty(
                d3Pos: new Vector2(97.9f, 103.4f),
                mtPos: new Vector2(95.2f, 105.2f),
                stPos: new Vector2(96.8f, 104.2f),
                h1Pos: new Vector2(97.6f, 103.0f),
                h2Pos: carrierPos,
                d1Pos: new Vector2(98.7f, 103.8f),
                d2Pos: new Vector2(97.6f, 102.3f),
                d4Pos: new Vector2(97.0f, 103.0f),
                localSlot: 6);

            module.DispatchEventIcon(in boss, 702u, boss.EntityId, 563.84f);
            module.DispatchTethered(in partyD3[3], new ActorTetherEvent { TetherId = 430u, TargetEntityId = boss.EntityId }, 563.84f);

            var viewD3 = new EncounterWorldView
            {
                NowSec = 572.07f,
                Player = partyD3[6],
                PlayerSlot = 6,
                PrimaryBoss = boss,
                HasPrimaryBoss = true,
                Party = partyD3,
                Actors = [boss, .. partyD3],
                Arena = module.CurrentBounds,
                RunState = module.RunState
            };
            module.Update(in viewD3);
            var sinkD3 = new EncounterMechanicSink();
            sinkD3.BeginFrame(viewD3.NowSec);
            module.Emit(in viewD3, sinkD3);

            Assert.True(sinkD3.HasGoal && sinkD3.GoalIsMandatory);
            var d3TargetDist = Vector2.Distance(sinkD3.Goal.TargetPosition, ArenaCenter);
            Assert.True(d3TargetDist < carrierDist,
                $"Non-tank MCH must stand inside carrier (dist<{carrierDist:F2}m) behind tank, got dist={d3TargetDist:F2}m at {sinkD3.Goal.TargetPosition}.");
            Assert.True(Vector2.Distance(partyD3[6].PosXZ, sinkD3.Goal.TargetPosition) <= sinkD3.Goal.DeadbandYalms,
                $"MCH already standing inside at (97.9,103.4) should remain within goal deadband ({sinkD3.Goal.DeadbandYalms:F2}m).");

            // 2. Single WC 702 as Tank (MT PLD): must stand OUTSIDE carrier toward the outer emitter!
            var partyMt = BuildParty(
                d3Pos: new Vector2(97.9f, 103.4f),
                mtPos: new Vector2(95.2f, 105.2f),
                stPos: new Vector2(96.8f, 104.2f),
                h1Pos: new Vector2(97.6f, 103.0f),
                h2Pos: carrierPos,
                d1Pos: new Vector2(98.7f, 103.8f),
                d2Pos: new Vector2(97.6f, 102.3f),
                d4Pos: new Vector2(97.0f, 103.0f),
                localSlot: 0);

            var viewMt = viewD3 with { Player = partyMt[0], PlayerSlot = 0, Party = partyMt, Actors = [boss, .. partyMt] };
            module.Update(in viewMt);
            var sinkMt = new EncounterMechanicSink();
            sinkMt.BeginFrame(viewMt.NowSec);
            module.Emit(in viewMt, sinkMt);

            Assert.True(sinkMt.HasGoal && sinkMt.GoalIsMandatory);
            var mtTargetDist = Vector2.Distance(sinkMt.Goal.TargetPosition, ArenaCenter);
            Assert.True(mtTargetDist > carrierDist + 1.5f,
                $"Tank PLD must stand outside carrier (dist>{carrierDist + 1.5f:F2}m) to block emitter laser, got dist={mtTargetDist:F2}m at {sinkMt.Goal.TargetPosition}.");

            // 3. Double WC 701: verify LP2 slot anchor for non-tank D3 is also inside H2 carrier with 2.0f core radius.
            module.DispatchEventCast(in boss, new ActorCastInfo { ActionId = 49984u, TargetEntityId = H2Id }, 572.97f);
            module.DispatchEventIcon(in boss, 701u, boss.EntityId, 611.82f);
            module.DispatchTethered(in partyD3[2], new ActorTetherEvent { TetherId = 430u, TargetEntityId = boss.EntityId }, 611.82f);
            module.DispatchTethered(in partyD3[3], new ActorTetherEvent { TetherId = 430u, TargetEntityId = boss.EntityId }, 611.82f);

            var viewDouble = viewD3 with { NowSec = 615.0f };
            module.Update(in viewDouble);
            var sinkDouble = new EncounterMechanicSink();
            sinkDouble.BeginFrame(viewDouble.NowSec);
            module.Emit(in viewDouble, sinkDouble);

            Assert.Equal(1, sinkDouble.SlotAssignments.Length);
            var doubleSpec = sinkDouble.SlotAssignments[0];
            Assert.Equal((byte)2, doubleSpec.SlotCount);
            Assert.Equal(2.0f, doubleSpec.Slots[1].CoreRadiusYalms, precision: 2);
            Assert.True(Vector2.Distance(doubleSpec.Slots[1].AnchorXZ, ArenaCenter) < carrierDist);
        }
        finally
        {
            TryDeleteTempDir(cacheDir);
        }
    }

    [Fact]
    public void I488_ChaoticTorrent_FiltersOppositePiConeAndResolvesDirectionOnLaterCone()
    {
        using var loaded = LoadEx75Script(out var cacheDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var boss = new EncounterActor { EntityId = 1073768231UL, DataId = OidEnuo, IsHostile = true, PositionYalms = new Vector3(100f, 0f, 100f) };
            var party = BuildParty(
                d3Pos: new Vector2(100f, 104f),
                mtPos: new Vector2(100f, 96f),
                stPos: new Vector2(100f, 97f),
                h1Pos: new Vector2(99f, 96f),
                h2Pos: new Vector2(101f, 96f),
                d1Pos: new Vector2(98f, 97f),
                d2Pos: new Vector2(102f, 97f),
                d4Pos: new Vector2(100f, 95f));

            const float firstRot = 0f;
            const float stepRad = -MathF.PI * 0.25f;
            var c0 = new EncounterActor { EntityId = 2000UL, DataId = 0x4DC2u, IsHostile = true, PositionYalms = new Vector3(100f, 0f, 100f) };
            var c1 = new EncounterActor { EntityId = 2001UL, DataId = 0x4DC2u, IsHostile = true, PositionYalms = new Vector3(100f, 0f, 100f) };
            var c2 = new EncounterActor { EntityId = 2002UL, DataId = 0x4DC2u, IsHostile = true, PositionYalms = new Vector3(100f, 0f, 100f) };

            // #0 at 0 rad, #1 at opposite +PI rad (must be ignored), #2 at -PI/4 rad (determines CCW direction).
            module.DispatchCastStarted(in c0, new ActorCastInfo { ActionId = 50005u, StartSec = 10f, EndSec = 16.7f, HasLocation = true, LocationXZ = ArenaCenter, RotationRad = firstRot }, 10f);
            module.DispatchCastStarted(in c1, new ActorCastInfo { ActionId = 50005u, StartSec = 10.3f, EndSec = 17.0f, HasLocation = true, LocationXZ = ArenaCenter, RotationRad = MathF.PI }, 10.3f);
            module.DispatchCastStarted(in c2, new ActorCastInfo { ActionId = 50005u, StartSec = 10.6f, EndSec = 17.3f, HasLocation = true, LocationXZ = ArenaCenter, RotationRad = stepRad }, 10.6f);

            var view = new EncounterWorldView
            {
                NowSec = 13.0f,
                Player = party[6],
                PlayerSlot = 6,
                PrimaryBoss = boss,
                HasPrimaryBoss = true,
                Party = party,
                Actors = [boss, .. party, c0, c1, c2],
                Arena = module.CurrentBounds,
                RunState = module.RunState
            };
            module.Update(in view);
            var sink = new EncounterMechanicSink();
            sink.BeginFrame(view.NowSec);
            module.Emit(in view, sink);

            // Expected #7 start uses stepRad = -PI/4 -> firstRot - stepRad = +PI/4.
            var expectedStart = ArenaCenter + (MechanicsMath.DirectionFromFacing(firstRot - stepRad) * 4.2f);
            Assert.True(sink.HasGoal && sink.GoalIsMandatory);
            Assert.True(Vector2.Distance(expectedStart, sink.Goal.TargetPosition) < 0.1f,
                $"Expected CCW #7 start ({expectedStart}) from orderIndex=2, got {sink.Goal.TargetPosition}.");
        }
        finally
        {
            TryDeleteTempDir(cacheDir);
        }
    }

    [Fact]
    public void I488_Orbs_DeadPartnerWithApproachingBackup_CommitsDirectlyInsideEmergencyRadius()
    {
        using var loaded = LoadEx75Script(out var cacheDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var boss = new EncounterActor { EntityId = 1073767776UL, DataId = OidEnuo, IsHostile = true, PositionYalms = new Vector3(100f, 0f, 100f) };
            // D4 dead, H2 approaching within backup radius (~6.5m from orb), orb inside emergency radius (10m from center <= 11.5m).
            var orbPos = new Vector2(107.1f, 107.1f); // distance from (100,100) ~ 10.04m <= 11.5m
            var party = BuildParty(
                d3Pos: new Vector2(105.0f, 105.0f),
                mtPos: new Vector2(96.0f, 100.0f),
                stPos: new Vector2(96.0f, 101.0f),
                h1Pos: new Vector2(95.0f, 100.0f),
                h2Pos: new Vector2(102.5f, 102.5f), // ~6.5m from orb (approaching, not ready yet)
                d1Pos: new Vector2(95.0f, 102.0f),
                d2Pos: new Vector2(95.0f, 98.0f),
                d4Pos: new Vector2(115.0f, 115.0f),
                d4Dead: true);

            var orbBig = new EncounterActor { EntityId = 1073768206UL, DataId = OidVoidSoakLarge, PositionYalms = new Vector3(80.0f, 0f, 100.0f) };
            var orbN = new EncounterActor { EntityId = 1073768204UL, DataId = OidVoidSoakSmall, PositionYalms = new Vector3(100.0f, 0f, 80.0f) };
            var orbNe = new EncounterActor { EntityId = 1073768203UL, DataId = OidVoidSoakSmall, PositionYalms = new Vector3(114.1f, 0f, 85.9f) };
            var orbSe = new EncounterActor { EntityId = 1073768201UL, DataId = OidVoidSoakSmall, PositionYalms = new Vector3(orbPos.X, 0f, orbPos.Y) };

            EncounterActor[] orbs = [orbBig, orbN, orbNe, orbSe];
            foreach (var o in orbs)
                module.DispatchTethered(in o, new ActorTetherEvent { TetherId = 407u, TargetEntityId = boss.EntityId }, 421.02f);

            var view = new EncounterWorldView
            {
                NowSec = 421.50f,
                Player = party[6],
                PlayerSlot = 6,
                PrimaryBoss = boss,
                HasPrimaryBoss = true,
                Party = party,
                Actors = [boss, .. party, .. orbs],
                Arena = module.CurrentBounds,
                RunState = module.RunState
            };
            module.Update(in view);
            var sink = new EncounterMechanicSink();
            sink.BeginFrame(view.NowSec);
            module.Emit(in view, sink);

            Assert.Equal(1, sink.SlotAssignments.Length);
            Assert.True(Vector2.Distance(orbPos, sink.SlotAssignments[0].Slots[0].AnchorXZ) < 0.1f,
                $"Inside emergency radius, player must commit directly to orb ({orbPos}), got {sink.SlotAssignments[0].Slots[0].AnchorXZ}.");
            Assert.DoesNotContain(sink.Hazards.ToArray(), h => h.Id >= 50106u && h.Id < 50114u);
        }
        finally
        {
            TryDeleteTempDir(cacheDir);
        }
    }
}
