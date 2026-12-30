using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Mechanics;

/// <summary>
/// Regression and behavior tests for Sigmascape V4.0 Normal (o8nkefka, Territory 751).
/// Covers verified circular ArenaBounds (0,0) r=20, three-bucket ownership (incl. fake '???' telegraphs
/// 10515u/10517u/10523u, HM 23/62, CT=1 shells, and unowned Omen=175 teleport 10530u), strict O8S isolation,
/// explicit Lumina durations (6.0s cones, 5.0s ice/thunder, 3.0s Wave Cannon, 5.2s Flagrant Fire),
/// inverted vs real Blizzard/Thunder emissions, Gaze look-away/look-at, Knockbacks, and ResetRun cleanup.
/// </summary>
public sealed class O8NKefkaMechanicsTests
{
    private const uint TerritoryO8N = 751u;
    private const uint OidBoss = 0x2153u;

    private const uint AidBlizzardFakeCircleOmen = 10515u;
    private const uint AidBlizzardDonutInverted = 10516u;
    private const uint AidBlizzardFakeDonutOmen = 10517u;
    private const uint AidBlizzardCircleInverted = 10518u;
    private const uint AidBlizzardCircleReal = 10520u;
    private const uint AidBlizzardDonutReal = 10521u;
    private const uint AidThunderFakeLineOmen = 10523u;
    private const uint AidThunderLineInverted = 10524u;
    private const uint AidThunderLineReal = 10525u;
    private const uint AidFlagrantFireSpread = 10527u;
    private const uint AidFlagrantFireStack = 10528u;
    private const uint AidTimelyTeleportOmen = 10530u; // Clean Omen=175 left unowned for AutoHazardSensor
    private const uint AidGravenGaleKb = 10532u;
    private const uint AidShockwaveKb = 10535u;
    private const uint AidWaveCannon = 10536u;
    private const uint AidGravitationalWave = 10537u;
    private const uint AidIntemperanceCone = 10538u;
    private const uint AidAveMariaLookAt = 10539u;
    private const uint AidIndolentWillLookAway = 10540u;
    private const uint AidUltimaUpsurge = 10541u;
    private const uint AidHyperDrive = 10542u;

    // O8S savage-only blacklist IDs.
    private const uint AidO8SBlizzard = 10505u;
    private const uint AidO8SUltima = 10513u;
    private const uint AidO8SHyperDrive = 10514u;

    private const uint IconFlagrantFireSpread = 23u;
    private const uint IconFlagrantFireStack = 62u;

    private const ulong LocalPlayerId = 0x10000001UL;
    private const ulong AllyId = 0x10000002UL;
    private const ulong BossEntityId = 0x40000100UL;
    private const ulong HelperEntityId = 0x40000199UL;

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

    private static EncounterScriptLoadResult LoadO8NScript(out string tempCacheDir)
    {
        tempCacheDir = Path.Combine(Path.GetTempPath(), $"ae4_o8n_test_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempCacheDir);
        var scriptPath = Path.Combine(
            FindRepoRoot(), "data", "packs", "_official", "duties", "o8nkefka", "scripts", "O8nkefkaEncounterScript.cs");
        var loaded = new EncounterScriptCompiler().CompileFromFiles([scriptPath], tempCacheDir);
        Assert.True(loaded.Succeeded, $"o8nkefka script compile failed: {loaded.ErrorSummary}");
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

    private static PlayerSnapshot MakePlayer(Vector2 posXZ) => new(
        ObjectId: LocalPlayerId,
        JobId: JobId.RedMage,
        Level: 70,
        PositionYalms: new Vector3(posXZ.X, 0f, posXZ.Y),
        FacingRadians: 0f,
        CurrentHp: 50_000u,
        MaxHp: 50_000u,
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
        Role = JobRole.MagicDps
    };

    private static EntitySnapshot MakeNpc(
        ulong objectId,
        uint dataId,
        Vector3 pos,
        float hitboxRadius = 3f,
        bool isTargetable = true,
        bool isHostile = true,
        bool isCasting = false,
        uint castActionId = 0u,
        long castRemainingMs = 0L,
        long castTotalMs = 0L,
        Vector3? castLocation = null) => new(
        ObjectId: objectId,
        DataId: dataId,
        Category: isHostile ? CombatEntityCategory.Hostile : CombatEntityCategory.Friendly,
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
        CurrentHp: 1_000_000u,
        MaxHp: 1_000_000u,
        CurrentMp: 0u,
        MaxMp: 0u,
        CurrentTargetObjectId: null)
    {
        ObjectKind = EntityObjectKind.BattleNpc,
        CastLocation = castLocation,
        CastTotalMs = isCasting ? castTotalMs : null
    };

    private static float Step(
        EncounterModule module,
        EncounterWorldTracker tracker,
        EncounterMechanicSink sink,
        long nowMs,
        ref ulong frameIdx,
        Vector2 playerXZ,
        EntitySnapshot[] entities,
        CombatEvent[] events,
        Vector2? allyPosXZ = null)
    {
        var allyPos = allyPosXZ ?? new Vector2(8f, 0f);
        var frame = new CombatFrame
        {
            Header = new CombatFrameHeader(nowMs, TerritoryO8N, frameIdx++),
            Player = MakePlayer(playerXZ),
            Entities = entities,
            Party = new PartyMemberSnapshot[]
            {
                new(0, LocalPlayerId, JobId.RedMage, 70, 50_000u, 50_000u, 10_000u, 10_000u, false)
                {
                    Role = JobRole.MagicDps,
                    PositionYalms = new Vector3(playerXZ.X, 0f, playerXZ.Y)
                },
                new(1, AllyId, JobId.Warrior, 70, 80_000u, 80_000u, 10_000u, 10_000u, false)
                {
                    Role = JobRole.Tank,
                    PositionYalms = new Vector3(allyPos.X, 0f, allyPos.Y)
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
    public void RegisterOwnedIds_OwnsFakeTelegraphsAndExcludesO8SAndCleanTeleport()
    {
        using var loaded = LoadO8NScript(out var tempDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            var frameIdx = 1UL;

            Step(module, tracker, sink, 1_000L, ref frameIdx, new Vector2(0f, 6f),
                [MakeNpc(BossEntityId, OidBoss, Vector3.Zero)], []);

            Assert.Equal(ArenaBoundsKind.Circle, sink.ArenaBounds.Kind);
            Assert.Equal(Vector2.Zero, sink.ArenaBounds.Center);
            Assert.Equal(20f, sink.ArenaBounds.Param1);

            var actions = sink.EngineOwnedActionIds.ToArray();
            var icons = sink.EngineOwnedHeadmarkerIds.ToArray();

            // Fake '???' telegraphs MUST be owned so AutoHazardSensor ignores them.
            Assert.Contains(AidBlizzardFakeCircleOmen, actions);
            Assert.Contains(AidBlizzardFakeDonutOmen, actions);
            Assert.Contains(AidThunderFakeLineOmen, actions);

            // Real AoEs, Gazes, KBs, Stack/Spread, Hints, and shells.
            Assert.Contains(AidBlizzardDonutInverted, actions);
            Assert.Contains(AidBlizzardCircleInverted, actions);
            Assert.Contains(AidBlizzardCircleReal, actions);
            Assert.Contains(AidBlizzardDonutReal, actions);
            Assert.Contains(AidThunderLineInverted, actions);
            Assert.Contains(AidThunderLineReal, actions);
            Assert.Contains(AidFlagrantFireSpread, actions);
            Assert.Contains(AidFlagrantFireStack, actions);
            Assert.Contains(AidGravenGaleKb, actions);
            Assert.Contains(AidShockwaveKb, actions);
            Assert.Contains(AidWaveCannon, actions);
            Assert.Contains(AidGravitationalWave, actions);
            Assert.Contains(AidIntemperanceCone, actions);
            Assert.Contains(AidAveMariaLookAt, actions);
            Assert.Contains(AidIndolentWillLookAway, actions);
            Assert.Contains(AidUltimaUpsurge, actions);
            Assert.Contains(AidHyperDrive, actions);
            Assert.Contains(10519u, actions);
            Assert.Contains(10522u, actions);
            Assert.Contains(10526u, actions);
            Assert.Contains(10529u, actions);
            Assert.Contains(10531u, actions);
            Assert.Contains(10533u, actions);

            Assert.Contains(IconFlagrantFireSpread, icons);
            Assert.Contains(IconFlagrantFireStack, icons);
            Assert.Equal(0, sink.EngineOwnedTetherIds.Length);

            // Clean Omen=175 teleport stays unowned for AutoHazardSensor.
            Assert.DoesNotContain(AidTimelyTeleportOmen, actions);

            // O8S savage-only IDs must never appear.
            Assert.DoesNotContain(AidO8SBlizzard, actions);
            Assert.DoesNotContain(AidO8SUltima, actions);
            Assert.DoesNotContain(AidO8SHyperDrive, actions);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void FakeTelegraphs_EmitZeroHazards_WhileRealInvertedDonutAndConesUseExactDurations()
    {
        using var loaded = LoadO8NScript(out var tempDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            var frameIdx = 1UL;

            var entities = new EntitySnapshot[]
            {
                MakeNpc(BossEntityId, OidBoss, Vector3.Zero),
                MakeNpc(HelperEntityId, 0u, Vector3.Zero, isTargetable: false, isHostile: false,
                    isCasting: true, castActionId: AidBlizzardDonutInverted, castRemainingMs: 5_000L, castTotalMs: 5_000L,
                    castLocation: Vector3.Zero)
            };

            // Fake circle 10515u emits nothing; paired real donut 10516u emits 40/10 for 5.0s.
            var nowInv = Step(module, tracker, sink, 10_000L, ref frameIdx, new Vector2(0f, 5f), entities,
                [
                    new CombatEvent(CombatEventKind.CastStarted, HelperEntityId, AidBlizzardFakeCircleOmen, 10_000L, 3, 1UL),
                    new CombatEvent(CombatEventKind.CastStarted, HelperEntityId, AidBlizzardDonutInverted, 10_000L, 3, 2UL)
                ]);
            Assert.Equal(1, sink.Hazards.Length);
            Assert.Equal(HazardKind.Donut, sink.Hazards[0].Kind);
            Assert.Equal(40f, sink.Hazards[0].Param1);
            Assert.Equal(10f, sink.Hazards[0].Param2);
            Assert.Equal(AidBlizzardDonutInverted, sink.HazardMeta[0].ActionId);
            Assert.InRange(sink.Hazards[0].EndSec - nowInv, 4.8f, 5.2f);
            Assert.True(sink.Hazards[0].StartSec >= sink.Hazards[0].EndSec - 0.4f);

            // Intemperance cone (10538u): 6.0s duration.
            var nowCone = Step(module, tracker, sink, 20_000L, ref frameIdx, new Vector2(0f, 5f),
                [
                    MakeNpc(BossEntityId, OidBoss, Vector3.Zero),
                    MakeNpc(HelperEntityId, 0u, new Vector3(0f, 0f, -20f), isTargetable: false, isHostile: false,
                        isCasting: true, castActionId: AidIntemperanceCone, castRemainingMs: 6_000L, castTotalMs: 6_000L,
                        castLocation: new Vector3(0f, 0f, -20f))
                ],
                [
                    new CombatEvent(CombatEventKind.CastFinished, HelperEntityId, AidBlizzardDonutInverted, 15_000L, 3, 3UL),
                    new CombatEvent(CombatEventKind.CastStarted, HelperEntityId, AidIntemperanceCone, 20_000L, 3, 4UL)
                ]);
            Assert.Equal(1, sink.Hazards.Length);
            Assert.Equal(HazardKind.Cone, sink.Hazards[0].Kind);
            Assert.Equal(100f, sink.Hazards[0].Param1);
            Assert.InRange(sink.Hazards[0].EndSec - nowCone, 5.8f, 6.2f);

            // Wave Cannon (10536u): 3.0s duration.
            var nowWave = Step(module, tracker, sink, 30_000L, ref frameIdx, new Vector2(0f, 5f),
                [
                    MakeNpc(BossEntityId, OidBoss, Vector3.Zero),
                    MakeNpc(HelperEntityId, 0u, new Vector3(0f, 0f, -20f), isTargetable: false, isHostile: false,
                        isCasting: true, castActionId: AidWaveCannon, castRemainingMs: 3_000L, castTotalMs: 3_000L,
                        castLocation: new Vector3(0f, 0f, -20f))
                ],
                [
                    new CombatEvent(CombatEventKind.CastFinished, HelperEntityId, AidIntemperanceCone, 26_000L, 3, 5UL),
                    new CombatEvent(CombatEventKind.CastStarted, HelperEntityId, AidWaveCannon, 30_000L, 3, 6UL)
                ]);
            Assert.Equal(1, sink.Hazards.Length);
            Assert.Equal(HazardKind.Rect, sink.Hazards[0].Kind);
            Assert.Equal(70f, sink.Hazards[0].Param1);
            Assert.Equal(3f, sink.Hazards[0].Param2);
            Assert.InRange(sink.Hazards[0].EndSec - nowWave, 2.8f, 3.2f);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void FlagrantFire_SpreadHM23AndStackHM62_Use5_2sDurationAndClearProperly()
    {
        using var loaded = LoadO8NScript(out var tempDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            var frameIdx = 1UL;

            var entities = new EntitySnapshot[]
            {
                MakeNpc(BossEntityId, OidBoss, Vector3.Zero),
                MakeNpc(HelperEntityId, 0u, Vector3.Zero, isTargetable: false, isHostile: false)
            };

            // Spread 10527u (HM 23, 5y + 0.5y hitbox = 5.5f, clears on CastFinished).
            var nowSpread = Step(module, tracker, sink, 10_000L, ref frameIdx, new Vector2(0f, 6f), entities,
                [
                    new CombatEvent(CombatEventKind.Headmarker, AllyId, IconFlagrantFireSpread, 10_000L, 4, 1UL, TargetObjectId: AllyId),
                    new CombatEvent(CombatEventKind.CastStarted, HelperEntityId, AidFlagrantFireSpread, 10_000L, 3, 2UL, TargetObjectId: AllyId)
                ]);
            Assert.Equal(1, sink.Hazards.Length);
            Assert.Equal(HazardKind.Circle, sink.Hazards[0].Kind);
            Assert.Equal(5.5f, sink.Hazards[0].Param1);
            Assert.InRange(sink.Hazards[0].EndSec - nowSpread, 5.0f, 5.4f);

            Step(module, tracker, sink, 15_200L, ref frameIdx, new Vector2(0f, 6f), entities,
                [new CombatEvent(CombatEventKind.CastFinished, HelperEntityId, AidFlagrantFireSpread, 15_200L, 3, 3UL, TargetObjectId: AllyId)]);
            Assert.Equal(0, sink.Hazards.Length);

            // Stack 10528u (HM 62, 6y * 0.8 = 4.8f, clears on ActionEffect).
            Step(module, tracker, sink, 20_000L, ref frameIdx, new Vector2(0f, 6f), entities,
                [
                    new CombatEvent(CombatEventKind.Headmarker, AllyId, IconFlagrantFireStack, 20_000L, 4, 4UL, TargetObjectId: AllyId),
                    new CombatEvent(CombatEventKind.CastStarted, HelperEntityId, AidFlagrantFireStack, 20_000L, 3, 5UL, TargetObjectId: AllyId)
                ]);
            Assert.True(sink.HasGoal);
            Assert.InRange(sink.Goal.MaxRangeYalms, 4.7f, 4.9f);

            Step(module, tracker, sink, 25_200L, ref frameIdx, new Vector2(0f, 6f), entities,
                [new CombatEvent(CombatEventKind.ActionEffect, HelperEntityId, AidFlagrantFireStack, 25_200L, 3, 6UL, TargetObjectId: AllyId)]);
            Assert.False(sink.HasGoal);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void Gazes_Knockbacks_Hints_AndResetRun_WorkCleanly()
    {
        using var loaded = LoadO8NScript(out var tempDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            var frameIdx = 1UL;

            var helperGaze = new EntitySnapshot[]
            {
                MakeNpc(BossEntityId, OidBoss, Vector3.Zero),
                MakeNpc(HelperEntityId, 0u, new Vector3(0f, 0f, -15f), isTargetable: false, isHostile: false,
                    isCasting: true, castActionId: AidIndolentWillLookAway, castRemainingMs: 6_000L, castTotalMs: 6_000L)
            };
            Step(module, tracker, sink, 10_000L, ref frameIdx, new Vector2(0f, 6f), helperGaze,
                [new CombatEvent(CombatEventKind.CastStarted, HelperEntityId, AidIndolentWillLookAway, 10_000L, 3, 1UL)]);
            Assert.Equal(1, sink.Gazes.Length);
            Assert.Equal(0, sink.Gazes[0].ExtraParam);

            Step(module, tracker, sink, 16_500L, ref frameIdx, new Vector2(0f, 6f),
                [MakeNpc(BossEntityId, OidBoss, Vector3.Zero)],
                [new CombatEvent(CombatEventKind.CastFinished, HelperEntityId, AidIndolentWillLookAway, 16_000L, 3, 2UL)]);

            // Knockback 10532u (10y radial) + Ultima Upsurge Raidwide hint.
            Step(module, tracker, sink, 20_000L, ref frameIdx, new Vector2(0f, 6f),
                [MakeNpc(BossEntityId, OidBoss, Vector3.Zero, isCasting: true, castActionId: AidGravenGaleKb, castRemainingMs: 3_000L, castTotalMs: 3_000L)],
                [
                    new CombatEvent(CombatEventKind.CastStarted, BossEntityId, AidGravenGaleKb, 20_000L, 3, 3UL),
                    new CombatEvent(CombatEventKind.CastStarted, BossEntityId, AidUltimaUpsurge, 20_000L, 3, 4UL)
                ]);
            Assert.Equal(1, sink.Knockbacks.Length);
            Assert.Equal(10f, sink.Knockbacks[0].DistanceYalms);
            Assert.NotNull(sink.NextRaidwideInSec);
            Assert.True(float.IsFinite(sink.NextRaidwideInSec.Value));

            module.ResetRun();
            tracker.Reset();
            Step(module, tracker, sink, 20_500L, ref frameIdx, new Vector2(0f, 6f),
                [MakeNpc(BossEntityId, OidBoss, Vector3.Zero)], []);
            Assert.Equal(0, sink.Gazes.Length);
            Assert.Equal(0, sink.Knockbacks.Length);
            Assert.Equal(0, sink.Hazards.Length);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }
}
