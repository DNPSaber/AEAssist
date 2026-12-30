using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Mechanics;

/// <summary>
/// Unit regression tests for <c>t12phoenix</c>
/// (The Final Coil of Bahamut - Turn 3, Territory 195, CFC 109):
/// verifies bounded circular arena from planmap.lgb, three-bucket ownership across all verified
/// T12 action/headmarker IDs, all 4 SimpleAoeComponent instances with explicit CN Lumina durations
/// (2962u 3s, 2963u 2s, 2976u 3s Rect, 2979u 4s) and cleanup, Whitefire/Bluefire headmarkers
/// (32u/33u), Chain of Purgatory status 589u lifecycle, ResetRun cleanup, and strict exclusion of
/// T1-T5, T6-T9, and T11 (2945-2950) action IDs.
/// </summary>
public sealed class T12PhoenixMechanicsTests
{
    private const uint TerritoryT12 = 195u;
    private static readonly Vector2 ArenaCenter = new(0f, -160f);

    private const ulong SelfPlayerId = 0x1000_0001UL;
    private const ulong AllyPlayerId = 0x1000_0002UL;
    private const ulong BossEntityId = 0x4000_0100UL;

    // Adjacent T11 (2945-2950) and T6-T9 sample action IDs that must never leak into T12.
    private static readonly uint[] ForbiddenOtherTurnActionIds =
    [
        1231u, 1238u, 1953u, 1963u, 1986u, 1990u, 2008u, 2010u,
        2945u, 2946u, 2947u, 2948u, 2949u, 2950u
    ];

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
        tempCacheDir = Path.Combine(Path.GetTempPath(), $"ae4_t12phoenix_test_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempCacheDir);
        var scriptPath = Path.Combine(
            FindRepoRoot(), "data", "packs", "_official", "duties", "t12phoenix",
            "scripts", "T12phoenixEncounterScript.cs");
        var loaded = new EncounterScriptCompiler().CompileFromFiles([scriptPath], tempCacheDir);
        Assert.True(loaded.Succeeded, $"t12phoenix script compile failed: {loaded.ErrorSummary}");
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
        CurrentHp: category == CombatEntityCategory.PartyMember ? 100_000u : 2_000_000u,
        MaxHp: category == CombatEntityCategory.PartyMember ? 100_000u : 2_000_000u,
        CurrentMp: 0u,
        MaxMp: 0u,
        CurrentTargetObjectId: currentTargetObjectId)
    {
        ObjectKind = category == CombatEntityCategory.PartyMember ? EntityObjectKind.Player : EntityObjectKind.BattleNpc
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
            Header = new CombatFrameHeader(nowMs, TerritoryT12, frameIdx++),
            Player = new PlayerSnapshot(
                SelfPlayerId,
                JobId.Viper,
                50,
                new Vector3(playerXZ.X, 0f, playerXZ.Y),
                0f,
                100_000u,
                100_000u,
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
                Role = JobRole.MeleeDps
            },
            Entities = entities,
            Party = new PartyMemberSnapshot[]
            {
                new(0, SelfPlayerId, JobId.Viper, 50, 100_000u, 100_000u, 10_000u, 10_000u, false)
                {
                    Role = JobRole.MeleeDps,
                    PositionYalms = new Vector3(playerXZ.X, 0f, playerXZ.Y)
                },
                new(1, AllyPlayerId, JobId.Paladin, 50, 140_000u, 140_000u, 10_000u, 10_000u, false)
                {
                    Role = JobRole.Tank,
                    PositionYalms = new Vector3(allyXZ.X, 0f, allyXZ.Y)
                }
            },
            Statuses = Array.Empty<StatusSnapshot>(),
            Events = new CombatEventBatch(Math.Max(0L, nowMs - 16L), nowMs, new EventLoss(EventLossKind.Complete, null), events)
        };

        var world = tracker.ProcessFrame(in frame, module);
        sink.BeginFrame(world.NowSec);
        module.Update(in world);
        module.Emit(in world, sink);
        return world.NowSec;
    }

    [Fact]
    public void Arena_Ownership_And_CrossTurnIsolation_AreExact()
    {
        var loaded = LoadScript(out var tempDir);
        try
        {
            var script = loaded.Script!;
            Assert.Equal("t12phoenix", script.DutyKey);
            Assert.Equal(TerritoryT12, script.TerritoryId);
            var module = Assert.IsAssignableFrom<EncounterModule>(script);

            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            ulong frameIdx = 1UL;
            var boss = MakeEntity(BossEntityId, 0u, ArenaCenter, currentTargetObjectId: AllyPlayerId);

            Step(module, tracker, sink, 10_000L, ref frameIdx, ArenaCenter, ArenaCenter, [boss], []);

            Assert.Equal(ArenaBoundsKind.Circle, sink.ArenaBounds.Kind);
            Assert.True(sink.ArenaBounds.ContainsRawPoint(ArenaCenter));
            Assert.True(sink.ArenaBounds.ContainsRawPoint(ArenaCenter + new Vector2(22f, 0f)));
            Assert.False(sink.ArenaBounds.ContainsRawPoint(ArenaCenter + new Vector2(26f, 0f)));

            for (var aid = 2951u; aid <= 2980u; aid++)
                Assert.True(ContainsId(sink.EngineOwnedActionIds, aid), $"Missing T12 owned actionId {aid}");
            Assert.True(ContainsId(sink.EngineOwnedActionIds, 3208u));
            Assert.True(ContainsId(sink.EngineOwnedHeadmarkerIds, 32u));
            Assert.True(ContainsId(sink.EngineOwnedHeadmarkerIds, 33u));

            foreach (var badId in ForbiddenOtherTurnActionIds)
                Assert.False(ContainsId(sink.EngineOwnedActionIds, badId), $"Foreign turn actionId {badId} leaked into T12");
        }
        finally
        {
            loaded.Dispose();
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void AllFourSimpleAoes_UseExactLuminaDurationsAndCleanup()
    {
        var loaded = LoadScript(out var tempDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            ulong frameIdx = 1UL;
            var src = ArenaCenter + new Vector2(-4f, -4f);
            var castPos = new Vector3(ArenaCenter.X + 6f, 0f, ArenaCenter.Y + 6f);
            var castXZ = new Vector2(castPos.X, castPos.Z);
            var boss = MakeEntity(BossEntityId, 0u, src, currentTargetObjectId: AllyPlayerId);

            long nowMs = 10_000L;
            ushort seq = 1;
            ulong evId = 1UL;
            (uint Aid, HazardKind Kind, float Param1, float Dur)[] cases =
            [
                (2962u, HazardKind.Circle, 8f, 3f),
                (2963u, HazardKind.Circle, 10f, 2f),
                (2976u, HazardKind.Rect, 55f, 3f),
                (2979u, HazardKind.Circle, 8f, 4f)
            ];
            foreach (var (aid, kind, param1, dur) in cases)
            {
                var t0 = Step(module, tracker, sink, nowMs, ref frameIdx, ArenaCenter, ArenaCenter, [boss],
                    [new CombatEvent(CombatEventKind.CastStarted, BossEntityId, aid, nowMs, seq++, evId++) { EffectPositionYalms = castPos }]);

                var found = false;
                for (var i = 0; i < sink.Hazards.Length; i++)
                {
                    if (sink.HazardMeta[i].ActionId != aid)
                        continue;
                    found = true;
                    Assert.Equal(kind, sink.Hazards[i].Kind);
                    Assert.Equal(aid == 2976u ? src : castXZ, sink.Hazards[i].Origin);
                    Assert.Equal(param1, sink.Hazards[i].Param1);
                    Assert.Equal(t0 + dur, sink.Hazards[i].EndSec, precision: 2);
                }
                Assert.True(found, $"Expected hazard for actionId {aid}");

                nowMs += (long)(dur * 1000f) + 500L;
                Step(module, tracker, sink, nowMs, ref frameIdx, ArenaCenter, ArenaCenter, [boss],
                    [new CombatEvent(CombatEventKind.CastFinished, BossEntityId, aid, nowMs, seq++, evId++)]);
                for (var i = 0; i < sink.HazardMeta.Length; i++)
                    Assert.NotEqual(aid, sink.HazardMeta[i].ActionId);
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
    public void WhitefireSpread_ChainOfPurgatory_And_ResetRun_WorkCleanly()
    {
        var loaded = LoadScript(out var tempDir);
        try
        {
            var script = loaded.Script!;
            var module = Assert.IsAssignableFrom<EncounterModule>(script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            ulong frameIdx = 1UL;
            var boss = MakeEntity(BossEntityId, 0u, ArenaCenter, currentTargetObjectId: AllyPlayerId);
            var ally = MakeEntity(AllyPlayerId, 0u, ArenaCenter + new Vector2(5f, 0f), category: CombatEntityCategory.PartyMember, isHostile: false);

            // Whitefire headmarker (32u) emits ally circle and clears on 2960u ActionEffect.
            Step(module, tracker, sink, 20_000L, ref frameIdx, ArenaCenter, ArenaCenter + new Vector2(5f, 0f), [boss, ally],
                [new CombatEvent(CombatEventKind.Headmarker, BossEntityId, 32u, 20_000L, 1, 1UL, TargetObjectId: AllyPlayerId)]);
            Assert.True(sink.Hazards.Length >= 1);

            Step(module, tracker, sink, 24_000L, ref frameIdx, ArenaCenter, ArenaCenter + new Vector2(5f, 0f), [boss, ally],
                [new CombatEvent(CombatEventKind.ActionEffect, BossEntityId, 2960u, 24_000L, 2, 2UL, TargetObjectId: AllyPlayerId)]);
            Assert.Equal(0, sink.Hazards.Length);

            // Chain of Purgatory (status 589u) raises HealCheck hint and clears on Flames of Unforgiveness (2955u).
            Step(module, tracker, sink, 30_000L, ref frameIdx, ArenaCenter, ArenaCenter + new Vector2(5f, 0f), [boss, ally],
                [new CombatEvent(CombatEventKind.StatusApplied, AllyPlayerId, 589u, 30_000L, 3, 3UL, TargetObjectId: AllyPlayerId)]);
            Assert.NotNull(sink.NextHealCheckInSec);
            Assert.True(sink.NextHealCheckInSec!.Value > 0f);

            Step(module, tracker, sink, 35_000L, ref frameIdx, ArenaCenter, ArenaCenter + new Vector2(5f, 0f), [boss, ally],
                [new CombatEvent(CombatEventKind.ActionEffect, BossEntityId, 2955u, 35_000L, 4, 4UL, TargetObjectId: AllyPlayerId)]);
            Assert.Null(sink.NextHealCheckInSec);

            // ResetRun clears active mechanics cleanly.
            Step(module, tracker, sink, 40_000L, ref frameIdx, ArenaCenter, ArenaCenter + new Vector2(5f, 0f), [boss, ally],
                [new CombatEvent(CombatEventKind.StatusApplied, AllyPlayerId, 589u, 40_000L, 5, 5UL, TargetObjectId: AllyPlayerId)]);
            Assert.NotNull(sink.NextHealCheckInSec);
            script.ResetRun();
            Step(module, tracker, sink, 40_500L, ref frameIdx, ArenaCenter, ArenaCenter + new Vector2(5f, 0f), [boss, ally], []);
            Assert.Null(sink.NextHealCheckInSec);
        }
        finally
        {
            loaded.Dispose();
            TryDeleteTempDir(tempDir);
        }
    }
}
