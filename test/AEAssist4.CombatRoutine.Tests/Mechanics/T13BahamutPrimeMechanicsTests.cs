using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Mechanics;

/// <summary>
/// Unit regression tests for <c>t13bahamutprime</c> (The Final Coil of Bahamut - Turn 4, Territory 196, CFC 110):
/// dynamically loads the script as <see cref="EncounterModule"/> / <see cref="IEncounterScript"/>,
/// verifying bounded Circle((450,0), 17.55y) arena, all 3 SimpleAoeComponent instances with explicit
/// CN Lumina durations and origins (2993u, 3008u, 3016u), Megaflare Share (HM 39 -> 2994u),
/// Akh Morn multi-hit stack (3010u/3011u) cleared by ActionEffect, Earth Shaker (HM 40 -> 2998u),
/// Tempest Wing tether (4u -> 3012u), Flatten/Gigaflare/Teraflare hints, three-bucket ownership,
/// and strict zero overlap with UCOB (T733) and Coil T1-T5.
/// </summary>
public sealed class T13BahamutPrimeMechanicsTests
{
    private const uint TerritoryT13 = 196u;
    private static readonly Vector2 ArenaCenter = new(450f, 0f);
    private const ulong SelfPlayerId = 0x1000_0001UL;
    private const ulong AllyPlayerId = 0x1000_0002UL;
    private const ulong BossEntityId = 0x4000_0100UL;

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
        tempCacheDir = Path.Combine(Path.GetTempPath(), $"ae4_t13bahamut_test_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempCacheDir);
        var scriptPath = Path.Combine(
            FindRepoRoot(), "data", "packs", "_official", "duties", "t13bahamutprime", "scripts", "T13bahamutprimeEncounterScript.cs");
        var loaded = new EncounterScriptCompiler().CompileFromFiles([scriptPath], tempCacheDir);
        Assert.True(loaded.Succeeded, $"t13bahamutprime script compile failed: {loaded.ErrorSummary}");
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

    private static bool HasHazard(EncounterMechanicSink sink, uint actionId)
    {
        var meta = sink.HazardMeta;
        for (var i = 0; i < meta.Length; i++)
        {
            if (meta[i].ActionId == actionId)
                return true;
        }
        return false;
    }

    private static EntitySnapshot MakeEntity(
        ulong objectId,
        uint dataId,
        Vector2 posXZ,
        CombatEntityCategory category = CombatEntityCategory.Hostile,
        bool isHostile = true,
        ulong? currentTargetObjectId = null) => new(
        ObjectId: objectId,
        DataId: dataId,
        Category: category,
        PositionYalms: new Vector3(posXZ.X, 0f, posXZ.Y),
        HitboxRadiusYalms: category == CombatEntityCategory.PartyMember ? 0.5f : 3f,
        FacingRadians: 0f,
        IsMoving: false,
        IsCasting: false,
        CastActionId: null,
        CastRemainingMs: null,
        IsTargetable: true,
        IsHostile: isHostile,
        IsDead: false,
        InCombat: true,
        CurrentHp: category == CombatEntityCategory.PartyMember ? 12_000u : 3_000_000u,
        MaxHp: category == CombatEntityCategory.PartyMember ? 12_000u : 3_000_000u,
        CurrentMp: 0u,
        MaxMp: 0u,
        CurrentTargetObjectId: currentTargetObjectId)
    {
        ObjectKind = category == CombatEntityCategory.PartyMember ? EntityObjectKind.Player : EntityObjectKind.BattleNpc
    };

    private static float Step(
        EncounterModule script,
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
            Header = new CombatFrameHeader(nowMs, TerritoryT13, frameIdx++),
            Player = new PlayerSnapshot(
                SelfPlayerId,
                JobId.Paladin,
                50,
                new Vector3(playerXZ.X, 0f, playerXZ.Y),
                0f,
                12_000u,
                12_000u,
                10_000u,
                10_000u,
                false,
                false,
                null,
                null,
                false,
                true,
                BossEntityId)
            {
                Role = JobRole.Tank
            },
            Entities = entities,
            Party = new PartyMemberSnapshot[]
            {
                new(0, SelfPlayerId, JobId.Paladin, 50, 12_000u, 12_000u, 10_000u, 10_000u, false)
                {
                    Role = JobRole.Tank,
                    PositionYalms = new Vector3(playerXZ.X, 0f, playerXZ.Y)
                },
                new(1, AllyPlayerId, JobId.Bard, 50, 9_000u, 9_000u, 10_000u, 10_000u, false)
                {
                    Role = JobRole.RangedDps,
                    PositionYalms = new Vector3(allyXZ.X, 0f, allyXZ.Y)
                }
            },
            Statuses = Array.Empty<StatusSnapshot>(),
            Events = new CombatEventBatch(Math.Max(0L, nowMs - 16L), nowMs, new EventLoss(EventLossKind.Complete, null), events)
        };

        var world = tracker.ProcessFrame(in frame, script);
        sink.BeginFrame(world.NowSec);
        script.Update(in world);
        script.Emit(in world, sink);
        return world.NowSec;
    }

    [Fact]
    public void ArenaOwnershipAndUcobIsolationAreExact()
    {
        var loaded = LoadScript(out var tempDir);
        try
        {
            var script = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var iScript = Assert.IsAssignableFrom<IEncounterScript>(loaded.Script);
            Assert.Equal("t13bahamutprime", iScript.DutyKey);
            Assert.Equal(TerritoryT13, iScript.TerritoryId);

            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            ulong frameIdx = 1UL;
            var boss = MakeEntity(BossEntityId, 0u, ArenaCenter, currentTargetObjectId: SelfPlayerId);
            Step(script, tracker, sink, 1_000L, ref frameIdx, ArenaCenter + new Vector2(0f, 5f), ArenaCenter + new Vector2(5f, 0f), [boss], []);

            Assert.Equal(ArenaBoundsKind.Circle, sink.ArenaBounds.Kind);
            Assert.True(sink.ArenaBounds.ContainsRawPoint(ArenaCenter));
            Assert.True(sink.ArenaBounds.ContainsRawPoint(new Vector2(465.36f, -1.44f)));
            Assert.False(sink.ArenaBounds.ContainsRawPoint(new Vector2(475f, 0f)));

            foreach (var aid in new uint[]
                     {
                         2989u, 2990u, 2991u, 2992u, 2993u, 2994u, 2995u, 2996u, 2997u, 2998u, 2999u, 3000u,
                         3001u, 3002u, 3003u, 3004u, 3005u, 3008u, 3009u, 3010u, 3011u, 3012u, 3014u, 3016u
                     })
            {
                Assert.True(ContainsId(sink.EngineOwnedActionIds, aid), $"Missing owned actionId {aid}");
            }
            foreach (var hm in new uint[] { 39u, 40u })
                Assert.True(ContainsId(sink.EngineOwnedHeadmarkerIds, hm), $"Missing owned headmarker {hm}");
            Assert.True(ContainsId(sink.EngineOwnedTetherIds, 4u), "Missing owned tether 4u");

            // Strict zero overlap with UCOB (T733) and Coil T1-T5 IDs.
            for (var aid = 9896u; aid <= 9991u; aid++)
                Assert.False(ContainsId(sink.EngineOwnedActionIds, aid), $"t13bahamutprime must not claim UCOB actionId {aid}");
            foreach (var coilId in new uint[] { 1220u, 1225u, 1231u, 1238u, 1240u, 1256u, 1272u, 1434u })
                Assert.False(ContainsId(sink.EngineOwnedActionIds, coilId), $"t13bahamutprime must not claim T1-T5 actionId {coilId}");
        }
        finally
        {
            loaded.Dispose();
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void SimpleAoesEmitExactLuminaDurationsAndOrigins()
    {
        var loaded = LoadScript(out var tempDir);
        try
        {
            var script = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            ulong frameIdx = 1UL;
            var src = new Vector2(446f, -4f);
            var castPos = new Vector3(458f, 0f, 7f);
            var castXZ = new Vector2(castPos.X, castPos.Z);
            var boss = MakeEntity(BossEntityId, 0u, src, currentTargetObjectId: AllyPlayerId);
            var ally = MakeEntity(AllyPlayerId, 0u, ArenaCenter + new Vector2(6f, 0f), category: CombatEntityCategory.PartyMember, isHostile: false);

            (uint Aid, HazardKind Kind, Vector2 Origin, float Dur)[] cases =
            [
                (2993u, HazardKind.Circle, castXZ, 3f),
                (3008u, HazardKind.Rect, src, 5f),
                (3016u, HazardKind.Rect, src, 5f)
            ];

            long nowMs = 10_000L;
            ushort seq = 1;
            ulong evId = 1UL;
            foreach (var (aid, kind, origin, dur) in cases)
            {
                var t0 = Step(script, tracker, sink, nowMs, ref frameIdx, ArenaCenter + new Vector2(0f, 5f), ArenaCenter + new Vector2(6f, 0f),
                    [boss, ally],
                    [new CombatEvent(CombatEventKind.CastStarted, BossEntityId, aid, nowMs, seq++, evId++) { EffectPositionYalms = castPos }]);

                var found = false;
                var hazards = sink.Hazards;
                var meta = sink.HazardMeta;
                for (var i = 0; i < hazards.Length; i++)
                {
                    if (meta[i].ActionId != aid)
                        continue;
                    found = true;
                    Assert.Equal(kind, hazards[i].Kind);
                    Assert.Equal(origin, hazards[i].Origin);
                    Assert.Equal(t0 + dur, hazards[i].EndSec, precision: 2);
                }
                Assert.True(found, $"Expected hazard for actionId {aid}");

                nowMs += (long)(dur * 1000f) + 500L;
                Step(script, tracker, sink, nowMs, ref frameIdx, ArenaCenter + new Vector2(0f, 5f), ArenaCenter + new Vector2(6f, 0f),
                    [boss, ally],
                    [new CombatEvent(CombatEventKind.CastFinished, BossEntityId, aid, nowMs, seq++, evId++)]);
                Assert.False(HasHazard(sink, aid), $"Hazard {aid} should clear on CastFinished");
                nowMs += 1_000L;
            }
        }
        finally
        {
            loaded.Dispose();
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void KeyMechanics_HintsShareAkhMornEarthShakerAndTempestWorkCleanly()
    {
        var loaded = LoadScript(out var tempDir);
        try
        {
            var script = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            ulong frameIdx = 1UL;
            ushort seq = 1;
            ulong evId = 1UL;
            var boss = MakeEntity(BossEntityId, 0u, ArenaCenter, currentTargetObjectId: SelfPlayerId);
            var ally = MakeEntity(AllyPlayerId, 0u, ArenaCenter + new Vector2(8f, 0f), category: CombatEntityCategory.PartyMember, isHostile: false);

            // Flatten TB (2990) & Gigaflare RW (3001)
            Step(script, tracker, sink, 10_000L, ref frameIdx, ArenaCenter + new Vector2(0f, 5f), ArenaCenter + new Vector2(8f, 0f),
                [boss, ally],
                [
                    new CombatEvent(CombatEventKind.CastStarted, BossEntityId, 2990u, 10_000L, seq++, evId++, TargetObjectId: SelfPlayerId),
                    new CombatEvent(CombatEventKind.CastStarted, BossEntityId, 3001u, 10_000L, seq++, evId++)
                ]);
            Assert.True(sink.NextTankBusterInSec.HasValue);
            Assert.True(sink.NextRaidwideInSec.HasValue);

            // Megaflare Share stack (HM 39 -> cleared by 2994 ActionEffect).
            Step(script, tracker, sink, 15_000L, ref frameIdx, ArenaCenter + new Vector2(0f, 5f), ArenaCenter + new Vector2(8f, 0f),
                [boss, ally],
                [new CombatEvent(CombatEventKind.Headmarker, BossEntityId, 39u, 15_000L, seq++, evId++, TargetObjectId: AllyPlayerId)]);
            Assert.True(sink.HasGoal);
            Step(script, tracker, sink, 18_000L, ref frameIdx, ArenaCenter + new Vector2(0f, 5f), ArenaCenter + new Vector2(8f, 0f),
                [boss, ally],
                [new CombatEvent(CombatEventKind.ActionEffect, BossEntityId, 2994u, 18_000L, seq++, evId++, TargetObjectId: AllyPlayerId)]);
            Assert.False(sink.HasGoal);

            // Akh Morn 2-hit stack (3010u + 3011u) cleared by ActionEffect.
            Step(script, tracker, sink, 20_000L, ref frameIdx, ArenaCenter + new Vector2(0f, 5f), ArenaCenter + new Vector2(8f, 0f),
                [boss, ally],
                [new CombatEvent(CombatEventKind.CastStarted, BossEntityId, 3010u, 20_000L, seq++, evId++, TargetObjectId: AllyPlayerId)]);
            Assert.True(sink.HasGoal);
            Step(script, tracker, sink, 24_000L, ref frameIdx, ArenaCenter + new Vector2(0f, 5f), ArenaCenter + new Vector2(8f, 0f),
                [boss, ally],
                [new CombatEvent(CombatEventKind.ActionEffect, BossEntityId, 3010u, 24_000L, seq++, evId++, TargetObjectId: AllyPlayerId)]);
            Assert.True(sink.HasGoal);
            Step(script, tracker, sink, 26_000L, ref frameIdx, ArenaCenter + new Vector2(0f, 5f), ArenaCenter + new Vector2(8f, 0f),
                [boss, ally],
                [new CombatEvent(CombatEventKind.ActionEffect, BossEntityId, 3011u, 26_000L, seq++, evId++, TargetObjectId: AllyPlayerId)]);
            Assert.False(sink.HasGoal);

            // Earth Shaker (HM 40 on Ally -> cone hazard -> cleared by 2998 ActionEffect).
            Step(script, tracker, sink, 30_000L, ref frameIdx, ArenaCenter + new Vector2(0f, 5f), ArenaCenter + new Vector2(8f, 0f),
                [boss, ally],
                [new CombatEvent(CombatEventKind.Headmarker, BossEntityId, 40u, 30_000L, seq++, evId++, TargetObjectId: AllyPlayerId)]);
            Assert.True(HasHazard(sink, 2998u));
            Step(script, tracker, sink, 33_000L, ref frameIdx, ArenaCenter + new Vector2(0f, 5f), ArenaCenter + new Vector2(8f, 0f),
                [boss, ally],
                [new CombatEvent(CombatEventKind.ActionEffect, BossEntityId, 2998u, 33_000L, seq++, evId++)]);
            Assert.False(HasHazard(sink, 2998u));

            // Tempest Wing tether (4u) attaches radar marker and clears on ActionEffect(3012u).
            Step(script, tracker, sink, 35_000L, ref frameIdx, ArenaCenter + new Vector2(0f, 5f), ArenaCenter + new Vector2(8f, 0f),
                [boss, ally],
                [new CombatEvent(CombatEventKind.Tether, SelfPlayerId, 4u, 35_000L, seq++, evId++, TargetObjectId: BossEntityId)]);
            Assert.True(sink.RadarMarkers.Length > 0);
            Step(script, tracker, sink, 37_000L, ref frameIdx, ArenaCenter + new Vector2(0f, 5f), ArenaCenter + new Vector2(8f, 0f),
                [boss, ally],
                [new CombatEvent(CombatEventKind.ActionEffect, BossEntityId, 3012u, 37_000L, seq++, evId++)]);
            Assert.Empty(sink.RadarMarkers.ToArray());
        }
        finally
        {
            loaded.Dispose();
            TryDeleteTempDir(tempDir);
        }
    }
}
