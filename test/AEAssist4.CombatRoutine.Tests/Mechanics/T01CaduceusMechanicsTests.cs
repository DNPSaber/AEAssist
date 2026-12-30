using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Mechanics;

/// <summary>
/// Offline regression tests for The Binding Coil of Bahamut - Turn 1 (t01caduceus, Territory 241, CFC 93):
/// verifies both boss arenas (ADS and Caduceus), explicit CN Lumina SimpleAoeComponent durations and
/// SourceActor origins (1378=1.0s, 1450=2.2s, 1448=2.5s, 1209=2.0s), Interrupt hint ownership (1447),
/// HoodSwing cleave scoping to Caduceus OID 0x7D7u (1208), Steel Scales status hint (349) without bogus
/// ActionId registration, and clean ResetRun teardown.
/// </summary>
public sealed class T01CaduceusMechanicsTests
{
    private const uint TerritoryId = 241u;
    private const uint OidAds = 0x887u;
    private const uint OidCaduceus = 0x7D7u;
    private const uint OidSlime = 0x7D8u;

    private const uint AidVacuumWave = 1220u;
    private const uint AidGravityCannon = 1378u;
    private const uint AidPiercingLaser = 1450u;
    private const uint AidRepellingCannons = 1448u;
    private const uint AidHighVoltage = 1447u;

    private const uint AidHoodSwing = 1208u;
    private const uint AidWhipBack = 1209u;
    private const uint AidSyrup = 1210u;
    private const uint AidRegurgitate = 1214u;
    private const uint SidSteelScales = 349u;

    private const ulong SelfPlayerId = 0x1000_0001UL;
    private const ulong AllyPlayerId = 0x1000_0002UL;
    private const ulong AdsEntityId = 0x4000_0100UL;
    private const ulong BossEntityId = 0x4000_0200UL;
    private const ulong SlimeEntityId = 0x4000_0201UL;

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
        tempCacheDir = Path.Combine(Path.GetTempPath(), $"ae4_t01caduceus_test_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempCacheDir);
        var scriptPath = Path.Combine(
            FindRepoRoot(), "data", "packs", "_official", "duties", "t01caduceus", "scripts", "T01caduceusEncounterScript.cs");
        var loaded = new EncounterScriptCompiler().CompileFromFiles([scriptPath], tempCacheDir);
        Assert.True(loaded.Succeeded, $"t01caduceus script compile failed: {loaded.ErrorSummary}");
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

    private static int FindHazardByAction(EncounterMechanicSink sink, uint actionId)
    {
        for (var i = 0; i < sink.HazardMeta.Length; i++)
        {
            if (sink.HazardMeta[i].ActionId == actionId)
                return i;
        }
        return -1;
    }

    private static PlayerSnapshot MakePlayer(Vector2 posXZ, ulong targetId) => new(
        ObjectId: SelfPlayerId,
        JobId: JobId.Bard,
        Level: 50,
        PositionYalms: new Vector3(posXZ.X, 0f, posXZ.Y),
        FacingRadians: 0f,
        CurrentHp: 6_000u,
        MaxHp: 6_000u,
        CurrentMp: 10_000u,
        MaxMp: 10_000u,
        IsMoving: false,
        IsCasting: false,
        CastActionId: null,
        CastRemainingMs: null,
        IsDead: false,
        InCombat: true,
        CurrentTargetObjectId: targetId)
    {
        Role = JobRole.RangedDps
    };

    private static EntitySnapshot MakeEntity(
        ulong objectId,
        uint dataId,
        Vector3 pos,
        CombatEntityCategory category = CombatEntityCategory.Hostile,
        bool isTargetable = true,
        bool isHostile = true,
        float hitboxRadius = 3f,
        bool isCasting = false,
        uint castActionId = 0u,
        long castRemainingMs = 0L,
        long castTotalMs = 0L,
        ulong? targetObjectId = null) => new(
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
        CurrentHp: 200_000u,
        MaxHp: 200_000u,
        CurrentMp: 0u,
        MaxMp: 0u,
        CurrentTargetObjectId: targetObjectId)
    {
        ObjectKind = category == CombatEntityCategory.PartyMember ? EntityObjectKind.Player : EntityObjectKind.BattleNpc,
        CastTotalMs = isCasting ? castTotalMs : null
    };

    private static float Step(
        MultiBossEncounterScript script,
        EncounterWorldTracker tracker,
        EncounterMechanicSink sink,
        long nowMs,
        ref ulong frameIdx,
        Vector2 playerXZ,
        ulong targetId,
        EntitySnapshot[] entities,
        CombatEvent[] events,
        StatusSnapshot[]? statuses = null)
    {
        var frame = new CombatFrame
        {
            Header = new CombatFrameHeader(nowMs, TerritoryId, frameIdx++),
            Player = MakePlayer(playerXZ, targetId),
            Entities = entities,
            Party = new PartyMemberSnapshot[]
            {
                new(0, SelfPlayerId, JobId.Bard, 50, 6_000u, 6_000u, 10_000u, 10_000u, false)
                {
                    Role = JobRole.RangedDps,
                    PositionYalms = new Vector3(playerXZ.X, 0f, playerXZ.Y)
                },
                new(1, AllyPlayerId, JobId.Paladin, 50, 9_000u, 9_000u, 10_000u, 10_000u, false)
                {
                    Role = JobRole.Tank,
                    PositionYalms = new Vector3(playerXZ.X + 8f, 0f, playerXZ.Y)
                }
            },
            Statuses = statuses ?? Array.Empty<StatusSnapshot>(),
            Events = new CombatEventBatch(Math.Max(0L, nowMs - 16L), nowMs, new EventLoss(EventLossKind.Complete, null), events)
        };
        var active = script.SyncActiveBoss(in frame);
        var world = tracker.ProcessFrame(in frame, activeModule: active);
        sink.BeginFrame(world.NowSec);
        if (active is not null)
        {
            active.Update(in world);
            active.Emit(in world, sink);
        }
        return world.NowSec;
    }

    [Fact]
    public void Boss1_Ads_ExplicitDurationsSourceActorAndInterruptOwnership()
    {
        using var loaded = LoadScript(out var tempDir);
        try
        {
            var script = Assert.IsAssignableFrom<MultiBossEncounterScript>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            var frameIdx = 1UL;

            var adsPos = new Vector3(-3f, 0f, 20f);
            var decoyCastLoc = new Vector3(-12f, 0f, 40f);
            EntitySnapshot[] entities = [MakeEntity(AdsEntityId, OidAds, adsPos)];

            var t0 = Step(script, tracker, sink, 10_000L, ref frameIdx, new Vector2(-3f, 30f), AdsEntityId, entities,
            [
                new CombatEvent(CombatEventKind.CastStarted, AdsEntityId, AidGravityCannon, 10_000L, (ushort)1, 1UL) { EffectPositionYalms = decoyCastLoc },
                new CombatEvent(CombatEventKind.CastStarted, AdsEntityId, AidPiercingLaser, 10_000L, (ushort)2, 2UL) { EffectPositionYalms = decoyCastLoc },
                new CombatEvent(CombatEventKind.CastStarted, AdsEntityId, AidRepellingCannons, 10_000L, (ushort)3, 3UL) { EffectPositionYalms = decoyCastLoc }
            ]);

            var owned = sink.EngineOwnedActionIds;
            Assert.True(ContainsId(owned, AidVacuumWave));
            Assert.True(ContainsId(owned, AidGravityCannon));
            Assert.True(ContainsId(owned, AidPiercingLaser));
            Assert.True(ContainsId(owned, AidRepellingCannons));
            Assert.True(ContainsId(owned, AidHighVoltage));

            var gravIdx = FindHazardByAction(sink, AidGravityCannon);
            var laserIdx = FindHazardByAction(sink, AidPiercingLaser);
            var repelIdx = FindHazardByAction(sink, AidRepellingCannons);
            Assert.True(gravIdx >= 0 && laserIdx >= 0 && repelIdx >= 0);

            Assert.Equal(new Vector2(adsPos.X, adsPos.Z), sink.Hazards[gravIdx].Origin);
            Assert.InRange(sink.Hazards[gravIdx].EndSec - t0, 0.8f, 1.2f);
            Assert.Equal(new Vector2(adsPos.X, adsPos.Z), sink.Hazards[laserIdx].Origin);
            Assert.InRange(sink.Hazards[laserIdx].EndSec - t0, 2.0f, 2.4f);
            Assert.Equal(new Vector2(adsPos.X, adsPos.Z), sink.Hazards[repelIdx].Origin);
            Assert.InRange(sink.Hazards[repelIdx].EndSec - t0, 2.3f, 2.7f);

            // ResetRun clears active hazards cleanly.
            script.ActiveBossModule?.ResetRun();
            Step(script, tracker, sink, 10_100L, ref frameIdx, new Vector2(-3f, 30f), AdsEntityId, entities, Array.Empty<CombatEvent>());
            Assert.Equal(0, sink.Hazards.Length);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void Boss2_Caduceus_WhipBackDurationScopedCleaveAndSteelScalesHint()
    {
        using var loaded = LoadScript(out var tempDir);
        try
        {
            var script = Assert.IsAssignableFrom<MultiBossEncounterScript>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            var frameIdx = 1UL;

            var bossPos = new Vector3(-20f, 0f, -400f);
            var slimePos = new Vector3(-35f, 0f, -412f);
            var allyPos = new Vector3(-12f, 0f, -400f);
            var decoyCastLoc = new Vector3(-5f, 0f, -420f);
            EntitySnapshot[] entities =
            [
                MakeEntity(BossEntityId, OidCaduceus, bossPos, hitboxRadius: 4f, targetObjectId: AllyPlayerId),
                MakeEntity(SlimeEntityId, OidSlime, slimePos, hitboxRadius: 2f, targetObjectId: AllyPlayerId),
                MakeEntity(AllyPlayerId, 0u, allyPos, CombatEntityCategory.PartyMember, isTargetable: true, isHostile: false, hitboxRadius: 0.5f)
            ];

            var t0 = Step(script, tracker, sink, 50_000L, ref frameIdx, new Vector2(-28f, -400f), BossEntityId, entities,
            [
                new CombatEvent(CombatEventKind.CastStarted, BossEntityId, AidWhipBack, 50_000L, (ushort)1, 1UL) { EffectPositionYalms = decoyCastLoc },
                new CombatEvent(CombatEventKind.CastStarted, BossEntityId, AidHoodSwing, 50_000L, (ushort)2, 2UL, TargetObjectId: AllyPlayerId),
                new CombatEvent(CombatEventKind.CastStarted, SlimeEntityId, AidHoodSwing, 50_000L, (ushort)3, 3UL, TargetObjectId: AllyPlayerId)
            ],
            statuses:
            [
                new StatusSnapshot(BossEntityId, SidSteelScales, BossEntityId, 10_000L, 1)
            ]);

            var owned = sink.EngineOwnedActionIds;
            Assert.True(ContainsId(owned, AidRegurgitate));
            Assert.True(ContainsId(owned, AidSyrup));
            Assert.True(ContainsId(owned, AidWhipBack));
            Assert.True(ContainsId(owned, AidHoodSwing));
            // Steel Scales (349) is a status ID and must NOT be registered as an owned ActionId.
            Assert.False(ContainsId(owned, SidSteelScales));

            var whipIdx = FindHazardByAction(sink, AidWhipBack);
            Assert.True(whipIdx >= 0);
            Assert.Equal(HazardKind.Cone, sink.Hazards[whipIdx].Kind);
            Assert.Equal(new Vector2(bossPos.X, bossPos.Z), sink.Hazards[whipIdx].Origin);
            Assert.InRange(sink.Hazards[whipIdx].EndSec - t0, 1.8f, 2.2f);

            // HoodSwing (1208) cleave must emit for Caduceus (0x7D7u) and ignore Slime (0x7D8u).
            var bossCleaveCount = 0;
            var slimeCleaveCount = 0;
            for (var i = 0; i < sink.HazardMeta.Length; i++)
            {
                if (sink.HazardMeta[i].ActionId != AidHoodSwing)
                    continue;
                if (sink.Hazards[i].OwnerEntityId == BossEntityId)
                    bossCleaveCount++;
                else if (sink.Hazards[i].OwnerEntityId == SlimeEntityId)
                    slimeCleaveCount++;
            }
            Assert.Equal(1, bossCleaveCount);
            Assert.Equal(0, slimeCleaveCount);

            // Steel Scales emits a Mitigation hint (TriggerAtSec = nowSec + 1f) without claiming status 349 as an ActionId.
            Assert.NotNull(sink.NextMitigationInSec);
            Assert.InRange(sink.NextMitigationInSec!.Value, 0.5f, 1.5f);

            script.ActiveBossModule?.ResetRun();
            Step(script, tracker, sink, 50_100L, ref frameIdx, new Vector2(-28f, -400f), BossEntityId, entities, Array.Empty<CombatEvent>());
            Assert.Equal(0, sink.Hazards.Length);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }
}
