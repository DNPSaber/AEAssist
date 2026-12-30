using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Mechanics;

/// <summary>
/// Unit regression tests for <c>t09nael</c> (The Second Coil of Bahamut - Turn 4, Territory 358, CFC 101):
/// verifies bounded Circle((0,0), 21y) arena, all 14 SimpleAoeComponent instances with explicit
/// CN Lumina durations and origins, Meteor Stream (HM 8 -> 2014), Thermionic Beam (HM 15 -> 2015),
/// Stardust meteor markers (HM 7/9/10), Heavensfall KB (2107), Raven Blight (SID 458),
/// Firehorn tether (5 -> 2043) Out/In alternation, Chain Lightning (2045 -> 2046),
/// Cauterize divebombs (2047-2049), Dragon Dive mark (HM 20), hints, three-bucket ownership,
/// and strict zero overlap with UCOB (T733, 9896..9991).
/// </summary>
public sealed class T09NaelMechanicsTests
{
    private const uint TerritoryT9 = 358u;
    private static readonly Vector2 ArenaCenter = Vector2.Zero;
    private const ulong SelfPlayerId = 0x1000_0001UL;
    private const ulong AllyPlayerId = 0x1000_0002UL;
    private const ulong BossEntityId = 0x4000_0100UL;
    private const ulong DragonEntityId = 0x4000_0200UL;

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
        tempCacheDir = Path.Combine(Path.GetTempPath(), $"ae4_t09nael_test_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempCacheDir);
        var scriptPath = Path.Combine(
            FindRepoRoot(), "data", "packs", "_official", "duties", "t09nael", "scripts", "T09naelEncounterScript.cs");
        var loaded = new EncounterScriptCompiler().CompileFromFiles([scriptPath], tempCacheDir);
        Assert.True(loaded.Succeeded, $"t09nael script compile failed: {loaded.ErrorSummary}");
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
        CurrentHp: category == CombatEntityCategory.PartyMember ? 10_000u : 2_000_000u,
        MaxHp: category == CombatEntityCategory.PartyMember ? 10_000u : 2_000_000u,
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
        CombatEvent[] events,
        StatusSnapshot[]? statuses = null)
    {
        var frame = new CombatFrame
        {
            Header = new CombatFrameHeader(nowMs, TerritoryT9, frameIdx++),
            Player = new PlayerSnapshot(
                SelfPlayerId,
                JobId.Paladin,
                50,
                new Vector3(playerXZ.X, 0f, playerXZ.Y),
                0f,
                10_000u,
                10_000u,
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
                new(0, SelfPlayerId, JobId.Paladin, 50, 10_000u, 10_000u, 10_000u, 10_000u, false)
                {
                    Role = JobRole.Tank,
                    PositionYalms = new Vector3(playerXZ.X, 0f, playerXZ.Y)
                },
                new(1, AllyPlayerId, JobId.Bard, 50, 8_000u, 8_000u, 10_000u, 10_000u, false)
                {
                    Role = JobRole.RangedDps,
                    PositionYalms = new Vector3(allyXZ.X, 0f, allyXZ.Y)
                }
            },
            Statuses = statuses ?? Array.Empty<StatusSnapshot>(),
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
            Assert.Equal("t09nael", iScript.DutyKey);
            Assert.Equal(TerritoryT9, iScript.TerritoryId);

            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            ulong frameIdx = 1UL;
            var boss = MakeEntity(BossEntityId, 0u, ArenaCenter, currentTargetObjectId: SelfPlayerId);
            Step(script, tracker, sink, 1_000L, ref frameIdx, new Vector2(0f, 5f), new Vector2(5f, 0f), [boss], []);

            Assert.Equal(ArenaBoundsKind.Circle, sink.ArenaBounds.Kind);
            Assert.True(sink.ArenaBounds.ContainsRawPoint(ArenaCenter));
            Assert.True(sink.ArenaBounds.ContainsRawPoint(new Vector2(20f, 0f)));
            Assert.False(sink.ArenaBounds.ContainsRawPoint(new Vector2(22f, 0f)));

            foreach (var aid in new uint[]
                     {
                         2005u, 2006u, 2008u, 2009u, 2010u, 2011u, 2012u, 2013u, 2014u, 2015u, 2016u,
                         2018u, 2020u, 2021u, 2022u, 2023u, 2024u, 2025u, 2026u, 2027u, 2031u, 2032u,
                         2034u, 2035u, 2036u, 2037u, 2038u, 2041u, 2042u, 2043u, 2044u, 2045u, 2046u,
                         2047u, 2048u, 2049u, 2107u, 2161u, 2167u
                     })
            {
                Assert.True(ContainsId(sink.EngineOwnedActionIds, aid), $"Missing owned actionId {aid}");
            }
            foreach (var hm in new uint[] { 7u, 8u, 9u, 10u, 15u, 20u })
                Assert.True(ContainsId(sink.EngineOwnedHeadmarkerIds, hm), $"Missing owned headmarker {hm}");
            Assert.True(ContainsId(sink.EngineOwnedTetherIds, 5u), "Missing owned tether 5u");

            // Strict zero overlap with UCOB (T733) action IDs.
            for (var aid = 9896u; aid <= 9991u; aid++)
                Assert.False(ContainsId(sink.EngineOwnedActionIds, aid), $"t09nael must not claim UCOB actionId {aid}");
        }
        finally
        {
            loaded.Dispose();
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void AllFourteenSimpleAoesEmitExactLuminaDurationsAndOrigins()
    {
        var loaded = LoadScript(out var tempDir);
        try
        {
            var script = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            ulong frameIdx = 1UL;
            var src = new Vector2(-4f, -3f);
            var castPos = new Vector3(10f, 0f, 9f);
            var castXZ = new Vector2(castPos.X, castPos.Z);
            var boss = MakeEntity(BossEntityId, 0u, src, currentTargetObjectId: AllyPlayerId);
            var ally = MakeEntity(AllyPlayerId, 0u, new Vector2(6f, 0f), category: CombatEntityCategory.PartyMember, isHostile: false);

            (uint Aid, HazardKind Kind, Vector2 Origin, float Dur)[] cases =
            [
                (2008u, HazardKind.Circle, src, 2.5f),
                (2009u, HazardKind.Circle, src, 2.5f),
                (2010u, HazardKind.Donut, src, 2.5f),
                (2011u, HazardKind.Donut, src, 2.5f),
                (2032u, HazardKind.Circle, castXZ, 2.5f),
                (2034u, HazardKind.Cone, src, 2.5f),
                (2035u, HazardKind.Cone, src, 2.5f),
                (2036u, HazardKind.Cone, src, 2.5f),
                (2038u, HazardKind.Circle, src, 2f),
                (2021u, HazardKind.Cone, src, 3f),
                (2042u, HazardKind.Circle, src, 4f),
                (2047u, HazardKind.Rect, src, 3f),
                (2048u, HazardKind.Rect, src, 3f),
                (2049u, HazardKind.Rect, src, 3f)
            ];

            long nowMs = 10_000L;
            ushort seq = 1;
            ulong evId = 1UL;
            foreach (var (aid, kind, origin, dur) in cases)
            {
                var t0 = Step(script, tracker, sink, nowMs, ref frameIdx, new Vector2(0f, 5f), new Vector2(6f, 0f),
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
                    if (aid is 2010u or 2011u)
                    {
                        Assert.Equal(20f, hazards[i].Param1);
                        Assert.Equal(10f, hazards[i].Param2);
                    }
                }
                Assert.True(found, $"Expected hazard for actionId {aid}");

                nowMs += (long)(dur * 1000f) + 500L;
                Step(script, tracker, sink, nowMs, ref frameIdx, new Vector2(0f, 5f), new Vector2(6f, 0f),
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
    public void KeyMechanics_HintsIconsKbTetherAndLightningWorkCleanly()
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
            var dragon = MakeEntity(DragonEntityId, 0u, new Vector2(0f, -20f), currentTargetObjectId: AllyPlayerId);
            var ally = MakeEntity(AllyPlayerId, 0u, new Vector2(8f, 0f), category: CombatEntityCategory.PartyMember, isHostile: false);

            // Hints: Ravensbeak TB (2006), Earthshock Interrupt (2037), Demolition Raidwide (2031), Heavensfall KB (2107)
            Step(script, tracker, sink, 10_000L, ref frameIdx, new Vector2(0f, 5f), new Vector2(8f, 0f),
                [boss, ally],
                [
                    new CombatEvent(CombatEventKind.CastStarted, BossEntityId, 2006u, 10_000L, seq++, evId++, TargetObjectId: SelfPlayerId),
                    new CombatEvent(CombatEventKind.CastStarted, BossEntityId, 2037u, 10_000L, seq++, evId++),
                    new CombatEvent(CombatEventKind.CastStarted, BossEntityId, 2031u, 10_000L, seq++, evId++),
                    new CombatEvent(CombatEventKind.CastStarted, BossEntityId, 2107u, 10_000L, seq++, evId++)
                ]);
            Assert.True(sink.NextTankBusterInSec.HasValue);
            Assert.True(sink.NextInterruptInSec.HasValue);
            Assert.True(sink.NextRaidwideInSec.HasValue);
            Assert.True(sink.Knockbacks.Length > 0);

            // Thermionic Beam stack (HM 15 -> cleared by 2015 ActionEffect).
            Step(script, tracker, sink, 15_000L, ref frameIdx, new Vector2(0f, 5f), new Vector2(8f, 0f),
                [boss, ally],
                [new CombatEvent(CombatEventKind.Headmarker, BossEntityId, 15u, 15_000L, seq++, evId++, TargetObjectId: AllyPlayerId)]);
            Assert.True(sink.HasGoal);
            Step(script, tracker, sink, 18_000L, ref frameIdx, new Vector2(0f, 5f), new Vector2(8f, 0f),
                [boss, ally],
                [new CombatEvent(CombatEventKind.ActionEffect, BossEntityId, 2015u, 18_000L, seq++, evId++, TargetObjectId: AllyPlayerId)]);
            Assert.False(sink.HasGoal);

            // Firehorn tether 5u alternates Out (1st: hazard on ally) -> In (2nd: mandatory stack goal).
            Step(script, tracker, sink, 20_000L, ref frameIdx, new Vector2(0f, 5f), new Vector2(8f, 0f),
                [boss, dragon, ally],
                [new CombatEvent(CombatEventKind.Tether, DragonEntityId, 5u, 20_000L, seq++, evId++, TargetObjectId: AllyPlayerId)]);
            Assert.True(HasHazard(sink, 2043u));
            Step(script, tracker, sink, 22_000L, ref frameIdx, new Vector2(0f, 5f), new Vector2(8f, 0f),
                [boss, dragon, ally],
                [new CombatEvent(CombatEventKind.ActionEffect, DragonEntityId, 2043u, 22_000L, seq++, evId++)]);
            Assert.False(HasHazard(sink, 2043u));

            Step(script, tracker, sink, 24_000L, ref frameIdx, new Vector2(0f, 5f), new Vector2(8f, 0f),
                [boss, dragon, ally],
                [new CombatEvent(CombatEventKind.Tether, DragonEntityId, 5u, 24_000L, seq++, evId++, TargetObjectId: AllyPlayerId)]);
            Assert.True(sink.HasGoal && sink.GoalIsMandatory);
            Step(script, tracker, sink, 26_000L, ref frameIdx, new Vector2(0f, 5f), new Vector2(8f, 0f),
                [boss, dragon, ally],
                [new CombatEvent(CombatEventKind.ActionEffect, DragonEntityId, 2043u, 26_000L, seq++, evId++)]);
            Assert.False(sink.HasGoal);

            // Chain Lightning (2045 -> 2046 ActionEffect clear).
            Step(script, tracker, sink, 28_000L, ref frameIdx, new Vector2(0f, 5f), new Vector2(8f, 0f),
                [boss, dragon, ally],
                [new CombatEvent(CombatEventKind.ActionEffect, DragonEntityId, 2045u, 28_000L, seq++, evId++, TargetObjectId: AllyPlayerId)]);
            Assert.True(HasHazard(sink, 2046u));
            Step(script, tracker, sink, 30_000L, ref frameIdx, new Vector2(0f, 5f), new Vector2(8f, 0f),
                [boss, dragon, ally],
                [new CombatEvent(CombatEventKind.ActionEffect, DragonEntityId, 2046u, 30_000L, seq++, evId++)]);
            Assert.False(HasHazard(sink, 2046u));

            // Raven Blight status (458u) on ally emits spread hazard.
            Step(script, tracker, sink, 32_000L, ref frameIdx, new Vector2(0f, 5f), new Vector2(8f, 0f),
                [boss, ally],
                [new CombatEvent(CombatEventKind.StatusApplied, BossEntityId, 458u, 32_000L, seq++, evId++, TargetObjectId: AllyPlayerId)]);
            Assert.True(sink.Hazards.Length > 0);
            Step(script, tracker, sink, 34_000L, ref frameIdx, new Vector2(0f, 5f), new Vector2(8f, 0f),
                [boss, ally],
                [new CombatEvent(CombatEventKind.StatusRemoved, BossEntityId, 458u, 34_000L, seq++, evId++, TargetObjectId: AllyPlayerId)]);
            Assert.Empty(sink.Hazards.ToArray());

            // Dragon divebomb mark (HM 20) sets outward goal for local player.
            Step(script, tracker, sink, 36_000L, ref frameIdx, new Vector2(0f, 5f), new Vector2(8f, 0f),
                [boss, ally],
                [new CombatEvent(CombatEventKind.Headmarker, BossEntityId, 20u, 36_000L, seq++, evId++, TargetObjectId: SelfPlayerId)]);
            Assert.True(sink.HasGoal);
        }
        finally
        {
            loaded.Dispose();
            TryDeleteTempDir(tempDir);
        }
    }
}
