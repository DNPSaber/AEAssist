using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Mechanics;

/// <summary>
/// Unit regression tests for <c>d16great_gubal_library_hard</c> (The Great Gubal Library (Hard), Territory 578, CFC 196):
/// covers all 3 bosses (Demon of the Tome, Liquid Flame, Strix) via
/// <see cref="MultiBossEncounterScript.SyncActiveBoss(in CombatFrame)"/>, verifying bounded arenas,
/// three-bucket ownership, all 11 SimpleAoeComponent explicit CN Lumina durations and SourceActor origins
/// for ta=false/range=0 casts (including 6494u 5s, 6465u/6463u/6459u/6504u/6505u/6480u/6479u 3s),
/// Liquid Flame CleaveComponents 6472u/6468u (activeOnlyDuringCast: false, enemyOids: [0x176Bu]),
/// and strict isolation from Normal Gubal (d_d2d3_1109, Territory 1109).
/// </summary>
public sealed class D16GreatGubalLibraryHardMechanicsTests
{
    private const uint TerritoryGubalHard = 578u;
    private const uint OidDemonOfTheTome = 0x1767u;
    private const uint OidLiquidFlame = 0x176Bu;
    private const uint OidStrix = 0x176Eu;
    private const uint OidOtherAdd = 0xE85u;

    private static readonly Vector2 TomeCenter = new(0f, 0f);
    private static readonly Vector2 FlameCenter = new(177.79f, 27.12f);
    private static readonly Vector2 StrixCenter = new(364f, -154f);

    private const ulong SelfPlayerId = 0x1000_0001UL;
    private const ulong AllyPlayerId = 0x1000_0002UL;
    private const ulong BossEntityId = 0x4000_0100UL;
    private const ulong AddEntityId = 0x4000_0200UL;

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
        tempCacheDir = Path.Combine(Path.GetTempPath(), $"ae4_d16gubal_hard_test_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempCacheDir);
        var scriptPath = Path.Combine(
            FindRepoRoot(),
            "data", "packs", "_official", "duties", "d16great_gubal_library_hard", "scripts",
            "D16greatGubalLibraryHardEncounterScript.cs");
        var loaded = new EncounterScriptCompiler().CompileFromFiles([scriptPath], tempCacheDir);
        Assert.True(loaded.Succeeded, $"d16great_gubal_library_hard script compile failed: {loaded.ErrorSummary}");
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
            Header = new CombatFrameHeader(nowMs, TerritoryGubalHard, frameIdx++),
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
        (uint Aid, HazardKind Kind, Vector2 ExpectedOrigin, float ExpectedDur)[] cases)
    {
        var tracker = new EncounterWorldTracker();
        var sink = new EncounterMechanicSink();
        ulong frameIdx = 1UL;
        var boss = MakeEntity(BossEntityId, bossOid, sourcePos, currentTargetObjectId: AllyPlayerId);
        var ally = MakeEntity(AllyPlayerId, 0u, arenaCenter, category: CombatEntityCategory.PartyMember, isHostile: false);

        long nowMs = 10_000L;
        ushort seq = 1;
        ulong evId = 1UL;
        foreach (var (aid, expectedKind, expectedOrigin, expectedDur) in cases)
        {
            var t0 = Step(script, tracker, sink, nowMs, ref frameIdx, arenaCenter, arenaCenter,
                [boss, ally],
                [new CombatEvent(CombatEventKind.CastStarted, BossEntityId, aid, nowMs, seq++, evId++)
                {
                    EffectPositionYalms = castLoc
                }]);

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

            for (var i = 0; i < sink.HazardMeta.Length; i++)
                Assert.NotEqual(aid, sink.HazardMeta[i].ActionId);

            nowMs += 1_000L;
        }
    }

    [Fact]
    public void AllThreeBosses_ExposeBoundedArenasOwnershipAndIsolateNormalGubalIds()
    {
        var loaded = LoadScript(out var tempDir);
        try
        {
            var script = Assert.IsAssignableFrom<MultiBossEncounterScript>(loaded.Script);
            Assert.Equal("d16great_gubal_library_hard", script.DutyKey);
            Assert.Equal(TerritoryGubalHard, script.TerritoryId);

            // Boss 1: Demon of the Tome
            var tracker1 = new EncounterWorldTracker();
            var sink1 = new EncounterMechanicSink();
            ulong frameIdx1 = 1UL;
            Step(script, tracker1, sink1, 10_000L, ref frameIdx1, TomeCenter, TomeCenter,
                [MakeEntity(BossEntityId, OidDemonOfTheTome, TomeCenter, currentTargetObjectId: AllyPlayerId)], []);
            Assert.Equal(ArenaBoundsKind.Rect, sink1.ArenaBounds.Kind);
            Assert.Equal(19.6f, sink1.ArenaBounds.Param1);
            Assert.Equal(9.5f, sink1.ArenaBounds.Param2);
            uint[] b1Actions = [6459u, 6461u, 6462u, 6463u, 6464u, 6465u, 6466u];
            for (var i = 0; i < b1Actions.Length; i++)
                Assert.True(ContainsId(sink1.EngineOwnedActionIds, b1Actions[i]), $"Missing B1 action {b1Actions[i]}");

            // Boss 2: Liquid Flame (Composite circular arena with doorway cutouts)
            var tracker2 = new EncounterWorldTracker();
            var sink2 = new EncounterMechanicSink();
            ulong frameIdx2 = 1UL;
            Step(script, tracker2, sink2, 20_000L, ref frameIdx2, FlameCenter, FlameCenter,
                [MakeEntity(BossEntityId, OidLiquidFlame, FlameCenter, currentTargetObjectId: AllyPlayerId)], []);
            Assert.Equal(ArenaBoundsKind.Composite, sink2.ArenaBounds.Kind);
            Assert.Equal(FlameCenter, sink2.ArenaBounds.Center);
            uint[] b2Actions = [6468u, 6469u, 6471u, 6472u, 6473u, 6475u, 6476u, 6477u, 6504u];
            for (var i = 0; i < b2Actions.Length; i++)
                Assert.True(ContainsId(sink2.EngineOwnedActionIds, b2Actions[i]), $"Missing B2 action {b2Actions[i]}");
            Assert.True(ContainsId(sink2.EngineOwnedHeadmarkerIds, 48u));
            Assert.True(ContainsId(sink2.EngineOwnedHeadmarkerIds, 49u));
            Assert.True(ContainsId(sink2.EngineOwnedTetherIds, 28u));
            Assert.True(ContainsId(sink2.EngineOwnedTetherIds, 57u));

            // Boss 3: Strix
            var tracker3 = new EncounterWorldTracker();
            var sink3 = new EncounterMechanicSink();
            ulong frameIdx3 = 1UL;
            Step(script, tracker3, sink3, 30_000L, ref frameIdx3, StrixCenter, StrixCenter,
                [MakeEntity(BossEntityId, OidStrix, StrixCenter, currentTargetObjectId: AllyPlayerId)], []);
            Assert.Equal(ArenaBoundsKind.Circle, sink3.ArenaBounds.Kind);
            Assert.Equal(StrixCenter, sink3.ArenaBounds.Center);
            Assert.Equal(24.5f, sink3.ArenaBounds.Param1);
            uint[] b3Actions = [6479u, 6480u, 6485u, 6486u, 6487u, 6488u, 6489u, 6491u, 6492u, 6493u, 6494u, 6505u];
            for (var i = 0; i < b3Actions.Length; i++)
                Assert.True(ContainsId(sink3.EngineOwnedActionIds, b3Actions[i]), $"Missing B3 action {b3Actions[i]}");
            Assert.True(ContainsId(sink3.EngineOwnedHeadmarkerIds, 24u));

            // Strict isolation: none of Normal Gubal (T1109) action IDs may be owned here.
            uint[] normalForbidden = [3519u, 3520u, 3521u, 3528u, 3529u, 3531u, 3532u, 3535u, 4159u, 4163u, 4165u, 4818u, 5058u];
            for (var i = 0; i < normalForbidden.Length; i++)
            {
                Assert.False(ContainsId(sink1.EngineOwnedActionIds, normalForbidden[i]));
                Assert.False(ContainsId(sink2.EngineOwnedActionIds, normalForbidden[i]));
                Assert.False(ContainsId(sink3.EngineOwnedActionIds, normalForbidden[i]));
            }
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void AllThreeBosses_AllElevenSimpleAoeCasts_UseLuminaDurationsAndCorrectOrigins()
    {
        var loaded = LoadScript(out var tempDir);
        try
        {
            var script = Assert.IsAssignableFrom<MultiBossEncounterScript>(loaded.Script);

            var b1Source = TomeCenter + new Vector2(2f, -1f);
            var b1CastLoc = TomeCenter + new Vector2(-8f, 4f);
            VerifyAoeCases(script, OidDemonOfTheTome, TomeCenter, b1Source, new Vector3(b1CastLoc.X, 0f, b1CastLoc.Y),
            [
                (6466u, HazardKind.Rect, b1CastLoc, 4f),
                (6465u, HazardKind.Rect, b1Source, 3f),
                (6464u, HazardKind.Rect, b1CastLoc, 4f),
                (6463u, HazardKind.Rect, b1Source, 3f),
                (6461u, HazardKind.Rect, b1Source, 4f),
                (6459u, HazardKind.Circle, b1Source, 3f)
            ]);

            var b2Source = FlameCenter + new Vector2(3f, -2f);
            var b2CastLoc = FlameCenter + new Vector2(-7f, 6f);
            VerifyAoeCases(script, OidLiquidFlame, FlameCenter, b2Source, new Vector3(b2CastLoc.X, 0f, b2CastLoc.Y),
            [
                (6504u, HazardKind.Circle, b2CastLoc, 3f)
            ]);

            var b3Source = StrixCenter + new Vector2(-4f, 3f);
            var b3CastLoc = StrixCenter + new Vector2(8f, -5f);
            VerifyAoeCases(script, OidStrix, StrixCenter, b3Source, new Vector3(b3CastLoc.X, 0f, b3CastLoc.Y),
            [
                (6505u, HazardKind.Circle, b3CastLoc, 3f),
                (6494u, HazardKind.Circle, b3CastLoc, 5f),
                (6480u, HazardKind.Circle, b3Source, 3f),
                (6479u, HazardKind.Circle, b3Source, 3f)
            ]);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void Boss2_LiquidFlameCleaves6472And6468_EmitOnlyForBossOid()
    {
        var loaded = LoadScript(out var tempDir);
        try
        {
            var script = Assert.IsAssignableFrom<MultiBossEncounterScript>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            ulong frameIdx = 1UL;
            var allyPos = FlameCenter + new Vector2(0f, 5f);
            var boss = MakeEntity(BossEntityId, OidLiquidFlame, FlameCenter, currentTargetObjectId: AllyPlayerId);
            var add = MakeEntity(AddEntityId, OidOtherAdd, FlameCenter + new Vector2(-6f, 0f), currentTargetObjectId: AllyPlayerId);
            var ally = MakeEntity(AllyPlayerId, 0u, allyPos, category: CombatEntityCategory.PartyMember, isHostile: false);

            Step(script, tracker, sink, 10_000L, ref frameIdx, FlameCenter, allyPos, [boss, add, ally], []);

            var count6472 = 0;
            var count6468 = 0;
            for (var i = 0; i < sink.Hazards.Length; i++)
            {
                if (sink.HazardMeta[i].ActionId == 6472u)
                {
                    count6472++;
                    Assert.Equal(HazardKind.Cone, sink.Hazards[i].Kind);
                    Assert.Equal(13f, sink.Hazards[i].Param1);
                    Assert.Equal(BossEntityId, sink.Hazards[i].OwnerEntityId);
                }
                else if (sink.HazardMeta[i].ActionId == 6468u)
                {
                    count6468++;
                    Assert.Equal(HazardKind.Cone, sink.Hazards[i].Kind);
                    Assert.Equal(11f, sink.Hazards[i].Param1);
                    Assert.Equal(BossEntityId, sink.Hazards[i].OwnerEntityId);
                }
            }
            Assert.Equal(1, count6472);
            Assert.Equal(1, count6468);

            // Verify live-FFLogs Slosh Tether 57 pre-cast bait activation and CastFinished 6471 cleanup.
            Step(script, tracker, sink, 20_000L, ref frameIdx, FlameCenter + new Vector2(5f, 0f), allyPos,
                [boss, ally],
                [new CombatEvent(CombatEventKind.Tether, BossEntityId, 57u, 20_000L, 1, 1UL, TargetObjectId: SelfPlayerId)]);
            var hasSloshRepulsion = false;
            for (var i = 0; i < sink.Hazards.Length; i++)
            {
                if (sink.HazardMeta[i].ActionId == 6471u && sink.Hazards[i].Kind == HazardKind.Circle && MathF.Abs(sink.Hazards[i].Param1 - 18f) < 0.01f)
                    hasSloshRepulsion = true;
            }
            Assert.True(hasSloshRepulsion, "Expected Slosh 18y repulsion circle on Tether 57");

            Step(script, tracker, sink, 25_600L, ref frameIdx, FlameCenter + new Vector2(5f, 0f), allyPos,
                [boss, ally],
                [new CombatEvent(CombatEventKind.CastFinished, BossEntityId, 6471u, 25_600L, 2, 2UL)]);
            for (var i = 0; i < sink.HazardMeta.Length; i++)
                Assert.NotEqual(6471u, sink.HazardMeta[i].ActionId);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }
}
