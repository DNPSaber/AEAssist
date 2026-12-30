using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Mechanics;

/// <summary>
/// Unit regression tests for <c>d_o3d1_1142</c> (The Sirensong Sea, Territory 1142, CFC 238):
/// covers all 3 bosses (Lugat, The Governor, Lorelei) via
/// <see cref="MultiBossEncounterScript.SyncActiveBoss(in CombatFrame)"/>, verifying bounded arenas,
/// all 4 SimpleAoeComponent instances with explicit CN Lumina durations (8026u 4s, 8027u 4s,
/// 8022u 5s, 8040u 3.5s) and CastLocation origins, ShadowFlow 6-cone + circle hazard emission
/// and ownership (8031u/8034u), Enter Night pull-in/untether lifecycle (HM 22u / tether 61u),
/// Lorelei arena shrink (EState 0x001/0x002), Morbid Advance forced march, and three-bucket ownership.
/// </summary>
public sealed class DO3d11142MechanicsTests
{
    private const uint TerritorySirensong = 1142u;
    private const uint OidLugat = 0x1AFBu;
    private const uint OidTheGovernor = 0x1AFCu;
    private const uint OidGroveller = 0x1AFDu;
    private const uint OidLorelei = 0x1AFEu;

    private static readonly Vector2 LugatCenter = new(-2.7f, -217f);
    private static readonly Vector2 GovernorCenter = new(-8f, 79f);
    private static readonly Vector2 LoreleiCenter = new(-44.5f, 465f);

    private const ulong SelfPlayerId = 0x1000_0001UL;
    private const ulong AllyPlayerId = 0x1000_0002UL;
    private const ulong BossEntityId = 0x4000_0100UL;
    private const ulong AddEntityId = 0x4000_0200UL;
    private const ulong EObjEntityId = 0x4000_0300UL;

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
        tempCacheDir = Path.Combine(Path.GetTempPath(), $"ae4_d_o3d1_1142_test_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempCacheDir);
        var scriptPath = Path.Combine(
            FindRepoRoot(), "data", "packs", "_official", "duties", "d_o3d1_1142", "scripts", "DO3d11142EncounterScript.cs");
        var loaded = new EncounterScriptCompiler().CompileFromFiles([scriptPath], tempCacheDir);
        Assert.True(loaded.Succeeded, $"d_o3d1_1142 script compile failed: {loaded.ErrorSummary}");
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
        float facingRad = 0f) => new(
        ObjectId: objectId,
        DataId: dataId,
        Category: category,
        PositionYalms: new Vector3(posXZ.X, 0f, posXZ.Y),
        HitboxRadiusYalms: category == CombatEntityCategory.PartyMember ? 0.5f : 3f,
        FacingRadians: facingRad,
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
        ObjectKind = category == CombatEntityCategory.PartyMember ? EntityObjectKind.Player : EntityObjectKind.BattleNpc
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
            Header = new CombatFrameHeader(nowMs, TerritorySirensong, frameIdx++),
            Player = new PlayerSnapshot(
                SelfPlayerId,
                JobId.Viper,
                61,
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
                new(0, SelfPlayerId, JobId.Viper, 61, 100_000u, 100_000u, 10_000u, 10_000u, false)
                {
                    Role = JobRole.MeleeDps,
                    PositionYalms = new Vector3(playerXZ.X, 0f, playerXZ.Y)
                },
                new(1, AllyPlayerId, JobId.Paladin, 61, 140_000u, 140_000u, 10_000u, 10_000u, false)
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
    public void Boss1Lugat_SimpleAoesStackAndOwnershipAreExact()
    {
        var loaded = LoadScript(out var tempDir);
        try
        {
            var script = Assert.IsAssignableFrom<MultiBossEncounterScript>(loaded.Script);
            Assert.Equal("d_o3d1_1142", script.DutyKey);
            Assert.Equal(TerritorySirensong, script.TerritoryId);

            var src = new Vector2(-7.7f, -222f);
            var castPos = new Vector3(3.3f, 0f, -210f);
            var castXZ = new Vector2(castPos.X, castPos.Z);
            VerifyAoeCases(script, OidLugat, LugatCenter, src, castPos,
            [
                (8026u, castXZ, 4f),
                (8027u, castXZ, 4f),
                (8022u, castXZ, 5f)
            ]);

            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            ulong frameIdx = 1UL;
            var boss = MakeEntity(BossEntityId, OidLugat, LugatCenter, currentTargetObjectId: AllyPlayerId);
            var ally = MakeEntity(AllyPlayerId, 0u, LugatCenter + new Vector2(4f, 0f), category: CombatEntityCategory.PartyMember, isHostile: false);

            var t0 = Step(script, tracker, sink, 50_000L, ref frameIdx, LugatCenter, LugatCenter + new Vector2(4f, 0f),
                [boss, ally],
                [new CombatEvent(CombatEventKind.Headmarker, BossEntityId, 62u, 50_000L, 1, 1UL, TargetObjectId: AllyPlayerId, AuxiliaryValue: 62u)]);

            Assert.True(sink.ArenaBounds.ContainsRawPoint(LugatCenter));
            Assert.False(sink.ArenaBounds.ContainsRawPoint(LugatCenter + new Vector2(30f, 0f)));
            Assert.True(sink.IsExpectedSoakActive(t0));

            foreach (var aid in new[] { 8022u, 8023u, 8024u, 8025u, 8026u, 8027u })
                Assert.True(ContainsId(sink.EngineOwnedActionIds, aid), $"Missing B1 owned actionId {aid}");
            Assert.True(ContainsId(sink.EngineOwnedHeadmarkerIds, 62u));

            var t1 = Step(script, tracker, sink, 54_000L, ref frameIdx, LugatCenter, LugatCenter + new Vector2(4f, 0f),
                [boss, ally],
                [new CombatEvent(CombatEventKind.ActionEffect, BossEntityId, 8023u, 54_000L, 2, 2UL, TargetObjectId: AllyPlayerId)]);
            Assert.True(t1 > t0);
        }
        finally
        {
            loaded.Dispose();
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void Boss2TheGovernor_EnterNightShadowFlowAndOwnershipAreExact()
    {
        var loaded = LoadScript(out var tempDir);
        try
        {
            var script = Assert.IsAssignableFrom<MultiBossEncounterScript>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            ulong frameIdx = 1UL;
            var boss = MakeEntity(BossEntityId, OidTheGovernor, GovernorCenter, currentTargetObjectId: AllyPlayerId);
            var add = MakeEntity(AddEntityId, OidGroveller, GovernorCenter + new Vector2(8f, 0f));

            var t0 = Step(script, tracker, sink, 20_000L, ref frameIdx, GovernorCenter + new Vector2(-5f, 0f), GovernorCenter,
                [boss, add],
                [new CombatEvent(CombatEventKind.Headmarker, BossEntityId, 22u, 20_000L, 1, 1UL, TargetObjectId: SelfPlayerId, AuxiliaryValue: 22u)]);

            Assert.True(sink.ArenaBounds.ContainsRawPoint(GovernorCenter));
            Assert.False(sink.ArenaBounds.ContainsRawPoint(GovernorCenter + new Vector2(25f, 0f)));
            Assert.Equal(1, sink.Knockbacks.Length);
            Assert.Equal(-40f, sink.Knockbacks[0].DistanceYalms);
            Assert.True(sink.Knockbacks[0].IsRadial);
            Assert.True(t0 >= 0f);

            foreach (var aid in new[] { 8028u, 8031u, 8034u })
                Assert.True(ContainsId(sink.EngineOwnedActionIds, aid), $"Missing B2 owned actionId {aid}");
            Assert.True(ContainsId(sink.EngineOwnedHeadmarkerIds, 22u));
            Assert.True(ContainsId(sink.EngineOwnedTetherIds, 61u));

            Step(script, tracker, sink, 20_500L, ref frameIdx, GovernorCenter + new Vector2(-5f, 0f), GovernorCenter,
                [boss, add],
                [new CombatEvent(CombatEventKind.TetherBroken, BossEntityId, 61u, 20_500L, 2, 2UL, TargetObjectId: SelfPlayerId, AuxiliaryValue: 61u)]);
            Assert.Equal(0, sink.Knockbacks.Length);

            var castEvents = new CombatEvent[6];
            for (var i = 0; i < 6; i++)
                castEvents[i] = new CombatEvent(CombatEventKind.ActionEffect, BossEntityId, 8031u, 21_000L, (ushort)(3 + i), (ulong)(3 + i));

            Step(script, tracker, sink, 21_000L, ref frameIdx, GovernorCenter + new Vector2(-5f, 0f), GovernorCenter,
                [boss, add],
                castEvents);

            var coneCount = 0;
            var circleCount = 0;
            var hazards = sink.Hazards;
            var meta = sink.HazardMeta;
            for (var i = 0; i < hazards.Length; i++)
            {
                if (meta[i].ActionId == 8031u && hazards[i].Kind == HazardKind.Cone)
                    coneCount++;
                else if (meta[i].ActionId == 8034u && hazards[i].Kind == HazardKind.Circle)
                    circleCount++;
            }
            Assert.Equal(6, coneCount);
            Assert.Equal(2, circleCount);
        }
        finally
        {
            loaded.Dispose();
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void Boss3Lorelei_SimpleAoeArenaShrinkMarchAndOwnershipAreExact()
    {
        var loaded = LoadScript(out var tempDir);
        try
        {
            var script = Assert.IsAssignableFrom<MultiBossEncounterScript>(loaded.Script);
            var src = new Vector2(-49.5f, 460f);
            var castPos = new Vector3(-39.5f, 0f, 470f);
            var castXZ = new Vector2(castPos.X, castPos.Z);
            VerifyAoeCases(script, OidLorelei, LoreleiCenter, src, castPos,
            [
                (8040u, castXZ, 3.5f)
            ]);

            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            ulong frameIdx = 1UL;
            var boss = MakeEntity(BossEntityId, OidLorelei, LoreleiCenter, currentTargetObjectId: AllyPlayerId);

            Step(script, tracker, sink, 30_000L, ref frameIdx, LoreleiCenter, LoreleiCenter, [boss], []);
            Assert.True(sink.ArenaBounds.ContainsRawPoint(LoreleiCenter + new Vector2(18f, 0f)));
            Assert.False(sink.ArenaBounds.ContainsRawPoint(LoreleiCenter + new Vector2(25f, 0f)));

            foreach (var aid in new[] { 8037u, 8038u, 8039u, 8040u, 8041u })
                Assert.True(ContainsId(sink.EngineOwnedActionIds, aid), $"Missing B3 owned actionId {aid}");

            Step(script, tracker, sink, 31_000L, ref frameIdx, LoreleiCenter, LoreleiCenter,
                [boss],
                [new CombatEvent(CombatEventKind.EventObjectState, EObjEntityId, 0x002u, 31_000L, 1, 1UL)]);
            Assert.True(sink.ArenaBounds.ContainsRawPoint(LoreleiCenter + new Vector2(15f, 0f)));
            Assert.False(sink.ArenaBounds.ContainsRawPoint(LoreleiCenter + new Vector2(18f, 0f)));

            Step(script, tracker, sink, 32_000L, ref frameIdx, LoreleiCenter, LoreleiCenter,
                [boss],
                [new CombatEvent(CombatEventKind.EventObjectState, EObjEntityId, 0x001u, 32_000L, 2, 2UL)]);
            Assert.True(sink.ArenaBounds.ContainsRawPoint(LoreleiCenter + new Vector2(18f, 0f)));

            Step(script, tracker, sink, 33_000L, ref frameIdx, LoreleiCenter, LoreleiCenter,
                [boss],
                [new CombatEvent(CombatEventKind.CastStarted, BossEntityId, 8037u, 33_000L, 3, 3UL)]);
            Assert.Equal(1, sink.ForcedMarches.Length);
            Assert.Equal(18f, sink.ForcedMarches[0].DistanceYalms);
            Assert.True(float.IsFinite(sink.ForcedMarches[0].DirectionRad));
        }
        finally
        {
            loaded.Dispose();
            TryDeleteTempDir(tempDir);
        }
    }
}
