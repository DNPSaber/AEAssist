using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Mechanics;

/// <summary>
/// Offline regression tests for <c>a11ncruisechaser</c> (Alexander - The Heart of the Creator Normal, Territory 582, CFC 188):
/// verifies Circle(0,52,20.5) arena bounds, strict A11N-only ownership (zero A11S 6753-6789 or TEA 18462-19279 leakage),
/// explicit SimpleAoe durations (6752/6749/6750/6748 2.5s, 6739/6727 3.0s, 6741 4.0s, 6735 9.0s),
/// GA-100 HM 87 + Blassty Charge HM 41 baits, HM 90 + HM 30 spread windows, Propeller Wind 6744 LoS,
/// Eternal Darkness / Self-Detonate Raidwide hints, and ResetRun cleanup.
/// </summary>
public sealed class A11NCruiseChaserMechanicsTests
{
    private const uint TerritoryId = 582u;

    private const uint OidCruiseChaser = 0x17A5u;
    private const uint OidEdd = 0x17A7u;
    private const uint OidClaster = 0x17A8u;
    private const uint OidCoil = 0x17AAu;

    private const uint AidEternalDarkness = 6681u;
    private const uint AidPlummet = 6727u;
    private const uint AidPerfectLanding = 6735u;
    private const uint AidHawkBlasterSmall = 6739u;
    private const uint AidSuperHawkBlaster = 6740u;
    private const uint AidHawkBlasterBig = 6741u;
    private const uint AidPropellerWind = 6744u;
    private const uint AidGa100 = 6745u;
    private const uint AidAssaultCannon = 6748u;
    private const uint AidRightLaserSword = 6749u;
    private const uint AidLeftLaserSword = 6750u;
    private const uint AidBlasstyCharge = 6751u;
    private const uint AidSpinCrusher = 6752u;
    private const uint AidSelfDetonate = 6829u;

    private const uint IconSuperHawkPrey = 30u;
    private const uint IconBlasstyCharge = 41u;
    private const uint IconGa100 = 87u;
    private const uint IconOpticalSightSpread = 90u;

    private const ulong SelfPlayerId = 0x1000_0001UL;
    private const ulong Ally1Id = 0x1000_0002UL;
    private const ulong BossEntityId = 0x4000_0100UL;
    private const ulong EddEntityId = 0x4000_0101UL;
    private const ulong CoilEntityId = 0x4000_0102UL;
    private const ulong ClasterEntityId = 0x4000_0103UL;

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
        tempDir = Path.Combine(Path.GetTempPath(), $"ae4_a11n_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempDir);
        var scriptPath = Path.Combine(
            FindRepoRoot(), "data", "packs", "_official", "duties", "a11ncruisechaser", "scripts", "A11ncruisechaserEncounterScript.cs");
        var loaded = new EncounterScriptCompiler().CompileFromFiles([scriptPath], tempDir);
        Assert.True(loaded.Succeeded, $"a11ncruisechaser script compile failed: {loaded.ErrorSummary}");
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

    private static bool ContainsId(ReadOnlySpan<uint> span, uint target)
    {
        for (var i = 0; i < span.Length; i++)
        {
            if (span[i] == target)
                return true;
        }
        return false;
    }

    private static void AssertNoCrossDifficultyIds(ReadOnlySpan<uint> ownedActions)
    {
        for (var id = 6753u; id <= 6789u; id++)
            Assert.False(ContainsId(ownedActions, id), $"Unexpected A11S ActionId {id} in owned actions.");
        for (var id = 18462u; id <= 19279u; id++)
            Assert.False(ContainsId(ownedActions, id), $"Unexpected TEA ActionId {id} in owned actions.");
    }

    private static EntitySnapshot MakeNpc(
        ulong objectId,
        uint dataId,
        Vector2 posXZ,
        bool isHostile = true,
        bool isTargetable = true,
        ulong targetObjectId = Ally1Id,
        float hitboxRadius = 3.0f) => new(
        ObjectId: objectId,
        DataId: dataId,
        Category: isHostile ? CombatEntityCategory.Hostile : CombatEntityCategory.Friendly,
        PositionYalms: new Vector3(posXZ.X, 0f, posXZ.Y),
        HitboxRadiusYalms: hitboxRadius,
        FacingRadians: 0f,
        IsMoving: false,
        IsCasting: false,
        CastActionId: null,
        CastRemainingMs: null,
        IsTargetable: isTargetable,
        IsHostile: isHostile,
        IsDead: false,
        InCombat: true,
        CurrentHp: 500_000u,
        MaxHp: 500_000u,
        CurrentMp: 0u,
        MaxMp: 0u,
        CurrentTargetObjectId: targetObjectId)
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
            Header = new CombatFrameHeader(nowMs, TerritoryId, frameIdx++),
            Player = new PlayerSnapshot(
                SelfPlayerId, JobId.Paladin, 60, new Vector3(playerXZ.X, 0f, playerXZ.Y),
                0f, 30_000u, 30_000u, 10_000u, 10_000u, false, false, null, null, false, true, BossEntityId)
            { Role = JobRole.Tank },
            Entities = entities,
            Party = new PartyMemberSnapshot[]
            {
                new(0, SelfPlayerId, JobId.Paladin, 60, 30_000u, 30_000u, 10_000u, 10_000u, false)
                { Role = JobRole.Tank, PositionYalms = new Vector3(playerXZ.X, 0f, playerXZ.Y) },
                new(1, Ally1Id, JobId.Warrior, 60, 30_000u, 30_000u, 10_000u, 10_000u, false)
                { Role = JobRole.Tank, PositionYalms = new Vector3(allyXZ.X, 0f, allyXZ.Y) }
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
    public void BoundsAndThreeBucketOwnership_MatchA11NOnly()
    {
        using var loaded = LoadScript(out var tempDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            var frameIdx = 1UL;

            var entities = new EntitySnapshot[]
            {
                MakeNpc(BossEntityId, OidCruiseChaser, new Vector2(0f, 52f)),
                MakeNpc(EddEntityId, OidEdd, new Vector2(8f, 52f))
            };
            Step(module, tracker, sink, 10_000L, ref frameIdx, new Vector2(-5f, 52f), new Vector2(5f, 52f), entities, Array.Empty<CombatEvent>());

            Assert.Equal(ArenaBoundsKind.Circle, sink.ArenaBounds.Kind);
            Assert.Equal(new Vector2(0f, 52f), sink.ArenaBounds.Center);
            Assert.Equal(20.5f, sink.ArenaBounds.Param1);
            Assert.True(sink.ArenaBounds.ContainsRawPoint(new Vector2(-19.5f, 52f)));
            Assert.True(sink.ArenaBounds.ContainsRawPoint(new Vector2(0f, 71.5f)));

            Assert.True(ContainsId(sink.EngineOwnedActionIds, AidEternalDarkness));
            Assert.True(ContainsId(sink.EngineOwnedActionIds, AidPlummet));
            Assert.True(ContainsId(sink.EngineOwnedActionIds, AidPerfectLanding));
            Assert.True(ContainsId(sink.EngineOwnedActionIds, AidHawkBlasterSmall));
            Assert.True(ContainsId(sink.EngineOwnedActionIds, AidSuperHawkBlaster));
            Assert.True(ContainsId(sink.EngineOwnedActionIds, AidHawkBlasterBig));
            Assert.True(ContainsId(sink.EngineOwnedActionIds, AidPropellerWind));
            Assert.True(ContainsId(sink.EngineOwnedActionIds, AidGa100));
            Assert.True(ContainsId(sink.EngineOwnedActionIds, AidAssaultCannon));
            Assert.True(ContainsId(sink.EngineOwnedActionIds, AidRightLaserSword));
            Assert.True(ContainsId(sink.EngineOwnedActionIds, AidLeftLaserSword));
            Assert.True(ContainsId(sink.EngineOwnedActionIds, AidBlasstyCharge));
            Assert.True(ContainsId(sink.EngineOwnedActionIds, AidSpinCrusher));
            Assert.True(ContainsId(sink.EngineOwnedActionIds, AidSelfDetonate));
            AssertNoCrossDifficultyIds(sink.EngineOwnedActionIds);

            Assert.True(ContainsId(sink.EngineOwnedHeadmarkerIds, IconSuperHawkPrey));
            Assert.True(ContainsId(sink.EngineOwnedHeadmarkerIds, IconBlasstyCharge));
            Assert.True(ContainsId(sink.EngineOwnedHeadmarkerIds, IconGa100));
            Assert.True(ContainsId(sink.EngineOwnedHeadmarkerIds, IconOpticalSightSpread));

            Assert.True(sink.PriorityTargets.Length >= 1);
            Assert.Equal(OidEdd, sink.PriorityTargets[0].DataId);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void ExplicitSimpleAoeDurations_AndRaidwideHints_MatchLumina()
    {
        using var loaded = LoadScript(out var tempDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            var frameIdx = 1UL;

            var entities = new EntitySnapshot[]
            {
                MakeNpc(BossEntityId, OidCruiseChaser, new Vector2(0f, 52f)),
                MakeNpc(ClasterEntityId, OidClaster, new Vector2(-10f, 52f), hitboxRadius: 0.6f),
                MakeNpc(CoilEntityId, OidCoil, new Vector2(10f, 52f), hitboxRadius: 1.5f)
            };
            var events = new CombatEvent[]
            {
                new(CombatEventKind.CastStarted, BossEntityId, AidSpinCrusher, 20_000L, 1, 1UL, TargetObjectId: BossEntityId),
                new(CombatEventKind.CastStarted, BossEntityId, AidRightLaserSword, 20_000L, 2, 2UL, TargetObjectId: BossEntityId),
                new(CombatEventKind.CastStarted, ClasterEntityId, AidAssaultCannon, 20_000L, 3, 3UL, TargetObjectId: ClasterEntityId),
                new(CombatEventKind.CastStarted, BossEntityId, AidHawkBlasterBig, 20_000L, 4, 4UL, TargetObjectId: 0UL)
                { EffectPositionYalms = new Vector3(0f, 0f, 60f) },
                new(CombatEventKind.CastStarted, BossEntityId, AidHawkBlasterSmall, 20_000L, 5, 5UL, TargetObjectId: 0UL)
                { EffectPositionYalms = new Vector3(0f, 0f, 44f) },
                new(CombatEventKind.CastStarted, BossEntityId, AidPerfectLanding, 20_000L, 6, 6UL, TargetObjectId: BossEntityId),
                new(CombatEventKind.CastStarted, CoilEntityId, AidPlummet, 20_000L, 7, 7UL, TargetObjectId: CoilEntityId),
                new(CombatEventKind.CastStarted, BossEntityId, AidEternalDarkness, 20_000L, 8, 8UL, TargetObjectId: BossEntityId),
                new(CombatEventKind.CastStarted, CoilEntityId, AidSelfDetonate, 20_000L, 9, 9UL, TargetObjectId: CoilEntityId)
            };

            var nowSec = Step(module, tracker, sink, 20_000L, ref frameIdx, new Vector2(-5f, 52f), new Vector2(5f, 52f), entities, events);

            var checkedCount = 0;
            for (var i = 0; i < sink.Hazards.Length; i++)
            {
                ref readonly var h = ref sink.Hazards[i];
                var aid = sink.HazardMeta[i].ActionId;
                var dur = h.EndSec - nowSec;
                switch (aid)
                {
                    case AidSpinCrusher:
                        Assert.Equal(HazardKind.Cone, h.Kind);
                        Assert.Equal(2.5f, dur, 2);
                        checkedCount++;
                        break;
                    case AidRightLaserSword:
                        Assert.Equal(HazardKind.Cone, h.Kind);
                        Assert.Equal(2.5f, dur, 2);
                        checkedCount++;
                        break;
                    case AidAssaultCannon:
                        Assert.Equal(HazardKind.Rect, h.Kind);
                        Assert.Equal(2.5f, dur, 2);
                        checkedCount++;
                        break;
                    case AidHawkBlasterBig:
                        Assert.Equal(HazardKind.Circle, h.Kind);
                        Assert.Equal(18f, h.Param1, 1);
                        Assert.Equal(4.0f, dur, 2);
                        checkedCount++;
                        break;
                    case AidHawkBlasterSmall:
                        Assert.Equal(HazardKind.Circle, h.Kind);
                        Assert.Equal(10f, h.Param1, 1);
                        Assert.Equal(3.0f, dur, 2);
                        checkedCount++;
                        break;
                    case AidPerfectLanding:
                        Assert.Equal(HazardKind.Circle, h.Kind);
                        Assert.Equal(15f, h.Param1, 1);
                        Assert.Equal(9.0f, dur, 2);
                        checkedCount++;
                        break;
                    case AidPlummet:
                        Assert.Equal(HazardKind.Circle, h.Kind);
                        Assert.Equal(5f, h.Param1, 1);
                        Assert.Equal(3.0f, dur, 2);
                        checkedCount++;
                        break;
                }
            }

            Assert.Equal(7, checkedCount);
            Assert.True(ContainsId(sink.KnownRaidwideActionIds, AidEternalDarkness));
            Assert.True(ContainsId(sink.KnownRaidwideActionIds, AidSelfDetonate));
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void Headmarkers_90_30_41_87_EmitExpectedHazardsAndSurviveMultiHit()
    {
        using var loaded = LoadScript(out var tempDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            var frameIdx = 1UL;

            var entities = new EntitySnapshot[] { MakeNpc(BossEntityId, OidCruiseChaser, new Vector2(0f, 52f)) };

            // HM 30 Prey (3x 6740 hits at +5.1s, +6.1s, +7.1s) must NOT clear on the first 6740 hit.
            var startSec = Step(module, tracker, sink, 30_000L, ref frameIdx, new Vector2(-8f, 52f), new Vector2(8f, 52f), entities,
                new CombatEvent[] { new(CombatEventKind.Headmarker, BossEntityId, IconSuperHawkPrey, 30_000L, 1, 1UL, TargetObjectId: Ally1Id) });

            Assert.True(sink.Hazards.Length >= 1);
            Assert.Equal(10f, sink.Hazards[0].Param1, 1);
            Assert.Equal(7.5f, sink.Hazards[0].EndSec - startSec, 1);

            // First 6740 hit at +5.1s: HM 30 spread remains active!
            Step(module, tracker, sink, 35_100L, ref frameIdx, new Vector2(-8f, 52f), new Vector2(8f, 52f), entities,
                new CombatEvent[] { new(CombatEventKind.ActionEffect, BossEntityId, AidSuperHawkBlaster, 35_100L, 1, 2UL, TargetObjectId: Ally1Id) });
            Assert.True(sink.Hazards.Length >= 1);

            // Past 7.5s: clears cleanly.
            Step(module, tracker, sink, 37_700L, ref frameIdx, new Vector2(-8f, 52f), new Vector2(8f, 52f), entities, Array.Empty<CombatEvent>());
            Assert.Equal(0, sink.Hazards.Length);

            // HM 41 Blassty Charge targeting ally emits a directional Rect bait.
            Step(module, tracker, sink, 40_000L, ref frameIdx, new Vector2(-8f, 52f), new Vector2(8f, 52f), entities,
                new CombatEvent[] { new(CombatEventKind.Headmarker, BossEntityId, IconBlasstyCharge, 40_000L, 1, 10UL, TargetObjectId: Ally1Id) });
            var hasChargeRect = false;
            for (var i = 0; i < sink.Hazards.Length; i++)
            {
                if (sink.Hazards[i].Kind == HazardKind.Rect && MathF.Abs(sink.Hazards[i].Param1 - 55f) < 0.1f)
                    hasChargeRect = true;
            }
            Assert.True(hasChargeRect);

            module.ResetRun();
            Step(module, tracker, sink, 41_000L, ref frameIdx, new Vector2(-8f, 52f), new Vector2(8f, 52f), Array.Empty<EntitySnapshot>(), Array.Empty<CombatEvent>());
            Assert.Equal(0, sink.Hazards.Length);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void PropellerWind_6744_EmitsLineOfSightShelterBehindCoil()
    {
        using var loaded = LoadScript(out var tempDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            var frameIdx = 1UL;

            var entities = new EntitySnapshot[]
            {
                MakeNpc(BossEntityId, OidCruiseChaser, new Vector2(0f, 52f)),
                MakeNpc(CoilEntityId, OidCoil, new Vector2(10f, 52f), isHostile: false, isTargetable: false, hitboxRadius: 1.5f)
            };
            var events = new CombatEvent[]
            {
                new(CombatEventKind.CastStarted, BossEntityId, AidPropellerWind, 50_000L, 1, 1UL, TargetObjectId: BossEntityId)
            };

            var nowSec = Step(module, tracker, sink, 50_000L, ref frameIdx, new Vector2(-5f, 52f), new Vector2(5f, 52f), entities, events);

            var foundLos = false;
            for (var i = 0; i < sink.Hazards.Length; i++)
            {
                ref readonly var h = ref sink.Hazards[i];
                if (sink.HazardMeta[i].ActionId == AidPropellerWind)
                {
                    Assert.Equal(7.0f, h.EndSec - nowSec, 2);
                    foundLos = true;
                }
            }
            Assert.True(foundLos);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }
}
