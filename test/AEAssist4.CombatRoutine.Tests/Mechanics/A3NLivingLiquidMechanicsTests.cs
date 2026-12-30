using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Mechanics;

public sealed class A3NLivingLiquidMechanicsTests
{
    private const uint TerritoryId = 444u;
    private const uint OidLivingLiquid = 0x132Du;
    private const uint OidLiquidHand = 0x132Eu;
    private const uint OidGearLubricant = 0x132Fu;
    private const uint OidPistonLubricant = 0x1330u;
    private const uint OidHelper = 0x1332u;

    private const ulong BossEntityId = 0x40000100UL;
    private const ulong HandEntityId = 0x40000101UL;
    private const ulong HelperEntityId = 0x40000102UL;
    private const ulong GearAddId = 0x40000110UL;
    private const ulong PistonAddId = 0x40000111UL;
    private const ulong SelfPlayerId = 0x10000001UL;
    private const ulong Ally1Id = 0x10000002UL;

    private const uint AidFluidSwingP1 = 4846u;
    private const uint AidProteanWaveBoss = 4848u;
    private const uint AidProteanWaveHelper = 4849u;
    private const uint AidSluiceSpread = 4851u;
    private const uint AidSluicePuddle = 4852u;
    private const uint AidFluidSwingP4 = 4853u;
    private const uint AidCascade = 4855u;
    private const uint AidFerrofluidP4 = 4858u;
    private const uint AidFluidStrikeP2 = 4861u;
    private const uint AidFluidStrikeSplit = 4862u;
    private const uint AidWashAway = 4863u;
    private const uint AidDrainage = 4868u;
    private const uint AidFerrofluidP3 = 4870u;
    private const uint AidMagnetism = 4871u;
    private const uint AidStrongMagnetism = 4872u;
    private const uint AidRepel = 4873u;

    private const uint IconSluice = 26u;
    private const uint IconMagnetPlus = 48u;
    private const uint IconMagnetMinus = 49u;
    private const uint TetherDrainage = 5u;
    private const uint TetherFerrofluid = 38u;

    private static readonly Vector2 ArenaCenter = new(58f, -63f);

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
        tempDir = Path.Combine(Path.GetTempPath(), $"ae4_a3n_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempDir);
        var path = Path.Combine(
            FindRepoRoot(), "data", "packs", "_official", "duties", "a3nlivingliquid", "scripts", "A3nlivingliquidEncounterScript.cs");
        var loaded = new EncounterScriptCompiler().CompileFromFiles([path], tempDir);
        Assert.True(loaded.Succeeded, loaded.ErrorSummary);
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

    private static bool ContainsId(ReadOnlySpan<uint> span, uint value)
    {
        for (var i = 0; i < span.Length; i++)
        {
            if (span[i] == value)
                return true;
        }
        return false;
    }

    private static EntitySnapshot MakeBoss(
        ulong id,
        uint dataId,
        Vector2 posXZ,
        ulong targetId = Ally1Id,
        bool isCasting = false,
        uint castActionId = 0u,
        long? castRemainingMs = null,
        Vector2? castLoc = null,
        float facing = 0f) =>
        new(
            ObjectId: id,
            DataId: dataId,
            Category: CombatEntityCategory.Hostile,
            PositionYalms: new Vector3(posXZ.X, 0f, posXZ.Y),
            HitboxRadiusYalms: 3.5f,
            FacingRadians: facing,
            IsMoving: false,
            IsCasting: isCasting,
            CastActionId: isCasting ? castActionId : null,
            CastRemainingMs: castRemainingMs,
            IsTargetable: true,
            IsHostile: true,
            IsDead: false,
            InCombat: true,
            CurrentHp: 500_000u,
            MaxHp: 500_000u,
            CurrentMp: 0u,
            MaxMp: 0u,
            CurrentTargetObjectId: targetId)
        {
            ObjectKind = EntityObjectKind.BattleNpc,
            CastLocation = castLoc.HasValue ? new Vector3(castLoc.Value.X, 0f, castLoc.Value.Y) : null
        };

    private static EntitySnapshot MakePlayerEntity(ulong id, Vector2 posXZ, JobRole role) =>
        new(
            ObjectId: id,
            DataId: 0u,
            Category: CombatEntityCategory.PartyMember,
            PositionYalms: new Vector3(posXZ.X, 0f, posXZ.Y),
            HitboxRadiusYalms: 0.5f,
            FacingRadians: 0f,
            IsMoving: false,
            IsCasting: false,
            CastActionId: null,
            CastRemainingMs: null,
            IsTargetable: true,
            IsHostile: false,
            IsDead: false,
            InCombat: true,
            CurrentHp: 15_000u,
            MaxHp: 15_000u,
            CurrentMp: 10_000u,
            MaxMp: 10_000u,
            CurrentTargetObjectId: BossEntityId)
        {
            ObjectKind = EntityObjectKind.Player
        };

    private static float Step(
        EncounterModule module,
        EncounterWorldTracker tracker,
        EncounterMechanicSink sink,
        long nowMs,
        ref ulong frameIdx,
        Vector2 selfPosXZ,
        Vector2 allyPosXZ,
        EntitySnapshot[] entities,
        CombatEvent[] events,
        JobRole selfRole = JobRole.Tank,
        StatusSnapshot[]? statuses = null)
    {
        var frame = new CombatFrame
        {
            Header = new CombatFrameHeader(nowMs, TerritoryId, frameIdx++),
            Player = new PlayerSnapshot(
                SelfPlayerId,
                selfRole == JobRole.Tank ? JobId.Paladin : JobId.Monk,
                60,
                new Vector3(selfPosXZ.X, 0f, selfPosXZ.Y),
                0f, 15_000u, 15_000u, 10_000u, 10_000u,
                false, false, null, null, false, true, BossEntityId)
            { Role = selfRole },
            Entities = entities,
            Party = new PartyMemberSnapshot[]
            {
                new(0, SelfPlayerId, selfRole == JobRole.Tank ? JobId.Paladin : JobId.Monk, 60, 15_000u, 15_000u, 10_000u, 10_000u, false)
                { Role = selfRole, PositionYalms = new Vector3(selfPosXZ.X, 0f, selfPosXZ.Y) },
                new(1, Ally1Id, JobId.Bard, 60, 12_000u, 12_000u, 10_000u, 10_000u, false)
                { Role = JobRole.RangedDps, PositionYalms = new Vector3(allyPosXZ.X, 0f, allyPosXZ.Y) }
            },
            Statuses = statuses ?? Array.Empty<StatusSnapshot>(),
            Events = new CombatEventBatch(Math.Max(0L, nowMs - 16L), nowMs, new EventLoss(EventLossKind.Complete, null), events)
        };
        var world = tracker.ProcessFrame(in frame, activeModule: module);
        sink.BeginFrame(world.NowSec);
        module.Update(in world);
        module.Emit(in world, sink);
        return world.NowSec;
    }

    [Fact]
    public void Ownership_ContainsAllVerifiedA3nIds_AndExcludesA3sAndTeaIds()
    {
        using var loaded = LoadScript(out var tempDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            ulong frameIdx = 1UL;

            var entities = new EntitySnapshot[]
            {
                MakeBoss(BossEntityId, OidLivingLiquid, ArenaCenter),
                MakePlayerEntity(SelfPlayerId, ArenaCenter + new Vector2(0f, 8f), JobRole.Tank),
                MakePlayerEntity(Ally1Id, ArenaCenter + new Vector2(8f, 0f), JobRole.RangedDps)
            };
            Step(module, tracker, sink, 1000L, ref frameIdx, ArenaCenter + new Vector2(0f, 8f), ArenaCenter + new Vector2(8f, 0f), entities, Array.Empty<CombatEvent>());

            uint[] expectedActions = [
                AidFluidSwingP1, 4847u, AidProteanWaveBoss, AidProteanWaveHelper, 4850u,
                AidSluiceSpread, AidSluicePuddle, AidFluidSwingP4, 4854u, AidCascade,
                AidFerrofluidP4, AidFluidStrikeP2, AidFluidStrikeSplit, AidWashAway, 4867u,
                AidDrainage, 4869u, AidFerrofluidP3, AidMagnetism, AidStrongMagnetism,
                AidRepel, 4874u, 4875u, 4878u, 3874u, 3876u, 3878u, 3880u, 3881u, 4160u
            ];
            for (var i = 0; i < expectedActions.Length; i++)
                Assert.True(ContainsId(sink.EngineOwnedActionIds, expectedActions[i]), $"Missing ActionId {expectedActions[i]}");

            Assert.True(ContainsId(sink.EngineOwnedHeadmarkerIds, IconSluice));
            Assert.True(ContainsId(sink.EngineOwnedHeadmarkerIds, IconMagnetPlus));
            Assert.True(ContainsId(sink.EngineOwnedHeadmarkerIds, IconMagnetMinus));
            Assert.True(ContainsId(sink.EngineOwnedTetherIds, TetherDrainage));
            Assert.True(ContainsId(sink.EngineOwnedTetherIds, TetherFerrofluid));

            // Strictly absent A3S-only and TEA action IDs
            uint[] forbiddenIds = [4856u, 4857u, 4864u, 4865u, 4866u, 4876u, 4877u, 18466u, 18470u, 18471u, 18864u];
            for (var i = 0; i < forbiddenIds.Length; i++)
                Assert.False(ContainsId(sink.EngineOwnedActionIds, forbiddenIds[i]), $"Cross-difficulty ID leaked: {forbiddenIds[i]}");

            // Playable octagon center verified inside bounds; outside corner rejected
            Assert.True(sink.ArenaBounds.ContainsRawPoint(ArenaCenter));
            Assert.False(sink.ArenaBounds.ContainsRawPoint(new Vector2(24f, -97f)));
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void SluiceAndProtean_UseExplicitThreeSecondDurations_AndCleavesTrackBossAndHand()
    {
        using var loaded = LoadScript(out var tempDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            ulong frameIdx = 1UL;
            var selfPos = ArenaCenter + new Vector2(0f, 10f);
            var allyPos = ArenaCenter + new Vector2(10f, 0f);

            var entities = new EntitySnapshot[]
            {
                MakeBoss(BossEntityId, OidLivingLiquid, ArenaCenter, targetId: Ally1Id),
                MakeBoss(HandEntityId, OidLiquidHand, ArenaCenter + new Vector2(-4f, 0f), targetId: Ally1Id),
                MakeBoss(HelperEntityId, OidHelper, ArenaCenter, targetId: Ally1Id),
                MakePlayerEntity(SelfPlayerId, selfPos, JobRole.Tank),
                MakePlayerEntity(Ally1Id, allyPos, JobRole.RangedDps)
            };

            var startEvents = new CombatEvent[]
            {
                new(CombatEventKind.CastStarted, HelperEntityId, AidSluicePuddle, 2000L, 0, 1UL, null, ErrorCode.None, 0u)
                { EffectPositionYalms = new Vector3(allyPos.X, 0f, allyPos.Y) },
                new(CombatEventKind.CastStarted, BossEntityId, AidProteanWaveBoss, 2000L, 1, 2UL, null, ErrorCode.None, 0u)
                { EffectPositionYalms = new Vector3(ArenaCenter.X, 0f, ArenaCenter.Y) },
                new(CombatEventKind.Headmarker, BossEntityId, IconSluice, 2000L, 2, 3UL, Ally1Id, ErrorCode.None, 0u)
            };
            var nowSec = Step(module, tracker, sink, 2000L, ref frameIdx, selfPos, allyPos, entities, startEvents);

            // Both 4852 and 4848 use explicit 3.0s durations (not blueprint 4.0s default)
            var foundSluice = false;
            var foundProtean = false;
            var foundCleaveBoss = false;
            var foundCleaveHand = false;
            for (var i = 0; i < sink.HazardMeta.Length; i++)
            {
                var meta = sink.HazardMeta[i];
                var h = sink.Hazards[i];
                if (meta.ActionId == AidSluicePuddle)
                {
                    foundSluice = true;
                    Assert.Equal(HazardKind.Circle, h.Kind);
                    Assert.InRange(h.EndSec - nowSec, 2.85f, 3.15f);
                }
                else if (meta.ActionId == AidProteanWaveBoss)
                {
                    foundProtean = true;
                    Assert.Equal(HazardKind.Cone, h.Kind);
                    Assert.InRange(h.EndSec - nowSec, 2.85f, 3.15f);
                }
                else if (meta.ActionId == AidFluidSwingP1)
                {
                    foundCleaveBoss = true;
                }
                else if (meta.ActionId == AidFluidStrikeSplit)
                {
                    foundCleaveHand = true;
                }
            }
            Assert.True(foundSluice);
            Assert.True(foundProtean);
            Assert.True(foundCleaveBoss);
            Assert.True(foundCleaveHand);

            // Clear casts and spread icon -> no stale puddle/protean
            var endEvents = new CombatEvent[]
            {
                new(CombatEventKind.CastFinished, HelperEntityId, AidSluicePuddle, 5000L, 0, 10UL, null, ErrorCode.None, 0u),
                new(CombatEventKind.CastFinished, BossEntityId, AidProteanWaveBoss, 5000L, 1, 11UL, null, ErrorCode.None, 0u),
                new(CombatEventKind.ActionEffect, HelperEntityId, AidSluiceSpread, 5000L, 2, 12UL, Ally1Id, ErrorCode.None, 0u)
            };
            Step(module, tracker, sink, 5000L, ref frameIdx, selfPos, allyPos, entities, endEvents);

            for (var i = 0; i < sink.HazardMeta.Length; i++)
            {
                Assert.NotEqual(AidSluicePuddle, sink.HazardMeta[i].ActionId);
                Assert.NotEqual(AidProteanWaveBoss, sink.HazardMeta[i].ActionId);
            }
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void WashAway_EmitsRadialKnockback_AndAddsPriorityTargetsLubricants()
    {
        using var loaded = LoadScript(out var tempDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            ulong frameIdx = 1UL;
            var selfPos = ArenaCenter + new Vector2(0f, 10f);
            var allyPos = ArenaCenter + new Vector2(8f, 0f);

            var entities = new EntitySnapshot[]
            {
                MakeBoss(BossEntityId, OidLivingLiquid, ArenaCenter, targetId: Ally1Id, isCasting: true, castActionId: AidWashAway, castRemainingMs: 2700L),
                MakeBoss(GearAddId, OidGearLubricant, ArenaCenter + new Vector2(-10f, 0f)),
                MakeBoss(PistonAddId, OidPistonLubricant, ArenaCenter + new Vector2(10f, -10f)),
                MakePlayerEntity(SelfPlayerId, selfPos, JobRole.Tank),
                MakePlayerEntity(Ally1Id, allyPos, JobRole.RangedDps)
            };

            var startEvents = new CombatEvent[]
            {
                new(CombatEventKind.CastStarted, BossEntityId, AidWashAway, 3000L, 0, 1UL, null, ErrorCode.None, 0u)
            };
            Step(module, tracker, sink, 3000L, ref frameIdx, selfPos, allyPos, entities, startEvents);

            Assert.Equal(1, sink.Knockbacks.Length);
            Assert.Equal(AidWashAway, sink.Knockbacks[0].ActionId);
            Assert.Equal(24f, sink.Knockbacks[0].DistanceYalms, 1);

            var priorities = sink.PriorityTargets;
            Assert.Equal(2, priorities.Length);

            var finishEvents = new CombatEvent[]
            {
                new(CombatEventKind.CastFinished, BossEntityId, AidWashAway, 6000L, 0, 2UL, null, ErrorCode.None, 0u)
            };
            var idleEntities = new EntitySnapshot[]
            {
                MakeBoss(BossEntityId, OidLivingLiquid, ArenaCenter, targetId: Ally1Id),
                MakePlayerEntity(SelfPlayerId, selfPos, JobRole.Tank),
                MakePlayerEntity(Ally1Id, allyPos, JobRole.RangedDps)
            };
            Step(module, tracker, sink, 6000L, ref frameIdx, selfPos, allyPos, idleEntities, finishEvents);
            Assert.Equal(0, sink.Knockbacks.Length);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void DrainageTether_GuidesTankIntercept_EmitsPlayerCircle_AndClearsOnEventCast()
    {
        using var loaded = LoadScript(out var tempDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            ulong frameIdx = 1UL;
            var selfPos = ArenaCenter + new Vector2(0f, 4f);
            var allyPos = ArenaCenter + new Vector2(12f, 0f);

            var entities = new EntitySnapshot[]
            {
                MakeBoss(BossEntityId, OidLivingLiquid, ArenaCenter, targetId: SelfPlayerId),
                MakePlayerEntity(SelfPlayerId, selfPos, JobRole.Tank),
                MakePlayerEntity(Ally1Id, allyPos, JobRole.RangedDps)
            };

            // FFLogs orientation: source = tethered player, target = boss
            var events = new CombatEvent[]
            {
                new(CombatEventKind.Tether, Ally1Id, TetherDrainage, 10000L, 0, 1UL, BossEntityId, ErrorCode.None, 0u)
            };
            var nowSec = Step(module, tracker, sink, 10000L, ref frameIdx, selfPos, allyPos, entities, events, selfRole: JobRole.Tank);

            Assert.True(sink.HasGoal);
            Assert.Equal(ArenaCenter + new Vector2(6f, 0f), sink.Goal.TargetPosition);
            Assert.True(sink.HasLiveTankBusterTarget(Ally1Id, nowSec));

            var foundCircle = false;
            for (var i = 0; i < sink.HazardMeta.Length; i++)
            {
                if (sink.HazardMeta[i].ActionId == AidDrainage)
                {
                    foundCircle = true;
                    Assert.Equal(HazardKind.Circle, sink.Hazards[i].Kind);
                    Assert.Equal(allyPos, sink.Hazards[i].Origin);
                    Assert.Equal(6f, sink.Hazards[i].Param1, 1);
                    Assert.True(sink.Hazards[i].StartSec >= sink.Hazards[i].EndSec - 0.5f);
                }
            }
            Assert.True(foundCircle);

            // Resolve 4868 clears tether, goal, and hazard
            var clearEvents = new CombatEvent[]
            {
                new(CombatEventKind.ActionEffect, BossEntityId, AidDrainage, 18100L, 0, 2UL, Ally1Id, ErrorCode.None, 0u)
            };
            Step(module, tracker, sink, 18100L, ref frameIdx, selfPos, allyPos, entities, clearEvents, selfRole: JobRole.Tank);
            Assert.False(sink.HasGoal);
            for (var i = 0; i < sink.HazardMeta.Length; i++)
                Assert.NotEqual(AidDrainage, sink.HazardMeta[i].ActionId);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void Ferrofluid_SamePolarityStacks_OppositePolaritySpreads_AndClearsOnResolve()
    {
        using var loaded = LoadScript(out var tempDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            ulong frameIdx = 1UL;
            var selfPos = ArenaCenter + new Vector2(-4f, 0f);
            var allyPos = ArenaCenter + new Vector2(6f, 0f);

            var entities = new EntitySnapshot[]
            {
                MakeBoss(BossEntityId, OidLivingLiquid, ArenaCenter, targetId: Ally1Id),
                MakePlayerEntity(SelfPlayerId, selfPos, JobRole.MeleeDps),
                MakePlayerEntity(Ally1Id, allyPos, JobRole.RangedDps)
            };

            // Same polarity (+ / +) -> Repel (4873) -> stack close
            var sameEvents = new CombatEvent[]
            {
                new(CombatEventKind.Headmarker, BossEntityId, IconMagnetPlus, 20000L, 0, 1UL, SelfPlayerId, ErrorCode.None, 0u),
                new(CombatEventKind.Headmarker, BossEntityId, IconMagnetPlus, 20000L, 1, 2UL, Ally1Id, ErrorCode.None, 0u),
                new(CombatEventKind.Tether, SelfPlayerId, TetherFerrofluid, 20000L, 2, 3UL, Ally1Id, ErrorCode.None, 0u)
            };
            Step(module, tracker, sink, 20000L, ref frameIdx, selfPos, allyPos, entities, sameEvents, selfRole: JobRole.MeleeDps);
            Assert.True(sink.HasGoal);
            Assert.Equal(1, sink.CoupledBands.Length);
            Assert.Equal(AidRepel, sink.CoupledBands[0].ActionId);
            Assert.Equal(6f, sink.CoupledBands[0].MaxDistanceYalms, 1);

            // Clear on Repel (4873)
            Step(module, tracker, sink, 26500L, ref frameIdx, selfPos, allyPos, entities,
                [new CombatEvent(CombatEventKind.ActionEffect, HelperEntityId, AidRepel, 26500L, 0, 4UL, null, ErrorCode.None, 0u)],
                selfRole: JobRole.MeleeDps);
            Assert.False(sink.HasGoal);
            Assert.Equal(0, sink.CoupledBands.Length);

            // Opposite polarity (+ / -) -> Attract (4871/4872) -> move apart; keep alive across 4871, clear on 4872
            var oppEvents = new CombatEvent[]
            {
                new(CombatEventKind.Headmarker, BossEntityId, IconMagnetPlus, 30000L, 0, 5UL, SelfPlayerId, ErrorCode.None, 0u),
                new(CombatEventKind.Headmarker, BossEntityId, IconMagnetMinus, 30000L, 1, 6UL, Ally1Id, ErrorCode.None, 0u),
                new(CombatEventKind.Tether, SelfPlayerId, TetherFerrofluid, 30000L, 2, 7UL, Ally1Id, ErrorCode.None, 0u)
            };
            Step(module, tracker, sink, 30000L, ref frameIdx, selfPos, allyPos, entities, oppEvents, selfRole: JobRole.MeleeDps);
            Assert.True(sink.HasGoal);
            Assert.Equal(1, sink.CoupledBands.Length);
            Assert.Equal(AidStrongMagnetism, sink.CoupledBands[0].ActionId);
            Assert.Equal(12f, sink.CoupledBands[0].MinDistanceYalms, 1);

            Step(module, tracker, sink, 36000L, ref frameIdx, selfPos, allyPos, entities,
                [new CombatEvent(CombatEventKind.ActionEffect, HelperEntityId, AidMagnetism, 36000L, 0, 8UL, null, ErrorCode.None, 0u)],
                selfRole: JobRole.MeleeDps);
            Assert.True(sink.HasGoal);

            Step(module, tracker, sink, 38000L, ref frameIdx, selfPos, allyPos, entities,
                [new CombatEvent(CombatEventKind.ActionEffect, HelperEntityId, AidStrongMagnetism, 38000L, 0, 9UL, null, ErrorCode.None, 0u)],
                selfRole: JobRole.MeleeDps);
            Assert.False(sink.HasGoal);
            Assert.Equal(0, sink.CoupledBands.Length);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }
}
