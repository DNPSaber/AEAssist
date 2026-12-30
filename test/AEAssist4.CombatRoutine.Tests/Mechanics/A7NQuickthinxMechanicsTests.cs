using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Mechanics;

/// <summary>
/// Unit regression tests for <c>a7nquickthinx</c> (Alexander - The Arm of the Son, Territory 522, CFC 138):
/// verifies Rect(0,0,29.5,29.5) bounds, three-bucket ownership (excluding auto-attacks and A7S-only IDs/icons/tethers),
/// Zoomdoom/Punishment 3.0s delayed snapshots, Sizzlebeam HM 24u 6.0s bait rect, Flashthoom HM 41u 9.3s spread,
/// Cermet Drill ally-targeted rect cleave, Pyretic 1049u stillness window, and ResetRun cleanup.
/// </summary>
public sealed class A7NQuickthinxMechanicsTests
{
    private const uint TerritoryA7N = 522u;
    private const uint OidQuickthinx = 0x1505u;
    private const uint OidVangob = 0x1506u;

    private const uint AidUplanderDoom = 3821u;
    private const uint AidZoomdoom = 5566u;
    private const uint AidFlashthoom = 5567u;
    private const uint AidGobbieGrab = 5568u;
    private const uint AidGobbieLob = 5569u;
    private const uint AidPerfectLanding = 5570u;
    private const uint AidUndyingAffection = 5612u;
    private const uint AidPunishment = 5613u;
    private const uint AidSizzlebeam = 5614u;
    private const uint AidSizzlespark = 5615u;
    private const uint AidUplanderDoomFollowup = 5616u;
    private const uint AidCermetDrill = 5812u;
    private const uint AidPanzerfaust = 5813u;
    private const uint AidWeightOfTheWorld = 5814u;
    private const uint AidKugelblitz = 5815u;

    private const uint IconSizzlebeam = 24u;
    private const uint IconFlashthoom = 41u;
    private const uint StatusPyretic = 1049u;

    private const ulong SelfPlayerId = 0x1000_0001UL;
    private const ulong Ally1Id = 0x1000_0002UL;
    private const ulong BossEntityId = 0x4000_0100UL;
    private const ulong VangobEntityId = 0x4000_0200UL;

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
        tempCacheDir = Path.Combine(Path.GetTempPath(), $"ae4_a7nquickthinx_test_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempCacheDir);
        var scriptPath = Path.Combine(
            FindRepoRoot(), "data", "packs", "_official", "duties", "a7nquickthinx", "scripts", "A7nquickthinxEncounterScript.cs");
        var compiler = new EncounterScriptCompiler();
        var loaded = compiler.CompileFromFiles([scriptPath], tempCacheDir);
        Assert.True(loaded.Succeeded, $"a7nquickthinx script compile failed: {loaded.ErrorSummary}");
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
        HitboxRadiusYalms: 2.5f,
        FacingRadians: facingRad,
        IsMoving: false,
        IsCasting: isCasting,
        CastActionId: castActionId,
        CastRemainingMs: castRemainingMs,
        IsTargetable: true,
        IsHostile: true,
        IsDead: false,
        InCombat: true,
        CurrentHp: 1_500_000u,
        MaxHp: 1_500_000u,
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
            Header = new CombatFrameHeader(nowMs, TerritoryA7N, frameIdx++),
            Player = new PlayerSnapshot(
                ObjectId: SelfPlayerId,
                JobId: JobId.Paladin,
                Level: 60,
                PositionYalms: new Vector3(playerXZ.X, 0f, playerXZ.Y),
                FacingRadians: 0f,
                CurrentHp: 22_000u,
                MaxHp: 22_000u,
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
                new(0, SelfPlayerId, JobId.Paladin, 60, 22_000u, 22_000u, 10_000u, 10_000u, false)
                {
                    Role = JobRole.Tank,
                    PositionYalms = new Vector3(playerXZ.X, 0f, playerXZ.Y)
                },
                new(1, Ally1Id, JobId.WhiteMage, 60, 16_000u, 16_000u, 10_000u, 10_000u, false)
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
    public void OwnedIds_AndBounds_ExcludeAutoAttacksAndA7sIds()
    {
        using var loaded = LoadScript(out var tempDir);
        try
        {
            var module = Assert.IsAssignableFrom<EcsEncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            ulong frameIdx = 1UL;

            Step(module, tracker, sink, 1_000L, ref frameIdx,
                new Vector2(0f, 5f), new Vector2(8f, 0f),
                new EntitySnapshot[] { MakeNpc(BossEntityId, OidQuickthinx, new Vector2(0f, 0f)) },
                Array.Empty<CombatEvent>());

            var bounds = sink.ArenaBounds;
            Assert.Equal(ArenaBoundsKind.Rect, bounds.Kind);
            Assert.Equal(new Vector2(0f, 0f), bounds.Center);
            Assert.Equal(29.5f, bounds.Param1, 2);
            Assert.Equal(29.5f, bounds.Param2, 2);
            Assert.True(bounds.ContainsRawPoint(new Vector2(27f, 27f)));
            Assert.True(bounds.ContainsRawPoint(new Vector2(-26.8f, -25.1f)));
            Assert.False(bounds.ContainsRawPoint(new Vector2(31f, 0f)));

            uint[] expectedOwned =
            [
                AidUplanderDoom, AidZoomdoom, AidFlashthoom, AidGobbieGrab, AidGobbieLob,
                AidPerfectLanding, AidUndyingAffection, AidPunishment, AidSizzlebeam,
                AidSizzlespark, AidUplanderDoomFollowup, AidCermetDrill, AidPanzerfaust,
                AidWeightOfTheWorld, AidKugelblitz
            ];
            for (var i = 0; i < expectedOwned.Length; i++)
                Assert.True(ContainsId(sink.EngineOwnedActionIds, expectedOwned[i]), $"Missing owned ActionId {expectedOwned[i]}");

            uint[] autoAttackIds = [871u, 5565u, 5933u];
            for (var i = 0; i < autoAttackIds.Length; i++)
                Assert.False(ContainsId(sink.EngineOwnedActionIds, autoAttackIds[i]), $"Auto-attack {autoAttackIds[i]} should stay unowned");

            uint[] forbiddenA7sIds =
            [
                3822u, 3823u, 5768u, 5811u,
                5873u, 5874u, 5875u, 5876u, 5877u, 5878u, 5879u, 5880u, 5881u, 5882u, 5883u, 5884u, 5885u, 5886u, 5930u
            ];
            for (var i = 0; i < forbiddenA7sIds.Length; i++)
                Assert.False(ContainsId(sink.EngineOwnedActionIds, forbiddenA7sIds[i]), $"A7S/unverified ID {forbiddenA7sIds[i]} leaked");

            Assert.True(ContainsId(sink.EngineOwnedHeadmarkerIds, IconSizzlebeam));
            Assert.True(ContainsId(sink.EngineOwnedHeadmarkerIds, IconFlashthoom));
            Assert.False(ContainsId(sink.EngineOwnedHeadmarkerIds, 25u));
            Assert.Equal(0, sink.EngineOwnedTetherIds.Length);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void SimpleAoe_ZoomdoomAndPunishment_Use3sDurationAndDelayedSnapshot()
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
                new Vector2(0f, 5f), new Vector2(10f, 0f),
                new EntitySnapshot[] { MakeNpc(BossEntityId, OidQuickthinx, new Vector2(0f, 0f)) },
                [
                    new CombatEvent(CombatEventKind.CastStarted, BossEntityId, AidZoomdoom, 10_000L, 0, seq++, TargetObjectId: BossEntityId)
                    {
                        EffectPositionYalms = new Vector3(4f, 0f, -3f)
                    },
                    new CombatEvent(CombatEventKind.CastStarted, BossEntityId, AidPunishment, 10_000L, 0, seq++, TargetObjectId: BossEntityId)
                    {
                        EffectPositionYalms = new Vector3(-6f, 0f, 8f)
                    }
                ]);

            var foundZoom = false;
            var foundPunish = false;
            for (var i = 0; i < sink.Hazards.Length; i++)
            {
                var h = sink.Hazards[i];
                if (sink.HazardMeta[i].ActionId == AidZoomdoom)
                {
                    foundZoom = true;
                    Assert.Equal(HazardKind.Circle, h.Kind);
                    Assert.Equal(6f, h.Param1, 2);
                    Assert.Equal(new Vector2(4f, -3f), h.Origin);
                    Assert.Equal(3.0f, h.EndSec - nowSec, 2);
                    Assert.True(h.StartSec >= h.EndSec - 0.5f);
                }
                else if (sink.HazardMeta[i].ActionId == AidPunishment)
                {
                    foundPunish = true;
                    Assert.Equal(HazardKind.Circle, h.Kind);
                    Assert.Equal(8f, h.Param1, 2);
                    Assert.Equal(new Vector2(-6f, 8f), h.Origin);
                    Assert.Equal(3.0f, h.EndSec - nowSec, 2);
                    Assert.True(h.StartSec >= h.EndSec - 0.5f);
                }
            }
            Assert.True(foundZoom && foundPunish);

            Step(module, tracker, sink, 13_000L, ref frameIdx,
                new Vector2(0f, 5f), new Vector2(10f, 0f),
                new EntitySnapshot[] { MakeNpc(BossEntityId, OidQuickthinx, new Vector2(0f, 0f)) },
                [
                    new CombatEvent(CombatEventKind.CastFinished, BossEntityId, AidZoomdoom, 13_000L, 0, seq++, TargetObjectId: BossEntityId),
                    new CombatEvent(CombatEventKind.CastFinished, BossEntityId, AidPunishment, 13_000L, 0, seq++, TargetObjectId: BossEntityId)
                ]);

            Assert.Equal(0, sink.Hazards.Length);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void SizzlebeamBait_Uses6sDuration_AndRemainsActiveAt5_5s()
    {
        using var loaded = LoadScript(out var tempDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            ulong frameIdx = 1UL;
            ulong seq = 1UL;

            // Target ally so directional bait rectangle is emitted (self-target suppresses own bait rect by design).
            var startSec = Step(module, tracker, sink, 10_000L, ref frameIdx,
                new Vector2(0f, 5f), new Vector2(10f, 0f),
                new EntitySnapshot[] { MakeNpc(BossEntityId, OidQuickthinx, new Vector2(0f, 0f)) },
                [
                    new CombatEvent(CombatEventKind.Headmarker, BossEntityId, IconSizzlebeam, 10_000L, 0, seq++, TargetObjectId: Ally1Id)
                ]);

            var hasRect = false;
            for (var i = 0; i < sink.Hazards.Length; i++)
            {
                if (sink.HazardMeta[i].ActionId != AidSizzlebeam)
                    continue;
                hasRect = true;
                Assert.Equal(HazardKind.Rect, sink.Hazards[i].Kind);
                Assert.Equal(64f, sink.Hazards[i].Param1, 2);
                Assert.Equal(3f, sink.Hazards[i].Param2, 2);
                Assert.Equal(6.0f, sink.Hazards[i].EndSec - startSec, 2);
            }
            Assert.True(hasRect, "Expected Sizzlebeam (5614u) 64x3 bait rect for ally marker 24u.");

            // At +5.5s (inside real FFLogs 5.41-5.93s resolve window), hazard must still be active.
            Step(module, tracker, sink, 15_500L, ref frameIdx,
                new Vector2(0f, 5f), new Vector2(10f, 0f),
                new EntitySnapshot[] { MakeNpc(BossEntityId, OidQuickthinx, new Vector2(0f, 0f)) },
                Array.Empty<CombatEvent>());

            var stillActive = false;
            for (var i = 0; i < sink.Hazards.Length; i++)
            {
                if (sink.HazardMeta[i].ActionId == AidSizzlebeam)
                    stillActive = true;
            }
            Assert.True(stillActive, "Sizzlebeam bait rect expired before 5.5s.");

            Step(module, tracker, sink, 15_700L, ref frameIdx,
                new Vector2(0f, 5f), new Vector2(10f, 0f),
                new EntitySnapshot[] { MakeNpc(BossEntityId, OidQuickthinx, new Vector2(0f, 0f)) },
                [
                    new CombatEvent(CombatEventKind.ActionEffect, BossEntityId, AidSizzlebeam, 15_700L, 0, seq++, TargetObjectId: Ally1Id)
                ]);

            for (var i = 0; i < sink.Hazards.Length; i++)
                Assert.NotEqual(AidSizzlebeam, sink.HazardMeta[i].ActionId);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void CermetDrill_Flashthoom_Pyretic_AndResetRun_WorkCleanly()
    {
        using var loaded = LoadScript(out var tempDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            ulong frameIdx = 1UL;
            ulong seq = 1UL;

            Step(module, tracker, sink, 20_000L, ref frameIdx,
                new Vector2(-4f, 4f), new Vector2(8f, 0f),
                new EntitySnapshot[]
                {
                    MakeNpc(BossEntityId, OidQuickthinx, new Vector2(0f, 0f), isCasting: true, castActionId: AidSizzlespark, castRemainingMs: 4_000L),
                    MakeNpc(VangobEntityId, OidVangob, new Vector2(2f, 2f), facingRad: 1.57f, currentTargetObjectId: Ally1Id)
                },
                [
                    new CombatEvent(CombatEventKind.CastStarted, BossEntityId, AidSizzlespark, 20_000L, 0, seq++, TargetObjectId: BossEntityId),
                    new CombatEvent(CombatEventKind.Headmarker, BossEntityId, IconFlashthoom, 20_000L, 0, seq++, TargetObjectId: Ally1Id),
                    new CombatEvent(CombatEventKind.StatusApplied, BossEntityId, StatusPyretic, 20_000L, 0, seq++, TargetObjectId: SelfPlayerId)
                ],
                statuses: new StatusSnapshot[]
                {
                    new(SelfPlayerId, StatusPyretic, BossEntityId, 5_000L, null)
                });

            var hasDrill = false;
            var hasFlash = false;
            for (var i = 0; i < sink.Hazards.Length; i++)
            {
                if (sink.HazardMeta[i].ActionId == AidCermetDrill)
                {
                    Assert.Equal(HazardKind.Rect, sink.Hazards[i].Kind);
                    Assert.Equal(8.1f, sink.Hazards[i].Param1, 2);
                    Assert.Equal(2.5f, sink.Hazards[i].Param2, 2);
                    hasDrill = true;
                }
                else if (sink.HazardMeta[i].ActionId == AidFlashthoom)
                {
                    Assert.Equal(HazardKind.Circle, sink.Hazards[i].Kind);
                    Assert.Equal(6f, sink.Hazards[i].Param1, 2);
                    hasFlash = true;
                }
            }
            Assert.True(hasDrill, "Expected Cermet Drill (5812u) rect cleave for ally target.");
            Assert.True(hasFlash, "Expected Flashthoom (5567u) spread circle for HM 41u.");
            Assert.Contains(AidSizzlespark, sink.KnownRaidwideActionIds.ToArray());
            Assert.True(sink.StillnessWindow.IsActive);

            module.ResetRun();
            Step(module, tracker, sink, 21_000L, ref frameIdx,
                new Vector2(-4f, 4f), new Vector2(8f, 0f),
                new EntitySnapshot[] { MakeNpc(BossEntityId, OidQuickthinx, new Vector2(0f, 0f)) },
                Array.Empty<CombatEvent>());

            Assert.Equal(0, sink.Hazards.Length);
            Assert.False(sink.StillnessWindow.IsActive);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }
}
