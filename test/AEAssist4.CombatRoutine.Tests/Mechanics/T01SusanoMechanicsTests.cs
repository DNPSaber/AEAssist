using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Mechanics;

/// <summary>
/// Regression and behavior tests for The Pool of Tribute Normal (t01susano, Territory 674).
/// Covers real circular arena bounds, three-bucket ownership (including Mitigation 9506 and shells),
/// EX1 exclusion, AutoHazardSensor exclusion (8232), explicit Lumina cast durations,
/// Brightstorm stack (HM 62 -> 8224) with hysteresis, Stormsplitter TB bait (8227), CombatHints, and ResetRun.
/// </summary>
public sealed class T01SusanoMechanicsTests
{
    private const uint TerritoryT01 = 674u;
    private const uint OidBoss = 0x1AF7u;

    private const uint AidRasenKaikyo = 8222u;
    private const uint AidBrightstorm = 8224u;
    private const uint AidSwordPressure = 8225u;
    private const uint AidAmeNoMurakumoBurst = 8226u;
    private const uint AidStormsplitter = 8227u;
    private const uint AidUkehi = 8230u;
    private const uint AidSeasplitterOmen = 8232u;
    private const uint AidAmeNoMurakumoLine = 8588u;
    private const uint AidAmeNoMurakumoPhase = 9506u;
    private const uint AidLevinboltLine = 9631u;

    private const uint IconBrightstorm = 62u;

    private const ulong LocalPlayerId = 268541932UL;
    private const ulong AllyId = 268541933UL;
    private const ulong BossEntityId = 1073753235UL;
    private const ulong HelperId = 1073753255UL;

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

    private static EncounterScriptLoadResult LoadT01Script(out string tempCacheDir)
    {
        tempCacheDir = Path.Combine(Path.GetTempPath(), $"ae4_t01s_test_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempCacheDir);
        var scriptPath = Path.Combine(
            FindRepoRoot(), "data", "packs", "_official", "duties", "t01susano", "scripts", "T01susanoEncounterScript.cs");
        var compiler = new EncounterScriptCompiler();
        var loaded = compiler.CompileFromFiles([scriptPath], tempCacheDir);
        Assert.True(loaded.Succeeded, $"t01susano script compile failed: {loaded.ErrorSummary}");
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
            // Ignore transient cleanup failures.
        }
    }

    private static PlayerSnapshot MakePlayer(Vector2 posXZ) => new(
        ObjectId: LocalPlayerId,
        JobId: JobId.Paladin,
        Level: 63,
        PositionYalms: new Vector3(posXZ.X, 0f, posXZ.Y),
        FacingRadians: 0f,
        CurrentHp: 35_000u,
        MaxHp: 35_000u,
        CurrentMp: 10_000u,
        MaxMp: 10_000u,
        IsMoving: false,
        IsCasting: false,
        CastActionId: null,
        CastRemainingMs: null,
        IsDead: false,
        InCombat: true,
        CurrentTargetObjectId: BossEntityId)
    {
        Role = JobRole.Tank
    };

    private static EntitySnapshot MakeNpc(
        ulong objectId,
        uint dataId,
        Vector3 pos,
        CombatEntityCategory category = CombatEntityCategory.Friendly,
        bool isTargetable = false,
        bool isHostile = false,
        float hitboxRadius = 0.5f,
        bool isCasting = false,
        uint castActionId = 0u,
        long castRemainingMs = 0L,
        long castTotalMs = 0L,
        Vector3? castLocation = null) => new(
        ObjectId: objectId,
        DataId: dataId,
        Category: category,
        PositionYalms: pos,
        HitboxRadiusYalms: hitboxRadius,
        FacingRadians: 0f,
        IsMoving: false,
        IsCasting: isCasting,
        CastActionId: isCasting ? castActionId : null,
        CastRemainingMs: isCasting ? castRemainingMs : null,
        IsTargetable: isTargetable,
        IsHostile: isHostile,
        IsDead: false,
        InCombat: isHostile,
        CurrentHp: 1_000_000u,
        MaxHp: 1_000_000u,
        CurrentMp: 0u,
        MaxMp: 0u,
        CurrentTargetObjectId: null)
    {
        ObjectKind = category == CombatEntityCategory.PartyMember ? EntityObjectKind.Player : EntityObjectKind.BattleNpc,
        CastLocation = castLocation,
        CastTotalMs = isCasting ? castTotalMs : null
    };

    private static float Step(
        EncounterModule module,
        EncounterWorldTracker tracker,
        EncounterMechanicSink sink,
        long nowMs,
        ref ulong frameIndex,
        Vector2 playerXZ,
        EntitySnapshot[] entities,
        CombatEvent[] events,
        PartyMemberSnapshot[]? party = null)
    {
        var frame = new CombatFrame
        {
            Header = new CombatFrameHeader(nowMs, TerritoryT01, frameIndex++),
            Player = MakePlayer(playerXZ),
            Entities = entities,
            Party = party ?? new PartyMemberSnapshot[]
            {
                new(0, LocalPlayerId, JobId.Paladin, 63, 35_000u, 35_000u, 10_000u, 10_000u, false)
                {
                    Role = JobRole.Tank,
                    PositionYalms = new Vector3(playerXZ.X, 0f, playerXZ.Y)
                }
            },
            Statuses = Array.Empty<StatusSnapshot>(),
            Events = new CombatEventBatch(Math.Max(0L, nowMs - 16L), nowMs, new EventLoss(EventLossKind.Complete, null), events)
        };
        var world = tracker.ProcessFrame(in frame, activeModule: module);
        sink.BeginFrame(world.NowSec);
        module.Update(in world);
        module.Emit(in world, sink);
        return world.NowSec;
    }

    [Fact]
    public void RegisterOwnedIds_CoversRealArenaMitigationAndShells_AndExcludesEx1()
    {
        using var loaded = LoadT01Script(out var tempDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            var frameIdx = 1UL;

            var boss = MakeNpc(BossEntityId, OidBoss, Vector3.Zero, CombatEntityCategory.Hostile, isTargetable: true, isHostile: true, hitboxRadius: 5f);
            Step(module, tracker, sink, 1_000L, ref frameIdx, new Vector2(0f, 6f), new EntitySnapshot[] { boss }, []);

            // Real circular arena confirmed by planmap.lgb (r=22) and terrain water_btl / colBox at (0,0).
            Assert.Equal(ArenaBoundsKind.Circle, sink.ArenaBounds.Kind);
            Assert.Equal(Vector2.Zero, sink.ArenaBounds.Center);
            Assert.Equal(20f, sink.ArenaBounds.Param1, 2);
            Assert.True(sink.ArenaBounds.ContainsRawPoint(new Vector2(18f, 0f)));
            Assert.False(sink.ArenaBounds.ContainsRawPoint(new Vector2(21f, 0f)));

            var ownedActions = sink.EngineOwnedActionIds.ToArray();
            uint[] required =
            [
                8220u, 8221u, AidRasenKaikyo, 8223u, AidBrightstorm, AidSwordPressure,
                AidAmeNoMurakumoBurst, AidStormsplitter, 8228u, 8229u, AidUkehi, 8231u,
                8233u, 8234u, 8235u, AidAmeNoMurakumoLine, AidAmeNoMurakumoPhase, AidLevinboltLine
            ];
            foreach (var aid in required)
                Assert.Contains(aid, ownedActions);

            // Clean Omen action 8232 (Seasplitter) stays unowned for AutoHazardSensor.
            Assert.DoesNotContain(AidSeasplitterOmen, ownedActions);
            Assert.Contains(IconBrightstorm, sink.EngineOwnedHeadmarkerIds.ToArray());
            Assert.Equal(0, sink.EngineOwnedTetherIds.Length);

            // EX1 extreme-only IDs must never be owned.
            uint[] ex1Ids = [8236u, 8237u, 8238u, 8239u, 8240u, 8241u, 8242u, 8243u, 8244u, 8245u, 8246u, 8248u, 8257u];
            foreach (var badId in ex1Ids)
                Assert.DoesNotContain(badId, ownedActions);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void SimpleAoe_UsesExplicitLuminaDurationsAndDelayedSnapshots()
    {
        using var loaded = LoadT01Script(out var tempDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            var frameIdx = 1UL;

            var entities = new EntitySnapshot[]
            {
                MakeNpc(BossEntityId, OidBoss, Vector3.Zero, CombatEntityCategory.Hostile, isTargetable: true, isHostile: true, hitboxRadius: 5f),
                MakeNpc(HelperId, 0u, Vector3.Zero, isCasting: true, castActionId: AidAmeNoMurakumoLine, castRemainingMs: 4_000L, castTotalMs: 4_000L, castLocation: Vector3.Zero),
                MakeNpc(HelperId + 1UL, 0u, Vector3.Zero, isCasting: true, castActionId: AidLevinboltLine, castRemainingMs: 3_500L, castTotalMs: 3_500L, castLocation: Vector3.Zero),
                MakeNpc(HelperId + 2UL, 0u, new Vector3(8f, 0f, 0f), isCasting: true, castActionId: AidRasenKaikyo, castRemainingMs: 3_000L, castTotalMs: 3_000L, castLocation: new Vector3(8f, 0f, 0f))
            };

            var nowSec = Step(
                module, tracker, sink, 20_000L, ref frameIdx, new Vector2(0f, 6f), entities,
                [
                    new CombatEvent(CombatEventKind.CastStarted, HelperId, AidAmeNoMurakumoLine, 20_000L, 3, 1UL) { EffectPositionYalms = Vector3.Zero },
                    new CombatEvent(CombatEventKind.CastStarted, HelperId + 1UL, AidLevinboltLine, 20_000L, 3, 2UL) { EffectPositionYalms = Vector3.Zero },
                    new CombatEvent(CombatEventKind.CastStarted, HelperId + 2UL, AidRasenKaikyo, 20_000L, 3, 3UL) { EffectPositionYalms = new Vector3(8f, 0f, 0f) }
                ]);

            void AssertHazard(uint aid, HazardKind kind, float expectedDuration, float expectedParam1, float expectedParam2 = 0f)
            {
                var idx = -1;
                for (var i = 0; i < sink.HazardMeta.Length; i++)
                {
                    if (sink.HazardMeta[i].ActionId == aid)
                    {
                        idx = i;
                        break;
                    }
                }
                Assert.True(idx >= 0, $"Missing hazard for action {aid}");
                var h = sink.Hazards[idx];
                Assert.Equal(kind, h.Kind);
                Assert.Equal(expectedParam1, h.Param1, 2);
                Assert.Equal(expectedParam2, h.Param2, 2);
                Assert.Equal(expectedDuration, h.EndSec - nowSec, 1);
                Assert.True(h.StartSec >= h.EndSec - 0.4f);
            }

            AssertHazard(AidAmeNoMurakumoLine, HazardKind.Rect, 4.0f, 40.5f, 3f);
            AssertHazard(AidLevinboltLine, HazardKind.Rect, 3.5f, 53f, 5f);
            AssertHazard(AidRasenKaikyo, HazardKind.Circle, 3.0f, 6f);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void BrightstormStack_WithHysteresis_AndStormsplitterTankBusterBait()
    {
        using var loaded = LoadT01Script(out var tempDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            var frameIdx = 1UL;
            var allyPos = new Vector3(6f, 0f, 0f);

            var party = new PartyMemberSnapshot[]
            {
                new(0, LocalPlayerId, JobId.Paladin, 63, 35_000u, 35_000u, 10_000u, 10_000u, false) { Role = JobRole.Tank, PositionYalms = Vector3.Zero },
                new(1, AllyId, JobId.WhiteMage, 63, 28_000u, 28_000u, 10_000u, 10_000u, false) { Role = JobRole.Healer, PositionYalms = allyPos }
            };
            var entities = new EntitySnapshot[]
            {
                MakeNpc(BossEntityId, OidBoss, Vector3.Zero, CombatEntityCategory.Hostile, isTargetable: true, isHostile: true, hitboxRadius: 5f),
                MakeNpc(AllyId, 0u, allyPos, CombatEntityCategory.PartyMember, isTargetable: true)
            };

            Step(
                module, tracker, sink, 40_000L, ref frameIdx, Vector2.Zero, entities,
                [new CombatEvent(CombatEventKind.Headmarker, AllyId, IconBrightstorm, 40_000L, 4, 1UL, TargetObjectId: AllyId)],
                party);
            Assert.True(sink.HasGoal);
            Assert.Equal(new Vector2(6f, 0f), sink.Goal.TargetPosition);
            Step(module, tracker, sink, 40_250L, ref frameIdx, Vector2.Zero, entities, [], party);
            Assert.True(sink.Goal.IsPartyStack);

            Step(
                module, tracker, sink, 45_100L, ref frameIdx, new Vector2(6f, 0f), entities,
                [new CombatEvent(CombatEventKind.ActionEffect, BossEntityId, AidBrightstorm, 45_100L, 3, 2UL, TargetObjectId: AllyId)],
                party);
            Assert.False(sink.HasGoal);

            // Stormsplitter (8227) self-targeted tankbuster: BaitAwayComponent emits TB hint + mask bit 0, and skips self-hazard rect.
            entities[0] = MakeNpc(BossEntityId, OidBoss, Vector3.Zero, CombatEntityCategory.Hostile, isTargetable: true, isHostile: true, hitboxRadius: 5f, isCasting: true, castActionId: AidStormsplitter, castRemainingMs: 5_000L, castTotalMs: 5_000L);
            Step(
                module, tracker, sink, 60_000L, ref frameIdx, new Vector2(0f, 6f), entities,
                [new CombatEvent(CombatEventKind.CastStarted, BossEntityId, AidStormsplitter, 60_000L, 3, 3UL, TargetObjectId: LocalPlayerId)],
                party);
            Assert.NotNull(sink.NextTankBusterInSec);
            Assert.Equal(5.0f, sink.NextTankBusterInSec.Value, 1);
            Assert.True((sink.TankBusterPlayersMask & 1) != 0);
            Assert.Equal(0, sink.Hazards.Length);

            // Stormsplitter (8227) ally-targeted tankbuster: emits TB hint + mask bit 1 and directional rect 23.5x2 aimed at AllyId.
            module.ResetRun();
            tracker.Reset();
            Step(
                module, tracker, sink, 66_000L, ref frameIdx, new Vector2(0f, 6f), entities,
                [new CombatEvent(CombatEventKind.CastStarted, BossEntityId, AidStormsplitter, 66_000L, 3, 4UL, TargetObjectId: AllyId)],
                party);
            Assert.NotNull(sink.NextTankBusterInSec);
            Assert.Equal(5.0f, sink.NextTankBusterInSec.Value, 1);
            Assert.True((sink.TankBusterPlayersMask & 2) != 0);
            Assert.Equal(1, sink.Hazards.Length);
            Assert.Equal(HazardKind.Rect, sink.Hazards[0].Kind);
            Assert.Equal(23.5f, sink.Hazards[0].Param1, 2);
            Assert.Equal(2f, sink.Hazards[0].Param2, 2);
            Assert.Equal(AidStormsplitter, sink.HazardMeta[0].ActionId);

            module.ResetRun();
            tracker.Reset();
            entities[0] = MakeNpc(BossEntityId, OidBoss, Vector3.Zero, CombatEntityCategory.Hostile, isTargetable: true, isHostile: true, hitboxRadius: 5f);
            Step(module, tracker, sink, 72_000L, ref frameIdx, new Vector2(0f, 6f), entities, [], party);
            Assert.Equal(0, sink.Hazards.Length);
            Assert.Null(sink.NextTankBusterInSec);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void CombatHints_EmitMitigationAndRaidwides()
    {
        using var loaded = LoadT01Script(out var tempDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            var frameIdx = 1UL;

            var boss = MakeNpc(BossEntityId, OidBoss, Vector3.Zero, CombatEntityCategory.Hostile, isTargetable: true, isHostile: true, hitboxRadius: 5f, isCasting: true, castActionId: AidAmeNoMurakumoPhase, castRemainingMs: 24_000L, castTotalMs: 24_000L);
            Step(
                module, tracker, sink, 70_000L, ref frameIdx, new Vector2(0f, 6f), new EntitySnapshot[] { boss },
                [new CombatEvent(CombatEventKind.CastStarted, BossEntityId, AidAmeNoMurakumoPhase, 70_000L, 3, 1UL)]);
            Assert.NotNull(sink.NextMitigationInSec);
            Assert.Equal(24.0f, sink.NextMitigationInSec.Value, 1);

            boss = MakeNpc(BossEntityId, OidBoss, Vector3.Zero, CombatEntityCategory.Hostile, isTargetable: true, isHostile: true, hitboxRadius: 5f, isCasting: true, castActionId: AidUkehi, castRemainingMs: 4_000L, castTotalMs: 4_000L);
            Step(
                module, tracker, sink, 100_000L, ref frameIdx, new Vector2(0f, 6f), new EntitySnapshot[] { boss },
                [
                    new CombatEvent(CombatEventKind.CastFinished, BossEntityId, AidAmeNoMurakumoPhase, 94_000L, 3, 2UL),
                    new CombatEvent(CombatEventKind.CastStarted, BossEntityId, AidUkehi, 100_000L, 3, 3UL)
                ]);
            Assert.NotNull(sink.NextRaidwideInSec);
            Assert.Contains(AidUkehi, sink.KnownRaidwideActionIds.ToArray());
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }
}
