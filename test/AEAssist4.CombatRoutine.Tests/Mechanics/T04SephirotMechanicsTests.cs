using System;
using System.IO;
using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Mechanics;

/// <summary>
/// Full-pipeline tests for Containment Bay S1T7 (t04sephirot, Territory 517):
/// verifies three-bucket ownership (including manually owned Mitigation ID 5868 and headmarkers
/// 40/70/72), zero ex4sephirot ID leaks, Circle((0,0), 20) bounds inside bg.lgb wall r=21.15y,
/// Ain (5853) SourceActor origin and 5.0s default duration, Yesod (5864) 3.0s / Pillar of Mercy
/// (5866) 4.5s + 10y knockback / UnnamedOrb (5579) 5.0s / Malkuth (5867) 15y knockback,
/// Fiendish Wail (5859) tower goal, Triple Trial (5850) OID-scoped cleave, Da'at (5857) 6.0s
/// tankbuster bait, Fiendish Rage (72/5855) stack and Ratzon (70/5854) spread teardown, and
/// Ein Sof Mitigation / Chesed Gevurah Raidwide / Chesed TankBuster hints.
/// </summary>
public sealed class T04SephirotMechanicsTests
{
    private const uint TerritoryT04 = 517u;
    private const uint OidSephirot = 0x15B3u;
    private const uint OidAdd = 0x15B4u;

    private const uint AidChesedGevurah = 5497u;
    private const uint AidUnnamedOrb = 5579u;
    private const uint AidTripleTrial = 5850u;
    private const uint AidChesed = 5851u;
    private const uint AidAin = 5853u;
    private const uint AidRatzon = 5854u;
    private const uint AidFiendishRage = 5855u;
    private const uint AidDaat = 5857u;
    private const uint AidFiendishWail = 5859u;
    private const uint AidEarthShaker = 5863u;
    private const uint AidYesod = 5864u;
    private const uint AidPillarOfMercy = 5866u;
    private const uint AidMalkuth = 5867u;
    private const uint AidEinSof = 5868u;

    private const uint IconEarthShaker = 40u;
    private const uint IconRatzon = 70u;
    private const uint IconFiendishRage = 72u;

    private const ulong SelfPlayerId = 0x1000_0001UL;
    private const ulong TankAllyId = 0x1000_0002UL;
    private const ulong BossId = 0x4000_0100UL;
    private const ulong AddId = 0x4000_0200UL;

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
        tempDir = Path.Combine(Path.GetTempPath(), $"ae4_t04_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempDir);
        var scriptPath = Path.Combine(
            FindRepoRoot(),
            "data", "packs", "_official", "duties", "t04sephirot", "scripts", "T04sephirotEncounterScript.cs");
        var loaded = new EncounterScriptCompiler().CompileFromFiles([scriptPath], tempDir);
        Assert.True(loaded.Succeeded, $"T04 compile failed: {loaded.ErrorSummary}");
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

    private static EntitySnapshot MakeHostile(ulong id, uint dataId, Vector2 posXZ, ulong targetId = 0UL, float hitbox = 4.5f) => new(
        id, dataId, CombatEntityCategory.Hostile, new Vector3(posXZ.X, 0f, posXZ.Y), hitbox, 0f,
        false, false, null, null, true, true, false, true, 5_000_000u, 5_000_000u, 0u, 0u, targetId == 0UL ? null : targetId)
    {
        ObjectKind = EntityObjectKind.BattleNpc
    };

    private static EntitySnapshot MakePlayerEntity(ulong id, Vector2 posXZ) => new(
        id, 0u, CombatEntityCategory.PartyMember, new Vector3(posXZ.X, 0f, posXZ.Y), 0.5f, 0f,
        false, false, null, null, true, false, false, true, 150_000u, 150_000u, 10_000u, 10_000u, null)
    {
        ObjectKind = EntityObjectKind.Player
    };

    private static float Step(
        EncounterModule module,
        EncounterWorldTracker tracker,
        EncounterMechanicSink sink,
        long nowMs,
        ref ulong frameIdx,
        Vector2 selfXZ,
        Vector2 tankXZ,
        EntitySnapshot[] entities,
        CombatEvent[] events)
    {
        var frame = new CombatFrame
        {
            Header = new CombatFrameHeader(nowMs, TerritoryT04, frameIdx++),
            Player = new PlayerSnapshot(
                SelfPlayerId, JobId.Bard, 100, new Vector3(selfXZ.X, 0f, selfXZ.Y), 0f,
                120_000u, 120_000u, 10_000u, 10_000u, false, false, null, null, false, true, BossId)
            { Role = JobRole.RangedDps },
            Entities = entities,
            Party = new PartyMemberSnapshot[]
            {
                new(0, SelfPlayerId, JobId.Bard, 100, 120_000u, 120_000u, 10_000u, 10_000u, false)
                { Role = JobRole.RangedDps, PositionYalms = new Vector3(selfXZ.X, 0f, selfXZ.Y) },
                new(1, TankAllyId, JobId.Paladin, 100, 150_000u, 150_000u, 10_000u, 10_000u, false)
                { Role = JobRole.Tank, PositionYalms = new Vector3(tankXZ.X, 0f, tankXZ.Y) }
            },
            Statuses = Array.Empty<StatusSnapshot>(),
            Events = new CombatEventBatch(
                Math.Max(0L, nowMs - 16L),
                nowMs,
                new EventLoss(EventLossKind.Complete, null),
                events)
        };
        var world = tracker.ProcessFrame(in frame, activeModule: module);
        sink.BeginFrame(world.NowSec);
        module.Update(in world);
        module.Emit(in world, sink);
        return world.NowSec;
    }

    [Fact]
    public void Ownership_RegistersAllT04Buckets_AndExcludesEx4Ids()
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
                MakePlayerEntity(SelfPlayerId, new Vector2(0f, 8f)),
                MakePlayerEntity(TankAllyId, new Vector2(0f, -8f)),
                MakeHostile(BossId, OidSephirot, new Vector2(0f, 0f))
            };

            Step(module, tracker, sink, 10_000L, ref frameIdx,
                new Vector2(0f, 8f), new Vector2(0f, -8f), entities, Array.Empty<CombatEvent>());

            Assert.True(sink.HasArenaBounds);
            Assert.Equal(ArenaBoundsKind.Circle, sink.ArenaBounds.Kind);
            Assert.Equal(0f, sink.ArenaBounds.Center.X, 2);
            Assert.Equal(0f, sink.ArenaBounds.Center.Y, 2);
            Assert.Equal(20f, sink.ArenaBounds.Param1, 2);
            Assert.True(sink.ArenaBounds.ContainsRawPoint(new Vector2(19.5f, 0f)));
            Assert.False(sink.ArenaBounds.ContainsRawPoint(new Vector2(21.5f, 0f)));

            var requiredActions = new uint[]
            {
                AidChesedGevurah, AidUnnamedOrb, AidTripleTrial, AidChesed,
                AidAin, AidRatzon, AidFiendishRage, AidDaat,
                AidFiendishWail, AidEarthShaker, AidYesod, AidPillarOfMercy,
                AidMalkuth, AidEinSof
            };
            for (var i = 0; i < requiredActions.Length; i++)
                Assert.True(ContainsId(sink.EngineOwnedActionIds, requiredActions[i]), $"Missing owned action {requiredActions[i]}");

            Assert.True(ContainsId(sink.EngineOwnedHeadmarkerIds, IconEarthShaker));
            Assert.True(ContainsId(sink.EngineOwnedHeadmarkerIds, IconRatzon));
            Assert.True(ContainsId(sink.EngineOwnedHeadmarkerIds, IconFiendishRage));

            // Zero ex4sephirot-exclusive IDs leaked.
            var ex4OnlyActions = new uint[] { 5478u, 5481u, 5502u, 5505u, 5506u };
            for (var i = 0; i < ex4OnlyActions.Length; i++)
                Assert.False(ContainsId(sink.EngineOwnedActionIds, ex4OnlyActions[i]));
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void ExplicitDurations_AndAinSourceActorOrigin_AndKnockbacks()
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
                MakePlayerEntity(SelfPlayerId, new Vector2(0f, 8f)),
                MakePlayerEntity(TankAllyId, new Vector2(0f, -8f)),
                MakeHostile(BossId, OidSephirot, new Vector2(0f, -10f))
            };

            var startSec = Step(module, tracker, sink, 20_000L, ref frameIdx,
                new Vector2(0f, 8f), new Vector2(0f, -8f), entities,
                new CombatEvent[]
                {
                    new CombatEvent(CombatEventKind.CastStarted, BossId, AidAin, 20_000L, 1, 1UL, AuxiliaryValue: 0u)
                    {
                        EffectPositionYalms = new Vector3(12f, 0f, 12f)
                    },
                    new CombatEvent(CombatEventKind.CastStarted, BossId, AidYesod, 20_000L, 2, 2UL, AuxiliaryValue: 0u)
                    {
                        EffectPositionYalms = new Vector3(4f, 0f, 5f)
                    },
                    new CombatEvent(CombatEventKind.CastStarted, BossId, AidPillarOfMercy, 20_000L, 3, 3UL, AuxiliaryValue: 0u)
                    {
                        EffectPositionYalms = new Vector3(-6f, 0f, 0f)
                    },
                    new CombatEvent(CombatEventKind.CastStarted, BossId, AidUnnamedOrb, 20_000L, 4, 4UL, AuxiliaryValue: 0u)
                    {
                        EffectPositionYalms = new Vector3(6f, 0f, -4f)
                    },
                    new CombatEvent(CombatEventKind.CastStarted, BossId, AidMalkuth, 20_000L, 5, 5UL, AuxiliaryValue: 0u)
                });

            var foundAin = false;
            var foundYesod = false;
            var foundPillar = false;
            var foundOrb = false;
            for (var i = 0; i < sink.HazardMeta.Length; i++)
            {
                var aid = sink.HazardMeta[i].ActionId;
                var h = sink.Hazards[i];
                if (aid == AidAin && h.Kind == HazardKind.Rect)
                {
                    foundAin = true;
                    // Must anchor on SourceActor (0, -10), not spoofed EffectPositionYalms (12, 12).
                    Assert.Equal(0f, h.Origin.X, 1);
                    Assert.Equal(-10f, h.Origin.Y, 1);
                    Assert.Equal(49.5f, h.Param1, 2);
                    Assert.Equal(22.5f, h.Param2, 2);
                    Assert.InRange(h.EndSec - startSec, 4.9f, 5.1f);
                }
                else if (aid == AidYesod && h.Kind == HazardKind.Circle)
                {
                    foundYesod = true;
                    Assert.Equal(4f, h.Param1, 2);
                    Assert.InRange(h.EndSec - startSec, 2.9f, 3.1f);
                }
                else if (aid == AidPillarOfMercy && h.Kind == HazardKind.Circle)
                {
                    foundPillar = true;
                    Assert.Equal(5f, h.Param1, 2);
                    Assert.InRange(h.EndSec - startSec, 4.4f, 4.6f);
                }
                else if (aid == AidUnnamedOrb && h.Kind == HazardKind.Circle)
                {
                    foundOrb = true;
                    Assert.Equal(5f, h.Param1, 2);
                    Assert.InRange(h.EndSec - startSec, 4.9f, 5.1f);
                }
            }
            Assert.True(foundAin);
            Assert.True(foundYesod);
            Assert.True(foundPillar);
            Assert.True(foundOrb);

            var kbs = sink.Knockbacks.ToArray();
            Assert.Equal(2, kbs.Length);
            Assert.Contains(kbs, k => MathF.Abs(k.DistanceYalms - 10f) < 0.05f);
            Assert.Contains(kbs, k => MathF.Abs(k.DistanceYalms - 15f) < 0.05f);

            Step(module, tracker, sink, 26_500L, ref frameIdx,
                new Vector2(0f, 8f), new Vector2(0f, -8f), entities,
                new CombatEvent[]
                {
                    new CombatEvent(CombatEventKind.CastFinished, BossId, AidAin, 26_500L, 1, 6UL),
                    new CombatEvent(CombatEventKind.CastFinished, BossId, AidYesod, 26_500L, 2, 7UL),
                    new CombatEvent(CombatEventKind.CastFinished, BossId, AidPillarOfMercy, 26_500L, 3, 8UL),
                    new CombatEvent(CombatEventKind.CastFinished, BossId, AidUnnamedOrb, 26_500L, 4, 9UL),
                    new CombatEvent(CombatEventKind.CastFinished, BossId, AidMalkuth, 26_500L, 5, 10UL)
                });
            Assert.Equal(0, sink.Hazards.Length);
            Assert.Equal(0, sink.Knockbacks.Length);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void TripleTrialCleave_ScopedToBossOidOnly()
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
                MakePlayerEntity(SelfPlayerId, new Vector2(10f, 0f)),
                MakePlayerEntity(TankAllyId, new Vector2(0f, -8f)),
                MakeHostile(BossId, OidSephirot, new Vector2(0f, 0f), targetId: TankAllyId),
                MakeHostile(AddId, OidAdd, new Vector2(-10f, 0f), targetId: TankAllyId, hitbox: 1.5f)
            };

            Step(module, tracker, sink, 30_000L, ref frameIdx,
                new Vector2(10f, 0f), new Vector2(0f, -8f), entities, Array.Empty<CombatEvent>());

            Assert.Equal(1, sink.Hazards.Length);
            Assert.Equal(AidTripleTrial, sink.HazardMeta[0].ActionId);
            Assert.Equal(HazardKind.Cone, sink.Hazards[0].Kind);
            Assert.Equal(18.5f, sink.Hazards[0].Param1, 2);
            Assert.Equal(0.785f, sink.Hazards[0].Param2, 3);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void TowerAndMarkersAndHints_EmitAndClearCleanly()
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
                MakePlayerEntity(SelfPlayerId, new Vector2(0f, 8f)),
                MakePlayerEntity(TankAllyId, new Vector2(8f, 0f)),
                MakeHostile(BossId, OidSephirot, new Vector2(0f, 0f))
            };

            var startSec = Step(module, tracker, sink, 40_000L, ref frameIdx,
                new Vector2(0f, 8f), new Vector2(8f, 0f), entities,
                new CombatEvent[]
                {
                    new CombatEvent(CombatEventKind.CastStarted, BossId, AidFiendishWail, 40_000L, 1, 1UL, AuxiliaryValue: 3700u)
                    {
                        EffectPositionYalms = new Vector3(-5f, 0f, 5f)
                    },
                    new CombatEvent(CombatEventKind.CastStarted, BossId, AidDaat, 40_000L, 2, 2UL, TargetObjectId: TankAllyId, AuxiliaryValue: 0u),
                    new CombatEvent(CombatEventKind.Headmarker, TankAllyId, IconFiendishRage, 40_000L, 3, 3UL, TargetObjectId: TankAllyId),
                    new CombatEvent(CombatEventKind.Headmarker, TankAllyId, IconRatzon, 40_000L, 4, 4UL, TargetObjectId: TankAllyId),
                    new CombatEvent(CombatEventKind.CastStarted, BossId, AidEinSof, 40_000L, 5, 5UL, AuxiliaryValue: 14700u),
                    new CombatEvent(CombatEventKind.CastStarted, BossId, AidChesedGevurah, 40_000L, 6, 6UL, AuxiliaryValue: 4700u),
                    new CombatEvent(CombatEventKind.CastStarted, BossId, AidChesed, 40_000L, 7, 7UL, TargetObjectId: TankAllyId, AuxiliaryValue: 3700u)
                });

            Assert.True(sink.HasGoal);
            Assert.NotNull(sink.NextMitigationInSec);
            Assert.NotNull(sink.NextRaidwideInSec);
            Assert.Contains(TankAllyId, sink.LiveTankBusterTargetIds.ToArray());

            var foundDaat = false;
            var foundRatzon = false;
            for (var i = 0; i < sink.HazardMeta.Length; i++)
            {
                var h = sink.Hazards[i];
                if (sink.HazardMeta[i].ActionId == AidDaat && h.Kind == HazardKind.Circle)
                {
                    foundDaat = true;
                    Assert.InRange(h.EndSec - startSec, 5.9f, 6.1f);
                }
                else if (sink.HazardMeta[i].ActionId == AidRatzon && h.Kind == HazardKind.Circle)
                {
                    foundRatzon = true;
                    Assert.InRange(h.EndSec - startSec, 5.1f, 5.3f);
                }
            }
            Assert.True(foundDaat);
            Assert.True(foundRatzon);

            Step(module, tracker, sink, 46_500L, ref frameIdx,
                new Vector2(0f, 8f), new Vector2(8f, 0f), entities,
                new CombatEvent[]
                {
                    new CombatEvent(CombatEventKind.CastFinished, BossId, AidFiendishWail, 46_500L, 1, 8UL),
                    new CombatEvent(CombatEventKind.ActionEffect, BossId, AidDaat, 46_500L, 2, 9UL, TargetObjectId: TankAllyId),
                    new CombatEvent(CombatEventKind.ActionEffect, BossId, AidFiendishRage, 46_500L, 3, 10UL, TargetObjectId: TankAllyId),
                    new CombatEvent(CombatEventKind.ActionEffect, BossId, AidRatzon, 46_500L, 4, 11UL, TargetObjectId: TankAllyId),
                    new CombatEvent(CombatEventKind.CastFinished, BossId, AidEinSof, 46_500L, 5, 12UL),
                    new CombatEvent(CombatEventKind.CastFinished, BossId, AidChesedGevurah, 46_500L, 6, 13UL),
                    new CombatEvent(CombatEventKind.CastFinished, BossId, AidChesed, 46_500L, 7, 14UL)
                });
            Assert.False(sink.HasGoal);
            Assert.Equal(0, sink.Hazards.Length);
            Assert.Null(sink.NextMitigationInSec);
            Assert.Null(sink.NextRaidwideInSec);
            Assert.DoesNotContain(TankAllyId, sink.LiveTankBusterTargetIds.ToArray());
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }
}
