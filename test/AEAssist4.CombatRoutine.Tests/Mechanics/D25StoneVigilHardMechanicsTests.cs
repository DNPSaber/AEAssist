using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Mechanics;

/// <summary>
/// Offline regression tests for <c>d25stonevigilhard</c> (Stone Vigil Hard, Territory 365, CFC 25):
/// verifies all 3 boss arenas (zero Unbounded), explicit CN Lumina durations
/// (2294/2295/2297/2305/2313=3.0s, 2306=2.5s, 2310=2.2s, 2311/2314=3.5s),
/// SourceActor origins, manual Mitigation ownership (2300/2315), Cuca Fera Whipstream (2302/2303),
/// CannonballRicochet (2304) + Forbidden target suppression under Diamondback (529)/Invincibility (325),
/// scoped HeatBreath cleave (2312 on 0xBBF/0xBC0), strict isolation from normal d10stone_vigil (T1042),
/// and clean ResetRun teardown.
/// </summary>
public sealed class D25StoneVigilHardMechanicsTests
{
    private const uint TerritoryId = 365u;

    private const uint OidGorynich = 0xBB6u;
    private const uint OidVigilHeir = 0xBB7u;
    private const uint OidCucaFera = 0xBB8u;
    private const uint OidCucaAdd1 = 0xBB9u;
    private const uint OidCucaAdd2 = 0xBBAu;
    private const uint OidBertha = 0xC1Bu;
    private const uint OidGiruveganaus = 0xBBFu;
    private const uint OidGiruveganausClone = 0xBC0u;

    private const uint AidRake = 2293u;
    private const uint AidTheLionsBreath = 2294u;
    private const uint AidSwinge = 2295u;
    private const uint AidAgonyAoe = 2297u;

    private const uint AidHardStomp = 2299u;
    private const uint AidDiamondback = 2300u;
    private const uint AidWhipstream = 2302u;
    private const uint AidWhipstreamEnd = 2303u;
    private const uint AidCannonballRicochet = 2304u;
    private const uint AidElectricVelitation = 2305u;
    private const uint AidTailChase = 2306u;
    private const uint SidInvincibility = 325u;
    private const uint SidDiamondback = 529u;

    private const uint AidRipperClaw = 2310u;
    private const uint AidFireball = 2311u;
    private const uint AidHeatBreath = 2312u;
    private const uint AidTailSmash = 2313u;
    private const uint AidWildCharge = 2314u;
    private const uint AidBloodboil = 2315u;

    private static readonly Vector2 Boss1Center = new(-63f, 10f);
    private static readonly Vector2 Boss2Center = new(0.15f, -248.25f);
    private static readonly Vector2 Boss3Center = new(-128f, -56f);

    private const ulong SelfPlayerId = 0x1000_0001UL;
    private const ulong AllyPlayerId = 0x1000_0002UL;
    private const ulong BossEntityId = 0x4000_0100UL;
    private const ulong Add1EntityId = 0x4000_0101UL;
    private const ulong Add2EntityId = 0x4000_0102UL;
    private const ulong CannonEntityId = 0x4000_0110UL;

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
        tempDir = Path.Combine(Path.GetTempPath(), $"ae4_d25svh_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempDir);
        var scriptPath = Path.Combine(
            FindRepoRoot(), "data", "packs", "_official", "duties", "d25stonevigilhard", "scripts", "D25stonevigilhardEncounterScript.cs");
        var loaded = new EncounterScriptCompiler().CompileFromFiles([scriptPath], tempDir);
        Assert.True(loaded.Succeeded, $"d25stonevigilhard script compile failed: {loaded.ErrorSummary}");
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

    private static bool ContainsForbidden(ReadOnlySpan<PriorityTargetSpec> span, ulong entityId)
    {
        for (var i = 0; i < span.Length; i++)
        {
            if (span[i].EntityId == entityId)
                return true;
        }
        return false;
    }

    private static EntitySnapshot MakeNpc(
        ulong objectId,
        uint dataId,
        Vector2 posXZ,
        float hitboxRadius = 3f,
        byte? modelState = null,
        ulong? targetObjectId = null) => new(
        ObjectId: objectId,
        DataId: dataId,
        Category: CombatEntityCategory.Hostile,
        PositionYalms: new Vector3(posXZ.X, 0f, posXZ.Y),
        HitboxRadiusYalms: hitboxRadius,
        FacingRadians: 0f,
        IsMoving: false,
        IsCasting: false,
        CastActionId: null,
        CastRemainingMs: null,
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
        ObjectKind = EntityObjectKind.BattleNpc,
        ModelState = modelState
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

    private static void AssertNoNormalStoneVigilIds(ReadOnlySpan<uint> ownedActionIds)
    {
        foreach (var normalId in new[] { 902u, 903u, 1022u, 1023u, 1024u, 1025u, 1026u, 1027u, 28731u, 28732u, 29053u })
            Assert.False(ContainsId(ownedActionIds, normalId), $"Unexpected normal Stone Vigil ActionId {normalId}");
    }

    [Fact]
    public void Boss1_Gorynich_SourceActorDurations_TankBuster_AndNoNormalIds()
    {
        using var loaded = LoadScript(out var tempDir);
        try
        {
            var script = Assert.IsAssignableFrom<MultiBossEncounterScript>(loaded.Script);
            Assert.Equal(3, script.BossStageCount);

            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            var frameIdx = 1UL;
            var decoyLoc = new Vector3(400f, 0f, 400f);
            var addPos = Boss1Center + new Vector2(6f, 0f);

            var t0 = Step(script, tracker, sink, 10_000L, ref frameIdx, Boss1Center,
                new EntitySnapshot[]
                {
                    MakeNpc(BossEntityId, OidGorynich, Boss1Center, hitboxRadius: 5.3f),
                    MakeNpc(Add1EntityId, OidVigilHeir, addPos, hitboxRadius: 1f)
                },
                Array.Empty<StatusSnapshot>(),
                new CombatEvent[]
                {
                    new(CombatEventKind.CastStarted, BossEntityId, AidRake, 10_000L, 1, 1UL, TargetObjectId: AllyPlayerId),
                    new(CombatEventKind.CastStarted, BossEntityId, AidTheLionsBreath, 10_000L, 2, 2UL, TargetObjectId: BossEntityId) { EffectPositionYalms = decoyLoc },
                    new(CombatEventKind.CastStarted, BossEntityId, AidSwinge, 10_000L, 3, 3UL, TargetObjectId: BossEntityId) { EffectPositionYalms = decoyLoc },
                    new(CombatEventKind.CastStarted, Add1EntityId, AidAgonyAoe, 10_000L, 4, 4UL, TargetObjectId: Add1EntityId) { EffectPositionYalms = decoyLoc }
                });

            Assert.NotEqual(ArenaBoundsKind.Unbounded, sink.ArenaBounds.Kind);
            Assert.True(sink.ArenaBounds.ContainsRawPoint(Boss1Center));
            Assert.True(sink.HasLiveTankBusterTarget(AllyPlayerId, t0));
            AssertNoNormalStoneVigilIds(sink.EngineOwnedActionIds);

            var seen = 0;
            for (var i = 0; i < sink.Hazards.Length; i++)
            {
                ref readonly var h = ref sink.Hazards[i];
                var aid = sink.HazardMeta[i].ActionId;
                if (aid is AidTheLionsBreath or AidSwinge)
                {
                    Assert.Equal(Boss1Center.X, h.Origin.X, 2);
                    Assert.Equal(3.0f, h.EndSec - t0, 2);
                    seen++;
                }
                else if (aid == AidAgonyAoe)
                {
                    Assert.Equal(addPos.X, h.Origin.X, 2);
                    Assert.Equal(3.0f, h.EndSec - t0, 2);
                    seen++;
                }
            }
            Assert.Equal(3, seen);

            script.ResetRun();
            Assert.Null(script.ActiveBossModule);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void Boss2_CucaFera_Durations_MitigationOwnership_Whipstream_AndRicochet()
    {
        using var loaded = LoadScript(out var tempDir);
        try
        {
            var script = Assert.IsAssignableFrom<MultiBossEncounterScript>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            var frameIdx = 1UL;
            var decoyLoc = new Vector3(400f, 0f, -400f);
            var add1Pos = Boss2Center + new Vector2(5f, 0f);
            var add2Pos = Boss2Center + new Vector2(-5f, 0f);
            var cannonPos = Boss2Center + new Vector2(0f, 18f);

            var t0 = Step(script, tracker, sink, 20_000L, ref frameIdx, Boss2Center,
                new EntitySnapshot[]
                {
                    MakeNpc(BossEntityId, OidCucaFera, Boss2Center, hitboxRadius: 6.25f, modelState: 0),
                    MakeNpc(Add1EntityId, OidCucaAdd1, add1Pos, hitboxRadius: 1.76f),
                    MakeNpc(Add2EntityId, OidCucaAdd2, add2Pos, hitboxRadius: 1f),
                    MakeNpc(CannonEntityId, OidBertha, cannonPos, hitboxRadius: 0.5f)
                },
                Array.Empty<StatusSnapshot>(),
                new CombatEvent[]
                {
                    new(CombatEventKind.CastStarted, Add2EntityId, AidTailChase, 20_000L, 1, 1UL, TargetObjectId: Add2EntityId) { EffectPositionYalms = decoyLoc },
                    new(CombatEventKind.CastStarted, Add1EntityId, AidElectricVelitation, 20_000L, 2, 2UL, TargetObjectId: 0UL) { EffectPositionYalms = new Vector3(add1Pos.X, 0f, add1Pos.Y) },
                    new(CombatEventKind.CastStarted, BossEntityId, AidDiamondback, 20_000L, 3, 3UL, TargetObjectId: BossEntityId)
                });

            Assert.NotEqual(ArenaBoundsKind.Unbounded, sink.ArenaBounds.Kind);
            Assert.True(sink.ArenaBounds.ContainsRawPoint(Boss2Center));
            Assert.True(ContainsId(sink.EngineOwnedActionIds, AidDiamondback));
            Assert.True(ContainsId(sink.EngineOwnedActionIds, AidHardStomp));
            Assert.True(ContainsId(sink.EngineOwnedActionIds, AidWhipstream));
            Assert.True(ContainsId(sink.EngineOwnedActionIds, AidWhipstreamEnd));
            Assert.True(ContainsId(sink.EngineOwnedActionIds, AidCannonballRicochet));
            AssertNoNormalStoneVigilIds(sink.EngineOwnedActionIds);

            var seenTailChase = false;
            var seenElectric = false;
            for (var i = 0; i < sink.Hazards.Length; i++)
            {
                ref readonly var h = ref sink.Hazards[i];
                var aid = sink.HazardMeta[i].ActionId;
                if (aid == AidTailChase)
                {
                    Assert.Equal(add2Pos.X, h.Origin.X, 2);
                    Assert.Equal(2.5f, h.EndSec - t0, 2);
                    seenTailChase = true;
                }
                else if (aid == AidElectricVelitation)
                {
                    Assert.Equal(3.0f, h.EndSec - t0, 2);
                    seenElectric = true;
                }
            }
            Assert.True(seenTailChase);
            Assert.True(seenElectric);

            // ModelState 4 triggers Whipstream (r=8 around boss); Diamondback (529) triggers Ricochet (r=5 around cannon) + Forbidden boss target.
            Step(script, tracker, sink, 20_500L, ref frameIdx, Boss2Center,
                new EntitySnapshot[]
                {
                    MakeNpc(BossEntityId, OidCucaFera, Boss2Center, hitboxRadius: 6.25f, modelState: 4),
                    MakeNpc(CannonEntityId, OidBertha, cannonPos, hitboxRadius: 0.5f)
                },
                new StatusSnapshot[] { new(BossEntityId, SidDiamondback, BossEntityId, 10_000L, null) },
                Array.Empty<CombatEvent>());

            var seenWhip = false;
            var seenRicochet = false;
            for (var i = 0; i < sink.Hazards.Length; i++)
            {
                ref readonly var h = ref sink.Hazards[i];
                var aid = sink.HazardMeta[i].ActionId;
                if (aid == AidWhipstream)
                {
                    Assert.Equal(8f, h.Param1, 2);
                    seenWhip = true;
                }
                else if (aid == AidCannonballRicochet)
                {
                    Assert.Equal(cannonPos.X, h.Origin.X, 2);
                    Assert.Equal(5f, h.Param1, 2);
                    seenRicochet = true;
                }
            }
            Assert.True(seenWhip);
            Assert.True(seenRicochet);
            Assert.True(ContainsForbidden(sink.ForbiddenTargets, BossEntityId));

            // WhipstreamEnd (2303) and losing Diamondback clear both hazards and Forbidden target.
            Step(script, tracker, sink, 21_500L, ref frameIdx, Boss2Center,
                new EntitySnapshot[]
                {
                    MakeNpc(BossEntityId, OidCucaFera, Boss2Center, hitboxRadius: 6.25f, modelState: 4),
                    MakeNpc(CannonEntityId, OidBertha, cannonPos, hitboxRadius: 0.5f)
                },
                Array.Empty<StatusSnapshot>(),
                new CombatEvent[]
                {
                    new(CombatEventKind.ActionEffect, BossEntityId, AidWhipstreamEnd, 21_500L, 4, 4UL, TargetObjectId: BossEntityId)
                });
            for (var i = 0; i < sink.Hazards.Length; i++)
            {
                var aid = sink.HazardMeta[i].ActionId;
                Assert.NotEqual(AidWhipstream, aid);
                Assert.NotEqual(AidCannonballRicochet, aid);
            }
            Assert.False(ContainsForbidden(sink.ForbiddenTargets, BossEntityId));

            // Invincibility (325) also triggers Forbidden suppression and ricochet.
            Step(script, tracker, sink, 22_000L, ref frameIdx, Boss2Center,
                new EntitySnapshot[]
                {
                    MakeNpc(BossEntityId, OidCucaFera, Boss2Center, hitboxRadius: 6.25f, modelState: 0),
                    MakeNpc(CannonEntityId, OidBertha, cannonPos, hitboxRadius: 0.5f)
                },
                new StatusSnapshot[] { new(BossEntityId, SidInvincibility, BossEntityId, 5_000L, null) },
                Array.Empty<CombatEvent>());
            Assert.True(ContainsForbidden(sink.ForbiddenTargets, BossEntityId));

            script.ResetRun();
            Assert.Null(script.ActiveBossModule);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void Boss3_Giruveganaus_TightDurations_BloodboilOwnership_AndScopedHeatBreath()
    {
        using var loaded = LoadScript(out var tempDir);
        try
        {
            var script = Assert.IsAssignableFrom<MultiBossEncounterScript>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            var frameIdx = 1UL;
            var decoyLoc = new Vector3(400f, 0f, 400f);
            var clonePos = Boss3Center + new Vector2(10f, 0f);
            var fireballPos = Boss3Center + new Vector2(-5f, 5f);

            var t0 = Step(script, tracker, sink, 30_000L, ref frameIdx, Boss3Center,
                new EntitySnapshot[]
                {
                    MakeNpc(BossEntityId, OidGiruveganaus, Boss3Center, hitboxRadius: 3.4f, targetObjectId: AllyPlayerId),
                    MakeNpc(Add1EntityId, OidGiruveganausClone, clonePos, hitboxRadius: 3.4f, targetObjectId: AllyPlayerId)
                },
                Array.Empty<StatusSnapshot>(),
                new CombatEvent[]
                {
                    new(CombatEventKind.CastStarted, BossEntityId, AidRipperClaw, 30_000L, 1, 1UL, TargetObjectId: BossEntityId) { EffectPositionYalms = decoyLoc },
                    new(CombatEventKind.CastStarted, BossEntityId, AidTailSmash, 30_000L, 2, 2UL, TargetObjectId: BossEntityId) { EffectPositionYalms = decoyLoc },
                    new(CombatEventKind.CastStarted, BossEntityId, AidFireball, 30_000L, 3, 3UL, TargetObjectId: 0UL) { EffectPositionYalms = new Vector3(fireballPos.X, 0f, fireballPos.Y) },
                    new(CombatEventKind.CastStarted, BossEntityId, AidWildCharge, 30_000L, 4, 4UL, TargetObjectId: 0UL) { EffectPositionYalms = new Vector3(Boss3Center.X + 18f, 0f, Boss3Center.Y) },
                    new(CombatEventKind.CastStarted, BossEntityId, AidBloodboil, 30_000L, 5, 5UL, TargetObjectId: BossEntityId)
                });

            Assert.NotEqual(ArenaBoundsKind.Unbounded, sink.ArenaBounds.Kind);
            Assert.True(sink.ArenaBounds.ContainsRawPoint(Boss3Center));
            Assert.True(ContainsId(sink.EngineOwnedActionIds, AidBloodboil));
            AssertNoNormalStoneVigilIds(sink.EngineOwnedActionIds);

            var seenRipper = false;
            var seenTail = false;
            var seenFireball = false;
            var seenCharge = false;
            var heatBreathCount = 0;
            for (var i = 0; i < sink.Hazards.Length; i++)
            {
                ref readonly var h = ref sink.Hazards[i];
                var aid = sink.HazardMeta[i].ActionId;
                if (aid == AidRipperClaw)
                {
                    Assert.Equal(Boss3Center.X, h.Origin.X, 2);
                    Assert.Equal(2.2f, h.EndSec - t0, 2);
                    seenRipper = true;
                }
                else if (aid == AidTailSmash)
                {
                    Assert.Equal(Boss3Center.X, h.Origin.X, 2);
                    Assert.Equal(3.0f, h.EndSec - t0, 2);
                    seenTail = true;
                }
                else if (aid == AidFireball)
                {
                    Assert.Equal(fireballPos.X, h.Origin.X, 2);
                    Assert.Equal(3.5f, h.EndSec - t0, 2);
                    seenFireball = true;
                }
                else if (aid == AidWildCharge)
                {
                    Assert.Equal(3.5f, h.EndSec - t0, 2);
                    seenCharge = true;
                }
                else if (aid == AidHeatBreath)
                {
                    Assert.True(h.OwnerEntityId is BossEntityId or Add1EntityId);
                    heatBreathCount++;
                }
            }
            Assert.True(seenRipper);
            Assert.True(seenTail);
            Assert.True(seenFireball);
            Assert.True(seenCharge);
            Assert.Equal(2, heatBreathCount);

            script.ResetRun();
            Assert.Null(script.ActiveBossModule);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }
}
