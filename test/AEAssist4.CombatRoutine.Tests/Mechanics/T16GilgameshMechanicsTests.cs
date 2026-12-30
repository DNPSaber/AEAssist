using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Mechanics;

/// <summary>
/// Unit regression tests for <c>t16gilgamesh</c> (Battle on the Big Bridge, Territory 366, CFC 76):
/// verifies Unbounded() is replaced by bounded Rect(35.7,0.3,115,29) covering both platforms and bridge,
/// ownership excludes t17bigkeep/t05yojimbo/adjacent IDs, explicit Lumina SimpleAoe durations/radii
/// (2117u 17.0s, 2109u 6f/3.0s SourceActor, 2119/2159/2111 3.0s), boss-scoped Bitter End cleave, and ResetRun cleanup.
/// </summary>
public sealed class T16GilgameshMechanicsTests
{
    private const uint TerritoryGilgamesh = 366u;
    private const uint OidGilgamesh = 0xB07u;
    private const uint OidAdd = 0xB08u;

    private const uint AidWhirlwindCast = 2109u;
    private const uint AidBitterEndCleave = 2110u;
    private const uint AidBitterEndCast = 2111u;
    private const uint AidKneelAndApologize = 2117u;
    private const uint AidBombExplosion = 2119u;
    private const uint AidPradamanteCast = 2159u;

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
        tempCacheDir = Path.Combine(Path.GetTempPath(), $"ae4_t16gilgamesh_test_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempCacheDir);
        var scriptPath = Path.Combine(
            FindRepoRoot(), "data", "packs", "_official", "duties", "t16gilgamesh", "scripts", "T16gilgameshEncounterScript.cs");
        var compiler = new EncounterScriptCompiler();
        var loaded = compiler.CompileFromFiles([scriptPath], tempCacheDir);
        Assert.True(loaded.Succeeded, $"t16gilgamesh script compile failed: {loaded.ErrorSummary}");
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
        ulong? currentTargetObjectId = null) => new(
        ObjectId: entityId,
        DataId: dataId,
        Category: CombatEntityCategory.Hostile,
        PositionYalms: new Vector3(posXZ.X, 0f, posXZ.Y),
        HitboxRadiusYalms: 2.5f,
        FacingRadians: facingRad,
        IsMoving: false,
        IsCasting: false,
        CastActionId: null,
        CastRemainingMs: null,
        IsTargetable: true,
        IsHostile: true,
        IsDead: false,
        InCombat: true,
        CurrentHp: 600_000u,
        MaxHp: 600_000u,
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
            Header = new CombatFrameHeader(nowMs, TerritoryGilgamesh, frameIdx++),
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
    public void BoundedArena_CoversBothPlatformsAndBridge_ExcludesSiblingIds()
    {
        using var loaded = LoadScript(out var tempDir);
        try
        {
            var module = Assert.IsAssignableFrom<EcsEncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            ulong frameIdx = 1UL;

            Step(module, tracker, sink, 1_000L, ref frameIdx,
                new Vector2(-55f, 0f), new Vector2(-48f, 0f),
                new EntitySnapshot[] { MakeNpc(BossEntityId, OidGilgamesh, new Vector2(-55f, 0f)) },
                Array.Empty<CombatEvent>());

            var bounds = sink.ArenaBounds;
            Assert.Equal(ArenaBoundsKind.Rect, bounds.Kind);
            Assert.False(bounds.IsUnbounded);
            Assert.True(bounds.ContainsRawPoint(new Vector2(-55.29f, 0.29f)));  // West platform
            Assert.True(bounds.ContainsRawPoint(new Vector2(35.7f, 0.3f)));     // Bridge center
            Assert.True(bounds.ContainsRawPoint(new Vector2(126.71f, 0.29f)));  // East platform
            Assert.False(bounds.ContainsRawPoint(new Vector2(-85f, 0f)));
            Assert.False(bounds.ContainsRawPoint(new Vector2(155f, 0f)));
            Assert.False(bounds.ContainsRawPoint(new Vector2(35f, 35f)));

            uint[] expectedOwned =
            [
                2108u, AidWhirlwindCast, AidBitterEndCleave, AidBitterEndCast,
                2112u, 2113u, 2114u, 2115u, 2116u, AidKneelAndApologize, 2118u,
                AidBombExplosion, AidPradamanteCast
            ];
            for (var i = 0; i < expectedOwned.Length; i++)
                Assert.True(ContainsId(sink.EngineOwnedActionIds, expectedOwned[i]), $"Missing owned ActionId {expectedOwned[i]}");

            // Exclude t17bigkeep, t05yojimbo, and adjacent unrelated Lumina rows.
            uint[] forbiddenIds =
            [
                2107u, 2120u, 2158u, 2160u,
                3316u, 3320u, 3321u, 3325u, 3327u, 3329u, 3330u, 3338u, 3339u, 3349u, 3350u, 3381u, 3382u, 3383u,
                14376u, 14382u, 14386u, 14397u, 14400u, 14403u, 14404u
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
    public void SimpleAoe_UsesVerifiedLuminaDurationsRadiiAndOrigins()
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
                new Vector2(-55f, 4f), new Vector2(-48f, 0f),
                new EntitySnapshot[] { MakeNpc(BossEntityId, OidGilgamesh, new Vector2(-52f, -3f)) },
                [
                    new CombatEvent(CombatEventKind.CastStarted, BossEntityId, AidWhirlwindCast, 10_000L, 0, seq++, TargetObjectId: BossEntityId),
                    new CombatEvent(CombatEventKind.CastStarted, BossEntityId, AidKneelAndApologize, 10_000L, 0, seq++, TargetObjectId: Ally1Id)
                    {
                        EffectPositionYalms = new Vector3(-48f, 0f, 0f)
                    },
                    new CombatEvent(CombatEventKind.CastStarted, BossEntityId, AidBitterEndCast, 10_000L, 0, seq++, TargetObjectId: SelfPlayerId),
                    new CombatEvent(CombatEventKind.CastStarted, BossEntityId, AidBombExplosion, 10_000L, 0, seq++, TargetObjectId: BossEntityId),
                    new CombatEvent(CombatEventKind.CastStarted, BossEntityId, AidPradamanteCast, 10_000L, 0, seq++, TargetObjectId: Ally1Id)
                    {
                        EffectPositionYalms = new Vector3(-46f, 0f, 2f)
                    }
                ]);

            var matched = 0;
            for (var i = 0; i < sink.Hazards.Length; i++)
            {
                var h = sink.Hazards[i];
                var dur = h.EndSec - nowSec;
                switch (sink.HazardMeta[i].ActionId)
                {
                    case AidWhirlwindCast:
                        Assert.Equal(HazardKind.Circle, h.Kind);
                        Assert.Equal(6f, h.Param1, 2);
                        Assert.Equal(new Vector2(-52f, -3f), h.Origin);
                        Assert.Equal(3.0f, dur, 2);
                        matched++;
                        break;
                    case AidKneelAndApologize:
                        Assert.Equal(HazardKind.Circle, h.Kind);
                        Assert.Equal(8f, h.Param1, 2);
                        Assert.Equal(17.0f, dur, 2);
                        matched++;
                        break;
                    case AidBitterEndCast:
                        Assert.Equal(HazardKind.Cone, h.Kind);
                        Assert.Equal(new Vector2(-52f, -3f), h.Origin);
                        Assert.Equal(3.0f, dur, 2);
                        matched++;
                        break;
                    case AidBombExplosion:
                        Assert.Equal(HazardKind.Circle, h.Kind);
                        Assert.Equal(8f, h.Param1, 2);
                        Assert.Equal(3.0f, dur, 2);
                        matched++;
                        break;
                    case AidPradamanteCast:
                        Assert.Equal(HazardKind.Circle, h.Kind);
                        Assert.Equal(6f, h.Param1, 2);
                        Assert.Equal(3.0f, dur, 2);
                        matched++;
                        break;
                }
            }
            Assert.Equal(5, matched);

            Step(module, tracker, sink, 13_000L, ref frameIdx,
                new Vector2(-55f, 4f), new Vector2(-48f, 0f),
                new EntitySnapshot[] { MakeNpc(BossEntityId, OidGilgamesh, new Vector2(-52f, -3f)) },
                [
                    new CombatEvent(CombatEventKind.CastFinished, BossEntityId, AidWhirlwindCast, 13_000L, 0, seq++, TargetObjectId: BossEntityId),
                    new CombatEvent(CombatEventKind.CastFinished, BossEntityId, AidKneelAndApologize, 13_000L, 0, seq++, TargetObjectId: Ally1Id),
                    new CombatEvent(CombatEventKind.CastFinished, BossEntityId, AidBitterEndCast, 13_000L, 0, seq++, TargetObjectId: SelfPlayerId),
                    new CombatEvent(CombatEventKind.CastFinished, BossEntityId, AidBombExplosion, 13_000L, 0, seq++, TargetObjectId: BossEntityId),
                    new CombatEvent(CombatEventKind.CastFinished, BossEntityId, AidPradamanteCast, 13_000L, 0, seq++, TargetObjectId: Ally1Id)
                ]);
            Assert.Equal(0, sink.Hazards.Length);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void BitterEndCleave_IsBossScoped_AndResetsCleanly()
    {
        using var loaded = LoadScript(out var tempDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            ulong frameIdx = 1UL;

            // Add targeting ally must NOT emit boss Bitter End (2110u).
            Step(module, tracker, sink, 20_000L, ref frameIdx,
                new Vector2(-58f, 0f), new Vector2(-48f, 0f),
                new EntitySnapshot[] { MakeNpc(AddEntityId, OidAdd, new Vector2(-54f, 0f), currentTargetObjectId: Ally1Id) },
                Array.Empty<CombatEvent>());
            Assert.Equal(0, sink.Hazards.Length);

            Step(module, tracker, sink, 21_000L, ref frameIdx,
                new Vector2(-58f, 0f), new Vector2(-48f, 0f),
                new EntitySnapshot[] { MakeNpc(BossEntityId, OidGilgamesh, new Vector2(-55f, 0f), currentTargetObjectId: Ally1Id) },
                Array.Empty<CombatEvent>());
            Assert.Equal(1, sink.Hazards.Length);
            Assert.Equal(AidBitterEndCleave, sink.HazardMeta[0].ActionId);
            Assert.Equal(HazardKind.Cone, sink.Hazards[0].Kind);

            module.ResetRun();
            Step(module, tracker, sink, 22_000L, ref frameIdx,
                new Vector2(-58f, 0f), new Vector2(-48f, 0f),
                new EntitySnapshot[] { MakeNpc(BossEntityId, OidGilgamesh, new Vector2(-55f, 0f)) },
                Array.Empty<CombatEvent>());
            Assert.Equal(0, sink.Hazards.Length);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }
}
