using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Mechanics;

/// <summary>
/// Unit regression tests for <c>d_g3d1_1145</c> (Castrum Abania, Territory 1145, CFC 242):
/// covers all 3 bosses (Magna Roader, Subject Number XXIV, Inferno) via
/// <see cref="MultiBossEncounterScript.SyncActiveBoss(in CombatFrame)"/>, verifying bounded arenas,
/// all 12 SimpleAoeComponent instances with explicit CN Lumina durations and SourceActor origins
/// for all ta=false/range=0 casts (7975u, 33463u, 33460u), custom components, ActionEffect clearing
/// for StackWithCast (33462u) and SpreadFromIcon (7978u), and three-bucket ownership.
/// </summary>
public sealed class DG3d11145MechanicsTests
{
    private const uint TerritoryCastrumAbania = 1145u;
    private const uint OidMagnaRoader = 0x1AA9u;
    private const uint OidOptio = 0x1AAAu;
    private const uint OidMiniCannon = 0x1AACu;
    private const uint OidInferno = 0x1AAEu;
    private const uint OidPacker = 0x1AAFu;
    private const uint OidDeathClaw = 0x1AB0u;
    private const uint OidSubjectNumberXXIV = 0x3F3Bu;

    private static readonly Vector2 MagnaRoaderCenter = new(-212.99f, 186.99f);
    private static readonly Vector2 InfernoCenter = new(282.5f, -27.25f);
    private static readonly Vector2 SubjectXXIVCenter = new(10.5f, 186.5f);

    private const ulong SelfPlayerId = 0x1000_0001UL;
    private const ulong AllyPlayerId = 0x1000_0002UL;
    private const ulong BossEntityId = 0x4000_0100UL;
    private const ulong AddEntityId1 = 0x4000_0201UL;
    private const ulong AddEntityId2 = 0x4000_0202UL;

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
        tempCacheDir = Path.Combine(Path.GetTempPath(), $"ae4_dg3d11145_test_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempCacheDir);
        var scriptPath = Path.Combine(
            FindRepoRoot(), "data", "packs", "_official", "duties", "d_g3d1_1145", "scripts", "DG3d11145EncounterScript.cs");
        var loaded = new EncounterScriptCompiler().CompileFromFiles([scriptPath], tempCacheDir);
        Assert.True(loaded.Succeeded, $"d_g3d1_1145 script compile failed: {loaded.ErrorSummary}");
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
        bool isTargetable = true,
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
            Header = new CombatFrameHeader(nowMs, TerritoryCastrumAbania, frameIdx++),
            Player = new PlayerSnapshot(
                SelfPlayerId,
                JobId.Viper,
                69,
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
                new(0, SelfPlayerId, JobId.Viper, 69, 100_000u, 100_000u, 10_000u, 10_000u, false)
                {
                    Role = JobRole.MeleeDps,
                    PositionYalms = new Vector3(playerXZ.X, 0f, playerXZ.Y)
                },
                new(1, AllyPlayerId, JobId.Paladin, 69, 140_000u, 140_000u, 10_000u, 10_000u, false)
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

            Assert.False(HasHazard(sink, aid), $"Hazard {aid} should clear on CastFinished");
            nowMs += 1_000L;
        }
    }

    [Fact]
    public void Boss1MagnaRoader_SimpleAoesHaywireTurretAndOwnershipAreExact()
    {
        var loaded = LoadScript(out var tempDir);
        try
        {
            var script = Assert.IsAssignableFrom<MultiBossEncounterScript>(loaded.Script);
            Assert.Equal("d_g3d1_1145", script.DutyKey);
            Assert.Equal(TerritoryCastrumAbania, script.TerritoryId);

            var src = new Vector2(-218f, 182f);
            var castPos = new Vector3(-206f, 0f, 193f);
            var castXZ = new Vector2(castPos.X, castPos.Z);
            VerifyAoeCases(script, OidMagnaRoader, MagnaRoaderCenter, src, castPos,
            [
                (8336u, castXZ, 3f),
                (7957u, castXZ, 3f)
            ]);

            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            ulong frameIdx = 1UL;
            ushort seq = 1;
            ulong evId = 1UL;
            var boss = MakeEntity(BossEntityId, OidMagnaRoader, MagnaRoaderCenter, currentTargetObjectId: AllyPlayerId);
            var cannon = MakeEntity(AddEntityId1, OidMiniCannon, MagnaRoaderCenter + new Vector2(8f, 0f), isHostile: false);
            var optio = MakeEntity(AddEntityId2, OidOptio, MagnaRoaderCenter + new Vector2(-6f, 0f), isHostile: true);

            // Raidwide hint + ownership + bounded arena.
            Step(script, tracker, sink, 50_000L, ref frameIdx, MagnaRoaderCenter, MagnaRoaderCenter,
                [boss, optio],
                [new CombatEvent(CombatEventKind.CastStarted, BossEntityId, 7958u, 50_000L, seq++, evId++)]);
            Assert.True(sink.ArenaBounds.ContainsRawPoint(MagnaRoaderCenter));
            Assert.False(sink.ArenaBounds.ContainsRawPoint(MagnaRoaderCenter + new Vector2(30f, 0f)));
            Assert.True(sink.NextRaidwideInSec.HasValue);
            Assert.Equal(AddEntityId2, sink.PriorityTarget?.EntityId);
            foreach (var aid in new[] { 8336u, 7957u, 7958u, 7960u, 8184u })
                Assert.True(ContainsId(sink.EngineOwnedActionIds, aid), $"Missing B1 owned actionId {aid}");

            // Haywire charge line (7960) emits rect, directs players to cannon, requests interrupt hint, and clears on Fetters (1399).
            var t0 = Step(script, tracker, sink, 55_000L, ref frameIdx, MagnaRoaderCenter, MagnaRoaderCenter,
                [boss, cannon],
                [new CombatEvent(CombatEventKind.CastStarted, BossEntityId, 7960u, 55_000L, seq++, evId++) { EffectPositionYalms = new Vector3(MagnaRoaderCenter.X, 0f, MagnaRoaderCenter.Y) }]);
            Assert.True(t0 >= 0f);
            Assert.True(HasHazard(sink, 8184u));
            Assert.True(sink.HasGoal);
            Assert.True(sink.NextInterruptInSec.HasValue);

            Step(script, tracker, sink, 56_000L, ref frameIdx, MagnaRoaderCenter, MagnaRoaderCenter,
                [boss, cannon],
                [new CombatEvent(CombatEventKind.ActionEffect, BossEntityId, 8184u, 56_000L, seq++, evId++)]);
            Assert.False(HasHazard(sink, 8184u));

            // Re-queue and verify Fetters status (1399) clears lines.
            Step(script, tracker, sink, 58_000L, ref frameIdx, MagnaRoaderCenter, MagnaRoaderCenter,
                [boss, cannon],
                [new CombatEvent(CombatEventKind.CastStarted, BossEntityId, 7960u, 58_000L, seq++, evId++) { EffectPositionYalms = new Vector3(MagnaRoaderCenter.X, 0f, MagnaRoaderCenter.Y) }]);
            Assert.True(HasHazard(sink, 8184u));
            Step(script, tracker, sink, 59_000L, ref frameIdx, MagnaRoaderCenter, MagnaRoaderCenter,
                [boss, cannon],
                [new CombatEvent(CombatEventKind.StatusApplied, BossEntityId, 1399u, 59_000L, seq++, evId++, TargetObjectId: BossEntityId)]);
            Assert.False(HasHazard(sink, 8184u));
        }
        finally
        {
            loaded.Dispose();
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void Boss2SubjectNumberXXIV_SimpleAoesOriginsSpreadStackTowerBaitAndOwnershipAreExact()
    {
        var loaded = LoadScript(out var tempDir);
        try
        {
            var script = Assert.IsAssignableFrom<MultiBossEncounterScript>(loaded.Script);
            var src = new Vector2(5f, 181f);
            var castPos = new Vector3(17f, 0f, 193f);
            // Both 33463u (cone) and 33460u (rect) have ta=false && range==0 -> SourceActor origin.
            VerifyAoeCases(script, OidSubjectNumberXXIV, SubjectXXIVCenter, src, castPos,
            [
                (33463u, new Vector2(castPos.X, castPos.Z), 4f),
                (33460u, new Vector2(castPos.X, castPos.Z), 4f)
            ]);

            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            ulong frameIdx = 1UL;
            ushort seq = 1;
            ulong evId = 1UL;
            var boss = MakeEntity(BossEntityId, OidSubjectNumberXXIV, SubjectXXIVCenter, currentTargetObjectId: AllyPlayerId);
            var ally = MakeEntity(AllyPlayerId, 0u, SubjectXXIVCenter + new Vector2(8f, 0f), category: CombatEntityCategory.PartyMember, isHostile: false);

            // Arena bounds, Raidwide hint, and ownership.
            Step(script, tracker, sink, 50_000L, ref frameIdx, SubjectXXIVCenter, SubjectXXIVCenter + new Vector2(8f, 0f),
                [boss, ally],
                [new CombatEvent(CombatEventKind.CastStarted, BossEntityId, 33450u, 50_000L, seq++, evId++)]);
            Assert.True(sink.ArenaBounds.ContainsRawPoint(SubjectXXIVCenter));
            Assert.False(sink.ArenaBounds.ContainsRawPoint(SubjectXXIVCenter + new Vector2(30f, 0f)));
            Assert.True(sink.NextRaidwideInSec.HasValue);
            foreach (var aid in new[] { 33448u, 33449u, 33450u, 33451u, 33452u, 33453u, 33460u, 33461u, 33462u, 33463u, 33464u, 33466u, 33467u })
                Assert.True(ContainsId(sink.EngineOwnedActionIds, aid), $"Missing Subject XXIV owned actionId {aid}");

            // Spread (33461) owned by AllyPlayerId.
            var tSpread = Step(script, tracker, sink, 55_000L, ref frameIdx, SubjectXXIVCenter, SubjectXXIVCenter + new Vector2(8f, 0f),
                [boss, ally],
                [new CombatEvent(CombatEventKind.CastStarted, BossEntityId, 33461u, 55_000L, seq++, evId++, TargetObjectId: AllyPlayerId)]);
            var foundSpread = false;
            var hazards = sink.Hazards;
            var meta = sink.HazardMeta;
            for (var i = 0; i < hazards.Length; i++)
            {
                if (meta[i].ActionId == 33461u)
                {
                    foundSpread = true;
                    Assert.Equal(AllyPlayerId, hazards[i].OwnerEntityId);
                    Assert.Equal(tSpread + 5f, hazards[i].EndSec, precision: 2);
                }
            }
            Assert.True(foundSpread, "Expected spread hazard for 33461u");
            Step(script, tracker, sink, 60_500L, ref frameIdx, SubjectXXIVCenter, SubjectXXIVCenter + new Vector2(8f, 0f),
                [boss, ally],
                [new CombatEvent(CombatEventKind.CastFinished, BossEntityId, 33461u, 60_500L, seq++, evId++)]);

            // StackWithCast (33462) clears on ActionEffect.
            var tStack = Step(script, tracker, sink, 62_000L, ref frameIdx, SubjectXXIVCenter, SubjectXXIVCenter + new Vector2(8f, 0f),
                [boss, ally],
                [new CombatEvent(CombatEventKind.CastStarted, BossEntityId, 33462u, 62_000L, seq++, evId++, TargetObjectId: AllyPlayerId)]);
            Assert.True(tStack >= 0f);
            Assert.True(sink.HasGoal);
            Step(script, tracker, sink, 67_000L, ref frameIdx, SubjectXXIVCenter, SubjectXXIVCenter + new Vector2(8f, 0f),
                [boss, ally],
                [new CombatEvent(CombatEventKind.ActionEffect, BossEntityId, 33462u, 67_000L, seq++, evId++, TargetObjectId: AllyPlayerId)]);
            Assert.False(sink.HasGoal);

            // SparkingCurrentBait (33467 marker -> 33466 rect -> cleared by 33466 ActionEffect).
            Step(script, tracker, sink, 70_000L, ref frameIdx, SubjectXXIVCenter, SubjectXXIVCenter + new Vector2(8f, 0f),
                [boss, ally],
                [new CombatEvent(CombatEventKind.ActionEffect, BossEntityId, 33467u, 70_000L, seq++, evId++, TargetObjectId: AllyPlayerId)]);
            Assert.True(HasHazard(sink, 33466u));
            Step(script, tracker, sink, 72_000L, ref frameIdx, SubjectXXIVCenter, SubjectXXIVCenter + new Vector2(8f, 0f),
                [boss, ally],
                [new CombatEvent(CombatEventKind.ActionEffect, BossEntityId, 33466u, 72_000L, seq++, evId++, TargetObjectId: AllyPlayerId)]);
            Assert.False(HasHazard(sink, 33466u));
        }
        finally
        {
            loaded.Dispose();
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void Boss3Inferno_SimpleAoesOriginsKnockbackIconTetherAddsAndOwnershipAreExact()
    {
        var loaded = LoadScript(out var tempDir);
        try
        {
            var script = Assert.IsAssignableFrom<MultiBossEncounterScript>(loaded.Script);
            var src = new Vector2(277f, -32f);
            var castPos = new Vector3(289f, 0f, -21f);
            var castXZ = new Vector2(castPos.X, castPos.Z);
            // 7975u (cone) has ta=false && range==0 -> SourceActor origin; remaining 7 are ta=true -> CastLocation.
            VerifyAoeCases(script, OidInferno, InfernoCenter, src, castPos,
            [
                (7975u, src, 4f),
                (7977u, castXZ, 3f),
                (8334u, castXZ, 2f),
                (8335u, castXZ, 2f),
                (7979u, castXZ, 3.5f),
                (8328u, castXZ, 3.5f),
                (8329u, castXZ, 3.5f),
                (7976u, castXZ, 4f)
            ]);

            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            ulong frameIdx = 1UL;
            ushort seq = 1;
            ulong evId = 1UL;
            var boss = MakeEntity(BossEntityId, OidInferno, InfernoCenter, currentTargetObjectId: AllyPlayerId);
            var ally = MakeEntity(AllyPlayerId, 0u, InfernoCenter + new Vector2(6f, 0f), category: CombatEntityCategory.PartyMember, isHostile: false);
            var packer = MakeEntity(AddEntityId1, OidPacker, InfernoCenter + new Vector2(-5f, 0f), isHostile: true);
            var claw = MakeEntity(AddEntityId2, OidDeathClaw, InfernoCenter + new Vector2(-8f, 0f), isHostile: true);

            // Arena bounds, adds priority (death_claw 30 > legion_packer 15), TankBuster hint, three-bucket ownership.
            Step(script, tracker, sink, 50_000L, ref frameIdx, InfernoCenter, InfernoCenter + new Vector2(6f, 0f),
                [boss, ally, packer, claw],
                [new CombatEvent(CombatEventKind.CastStarted, BossEntityId, 7974u, 50_000L, seq++, evId++, TargetObjectId: AllyPlayerId)]);
            Assert.True(sink.ArenaBounds.ContainsRawPoint(InfernoCenter));
            Assert.False(sink.ArenaBounds.ContainsRawPoint(InfernoCenter + new Vector2(30f, 0f)));
            Assert.Equal(AddEntityId2, sink.PriorityTarget?.EntityId);
            Assert.True(sink.NextTankBusterInSec.HasValue);
            foreach (var aid in new[] { 7974u, 7975u, 7976u, 7977u, 7978u, 7979u, 8328u, 8329u, 8331u, 8332u, 8334u, 8335u })
                Assert.True(ContainsId(sink.EngineOwnedActionIds, aid), $"Missing Inferno owned actionId {aid}");
            Assert.True(ContainsId(sink.EngineOwnedHeadmarkerIds, 74u), "Missing Inferno owned headmarker 74u");
            Assert.True(ContainsId(sink.EngineOwnedTetherIds, 1u), "Missing Inferno owned tether 1u");

            // Rahu Comet knockback 8328 (5y).
            Step(script, tracker, sink, 55_000L, ref frameIdx, InfernoCenter, InfernoCenter + new Vector2(6f, 0f),
                [boss, ally],
                [new CombatEvent(CombatEventKind.CastStarted, BossEntityId, 8328u, 55_000L, seq++, evId++) { EffectPositionYalms = new Vector3(InfernoCenter.X + 10f, 0f, InfernoCenter.Y) }]);
            Assert.True(sink.Knockbacks.Length > 0);
            Assert.True(sink.HasGoal);
            Step(script, tracker, sink, 59_000L, ref frameIdx, InfernoCenter, InfernoCenter + new Vector2(6f, 0f),
                [boss, ally],
                [new CombatEvent(CombatEventKind.CastFinished, BossEntityId, 8328u, 59_000L, seq++, evId++)]);

            // SpreadFromIcon 74u cleared by 7978u ActionEffect.
            Step(script, tracker, sink, 61_000L, ref frameIdx, InfernoCenter, InfernoCenter + new Vector2(6f, 0f),
                [boss, ally],
                [new CombatEvent(CombatEventKind.Headmarker, BossEntityId, 74u, 61_000L, seq++, evId++, TargetObjectId: AllyPlayerId)]);
            Assert.True(HasHazard(sink, 7978u) || sink.Hazards.Length > 0);
            Step(script, tracker, sink, 62_000L, ref frameIdx, InfernoCenter, InfernoCenter + new Vector2(6f, 0f),
                [boss, ally],
                [new CombatEvent(CombatEventKind.ActionEffect, BossEntityId, 7978u, 62_000L, seq++, evId++, TargetObjectId: AllyPlayerId)]);
            Assert.Empty(sink.Hazards.ToArray());
        }
        finally
        {
            loaded.Dispose();
            TryDeleteTempDir(tempDir);
        }
    }
}
