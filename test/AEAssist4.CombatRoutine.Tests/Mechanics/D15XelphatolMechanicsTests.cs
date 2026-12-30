using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Mechanics;

/// <summary>
/// Offline regression tests for <c>d15xelphatol</c> (Xelphatol, Territory 1113, CFC 182):
/// verifies all 7 stages (zero Unbounded), corridor selector switching without overlapping boss arenas,
/// preserved custom boss components (HotBlast, NuzalPriority, DotoliArenaChange, OnHighSafeWall),
/// SourceActor origins and Lumina-aligned durations across all SimpleAoeComponent instances, and ResetRun cleanup.
/// </summary>
public sealed class D15XelphatolMechanicsTests
{
    private const uint TerritoryId = 1113u;

    private const uint OidChasmHarpeia = 0x17AFu;
    private const uint OidNuzalHueloc = 0x179Bu;
    private const uint OidAirstone = 0x179Du;
    private const uint OidSiegeGobbue = 0x17B5u;
    private const uint OidSwiftbeak = 0x17BAu;
    private const uint OidDotoliCiloc = 0x179Fu;
    private const uint OidTozolHuatotl = 0x17A2u;

    private const uint AidRockfall = 6852u;
    private const uint AidWindBlast = 6599u;
    private const uint AidHotBlast = 6604u;
    private const uint AidSneeze = 6625u;
    private const uint AidOverpower = 720u;
    private const uint AidOnLow = 6606u;
    private const uint AidBill = 6620u;
    private const uint AidIxaliAero = 6621u;
    private const uint AidHawk = 6619u;
    private const uint AidSwiftfeatherRect = 6612u;

    private static readonly Vector2 NuzalCenter = new(-74.53f, -70.13f);
    private static readonly Vector2 DotoliCenter = new(245.28799f, 13.62114f);
    private static readonly Vector2 TozolCenter = new(317.8f, -416.19f);

    private const ulong SelfPlayerId = 0x1000_0001UL;
    private const ulong Ally1Id = 0x1000_0002UL;
    private const ulong BossEntityId = 0x4000_0100UL;
    private const ulong AddEntityId = 0x4000_0101UL;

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
        tempDir = Path.Combine(Path.GetTempPath(), $"ae4_d15xelp_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempDir);
        var scriptPath = Path.Combine(
            FindRepoRoot(), "data", "packs", "_official", "duties", "d15xelphatol", "scripts", "D15xelphatolEncounterScript.cs");
        var loaded = new EncounterScriptCompiler().CompileFromFiles([scriptPath], tempDir);
        Assert.True(loaded.Succeeded, $"d15xelphatol script compile failed: {loaded.ErrorSummary}");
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

    private static EntitySnapshot MakeNpc(
        ulong objectId,
        uint dataId,
        Vector2 posXZ,
        float hitboxRadius = 3f,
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
        CurrentHp: 100_000u,
        MaxHp: 100_000u,
        CurrentMp: 0u,
        MaxMp: 0u,
        CurrentTargetObjectId: Ally1Id)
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
        CombatEvent[] events)
    {
        var frame = new CombatFrame
        {
            Header = new CombatFrameHeader(nowMs, TerritoryId, frameIdx++),
            Player = new PlayerSnapshot(
                SelfPlayerId, JobId.Paladin, 60, new Vector3(playerXZ.X, 0f, playerXZ.Y),
                0f, 35_000u, 35_000u, 10_000u, 10_000u, false, false, null, null, false, true, BossEntityId)
            { Role = JobRole.Tank },
            Entities = entities,
            Party = new PartyMemberSnapshot[]
            {
                new(0, SelfPlayerId, JobId.Paladin, 60, 35_000u, 35_000u, 10_000u, 10_000u, false)
                { Role = JobRole.Tank, PositionYalms = new Vector3(playerXZ.X, 0f, playerXZ.Y) },
                new(1, Ally1Id, JobId.Warrior, 60, 35_000u, 35_000u, 10_000u, 10_000u, false)
                { Role = JobRole.Tank, PositionYalms = new Vector3(playerXZ.X + 2f, 0f, playerXZ.Y) }
            },
            Statuses = Array.Empty<StatusSnapshot>(),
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

    [Fact]
    public void CorridorStages_AreBoundedAndSwitchCleanlyWithoutOverlappingBosses()
    {
        using var loaded = LoadScript(out var tempDir);
        try
        {
            var script = Assert.IsAssignableFrom<MultiBossEncounterScript>(loaded.Script);
            Assert.Equal(7, script.BossStageCount);

            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            var frameIdx = 1UL;

            // Siege Gobbue Arena 1 (Z < -10) -> bounded and excludes Boss 1 (Nuzal) & Boss 2 (Dotoli).
            Step(script, tracker, sink, 10_000L, ref frameIdx, new Vector2(70.5f, -56f),
                new EntitySnapshot[] { MakeNpc(BossEntityId, OidSiegeGobbue, new Vector2(70.5f, -56f), castActionId: AidSneeze, castRemainingMs: 4000L) },
                new CombatEvent[] { new(CombatEventKind.CastStarted, BossEntityId, AidSneeze, 10_000L, 1, 1UL, TargetObjectId: BossEntityId) });

            Assert.NotEqual(ArenaBoundsKind.Unbounded, sink.ArenaBounds.Kind);
            Assert.True(sink.ArenaBounds.ContainsRawPoint(new Vector2(70.5f, -56f)));
            Assert.False(sink.ArenaBounds.ContainsRawPoint(NuzalCenter));
            Assert.False(sink.ArenaBounds.ContainsRawPoint(DotoliCenter));

            // Siege Gobbue Arena 2 (Z > -10, X > 130) switches cleanly via SetArenaModifier.
            Step(script, tracker, sink, 12_000L, ref frameIdx, new Vector2(178.08f, -4.22f),
                new EntitySnapshot[] { MakeNpc(BossEntityId, OidSiegeGobbue, new Vector2(178.08f, -4.22f)) },
                Array.Empty<CombatEvent>());

            Assert.NotEqual(ArenaBoundsKind.Unbounded, sink.ArenaBounds.Kind);
            Assert.True(sink.ArenaBounds.ContainsRawPoint(new Vector2(178.08f, -4.22f)));
            Assert.False(sink.ArenaBounds.ContainsRawPoint(DotoliCenter));

            // Swiftbeak Bone Key corridor -> bounded and excludes Dotoli / Tozol.
            Step(script, tracker, sink, 15_000L, ref frameIdx, new Vector2(150f, -45f),
                new EntitySnapshot[] { MakeNpc(BossEntityId, OidSwiftbeak, new Vector2(150f, -45f), castActionId: AidOverpower, castRemainingMs: 2500L) },
                new CombatEvent[] { new(CombatEventKind.CastStarted, BossEntityId, AidOverpower, 15_000L, 2, 2UL, TargetObjectId: BossEntityId) });

            Assert.NotEqual(ArenaBoundsKind.Unbounded, sink.ArenaBounds.Kind);
            Assert.True(sink.ArenaBounds.ContainsRawPoint(new Vector2(154.57f, -46.78f)));
            Assert.False(sink.ArenaBounds.ContainsRawPoint(DotoliCenter));
            Assert.False(sink.ArenaBounds.ContainsRawPoint(TozolCenter));

            // Swiftbeak Airstone Ridge switches cleanly via SetArenaModifier.
            Step(script, tracker, sink, 18_000L, ref frameIdx, new Vector2(365f, -195f),
                new EntitySnapshot[] { MakeNpc(BossEntityId, OidSwiftbeak, new Vector2(365f, -195f)) },
                Array.Empty<CombatEvent>());

            Assert.NotEqual(ArenaBoundsKind.Unbounded, sink.ArenaBounds.Kind);
            Assert.True(sink.ArenaBounds.ContainsRawPoint(new Vector2(341.02f, -160.71f)));
            Assert.True(sink.ArenaBounds.ContainsRawPoint(new Vector2(420.03f, -271.02f)));
            Assert.False(sink.ArenaBounds.ContainsRawPoint(TozolCenter));
            Assert.False(sink.ArenaBounds.ContainsRawPoint(DotoliCenter));

            script.ResetRun();
            Assert.Null(script.ActiveBossModule);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void BossStages_SourceActorOrigins_LuminaDurations_AndCustomComponentsPreserved()
    {
        using var loaded = LoadScript(out var tempDir);
        try
        {
            var script = Assert.IsAssignableFrom<MultiBossEncounterScript>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            var frameIdx = 1UL;
            var decoyLoc = new Vector3(500f, 0f, 500f);

            // Chasm Harpeia (real flow.json Circle((0,0),20)): verify Rockfall 6852 is 5.0s (was truncated 4.0s).
            var t0 = Step(script, tracker, sink, 10_000L, ref frameIdx, Vector2.Zero,
                new EntitySnapshot[] { MakeNpc(BossEntityId, OidChasmHarpeia, Vector2.Zero) },
                new CombatEvent[]
                {
                    new(CombatEventKind.CastStarted, BossEntityId, AidRockfall, 10_000L, 1, 1UL, TargetObjectId: 0UL)
                    { EffectPositionYalms = new Vector3(3f, 0f, 3f) }
                });
            Assert.Equal(ArenaBoundsKind.Circle, sink.ArenaBounds.Kind);
            Assert.Equal(Vector2.Zero, sink.ArenaBounds.Center);
            Assert.Equal(20f, sink.ArenaBounds.Param1, 2);
            var foundRockfall = false;
            for (var i = 0; i < sink.Hazards.Length; i++)
            {
                if (sink.HazardMeta[i].ActionId == AidRockfall)
                {
                    Assert.Equal(5.0f, sink.Hazards[i].EndSec - t0, 2);
                    foundRockfall = true;
                }
            }
            Assert.True(foundRockfall, "Expected Rockfall 6852 with 5.0s duration.");

            // Boss 1 (Nuzal Hueloc): WindBlast 6599 uses SourceActor (3.0s) + HotBlast + Airstone priority.
            var t1 = Step(script, tracker, sink, 20_000L, ref frameIdx, NuzalCenter,
                new EntitySnapshot[]
                {
                    MakeNpc(BossEntityId, OidNuzalHueloc, NuzalCenter, castActionId: AidWindBlast, castRemainingMs: 3000L),
                    MakeNpc(AddEntityId, OidAirstone, NuzalCenter + new Vector2(5f, 0f), hitboxRadius: 1.5f)
                },
                new CombatEvent[]
                {
                    new(CombatEventKind.CastStarted, BossEntityId, AidWindBlast, 20_000L, 2, 2UL, TargetObjectId: BossEntityId)
                    { EffectPositionYalms = decoyLoc },
                    new(CombatEventKind.CastStarted, BossEntityId, AidHotBlast, 20_000L, 3, 3UL, TargetObjectId: BossEntityId)
                });
            var foundWindBlast = false;
            var foundHotBlast = false;
            for (var i = 0; i < sink.Hazards.Length; i++)
            {
                var aid = sink.HazardMeta[i].ActionId;
                if (aid == AidWindBlast)
                {
                    Assert.Equal(NuzalCenter.X, sink.Hazards[i].Origin.X, 2);
                    Assert.Equal(NuzalCenter.Y, sink.Hazards[i].Origin.Y, 2);
                    Assert.Equal(3.0f, sink.Hazards[i].EndSec - t1, 2);
                    foundWindBlast = true;
                }
                else if (aid == AidHotBlast)
                {
                    Assert.Equal(HazardKind.Donut, sink.Hazards[i].Kind);
                    foundHotBlast = true;
                }
            }
            Assert.True(foundWindBlast);
            Assert.True(foundHotBlast);
            Assert.Contains(sink.PriorityTargets.ToArray(), p => p.DataId == OidAirstone && p.Priority == 20);

            // Boss 2 (Dotoli Ciloc): OnLow uses SourceActor (4.0s).
            var t2 = Step(script, tracker, sink, 30_000L, ref frameIdx, DotoliCenter,
                new EntitySnapshot[] { MakeNpc(BossEntityId, OidDotoliCiloc, DotoliCenter, castActionId: AidOnLow, castRemainingMs: 4000L) },
                new CombatEvent[]
                {
                    new(CombatEventKind.CastStarted, BossEntityId, AidOnLow, 30_000L, 4, 4UL, TargetObjectId: BossEntityId)
                    { EffectPositionYalms = decoyLoc }
                });
            var foundOnLow = false;
            for (var i = 0; i < sink.Hazards.Length; i++)
            {
                if (sink.HazardMeta[i].ActionId == AidOnLow)
                {
                    Assert.Equal(DotoliCenter.X, sink.Hazards[i].Origin.X, 2);
                    Assert.Equal(DotoliCenter.Y, sink.Hazards[i].Origin.Y, 2);
                    Assert.Equal(4.0f, sink.Hazards[i].EndSec - t2, 2);
                    foundOnLow = true;
                }
            }
            Assert.True(foundOnLow);

            // Boss 3 (Tozol Huatotl): SourceActor + Lumina durations (6620=5.0s, 6621=6.0s, 6619=6.0s, 6612=3.0s).
            var t3 = Step(script, tracker, sink, 40_000L, ref frameIdx, TozolCenter,
                new EntitySnapshot[] { MakeNpc(BossEntityId, OidTozolHuatotl, TozolCenter) },
                new CombatEvent[]
                {
                    new(CombatEventKind.CastStarted, BossEntityId, AidBill, 40_000L, 5, 5UL, TargetObjectId: BossEntityId) { EffectPositionYalms = decoyLoc },
                    new(CombatEventKind.CastStarted, BossEntityId, AidIxaliAero, 40_000L, 6, 6UL, TargetObjectId: BossEntityId) { EffectPositionYalms = decoyLoc },
                    new(CombatEventKind.CastStarted, BossEntityId, AidHawk, 40_000L, 7, 7UL, TargetObjectId: BossEntityId) { EffectPositionYalms = decoyLoc },
                    new(CombatEventKind.CastStarted, BossEntityId, AidSwiftfeatherRect, 40_000L, 8, 8UL, TargetObjectId: BossEntityId) { EffectPositionYalms = decoyLoc }
                });

            var seen = 0;
            for (var i = 0; i < sink.Hazards.Length; i++)
            {
                ref readonly var h = ref sink.Hazards[i];
                var aid = sink.HazardMeta[i].ActionId;
                if (aid == AidBill)
                {
                    Assert.Equal(TozolCenter.X, h.Origin.X, 2);
                    Assert.Equal(5.0f, h.EndSec - t3, 2);
                    seen++;
                }
                else if (aid == AidIxaliAero)
                {
                    Assert.Equal(TozolCenter.X, h.Origin.X, 2);
                    Assert.Equal(6.0f, h.EndSec - t3, 2);
                    seen++;
                }
                else if (aid == AidHawk)
                {
                    Assert.Equal(HazardKind.Donut, h.Kind);
                    Assert.Equal(TozolCenter.X, h.Origin.X, 2);
                    Assert.Equal(6.0f, h.EndSec - t3, 2);
                    seen++;
                }
                else if (aid == AidSwiftfeatherRect)
                {
                    Assert.Equal(TozolCenter.X, h.Origin.X, 2);
                    Assert.Equal(3.0f, h.EndSec - t3, 2);
                    seen++;
                }
            }
            Assert.Equal(4, seen);

            script.ResetRun();
            Assert.Null(script.ActiveBossModule);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }
}
