using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Mechanics;

/// <summary>
/// Unit regression tests for <c>d04malikahs_well</c> (Malikah's Well, Territory 836, CFC 656):
/// covers all 3 bosses (Greater Armadillo, Amphibious Talos, Storge) via
/// <see cref="MultiBossEncounterScript.SyncActiveBoss(in CombatFrame)"/>, verifying bounded arenas,
/// all 8 SimpleAoeComponent instances with explicit CN Lumina durations and SourceActor origins for all
/// ta=false/range=0 casts, StackWithCastComponent(15590u) 5s duration + hysteresis + cleanup,
/// three-bucket ownership, and CastFinished cleanup.
/// </summary>
public sealed class D04MalikahsWellMechanicsTests
{
    private const uint TerritoryMalikahsWell = 836u;
    private const uint OidArmadillo = 0x2679u;
    private const uint OidTalos = 0x267Au;
    private const uint OidStorge = 0x267Bu;

    private static readonly Vector2 ArmadilloCenter = new(278f, 204f);
    private static readonly Vector2 TalosCenter = new(208f, 275f);
    private static readonly Vector2 StorgeCenter = new(196f, -95f);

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
        tempCacheDir = Path.Combine(Path.GetTempPath(), $"ae4_d04malikahs_well_test_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempCacheDir);
        var scriptPath = Path.Combine(
            FindRepoRoot(), "data", "packs", "_official", "duties", "d04malikahs_well", "scripts", "D04malikahsWellEncounterScript.cs");
        var loaded = new EncounterScriptCompiler().CompileFromFiles([scriptPath], tempCacheDir);
        Assert.True(loaded.Succeeded, $"d04malikahs_well script compile failed: {loaded.ErrorSummary}");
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
        bool isTargetable = true,
        bool isHostile = true,
        ulong? currentTargetObjectId = null,
        ulong? castTargetObjectId = null) => new(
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
        IsTargetable: isTargetable,
        IsHostile: isHostile,
        IsDead: false,
        InCombat: true,
        CurrentHp: category == CombatEntityCategory.PartyMember ? 100_000u : 2_000_000u,
        MaxHp: category == CombatEntityCategory.PartyMember ? 100_000u : 2_000_000u,
        CurrentMp: 0u,
        MaxMp: 0u,
        CurrentTargetObjectId: currentTargetObjectId)
    {
        ObjectKind = category == CombatEntityCategory.PartyMember ? EntityObjectKind.Player : EntityObjectKind.BattleNpc,
        CastTargetObjectId = castTargetObjectId
    };

    private static float Step(
        MultiBossEncounterScript script,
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
            Header = new CombatFrameHeader(nowMs, TerritoryMalikahsWell, frameIdx++),
            Player = new PlayerSnapshot(
                SelfPlayerId,
                JobId.Viper,
                77,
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
                new(0, SelfPlayerId, JobId.Viper, 77, 100_000u, 100_000u, 10_000u, 10_000u, false)
                {
                    Role = JobRole.MeleeDps,
                    PositionYalms = new Vector3(playerXZ.X, 0f, playerXZ.Y)
                },
                new(1, AllyPlayerId, JobId.Paladin, 77, 140_000u, 140_000u, 10_000u, 10_000u, false)
                {
                    Role = JobRole.Tank,
                    PositionYalms = new Vector3(allyXZ.X, 0f, allyXZ.Y)
                }
            },
            Statuses = Array.Empty<StatusSnapshot>(),
            Events = new CombatEventBatch(Math.Max(0L, nowMs - 16L), nowMs, new EventLoss(EventLossKind.Complete, null), events)
        };

        var active = script.SyncActiveBoss(in frame);
        var world = tracker.ProcessFrame(in frame, active);
        sink.BeginFrame(world.NowSec);
        script.Update(in world);
        script.Emit(in world, sink);
        return world.NowSec;
    }

    private static void VerifyAoeCases(
        MultiBossEncounterScript script,
        uint bossOid,
        Vector2 arenaCenter,
        Vector2 sourcePos,
        Vector3 castLoc,
        (uint Aid, Vector2 ExpectedOrigin, float ExpectedDur)[] cases)
    {
        var tracker = new EncounterWorldTracker();
        var sink = new EncounterMechanicSink();
        ulong frameIdx = 1UL;
        var boss = MakeEntity(BossEntityId, bossOid, sourcePos, currentTargetObjectId: AllyPlayerId);
        var ally = MakeEntity(AllyPlayerId, 0u, arenaCenter, category: CombatEntityCategory.PartyMember, isHostile: false);

        long nowMs = 10_000L;
        ushort seq = 1;
        ulong evId = 1UL;
        foreach (var (aid, expectedOrigin, expectedDur) in cases)
        {
            var t0 = Step(script, tracker, sink, nowMs, ref frameIdx, arenaCenter, arenaCenter,
                [boss, ally],
                [new CombatEvent(CombatEventKind.CastStarted, BossEntityId, aid, nowMs, seq++, evId++) { EffectPositionYalms = castLoc }]);

            var found = false;
            var hazards = sink.Hazards;
            var meta = sink.HazardMeta;
            for (var i = 0; i < hazards.Length; i++)
            {
                if (meta[i].ActionId != aid)
                    continue;
                found = true;
                Assert.Equal(expectedOrigin, hazards[i].Origin);
                Assert.Equal(t0 + expectedDur, hazards[i].EndSec, precision: 2);
            }
            Assert.True(found, $"Expected hazard for actionId {aid} on boss 0x{bossOid:X}");

            nowMs += (long)(expectedDur * 1000f) + 500L;
            Step(script, tracker, sink, nowMs, ref frameIdx, arenaCenter, arenaCenter,
                [boss, ally],
                [new CombatEvent(CombatEventKind.CastFinished, BossEntityId, aid, nowMs, seq++, evId++)]);

            var postMeta = sink.HazardMeta;
            for (var i = 0; i < postMeta.Length; i++)
                Assert.NotEqual(aid, postMeta[i].ActionId);
            nowMs += 1_000L;
        }
    }

    [Fact]
    public void Boss1Armadillo_SimpleAoesStackAndOwnershipAreExact()
    {
        var loaded = LoadScript(out var tempDir);
        try
        {
            var script = Assert.IsAssignableFrom<MultiBossEncounterScript>(loaded.Script);
            Assert.Equal("d04malikahs_well", script.DutyKey);
            Assert.Equal(TerritoryMalikahsWell, script.TerritoryId);

            var src = new Vector2(273f, 199f);
            var castPos = new Vector3(285f, 0f, 211f);
            var castXZ = new Vector2(castPos.X, castPos.Z);
            VerifyAoeCases(script, OidArmadillo, ArmadilloCenter, src, castPos,
            [
                (15929u, castXZ, 3.5f),
                (15593u, castXZ, 3f),
                (15594u, castXZ, 3f)
            ]);

            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            ulong frameIdx = 1UL;
            var allyXZ = new Vector2(283f, 204f);
            var boss = MakeEntity(BossEntityId, OidArmadillo, ArmadilloCenter, currentTargetObjectId: AllyPlayerId, castTargetObjectId: AllyPlayerId);
            var ally = MakeEntity(AllyPlayerId, 0u, allyXZ, category: CombatEntityCategory.PartyMember, isHostile: false);

            Step(script, tracker, sink, 50_000L, ref frameIdx, ArmadilloCenter, allyXZ,
                [boss, ally],
                [new CombatEvent(CombatEventKind.CastStarted, BossEntityId, 15590u, 50_000L, 1, 1UL, TargetObjectId: AllyPlayerId)]);

            Assert.True(sink.ArenaBounds.ContainsRawPoint(ArmadilloCenter));
            Assert.False(sink.ArenaBounds.ContainsRawPoint(ArmadilloCenter + new Vector2(30f, 0f)));
            foreach (var aid in new[] { 15589u, 15590u, 15591u, 15592u, 15593u, 15594u, 15929u, 16776u })
                Assert.True(ContainsId(sink.EngineOwnedActionIds, aid), $"Missing B1 owned actionId {aid}");

            // Advance past EncounterMechanicSink stackConfirmationSec (0.2s) hysteresis.
            Step(script, tracker, sink, 50_300L, ref frameIdx, ArmadilloCenter, allyXZ, [boss, ally], []);
            Assert.True(sink.HasGoal);
            Assert.Equal(GoalHintKind.StackOnAlly, sink.LastGoalHintKind);
            Assert.Equal(4.8f, sink.Goal.MaxRangeYalms, precision: 2);

            // StackWithCastComponent clears on OnEventCast (CombatEventKind.ActionEffect), not CastFinished.
            Step(script, tracker, sink, 54_800L, ref frameIdx, ArmadilloCenter, allyXZ, [boss, ally], []);
            Assert.True(sink.HasGoal);

            Step(script, tracker, sink, 55_000L, ref frameIdx, ArmadilloCenter, allyXZ,
                [boss, ally],
                [new CombatEvent(CombatEventKind.ActionEffect, BossEntityId, 15590u, 55_000L, 2, 2UL, TargetObjectId: AllyPlayerId)]);
            Assert.False(sink.HasGoal);
        }
        finally
        {
            loaded.Dispose();
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void Boss2Talos_SimpleAoesAndOwnershipAreExact()
    {
        var loaded = LoadScript(out var tempDir);
        try
        {
            var script = Assert.IsAssignableFrom<MultiBossEncounterScript>(loaded.Script);
            var src = new Vector2(203f, 270f);
            var castPos = new Vector3(215f, 0f, 282f);
            VerifyAoeCases(script, OidTalos, TalosCenter, src, castPos,
            [
                (15597u, src, 7f),
                (15598u, src, 3.5f)
            ]);

            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            ulong frameIdx = 1UL;
            var boss = MakeEntity(BossEntityId, OidTalos, TalosCenter, currentTargetObjectId: AllyPlayerId);
            Step(script, tracker, sink, 50_000L, ref frameIdx, TalosCenter, TalosCenter, [boss], []);
            Assert.True(sink.ArenaBounds.ContainsRawPoint(TalosCenter));
            Assert.False(sink.ArenaBounds.ContainsRawPoint(TalosCenter + new Vector2(30f, 0f)));
            foreach (var aid in new[] { 15595u, 15596u, 15597u, 15598u, 15599u, 15600u })
                Assert.True(ContainsId(sink.EngineOwnedActionIds, aid), $"Missing B2 owned actionId {aid}");
            foreach (var hm in new[] { 156u, 157u })
                Assert.True(ContainsId(sink.EngineOwnedHeadmarkerIds, hm), $"Missing B2 owned headmarker {hm}");
        }
        finally
        {
            loaded.Dispose();
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void Boss3Storge_SimpleAoesAndOwnershipAreExact()
    {
        var loaded = LoadScript(out var tempDir);
        try
        {
            var script = Assert.IsAssignableFrom<MultiBossEncounterScript>(loaded.Script);
            var src = new Vector2(191f, -100f);
            var castPos = new Vector3(203f, 0f, -88f);
            VerifyAoeCases(script, OidStorge, StorgeCenter, src, castPos,
            [
                (15605u, new Vector2(castPos.X, castPos.Z), 5f),
                (15602u, new Vector2(castPos.X, castPos.Z), 5f),
                (15607u, src, 2.5f)
            ]);

            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            ulong frameIdx = 1UL;
            var boss = MakeEntity(BossEntityId, OidStorge, StorgeCenter, currentTargetObjectId: AllyPlayerId);
            Step(script, tracker, sink, 50_000L, ref frameIdx, StorgeCenter, StorgeCenter, [boss], []);
            Assert.Equal(ArenaBoundsKind.Circle, sink.ArenaBounds.Kind);
            Assert.True(sink.ArenaBounds.ContainsRawPoint(StorgeCenter));
            Assert.False(sink.ArenaBounds.ContainsRawPoint(StorgeCenter + new Vector2(25f, 0f)));
            foreach (var aid in new[] { 15601u, 15602u, 15605u, 15607u, 15609u, 15610u, 15886u, 15887u })
                Assert.True(ContainsId(sink.EngineOwnedActionIds, aid), $"Missing B3 owned actionId {aid}");
        }
        finally
        {
            loaded.Dispose();
            TryDeleteTempDir(tempDir);
        }
    }
}
