using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Mechanics;

/// <summary>
/// Regression and behavior tests for AAC Cruiserweight M4 Normal (m08nhowlingblade, Territory 1262).
/// Covers three-bucket ownership, headmarker alignment (62/93/316/376/598), Towerfall (43315 no-Omen 30x6y),
/// Tracking Tremors 5-hit stack (316/42211), Great Divide shared linear TB (598/41869), and leaving Omen 5 cones on AutoHazardSensor.
/// </summary>
public sealed class M08NHowlingBladeMechanicsTests
{
    private const uint TerritoryM8N = 1262u;
    private const uint BossDataId = 0x4722u; // 18210 Howling Blade (Normal)
    private const uint HelperDataId = 18505u;

    private const uint AidGreatDivide = 41869u;
    private const uint AidAeroSpread = 41858u;
    private const uint AidHeavensearthA = 41859u;
    private const uint AidHeavensearthB = 41866u;
    private const uint AidTrackingTremorsShell = 42210u;
    private const uint AidTrackingTremorsHit = 42211u;
    private const uint AidTowerfall = 43315u;
    private const uint AidRavenousSaberMain = 41855u;
    private const uint AidRavenousSaberEnd = 43516u;

    // Omen 5 120-degree cones intentionally left to AutoHazardSensor.
    private const uint AidWolvesReignConeA = 42928u;
    private const uint AidWolvesReignConeB = 43386u;

    private const uint IconHeavensearthB = 62u;
    private const uint IconHeavensearthA = 93u;
    private const uint IconTrackingTremors = 316u;
    private const uint IconAeroSpread = 376u;
    private const uint IconGreatDivideTb = 598u;

    private const ulong LocalPlayerId = 268541932UL;
    private const ulong AllyId = 268541933UL;
    private const ulong BossEntityId = 1073753235UL;
    private const ulong HelperId = 1073753255UL;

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

    private static EncounterScriptLoadResult LoadM8NScript(out string tempCacheDir)
    {
        tempCacheDir = Path.Combine(Path.GetTempPath(), $"ae4_m08n_test_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempCacheDir);
        var scriptPath = Path.Combine(
            FindRepoRoot(), "data", "packs", "_official", "duties", "m08nhowlingblade", "scripts", "M08nhowlingbladeEncounterScript.cs");
        var compiler = new EncounterScriptCompiler();
        var loaded = compiler.CompileFromFiles([scriptPath], tempCacheDir);
        Assert.True(loaded.Succeeded, $"m08nhowlingblade script compile failed: {loaded.ErrorSummary}");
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

    private static PlayerSnapshot MakePlayer(Vector2 posXZ, JobRole role = JobRole.Tank) => new(
        ObjectId: LocalPlayerId,
        JobId: role == JobRole.Tank ? JobId.Paladin : JobId.Monk,
        Level: 100,
        PositionYalms: new Vector3(posXZ.X, 0f, posXZ.Y),
        FacingRadians: 0f,
        CurrentHp: 200_000u,
        MaxHp: 200_000u,
        CurrentMp: 10_000u,
        MaxMp: 10_000u,
        IsMoving: false,
        IsCasting: false,
        CastActionId: null,
        CastRemainingMs: null,
        IsDead: false,
        InCombat: true,
        CurrentTargetObjectId: BossEntityId)
    {
        Role = role
    };

    private static EntitySnapshot MakeNpc(
        ulong objectId,
        uint dataId,
        Vector3 pos,
        CombatEntityCategory category = CombatEntityCategory.Friendly,
        bool isTargetable = false,
        bool isHostile = false,
        float hitboxRadius = 0.5f,
        bool isCasting = false,
        uint castActionId = 0u,
        long castRemainingMs = 0L,
        long castTotalMs = 0L,
        Vector3? castLocation = null,
        float facingRad = 0f) => new(
        ObjectId: objectId,
        DataId: dataId,
        Category: category,
        PositionYalms: pos,
        HitboxRadiusYalms: hitboxRadius,
        FacingRadians: facingRad,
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
        ObjectKind = category == CombatEntityCategory.PartyMember ? EntityObjectKind.Player : EntityObjectKind.BattleNpc,
        CastLocation = castLocation,
        CastTotalMs = isCasting ? castTotalMs : null
    };

    private static float Step(
        EncounterModule module,
        EncounterWorldTracker tracker,
        EncounterMechanicSink sink,
        long nowMs,
        ref ulong frameIndex,
        Vector2 playerXZ,
        EntitySnapshot[] entities,
        CombatEvent[] events,
        PartyMemberSnapshot[]? party = null,
        JobRole playerRole = JobRole.Tank)
    {
        var frame = new CombatFrame
        {
            Header = new CombatFrameHeader(nowMs, TerritoryM8N, frameIndex++),
            Player = MakePlayer(playerXZ, playerRole),
            Entities = entities,
            Party = party ?? new PartyMemberSnapshot[]
            {
                new(0, LocalPlayerId, playerRole == JobRole.Tank ? JobId.Paladin : JobId.Monk, 100, 200_000u, 200_000u, 10_000u, 10_000u, false)
                {
                    Role = playerRole,
                    PositionYalms = new Vector3(playerXZ.X, 0f, playerXZ.Y)
                }
            },
            Statuses = Array.Empty<StatusSnapshot>(),
            Events = new CombatEventBatch(Math.Max(0L, nowMs - 16L), nowMs, new EventLoss(EventLossKind.Complete, null), events)
        };
        var world = tracker.ProcessFrame(in frame, activeModule: module);
        sink.BeginFrame(world.NowSec);
        module.Update(in world);
        module.Emit(in world, sink);
        return world.NowSec;
    }

    [Fact]
    public void RegisterOwnedIds_CoversAllHeadmarkersAndShells_LeavesOmen5ConesToAutoSensor()
    {
        using var loaded = LoadM8NScript(out var tempDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            var frameIdx = 1UL;

            EntitySnapshot[] entities = new EntitySnapshot[]
            {
                MakeNpc(BossEntityId, BossDataId, new Vector3(100f, 0f, 100f), CombatEntityCategory.Hostile, isTargetable: true, isHostile: true, hitboxRadius: 5f)
            };
            Step(module, tracker, sink, 1_000L, ref frameIdx, new Vector2(100f, 105f), entities, []);

            Assert.Equal(ArenaBoundsKind.Circle, sink.ArenaBounds.Kind);
            Assert.Equal(17f, sink.ArenaBounds.Param1);

            var ownedActions = sink.EngineOwnedActionIds.ToArray();
            var ownedIcons = sink.EngineOwnedHeadmarkerIds.ToArray();

            Assert.Contains(AidGreatDivide, ownedActions);
            Assert.Contains(AidAeroSpread, ownedActions);
            Assert.Contains(AidHeavensearthA, ownedActions);
            Assert.Contains(AidHeavensearthB, ownedActions);
            Assert.Contains(AidTrackingTremorsShell, ownedActions);
            Assert.Contains(AidTrackingTremorsHit, ownedActions);
            Assert.Contains(AidTowerfall, ownedActions);
            Assert.Contains(AidRavenousSaberMain, ownedActions);
            Assert.Contains(AidRavenousSaberEnd, ownedActions);

            Assert.Contains(IconHeavensearthB, ownedIcons);
            Assert.Contains(IconHeavensearthA, ownedIcons);
            Assert.Contains(IconTrackingTremors, ownedIcons);
            Assert.Contains(IconAeroSpread, ownedIcons);
            Assert.Contains(IconGreatDivideTb, ownedIcons);

            // Omen 5 120-degree cones remain owned by AutoHazardSensor.
            Assert.DoesNotContain(AidWolvesReignConeA, ownedActions);
            Assert.DoesNotContain(AidWolvesReignConeB, ownedActions);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void Towerfall_EmitsNoOmen30x6RectWithDelayedSnapshotAndClearsOnFinish()
    {
        using var loaded = LoadM8NScript(out var tempDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            var frameIdx = 1UL;

            var origin = new Vector3(100f, 0f, 85f);
            EntitySnapshot[] casting = new EntitySnapshot[]
            {
                MakeNpc(BossEntityId, BossDataId, new Vector3(100f, 0f, 100f), CombatEntityCategory.Hostile, isTargetable: true, isHostile: true, hitboxRadius: 5f),
                MakeNpc(HelperId, HelperDataId, origin, isCasting: true, castActionId: AidTowerfall, castRemainingMs: 4_100L, castTotalMs: 4_100L, castLocation: origin)
            };
            var t0 = Step(module, tracker, sink, 249_600L, ref frameIdx, new Vector2(110f, 100f), casting,
                [new CombatEvent(CombatEventKind.CastStarted, HelperId, AidTowerfall, 249_600L, 3, 1UL)]);

            Assert.Equal(1, sink.Hazards.Length);
            Assert.Equal(HazardKind.Rect, sink.Hazards[0].Kind);
            Assert.Equal(AidTowerfall, sink.HazardMeta[0].ActionId);
            Assert.True(sink.Hazards[0].StartSec >= sink.Hazards[0].EndSec - 0.5f);
            Assert.True(sink.Hazards[0].StartSec > t0 + 3.0f);
            Assert.True(sink.Hazards[0].SignedDistance(new Vector2(100f, 100f)) < 0f);
            Assert.True(sink.Hazards[0].SignedDistance(new Vector2(110f, 100f)) > 0f);

            var idle = new EntitySnapshot[]
            {
                MakeNpc(BossEntityId, BossDataId, new Vector3(100f, 0f, 100f), CombatEntityCategory.Hostile, isTargetable: true, isHostile: true, hitboxRadius: 5f),
                MakeNpc(HelperId, HelperDataId, origin)
            };
            Step(module, tracker, sink, 253_900L, ref frameIdx, new Vector2(110f, 100f), idle,
            [
                new CombatEvent(CombatEventKind.CastFinished, HelperId, AidTowerfall, 253_900L, 3, 2UL),
                new CombatEvent(CombatEventKind.ActionEffect, HelperId, AidTowerfall, 253_910L, 3, 3UL)
            ]);
            Assert.Equal(0, sink.Hazards.Length);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void TrackingTremors_Icon316_StaysActiveAcrossFiveHitsAndClearsOnFifth()
    {
        using var loaded = LoadM8NScript(out var tempDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            var frameIdx = 1UL;
            var allyPos = new Vector2(106f, 100f);

            EntitySnapshot[] entities = new EntitySnapshot[]
            {
                MakeNpc(BossEntityId, BossDataId, new Vector3(100f, 0f, 100f), CombatEntityCategory.Hostile, isTargetable: true, isHostile: true, hitboxRadius: 5f),
                MakeNpc(AllyId, 0u, new Vector3(allyPos.X, 0f, allyPos.Y), CombatEntityCategory.PartyMember, isTargetable: true)
            };
            PartyMemberSnapshot[] party2 = new PartyMemberSnapshot[]
            {
                new(0, LocalPlayerId, JobId.Paladin, 100, 200_000u, 200_000u, 10_000u, 10_000u, false) { Role = JobRole.Tank, PositionYalms = new Vector3(100f, 0f, 100f) },
                new(1, AllyId, JobId.Machinist, 100, 150_000u, 150_000u, 10_000u, 10_000u, false) { Role = JobRole.RangedDps, PositionYalms = new Vector3(allyPos.X, 0f, allyPos.Y) }
            };

            Step(module, tracker, sink, 347_600L, ref frameIdx, new Vector2(100f, 100f), entities,
                [new CombatEvent(CombatEventKind.Headmarker, AllyId, IconTrackingTremors, 347_600L, 4, 1UL, TargetObjectId: AllyId)],
                party: party2);
            Assert.True(sink.HasGoal);
            for (var hit = 1; hit <= 4; hit++)
            {
                Step(module, tracker, sink, 353_500L + (hit - 1) * 1_000L, ref frameIdx, new Vector2(100f, 100f), entities,
                    [new CombatEvent(CombatEventKind.ActionEffect, HelperId, AidTrackingTremorsHit, 353_500L + (hit - 1) * 1_000L, 3, (ulong)(1 + hit), TargetObjectId: AllyId)],
                    party: party2);
                Assert.True(sink.HasGoal);
            }
            Step(module, tracker, sink, 357_800L, ref frameIdx, new Vector2(100f, 100f), entities,
                [new CombatEvent(CombatEventKind.ActionEffect, HelperId, AidTrackingTremorsHit, 357_800L, 3, 6UL, TargetObjectId: AllyId)],
                party: party2);
            Assert.False(sink.HasGoal);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void AeroSpreadAndGreatDivideTb_HandleHeadmarkerSuppressionAndLinearGeometry()
    {
        using var loaded = LoadM8NScript(out var tempDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            var frameIdx = 1UL;
            var allyPos = new Vector2(108f, 100f);

            EntitySnapshot[] entities = new EntitySnapshot[]
            {
                MakeNpc(BossEntityId, BossDataId, new Vector3(100f, 0f, 100f), CombatEntityCategory.Hostile, isTargetable: true, isHostile: true, hitboxRadius: 5f),
                MakeNpc(AllyId, 0u, new Vector3(allyPos.X, 0f, allyPos.Y), CombatEntityCategory.PartyMember, isTargetable: true)
            };
            PartyMemberSnapshot[] party2 = new PartyMemberSnapshot[]
            {
                new(0, LocalPlayerId, JobId.Monk, 100, 150_000u, 150_000u, 10_000u, 10_000u, false) { Role = JobRole.MeleeDps, PositionYalms = new Vector3(100f, 0f, 108f) },
                new(1, AllyId, JobId.Paladin, 100, 200_000u, 200_000u, 10_000u, 10_000u, false) { Role = JobRole.Tank, PositionYalms = new Vector3(allyPos.X, 0f, allyPos.Y) }
            };

            // Great Divide (Icon 598 + 41869) on tank ally: non-tank sees linear 60x6y rect from boss toward tank.
            Step(module, tracker, sink, 14_600L, ref frameIdx, new Vector2(100f, 108f), entities,
            [
                new CombatEvent(CombatEventKind.Headmarker, AllyId, IconGreatDivideTb, 14_600L, 4, 1UL, TargetObjectId: AllyId),
                new CombatEvent(CombatEventKind.CastStarted, BossEntityId, AidGreatDivide, 14_610L, 3, 2UL, TargetObjectId: AllyId)
            ], party: party2, playerRole: JobRole.MeleeDps);
            Assert.Equal(1, sink.Hazards.Length);
            Assert.Equal(HazardKind.Rect, sink.Hazards[0].Kind);
            Assert.Equal(AidGreatDivide, sink.HazardMeta[0].ActionId);
            Assert.True(sink.Hazards[0].SignedDistance(allyPos) < 0f);
            Assert.True(sink.Hazards[0].SignedDistance(new Vector2(100f, 108f)) > 0f);

            // Aero spread (Icon 376 + 41858) on ally: single circle attributed to 41858 (5f + 0.5f hitbox = 5.5f).
            module.ResetRun();
            tracker.Reset();
            Step(module, tracker, sink, 169_700L, ref frameIdx, new Vector2(100f, 108f), entities,
            [
                new CombatEvent(CombatEventKind.Headmarker, AllyId, IconAeroSpread, 169_700L, 4, 3UL, TargetObjectId: AllyId),
                new CombatEvent(CombatEventKind.CastStarted, HelperId, AidAeroSpread, 169_710L, 3, 4UL, TargetObjectId: AllyId)
            ], party: party2, playerRole: JobRole.MeleeDps);
            Assert.Equal(1, sink.Hazards.Length);
            Assert.Equal(HazardKind.Circle, sink.Hazards[0].Kind);
            Assert.Equal(5.5f, sink.Hazards[0].Param1);
            Assert.Equal(AidAeroSpread, sink.HazardMeta[0].ActionId);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }
}
