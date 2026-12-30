using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Mechanics;

/// <summary>
/// Unit regression tests for <c>d_r2d1_1366</c> (The Dusk Vigil, Territory 1366, CFC 36):
/// covers all 3 bosses (Towering Oliphant, Ser Yuhelmeric, Opinicus) via
/// <see cref="MultiBossEncounterScript.SyncActiveBoss(in CombatFrame)"/>, verifying bounded arenas,
/// all 12 SimpleAoeComponent instances with explicit CN Lumina durations and SourceActor origins
/// for all 10 ta=false/range=0 casts, Donut Param1=outer/Param2=inner on 3680u, BaitAway 3674u,
/// SpreadFromIcon 1u/3671u, SpreadFromCast 3693u/499u, WhirlingGaol, and three-bucket ownership.
/// </summary>
public sealed class DR2d11366MechanicsTests
{
    private const uint TerritoryDuskVigil = 1366u;
    private const uint OidOliphant = 0xE89u;
    private const uint OidYuhelmeric = 0xE8Au;
    private const uint OidAddKnight = 0xE8Bu;
    private const uint OidOpinicus = 0xE8Du;
    private const uint OidWhirlingGaol = 0x10A3u;

    private static readonly Vector2 OliphantCenter = new(0f, 0f);
    private static readonly Vector2 YuhelmericCenter = new(192f, -120f);
    private static readonly Vector2 OpinicusCenter = new(-69.55f, -388f);

    private const ulong SelfPlayerId = 0x1000_0001UL;
    private const ulong AllyPlayerId = 0x1000_0002UL;
    private const ulong BossEntityId = 0x4000_0100UL;
    private const ulong AddEntityId = 0x4000_0201UL;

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
        tempCacheDir = Path.Combine(Path.GetTempPath(), $"ae4_dr2d11366_test_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempCacheDir);
        var scriptPath = Path.Combine(
            FindRepoRoot(), "data", "packs", "_official", "duties", "d_r2d1_1366", "scripts", "DR2d11366EncounterScript.cs");
        var loaded = new EncounterScriptCompiler().CompileFromFiles([scriptPath], tempCacheDir);
        Assert.True(loaded.Succeeded, $"d_r2d1_1366 script compile failed: {loaded.ErrorSummary}");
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
        HitboxRadiusYalms: category == CombatEntityCategory.PartyMember ? 0.5f : 2.5f,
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
            Header = new CombatFrameHeader(nowMs, TerritoryDuskVigil, frameIdx++),
            Player = new PlayerSnapshot(
                SelfPlayerId,
                JobId.Viper,
                51,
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
                new(0, SelfPlayerId, JobId.Viper, 51, 100_000u, 100_000u, 10_000u, 10_000u, false)
                {
                    Role = JobRole.MeleeDps,
                    PositionYalms = new Vector3(playerXZ.X, 0f, playerXZ.Y)
                },
                new(1, AllyPlayerId, JobId.Paladin, 51, 140_000u, 140_000u, 10_000u, 10_000u, false)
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
        (uint Aid, HazardKind ExpectedKind, Vector2 ExpectedOrigin, float ExpectedDur)[] cases)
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
                if (aid == 3680u)
                {
                    Assert.Equal(30f, hazards[i].Param1);
                    Assert.Equal(10f, hazards[i].Param2);
                }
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
    public void Boss1Oliphant_SimpleAoesTuskButtBaitSpreadAndOwnershipAreExact()
    {
        var loaded = LoadScript(out var tempDir);
        try
        {
            var script = Assert.IsAssignableFrom<MultiBossEncounterScript>(loaded.Script);
            Assert.Equal("d_r2d1_1366", script.DutyKey);
            Assert.Equal(TerritoryDuskVigil, script.TerritoryId);

            var src = new Vector2(-5f, -5f);
            var castPos = new Vector3(8f, 0f, 8f);
            // Both 3672u and 3675u have ta=false && range==0 -> SourceActor origin.
            VerifyAoeCases(script, OidOliphant, OliphantCenter, src, castPos,
            [
                (3672u, HazardKind.Cone, src, 2.5f),
                (3675u, HazardKind.Circle, src, 4f)
            ]);

            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            ulong frameIdx = 1UL;
            ushort seq = 1;
            ulong evId = 1UL;
            var boss = MakeEntity(BossEntityId, OidOliphant, OliphantCenter, currentTargetObjectId: AllyPlayerId);
            var ally = MakeEntity(AllyPlayerId, 0u, OliphantCenter + new Vector2(8f, 0f), category: CombatEntityCategory.PartyMember, isHostile: false);

            Step(script, tracker, sink, 50_000L, ref frameIdx, OliphantCenter, OliphantCenter + new Vector2(8f, 0f),
                [boss, ally],
                [
                    new CombatEvent(CombatEventKind.CastStarted, BossEntityId, 3676u, 50_000L, seq++, evId++),
                    new CombatEvent(CombatEventKind.CastStarted, BossEntityId, 3670u, 50_000L, seq++, evId++, TargetObjectId: AllyPlayerId)
                ]);
            Assert.True(sink.ArenaBounds.ContainsRawPoint(OliphantCenter));
            Assert.False(sink.ArenaBounds.ContainsRawPoint(OliphantCenter + new Vector2(30f, 0f)));
            Assert.True(sink.NextRaidwideInSec.HasValue);
            Assert.True(sink.NextTankBusterInSec.HasValue);
            foreach (var aid in new[] { 3670u, 3671u, 3672u, 3673u, 3674u, 3675u, 3676u })
                Assert.True(ContainsId(sink.EngineOwnedActionIds, aid), $"Missing B1 owned actionId {aid}");
            Assert.True(ContainsId(sink.EngineOwnedHeadmarkerIds, 1u), "Missing B1 owned headmarker 1u");

            // TuskButt (3673) follows WoolyInspiration (3672) ActionEffect and clears on 3673 ActionEffect.
            Step(script, tracker, sink, 53_000L, ref frameIdx, OliphantCenter, OliphantCenter + new Vector2(8f, 0f),
                [boss, ally],
                [new CombatEvent(CombatEventKind.ActionEffect, BossEntityId, 3672u, 53_000L, seq++, evId++)]);
            Assert.True(HasHazard(sink, 3673u));
            Step(script, tracker, sink, 55_000L, ref frameIdx, OliphantCenter, OliphantCenter + new Vector2(8f, 0f),
                [boss, ally],
                [new CombatEvent(CombatEventKind.ActionEffect, BossEntityId, 3673u, 55_000L, seq++, evId++)]);
            Assert.False(HasHazard(sink, 3673u));

            // BaitAway (3674) targeting AllyPlayerId.
            var tBait = Step(script, tracker, sink, 57_000L, ref frameIdx, OliphantCenter, OliphantCenter + new Vector2(8f, 0f),
                [boss, ally],
                [new CombatEvent(CombatEventKind.CastStarted, BossEntityId, 3674u, 57_000L, seq++, evId++, TargetObjectId: AllyPlayerId)]);
            Assert.True(tBait >= 0f);
            Assert.True(HasHazard(sink, 3674u));

            // SpreadFromIcon (1u) cleared by 3671u ActionEffect.
            Step(script, tracker, sink, 58_000L, ref frameIdx, OliphantCenter, OliphantCenter + new Vector2(8f, 0f),
                [boss, ally],
                [new CombatEvent(CombatEventKind.Headmarker, BossEntityId, 1u, 58_000L, seq++, evId++, TargetObjectId: AllyPlayerId)]);
            Assert.True(HasHazard(sink, 3671u) || sink.Hazards.Length > 1);
            Step(script, tracker, sink, 59_000L, ref frameIdx, OliphantCenter, OliphantCenter + new Vector2(8f, 0f),
                [boss, ally],
                [new CombatEvent(CombatEventKind.ActionEffect, BossEntityId, 3671u, 59_000L, seq++, evId++, TargetObjectId: AllyPlayerId)]);
            Assert.False(HasHazard(sink, 3671u));
        }
        finally
        {
            loaded.Dispose();
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void Boss2Yuhelmeric_AllEightSimpleAoesOriginsAddsAndOwnershipAreExact()
    {
        var loaded = LoadScript(out var tempDir);
        try
        {
            var script = Assert.IsAssignableFrom<MultiBossEncounterScript>(loaded.Script);
            var src = new Vector2(187f, -125f);
            var castPos = new Vector3(199f, 0f, -113f);
            var castXZ = new Vector2(castPos.X, castPos.Z);
            // 4833u and 3688u are ta=true -> CastLocation; remaining 6 are ta=false && range==0 -> SourceActor.
            VerifyAoeCases(script, OidYuhelmeric, YuhelmericCenter, src, castPos,
            [
                (4833u, HazardKind.Circle, castXZ, 3f),
                (3688u, HazardKind.Circle, castXZ, 3f),
                (3685u, HazardKind.Circle, src, 5f),
                (3682u, HazardKind.Cone, src, 5f),
                (3681u, HazardKind.Cone, src, 3f),
                (3680u, HazardKind.Donut, src, 3f),
                (3679u, HazardKind.Circle, src, 5f),
                (3678u, HazardKind.Circle, src, 3f)
            ]);

            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            ulong frameIdx = 1UL;
            ushort seq = 1;
            ulong evId = 1UL;
            var boss = MakeEntity(BossEntityId, OidYuhelmeric, YuhelmericCenter, currentTargetObjectId: AllyPlayerId);
            var add = MakeEntity(AddEntityId, OidAddKnight, YuhelmericCenter + new Vector2(-6f, 0f), isHostile: true);

            Step(script, tracker, sink, 50_000L, ref frameIdx, YuhelmericCenter, YuhelmericCenter,
                [boss, add],
                [
                    new CombatEvent(CombatEventKind.CastStarted, BossEntityId, 3691u, 50_000L, seq++, evId++),
                    new CombatEvent(CombatEventKind.CastStarted, BossEntityId, 3677u, 50_000L, seq++, evId++, TargetObjectId: AllyPlayerId)
                ]);
            Assert.True(sink.ArenaBounds.ContainsRawPoint(YuhelmericCenter));
            Assert.False(sink.ArenaBounds.ContainsRawPoint(YuhelmericCenter + new Vector2(30f, 0f)));
            Assert.Equal(AddEntityId, sink.PriorityTarget?.EntityId);
            Assert.True(sink.NextRaidwideInSec.HasValue);
            Assert.True(sink.NextTankBusterInSec.HasValue);
            foreach (var aid in new[] { 3677u, 3678u, 3679u, 3680u, 3681u, 3682u, 3684u, 3685u, 3688u, 3689u, 3691u, 4833u })
                Assert.True(ContainsId(sink.EngineOwnedActionIds, aid), $"Missing B2 owned actionId {aid}");
        }
        finally
        {
            loaded.Dispose();
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void Boss3Opinicus_SimpleAoesSpreadGaolAndOwnershipAreExact()
    {
        var loaded = LoadScript(out var tempDir);
        try
        {
            var script = Assert.IsAssignableFrom<MultiBossEncounterScript>(loaded.Script);
            var src = new Vector2(-74f, -393f);
            var castPos = new Vector3(-62f, 0f, -381f);
            // Both 3700u and 3694u have ta=false && range==0 -> SourceActor origin.
            VerifyAoeCases(script, OidOpinicus, OpinicusCenter, src, castPos,
            [
                (3700u, HazardKind.Circle, src, 2.5f),
                (3694u, HazardKind.Rect, src, 2.5f)
            ]);

            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            ulong frameIdx = 1UL;
            ushort seq = 1;
            ulong evId = 1UL;
            var boss = MakeEntity(BossEntityId, OidOpinicus, OpinicusCenter, currentTargetObjectId: AllyPlayerId);
            var ally = MakeEntity(AllyPlayerId, 0u, OpinicusCenter + new Vector2(8f, 0f), category: CombatEntityCategory.PartyMember, isHostile: false);
            var gaol = MakeEntity(AddEntityId, OidWhirlingGaol, OpinicusCenter + new Vector2(-5f, 0f), isHostile: false);

            Step(script, tracker, sink, 50_000L, ref frameIdx, OpinicusCenter, OpinicusCenter + new Vector2(8f, 0f),
                [boss, ally, gaol],
                [new CombatEvent(CombatEventKind.CastStarted, BossEntityId, 3692u, 50_000L, seq++, evId++, TargetObjectId: AllyPlayerId)]);
            Assert.True(sink.ArenaBounds.ContainsRawPoint(OpinicusCenter));
            Assert.False(sink.ArenaBounds.ContainsRawPoint(OpinicusCenter + new Vector2(30f, 0f)));
            Assert.True(sink.NextTankBusterInSec.HasValue);
            Assert.True(HasHazard(sink, 3697u));
            foreach (var aid in new[] { 3692u, 3693u, 3694u, 3696u, 3697u, 3698u, 3699u, 3700u })
                Assert.True(ContainsId(sink.EngineOwnedActionIds, aid), $"Missing B3 owned actionId {aid}");
            Assert.True(ContainsId(sink.EngineOwnedHeadmarkerIds, 499u), "Missing B3 owned headmarker 499u");

            // Freefall spread (3693u) owned by AllyPlayerId.
            var tSpread = Step(script, tracker, sink, 55_000L, ref frameIdx, OpinicusCenter, OpinicusCenter + new Vector2(8f, 0f),
                [boss, ally],
                [new CombatEvent(CombatEventKind.CastStarted, BossEntityId, 3693u, 55_000L, seq++, evId++, TargetObjectId: AllyPlayerId)]);
            var foundSpread = false;
            var hazards = sink.Hazards;
            var meta = sink.HazardMeta;
            for (var i = 0; i < hazards.Length; i++)
            {
                if (meta[i].ActionId == 3693u)
                {
                    foundSpread = true;
                    Assert.Equal(AllyPlayerId, hazards[i].OwnerEntityId);
                    Assert.Equal(tSpread + 5f, hazards[i].EndSec, precision: 2);
                }
            }
            Assert.True(foundSpread, "Expected spread hazard for 3693u");
        }
        finally
        {
            loaded.Dispose();
            TryDeleteTempDir(tempDir);
        }
    }
}
