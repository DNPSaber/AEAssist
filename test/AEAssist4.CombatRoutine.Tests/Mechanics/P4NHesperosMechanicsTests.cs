using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Mechanics;

/// <summary>
/// Regression and behavior tests for Asphodelos: The Fourth Circle Normal (p4nhesperos, Territory 1008).
/// Covers three-bucket ownership, headmarkers (96/218/312/313), tether (17), Belone towers (27204/27205/27206),
/// Well Mekhane knockback (27194), and Acid Mekhane spread suppression (96/27192).
/// </summary>
public sealed class P4NHesperosMechanicsTests
{
    private const uint TerritoryP4N = 1008u;
    private const uint BossDataId = 0x3602u;      // 13826 Hesperos (Normal)
    private const uint HelperDataId = 13827u;

    private const uint AidAcidSpread = 27192u;
    private const uint AidLavaStack = 27193u;
    private const uint AidWellKb = 27194u;
    private const uint AidLevinstrikeProx = 27195u;
    private const uint AidBloodrake = 27200u;
    private const uint AidBeloneTowerA = 27204u;
    private const uint AidBeloneTowerB = 27205u;
    private const uint AidBeloneTowerC = 27206u;
    private const uint AidShiftingCone = 27214u;
    private const uint AidHellskewer = 27215u;
    private const uint AidElegantTb = 27216u;
    private const uint AidDecollation = 27217u;
    private const uint AidShiftingKb = 28082u;

    private const uint IconAcidSpread = 96u;
    private const uint IconElegantTb = 218u;
    private const uint IconShiftingCape = 312u;
    private const uint IconShiftingSword = 313u;
    private const uint TetherOrb = 17u;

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

    private static EncounterScriptLoadResult LoadP4NScript(out string tempCacheDir)
    {
        tempCacheDir = Path.Combine(Path.GetTempPath(), $"ae4_p4n_test_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempCacheDir);
        var scriptPath = Path.Combine(
            FindRepoRoot(), "data", "packs", "_official", "duties", "p4nhesperos", "scripts", "P4nhesperosEncounterScript.cs");
        var compiler = new EncounterScriptCompiler();
        var loaded = compiler.CompileFromFiles([scriptPath], tempCacheDir);
        Assert.True(loaded.Succeeded, $"p4nhesperos script compile failed: {loaded.ErrorSummary}");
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
        Level: 90,
        PositionYalms: new Vector3(posXZ.X, 0f, posXZ.Y),
        FacingRadians: 0f,
        CurrentHp: 150_000u,
        MaxHp: 150_000u,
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
        Vector3? castLocation = null) => new(
        ObjectId: objectId,
        DataId: dataId,
        Category: category,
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
            Header = new CombatFrameHeader(nowMs, TerritoryP4N, frameIndex++),
            Player = MakePlayer(playerXZ),
            Entities = entities,
            Party = party ?? new PartyMemberSnapshot[]
            {
                new(0, LocalPlayerId, JobId.Paladin, 90, 150_000u, 150_000u, 10_000u, 10_000u, false)
                {
                    Role = JobRole.Tank,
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
    public void RegisterOwnedIds_CoversAllThreeBucketsAndArenaBounds()
    {
        using var loaded = LoadP4NScript(out var tempDir);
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

            Assert.Equal(ArenaBoundsKind.Rect, sink.ArenaBounds.Kind);
            Assert.Equal(20f, sink.ArenaBounds.Param1);
            Assert.Equal(20f, sink.ArenaBounds.Param2);

            var ownedActions = sink.EngineOwnedActionIds.ToArray();
            var ownedIcons = sink.EngineOwnedHeadmarkerIds.ToArray();
            var ownedTethers = sink.EngineOwnedTetherIds.ToArray();

            Assert.Contains(AidAcidSpread, ownedActions);
            Assert.Contains(AidLavaStack, ownedActions);
            Assert.Contains(AidWellKb, ownedActions);
            Assert.Contains(AidLevinstrikeProx, ownedActions);
            Assert.Contains(AidBloodrake, ownedActions);
            Assert.Contains(AidBeloneTowerA, ownedActions);
            Assert.Contains(AidBeloneTowerB, ownedActions);
            Assert.Contains(AidBeloneTowerC, ownedActions);
            Assert.Contains(AidShiftingCone, ownedActions);
            Assert.Contains(AidHellskewer, ownedActions);
            Assert.Contains(AidElegantTb, ownedActions);
            Assert.Contains(AidDecollation, ownedActions);
            Assert.Contains(AidShiftingKb, ownedActions);

            Assert.Contains(IconAcidSpread, ownedIcons);
            Assert.Contains(IconElegantTb, ownedIcons);
            Assert.Contains(IconShiftingCape, ownedIcons);
            Assert.Contains(IconShiftingSword, ownedIcons);
            Assert.Contains(TetherOrb, ownedTethers);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void BeloneTowers_EmitSoakDiskAndClearOnCastFinished()
    {
        using var loaded = LoadP4NScript(out var tempDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            var frameIdx = 1UL;

            var towerPos = new Vector3(110f, 0f, 110f);
            EntitySnapshot[] casting = new EntitySnapshot[]
            {
                MakeNpc(BossEntityId, BossDataId, new Vector3(100f, 0f, 100f), CombatEntityCategory.Hostile, isTargetable: true, isHostile: true, hitboxRadius: 5f),
                MakeNpc(HelperId, HelperDataId, towerPos, isCasting: true, castActionId: AidBeloneTowerA, castRemainingMs: 9_700L, castTotalMs: 9_700L, castLocation: towerPos)
            };
            Step(module, tracker, sink, 209_600L, ref frameIdx, new Vector2(100f, 100f), casting,
                [new CombatEvent(CombatEventKind.CastStarted, HelperId, AidBeloneTowerA, 209_600L, 3, 1UL)]);

            Assert.True(sink.HasGoal);
            Assert.Equal(GoalHintKind.SoakDisk, sink.LastGoalHintKind);
            Assert.Equal(GoalSpec.ComputeSafeSoakRadius(4f), sink.Goal.MaxRangeYalms, precision: 3);
            Assert.Equal(new Vector2(110f, 110f), sink.Goal.TargetPosition);
            Assert.Equal(0, sink.Hazards.Length);

            var idle = new EntitySnapshot[]
            {
                MakeNpc(BossEntityId, BossDataId, new Vector3(100f, 0f, 100f), CombatEntityCategory.Hostile, isTargetable: true, isHostile: true, hitboxRadius: 5f),
                MakeNpc(HelperId, HelperDataId, towerPos)
            };
            Step(module, tracker, sink, 219_500L, ref frameIdx, new Vector2(110f, 110f), idle,
                [new CombatEvent(CombatEventKind.CastFinished, HelperId, AidBeloneTowerA, 219_500L, 3, 2UL)]);
            Assert.False(sink.HasGoal);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void WellMekhane_EmitsRadialKnockbackAndClearsOnFinish()
    {
        using var loaded = LoadP4NScript(out var tempDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            var frameIdx = 1UL;

            var center = new Vector3(100f, 0f, 100f);
            EntitySnapshot[] casting = new EntitySnapshot[]
            {
                MakeNpc(BossEntityId, BossDataId, center, CombatEntityCategory.Hostile, isTargetable: true, isHostile: true, hitboxRadius: 5f),
                MakeNpc(HelperId, HelperDataId, center, isCasting: true, castActionId: AidWellKb, castRemainingMs: 1_000L, castTotalMs: 1_000L, castLocation: center)
            };
            Step(module, tracker, sink, 98_000L, ref frameIdx, new Vector2(105f, 100f), casting,
                [new CombatEvent(CombatEventKind.CastStarted, HelperId, AidWellKb, 98_000L, 3, 1UL)]);

            Assert.Equal(1, sink.Knockbacks.Length);
            Assert.True(sink.Knockbacks[0].IsRadial);
            Assert.Equal(25f, sink.Knockbacks[0].DistanceYalms);

            var idle = new EntitySnapshot[]
            {
                MakeNpc(BossEntityId, BossDataId, center, CombatEntityCategory.Hostile, isTargetable: true, isHostile: true, hitboxRadius: 5f),
                MakeNpc(HelperId, HelperDataId, center)
            };
            Step(module, tracker, sink, 99_200L, ref frameIdx, new Vector2(105f, 100f), idle,
            [
                new CombatEvent(CombatEventKind.CastFinished, HelperId, AidWellKb, 99_200L, 3, 2UL),
                new CombatEvent(CombatEventKind.ActionEffect, HelperId, AidWellKb, 99_210L, 3, 3UL)
            ]);
            Assert.Equal(0, sink.Knockbacks.Length);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void Headmarkers_AcidSpreadAndElegantTankbuster_SuppressDuplicatesAndEmitCleanly()
    {
        using var loaded = LoadP4NScript(out var tempDir);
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
                new(0, LocalPlayerId, JobId.Paladin, 90, 150_000u, 150_000u, 10_000u, 10_000u, false) { Role = JobRole.Tank, PositionYalms = new Vector3(100f, 0f, 100f) },
                new(1, AllyId, JobId.Scholar, 90, 120_000u, 120_000u, 10_000u, 10_000u, false) { Role = JobRole.Healer, PositionYalms = new Vector3(allyPos.X, 0f, allyPos.Y) }
            };

            // Elegant Evisceration (27216 + Icon 218) on local tank: live TB registered, no self-dodge circle.
            Step(module, tracker, sink, 10_900L, ref frameIdx, new Vector2(100f, 100f), entities,
            [
                new CombatEvent(CombatEventKind.Headmarker, LocalPlayerId, IconElegantTb, 10_900L, 4, 1UL, TargetObjectId: LocalPlayerId),
                new CombatEvent(CombatEventKind.CastStarted, BossEntityId, AidElegantTb, 10_910L, 3, 2UL, TargetObjectId: LocalPlayerId)
            ], party: party2);
            Assert.Contains(LocalPlayerId, sink.LiveTankBusterTargetIds.ToArray());
            Assert.Equal(0, sink.Hazards.Length);

            // Acid Mekhane spread (27192 + Icon 96) on ally: single circle attributed to 27192 (5f + 0.5f hitbox = 5.5f).
            module.ResetRun();
            tracker.Reset();
            Step(module, tracker, sink, 161_000L, ref frameIdx, new Vector2(100f, 100f), entities,
            [
                new CombatEvent(CombatEventKind.Headmarker, AllyId, IconAcidSpread, 161_000L, 4, 3UL, TargetObjectId: AllyId),
                new CombatEvent(CombatEventKind.CastStarted, HelperId, AidAcidSpread, 161_010L, 3, 4UL, TargetObjectId: AllyId)
            ], party: party2);
            Assert.Equal(1, sink.Hazards.Length);
            Assert.Equal(HazardKind.Circle, sink.Hazards[0].Kind);
            Assert.Equal(5.5f, sink.Hazards[0].Param1);
            Assert.Equal(AidAcidSpread, sink.HazardMeta[0].ActionId);

            // Clears cleanly on CastFinished (SpreadFromCastComponent contract).
            Step(module, tracker, sink, 166_000L, ref frameIdx, new Vector2(100f, 100f), entities,
                [new CombatEvent(CombatEventKind.CastFinished, HelperId, AidAcidSpread, 166_000L, 3, 5UL, TargetObjectId: AllyId)],
                party: party2);
            Assert.Equal(0, sink.Hazards.Length);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }
}
