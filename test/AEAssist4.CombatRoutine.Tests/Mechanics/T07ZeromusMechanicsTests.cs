using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Mechanics;

/// <summary>
/// Behavior and regression tests for The Abyssal Fracture Normal (t07zeromus, Territory 1168).
/// Covers three-bucket ownership, Chasmic Nails no-Omen 40-deg cones (35628-35632),
/// Flare shared tower (35603, Omen 453), Nostalgia/Dark Matter/Abyssal Nox hints,
/// Prominence Spine 60x5y rect (35606), and reset hygiene.
/// </summary>
public sealed class T07ZeromusMechanicsTests
{
    private const uint TerritoryT07 = 1168u;
    private const uint OidBoss = 0x404Eu;

    private const uint AidSableThreadCharge = 35570u;
    private const uint AidAbyssalNoxCast = 35575u;
    private const uint AidAbyssalNoxResolve = 35592u;
    private const uint AidMeteorImpactProx = 35601u;
    private const uint AidFlareShell = 35602u;
    private const uint AidFlareTower = 35603u;
    private const uint AidProminenceSpine = 35606u;
    private const uint AidNostalgiaShell = 35610u;
    private const uint AidNostalgiaBury1 = 35612u;
    private const uint AidNostalgiaPrimalRoar = 35618u;
    private const uint AidChasmicNailsHit1 = 35628u;
    private const uint AidChasmicNailsHit5 = 35632u;
    private const uint AidDarkMatterShell = 35638u;
    private const uint AidDarkMatterHit = 35639u;
    private const uint AidNoxFirst = 36137u;
    private const uint AidNoxRepeat = 36131u;

    // Omen-backed casts intentionally left to AutoHazardSensor.
    private const uint AidFracturedOmen = 35573u;
    private const uint AidAbyssalEcho = 35578u;
    private const uint AidVisceral1 = 35580u;
    private const uint AidNoxOmen = 35586u;
    private const uint AidBigBangOmen = 35589u;
    private const uint AidDimSurgeRect = 35637u;
    private const uint AidBlackHoleOmen = 36134u;
    private const uint AidBigCrunchOmen = 36144u;
    private const uint AidExplosionOmen = 36147u;

    private const uint IconNoxChasing = 197u;

    private const ulong LocalPlayerId = 0x10000001UL;
    private const ulong BossEntityId = 0x40000100UL;
    private const ulong HelperEntityId = 0x40000200UL;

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

    private static EncounterScriptLoadResult LoadT07ZeromusScript(out string tempCacheDir)
    {
        tempCacheDir = Path.Combine(Path.GetTempPath(), $"ae4_t07z_test_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempCacheDir);
        var scriptPath = Path.Combine(
            FindRepoRoot(), "data", "packs", "_official", "duties", "t07zeromus", "scripts", "T07zeromusEncounterScript.cs");
        var loaded = new EncounterScriptCompiler().CompileFromFiles([scriptPath], tempCacheDir);
        Assert.True(loaded.Succeeded, $"t07zeromus script compile failed: {loaded.ErrorSummary}");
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
        CombatEntityCategory category = CombatEntityCategory.Hostile,
        bool isTargetable = false,
        bool isHostile = true,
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
        HitboxRadiusYalms: isTargetable ? 5f : 0.5f,
        FacingRadians: facingRad,
        IsMoving: false,
        IsCasting: isCasting,
        CastActionId: isCasting ? castActionId : null,
        CastRemainingMs: isCasting ? castRemainingMs : null,
        IsTargetable: isTargetable,
        IsHostile: isHostile,
        IsDead: false,
        InCombat: true,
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
        CombatEvent[] events)
    {
        var party = new PartyMemberSnapshot[]
        {
            new(0, LocalPlayerId, JobId.Paladin, 90, 150_000u, 150_000u, 10_000u, 10_000u, false)
            {
                Role = JobRole.Tank,
                PositionYalms = new Vector3(playerXZ.X, 0f, playerXZ.Y)
            }
        };

        var frame = new CombatFrame
        {
            Header = new CombatFrameHeader(nowMs, TerritoryT07, frameIdx++),
            Player = new PlayerSnapshot(
                LocalPlayerId, JobId.Paladin, 90, new Vector3(playerXZ.X, 0f, playerXZ.Y), 0f,
                150_000u, 150_000u, 10_000u, 10_000u, false, false, null, null, false, true, BossEntityId)
            {
                Role = JobRole.Tank
            },
            Entities = entities,
            Party = party,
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
    public void RegisterOwnedIds_CoversBlindSpotsAndLeavesOmenCastsToAutoSensor()
    {
        using var loaded = LoadT07ZeromusScript(out var tempDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            var frameIdx = 1UL;

            var entities = new EntitySnapshot[]
            {
                MakeNpc(BossEntityId, OidBoss, new Vector3(100f, 0f, 80f), isTargetable: true)
            };
            Step(module, tracker, sink, 1_000L, ref frameIdx, new Vector2(100f, 100f), entities, []);

            Assert.Equal(ArenaBoundsKind.Rect, sink.ArenaBounds.Kind);
            Assert.Equal(new Vector2(100f, 100f), sink.ArenaBounds.Center);
            Assert.Equal(20f, sink.ArenaBounds.Param1);
            Assert.Equal(20f, sink.ArenaBounds.Param2);

            var ownedActions = sink.EngineOwnedActionIds.ToArray();
            var ownedIcons = sink.EngineOwnedHeadmarkerIds.ToArray();
            var ownedTethers = sink.EngineOwnedTetherIds.ToArray();

            uint[] expectedOwnedActions =
            [
                AidSableThreadCharge, AidAbyssalNoxCast, AidAbyssalNoxResolve,
                AidMeteorImpactProx, AidFlareShell, AidFlareTower, AidProminenceSpine,
                AidNostalgiaShell, AidNostalgiaBury1, AidNostalgiaPrimalRoar,
                AidChasmicNailsHit1, AidChasmicNailsHit5,
                AidDarkMatterShell, AidDarkMatterHit, AidNoxFirst, AidNoxRepeat
            ];
            foreach (var aid in expectedOwnedActions)
                Assert.Contains(aid, ownedActions);

            Assert.Contains(IconNoxChasing, ownedIcons);
            Assert.Empty(ownedTethers);

            uint[] expectedAutoSensed =
            [
                AidFracturedOmen, AidAbyssalEcho, AidVisceral1, AidNoxOmen,
                AidBigBangOmen, AidDimSurgeRect, AidBlackHoleOmen,
                AidBigCrunchOmen, AidExplosionOmen
            ];
            foreach (var aid in expectedAutoSensed)
                Assert.DoesNotContain(aid, ownedActions);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void ChasmicNailsConesAndProminenceSpine_EmitExactGeometryAndDelayedSnapshots()
    {
        using var loaded = LoadT07ZeromusScript(out var tempDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            var frameIdx = 1UL;
            var bossPos = new Vector3(100f, 0f, 80f);

            var baseEntities = new EntitySnapshot[]
            {
                MakeNpc(BossEntityId, OidBoss, bossPos, isTargetable: true)
            };
            Step(module, tracker, sink, 10_000L, ref frameIdx, new Vector2(100f, 100f), baseEntities, []);

            var nailEntities = new EntitySnapshot[]
            {
                MakeNpc(BossEntityId, OidBoss, bossPos, isTargetable: true,
                    isCasting: true, castActionId: AidChasmicNailsHit1, castRemainingMs: 7_700L, castTotalMs: 7_700L,
                    castLocation: bossPos, facingRad: 0f)
            };
            var nailStart = new CombatEvent[]
            {
                new(CombatEventKind.CastStarted, BossEntityId, AidChasmicNailsHit1, 10_100L, 1, 1UL) { EffectPositionYalms = bossPos }
            };
            Step(module, tracker, sink, 10_100L, ref frameIdx, new Vector2(100f, 100f), nailEntities, nailStart);

            Assert.Equal(1, sink.Hazards.Length);
            Assert.Equal(HazardKind.Cone, sink.Hazards[0].Kind);
            Assert.Equal(60f, sink.Hazards[0].Param1);
            Assert.True(MathF.Abs(sink.Hazards[0].Param2 - 0.349f) < 0.01f);
            Assert.Equal(AidChasmicNailsHit1, sink.HazardMeta[0].ActionId);
            Assert.True(sink.Hazards[0].StartSec >= sink.Hazards[0].EndSec - 0.5f);

            var nailEnd = new CombatEvent[]
            {
                new(CombatEventKind.CastFinished, BossEntityId, AidChasmicNailsHit1, 17_800L, 2, 2UL)
            };
            Step(module, tracker, sink, 17_800L, ref frameIdx, new Vector2(100f, 100f), baseEntities, nailEnd);
            Assert.Equal(0, sink.Hazards.Length);

            // Prominence Spine 60x5y rect.
            var rectEntities = new EntitySnapshot[]
            {
                MakeNpc(BossEntityId, OidBoss, bossPos, isTargetable: true),
                MakeNpc(HelperEntityId, 0u, bossPos, category: CombatEntityCategory.Friendly, isHostile: false,
                    isCasting: true, castActionId: AidProminenceSpine, castRemainingMs: 5_000L, castTotalMs: 5_000L,
                    castLocation: bossPos, facingRad: 0f)
            };
            var rectStart = new CombatEvent[]
            {
                new(CombatEventKind.CastStarted, HelperEntityId, AidProminenceSpine, 20_000L, 3, 3UL) { EffectPositionYalms = bossPos }
            };
            Step(module, tracker, sink, 20_000L, ref frameIdx, new Vector2(100f, 100f), rectEntities, rectStart);
            Assert.Equal(1, sink.Hazards.Length);
            Assert.Equal(HazardKind.Rect, sink.Hazards[0].Kind);
            Assert.Equal(60f, sink.Hazards[0].Param1);
            Assert.Equal(5f, sink.Hazards[0].Param2);
            Assert.Equal(AidProminenceSpine, sink.HazardMeta[0].ActionId);

            module.ResetRun();
            Step(module, tracker, sink, 21_000L, ref frameIdx, new Vector2(100f, 100f), baseEntities, []);
            Assert.Equal(0, sink.Hazards.Length);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void FlareTowerAndDarkMatterHint_EmitAndClearCleanly()
    {
        using var loaded = LoadT07ZeromusScript(out var tempDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            var frameIdx = 1UL;
            var towerPos = new Vector3(105f, 0f, 105f);

            var baseEntities = new EntitySnapshot[]
            {
                MakeNpc(BossEntityId, OidBoss, new Vector3(100f, 0f, 80f), isTargetable: true)
            };
            Step(module, tracker, sink, 30_000L, ref frameIdx, new Vector2(100f, 100f), baseEntities, []);

            var towerEntities = new EntitySnapshot[]
            {
                MakeNpc(BossEntityId, OidBoss, new Vector3(100f, 0f, 80f), isTargetable: true),
                MakeNpc(HelperEntityId, 0u, towerPos, category: CombatEntityCategory.Friendly, isHostile: false,
                    isCasting: true, castActionId: AidFlareTower, castRemainingMs: 8_000L, castTotalMs: 8_000L, castLocation: towerPos)
            };
            var towerStart = new CombatEvent[]
            {
                new(CombatEventKind.CastStarted, HelperEntityId, AidFlareTower, 30_100L, 1, 1UL) { EffectPositionYalms = towerPos }
            };
            Step(module, tracker, sink, 30_100L, ref frameIdx, new Vector2(100f, 100f), towerEntities, towerStart);

            Assert.True(sink.HasGoal);
            Assert.Equal(GoalHintKind.SoakDisk, sink.LastGoalHintKind);
            Assert.Equal(new Vector2(105f, 105f), sink.Goal.TargetPosition);
            Assert.Equal(GoalSpec.ComputeSafeSoakRadius(5f), sink.Goal.MaxRangeYalms, precision: 3);

            var towerEnd = new CombatEvent[]
            {
                new(CombatEventKind.CastFinished, HelperEntityId, AidFlareTower, 38_100L, 2, 2UL)
            };
            Step(module, tracker, sink, 38_100L, ref frameIdx, new Vector2(100f, 100f), baseEntities, towerEnd);
            Assert.False(sink.HasGoal);

            // Dark Matter tankbuster hint triggers on cast start.
            var tbEntities = new EntitySnapshot[]
            {
                MakeNpc(BossEntityId, OidBoss, new Vector3(100f, 0f, 80f), isTargetable: true,
                    isCasting: true, castActionId: AidDarkMatterShell, castRemainingMs: 4_000L, castTotalMs: 4_000L)
            };
            var tbStart = new CombatEvent[]
            {
                new(CombatEventKind.CastStarted, BossEntityId, AidDarkMatterShell, 40_000L, 3, 3UL)
            };
            Step(module, tracker, sink, 40_000L, ref frameIdx, new Vector2(100f, 100f), tbEntities, tbStart);
            Assert.NotNull(sink.NextTankBusterInSec);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }
}
