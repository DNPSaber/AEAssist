using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Mechanics;

/// <summary>
/// Regression and behavior tests for Deltascape V3.0 Normal (o3nhalicarnassus, Territory 693).
/// Covers verified chessboard ArenaBounds (0,0) 20x20, three-bucket ownership (incl. fixed 9327u shell -> 9328u cone,
/// HM 100/101, Mindjack 9319-9322u, verified shells), explicit Lumina durations (Cross Reaper 8.5s, Sword Dance 3.0s,
/// Spellblade Fire/Ice/Bolt 3.0/3.0/2.5s), Spellblade Holy stack/spread (8.1s marker-to-hit), Mindjack ForcedMarch (Status 1257),
/// The Game Raidwide hint, and ResetRun cleanup.
/// </summary>
public sealed class O3NHalicarnassusMechanicsTests
{
    private const uint TerritoryO3N = 693u;
    private const uint OidBoss = 0x1E14u;
    private const uint OidSoulReaper = 0x1E15u;
    private const uint OidGreatDragon = 0x1E16u;

    private const uint AidSpellbladeFire = 9312u;
    private const uint AidSpellbladeIce = 9313u;
    private const uint AidSpellbladeBolt = 9314u;
    private const uint AidHolyEdge = 9315u;
    private const uint AidHolyBlur = 9316u;
    private const uint AidRibbit = 9318u;
    private const uint AidMindjackFwd = 9319u;
    private const uint AidMindjackBack = 9320u;
    private const uint AidMindjackLeft = 9321u;
    private const uint AidMindjackRight = 9322u;
    private const uint AidCrossReaper = 9323u;
    private const uint AidTheGame = 9325u;
    private const uint AidQueensWaltzShell = 9327u;
    private const uint AidSwordDance = 9328u;

    private const uint IconHolyBlurStack = 100u;
    private const uint IconHolyEdgeSpread = 101u;
    private const uint StatusForcedMarch = 1257u;

    private const ulong LocalPlayerId = 0x10000001UL;
    private const ulong AllyId = 0x10000002UL;
    private const ulong BossEntityId = 0x40000100UL;
    private const ulong HelperEntityId = 0x40000199UL;
    private const ulong ReaperEntityId = 0x40000201UL;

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

    private static EncounterScriptLoadResult LoadO3NScript(out string tempCacheDir)
    {
        tempCacheDir = Path.Combine(Path.GetTempPath(), $"ae4_o3n_test_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempCacheDir);
        var scriptPath = Path.Combine(
            FindRepoRoot(), "data", "packs", "_official", "duties", "o3nhalicarnassus", "scripts", "O3nhalicarnassusEncounterScript.cs");
        var loaded = new EncounterScriptCompiler().CompileFromFiles([scriptPath], tempCacheDir);
        Assert.True(loaded.Succeeded, $"o3nhalicarnassus script compile failed: {loaded.ErrorSummary}");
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
        JobId: JobId.Bard,
        Level: 70,
        PositionYalms: new Vector3(posXZ.X, 0f, posXZ.Y),
        FacingRadians: 0f,
        CurrentHp: 50_000u,
        MaxHp: 50_000u,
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
        Role = JobRole.RangedDps
    };

    private static EntitySnapshot MakeNpc(
        ulong objectId,
        uint dataId,
        Vector3 pos,
        float hitboxRadius = 3f,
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
        HitboxRadiusYalms: hitboxRadius,
        FacingRadians: 0f,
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

    private static float Step(
        EncounterModule module,
        EncounterWorldTracker tracker,
        EncounterMechanicSink sink,
        long nowMs,
        ref ulong frameIdx,
        Vector2 playerXZ,
        EntitySnapshot[] entities,
        CombatEvent[] events,
        StatusSnapshot[]? statuses = null,
        Vector2? allyPosXZ = null)
    {
        var allyPos = allyPosXZ ?? new Vector2(8f, 0f);
        var frame = new CombatFrame
        {
            Header = new CombatFrameHeader(nowMs, TerritoryO3N, frameIdx++),
            Player = MakePlayer(playerXZ),
            Entities = entities,
            Party = new PartyMemberSnapshot[]
            {
                new(0, LocalPlayerId, JobId.Bard, 70, 50_000u, 50_000u, 10_000u, 10_000u, false)
                {
                    Role = JobRole.RangedDps,
                    PositionYalms = new Vector3(playerXZ.X, 0f, playerXZ.Y)
                },
                new(1, AllyId, JobId.Paladin, 70, 80_000u, 80_000u, 10_000u, 10_000u, false)
                {
                    Role = JobRole.Tank,
                    PositionYalms = new Vector3(allyPos.X, 0f, allyPos.Y)
                }
            },
            Statuses = statuses ?? Array.Empty<StatusSnapshot>(),
            Events = new CombatEventBatch(Math.Max(0L, nowMs - 16L), nowMs, new EventLoss(EventLossKind.Complete, null), events)
        };
        var world = tracker.ProcessFrame(in frame, activeModule: module);
        sink.BeginFrame(world.NowSec);
        module.Update(in world);
        module.Emit(in world, sink);
        return world.NowSec;
    }

    [Fact]
    public void RegisterOwnedIds_CoversAllBucketsAndVerifiesChessboardArena()
    {
        using var loaded = LoadO3NScript(out var tempDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            var frameIdx = 1UL;

            Step(module, tracker, sink, 1_000L, ref frameIdx, new Vector2(0f, 6f),
                [MakeNpc(BossEntityId, OidBoss, Vector3.Zero, hitboxRadius: 3f)], []);

            // Verified chessboard arena centered at (0,0), 40x40.
            Assert.Equal(ArenaBoundsKind.Rect, sink.ArenaBounds.Kind);
            Assert.Equal(Vector2.Zero, sink.ArenaBounds.Center);
            Assert.Equal(20f, sink.ArenaBounds.Param1);
            Assert.Equal(20f, sink.ArenaBounds.Param2);

            var actions = sink.EngineOwnedActionIds.ToArray();
            var icons = sink.EngineOwnedHeadmarkerIds.ToArray();

            Assert.Contains(AidSpellbladeFire, actions);
            Assert.Contains(AidSpellbladeIce, actions);
            Assert.Contains(AidSpellbladeBolt, actions);
            Assert.Contains(AidHolyEdge, actions);
            Assert.Contains(AidHolyBlur, actions);
            Assert.Contains(AidRibbit, actions);
            Assert.Contains(AidMindjackFwd, actions);
            Assert.Contains(AidMindjackBack, actions);
            Assert.Contains(AidMindjackLeft, actions);
            Assert.Contains(AidMindjackRight, actions);
            Assert.Contains(AidCrossReaper, actions);
            Assert.Contains(AidTheGame, actions);
            Assert.Contains(AidQueensWaltzShell, actions);
            Assert.Contains(AidSwordDance, actions);
            Assert.Contains(8943u, actions);
            Assert.Contains(8955u, actions);
            Assert.Contains(8956u, actions);
            Assert.Contains(8960u, actions);
            Assert.Contains(8964u, actions);
            Assert.Contains(9329u, actions);
            Assert.Contains(9330u, actions);
            Assert.Contains(9331u, actions);

            Assert.Contains(IconHolyBlurStack, icons);
            Assert.Contains(IconHolyEdgeSpread, icons);
            Assert.Equal(0, sink.EngineOwnedTetherIds.Length);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void SwordDance9328_NotShell9327_AndCrossReaper8_5s_SpellbladeBolt2_5s()
    {
        using var loaded = LoadO3NScript(out var tempDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            var frameIdx = 1UL;

            // Casting shell 9327u must NOT emit a cone hazard; real cone 9328u MUST emit 34x0.175 with 3.0s duration.
            var entities = new EntitySnapshot[]
            {
                MakeNpc(BossEntityId, OidBoss, Vector3.Zero, isCasting: true, castActionId: AidQueensWaltzShell, castRemainingMs: 3_000L, castTotalMs: 3_000L),
                MakeNpc(HelperEntityId, 0u, Vector3.Zero, isTargetable: false, isHostile: false)
            };
            Step(module, tracker, sink, 10_000L, ref frameIdx, new Vector2(0f, 6f), entities,
                [new CombatEvent(CombatEventKind.CastStarted, BossEntityId, AidQueensWaltzShell, 10_000L, 3, 1UL)]);
            Assert.Equal(0, sink.Hazards.Length);

            var nowDance = Step(module, tracker, sink, 10_100L, ref frameIdx, new Vector2(0f, 6f), entities,
                [new CombatEvent(CombatEventKind.CastStarted, HelperEntityId, AidSwordDance, 10_100L, 3, 2UL)]);
            Assert.Equal(1, sink.Hazards.Length);
            Assert.Equal(HazardKind.Cone, sink.Hazards[0].Kind);
            Assert.Equal(34f, sink.Hazards[0].Param1);
            Assert.Equal(AidSwordDance, sink.HazardMeta[0].ActionId);
            Assert.InRange(sink.Hazards[0].EndSec - nowDance, 2.8f, 3.2f);
            Assert.True(sink.Hazards[0].StartSec >= sink.Hazards[0].EndSec - 0.4f);

            // Cross Reaper (9323u): 8.5s duration (fixed from 4.0s truncation).
            var reaperEntities = new EntitySnapshot[]
            {
                MakeNpc(BossEntityId, OidBoss, Vector3.Zero),
                MakeNpc(ReaperEntityId, OidSoulReaper, new Vector3(10f, 0f, 10f), hitboxRadius: 2f, isTargetable: false,
                    isCasting: true, castActionId: AidCrossReaper, castRemainingMs: 8_500L, castTotalMs: 8_500L,
                    castLocation: new Vector3(10f, 0f, 10f))
            };
            var nowReaper = Step(module, tracker, sink, 20_000L, ref frameIdx, new Vector2(0f, 0f), reaperEntities,
                [
                    new CombatEvent(CombatEventKind.CastFinished, HelperEntityId, AidSwordDance, 13_100L, 3, 3UL),
                    new CombatEvent(CombatEventKind.CastStarted, ReaperEntityId, AidCrossReaper, 20_000L, 3, 4UL)
                ]);
            Assert.Equal(1, sink.Hazards.Length);
            Assert.Equal(HazardKind.Circle, sink.Hazards[0].Kind);
            Assert.Equal(10f, sink.Hazards[0].Param1);
            Assert.InRange(sink.Hazards[0].EndSec - nowReaper, 8.3f, 8.7f);

            // Spellblade Bolt (9314u): 2.5s Rect 60x3.
            var nowBolt = Step(module, tracker, sink, 30_000L, ref frameIdx, new Vector2(0f, 0f),
                [MakeNpc(BossEntityId, OidBoss, Vector3.Zero, isCasting: true, castActionId: AidSpellbladeBolt, castRemainingMs: 2_500L, castTotalMs: 2_500L, castLocation: Vector3.Zero)],
                [
                    new CombatEvent(CombatEventKind.CastFinished, ReaperEntityId, AidCrossReaper, 28_500L, 3, 5UL),
                    new CombatEvent(CombatEventKind.CastStarted, BossEntityId, AidSpellbladeBolt, 30_000L, 3, 6UL)
                ]);
            Assert.Equal(1, sink.Hazards.Length);
            Assert.Equal(HazardKind.Rect, sink.Hazards[0].Kind);
            Assert.Equal(60f, sink.Hazards[0].Param1);
            Assert.Equal(3f, sink.Hazards[0].Param2);
            Assert.InRange(sink.Hazards[0].EndSec - nowBolt, 2.3f, 2.7f);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void SpellbladeHoly_StackAndSpreadMarkers_Survive8sAndClearOnHelperEventCast()
    {
        using var loaded = LoadO3NScript(out var tempDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            var frameIdx = 1UL;

            var entities = new EntitySnapshot[]
            {
                MakeNpc(BossEntityId, OidBoss, Vector3.Zero),
                MakeNpc(HelperEntityId, 0u, Vector3.Zero, isTargetable: false, isHostile: false)
            };

            // Stack HM 100 -> 9316u (6y * 0.8 = 4.8f), survives to +8.0s and clears on helper ActionEffect.
            Step(module, tracker, sink, 10_000L, ref frameIdx, new Vector2(0f, 6f), entities,
                [new CombatEvent(CombatEventKind.Headmarker, AllyId, IconHolyBlurStack, 10_000L, 4, 1UL, TargetObjectId: AllyId)]);
            Assert.True(sink.HasGoal);
            Assert.InRange(sink.Goal.MaxRangeYalms, 4.7f, 4.9f);

            Step(module, tracker, sink, 18_000L, ref frameIdx, new Vector2(0f, 6f), entities, []);
            Assert.True(sink.HasGoal);

            Step(module, tracker, sink, 18_100L, ref frameIdx, new Vector2(0f, 6f), entities,
                [new CombatEvent(CombatEventKind.ActionEffect, HelperEntityId, AidHolyBlur, 18_100L, 3, 2UL, TargetObjectId: AllyId)]);
            Assert.False(sink.HasGoal);

            // Spread HM 101 -> 9315u (6y), clears on helper ActionEffect.
            Step(module, tracker, sink, 25_000L, ref frameIdx, new Vector2(0f, 6f), entities,
                [new CombatEvent(CombatEventKind.Headmarker, AllyId, IconHolyEdgeSpread, 25_000L, 4, 3UL, TargetObjectId: AllyId)]);
            Assert.Equal(1, sink.Hazards.Length);
            Assert.Equal(HazardKind.Circle, sink.Hazards[0].Kind);
            Assert.Equal(6f, sink.Hazards[0].Param1);

            Step(module, tracker, sink, 33_100L, ref frameIdx, new Vector2(0f, 6f), entities,
                [new CombatEvent(CombatEventKind.ActionEffect, HelperEntityId, AidHolyEdge, 33_100L, 3, 4UL, TargetObjectId: AllyId)]);
            Assert.Equal(0, sink.Hazards.Length);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void MindjackForcedMarch_AndTheGameRaidwide_EmitAndResetCleanly()
    {
        using var loaded = LoadO3NScript(out var tempDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            var frameIdx = 1UL;

            var entities = new EntitySnapshot[] { MakeNpc(BossEntityId, OidBoss, Vector3.Zero) };

            // Mindjack Backward (9320u) -> Status 1257 emits ForcedMarch at PI offset.
            Step(module, tracker, sink, 10_000L, ref frameIdx, new Vector2(0f, 6f), entities,
                [new CombatEvent(CombatEventKind.CastStarted, BossEntityId, AidMindjackBack, 10_000L, 3, 1UL)]);
            Assert.Equal(0, sink.ForcedMarches.Length);

            Step(module, tracker, sink, 14_000L, ref frameIdx, new Vector2(0f, 6f), entities,
                [new CombatEvent(CombatEventKind.StatusApplied, BossEntityId, StatusForcedMarch, 14_000L, 6, 2UL, TargetObjectId: LocalPlayerId)],
                statuses: [new StatusSnapshot(LocalPlayerId, StatusForcedMarch, BossEntityId, 4_000L, 0)]);
            Assert.Equal(1, sink.ForcedMarches.Length);
            Assert.Equal(12f, sink.ForcedMarches[0].DistanceYalms);
            Assert.InRange(MathF.Abs(sink.ForcedMarches[0].DirectionRad), MathF.PI - 0.05f, MathF.PI + 0.05f);

            // Clears on StatusRemoved.
            Step(module, tracker, sink, 18_000L, ref frameIdx, new Vector2(0f, 6f), entities,
                [new CombatEvent(CombatEventKind.StatusRemoved, BossEntityId, StatusForcedMarch, 18_000L, 6, 3UL, TargetObjectId: LocalPlayerId)]);
            Assert.Equal(0, sink.ForcedMarches.Length);

            // The Game (9325u) Raidwide hint + ResetRun cleanup.
            Step(module, tracker, sink, 25_000L, ref frameIdx, new Vector2(0f, 6f),
                [MakeNpc(BossEntityId, OidBoss, Vector3.Zero, isCasting: true, castActionId: AidTheGame, castRemainingMs: 5_000L, castTotalMs: 5_000L)],
                [new CombatEvent(CombatEventKind.CastStarted, BossEntityId, AidTheGame, 25_000L, 3, 4UL)]);
            Assert.NotNull(sink.NextRaidwideInSec);
            Assert.True(float.IsFinite(sink.NextRaidwideInSec.Value));
            Assert.Contains(AidTheGame, sink.KnownRaidwideActionIds.ToArray());

            module.ResetRun();
            tracker.Reset();
            Step(module, tracker, sink, 25_500L, ref frameIdx, new Vector2(0f, 6f), entities, []);
            Assert.Equal(0, sink.ForcedMarches.Length);
            Assert.Equal(0, sink.Hazards.Length);
            Assert.False(sink.HasGoal);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }
}
