using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Mechanics;

/// <summary>
/// Offline regression tests for <c>d27sastashahard</c> (Sastasha Hard, Territory 387, CFC 28):
/// verifies all 3 boss arenas (zero Unbounded, Kraken central pillar cutout), explicit Lumina durations
/// (1099/1299/3070=2.5s, 3069=3.0s), SourceActor origins (1099/1299/3069), scoped cleaves
/// (3064/3062 on Madison 0xCBB only, 3076 on KrakensArm 0xCC2 only), Karlabos hints (3055/3060/569),
/// strict isolation from normal Sastasha (d01sastasha, Territory 1036), and clean ResetRun teardown.
/// </summary>
public sealed class D27SastashaHardMechanicsTests
{
    private const uint TerritoryId = 387u;

    private const uint OidKarlabos = 0xCBAu;
    private const uint OidCaptainMadison = 0xCBBu;
    private const uint OidCaptainsGuard = 0xCBCu;
    private const uint OidCaptainsBoy = 0xCBDu;
    private const uint OidCaptainsLeech = 0xCBEu;
    private const uint OidCaptainsSlave = 0xCBFu;
    private const uint OidKraken = 0xCC0u;
    private const uint OidTentacle = 0xCC1u;
    private const uint OidKrakensArm = 0xCC2u;

    private const uint AidMarkOfDeath = 3055u;
    private const uint AidTailScrew = 3060u;
    private const uint SidSlime = 569u;

    private const uint AidWater = 971u;
    private const uint AidBloodstain = 1099u;
    private const uint AidRive = 1299u;
    private const uint AidHornswaggle = 3062u;
    private const uint AidKeelhaul = 3064u;

    private const uint AidInkJet = 3069u;
    private const uint AidInkBlot = 3070u;
    private const uint AidWallop = 3076u;

    private static readonly Vector2 Boss1Center = new(166f, -85f);
    private static readonly Vector2 Boss2Center = new(-103f, 136f);
    private static readonly Vector2 KrakenPillarCenter = new(-311.5f, 319.3f);
    private static readonly Vector2 KrakenDeckPoint = new(-300f, 319.3f);

    private const ulong SelfPlayerId = 0x1000_0001UL;
    private const ulong AllyPlayerId = 0x1000_0002UL;
    private const ulong BossEntityId = 0x4000_0100UL;
    private const ulong Add1EntityId = 0x4000_0101UL;
    private const ulong Add2EntityId = 0x4000_0102UL;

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
        tempDir = Path.Combine(Path.GetTempPath(), $"ae4_d27sas_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempDir);
        var scriptPath = Path.Combine(
            FindRepoRoot(), "data", "packs", "_official", "duties", "d27sastashahard", "scripts", "D27sastashahardEncounterScript.cs");
        var loaded = new EncounterScriptCompiler().CompileFromFiles([scriptPath], tempDir);
        Assert.True(loaded.Succeeded, $"d27sastashahard script compile failed: {loaded.ErrorSummary}");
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

    private static EntitySnapshot MakeNpc(
        ulong objectId,
        uint dataId,
        Vector2 posXZ,
        float hitboxRadius = 2f,
        ulong? targetObjectId = null,
        uint? castActionId = null,
        long? castRemainingMs = null) => new(
        ObjectId: objectId,
        DataId: dataId,
        Category: CombatEntityCategory.Hostile,
        PositionYalms: new Vector3(posXZ.X, 0f, posXZ.Y),
        HitboxRadiusYalms: hitboxRadius,
        FacingRadians: 0f,
        IsMoving: false,
        IsCasting: castActionId.HasValue,
        CastActionId: castActionId,
        CastRemainingMs: castRemainingMs,
        IsTargetable: true,
        IsHostile: true,
        IsDead: false,
        InCombat: true,
        CurrentHp: 50_000u,
        MaxHp: 50_000u,
        CurrentMp: 0u,
        MaxMp: 0u,
        CurrentTargetObjectId: targetObjectId ?? AllyPlayerId)
    {
        ObjectKind = EntityObjectKind.BattleNpc
    };

    private static float Step(
        MultiBossEncounterScript script,
        EncounterWorldTracker tracker,
        EncounterMechanicSink sink,
        long nowMs,
        ref ulong frameIdx,
        Vector2 playerXZ,
        EntitySnapshot[] entities,
        StatusSnapshot[] statuses,
        CombatEvent[] events)
    {
        var frame = new CombatFrame
        {
            Header = new CombatFrameHeader(nowMs, TerritoryId, frameIdx++),
            Player = new PlayerSnapshot(
                SelfPlayerId, JobId.Paladin, 50, new Vector3(playerXZ.X, 0f, playerXZ.Y),
                0f, 15_000u, 15_000u, 10_000u, 10_000u, false, false, null, null, false, true, BossEntityId)
            { Role = JobRole.Tank },
            Entities = entities,
            Party = new PartyMemberSnapshot[]
            {
                new(0, SelfPlayerId, JobId.Paladin, 50, 15_000u, 15_000u, 10_000u, 10_000u, false)
                { Role = JobRole.Tank, PositionYalms = new Vector3(playerXZ.X, 0f, playerXZ.Y) },
                new(1, AllyPlayerId, JobId.Warrior, 50, 15_000u, 15_000u, 10_000u, 10_000u, false)
                { Role = JobRole.Tank, PositionYalms = new Vector3(playerXZ.X + 2f, 0f, playerXZ.Y) }
            },
            Statuses = statuses,
            Events = new CombatEventBatch(Math.Max(0L, nowMs - 16L), nowMs, new EventLoss(EventLossKind.Complete, null), events)
        };
        var active = script.SyncActiveBoss(in frame);
        Assert.NotNull(active);
        var world = tracker.ProcessFrame(in frame, activeModule: active);
        sink.BeginFrame(world.NowSec);
        active.Update(in world);
        active.Emit(in world, sink);
        return world.NowSec;
    }

    private static void AssertNoNormalSastashaIds(ReadOnlySpan<uint> ownedActionIds)
    {
        foreach (var normalId in new[] { 351u, 556u, 1036u })
            Assert.False(ContainsId(ownedActionIds, normalId), $"Unexpected normal Sastasha ActionId {normalId}");
    }

    [Fact]
    public void Boss1_Karlabos_Arena_Hints_AndNoNormalIds()
    {
        using var loaded = LoadScript(out var tempDir);
        try
        {
            var script = Assert.IsAssignableFrom<MultiBossEncounterScript>(loaded.Script);
            Assert.Equal(3, script.BossStageCount);

            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            var frameIdx = 1UL;

            var t0 = Step(script, tracker, sink, 10_000L, ref frameIdx, Boss1Center,
                new EntitySnapshot[] { MakeNpc(BossEntityId, OidKarlabos, Boss1Center, hitboxRadius: 4f) },
                new StatusSnapshot[] { new(SelfPlayerId, SidSlime, BossEntityId, 10_000L, null) },
                new CombatEvent[]
                {
                    new(CombatEventKind.CastStarted, BossEntityId, AidMarkOfDeath, 10_000L, 1, 1UL, TargetObjectId: AllyPlayerId),
                    new(CombatEventKind.CastStarted, BossEntityId, AidTailScrew, 10_000L, 2, 2UL, TargetObjectId: AllyPlayerId)
                });

            Assert.NotEqual(ArenaBoundsKind.Unbounded, sink.ArenaBounds.Kind);
            Assert.True(sink.ArenaBounds.ContainsRawPoint(Boss1Center));
            Assert.True(ContainsId(sink.EngineOwnedActionIds, AidMarkOfDeath));
            Assert.True(ContainsId(sink.EngineOwnedActionIds, AidTailScrew));
            Assert.True(sink.HasLiveTankBusterTarget(AllyPlayerId, t0));
            AssertNoNormalSastashaIds(sink.EngineOwnedActionIds);

            script.ResetRun();
            Assert.Null(script.ActiveBossModule);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void Boss2_CaptainMadison_SourceActorDurations_AndScopedCleaves()
    {
        using var loaded = LoadScript(out var tempDir);
        try
        {
            var script = Assert.IsAssignableFrom<MultiBossEncounterScript>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            var frameIdx = 1UL;
            var decoyLoc = new Vector3(400f, 0f, 400f);
            var guardPos = Boss2Center + new Vector2(4f, 0f);
            var boyPos = Boss2Center + new Vector2(-4f, 0f);

            var t0 = Step(script, tracker, sink, 20_000L, ref frameIdx, Boss2Center,
                new EntitySnapshot[]
                {
                    MakeNpc(BossEntityId, OidCaptainMadison, Boss2Center, hitboxRadius: 2f, targetObjectId: AllyPlayerId),
                    MakeNpc(Add1EntityId, OidCaptainsGuard, guardPos, hitboxRadius: 0.5f, targetObjectId: AllyPlayerId),
                    MakeNpc(Add2EntityId, OidCaptainsBoy, boyPos, hitboxRadius: 0.5f, targetObjectId: AllyPlayerId)
                },
                Array.Empty<StatusSnapshot>(),
                new CombatEvent[]
                {
                    new(CombatEventKind.CastStarted, Add1EntityId, AidBloodstain, 20_000L, 1, 1UL, TargetObjectId: Add1EntityId) { EffectPositionYalms = decoyLoc },
                    new(CombatEventKind.CastStarted, Add2EntityId, AidRive, 20_000L, 2, 2UL, TargetObjectId: Add2EntityId) { EffectPositionYalms = decoyLoc },
                    new(CombatEventKind.CastStarted, Add1EntityId, AidWater, 20_000L, 3, 3UL, TargetObjectId: AllyPlayerId)
                });

            Assert.NotEqual(ArenaBoundsKind.Unbounded, sink.ArenaBounds.Kind);
            Assert.True(sink.ArenaBounds.ContainsRawPoint(Boss2Center));
            Assert.True(ContainsId(sink.EngineOwnedActionIds, AidWater));
            AssertNoNormalSastashaIds(sink.EngineOwnedActionIds);

            var seenBloodstain = false;
            var seenRive = false;
            var keelhaulCount = 0;
            var hornswaggleCount = 0;
            for (var i = 0; i < sink.Hazards.Length; i++)
            {
                ref readonly var h = ref sink.Hazards[i];
                var aid = sink.HazardMeta[i].ActionId;
                if (aid == AidBloodstain)
                {
                    Assert.Equal(guardPos.X, h.Origin.X, 2);
                    Assert.Equal(2.5f, h.EndSec - t0, 2);
                    seenBloodstain = true;
                }
                else if (aid == AidRive)
                {
                    Assert.Equal(boyPos.X, h.Origin.X, 2);
                    Assert.Equal(30.5f, h.Param1, 2);
                    Assert.Equal(1.0f, h.Param2, 2);
                    Assert.Equal(2.5f, h.EndSec - t0, 2);
                    seenRive = true;
                }
                else if (aid == AidKeelhaul)
                {
                    Assert.Equal(BossEntityId, h.OwnerEntityId);
                    keelhaulCount++;
                }
                else if (aid == AidHornswaggle)
                {
                    Assert.Equal(BossEntityId, h.OwnerEntityId);
                    hornswaggleCount++;
                }
            }
            Assert.True(seenBloodstain);
            Assert.True(seenRive);
            Assert.Equal(1, keelhaulCount);
            Assert.Equal(1, hornswaggleCount);

            // Finish cast AoEs and verify they clear while persistent boss-scoped cleaves remain.
            Step(script, tracker, sink, 23_000L, ref frameIdx, Boss2Center,
                new EntitySnapshot[]
                {
                    MakeNpc(BossEntityId, OidCaptainMadison, Boss2Center, hitboxRadius: 2f, targetObjectId: AllyPlayerId),
                    MakeNpc(Add1EntityId, OidCaptainsGuard, guardPos, hitboxRadius: 0.5f, targetObjectId: AllyPlayerId),
                    MakeNpc(Add2EntityId, OidCaptainsBoy, boyPos, hitboxRadius: 0.5f, targetObjectId: AllyPlayerId)
                },
                Array.Empty<StatusSnapshot>(),
                new CombatEvent[]
                {
                    new(CombatEventKind.CastFinished, Add1EntityId, AidBloodstain, 23_000L, 4, 4UL, TargetObjectId: Add1EntityId),
                    new(CombatEventKind.CastFinished, Add2EntityId, AidRive, 23_000L, 5, 5UL, TargetObjectId: Add2EntityId)
                });
            for (var i = 0; i < sink.Hazards.Length; i++)
            {
                var aid = sink.HazardMeta[i].ActionId;
                Assert.NotEqual(AidBloodstain, aid);
                Assert.NotEqual(AidRive, aid);
            }

            script.ResetRun();
            Assert.Null(script.ActiveBossModule);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void Boss3_Kraken_PillarCutout_InkJetSourceActor_AndWallopScopedToArm()
    {
        using var loaded = LoadScript(out var tempDir);
        try
        {
            var script = Assert.IsAssignableFrom<MultiBossEncounterScript>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            var frameIdx = 1UL;
            var decoyLoc = new Vector3(400f, 0f, -400f);
            var inkBlotLoc = new Vector2(-302f, 325f);
            var armPos = new Vector2(-300f, 310f);
            var tentaclePos = new Vector2(-325f, 315f);

            var t0 = Step(script, tracker, sink, 30_000L, ref frameIdx, KrakenDeckPoint,
                new EntitySnapshot[]
                {
                    MakeNpc(BossEntityId, OidKraken, KrakenPillarCenter, hitboxRadius: 18f, targetObjectId: AllyPlayerId),
                    MakeNpc(Add1EntityId, OidKrakensArm, armPos, hitboxRadius: 7.2f, targetObjectId: AllyPlayerId),
                    MakeNpc(Add2EntityId, OidTentacle, tentaclePos, hitboxRadius: 7.5f, targetObjectId: AllyPlayerId)
                },
                Array.Empty<StatusSnapshot>(),
                new CombatEvent[]
                {
                    new(CombatEventKind.CastStarted, BossEntityId, AidInkBlot, 30_000L, 1, 1UL, TargetObjectId: 0UL) { EffectPositionYalms = new Vector3(inkBlotLoc.X, 0f, inkBlotLoc.Y) },
                    new(CombatEventKind.CastStarted, BossEntityId, AidInkJet, 30_000L, 2, 2UL, TargetObjectId: BossEntityId) { EffectPositionYalms = decoyLoc }
                });

            Assert.NotEqual(ArenaBoundsKind.Unbounded, sink.ArenaBounds.Kind);
            Assert.False(sink.ArenaBounds.ContainsRawPoint(KrakenPillarCenter));
            Assert.True(sink.ArenaBounds.ContainsRawPoint(KrakenDeckPoint));
            AssertNoNormalSastashaIds(sink.EngineOwnedActionIds);

            var seenInkBlot = false;
            var seenInkJet = false;
            var wallopCount = 0;
            for (var i = 0; i < sink.Hazards.Length; i++)
            {
                ref readonly var h = ref sink.Hazards[i];
                var aid = sink.HazardMeta[i].ActionId;
                if (aid == AidInkBlot)
                {
                    Assert.Equal(inkBlotLoc.X, h.Origin.X, 2);
                    Assert.Equal(2.5f, h.EndSec - t0, 2);
                    seenInkBlot = true;
                }
                else if (aid == AidInkJet)
                {
                    Assert.Equal(KrakenPillarCenter.X, h.Origin.X, 2);
                    Assert.Equal(34f, h.Param1, 2);
                    Assert.Equal(3.0f, h.EndSec - t0, 2);
                    seenInkJet = true;
                }
                else if (aid == AidWallop)
                {
                    Assert.Equal(Add1EntityId, h.OwnerEntityId);
                    Assert.Equal(27.2f, h.Param1, 2);
                    Assert.Equal(4f, h.Param2, 2);
                    wallopCount++;
                }
            }
            Assert.True(seenInkBlot);
            Assert.True(seenInkJet);
            Assert.Equal(1, wallopCount);

            // ResetRun clears active cast hazards cleanly.
            script.ResetRun();
            Assert.Null(script.ActiveBossModule);
            Step(script, tracker, sink, 31_000L, ref frameIdx, KrakenDeckPoint,
                new EntitySnapshot[]
                {
                    MakeNpc(BossEntityId, OidKraken, KrakenPillarCenter, hitboxRadius: 18f, targetObjectId: AllyPlayerId)
                },
                Array.Empty<StatusSnapshot>(),
                Array.Empty<CombatEvent>());
            for (var i = 0; i < sink.Hazards.Length; i++)
            {
                var aid = sink.HazardMeta[i].ActionId;
                Assert.NotEqual(AidInkBlot, aid);
                Assert.NotEqual(AidInkJet, aid);
            }
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }
}
