using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Mechanics;

/// <summary>
/// Regression and behavior tests for AAC Light-heavyweight M1 Normal (m01nbiackcat, Territory 1225).
/// Covers three-bucket ownership, headmarker alignment (93/218/376), tether ownership (12/267/268),
/// Mouser 4x4 tile durability/pitfalls, Elevate and Eviscerate delayed Impact (39250), and reset hygiene.
/// </summary>
public sealed class M01NBlackCatMechanicsTests
{
    private const uint TerritoryM1N = 1225u;
    private const uint BossDataId = 0x429Cu; // 17052 Black Cat (Normal)
    private const uint HelperDataId = 17053u;

    private const uint AidOvershadowHelper = 26708u;
    private const uint AidOvershadowResolve = 37658u;
    private const uint AidShockwaveCast = 37662u;
    private const uint AidClawfulStack = 37693u;
    private const uint AidGrimalkinGaleSpread = 37695u;
    private const uint AidBloodyScratch = 37696u;
    private const uint AidBiscuitMaker = 37706u;
    private const uint AidMouserShell = 37651u;
    private const uint AidMouserWave1 = 37653u;
    private const uint AidMouserWave2 = 39275u;
    private const uint AidMouserCrackPulse = 37654u;
    private const uint AidMouserResolve = 38053u;
    private const uint AidElevate = 37655u;
    private const uint AidImpactResolve = 39250u;

    private const uint AidOneTwoPawCone1 = 37646u;
    private const uint AidCrossingCone1 = 37649u;

    private const uint IconClawful = 93u;
    private const uint IconBiscuitTb = 218u;
    private const uint IconGaleSpread = 376u;

    private const uint TetherCopycat = 12u;
    private const uint TetherElevateA = 267u;
    private const uint TetherElevateB = 268u;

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

    private static EncounterScriptLoadResult LoadM1NScript(out string tempCacheDir)
    {
        tempCacheDir = Path.Combine(Path.GetTempPath(), $"ae4_m01n_test_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempCacheDir);
        var scriptPath = Path.Combine(
            FindRepoRoot(), "data", "packs", "_official", "duties", "m01nbiackcat", "scripts", "M01nbiackcatEncounterScript.cs");
        var compiler = new EncounterScriptCompiler();
        var loaded = compiler.CompileFromFiles([scriptPath], tempCacheDir);
        Assert.True(loaded.Succeeded, $"m01nbiackcat script compile failed: {loaded.ErrorSummary}");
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

    private static PlayerSnapshot MakePlayer(Vector2 posXZ) => new(
        ObjectId: LocalPlayerId,
        JobId: JobId.Paladin,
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
        Role = JobRole.Tank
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
        PartyMemberSnapshot[]? party = null)
    {
        var frame = new CombatFrame
        {
            Header = new CombatFrameHeader(nowMs, TerritoryM1N, frameIndex++),
            Player = MakePlayer(playerXZ),
            Entities = entities,
            Party = party ??
            [
                new PartyMemberSnapshot(0, LocalPlayerId, JobId.Paladin, 100, 200_000u, 200_000u, 10_000u, 10_000u, false)
                {
                    Role = JobRole.Tank,
                    PositionYalms = new Vector3(playerXZ.X, 0f, playerXZ.Y)
                }
            ],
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
    public void RegisterOwnedIds_CoversAllThreeBucketsAndLeavesOmenConesToAutoSensor()
    {
        using var loaded = LoadM1NScript(out var tempDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            var frameIdx = 1UL;

            EntitySnapshot[] entities =
            [
                MakeNpc(BossEntityId, BossDataId, new Vector3(100f, 0f, 92f), CombatEntityCategory.Hostile, isTargetable: true, isHostile: true, hitboxRadius: 4f)
            ];
            Step(module, tracker, sink, 1_000L, ref frameIdx, new Vector2(100f, 100f), entities, []);

            Assert.Equal(ArenaBoundsKind.Rect, sink.ArenaBounds.Kind);
            Assert.Equal(20f, sink.ArenaBounds.Param1);
            Assert.Equal(20f, sink.ArenaBounds.Param2);

            var ownedActions = sink.EngineOwnedActionIds.ToArray();
            var ownedIcons = sink.EngineOwnedHeadmarkerIds.ToArray();
            var ownedTethers = sink.EngineOwnedTetherIds.ToArray();

            Assert.Contains(AidOvershadowHelper, ownedActions);
            Assert.Contains(AidOvershadowResolve, ownedActions);
            Assert.Contains(AidShockwaveCast, ownedActions);
            Assert.Contains(AidClawfulStack, ownedActions);
            Assert.Contains(AidGrimalkinGaleSpread, ownedActions);
            Assert.Contains(AidBloodyScratch, ownedActions);
            Assert.Contains(AidBiscuitMaker, ownedActions);
            Assert.Contains(AidMouserShell, ownedActions);
            Assert.Contains(AidMouserWave1, ownedActions);
            Assert.Contains(AidMouserWave2, ownedActions);
            Assert.Contains(AidMouserCrackPulse, ownedActions);
            Assert.Contains(AidMouserResolve, ownedActions);
            Assert.Contains(AidElevate, ownedActions);
            Assert.Contains(AidImpactResolve, ownedActions);

            Assert.Contains(IconClawful, ownedIcons);
            Assert.Contains(IconBiscuitTb, ownedIcons);
            Assert.Contains(IconGaleSpread, ownedIcons);

            Assert.Contains(TetherCopycat, ownedTethers);
            Assert.Contains(TetherElevateA, ownedTethers);
            Assert.Contains(TetherElevateB, ownedTethers);

            // AutoHazardSensor owns Omen-telegraphed cones; script must not swallow them.
            Assert.DoesNotContain(AidOneTwoPawCone1, ownedActions);
            Assert.DoesNotContain(AidCrossingCone1, ownedActions);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void Mouser_TelegraphsWithDelayedSnapshotAndBreaksTileOnlyOnSecondResolve()
    {
        using var loaded = LoadM1NScript(out var tempDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            var frameIdx = 1UL;

            // Tile (row=1, col=1) spans X=[90..100], Z=[90..100]; back edge at (95, 90) facing +Z (0 rad).
            var tileBack = new Vector3(95f, 0f, 90f);
            EntitySnapshot[] telegraphEntities =
            [
                MakeNpc(BossEntityId, BossDataId, new Vector3(100f, 0f, 100f), CombatEntityCategory.Hostile, isTargetable: true, isHostile: true, hitboxRadius: 4f),
                MakeNpc(HelperId, HelperDataId, tileBack, isCasting: true, castActionId: AidMouserWave1, castRemainingMs: 1_000L, castTotalMs: 1_000L, castLocation: tileBack)
            ];
            var t0 = Step(module, tracker, sink, 88_800L, ref frameIdx, new Vector2(105f, 105f), telegraphEntities,
                [new CombatEvent(CombatEventKind.CastStarted, HelperId, AidMouserWave1, 88_800L, 3, 1UL)]);

            Assert.Equal(1, sink.Hazards.Length);
            Assert.Equal(HazardKind.Rect, sink.Hazards[0].Kind);
            Assert.Equal(AidMouserWave1, sink.HazardMeta[0].ActionId);
            Assert.True(sink.Hazards[0].StartSec >= sink.Hazards[0].EndSec - 0.5f);
            Assert.True(sink.Hazards[0].StartSec > t0 + 0.5f);

            // Clear cast telegraph; 1st crack pulse (37654) + 1st resolve (38053) must only crack, not break.
            EntitySnapshot[] helperIdle =
            [
                MakeNpc(BossEntityId, BossDataId, new Vector3(100f, 0f, 100f), CombatEntityCategory.Hostile, isTargetable: true, isHostile: true, hitboxRadius: 4f),
                MakeNpc(HelperId, HelperDataId, tileBack)
            ];
            Step(module, tracker, sink, 89_800L, ref frameIdx, new Vector2(105f, 105f), helperIdle,
            [
                new CombatEvent(CombatEventKind.CastFinished, HelperId, AidMouserWave1, 89_800L, 3, 2UL),
                new CombatEvent(CombatEventKind.ActionEffect, HelperId, AidMouserCrackPulse, 89_850L, 3, 3UL),
                new CombatEvent(CombatEventKind.ActionEffect, HelperId, AidMouserResolve, 89_900L, 3, 4UL)
            ]);
            Assert.Equal(0, sink.Hazards.Length);

            // 2nd resolve (38053) on same tile breaks it -> persistent high-weight voidzone pitfall.
            Step(module, tracker, sink, 91_000L, ref frameIdx, new Vector2(105f, 105f), helperIdle,
                [new CombatEvent(CombatEventKind.ActionEffect, HelperId, AidMouserResolve, 91_000L, 3, 5UL)]);
            Assert.Equal(1, sink.Hazards.Length);
            Assert.Equal(AidMouserResolve, sink.HazardMeta[0].ActionId);
            Assert.Equal(HazardKind.Rect, sink.Hazards[0].Kind);
            Assert.True(sink.Hazards[0].SignedDistance(new Vector2(95f, 95f)) < 0f);
            Assert.True(sink.Hazards[0].SignedDistance(new Vector2(105f, 105f)) > 0f);

            // ResetRun clears broken tile state completely.
            module.ResetRun();
            tracker.Reset();
            Step(module, tracker, sink, 92_000L, ref frameIdx, new Vector2(105f, 105f), helperIdle, []);
            Assert.Equal(0, sink.Hazards.Length);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void ElevateAndEviscerate_EmitsDelayedImpactOnAllyAndClearsOnResolve()
    {
        using var loaded = LoadM1NScript(out var tempDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            var frameIdx = 1UL;
            var allyPos = new Vector2(105f, 105f);

            EntitySnapshot[] entities =
            [
                MakeNpc(BossEntityId, BossDataId, new Vector3(100f, 0f, 100f), CombatEntityCategory.Hostile, isTargetable: true, isHostile: true, hitboxRadius: 4f),
                MakeNpc(AllyId, 0u, new Vector3(allyPos.X, 0f, allyPos.Y), CombatEntityCategory.PartyMember, isTargetable: true)
            ];
            PartyMemberSnapshot[] party2 =
            [
                new PartyMemberSnapshot(0, LocalPlayerId, JobId.Paladin, 100, 200_000u, 200_000u, 10_000u, 10_000u, false) { Role = JobRole.Tank, PositionYalms = new Vector3(95f, 0f, 95f) },
                new PartyMemberSnapshot(1, AllyId, JobId.Pictomancer, 100, 150_000u, 150_000u, 10_000u, 10_000u, false) { Role = JobRole.RangedDps, PositionYalms = new Vector3(allyPos.X, 0f, allyPos.Y) }
            ];

            Step(module, tracker, sink, 120_000L, ref frameIdx, new Vector2(95f, 95f), entities,
            [
                new CombatEvent(CombatEventKind.Tether, BossEntityId, TetherElevateA, 120_000L, 4, 1UL, TargetObjectId: AllyId),
                new CombatEvent(CombatEventKind.CastStarted, BossEntityId, AidElevate, 120_010L, 3, 2UL, TargetObjectId: AllyId)
            ], party: party2);

            Assert.Equal(1, sink.Hazards.Length);
            Assert.Equal(AidImpactResolve, sink.HazardMeta[0].ActionId);
            Assert.Equal(HazardKind.Rect, sink.Hazards[0].Kind);
            Assert.True(sink.Hazards[0].SignedDistance(allyPos) < 0f);
            Assert.True(sink.Hazards[0].SignedDistance(new Vector2(95f, 95f)) > 0f);
            Assert.True(sink.Hazards[0].StartSec >= sink.Hazards[0].EndSec - 0.5f);

            // Resolving 39250 clears the pending Impact hazard immediately.
            Step(module, tracker, sink, 131_700L, ref frameIdx, new Vector2(95f, 95f), entities,
                [new CombatEvent(CombatEventKind.ActionEffect, BossEntityId, AidImpactResolve, 131_700L, 3, 3UL)], party: party2);
            Assert.Equal(0, sink.Hazards.Length);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void ElevateAndEviscerate_UntetherWithZeroTetherId_ClearsStaleTetheredPlayer()
    {
        using var loaded = LoadM1NScript(out var tempDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            var frameIdx = 1UL;
            var allyPos = new Vector2(105f, 105f);

            EntitySnapshot[] entities =
            [
                MakeNpc(BossEntityId, BossDataId, new Vector3(100f, 0f, 100f), CombatEntityCategory.Hostile, isTargetable: true, isHostile: true, hitboxRadius: 4f),
                MakeNpc(AllyId, 0u, new Vector3(allyPos.X, 0f, allyPos.Y), CombatEntityCategory.PartyMember, isTargetable: true)
            ];
            PartyMemberSnapshot[] party2 =
            [
                new PartyMemberSnapshot(0, LocalPlayerId, JobId.Paladin, 100, 200_000u, 200_000u, 10_000u, 10_000u, false) { Role = JobRole.Tank, PositionYalms = new Vector3(95f, 0f, 95f) },
                new PartyMemberSnapshot(1, AllyId, JobId.Pictomancer, 100, 150_000u, 150_000u, 10_000u, 10_000u, false) { Role = JobRole.RangedDps, PositionYalms = new Vector3(allyPos.X, 0f, allyPos.Y) }
            ];

            // Tether established with TetherElevateA, then broken via TetherBroken carrying TetherId == 0u and TargetObjectId == 0UL.
            Step(module, tracker, sink, 120_000L, ref frameIdx, new Vector2(95f, 95f), entities,
            [
                new CombatEvent(CombatEventKind.Tether, BossEntityId, TetherElevateA, 120_000L, 4, 1UL, TargetObjectId: AllyId),
                new CombatEvent(CombatEventKind.TetherBroken, BossEntityId, 0u, 120_100L, 4, 2UL, TargetObjectId: 0UL)
            ], party: party2);

            // Subsequent Elevate cast without explicit target must NOT fall back to the cleared stale ally tether!
            Step(module, tracker, sink, 121_000L, ref frameIdx, new Vector2(95f, 95f), entities,
                [new CombatEvent(CombatEventKind.CastStarted, BossEntityId, AidElevate, 121_000L, 3, 3UL, TargetObjectId: BossEntityId)], party: party2);

            Assert.Equal(0, sink.Hazards.Length);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void Headmarkers_ClawfulSpreadAndBiscuitMaker_SuppressDuplicatesAndEmitCorrectSemantics()
    {
        using var loaded = LoadM1NScript(out var tempDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            var frameIdx = 1UL;
            var allyPos = new Vector2(108f, 100f);

            EntitySnapshot[] entities =
            [
                MakeNpc(BossEntityId, BossDataId, new Vector3(100f, 0f, 100f), CombatEntityCategory.Hostile, isTargetable: true, isHostile: true, hitboxRadius: 4f),
                MakeNpc(AllyId, 0u, new Vector3(allyPos.X, 0f, allyPos.Y), CombatEntityCategory.PartyMember, isTargetable: true)
            ];
            PartyMemberSnapshot[] party2 =
            [
                new PartyMemberSnapshot(0, LocalPlayerId, JobId.Paladin, 100, 200_000u, 200_000u, 10_000u, 10_000u, false) { Role = JobRole.Tank, PositionYalms = new Vector3(100f, 0f, 100f) },
                new PartyMemberSnapshot(1, AllyId, JobId.Sage, 100, 150_000u, 150_000u, 10_000u, 10_000u, false) { Role = JobRole.Healer, PositionYalms = new Vector3(allyPos.X, 0f, allyPos.Y) }
            ];

            // Biscuit Maker (37706) + Icon 218 on local tank: tracked as tankbuster, no self-dodge circle.
            Step(module, tracker, sink, 63_500L, ref frameIdx, new Vector2(100f, 100f), entities,
            [
                new CombatEvent(CombatEventKind.Headmarker, LocalPlayerId, IconBiscuitTb, 63_500L, 4, 1UL, TargetObjectId: LocalPlayerId),
                new CombatEvent(CombatEventKind.CastStarted, BossEntityId, AidBiscuitMaker, 63_510L, 3, 2UL, TargetObjectId: LocalPlayerId)
            ], party: party2);
            Assert.Contains(LocalPlayerId, sink.ActiveTankBusterTargetIds.ToArray());
            Assert.Equal(0, sink.Hazards.Length);

            // Grimalkin Gale (37695) + Icon 376 on ally: single 5y spread circle attributed to 37695 (no duplicate headmarker circle).
            module.ResetRun();
            tracker.Reset();
            Step(module, tracker, sink, 214_100L, ref frameIdx, new Vector2(100f, 100f), entities,
            [
                new CombatEvent(CombatEventKind.Headmarker, AllyId, IconGaleSpread, 214_100L, 4, 3UL, TargetObjectId: AllyId),
                new CombatEvent(CombatEventKind.CastStarted, BossEntityId, AidGrimalkinGaleSpread, 214_110L, 3, 4UL, TargetObjectId: AllyId)
            ], party: party2);
            Assert.Equal(1, sink.Hazards.Length);
            Assert.Equal(HazardKind.Circle, sink.Hazards[0].Kind);
            Assert.Equal(AidGrimalkinGaleSpread, sink.HazardMeta[0].ActionId);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }
}
