using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Mechanics;

/// <summary>
/// Unit regression tests for <c>t06garudah</c> (The Howling Eye Hard, Territory 294, CFC 61):
/// verifies Circle(0,0,22) bounds, contiguous 1379..1390 ownership (excluding EX2 and 4p story IDs),
/// explicit Lumina SimpleAoe durations (1387/1386 3.0s, 1382 2.5s SourceActor),
/// 3.0s LoS durations (1390/1383/1384), boss-scoped Downburst 1380u cleave, Aerial Blast raidwide, and ResetRun cleanup.
/// </summary>
public sealed class T06GarudahMechanicsTests
{
    private const uint TerritoryGarudaH = 294u;
    private const uint OidGaruda = 0xF2u;
    private const uint OidAdd = 0xF3u;

    private const uint AidFriction = 1379u;
    private const uint AidDownburst = 1380u;
    private const uint AidWickedWheel = 1381u;
    private const uint AidSlipstream = 1382u;
    private const uint AidMistralSongCone = 1383u;
    private const uint AidMistralShriek = 1384u;
    private const uint AidAerialBlast = 1385u;
    private const uint AidGreatWhirlwind = 1386u;
    private const uint AidEyeOfTheStorm = 1387u;
    private const uint AidFeatherlance = 1388u;
    private const uint AidThermalTumult = 1389u;
    private const uint AidMistralSongRadial = 1390u;

    private const ulong SelfPlayerId = 0x1000_0001UL;
    private const ulong Ally1Id = 0x1000_0002UL;
    private const ulong BossEntityId = 0x4000_0100UL;
    private const ulong AddEntityId = 0x4000_0200UL;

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
        tempCacheDir = Path.Combine(Path.GetTempPath(), $"ae4_t06garudah_test_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempCacheDir);
        var scriptPath = Path.Combine(
            FindRepoRoot(), "data", "packs", "_official", "duties", "t06garudah", "scripts", "T06garudahEncounterScript.cs");
        var compiler = new EncounterScriptCompiler();
        var loaded = compiler.CompileFromFiles([scriptPath], tempCacheDir);
        Assert.True(loaded.Succeeded, $"t06garudah script compile failed: {loaded.ErrorSummary}");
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
        bool isCasting = false,
        uint? castActionId = null,
        long? castRemainingMs = null,
        ulong? currentTargetObjectId = null) => new(
        ObjectId: entityId,
        DataId: dataId,
        Category: CombatEntityCategory.Hostile,
        PositionYalms: new Vector3(posXZ.X, 0f, posXZ.Y),
        HitboxRadiusYalms: 3f,
        FacingRadians: facingRad,
        IsMoving: false,
        IsCasting: isCasting,
        CastActionId: castActionId,
        CastRemainingMs: castRemainingMs,
        IsTargetable: true,
        IsHostile: true,
        IsDead: false,
        InCombat: true,
        CurrentHp: 800_000u,
        MaxHp: 800_000u,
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
            Header = new CombatFrameHeader(nowMs, TerritoryGarudaH, frameIdx++),
            Player = new PlayerSnapshot(
                ObjectId: SelfPlayerId,
                JobId: JobId.Paladin,
                Level: 50,
                PositionYalms: new Vector3(playerXZ.X, 0f, playerXZ.Y),
                FacingRadians: 0f,
                CurrentHp: 10_000u,
                MaxHp: 10_000u,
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
                new(0, SelfPlayerId, JobId.Paladin, 50, 10_000u, 10_000u, 10_000u, 10_000u, false)
                {
                    Role = JobRole.Tank,
                    PositionYalms = new Vector3(playerXZ.X, 0f, playerXZ.Y)
                },
                new(1, Ally1Id, JobId.WhiteMage, 50, 7_000u, 7_000u, 10_000u, 10_000u, false)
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
    public void OwnedIds_AndBounds_ExcludeEx2And4pStoryIds()
    {
        using var loaded = LoadScript(out var tempDir);
        try
        {
            var module = Assert.IsAssignableFrom<EcsEncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            ulong frameIdx = 1UL;

            Step(module, tracker, sink, 1_000L, ref frameIdx,
                new Vector2(0f, 6f), new Vector2(8f, 0f),
                new EntitySnapshot[] { MakeNpc(BossEntityId, OidGaruda, new Vector2(0f, 0f)) },
                Array.Empty<CombatEvent>());

            var bounds = sink.ArenaBounds;
            Assert.Equal(ArenaBoundsKind.Circle, bounds.Kind);
            Assert.Equal(new Vector2(0f, 0f), bounds.Center);
            Assert.Equal(22f, bounds.Param1, 2);
            Assert.True(bounds.ContainsRawPoint(new Vector2(21f, 0f)));
            Assert.False(bounds.ContainsRawPoint(new Vector2(23f, 0f)));

            uint[] expectedOwned =
            [
                AidFriction, AidDownburst, AidWickedWheel, AidSlipstream,
                AidMistralSongCone, AidMistralShriek, AidAerialBlast,
                AidGreatWhirlwind, AidEyeOfTheStorm, AidFeatherlance,
                AidThermalTumult, AidMistralSongRadial
            ];
            for (var i = 0; i < expectedOwned.Length; i++)
                Assert.True(ContainsId(sink.EngineOwnedActionIds, expectedOwned[i]), $"Missing owned ActionId {expectedOwned[i]}");

            // EX2-only, 4p story (t_r1fa_1047), and adjacent unrelated IDs must never leak.
            uint[] forbiddenIds =
            [
                656u, 657u, 658u, 659u, 660u, 661u, 662u, 664u, 667u,
                1549u, 1550u, 1553u, 1554u, 1555u, 1777u,
                1378u, 1391u, 1409u, 1410u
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
    public void SimpleAoe_UsesVerifiedLuminaDurations_AndClearsOnCastFinished()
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
                new EntitySnapshot[] { MakeNpc(BossEntityId, OidGaruda, new Vector2(2f, -3f)) },
                [
                    new CombatEvent(CombatEventKind.CastStarted, BossEntityId, AidEyeOfTheStorm, 10_000L, 0, seq++, TargetObjectId: BossEntityId)
                    {
                        EffectPositionYalms = new Vector3(0f, 0f, 0f)
                    },
                    new CombatEvent(CombatEventKind.CastStarted, BossEntityId, AidGreatWhirlwind, 10_000L, 0, seq++, TargetObjectId: Ally1Id)
                    {
                        EffectPositionYalms = new Vector3(6f, 0f, 1f)
                    },
                    new CombatEvent(CombatEventKind.CastStarted, BossEntityId, AidSlipstream, 10_000L, 0, seq++, TargetObjectId: SelfPlayerId)
                ]);

            var matched = 0;
            for (var i = 0; i < sink.Hazards.Length; i++)
            {
                var h = sink.Hazards[i];
                var dur = h.EndSec - nowSec;
                switch (sink.HazardMeta[i].ActionId)
                {
                    case AidEyeOfTheStorm:
                        Assert.Equal(HazardKind.Donut, h.Kind);
                        Assert.Equal(25f, h.Param1, 2);
                        Assert.Equal(12f, h.Param2, 2);
                        Assert.Equal(3.0f, dur, 2);
                        matched++;
                        break;
                    case AidGreatWhirlwind:
                        Assert.Equal(HazardKind.Circle, h.Kind);
                        Assert.Equal(8f, h.Param1, 2);
                        Assert.Equal(3.0f, dur, 2);
                        matched++;
                        break;
                    case AidSlipstream:
                        Assert.Equal(HazardKind.Cone, h.Kind);
                        Assert.Equal(11.7f, h.Param1, 2);
                        Assert.Equal(new Vector2(2f, -3f), h.Origin);
                        Assert.Equal(2.5f, dur, 2);
                        matched++;
                        break;
                }
            }
            Assert.Equal(3, matched);

            Step(module, tracker, sink, 13_000L, ref frameIdx,
                new Vector2(0f, 6f), new Vector2(8f, 0f),
                new EntitySnapshot[] { MakeNpc(BossEntityId, OidGaruda, new Vector2(2f, -3f)) },
                [
                    new CombatEvent(CombatEventKind.CastFinished, BossEntityId, AidEyeOfTheStorm, 13_000L, 0, seq++, TargetObjectId: BossEntityId),
                    new CombatEvent(CombatEventKind.CastFinished, BossEntityId, AidGreatWhirlwind, 13_000L, 0, seq++, TargetObjectId: Ally1Id),
                    new CombatEvent(CombatEventKind.CastFinished, BossEntityId, AidSlipstream, 13_000L, 0, seq++, TargetObjectId: SelfPlayerId)
                ]);

            Assert.Equal(0, sink.Hazards.Length);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void Downburst_BossScoped_Raidwide_Los3s_AndResetRun_WorkCleanly()
    {
        using var loaded = LoadScript(out var tempDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            ulong frameIdx = 1UL;
            ulong seq = 1UL;

            // Add targeting ally must NOT emit boss Downburst (1380u) cone cleave.
            Step(module, tracker, sink, 20_000L, ref frameIdx,
                new Vector2(-4f, 4f), new Vector2(8f, 0f),
                new EntitySnapshot[] { MakeNpc(AddEntityId, OidAdd, new Vector2(1f, 0f), currentTargetObjectId: Ally1Id) },
                Array.Empty<CombatEvent>());
            Assert.Equal(0, sink.Hazards.Length);

            var nowSec = Step(module, tracker, sink, 21_000L, ref frameIdx,
                new Vector2(-4f, 4f), new Vector2(8f, 0f),
                new EntitySnapshot[]
                {
                    MakeNpc(BossEntityId, OidGaruda, new Vector2(0f, 0f), isCasting: true, castActionId: AidAerialBlast, castRemainingMs: 4_000L, currentTargetObjectId: Ally1Id)
                },
                [
                    new CombatEvent(CombatEventKind.CastStarted, BossEntityId, AidAerialBlast, 21_000L, 0, seq++, TargetObjectId: BossEntityId),
                    new CombatEvent(CombatEventKind.CastStarted, BossEntityId, AidMistralSongRadial, 21_000L, 0, seq++, TargetObjectId: BossEntityId),
                    new CombatEvent(CombatEventKind.CastStarted, BossEntityId, AidMistralSongCone, 21_000L, 0, seq++, TargetObjectId: BossEntityId)
                ]);

            var hasDownburst = false;
            var losCount = 0;
            for (var i = 0; i < sink.Hazards.Length; i++)
            {
                if (sink.HazardMeta[i].ActionId == AidDownburst)
                {
                    Assert.Equal(HazardKind.Cone, sink.Hazards[i].Kind);
                    Assert.Equal(11.7f, sink.Hazards[i].Param1, 2);
                    hasDownburst = true;
                }
                else if (sink.HazardMeta[i].ActionId is AidMistralSongRadial or AidMistralSongCone)
                {
                    Assert.Equal(3.0f, sink.Hazards[i].EndSec - nowSec, 2);
                    losCount++;
                }
            }
            Assert.True(hasDownburst);
            Assert.Equal(2, losCount);
            Assert.Contains(AidAerialBlast, sink.KnownRaidwideActionIds.ToArray());

            module.ResetRun();
            Step(module, tracker, sink, 22_000L, ref frameIdx,
                new Vector2(-4f, 4f), new Vector2(8f, 0f),
                new EntitySnapshot[] { MakeNpc(BossEntityId, OidGaruda, new Vector2(0f, 0f)) },
                Array.Empty<CombatEvent>());
            Assert.Equal(0, sink.Hazards.Length);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }
}
