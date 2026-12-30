using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Mechanics;

/// <summary>
/// Unit regression tests for <c>d02shisui_of_the_violet_tides</c> (Shisui of the Violet Tides, Territory 1367, CFC 235):
/// covers all 3 bosses (Amikiri, Ruby Princess, Shisui Yohi) via
/// <see cref="MultiBossEncounterScript.SyncActiveBoss(in CombatFrame)"/>, verifying bounded arenas,
/// three-bucket ownership, Boss 1 bait markers and ActionEffect cleanup, Boss 2 SimpleAoeComponent 8060u
/// SourceActor origin with explicit 6s Lumina duration, Boss 2 TornadogenesisCleaveComponent 8063u lifecycle
/// forwarding, enemyOids scoping and suppression, and Boss 3 Gaze, Raidwide, BaitAway (8070u 15s / 8069u 30s)
/// and BlackTide mechanics.
/// </summary>
public sealed class D02ShisuiOfTheVioletTidesMechanicsTests
{
    private const uint TerritoryShisui = 1367u;
    private const uint OidAmikiri = 0x1B0Cu;
    private const uint OidKamikiri = 0x1B0Du;
    private const uint OidAmikiriLeg = 0x1B2Au;
    private const uint OidRubyPrincess = 0x1B0Eu;
    private const uint OidShisuiYohi = 0x1B0Fu;

    private static readonly Vector2 AmikiriCenter = new(0f, 69.221f);
    private static readonly Vector2 RubyCenter = new(-0.046f, -208.362f);
    private static readonly Vector2 YohiCenter = new(0f, -433.2f);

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
        tempCacheDir = Path.Combine(Path.GetTempPath(), $"ae4_d02shisui_test_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempCacheDir);
        var scriptPath = Path.Combine(
            FindRepoRoot(),
            "data", "packs", "_official", "duties", "d02shisui_of_the_violet_tides", "scripts",
            "D02shisuiOfTheVioletTidesEncounterScript.cs");
        var loaded = new EncounterScriptCompiler().CompileFromFiles([scriptPath], tempCacheDir);
        Assert.True(loaded.Succeeded, $"d02shisui_of_the_violet_tides script compile failed: {loaded.ErrorSummary}");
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
            Header = new CombatFrameHeader(nowMs, TerritoryShisui, frameIdx++),
            Player = new PlayerSnapshot(
                SelfPlayerId,
                JobId.Viper,
                63,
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
                new(0, SelfPlayerId, JobId.Viper, 63, 100_000u, 100_000u, 10_000u, 10_000u, false)
                {
                    Role = JobRole.MeleeDps,
                    PositionYalms = new Vector3(playerXZ.X, 0f, playerXZ.Y)
                },
                new(1, AllyPlayerId, JobId.Paladin, 63, 140_000u, 140_000u, 10_000u, 10_000u, false)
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

    [Fact]
    public void AllThreeBosses_ExposeBoundedArenasAndOwnedIds()
    {
        var loaded = LoadScript(out var tempDir);
        try
        {
            var script = Assert.IsAssignableFrom<MultiBossEncounterScript>(loaded.Script);
            Assert.Equal("d02shisui_of_the_violet_tides", script.DutyKey);
            Assert.Equal(TerritoryShisui, script.TerritoryId);

            // Boss 1: Amikiri
            var tracker1 = new EncounterWorldTracker();
            var sink1 = new EncounterMechanicSink();
            ulong frameIdx1 = 1UL;
            Step(script, tracker1, sink1, 10_000L, ref frameIdx1, AmikiriCenter, AmikiriCenter,
                [MakeEntity(BossEntityId, OidAmikiri, AmikiriCenter, currentTargetObjectId: AllyPlayerId)], []);
            Assert.Equal(ArenaBoundsKind.Circle, sink1.ArenaBounds.Kind);
            Assert.Equal(AmikiriCenter, sink1.ArenaBounds.Center);
            Assert.Equal(18f, sink1.ArenaBounds.Param1);
            Assert.True(ContainsId(sink1.EngineOwnedActionIds, 8057u));
            Assert.True(ContainsId(sink1.EngineOwnedActionIds, 8052u));
            Assert.True(ContainsId(sink1.EngineOwnedHeadmarkerIds, 14u));
            Assert.True(ContainsId(sink1.EngineOwnedHeadmarkerIds, 1u));

            // Boss 2: Ruby Princess
            var tracker2 = new EncounterWorldTracker();
            var sink2 = new EncounterMechanicSink();
            ulong frameIdx2 = 1UL;
            Step(script, tracker2, sink2, 20_000L, ref frameIdx2, RubyCenter, RubyCenter,
                [MakeEntity(BossEntityId, OidRubyPrincess, RubyCenter, currentTargetObjectId: AllyPlayerId)], []);
            Assert.Equal(ArenaBoundsKind.Circle, sink2.ArenaBounds.Kind);
            Assert.Equal(RubyCenter, sink2.ArenaBounds.Center);
            Assert.Equal(20f, sink2.ArenaBounds.Param1);
            uint[] b2Actions = [8058u, 8059u, 8060u, 8061u, 8063u, 9431u];
            for (var i = 0; i < b2Actions.Length; i++)
                Assert.True(ContainsId(sink2.EngineOwnedActionIds, b2Actions[i]), $"Missing B2 action ownership {b2Actions[i]}");
            Assert.True(ContainsId(sink2.EngineOwnedHeadmarkerIds, 197u));

            // Boss 3: Shisui Yohi
            var tracker3 = new EncounterWorldTracker();
            var sink3 = new EncounterMechanicSink();
            ulong frameIdx3 = 1UL;
            Step(script, tracker3, sink3, 30_000L, ref frameIdx3, YohiCenter, YohiCenter,
                [MakeEntity(BossEntityId, OidShisuiYohi, YohiCenter, currentTargetObjectId: AllyPlayerId)], []);
            Assert.Equal(ArenaBoundsKind.Circle, sink3.ArenaBounds.Kind);
            Assert.Equal(YohiCenter, sink3.ArenaBounds.Center);
            Assert.Equal(19.5f, sink3.ArenaBounds.Param1);
            uint[] b3Actions = [8064u, 8065u, 8066u, 8067u, 8069u, 8070u];
            for (var i = 0; i < b3Actions.Length; i++)
                Assert.True(ContainsId(sink3.EngineOwnedActionIds, b3Actions[i]), $"Missing B3 action ownership {b3Actions[i]}");
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void Boss1_DigestiveFluidAndBindBaits_EmitAndClearOnActionEffect()
    {
        var loaded = LoadScript(out var tempDir);
        try
        {
            var script = Assert.IsAssignableFrom<MultiBossEncounterScript>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            ulong frameIdx = 1UL;
            ushort seq = 1;
            var allyPos = AmikiriCenter + new Vector2(6f, 0f);
            var boss = MakeEntity(BossEntityId, OidAmikiri, AmikiriCenter, currentTargetObjectId: AllyPlayerId);
            var kamikiri = MakeEntity(AddEntityId, OidKamikiri, AmikiriCenter + new Vector2(-4f, 0f));
            var ally = MakeEntity(AllyPlayerId, 0u, allyPos, category: CombatEntityCategory.PartyMember, isHostile: false);

            var t0 = Step(script, tracker, sink, 10_000L, ref frameIdx, AmikiriCenter, allyPos,
                [boss, kamikiri, ally],
                [
                    new CombatEvent(CombatEventKind.Headmarker, BossEntityId, 14u, 10_000L, seq++, 1UL, TargetObjectId: SelfPlayerId),
                    new CombatEvent(CombatEventKind.Headmarker, BossEntityId, 1u, 10_000L, seq++, 2UL, TargetObjectId: AllyPlayerId)
                ]);

            var foundDigest = false;
            var foundBind = false;
            for (var i = 0; i < sink.Hazards.Length; i++)
            {
                if (sink.HazardMeta[i].ActionId == 8057u)
                {
                    foundDigest = true;
                    Assert.Equal(AmikiriCenter, sink.Hazards[i].Origin);
                    Assert.Equal(17.5f, sink.Hazards[i].Param1);
                    Assert.Equal(t0 + 7.2f, sink.Hazards[i].EndSec, precision: 2);
                }
                else if (sink.HazardMeta[i].ActionId == 8052u)
                {
                    foundBind = true;
                    Assert.Equal(allyPos, sink.Hazards[i].Origin);
                    Assert.Equal(3f, sink.Hazards[i].Param1);
                    Assert.Equal(t0 + 5.8f, sink.Hazards[i].EndSec, precision: 2);
                }
            }
            Assert.True(foundDigest, "Expected Digestive Fluid center bait hazard (8057u).");
            Assert.True(foundBind, "Expected Bind bait hazard (8052u) on ally.");

            Step(script, tracker, sink, 11_000L, ref frameIdx, AmikiriCenter, allyPos,
                [boss, kamikiri, ally],
                [
                    new CombatEvent(CombatEventKind.ActionEffect, BossEntityId, 8057u, 11_000L, seq++, 3UL, TargetObjectId: SelfPlayerId),
                    new CombatEvent(CombatEventKind.ActionEffect, BossEntityId, 8052u, 11_000L, seq++, 4UL, TargetObjectId: AllyPlayerId)
                ]);

            var foundDroppedVoidzone = false;
            for (var i = 0; i < sink.HazardMeta.Length; i++)
            {
                Assert.NotEqual(8052u, sink.HazardMeta[i].ActionId);
                if (sink.HazardMeta[i].ActionId == 8057u)
                {
                    // DigestiveFluidBait (17.5y) must clear; only the dropped Voidzone (5y) remains.
                    Assert.Equal(5f, sink.Hazards[i].Param1);
                    Assert.Equal(AmikiriCenter, sink.Hazards[i].Origin);
                    foundDroppedVoidzone = true;
                }
            }
            Assert.True(foundDroppedVoidzone, "Expected 5y dropped Voidzone (8057u) after Digestive Fluid resolves.");
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void Boss2_AbyssalVolcano_UsesSourceActorAndSixSecondDuration()
    {
        var loaded = LoadScript(out var tempDir);
        try
        {
            var script = Assert.IsAssignableFrom<MultiBossEncounterScript>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            ulong frameIdx = 1UL;
            ushort seq = 1;
            var sourcePos = RubyCenter + new Vector2(3f, -2f);
            var decoyCastLoc = RubyCenter + new Vector2(-12f, 11f);
            var boss = MakeEntity(BossEntityId, OidRubyPrincess, sourcePos, currentTargetObjectId: AllyPlayerId);
            var ally = MakeEntity(AllyPlayerId, 0u, RubyCenter, category: CombatEntityCategory.PartyMember, isHostile: false);

            var t0 = Step(script, tracker, sink, 10_000L, ref frameIdx, RubyCenter, RubyCenter,
                [boss, ally],
                [new CombatEvent(CombatEventKind.CastStarted, BossEntityId, 8060u, 10_000L, seq++, 1UL)
                {
                    EffectPositionYalms = new Vector3(decoyCastLoc.X, 0f, decoyCastLoc.Y)
                }]);

            var found = false;
            for (var i = 0; i < sink.Hazards.Length; i++)
            {
                if (sink.HazardMeta[i].ActionId != 8060u)
                    continue;
                found = true;
                Assert.Equal(HazardKind.Circle, sink.Hazards[i].Kind);
                Assert.Equal(7f, sink.Hazards[i].Param1);
                Assert.Equal(sourcePos, sink.Hazards[i].Origin);
                Assert.Equal(t0 + 6f, sink.Hazards[i].EndSec, precision: 2);
            }
            Assert.True(found, "Expected Abyssal Volcano (8060u) hazard.");

            Step(script, tracker, sink, 16_500L, ref frameIdx, RubyCenter, RubyCenter,
                [boss, ally],
                [new CombatEvent(CombatEventKind.CastFinished, BossEntityId, 8060u, 16_500L, seq++, 2UL)]);

            for (var i = 0; i < sink.HazardMeta.Length; i++)
                Assert.NotEqual(8060u, sink.HazardMeta[i].ActionId);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void Boss2_TornadogenesisCleave_ForwardsLifecycleScopesOidAndRespectsSuppression()
    {
        var loaded = LoadScript(out var tempDir);
        try
        {
            var script = Assert.IsAssignableFrom<MultiBossEncounterScript>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            ulong frameIdx = 1UL;
            ushort seq = 1;
            var allyPos = RubyCenter + new Vector2(0f, 5f);
            var boss = MakeEntity(BossEntityId, OidRubyPrincess, RubyCenter, currentTargetObjectId: AllyPlayerId);
            var add = MakeEntity(AddEntityId, OidAmikiriLeg, RubyCenter + new Vector2(-6f, 0f), currentTargetObjectId: AllyPlayerId);
            var ally = MakeEntity(AllyPlayerId, 0u, allyPos, category: CombatEntityCategory.PartyMember, isHostile: false);

            // Non-boss OID cast must be ignored by enemyOids: [0x1B0Eu].
            Step(script, tracker, sink, 10_000L, ref frameIdx, RubyCenter, allyPos,
                [boss, add, ally],
                [new CombatEvent(CombatEventKind.CastStarted, AddEntityId, 8063u, 10_000L, seq++, 1UL, TargetObjectId: AllyPlayerId)]);
            Assert.Equal(0, sink.Hazards.Length);

            // Boss 2 cast must emit Cone (9.6f, 1.047f) owned by BossEntityId.
            Step(script, tracker, sink, 11_000L, ref frameIdx, RubyCenter, allyPos,
                [boss, add, ally],
                [new CombatEvent(CombatEventKind.CastStarted, BossEntityId, 8063u, 11_000L, seq++, 2UL, TargetObjectId: AllyPlayerId)]);

            var foundCleave = false;
            for (var i = 0; i < sink.Hazards.Length; i++)
            {
                if (sink.HazardMeta[i].ActionId != 8063u)
                    continue;
                foundCleave = true;
                Assert.Equal(HazardKind.Cone, sink.Hazards[i].Kind);
                Assert.Equal(9.6f, sink.Hazards[i].Param1);
                Assert.Equal(1.047f, sink.Hazards[i].Param2, precision: 3);
                Assert.Equal(BossEntityId, sink.Hazards[i].OwnerEntityId);
            }
            Assert.True(foundCleave, "Expected Tornadogenesis cleave (8063u) cone hazard from Boss 2.");

            // Seduce (8058u) suppresses Tornadogenesis cleave emission.
            Step(script, tracker, sink, 12_000L, ref frameIdx, RubyCenter, allyPos,
                [boss, add, ally],
                [new CombatEvent(CombatEventKind.CastStarted, BossEntityId, 8058u, 12_000L, seq++, 3UL)]);
            for (var i = 0; i < sink.HazardMeta.Length; i++)
                Assert.NotEqual(8063u, sink.HazardMeta[i].ActionId);

            // CastFinished clears the cleave cleanly.
            Step(script, tracker, sink, 25_000L, ref frameIdx, RubyCenter, allyPos,
                [boss, add, ally],
                [new CombatEvent(CombatEventKind.CastFinished, BossEntityId, 8063u, 25_000L, seq++, 4UL)]);
            for (var i = 0; i < sink.HazardMeta.Length; i++)
                Assert.NotEqual(8063u, sink.HazardMeta[i].ActionId);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void Boss3_BaitAwayGazeRaidwideAndBlackTide_WorkAndClear()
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
            var allyPos = YohiCenter + new Vector2(8f, 0f);
            var boss = MakeEntity(BossEntityId, OidShisuiYohi, YohiCenter, currentTargetObjectId: AllyPlayerId);
            var ally = MakeEntity(AllyPlayerId, 0u, allyPos, category: CombatEntityCategory.PartyMember, isHostile: false);

            // BaitAway 8070u (15s fallback) and 8069u (30s fallback), plus Raidwide 8064u and Gaze 8066u.
            var t0 = Step(script, tracker, sink, 10_000L, ref frameIdx, YohiCenter, allyPos,
                [boss, ally],
                [
                    new CombatEvent(CombatEventKind.CastStarted, BossEntityId, 8070u, 10_000L, seq++, evId++, TargetObjectId: AllyPlayerId),
                    new CombatEvent(CombatEventKind.CastStarted, BossEntityId, 8069u, 10_000L, seq++, evId++, TargetObjectId: AllyPlayerId),
                    new CombatEvent(CombatEventKind.CastStarted, BossEntityId, 8064u, 10_000L, seq++, evId++),
                    new CombatEvent(CombatEventKind.CastStarted, BossEntityId, 8066u, 10_000L, seq++, evId++)
                ]);

            var found8070 = false;
            var found8069 = false;
            for (var i = 0; i < sink.Hazards.Length; i++)
            {
                if (sink.HazardMeta[i].ActionId == 8070u)
                {
                    found8070 = true;
                    Assert.Equal(HazardKind.Rect, sink.Hazards[i].Kind);
                    Assert.Equal(20f, sink.Hazards[i].Param1);
                    Assert.Equal(2.5f, sink.Hazards[i].Param2);
                    Assert.Equal(t0 + 15f, sink.Hazards[i].EndSec, precision: 2);
                }
                else if (sink.HazardMeta[i].ActionId == 8069u)
                {
                    found8069 = true;
                    Assert.Equal(HazardKind.Rect, sink.Hazards[i].Kind);
                    Assert.Equal(20f, sink.Hazards[i].Param1);
                    Assert.Equal(2.5f, sink.Hazards[i].Param2);
                    Assert.Equal(t0 + 30f, sink.Hazards[i].EndSec, precision: 2);
                }
            }
            Assert.True(found8070, "Expected BaitAway hazard for 8070u.");
            Assert.True(found8069, "Expected BaitAway hazard for 8069u.");
            Assert.True(ContainsId(sink.KnownRaidwideActionIds, 8064u));
            Assert.Equal(1, sink.Gazes.Length);

            Step(script, tracker, sink, 11_000L, ref frameIdx, YohiCenter, allyPos,
                [boss, ally],
                [
                    new CombatEvent(CombatEventKind.CastFinished, BossEntityId, 8070u, 11_000L, seq++, evId++),
                    new CombatEvent(CombatEventKind.CastFinished, BossEntityId, 8069u, 11_000L, seq++, evId++),
                    new CombatEvent(CombatEventKind.CastFinished, BossEntityId, 8066u, 11_000L, seq++, evId++)
                ]);
            // Gaze retains a 0.25s PostCastGraceSec window on CastFinished and clears once past grace.
            Assert.Equal(1, sink.Gazes.Length);
            for (var i = 0; i < sink.HazardMeta.Length; i++)
            {
                Assert.NotEqual(8070u, sink.HazardMeta[i].ActionId);
                Assert.NotEqual(8069u, sink.HazardMeta[i].ActionId);
            }

            // BlackTide triggers after 10x 8067u ActionEffect and clears on 8065u.
            var splashes = new CombatEvent[10];
            for (var i = 0; i < 10; i++)
                splashes[i] = new CombatEvent(CombatEventKind.ActionEffect, BossEntityId, 8067u, 12_000L, seq++, evId++);
            Step(script, tracker, sink, 12_000L, ref frameIdx, YohiCenter, allyPos, [boss, ally], splashes);
            Assert.Equal(0, sink.Gazes.Length);

            var foundBlackTide = false;
            for (var i = 0; i < sink.Hazards.Length; i++)
            {
                if (sink.HazardMeta[i].ActionId == 8065u)
                {
                    foundBlackTide = true;
                    Assert.Equal(HazardKind.Circle, sink.Hazards[i].Kind);
                    Assert.Equal(13f, sink.Hazards[i].Param1);
                }
            }
            Assert.True(foundBlackTide, "Expected Black Tide (8065u) hazard after 10 splash visuals.");

            Step(script, tracker, sink, 13_000L, ref frameIdx, YohiCenter, allyPos,
                [boss, ally],
                [new CombatEvent(CombatEventKind.ActionEffect, BossEntityId, 8065u, 13_000L, seq++, evId++)]);
            for (var i = 0; i < sink.HazardMeta.Length; i++)
                Assert.NotEqual(8065u, sink.HazardMeta[i].ActionId);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }
}
