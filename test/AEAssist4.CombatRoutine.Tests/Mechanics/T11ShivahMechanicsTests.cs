using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Mechanics;

/// <summary>
/// Unit regression tests for <c>t11shivah</c> (The Akh Afah Amphitheatre Hard, Territory 377, CFC 79):
/// verifies Circle(0,0,20) bounds, 2451..2468 ownership (excluding auto-attacks, Omen=59 2457u, and EX6 IDs),
/// explicit Lumina SimpleAoe durations (2462u 5.0s, 2465u 3.0s SourceActor), boss-scoped Icebrand 2454u,
/// ThinIce 604u kinematics override (not NoMovement stillness), Diamond Dust raidwide, and ResetRun cleanup.
/// </summary>
public sealed class T11ShivahMechanicsTests
{
    private const uint TerritoryShivaH = 377u;
    private const uint OidShiva = 0xC1Cu;
    private const uint OidAdd = 0xC1Du;

    private const uint AidIcebrand = 2454u;
    private const uint AidHailstorm = 2456u;
    private const uint AidPermafrost = 2457u;
    private const uint AidIcicleImpact = 2462u;
    private const uint AidGlacierBash = 2465u;
    private const uint AidDiamondDust = 2466u;

    private const uint IconHailstorm = 29u;
    private const uint StatusThinIce = 604u;

    private const ulong SelfPlayerId = 0x1000_0001UL;
    private const ulong Ally1Id = 0x1000_0002UL;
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
        tempCacheDir = Path.Combine(Path.GetTempPath(), $"ae4_t11shivah_test_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempCacheDir);
        var scriptPath = Path.Combine(
            FindRepoRoot(), "data", "packs", "_official", "duties", "t11shivah", "scripts", "T11shivahEncounterScript.cs");
        var compiler = new EncounterScriptCompiler();
        var loaded = compiler.CompileFromFiles([scriptPath], tempCacheDir);
        Assert.True(loaded.Succeeded, $"t11shivah script compile failed: {loaded.ErrorSummary}");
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

    private static EntitySnapshot MakeNpc(
        ulong entityId,
        uint dataId,
        Vector2 posXZ,
        float facingRad = 0f,
        bool isCasting = false,
        uint? castActionId = null,
        long? castRemainingMs = null,
        ulong? currentTargetObjectId = null) => new(
        ObjectId: entityId,
        DataId: dataId,
        Category: CombatEntityCategory.Hostile,
        PositionYalms: new Vector3(posXZ.X, 0f, posXZ.Y),
        HitboxRadiusYalms: 3f,
        FacingRadians: facingRad,
        IsMoving: false,
        IsCasting: isCasting,
        CastActionId: castActionId,
        CastRemainingMs: castRemainingMs,
        IsTargetable: true,
        IsHostile: true,
        IsDead: false,
        InCombat: true,
        CurrentHp: 1_000_000u,
        MaxHp: 1_000_000u,
        CurrentMp: 0u,
        MaxMp: 0u,
        CurrentTargetObjectId: currentTargetObjectId ?? SelfPlayerId)
    {
        ObjectKind = EntityObjectKind.BattleNpc
    };

    private static float Step(
        EncounterModule module,
        EncounterWorldTracker tracker,
        EncounterMechanicSink sink,
        long nowMs,
        ref ulong frameIdx,
        Vector2 playerXZ,
        Vector2 allyXZ,
        EntitySnapshot[] entities,
        CombatEvent[] events,
        StatusSnapshot[]? statuses = null)
    {
        var frame = new CombatFrame
        {
            Header = new CombatFrameHeader(nowMs, TerritoryShivaH, frameIdx++),
            Player = new PlayerSnapshot(
                ObjectId: SelfPlayerId,
                JobId: JobId.Paladin,
                Level: 50,
                PositionYalms: new Vector3(playerXZ.X, 0f, playerXZ.Y),
                FacingRadians: 0f,
                CurrentHp: 10_000u,
                MaxHp: 10_000u,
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
            },
            Entities = entities,
            Party = new PartyMemberSnapshot[]
            {
                new(0, SelfPlayerId, JobId.Paladin, 50, 10_000u, 10_000u, 10_000u, 10_000u, false)
                {
                    Role = JobRole.Tank,
                    PositionYalms = new Vector3(playerXZ.X, 0f, playerXZ.Y)
                },
                new(1, Ally1Id, JobId.WhiteMage, 50, 7_000u, 7_000u, 10_000u, 10_000u, false)
                {
                    Role = JobRole.Healer,
                    PositionYalms = new Vector3(allyXZ.X, 0f, allyXZ.Y)
                }
            },
            Statuses = statuses ?? Array.Empty<StatusSnapshot>(),
            Events = new CombatEventBatch(Math.Max(0L, nowMs - 16L), nowMs, new EventLoss(EventLossKind.Complete, null), events)
        };
        var world = tracker.ProcessFrame(in frame, activeModule: module);
        sink.BeginFrame(world.NowSec);
        module.Update(in world);
        module.Emit(in world, sink);
        return world.NowSec;
    }

    [Fact]
    public void OwnedIds_AndBounds_ExcludeAutoAttacksAndEx6Ids()
    {
        using var loaded = LoadScript(out var tempDir);
        try
        {
            var module = Assert.IsAssignableFrom<EcsEncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            ulong frameIdx = 1UL;

            Step(module, tracker, sink, 1_000L, ref frameIdx,
                new Vector2(0f, 6f), new Vector2(8f, 0f),
                new EntitySnapshot[] { MakeNpc(BossEntityId, OidShiva, new Vector2(0f, 0f)) },
                Array.Empty<CombatEvent>());

            var bounds = sink.ArenaBounds;
            Assert.Equal(ArenaBoundsKind.Circle, bounds.Kind);
            Assert.Equal(new Vector2(0f, 0f), bounds.Center);
            Assert.Equal(20f, bounds.Param1, 2);
            Assert.True(bounds.ContainsRawPoint(new Vector2(19f, 0f)));
            Assert.False(bounds.ContainsRawPoint(new Vector2(21f, 0f)));

            uint[] expectedOwned =
            [
                2451u, 2452u, 2453u, AidIcebrand, 2455u, AidHailstorm,
                2460u, 2461u, AidIcicleImpact, 2464u, AidGlacierBash, AidDiamondDust, 2467u, 2468u
            ];
            for (var i = 0; i < expectedOwned.Length; i++)
                Assert.True(ContainsId(sink.EngineOwnedActionIds, expectedOwned[i]), $"Missing owned ActionId {expectedOwned[i]}");

            // Auto-attacks and full-arena Omen=59 floor warning remain unowned.
            uint[] unownedIds = [AidPermafrost, 2458u, 2459u, 2463u];
            for (var i = 0; i < unownedIds.Length; i++)
                Assert.False(ContainsId(sink.EngineOwnedActionIds, unownedIds[i]), $"ActionId {unownedIds[i]} should stay unowned");

            // EX6-only IDs must never leak into Hard script.
            uint[] ex6Ids = [3040u, 3042u, 3043u, 3049u, 3051u];
            for (var i = 0; i < ex6Ids.Length; i++)
                Assert.False(ContainsId(sink.EngineOwnedActionIds, ex6Ids[i]), $"EX6 ID {ex6Ids[i]} leaked");

            Assert.True(ContainsId(sink.EngineOwnedHeadmarkerIds, IconHailstorm));
            Assert.False(ContainsId(sink.EngineOwnedHeadmarkerIds, 26u));
            Assert.Equal(0, sink.EngineOwnedTetherIds.Length);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void SimpleAoe_Icicle5s_GlacierBash3sSourceActor_ClearOnCastFinished()
    {
        using var loaded = LoadScript(out var tempDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            ulong frameIdx = 1UL;
            ulong seq = 1UL;

            var nowSec = Step(module, tracker, sink, 10_000L, ref frameIdx,
                new Vector2(0f, 6f), new Vector2(8f, 0f),
                new EntitySnapshot[] { MakeNpc(BossEntityId, OidShiva, new Vector2(3f, -2f)) },
                [
                    new CombatEvent(CombatEventKind.CastStarted, BossEntityId, AidIcicleImpact, 10_000L, 0, seq++, TargetObjectId: BossEntityId)
                    {
                        EffectPositionYalms = new Vector3(0f, 0f, 0f)
                    },
                    new CombatEvent(CombatEventKind.CastStarted, BossEntityId, AidGlacierBash, 10_000L, 0, seq++, TargetObjectId: SelfPlayerId)
                ]);

            var hasIcicle = false;
            var hasBash = false;
            for (var i = 0; i < sink.Hazards.Length; i++)
            {
                var h = sink.Hazards[i];
                if (sink.HazardMeta[i].ActionId == AidIcicleImpact)
                {
                    hasIcicle = true;
                    Assert.Equal(HazardKind.Circle, h.Kind);
                    Assert.Equal(10f, h.Param1, 2);
                    Assert.Equal(5.0f, h.EndSec - nowSec, 2);
                }
                else if (sink.HazardMeta[i].ActionId == AidGlacierBash)
                {
                    hasBash = true;
                    Assert.Equal(HazardKind.Cone, h.Kind);
                    Assert.Equal(new Vector2(3f, -2f), h.Origin);
                    Assert.Equal(3.0f, h.EndSec - nowSec, 2);
                }
            }
            Assert.True(hasIcicle && hasBash);

            Step(module, tracker, sink, 15_000L, ref frameIdx,
                new Vector2(0f, 6f), new Vector2(8f, 0f),
                new EntitySnapshot[] { MakeNpc(BossEntityId, OidShiva, new Vector2(3f, -2f)) },
                [
                    new CombatEvent(CombatEventKind.CastFinished, BossEntityId, AidIcicleImpact, 15_000L, 0, seq++, TargetObjectId: BossEntityId),
                    new CombatEvent(CombatEventKind.CastFinished, BossEntityId, AidGlacierBash, 15_000L, 0, seq++, TargetObjectId: SelfPlayerId)
                ]);
            Assert.Equal(0, sink.Hazards.Length);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void ThinIce604_BossScopedIcebrand_Raidwide_AndResetRun_WorkCleanly()
    {
        using var loaded = LoadScript(out var tempDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            ulong frameIdx = 1UL;
            ulong seq = 1UL;

            // Add targeting ally must NOT emit boss Icebrand (2454u).
            Step(module, tracker, sink, 20_000L, ref frameIdx,
                new Vector2(-4f, 4f), new Vector2(8f, 0f),
                new EntitySnapshot[] { MakeNpc(AddEntityId, OidAdd, new Vector2(1f, 0f), currentTargetObjectId: Ally1Id) },
                Array.Empty<CombatEvent>());
            Assert.Equal(0, sink.Hazards.Length);

            Step(module, tracker, sink, 21_000L, ref frameIdx,
                new Vector2(-4f, 4f), new Vector2(8f, 0f),
                new EntitySnapshot[]
                {
                    MakeNpc(BossEntityId, OidShiva, new Vector2(0f, 0f), isCasting: true, castActionId: AidDiamondDust, castRemainingMs: 9_000L, currentTargetObjectId: Ally1Id)
                },
                [
                    new CombatEvent(CombatEventKind.CastStarted, BossEntityId, AidDiamondDust, 21_000L, 0, seq++, TargetObjectId: BossEntityId),
                    new CombatEvent(CombatEventKind.Headmarker, BossEntityId, IconHailstorm, 21_000L, 0, seq++, TargetObjectId: Ally1Id),
                    new CombatEvent(CombatEventKind.StatusApplied, BossEntityId, StatusThinIce, 21_000L, 0, seq++, TargetObjectId: SelfPlayerId)
                ],
                statuses: new StatusSnapshot[]
                {
                    new(SelfPlayerId, StatusThinIce, BossEntityId, 6_000L, null)
                });

            var hasIcebrand = false;
            var hasHailstorm = false;
            for (var i = 0; i < sink.Hazards.Length; i++)
            {
                if (sink.HazardMeta[i].ActionId == AidIcebrand)
                    hasIcebrand = true;
                else if (sink.HazardMeta[i].ActionId == AidHailstorm)
                    hasHailstorm = true;
            }
            Assert.True(hasIcebrand);
            Assert.True(hasHailstorm);
            Assert.Contains(AidDiamondDust, sink.KnownRaidwideActionIds.ToArray());
            Assert.Equal(1, sink.ThinIces.Length);
            Assert.False(sink.StillnessWindow.IsActive);

            module.ResetRun();
            Step(module, tracker, sink, 22_000L, ref frameIdx,
                new Vector2(-4f, 4f), new Vector2(8f, 0f),
                new EntitySnapshot[] { MakeNpc(BossEntityId, OidShiva, new Vector2(0f, 0f)) },
                Array.Empty<CombatEvent>());
            Assert.Equal(0, sink.Hazards.Length);
            Assert.Equal(0, sink.ThinIces.Length);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }
}
