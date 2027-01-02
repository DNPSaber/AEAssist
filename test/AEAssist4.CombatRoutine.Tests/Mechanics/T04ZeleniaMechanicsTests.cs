using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Mechanics;

/// <summary>
/// Unit regression tests for <c>t04zelenia</c> (Recollection Normal, Territory 1270, CFC 1030):
/// verifies owned-ID registration, zero Extreme (ex72) ID contamination, Alexandrian Thunder IV/III CastType-6 coverage,
/// Explosion tower soak/slot guidance (Omen 638/639/640), Shock instant puddles (43058-43063),
/// Thunder Slash pair, Power Break delayed snapshot, and Enrage/Raidwide combat hints.
/// </summary>
public sealed class T04ZeleniaMechanicsTests
{
    private const uint TerritoryZelenia = 1270u;
    private const uint OidBoss = 0x47C3u;
    private const ulong BossEntityId = 0x40000100UL;
    private const ulong SelfPlayerId = 0x10000001UL;
    private const ulong AllyId = 0x10000002UL;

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
        tempCacheDir = Path.Combine(Path.GetTempPath(), $"ae4_t04zelenia_test_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempCacheDir);
        var scriptPath = Path.Combine(
            FindRepoRoot(), "data", "packs", "_official", "duties", "t04zelenia", "scripts", "T04zeleniaEncounterScript.cs");
        var compiler = new EncounterScriptCompiler();
        var loaded = compiler.CompileFromFiles([scriptPath], tempCacheDir);
        Assert.True(loaded.Succeeded, $"t04zelenia script compile failed: {loaded.ErrorSummary}");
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

    private static CombatFrame MakeFrame(
        long nowMs,
        ulong frameIndex,
        Vector2 playerXZ,
        EntitySnapshot[] entities,
        CombatEvent[] events) => new()
    {
        Header = new CombatFrameHeader(nowMs, TerritoryZelenia, frameIndex),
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
        Entities = entities,
        Party = new PartyMemberSnapshot[]
        {
            new PartyMemberSnapshot(0, SelfPlayerId, JobId.Paladin, 100, 150_000u, 150_000u, 10_000u, 10_000u, false)
            {
                Role = JobRole.Tank,
                PositionYalms = new Vector3(playerXZ.X, 0f, playerXZ.Y)
            },
            new PartyMemberSnapshot(1, AllyId, JobId.WhiteMage, 100, 120_000u, 120_000u, 10_000u, 10_000u, false)
            {
                Role = JobRole.Healer,
                PositionYalms = new Vector3(104f, 0f, 104f)
            }
        },
        Statuses = Array.Empty<StatusSnapshot>(),
        Events = new CombatEventBatch(Math.Max(0L, nowMs - 16L), nowMs, new EventLoss(EventLossKind.Complete, null), events)
    };

    private static EntitySnapshot MakeBoss() => new(
        ObjectId: BossEntityId,
        DataId: OidBoss,
        Category: CombatEntityCategory.Hostile,
        PositionYalms: new Vector3(100f, 0f, 100f),
        HitboxRadiusYalms: 4f,
        FacingRadians: 0f,
        IsMoving: false,
        IsCasting: false,
        CastActionId: null,
        CastRemainingMs: null,
        IsTargetable: true,
        IsHostile: true,
        IsDead: false,
        InCombat: true,
        CurrentHp: 5_000_000u,
        MaxHp: 5_000_000u,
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
        CombatEvent[] events)
    {
        var frame = MakeFrame(nowMs, frameIdx++, playerXZ, [MakeBoss()], events);
        var world = tracker.ProcessFrame(in frame, activeModule: module);
        sink.BeginFrame(world.NowSec);
        module.Update(in world);
        module.Emit(in world, sink);
        return world.NowSec;
    }

    [Fact]
    public void RegisterOwnedIds_CoversNormalActionsAndExcludesEx72AndOmenAutoCasts()
    {
        using var loaded = LoadScript(out var tempDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            var frameIdx = 1UL;

            Step(module, tracker, sink, 1_000L, ref frameIdx, new Vector2(100f, 108f), []);

            var ownedActions = sink.EngineOwnedActionIds.ToArray();
            uint[] expectedOwned =
            [
                43056u, 43057u, 43058u, 43059u, 43060u, 43061u, 43062u, 43063u,
                43066u, 43068u, 43071u, 43082u, 43083u, 43084u, 43085u,
                43086u, 43093u, 43095u, 43101u, 43102u,
                43106u, 43107u, 43108u, 43112u, 43113u,
                43126u, 43127u, 43129u, 43479u
            ];
            foreach (var id in expectedOwned)
                Assert.Contains(id, ownedActions);

            // AutoHazardSensor must still auto-sense Omen-bearing normal casts left unowned.
            Assert.DoesNotContain(43074u, ownedActions);
            Assert.DoesNotContain(43092u, ownedActions);
            Assert.DoesNotContain(43117u, ownedActions);

            // Must never contaminate with ex72-exclusive action IDs or unverified headmarkers/tethers.
            uint[] forbiddenEx72 = [43040u, 43064u, 43166u, 43169u, 43181u, 43184u, 43199u, 43216u, 43222u, 43234u, 43450u, 43451u];
            foreach (var id in forbiddenEx72)
                Assert.DoesNotContain(id, ownedActions);

            Assert.Equal(new[] { 471u, 581u, 590u }.OrderBy(x => x), sink.EngineOwnedHeadmarkerIds.ToArray().OrderBy(x => x));
            Assert.Equal(new[] { 197u }, sink.EngineOwnedTetherIds.ToArray());
            Assert.Contains(43072u, ownedActions);
            Assert.Contains(43073u, ownedActions);
            Assert.Contains(43087u, ownedActions);
            Assert.Contains(43090u, ownedActions);
            Assert.Contains(43439u, ownedActions);
            Assert.Contains(43443u, ownedActions);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void AlexandrianThunderIV_CastType6_EmitsCircleAndDonutWithDelayedSnapshot()
    {
        using var loaded = LoadScript(out var tempDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            var frameIdx = 1UL;

            var nowSec = Step(module, tracker, sink, 10_000L, ref frameIdx, new Vector2(100f, 110f),
            [
                new CombatEvent(CombatEventKind.CastStarted, BossEntityId, 43084u, 10_000L, 1, 1UL) { EffectPositionYalms = new Vector3(100f, 0f, 100f) }
            ]);

            Assert.Single(sink.Hazards.ToArray());
            var circle = sink.Hazards[0];
            Assert.Equal(HazardKind.Circle, circle.Kind);
            Assert.Equal(8f, circle.Param1);
            Assert.Equal(43084u, sink.HazardMeta[0].ActionId);
            Assert.True(circle.StartSec >= circle.EndSec - 0.5f);
            Assert.True(circle.StartSec > nowSec + 5.0f);

            // Finish circle and start donut (8..24y).
            Step(module, tracker, sink, 16_700L, ref frameIdx, new Vector2(100f, 110f),
            [
                new CombatEvent(CombatEventKind.CastFinished, BossEntityId, 43084u, 16_700L, 1, 2UL)
            ]);
            Assert.Empty(sink.Hazards.ToArray());

            Step(module, tracker, sink, 18_000L, ref frameIdx, new Vector2(100f, 104f),
            [
                new CombatEvent(CombatEventKind.CastStarted, BossEntityId, 43085u, 18_000L, 1, 3UL) { EffectPositionYalms = new Vector3(100f, 0f, 100f) }
            ]);
            Assert.Single(sink.Hazards.ToArray());
            var donut = sink.Hazards[0];
            Assert.Equal(HazardKind.Donut, donut.Kind);
            Assert.Equal(24f, donut.Param1);
            Assert.Equal(8f, donut.Param2);
            Assert.Equal(43085u, sink.HazardMeta[0].ActionId);
            // Center (100,104) is inside the 8y safe hole; (100,112) is dangerous.
            Assert.True(donut.SignedDistance(new Vector2(100f, 104f)) > 0f);
            Assert.True(donut.SignedDistance(new Vector2(100f, 112f)) < 0f);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void AlexandrianThunderIII_CastType6_EmitsTargetAreaCircles()
    {
        using var loaded = LoadScript(out var tempDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            var frameIdx = 1UL;

            Step(module, tracker, sink, 20_000L, ref frameIdx, new Vector2(100f, 108f),
            [
                new CombatEvent(CombatEventKind.CastStarted, BossEntityId, 43101u, 20_000L, 1, 1UL) { EffectPositionYalms = new Vector3(95f, 0f, 100f) },
                new CombatEvent(CombatEventKind.CastStarted, BossEntityId, 43102u, 20_000L, 1, 2UL) { EffectPositionYalms = new Vector3(105f, 0f, 100f) }
            ]);

            Assert.Equal(2, sink.Hazards.Length);
            Assert.Contains(sink.HazardMeta.ToArray(), m => m.ActionId == 43101u);
            Assert.Contains(sink.HazardMeta.ToArray(), m => m.ActionId == 43102u);
            var big = sink.Hazards[sink.HazardMeta.ToArray().ToList().FindIndex(m => m.ActionId == 43101u)];
            var small = sink.Hazards[sink.HazardMeta.ToArray().ToList().FindIndex(m => m.ActionId == 43102u)];
            Assert.Equal(6f, big.Param1);
            Assert.Equal(4f, small.Param1);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void ExplosionTowers_ProduceSoakGoalInsteadOfAvoidHazardAndClearOnFinish()
    {
        using var loaded = LoadScript(out var tempDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            var frameIdx = 1UL;

            Step(module, tracker, sink, 30_000L, ref frameIdx, new Vector2(100f, 108f),
            [
                new CombatEvent(CombatEventKind.CastStarted, BossEntityId, 43106u, 30_000L, 1, 1UL) { EffectPositionYalms = new Vector3(108f, 0f, 100f) }
            ]);

            Assert.True(sink.HasGoal);
            Assert.True(sink.GoalIsMandatory);
            Assert.Equal(GoalHintKind.SoakDisk, sink.LastGoalHintKind);
            Assert.Equal(new Vector2(108f, 100f), sink.Goal.TargetPosition);
            Assert.Empty(sink.Hazards.ToArray());

            // Multi-tower emits SlotAssignment.
            Step(module, tracker, sink, 31_000L, ref frameIdx, new Vector2(100f, 108f),
            [
                new CombatEvent(CombatEventKind.CastStarted, BossEntityId, 43107u, 31_000L, 1, 2UL) { EffectPositionYalms = new Vector3(92f, 0f, 100f) }
            ]);
            Assert.True(sink.HasGoal);
            Step(module, tracker, sink, 31_500L, ref frameIdx, new Vector2(100f, 108f),
            [
                new CombatEvent(CombatEventKind.CastStarted, BossEntityId, 43107u, 31_500L, 1, 3UL) { EffectPositionYalms = new Vector3(100f, 0f, 92f) }
            ]);
            Assert.Single(sink.SlotAssignments.ToArray());

            // Finishing clears all towers cleanly (two CastFinished events for the two 43107 casts from BossEntityId).
            Step(module, tracker, sink, 37_000L, ref frameIdx, new Vector2(100f, 108f),
            [
                new CombatEvent(CombatEventKind.CastFinished, BossEntityId, 43106u, 37_000L, 1, 4UL)
            ]);
            Step(module, tracker, sink, 38_000L, ref frameIdx, new Vector2(100f, 108f),
            [
                new CombatEvent(CombatEventKind.CastFinished, BossEntityId, 43107u, 38_000L, 1, 5UL),
                new CombatEvent(CombatEventKind.CastFinished, BossEntityId, 43107u, 38_000L, 1, 6UL)
            ]);
            Assert.Empty(sink.SlotAssignments.ToArray());
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void ShockPuddles_EmitOn43058AndClearOn43063()
    {
        using var loaded = LoadScript(out var tempDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            var frameIdx = 1UL;

            var puddlePos = new Vector2(96f, 105f);
            var nowSec = Step(module, tracker, sink, 40_000L, ref frameIdx, new Vector2(100f, 108f),
            [
                new CombatEvent(CombatEventKind.ActionEffect, AllyId, 43058u, 40_000L, 1, 1UL) { EffectPositionYalms = new Vector3(puddlePos.X, 0f, puddlePos.Y) }
            ]);

            Assert.Single(sink.Hazards.ToArray());
            var puddle = sink.Hazards[0];
            Assert.Equal(HazardKind.Circle, puddle.Kind);
            Assert.Equal(4f, puddle.Param1);
            Assert.Equal(puddlePos, puddle.Origin);
            Assert.Equal(43058u, sink.HazardMeta[0].ActionId);
            // Persistent puddle is active immediately (world.NowSec is relative to first observed frame).
            Assert.Equal(nowSec, puddle.StartSec, 2);

            // Follow-up tick at same coordinate refreshes instead of duplicating.
            Step(module, tracker, sink, 41_000L, ref frameIdx, new Vector2(100f, 108f),
            [
                new CombatEvent(CombatEventKind.ActionEffect, AllyId, 43059u, 41_000L, 1, 2UL) { EffectPositionYalms = new Vector3(puddlePos.X, 0f, puddlePos.Y) }
            ]);
            Assert.Single(sink.Hazards.ToArray());

            // Final tick 43063 removes the puddle immediately.
            Step(module, tracker, sink, 44_500L, ref frameIdx, new Vector2(100f, 108f),
            [
                new CombatEvent(CombatEventKind.ActionEffect, AllyId, 43063u, 44_500L, 1, 3UL) { EffectPositionYalms = new Vector3(puddlePos.X, 0f, puddlePos.Y) }
            ]);
            Assert.Empty(sink.Hazards.ToArray());
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void ThunderSlashA_And_PerfumedQuietusEnrage_EmitExpectedSignals()
    {
        using var loaded = LoadScript(out var tempDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            var frameIdx = 1UL;

            Step(module, tracker, sink, 50_000L, ref frameIdx, new Vector2(100f, 108f),
            [
                new CombatEvent(CombatEventKind.CastStarted, BossEntityId, 43082u, 50_000L, 1, 1UL) { EffectPositionYalms = new Vector3(100f, 0f, 100f) }
            ]);
            Assert.Single(sink.Hazards.ToArray());
            Assert.Equal(HazardKind.Cone, sink.Hazards[0].Kind);
            Assert.Equal(43082u, sink.HazardMeta[0].ActionId);

            Step(module, tracker, sink, 52_000L, ref frameIdx, new Vector2(100f, 108f),
            [
                new CombatEvent(CombatEventKind.CastStarted, BossEntityId, 43095u, 52_000L, 1, 2UL)
            ]);
            Assert.NotNull(sink.NextRaidwideInSec);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void RoseFloor_R2ThunderConductsAcrossAdjacentActiveTilesAndOpensCenterHole()
    {
        using var loaded = LoadScript(out var tempDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            var frameIdx = 1UL;

            Step(module, tracker, sink, 180_100L, ref frameIdx, new Vector2(100f, 110f),
            [
                new(CombatEventKind.MapEffect, 0UL, 0x00020001u, 180_100L, 1, 1UL, AuxiliaryValue: 1u),
                new(CombatEventKind.MapEffect, 0UL, 0x00400100u, 180_100L, 1, 2UL, AuxiliaryValue: 4u),
                new(CombatEventKind.MapEffect, 0UL, 0x00400100u, 180_100L, 1, 3UL, AuxiliaryValue: 5u),
                new(CombatEventKind.MapEffect, 0UL, 0x00400100u, 180_100L, 1, 4UL, AuxiliaryValue: 7u),
                new(CombatEventKind.MapEffect, 0UL, 0x00400100u, 180_100L, 1, 5UL, AuxiliaryValue: 8u),
            ]);
            Assert.False(module.CurrentBounds.ToArenaBounds().ContainsRawPoint(new Vector2(100f, 100f)));

            // Thunder III (43102) lands on SW tile 0x08 -> conducts into adjacent active S tile 0x07, not N/NE.
            Step(module, tracker, sink, 191_130L, ref frameIdx, new Vector2(97.45f, 105.14f),
            [
                new(CombatEventKind.CastStarted, BossEntityId, 43102u, 191_130L, 1, 6UL)
                {
                    EffectPositionYalms = new Vector3(89.59f, 0f, 105.97f)
                }
            ]);

            var sectors = sink.Hazards.ToArray().Where(h => h.Kind == HazardKind.DonutSector).ToArray();
            Assert.Equal(2, sectors.Length);
            Assert.Contains(sectors, s => s.SignedDistance(new Vector2(97.45f, 105.14f)) < 0f);
            Assert.All(sectors, s => Assert.True(s.SignedDistance(new Vector2(93.5f, 97.5f)) > 0f)); // NW 0x09 safe
            Assert.All(sectors, s => Assert.True(s.SignedDistance(new Vector2(106.5f, 97.5f)) > 0f)); // NE 0x05 unhit
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void RoseFloor_MagicOrb43443And43439_ExtendsConnectedComponentAndClearsOnHoleClose()
    {
        using var loaded = LoadScript(out var tempDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            var frameIdx = 1UL;

            Step(module, tracker, sink, 240_000L, ref frameIdx, new Vector2(100f, 110f),
            [
                new(CombatEventKind.MapEffect, 0UL, 0x00020001u, 240_000L, 1, 1UL, AuxiliaryValue: 1u),
                new(CombatEventKind.MapEffect, 0UL, 0x00400100u, 240_000L, 1, 2UL, AuxiliaryValue: 5u),
                new(CombatEventKind.MapEffect, 0UL, 0x00400100u, 240_000L, 1, 3UL, AuxiliaryValue: 7u),
                new(CombatEventKind.MapEffect, 0UL, 0x00400100u, 240_000L, 1, 4UL, AuxiliaryValue: 9u),
                new(CombatEventKind.ActionEffect, 0x40000999UL, 43443u, 256_950L, 1, 5UL) { EffectPositionYalms = new Vector3(88.27f, 0f, 106.74f) },
                new(CombatEventKind.CastStarted, BossEntityId, 43439u, 257_000L, 1, 6UL) { EffectPositionYalms = new Vector3(99.99f, 0f, 113.97f) },
            ]);

            var sectors = sink.Hazards.ToArray().Where(h => h.Kind == HazardKind.DonutSector).ToArray();
            Assert.Equal(3, sectors.Length); // 0x07 + 0x08 + 0x09 connected

            Step(module, tracker, sink, 265_000L, ref frameIdx, new Vector2(100f, 100f),
            [
                new(CombatEventKind.MapEffect, 0UL, 0x00080004u, 265_000L, 1, 7UL, AuxiliaryValue: 1u),
            ]);
            Assert.True(module.CurrentBounds.ToArenaBounds().ContainsRawPoint(new Vector2(100f, 100f)));
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void ThunderSlash6WaveStagger_LimitsRiskyWindowToAvoid360Lockout()
    {
        using var loaded = LoadScript(out var tempDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            var frameIdx = 1UL;

            for (var i = 0; i < 6; i++)
            {
                Step(module, tracker, sink, 85_670L + (i * 1_000L), ref frameIdx, new Vector2(100f, 108f),
                [
                    new CombatEvent(CombatEventKind.CastStarted, BossEntityId, 43083u, 85_670L + (i * 1_000L), 1, (ulong)(i + 1))
                    {
                        EffectPositionYalms = new Vector3(100f, 0f, 100f)
                    }
                ]);
            }

            Assert.True(sink.Hazards.Length <= 2, $"Expected staggered Thunder Slash to emit <=2 risky cones, got {sink.Hazards.Length}.");
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void ShockPuddle581AndStockBreak590_TracksWaveActionIdDoubleEndAndAllyStack()
    {
        using var loaded = LoadScript(out var tempDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            var frameIdx = 1UL;

            // 1. HM 581 emits AllyOwnedDynamic in final 3s.
            Step(module, tracker, sink, 23_670L, ref frameIdx, new Vector2(100f, 108f),
            [
                new(CombatEventKind.Headmarker, BossEntityId, 581u, 23_670L, 1, 1UL, TargetObjectId: AllyId)
            ]);
            Assert.Empty(sink.Hazards.ToArray());

            Step(module, tracker, sink, 29_000L, ref frameIdx, new Vector2(100f, 108f), []);
            Assert.Single(sink.Hazards.ToArray());
            Assert.Equal(43058u, sink.HazardMeta[0].ActionId);

            // 2. Dual overlapping helpers: first 43063 keeps puddle alive, second clears it; 43059 updates ActionId.
            const ulong h1 = 0x5001UL;
            const ulong h2 = 0x5002UL;
            var pos = new Vector3(96f, 0f, 105f);
            Step(module, tracker, sink, 31_680L, ref frameIdx, new Vector2(100f, 108f),
            [
                new(CombatEventKind.ActionEffect, h1, 43058u, 31_680L, 1, 2UL) { EffectPositionYalms = pos },
                new(CombatEventKind.ActionEffect, h2, 43059u, 31_680L, 1, 3UL) { EffectPositionYalms = pos },
            ]);
            Assert.Single(sink.Hazards.ToArray());
            Assert.Equal(43059u, sink.HazardMeta[0].ActionId);

            Step(module, tracker, sink, 34_000L, ref frameIdx, new Vector2(100f, 108f),
            [
                new(CombatEventKind.ActionEffect, h1, 43063u, 34_000L, 1, 4UL) { EffectPositionYalms = pos },
            ]);
            Assert.Single(sink.Hazards.ToArray());

            Step(module, tracker, sink, 34_480L, ref frameIdx, new Vector2(100f, 108f),
            [
                new(CombatEventKind.ActionEffect, h2, 43063u, 34_480L, 1, 5UL) { EffectPositionYalms = pos },
            ]);
            Assert.Empty(sink.Hazards.ToArray());

            // 3. Stock Break HM 590 on ally -> StackOnAlly goal.
            Step(module, tracker, sink, 217_320L, ref frameIdx, new Vector2(100f, 108f),
            [
                new(CombatEventKind.Headmarker, BossEntityId, 590u, 217_320L, 1, 6UL, TargetObjectId: AllyId)
            ]);
            Assert.True(sink.HasGoal);
            Assert.Equal(GoalHintKind.StackOnAlly, sink.LastGoalHintKind);
            Assert.Equal(AllyId, sink.Goal.TargetEntityId);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    private static float StepWithEntities(
        EncounterModule module,
        EncounterWorldTracker tracker,
        EncounterMechanicSink sink,
        long nowMs,
        ref ulong frameIdx,
        Vector2 playerXZ,
        EntitySnapshot[] entities,
        CombatEvent[] events)
    {
        var frame = MakeFrame(nowMs, frameIdx++, playerXZ, entities, events);
        var world = tracker.ProcessFrame(in frame, activeModule: module);
        sink.BeginFrame(world.NowSec);
        module.Update(in world);
        module.Emit(in world, sink);
        return world.NowSec;
    }

    private static EntitySnapshot MakeMagicOrb(ulong entityId, Vector2 posXZ, float facingRad) => new(
        ObjectId: entityId,
        DataId: 0x485Bu,
        Category: CombatEntityCategory.Hostile,
        PositionYalms: new Vector3(posXZ.X, 0f, posXZ.Y),
        HitboxRadiusYalms: 1.0f,
        FacingRadians: facingRad,
        IsMoving: true,
        IsCasting: false,
        CastActionId: null,
        CastRemainingMs: null,
        IsTargetable: false,
        IsHostile: true,
        IsDead: false,
        InCombat: true,
        CurrentHp: 188_300u,
        MaxHp: 188_300u,
        CurrentMp: 0u,
        MaxMp: 0u,
        CurrentTargetObjectId: null)
    {
        ObjectKind = EntityObjectKind.BattleNpc
    };

    [Theory]
    [InlineData(100f, 80f, -0.413f, 88.273f, 106.737f, 99.99f, 113.97f)] // Predicts SW (4): S(3)-SW(4)-NW(5) = 3 connected sectors
    [InlineData(82.679f, 110f, 2.507f, 99.992f, 86.442f, 87.90f, 93.01f)] // Predicts N (0): NE(1)-N(0)-NW(5) = 3 connected sectors
    public void RoseFloor_MagicOrb18523Tether197_PredictsTargetTileBeforeLandAndClearsOnClose(
        float orbX, float orbZ, float orbFacing, float probeX, float probeZ, float thunderX, float thunderZ)
    {
        using var loaded = LoadScript(out var tempDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            var frameIdx = 1UL;
            const ulong OrbId = 0x40000999UL;

            var entities = new[] { MakeBoss(), MakeMagicOrb(OrbId, new Vector2(orbX, orbZ), orbFacing) };
            // Open center hole and activate NE(5), S(7), NW(9) so SW(4) bridges S-NW and N(0) bridges NE-NW (3 connected sectors each).
            StepWithEntities(module, tracker, sink, 240_127L, ref frameIdx, new Vector2(100f, 110f), entities,
            [
                new(CombatEventKind.MapEffect, 0UL, 0x00020001u, 240_127L, 1, 1UL, AuxiliaryValue: 1u),
                new(CombatEventKind.MapEffect, 0UL, 0x00400100u, 240_127L, 1, 2UL, AuxiliaryValue: 5u),
                new(CombatEventKind.MapEffect, 0UL, 0x00400100u, 240_127L, 1, 3UL, AuxiliaryValue: 7u),
                new(CombatEventKind.MapEffect, 0UL, 0x00400100u, 240_127L, 1, 4UL, AuxiliaryValue: 9u),
                new(CombatEventKind.Tether, BossEntityId, 197u, 240_127L, 1, 5UL, TargetObjectId: OrbId),
                new(CombatEventKind.CastStarted, BossEntityId, 43439u, 240_127L, 1, 6UL) { EffectPositionYalms = new Vector3(thunderX, 0f, thunderZ) }
            ]);

            var sectors = sink.Hazards.ToArray().Where(h => h.Kind == HazardKind.DonutSector).ToArray();
            Assert.Equal(3, sectors.Length);
            Assert.Contains(sectors, s => s.SignedDistance(new Vector2(probeX, probeZ)) < 0f);

            // Orb lands on the predicted tile -> remains active after orb disappears; a new thunder still conducts all 3 sectors; closing center hole clears all.
            StepWithEntities(module, tracker, sink, 256_936L, ref frameIdx, new Vector2(100f, 110f), [MakeBoss()],
            [
                new(CombatEventKind.ActionEffect, OrbId, 43443u, 256_936L, 1, 7UL) { EffectPositionYalms = new Vector3(probeX, 0f, probeZ) },
                new(CombatEventKind.CastStarted, BossEntityId, 43439u, 256_936L, 1, 8UL) { EffectPositionYalms = new Vector3(thunderX, 0f, thunderZ) }
            ]);
            sectors = sink.Hazards.ToArray().Where(h => h.Kind == HazardKind.DonutSector).ToArray();
            Assert.Equal(3, sectors.Length);

            StepWithEntities(module, tracker, sink, 268_171L, ref frameIdx, new Vector2(100f, 100f), [MakeBoss()],
            [
                new(CombatEventKind.MapEffect, 0UL, 0x00080004u, 268_171L, 1, 9UL, AuxiliaryValue: 1u)
            ]);
            Assert.DoesNotContain(sink.Hazards.ToArray(), h => h.Kind == HazardKind.DonutSector);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void ValorousAscension43071_PopulatesKnownRaidwideFor43072And43073()
    {
        using var loaded = LoadScript(out var tempDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            var frameIdx = 1UL;

            Step(module, tracker, sink, 308_475L, ref frameIdx, new Vector2(100f, 108f),
            [
                new(CombatEventKind.CastStarted, BossEntityId, 43071u, 308_475L, 1, 1UL)
            ]);

            var raidwides = sink.KnownRaidwideActionIds.ToArray();
            Assert.Contains(43071u, raidwides);
            Assert.Contains(43072u, raidwides);
            Assert.Contains(43073u, raidwides);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void ThunderSlash_InterleavedAB_EmitsOnlyTwoEarliestByEndSec()
    {
        using var loaded = LoadScript(out var tempDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            var frameIdx = 1UL;

            // Interleave 4 staggered waves: A(t=10s, dur 6.7s -> 16.7s), B(t=11s -> 17.7s), A(t=12s -> 18.7s), B(t=13s -> 19.7s).
            Step(module, tracker, sink, 10_000L, ref frameIdx, new Vector2(100f, 108f),
            [
                new(CombatEventKind.CastStarted, 0x40000201UL, 43082u, 10_000L, 1, 1UL) { EffectPositionYalms = new Vector3(100f, 0f, 100f) }
            ]);
            Step(module, tracker, sink, 11_000L, ref frameIdx, new Vector2(100f, 108f),
            [
                new(CombatEventKind.CastStarted, 0x40000202UL, 43083u, 11_000L, 1, 2UL) { EffectPositionYalms = new Vector3(100f, 0f, 100f) }
            ]);
            Step(module, tracker, sink, 12_000L, ref frameIdx, new Vector2(100f, 108f),
            [
                new(CombatEventKind.CastStarted, 0x40000203UL, 43082u, 12_000L, 1, 3UL) { EffectPositionYalms = new Vector3(100f, 0f, 100f) }
            ]);
            Step(module, tracker, sink, 13_000L, ref frameIdx, new Vector2(100f, 108f),
            [
                new(CombatEventKind.CastStarted, 0x40000204UL, 43083u, 13_000L, 1, 4UL) { EffectPositionYalms = new Vector3(100f, 0f, 100f) }
            ]);

            Assert.Equal(2, sink.Hazards.Length);
            var endSecs = sink.Hazards.ToArray().Select(h => h.EndSec).OrderBy(x => x).ToArray();
            Assert.InRange(endSecs[0], 6.5f, 6.9f);
            Assert.InRange(endSecs[1], 7.5f, 7.9f);

            // Finishing first wave promotes the 3rd wave (8.7s relative to t=10s).
            Step(module, tracker, sink, 16_700L, ref frameIdx, new Vector2(100f, 108f),
            [
                new(CombatEventKind.CastFinished, 0x40000201UL, 43082u, 16_700L, 1, 5UL)
            ]);
            Assert.Equal(2, sink.Hazards.Length);
            endSecs = sink.Hazards.ToArray().Select(h => h.EndSec).OrderBy(x => x).ToArray();
            Assert.InRange(endSecs[0], 7.5f, 7.9f);
            Assert.InRange(endSecs[1], 8.5f, 8.9f);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void ShockPuddle_ThreeOverlappingCasters_StaysAliveUntilAllFinish()
    {
        using var loaded = LoadScript(out var tempDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            var frameIdx = 1UL;

            var pos = new Vector3(96f, 0f, 105f);
            const ulong c1 = 0x40000301UL;
            const ulong c2 = 0x40000302UL;
            const ulong c3 = 0x40000303UL;

            Step(module, tracker, sink, 50_000L, ref frameIdx, new Vector2(100f, 108f),
            [
                new(CombatEventKind.ActionEffect, c1, 43058u, 50_000L, 1, 1UL) { EffectPositionYalms = pos },
                new(CombatEventKind.ActionEffect, c2, 43058u, 50_000L, 1, 2UL) { EffectPositionYalms = pos },
                new(CombatEventKind.ActionEffect, c3, 43058u, 50_000L, 1, 3UL) { EffectPositionYalms = pos },
            ]);
            Assert.Single(sink.Hazards.ToArray());

            Step(module, tracker, sink, 51_000L, ref frameIdx, new Vector2(100f, 108f),
            [
                new(CombatEventKind.ActionEffect, c1, 43063u, 51_000L, 1, 4UL) { EffectPositionYalms = pos },
            ]);
            Assert.Single(sink.Hazards.ToArray());

            Step(module, tracker, sink, 51_100L, ref frameIdx, new Vector2(100f, 108f),
            [
                new(CombatEventKind.ActionEffect, c2, 43063u, 51_100L, 1, 5UL) { EffectPositionYalms = pos },
            ]);
            Assert.Single(sink.Hazards.ToArray());

            Step(module, tracker, sink, 51_200L, ref frameIdx, new Vector2(100f, 108f),
            [
                new(CombatEventKind.ActionEffect, c3, 43063u, 51_200L, 1, 6UL) { EffectPositionYalms = pos },
            ]);
            Assert.Empty(sink.Hazards.ToArray());
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void RoseFloorAndThunder_MonotonicSeqIds_DoNotCollideAfterRemoval()
    {
        using var loaded = LoadScript(out var tempDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            var frameIdx = 1UL;

            Step(module, tracker, sink, 60_000L, ref frameIdx, new Vector2(100f, 108f),
            [
                new(CombatEventKind.CastStarted, 0x40000401UL, 43101u, 60_000L, 1, 1UL) { EffectPositionYalms = new Vector3(95f, 0f, 100f) },
                new(CombatEventKind.CastStarted, 0x40000402UL, 43101u, 60_000L, 1, 2UL) { EffectPositionYalms = new Vector3(105f, 0f, 100f) },
            ]);
            Assert.Equal(2, sink.Hazards.Length);
            var id1 = sink.Hazards[0].Id;
            var id2 = sink.Hazards[1].Id;
            Assert.NotEqual(id1, id2);

            Step(module, tracker, sink, 61_000L, ref frameIdx, new Vector2(100f, 108f),
            [
                new(CombatEventKind.CastFinished, 0x40000401UL, 43101u, 61_000L, 1, 3UL),
                new(CombatEventKind.CastStarted, 0x40000403UL, 43101u, 61_000L, 1, 4UL) { EffectPositionYalms = new Vector3(100f, 0f, 95f) },
            ]);
            Assert.Equal(2, sink.Hazards.Length);
            var newIds = sink.Hazards.ToArray().Select(h => h.Id).ToArray();
            Assert.Equal(2, newIds.Distinct().Count());
            Assert.DoesNotContain(id1, newIds);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }
}
