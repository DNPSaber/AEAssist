using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Mechanics;

/// <summary>
/// Unit regression tests for <c>t08avatar</c>
/// (The Second Coil of Bahamut - Turn 3, Territory 357, CFC 100):
/// verifies bounded Central Bow square arena from planmap.lgb, three-bucket ownership across all
/// verified T8 action/headmarker/tether IDs, Ballistic Missile omen circles (2171u/2172u/2173u,
/// 4s SourceActor), Gaseous Bomb stack marker (HM 17u / 1990u), Homing Missile tether (5u / 1991u),
/// Allagan Field lifecycle (1988u / status 454u / Critical Surge 1989u), ResetRun cleanup, and
/// strict exclusion of Second Coil (Savage) CFC 104 IDs (2535-2551).
/// </summary>
public sealed class T08AvatarMechanicsTests
{
    private const uint TerritoryT8 = 357u;
    private static readonly Vector2 ArenaCenter = new(-2.69f, 105.33f);

    private const ulong SelfPlayerId = 0x1000_0001UL;
    private const ulong AllyPlayerId = 0x1000_0002UL;
    private const ulong BossEntityId = 0x4000_0100UL;

    // Savage T8 (CFC 104) action IDs proven from CN Lumina that must never leak into normal T8.
    private static readonly uint[] SavageForbiddenActionIds =
    [
        2535u, 2537u, 2538u, 2539u, 2540u, 2541u, 2543u, 2544u, 2545u, 2546u, 2547u, 2551u
    ];

    // Adjacent T6/T7/T9 action IDs that must never leak into T8.
    private static readonly uint[] OtherTurnForbiddenActionIds =
    [
        1985u, 2005u, 2006u, 2007u, 2008u, 2009u, 2010u, 2011u, 2012u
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
        tempCacheDir = Path.Combine(Path.GetTempPath(), $"ae4_t08avatar_test_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempCacheDir);
        var scriptPath = Path.Combine(
            FindRepoRoot(), "data", "packs", "_official", "duties", "t08avatar",
            "scripts", "T08avatarEncounterScript.cs");
        var loaded = new EncounterScriptCompiler().CompileFromFiles([scriptPath], tempCacheDir);
        Assert.True(loaded.Succeeded, $"t08avatar script compile failed: {loaded.ErrorSummary}");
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
            Header = new CombatFrameHeader(nowMs, TerritoryT8, frameIdx++),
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
    public void Arena_Ownership_And_SavageIsolation_AreExact()
    {
        var loaded = LoadScript(out var tempDir);
        try
        {
            var script = loaded.Script!;
            Assert.Equal("t08avatar", script.DutyKey);
            Assert.Equal(TerritoryT8, script.TerritoryId);
            var module = Assert.IsAssignableFrom<EncounterModule>(script);

            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            ulong frameIdx = 1UL;
            var boss = MakeEntity(BossEntityId, 0u, ArenaCenter, currentTargetObjectId: AllyPlayerId);

            Step(module, tracker, sink, 10_000L, ref frameIdx, ArenaCenter, ArenaCenter, [boss], []);

            Assert.Equal(ArenaBoundsKind.Rect, sink.ArenaBounds.Kind);
            Assert.True(sink.ArenaBounds.ContainsRawPoint(ArenaCenter));
            Assert.True(sink.ArenaBounds.ContainsRawPoint(new Vector2(-24.4f, 105.33f)));
            Assert.True(sink.ArenaBounds.ContainsRawPoint(new Vector2(19.0f, 105.33f)));
            Assert.False(sink.ArenaBounds.ContainsRawPoint(new Vector2(25f, 105.33f)));
            Assert.False(sink.ArenaBounds.ContainsRawPoint(new Vector2(-2.69f, 132f)));

            uint[] expectedActions =
            [
                1986u, 1987u, 1988u, 1989u, 1990u, 1991u, 1992u, 1993u, 1994u,
                1995u, 1996u, 1997u, 1998u, 1999u, 2000u, 2001u, 2002u, 2003u,
                2004u, 2171u, 2172u, 2173u
            ];
            foreach (var aid in expectedActions)
                Assert.True(ContainsId(sink.EngineOwnedActionIds, aid), $"Missing T8 owned actionId {aid}");
            Assert.True(ContainsId(sink.EngineOwnedHeadmarkerIds, 17u));
            Assert.True(ContainsId(sink.EngineOwnedTetherIds, 5u));

            foreach (var savageId in SavageForbiddenActionIds)
                Assert.False(ContainsId(sink.EngineOwnedActionIds, savageId), $"Savage T8 actionId {savageId} leaked into normal T8");
            foreach (var otherId in OtherTurnForbiddenActionIds)
                Assert.False(ContainsId(sink.EngineOwnedActionIds, otherId), $"Other Coil turn actionId {otherId} leaked into T8");
        }
        finally
        {
            loaded.Dispose();
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void BallisticMissileCircles_UseSourceActorAnd4sDuration()
    {
        var loaded = LoadScript(out var tempDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            ulong frameIdx = 1UL;
            var src = ArenaCenter + new Vector2(-5f, -5f);
            var castPos = new Vector3(ArenaCenter.X + 6f, 0f, ArenaCenter.Y + 6f);
            var boss = MakeEntity(BossEntityId, 0u, src, currentTargetObjectId: AllyPlayerId);

            long nowMs = 10_000L;
            ushort seq = 1;
            ulong evId = 1UL;
            (uint Aid, float ExpectedRadius)[] cases = [(2171u, 1f), (2172u, 2f), (2173u, 4f)];
            foreach (var (aid, expectedRadius) in cases)
            {
                var t0 = Step(module, tracker, sink, nowMs, ref frameIdx, ArenaCenter, ArenaCenter, [boss],
                    [new CombatEvent(CombatEventKind.CastStarted, BossEntityId, aid, nowMs, seq++, evId++) { EffectPositionYalms = castPos }]);

                var found = false;
                for (var i = 0; i < sink.Hazards.Length; i++)
                {
                    if (sink.HazardMeta[i].ActionId != aid)
                        continue;
                    found = true;
                    Assert.Equal(HazardKind.Circle, sink.Hazards[i].Kind);
                    Assert.Equal(src, sink.Hazards[i].Origin);
                    Assert.Equal(expectedRadius, sink.Hazards[i].Param1);
                    Assert.Equal(t0 + 4f, sink.Hazards[i].EndSec, precision: 2);
                }
                Assert.True(found, $"Expected Ballistic Missile omen hazard for {aid}");

                nowMs += 4_500L;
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
    public void GaseousBombStack_AllaganField_And_ResetRun_WorkCleanly()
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
            var ally = MakeEntity(AllyPlayerId, 0u, ArenaCenter + new Vector2(4f, 0f), category: CombatEntityCategory.PartyMember, isHostile: false);

            // Gaseous Bomb stack marker (HM 17u -> clears on 1990u ActionEffect).
            Step(module, tracker, sink, 20_000L, ref frameIdx, ArenaCenter, ArenaCenter + new Vector2(4f, 0f), [boss, ally],
                [new CombatEvent(CombatEventKind.Headmarker, BossEntityId, 17u, 20_000L, 1, 1UL, TargetObjectId: AllyPlayerId)]);
            Assert.Equal(AllyPlayerId, sink.ActiveStackGoalTargetId);

            Step(module, tracker, sink, 24_500L, ref frameIdx, ArenaCenter, ArenaCenter + new Vector2(4f, 0f), [boss, ally],
                [new CombatEvent(CombatEventKind.ActionEffect, BossEntityId, 1990u, 24_500L, 2, 2UL, TargetObjectId: AllyPlayerId)]);
            Assert.Equal(0UL, sink.ActiveStackGoalTargetId);

            // Allagan Field (1988u cast -> clears on Critical Surge 1989u ActionEffect).
            Step(module, tracker, sink, 30_000L, ref frameIdx, ArenaCenter, ArenaCenter + new Vector2(4f, 0f), [boss, ally],
                [new CombatEvent(CombatEventKind.CastStarted, BossEntityId, 1988u, 30_000L, 3, 3UL, TargetObjectId: AllyPlayerId)]);
            Assert.NotNull(sink.NextHealCheckInSec);
            Assert.True(sink.NextHealCheckInSec!.Value > 0f);

            Step(module, tracker, sink, 61_000L, ref frameIdx, ArenaCenter, ArenaCenter + new Vector2(4f, 0f), [boss, ally],
                [new CombatEvent(CombatEventKind.ActionEffect, BossEntityId, 1989u, 61_000L, 4, 4UL, TargetObjectId: AllyPlayerId)]);
            Assert.Null(sink.NextHealCheckInSec);

            // ResetRun clears active mechanics cleanly.
            Step(module, tracker, sink, 70_000L, ref frameIdx, ArenaCenter, ArenaCenter + new Vector2(4f, 0f), [boss, ally],
                [new CombatEvent(CombatEventKind.Headmarker, BossEntityId, 17u, 70_000L, 5, 5UL, TargetObjectId: AllyPlayerId)]);
            Assert.Equal(AllyPlayerId, sink.ActiveStackGoalTargetId);
            script.ResetRun();
            Step(module, tracker, sink, 70_500L, ref frameIdx, ArenaCenter, ArenaCenter + new Vector2(4f, 0f), [boss, ally], []);
            Assert.Equal(0UL, sink.ActiveStackGoalTargetId);
        }
        finally
        {
            loaded.Dispose();
            TryDeleteTempDir(tempDir);
        }
    }
}
