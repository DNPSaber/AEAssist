using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Mechanics;

/// <summary>
/// Unit regression tests for <c>d29keeper_of_the_lake</c> (The Keeper of the Lake, Territory 1063, CFC 32):
/// covers all 3 bosses (Einhander, Magitek Gunship, Midgardsormr) via
/// <see cref="MultiBossEncounterScript.SyncActiveBoss(in CombatFrame)"/>, verifying bounded arenas
/// (including Boss 1 Composite arena with cutouts), three-bucket ownership, all 11 SimpleAoeComponent
/// explicit CN Lumina durations and SourceActor origins for ta=false/range=0 casts (including 29275u 8s,
/// 29272u/29271u 5s, 1435u/1433u 2.5s, 3392u 3s, 29280u/29278u/29279u 7s), Flamethrower multi-hit cone,
/// and Disgust delayed raidwide hint.
/// </summary>
public sealed class D29KeeperOfTheLakeMechanicsTests
{
    private const uint TerritoryKeeper = 1063u;
    private const uint OidEinhander = 0x3927u;
    private const uint OidGunship = 0xE68u;
    private const uint OidMidgardsormr = 0x392Au;

    private static readonly Vector2 EinhanderCenter = new(18.75f, -16.95f);
    private static readonly Vector2 GunshipCenter = new(8.565f, -149.745f);
    private static readonly Vector2 MidgardCenter = new(-40.8f, -78.2f);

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
        tempCacheDir = Path.Combine(Path.GetTempPath(), $"ae4_d29keeper_test_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempCacheDir);
        var scriptPath = Path.Combine(
            FindRepoRoot(),
            "data", "packs", "_official", "duties", "d29keeper_of_the_lake", "scripts",
            "D29keeperOfTheLakeEncounterScript.cs");
        var loaded = new EncounterScriptCompiler().CompileFromFiles([scriptPath], tempCacheDir);
        Assert.True(loaded.Succeeded, $"d29keeper_of_the_lake script compile failed: {loaded.ErrorSummary}");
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
            Header = new CombatFrameHeader(nowMs, TerritoryKeeper, frameIdx++),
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
    public void AllThreeBosses_ExposeBoundedArenasAndActionOwnership()
    {
        var loaded = LoadScript(out var tempDir);
        try
        {
            var script = Assert.IsAssignableFrom<MultiBossEncounterScript>(loaded.Script);
            Assert.Equal("d29keeper_of_the_lake", script.DutyKey);
            Assert.Equal(TerritoryKeeper, script.TerritoryId);

            // Boss 1: Einhander (Composite circular arena with 2 cutouts)
            var tracker1 = new EncounterWorldTracker();
            var sink1 = new EncounterMechanicSink();
            ulong frameIdx1 = 1UL;
            Step(script, tracker1, sink1, 10_000L, ref frameIdx1, EinhanderCenter, EinhanderCenter,
                [MakeEntity(BossEntityId, OidEinhander, EinhanderCenter, currentTargetObjectId: AllyPlayerId)], []);
            Assert.Equal(ArenaBoundsKind.Composite, sink1.ArenaBounds.Kind);
            Assert.Equal(EinhanderCenter, sink1.ArenaBounds.Center);
            uint[] b1Actions = [29271u, 29272u, 29273u, 29275u, 29620u];
            for (var i = 0; i < b1Actions.Length; i++)
                Assert.True(ContainsId(sink1.EngineOwnedActionIds, b1Actions[i]), $"Missing B1 action {b1Actions[i]}");

            // Boss 2: Magitek Gunship
            var tracker2 = new EncounterWorldTracker();
            var sink2 = new EncounterMechanicSink();
            ulong frameIdx2 = 1UL;
            Step(script, tracker2, sink2, 20_000L, ref frameIdx2, GunshipCenter, GunshipCenter,
                [MakeEntity(BossEntityId, OidGunship, GunshipCenter, currentTargetObjectId: AllyPlayerId)], []);
            Assert.Equal(ArenaBoundsKind.Circle, sink2.ArenaBounds.Kind);
            Assert.Equal(GunshipCenter, sink2.ArenaBounds.Center);
            Assert.Equal(18.85f, sink2.ArenaBounds.Param1, precision: 2);
            uint[] b2Actions = [1433u, 1435u, 3389u, 3390u, 3392u, 3411u];
            for (var i = 0; i < b2Actions.Length; i++)
                Assert.True(ContainsId(sink2.EngineOwnedActionIds, b2Actions[i]), $"Missing B2 action {b2Actions[i]}");

            // Boss 3: Midgardsormr
            var tracker3 = new EncounterWorldTracker();
            var sink3 = new EncounterMechanicSink();
            ulong frameIdx3 = 1UL;
            Step(script, tracker3, sink3, 30_000L, ref frameIdx3, MidgardCenter, MidgardCenter,
                [MakeEntity(BossEntityId, OidMidgardsormr, MidgardCenter, currentTargetObjectId: AllyPlayerId)], []);
            Assert.Equal(ArenaBoundsKind.Circle, sink3.ArenaBounds.Kind);
            Assert.Equal(MidgardCenter, sink3.ArenaBounds.Center);
            Assert.Equal(18.8f, sink3.ArenaBounds.Param1, precision: 2);
            uint[] b3Actions = [29278u, 29279u, 29280u, 29281u, 29283u, 29284u, 29286u, 29287u, 29288u, 29290u, 29602u, 29888u, 29889u, 29891u, 29892u];
            for (var i = 0; i < b3Actions.Length; i++)
                Assert.True(ContainsId(sink3.EngineOwnedActionIds, b3Actions[i]), $"Missing B3 action {b3Actions[i]}");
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

            var b1Source = EinhanderCenter + new Vector2(3f, -2f);
            var b1CastLoc = EinhanderCenter + new Vector2(-8f, 6f);
            VerifyAoeCases(script, OidEinhander, EinhanderCenter, b1Source, new Vector3(b1CastLoc.X, 0f, b1CastLoc.Y),
            [
                (29275u, HazardKind.Circle, b1Source, 8f),
                (29272u, HazardKind.Circle, b1CastLoc, 5f),
                (29271u, HazardKind.Rect, b1CastLoc, 5f)
            ]);

            var b2Source = GunshipCenter + new Vector2(2f, -3f);
            var b2CastLoc = GunshipCenter + new Vector2(-6f, 7f);
            VerifyAoeCases(script, OidGunship, GunshipCenter, b2Source, new Vector3(b2CastLoc.X, 0f, b2CastLoc.Y),
            [
                (1435u, HazardKind.Cone, b2Source, 2.5f),
                (1433u, HazardKind.Rect, b2Source, 2.5f),
                (3392u, HazardKind.Circle, b2CastLoc, 3f)
            ]);

            var b3Source = MidgardCenter + new Vector2(-3f, 2f);
            var b3CastLoc = MidgardCenter + new Vector2(7f, -5f);
            VerifyAoeCases(script, OidMidgardsormr, MidgardCenter, b3Source, new Vector3(b3CastLoc.X, 0f, b3CastLoc.Y),
            [
                (29889u, HazardKind.Rect, b3CastLoc, 4f),
                (29280u, HazardKind.Rect, b3CastLoc, 7f),
                (29888u, HazardKind.Circle, b3Source, 4f),
                (29278u, HazardKind.Circle, b3Source, 7f),
                (29279u, HazardKind.DonutSector, b3CastLoc, 7f)
            ]);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void Boss2AndBoss3_FlamethrowerAndDisgustRaidwide_EmitAndClear()
    {
        var loaded = LoadScript(out var tempDir);
        try
        {
            var script = Assert.IsAssignableFrom<MultiBossEncounterScript>(loaded.Script);

            // Boss 2: Flamethrower stays active across hits and clears on 6th hit.
            var tracker2 = new EncounterWorldTracker();
            var sink2 = new EncounterMechanicSink();
            ulong frameIdx2 = 1UL;
            ushort seq2 = 1;
            var boss2 = MakeEntity(BossEntityId, OidGunship, GunshipCenter, currentTargetObjectId: AllyPlayerId);
            var ally2 = MakeEntity(AllyPlayerId, 0u, GunshipCenter, category: CombatEntityCategory.PartyMember, isHostile: false);

            Step(script, tracker2, sink2, 10_000L, ref frameIdx2, GunshipCenter, GunshipCenter,
                [boss2, ally2],
                [new CombatEvent(CombatEventKind.CastStarted, BossEntityId, 3389u, 10_000L, seq2++, 1UL)]);
            Assert.Contains(sink2.HazardMeta.ToArray(), m => m.ActionId == 3389u);

            var hits = new CombatEvent[6];
            hits[0] = new CombatEvent(CombatEventKind.ActionEffect, BossEntityId, 3389u, 13_500L, seq2++, 2UL);
            for (var i = 1; i < 6; i++)
                hits[i] = new CombatEvent(CombatEventKind.ActionEffect, BossEntityId, 3390u, 13_500L + i * 100L, seq2++, 2UL + (ulong)i);
            Step(script, tracker2, sink2, 14_000L, ref frameIdx2, GunshipCenter, GunshipCenter, [boss2, ally2], hits);
            for (var i = 0; i < sink2.HazardMeta.Length; i++)
                Assert.NotEqual(3389u, sink2.HazardMeta[i].ActionId);

            // Boss 3: Disgust visual 29891u emits delayed raidwide 29892u and clears on ActionEffect 29892u.
            var tracker3 = new EncounterWorldTracker();
            var sink3 = new EncounterMechanicSink();
            ulong frameIdx3 = 1UL;
            ushort seq3 = 1;
            var boss3 = MakeEntity(BossEntityId, OidMidgardsormr, MidgardCenter, currentTargetObjectId: AllyPlayerId);
            var ally3 = MakeEntity(AllyPlayerId, 0u, MidgardCenter, category: CombatEntityCategory.PartyMember, isHostile: false);

            Step(script, tracker3, sink3, 20_000L, ref frameIdx3, MidgardCenter, MidgardCenter,
                [boss3, ally3],
                [new CombatEvent(CombatEventKind.CastStarted, BossEntityId, 29891u, 20_000L, seq3++, 1UL)]);
            Assert.True(ContainsId(sink3.KnownRaidwideActionIds, 29892u));

            Step(script, tracker3, sink3, 24_600L, ref frameIdx3, MidgardCenter, MidgardCenter,
                [boss3, ally3],
                [new CombatEvent(CombatEventKind.ActionEffect, BossEntityId, 29892u, 24_600L, seq3++, 2UL)]);
            Assert.True(ContainsId(sink3.EngineOwnedActionIds, 29892u));
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }
}
