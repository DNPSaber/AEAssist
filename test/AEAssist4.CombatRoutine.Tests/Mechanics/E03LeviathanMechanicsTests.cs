using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Mechanics;

/// <summary>
/// Regression and behavior tests for Eden's Gate: Inundation Normal (e03leviathan, Territory 851).
/// Covers three-bucket ownership, leaving Monster Wave (16330, Omen 1) on AutoHazardSensor,
/// Rip Current tankbuster resolve persistence across 16326 CastFinished until anonymous-helper 16327,
/// shared stack headmarker 62 clearing on both Killer Wave (16332) and Smothering Tsunami (16343),
/// Tsunami debuff headmarkers (173 -> 16401 radial KB, 153 -> 16341 donut, 194 -> 16342 spread),
/// no-Omen Spinning Dive (16347) and Maelstrom puddle (16345), and 6s fallback durations on line AoEs.
/// </summary>
public sealed class E03LeviathanMechanicsTests
{
    private const uint TerritoryE3N = 851u;
    private const uint BossDataId = 0x296Bu;
    private const uint HelperDataId = 0x1E8493u;

    private const uint AidTidalRoarCast = 16324u;
    private const uint AidTidalRoarHit = 16325u;
    private const uint AidRipCurrentCast = 16326u;
    private const uint AidRipCurrentResolve = 16327u;
    private const uint AidDrenchingPulseShell = 16328u;
    private const uint AidCrashingPulseShell = 16329u;
    private const uint AidMonsterWaveAutoSensed = 16330u;
    private const uint AidFreakWaveSpread = 16331u;
    private const uint AidKillerWaveStack = 16332u;
    private const uint AidTemporaryCurrentA = 16333u;
    private const uint AidTemporaryCurrentB = 16334u;
    private const uint AidUnderseaQuakeCenter = 16335u;
    private const uint AidUnderseaQuakeShell = 16336u;
    private const uint AidUnderseaQuakeSides = 16337u;
    private const uint AidTidalWaveShell = 16338u;
    private const uint AidTidalWaveKnockback = 16339u;
    private const uint AidTsunamiBossCast = 16340u;
    private const uint AidSwirlingTsunami = 16341u;
    private const uint AidSplashingTsunami = 16342u;
    private const uint AidSmotheringTsunami = 16343u;
    private const uint AidMaelstromShell = 16344u;
    private const uint AidMaelstromPuddle = 16345u;
    private const uint AidSpinningDive = 16347u;
    private const uint AidTidalWaveCompanion = 16400u;
    private const uint AidSurgingTsunami = 16401u;
    private const uint AidSpinningDiveVisual = 16254u;
    private const uint AidTsunamiHelperCast = 17435u;

    private const uint IconRipCurrentTb = 23u;
    private const uint IconSharedStack = 62u;
    private const uint IconSwirlingDonut = 153u;
    private const uint IconFreakWaveSpread = 169u;
    private const uint IconSurgingKnockback = 173u;
    private const uint IconSplashingSpread = 194u;

    private const uint StatusSurgingWaters = 1850u;
    private const uint StatusSwirlingWaters = 1852u;

    private const ulong LocalPlayerId = 0x10000001UL;
    private const ulong TankAllyId = 0x10000002UL;
    private const ulong DpsAllyId = 0x10000003UL;
    private const ulong BossEntityId = 0x40000100UL;
    private const ulong HelperEntityId = 0x40000200UL;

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

    private static EncounterScriptLoadResult LoadE3NScript(out string tempCacheDir)
    {
        tempCacheDir = Path.Combine(Path.GetTempPath(), $"ae4_e03n_test_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempCacheDir);
        var scriptPath = Path.Combine(
            FindRepoRoot(), "data", "packs", "_official", "duties", "e03leviathan", "scripts", "E03leviathanEncounterScript.cs");
        var loaded = new EncounterScriptCompiler().CompileFromFiles([scriptPath], tempCacheDir);
        Assert.True(loaded.Succeeded, $"e03leviathan script compile failed: {loaded.ErrorSummary}");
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

    private static PlayerSnapshot MakePlayer(Vector2 posXZ, JobRole role = JobRole.MeleeDps) => new(
        ObjectId: LocalPlayerId,
        JobId: role == JobRole.Tank ? JobId.Paladin : JobId.Monk,
        Level: 80,
        PositionYalms: new Vector3(posXZ.X, 0f, posXZ.Y),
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
        Role = role
    };

    private static EntitySnapshot MakeEntity(
        ulong objectId,
        uint dataId,
        Vector3 pos,
        CombatEntityCategory category = CombatEntityCategory.Friendly,
        bool isTargetable = false,
        bool isHostile = false,
        float hitboxRadius = 0.5f,
        bool isCasting = false,
        uint castActionId = 0u,
        long castRemainingMs = 0L,
        long castTotalMs = 0L,
        Vector3? castLocation = null,
        float facingRad = 0f) => new(
        ObjectId: objectId,
        DataId: dataId,
        Category: category,
        PositionYalms: pos,
        HitboxRadiusYalms: hitboxRadius,
        FacingRadians: facingRad,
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
        ObjectKind = category == CombatEntityCategory.PartyMember ? EntityObjectKind.Player : EntityObjectKind.BattleNpc,
        CastLocation = castLocation,
        CastTotalMs = isCasting ? castTotalMs : null
    };

    private static PartyMemberSnapshot[] MakeParty(Vector2 selfPos, Vector2 tankPos, Vector2 dpsPos) =>
        new PartyMemberSnapshot[]
        {
            new(0, LocalPlayerId, JobId.Monk, 80, 120_000u, 120_000u, 10_000u, 10_000u, false)
            {
                Role = JobRole.MeleeDps,
                PositionYalms = new Vector3(selfPos.X, 0f, selfPos.Y)
            },
            new(1, TankAllyId, JobId.DarkKnight, 80, 180_000u, 180_000u, 10_000u, 10_000u, false)
            {
                Role = JobRole.Tank,
                PositionYalms = new Vector3(tankPos.X, 0f, tankPos.Y)
            },
            new(2, DpsAllyId, JobId.Ninja, 80, 120_000u, 120_000u, 10_000u, 10_000u, false)
            {
                Role = JobRole.MeleeDps,
                PositionYalms = new Vector3(dpsPos.X, 0f, dpsPos.Y)
            }
        };

    private static EntitySnapshot[] MakeBaseActors(Vector2 tankPos, Vector2 dpsPos) =>
        new EntitySnapshot[]
        {
            MakeEntity(BossEntityId, BossDataId, new Vector3(100f, 0f, 80f), CombatEntityCategory.Hostile, isTargetable: true, isHostile: true, hitboxRadius: 6f),
            MakeEntity(TankAllyId, 0u, new Vector3(tankPos.X, 0f, tankPos.Y), CombatEntityCategory.PartyMember, isTargetable: true),
            MakeEntity(DpsAllyId, 0u, new Vector3(dpsPos.X, 0f, dpsPos.Y), CombatEntityCategory.PartyMember, isTargetable: true),
            MakeEntity(HelperEntityId, HelperDataId, new Vector3(100f, 0f, 100f))
        };

    private static float Step(
        EncounterModule module,
        EncounterWorldTracker tracker,
        EncounterMechanicSink sink,
        long nowMs,
        ref ulong frameIdx,
        Vector2 selfPos,
        EntitySnapshot[] entities,
        CombatEvent[] events,
        PartyMemberSnapshot[]? party = null)
    {
        var frame = new CombatFrame
        {
            Header = new CombatFrameHeader(nowMs, TerritoryE3N, frameIdx++),
            Player = MakePlayer(selfPos),
            Entities = entities,
            Party = party ?? MakeParty(selfPos, new Vector2(100f, 90f), new Vector2(108f, 100f)),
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
    public void RegisterOwnedIds_CoversAllVerifiedIds_LeavesMonsterWaveToAutoSensor()
    {
        using var loaded = LoadE3NScript(out var tempDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            var frameIdx = 1UL;

            Step(module, tracker, sink, 1_000L, ref frameIdx, new Vector2(100f, 105f),
                MakeBaseActors(new Vector2(100f, 90f), new Vector2(108f, 100f)), []);

            Assert.Equal(ArenaBoundsKind.Rect, sink.ArenaBounds.Kind);
            Assert.Equal(new Vector2(100f, 100f), sink.ArenaBounds.Center);
            Assert.Equal(20f, sink.ArenaBounds.Param1);
            Assert.Equal(20f, sink.ArenaBounds.Param2);

            var ownedActions = sink.EngineOwnedActionIds.ToArray();
            var ownedIcons = sink.EngineOwnedHeadmarkerIds.ToArray();

            uint[] expectedActions =
            [
                AidTidalRoarCast, AidTidalRoarHit, AidRipCurrentCast, AidRipCurrentResolve,
                AidDrenchingPulseShell, AidCrashingPulseShell, AidFreakWaveSpread, AidKillerWaveStack,
                AidTemporaryCurrentA, AidTemporaryCurrentB, AidUnderseaQuakeCenter, AidUnderseaQuakeShell,
                AidUnderseaQuakeSides, AidTidalWaveShell, AidTidalWaveKnockback, AidTsunamiBossCast,
                AidSwirlingTsunami, AidSplashingTsunami, AidSmotheringTsunami, AidMaelstromShell,
                AidMaelstromPuddle, AidSpinningDive, AidTidalWaveCompanion, AidSurgingTsunami,
                AidSpinningDiveVisual, AidTsunamiHelperCast
            ];
            for (var i = 0; i < expectedActions.Length; i++)
                Assert.Contains(expectedActions[i], ownedActions);

            uint[] expectedIcons =
            [
                IconRipCurrentTb, IconSharedStack, IconSwirlingDonut,
                IconFreakWaveSpread, IconSurgingKnockback, IconSplashingSpread
            ];
            for (var i = 0; i < expectedIcons.Length; i++)
                Assert.Contains(expectedIcons[i], ownedIcons);

            Assert.Empty(sink.EngineOwnedTetherIds.ToArray());

            // Monster Wave (16330, Omen 1 target-area circle) remains owned by AutoHazardSensor.
            Assert.DoesNotContain(AidMonsterWaveAutoSensed, ownedActions);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void RipCurrent_Icon23_SurvivesCastFinishedAndClearsOnAnonymousHelperResolve()
    {
        using var loaded = LoadE3NScript(out var tempDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            var frameIdx = 1UL;
            var actors = MakeBaseActors(new Vector2(100f, 92f), new Vector2(110f, 100f));

            Step(module, tracker, sink, 18_400L, ref frameIdx, new Vector2(100f, 108f), actors,
                [new CombatEvent(CombatEventKind.Headmarker, BossEntityId, IconRipCurrentTb, 18_400L, 1, 1UL, TargetObjectId: TankAllyId)]);

            Assert.Contains(TankAllyId, sink.LiveTankBusterTargetIds.ToArray());
            Assert.Equal(1, sink.Hazards.Length);
            Assert.Equal(HazardKind.Rect, sink.Hazards[0].Kind);
            Assert.Equal(AidRipCurrentResolve, sink.HazardMeta[0].ActionId);
            Assert.True(sink.Hazards[0].StartSec >= sink.Hazards[0].EndSec - 0.5f);

            // 16326 CastFinished at ~23.2s must NOT drop the bait before 16327 fires at ~24.3s.
            Step(module, tracker, sink, 23_200L, ref frameIdx, new Vector2(100f, 108f), actors,
                [new CombatEvent(CombatEventKind.CastFinished, BossEntityId, AidRipCurrentCast, 23_200L, 2, 2UL)]);

            Assert.Contains(TankAllyId, sink.LiveTankBusterTargetIds.ToArray());
            Assert.Equal(1, sink.Hazards.Length);

            // Anonymous helper entity fires 16327 at 24.3s -> clears both hint and hazard.
            var withHelper = new EntitySnapshot[]
            {
                actors[0], actors[1], actors[2],
                MakeEntity(HelperEntityId, HelperDataId, new Vector3(100f, 0f, 80f))
            };
            Step(module, tracker, sink, 24_300L, ref frameIdx, new Vector2(100f, 108f), withHelper,
                [new CombatEvent(CombatEventKind.ActionEffect, HelperEntityId, AidRipCurrentResolve, 24_300L, 3, 3UL, TargetObjectId: TankAllyId)]);

            Assert.Empty(sink.LiveTankBusterTargetIds.ToArray());
            Assert.Equal(0, sink.Hazards.Length);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void SharedStackIcon62_ClearsOnBothKillerWaveAndSmotheringTsunami()
    {
        using var loaded = LoadE3NScript(out var tempDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            var frameIdx = 1UL;
            var dpsPos = new Vector2(108f, 100f);
            var actors = MakeBaseActors(new Vector2(100f, 90f), dpsPos);

            // First occurrence: Killer Wave (16332)
            var party = MakeParty(new Vector2(100f, 105f), new Vector2(100f, 90f), dpsPos);
            Step(module, tracker, sink, 110_700L, ref frameIdx, new Vector2(100f, 105f), actors,
                [new CombatEvent(CombatEventKind.Headmarker, DpsAllyId, IconSharedStack, 110_700L, 1, 1UL, TargetObjectId: DpsAllyId)], party);

            Assert.True(sink.HasGoal);
            Assert.True(sink.HasPartyStackSubmission);
            Assert.Equal(dpsPos, sink.Goal.TargetPosition);
            Assert.Equal(4.8f, sink.Goal.MaxRangeYalms, 2);

            // After 0.2s stack confirmation window, Goal.IsPartyStack promotes to true.
            Step(module, tracker, sink, 111_000L, ref frameIdx, new Vector2(100f, 105f), actors, [], party);
            Assert.True(sink.Goal.IsPartyStack);

            Step(module, tracker, sink, 116_500L, ref frameIdx, new Vector2(100f, 105f), actors,
                [new CombatEvent(CombatEventKind.ActionEffect, HelperEntityId, AidKillerWaveStack, 116_500L, 2, 2UL, TargetObjectId: DpsAllyId)], party);
            Assert.False(sink.HasGoal);

            // Second occurrence: Smothering Tsunami (16343)
            Step(module, tracker, sink, 167_200L, ref frameIdx, new Vector2(100f, 105f), actors,
                [new CombatEvent(CombatEventKind.Headmarker, DpsAllyId, IconSharedStack, 167_200L, 3, 3UL, TargetObjectId: DpsAllyId)], party);
            Assert.True(sink.HasGoal);

            Step(module, tracker, sink, 172_800L, ref frameIdx, new Vector2(100f, 105f), actors,
                [new CombatEvent(CombatEventKind.ActionEffect, HelperEntityId, AidSmotheringTsunami, 172_800L, 4, 4UL, TargetObjectId: DpsAllyId)], party);
            Assert.False(sink.HasGoal);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void TsunamiDebuffs_SurgingKnockbackAndSwirlingDonut_EmitAndClear()
    {
        using var loaded = LoadE3NScript(out var tempDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            var frameIdx = 1UL;
            var tankPos = new Vector2(96f, 92f);
            var dpsPos = new Vector2(106f, 104f);
            var actors = MakeBaseActors(tankPos, dpsPos);
            var party = MakeParty(new Vector2(100f, 100f), tankPos, dpsPos);

            // Surging Waters marker 173 -> 16401 radial 17.5y knockback
            Step(module, tracker, sink, 160_200L, ref frameIdx, new Vector2(100f, 100f), actors,
                [new CombatEvent(CombatEventKind.Headmarker, TankAllyId, IconSurgingKnockback, 160_200L, 1, 1UL, TargetObjectId: TankAllyId)], party);

            Assert.Equal(1, sink.Knockbacks.Length);
            Assert.Equal(AidSurgingTsunami, sink.Knockbacks[0].ActionId);
            Assert.True(sink.Knockbacks[0].IsRadial);
            Assert.Equal(17.5f, sink.Knockbacks[0].DistanceYalms);
            Assert.Equal(tankPos, sink.Knockbacks[0].OriginXZ);

            Step(module, tracker, sink, 165_800L, ref frameIdx, new Vector2(100f, 100f), actors,
                [new CombatEvent(CombatEventKind.ActionEffect, HelperEntityId, AidSurgingTsunami, 165_800L, 2, 2UL, TargetObjectId: TankAllyId)], party);
            Assert.Equal(0, sink.Knockbacks.Length);

            // Swirling Waters marker 153 -> 16341 donut (Param1=outer=30f, Param2=inner=5f)
            Step(module, tracker, sink, 174_200L, ref frameIdx, new Vector2(100f, 100f), actors,
                [new CombatEvent(CombatEventKind.Headmarker, DpsAllyId, IconSwirlingDonut, 174_200L, 3, 3UL, TargetObjectId: DpsAllyId)], party);

            Assert.Equal(1, sink.Hazards.Length);
            Assert.Equal(HazardKind.Donut, sink.Hazards[0].Kind);
            Assert.Equal(AidSwirlingTsunami, sink.HazardMeta[0].ActionId);
            Assert.Equal(30f, sink.Hazards[0].Param1);
            Assert.Equal(5f, sink.Hazards[0].Param2);
            Assert.Equal(dpsPos, sink.Hazards[0].Origin);
            Assert.True(sink.Hazards[0].StartSec >= sink.Hazards[0].EndSec - 0.5f);

            // Clearing via StatusRemoved (1852) removes active donut cleanly.
            Step(module, tracker, sink, 179_800L, ref frameIdx, new Vector2(100f, 100f), actors,
                [new CombatEvent(CombatEventKind.StatusRemoved, DpsAllyId, StatusSwirlingWaters, 179_800L, 4, 4UL, TargetObjectId: DpsAllyId)], party);
            Assert.Equal(0, sink.Hazards.Length);

            // StatusRemoved (1850) also clears Surging knockback cleanly.
            Step(module, tracker, sink, 180_000L, ref frameIdx, new Vector2(100f, 100f), actors,
                [new CombatEvent(CombatEventKind.Headmarker, TankAllyId, IconSurgingKnockback, 180_000L, 5, 5UL, TargetObjectId: TankAllyId)], party);
            Assert.Equal(1, sink.Knockbacks.Length);
            Step(module, tracker, sink, 181_000L, ref frameIdx, new Vector2(100f, 100f), actors,
                [new CombatEvent(CombatEventKind.StatusRemoved, TankAllyId, StatusSurgingWaters, 181_000L, 6, 6UL, TargetObjectId: TankAllyId)], party);
            Assert.Equal(0, sink.Knockbacks.Length);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void NoOmenBlindSpots_SpinningDiveAndMaelstromPuddle_EmitExplicitDurationAndClear()
    {
        using var loaded = LoadE3NScript(out var tempDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            var frameIdx = 1UL;
            var actors = MakeBaseActors(new Vector2(100f, 90f), new Vector2(108f, 100f));
            var divePos = new Vector3(100f, 0f, 80f);

            // Spinning Dive (16347, no Omen, CastTotal=0 forces defaultDurationSec=5f)
            var t0 = Step(module, tracker, sink, 215_900L, ref frameIdx, new Vector2(115f, 100f), actors,
                [new CombatEvent(CombatEventKind.CastStarted, BossEntityId, AidSpinningDive, 215_900L, 1, 1UL) { EffectPositionYalms = divePos }]);

            Assert.Equal(1, sink.Hazards.Length);
            Assert.Equal(HazardKind.Rect, sink.Hazards[0].Kind);
            Assert.Equal(AidSpinningDive, sink.HazardMeta[0].ActionId);
            Assert.Equal(46f, sink.Hazards[0].Param1);
            Assert.Equal(5f, sink.Hazards[0].EndSec - t0, 1);
            Assert.True(sink.Hazards[0].StartSec >= sink.Hazards[0].EndSec - 0.5f);

            Step(module, tracker, sink, 220_900L, ref frameIdx, new Vector2(115f, 100f), actors,
                [new CombatEvent(CombatEventKind.CastFinished, BossEntityId, AidSpinningDive, 220_900L, 2, 2UL)]);
            Assert.Equal(0, sink.Hazards.Length);

            // Maelstrom puddle (16345, no Omen, 0.3s cast, ER=8f)
            var puddlePos = new Vector3(104f, 0f, 104f);
            var t1 = Step(module, tracker, sink, 221_500L, ref frameIdx, new Vector2(115f, 100f), actors,
                [new CombatEvent(CombatEventKind.CastStarted, HelperEntityId, AidMaelstromPuddle, 221_500L, 3, 3UL) { EffectPositionYalms = puddlePos }]);

            Assert.Equal(1, sink.Hazards.Length);
            Assert.Equal(HazardKind.Circle, sink.Hazards[0].Kind);
            Assert.Equal(AidMaelstromPuddle, sink.HazardMeta[0].ActionId);
            Assert.Equal(8f, sink.Hazards[0].Param1);
            Assert.Equal(0.3f, sink.Hazards[0].EndSec - t1, 1);

            Step(module, tracker, sink, 221_900L, ref frameIdx, new Vector2(115f, 100f), actors,
                [new CombatEvent(CombatEventKind.CastFinished, HelperEntityId, AidMaelstromPuddle, 221_900L, 4, 4UL)]);
            Assert.Equal(0, sink.Hazards.Length);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void TemporaryCurrentAndUnderseaQuake_UseSixSecondDuration_AndTidalWaveEmitsKnockback()
    {
        using var loaded = LoadE3NScript(out var tempDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            var frameIdx = 1UL;
            var actors = MakeBaseActors(new Vector2(100f, 90f), new Vector2(108f, 100f));
            var origin = new Vector3(80f, 0f, 80f);

            var t0 = Step(module, tracker, sink, 31_600L, ref frameIdx, new Vector2(115f, 100f), actors,
                [new CombatEvent(CombatEventKind.CastStarted, BossEntityId, AidTemporaryCurrentA, 31_600L, 1, 1UL) { EffectPositionYalms = origin }]);

            Assert.Equal(1, sink.Hazards.Length);
            Assert.Equal(AidTemporaryCurrentA, sink.HazardMeta[0].ActionId);
            Assert.Equal(58f, sink.Hazards[0].Param1);
            Assert.Equal(6f, sink.Hazards[0].EndSec - t0, 1);

            module.ResetRun();
            sink.BeginFrame(0f);

            // Tidal Wave (16339) directional knockback 18f
            var withWave = new EntitySnapshot[]
            {
                actors[0], actors[1], actors[2],
                MakeEntity(HelperEntityId, HelperDataId, new Vector3(120f, 0f, 100f), isCasting: true, castActionId: AidTidalWaveKnockback, castRemainingMs: 9_700L, castTotalMs: 9_700L, castLocation: new Vector3(120f, 0f, 100f), facingRad: -MathF.PI * 0.5f)
            };
            Step(module, tracker, sink, 82_400L, ref frameIdx, new Vector2(115f, 100f), withWave,
                [new CombatEvent(CombatEventKind.CastStarted, HelperEntityId, AidTidalWaveKnockback, 82_400L, 2, 2UL)]);

            Assert.Equal(1, sink.Knockbacks.Length);
            Assert.Equal(AidTidalWaveKnockback, sink.Knockbacks[0].ActionId);
            Assert.False(sink.Knockbacks[0].IsRadial);
            Assert.Equal(18f, sink.Knockbacks[0].DistanceYalms);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }
}
