using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Mechanics;

/// <summary>
/// Unit regression tests for <c>a2ngobwalkers</c> (Alexander - The Cuff of the Father, Territory 443, CFC 113):
/// verifies symmetric 8-vertex arena bounds (restoring east alcove), owned ActionIds (including manually owned
/// Mitigation hint 4912u, excluding auto-attacks and A2S-only IDs), Blitzstrahl 3.0s delayed snapshot,
/// Kaltstrahl ally-targeted cone cleave, and Bomb 4060u 24y continuous hazard lifecycle + ResetRun cleanup.
/// </summary>
public sealed class A2NGobwalkersMechanicsTests
{
    private const uint TerritoryA2N = 443u;
    private const uint OidPrimaryMarker = 0x11ADu;
    private const uint OidJagdDoll = 0xF16u;
    private const uint OidBomb = 0xF19u;

    private const uint AidSniperShot = 4046u;
    private const uint AidGoblinRush = 4047u;
    private const uint AidCarpetBomb = 4058u;
    private const uint AidBombExplosion = 4060u;
    private const uint AidBodyhurtBreakblock = 4902u;
    private const uint AidBrainhurtBreakblock = 4903u;
    private const uint AidGobbieboom = 4905u;
    private const uint AidMeltyspume = 4908u;
    private const uint AidKaltstrahl = 4909u;
    private const uint AidBlitzstrahl = 4911u;
    private const uint AidBangyzoom = 4912u;
    private const uint AidBrainshaker = 5071u;

    private const ulong SelfPlayerId = 0x1000_0001UL;
    private const ulong Ally1Id = 0x1000_0002UL;
    private const ulong BossEntityId = 0x4000_0100UL;
    private const ulong JagdDollEntityId = 0x4000_0200UL;
    private const ulong Bomb1EntityId = 0x4000_0301UL;
    private const ulong Bomb2EntityId = 0x4000_0302UL;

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
        tempCacheDir = Path.Combine(Path.GetTempPath(), $"ae4_a2ngobwalkers_test_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempCacheDir);
        var scriptPath = Path.Combine(
            FindRepoRoot(), "data", "packs", "_official", "duties", "a2ngobwalkers", "scripts", "A2ngobwalkersEncounterScript.cs");
        var compiler = new EncounterScriptCompiler();
        var loaded = compiler.CompileFromFiles([scriptPath], tempCacheDir);
        Assert.True(loaded.Succeeded, $"a2ngobwalkers script compile failed: {loaded.ErrorSummary}");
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
        bool isDead = false,
        bool isCasting = false,
        uint? castActionId = null,
        long? castRemainingMs = null,
        ulong? currentTargetObjectId = null) => new(
        ObjectId: entityId,
        DataId: dataId,
        Category: CombatEntityCategory.Hostile,
        PositionYalms: new Vector3(posXZ.X, 0f, posXZ.Y),
        HitboxRadiusYalms: 2f,
        FacingRadians: facingRad,
        IsMoving: false,
        IsCasting: isCasting,
        CastActionId: castActionId,
        CastRemainingMs: castRemainingMs,
        IsTargetable: !isDead,
        IsHostile: true,
        IsDead: isDead,
        InCombat: true,
        CurrentHp: isDead ? 0u : 250_000u,
        MaxHp: 250_000u,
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
        CombatEvent[] events)
    {
        var frame = new CombatFrame
        {
            Header = new CombatFrameHeader(nowMs, TerritoryA2N, frameIdx++),
            Player = new PlayerSnapshot(
                ObjectId: SelfPlayerId,
                JobId: JobId.Paladin,
                Level: 60,
                PositionYalms: new Vector3(playerXZ.X, 0f, playerXZ.Y),
                FacingRadians: 0f,
                CurrentHp: 20_000u,
                MaxHp: 20_000u,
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
                new(0, SelfPlayerId, JobId.Paladin, 60, 20_000u, 20_000u, 10_000u, 10_000u, false)
                {
                    Role = JobRole.Tank,
                    PositionYalms = new Vector3(playerXZ.X, 0f, playerXZ.Y)
                },
                new(1, Ally1Id, JobId.WhiteMage, 60, 15_000u, 15_000u, 10_000u, 10_000u, false)
                {
                    Role = JobRole.Healer,
                    PositionYalms = new Vector3(allyXZ.X, 0f, allyXZ.Y)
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
    public void OwnedIds_AndArenaBounds_RestoreEastAlcove_ExcludeA2sAndAutoAttacks()
    {
        var loaded = LoadScript(out var tempDir);
        try
        {
            var module = Assert.IsAssignableFrom<EcsEncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            ulong frameIdx = 1UL;

            Step(module, tracker, sink, 1_000L, ref frameIdx,
                new Vector2(0f, -75f), new Vector2(6f, -75f),
                new EntitySnapshot[] { MakeNpc(BossEntityId, OidPrimaryMarker, new Vector2(0f, -75f)) },
                Array.Empty<CombatEvent>());

            var bounds = sink.ArenaBounds;
            Assert.Equal(ArenaBoundsKind.ConvexPolygon, bounds.Kind);
            Assert.True(bounds.ContainsRawPoint(new Vector2(0f, -75f)));
            Assert.True(bounds.ContainsRawPoint(new Vector2(28f, -75f)));
            Assert.True(bounds.ContainsRawPoint(new Vector2(26f, -90f)));
            Assert.True(bounds.ContainsRawPoint(new Vector2(-28f, -75f)));
            Assert.False(bounds.ContainsRawPoint(new Vector2(31f, -75f)));
            Assert.False(bounds.ContainsRawPoint(new Vector2(0f, -97f)));
            Assert.False(bounds.ContainsRawPoint(new Vector2(0f, -53f)));
            Assert.False(bounds.ContainsRawPoint(new Vector2(29f, -94f)));

            uint[] expectedOwned =
            [
                AidSniperShot, AidGoblinRush, AidCarpetBomb, AidBombExplosion,
                AidBodyhurtBreakblock, AidBrainhurtBreakblock, AidGobbieboom, AidMeltyspume,
                AidKaltstrahl, AidBlitzstrahl, AidBangyzoom, AidBrainshaker
            ];
            for (var i = 0; i < expectedOwned.Length; i++)
                Assert.True(ContainsId(sink.EngineOwnedActionIds, expectedOwned[i]), $"Missing owned ActionId {expectedOwned[i]}");

            // Generic auto-attacks remain unowned.
            uint[] autoAttackIds = [870u, 871u, 4049u, 4055u];
            for (var i = 0; i < autoAttackIds.Length; i++)
                Assert.False(ContainsId(sink.EngineOwnedActionIds, autoAttackIds[i]), $"Auto-attack {autoAttackIds[i]} should stay unowned");

            // A2S-only action IDs and unverified adjacent rows must never leak into A2N.
            uint[] forbiddenIds =
            [
                4043u, 4044u, 4045u, 4048u, 4050u, 4051u, 4052u, 4054u, 4056u, 4057u, 4068u, 5070u, 5139u,
                4906u, 4907u, 4910u
            ];
            for (var i = 0; i < forbiddenIds.Length; i++)
                Assert.False(ContainsId(sink.EngineOwnedActionIds, forbiddenIds[i]), $"Forbidden ID {forbiddenIds[i]} leaked");

            // Verified zero headmarkers and zero tethers across A2N kills (A2S Prey icon 30u excluded).
            Assert.Equal(0, sink.EngineOwnedHeadmarkerIds.Length);
            Assert.Equal(0, sink.EngineOwnedTetherIds.Length);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void Blitzstrahl_Uses3sDuration_DelayedSnapshot_AndClearsOnCastFinished()
    {
        var loaded = LoadScript(out var tempDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            ulong frameIdx = 1UL;
            ulong seq = 1UL;

            // CastStarted without CastRemainingMs verifies explicit defaultDurationSec = 3.0f (not 4.0f).
            var nowSec = Step(module, tracker, sink, 10_000L, ref frameIdx,
                new Vector2(0f, -75f), new Vector2(8f, -75f),
                new EntitySnapshot[] { MakeNpc(JagdDollEntityId, OidJagdDoll, new Vector2(2f, -80f)) },
                [
                    new CombatEvent(CombatEventKind.CastStarted, JagdDollEntityId, AidBlitzstrahl, 10_000L, 0, seq++, TargetObjectId: Ally1Id)
                    {
                        EffectPositionYalms = new Vector3(4f, 0f, -80f)
                    }
                ]);

            var found = false;
            for (var i = 0; i < sink.Hazards.Length; i++)
            {
                if (sink.HazardMeta[i].ActionId != AidBlitzstrahl)
                    continue;
                found = true;
                var h = sink.Hazards[i];
                Assert.Equal(HazardKind.Circle, h.Kind);
                Assert.Equal(4f, h.Param1, 2);
                Assert.Equal(new Vector2(4f, -80f), h.Origin);
                Assert.Equal(3.0f, h.EndSec - nowSec, 2);
                Assert.True(h.StartSec >= h.EndSec - 0.5f);
            }
            Assert.True(found, "Expected Blitzstrahl (4911u) circle hazard.");

            Step(module, tracker, sink, 13_000L, ref frameIdx,
                new Vector2(0f, -75f), new Vector2(8f, -75f),
                new EntitySnapshot[] { MakeNpc(JagdDollEntityId, OidJagdDoll, new Vector2(2f, -80f)) },
                [
                    new CombatEvent(CombatEventKind.CastFinished, JagdDollEntityId, AidBlitzstrahl, 13_000L, 0, seq++, TargetObjectId: Ally1Id)
                ]);

            for (var i = 0; i < sink.Hazards.Length; i++)
                Assert.NotEqual(AidBlitzstrahl, sink.HazardMeta[i].ActionId);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void Kaltstrahl_CleaveCone_EmitsForAllyTarget_SkipsForSelfTarget()
    {
        var loaded = LoadScript(out var tempDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            ulong frameIdx = 1UL;

            // Targeting ally emits 8y 0.785rad frontal cone cleave.
            Step(module, tracker, sink, 1_000L, ref frameIdx,
                new Vector2(-4f, -75f), new Vector2(6f, -75f),
                new EntitySnapshot[] { MakeNpc(JagdDollEntityId, OidJagdDoll, new Vector2(0f, -75f), facingRad: 1.57f, currentTargetObjectId: Ally1Id) },
                Array.Empty<CombatEvent>());

            var hasCone = false;
            for (var i = 0; i < sink.Hazards.Length; i++)
            {
                if (sink.HazardMeta[i].ActionId != AidKaltstrahl)
                    continue;
                Assert.Equal(HazardKind.Cone, sink.Hazards[i].Kind);
                Assert.Equal(8f, sink.Hazards[i].Param1, 2);
                Assert.Equal(0.785f, sink.Hazards[i].Param2, 3);
                hasCone = true;
            }
            Assert.True(hasCone, "Expected Kaltstrahl (4909u) cone cleave when targeting ally.");

            // Targeting self suppresses self-cleave by design.
            Step(module, tracker, sink, 1_500L, ref frameIdx,
                new Vector2(-4f, -75f), new Vector2(6f, -75f),
                new EntitySnapshot[] { MakeNpc(JagdDollEntityId, OidJagdDoll, new Vector2(0f, -75f), facingRad: 1.57f, currentTargetObjectId: SelfPlayerId) },
                Array.Empty<CombatEvent>());

            for (var i = 0; i < sink.Hazards.Length; i++)
                Assert.NotEqual(AidKaltstrahl, sink.HazardMeta[i].ActionId);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void BombExplosion_Emits24yContinuousCircle_ClearsOnActionEffectDeathAndResetRun()
    {
        var loaded = LoadScript(out var tempDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            ulong frameIdx = 1UL;
            ulong seq = 1UL;

            var bombPos = new Vector2(26f, -88f);
            var nowSec = Step(module, tracker, sink, 5_000L, ref frameIdx,
                new Vector2(-10f, -75f), new Vector2(-12f, -75f),
                new EntitySnapshot[] { MakeNpc(Bomb1EntityId, OidBomb, bombPos) },
                Array.Empty<CombatEvent>());

            var hasBomb = false;
            for (var i = 0; i < sink.Hazards.Length; i++)
            {
                if (sink.HazardMeta[i].ActionId != AidBombExplosion)
                    continue;
                hasBomb = true;
                var h = sink.Hazards[i];
                Assert.Equal(HazardKind.Circle, h.Kind);
                Assert.Equal(24f, h.Param1, 2);
                Assert.Equal(bombPos, h.Origin);
                Assert.Equal(nowSec, h.StartSec, 3);
            }
            Assert.True(hasBomb, "Expected Bomb (0xF19u) 24y continuous explosion hazard.");

            // ActionEffect(4060u) clears immediately even before entity despawns.
            Step(module, tracker, sink, 5_500L, ref frameIdx,
                new Vector2(-10f, -75f), new Vector2(-12f, -75f),
                new EntitySnapshot[] { MakeNpc(Bomb1EntityId, OidBomb, bombPos) },
                [
                    new CombatEvent(CombatEventKind.ActionEffect, Bomb1EntityId, AidBombExplosion, 5_500L, 0, seq++, TargetObjectId: Ally1Id)
                ]);

            for (var i = 0; i < sink.Hazards.Length; i++)
                Assert.NotEqual(AidBombExplosion, sink.HazardMeta[i].ActionId);

            // Second bomb emits and clears on actor death.
            var bomb2Pos = new Vector2(-26f, -62f);
            Step(module, tracker, sink, 6_000L, ref frameIdx,
                new Vector2(10f, -75f), new Vector2(12f, -75f),
                new EntitySnapshot[] { MakeNpc(Bomb2EntityId, OidBomb, bomb2Pos) },
                Array.Empty<CombatEvent>());
            Assert.True(sink.Hazards.Length >= 1);

            Step(module, tracker, sink, 6_500L, ref frameIdx,
                new Vector2(10f, -75f), new Vector2(12f, -75f),
                new EntitySnapshot[] { MakeNpc(Bomb2EntityId, OidBomb, bomb2Pos, isDead: true) },
                Array.Empty<CombatEvent>());
            for (var i = 0; i < sink.Hazards.Length; i++)
                Assert.NotEqual(AidBombExplosion, sink.HazardMeta[i].ActionId);

            // ResetRun clears detonated cache so reused Bomb1EntityId emits again.
            module.ResetRun();
            Step(module, tracker, sink, 7_000L, ref frameIdx,
                new Vector2(-10f, -75f), new Vector2(-12f, -75f),
                new EntitySnapshot[] { MakeNpc(Bomb1EntityId, OidBomb, bombPos) },
                Array.Empty<CombatEvent>());
            var reEmitted = false;
            for (var i = 0; i < sink.Hazards.Length; i++)
            {
                if (sink.HazardMeta[i].ActionId == AidBombExplosion)
                    reEmitted = true;
            }
            Assert.True(reEmitted, "ResetRun should clear detonated Bomb ID cache.");
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }
}
