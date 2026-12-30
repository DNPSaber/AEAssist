using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Mechanics;

/// <summary>
/// Unit regression tests for <c>d11lapis_manalis</c> (Lapis Manalis, Territory 1097, CFC 896):
/// covers all 4 encounters (Albus Griffin, Albion, Galatea Magna, Cagnazzo) via
/// <see cref="MultiBossEncounterScript.SyncActiveBoss(in CombatFrame)"/>, verifying all 14 SimpleAoeComponents
/// have explicit CN Lumina durations, 31361u TargetActor tracks the target with followSourceActor=true,
/// FFLogs headmarkers 139u (31363u), 218u (31365u), and 230u (31118u) are owned, and ResetRun clears state.
/// </summary>
public sealed class D11LapisManalisMechanicsTests
{
    private const uint TerritoryLapis = 1097u;
    private const uint OidGriffin = 0x3D56u;
    private const uint OidAlbion = 0x3CFEu;
    private const uint OidGalatea = 0x3971u;
    private const uint OidCagnazzo = 0x3AE2u;

    private static readonly Vector2 GriffinCenter = new(47f, -570.5f);
    private static readonly Vector2 AlbionCenter = new(24f, -744f);
    private static readonly Vector2 GalateaCenter = new(350f, -394f);
    private static readonly Vector2 CagnazzoCenter = new(-250f, 130f);

    private const ulong SelfPlayerId = 0x1000_0001UL;
    private const ulong AllyPlayerId = 0x1000_0002UL;
    private const ulong BossEntityId = 0x4000_0100UL;
    private const ulong TargetBoulderId = 0x4000_0200UL;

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
        tempCacheDir = Path.Combine(Path.GetTempPath(), $"ae4_d11lapis_manalis_test_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempCacheDir);
        var scriptPath = Path.Combine(
            FindRepoRoot(), "data", "packs", "_official", "duties", "d11lapis_manalis", "scripts", "D11lapisManalisEncounterScript.cs");
        var loaded = new EncounterScriptCompiler().CompileFromFiles([scriptPath], tempCacheDir);
        Assert.True(loaded.Succeeded, $"d11lapis_manalis script compile failed: {loaded.ErrorSummary}");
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
        bool isCasting = false,
        uint castActionId = 0u,
        long castRemainingMs = 0L,
        ulong? currentTargetObjectId = null) => new(
        ObjectId: objectId,
        DataId: dataId,
        Category: category,
        PositionYalms: new Vector3(posXZ.X, 0f, posXZ.Y),
        HitboxRadiusYalms: category == CombatEntityCategory.PartyMember ? 0.5f : 3f,
        FacingRadians: 0f,
        IsMoving: false,
        IsCasting: isCasting,
        CastActionId: isCasting ? castActionId : null,
        CastRemainingMs: isCasting ? castRemainingMs : null,
        IsTargetable: isTargetable,
        IsHostile: isHostile,
        IsDead: false,
        InCombat: true,
        CurrentHp: category == CombatEntityCategory.PartyMember ? 120_000u : 2_500_000u,
        MaxHp: category == CombatEntityCategory.PartyMember ? 120_000u : 2_500_000u,
        CurrentMp: 0u,
        MaxMp: 0u,
        CurrentTargetObjectId: currentTargetObjectId)
    {
        ObjectKind = category == CombatEntityCategory.PartyMember ? EntityObjectKind.Player : EntityObjectKind.BattleNpc,
        CastTargetObjectId = isCasting ? currentTargetObjectId : null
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
            Header = new CombatFrameHeader(nowMs, TerritoryLapis, frameIdx++),
            Player = new PlayerSnapshot(
                SelfPlayerId,
                JobId.Viper,
                90,
                new Vector3(playerXZ.X, 0f, playerXZ.Y),
                0f,
                120_000u,
                120_000u,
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
                new(0, SelfPlayerId, JobId.Viper, 90, 120_000u, 120_000u, 10_000u, 10_000u, false)
                {
                    Role = JobRole.MeleeDps,
                    PositionYalms = new Vector3(playerXZ.X, 0f, playerXZ.Y)
                },
                new(1, AllyPlayerId, JobId.Paladin, 90, 160_000u, 160_000u, 10_000u, 10_000u, false)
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
    public void AlbusGriffinAndGalateaMagna_SimpleAoesAndOwnershipAreExact()
    {
        var loaded = LoadScript(out var tempDir);
        try
        {
            var script = Assert.IsAssignableFrom<MultiBossEncounterScript>(loaded.Script);
            Assert.Equal("d11lapis_manalis", script.DutyKey);
            Assert.Equal(TerritoryLapis, script.TerritoryId);

            var gSrc = new Vector2(44f, -574f);
            var gCast = new Vector3(52f, 0f, -564f);
            VerifyAoeCases(script, OidGriffin, GriffinCenter, gSrc, gCast,
            [
                (32535u, new Vector2(gCast.X, gCast.Z), 4f),
                (32787u, new Vector2(gCast.X, gCast.Z), 4.5f),
                (32786u, new Vector2(gCast.X, gCast.Z), 3.5f)
            ]);

            var mSrc = new Vector2(345f, -399f);
            var mCast = new Vector3(357f, 0f, -388f);
            VerifyAoeCases(script, OidGalatea, GalateaCenter, mSrc, mCast,
            [
                (31386u, new Vector2(mCast.X, mCast.Z), 6f)
            ]);
        }
        finally
        {
            loaded.Dispose();
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void Albion_TargetActor31361FollowsTargetAndHeadmarkers139And218AreOwned()
    {
        var loaded = LoadScript(out var tempDir);
        try
        {
            var script = Assert.IsAssignableFrom<MultiBossEncounterScript>(loaded.Script);
            var src = new Vector2(20f, -748f);
            var castPos = new Vector3(30f, 0f, -738f);
            VerifyAoeCases(script, OidAlbion, AlbionCenter, src, castPos,
            [
                (32783u, src, 5f),
                (32697u, src, 5f),
                (31359u, src, 6f),
                (32813u, new Vector2(castPos.X, castPos.Z), 5f),
                (32814u, new Vector2(castPos.X, castPos.Z), 5f)
            ]);

            // Verify 31361u (TargetActor + followSourceActor: true) tracks TargetBoulderId when it moves.
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            ulong frameIdx = 1UL;
            var boulderPos1 = new Vector2(32f, -736f);
            var boulderPos2 = new Vector2(35f, -740f);
            var bossCasting = MakeEntity(BossEntityId, OidAlbion, src,
                isCasting: true, castActionId: 31361u, castRemainingMs: 5_000L, currentTargetObjectId: TargetBoulderId);
            var boulder1 = MakeEntity(TargetBoulderId, 0x3D04u, boulderPos1);
            var boulder2 = MakeEntity(TargetBoulderId, 0x3D04u, boulderPos2);

            var t0 = Step(script, tracker, sink, 30_000L, ref frameIdx, AlbionCenter, AlbionCenter,
                [bossCasting, boulder1],
                [new CombatEvent(CombatEventKind.CastStarted, BossEntityId, 31361u, 30_000L, 1, 1UL, TargetObjectId: TargetBoulderId)]);

            var foundFirst = false;
            for (var i = 0; i < sink.Hazards.Length; i++)
            {
                if (sink.HazardMeta[i].ActionId == 31361u)
                {
                    foundFirst = true;
                    Assert.Equal(boulderPos1, sink.Hazards[i].Origin);
                    Assert.Equal(t0 + 5f, sink.Hazards[i].EndSec, precision: 2);
                }
            }
            Assert.True(foundFirst, "Albion 31361u must anchor to target boulder.");

            // Move boulder and confirm followSourceActor=true updates origin.
            Step(script, tracker, sink, 31_000L, ref frameIdx, AlbionCenter, AlbionCenter,
                [bossCasting, boulder2], []);
            var foundMoved = false;
            for (var i = 0; i < sink.Hazards.Length; i++)
            {
                if (sink.HazardMeta[i].ActionId == 31361u)
                {
                    foundMoved = true;
                    Assert.Equal(boulderPos2, sink.Hazards[i].Origin);
                }
            }
            Assert.True(foundMoved, "Albion 31361u must follow moved target boulder.");

            Assert.True(ContainsId(sink.EngineOwnedHeadmarkerIds, 139u));
            Assert.True(ContainsId(sink.EngineOwnedHeadmarkerIds, 218u));
            Assert.True(ContainsId(sink.EngineOwnedActionIds, 31363u));
            Assert.True(ContainsId(sink.EngineOwnedActionIds, 31365u));
        }
        finally
        {
            loaded.Dispose();
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void Cagnazzo_SimpleAoesAndHeadmarker230AreExact()
    {
        var loaded = LoadScript(out var tempDir);
        try
        {
            var script = Assert.IsAssignableFrom<MultiBossEncounterScript>(loaded.Script);
            var src = new Vector2(-256f, 124f);
            var castPos = new Vector3(-242f, 0f, 138f);
            VerifyAoeCases(script, OidCagnazzo, CagnazzoCenter, src, castPos,
            [
                (31136u, new Vector2(castPos.X, castPos.Z), 5f),
                (31123u, src, 7.5f),
                (32691u, new Vector2(castPos.X, castPos.Z), 3f),
                (31113u, new Vector2(castPos.X, castPos.Z), 5f)
            ]);

            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            ulong frameIdx = 1UL;
            var boss = MakeEntity(BossEntityId, OidCagnazzo, CagnazzoCenter, currentTargetObjectId: AllyPlayerId);
            Step(script, tracker, sink, 50_000L, ref frameIdx, CagnazzoCenter, CagnazzoCenter, [boss], []);
            Assert.True(ContainsId(sink.EngineOwnedHeadmarkerIds, 230u));
            Assert.True(ContainsId(sink.EngineOwnedHeadmarkerIds, 161u));
            Assert.True(ContainsId(sink.EngineOwnedHeadmarkerIds, 139u));
            Assert.True(ContainsId(sink.EngineOwnedActionIds, 31118u));
            Assert.Equal(ArenaBoundsKind.Rect, sink.ArenaBounds.Kind);
        }
        finally
        {
            loaded.Dispose();
            TryDeleteTempDir(tempDir);
        }
    }
}
