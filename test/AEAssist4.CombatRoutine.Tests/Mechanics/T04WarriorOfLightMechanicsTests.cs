using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Mechanics;

/// <summary>
/// Unit regression tests for <c>t04warrioroflight</c> (The Seat of Sacrifice Normal, Territory 922, CFC 738):
/// verifies three-bucket ownership across P1/P2, zero Ex6 ID contamination (including 20284u),
/// clean Omen actions left unowned for AutoHazardSensor (20245/20272), explicit Lumina cast durations,
/// removal of phantom cones on CT=1 shells 20290/21076, raised HM 161 stack window (2.0s -> 5.1s),
/// Bitter End tankbuster hint, Suiton knockback, Brimstone Earth 8.0s AoE, and ResetRun cleanup.
/// </summary>
public sealed class T04WarriorOfLightMechanicsTests
{
    private const uint TerritoryT04 = 922u;
    private const uint OidBossP1 = 0x2DDDu;
    private const uint OidBossP2 = 0x2DDEu;

    private const uint AidAbsoluteHolyResolve = 20237u;
    private const uint AidCoruscanceCircle = 20240u;
    private const uint AidCoruscanceDonut = 20241u;
    private const uint AidRendingEarthAuto = 20245u;
    private const uint AidRadiantMeteor = 20251u;
    private const uint AidSuitonSan = 20252u;
    private const uint AidKatonSan = 20253u;
    private const uint AidBrimstoneEarth = 20254u;
    private const uint AidDelugeOfDeath = 20256u;
    private const uint AidMeteorBurstTower = 20258u;
    private const uint AidPerfectDecimation = 20259u;
    private const uint AidFlareBreath = 20260u;
    private const uint AidCauterize = 20261u;
    private const uint AidTerrorUnleashed = 20263u;
    private const uint AidBitterEnd = 20264u;
    private const uint AidElddragonDive = 20265u;
    private const uint AidSolemnConfiteor = 20266u;
    private const uint AidFrogSongAuto = 20272u;
    private const uint AidSwordOfLightShell = 20290u;
    private const uint AidKnockbackArrowHelper = 20296u;
    private const uint AidImbuedCircle = 20299u;
    private const uint AidImbuedDonut = 20300u;
    private const uint AidRadiantBraverShell = 21076u;
    private const uint AidQuintessence = 21297u;
    private const uint AidUltimateCrossover = 21628u;

    private const uint IconDelugeOfDeath = 87u;
    private const uint IconAbsoluteHoly = 161u;
    private const uint IconRadiantBraver = 234u;
    private const uint TetherFlareBreath = 17u;

    private const ulong SelfPlayerId = 0x1000_0001UL;
    private const ulong Ally1Id = 0x1000_0002UL;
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
        tempCacheDir = Path.Combine(Path.GetTempPath(), $"ae4_t04wol_test_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempCacheDir);
        var scriptPath = Path.Combine(
            FindRepoRoot(), "data", "packs", "_official", "duties", "t04warrioroflight", "scripts", "T04warrioroflightEncounterScript.cs");
        var compiler = new EncounterScriptCompiler();
        var loaded = compiler.CompileFromFiles([scriptPath], tempCacheDir);
        Assert.True(loaded.Succeeded, $"t04warrioroflight script compile failed: {loaded.ErrorSummary}");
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
        uint dataId,
        Vector2 posXZ,
        bool isCasting = false,
        uint? castActionId = null,
        long? castRemainingMs = null) => new(
        ObjectId: BossEntityId,
        DataId: dataId,
        Category: CombatEntityCategory.Hostile,
        PositionYalms: new Vector3(posXZ.X, 0f, posXZ.Y),
        HitboxRadiusYalms: 4f,
        FacingRadians: 0f,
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
        CurrentTargetObjectId: SelfPlayerId)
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
        EntitySnapshot boss,
        CombatEvent[] events)
    {
        var frame = new CombatFrame
        {
            Header = new CombatFrameHeader(nowMs, TerritoryT04, frameIdx++),
            Player = new PlayerSnapshot(
                ObjectId: SelfPlayerId,
                JobId: JobId.Paladin,
                Level: 100,
                PositionYalms: new Vector3(playerXZ.X, 0f, playerXZ.Y),
                FacingRadians: 0f,
                CurrentHp: 150_000u,
                MaxHp: 150_000u,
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
            Entities = new EntitySnapshot[] { boss },
            Party = new PartyMemberSnapshot[]
            {
                new(0, SelfPlayerId, JobId.Paladin, 100, 150_000u, 150_000u, 10_000u, 10_000u, false)
                {
                    Role = JobRole.Tank,
                    PositionYalms = new Vector3(playerXZ.X, 0f, playerXZ.Y)
                },
                new(1, Ally1Id, JobId.WhiteMage, 100, 120_000u, 120_000u, 10_000u, 10_000u, false)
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

    private static EncounterModule ActivateBoss(MultiBossEncounterScript script, uint bossOid, Vector2 playerXZ, Vector2 allyXZ, Vector2 bossXZ)
    {
        var player = new EncounterActor
        {
            EntityId = SelfPlayerId,
            Category = CombatEntityCategory.PartyMember,
            PositionYalms = new Vector3(playerXZ.X, 0f, playerXZ.Y),
            HitboxRadius = 0.5f,
            IsPlayer = true,
            IsLocalPlayer = true,
            IsTargetable = true,
            InCombat = true,
            CurrentHp = 150_000u,
            MaxHp = 150_000u,
            Role = JobRole.Tank,
            PartySlot = 0
        };
        var ally = new EncounterActor
        {
            EntityId = Ally1Id,
            Category = CombatEntityCategory.PartyMember,
            PositionYalms = new Vector3(allyXZ.X, 0f, allyXZ.Y),
            HitboxRadius = 0.5f,
            IsPlayer = true,
            IsTargetable = true,
            InCombat = true,
            CurrentHp = 120_000u,
            MaxHp = 120_000u,
            Role = JobRole.Healer,
            PartySlot = 1
        };
        var boss = new EncounterActor
        {
            EntityId = BossEntityId,
            DataId = bossOid,
            Category = CombatEntityCategory.Hostile,
            PositionYalms = new Vector3(bossXZ.X, 0f, bossXZ.Y),
            HitboxRadius = 4f,
            IsHostile = true,
            IsTargetable = true,
            InCombat = true,
            CurrentHp = 10_000_000u,
            MaxHp = 10_000_000u
        };
        EncounterActor[] party = [player, ally];
        EncounterActor[] actors = [boss];
        var syncView = new EncounterWorldView
        {
            NowSec = 0f,
            DeltaSec = 0.1f,
            TerritoryId = TerritoryT04,
            PhaseId = "default",
            Player = player,
            PlayerSlot = 0,
            PrimaryBoss = boss,
            HasPrimaryBoss = true,
            Party = party,
            Actors = actors,
            Statuses = Array.Empty<EncounterStatus>(),
            Arena = ArenaBoundsSpec.Unbounded(),
            RunState = new EncounterRunState()
        };
        var module = script.SyncActiveBoss(in syncView);
        Assert.NotNull(module);
        return module;
    }

    [Fact]
    public void OwnedIds_MatchT04Normal_ExcludeEx6_AndKeepAutoSensedOmens()
    {
        var loaded = LoadScript(out var tempDir);
        try
        {
            var script = Assert.IsAssignableFrom<MultiBossEncounterScript>(loaded.Script);
            var active = ActivateBoss(script, OidBossP1, new Vector2(100f, 106f), new Vector2(108f, 100f), new Vector2(100f, 100f));
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            ulong frameIdx = 1UL;

            Step(active, tracker, sink, 1_000L, ref frameIdx, new Vector2(100f, 106f), new Vector2(108f, 100f),
                MakeBoss(OidBossP1, new Vector2(100f, 100f)), Array.Empty<CombatEvent>());

            var bounds = sink.ArenaBounds;
            Assert.Equal(ArenaBoundsKind.Rect, bounds.Kind);
            Assert.Equal(new Vector2(100f, 100f), bounds.Center);
            Assert.Equal(20f, bounds.Param1, 2);
            Assert.Equal(20f, bounds.Param2, 2);

            uint[] expectedActions =
            [
                AidAbsoluteHolyResolve, AidCoruscanceCircle, AidCoruscanceDonut, AidRadiantMeteor,
                AidSuitonSan, AidKatonSan, AidBrimstoneEarth, AidDelugeOfDeath, AidMeteorBurstTower,
                AidPerfectDecimation, AidFlareBreath, AidCauterize, AidTerrorUnleashed, AidBitterEnd,
                AidElddragonDive, AidSolemnConfiteor, AidSwordOfLightShell, AidKnockbackArrowHelper,
                AidImbuedCircle, AidImbuedDonut, AidRadiantBraverShell, AidQuintessence, AidUltimateCrossover
            ];
            for (var i = 0; i < expectedActions.Length; i++)
                Assert.True(ContainsId(sink.EngineOwnedActionIds, expectedActions[i]), $"Missing owned ActionId {expectedActions[i]}");

            // Clean Omen actions intentionally left to AutoHazardSensor.
            Assert.False(ContainsId(sink.EngineOwnedActionIds, AidRendingEarthAuto));
            Assert.False(ContainsId(sink.EngineOwnedActionIds, AidFrogSongAuto));

            // Headmarkers & tether.
            Assert.True(ContainsId(sink.EngineOwnedHeadmarkerIds, IconDelugeOfDeath));
            Assert.True(ContainsId(sink.EngineOwnedHeadmarkerIds, IconAbsoluteHoly));
            Assert.True(ContainsId(sink.EngineOwnedHeadmarkerIds, IconRadiantBraver));
            Assert.True(ContainsId(sink.EngineOwnedTetherIds, TetherFlareBreath));

            // Strictly zero Ex6 Extreme ID contamination (including 20284u).
            uint[] ex6Ids =
            [
                20202u, 20209u, 20210u, 20221u, 20222u, 20223u, 20226u,
                20230u, 20231u, 20233u, 20234u, 20235u, 20236u, 20284u, 20297u, 20298u, 20826u
            ];
            for (var i = 0; i < ex6Ids.Length; i++)
                Assert.False(ContainsId(sink.EngineOwnedActionIds, ex6Ids[i]), $"Ex6 ID {ex6Ids[i]} leaked into T04 Normal script");
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void AbsoluteHoly_Icon161_StaysActiveForFiveSeconds_WithConfirmationHysteresis()
    {
        var loaded = LoadScript(out var tempDir);
        try
        {
            var script = Assert.IsAssignableFrom<MultiBossEncounterScript>(loaded.Script);
            var active = ActivateBoss(script, OidBossP1, new Vector2(100f, 106f), new Vector2(108f, 100f), new Vector2(100f, 100f));
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            ulong frameIdx = 1UL;
            ulong seq = 1UL;
            var bossPos = new Vector2(100f, 100f);
            var allyPos = new Vector2(108f, 100f);

            Step(active, tracker, sink, 10_000L, ref frameIdx, new Vector2(100f, 106f), allyPos,
                MakeBoss(OidBossP1, bossPos), Array.Empty<CombatEvent>());

            Step(active, tracker, sink, 11_000L, ref frameIdx, new Vector2(100f, 106f), allyPos,
                MakeBoss(OidBossP1, bossPos),
                [
                    new CombatEvent(CombatEventKind.Headmarker, BossEntityId, IconAbsoluteHoly, 11_000L, 0, seq++, TargetObjectId: Ally1Id)
                ]);
            Assert.True(sink.HasGoal);
            Assert.True(sink.HasPartyStackSubmission);

            // At +4.8s (would have expired under old 2.0s duration!), stack goal must still be active and confirmed.
            Step(active, tracker, sink, 15_800L, ref frameIdx, new Vector2(100f, 106f), allyPos,
                MakeBoss(OidBossP1, bossPos), Array.Empty<CombatEvent>());
            Assert.True(sink.HasGoal);
            Assert.True(sink.Goal.IsPartyStack);
            Assert.Equal(allyPos, sink.Goal.TargetPosition);

            Step(active, tracker, sink, 16_100L, ref frameIdx, new Vector2(100f, 106f), allyPos,
                MakeBoss(OidBossP1, bossPos),
                [
                    new CombatEvent(CombatEventKind.ActionEffect, BossEntityId, AidAbsoluteHolyResolve, 16_100L, 0, seq++, TargetObjectId: Ally1Id)
                ]);
            Assert.False(sink.HasGoal);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void RemovedPhantomShellCones_AndExplicitDurations_AndHints_WorkInP1AndP2()
    {
        var loaded = LoadScript(out var tempDir);
        try
        {
            var script = Assert.IsAssignableFrom<MultiBossEncounterScript>(loaded.Script);
            var activeP1 = ActivateBoss(script, OidBossP1, new Vector2(100f, 106f), new Vector2(108f, 100f), new Vector2(100f, 100f));
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            ulong frameIdx = 1UL;
            ulong seq = 1UL;
            var bossPos = new Vector2(100f, 100f);

            Step(activeP1, tracker, sink, 1_000L, ref frameIdx, new Vector2(100f, 106f), new Vector2(108f, 100f),
                MakeBoss(OidBossP1, bossPos), Array.Empty<CombatEvent>());

            // CT=1 shells 20290 and 21076 (without icon 234) must NOT emit phantom static cones.
            Step(activeP1, tracker, sink, 2_000L, ref frameIdx, new Vector2(100f, 106f), new Vector2(108f, 100f),
                MakeBoss(OidBossP1, bossPos, isCasting: true, castActionId: AidSwordOfLightShell, castRemainingMs: 3_000L),
                [
                    new CombatEvent(CombatEventKind.CastStarted, BossEntityId, AidSwordOfLightShell, 2_000L, 0, seq++, TargetObjectId: BossEntityId)
                ]);
            Assert.Equal(0, sink.Hazards.Length);

            // Knockback helper 20296 must NOT trigger a mislabeled Raidwide hint.
            Step(activeP1, tracker, sink, 3_000L, ref frameIdx, new Vector2(100f, 106f), new Vector2(108f, 100f),
                MakeBoss(OidBossP1, bossPos, isCasting: true, castActionId: AidKnockbackArrowHelper, castRemainingMs: 6_000L),
                [
                    new CombatEvent(CombatEventKind.CastStarted, BossEntityId, AidKnockbackArrowHelper, 3_000L, 0, seq++, TargetObjectId: BossEntityId)
                ]);
            Assert.Null(sink.NextRaidwideInSec);

            // Switch to P2 and verify real Raidwide 20265, Brimstone Earth 8.0s, Suiton KB, and ResetRun cleanup.
            var activeP2 = ActivateBoss(script, OidBossP2, new Vector2(100f, 106f), new Vector2(108f, 100f), bossPos);
            Step(activeP2, tracker, sink, 20_000L, ref frameIdx, new Vector2(100f, 106f), new Vector2(108f, 100f),
                MakeBoss(OidBossP2, bossPos, isCasting: true, castActionId: AidElddragonDive, castRemainingMs: 5_000L),
                [
                    new CombatEvent(CombatEventKind.CastStarted, BossEntityId, AidElddragonDive, 20_000L, 0, seq++, TargetObjectId: BossEntityId)
                ]);
            Assert.NotNull(sink.NextRaidwideInSec);
            Assert.True(float.IsFinite(sink.NextRaidwideInSec.Value));
            Assert.Contains(AidElddragonDive, sink.KnownRaidwideActionIds.ToArray());

            // Brimstone Earth 20254 stays active past old 4.0s default (explicit 8.0s).
            Step(activeP2, tracker, sink, 30_000L, ref frameIdx, new Vector2(100f, 106f), new Vector2(108f, 100f),
                MakeBoss(OidBossP2, bossPos, isCasting: true, castActionId: AidBrimstoneEarth, castRemainingMs: 8_000L),
                [
                    new CombatEvent(CombatEventKind.CastStarted, BossEntityId, AidBrimstoneEarth, 30_000L, 0, seq++, TargetObjectId: BossEntityId)
                ]);
            Step(activeP2, tracker, sink, 35_000L, ref frameIdx, new Vector2(100f, 106f), new Vector2(108f, 100f),
                MakeBoss(OidBossP2, bossPos, isCasting: true, castActionId: AidBrimstoneEarth, castRemainingMs: 3_000L),
                Array.Empty<CombatEvent>());
            Assert.Equal(1, sink.Hazards.Length);
            Assert.Equal(HazardKind.Circle, sink.Hazards[0].Kind);
            Assert.Equal(6f, sink.Hazards[0].Param1, 2);
            Assert.Equal(AidBrimstoneEarth, sink.HazardMeta[0].ActionId);

            // Suiton knockback 20252 and ResetRun cleanup.
            Step(activeP2, tracker, sink, 40_000L, ref frameIdx, new Vector2(100f, 106f), new Vector2(108f, 100f),
                MakeBoss(OidBossP2, bossPos, isCasting: true, castActionId: AidSuitonSan, castRemainingMs: 6_000L),
                [
                    new CombatEvent(CombatEventKind.CastStarted, BossEntityId, AidSuitonSan, 40_000L, 0, seq++, TargetObjectId: BossEntityId)
                ]);
            Assert.Equal(1, sink.Knockbacks.Length);
            Assert.Equal(30f, sink.Knockbacks[0].DistanceYalms, 2);
            Assert.False(sink.Knockbacks[0].IsRadial);

            script.ResetRun();
            activeP2 = ActivateBoss(script, OidBossP2, new Vector2(100f, 106f), new Vector2(108f, 100f), bossPos);
            Step(activeP2, tracker, sink, 40_100L, ref frameIdx, new Vector2(100f, 106f), new Vector2(108f, 100f),
                MakeBoss(OidBossP2, bossPos), Array.Empty<CombatEvent>());
            Assert.Equal(0, sink.Hazards.Length);
            Assert.Equal(0, sink.Knockbacks.Length);
            Assert.False(sink.HasGoal);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }
}
