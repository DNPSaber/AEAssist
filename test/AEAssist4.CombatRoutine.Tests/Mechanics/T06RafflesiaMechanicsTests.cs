using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Mechanics;

/// <summary>
/// Unit regression tests for <c>t06rafflesia</c> (The Second Coil of Bahamut - Turn 1, Territory 355, CFC 98):
/// verifies bounded Circle arena (-271.09, 32.88, r=24.6), Acid Rain SimpleAoeComponent (1953u, 2.5s CL),
/// Blighted Bouquet (1949u Pyretic override), Thorn Whip (Tether 18u / 2169u), Floral Trap / Devour
/// (HM 13u / 1945u / 1946u), Rotten Stench LineStack (HM 14u / 1954u), three-bucket ownership,
/// and strict exclusion of Second Coil Savage CFC 102 IDs (2484-2500).
/// </summary>
public sealed class T06RafflesiaMechanicsTests
{
    private const uint TerritoryT6 = 355u;
    private static readonly Vector2 ArenaCenter = new(-271.09f, 32.88f);

    private const ulong SelfPlayerId = 0x1000_0001UL;
    private const ulong AllyPlayerId = 0x1000_0002UL;
    private const ulong BossEntityId = 0x4000_0100UL;

    private static readonly uint[] ExcludedSavageIds =
    [
        2484u, 2488u, 2490u, 2491u, 2493u, 2497u, 2500u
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
        tempCacheDir = Path.Combine(Path.GetTempPath(), $"ae4_t06rafflesia_test_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempCacheDir);
        var scriptPath = Path.Combine(
            FindRepoRoot(), "data", "packs", "_official", "duties", "t06rafflesia", "scripts", "T06rafflesiaEncounterScript.cs");
        var loaded = new EncounterScriptCompiler().CompileFromFiles([scriptPath], tempCacheDir);
        Assert.True(loaded.Succeeded, $"t06rafflesia script compile failed: {loaded.ErrorSummary}");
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
        CurrentHp: category == CombatEntityCategory.PartyMember ? 10_000u : 800_000u,
        MaxHp: category == CombatEntityCategory.PartyMember ? 10_000u : 800_000u,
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
            Header = new CombatFrameHeader(nowMs, TerritoryT6, frameIdx++),
            Player = new PlayerSnapshot(
                SelfPlayerId,
                JobId.Viper,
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
                Role = JobRole.MeleeDps
            },
            Entities = entities,
            Party = new PartyMemberSnapshot[]
            {
                new(0, SelfPlayerId, JobId.Viper, 50, 10_000u, 10_000u, 10_000u, 10_000u, false)
                {
                    Role = JobRole.MeleeDps,
                    PositionYalms = new Vector3(playerXZ.X, 0f, playerXZ.Y)
                },
                new(1, AllyPlayerId, JobId.Paladin, 50, 14_000u, 14_000u, 10_000u, 10_000u, false)
                {
                    Role = JobRole.Tank,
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
    public void ArenaAndThreeBucketOwnership_ExcludeSavageT6Ids()
    {
        var loaded = LoadScript(out var tempDir);
        try
        {
            var script = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var iface = Assert.IsAssignableFrom<IEncounterScript>(loaded.Script);
            Assert.Equal("t06rafflesia", iface.DutyKey);
            Assert.Equal(TerritoryT6, iface.TerritoryId);

            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            ulong frameIdx = 1UL;
            var boss = MakeEntity(BossEntityId, 0u, ArenaCenter, currentTargetObjectId: AllyPlayerId);
            Step(script, tracker, sink, 10_000L, ref frameIdx, ArenaCenter, ArenaCenter, [boss], []);

            Assert.False(sink.ArenaBounds.IsUnbounded);
            Assert.Equal(ArenaBoundsKind.Circle, sink.ArenaBounds.Kind);
            Assert.True(sink.ArenaBounds.ContainsRawPoint(ArenaCenter));
            Assert.False(sink.ArenaBounds.ContainsRawPoint(ArenaCenter + new Vector2(30f, 0f)));

            foreach (var aid in new[] { 1943u, 1945u, 1946u, 1947u, 1949u, 1950u, 1952u, 1953u, 1954u, 2156u, 2169u, 2170u })
                Assert.True(ContainsId(sink.EngineOwnedActionIds, aid), $"Missing T6 owned actionId {aid}");
            Assert.True(ContainsId(sink.EngineOwnedHeadmarkerIds, 13u));
            Assert.True(ContainsId(sink.EngineOwnedHeadmarkerIds, 14u));
            Assert.True(ContainsId(sink.EngineOwnedTetherIds, 18u));

            foreach (var savageId in ExcludedSavageIds)
                Assert.False(ContainsId(sink.EngineOwnedActionIds, savageId), $"Savage T6 ID {savageId} leaked into T6 Normal!");
        }
        finally
        {
            loaded.Dispose();
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void AcidRainAndBlightedBouquet_EmitExactTimingsAndClearOnFinish()
    {
        var loaded = LoadScript(out var tempDir);
        try
        {
            var script = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            ulong frameIdx = 1UL;
            var boss = MakeEntity(BossEntityId, 0u, ArenaCenter, currentTargetObjectId: AllyPlayerId);
            var ally = MakeEntity(AllyPlayerId, 0u, ArenaCenter + new Vector2(6f, 0f), category: CombatEntityCategory.PartyMember, isHostile: false);
            var castPos = new Vector3(ArenaCenter.X + 8f, 0f, ArenaCenter.Y + 4f);
            var castXZ = new Vector2(castPos.X, castPos.Z);

            var t0 = Step(script, tracker, sink, 10_000L, ref frameIdx, ArenaCenter, ArenaCenter + new Vector2(6f, 0f),
                [boss, ally],
                [new CombatEvent(CombatEventKind.CastStarted, BossEntityId, 1953u, 10_000L, 1, 1UL) { EffectPositionYalms = castPos }]);

            var foundAcid = false;
            for (var i = 0; i < sink.Hazards.Length; i++)
            {
                if (sink.HazardMeta[i].ActionId != 1953u)
                    continue;
                foundAcid = true;
                Assert.Equal(HazardKind.Circle, sink.Hazards[i].Kind);
                Assert.Equal(castXZ, sink.Hazards[i].Origin);
                Assert.Equal(6f, sink.Hazards[i].Param1, precision: 2);
                Assert.Equal(t0 + 2.5f, sink.Hazards[i].EndSec, precision: 2);
            }
            Assert.True(foundAcid, "Expected Acid Rain circle hazard (1953u) at cast location with 2.5s duration.");

            Step(script, tracker, sink, 13_000L, ref frameIdx, ArenaCenter, ArenaCenter + new Vector2(6f, 0f),
                [boss, ally],
                [new CombatEvent(CombatEventKind.CastFinished, BossEntityId, 1953u, 13_000L, 2, 2UL)]);
            for (var i = 0; i < sink.HazardMeta.Length; i++)
                Assert.NotEqual(1953u, sink.HazardMeta[i].ActionId);

            // Blighted Bouquet (1949u): emits Pyretic stillness window and clears on CastFinished.
            var tBlight = Step(script, tracker, sink, 20_000L, ref frameIdx, ArenaCenter, ArenaCenter + new Vector2(6f, 0f),
                [boss, ally],
                [new CombatEvent(CombatEventKind.CastStarted, BossEntityId, 1949u, 20_000L, 3, 3UL)]);
            Assert.True(sink.StillnessWindow.IsActive);
            Assert.Equal(WorldSpecialMode.Pyretic, sink.StillnessWindow.Mode);
            Assert.Equal(tBlight + 4.0f, sink.StillnessWindow.ScheduledEndSec, precision: 2);

            Step(script, tracker, sink, 24_500L, ref frameIdx, ArenaCenter, ArenaCenter + new Vector2(6f, 0f),
                [boss, ally],
                [new CombatEvent(CombatEventKind.CastFinished, BossEntityId, 1949u, 24_500L, 4, 4UL)]);
            Assert.False(sink.StillnessWindow.IsActive);
        }
        finally
        {
            loaded.Dispose();
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void ThornWhipFloralTrapAndRottenStench_EmitAndClearCleanly()
    {
        var loaded = LoadScript(out var tempDir);
        try
        {
            var script = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            ulong frameIdx = 1UL;
            var boss = MakeEntity(BossEntityId, 0u, ArenaCenter, currentTargetObjectId: AllyPlayerId);
            var ally = MakeEntity(AllyPlayerId, 0u, ArenaCenter + new Vector2(0f, 8f), category: CombatEntityCategory.PartyMember, isHostile: false);

            // Thorn Whip (Tether 18u): emits PairDistanceBand and clears on TetherBroken.
            Step(script, tracker, sink, 10_000L, ref frameIdx, ArenaCenter + new Vector2(-5f, 0f), ArenaCenter + new Vector2(0f, 8f),
                [boss, ally],
                [new CombatEvent(CombatEventKind.Tether, SelfPlayerId, 18u, 10_000L, 1, 1UL, TargetObjectId: AllyPlayerId)]);
            Assert.True(sink.CoupledBands.Length >= 1);
            Assert.Equal(CoupledBandKind.PairDistanceBand, sink.CoupledBands[0].Kind);

            Step(script, tracker, sink, 12_000L, ref frameIdx, ArenaCenter + new Vector2(-5f, 0f), ArenaCenter + new Vector2(0f, 8f),
                [boss, ally],
                [new CombatEvent(CombatEventKind.TetherBroken, SelfPlayerId, 18u, 12_000L, 2, 2UL, TargetObjectId: AllyPlayerId)]);
            Assert.Equal(0, sink.CoupledBands.Length);

            // Floral Trap (HM 13u targeting ally): emits Devour cone (1945u) and clears on ActionEffect 1946u.
            Step(script, tracker, sink, 20_000L, ref frameIdx, ArenaCenter + new Vector2(-5f, 0f), ArenaCenter + new Vector2(0f, 8f),
                [boss, ally],
                [new CombatEvent(CombatEventKind.Headmarker, BossEntityId, 13u, 20_000L, 3, 3UL, TargetObjectId: AllyPlayerId)]);
            var foundCone = false;
            for (var i = 0; i < sink.Hazards.Length; i++)
            {
                if (sink.HazardMeta[i].ActionId == 1945u && sink.Hazards[i].Kind == HazardKind.Cone)
                    foundCone = true;
            }
            Assert.True(foundCone, "Expected Floral Trap Devour cone (1945u) targeting ally.");

            Step(script, tracker, sink, 22_000L, ref frameIdx, ArenaCenter + new Vector2(-5f, 0f), ArenaCenter + new Vector2(0f, 8f),
                [boss, ally],
                [new CombatEvent(CombatEventKind.ActionEffect, BossEntityId, 1946u, 22_000L, 4, 4UL, TargetObjectId: AllyPlayerId)]);
            for (var i = 0; i < sink.HazardMeta.Length; i++)
                Assert.NotEqual(1945u, sink.HazardMeta[i].ActionId);

            // Rotten Stench (HM 14u targeting ally): activates LineStackComponent (1954u).
            Step(script, tracker, sink, 30_000L, ref frameIdx, ArenaCenter + new Vector2(-5f, 0f), ArenaCenter + new Vector2(0f, 8f),
                [boss, ally],
                [new CombatEvent(CombatEventKind.Headmarker, BossEntityId, 14u, 30_000L, 5, 5UL, TargetObjectId: AllyPlayerId)]);
            Assert.True(sink.HasGoal || sink.Hazards.Length >= 1, "Expected Rotten Stench line stack emission.");
        }
        finally
        {
            loaded.Dispose();
            TryDeleteTempDir(tempDir);
        }
    }
}
