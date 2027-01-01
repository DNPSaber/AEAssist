using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Config;
using AEAssist4.Framework.MemApi;
using AEAssist4.Mechanics;
using AEAssist4.Simulator.Mocks;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Mechanics;

/// <summary>
/// Regression and behavior tests for Anabaseios: The Eleventh Circle Normal (p11nthemis, Territory 1151).
/// Covers three-bucket ownership (all 5 headmarkers, both tethers), zero P11S ID contamination,
/// clean Omen AoEs left to AutoHazardSensor, Dike double tankbuster (218/33252/33253),
/// Upheld Ruling dark (463/192/33210) and light (318/193/33209), Blinding Light spread (33249/466),
/// Styx 4-hit stack (305/33244), Dark Perimeter exact 7y inner radius, and reset hygiene.
/// </summary>
public sealed class P11NThemisMechanicsTests
{
    private const uint TerritoryP11N = 1151u;
    private const uint BossDataId = 0x3EECu;

    private const uint AidUpheldLight = 33209u;
    private const uint AidUpheldDark = 33210u;
    private const uint AidLightburst = 33213u;
    private const uint AidDarkPerimeter = 33214u;
    private const uint AidLightAndDark = 33219u;
    private const uint AidArcaneRevelation = 33220u;
    private const uint AidUnfavorableRulingA = 33221u;
    private const uint AidUnfavorableRulingB = 33222u;
    private const uint AidEmissarysWill = 33223u;
    internal const uint AidStyxCast = 33243u;
    private const uint AidStyxHit = 33244u;
    private const uint AidBlindingLight = 33249u;
    private const uint AidEunomia = 33250u;
    private const uint AidDikeA = 33252u;
    private const uint AidDikeB = 33253u;
    private const uint AidDismissalKbA = 33274u;
    private const uint AidDismissalKbB = 33275u;
    private const uint AidLightburstDelayed = 34547u;
    private const uint AidDarkPerimeterDelayed = 34548u;
    private const uint AidUnfavorableRulingC = 34704u;
    private const uint AidUnfavorableRulingD = 34705u;

    private const uint SidLightBalanced = 3553u;
    private const uint SidDarkBalanced = 3554u;
    private const uint SidLightDiscord = 3555u;
    private const uint SidDarkDiscord = 3556u;

    private static readonly Vector2 WestDarkPuddleXZ = new(88f, 100f);
    private static readonly Vector2 EastLightPuddleXZ = new(112f, 100f);

    // Clean standard-Omen AoEs intentionally left to AutoHazardSensor.
    private const uint AidCleanDivisive = 33205u;
    private const uint AidCleanLightLaser = 33206u;
    private const uint AidCleanDarkLaserA = 33207u;
    private const uint AidCleanDarkLaserB = 33208u;
    private const uint AidCleanEruption = 34598u;

    private const uint IconDike = 218u;
    private const uint IconStyx = 305u;
    private const uint IconUpheldLight = 318u;
    private const uint IconUpheldDark = 463u;
    private const uint IconBlindingLight = 466u;

    private const uint TetherUpheldDark = 192u;
    private const uint TetherUpheldLight = 193u;

    private const ulong MainTankId = 0x10000001UL;
    private const ulong OffTankId = 0x10000002UL;
    private const ulong DpsId = 0x10000003UL;
    private const ulong BossEntityId = 0x40000100UL;
    private const ulong HelperEntityId = 0x40000101UL;

    private static string FindRepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null)
        {
            if (File.Exists(Path.Combine(dir.FullName, "AEAssist4.sln")))
                return dir.FullName;
            dir = dir.Parent;
        }
        throw new DirectoryNotFoundException("AEAssist4.sln not found.");
    }

    private static EncounterScriptLoadResult LoadScript(out string tempDir)
    {
        tempDir = Path.Combine(Path.GetTempPath(), $"ae4_p11n_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempDir);
        var path = Path.Combine(
            FindRepoRoot(), "data", "packs", "_official", "duties", "p11nthemis", "scripts", "P11nthemisEncounterScript.cs");
        var loaded = new EncounterScriptCompiler().CompileFromFiles([path], tempDir);
        Assert.True(loaded.Succeeded, loaded.ErrorSummary);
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
            // Ignore transient cleanup failures.
        }
    }

    private static EntitySnapshot MakeNpc(
        ulong objectId,
        uint dataId,
        Vector3 pos,
        float facing = 0f,
        bool isTargetable = true,
        bool isHostile = true,
        bool isCasting = false,
        uint castActionId = 0u,
        long castRemainingMs = 0L,
        long castTotalMs = 0L,
        Vector3? castLocation = null) => new(
        ObjectId: objectId,
        DataId: dataId,
        Category: isHostile ? CombatEntityCategory.Hostile : CombatEntityCategory.Friendly,
        PositionYalms: pos,
        HitboxRadiusYalms: 1.0f,
        FacingRadians: facing,
        IsMoving: false,
        IsCasting: isCasting,
        CastActionId: isCasting ? castActionId : null,
        CastRemainingMs: isCasting ? castRemainingMs : null,
        IsTargetable: isTargetable,
        IsHostile: isHostile,
        IsDead: false,
        InCombat: isHostile,
        CurrentHp: 1_000_000u,
        MaxHp: 1_000_000u,
        CurrentMp: 0u,
        MaxMp: 0u,
        CurrentTargetObjectId: null)
    {
        ObjectKind = EntityObjectKind.BattleNpc,
        CastLocation = castLocation,
        CastTotalMs = isCasting ? castTotalMs : null
    };

    private static PartyMemberSnapshot MakeMember(byte slot, ulong id, JobId job, JobRole role, Vector3 pos) =>
        new(slot, id, job, 90, 100_000u, 100_000u, 10_000u, 10_000u, false)
        {
            Role = role,
            PositionYalms = pos
        };

    private static float Step(
        EncounterModule module,
        EncounterWorldTracker tracker,
        EncounterMechanicSink sink,
        long nowMs,
        ref ulong frameIdx,
        ulong selfId,
        JobId selfJob,
        JobRole selfRole,
        Vector2 selfXZ,
        EntitySnapshot[] entities,
        PartyMemberSnapshot[] party,
        CombatEvent[] events)
    {
        var frame = new CombatFrame
        {
            Header = new CombatFrameHeader(nowMs, TerritoryP11N, frameIdx++),
            Player = new PlayerSnapshot(
                selfId, selfJob, 90, new Vector3(selfXZ.X, 0f, selfXZ.Y), 0f,
                100_000u, 100_000u, 10_000u, 10_000u,
                false, false, null, null, false, true, BossEntityId)
            { Role = selfRole },
            Entities = entities,
            Party = party,
            Statuses = Array.Empty<StatusSnapshot>(),
            Events = new CombatEventBatch(
                Math.Max(0L, nowMs - 16L), nowMs, new EventLoss(EventLossKind.Complete, null), events)
        };
        var world = tracker.ProcessFrame(in frame, activeModule: module);
        sink.BeginFrame(world.NowSec);
        module.Update(in world);
        module.Emit(in world, sink);
        return world.NowSec;
    }

    [Fact]
    public void OwnershipBucketsCoverAllMarkersAndTethersWithoutP11sOrOverSwallowing()
    {
        using var loaded = LoadScript(out var tempDir);
        try
        {
            var module = (EncounterModule)loaded.Script!;
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            ulong frameIdx = 1UL;

            var boss = MakeNpc(BossEntityId, BossDataId, new Vector3(100f, 0f, 100f));
            var party = new PartyMemberSnapshot[] { MakeMember(0, DpsId, JobId.Samurai, JobRole.MeleeDps, new Vector3(100f, 0f, 105f)) };
            Step(module, tracker, sink, 10_000L, ref frameIdx, DpsId, JobId.Samurai, JobRole.MeleeDps, new Vector2(100f, 105f), new EntitySnapshot[] { boss }, party, Array.Empty<CombatEvent>());

            var ownedActions = sink.EngineOwnedActionIds.ToArray();
            var ownedIcons = sink.EngineOwnedHeadmarkerIds.ToArray();
            var ownedTethers = sink.EngineOwnedTetherIds.ToArray();

            uint[] requiredActions =
            [
                AidUpheldLight, AidUpheldDark, AidLightburst, AidDarkPerimeter,
                AidEmissarysWill, AidStyxCast, AidStyxHit, AidBlindingLight, AidEunomia,
                AidDikeA, AidDikeB, AidDismissalKbA, AidDismissalKbB,
                AidLightburstDelayed, AidDarkPerimeterDelayed
            ];
            foreach (var aid in requiredActions)
                Assert.Contains(aid, ownedActions);

            uint[] cleanSensorActions = [AidCleanDivisive, AidCleanLightLaser, AidCleanDarkLaserA, AidCleanDarkLaserB, AidCleanEruption];
            foreach (var aid in cleanSensorActions)
                Assert.DoesNotContain(aid, ownedActions);

            uint[] p11sForbiddenActions = [33258u, 33259u, 33270u, 33271u, 33316u, 33317u, 33322u, 34696u, 34697u];
            foreach (var aid in p11sForbiddenActions)
                Assert.DoesNotContain(aid, ownedActions);

            Assert.Contains(IconDike, ownedIcons);
            Assert.Contains(IconStyx, ownedIcons);
            Assert.Contains(IconUpheldLight, ownedIcons);
            Assert.Contains(IconUpheldDark, ownedIcons);
            Assert.Contains(IconBlindingLight, ownedIcons);

            Assert.Contains(TetherUpheldDark, ownedTethers);
            Assert.Contains(TetherUpheldLight, ownedTethers);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void UpheldRulingDarkAndLightEmitCorrectRoleSemanticsAndClearOnHelperEventCast()
    {
        using var loaded = LoadScript(out var tempDir);
        try
        {
            var module = (EncounterModule)loaded.Script!;
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            ulong frameIdx = 1UL;

            var mtPos = new Vector3(100f, 0f, 92f);
            var otPos = new Vector3(104f, 0f, 96f);
            var dpsPos = new Vector3(100f, 0f, 108f);
            var boss = MakeNpc(BossEntityId, BossDataId, new Vector3(100f, 0f, 100f));
            var party = new PartyMemberSnapshot[]
            {
                MakeMember(0, MainTankId, JobId.Paladin, JobRole.Tank, mtPos),
                MakeMember(1, OffTankId, JobId.Warrior, JobRole.Tank, otPos),
                MakeMember(2, DpsId, JobId.Samurai, JobRole.MeleeDps, dpsPos)
            };

            // Upheld Ruling Dark (Icon 463 + Tether 192): off-tank stacks at 10.4f, DPS avoids 13f circle.
            Step(module, tracker, sink, 10_000L, ref frameIdx, OffTankId, JobId.Warrior, JobRole.Tank, new Vector2(otPos.X, otPos.Z), new EntitySnapshot[] { boss }, party,
            [
                new CombatEvent(CombatEventKind.Headmarker, MainTankId, IconUpheldDark, 10_000L, 4, 1UL, TargetObjectId: MainTankId),
                new CombatEvent(CombatEventKind.Tether, BossEntityId, TetherUpheldDark, 10_000L, 4, 2UL, TargetObjectId: MainTankId)
            ]);
            Assert.True(sink.HasGoal);
            Assert.Equal(GoalKind.SoakDisk, sink.Goal.Kind);
            Assert.Equal(10.4f, sink.Goal.MaxRangeYalms, 2);
            Assert.Contains(MainTankId, sink.LiveTankBusterTargetIds.ToArray());

            Step(module, tracker, sink, 10_500L, ref frameIdx, DpsId, JobId.Samurai, JobRole.MeleeDps, new Vector2(dpsPos.X, dpsPos.Z), new EntitySnapshot[] { boss }, party, Array.Empty<CombatEvent>());
            Assert.Equal(1, sink.Hazards.Length);
            Assert.Equal(HazardKind.Circle, sink.Hazards[0].Kind);
            Assert.Equal(13f, sink.Hazards[0].Param1, 2);
            Assert.Equal(AidUpheldDark, sink.HazardMeta[0].ActionId);
            Assert.True(sink.Hazards[0].StartSec >= sink.Hazards[0].EndSec - 0.5f);

            // Helper casts 33210 -> clears immediately.
            Step(module, tracker, sink, 16_300L, ref frameIdx, DpsId, JobId.Samurai, JobRole.MeleeDps, new Vector2(dpsPos.X, dpsPos.Z), new EntitySnapshot[] { boss }, party,
            [
                new CombatEvent(CombatEventKind.ActionEffect, HelperEntityId, AidUpheldDark, 16_250L, 3, 3UL, TargetObjectId: MainTankId)
            ]);
            Assert.True(sink.Hazards.IsEmpty);
            Assert.DoesNotContain(MainTankId, sink.LiveTankBusterTargetIds.ToArray());

            // Upheld Ruling Light (Icon 318 + Tether 193): party stack at 4.8f, clears on 33209.
            Step(module, tracker, sink, 20_000L, ref frameIdx, MainTankId, JobId.Paladin, JobRole.Tank, new Vector2(mtPos.X, mtPos.Z), new EntitySnapshot[] { boss }, party,
            [
                new CombatEvent(CombatEventKind.Headmarker, DpsId, IconUpheldLight, 20_000L, 4, 4UL, TargetObjectId: DpsId),
                new CombatEvent(CombatEventKind.Tether, BossEntityId, TetherUpheldLight, 20_000L, 4, 5UL, TargetObjectId: DpsId)
            ]);
            Assert.True(sink.HasGoal);
            Assert.Equal(4.8f, sink.Goal.MaxRangeYalms, 2);
            Step(module, tracker, sink, 26_200L, ref frameIdx, MainTankId, JobId.Paladin, JobRole.Tank, new Vector2(mtPos.X, mtPos.Z), new EntitySnapshot[] { boss }, party,
            [
                new CombatEvent(CombatEventKind.ActionEffect, HelperEntityId, AidUpheldLight, 26_180L, 3, 6UL, TargetObjectId: DpsId)
            ]);
            Assert.False(sink.HasGoal);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void DikeDoubleTankbusterAndDarkPerimeterAndBlindingLightAndStyxWorkCleanly()
    {
        using var loaded = LoadScript(out var tempDir);
        try
        {
            var module = (EncounterModule)loaded.Script!;
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            ulong frameIdx = 1UL;

            var bossPos = new Vector3(100f, 0f, 100f);
            var boss = MakeNpc(BossEntityId, BossDataId, bossPos);
            var party = new PartyMemberSnapshot[]
            {
                MakeMember(0, MainTankId, JobId.Paladin, JobRole.Tank, new Vector3(100f, 0f, 92f)),
                MakeMember(1, OffTankId, JobId.Warrior, JobRole.Tank, new Vector3(104f, 0f, 96f)),
                MakeMember(2, DpsId, JobId.Samurai, JobRole.MeleeDps, new Vector3(100f, 0f, 108f))
            };

            // Dike double tankbuster (Icon 218 + 33252/33253).
            Step(module, tracker, sink, 10_000L, ref frameIdx, MainTankId, JobId.Paladin, JobRole.Tank, new Vector2(100f, 92f), new EntitySnapshot[] { boss }, party,
            [
                new CombatEvent(CombatEventKind.Headmarker, MainTankId, IconDike, 10_000L, 4, 1UL, TargetObjectId: MainTankId),
                new CombatEvent(CombatEventKind.Headmarker, OffTankId, IconDike, 10_000L, 4, 2UL, TargetObjectId: OffTankId),
                new CombatEvent(CombatEventKind.CastStarted, BossEntityId, AidDikeA, 10_000L, 3, 3UL, TargetObjectId: OffTankId),
                new CombatEvent(CombatEventKind.CastStarted, BossEntityId, AidDikeB, 10_000L, 3, 4UL, TargetObjectId: MainTankId)
            ]);
            var liveTbs = sink.LiveTankBusterTargetIds.ToArray();
            Assert.Contains(MainTankId, liveTbs);
            Assert.Contains(OffTankId, liveTbs);
            Assert.True(sink.Hazards.IsEmpty);

            Step(module, tracker, sink, 15_300L, ref frameIdx, MainTankId, JobId.Paladin, JobRole.Tank, new Vector2(100f, 92f), new EntitySnapshot[] { boss }, party,
            [
                new CombatEvent(CombatEventKind.CastFinished, BossEntityId, AidDikeA, 15_200L, 3, 5UL, TargetObjectId: OffTankId),
                new CombatEvent(CombatEventKind.CastFinished, BossEntityId, AidDikeB, 15_200L, 3, 6UL, TargetObjectId: MainTankId)
            ]);
            Assert.Empty(sink.LiveTankBusterTargetIds.ToArray());

            // Dark Perimeter (33214) uses exact 7y inner radius (m0830_donut50_7_dark_01k1).
            var helper = MakeNpc(HelperEntityId, BossDataId, bossPos, isTargetable: false, isCasting: true, castActionId: AidDarkPerimeter, castRemainingMs: 6000L, castTotalMs: 6000L, castLocation: bossPos);
            Step(module, tracker, sink, 20_000L, ref frameIdx, DpsId, JobId.Samurai, JobRole.MeleeDps, new Vector2(100f, 105f), new EntitySnapshot[] { boss, helper }, party,
            [
                new CombatEvent(CombatEventKind.CastStarted, HelperEntityId, AidDarkPerimeter, 20_000L, 3, 7UL, TargetObjectId: HelperEntityId) { EffectPositionYalms = bossPos }
            ]);
            Assert.Equal(1, sink.Hazards.Length);
            Assert.Equal(HazardKind.Donut, sink.Hazards[0].Kind);
            Assert.Equal(50f, sink.Hazards[0].Param1, 2);
            Assert.Equal(7f, sink.Hazards[0].Param2, 2);

            Step(module, tracker, sink, 26_100L, ref frameIdx, DpsId, JobId.Samurai, JobRole.MeleeDps, new Vector2(100f, 105f), new EntitySnapshot[] { boss }, party,
            [
                new CombatEvent(CombatEventKind.CastFinished, HelperEntityId, AidDarkPerimeter, 26_000L, 3, 8UL, TargetObjectId: HelperEntityId)
            ]);
            Assert.True(sink.Hazards.IsEmpty);

            // Blinding Light spread (33249 + Icon 466): clears on CastFinished (6.0f + 0.5f player hitbox = 6.5f).
            var helperSpread = MakeNpc(HelperEntityId, BossDataId, bossPos, isTargetable: false, isCasting: true, castActionId: AidBlindingLight, castRemainingMs: 5200L, castTotalMs: 5200L);
            Step(module, tracker, sink, 30_000L, ref frameIdx, MainTankId, JobId.Paladin, JobRole.Tank, new Vector2(100f, 92f), new EntitySnapshot[] { boss, helperSpread }, party,
            [
                new CombatEvent(CombatEventKind.Headmarker, DpsId, IconBlindingLight, 30_000L, 4, 9UL, TargetObjectId: DpsId),
                new CombatEvent(CombatEventKind.CastStarted, HelperEntityId, AidBlindingLight, 30_000L, 3, 10UL, TargetObjectId: DpsId)
            ]);
            Assert.Equal(1, sink.Hazards.Length);
            Assert.Equal(6.5f, sink.Hazards[0].Param1, 2);
            Assert.Equal(AidBlindingLight, sink.HazardMeta[0].ActionId);
            Step(module, tracker, sink, 35_300L, ref frameIdx, MainTankId, JobId.Paladin, JobRole.Tank, new Vector2(100f, 92f), new EntitySnapshot[] { boss }, party,
            [
                new CombatEvent(CombatEventKind.CastFinished, HelperEntityId, AidBlindingLight, 35_200L, 3, 11UL, TargetObjectId: DpsId)
            ]);
            Assert.True(sink.Hazards.IsEmpty);

            // Styx (Icon 305 + 4 hits of 33244): stays active through 3 hits, clears on 4th.
            Step(module, tracker, sink, 40_000L, ref frameIdx, MainTankId, JobId.Paladin, JobRole.Tank, new Vector2(100f, 92f), new EntitySnapshot[] { boss }, party,
            [
                new CombatEvent(CombatEventKind.Headmarker, DpsId, IconStyx, 40_000L, 4, 12UL, TargetObjectId: DpsId)
            ]);
            Assert.True(sink.HasGoal);
            for (var hit = 0; hit < 3; hit++)
            {
                Step(module, tracker, sink, 46_200L + (hit * 1100L), ref frameIdx, MainTankId, JobId.Paladin, JobRole.Tank, new Vector2(100f, 92f), new EntitySnapshot[] { boss }, party,
                [
                    new CombatEvent(CombatEventKind.ActionEffect, BossEntityId, AidStyxHit, 46_150L + (hit * 1100L), 3, (ulong)(13 + hit), TargetObjectId: DpsId)
                ]);
                Assert.True(sink.HasGoal);
            }
            Step(module, tracker, sink, 49_500L, ref frameIdx, MainTankId, JobId.Paladin, JobRole.Tank, new Vector2(100f, 92f), new EntitySnapshot[] { boss }, party,
            [
                new CombatEvent(CombatEventKind.ActionEffect, BossEntityId, AidStyxHit, 49_450L, 3, 16UL, TargetObjectId: DpsId)
            ]);
            Assert.False(sink.HasGoal);

            module.ResetRun();
            Assert.Empty(sink.LiveTankBusterTargetIds.ToArray());
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void LightAndDarkDiscord_EmitsOppositePuddleInvertedSafeZone_AndSolvesDonutKnockbackIntersection()
    {
        using var loaded = LoadScript(out var tempDir);
        try
        {
            var module = (EncounterModule)loaded.Script!;
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            ulong frameIdx = 1UL;
            ulong seq = 1UL;

            var bossPos = new Vector3(100f, 0f, 100f);
            var boss = MakeNpc(BossEntityId, BossDataId, bossPos);
            var party = new PartyMemberSnapshot[]
            {
                MakeMember(0, DpsId, JobId.Machinist, JobRole.RangedDps, new Vector3(119.58f, 0f, 102.55f))
            };

            // 1. Light's Discord (3555) -> west dark puddle (88, 100), r=8, inverted + continuous avoidance.
            var startPos = new Vector2(119.58f, 102.55f);
            var nowSec = Step(module, tracker, sink, 152_180L, ref frameIdx, DpsId, JobId.Machinist, JobRole.RangedDps, startPos, [boss], party,
            [
                new CombatEvent(CombatEventKind.StatusApplied, 0UL, SidLightDiscord, 152_180L, 4, seq++, TargetObjectId: DpsId)
            ]);
            Assert.Equal(1, sink.Hazards.Length);
            Assert.Equal(HazardKind.Circle, sink.Hazards[0].Kind);
            Assert.Equal(WestDarkPuddleXZ, sink.Hazards[0].Origin);
            Assert.Equal(8.0f, sink.Hazards[0].Param1, 2);
            Assert.True(sink.Hazards[0].IsInvertedSafeZone);
            Assert.True(sink.Hazards[0].IsContinuousAvoidance);
            Assert.Equal(AidUnfavorableRulingA, sink.HazardMeta[0].ActionId);

            // Real log coordinate scenario A: player at (119.58, 102.55) walks into west dark puddle without Unavoidable.
            var arena = ArenaBounds.CreateCircle(new Vector2(100f, 100f), 20f);
            var domain = WalkableDomain.FromArena(arena);
            var solver = new HybridAvoidanceSolver();
            var ws = new SolverWorkspace();
            var cfg = SolverConfig.Default;
            var playerA = SolverPlayerState.Standing(startPos, 6.0f);
            var resA = solver.Solve(ws, in domain, sink.Hazards, GoalSpec.None(), in playerA, nowSec, in cfg);
            Assert.True(resA.PlanNeedsMove);
            Assert.NotEqual(SolveTier.Unavoidable, resA.Tier);
            Assert.True(Vector2.Distance(resA.TargetPoint, WestDarkPuddleXZ) <= 7.75f,
                $"Expected target inside west dark puddle, got {resA.TargetPoint} (dist={Vector2.Distance(resA.TargetPoint, WestDarkPuddleXZ):F2}).");

            // Transition Discord (3555 removed) -> Balanced (3553 applied) on same frame stays continuously active.
            Step(module, tracker, sink, 154_930L, ref frameIdx, DpsId, JobId.Machinist, JobRole.RangedDps, new Vector2(93.01f, 104.65f), [boss], party,
            [
                new CombatEvent(CombatEventKind.StatusApplied, 0UL, SidLightBalanced, 154_930L, 4, seq++, TargetObjectId: DpsId),
                new CombatEvent(CombatEventKind.StatusRemoved, 0UL, SidLightDiscord, 154_930L, 4, seq++, TargetObjectId: DpsId)
            ]);
            Assert.Equal(1, sink.Hazards.Length);
            Assert.Equal(WestDarkPuddleXZ, sink.Hazards[0].Origin);
            Assert.True(sink.Hazards[0].IsInvertedSafeZone);

            // Real log coordinate scenario B: West dark puddle + Outer Dark donut (34548, r=7..50) + Dismissal Ruling KB (33275, 11y).
            var helperDonut = MakeNpc(HelperEntityId, BossDataId, bossPos, isTargetable: false, isCasting: true, castActionId: AidDarkPerimeterDelayed, castRemainingMs: 9200L, castTotalMs: 9200L, castLocation: bossPos);
            var helperKb = MakeNpc(HelperEntityId + 1UL, BossDataId, bossPos, isTargetable: false, isCasting: true, castActionId: AidDismissalKbB, castRemainingMs: 5700L, castTotalMs: 5700L, castLocation: bossPos);
            var tB = Step(module, tracker, sink, 158_400L, ref frameIdx, DpsId, JobId.Machinist, JobRole.RangedDps, new Vector2(94.16f, 99.52f), [boss, helperDonut, helperKb], party,
            [
                new CombatEvent(CombatEventKind.CastStarted, HelperEntityId, AidDarkPerimeterDelayed, 158_400L, 3, seq++, TargetObjectId: HelperEntityId) { EffectPositionYalms = bossPos },
                new CombatEvent(CombatEventKind.CastStarted, HelperEntityId + 1UL, AidDismissalKbB, 158_400L, 3, seq++, TargetObjectId: HelperEntityId + 1UL) { EffectPositionYalms = bossPos }
            ]);
            Assert.True(sink.Knockbacks.Length == 1);
            var kbPrim = sink.Knockbacks[0].ToKnockbackPreImage().ToHazardPrimitive(in arena, id: 0x4B42_0000u);
            var combined = new HazardPrimitive[sink.Hazards.Length + 1];
            sink.Hazards.CopyTo(combined);
            combined[^1] = kbPrim;
            var playerB = SolverPlayerState.Standing(new Vector2(94.16f, 99.52f), 6.0f);
            var resB = solver.Solve(ws, in domain, combined, GoalSpec.None(), in playerB, tB, in cfg);
            Assert.NotEqual(SolveTier.Unavoidable, resB.Tier);
            Assert.True(Vector2.Distance(resB.TargetPoint, WestDarkPuddleXZ) <= 7.75f,
                $"Expected target inside west dark puddle, got {resB.TargetPoint}.");
            Assert.True(Vector2.Distance(resB.TargetPoint, new Vector2(100f, 100f)) <= 6.75f,
                $"Expected target inside donut inner hole, got {resB.TargetPoint}.");
            var kbLandingB = sink.Knockbacks[0].ToKnockbackPreImage().ComputeLandingPoint(resB.TargetPoint);
            Assert.True(Vector2.Distance(kbLandingB, new Vector2(100f, 100f)) <= 19.5f,
                $"Expected knockback landing inside arena, got {kbLandingB} (r={Vector2.Distance(kbLandingB, new Vector2(100f, 100f)):F2}).");

            // Emissary's Will (33223) clears active puddle.
            Step(module, tracker, sink, 174_000L, ref frameIdx, DpsId, JobId.Machinist, JobRole.RangedDps, new Vector2(94.16f, 99.52f), [boss], party,
            [
                new CombatEvent(CombatEventKind.ActionEffect, BossEntityId, AidEmissarysWill, 174_000L, 3, seq++, TargetObjectId: DpsId)
            ]);
            Assert.True(sink.Hazards.IsEmpty);

            // 2. Dark's Discord (3556) -> east light puddle (112, 100), r=8, ActionId=33222.
            Step(module, tracker, sink, 243_080L, ref frameIdx, DpsId, JobId.Machinist, JobRole.RangedDps, new Vector2(93.55f, 94.19f), [boss], party,
            [
                new CombatEvent(CombatEventKind.StatusApplied, 0UL, SidDarkDiscord, 243_080L, 4, seq++, TargetObjectId: DpsId)
            ]);
            Assert.Equal(1, sink.Hazards.Length);
            Assert.Equal(EastLightPuddleXZ, sink.Hazards[0].Origin);
            Assert.Equal(8.0f, sink.Hazards[0].Param1, 2);
            Assert.True(sink.Hazards[0].IsInvertedSafeZone);
            Assert.Equal(AidUnfavorableRulingB, sink.HazardMeta[0].ActionId);

            // Dark Balanced (3554) persists, MapEffect close state (0x00080004) clears.
            Step(module, tracker, sink, 250_800L, ref frameIdx, DpsId, JobId.Machinist, JobRole.RangedDps, new Vector2(105.53f, 98.81f), [boss], party,
            [
                new CombatEvent(CombatEventKind.StatusApplied, 0UL, SidDarkBalanced, 250_800L, 4, seq++, TargetObjectId: DpsId),
                new CombatEvent(CombatEventKind.StatusRemoved, 0UL, SidDarkDiscord, 250_800L, 4, seq++, TargetObjectId: DpsId)
            ]);
            Assert.Equal(1, sink.Hazards.Length);
            Assert.Equal(EastLightPuddleXZ, sink.Hazards[0].Origin);

            Step(module, tracker, sink, 281_430L, ref frameIdx, DpsId, JobId.Machinist, JobRole.RangedDps, new Vector2(105.53f, 98.81f), [boss], party,
            [
                new CombatEvent(CombatEventKind.MapEffect, 0UL, 0x00080004u, 281_430L, 0, seq++, AuxiliaryValue: 1u)
            ]);
            Assert.True(sink.Hazards.IsEmpty);

            // Re-apply and verify ownership buckets + ResetRun.
            Step(module, tracker, sink, 290_000L, ref frameIdx, DpsId, JobId.Machinist, JobRole.RangedDps, new Vector2(105.53f, 98.81f), [boss], party,
            [
                new CombatEvent(CombatEventKind.StatusApplied, 0UL, SidDarkDiscord, 290_000L, 4, seq++, TargetObjectId: DpsId)
            ]);
            var owned = sink.EngineOwnedActionIds.ToArray();
            Assert.Contains(AidLightAndDark, owned);
            Assert.Contains(AidArcaneRevelation, owned);
            Assert.Contains(AidUnfavorableRulingA, owned);
            Assert.Contains(AidUnfavorableRulingB, owned);
            Assert.Contains(AidUnfavorableRulingC, owned);
            Assert.Contains(AidUnfavorableRulingD, owned);

            module.ResetRun();
            Step(module, tracker, sink, 291_000L, ref frameIdx, DpsId, JobId.Machinist, JobRole.RangedDps, new Vector2(105.53f, 98.81f), [boss], party, Array.Empty<CombatEvent>());
            Assert.True(sink.Hazards.IsEmpty);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void PostCastKnockbackHold_PreventsPrematureOutwardRun_AndReleasesOnDisplacementOrCancel()
    {
        var config = new Configuration();
        config.Mechanics.Enabled = true;
        config.Mechanics.ControlMovement = true;
        config.Mechanics.AsyncSolverEnabled = false;

        var data = new MockMemApiData();
        // LightburstDelayed (34547): CastType=2 Circle, ER=13y.
        data.SetActionGeometry(AidLightburstDelayed, new ActionGeometryInfo(CastType: 2, EffectRange: 13, XAxisModifier: 0, TargetArea: false));

        using var host = new EncounterHost(config);
        var pipeline = new EncounterPerceptionPipeline(config, host, new AutoHazardSensor(data));
        var builder = new CombatObjectiveBuilder(config, host);

        var arena = ArenaBounds.CreateCircle(new Vector2(100f, 100f), 20f);
        var domain = WalkableDomain.FromArena(arena);
        var bossPos = new Vector3(100f, 0f, 100f);
        const ulong kbCasterId = 0x4000_0202UL;
        const ulong lightCasterId = 0x4000_0201UL;
        var waitPos = new Vector2(106.32f, 101.18f); // r=6.43y, real log position at t=120.01s..123.01s.
        const ulong runtimeSessionId = 1UL;
        ulong seq = 1UL;

        CombatObjectiveFrameOutput StepObjective(
            long nowMs,
            Vector2 playerPos,
            bool emitLiveKb,
            float kbEndSec,
            bool hasLightburst,
            float lightRemMs,
            bool hasImmunityBuff,
            CombatEvent[] events,
            uint kbActionId = AidDismissalKbA)
        {
            var nowSec = nowMs / 1000f;
            var entities = hasLightburst
                ? new EntitySnapshot[]
                {
                    MakeNpc(BossEntityId, BossDataId, bossPos),
                    MakeNpc(lightCasterId, 9020u, bossPos, isTargetable: false, isCasting: true, castActionId: AidLightburstDelayed, castRemainingMs: (long)lightRemMs, castTotalMs: 9200L, castLocation: bossPos)
                }
                : [MakeNpc(BossEntityId, BossDataId, bossPos)];
            var statuses = hasImmunityBuff
                ? new StatusSnapshot[] { new(DpsId, 1209u, DpsId, 4500L, 1) }
                : Array.Empty<StatusSnapshot>();
            var frame = new CombatFrame
            {
                Header = new CombatFrameHeader(nowMs, TerritoryP11N, runtimeSessionId),
                Encounter = new EncounterSnapshot { TerritoryId = TerritoryP11N, InCombat = true },
                Player = new PlayerSnapshot(
                    DpsId, JobId.Machinist, 90, new Vector3(playerPos.X, 0f, playerPos.Y), 0f,
                    85_818u, 85_818u, 10_000u, 10_000u,
                    false, false, null, null, false, true, BossEntityId)
                { Role = JobRole.RangedDps },
                Entities = entities,
                Party = new PartyMemberSnapshot[] { MakeMember(0, DpsId, JobId.Machinist, JobRole.RangedDps, new Vector3(playerPos.X, 0f, playerPos.Y)) },
                Statuses = statuses,
                Events = new CombatEventBatch(Math.Max(0L, nowMs - 16L), nowMs, new EventLoss(EventLossKind.Complete, null), events)
            };
            var perception = pipeline.EnsurePerceivedForFrame(in frame) with
            {
                NowMs = nowMs,
                NowSec = nowSec,
                InCombat = true,
                ControlMovement = true,
                PlayerPos3D = new Vector3(playerPos.X, 0f, playerPos.Y),
                PlayerXZ = playerPos,
                Arena = arena,
                Domain = domain,
                HasAntiKnockbackImmunity = hasImmunityBuff,
                AntiKnockbackRemainingSec = hasImmunityBuff ? 4.5f : 0f
            };
            if (emitLiveKb)
            {
                pipeline.Sink.SubmitKinematicsOverride(new KinematicsSpec
                {
                    Kind = KinematicsKind.Knockback,
                    ActionId = kbActionId,
                    SourceEntityId = kbCasterId,
                    OriginXZ = new Vector2(100f, 100f),
                    DistanceYalms = 11f,
                    StartSec = nowSec - 3f,
                    EndSec = kbEndSec,
                    IsRadial = true,
                    ImmuneCanNegate = true,
                    TargetPartyMask = PartyBitMask.All8
                });
            }
            // Note: passing combatRoutineEnabled=false simulates Arm's Length unavailable / on cooldown.
            return builder.Build(in frame, pipeline, in perception, isCombatPaused: false, isCombatStopped: false, combatRoutineEnabled: false, default);
        }

        // 1. Live cast at t=122.90s: KB (33274) ends at 123.01s, Lightburst (34547, r=13y) remains ~3.61s.
        var outLive = StepObjective(122_900L, waitPos, emitLiveKb: true, kbEndSec: 123.01f, hasLightburst: true, lightRemMs: 3610f, hasImmunityBuff: false, []);
        Assert.True(outLive.HasActiveUnexemptLocalKnockback);

        // 2. CastFinished at t=123.03s (sink.Knockbacks empty): Post-Cast Knockback Hold keeps pre-image alive!
        var outHold = StepObjective(123_030L, waitPos, emitLiveKb: false, kbEndSec: 0f, hasLightburst: true, lightRemMs: 3480f, hasImmunityBuff: false,
            [new CombatEvent(CombatEventKind.CastFinished, kbCasterId, AidDismissalKbA, 123_013L, 3, seq++, TargetObjectId: kbCasterId)]);
        Assert.True(outHold.HasActiveUnexemptLocalKnockback, "Expected post-cast knockback hold to stay active after CastFinished.");
        Assert.Contains(builder.ResolvedHazards.ToArray(), h => h.Kind == HazardKind.KnockbackPreImage && MathF.Abs(h.Param1 - 11f) < 0.01f);
        Assert.Equal(AntiKnockbackPlanMode.None, outHold.AntiKnockbackPlan);

        // Solver must hold/wait safely at r=6.43 during post-cast KB delay (final TargetPoint may be the post-KB destination).
        var solver = new HybridAvoidanceSolver();
        var ws = new SolverWorkspace();
        var playerHold = SolverPlayerState.Standing(waitPos, 6.0f);
        var solveHold = solver.Solve(ws, in domain, builder.ResolvedHazards, GoalSpec.None(), in playerHold, 123.03f, SolverConfig.Default);
        Assert.True(solveHold.HasSippWait || !solveHold.PlanNeedsMove,
            $"Expected solver to hold/wait inside safe launch zone during post-cast KB delay, got tier={solveHold.Tier}, hasWait={solveHold.HasSippWait}, nextWp={solveHold.NextWaypoint}, target={solveHold.TargetPoint}.");
        Assert.True(Vector2.Distance(solveHold.NextWaypoint, new Vector2(100f, 100f)) <= 8.5f,
            $"Solver prematurely moved outward during post-cast KB delay: nextWp={solveHold.NextWaypoint} (r={Vector2.Distance(solveHold.NextWaypoint, new Vector2(100f, 100f)):F2}).");
        if (solveHold.HasSippWait)
        {
            Assert.Equal(TrajectoryMoveMode.Wait, ws.RefinedWaypointModes[0]);
            Assert.True(solveHold.WaitDurationSec >= 0.5f, $"Expected wait duration to cover post-cast KB delay, got {solveHold.WaitDurationSec:F2}s.");
        }

        // 3. Server displacement observed at t=123.55s (~25 yps radial push): hold releases immediately so player isn't pulled back into 34547!
        _ = StepObjective(123_500L, waitPos, emitLiveKb: false, kbEndSec: 0f, hasLightburst: true, lightRemMs: 3010f, hasImmunityBuff: false, []);
        var pushedPos = new Vector2(107.60f, 101.42f); // +1.30y in 0.05s = 26 yps radial.
        var outReleased = StepObjective(123_550L, pushedPos, emitLiveKb: false, kbEndSec: 0f, hasLightburst: true, lightRemMs: 2960f, hasImmunityBuff: false, []);
        Assert.False(outReleased.HasActiveUnexemptLocalKnockback, "Expected post-cast KB hold to release immediately upon observed KB displacement.");
        Assert.DoesNotContain(builder.ResolvedHazards.ToArray(), h => h.Kind == HazardKind.KnockbackPreImage);

        var landedPos = new Vector2(117.3f, 102.3f); // r=17.45y, safely outside 34547 circle.
        _ = StepObjective(123_600L, landedPos, emitLiveKb: false, kbEndSec: 0f, hasLightburst: true, lightRemMs: 2910f, hasImmunityBuff: false, []);
        var playerLanded = SolverPlayerState.Standing(landedPos, 6.0f);
        var solveLanded = solver.Solve(ws, in domain, builder.ResolvedHazards, GoalSpec.None(), in playerLanded, 123.60f, SolverConfig.Default);
        Assert.False(solveLanded.PlanNeedsMove, $"Expected player at {landedPos} (outside 34547) not to be pulled back in, got target={solveLanded.TargetPoint}.");

        // 4. Negative A: CastCancelled never enters hold.
        _ = StepObjective(140_000L, waitPos, emitLiveKb: true, kbEndSec: 140.5f, hasLightburst: false, lightRemMs: 0f, hasImmunityBuff: false, [], AidDismissalKbB);
        var outCancel = StepObjective(140_100L, waitPos, emitLiveKb: false, kbEndSec: 0f, hasLightburst: false, lightRemMs: 0f, hasImmunityBuff: false,
            [new CombatEvent(CombatEventKind.CastCancelled, kbCasterId, AidDismissalKbB, 140_090L, 3, seq++, TargetObjectId: kbCasterId)], AidDismissalKbB);
        Assert.False(outCancel.HasActiveUnexemptLocalKnockback);
        Assert.DoesNotContain(builder.ResolvedHazards.ToArray(), h => h.Kind == HazardKind.KnockbackPreImage);

        // 5. Negative B: Observed Arm's Length immunity (1209) never enters hold.
        _ = StepObjective(150_000L, waitPos, emitLiveKb: true, kbEndSec: 150.1f, hasLightburst: false, lightRemMs: 0f, hasImmunityBuff: true, []);
        var outImmune = StepObjective(150_120L, waitPos, emitLiveKb: false, kbEndSec: 0f, hasLightburst: false, lightRemMs: 0f, hasImmunityBuff: true,
            [new CombatEvent(CombatEventKind.CastFinished, kbCasterId, AidDismissalKbA, 150_100L, 3, seq++, TargetObjectId: kbCasterId)]);
        Assert.False(outImmune.HasActiveUnexemptLocalKnockback);
        Assert.DoesNotContain(builder.ResolvedHazards.ToArray(), h => h.Kind == HazardKind.KnockbackPreImage);

        // 6. Negative C: Hold expires automatically after > 0.85s with no observed displacement.
        _ = StepObjective(160_000L, waitPos, emitLiveKb: true, kbEndSec: 160.1f, hasLightburst: false, lightRemMs: 0f, hasImmunityBuff: false, []);
        var outHoldStart = StepObjective(160_120L, waitPos, emitLiveKb: false, kbEndSec: 0f, hasLightburst: false, lightRemMs: 0f, hasImmunityBuff: false,
            [new CombatEvent(CombatEventKind.CastFinished, kbCasterId, AidDismissalKbA, 160_100L, 3, seq++, TargetObjectId: kbCasterId)]);
        Assert.True(outHoldStart.HasActiveUnexemptLocalKnockback);
        var outExpired = StepObjective(161_050L, waitPos, emitLiveKb: false, kbEndSec: 0f, hasLightburst: false, lightRemMs: 0f, hasImmunityBuff: false, []);
        Assert.False(outExpired.HasActiveUnexemptLocalKnockback);
        Assert.DoesNotContain(builder.ResolvedHazards.ToArray(), h => h.Kind == HazardKind.KnockbackPreImage);
    }
}
