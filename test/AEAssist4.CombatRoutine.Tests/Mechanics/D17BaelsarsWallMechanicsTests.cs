using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Mechanics;

/// <summary>
/// Unit regression tests for <c>d17baelsars_wall</c> (Baelsar's Wall, Territory 1114, CFC 219):
/// covers all 3 bosses (Magitek Predator, Armored Weapon, The Griffin) via
/// <see cref="MultiBossEncounterScript.SyncActiveBoss(in CombatFrame)"/>, verifying bounded arenas,
/// conversion of B2 EcsEncounterModule (4 blueprint SimpleAoe calls) to EncounterModule SimpleAoeComponent
/// + StayMoveComponent (Pyretic 1132u), all 6 SimpleAoeComponent instances with explicit CN Lumina
/// durations and origins (3 SourceActor fixes and 3 CastLocation), BigBoot knockback/clear lifecycle
/// (HM 22u / 7367u), Corrosion 9-blade suppression (7372u), and three-bucket ownership.
/// </summary>
public sealed class D17BaelsarsWallMechanicsTests
{
    private const uint TerritoryBaelsarsWall = 1114u;
    private const uint OidPredator = 0x1938u;
    private const uint OidArmoredWeapon = 0x193Au;
    private const uint OidGriffin = 0x193Du;
    private const uint OidBlade = 0x193Fu;

    private static readonly Vector2 PredatorCenter = new(-174f, 73f);
    private static readonly Vector2 ArmoredWeaponCenter = new(116f, 0f);
    private static readonly Vector2 GriffinCenter = new(351.24f, 391.86f);

    private const ulong SelfPlayerId = 0x1000_0001UL;
    private const ulong AllyPlayerId = 0x1000_0002UL;
    private const ulong BossEntityId = 0x4000_0100UL;
    private const ulong BladeBaseEntityId = 0x4000_0200UL;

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
        tempCacheDir = Path.Combine(Path.GetTempPath(), $"ae4_d17baelsars_wall_test_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempCacheDir);
        var scriptPath = Path.Combine(
            FindRepoRoot(), "data", "packs", "_official", "duties", "d17baelsars_wall",
            "scripts", "D17baelsarsWallEncounterScript.cs");
        var loaded = new EncounterScriptCompiler().CompileFromFiles([scriptPath], tempCacheDir);
        Assert.True(loaded.Succeeded, $"d17baelsars_wall script compile failed: {loaded.ErrorSummary}");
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
        bool isDead = false,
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
        IsDead: isDead,
        InCombat: true,
        CurrentHp: isDead ? 0u : (category == CombatEntityCategory.PartyMember ? 100_000u : 2_000_000u),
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
            Header = new CombatFrameHeader(nowMs, TerritoryBaelsarsWall, frameIdx++),
            Player = new PlayerSnapshot(
                SelfPlayerId,
                JobId.Viper,
                60,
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
                new(0, SelfPlayerId, JobId.Viper, 60, 100_000u, 100_000u, 10_000u, 10_000u, false)
                {
                    Role = JobRole.MeleeDps,
                    PositionYalms = new Vector3(playerXZ.X, 0f, playerXZ.Y)
                },
                new(1, AllyPlayerId, JobId.Paladin, 60, 140_000u, 140_000u, 10_000u, 10_000u, false)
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
        (uint Aid, Vector2 ExpectedOrigin, HazardKind ExpectedKind, float ExpectedDur)[] cases)
    {
        var tracker = new EncounterWorldTracker();
        var sink = new EncounterMechanicSink();
        ulong frameIdx = 1UL;
        var boss = MakeEntity(BossEntityId, bossOid, sourcePos, currentTargetObjectId: AllyPlayerId);
        var ally = MakeEntity(AllyPlayerId, 0u, arenaCenter, category: CombatEntityCategory.PartyMember, isHostile: false);

        long nowMs = 10_000L;
        ushort seq = 1;
        ulong evId = 1UL;
        foreach (var (aid, expectedOrigin, expectedKind, expectedDur) in cases)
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
                Assert.Equal(expectedKind, hazards[i].Kind);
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
    public void Boss1MagitekPredator_SimpleAoeAndOwnershipAreExact()
    {
        var loaded = LoadScript(out var tempDir);
        try
        {
            var script = Assert.IsAssignableFrom<MultiBossEncounterScript>(loaded.Script);
            Assert.Equal("d17baelsars_wall", script.DutyKey);
            Assert.Equal(TerritoryBaelsarsWall, script.TerritoryId);

            var src = new Vector2(-179f, 68f);
            var castPos = new Vector3(-169f, 0f, 78f);
            VerifyAoeCases(script, OidPredator, PredatorCenter, src, castPos,
            [
                (7347u, src, HazardKind.Rect, 3f)
            ]);

            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            ulong frameIdx = 1UL;
            var boss = MakeEntity(BossEntityId, OidPredator, PredatorCenter, currentTargetObjectId: AllyPlayerId);
            Step(script, tracker, sink, 50_000L, ref frameIdx, PredatorCenter, PredatorCenter, [boss], []);

            Assert.True(sink.ArenaBounds.ContainsRawPoint(PredatorCenter));
            Assert.False(sink.ArenaBounds.ContainsRawPoint(PredatorCenter + new Vector2(25f, 0f)));
            foreach (var aid in new[] { 7346u, 7347u, 7348u })
                Assert.True(ContainsId(sink.EngineOwnedActionIds, aid), $"Missing B1 owned actionId {aid}");
        }
        finally
        {
            loaded.Dispose();
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void Boss2ArmoredWeapon_ConvertedSimpleAoesPyreticAndOwnershipAreExact()
    {
        var loaded = LoadScript(out var tempDir);
        try
        {
            var script = Assert.IsAssignableFrom<MultiBossEncounterScript>(loaded.Script);
            var src = new Vector2(111f, -5f);
            var castPos = new Vector3(121f, 0f, 5f);
            var castXZ = new Vector2(castPos.X, castPos.Z);
            VerifyAoeCases(script, OidArmoredWeapon, ArmoredWeaponCenter, src, castPos,
            [
                (7360u, src, HazardKind.Rect, 4f),
                (31469u, castXZ, HazardKind.Circle, 4f),
                (7355u, castXZ, HazardKind.Circle, 4f),
                (31352u, castXZ, HazardKind.Circle, 2f)
            ]);

            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            ulong frameIdx = 1UL;
            var boss = MakeEntity(BossEntityId, OidArmoredWeapon, ArmoredWeaponCenter, currentTargetObjectId: AllyPlayerId);

            Step(script, tracker, sink, 50_000L, ref frameIdx, ArmoredWeaponCenter, ArmoredWeaponCenter,
                [boss],
                [new CombatEvent(CombatEventKind.StatusApplied, SelfPlayerId, 1132u, 50_000L, 1, 1UL, TargetObjectId: SelfPlayerId, AuxiliaryValue: 1132u) { Param2 = 5000u }]);

            Assert.True(sink.ArenaBounds.ContainsRawPoint(ArmoredWeaponCenter));
            Assert.False(sink.ArenaBounds.ContainsRawPoint(ArmoredWeaponCenter + new Vector2(25f, 0f)));
            Assert.True(sink.StillnessWindow.IsActive);
            Assert.Equal(WorldSpecialMode.Pyretic, sink.StillnessWindow.Mode);

            foreach (var aid in new[] { 7355u, 7356u, 7360u, 31352u, 31469u })
                Assert.True(ContainsId(sink.EngineOwnedActionIds, aid), $"Missing B2 owned actionId {aid}");

            Step(script, tracker, sink, 50_200L, ref frameIdx, ArmoredWeaponCenter, ArmoredWeaponCenter,
                [boss],
                [new CombatEvent(CombatEventKind.StatusRemoved, SelfPlayerId, 1132u, 50_200L, 2, 2UL, TargetObjectId: SelfPlayerId, AuxiliaryValue: 1132u)]);
            Assert.False(sink.StillnessWindow.IsActive);
        }
        finally
        {
            loaded.Dispose();
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void Boss3TheGriffin_SimpleAoeBigBootCorrosionSuppressionAndOwnershipAreExact()
    {
        var loaded = LoadScript(out var tempDir);
        try
        {
            var script = Assert.IsAssignableFrom<MultiBossEncounterScript>(loaded.Script);
            var src = new Vector2(346f, 386f);
            var castPos = new Vector3(356f, 0f, 396f);
            VerifyAoeCases(script, OidGriffin, GriffinCenter, src, castPos,
            [
                (7365u, src, HazardKind.Cone, 4.5f)
            ]);

            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            ulong frameIdx = 1UL;
            var boss = MakeEntity(BossEntityId, OidGriffin, GriffinCenter, currentTargetObjectId: AllyPlayerId);

            Step(script, tracker, sink, 50_000L, ref frameIdx, GriffinCenter, GriffinCenter,
                [boss],
                [new CombatEvent(CombatEventKind.Headmarker, BossEntityId, 22u, 50_000L, 1, 1UL, TargetObjectId: SelfPlayerId)]);

            Assert.True(sink.ArenaBounds.ContainsRawPoint(GriffinCenter));
            Assert.False(sink.ArenaBounds.ContainsRawPoint(GriffinCenter + new Vector2(25f, 0f)));
            Assert.Equal(1, sink.Knockbacks.Length);
            Assert.Equal(15f, sink.Knockbacks[0].DistanceYalms);

            foreach (var aid in new[] { 7362u, 7363u, 7364u, 7365u, 7367u, 7369u, 7370u, 7372u })
                Assert.True(ContainsId(sink.EngineOwnedActionIds, aid), $"Missing B3 owned actionId {aid}");
            foreach (var hm in new[] { 1u, 22u })
                Assert.True(ContainsId(sink.EngineOwnedHeadmarkerIds, hm), $"Missing B3 owned headmarker {hm}");

            Step(script, tracker, sink, 51_000L, ref frameIdx, GriffinCenter, GriffinCenter,
                [boss],
                [new CombatEvent(CombatEventKind.ActionEffect, BossEntityId, 7367u, 51_000L, 2, 2UL, TargetObjectId: SelfPlayerId)]);
            Assert.Equal(0, sink.Knockbacks.Length);

            // Corrosion (7372u) must stay suppressed while all 9 blades are alive, and emit once one dies.
            var bladesAlive = new EntitySnapshot[10];
            bladesAlive[0] = boss;
            for (var i = 0; i < 9; i++)
                bladesAlive[i + 1] = MakeEntity(BladeBaseEntityId + (ulong)i, OidBlade, GriffinCenter + new Vector2(i * 2f - 8f, 0f));

            Step(script, tracker, sink, 52_000L, ref frameIdx, GriffinCenter, GriffinCenter,
                bladesAlive,
                [new CombatEvent(CombatEventKind.CastStarted, BladeBaseEntityId, 7372u, 52_000L, 3, 3UL)]);
            for (var i = 0; i < sink.HazardMeta.Length; i++)
                Assert.NotEqual(7372u, sink.HazardMeta[i].ActionId);

            var oneDead = new EntitySnapshot[10];
            Array.Copy(bladesAlive, oneDead, 10);
            oneDead[9] = MakeEntity(BladeBaseEntityId + 8UL, OidBlade, GriffinCenter + new Vector2(8f, 0f), isDead: true);

            Step(script, tracker, sink, 53_000L, ref frameIdx, GriffinCenter, GriffinCenter, oneDead, []);
            var hasCorrosion = false;
            for (var i = 0; i < sink.HazardMeta.Length; i++)
            {
                if (sink.HazardMeta[i].ActionId == 7372u)
                    hasCorrosion = true;
            }
            Assert.True(hasCorrosion);
        }
        finally
        {
            loaded.Dispose();
            TryDeleteTempDir(tempDir);
        }
    }
}
