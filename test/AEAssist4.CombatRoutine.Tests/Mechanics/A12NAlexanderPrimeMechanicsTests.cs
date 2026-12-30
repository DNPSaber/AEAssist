using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Mechanics;

/// <summary>
/// Unit regression tests for <c>a12nalexanderprime</c> (Alexander - The Soul of the Creator, Territory 583, CFC 189):
/// verifies Circle(0,0,26) bounds, three-bucket ownership (excluding auto-attacks and A12S-only IDs/icons/tethers),
/// Gravitational Anomaly 5.0s delayed snapshot, Sacrament 60x8 cross AoE, Communion Tether 54u 7.0s bait,
/// HM 30u (5.8s) / HM 62u (9.3s) / HM 16u (13.8s) windows, boss-scoped Divine Spear cleave, and ResetRun cleanup.
/// </summary>
public sealed class A12NAlexanderPrimeMechanicsTests
{
    private const uint TerritoryA12N = 583u;
    private const uint OidAlexanderPrime = 0x180Eu;
    private const uint OidGeneralsMight = 0x1810u;
    private const uint OidAlexanderHelper = 0x1813u;

    private const uint AidChronofoil = 6650u;
    private const uint AidTimegate = 6659u;
    private const uint AidSummonAlexander = 6666u;
    private const uint AidDivineJudgmentVisual = 6680u;
    private const uint AidDivineSpear = 6883u;
    private const uint AidPunishingHeat = 6884u;
    private const uint AidSacramentCast = 6885u;
    private const uint AidSacramentResolve = 6886u;
    private const uint AidMegaHoly = 6887u;
    private const uint AidBlazingScourgeCast = 6888u;
    private const uint AidBlazingScourgeResolve = 6889u;
    private const uint AidGravitationalAnomalyShell = 6890u;
    private const uint AidGravitationalAnomaly = 6891u;
    private const uint AidSmash = 6892u;
    private const uint AidAlmostHoly = 6893u;
    private const uint AidWillOfTheCreator = 6894u;
    private const uint AidDivineJudgment = 6895u;
    private const uint AidTemporalStasis = 6896u;
    private const uint AidPlaintOfSeverity = 6897u;
    private const uint AidPlaintOfSolidarity = 6898u;
    private const uint AidCommunion = 6908u;

    private const uint IconAggravatedAssault = 16u;
    private const uint IconBlazingScourge = 30u;
    private const uint IconSolidarityStack = 62u;
    private const uint TetherCommunion = 54u;

    private const ulong SelfPlayerId = 0x1000_0001UL;
    private const ulong Ally1Id = 0x1000_0002UL;
    private const ulong BossEntityId = 0x4000_0100UL;
    private const ulong HelperEntityId = 0x4000_0150UL;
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
        tempCacheDir = Path.Combine(Path.GetTempPath(), $"ae4_a12nalexanderprime_test_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempCacheDir);
        var scriptPath = Path.Combine(
            FindRepoRoot(), "data", "packs", "_official", "duties", "a12nalexanderprime", "scripts", "A12nalexanderprimeEncounterScript.cs");
        var compiler = new EncounterScriptCompiler();
        var loaded = compiler.CompileFromFiles([scriptPath], tempCacheDir);
        Assert.True(loaded.Succeeded, $"a12nalexanderprime script compile failed: {loaded.ErrorSummary}");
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
        CurrentHp: 3_000_000u,
        MaxHp: 3_000_000u,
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
            Header = new CombatFrameHeader(nowMs, TerritoryA12N, frameIdx++),
            Player = new PlayerSnapshot(
                ObjectId: SelfPlayerId,
                JobId: JobId.Paladin,
                Level: 60,
                PositionYalms: new Vector3(playerXZ.X, 0f, playerXZ.Y),
                FacingRadians: 0f,
                CurrentHp: 25_000u,
                MaxHp: 25_000u,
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
                new(0, SelfPlayerId, JobId.Paladin, 60, 25_000u, 25_000u, 10_000u, 10_000u, false)
                {
                    Role = JobRole.Tank,
                    PositionYalms = new Vector3(playerXZ.X, 0f, playerXZ.Y)
                },
                new(1, Ally1Id, JobId.WhiteMage, 60, 18_000u, 18_000u, 10_000u, 10_000u, false)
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
    public void OwnedIds_AndBounds_ExcludeAutoAttacksAndA12sIds()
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
                new EntitySnapshot[] { MakeNpc(BossEntityId, OidAlexanderPrime, new Vector2(0f, 0f)) },
                Array.Empty<CombatEvent>());

            var bounds = sink.ArenaBounds;
            Assert.Equal(ArenaBoundsKind.Circle, bounds.Kind);
            Assert.Equal(new Vector2(0f, 0f), bounds.Center);
            Assert.Equal(26f, bounds.Param1, 2);
            Assert.True(bounds.ContainsRawPoint(new Vector2(25f, 0f)));
            Assert.False(bounds.ContainsRawPoint(new Vector2(27.5f, 0f)));

            uint[] expectedOwned =
            [
                AidChronofoil, AidTimegate, AidSummonAlexander, AidDivineJudgmentVisual,
                AidDivineSpear, AidPunishingHeat, AidSacramentCast, AidSacramentResolve,
                AidMegaHoly, AidBlazingScourgeCast, AidBlazingScourgeResolve,
                AidGravitationalAnomalyShell, AidGravitationalAnomaly, AidSmash, AidAlmostHoly,
                AidWillOfTheCreator, AidDivineJudgment, AidTemporalStasis,
                AidPlaintOfSeverity, AidPlaintOfSolidarity, AidCommunion
            ];
            for (var i = 0; i < expectedOwned.Length; i++)
                Assert.True(ContainsId(sink.EngineOwnedActionIds, expectedOwned[i]), $"Missing owned ActionId {expectedOwned[i]}");

            uint[] autoAttackIds = [872u, 6499u, 6882u];
            for (var i = 0; i < autoAttackIds.Length; i++)
                Assert.False(ContainsId(sink.EngineOwnedActionIds, autoAttackIds[i]), $"Auto-attack {autoAttackIds[i]} should stay unowned");

            uint[] forbiddenA12sIds =
            [
                6631u, 6632u, 6633u, 6634u, 6635u, 6636u, 6637u, 6638u, 6639u, 6640u,
                6641u, 6642u, 6649u, 6651u, 6652u, 6654u, 6655u, 6660u, 6662u, 6664u, 6669u, 6674u, 6676u, 6677u
            ];
            for (var i = 0; i < forbiddenA12sIds.Length; i++)
                Assert.False(ContainsId(sink.EngineOwnedActionIds, forbiddenA12sIds[i]), $"A12S ID {forbiddenA12sIds[i]} leaked");

            Assert.True(ContainsId(sink.EngineOwnedHeadmarkerIds, IconAggravatedAssault));
            Assert.True(ContainsId(sink.EngineOwnedHeadmarkerIds, IconBlazingScourge));
            Assert.True(ContainsId(sink.EngineOwnedHeadmarkerIds, IconSolidarityStack));
            Assert.False(ContainsId(sink.EngineOwnedHeadmarkerIds, 23u));

            Assert.True(ContainsId(sink.EngineOwnedTetherIds, TetherCommunion));
            Assert.False(ContainsId(sink.EngineOwnedTetherIds, 28u));
            Assert.False(ContainsId(sink.EngineOwnedTetherIds, 29u));
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void SimpleAoe_Gravity5s_AndSacramentCross60x8_5s_ClearOnCastFinished()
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
                new Vector2(6f, 6f), new Vector2(10f, 0f),
                new EntitySnapshot[]
                {
                    MakeNpc(BossEntityId, OidAlexanderPrime, new Vector2(0f, 0f), facingRad: 0f),
                    MakeNpc(HelperEntityId, OidAlexanderHelper, new Vector2(-10f, 5f))
                },
                [
                    new CombatEvent(CombatEventKind.CastStarted, HelperEntityId, AidGravitationalAnomaly, 10_000L, 0, seq++, TargetObjectId: HelperEntityId)
                    {
                        EffectPositionYalms = new Vector3(-10f, 0f, 5f)
                    },
                    new CombatEvent(CombatEventKind.CastStarted, BossEntityId, AidSacramentCast, 10_000L, 0, seq++, TargetObjectId: BossEntityId)
                ]);

            var hasGravity = false;
            var hasCross = false;
            for (var i = 0; i < sink.Hazards.Length; i++)
            {
                var h = sink.Hazards[i];
                if (sink.HazardMeta[i].ActionId == AidGravitationalAnomaly)
                {
                    hasGravity = true;
                    Assert.Equal(HazardKind.Circle, h.Kind);
                    Assert.Equal(8f, h.Param1, 2);
                    Assert.Equal(new Vector2(-10f, 5f), h.Origin);
                    Assert.Equal(5.0f, h.EndSec - nowSec, 2);
                    Assert.True(h.StartSec >= h.EndSec - 0.5f);
                }
                else if (sink.HazardMeta[i].ActionId == AidSacramentCast)
                {
                    hasCross = true;
                    Assert.Equal(HazardKind.Cross, h.Kind);
                    Assert.Equal(60f, h.Param1, 2);
                    Assert.Equal(8f, h.Param2, 2);
                    Assert.Equal(new Vector2(0f, 0f), h.Origin);
                    Assert.Equal(5.0f, h.EndSec - nowSec, 2);
                }
            }
            Assert.True(hasGravity && hasCross);

            Step(module, tracker, sink, 15_000L, ref frameIdx,
                new Vector2(6f, 6f), new Vector2(10f, 0f),
                new EntitySnapshot[]
                {
                    MakeNpc(BossEntityId, OidAlexanderPrime, new Vector2(0f, 0f)),
                    MakeNpc(HelperEntityId, OidAlexanderHelper, new Vector2(-10f, 5f))
                },
                [
                    new CombatEvent(CombatEventKind.CastFinished, HelperEntityId, AidGravitationalAnomaly, 15_000L, 0, seq++, TargetObjectId: HelperEntityId),
                    new CombatEvent(CombatEventKind.CastFinished, BossEntityId, AidSacramentCast, 15_000L, 0, seq++, TargetObjectId: BossEntityId)
                ]);

            Assert.Equal(0, sink.Hazards.Length);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void CommunionTether54_AndBlazingScourge30_CoverRealFflogsDurations()
    {
        using var loaded = LoadScript(out var tempDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            ulong frameIdx = 1UL;
            ulong seq = 1UL;

            var startSec = Step(module, tracker, sink, 20_000L, ref frameIdx,
                new Vector2(-8f, 0f), new Vector2(12f, 0f),
                new EntitySnapshot[]
                {
                    MakeNpc(BossEntityId, OidAlexanderPrime, new Vector2(0f, 0f)),
                    MakeNpc(HelperEntityId, OidAlexanderHelper, new Vector2(0f, 0f))
                },
                [
                    new CombatEvent(CombatEventKind.Tether, HelperEntityId, TetherCommunion, 20_000L, 0, seq++, TargetObjectId: Ally1Id),
                    new CombatEvent(CombatEventKind.Headmarker, BossEntityId, IconBlazingScourge, 20_000L, 0, seq++, TargetObjectId: Ally1Id)
                ]);

            var hasCommunion = false;
            var hasScourge = false;
            for (var i = 0; i < sink.Hazards.Length; i++)
            {
                if (sink.HazardMeta[i].ActionId == AidCommunion)
                {
                    hasCommunion = true;
                    Assert.Equal(HazardKind.Circle, sink.Hazards[i].Kind);
                    Assert.Equal(4f, sink.Hazards[i].Param1, 2);
                    Assert.Equal(7.0f, sink.Hazards[i].EndSec - startSec, 2);
                }
                else if (sink.HazardMeta[i].ActionId == AidBlazingScourgeResolve)
                {
                    hasScourge = true;
                    Assert.Equal(HazardKind.Circle, sink.Hazards[i].Kind);
                    Assert.Equal(4f, sink.Hazards[i].Param1, 2);
                    Assert.Equal(5.8f, sink.Hazards[i].EndSec - startSec, 2);
                }
            }
            Assert.True(hasCommunion && hasScourge);

            // At +5.5s (past legacy 5.0f/5.1f limits), BOTH must still be active.
            Step(module, tracker, sink, 25_500L, ref frameIdx,
                new Vector2(-8f, 0f), new Vector2(12f, 0f),
                new EntitySnapshot[]
                {
                    MakeNpc(BossEntityId, OidAlexanderPrime, new Vector2(0f, 0f)),
                    MakeNpc(HelperEntityId, OidAlexanderHelper, new Vector2(0f, 0f))
                },
                Array.Empty<CombatEvent>());

            var communionAlive = false;
            var scourgeAlive = false;
            for (var i = 0; i < sink.Hazards.Length; i++)
            {
                if (sink.HazardMeta[i].ActionId == AidCommunion) communionAlive = true;
                if (sink.HazardMeta[i].ActionId == AidBlazingScourgeResolve) scourgeAlive = true;
            }
            Assert.True(communionAlive, "Tether 54 Communion expired before +5.5s.");
            Assert.True(scourgeAlive, "HM 30 Blazing Scourge expired before +5.5s.");
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void TemporalStasisIcons_BossScopedDivineSpear_AndResetRun_WorkCleanly()
    {
        using var loaded = LoadScript(out var tempDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            ulong frameIdx = 1UL;
            ulong seq = 1UL;

            // Add targeting ally must NOT emit 25y Divine Spear cone; only Boss OID emits it.
            Step(module, tracker, sink, 30_000L, ref frameIdx,
                new Vector2(-6f, 6f), new Vector2(10f, 0f),
                new EntitySnapshot[]
                {
                    MakeNpc(AddEntityId, OidGeneralsMight, new Vector2(2f, 0f), currentTargetObjectId: Ally1Id)
                },
                Array.Empty<CombatEvent>());
            for (var i = 0; i < sink.Hazards.Length; i++)
                Assert.NotEqual(AidDivineSpear, sink.HazardMeta[i].ActionId);

            // Boss targeting ally + HM 62u + HM 16u + Raidwide 6887u.
            var startSec = Step(module, tracker, sink, 31_000L, ref frameIdx,
                new Vector2(-6f, 6f), new Vector2(10f, 0f),
                new EntitySnapshot[]
                {
                    MakeNpc(BossEntityId, OidAlexanderPrime, new Vector2(0f, 0f), isCasting: true, castActionId: AidMegaHoly, castRemainingMs: 4_000L, currentTargetObjectId: Ally1Id)
                },
                [
                    new CombatEvent(CombatEventKind.CastStarted, BossEntityId, AidMegaHoly, 31_000L, 0, seq++, TargetObjectId: BossEntityId),
                    new CombatEvent(CombatEventKind.Headmarker, BossEntityId, IconSolidarityStack, 31_000L, 0, seq++, TargetObjectId: Ally1Id),
                    new CombatEvent(CombatEventKind.Headmarker, BossEntityId, IconAggravatedAssault, 31_000L, 0, seq++, TargetObjectId: Ally1Id)
                ]);

            var hasSpear = false;
            var hasSeverity = false;
            for (var i = 0; i < sink.Hazards.Length; i++)
            {
                if (sink.HazardMeta[i].ActionId == AidDivineSpear)
                {
                    Assert.Equal(HazardKind.Cone, sink.Hazards[i].Kind);
                    Assert.Equal(25f, sink.Hazards[i].Param1, 2);
                    hasSpear = true;
                }
                else if (sink.HazardMeta[i].ActionId == AidPlaintOfSeverity)
                {
                    Assert.Equal(HazardKind.Circle, sink.Hazards[i].Kind);
                    Assert.Equal(13.8f, sink.Hazards[i].EndSec - startSec, 2);
                    hasSeverity = true;
                }
            }
            Assert.True(hasSpear, "Expected boss-scoped Divine Spear (6883u) cone cleave.");
            Assert.True(hasSeverity, "Expected HM 16u Plaint of Severity (6897u) 13.8s spread circle.");
            Assert.True(sink.HasGoal);
            Assert.Equal(3.2f, sink.Goal.MaxRangeYalms, 2);
            Assert.Contains(AidMegaHoly, sink.KnownRaidwideActionIds.ToArray());

            module.ResetRun();
            Step(module, tracker, sink, 32_000L, ref frameIdx,
                new Vector2(-6f, 6f), new Vector2(10f, 0f),
                new EntitySnapshot[] { MakeNpc(BossEntityId, OidAlexanderPrime, new Vector2(0f, 0f)) },
                Array.Empty<CombatEvent>());
            Assert.False(sink.HasGoal);
            Assert.Equal(0, sink.Hazards.Length);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }
}
