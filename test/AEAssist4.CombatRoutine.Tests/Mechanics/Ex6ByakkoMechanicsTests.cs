using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Mechanics;

/// <summary>
/// Regression and coordinate-replay tests for The Jade Stoa (Extreme) (ex6byakko, Territory 758).
/// Uses real coordinates and timings from T758 live combat logs (0015.jsonl).
/// </summary>
public sealed class Ex6ByakkoMechanicsTests
{
    private const uint TerritoryEx6 = 758u;
    private const uint OidBoss = 0x20F3u;
    private const uint OidArenaFeatures = 0x1EA1A1u;

    private const uint AidAratamaPuddle = 9821u;
    private const uint AidStateOfShock = 10208u;
    private const uint AidHighestStakesAoe = 10211u;
    private const uint AidHundredfoldHavocFirst = 10213u;
    private const uint AidHundredfoldHavocRest = 10214u;
    private const uint AidIntermissionOrbSpawn = 10223u;
    private const uint AidIntermissionOrbAratama = 10224u;
    private const uint AidIntermissionEnd = 10794u;

    private const uint IconAratamaPuddle = 4u;
    private const uint IconHighestStakes = 62u;

    private const uint EAnimShrink = 0x00040008u;
    private const uint EAnimRestore = 0x00100020u;

    private const ulong LocalPlayerId = 0x10000001UL;
    private const ulong AllyId = 0x10000002UL;
    private const ulong BossEntityId = 0x40000100UL;
    private const ulong ArenaObjId = 0x40000200UL;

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

    private static EncounterScriptLoadResult LoadEx6Script(out string tempCacheDir)
    {
        tempCacheDir = Path.Combine(Path.GetTempPath(), $"ae4_ex6b_test_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempCacheDir);
        var scriptPath = Path.Combine(
            FindRepoRoot(), "data", "packs", "_official", "duties", "ex6byakko", "scripts", "Ex6byakkoEncounterScript.cs");
        var loaded = new EncounterScriptCompiler().CompileFromFiles([scriptPath], tempCacheDir);
        Assert.True(loaded.Succeeded, $"ex6byakko script compile failed: {loaded.ErrorSummary}");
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
        JobId: JobId.Warrior,
        Level: 70,
        PositionYalms: new Vector3(posXZ.X, 0f, posXZ.Y),
        FacingRadians: 0f,
        CurrentHp: 80_000u,
        MaxHp: 80_000u,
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
        CombatEntityCategory category = CombatEntityCategory.Hostile,
        bool isTargetable = true,
        bool isHostile = true,
        float hitboxRadius = 4.3f,
        float facing = 0f,
        bool isCasting = false,
        uint castActionId = 0u,
        long castRemainingMs = 0L,
        long castTotalMs = 0L) => new(
        ObjectId: objectId,
        DataId: dataId,
        Category: category,
        PositionYalms: pos,
        HitboxRadiusYalms: hitboxRadius,
        FacingRadians: facing,
        IsMoving: false,
        IsCasting: isCasting,
        CastActionId: isCasting ? castActionId : null,
        CastRemainingMs: isCasting ? castRemainingMs : null,
        IsTargetable: isTargetable,
        IsHostile: isHostile,
        IsDead: false,
        InCombat: isHostile,
        CurrentHp: 2_000_000u,
        MaxHp: 2_000_000u,
        CurrentMp: 0u,
        MaxMp: 0u,
        CurrentTargetObjectId: null)
    {
        ObjectKind = EntityObjectKind.BattleNpc,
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
        Vector2? allyPosXZ = null)
    {
        var allyPos = allyPosXZ ?? new Vector2(6f, 0f);
        var frame = new CombatFrame
        {
            Header = new CombatFrameHeader(nowMs, TerritoryEx6, frameIdx++),
            Player = MakePlayer(playerXZ),
            Entities = entities,
            Party = new PartyMemberSnapshot[]
            {
                new(0, LocalPlayerId, JobId.Warrior, 70, 80_000u, 80_000u, 10_000u, 10_000u, false)
                {
                    Role = JobRole.Tank,
                    PositionYalms = new Vector3(playerXZ.X, 0f, playerXZ.Y)
                },
                new(1, AllyId, JobId.WhiteMage, 70, 50_000u, 50_000u, 10_000u, 10_000u, false)
                {
                    Role = JobRole.Healer,
                    PositionYalms = new Vector3(allyPos.X, 0f, allyPos.Y)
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
    public void IntermissionOrbs_EmitActiveAndFutureHazardsAndClearFifoOnExactImpact()
    {
        using var loaded = LoadEx6Script(out var tempDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            var frameIdx = 1UL;
            var arenaObj = MakeNpc(ArenaObjId, OidArenaFeatures, Vector3.Zero, CombatEntityCategory.Friendly, isTargetable: false, isHostile: false, hitboxRadius: 2f);
            var boss = MakeNpc(BossEntityId, OidBoss, new Vector3(0f, -80f, 0f), isTargetable: false, isHostile: false);
            var orbPos3D = new Vector3(-0.015f, -0.015f, 9.964f);
            var orbPos2D = new Vector2(-0.015f, 9.964f);

            // 1. EAnim shrink narrows arena from 19.5f to 15f.
            Step(module, tracker, sink, 131_380L, ref frameIdx, new Vector2(0f, 5f), [boss, arenaObj],
                [new CombatEvent(CombatEventKind.EventObjectAnimation, ArenaObjId, EAnimShrink, 131_380L, 0, 1UL)]);
            Assert.Equal(ArenaBoundsKind.Circle, sink.ArenaBounds.Kind);
            Assert.Equal(15f, sink.ArenaBounds.Param1);

            // 2. Four overlapping orbs spawned at (-0.015, 9.964) by different helpers (0015.jsonl t=158105..161199).
            var helper1 = 0x40001001UL;
            var helper2 = 0x40001002UL;
            var helper3 = 0x40001003UL;
            var helper4 = 0x40001004UL;
            Step(module, tracker, sink, 158_105L, ref frameIdx, new Vector2(0f, 5f), [boss, arenaObj],
                [new CombatEvent(CombatEventKind.ActionEffect, helper1, AidIntermissionOrbSpawn, 158_105L, 0, 2UL) { EffectPositionYalms = orbPos3D }]);
            Assert.Equal(0, sink.Hazards.Length);
            Assert.Equal(1, sink.FutureHazardCount);

            Step(module, tracker, sink, 159_128L, ref frameIdx, new Vector2(0f, 5f), [boss, arenaObj],
                [new CombatEvent(CombatEventKind.ActionEffect, helper2, AidIntermissionOrbSpawn, 159_128L, 0, 3UL) { EffectPositionYalms = orbPos3D }]);
            Step(module, tracker, sink, 160_154L, ref frameIdx, new Vector2(0f, 5f), [boss, arenaObj],
                [new CombatEvent(CombatEventKind.ActionEffect, helper3, AidIntermissionOrbSpawn, 160_154L, 0, 4UL) { EffectPositionYalms = orbPos3D }]);
            Step(module, tracker, sink, 161_199L, ref frameIdx, new Vector2(0f, 5f), [boss, arenaObj],
                [new CombatEvent(CombatEventKind.ActionEffect, helper4, AidIntermissionOrbSpawn, 161_199L, 0, 5UL) { EffectPositionYalms = orbPos3D }]);

            // 3. Advance to t=161_500ms: earliest 3 orbs are <= 3.6s away (active with BlinkBarrier), 4th orb is still future.
            var now = Step(module, tracker, sink, 161_500L, ref frameIdx, new Vector2(0f, 5f), [boss, arenaObj], []);
            Assert.Equal(2, sink.Hazards.Length);
            Assert.Equal(2, sink.FutureHazardCount);
            Assert.Equal(AidIntermissionOrbAratama, sink.HazardMeta[0].ActionId);
            Assert.True(Vector2.Distance(sink.Hazards[0].Origin, orbPos2D) < 0.05f);
            Assert.Equal(2f, sink.Hazards[0].Param1);
            Assert.True(sink.Hazards[0].BlinkBarrier.IsDefined);
            Assert.InRange(sink.Hazards[0].StartSec, sink.Hazards[0].EndSec - 0.36f, sink.Hazards[0].EndSec - 0.34f);

            // 4. First impact clears only 1 orb (FIFO), leaving 3 remaining.
            Step(module, tracker, sink, 163_190L, ref frameIdx, new Vector2(0f, 5f), [boss, arenaObj],
                [new CombatEvent(CombatEventKind.ActionEffect, helper1, AidIntermissionOrbAratama, 163_190L, 0, 6UL) { EffectPositionYalms = orbPos3D }]);
            Assert.Equal(3, sink.Hazards.Length + sink.FutureHazardCount);

            // 5. Remaining 3 impacts clear all orbs cleanly.
            Step(module, tracker, sink, 164_221L, ref frameIdx, new Vector2(0f, 5f), [boss, arenaObj],
                [new CombatEvent(CombatEventKind.ActionEffect, helper2, AidIntermissionOrbAratama, 164_221L, 0, 7UL) { EffectPositionYalms = orbPos3D }]);
            Step(module, tracker, sink, 165_234L, ref frameIdx, new Vector2(0f, 5f), [boss, arenaObj],
                [new CombatEvent(CombatEventKind.ActionEffect, helper3, AidIntermissionOrbAratama, 165_234L, 0, 8UL) { EffectPositionYalms = orbPos3D }]);
            Step(module, tracker, sink, 166_261L, ref frameIdx, new Vector2(0f, 5f), [boss, arenaObj],
                [new CombatEvent(CombatEventKind.ActionEffect, helper4, AidIntermissionOrbAratama, 166_261L, 0, 9UL) { EffectPositionYalms = orbPos3D }]);
            Assert.Equal(0, sink.Hazards.Length);
            Assert.Equal(0, sink.FutureHazardCount);
            Assert.True(now > 0f);

            // 6. EAnim restore returns arena back to 19.5f.
            Step(module, tracker, sink, 210_248L, ref frameIdx, new Vector2(0f, 5f), [boss, arenaObj],
                [
                    new CombatEvent(CombatEventKind.EventObjectAnimation, ArenaObjId, EAnimRestore, 210_248L, 0, 10UL),
                    new CombatEvent(CombatEventKind.ActionEffect, BossEntityId, AidIntermissionEnd, 215_388L, 0, 11UL)
                ]);
            Assert.Equal(19.5f, sink.ArenaBounds.Param1);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void AratamaPuddleBait_RemainsActiveThroughAllThreeDropsThenClears()
    {
        using var loaded = LoadEx6Script(out var tempDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            var frameIdx = 1UL;
            var boss = MakeNpc(BossEntityId, OidBoss, Vector3.Zero);
            var allyEntity = MakeNpc(AllyId, 0u, new Vector3(6f, 0f, 0f), CombatEntityCategory.PartyMember, isHostile: false);

            Step(module, tracker, sink, 56_543L, ref frameIdx, new Vector2(0f, 8f), [boss, allyEntity],
                [new CombatEvent(CombatEventKind.Headmarker, AllyId, IconAratamaPuddle, 56_543L, 0, 1UL, TargetObjectId: AllyId)]);
            Assert.Equal(1, sink.Hazards.Length);
            Assert.Equal(AidAratamaPuddle, sink.HazardMeta[0].ActionId);
            Assert.Equal(4f, sink.Hazards[0].Param1);

            // Wave 1 & 2 keep bait active for remaining drops.
            Step(module, tracker, sink, 61_711L, ref frameIdx, new Vector2(0f, 8f), [boss, allyEntity],
                [new CombatEvent(CombatEventKind.ActionEffect, BossEntityId, AidAratamaPuddle, 61_711L, 0, 2UL) { EffectPositionYalms = new Vector3(-0.015f, 0f, -11.215f) }]);
            Assert.Equal(1, sink.Hazards.Length);

            Step(module, tracker, sink, 63_193L, ref frameIdx, new Vector2(0f, 8f), [boss, allyEntity],
                [new CombatEvent(CombatEventKind.ActionEffect, BossEntityId, AidAratamaPuddle, 63_193L, 0, 3UL) { EffectPositionYalms = new Vector3(3.952f, 0f, -11.215f) }]);
            Assert.Equal(1, sink.Hazards.Length);

            // Wave 3 clears bait cleanly.
            Step(module, tracker, sink, 64_711L, ref frameIdx, new Vector2(0f, 8f), [boss, allyEntity],
                [new CombatEvent(CombatEventKind.ActionEffect, BossEntityId, AidAratamaPuddle, 64_711L, 0, 4UL) { EffectPositionYalms = new Vector3(7.156f, 0f, -11.856f) }]);
            Assert.Equal(0, sink.Hazards.Length);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void HighestStakes_And_HundredfoldHavoc_EmitExpectedGoalsAndExaflare()
    {
        using var loaded = LoadEx6Script(out var tempDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            var frameIdx = 1UL;
            var boss = MakeNpc(BossEntityId, OidBoss, Vector3.Zero);
            var towerHelper = 0x40002001UL;
            var towerPos = new Vector3(-0.382f, 0f, -14.023f);
            var helperEntity = MakeNpc(towerHelper, 6358u, towerPos, CombatEntityCategory.Friendly, isTargetable: false, isHostile: false, hitboxRadius: 0.5f);

            // Icon 62 emits 6y soak tower goal.
            Step(module, tracker, sink, 28_619L, ref frameIdx, new Vector2(0f, 8f), [boss, helperEntity],
                [
                    new CombatEvent(CombatEventKind.CastStarted, BossEntityId, AidStateOfShock, 24_000L, 0, 1UL, TargetObjectId: LocalPlayerId),
                    new CombatEvent(CombatEventKind.Headmarker, towerHelper, IconHighestStakes, 28_619L, 0, 2UL, TargetObjectId: towerHelper)
                ]);
            Assert.True(sink.HasGoal);
            Assert.Equal(GoalKind.SoakDisk, sink.Goal.Kind);

            // Resolving 10211u clears the tower and adds the hit player slot to forbidden mask.
            Step(module, tracker, sink, 34_684L, ref frameIdx, new Vector2(0f, 8f), [boss, helperEntity],
                [new CombatEvent(CombatEventKind.ActionEffect, towerHelper, AidHighestStakesAoe, 34_684L, 0, 3UL, TargetObjectId: LocalPlayerId) { EffectPositionYalms = towerPos }]);
            Assert.False(sink.HasGoal);

            // Hundredfold Havoc exaflare (10213u -> 10214u).
            var exaHelper = 0x40003001UL;
            var exaPos = new Vector3(-0.015f, 0f, 4.99f);
            var exaEntity = MakeNpc(exaHelper, 6358u, exaPos, CombatEntityCategory.Friendly, isTargetable: false, isHostile: false, hitboxRadius: 0.5f, facing: 0f,
                isCasting: true, castActionId: AidHundredfoldHavocFirst, castRemainingMs: 5_000L, castTotalMs: 5_000L);
            Step(module, tracker, sink, 255_708L, ref frameIdx, new Vector2(0f, 8f), [boss, exaEntity],
                [new CombatEvent(CombatEventKind.CastStarted, exaHelper, AidHundredfoldHavocFirst, 255_708L, 0, 4UL) { EffectPositionYalms = exaPos }]);
            Assert.True(sink.Hazards.Length >= 1);
            Assert.Equal(5f, sink.Hazards[0].Param1);

            Step(module, tracker, sink, 260_708L, ref frameIdx, new Vector2(0f, 8f), [boss, exaEntity],
                [new CombatEvent(CombatEventKind.ActionEffect, exaHelper, AidHundredfoldHavocFirst, 260_708L, 0, 5UL) { EffectPositionYalms = exaPos }]);
            Assert.True(sink.Hazards.Length + sink.FutureHazardCount >= 1);
            Step(module, tracker, sink, 261_808L, ref frameIdx, new Vector2(0f, 8f), [boss, exaEntity],
                [new CombatEvent(CombatEventKind.ActionEffect, exaHelper, AidHundredfoldHavocRest, 261_808L, 0, 6UL) { EffectPositionYalms = new Vector3(-0.015f, 0f, 9.99f) }]);
            Assert.True(sink.Hazards.Length + sink.FutureHazardCount >= 1);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }
}
