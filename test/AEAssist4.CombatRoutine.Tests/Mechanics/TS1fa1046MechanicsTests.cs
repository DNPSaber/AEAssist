using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Mechanics;

/// <summary>
/// Unit regression tests for <c>t_s1fa_1046</c> (The Navel 4p MSQ, Territory 1046, CFC 57):
/// verifies Circle(0,0,20) bounds, 4p ownership (excluding 8p t07titanh and ex3titan IDs),
/// explicit Lumina SimpleAoe durations/origins (973u 3.5s, 650u 3.0s SourceActor, 651u 4.5s),
/// boss-scoped Rock Buster 641u cleave, Granite Gaol/Heart add priorities + enrage hint, and ResetRun cleanup.
/// </summary>
public sealed class TS1fa1046MechanicsTests
{
    private const uint TerritoryNavel4p = 1046u;
    private const uint OidTitan = 0xF6u;
    private const uint OidGraniteGaol = 0x5A4u;
    private const uint OidTitansHeart = 0x5E3u;

    private const uint AidRockBuster = 641u;
    private const uint AidTumult = 642u;
    private const uint AidWeightCastShell = 644u;
    private const uint AidGraniteGaol = 645u;
    private const uint AidBombRockTrigger = 646u;
    private const uint AidLandslide = 650u;
    private const uint AidGeocrush = 651u;
    private const uint AidEarthenFury = 652u;
    private const uint AidWeightOfTheLand = 973u;

    private const ulong SelfPlayerId = 0x1000_0001UL;
    private const ulong Ally1Id = 0x1000_0002UL;
    private const ulong BossEntityId = 0x4000_0100UL;
    private const ulong GaolEntityId = 0x4000_0200UL;
    private const ulong HeartEntityId = 0x4000_0300UL;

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

    private static EncounterScriptLoadResult LoadScript(out string tempCacheDir)
    {
        tempCacheDir = Path.Combine(Path.GetTempPath(), $"ae4_ts1fa1046_test_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempCacheDir);
        var scriptPath = Path.Combine(
            FindRepoRoot(), "data", "packs", "_official", "duties", "t_s1fa_1046", "scripts", "TS1fa1046EncounterScript.cs");
        var compiler = new EncounterScriptCompiler();
        var loaded = compiler.CompileFromFiles([scriptPath], tempCacheDir);
        Assert.True(loaded.Succeeded, $"t_s1fa_1046 script compile failed: {loaded.ErrorSummary}");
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
            // Ignore transient temp cleanup failures.
        }
    }

    private static bool ContainsId(ReadOnlySpan<uint> span, uint target)
    {
        for (var i = 0; i < span.Length; i++)
        {
            if (span[i] == target)
                return true;
        }
        return false;
    }

    private static EntitySnapshot MakeNpc(
        ulong entityId,
        uint dataId,
        Vector2 posXZ,
        float facingRad = 0f,
        bool isDead = false,
        ulong? currentTargetObjectId = null) => new(
        ObjectId: entityId,
        DataId: dataId,
        Category: CombatEntityCategory.Hostile,
        PositionYalms: new Vector3(posXZ.X, 0f, posXZ.Y),
        HitboxRadiusYalms: 3f,
        FacingRadians: facingRad,
        IsMoving: false,
        IsCasting: false,
        CastActionId: null,
        CastRemainingMs: null,
        IsTargetable: !isDead,
        IsHostile: true,
        IsDead: isDead,
        InCombat: true,
        CurrentHp: isDead ? 0u : 250_000u,
        MaxHp: 250_000u,
        CurrentMp: 0u,
        MaxMp: 0u,
        CurrentTargetObjectId: currentTargetObjectId ?? SelfPlayerId)
    {
        ObjectKind = EntityObjectKind.BattleNpc
    };

    private static float Step(
        EncounterModule module,
        EncounterWorldTracker tracker,
        EncounterMechanicSink sink,
        long nowMs,
        ref ulong frameIdx,
        Vector2 playerXZ,
        Vector2 allyXZ,
        EntitySnapshot[] entities,
        CombatEvent[] events)
    {
        var frame = new CombatFrame
        {
            Header = new CombatFrameHeader(nowMs, TerritoryNavel4p, frameIdx++),
            Player = new PlayerSnapshot(
                ObjectId: SelfPlayerId,
                JobId: JobId.Paladin,
                Level: 34,
                PositionYalms: new Vector3(playerXZ.X, 0f, playerXZ.Y),
                FacingRadians: 0f,
                CurrentHp: 3_500u,
                MaxHp: 3_500u,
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
            },
            Entities = entities,
            Party = new PartyMemberSnapshot[]
            {
                new(0, SelfPlayerId, JobId.Paladin, 34, 3_500u, 3_500u, 10_000u, 10_000u, false)
                {
                    Role = JobRole.Tank,
                    PositionYalms = new Vector3(playerXZ.X, 0f, playerXZ.Y)
                },
                new(1, Ally1Id, JobId.WhiteMage, 34, 2_500u, 2_500u, 10_000u, 10_000u, false)
                {
                    Role = JobRole.Healer,
                    PositionYalms = new Vector3(allyXZ.X, 0f, allyXZ.Y)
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
    public void OwnedIds_AndBounds_ExcludeHardAndEx3Ids()
    {
        using var loaded = LoadScript(out var tempDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            ulong frameIdx = 1UL;

            Step(module, tracker, sink, 1_000L, ref frameIdx,
                new Vector2(0f, 6f), new Vector2(8f, 0f),
                new EntitySnapshot[] { MakeNpc(BossEntityId, OidTitan, new Vector2(0f, 0f)) },
                Array.Empty<CombatEvent>());

            var bounds = sink.ArenaBounds;
            Assert.Equal(ArenaBoundsKind.Circle, bounds.Kind);
            Assert.Equal(new Vector2(0f, 0f), bounds.Center);
            Assert.Equal(20f, bounds.Param1, 2);
            Assert.True(bounds.ContainsRawPoint(new Vector2(19f, 0f)));
            Assert.False(bounds.ContainsRawPoint(new Vector2(21f, 0f)));

            uint[] expectedOwned =
            [
                AidRockBuster, AidTumult, AidWeightCastShell, AidGraniteGaol,
                AidBombRockTrigger, AidLandslide, AidGeocrush, AidEarthenFury,
                AidWeightOfTheLand, 653u, 654u, 655u
            ];
            for (var i = 0; i < expectedOwned.Length; i++)
                Assert.True(ContainsId(sink.EngineOwnedActionIds, expectedOwned[i]), $"Missing owned ActionId {expectedOwned[i]}");

            // Exclude 8p t07titanh (including reused 643u), ex3titan, and unrelated adjacent IDs.
            uint[] forbiddenIds =
            [
                643u, 647u, 648u, 649u,
                1052u, 1360u, 1361u, 1362u, 1363u, 1364u, 1365u, 1366u,
                1463u, 1464u, 1470u, 28266u
            ];
            for (var i = 0; i < forbiddenIds.Length; i++)
                Assert.False(ContainsId(sink.EngineOwnedActionIds, forbiddenIds[i]), $"Forbidden ID {forbiddenIds[i]} leaked");

            Assert.Equal(0, sink.EngineOwnedHeadmarkerIds.Length);
            Assert.Equal(0, sink.EngineOwnedTetherIds.Length);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void SimpleAoe_UsesVerifiedLuminaDurationsAndSourceActorLandslide()
    {
        using var loaded = LoadScript(out var tempDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            ulong frameIdx = 1UL;
            ulong seq = 1UL;

            var nowSec = Step(module, tracker, sink, 10_000L, ref frameIdx,
                new Vector2(0f, 6f), new Vector2(8f, 0f),
                new EntitySnapshot[] { MakeNpc(BossEntityId, OidTitan, new Vector2(3f, -2f)) },
                [
                    new CombatEvent(CombatEventKind.CastStarted, BossEntityId, AidWeightOfTheLand, 10_000L, 0, seq++, TargetObjectId: Ally1Id)
                    {
                        EffectPositionYalms = new Vector3(8f, 0f, 0f)
                    },
                    new CombatEvent(CombatEventKind.CastStarted, BossEntityId, AidLandslide, 10_000L, 0, seq++, TargetObjectId: Ally1Id),
                    new CombatEvent(CombatEventKind.CastStarted, BossEntityId, AidGeocrush, 10_000L, 0, seq++, TargetObjectId: BossEntityId)
                    {
                        EffectPositionYalms = new Vector3(0f, 0f, 0f)
                    }
                ]);

            var matched = 0;
            for (var i = 0; i < sink.Hazards.Length; i++)
            {
                var h = sink.Hazards[i];
                var dur = h.EndSec - nowSec;
                switch (sink.HazardMeta[i].ActionId)
                {
                    case AidWeightOfTheLand:
                        Assert.Equal(HazardKind.Circle, h.Kind);
                        Assert.Equal(6f, h.Param1, 2);
                        Assert.Equal(3.5f, dur, 2);
                        matched++;
                        break;
                    case AidLandslide:
                        Assert.Equal(HazardKind.Rect, h.Kind);
                        Assert.Equal(new Vector2(3f, -2f), h.Origin);
                        Assert.Equal(3.0f, dur, 2);
                        matched++;
                        break;
                    case AidGeocrush:
                        Assert.Equal(HazardKind.Circle, h.Kind);
                        Assert.Equal(18f, h.Param1, 2);
                        Assert.Equal(4.5f, dur, 2);
                        matched++;
                        break;
                }
            }
            Assert.Equal(3, matched);

            Step(module, tracker, sink, 15_000L, ref frameIdx,
                new Vector2(0f, 6f), new Vector2(8f, 0f),
                new EntitySnapshot[] { MakeNpc(BossEntityId, OidTitan, new Vector2(3f, -2f)) },
                [
                    new CombatEvent(CombatEventKind.CastFinished, BossEntityId, AidWeightOfTheLand, 15_000L, 0, seq++, TargetObjectId: Ally1Id),
                    new CombatEvent(CombatEventKind.CastFinished, BossEntityId, AidLandslide, 15_000L, 0, seq++, TargetObjectId: Ally1Id),
                    new CombatEvent(CombatEventKind.CastFinished, BossEntityId, AidGeocrush, 15_000L, 0, seq++, TargetObjectId: BossEntityId)
                ]);
            Assert.Equal(0, sink.Hazards.Length);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void RockBuster_BossScoped_AddPriorities_HeartEnrage_AndResetRun_WorkCleanly()
    {
        using var loaded = LoadScript(out var tempDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            ulong frameIdx = 1UL;

            // Granite Gaol and Heart targeting ally must NOT emit boss Rock Buster (641u).
            Step(module, tracker, sink, 20_000L, ref frameIdx,
                new Vector2(-4f, 4f), new Vector2(8f, 0f),
                new EntitySnapshot[]
                {
                    MakeNpc(GaolEntityId, OidGraniteGaol, new Vector2(2f, 2f), currentTargetObjectId: Ally1Id),
                    MakeNpc(HeartEntityId, OidTitansHeart, new Vector2(0f, -2f), currentTargetObjectId: Ally1Id)
                },
                Array.Empty<CombatEvent>());

            Assert.Equal(0, sink.Hazards.Length);
            Assert.True(sink.PriorityTargets.Length >= 2);
            Assert.Contains(AidEarthenFury, sink.KnownRaidwideActionIds.ToArray());

            // Boss targeting ally emits Rock Buster (641u) cone cleave.
            Step(module, tracker, sink, 21_000L, ref frameIdx,
                new Vector2(-4f, 4f), new Vector2(8f, 0f),
                new EntitySnapshot[] { MakeNpc(BossEntityId, OidTitan, new Vector2(0f, 0f), currentTargetObjectId: Ally1Id) },
                Array.Empty<CombatEvent>());
            Assert.Equal(1, sink.Hazards.Length);
            Assert.Equal(AidRockBuster, sink.HazardMeta[0].ActionId);

            module.ResetRun();
            Step(module, tracker, sink, 22_000L, ref frameIdx,
                new Vector2(-4f, 4f), new Vector2(8f, 0f),
                new EntitySnapshot[] { MakeNpc(BossEntityId, OidTitan, new Vector2(0f, 0f)) },
                Array.Empty<CombatEvent>());
            Assert.Equal(0, sink.Hazards.Length);
            Assert.Null(sink.NextRaidwideInSec);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }
}
