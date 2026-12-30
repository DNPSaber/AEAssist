using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Mechanics;

/// <summary>
/// Unit regression tests for <c>d10stone_vigil</c> (The Stone Vigil, Territory 1042, CFC 11):
/// covers all 3 bosses (Chudo-Yudo, Koshchei, Isgebind) via
/// <see cref="MultiBossEncounterScript.SyncActiveBoss(in CombatFrame)"/>, verifying bounded arenas,
/// all 7 SimpleAoeComponent instances with explicit CN Lumina durations and SourceActor origins
/// for all ta=false/range=0 casts (903u, 902u, 1026u, 1022u), scoped CleaveComponent (902u on 0x5B5u,
/// 1022u on 0x5AFu), TyphoonExaflare, Touchdown, three-bucket ownership, and zero overlap with
/// Stone Vigil Hard (d25stonevigilhard, T365).
/// </summary>
public sealed class D10StoneVigilMechanicsTests
{
    private const uint TerritoryStoneVigil = 1042u;
    private const uint OidChudoYudo = 0x5B5u;
    private const uint OidKoshchei = 0x38C7u;
    private const uint OidMaelstrom = 0x38C8u;
    private const uint OidIsgebind = 0x5AFu;

    private static readonly Vector2 ChudoCenter = new(0f, 116f);
    private static readonly Vector2 KoshcheiCenter = new(44f, -80f);
    private static readonly Vector2 IsgebindCenter = new(0f, -248f);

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
        tempCacheDir = Path.Combine(Path.GetTempPath(), $"ae4_d10stonevigil_test_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempCacheDir);
        var scriptPath = Path.Combine(
            FindRepoRoot(), "data", "packs", "_official", "duties", "d10stone_vigil", "scripts", "D10stoneVigilEncounterScript.cs");
        var loaded = new EncounterScriptCompiler().CompileFromFiles([scriptPath], tempCacheDir);
        Assert.True(loaded.Succeeded, $"d10stone_vigil script compile failed: {loaded.ErrorSummary}");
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
            Header = new CombatFrameHeader(nowMs, TerritoryStoneVigil, frameIdx++),
            Player = new PlayerSnapshot(
                SelfPlayerId,
                JobId.Viper,
                41,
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
                new(0, SelfPlayerId, JobId.Viper, 41, 100_000u, 100_000u, 10_000u, 10_000u, false)
                {
                    Role = JobRole.MeleeDps,
                    PositionYalms = new Vector3(playerXZ.X, 0f, playerXZ.Y)
                },
                new(1, AllyPlayerId, JobId.Paladin, 41, 140_000u, 140_000u, 10_000u, 10_000u, false)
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

    private static void VerifyHardModeExcluded(ReadOnlySpan<uint> ownedActionIds)
    {
        uint[] hardOnly = [2312u, 2313u, 2314u, 2315u, 2316u, 2317u, 2318u, 2319u, 2320u, 2321u];
        foreach (var aid in hardOnly)
            Assert.False(ContainsId(ownedActionIds, aid), $"Normal Stone Vigil must not claim Hard actionId {aid}");
    }

    [Fact]
    public void Boss1ChudoYudo_ArenaSimpleAoesScopedCleaveAndOwnershipAreExact()
    {
        var loaded = LoadScript(out var tempDir);
        try
        {
            var script = Assert.IsAssignableFrom<MultiBossEncounterScript>(loaded.Script);
            Assert.Equal("d10stone_vigil", script.DutyKey);
            Assert.Equal(TerritoryStoneVigil, script.TerritoryId);

            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            ulong frameIdx = 1UL;
            ushort seq = 1;
            ulong evId = 1UL;
            var src = new Vector2(-4f, 112f);
            var castPos = new Vector3(8f, 0f, 124f);
            var boss = MakeEntity(BossEntityId, OidChudoYudo, src, currentTargetObjectId: AllyPlayerId);
            var ally = MakeEntity(AllyPlayerId, 0u, ChudoCenter + new Vector2(8f, 0f), category: CombatEntityCategory.PartyMember, isHostile: false);
            var add = MakeEntity(AddEntityId, 0x999u, ChudoCenter + new Vector2(-10f, 0f), currentTargetObjectId: AllyPlayerId);

            // 903u (Swinge): ta=false && range==0 -> SourceActor, 4f.
            var t903 = Step(script, tracker, sink, 10_000L, ref frameIdx, ChudoCenter, ChudoCenter + new Vector2(8f, 0f),
                [boss, ally, add],
                [new CombatEvent(CombatEventKind.CastStarted, BossEntityId, 903u, 10_000L, seq++, evId++) { EffectPositionYalms = castPos }]);

            Assert.Equal(ArenaBoundsKind.Composite, sink.ArenaBounds.Kind);
            Assert.True(sink.ArenaBounds.ContainsRawPoint(ChudoCenter));
            Assert.False(sink.ArenaBounds.ContainsRawPoint(ChudoCenter + new Vector2(30f, 0f)));
            Assert.True(ContainsId(sink.EngineOwnedActionIds, 902u));
            Assert.True(ContainsId(sink.EngineOwnedActionIds, 903u));
            VerifyHardModeExcluded(sink.EngineOwnedActionIds);

            var found903 = false;
            var hazards = sink.Hazards;
            var meta = sink.HazardMeta;
            var cleave902Count = 0;
            for (var i = 0; i < hazards.Length; i++)
            {
                if (meta[i].ActionId == 903u)
                {
                    found903 = true;
                    Assert.Equal(HazardKind.Cone, hazards[i].Kind);
                    Assert.Equal(src, hazards[i].Origin);
                    Assert.Equal(t903 + 4f, hazards[i].EndSec, precision: 2);
                }
                else if (meta[i].ActionId == 902u)
                {
                    cleave902Count++;
                    Assert.Equal(BossEntityId, hazards[i].OwnerEntityId);
                }
            }
            Assert.True(found903, "Expected hazard for 903u");
            Assert.Equal(1, cleave902Count);

            // 902u CastStarted on boss emits 1.0s SourceActor SimpleAoe; scoped Cleave (verified above) ignores AddEntityId targeting AllyPlayerId.
            var t902 = Step(script, tracker, sink, 12_000L, ref frameIdx, ChudoCenter, ChudoCenter + new Vector2(8f, 0f),
                [boss, ally, add],
                [new CombatEvent(CombatEventKind.CastStarted, BossEntityId, 902u, 12_000L, seq++, evId++) { EffectPositionYalms = castPos }]);
            var found1s = false;
            hazards = sink.Hazards;
            meta = sink.HazardMeta;
            for (var i = 0; i < hazards.Length; i++)
            {
                if (meta[i].ActionId != 902u)
                    continue;
                Assert.NotEqual(AddEntityId, hazards[i].OwnerEntityId);
                if (MathF.Abs(hazards[i].EndSec - (t902 + 1f)) < 0.05f && hazards[i].Origin == src)
                    found1s = true;
            }
            Assert.True(found1s, "Expected 1.0s SourceActor hazard for 902u");
        }
        finally
        {
            loaded.Dispose();
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void Boss2Koshchei_ArenaSimpleAoeTyphoonAndOwnershipAreExact()
    {
        var loaded = LoadScript(out var tempDir);
        try
        {
            var script = Assert.IsAssignableFrom<MultiBossEncounterScript>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            ulong frameIdx = 1UL;
            ushort seq = 1;
            ulong evId = 1UL;
            var castPos = new Vector3(48f, 0f, -76f);
            var castXZ = new Vector2(castPos.X, castPos.Z);
            var boss = MakeEntity(BossEntityId, OidKoshchei, KoshcheiCenter, currentTargetObjectId: AllyPlayerId);
            var ally = MakeEntity(AllyPlayerId, 0u, KoshcheiCenter + new Vector2(5f, 0f), category: CombatEntityCategory.PartyMember, isHostile: false);
            var maelstrom = MakeEntity(AddEntityId, OidMaelstrom, new Vector2(52f, -80f), isHostile: false);

            var t0 = Step(script, tracker, sink, 10_000L, ref frameIdx, KoshcheiCenter, KoshcheiCenter + new Vector2(5f, 0f),
                [boss, ally, maelstrom],
                [
                    new CombatEvent(CombatEventKind.CastStarted, BossEntityId, 29053u, 10_000L, seq++, evId++) { EffectPositionYalms = castPos },
                    new CombatEvent(CombatEventKind.CastStarted, BossEntityId, 28732u, 10_000L, seq++, evId++, TargetObjectId: AllyPlayerId)
                ]);

            Assert.True(sink.ArenaBounds.ContainsRawPoint(KoshcheiCenter));
            Assert.False(sink.ArenaBounds.ContainsRawPoint(KoshcheiCenter + new Vector2(20f, 0f)));
            Assert.True(sink.NextTankBusterInSec.HasValue);
            Assert.True(HasHazard(sink, 28731u));
            foreach (var aid in new[] { 28731u, 28732u, 29053u })
                Assert.True(ContainsId(sink.EngineOwnedActionIds, aid), $"Missing B2 owned actionId {aid}");
            VerifyHardModeExcluded(sink.EngineOwnedActionIds);

            var found29053 = false;
            var hazards = sink.Hazards;
            var meta = sink.HazardMeta;
            for (var i = 0; i < hazards.Length; i++)
            {
                if (meta[i].ActionId == 29053u)
                {
                    found29053 = true;
                    Assert.Equal(HazardKind.Circle, hazards[i].Kind);
                    Assert.Equal(castXZ, hazards[i].Origin);
                    Assert.Equal(t0 + 3f, hazards[i].EndSec, precision: 2);
                }
            }
            Assert.True(found29053, "Expected hazard for 29053u");

            Step(script, tracker, sink, 13_500L, ref frameIdx, KoshcheiCenter, KoshcheiCenter + new Vector2(5f, 0f),
                [boss, ally, maelstrom],
                [new CombatEvent(CombatEventKind.CastFinished, BossEntityId, 29053u, 13_500L, seq++, evId++)]);
            Assert.False(HasHazard(sink, 29053u));
        }
        finally
        {
            loaded.Dispose();
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void Boss3Isgebind_ArenaSimpleAoesScopedCleaveTouchdownAndOwnershipAreExact()
    {
        var loaded = LoadScript(out var tempDir);
        try
        {
            var script = Assert.IsAssignableFrom<MultiBossEncounterScript>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            ulong frameIdx = 1UL;
            ushort seq = 1;
            ulong evId = 1UL;
            var src = new Vector2(-4f, -252f);
            var castPos = new Vector3(8f, 0f, -240f);
            var castXZ = new Vector2(castPos.X, castPos.Z);
            var boss = MakeEntity(BossEntityId, OidIsgebind, src, currentTargetObjectId: AllyPlayerId);
            var ally = MakeEntity(AllyPlayerId, 0u, IsgebindCenter + new Vector2(8f, 0f), category: CombatEntityCategory.PartyMember, isHostile: false);
            var add = MakeEntity(AddEntityId, 0x999u, IsgebindCenter + new Vector2(-10f, 0f), currentTargetObjectId: AllyPlayerId);

            // Verify 1026u (SourceActor, 4f, Rect), 1024u (CastLocation, 3f, Circle), 1023u (CastLocation, 2.5f, Circle).
            (uint Aid, HazardKind Kind, Vector2 Origin, float Dur)[] cases =
            [
                (1026u, HazardKind.Rect, src, 4f),
                (1024u, HazardKind.Circle, castXZ, 3f),
                (1023u, HazardKind.Circle, castXZ, 2.5f)
            ];
            long nowMs = 10_000L;
            foreach (var (aid, kind, origin, dur) in cases)
            {
                var t0 = Step(script, tracker, sink, nowMs, ref frameIdx, IsgebindCenter, IsgebindCenter + new Vector2(8f, 0f),
                    [boss, ally, add],
                    [new CombatEvent(CombatEventKind.CastStarted, BossEntityId, aid, nowMs, seq++, evId++) { EffectPositionYalms = castPos }]);
                var found = false;
                var hazards = sink.Hazards;
                var meta = sink.HazardMeta;
                for (var i = 0; i < hazards.Length; i++)
                {
                    if (meta[i].ActionId != aid)
                        continue;
                    found = true;
                    Assert.Equal(kind, hazards[i].Kind);
                    Assert.Equal(origin, hazards[i].Origin);
                    Assert.Equal(t0 + dur, hazards[i].EndSec, precision: 2);
                }
                Assert.True(found, $"Expected hazard for {aid}");
                nowMs += (long)(dur * 1000f) + 500L;
                Step(script, tracker, sink, nowMs, ref frameIdx, IsgebindCenter, IsgebindCenter + new Vector2(8f, 0f),
                    [boss, ally, add],
                    [new CombatEvent(CombatEventKind.CastFinished, BossEntityId, aid, nowMs, seq++, evId++)]);
                Assert.False(HasHazard(sink, aid));
                nowMs += 1_000L;
            }

            // Verify scoped 1022u cleave emits only for boss (not unrelated add targeting AllyPlayerId) before casting 1022u.
            var preCleaves = 0;
            var preHazards = sink.Hazards;
            var preMeta = sink.HazardMeta;
            for (var i = 0; i < preHazards.Length; i++)
            {
                if (preMeta[i].ActionId == 1022u)
                {
                    preCleaves++;
                    Assert.Equal(BossEntityId, preHazards[i].OwnerEntityId);
                }
            }
            Assert.Equal(1, preCleaves);

            // Raidwide (1025u), Touchdown timeline (0x008Eu -> 1027u), boss 1022u 1.0s SourceActor SimpleAoe, ownership.
            var t1022 = Step(script, tracker, sink, nowMs, ref frameIdx, IsgebindCenter, IsgebindCenter + new Vector2(8f, 0f),
                [boss, ally, add],
                [
                    new CombatEvent(CombatEventKind.CastStarted, BossEntityId, 1025u, nowMs, seq++, evId++),
                    new CombatEvent(CombatEventKind.PlayActionTimeline, BossEntityId, 0x008Eu, nowMs, seq++, evId++),
                    new CombatEvent(CombatEventKind.CastStarted, BossEntityId, 1022u, nowMs, seq++, evId++) { EffectPositionYalms = castPos }
                ]);
            Assert.True(sink.ArenaBounds.ContainsRawPoint(IsgebindCenter));
            Assert.False(sink.ArenaBounds.ContainsRawPoint(IsgebindCenter + new Vector2(30f, 0f)));
            Assert.True(sink.NextRaidwideInSec.HasValue);
            Assert.True(HasHazard(sink, 1027u));
            var found1022 = false;
            var postHazards = sink.Hazards;
            var postMeta = sink.HazardMeta;
            for (var i = 0; i < postHazards.Length; i++)
            {
                if (postMeta[i].ActionId != 1022u)
                    continue;
                Assert.NotEqual(AddEntityId, postHazards[i].OwnerEntityId);
                if (MathF.Abs(postHazards[i].EndSec - (t1022 + 1f)) < 0.05f && postHazards[i].Origin == src)
                    found1022 = true;
            }
            Assert.True(found1022, "Expected 1.0s SourceActor hazard for 1022u");
            foreach (var aid in new[] { 1022u, 1023u, 1024u, 1025u, 1026u, 1027u })
                Assert.True(ContainsId(sink.EngineOwnedActionIds, aid), $"Missing B3 owned actionId {aid}");
            VerifyHardModeExcluded(sink.EngineOwnedActionIds);

            Step(script, tracker, sink, nowMs + 1_000L, ref frameIdx, IsgebindCenter, IsgebindCenter + new Vector2(8f, 0f),
                [boss, ally],
                [new CombatEvent(CombatEventKind.ActionEffect, BossEntityId, 1027u, nowMs + 1_000L, seq++, evId++)]);
            Assert.False(HasHazard(sink, 1027u));
        }
        finally
        {
            loaded.Dispose();
            TryDeleteTempDir(tempDir);
        }
    }
}
