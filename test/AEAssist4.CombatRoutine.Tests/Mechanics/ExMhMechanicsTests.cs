using System.Numerics;
using System.Text.Json;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Mechanics;

/// <summary>
/// ex_mh（护锁刃龙上位狩猎战，Territory 1306 / CFC 1044）P0/P1/P2 行为回归测试：
/// 覆盖 HM 100 碰撞门控（43906/43907 vs 43947->44812）、三冲锋中心并发四环同心圆（43911..43914）、
/// HM 101 与 Tether 1/57 归属声明、ClamorousChase 内缩落点与落地点顺劈源点、
/// 45111/45125/43949 归属与追踪，以及 strategies.json / waymarks.json 完整性与策略切换。
/// </summary>
public sealed class ExMhMechanicsTests
{
    private const uint TerritoryExMh = 1306u;
    private const uint CfcExMh = 1044u;
    private const uint OidBoss = 0x48E5u;

    private const uint AidWhiteFlash = 43906u;
    private const uint AidDragonspark = 43907u;
    private const uint AidChainbladeChargeVisual = 43947u;
    private const uint AidChainbladeCharge = 44812u;
    private const uint AidConcentric1 = 43911u;
    private const uint AidConcentric2 = 43912u;
    private const uint AidConcentric3 = 43913u;
    private const uint AidConcentric4 = 43914u;
    private const uint AidSiegeflightFollowup1 = 45111u;
    private const uint AidSiegeflightFollowup2 = 45125u;
    private const uint AidSteeltailThrustShell = 43949u;
    private const uint AidGuardianResonanceTower1 = 43921u;
    private const uint AidGuardianResonanceTower2 = 43920u;
    private const uint AidGuardianResonanceAoe = 43923u;
    private const uint AidClamorousChaseVisual1 = 43958u;
    private const uint AidClamorousChaseJump1 = 43959u;
    private const uint AidClamorousChaseCleave1 = 43960u;

    private const uint IconChainbladeCharge = 100u;
    private const uint IconWildEnergy = 101u;
    private const uint IconLimitCut1 = 404u;
    private const uint TetherClamorousChase1 = 1u;
    private const uint TetherClamorousChase57 = 57u;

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

    private static EncounterScriptLoadResult LoadExMhScript(out string tempCacheDir)
    {
        tempCacheDir = Path.Combine(Path.GetTempPath(), $"ae4_exmh_test_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempCacheDir);
        var scriptPath = Path.Combine(FindRepoRoot(), "data", "packs", "_official", "duties", "ex_mh", "scripts", "ExMhEncounterScript.cs");
        var compiler = new EncounterScriptCompiler();
        var loaded = compiler.CompileFromFiles([scriptPath], tempCacheDir);
        Assert.True(loaded.Succeeded, $"ExMh script compile failed: {loaded.ErrorSummary}");
        Assert.NotNull(loaded.Script);
        return loaded;
    }

    private static void AttachExMhStrategies(EncounterModule module)
    {
        var root = FindRepoRoot();
        var stratPath = Path.Combine(root, "data", "packs", "_official", "duties", "ex_mh", "strategies.json");
        var wmPath = Path.Combine(root, "data", "packs", "_official", "duties", "ex_mh", "waymarks.json");
        var stratDoc = JsonSerializer.Deserialize(File.ReadAllText(stratPath), MechanicsJsonContext.Default.DutyStrategiesDocument);
        var wmDoc = JsonSerializer.Deserialize(File.ReadAllText(wmPath), MechanicsJsonContext.Default.DutyWaymarksDocument);
        Assert.NotNull(stratDoc);
        Assert.NotNull(wmDoc);
        module.AttachExternalStrategyCatalog(new DutyStrategyCatalog(stratDoc!.Strategies), wmDoc);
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
            // Ignore transient temp cleanup failure.
        }
    }

    private static PartyMemberSnapshot[] CreateStandardParty(ulong selfId) =>
    [
        new(0, 1001UL, JobId.Warrior, 100, 100_000u, 100_000u, 10_000u, 10_000u, false) { Role = JobRole.Tank, ResolvedPartyPosition = PartyPosition.MT, PositionYalms = new Vector3(100f, 0f, 92f) },
        new(1, 1002UL, JobId.Paladin, 100, 100_000u, 100_000u, 10_000u, 10_000u, false) { Role = JobRole.Tank, ResolvedPartyPosition = PartyPosition.ST, PositionYalms = new Vector3(100f, 0f, 108f) },
        new(2, 1003UL, JobId.WhiteMage, 100, 100_000u, 100_000u, 10_000u, 10_000u, false) { Role = JobRole.Healer, ResolvedPartyPosition = PartyPosition.H1, PositionYalms = new Vector3(92f, 0f, 95f) },
        new(3, 1004UL, JobId.Scholar, 100, 100_000u, 100_000u, 10_000u, 10_000u, false) { Role = JobRole.Healer, ResolvedPartyPosition = PartyPosition.H2, PositionYalms = new Vector3(108f, 0f, 105f) },
        new(4, 1005UL, JobId.Samurai, 100, 100_000u, 100_000u, 10_000u, 10_000u, false) { Role = JobRole.MeleeDps, ResolvedPartyPosition = PartyPosition.D1, PositionYalms = new Vector3(95f, 0f, 100f) },
        new(5, selfId, JobId.Reaper, 100, 100_000u, 100_000u, 10_000u, 10_000u, false) { Role = JobRole.MeleeDps, ResolvedPartyPosition = PartyPosition.D2, PositionYalms = new Vector3(105f, 0f, 100f) },
        new(6, 1007UL, JobId.Bard, 100, 100_000u, 100_000u, 10_000u, 10_000u, false) { Role = JobRole.RangedDps, ResolvedPartyPosition = PartyPosition.D3, PositionYalms = new Vector3(92f, 0f, 105f) },
        new(7, 1008UL, JobId.BlackMage, 100, 100_000u, 100_000u, 10_000u, 10_000u, false) { Role = JobRole.MagicDps, ResolvedPartyPosition = PartyPosition.D4, PositionYalms = new Vector3(108f, 0f, 95f) }
    ];

    [Fact]
    public void ExMh_StrategiesAndWaymarks_AreValidAndMatchScriptCatalog()
    {
        var root = FindRepoRoot();
        var stratPath = Path.Combine(root, "data", "packs", "_official", "duties", "ex_mh", "strategies.json");
        var wmPath = Path.Combine(root, "data", "packs", "_official", "duties", "ex_mh", "waymarks.json");
        Assert.True(File.Exists(stratPath));
        Assert.True(File.Exists(wmPath));

        var stratDoc = JsonSerializer.Deserialize(File.ReadAllText(stratPath), MechanicsJsonContext.Default.DutyStrategiesDocument);
        var wmDoc = JsonSerializer.Deserialize(File.ReadAllText(wmPath), MechanicsJsonContext.Default.DutyWaymarksDocument);
        Assert.NotNull(stratDoc);
        Assert.NotNull(wmDoc);
        Assert.Equal("ex_mh", stratDoc!.DutyKey);
        Assert.Equal("ex_mh", wmDoc!.DutyKey);
        Assert.Equal(CfcExMh, wmDoc.MapId);
        Assert.Equal(3, stratDoc.Strategies.Count);
        Assert.Equal(3, wmDoc.Presets.Count);

        var expectedIds = new[] { "default", "game8", "cn_moogle" };
        foreach (var id in expectedIds)
        {
            var profile = stratDoc.Strategies.Single(s => s.StrategyId == id);
            Assert.Equal(8, profile.RolePriorityOrder.Distinct().Count());
            Assert.All(profile.RolePriorityOrder, p => Assert.InRange((byte)p, (byte)PartyPosition.MT, (byte)PartyPosition.D4));

            var preset = wmDoc.Presets.Single(p => p.StrategyId == id);
            Assert.Equal(CfcExMh, preset.MapId);
            foreach (var key in new[] { "A", "B", "C", "D", "1", "2", "3", "4" })
            {
                Assert.True(preset.Marks.TryGetValue(key, out var mark), $"Missing waymark {key} in {id}");
                var dist = Vector2.Distance(new Vector2(mark.X, mark.Z), new Vector2(100f, 100f));
                Assert.True(dist < 19.5f, $"Waymark {key} in {id} is too close to edge ({dist:F2}y).");
            }
        }

        using var loaded = LoadExMhScript(out var cacheDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            AttachExMhStrategies(module);
            module.ApplyStrategySelection(new DutyStrategySelection { StrategyId = "game8" });
            Assert.Equal("game8", module.ActiveStrategy.StrategyId);
            Assert.Equal("game8_ns", module.ActiveStrategy.GetOption("stacks.grouping"));
            Assert.True(module.ActiveStrategy.HasChoreographyCues);

            module.ApplyStrategySelection(new DutyStrategySelection { StrategyId = "Moogle" });
            Assert.Equal("cn_moogle", module.ActiveStrategy.StrategyId);
            Assert.Equal("west_east", module.ActiveStrategy.GetOption("towers.tank_split"));
            Assert.True(module.ActiveStrategy.HasChoreographyCues);
        }
        finally
        {
            TryDeleteTempDir(cacheDir);
        }
    }

    [Fact]
    public void ExMh_Headmarker100_DoesNotHijackDragonspark_AndGatesChainbladeChargeOn43947()
    {
        using var loaded = LoadExMhScript(out var cacheDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            AttachExMhStrategies(module);
            var tracker = new EncounterWorldTracker();
            const ulong selfId = 1006UL; // D2
            var party = CreateStandardParty(selfId);
            var boss = new EncounterActor { EntityId = 2001UL, DataId = OidBoss, PositionYalms = new Vector3(100f, 0f, 100f), IsHostile = true };
            var h1 = new EncounterActor { EntityId = 1003UL, PartySlot = 2, PartyPosition = PartyPosition.H1, PositionYalms = new Vector3(92f, 0f, 95f) };
            var h2 = new EncounterActor { EntityId = 1004UL, PartySlot = 3, PartyPosition = PartyPosition.H2, PositionYalms = new Vector3(108f, 0f, 105f) };

            // 1. Game8 N/S strategy: Dragonspark (43907) + concurrent HM 100 on both healers must emit
            //    ONLY ONE SlotAssignmentSpec (43907), NOT a conflicting 44812 stack.
            module.ApplyStrategySelection(new DutyStrategySelection { StrategyId = "game8" });
            var ds1 = new ActorCastInfo { ActionId = AidDragonspark, TargetEntityId = h1.EntityId, EndSec = 5.0f };
            var ds2 = new ActorCastInfo { ActionId = AidDragonspark, TargetEntityId = h2.EntityId, EndSec = 5.0f };
            module.DispatchCastStarted(in boss, in ds1, 0f);
            module.DispatchCastStarted(in boss, in ds2, 0f);
            module.DispatchEventIcon(in boss, IconChainbladeCharge, h1.EntityId, 0.1f);
            module.DispatchEventIcon(in boss, IconChainbladeCharge, h2.EntityId, 0.1f);

            var f1 = new CombatFrame
            {
                Header = new CombatFrameHeader(1_000L, TerritoryExMh, 1UL),
                Player = new PlayerSnapshot(selfId, JobId.Reaper, 100, new Vector3(105f, 0f, 100f), 0f, 100_000u, 100_000u, 10_000u, 10_000u, true, false)
                {
                    PartyPosition = PartyPosition.D2
                },
                Party = party
            };
            var w1 = tracker.ProcessFrame(in f1, module);
            var s1 = new EncounterMechanicSink();
            s1.BeginFrame(w1.NowSec);
            module.Update(in w1);
            module.Emit(in w1, s1);

            Assert.Equal(1, s1.SlotAssignments.Length);
            Assert.Equal(AidDragonspark, s1.SlotAssignments[0].RuleId);
            // Under Game8 N/S, D2 belongs to North (H1) group -> H2 stack (South) is emitted as avoidance hazard.
            Assert.Contains(s1.Hazards.ToArray(), h => h.OwnerEntityId == h2.EntityId);
            Assert.DoesNotContain(s1.Hazards.ToArray(), h => h.OwnerEntityId == h1.EntityId);

            // Switch to default (std_lp): D2 belongs to G2 (H2) -> H1 stack becomes avoidance hazard.
            module.ApplyStrategySelection(new DutyStrategySelection { StrategyId = "default" });
            var s1Lp = new EncounterMechanicSink();
            s1Lp.BeginFrame(w1.NowSec);
            module.Emit(in w1, s1Lp);
            Assert.Equal(1, s1Lp.SlotAssignments.Length);
            Assert.Contains(s1Lp.Hazards.ToArray(), h => h.OwnerEntityId == h1.EntityId);
            Assert.DoesNotContain(s1Lp.Hazards.ToArray(), h => h.OwnerEntityId == h2.EntityId);

            // Resolve both Dragonspark stacks -> zero lingering 44812 icon stacks!
            module.DispatchEventCast(in boss, in ds1, 5.0f);
            module.DispatchEventCast(in boss, in ds2, 5.0f);
            var f2 = f1 with { Header = new CombatFrameHeader(6_200L, TerritoryExMh, 2UL) };
            var w2 = tracker.ProcessFrame(in f2, module);
            var s2 = new EncounterMechanicSink();
            s2.BeginFrame(w2.NowSec);
            module.Update(in w2);
            module.Emit(in w2, s2);
            Assert.Equal(0, s2.SlotAssignments.Length);
            Assert.False(s2.HasGoal);

            // 2. ChainbladeChargeVisual (43947) arms HM 100 -> single 8-man stack on H1 -> clears on 44812 EventCast.
            var ccVis = new ActorCastInfo { ActionId = AidChainbladeChargeVisual, EndSec = 10.0f };
            module.DispatchCastStarted(in boss, in ccVis, 6.5f);
            module.DispatchEventIcon(in boss, IconChainbladeCharge, h1.EntityId, 6.6f);

            var f3 = f1 with { Header = new CombatFrameHeader(8_000L, TerritoryExMh, 3UL) };
            var w3 = tracker.ProcessFrame(in f3, module);
            var s3 = new EncounterMechanicSink();
            s3.BeginFrame(w3.NowSec);
            module.Update(in w3);
            module.Emit(in w3, s3);
            Assert.True(s3.HasGoal);
            Assert.Equal(GoalHintKind.StackOnAlly, s3.LastGoalHintKind);
            Assert.Equal(h1.EntityId, s3.ActiveStackGoalTargetId);

            var ccResolve = new ActorCastInfo { ActionId = AidChainbladeCharge, TargetEntityId = h1.EntityId };
            module.DispatchEventCast(in boss, in ccResolve, 14.0f);
            var f4 = f1 with { Header = new CombatFrameHeader(15_200L, TerritoryExMh, 4UL) };
            var w4 = tracker.ProcessFrame(in f4, module);
            var s4 = new EncounterMechanicSink();
            s4.BeginFrame(w4.NowSec);
            module.Update(in w4);
            module.Emit(in w4, s4);
            Assert.False(s4.HasGoal);
        }
        finally
        {
            TryDeleteTempDir(cacheDir);
        }
    }

    [Fact]
    public void ExMh_ConcentricRings_TracksAll4RingsAcross3ConcurrentRushCentersWithDistinctCasters()
    {
        using var loaded = LoadExMhScript(out var cacheDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();

            var centers = new[] { new Vector2(88f, 100f), new Vector2(112f, 100f), new Vector2(100f, 88f) };
            uint[] ringIds = [AidConcentric1, AidConcentric2, AidConcentric3, AidConcentric4];
            float[] endTimes = [7.5f, 9.5f, 11.5f, 13.5f];

            ulong nextCasterId = 3000UL;
            var ring1Casters = new ulong[3];
            for (var c = 0; c < 3; c++)
            {
                for (var r = 0; r < 4; r++)
                {
                    var casterId = nextCasterId++;
                    if (r == 0)
                        ring1Casters[c] = casterId;
                    var helper = new EncounterActor
                    {
                        EntityId = casterId,
                        DataId = 0x48E8u,
                        PositionYalms = new Vector3(centers[c].X, 0f, centers[c].Y),
                        IsHostile = true
                    };
                    var cast = new ActorCastInfo
                    {
                        ActionId = ringIds[r],
                        LocationXZ = centers[c],
                        HasLocation = true,
                        EndSec = endTimes[r]
                    };
                    module.DispatchCastStarted(in helper, in cast, 0f);
                }
            }

            var baseFrame = new CombatFrame
            {
                Header = new CombatFrameHeader(1_000L, TerritoryExMh, 1UL),
                Player = new PlayerSnapshot(1001UL, JobId.BlackMage, 100, new Vector3(100f, 0f, 100f), 0f, 100_000u, 100_000u, 10_000u, 10_000u, true, false)
            };
            _ = tracker.ProcessFrame(in baseFrame, module);

            // Resolve Ring 1 across all 3 centers using their distinct helper actor IDs.
            for (var c = 0; c < 3; c++)
            {
                var helper = new EncounterActor { EntityId = ring1Casters[c], PositionYalms = new Vector3(centers[c].X, 0f, centers[c].Y) };
                var finish = new ActorCastInfo { ActionId = AidConcentric1, LocationXZ = centers[c], HasLocation = true };
                module.DispatchEventCast(in helper, in finish, 7.5f);
            }

            // At t=8.5s (Ring 2 imminent, Ring 3 & 4 future): all 3 Ring 2 donuts must be active, and Rings 3+4 must survive in future!
            var fRing2 = baseFrame with { Header = new CombatFrameHeader(9_500L, TerritoryExMh, 2UL) };
            var wRing2 = tracker.ProcessFrame(in fRing2, module);
            var sRing2 = new EncounterMechanicSink();
            sRing2.BeginFrame(wRing2.NowSec);
            module.Update(in wRing2);
            module.Emit(in wRing2, sRing2);

            Assert.Equal(3, sRing2.Hazards.Length);
            for (var i = 0; i < 3; i++)
            {
                Assert.Equal(HazardKind.Donut, sRing2.Hazards[i].Kind);
                Assert.Equal(14f, sRing2.Hazards[i].Param1); // Outer radius
                Assert.Equal(8f, sRing2.Hazards[i].Param2);  // Inner radius
                Assert.Equal(AidConcentric2, sRing2.HazardMeta[i].ActionId);
            }
            Assert.True(sRing2.FutureHazards.Length >= 6, $"Expected Rings 3 & 4 (6 donuts) in future hazards, got {sRing2.FutureHazards.Length}.");

            // Advance past Ring 2 & Ring 3 expiry -> Ring 4 (20..26) across all 3 centers must still emit!
            var fRing4 = baseFrame with { Header = new CombatFrameHeader(14_200L, TerritoryExMh, 3UL) };
            var wRing4 = tracker.ProcessFrame(in fRing4, module);
            var sRing4 = new EncounterMechanicSink();
            sRing4.BeginFrame(wRing4.NowSec);
            module.Update(in wRing4);
            module.Emit(in wRing4, sRing4);

            Assert.Equal(3, sRing4.Hazards.Length);
            for (var i = 0; i < 3; i++)
            {
                Assert.Equal(HazardKind.Donut, sRing4.Hazards[i].Kind);
                Assert.Equal(26f, sRing4.Hazards[i].Param1); // Outer radius
                Assert.Equal(20f, sRing4.Hazards[i].Param2); // Inner radius
                Assert.Equal(AidConcentric4, sRing4.HazardMeta[i].ActionId);
            }
        }
        finally
        {
            TryDeleteTempDir(cacheDir);
        }
    }

    [Fact]
    public void ExMh_OwnershipAndClamorousChase_InsetsDiamondSpotsAndAnchorsCleaveAtLandingPos()
    {
        using var loaded = LoadExMhScript(out var cacheDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            const ulong selfId = 1006UL;
            var boss = new EncounterActor { EntityId = 2001UL, DataId = OidBoss, PositionYalms = new Vector3(100f, 0f, 80f), IsHostile = true };

            var baseFrame = new CombatFrame
            {
                Header = new CombatFrameHeader(1_000L, TerritoryExMh, 1UL),
                Player = new PlayerSnapshot(selfId, JobId.Reaper, 100, new Vector3(81.01f, 0f, 99.45f), 0f, 100_000u, 100_000u, 10_000u, 10_000u, true, false)
                {
                    PartyPosition = PartyPosition.D2
                },
                Party = CreateStandardParty(selfId)
            };

            // 1. Verify HM 100/101, Tether 1/57, and Actions 45111/45125/43949 are owned.
            var w0 = tracker.ProcessFrame(in baseFrame, module);
            var s0 = new EncounterMechanicSink();
            s0.BeginFrame(w0.NowSec);
            module.Emit(in w0, s0);
            Assert.Contains(IconChainbladeCharge, s0.EngineOwnedHeadmarkerIds.ToArray());
            Assert.Contains(IconWildEnergy, s0.EngineOwnedHeadmarkerIds.ToArray());
            Assert.Contains(TetherClamorousChase1, s0.EngineOwnedTetherIds.ToArray());
            Assert.Contains(TetherClamorousChase57, s0.EngineOwnedTetherIds.ToArray());
            Assert.Contains(AidSiegeflightFollowup1, s0.EngineOwnedActionIds.ToArray());
            Assert.Contains(AidSiegeflightFollowup2, s0.EngineOwnedActionIds.ToArray());
            Assert.Contains(AidSteeltailThrustShell, s0.EngineOwnedActionIds.ToArray());

            // 2. ClamorousChase CCW: Order #1 spot must be inset to 17.5y (default) / 18.0y (game8), NOT 20.0y deathwall.
            var vis1 = new ActorCastInfo { ActionId = AidClamorousChaseVisual1, EndSec = 4.0f };
            module.DispatchCastStarted(in boss, in vis1, 0f);
            module.DispatchEventIcon(in boss, IconLimitCut1, selfId, 0.5f);

            var fGoal = baseFrame with { Header = new CombatFrameHeader(2_000L, TerritoryExMh, 2UL) };
            var wGoal = tracker.ProcessFrame(in fGoal, module);
            var sGoal = new EncounterMechanicSink();
            sGoal.BeginFrame(wGoal.NowSec);
            module.Update(in wGoal);
            module.Emit(in wGoal, sGoal);

            Assert.True(sGoal.HasGoal);
            var distFromCenter = Vector2.Distance(sGoal.Goal.TargetPosition, new Vector2(100f, 100f));
            Assert.InRange(distFromCenter, 17.4f, 18.1f);
            Assert.Equal(82.5f, sGoal.Goal.TargetPosition.X, precision: 2);

            // 3. Jump1 EventCast reports pre-jump pos (100, 80), while Order #1 player stands at (81.01, 99.45).
            //    Predicted cleave origin must anchor at landing pos (81.01, 99.45), NOT (100, 80)!
            var jumpCast = new ActorCastInfo
            {
                ActionId = AidClamorousChaseJump1,
                LocationXZ = new Vector2(99.99f, 79.97f),
                HasLocation = true,
                RotationRad = -1.57f
            };
            module.DispatchEventCast(in boss, in jumpCast, wGoal.NowSec + 0.1f);

            var fCleave = baseFrame with { Header = new CombatFrameHeader(2_200L, TerritoryExMh, 3UL) };
            var wCleave = tracker.ProcessFrame(in fCleave, module);
            var sCleave = new EncounterMechanicSink();
            sCleave.BeginFrame(wCleave.NowSec);
            module.Update(in wCleave);
            module.Emit(in wCleave, sCleave);

            Assert.True(sCleave.Hazards.Length >= 1);
            var cleave = sCleave.Hazards[0];
            Assert.Equal(HazardKind.Cone, cleave.Kind);
            Assert.True(Vector2.Distance(cleave.Origin, new Vector2(81.01f, 99.45f)) < 0.05f,
                $"Expected cleave origin at landing pos (81.01,99.45), got {cleave.Origin}.");

            // Exact Cleave1 CastStarted locks origin cleanly.
            var exactCleave = new ActorCastInfo
            {
                ActionId = AidClamorousChaseCleave1,
                LocationXZ = new Vector2(81.20f, 99.50f),
                HasLocation = true,
                RotationRad = 0f,
                EndSec = wCleave.NowSec + 1.0f
            };
            module.DispatchCastStarted(in boss, in exactCleave, wCleave.NowSec + 0.2f);
            var fExact = baseFrame with
            {
                Header = new CombatFrameHeader(2_500L, TerritoryExMh, 4UL),
                Player = baseFrame.Player with { PositionYalms = new Vector3(95f, 0f, 100f) }
            };
            var wExact = tracker.ProcessFrame(in fExact, module);
            var sExact = new EncounterMechanicSink();
            sExact.BeginFrame(wExact.NowSec);
            module.Update(in wExact);
            module.Emit(in wExact, sExact);
            Assert.True(Vector2.Distance(sExact.Hazards[0].Origin, new Vector2(81.20f, 99.50f)) < 0.05f);
        }
        finally
        {
            TryDeleteTempDir(cacheDir);
        }
    }

    [Fact]
    public void ExMh_SiegeflightFollowups45111And45125_AndTankTowerStrategySplit()
    {
        using var loaded = LoadExMhScript(out var cacheDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            AttachExMhStrategies(module);
            var tracker = new EncounterWorldTracker();
            var boss = new EncounterActor { EntityId = 2001UL, DataId = OidBoss, PositionYalms = new Vector3(100f, 0f, 80f), IsHostile = true };

            var c1 = new ActorCastInfo { ActionId = AidSiegeflightFollowup1, LocationXZ = new Vector2(100f, 80f), HasLocation = true, RotationRad = 0f, EndSec = 6.9f };
            var c2 = new ActorCastInfo { ActionId = AidSiegeflightFollowup2, LocationXZ = new Vector2(100f, 120f), HasLocation = true, RotationRad = MathF.PI, EndSec = 6.9f };
            module.DispatchCastStarted(in boss, in c1, 0f);
            module.DispatchCastStarted(in boss, in c2, 0f);

            var f0 = new CombatFrame
            {
                Header = new CombatFrameHeader(1_000L, TerritoryExMh, 1UL),
                Player = new PlayerSnapshot(1001UL, JobId.Warrior, 100, new Vector3(100f, 0f, 100f), 0f, 100_000u, 100_000u, 10_000u, 10_000u, true, false)
                {
                    PartyPosition = PartyPosition.MT
                },
                Party = CreateStandardParty(1006UL)
            };
            var w0 = tracker.ProcessFrame(in f0, module);
            var s0 = new EncounterMechanicSink();
            s0.BeginFrame(w0.NowSec);
            module.Update(in w0);
            module.Emit(in w0, s0);

            Assert.Equal(2, s0.Hazards.Length);
            Assert.All(s0.Hazards.ToArray(), h =>
            {
                Assert.Equal(HazardKind.Rect, h.Kind);
                Assert.Equal(40f, h.Param1);
                Assert.Equal(4f, h.Param2);
            });

            module.DispatchCastFinished(in boss, in c1, 7.0f);
            module.DispatchCastFinished(in boss, in c2, 7.0f);

            // Tank tower split: SW tower (92, 112) is SE under nw_se (dx+dz = +4 > 0 -> ST),
            // but West under cn_moogle west_east (X=92 <= 100 -> MT).
            var towerSw = new EncounterActor { EntityId = 3101UL, PositionYalms = new Vector3(92f, 0f, 112f), IsHostile = true };
            var towerCast = new ActorCastInfo { ActionId = AidGuardianResonanceTower1, LocationXZ = new Vector2(92f, 112f), HasLocation = true, EndSec = 18.7f };
            module.DispatchCastStarted(in towerSw, in towerCast, 8.0f);

            // Before the 3 yellow puddle waves lock, tower soaking must stay blocked.
            var fPreBait = f0 with { Header = new CombatFrameHeader(9_000L, TerritoryExMh, 2UL) };
            var wPreBait = tracker.ProcessFrame(in fPreBait, module);
            var sPreBait = new EncounterMechanicSink();
            sPreBait.BeginFrame(wPreBait.NowSec);
            module.Update(in wPreBait);
            module.Emit(in wPreBait, sPreBait);
            Assert.Empty(sPreBait.SlotAssignments.ToArray());

            // Dispatch 3 waves of 43923 yellow puddles (at +3.0s, +5.5s, +8.0s) so soaking unlocks.
            var puddleHelper = new EncounterActor { EntityId = 3201UL, PositionYalms = new Vector3(100f, 0f, 100f), IsHostile = true };
            module.DispatchCastStarted(in puddleHelper, new ActorCastInfo { ActionId = AidGuardianResonanceAoe, LocationXZ = new Vector2(100f, 100f), HasLocation = true, EndSec = 13.7f }, 11.0f);
            module.DispatchCastStarted(in puddleHelper, new ActorCastInfo { ActionId = AidGuardianResonanceAoe, LocationXZ = new Vector2(106f, 100f), HasLocation = true, EndSec = 16.2f }, 13.5f);
            module.DispatchCastStarted(in puddleHelper, new ActorCastInfo { ActionId = AidGuardianResonanceAoe, LocationXZ = new Vector2(116f, 100f), HasLocation = true, EndSec = 18.7f }, 16.0f);

            module.ApplyStrategySelection(new DutyStrategySelection { StrategyId = "game8" });
            var fTower = f0 with { Header = new CombatFrameHeader(17_200L, TerritoryExMh, 3UL) };
            var wTower = tracker.ProcessFrame(in fTower, module);
            var sGame8 = new EncounterMechanicSink();
            sGame8.BeginFrame(wTower.NowSec);
            module.Update(in wTower);
            module.Emit(in wTower, sGame8);
            Assert.Equal(PartyPosition.ST, sGame8.SlotAssignments[0].Slots[0].PreferredPosition);

            module.ApplyStrategySelection(new DutyStrategySelection { StrategyId = "cn_moogle" });
            var sCn = new EncounterMechanicSink();
            sCn.BeginFrame(wTower.NowSec);
            module.Emit(in wTower, sCn);
            Assert.Equal(PartyPosition.MT, sCn.SlotAssignments[0].Slots[0].PreferredPosition);
        }
        finally
        {
            TryDeleteTempDir(cacheDir);
        }
    }

    [Fact]
    public void ExMh_GuardianResonanceTowers_BaitsThreeYellowPuddlesBeforeSoakingAndEmitsAllPuddles()
    {
        // Reproduces Issue #395 (SAM_0002 t0=163114 & SAM_0004 t0=291918):
        // 2x tank towers (43921, r=4) + 4x party towers (43920, r=2) + 3 waves of 8x 43923 yellow puddles (r=6).
        using var loaded = LoadExMhScript(out var cacheDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            AttachExMhStrategies(module);
            var tracker = new EncounterWorldTracker();

            const ulong selfSamId = 1005UL;
            const long baseTimeMs = 163_000L;
            const float t0 = 0.0f;

            static CombatFrame BuildSamFrame(long timeMs, ulong frameIdx, Vector2 samPos, Vector2[] partyPos)
            {
                var party = new PartyMemberSnapshot[]
                {
                    new(0, 1001UL, JobId.Warrior, 100, 100_000u, 100_000u, 10_000u, 10_000u, false) { Role = JobRole.Tank, ResolvedPartyPosition = PartyPosition.MT, PositionYalms = new Vector3(partyPos[0].X, 0f, partyPos[0].Y) },
                    new(1, 1002UL, JobId.Paladin, 100, 100_000u, 100_000u, 10_000u, 10_000u, false) { Role = JobRole.Tank, ResolvedPartyPosition = PartyPosition.ST, PositionYalms = new Vector3(partyPos[1].X, 0f, partyPos[1].Y) },
                    new(2, 1003UL, JobId.WhiteMage, 100, 100_000u, 100_000u, 10_000u, 10_000u, false) { Role = JobRole.Healer, ResolvedPartyPosition = PartyPosition.H1, PositionYalms = new Vector3(partyPos[2].X, 0f, partyPos[2].Y) },
                    new(3, 1004UL, JobId.Scholar, 100, 100_000u, 100_000u, 10_000u, 10_000u, false) { Role = JobRole.Healer, ResolvedPartyPosition = PartyPosition.H2, PositionYalms = new Vector3(partyPos[3].X, 0f, partyPos[3].Y) },
                    new(4, selfSamId, JobId.Samurai, 100, 100_000u, 100_000u, 10_000u, 10_000u, false) { Role = JobRole.MeleeDps, ResolvedPartyPosition = PartyPosition.D1, PositionYalms = new Vector3(samPos.X, 0f, samPos.Y) },
                    new(5, 1006UL, JobId.Reaper, 100, 100_000u, 100_000u, 10_000u, 10_000u, false) { Role = JobRole.MeleeDps, ResolvedPartyPosition = PartyPosition.D2, PositionYalms = new Vector3(partyPos[5].X, 0f, partyPos[5].Y) },
                    new(6, 1007UL, JobId.Bard, 100, 100_000u, 100_000u, 10_000u, 10_000u, false) { Role = JobRole.RangedDps, ResolvedPartyPosition = PartyPosition.D3, PositionYalms = new Vector3(partyPos[6].X, 0f, partyPos[6].Y) },
                    new(7, 1008UL, JobId.BlackMage, 100, 100_000u, 100_000u, 10_000u, 10_000u, false) { Role = JobRole.MagicDps, ResolvedPartyPosition = PartyPosition.D4, PositionYalms = new Vector3(partyPos[7].X, 0f, partyPos[7].Y) }
                };
                return new CombatFrame
                {
                    Header = new CombatFrameHeader(timeMs, TerritoryExMh, frameIdx),
                    Player = new PlayerSnapshot(selfSamId, JobId.Samurai, 100, new Vector3(samPos.X, 0f, samPos.Y), 0f, 100_000u, 100_000u, 10_000u, 10_000u, true, false)
                    {
                        Role = JobRole.MeleeDps,
                        PartyPosition = PartyPosition.D1
                    },
                    Party = party
                };
            }

            Vector2[] centerParty =
            [
                new(100.2f, 99.6f), new(99.8f, 100.4f), new(100.5f, 100.1f), new(99.4f, 99.8f),
                new(90.734f, 97.308f), new(100.1f, 100.8f), new(99.6f, 100.3f), new(100.4f, 99.7f)
            ];

            // Anchor tracker time origin at baseTimeMs (NowSec = 0.0s).
            var fOrigin = BuildSamFrame(baseTimeMs, 1UL, new Vector2(90.734f, 97.308f), centerParty);
            tracker.ProcessFrame(in fOrigin, module);

            (ulong id, uint aid, Vector2 pos)[] towers =
            [
                (3001UL, AidGuardianResonanceTower1, new Vector2(96.00f, 112.00f)),
                (3002UL, AidGuardianResonanceTower2, new Vector2(107.99f, 107.99f)),
                (3003UL, AidGuardianResonanceTower1, new Vector2(101.98f, 89.98f)),
                (3004UL, AidGuardianResonanceTower2, new Vector2(109.97f, 97.98f)),
                (3005UL, AidGuardianResonanceTower2, new Vector2(88.00f, 103.99f)),
                (3006UL, AidGuardianResonanceTower2, new Vector2(89.98f, 92.00f))
            ];

            foreach (var (id, aid, pos) in towers)
            {
                var actor = new EncounterActor { EntityId = id, PositionYalms = new Vector3(pos.X, 0f, pos.Y), IsHostile = true };
                module.DispatchCastStarted(in actor, new ActorCastInfo
                {
                    ActionId = aid,
                    LocationXZ = pos,
                    HasLocation = true,
                    StartSec = t0,
                    EndSec = t0 + 10.7f
                }, t0);
            }

            // 1. Pre-Wave 1 (+0.5s): must NOT emit SlotAssignmentSpec or rush SAM onto tower (90, 92).
            var fPre = BuildSamFrame(baseTimeMs + 500L, 2UL, new Vector2(90.734f, 97.308f), centerParty);
            var wPre = tracker.ProcessFrame(in fPre, module);
            var sPre = new EncounterMechanicSink();
            sPre.BeginFrame(wPre.NowSec, in fPre);
            module.Update(in wPre);
            module.Emit(in wPre, sPre);
            Assert.Empty(sPre.SlotAssignments.ToArray());
            Assert.DoesNotContain(AidGuardianResonanceTower2, sPre.RecentAvoidableHazardActionIds.ToArray());

            var solver = new HybridAvoidanceSolver();
            var ws = new SolverWorkspace();
            var domain = WalkableDomain.FromArena(module.CurrentBounds.ToArenaBounds());
            var cfg = SolverConfig.Default;
            var pPre = SolverPlayerState.Standing(new Vector2(90.734f, 97.308f), 6f);
            var resPre = solver.Solve(ws, in domain, sPre.Hazards, HardConstraintBuffer.Empty, CombatValueField.None, in pPre, wPre.NowSec, in cfg);
            Assert.NotEqual(SolveTier.Unavoidable, resPre.Tier);
            Assert.True(Vector2.Distance(resPre.TargetPoint, new Vector2(89.98f, 92.00f)) > 4.0f,
                $"Player must not stand on party tower before Wave 1 puddle bait: target={resPre.TargetPoint}.");

            // 2. Wave 1 (+3.0s) and Wave 2 (+5.53s) overlap at +5.70s: 16 concurrent 43923 puddles must all be emitted while soaking stays blocked.
            Vector2[] wave1Pos =
            [
                new(100.2f, 100.9f), new(100.1f, 99.7f), new(99.3f, 99.6f), new(100.4f, 99.7f),
                new(98.5f, 100.2f), new(99.4f, 100.3f), new(98.0f, 108.2f), new(99.5f, 100.0f)
            ];
            for (var i = 0; i < 8; i++)
            {
                var pActor = new EncounterActor { EntityId = 4100UL + (ulong)i, PositionYalms = new Vector3(wave1Pos[i].X, 0f, wave1Pos[i].Y), IsHostile = true };
                module.DispatchCastStarted(in pActor, new ActorCastInfo
                {
                    ActionId = AidGuardianResonanceAoe,
                    LocationXZ = wave1Pos[i],
                    HasLocation = true,
                    StartSec = t0 + 3.0f,
                    EndSec = t0 + 5.98f
                }, t0 + 3.0f);
            }

            Vector2[] wave2Pos =
            [
                new(92.8f, 101.5f), new(114.9f, 110.6f), new(94.0f, 92.7f), new(94.0f, 94.7f),
                new(95.2f, 93.9f), new(102.3f, 107.2f), new(108.0f, 95.9f), new(97.5f, 107.4f)
            ];
            for (var i = 0; i < 8; i++)
            {
                var pActor = new EncounterActor { EntityId = 4200UL + (ulong)i, PositionYalms = new Vector3(wave2Pos[i].X, 0f, wave2Pos[i].Y), IsHostile = true };
                module.DispatchCastStarted(in pActor, new ActorCastInfo
                {
                    ActionId = AidGuardianResonanceAoe,
                    LocationXZ = wave2Pos[i],
                    HasLocation = true,
                    StartSec = t0 + 5.53f,
                    EndSec = t0 + 8.50f
                }, t0 + 5.53f);
            }

            var fOverlap = BuildSamFrame(168_700L, 2UL, new Vector2(92.0f, 100.0f), centerParty);
            var wOverlap = tracker.ProcessFrame(in fOverlap, module);
            var sOverlap = new EncounterMechanicSink();
            sOverlap.BeginFrame(wOverlap.NowSec, in fOverlap);
            module.Update(in wOverlap);
            module.Emit(in wOverlap, sOverlap);
            Assert.Empty(sOverlap.SlotAssignments.ToArray());
            var puddleHazCount = sOverlap.HazardMeta.ToArray().Count(m => m.ActionId == AidGuardianResonanceAoe);
            Assert.True(puddleHazCount >= 16, $"All 16 overlapping Wave 1 + Wave 2 puddles plus bait fences must be emitted, got {puddleHazCount}.");

            // Wave 1 resolves at +6.0s.
            for (var i = 0; i < 8; i++)
            {
                var pActor = new EncounterActor { EntityId = 4100UL + (ulong)i, IsHostile = true };
                module.DispatchCastFinished(in pActor, new ActorCastInfo { ActionId = AidGuardianResonanceAoe }, t0 + 6.0f);
            }

            // 3. Wave 3 arrives split across two ticks (+8.019s x6, +8.043s x2), reproducing SAM_0004 t0=291918.
            Vector2[] wave3Pos =
            [
                new(115.4f, 107.0f), new(81.4f, 96.8f), new(114.6f, 88.7f), new(93.9f, 83.5f),
                new(82.4f, 101.2f), new(95.0f, 117.1f), new(93.3f, 117.9f), new(96.7f, 82.8f)
            ];
            for (var i = 0; i < 6; i++)
            {
                var pActor = new EncounterActor { EntityId = 4300UL + (ulong)i, PositionYalms = new Vector3(wave3Pos[i].X, 0f, wave3Pos[i].Y), IsHostile = true };
                module.DispatchCastStarted(in pActor, new ActorCastInfo
                {
                    ActionId = AidGuardianResonanceAoe,
                    LocationXZ = wave3Pos[i],
                    HasLocation = true,
                    StartSec = t0 + 8.019f,
                    EndSec = t0 + 11.00f
                }, t0 + 8.019f);
            }

            var samAfterWave3 = new Vector2(81.732f, 101.827f);
            Vector2[] outerParty =
            [
                new(102.5f, 84.0f), new(95.0f, 116.5f), new(115.0f, 107.5f), new(114.6f, 89.0f),
                samAfterWave3, new(93.5f, 84.0f), new(95.2f, 116.8f), new(115.5f, 97.5f)
            ];
            var fSplit = BuildSamFrame(171_025L, 3UL, samAfterWave3, outerParty);
            var wSplit = tracker.ProcessFrame(in fSplit, module);
            var sSplit = new EncounterMechanicSink();
            sSplit.BeginFrame(wSplit.NowSec, in fSplit);
            module.Update(in wSplit);
            module.Emit(in wSplit, sSplit);
            Assert.Empty(sSplit.SlotAssignments.ToArray());

            for (var i = 6; i < 8; i++)
            {
                var pActor = new EncounterActor { EntityId = 4300UL + (ulong)i, PositionYalms = new Vector3(wave3Pos[i].X, 0f, wave3Pos[i].Y), IsHostile = true };
                module.DispatchCastStarted(in pActor, new ActorCastInfo
                {
                    ActionId = AidGuardianResonanceAoe,
                    LocationXZ = wave3Pos[i],
                    HasLocation = true,
                    StartSec = t0 + 8.043f,
                    EndSec = t0 + 11.00f
                }, t0 + 8.043f);
            }

            var fSoak = BuildSamFrame(171_050L, 4UL, samAfterWave3, outerParty);
            var wSoak = tracker.ProcessFrame(in fSoak, module);
            var sSoak = new EncounterMechanicSink();
            sSoak.BeginFrame(wSoak.NowSec, in fSoak);
            module.Update(in wSoak);
            module.Emit(in wSoak, sSoak);

            var spec = Assert.Single(sSoak.SlotAssignments.ToArray());
            Assert.Equal((byte)6, spec.SlotCount);
            Assert.True(spec.IsSingleSoakerTowerSet);
            Assert.DoesNotContain(AidGuardianResonanceTower2, sSoak.RecentAvoidableHazardActionIds.ToArray());
            var activePuddlesAtSoak = sSoak.HazardMeta.ToArray().Count(m => m.ActionId == AidGuardianResonanceAoe);
            Assert.Equal(16, activePuddlesAtSoak);

            // SAM at (81.732, 101.827) must be assigned the nearest open party tower (88.00, 103.99), not (89.98, 92.00).
            var slotMembers = new SlotMemberState[8];
            for (var i = 0; i < 8; i++)
            {
                var m = fSoak.Party.Span[i];
                var p = m.PositionYalms!.Value;
                slotMembers[i] = new SlotMemberState
                {
                    EntityId = m.ObjectId,
                    PartySlotIndex = i,
                    PartyPosition = m.ResolvedPartyPosition,
                    Role = m.Role ?? default,
                    PositionXZ = new Vector2(p.X, p.Z),
                    IsSelf = m.ObjectId == selfSamId,
                    IsAlive = true
                };
            }

            var slotSolver = new CombinatorialSlotSolver();
            var sr = slotSolver.Solve(in spec, DutyStrategyRuntime.Default, slotMembers, wSoak.NowSec);
            Assert.Equal(4, sr.SelfSlotIndex);
            Assert.True(Vector2.Distance(sr.SelfAnchorXZ, new Vector2(88.00f, 103.99f)) < 0.05f,
                $"SAM must soak nearest open party tower (88.00, 103.99), got {sr.SelfAnchorXZ}.");

            // Wave 2 clears at +8.50s; solver must step inside (88.00, 103.99) while staying outside all Wave 3 puddles (r=6).
            for (var i = 0; i < 8; i++)
            {
                var pActor = new EncounterActor { EntityId = 4200UL + (ulong)i, IsHostile = true };
                module.DispatchCastFinished(in pActor, new ActorCastInfo { ActionId = AidGuardianResonanceAoe }, t0 + 8.50f);
            }

            var fFinalSoak = BuildSamFrame(171_600L, 5UL, new Vector2(86.5f, 104.2f), outerParty);
            var wFinalSoak = tracker.ProcessFrame(in fFinalSoak, module);
            var sFinalSoak = new EncounterMechanicSink();
            sFinalSoak.BeginFrame(wFinalSoak.NowSec, in fFinalSoak);
            module.Update(in wFinalSoak);
            module.Emit(in wFinalSoak, sFinalSoak);

            var soakGoal = GoalSpec.CreatePointAnchor(sr.SelfAnchorXZ, GoalSpec.ComputeSafeSoakRadius(2f), anchorWeight: 6f, requiresExactOccupancy: true) with
            {
                DeadlineSec = spec.ResolveAtSec
            };
            var hard = HardConstraintBuffer.FromGoal(in soakGoal, HardConstraintPriority.Critical);
            var pFinal = SolverPlayerState.Standing(new Vector2(86.5f, 104.2f), 6f);
            var resSoak = solver.Solve(ws, in domain, sFinalSoak.Hazards, hard, CombatValueField.None, in pFinal, wFinalSoak.NowSec, in cfg);
            Assert.NotEqual(SolveTier.Unavoidable, resSoak.Tier);
            Assert.True(Vector2.Distance(resSoak.TargetPoint, new Vector2(88.00f, 103.99f)) <= 2.0f,
                $"Target must stand inside assigned party tower: {resSoak.TargetPoint}.");
            Assert.All(sFinalSoak.Hazards.ToArray(), h => Assert.True(
                h.SignedDistance(resSoak.TargetPoint) >= -0.05f,
                $"Soak point {resSoak.TargetPoint} must stay outside all active Wave 3 puddles and tank towers."));
        }
        finally
        {
            TryDeleteTempDir(cacheDir);
        }
    }
}
