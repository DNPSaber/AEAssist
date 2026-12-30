using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Mechanics;

/// <summary>
/// Unit regression tests for <c>e10shadowkeeper</c> (Eden's Promise: Litany / E10N, Territory 943, CFC 747):
/// verifies three-bucket ownership, zero E10S ID contamination, Shadow's Edge HM 230 line tankbuster bait
/// (50x4y no-Omen rect 22229), Distant Scream 12y radial knockback (22214), explicit Lumina cast durations
/// on Barbs/Giga Slash/Implosion/Cloak/Throne/Eruption, raidwide/tankbuster hints, and ResetRun cleanup.
/// </summary>
public sealed class E10ShadowkeeperMechanicsTests
{
    private const uint TerritoryE10N = 943u;
    private const uint OidBoss = 0x3062u;

    private const uint AidRightGigaSlash = 22190u;
    private const uint AidRightShadowSlash = 22191u;
    private const uint AidLeftGigaSlash = 22193u;
    private const uint AidLeftShadowSlash = 22194u;
    private const uint AidForwardImplosion = 22196u;
    private const uint AidForwardShadowImplosion = 22197u;
    private const uint AidBackwardImplosion = 22199u;
    private const uint AidBackwardShadowImplosion = 22200u;
    private const uint AidDistantScream = 22214u;
    private const uint AidThroneOfShadow = 22215u;
    private const uint AidShadowsEdgeHit = 22229u;
    private const uint AidBarbsOfAgonyNoOmen = 22233u;
    private const uint AidVoidPulse = 22238u;
    private const uint AidShadowyEruption = 22241u;
    private const uint AidDeepshadowNova = 22247u;
    private const uint AidShadowsEdgeCast = 23307u;
    private const uint AidCloakOfShadowsHit = 23313u;
    private const uint AidBarbsOfAgonyOmen = 23334u;
    private const uint AidUmbraSmashCast = 23467u;
    private const uint AidAutoAttack = 23305u;

    private const uint IconShadowsEdge = 230u;
    private const uint TetherShadowWarrior = 131u;

    private const ulong SelfPlayerId = 0x1000_0001UL;
    private const ulong TankAllyId = 0x1000_0002UL;
    private const ulong BossEntityId = 0x4000_0100UL;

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
        tempCacheDir = Path.Combine(Path.GetTempPath(), $"ae4_e10shadowkeeper_test_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempCacheDir);
        var scriptPath = Path.Combine(
            FindRepoRoot(), "data", "packs", "_official", "duties", "e10shadowkeeper", "scripts", "E10shadowkeeperEncounterScript.cs");
        var compiler = new EncounterScriptCompiler();
        var loaded = compiler.CompileFromFiles([scriptPath], tempCacheDir);
        Assert.True(loaded.Succeeded, $"e10shadowkeeper script compile failed: {loaded.ErrorSummary}");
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

    private static EntitySnapshot MakeBoss(
        Vector2 posXZ,
        float facingRad = 0f,
        bool isCasting = false,
        uint? castActionId = null,
        long? castRemainingMs = null) => new(
        ObjectId: BossEntityId,
        DataId: OidBoss,
        Category: CombatEntityCategory.Hostile,
        PositionYalms: new Vector3(posXZ.X, 0f, posXZ.Y),
        HitboxRadiusYalms: 4f,
        FacingRadians: facingRad,
        IsMoving: false,
        IsCasting: isCasting,
        CastActionId: castActionId,
        CastRemainingMs: castRemainingMs,
        IsTargetable: true,
        IsHostile: true,
        IsDead: false,
        InCombat: true,
        CurrentHp: 10_000_000u,
        MaxHp: 10_000_000u,
        CurrentMp: 0u,
        MaxMp: 0u,
        CurrentTargetObjectId: TankAllyId)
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
        Vector2 tankAllyXZ,
        EntitySnapshot boss,
        CombatEvent[] events)
    {
        var frame = new CombatFrame
        {
            Header = new CombatFrameHeader(nowMs, TerritoryE10N, frameIdx++),
            Player = new PlayerSnapshot(
                ObjectId: SelfPlayerId,
                JobId: JobId.Samurai,
                Level: 100,
                PositionYalms: new Vector3(playerXZ.X, 0f, playerXZ.Y),
                FacingRadians: 0f,
                CurrentHp: 120_000u,
                MaxHp: 120_000u,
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
                Role = JobRole.MeleeDps
            },
            Entities = new EntitySnapshot[] { boss },
            Party = new PartyMemberSnapshot[]
            {
                new(0, SelfPlayerId, JobId.Samurai, 100, 120_000u, 120_000u, 10_000u, 10_000u, false)
                {
                    Role = JobRole.MeleeDps,
                    PositionYalms = new Vector3(playerXZ.X, 0f, playerXZ.Y)
                },
                new(1, TankAllyId, JobId.Warrior, 100, 180_000u, 180_000u, 10_000u, 10_000u, false)
                {
                    Role = JobRole.Tank,
                    PositionYalms = new Vector3(tankAllyXZ.X, 0f, tankAllyXZ.Y)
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
    public void OwnedIds_MatchVerifiedE10N_AndExcludeSavageIds()
    {
        var loaded = LoadScript(out var tempDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            ulong frameIdx = 1UL;

            Step(module, tracker, sink, 1_000L, ref frameIdx, new Vector2(100f, 106f), new Vector2(100f, 92f), MakeBoss(new Vector2(100f, 100f)), Array.Empty<CombatEvent>());

            var bounds = module.CurrentBounds.ToArenaBounds();
            Assert.Equal(ArenaBoundsKind.Rect, bounds.Kind);
            Assert.Equal(new Vector2(100f, 100f), bounds.Center);
            Assert.Equal(20f, bounds.Param1, 2);
            Assert.Equal(20f, bounds.Param2, 2);

            uint[] expectedActions =
            [
                AidRightGigaSlash, AidRightShadowSlash, AidLeftGigaSlash, AidLeftShadowSlash,
                AidForwardImplosion, AidForwardShadowImplosion, AidBackwardImplosion, AidBackwardShadowImplosion,
                AidDistantScream, AidThroneOfShadow, AidShadowsEdgeHit, AidBarbsOfAgonyNoOmen,
                AidVoidPulse, AidShadowyEruption, AidDeepshadowNova, AidShadowsEdgeCast,
                AidCloakOfShadowsHit, AidBarbsOfAgonyOmen, AidUmbraSmashCast,
                22192u, 22198u, 22201u, 22220u, 22228u, 22230u, 22235u, 22237u, 22242u, 22245u, 22339u, 23309u
            ];
            for (var i = 0; i < expectedActions.Length; i++)
                Assert.True(ContainsId(sink.EngineOwnedActionIds, expectedActions[i]), $"Missing owned ActionId {expectedActions[i]}");

            Assert.False(ContainsId(sink.EngineOwnedActionIds, AidAutoAttack));
            Assert.True(ContainsId(sink.EngineOwnedHeadmarkerIds, IconShadowsEdge));
            Assert.True(ContainsId(sink.EngineOwnedTetherIds, TetherShadowWarrior));

            // Strictly zero E10S Savage ID contamination.
            uint[] savageIds =
            [
                22204u, 22207u, 22210u, 22213u, 22216u, 22217u, 22218u, 22219u,
                22221u, 22222u, 22223u, 22224u, 22225u, 22226u, 22227u,
                22243u, 22244u, 22246u, 22248u, 22249u, 22255u, 22258u,
                23308u, 23310u, 23314u, 23315u, 23316u, 23335u, 23340u, 23466u
            ];
            for (var i = 0; i < savageIds.Length; i++)
                Assert.False(ContainsId(sink.EngineOwnedActionIds, savageIds[i]), $"E10S ID {savageIds[i]} leaked into E10N script");
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void ShadowsEdge_Icon230_Emits50x4RectFromBoss_AndClearsOn22229()
    {
        var loaded = LoadScript(out var tempDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            ulong frameIdx = 1UL;
            ulong seq = 1UL;
            var bossPos = new Vector2(100f, 100f);
            var tankPos = new Vector2(100f, 92f);

            Step(module, tracker, sink, 160_000L, ref frameIdx, new Vector2(100f, 106f), tankPos, MakeBoss(bossPos), Array.Empty<CombatEvent>());

            Step(module, tracker, sink, 162_650L, ref frameIdx, new Vector2(100f, 106f), tankPos,
                MakeBoss(bossPos, isCasting: true, castActionId: AidShadowsEdgeCast, castRemainingMs: 4_000L),
                [
                    new CombatEvent(CombatEventKind.Headmarker, BossEntityId, IconShadowsEdge, 162_650L, 0, seq++, TargetObjectId: TankAllyId),
                    new CombatEvent(CombatEventKind.CastStarted, BossEntityId, AidShadowsEdgeCast, 162_730L, 0, seq++, TargetObjectId: BossEntityId)
                ]);

            // At 166.90s (4.25s after HM 230, right before 22229 resolves at 4.30s): rect hazard must still be active.
            var now = Step(module, tracker, sink, 166_900L, ref frameIdx, new Vector2(100f, 106f), tankPos, MakeBoss(bossPos), Array.Empty<CombatEvent>());
            Assert.Equal(1, sink.Hazards.Length);
            Assert.Equal(HazardKind.Rect, sink.Hazards[0].Kind);
            Assert.Equal(bossPos, sink.Hazards[0].Origin);
            Assert.Equal(50f, sink.Hazards[0].Param1, 2);
            Assert.Equal(4f, sink.Hazards[0].Param2, 2);
            Assert.Equal(AidShadowsEdgeHit, sink.HazardMeta[0].ActionId);
            Assert.True(sink.Hazards[0].EndSec - now <= 0.5f);
            Assert.Contains(TankAllyId, sink.LiveTankBusterTargetIds.ToArray());

            // Clearing on boss ActionEffect 22229 removes the bait cleanly.
            Step(module, tracker, sink, 166_950L, ref frameIdx, new Vector2(100f, 106f), tankPos, MakeBoss(bossPos),
                [
                    new CombatEvent(CombatEventKind.ActionEffect, BossEntityId, AidShadowsEdgeHit, 166_950L, 0, seq++, TargetObjectId: TankAllyId)
                ]);
            Assert.Equal(0, sink.Hazards.Length);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void DistantScream_Emits12yRadialKnockback_AndClearsOnFinish()
    {
        var loaded = LoadScript(out var tempDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            ulong frameIdx = 1UL;
            ulong seq = 1UL;
            var bossPos = new Vector2(100f, 100f);

            Step(module, tracker, sink, 224_000L, ref frameIdx, new Vector2(97f, 104f), new Vector2(100f, 95f), MakeBoss(bossPos), Array.Empty<CombatEvent>());
            Step(module, tracker, sink, 225_000L, ref frameIdx, new Vector2(97f, 104f), new Vector2(100f, 95f),
                MakeBoss(bossPos, isCasting: true, castActionId: AidDistantScream, castRemainingMs: 5_500L),
                [
                    new CombatEvent(CombatEventKind.CastStarted, BossEntityId, AidDistantScream, 225_000L, 0, seq++, TargetObjectId: BossEntityId)
                ]);

            Assert.Equal(1, sink.Knockbacks.Length);
            Assert.Equal(AidDistantScream, sink.Knockbacks[0].ActionId);
            Assert.Equal(12f, sink.Knockbacks[0].DistanceYalms, 2);
            Assert.True(sink.Knockbacks[0].IsRadial);

            Step(module, tracker, sink, 230_540L, ref frameIdx, new Vector2(97f, 104f), new Vector2(100f, 95f), MakeBoss(bossPos),
                [
                    new CombatEvent(CombatEventKind.CastFinished, BossEntityId, AidDistantScream, 230_540L, 0, seq++, TargetObjectId: BossEntityId)
                ]);
            Assert.Equal(0, sink.Knockbacks.Length);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void ExplicitCastDurations_AndHints_MatchLumina_AndResetCleanly()
    {
        var loaded = LoadScript(out var tempDir);
        try
        {
            var module = Assert.IsAssignableFrom<EcsEncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            ulong frameIdx = 1UL;
            ulong seq = 1UL;
            var bossPos = new Vector2(100f, 100f);

            // Verify blueprint carries explicit Lumina durations (not default 4.0s) and 23334 ER=60.
            var actions = module.Blueprint.Actions;
            AssertActionDuration(actions, AidThroneOfShadow, 16f, 6.5f);
            AssertActionDuration(actions, AidShadowyEruption, 6f, 3.0f);
            AssertActionDuration(actions, AidCloakOfShadowsHit, 20f, 7.5f);
            AssertActionDuration(actions, AidBarbsOfAgonyNoOmen, 70f, 6.0f);
            AssertActionDuration(actions, AidBarbsOfAgonyOmen, 60f, 6.0f);
            AssertActionDuration(actions, AidForwardImplosion, 70f, 6.0f);
            AssertActionDuration(actions, AidRightGigaSlash, 70f, 6.0f);

            Step(module, tracker, sink, 35_000L, ref frameIdx, new Vector2(100f, 106f), new Vector2(100f, 92f), MakeBoss(bossPos), Array.Empty<CombatEvent>());

            // Deepshadow Nova raidwide hint & Tether 131 emission must not create spurious hazards.
            Step(module, tracker, sink, 37_300L, ref frameIdx, new Vector2(100f, 106f), new Vector2(100f, 92f),
                MakeBoss(bossPos, isCasting: true, castActionId: AidDeepshadowNova, castRemainingMs: 5_500L),
                [
                    new CombatEvent(CombatEventKind.CastStarted, BossEntityId, AidDeepshadowNova, 37_300L, 0, seq++, TargetObjectId: BossEntityId)
                ]);
            Assert.NotNull(sink.NextRaidwideInSec);
            Assert.True(float.IsFinite(sink.NextRaidwideInSec.Value));
            Assert.Contains(AidDeepshadowNova, sink.KnownRaidwideActionIds.ToArray());

            // Verify no-Omen Barbs of Agony 22233 spawns 70y half-room cone and clears on ResetRun.
            Step(module, tracker, sink, 95_310L, ref frameIdx, new Vector2(100f, 106f), new Vector2(100f, 92f),
                MakeBoss(bossPos, isCasting: true, castActionId: AidBarbsOfAgonyNoOmen, castRemainingMs: 6_000L),
                [
                    new CombatEvent(CombatEventKind.CastStarted, BossEntityId, AidBarbsOfAgonyNoOmen, 95_310L, 0, seq++, TargetObjectId: BossEntityId)
                ]);
            Assert.Equal(1, sink.Hazards.Length);
            Assert.Equal(HazardKind.Cone, sink.Hazards[0].Kind);
            Assert.Equal(70f, sink.Hazards[0].Param1, 2);
            Assert.Equal(AidBarbsOfAgonyNoOmen, sink.HazardMeta[0].ActionId);

            module.ResetRun();
            Step(module, tracker, sink, 95_400L, ref frameIdx, new Vector2(100f, 106f), new Vector2(100f, 92f), MakeBoss(bossPos), Array.Empty<CombatEvent>());
            Assert.Equal(0, sink.Hazards.Length);
            Assert.Equal(0, sink.Knockbacks.Length);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    private static void AssertActionDuration(IReadOnlyList<ActionFact> actions, uint actionId, float expectedParam1, float expectedDurationSec)
    {
        for (var i = 0; i < actions.Count; i++)
        {
            if (actions[i].ActionId != actionId)
                continue;
            Assert.Equal(expectedParam1, actions[i].Param1, 2);
            Assert.Equal(expectedDurationSec, actions[i].DefaultDurationSec, 2);
            return;
        }
        Assert.Fail($"ActionId {actionId} missing from blueprint.");
    }
}
