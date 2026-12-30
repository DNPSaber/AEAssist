using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Mechanics;

/// <summary>
/// Regression and behavior tests for The Great Hunt Normal (t06rathalos, Territory 761).
/// Covers real circular arena bounds, Normal actor OIDs, three-bucket ownership, EX5 exclusion,
/// AutoHazardSensor exclusion (10359), explicit Lumina cast durations, fireball stacks (10358/11532),
/// spread (10350), voidzone drops (11450/11533), add cleave (10366 on 0x212A), and ResetRun.
/// </summary>
public sealed class T06RathalosMechanicsTests
{
    private const uint TerritoryT06 = 761u;
    private const uint OidBoss = 0x2129u;
    private const uint OidAddSteppeSheep = 0x212Cu;
    private const uint OidAddCoeurl = 0x212Du;
    private const uint OidAddExtra = 0x212Bu;
    private const uint OidAddGarula = 0x212Eu;
    private const uint OidAddCleave = 0x212Au;

    private const uint AidSpreadFlamingRecoil = 10350u;
    private const uint AidStackFireball = 10358u;
    private const uint AidRoundhouseKickOmen = 10359u;
    private const uint AidLullaby = 10363u;
    private const uint AidHeadbutt = 10364u;
    private const uint AidWideBlaster = 10365u;
    private const uint AidHeaveCleave = 10366u;
    private const uint AidRushCharge = 10367u;
    private const uint AidFireballDrop = 11450u;
    private const uint AidStackFireballAir = 11532u;
    private const uint AidFireballAirDrop = 11533u;

    private const ulong LocalPlayerId = 268541932UL;
    private const ulong AllyId = 268541933UL;
    private const ulong BossEntityId = 1073753235UL;
    private const ulong AddBaseEntityId = 1073753300UL;
    private const ulong HelperId = 1073753400UL;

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
        tempCacheDir = Path.Combine(Path.GetTempPath(), $"ae4_t06r_test_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempCacheDir);
        var scriptPath = Path.Combine(
            FindRepoRoot(), "data", "packs", "_official", "duties", "t06rathalos", "scripts", "T06rathalosEncounterScript.cs");
        var compiler = new EncounterScriptCompiler();
        var loaded = compiler.CompileFromFiles([scriptPath], tempCacheDir);
        Assert.True(loaded.Succeeded, $"t06rathalos script compile failed: {loaded.ErrorSummary}");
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
        bool isCasting = false,
        uint castActionId = 0u,
        long castRemainingMs = 0L,
        long castTotalMs = 0L,
        Vector3? castLocation = null,
        ulong? targetObjectId = null) => new(
        ObjectId: objectId,
        DataId: dataId,
        Category: category,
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
        CurrentTargetObjectId: targetObjectId)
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
            Header = new CombatFrameHeader(nowMs, TerritoryT06, frameIndex++),
            Player = MakePlayer(playerXZ),
            Entities = entities,
            Party = party ?? new PartyMemberSnapshot[]
            {
                new(0, LocalPlayerId, JobId.Paladin, 70, 50_000u, 50_000u, 10_000u, 10_000u, false)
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
    public void RegisterOwnedIds_CoversRealArenaAddsAndShells_AndExcludesEx5AndAutoSensor()
    {
        using var loaded = LoadT06Script(out var tempDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            var frameIdx = 1UL;

            var entities = new EntitySnapshot[]
            {
                MakeNpc(BossEntityId, OidBoss, new Vector3(100f, 0f, 100f), CombatEntityCategory.Hostile, isTargetable: true, isHostile: true, hitboxRadius: 5f),
                MakeNpc(AddBaseEntityId, OidAddSteppeSheep, new Vector3(108f, 0f, 100f), CombatEntityCategory.Hostile, isTargetable: true, isHostile: true, hitboxRadius: 1.5f),
                MakeNpc(AddBaseEntityId + 1UL, OidAddCoeurl, new Vector3(92f, 0f, 100f), CombatEntityCategory.Hostile, isTargetable: true, isHostile: true, hitboxRadius: 2f),
                MakeNpc(AddBaseEntityId + 2UL, OidAddExtra, new Vector3(100f, 0f, 108f), CombatEntityCategory.Hostile, isTargetable: true, isHostile: true, hitboxRadius: 1.5f),
                MakeNpc(AddBaseEntityId + 3UL, OidAddGarula, new Vector3(100f, 0f, 92f), CombatEntityCategory.Hostile, isTargetable: true, isHostile: true, hitboxRadius: 3f),
                MakeNpc(AddBaseEntityId + 4UL, OidAddCleave, new Vector3(110f, 0f, 108f), CombatEntityCategory.Hostile, isTargetable: true, isHostile: true, hitboxRadius: 2f)
            };

            Step(module, tracker, sink, 1_000L, ref frameIdx, new Vector2(100f, 106f), entities, []);

            // Real circular arena confirmed by planmap.lgb (r=26.5/24) and bg.lgb 11 perimeter boxes (24.02-26.68y).
            Assert.Equal(ArenaBoundsKind.Circle, sink.ArenaBounds.Kind);
            Assert.Equal(new Vector2(100f, 100f), sink.ArenaBounds.Center);
            Assert.Equal(24.5f, sink.ArenaBounds.Param1, 2);
            Assert.True(sink.ArenaBounds.ContainsRawPoint(new Vector2(122f, 100f)));
            Assert.False(sink.ArenaBounds.ContainsRawPoint(new Vector2(126f, 100f)));

            var ownedActions = sink.EngineOwnedActionIds.ToArray();
            uint[] required =
            [
                10345u, AidSpreadFlamingRecoil, 10351u, 10353u, 10355u, 10356u, 10357u,
                AidStackFireball, AidLullaby, AidHeadbutt, AidWideBlaster, AidHeaveCleave,
                AidRushCharge, AidFireballDrop, AidStackFireballAir, AidFireballAirDrop
            ];
            foreach (var aid in required)
                Assert.Contains(aid, ownedActions);

            // Clean Omen=194 action 10359 (Roundhouse Kick) stays unowned for AutoHazardSensor.
            Assert.DoesNotContain(AidRoundhouseKickOmen, ownedActions);
            Assert.Equal(0, sink.EngineOwnedHeadmarkerIds.Length);
            Assert.Equal(0, sink.EngineOwnedTetherIds.Length);

            // EX5 extreme-only action IDs must never be owned.
            uint[] ex5Ids =
            [
                10323u, 10324u, 10325u, 10326u, 10327u, 10328u, 10329u, 10330u,
                10331u, 10332u, 10333u, 10334u, 10335u, 10336u, 10337u, 10338u,
                10339u, 10340u, 10341u, 10342u, 10343u, 10344u, 11530u, 11531u
            ];
            foreach (var badId in ex5Ids)
                Assert.DoesNotContain(badId, ownedActions);

            // Normal add OIDs are prioritized; EX5 OIDs are absent.
            var priority = sink.PriorityTargets;
            Assert.Equal(5, priority.Length);
            for (var i = 0; i < 5; i++)
                Assert.Contains(AddBaseEntityId + (ulong)i, new[] { priority[0].EntityId, priority[1].EntityId, priority[2].EntityId, priority[3].EntityId, priority[4].EntityId });
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void SimpleAoe_UsesExplicitLuminaDurationsAndDelayedSnapshots()
    {
        using var loaded = LoadT06Script(out var tempDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            var frameIdx = 1UL;

            var entities = new EntitySnapshot[]
            {
                MakeNpc(BossEntityId, OidBoss, new Vector3(100f, 0f, 100f), CombatEntityCategory.Hostile, isTargetable: true, isHostile: true, hitboxRadius: 5f),
                MakeNpc(HelperId, 0u, new Vector3(106f, 0f, 100f), isCasting: true, castActionId: AidLullaby, castRemainingMs: 3_000L, castTotalMs: 3_000L, castLocation: new Vector3(106f, 0f, 100f)),
                MakeNpc(HelperId + 1UL, 0u, new Vector3(100f, 0f, 90f), isCasting: true, castActionId: AidRushCharge, castRemainingMs: 2_000L, castTotalMs: 2_000L, castLocation: new Vector3(100f, 0f, 110f)),
                MakeNpc(HelperId + 2UL, 0u, new Vector3(100f, 0f, 100f), isCasting: true, castActionId: AidWideBlaster, castRemainingMs: 5_500L, castTotalMs: 5_500L, castLocation: new Vector3(100f, 0f, 100f)),
                MakeNpc(HelperId + 3UL, 0u, new Vector3(95f, 0f, 100f), isCasting: true, castActionId: AidHeadbutt, castRemainingMs: 2_500L, castTotalMs: 2_500L, castLocation: new Vector3(95f, 0f, 100f))
            };

            var nowSec = Step(
                module, tracker, sink, 20_000L, ref frameIdx, new Vector2(100f, 106f), entities,
                [
                    new CombatEvent(CombatEventKind.CastStarted, HelperId, AidLullaby, 20_000L, 3, 1UL) { EffectPositionYalms = new Vector3(106f, 0f, 100f) },
                    new CombatEvent(CombatEventKind.CastStarted, HelperId + 1UL, AidRushCharge, 20_000L, 3, 2UL) { EffectPositionYalms = new Vector3(100f, 0f, 110f) },
                    new CombatEvent(CombatEventKind.CastStarted, HelperId + 2UL, AidWideBlaster, 20_000L, 3, 3UL) { EffectPositionYalms = new Vector3(100f, 0f, 100f) },
                    new CombatEvent(CombatEventKind.CastStarted, HelperId + 3UL, AidHeadbutt, 20_000L, 3, 4UL) { EffectPositionYalms = new Vector3(95f, 0f, 100f) }
                ]);

            void AssertHazard(uint aid, HazardKind kind, float expectedDuration, float expectedParam1, float expectedParam2 = 0f)
            {
                var idx = -1;
                for (var i = 0; i < sink.HazardMeta.Length; i++)
                {
                    if (sink.HazardMeta[i].ActionId == aid)
                    {
                        idx = i;
                        break;
                    }
                }
                Assert.True(idx >= 0, $"Missing hazard for action {aid}");
                var h = sink.Hazards[idx];
                Assert.Equal(kind, h.Kind);
                Assert.Equal(expectedParam1, h.Param1, 2);
                Assert.Equal(expectedParam2, h.Param2, 2);
                Assert.Equal(expectedDuration, h.EndSec - nowSec, 1);
                Assert.True(h.StartSec >= h.EndSec - 0.4f);
            }

            AssertHazard(AidLullaby, HazardKind.Circle, 3.0f, 3.7f);
            AssertHazard(AidRushCharge, HazardKind.Rect, 2.0f, 20f, 4f);
            AssertHazard(AidWideBlaster, HazardKind.Cone, 5.5f, 31f, 1.047f);
            AssertHazard(AidHeadbutt, HazardKind.Rect, 2.5f, 4.92f, 1.5f);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void FireballStacks_Spread_AndVoidzoneDrops_WorkWithResetRun()
    {
        using var loaded = LoadT06Script(out var tempDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            var frameIdx = 1UL;
            var allyPos = new Vector3(106f, 0f, 100f);

            var party = new PartyMemberSnapshot[]
            {
                new(0, LocalPlayerId, JobId.Paladin, 70, 50_000u, 50_000u, 10_000u, 10_000u, false) { Role = JobRole.Tank, PositionYalms = new Vector3(100f, 0f, 100f) },
                new(1, AllyId, JobId.WhiteMage, 70, 40_000u, 40_000u, 10_000u, 10_000u, false) { Role = JobRole.Healer, PositionYalms = allyPos }
            };
            var entities = new EntitySnapshot[]
            {
                MakeNpc(BossEntityId, OidBoss, new Vector3(100f, 0f, 100f), CombatEntityCategory.Hostile, isTargetable: true, isHostile: true, hitboxRadius: 5f),
                MakeNpc(AllyId, 0u, allyPos, CombatEntityCategory.PartyMember, isTargetable: true)
            };

            // 10358 (5.0s) ground fireball stack with hysteresis.
            Step(
                module, tracker, sink, 40_000L, ref frameIdx, new Vector2(100f, 100f), entities,
                [new CombatEvent(CombatEventKind.CastStarted, BossEntityId, AidStackFireball, 40_000L, 3, 1UL, TargetObjectId: AllyId)],
                party);
            Assert.True(sink.HasGoal);
            Assert.Equal(new Vector2(106f, 100f), sink.Goal.TargetPosition);
            Step(module, tracker, sink, 40_250L, ref frameIdx, new Vector2(100f, 100f), entities, [], party);
            Assert.True(sink.Goal.IsPartyStack);

            Step(
                module, tracker, sink, 45_000L, ref frameIdx, new Vector2(106f, 100f), entities,
                [new CombatEvent(CombatEventKind.ActionEffect, BossEntityId, AidStackFireball, 45_000L, 3, 2UL, TargetObjectId: AllyId)],
                party);
            Assert.False(sink.HasGoal);

            // 11532 (3.0s) Normal counterpart airborne fireball stack.
            Step(
                module, tracker, sink, 50_000L, ref frameIdx, new Vector2(100f, 100f), entities,
                [new CombatEvent(CombatEventKind.CastStarted, BossEntityId, AidStackFireballAir, 50_000L, 3, 3UL, TargetObjectId: AllyId)],
                party);
            Assert.True(sink.HasGoal);
            Step(module, tracker, sink, 50_250L, ref frameIdx, new Vector2(100f, 100f), entities, [], party);
            Assert.True(sink.Goal.IsPartyStack);

            Step(
                module, tracker, sink, 53_000L, ref frameIdx, new Vector2(106f, 100f), entities,
                [new CombatEvent(CombatEventKind.ActionEffect, BossEntityId, AidStackFireballAir, 53_000L, 3, 4UL, TargetObjectId: AllyId)],
                party);
            Assert.False(sink.HasGoal);

            // 10350 (5.0s) spread emits Circle 5f + 0.5f player hitbox = 5.5f on ally.
            var spreadNowSec = Step(
                module, tracker, sink, 60_000L, ref frameIdx, new Vector2(100f, 100f), entities,
                [new CombatEvent(CombatEventKind.CastStarted, BossEntityId, AidSpreadFlamingRecoil, 60_000L, 3, 5UL, TargetObjectId: AllyId)],
                party);
            Assert.Equal(1, sink.Hazards.Length);
            Assert.Equal(HazardKind.Circle, sink.Hazards[0].Kind);
            Assert.Equal(5.5f, sink.Hazards[0].Param1, 2);
            Assert.Equal(5.0f, sink.Hazards[0].EndSec - spreadNowSec, 1);

            Step(
                module, tracker, sink, 65_000L, ref frameIdx, new Vector2(100f, 100f), entities,
                [new CombatEvent(CombatEventKind.CastFinished, BossEntityId, AidSpreadFlamingRecoil, 65_000L, 3, 6UL, TargetObjectId: AllyId)],
                party);
            Assert.Equal(0, sink.Hazards.Length);

            // Voidzone drops 11450 and 11533 emit persistent Circle 5f fire puddles.
            Step(
                module, tracker, sink, 70_000L, ref frameIdx, new Vector2(100f, 100f), entities,
                [
                    new CombatEvent(CombatEventKind.ActionEffect, BossEntityId, AidFireballDrop, 70_000L, 3, 7UL) { EffectPositionYalms = new Vector3(110f, 0f, 100f) },
                    new CombatEvent(CombatEventKind.ActionEffect, BossEntityId, AidFireballAirDrop, 70_000L, 3, 8UL) { EffectPositionYalms = new Vector3(90f, 0f, 100f) }
                ],
                party);
            Assert.Equal(2, sink.Hazards.Length);
            Assert.Equal(HazardKind.Circle, sink.Hazards[0].Kind);
            Assert.Equal(5f, sink.Hazards[0].Param1, 2);

            module.ResetRun();
            tracker.Reset();
            Step(module, tracker, sink, 72_000L, ref frameIdx, new Vector2(100f, 100f), entities, [], party);
            Assert.Equal(0, sink.Hazards.Length);
            Assert.False(sink.HasGoal);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void Cleave_10366_EmitsConeForAdd0x212A_AndClearsOnReset()
    {
        using var loaded = LoadT06Script(out var tempDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            var frameIdx = 1UL;
            var allyPos = new Vector3(106f, 0f, 100f);

            var party = new PartyMemberSnapshot[]
            {
                new(0, LocalPlayerId, JobId.Paladin, 70, 50_000u, 50_000u, 10_000u, 10_000u, false) { Role = JobRole.Tank, PositionYalms = new Vector3(96f, 0f, 100f) },
                new(1, AllyId, JobId.WhiteMage, 70, 40_000u, 40_000u, 10_000u, 10_000u, false) { Role = JobRole.Healer, PositionYalms = allyPos }
            };
            var entities = new EntitySnapshot[]
            {
                MakeNpc(BossEntityId, OidBoss, new Vector3(100f, 0f, 100f), CombatEntityCategory.Hostile, isTargetable: true, isHostile: true, hitboxRadius: 5f),
                MakeNpc(AllyId, 0u, allyPos, CombatEntityCategory.PartyMember, isTargetable: true),
                MakeNpc(AddBaseEntityId, OidAddCleave, new Vector3(106f, 0f, 108f), CombatEntityCategory.Hostile, isTargetable: true, isHostile: true, hitboxRadius: 2f, targetObjectId: AllyId)
            };

            Step(module, tracker, sink, 10_000L, ref frameIdx, new Vector2(96f, 100f), entities, [], party);
            Assert.Equal(1, sink.Hazards.Length);
            Assert.Equal(HazardKind.Cone, sink.Hazards[0].Kind);
            Assert.Equal(13f, sink.Hazards[0].Param1, 2);
            Assert.Equal(1.047f, sink.Hazards[0].Param2, 2);
            Assert.Equal(AidHeaveCleave, sink.HazardMeta[0].ActionId);

            module.ResetRun();
            tracker.Reset();
            entities = new EntitySnapshot[]
            {
                MakeNpc(BossEntityId, OidBoss, new Vector3(100f, 0f, 100f), CombatEntityCategory.Hostile, isTargetable: true, isHostile: true, hitboxRadius: 5f),
                MakeNpc(AllyId, 0u, allyPos, CombatEntityCategory.PartyMember, isTargetable: true)
            };
            Step(module, tracker, sink, 12_000L, ref frameIdx, new Vector2(96f, 100f), entities, [], party);
            Assert.Equal(0, sink.Hazards.Length);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }
}
