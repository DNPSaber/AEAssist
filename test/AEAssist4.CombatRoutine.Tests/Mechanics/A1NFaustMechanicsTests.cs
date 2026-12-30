using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Mechanics;

/// <summary>
/// Offline regression tests for <c>a1nfaust</c> (Alexander - The Fist of the Father Normal, Territory 442, CFC 112):
/// verifies Faust and Oppressor multi-boss activation, arena envelopes (including Oppressor 0.5 at Z=-183.3),
/// strict A1N-only three-bucket ownership (zero A1S 3644-3668/3711 leakage), dual-boss 4374 cleave,
/// explicit 3.0s SimpleAoe durations (4376/4381/4391), Self-Detonate 4383 Raidwide ownership and hint,
/// Hydrothermal Missile Prey headmarker 30 full-barrage spread (12.5s), and ResetRun cleanup.
/// </summary>
public sealed class A1NFaustMechanicsTests
{
    private const uint TerritoryId = 442u;

    private const uint OidFaust = 0x1160u;
    private const uint OidSturmDoll = 0x1161u;
    private const uint OidOppressor = 0x1162u;
    private const uint OidOppressor05 = 0x1163u;
    private const uint OidAlarum = 0x1164u;
    private const uint OidOppressorHelper = 0x1165u;

    private const uint AidFaustKaltstrahl = 4370u;
    private const uint AidPressureIncrease = 4371u;
    private const uint AidSturmDollKaltstrahl = 4372u;
    private const uint AidRoyalFount = 4374u;
    private const uint AidGunneryPod = 4375u;
    private const uint AidPhotonSpaser = 4376u;
    private const uint AidHydrothermalShell = 4377u;
    private const uint AidHydrothermalHit = 4378u;
    private const uint AidResinBombShell = 4380u;
    private const uint AidResinBomb = 4381u;
    private const uint AidSelfDetonate = 4383u;
    private const uint Aid3000TonzeMissile = 4384u;
    private const uint AidParticleCollision = 4391u;
    private const uint AidSteamRelease = 4828u;

    private const uint IconPrey = 30u;
    private const uint TetherOppressorPair = 6u;
    private const uint TetherAlarum = 12u;

    private const ulong SelfPlayerId = 0x1000_0001UL;
    private const ulong Ally1Id = 0x1000_0002UL;
    private const ulong FaustEntityId = 0x4000_0100UL;
    private const ulong DollEntityId = 0x4000_0101UL;
    private const ulong OppressorEntityId = 0x4000_0200UL;
    private const ulong Oppressor05EntityId = 0x4000_0201UL;
    private const ulong AlarumEntityId = 0x4000_0202UL;
    private const ulong HelperEntityId = 0x4000_0203UL;

    private static string FindRepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null)
        {
            if (File.Exists(Path.Combine(dir.FullName, "AEAssist4.sln")))
                return dir.FullName;
            dir = dir.Parent;
        }
        throw new DirectoryNotFoundException("AEAssist4.sln not found.");
    }

    private static EncounterScriptLoadResult LoadScript(out string tempDir)
    {
        tempDir = Path.Combine(Path.GetTempPath(), $"ae4_a1nfaust_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempDir);
        var scriptPath = Path.Combine(
            FindRepoRoot(), "data", "packs", "_official", "duties", "a1nfaust", "scripts", "A1nfaustEncounterScript.cs");
        var loaded = new EncounterScriptCompiler().CompileFromFiles([scriptPath], tempDir);
        Assert.True(loaded.Succeeded, $"a1nfaust script compile failed: {loaded.ErrorSummary}");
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

    private static bool ContainsId(ReadOnlySpan<uint> span, uint target)
    {
        for (var i = 0; i < span.Length; i++)
        {
            if (span[i] == target)
                return true;
        }
        return false;
    }

    private static void AssertNoSavageIds(ReadOnlySpan<uint> ownedActions)
    {
        for (var id = 3644u; id <= 3668u; id++)
            Assert.False(ContainsId(ownedActions, id), $"Unexpected A1S ActionId {id} in owned actions.");
        Assert.False(ContainsId(ownedActions, 3711u), "Unexpected A1S ActionId 3711 in owned actions.");
    }

    private static EntitySnapshot MakeNpc(
        ulong objectId,
        uint dataId,
        Vector2 posXZ,
        float facing = 0f,
        bool isCasting = false,
        uint? castActionId = null,
        long? castRemainingMs = null,
        ulong? targetObjectId = null,
        float hitboxRadius = 2.0f) => new(
        ObjectId: objectId,
        DataId: dataId,
        Category: CombatEntityCategory.Hostile,
        PositionYalms: new Vector3(posXZ.X, 0f, posXZ.Y),
        HitboxRadiusYalms: hitboxRadius,
        FacingRadians: facing,
        IsMoving: false,
        IsCasting: isCasting,
        CastActionId: castActionId,
        CastRemainingMs: castRemainingMs,
        IsTargetable: true,
        IsHostile: true,
        IsDead: false,
        InCombat: true,
        CurrentHp: 500_000u,
        MaxHp: 500_000u,
        CurrentMp: 0u,
        MaxMp: 0u,
        CurrentTargetObjectId: targetObjectId ?? Ally1Id)
    {
        ObjectKind = EntityObjectKind.BattleNpc
    };

    private static EncounterModule ActivateStage(
        MultiBossEncounterScript script,
        uint bossDataId,
        ulong bossEntityId,
        Vector2 bossPosXZ,
        Vector2 playerPosXZ)
    {
        var frame = new CombatFrame
        {
            Header = new CombatFrameHeader(10_000L, TerritoryId, 1UL),
            Player = new PlayerSnapshot(
                SelfPlayerId, JobId.Paladin, 60, new Vector3(playerPosXZ.X, 0f, playerPosXZ.Y),
                0f, 30_000u, 30_000u, 10_000u, 10_000u, false, false, null, null, false, true, bossEntityId)
            { Role = JobRole.Tank },
            Entities = new EntitySnapshot[]
            {
                MakeNpc(bossEntityId, bossDataId, bossPosXZ, targetObjectId: Ally1Id)
            },
            Party = new PartyMemberSnapshot[]
            {
                new(0, SelfPlayerId, JobId.Paladin, 60, 30_000u, 30_000u, 10_000u, 10_000u, false)
                { Role = JobRole.Tank, PositionYalms = new Vector3(playerPosXZ.X, 0f, playerPosXZ.Y) },
                new(1, Ally1Id, JobId.Warrior, 60, 30_000u, 30_000u, 10_000u, 10_000u, false)
                { Role = JobRole.Tank, PositionYalms = new Vector3(bossPosXZ.X + 4f, 0f, bossPosXZ.Y) }
            },
            Statuses = Array.Empty<StatusSnapshot>(),
            Events = new CombatEventBatch(9_984L, 10_000L, new EventLoss(EventLossKind.Complete, null), Array.Empty<CombatEvent>())
        };
        var module = script.SyncActiveBoss(in frame);
        Assert.NotNull(module);
        return module;
    }

    private static float Step(
        EncounterModule module,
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
            Header = new CombatFrameHeader(nowMs, TerritoryId, frameIdx++),
            Player = new PlayerSnapshot(
                SelfPlayerId, JobId.Paladin, 60, new Vector3(playerXZ.X, 0f, playerXZ.Y),
                0f, 30_000u, 30_000u, 10_000u, 10_000u, false, false, null, null, false, true,
                entities.Length > 0 ? entities[0].ObjectId : 0UL)
            { Role = JobRole.Tank },
            Entities = entities,
            Party = new PartyMemberSnapshot[]
            {
                new(0, SelfPlayerId, JobId.Paladin, 60, 30_000u, 30_000u, 10_000u, 10_000u, false)
                { Role = JobRole.Tank, PositionYalms = new Vector3(playerXZ.X, 0f, playerXZ.Y) },
                new(1, Ally1Id, JobId.Warrior, 60, 30_000u, 30_000u, 10_000u, 10_000u, false)
                { Role = JobRole.Tank, PositionYalms = new Vector3(allyXZ.X, 0f, allyXZ.Y) }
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
    public void FaustStage_BoundsOwnershipAndCleaves_EmitAndCleanUp()
    {
        using var loaded = LoadScript(out var tempDir);
        try
        {
            var script = Assert.IsAssignableFrom<MultiBossEncounterScript>(loaded.Script);
            var module = ActivateStage(script, OidFaust, FaustEntityId, new Vector2(0f, -58f), new Vector2(-5f, -58f));
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            var frameIdx = 1UL;

            var entities = new EntitySnapshot[]
            {
                MakeNpc(FaustEntityId, OidFaust, new Vector2(0f, -58f), targetObjectId: Ally1Id, hitboxRadius: 1.5f),
                MakeNpc(DollEntityId, OidSturmDoll, new Vector2(4f, -64f), targetObjectId: Ally1Id, hitboxRadius: 1.0f)
            };

            Step(module, tracker, sink, 20_000L, ref frameIdx, new Vector2(-5f, -58f), new Vector2(0f, -52f), entities, Array.Empty<CombatEvent>());

            Assert.Equal(ArenaBoundsKind.Rect, sink.ArenaBounds.Kind);
            Assert.Equal(new Vector2(0f, -58.25f), sink.ArenaBounds.Center);
            Assert.Equal(11f, sink.ArenaBounds.Param1);
            Assert.Equal(17f, sink.ArenaBounds.Param2);
            Assert.True(sink.ArenaBounds.ContainsRawPoint(new Vector2(0f, -73.7f)));

            Assert.True(ContainsId(sink.EngineOwnedActionIds, AidFaustKaltstrahl));
            Assert.True(ContainsId(sink.EngineOwnedActionIds, AidSturmDollKaltstrahl));
            Assert.False(ContainsId(sink.EngineOwnedActionIds, AidPressureIncrease));
            Assert.False(ContainsId(sink.EngineOwnedActionIds, AidSteamRelease));
            AssertNoSavageIds(sink.EngineOwnedActionIds);

            var hasFaustCone = false;
            var hasDollCone = false;
            var meta = sink.HazardMeta;
            for (var i = 0; i < sink.Hazards.Length; i++)
            {
                ref readonly var h = ref sink.Hazards[i];
                if (h.Kind != HazardKind.Cone)
                    continue;
                if (meta[i].ActionId == AidFaustKaltstrahl && MathF.Abs(h.Param1 - 7.5f) < 0.01f)
                    hasFaustCone = true;
                if (meta[i].ActionId == AidSturmDollKaltstrahl && MathF.Abs(h.Param1 - 7.0f) < 0.01f)
                    hasDollCone = true;
            }
            Assert.True(hasFaustCone);
            Assert.True(hasDollCone);

            // When both enemies target local player, CleaveComponent suppresses self-targeted cones.
            var selfTargeted = new EntitySnapshot[]
            {
                MakeNpc(FaustEntityId, OidFaust, new Vector2(0f, -58f), targetObjectId: SelfPlayerId, hitboxRadius: 1.5f),
                MakeNpc(DollEntityId, OidSturmDoll, new Vector2(4f, -64f), targetObjectId: SelfPlayerId, hitboxRadius: 1.0f)
            };
            Step(module, tracker, sink, 20_500L, ref frameIdx, new Vector2(-5f, -58f), new Vector2(0f, -52f), selfTargeted, Array.Empty<CombatEvent>());
            Assert.Equal(0, sink.Hazards.Length);

            script.ResetRun();
            Step(module, tracker, sink, 21_000L, ref frameIdx, new Vector2(-5f, -58f), new Vector2(0f, -52f), Array.Empty<EntitySnapshot>(), Array.Empty<CombatEvent>());
            Assert.Equal(0, sink.Hazards.Length);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void OppressorStage_BoundsAndOwnership_MatchA1NOnly()
    {
        using var loaded = LoadScript(out var tempDir);
        try
        {
            var script = Assert.IsAssignableFrom<MultiBossEncounterScript>(loaded.Script);
            var module = ActivateStage(script, OidOppressor, OppressorEntityId, new Vector2(0f, -165f), new Vector2(-5f, -165f));
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            var frameIdx = 1UL;

            var entities = new EntitySnapshot[]
            {
                MakeNpc(OppressorEntityId, OidOppressor, new Vector2(0f, -176.6f), targetObjectId: Ally1Id, hitboxRadius: 4.5f),
                MakeNpc(Oppressor05EntityId, OidOppressor05, new Vector2(0f, -183.3f), targetObjectId: Ally1Id, hitboxRadius: 4.5f)
            };
            Step(module, tracker, sink, 30_000L, ref frameIdx, new Vector2(-5f, -170f), new Vector2(5f, -170f), entities, Array.Empty<CombatEvent>());

            Assert.Equal(ArenaBoundsKind.Rect, sink.ArenaBounds.Kind);
            Assert.Equal(new Vector2(0f, -162.5f), sink.ArenaBounds.Center);
            Assert.Equal(19.5f, sink.ArenaBounds.Param1);
            Assert.Equal(24.5f, sink.ArenaBounds.Param2);
            // Verified FFLogs positions: Oppressor 0.5 stood at Z=-183.3, players reached Z=-186.5.
            Assert.True(sink.ArenaBounds.ContainsRawPoint(new Vector2(0f, -183.3f)));
            Assert.True(sink.ArenaBounds.ContainsRawPoint(new Vector2(0f, -186.5f)));

            Assert.True(ContainsId(sink.EngineOwnedActionIds, AidRoyalFount));
            Assert.True(ContainsId(sink.EngineOwnedActionIds, AidPhotonSpaser));
            Assert.True(ContainsId(sink.EngineOwnedActionIds, AidResinBomb));
            Assert.True(ContainsId(sink.EngineOwnedActionIds, AidSelfDetonate));
            Assert.True(ContainsId(sink.EngineOwnedActionIds, AidParticleCollision));

            Assert.False(ContainsId(sink.EngineOwnedActionIds, AidGunneryPod));
            Assert.False(ContainsId(sink.EngineOwnedActionIds, AidHydrothermalShell));
            Assert.False(ContainsId(sink.EngineOwnedActionIds, AidHydrothermalHit));
            Assert.False(ContainsId(sink.EngineOwnedActionIds, AidResinBombShell));
            Assert.False(ContainsId(sink.EngineOwnedActionIds, Aid3000TonzeMissile));
            AssertNoSavageIds(sink.EngineOwnedActionIds);

            Assert.True(ContainsId(sink.EngineOwnedHeadmarkerIds, IconPrey));
            Assert.False(ContainsId(sink.EngineOwnedTetherIds, TetherOppressorPair));
            Assert.False(ContainsId(sink.EngineOwnedTetherIds, TetherAlarum));

            // Oppressor 0.5 alone must still activate the same stage module.
            var modFrom05 = ActivateStage(script, OidOppressor05, Oppressor05EntityId, new Vector2(0f, -183.3f), new Vector2(-5f, -175f));
            Assert.Same(module, modFrom05);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void OppressorStage_DualCleave_SimpleAoeDurations_AndSelfDetonateHint()
    {
        using var loaded = LoadScript(out var tempDir);
        try
        {
            var script = Assert.IsAssignableFrom<MultiBossEncounterScript>(loaded.Script);
            var module = ActivateStage(script, OidOppressor, OppressorEntityId, new Vector2(0f, -165f), new Vector2(-8f, -165f));
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            var frameIdx = 1UL;

            var entities = new EntitySnapshot[]
            {
                MakeNpc(OppressorEntityId, OidOppressor, new Vector2(0f, -165f), targetObjectId: Ally1Id, hitboxRadius: 4.5f),
                MakeNpc(Oppressor05EntityId, OidOppressor05, new Vector2(0f, -180f), targetObjectId: Ally1Id, hitboxRadius: 4.5f),
                MakeNpc(AlarumEntityId, OidAlarum, new Vector2(-4f, -172f), targetObjectId: Ally1Id, hitboxRadius: 1.0f),
                MakeNpc(HelperEntityId, OidOppressorHelper, new Vector2(5f, -170f), targetObjectId: 0UL, hitboxRadius: 0.5f)
            };

            var events = new CombatEvent[]
            {
                new(CombatEventKind.CastStarted, OppressorEntityId, AidPhotonSpaser, 40_000L, 1, 1UL, TargetObjectId: OppressorEntityId),
                new(CombatEventKind.CastStarted, HelperEntityId, AidResinBomb, 40_000L, 2, 2UL, TargetObjectId: 0UL)
                { EffectPositionYalms = new Vector3(13.1f, 0f, -175.0f) },
                new(CombatEventKind.CastStarted, AlarumEntityId, AidParticleCollision, 40_000L, 3, 3UL, TargetObjectId: AlarumEntityId),
                new(CombatEventKind.CastStarted, Oppressor05EntityId, AidSelfDetonate, 40_000L, 4, 4UL, TargetObjectId: Oppressor05EntityId)
            };

            var nowSec = Step(module, tracker, sink, 40_000L, ref frameIdx, new Vector2(-8f, -165f), new Vector2(5f, -165f), entities, events);

            var royalFountCones = 0;
            var hasPhotonRect = false;
            var hasResinCircle = false;
            var hasParticleCircle = false;
            var meta = sink.HazardMeta;
            for (var i = 0; i < sink.Hazards.Length; i++)
            {
                ref readonly var h = ref sink.Hazards[i];
                var aid = meta[i].ActionId;
                if (aid == AidRoyalFount && h.Kind == HazardKind.Cone && MathF.Abs(h.Param1 - 21.5f) < 0.01f)
                    royalFountCones++;
                else if (aid == AidPhotonSpaser && h.Kind == HazardKind.Rect)
                {
                    Assert.Equal(64.5f, h.Param1, 1);
                    Assert.Equal(5f, h.Param2, 1);
                    Assert.Equal(3.0f, h.EndSec - nowSec, 2);
                    hasPhotonRect = true;
                }
                else if (aid == AidResinBomb && h.Kind == HazardKind.Circle)
                {
                    Assert.Equal(5f, h.Param1, 1);
                    Assert.Equal(new Vector2(13.1f, -175.0f), h.Origin);
                    Assert.Equal(3.0f, h.EndSec - nowSec, 2);
                    hasResinCircle = true;
                }
                else if (aid == AidParticleCollision && h.Kind == HazardKind.Circle)
                {
                    Assert.Equal(3f, h.Param1, 1);
                    Assert.Equal(new Vector2(-4f, -172f), h.Origin);
                    Assert.Equal(3.0f, h.EndSec - nowSec, 2);
                    hasParticleCircle = true;
                }
            }

            Assert.Equal(2, royalFountCones);
            Assert.True(hasPhotonRect);
            Assert.True(hasResinCircle);
            Assert.True(hasParticleCircle);
            Assert.True(ContainsId(sink.KnownRaidwideActionIds, AidSelfDetonate));
            Assert.True(sink.PriorityTargets.Length >= 1);
            Assert.Equal(OidAlarum, sink.PriorityTargets[0].DataId);

            var finishEvents = new CombatEvent[]
            {
                new(CombatEventKind.CastFinished, OppressorEntityId, AidPhotonSpaser, 43_000L, 1, 11UL, TargetObjectId: OppressorEntityId),
                new(CombatEventKind.CastFinished, HelperEntityId, AidResinBomb, 43_000L, 2, 12UL, TargetObjectId: 0UL),
                new(CombatEventKind.CastFinished, AlarumEntityId, AidParticleCollision, 43_000L, 3, 13UL, TargetObjectId: AlarumEntityId),
                new(CombatEventKind.CastFinished, Oppressor05EntityId, AidSelfDetonate, 43_000L, 4, 14UL, TargetObjectId: Oppressor05EntityId)
            };
            Step(module, tracker, sink, 43_000L, ref frameIdx, new Vector2(-8f, -165f), new Vector2(5f, -165f), entities, finishEvents);

            for (var i = 0; i < sink.Hazards.Length; i++)
            {
                var aid = sink.HazardMeta[i].ActionId;
                Assert.NotEqual(AidPhotonSpaser, aid);
                Assert.NotEqual(AidResinBomb, aid);
                Assert.NotEqual(AidParticleCollision, aid);
            }
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void OppressorStage_PreyHeadmarker30_SpreadsForFullBarrageDurationAndClears()
    {
        using var loaded = LoadScript(out var tempDir);
        try
        {
            var script = Assert.IsAssignableFrom<MultiBossEncounterScript>(loaded.Script);
            var module = ActivateStage(script, OidOppressor, OppressorEntityId, new Vector2(0f, -165f), new Vector2(-8f, -165f));
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            var frameIdx = 1UL;

            var entities = new EntitySnapshot[]
            {
                MakeNpc(OppressorEntityId, OidOppressor, new Vector2(0f, -165f), targetObjectId: SelfPlayerId, hitboxRadius: 4.5f)
            };

            var allyMarked = new CombatEvent[]
            {
                new(CombatEventKind.Headmarker, OppressorEntityId, IconPrey, 50_000L, 1, 1UL, TargetObjectId: Ally1Id)
            };
            var startSec = Step(module, tracker, sink, 50_000L, ref frameIdx, new Vector2(-8f, -165f), new Vector2(8f, -170f), entities, allyMarked);

            var foundAllyCircle = false;
            for (var i = 0; i < sink.Hazards.Length; i++)
            {
                ref readonly var h = ref sink.Hazards[i];
                if (h.Kind == HazardKind.Circle && MathF.Abs(h.Param1 - 5f) < 0.01f)
                {
                    Assert.Equal(new Vector2(8f, -170f), h.Origin);
                    Assert.Equal(12.5f, h.EndSec - startSec, 1);
                    foundAllyCircle = true;
                }
            }
            Assert.True(foundAllyCircle);

            // Still active at +7.0s when 4378 barrage hits begin (generic sensor 5s would have expired).
            Step(module, tracker, sink, 57_000L, ref frameIdx, new Vector2(-8f, -165f), new Vector2(8f, -170f), entities, Array.Empty<CombatEvent>());
            Assert.True(sink.Hazards.Length >= 1);

            // Expired past 12.6s.
            Step(module, tracker, sink, 62_700L, ref frameIdx, new Vector2(-8f, -165f), new Vector2(8f, -170f), entities, Array.Empty<CombatEvent>());
            Assert.Equal(0, sink.Hazards.Length);

            // Self-targeted HM 30 emits PersonalDamage combat hint.
            var selfMarked = new CombatEvent[]
            {
                new(CombatEventKind.Headmarker, OppressorEntityId, IconPrey, 63_000L, 2, 2UL, TargetObjectId: SelfPlayerId)
            };
            Step(module, tracker, sink, 63_000L, ref frameIdx, new Vector2(-8f, -165f), new Vector2(8f, -170f), entities, selfMarked);
            Assert.NotNull(sink.NextPersonalDamageInSec);
            Assert.True(sink.NextPersonalDamageInSec!.Value > 10f);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }
}
