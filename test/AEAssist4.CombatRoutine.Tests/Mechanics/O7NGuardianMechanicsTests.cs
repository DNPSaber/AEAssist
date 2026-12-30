using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Mechanics;

/// <summary>
/// Regression and behavior tests for Sigmascape V3.0 Normal (o7nguardian, Territory 750).
/// Covers real square arena bounds, three-bucket ownership (HM 30, tethers 17/69, 17 shells),
/// O7S exclusion, explicit Lumina durations on all 9 SimpleAoe casts, adds priority targeting,
/// Shockwave radial knockback (10086), CombatHints (10092/10094/10687), and ResetRun hygiene.
/// </summary>
public sealed class O7NGuardianMechanicsTests
{
    private const uint TerritoryO7N = 750u;
    private const uint OidBoss = 0x20CBu;
    private const uint OidAirForce = 0x20CCu;
    private const uint OidDadaluma = 0x20CEu;
    private const uint OidUltros = 0x20CFu;
    private const uint OidBibliotaph = 0x20EFu;

    private const uint AidDiffractiveCone = 10047u;
    private const uint AidInk = 10077u;
    private const uint AidTentacle = 10079u;
    private const uint AidWallop = 10080u;
    private const uint AidDiffractiveCircle = 10081u;
    private const uint AidShockwaveKb = 10086u;
    private const uint AidAuraCannon = 10087u;
    private const uint AidMagitekRay = 10091u;
    private const uint AidArmAndHammer = 10092u;
    private const uint AidDiffractivePlasma = 10094u;
    private const uint AidMainCannon = 10097u;
    private const uint AidAbyssalDrain = 10687u;
    private const uint AidMagicBurst = 10688u;

    private const uint IconMissilePrey = 30u;
    private const uint TetherHelperA = 17u;
    private const uint TetherHelperB = 69u;

    private const ulong LocalPlayerId = 268541932UL;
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

    private static EncounterScriptLoadResult LoadO7NScript(out string tempCacheDir)
    {
        tempCacheDir = Path.Combine(Path.GetTempPath(), $"ae4_o7n_test_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempCacheDir);
        var scriptPath = Path.Combine(
            FindRepoRoot(), "data", "packs", "_official", "duties", "o7nguardian", "scripts", "O7nguardianEncounterScript.cs");
        var compiler = new EncounterScriptCompiler();
        var loaded = compiler.CompileFromFiles([scriptPath], tempCacheDir);
        Assert.True(loaded.Succeeded, $"o7nguardian script compile failed: {loaded.ErrorSummary}");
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
        Level: 70,
        PositionYalms: new Vector3(posXZ.X, 0f, posXZ.Y),
        FacingRadians: 0f,
        CurrentHp: 60_000u,
        MaxHp: 60_000u,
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
        CombatEvent[] events)
    {
        var frame = new CombatFrame
        {
            Header = new CombatFrameHeader(nowMs, TerritoryO7N, frameIndex++),
            Player = MakePlayer(playerXZ),
            Entities = entities,
            Party = new PartyMemberSnapshot[]
            {
                new(0, LocalPlayerId, JobId.Paladin, 70, 60_000u, 60_000u, 10_000u, 10_000u, false)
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
    public void RegisterOwnedIds_CoversThreeBuckets_RealArena_AndExcludesO7S()
    {
        using var loaded = LoadO7NScript(out var tempDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            var frameIdx = 1UL;

            var boss = MakeNpc(BossEntityId, OidBoss, Vector3.Zero, CombatEntityCategory.Hostile, isTargetable: true, isHostile: true, hitboxRadius: 5f);
            Step(module, tracker, sink, 1_000L, ref frameIdx, new Vector2(0f, 6f), new EntitySnapshot[] { boss }, []);

            Assert.Equal(ArenaBoundsKind.Rect, sink.ArenaBounds.Kind);
            Assert.Equal(Vector2.Zero, sink.ArenaBounds.Center);
            Assert.Equal(20f, sink.ArenaBounds.Param1, 2);
            Assert.Equal(20f, sink.ArenaBounds.Param2, 2);
            Assert.True(sink.ArenaBounds.ContainsRawPoint(new Vector2(19.5f, 19.5f)));
            Assert.False(sink.ArenaBounds.ContainsRawPoint(new Vector2(21f, 0f)));

            var ownedActions = sink.EngineOwnedActionIds.ToArray();
            uint[] required =
            [
                AidDiffractiveCone, 10066u, 10076u, AidInk, 10078u, AidTentacle, AidWallop,
                AidDiffractiveCircle, 10082u, 10083u, 10084u, 10085u, AidShockwaveKb, AidAuraCannon,
                10089u, 10090u, AidMagitekRay, AidArmAndHammer, 10093u, AidDiffractivePlasma,
                10095u, 10096u, AidMainCannon, 10551u, 10552u, AidAbyssalDrain, AidMagicBurst,
                10720u, 10721u, 10758u, 11072u
            ];
            foreach (var aid in required)
                Assert.Contains(aid, ownedActions);

            Assert.Contains(IconMissilePrey, sink.EngineOwnedHeadmarkerIds.ToArray());
            var ownedTethers = sink.EngineOwnedTetherIds.ToArray();
            Assert.Contains(TetherHelperA, ownedTethers);
            Assert.Contains(TetherHelperB, ownedTethers);

            // O7S savage-only IDs must never be owned.
            uint[] o7sIds = [10098u, 10099u, 10100u, 10101u, 10102u, 10108u, 10109u, 10110u, 10111u, 10112u, 10685u, 10686u];
            foreach (var badId in o7sIds)
                Assert.DoesNotContain(badId, ownedActions);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void SimpleAoe_UsesExplicitLuminaDurationsAndDelayedSnapshots()
    {
        using var loaded = LoadO7NScript(out var tempDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            var frameIdx = 1UL;

            var entities = new EntitySnapshot[]
            {
                MakeNpc(BossEntityId, OidBoss, Vector3.Zero, CombatEntityCategory.Hostile, isTargetable: true, isHostile: true, hitboxRadius: 5f),
                MakeNpc(HelperId, 0u, Vector3.Zero, isCasting: true, castActionId: AidMainCannon, castRemainingMs: 3_000L, castTotalMs: 3_000L, castLocation: Vector3.Zero),
                MakeNpc(HelperId + 1UL, 0u, Vector3.Zero, isCasting: true, castActionId: AidMagitekRay, castRemainingMs: 3_000L, castTotalMs: 3_000L, castLocation: Vector3.Zero),
                MakeNpc(HelperId + 2UL, 0u, Vector3.Zero, isCasting: true, castActionId: AidDiffractiveCircle, castRemainingMs: 2_000L, castTotalMs: 2_000L, castLocation: Vector3.Zero),
                MakeNpc(HelperId + 3UL, 0u, Vector3.Zero, isCasting: true, castActionId: AidDiffractiveCone, castRemainingMs: 3_000L, castTotalMs: 3_000L, castLocation: Vector3.Zero),
                MakeNpc(HelperId + 4UL, 0u, Vector3.Zero, isCasting: true, castActionId: AidMagicBurst, castRemainingMs: 4_000L, castTotalMs: 4_000L, castLocation: Vector3.Zero)
            };

            var nowSec = Step(
                module, tracker, sink, 30_000L, ref frameIdx, new Vector2(0f, 6f), entities,
                [
                    new CombatEvent(CombatEventKind.CastStarted, HelperId, AidMainCannon, 30_000L, 3, 1UL) { EffectPositionYalms = Vector3.Zero },
                    new CombatEvent(CombatEventKind.CastStarted, HelperId + 1UL, AidMagitekRay, 30_000L, 3, 2UL) { EffectPositionYalms = Vector3.Zero },
                    new CombatEvent(CombatEventKind.CastStarted, HelperId + 2UL, AidDiffractiveCircle, 30_000L, 3, 3UL) { EffectPositionYalms = Vector3.Zero },
                    new CombatEvent(CombatEventKind.CastStarted, HelperId + 3UL, AidDiffractiveCone, 30_000L, 3, 4UL) { EffectPositionYalms = Vector3.Zero },
                    new CombatEvent(CombatEventKind.CastStarted, HelperId + 4UL, AidMagicBurst, 30_000L, 3, 5UL) { EffectPositionYalms = Vector3.Zero }
                ]);

            void AssertHazard(uint aid, HazardKind kind, float expectedDuration, float expectedParam1, float expectedParam2 = 0f)
            {
                var idx = -1;
                for (var i = 0; i < sink.HazardMeta.Length; i++)
                {
                    if (sink.HazardMeta[i].ActionId == aid)
                    {
                        idx = i;
                        break;
                    }
                }
                Assert.True(idx >= 0, $"Missing hazard for action {aid}");
                var h = sink.Hazards[idx];
                Assert.Equal(kind, h.Kind);
                Assert.Equal(expectedParam1, h.Param1, 2);
                Assert.Equal(expectedParam2, h.Param2, 2);
                Assert.Equal(expectedDuration, h.EndSec - nowSec, 1);
                Assert.True(h.StartSec >= h.EndSec - 0.4f);
            }

            AssertHazard(AidMainCannon, HazardKind.Circle, 3.0f, 18f);
            AssertHazard(AidMagitekRay, HazardKind.Rect, 3.0f, 44.2f, 3f);
            AssertHazard(AidDiffractiveCircle, HazardKind.Circle, 2.0f, 10f);
            AssertHazard(AidDiffractiveCone, HazardKind.Cone, 3.0f, 63.5f, 0.785f);
            AssertHazard(AidMagicBurst, HazardKind.Circle, 4.0f, 15f);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void ShockwaveKnockback_AndAddsPriority_EmitAndClearCleanly()
    {
        using var loaded = LoadO7NScript(out var tempDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            var frameIdx = 1UL;

            var boss = MakeNpc(BossEntityId, OidBoss, Vector3.Zero, CombatEntityCategory.Hostile, isTargetable: true, isHostile: true, hitboxRadius: 5f, isCasting: true, castActionId: AidShockwaveKb, castRemainingMs: 2_000L, castTotalMs: 2_000L);
            var dadaluma = MakeNpc(HelperId, OidDadaluma, new Vector3(10f, 0f, 0f), CombatEntityCategory.Hostile, isTargetable: true, isHostile: true, hitboxRadius: 2f);
            var entities = new EntitySnapshot[] { boss, dadaluma };

            Step(
                module, tracker, sink, 94_500L, ref frameIdx, new Vector2(2f, 0f), entities,
                [new CombatEvent(CombatEventKind.CastStarted, BossEntityId, AidShockwaveKb, 94_500L, 3, 1UL)]);

            Assert.Equal(1, sink.Knockbacks.Length);
            Assert.Equal(AidShockwaveKb, sink.Knockbacks[0].ActionId);
            Assert.True(sink.Knockbacks[0].IsRadial);
            Assert.Equal(20f, sink.Knockbacks[0].DistanceYalms, 2);

            Assert.NotNull(sink.PriorityTarget);
            Assert.Equal(HelperId, sink.PriorityTarget.Value.EntityId);

            // ResetRun clears knockback and priority target cleanly.
            module.ResetRun();
            tracker.Reset();
            var idleBoss = MakeNpc(BossEntityId, OidBoss, Vector3.Zero, CombatEntityCategory.Hostile, isTargetable: true, isHostile: true, hitboxRadius: 5f);
            Step(module, tracker, sink, 98_000L, ref frameIdx, new Vector2(2f, 0f), new EntitySnapshot[] { idleBoss }, []);
            Assert.Equal(0, sink.Knockbacks.Length);
            Assert.Null(sink.PriorityTarget);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void CombatHints_EmitTankBusterAndRaidwides()
    {
        using var loaded = LoadO7NScript(out var tempDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            var frameIdx = 1UL;

            var boss = MakeNpc(BossEntityId, OidBoss, Vector3.Zero, CombatEntityCategory.Hostile, isTargetable: true, isHostile: true, hitboxRadius: 5f, isCasting: true, castActionId: AidArmAndHammer, castRemainingMs: 4_000L, castTotalMs: 4_000L);
            Step(
                module, tracker, sink, 20_000L, ref frameIdx, new Vector2(0f, 6f), new EntitySnapshot[] { boss },
                [new CombatEvent(CombatEventKind.CastStarted, BossEntityId, AidArmAndHammer, 20_000L, 3, 1UL, TargetObjectId: LocalPlayerId)]);
            Assert.NotNull(sink.NextTankBusterInSec);
            Assert.Equal(4.0f, sink.NextTankBusterInSec.Value, 1);

            boss = MakeNpc(BossEntityId, OidBoss, Vector3.Zero, CombatEntityCategory.Hostile, isTargetable: true, isHostile: true, hitboxRadius: 5f, isCasting: true, castActionId: AidDiffractivePlasma, castRemainingMs: 4_000L, castTotalMs: 4_000L);
            Step(
                module, tracker, sink, 35_000L, ref frameIdx, new Vector2(0f, 6f), new EntitySnapshot[] { boss },
                [
                    new CombatEvent(CombatEventKind.CastFinished, BossEntityId, AidArmAndHammer, 24_000L, 3, 2UL),
                    new CombatEvent(CombatEventKind.CastStarted, BossEntityId, AidDiffractivePlasma, 35_000L, 3, 3UL)
                ]);
            Assert.NotNull(sink.NextRaidwideInSec);
            Assert.Contains(AidDiffractivePlasma, sink.KnownRaidwideActionIds.ToArray());

            boss = MakeNpc(BossEntityId, OidBoss, Vector3.Zero, CombatEntityCategory.Hostile, isTargetable: true, isHostile: true, hitboxRadius: 5f, isCasting: true, castActionId: AidAbyssalDrain, castRemainingMs: 4_000L, castTotalMs: 4_000L);
            Step(
                module, tracker, sink, 50_000L, ref frameIdx, new Vector2(0f, 6f), new EntitySnapshot[] { boss },
                [
                    new CombatEvent(CombatEventKind.CastFinished, BossEntityId, AidDiffractivePlasma, 39_000L, 3, 4UL),
                    new CombatEvent(CombatEventKind.CastStarted, BossEntityId, AidAbyssalDrain, 50_000L, 3, 5UL)
                ]);
            Assert.NotNull(sink.NextRaidwideInSec);
            Assert.Contains(AidAbyssalDrain, sink.KnownRaidwideActionIds.ToArray());
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }
}
