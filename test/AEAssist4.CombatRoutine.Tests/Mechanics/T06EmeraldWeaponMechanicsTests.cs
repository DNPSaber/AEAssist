using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Mechanics;

/// <summary>
/// Regression and behavior tests for Castrum Marinum Normal (t06emeraldweapon, Territory 934).
/// Covers three-bucket ownership (incl. manually registered Mitigation IDs 23301u/23302u and CT=1 shells),
/// strict isolation from Ex7 Emerald Weapon (T935) exclusive IDs, explicit Lumina durations on SimpleAoe rules
/// (19262u=11.0s, 21866u/21869u=7.0s, 20503u/20504u=2.8s, 21855u=2.0s), Emerald Crush radial knockback (18y, stopAtWall),
/// TankBuster/Raidwide hints, and ResetRun cleanup.
/// </summary>
public sealed class T06EmeraldWeaponMechanicsTests
{
    private const uint TerritoryT06 = 934u;
    private const uint OidBoss = 0x303Au;

    private const uint AidTertiusTerminusEstOne = 19262u;
    private const uint AidEmeraldBeamDonutOuter = 20380u;
    private const uint AidSearingRay = 20381u;
    private const uint AidPulseWaveOuter = 20503u;
    private const uint AidPulseWaveInner = 20504u;
    private const uint AidPhotonStreamCircle = 21812u;
    private const uint AidPhotonStreamDonutInner = 21814u;
    private const uint AidPhotonStreamDonutOuter = 21816u;
    private const uint AidEmeraldCrushA = 21820u;
    private const uint AidEmeraldCrushB = 21821u;
    private const uint AidSidescatheA = 21823u;
    private const uint AidPulseLaser = 21832u;
    private const uint AidEmeraldShot = 21844u;
    private const uint AidOptimizedUltimaA = 21845u;
    private const uint AidVolleyFire = 21855u;
    private const uint AidTerminusEstTwoCross = 21866u;
    private const uint AidTerminusEstThreeCircle = 21868u;
    private const uint AidTerminusEstThreeCross = 21869u;
    private const uint AidDivideEtImpera = 21871u;
    private const uint AidDisruptThought = 23298u;
    private const uint AidMagitekMagnetismA = 23301u;
    private const uint AidMagitekMagnetismB = 23302u;
    private const uint AidOptimizedUltimaB = 23311u;

    // Ex7 Emerald Weapon (T935) exclusive blacklist IDs.
    private const uint AidEx7EmeraldCrush = 21891u;
    private const uint AidEx7EmeraldShot = 21936u;
    private const uint AidEx7TerminusCross = 21963u;
    private const uint AidEx7SearingRay = 23507u;

    private const ulong LocalPlayerId = 0x10000001UL;
    private const ulong BossEntityId = 0x40000100UL;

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

    private static EncounterScriptLoadResult LoadT06Script(out string tempCacheDir)
    {
        tempCacheDir = Path.Combine(Path.GetTempPath(), $"ae4_t06_test_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempCacheDir);
        var scriptPath = Path.Combine(
            FindRepoRoot(), "data", "packs", "_official", "duties", "t06emeraldweapon", "scripts", "T06emeraldweaponEncounterScript.cs");
        var loaded = new EncounterScriptCompiler().CompileFromFiles([scriptPath], tempCacheDir);
        Assert.True(loaded.Succeeded, $"t06emeraldweapon script compile failed: {loaded.ErrorSummary}");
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
        JobId: JobId.DarkKnight,
        Level: 80,
        PositionYalms: new Vector3(posXZ.X, 0f, posXZ.Y),
        FacingRadians: 0f,
        CurrentHp: 140_000u,
        MaxHp: 140_000u,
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
    };

    private static EntitySnapshot MakeBoss(
        Vector3 pos,
        bool isCasting = false,
        uint castActionId = 0u,
        long castRemainingMs = 0L,
        long castTotalMs = 0L,
        Vector3? castLocation = null) => new(
        ObjectId: BossEntityId,
        DataId: OidBoss,
        Category: CombatEntityCategory.Hostile,
        PositionYalms: pos,
        HitboxRadiusYalms: 5f,
        FacingRadians: 0f,
        IsMoving: false,
        IsCasting: isCasting,
        CastActionId: isCasting ? castActionId : null,
        CastRemainingMs: isCasting ? castRemainingMs : null,
        IsTargetable: true,
        IsHostile: true,
        IsDead: false,
        InCombat: true,
        CurrentHp: 2_000_000u,
        MaxHp: 2_000_000u,
        CurrentMp: 0u,
        MaxMp: 0u,
        CurrentTargetObjectId: LocalPlayerId)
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
        CombatEvent[] events)
    {
        var frame = new CombatFrame
        {
            Header = new CombatFrameHeader(nowMs, TerritoryT06, frameIdx++),
            Player = MakePlayer(playerXZ),
            Entities = entities,
            Party = new PartyMemberSnapshot[]
            {
                new(0, LocalPlayerId, JobId.DarkKnight, 80, 140_000u, 140_000u, 10_000u, 10_000u, false)
                {
                    Role = JobRole.Tank,
                    PositionYalms = new Vector3(playerXZ.X, 0f, playerXZ.Y)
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
    public void RegisterOwnedIds_CoversMitigationShellsAndExcludesEx7()
    {
        using var loaded = LoadT06Script(out var tempDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            var frameIdx = 1UL;

            Step(module, tracker, sink, 1_000L, ref frameIdx, new Vector2(100f, 108f),
                [MakeBoss(new Vector3(100f, 0f, 100f))], []);

            // Circular arena r=20 verified from planmap.lgb.
            Assert.Equal(ArenaBoundsKind.Circle, sink.ArenaBounds.Kind);
            Assert.Equal(new Vector2(100f, 100f), sink.ArenaBounds.Center);
            Assert.Equal(20f, sink.ArenaBounds.Param1);

            var owned = sink.EngineOwnedActionIds.ToArray();

            // Manually registered Mitigation IDs (Wave 1 Pitfall #1).
            Assert.Contains(AidMagitekMagnetismA, owned);
            Assert.Contains(AidMagitekMagnetismB, owned);

            // Core AoEs, KB, TB, Raidwides, and shared SE IDs.
            Assert.Contains(AidTertiusTerminusEstOne, owned);
            Assert.Contains(AidEmeraldBeamDonutOuter, owned);
            Assert.Contains(AidSearingRay, owned);
            Assert.Contains(AidPulseWaveOuter, owned);
            Assert.Contains(AidPulseWaveInner, owned);
            Assert.Contains(AidPhotonStreamCircle, owned);
            Assert.Contains(AidPhotonStreamDonutInner, owned);
            Assert.Contains(AidPhotonStreamDonutOuter, owned);
            Assert.Contains(AidEmeraldCrushA, owned);
            Assert.Contains(AidEmeraldCrushB, owned);
            Assert.Contains(AidSidescatheA, owned);
            Assert.Contains(AidPulseLaser, owned);
            Assert.Contains(AidEmeraldShot, owned);
            Assert.Contains(AidOptimizedUltimaA, owned);
            Assert.Contains(AidVolleyFire, owned);
            Assert.Contains(AidTerminusEstTwoCross, owned);
            Assert.Contains(AidTerminusEstThreeCircle, owned);
            Assert.Contains(AidTerminusEstThreeCross, owned);
            Assert.Contains(AidDivideEtImpera, owned);
            Assert.Contains(AidDisruptThought, owned);
            Assert.Contains(AidOptimizedUltimaB, owned);

            // Verified T06 CT=1 shells.
            Assert.Contains(21830u, owned);
            Assert.Contains(21854u, owned);
            Assert.Contains(21858u, owned);
            Assert.Contains(21863u, owned);
            Assert.Contains(21867u, owned);

            // Ex7 exclusive IDs must never appear.
            Assert.DoesNotContain(AidEx7EmeraldCrush, owned);
            Assert.DoesNotContain(AidEx7EmeraldShot, owned);
            Assert.DoesNotContain(AidEx7TerminusCross, owned);
            Assert.DoesNotContain(AidEx7SearingRay, owned);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void ExplicitLuminaDurations_TerminusEst11s_Cross7s_PulseWave2_8s_VolleyFire2s()
    {
        using var loaded = LoadT06Script(out var tempDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            var frameIdx = 1UL;

            // 19262u: 11.0s Circle 5.
            var now1 = Step(module, tracker, sink, 10_000L, ref frameIdx, new Vector2(108f, 100f),
                [MakeBoss(new Vector3(100f, 0f, 100f), true, AidTertiusTerminusEstOne, 11_000L, 11_000L, new Vector3(100f, 0f, 100f))],
                [new CombatEvent(CombatEventKind.CastStarted, BossEntityId, AidTertiusTerminusEstOne, 10_000L, 3, 1UL)]);
            Assert.Equal(1, sink.Hazards.Length);
            Assert.Equal(HazardKind.Circle, sink.Hazards[0].Kind);
            Assert.Equal(5f, sink.Hazards[0].Param1);
            Assert.Equal(AidTertiusTerminusEstOne, sink.HazardMeta[0].ActionId);
            Assert.InRange(sink.Hazards[0].EndSec - now1, 10.8f, 11.2f);
            Assert.True(sink.Hazards[0].StartSec >= sink.Hazards[0].EndSec - 0.4f);

            // 21866u: 7.0s Cross 25x5.
            var now2 = Step(module, tracker, sink, 25_000L, ref frameIdx, new Vector2(108f, 100f),
                [MakeBoss(new Vector3(100f, 0f, 100f), true, AidTerminusEstTwoCross, 7_000L, 7_000L, new Vector3(100f, 0f, 100f))],
                [
                    new CombatEvent(CombatEventKind.CastFinished, BossEntityId, AidTertiusTerminusEstOne, 21_000L, 3, 2UL),
                    new CombatEvent(CombatEventKind.CastStarted, BossEntityId, AidTerminusEstTwoCross, 25_000L, 3, 3UL)
                ]);
            Assert.Equal(1, sink.Hazards.Length);
            Assert.Equal(HazardKind.Cross, sink.Hazards[0].Kind);
            Assert.Equal(25f, sink.Hazards[0].Param1);
            Assert.Equal(5f, sink.Hazards[0].Param2);
            Assert.InRange(sink.Hazards[0].EndSec - now2, 6.8f, 7.2f);

            // 20503u: 2.8s Donut 25/20.
            var now3 = Step(module, tracker, sink, 35_000L, ref frameIdx, new Vector2(100f, 100f),
                [MakeBoss(new Vector3(100f, 0f, 100f), true, AidPulseWaveOuter, 2_800L, 2_800L, new Vector3(100f, 0f, 100f))],
                [
                    new CombatEvent(CombatEventKind.CastFinished, BossEntityId, AidTerminusEstTwoCross, 32_000L, 3, 4UL),
                    new CombatEvent(CombatEventKind.CastStarted, BossEntityId, AidPulseWaveOuter, 35_000L, 3, 5UL)
                ]);
            Assert.Equal(1, sink.Hazards.Length);
            Assert.Equal(HazardKind.Donut, sink.Hazards[0].Kind);
            Assert.Equal(25f, sink.Hazards[0].Param1);
            Assert.Equal(20f, sink.Hazards[0].Param2);
            Assert.InRange(sink.Hazards[0].EndSec - now3, 2.6f, 3.0f);

            // 21855u: 2.0s Rect 50x2.5.
            var now4 = Step(module, tracker, sink, 40_000L, ref frameIdx, new Vector2(100f, 100f),
                [MakeBoss(new Vector3(100f, 0f, 100f), true, AidVolleyFire, 2_000L, 2_000L, new Vector3(100f, 0f, 100f))],
                [
                    new CombatEvent(CombatEventKind.CastFinished, BossEntityId, AidPulseWaveOuter, 37_800L, 3, 6UL),
                    new CombatEvent(CombatEventKind.CastStarted, BossEntityId, AidVolleyFire, 40_000L, 3, 7UL)
                ]);
            Assert.Equal(1, sink.Hazards.Length);
            Assert.Equal(HazardKind.Rect, sink.Hazards[0].Kind);
            Assert.Equal(50f, sink.Hazards[0].Param1);
            Assert.Equal(2.5f, sink.Hazards[0].Param2);
            Assert.InRange(sink.Hazards[0].EndSec - now4, 1.8f, 2.2f);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void EmeraldCrush_Emits18yStopAtWallKnockbackAnd7sCircle_AndClearsOnReset()
    {
        using var loaded = LoadT06Script(out var tempDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            var frameIdx = 1UL;

            var nowSec = Step(module, tracker, sink, 10_000L, ref frameIdx, new Vector2(108f, 100f),
                [MakeBoss(new Vector3(100f, 0f, 100f), true, AidEmeraldCrushA, 7_000L, 7_000L, new Vector3(100f, 0f, 100f))],
                [new CombatEvent(CombatEventKind.CastStarted, BossEntityId, AidEmeraldCrushA, 10_000L, 3, 1UL)]);

            Assert.Equal(1, sink.Hazards.Length);
            Assert.Equal(HazardKind.Circle, sink.Hazards[0].Kind);
            Assert.Equal(6f, sink.Hazards[0].Param1);
            Assert.InRange(sink.Hazards[0].EndSec - nowSec, 6.8f, 7.2f);

            Assert.Equal(1, sink.Knockbacks.Length);
            Assert.Equal(18f, sink.Knockbacks[0].DistanceYalms);
            Assert.True(sink.Knockbacks[0].StopAtWall);

            module.ResetRun();
            tracker.Reset();
            Step(module, tracker, sink, 10_500L, ref frameIdx, new Vector2(108f, 100f),
                [MakeBoss(new Vector3(100f, 0f, 100f))], []);
            Assert.Equal(0, sink.Hazards.Length);
            Assert.Equal(0, sink.Knockbacks.Length);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void TankBusterAndRaidwideHints_FireForEmeraldShotAndOptimizedUltima()
    {
        using var loaded = LoadT06Script(out var tempDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            var frameIdx = 1UL;

            Step(module, tracker, sink, 10_000L, ref frameIdx, new Vector2(108f, 100f),
                [MakeBoss(new Vector3(100f, 0f, 100f), true, AidEmeraldShot, 5_000L, 5_000L)],
                [new CombatEvent(CombatEventKind.CastStarted, BossEntityId, AidEmeraldShot, 10_000L, 3, 1UL, TargetObjectId: LocalPlayerId)]);
            Assert.NotNull(sink.NextTankBusterInSec);
            Assert.True(float.IsFinite(sink.NextTankBusterInSec.Value));

            Step(module, tracker, sink, 20_000L, ref frameIdx, new Vector2(108f, 100f),
                [MakeBoss(new Vector3(100f, 0f, 100f), true, AidOptimizedUltimaA, 5_000L, 5_000L)],
                [
                    new CombatEvent(CombatEventKind.CastFinished, BossEntityId, AidEmeraldShot, 15_000L, 3, 2UL),
                    new CombatEvent(CombatEventKind.CastStarted, BossEntityId, AidOptimizedUltimaA, 20_000L, 3, 3UL)
                ]);
            Assert.NotNull(sink.NextRaidwideInSec);
            Assert.True(float.IsFinite(sink.NextRaidwideInSec.Value));
            Assert.Contains(AidOptimizedUltimaA, sink.KnownRaidwideActionIds.ToArray());
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }
}
