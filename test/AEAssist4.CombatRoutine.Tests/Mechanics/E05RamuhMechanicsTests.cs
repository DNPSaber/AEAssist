using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Mechanics;

/// <summary>
/// Regression and behavior tests for Eden's Verse: Fulmination Normal (e05ramuh, Territory 902).
/// Covers three-bucket ownership, E5S exclusion, explicit Lumina durations, Deadly Discharge (19347)
/// 10y split left/right knockback, Gallop (19351) no-Omen rect, Stormcloud HM 110 spread + 19356/11523 voidzone,
/// CombatHints (19353/19354/19363), and clean teardown/ResetRun.
/// </summary>
public sealed class E05RamuhMechanicsTests
{
    private const uint TerritoryE5N = 902u;
    private const uint BossDataId = 0x2D02u;        // 11522 Ramuh
    private const uint StormcloudDataId = 0x2D03u;  // 11523 Stormcloud
    private const uint WillOfRamuhDataId = 0x2D05u; // 11525 Will of Ramuh
    private const uint WillOfIxionDataId = 0x2D06u; // 11526 Will of Ixion

    private const uint AidJudgmentJolt = 19343u;
    private const uint AidDeadlyDischarge = 19347u;
    private const uint AidGallop = 19351u;
    private const uint AidJudgmentVolts = 19353u;
    private const uint AidDivineJudgmentVolts = 19354u;
    private const uint AidLightningBolt = 19356u;
    private const uint AidShockStrike = 19361u;
    private const uint AidCripplingBlow = 19363u;
    private const uint AidVoltStrike = 19698u;
    private const uint AidImpact = 20026u;

    private const uint IconStormcloud = 110u;

    private const ulong LocalPlayerId = 268541932UL;
    private const ulong AllyId = 268541933UL;
    private const ulong BossEntityId = 1073753235UL;
    private const ulong HelperId = 1073753255UL;
    private const ulong CloudEntityId = 1073753299UL;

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

    private static EncounterScriptLoadResult LoadE5NScript(out string tempCacheDir)
    {
        tempCacheDir = Path.Combine(Path.GetTempPath(), $"ae4_e5n_test_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempCacheDir);
        var scriptPath = Path.Combine(
            FindRepoRoot(), "data", "packs", "_official", "duties", "e05ramuh", "scripts", "E05ramuhEncounterScript.cs");
        var compiler = new EncounterScriptCompiler();
        var loaded = compiler.CompileFromFiles([scriptPath], tempCacheDir);
        Assert.True(loaded.Succeeded, $"e05ramuh script compile failed: {loaded.ErrorSummary}");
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
        JobId: JobId.Paladin,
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
        Role = JobRole.Tank
    };

    private static EntitySnapshot MakeNpc(
        ulong objectId,
        uint dataId,
        Vector3 pos,
        CombatEntityCategory category = CombatEntityCategory.Friendly,
        bool isTargetable = false,
        bool isHostile = false,
        float hitboxRadius = 0.5f,
        float facingRad = 0f,
        bool isCasting = false,
        uint castActionId = 0u,
        long castRemainingMs = 0L,
        long castTotalMs = 0L,
        Vector3? castLocation = null) => new(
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

    private static float Step(
        EncounterModule module,
        EncounterWorldTracker tracker,
        EncounterMechanicSink sink,
        long nowMs,
        ref ulong frameIndex,
        Vector2 playerXZ,
        EntitySnapshot[] entities,
        CombatEvent[] events,
        PartyMemberSnapshot[]? party = null)
    {
        var frame = new CombatFrame
        {
            Header = new CombatFrameHeader(nowMs, TerritoryE5N, frameIndex++),
            Player = MakePlayer(playerXZ),
            Entities = entities,
            Party = party ?? new PartyMemberSnapshot[]
            {
                new(0, LocalPlayerId, JobId.Paladin, 80, 120_000u, 120_000u, 10_000u, 10_000u, false)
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
    public void RegisterOwnedIds_CoversVerifiedE5NIdsAndExcludesSavageIds()
    {
        using var loaded = LoadE5NScript(out var tempDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            var frameIdx = 1UL;

            var entities = new EntitySnapshot[]
            {
                MakeNpc(BossEntityId, BossDataId, new Vector3(100f, 0f, 95f), CombatEntityCategory.Hostile, isTargetable: true, isHostile: true, hitboxRadius: 4.5f)
            };
            Step(module, tracker, sink, 1_000L, ref frameIdx, new Vector2(100f, 102f), entities, []);

            // Rect arena verified by 3/3 FFLogs player bounds and planmap.lgb.
            Assert.Equal(ArenaBoundsKind.Rect, sink.ArenaBounds.Kind);
            Assert.Equal(new Vector2(100f, 100f), sink.ArenaBounds.Center);
            Assert.Equal(19.5f, sink.ArenaBounds.Param1, 2);
            Assert.Equal(14.5f, sink.ArenaBounds.Param2, 2);

            uint[] requiredActions =
            [
                19341u, 19342u, AidJudgmentJolt, 19344u, 19345u, 19346u, AidDeadlyDischarge,
                19350u, AidGallop, 19352u, AidJudgmentVolts, AidDivineJudgmentVolts,
                19355u, AidLightningBolt, 19360u, AidShockStrike, AidCripplingBlow,
                19403u, AidVoltStrike, AidImpact, 20066u
            ];
            var ownedActions = sink.EngineOwnedActionIds.ToArray();
            foreach (var aid in requiredActions)
                Assert.Contains(aid, ownedActions);

            var ownedIcons = sink.EngineOwnedHeadmarkerIds.ToArray();
            Assert.Contains(IconStormcloud, ownedIcons);

            // E5S savage-only IDs and unobserved variants must never be owned.
            uint[] excludedIds =
            [
                19340u, 19348u, 19349u, 19357u, 19358u, 19359u, 19364u,
                19365u, 19366u, 19367u, 19370u, 19371u, 19373u, 19374u,
                19375u, 19376u, 19379u, 19380u, 19381u, 19382u, 19384u,
                19387u, 19392u, 19394u, 19396u, 19398u, 19402u, 19404u,
                19699u, 20027u, 20039u, 20046u
            ];
            foreach (var badId in excludedIds)
                Assert.DoesNotContain(badId, ownedActions);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void SimpleAoe_UsesExplicitLuminaDurationsAndDelayedSnapshots()
    {
        using var loaded = LoadE5NScript(out var tempDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            var frameIdx = 1UL;

            var entities = new EntitySnapshot[]
            {
                MakeNpc(BossEntityId, BossDataId, new Vector3(100f, 0f, 95f), CombatEntityCategory.Hostile, isTargetable: true, isHostile: true, hitboxRadius: 4.5f),
                MakeNpc(HelperId, WillOfIxionDataId, new Vector3(75f, 0f, 102.5f), facingRad: MathF.PI * 0.5f, isCasting: true, castActionId: AidGallop, castRemainingMs: 4_500L, castTotalMs: 4_500L, castLocation: new Vector3(75f, 0f, 102.5f))
            };

            // Judgment Jolt (7.0s, r=22) at north-west corner (90, 90).
            var helperJolt = MakeNpc(HelperId + 1UL, 0u, new Vector3(90f, 0f, 90f), isCasting: true, castActionId: AidJudgmentJolt, castRemainingMs: 7_000L, castTotalMs: 7_000L, castLocation: new Vector3(90f, 0f, 90f));
            var helperShock = MakeNpc(HelperId + 2UL, 0u, new Vector3(105f, 0f, 100f), isCasting: true, castActionId: AidShockStrike, castRemainingMs: 2_500L, castTotalMs: 2_500L, castLocation: new Vector3(105f, 0f, 100f));
            var helperVolt = MakeNpc(HelperId + 3UL, 0u, new Vector3(110f, 0f, 100f), isCasting: true, castActionId: AidVoltStrike, castRemainingMs: 2_500L, castTotalMs: 2_500L, castLocation: new Vector3(110f, 0f, 100f));
            var helperImpact = MakeNpc(HelperId + 4UL, 0u, new Vector3(110f, 0f, 110f), isCasting: true, castActionId: AidImpact, castRemainingMs: 2_500L, castTotalMs: 2_500L, castLocation: new Vector3(110f, 0f, 110f));

            var nowSec = Step(
                module, tracker, sink, 33_000L, ref frameIdx, new Vector2(110f, 110f),
                [entities[0], entities[1], helperJolt, helperShock, helperVolt, helperImpact],
                [
                    new CombatEvent(CombatEventKind.CastStarted, HelperId, AidGallop, 33_000L, 3, 1UL) { EffectPositionYalms = new Vector3(75f, 0f, 102.5f) },
                    new CombatEvent(CombatEventKind.CastStarted, HelperId + 1UL, AidJudgmentJolt, 33_000L, 3, 2UL) { EffectPositionYalms = new Vector3(90f, 0f, 90f) },
                    new CombatEvent(CombatEventKind.CastStarted, HelperId + 2UL, AidShockStrike, 33_000L, 3, 3UL) { EffectPositionYalms = new Vector3(105f, 0f, 100f) },
                    new CombatEvent(CombatEventKind.CastStarted, HelperId + 3UL, AidVoltStrike, 33_000L, 3, 4UL) { EffectPositionYalms = new Vector3(110f, 0f, 100f) },
                    new CombatEvent(CombatEventKind.CastStarted, HelperId + 4UL, AidImpact, 33_000L, 3, 5UL) { EffectPositionYalms = new Vector3(110f, 0f, 110f) }
                ]);

            void AssertHazard(uint aid, HazardKind kind, float expectedDuration, float expectedParam1, float expectedParam2 = 0f)
            {
                var found = -1;
                for (var i = 0; i < sink.HazardMeta.Length; i++)
                {
                    if (sink.HazardMeta[i].ActionId == aid)
                    {
                        found = i;
                        break;
                    }
                }
                Assert.True(found >= 0, $"Missing hazard for action {aid}");
                var h = sink.Hazards[found];
                Assert.Equal(kind, h.Kind);
                Assert.Equal(expectedParam1, h.Param1, 2);
                Assert.Equal(expectedParam2, h.Param2, 2);
                Assert.Equal(expectedDuration, h.EndSec - nowSec, 1);
                Assert.True(h.StartSec >= h.EndSec - 0.4f, $"Delayed snapshot violated for {aid}: start={h.StartSec} end={h.EndSec}");
            }

            AssertHazard(AidGallop, HazardKind.Rect, 4.5f, 50f, 2.5f);
            AssertHazard(AidJudgmentJolt, HazardKind.Circle, 7.0f, 22f);
            AssertHazard(AidShockStrike, HazardKind.Circle, 2.5f, 3f);
            AssertHazard(AidVoltStrike, HazardKind.Circle, 2.5f, 5f);
            AssertHazard(AidImpact, HazardKind.Circle, 2.5f, 3f);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void DeadlyDischarge_EmitsCenterRectAndSplitLeftRightKnockback_AndClearsOnFinish()
    {
        using var loaded = LoadE5NScript(out var tempDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            var frameIdx = 1UL;

            var willPos = new Vector3(100f, 0f, 81f);
            var entities = new EntitySnapshot[]
            {
                MakeNpc(BossEntityId, BossDataId, new Vector3(100f, 0f, 95f), CombatEntityCategory.Hostile, isTargetable: true, isHostile: true, hitboxRadius: 4.5f),
                MakeNpc(HelperId, WillOfRamuhDataId, willPos, facingRad: 0f, isCasting: true, castActionId: AidDeadlyDischarge, castRemainingMs: 4_500L, castTotalMs: 4_500L, castLocation: willPos)
            };

            var nowSec = Step(
                module, tracker, sink, 98_500L, ref frameIdx, new Vector2(95f, 100f), entities,
                [new CombatEvent(CombatEventKind.CastStarted, HelperId, AidDeadlyDischarge, 98_500L, 3, 1UL) { EffectPositionYalms = willPos }]);

            // Verify center charge lane hazard (40x4, 4.5s duration).
            Assert.Equal(1, sink.Hazards.Length);
            Assert.Equal(AidDeadlyDischarge, sink.HazardMeta[0].ActionId);
            Assert.Equal(HazardKind.Rect, sink.Hazards[0].Kind);
            Assert.Equal(40f, sink.Hazards[0].Param1, 2);
            Assert.Equal(4f, sink.Hazards[0].Param2, 2);
            Assert.Equal(4.5f, sink.Hazards[0].EndSec - nowSec, 1);

            // Verify 10y split left/right knockback pushing left side to -X and right side to +X.
            Assert.Equal(1, sink.Knockbacks.Length);
            var kb = sink.Knockbacks[0];
            Assert.Equal(AidDeadlyDischarge, kb.ActionId);
            Assert.True(kb.IsSplitLeftRight);
            Assert.Equal(10f, kb.DistanceYalms, 2);

            var leftDir = KnockbackPreImage.ResolveSplitLeftRightDirection(kb.OriginXZ, kb.DirectionRad, new Vector2(95f, 100f));
            var rightDir = KnockbackPreImage.ResolveSplitLeftRightDirection(kb.OriginXZ, kb.DirectionRad, new Vector2(105f, 100f));
            Assert.True(leftDir.X < -0.99f && MathF.Abs(leftDir.Y) < 0.01f);
            Assert.True(rightDir.X > 0.99f && MathF.Abs(rightDir.Y) < 0.01f);

            // CastFinished cleanly removes both center hazard and knockback.
            entities[1] = MakeNpc(HelperId, WillOfRamuhDataId, willPos, facingRad: 0f);
            Step(
                module, tracker, sink, 103_100L, ref frameIdx, new Vector2(85f, 100f), entities,
                [new CombatEvent(CombatEventKind.CastFinished, HelperId, AidDeadlyDischarge, 103_100L, 3, 2UL)]);

            Assert.Equal(0, sink.Hazards.Length);
            Assert.Equal(0, sink.Knockbacks.Length);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void StormcloudHeadmarker110_SpreadsThenClearsOn19356_AndVoidzoneTracks8yPuddle()
    {
        using var loaded = LoadE5NScript(out var tempDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            var frameIdx = 1UL;

            var allyPos = new Vector3(84f, 0f, 109f);
            var party = new PartyMemberSnapshot[]
            {
                new(0, LocalPlayerId, JobId.Paladin, 80, 120_000u, 120_000u, 10_000u, 10_000u, false) { Role = JobRole.Tank, PositionYalms = new Vector3(100f, 0f, 100f) },
                new(1, AllyId, JobId.WhiteMage, 80, 90_000u, 90_000u, 10_000u, 10_000u, false) { Role = JobRole.Healer, PositionYalms = allyPos }
            };
            var entities = new EntitySnapshot[]
            {
                MakeNpc(BossEntityId, BossDataId, new Vector3(100f, 0f, 95f), CombatEntityCategory.Hostile, isTargetable: true, isHostile: true, hitboxRadius: 4.5f),
                MakeNpc(AllyId, 0u, allyPos, CombatEntityCategory.PartyMember, isTargetable: true)
            };

            // HM 110 on ally emits an 8y deterministic spread circle lasting ~10.5s.
            var hmSec = Step(
                module, tracker, sink, 199_080L, ref frameIdx, new Vector2(100f, 100f), entities,
                [new CombatEvent(CombatEventKind.Headmarker, AllyId, IconStormcloud, 199_080L, 4, 1UL, TargetObjectId: AllyId)],
                party);

            Assert.Equal(1, sink.Hazards.Length);
            Assert.Equal(HazardKind.Circle, sink.Hazards[0].Kind);
            Assert.Equal(8f, sink.Hazards[0].Param1, 2);
            Assert.Equal(10.5f, sink.Hazards[0].EndSec - hmSec, 1);

            // First 19356 Lightning Bolt clears HM 110 spread and spawns an active 8y voidzone at StartSec == nowSec.
            var entitiesWithCloud = new EntitySnapshot[]
            {
                entities[0],
                entities[1],
                MakeNpc(CloudEntityId, StormcloudDataId, allyPos, CombatEntityCategory.Friendly, isTargetable: false)
            };
            var boltSec = Step(
                module, tracker, sink, 209_210L, ref frameIdx, new Vector2(100f, 100f), entitiesWithCloud,
                [new CombatEvent(CombatEventKind.ActionEffect, CloudEntityId, AidLightningBolt, 209_210L, 3, 2UL) { EffectPositionYalms = allyPos }],
                party);

            Assert.Equal(1, sink.Hazards.Length);
            Assert.Equal(HazardKind.Circle, sink.Hazards[0].Kind);
            Assert.Equal(8f, sink.Hazards[0].Param1, 2);
            Assert.Equal(new Vector2(84f, 109f), sink.Hazards[0].Origin);
            Assert.Equal(boltSec, sink.Hazards[0].StartSec, 2);

            // ResetRun clears all transient hazards and knockbacks cleanly.
            module.ResetRun();
            tracker.Reset();
            Step(module, tracker, sink, 215_000L, ref frameIdx, new Vector2(100f, 100f), [entities[0]], [], party);
            Assert.Equal(0, sink.Hazards.Length);
            Assert.Equal(0, sink.Knockbacks.Length);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void CombatHints_EmitRaidwidesAndTankBuster()
    {
        using var loaded = LoadE5NScript(out var tempDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            var frameIdx = 1UL;

            var entities = new EntitySnapshot[]
            {
                MakeNpc(BossEntityId, BossDataId, new Vector3(100f, 0f, 95f), CombatEntityCategory.Hostile, isTargetable: true, isHostile: true, hitboxRadius: 4.5f, isCasting: true, castActionId: AidCripplingBlow, castRemainingMs: 5_000L, castTotalMs: 5_000L),
                MakeNpc(HelperId, 0u, new Vector3(100f, 0f, 95f), isCasting: true, castActionId: AidDivineJudgmentVolts, castRemainingMs: 6_500L, castTotalMs: 6_500L)
            };

            Step(
                module, tracker, sink, 75_800L, ref frameIdx, new Vector2(100f, 102f), entities,
                [
                    new CombatEvent(CombatEventKind.CastStarted, BossEntityId, AidCripplingBlow, 75_800L, 3, 1UL, TargetObjectId: LocalPlayerId),
                    new CombatEvent(CombatEventKind.CastStarted, HelperId, AidDivineJudgmentVolts, 75_800L, 3, 2UL)
                ]);

            Assert.NotNull(sink.NextTankBusterInSec);
            Assert.Equal(5.0f, sink.NextTankBusterInSec.Value, 1);
            Assert.NotEqual((byte)0, sink.TankBusterPlayersMask);
            Assert.NotNull(sink.NextRaidwideInSec);
            Assert.Contains(AidDivineJudgmentVolts, sink.KnownRaidwideActionIds.ToArray());

            // Verify Judgment Volts (19353) also fires raidwide hint.
            entities[1] = MakeNpc(HelperId, 0u, new Vector3(100f, 0f, 95f), isCasting: true, castActionId: AidJudgmentVolts, castRemainingMs: 6_500L, castTotalMs: 6_500L);
            Step(
                module, tracker, sink, 85_000L, ref frameIdx, new Vector2(100f, 102f), entities,
                [
                    new CombatEvent(CombatEventKind.CastFinished, HelperId, AidDivineJudgmentVolts, 82_300L, 3, 3UL),
                    new CombatEvent(CombatEventKind.CastStarted, HelperId, AidJudgmentVolts, 85_000L, 3, 4UL)
                ]);

            Assert.NotNull(sink.NextRaidwideInSec);
            Assert.Contains(AidJudgmentVolts, sink.KnownRaidwideActionIds.ToArray());
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }
}
