using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;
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
}
