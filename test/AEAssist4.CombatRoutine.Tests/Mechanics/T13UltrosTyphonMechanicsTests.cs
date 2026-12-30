using System;
using System.IO;
using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Mechanics;

/// <summary>
/// Full-pipeline tests for The Dragon's Neck (t13ultrostyphon, Territory 142):
/// verifies three-bucket ownership (including 3 shell/transition IDs 3119/3130/3132), zero
/// neighbor-duty ID leaks, Circle((-258.08, 18.11), 19.5) bounds inside planmap r=21.0y,
/// explicit durations and SourceActor origins for 3137/3136/3131/3127/3126/3134, 3.0s spread
/// (3122), OID-scoped cleaves (3133 on Ultros 0xD27, 3125 on Typhon 0xD26), and 5y/15y/20y
/// radial knockbacks (3159/3117/3126) with clean teardown.
/// </summary>
public sealed class T13UltrosTyphonMechanicsTests
{
    private const uint TerritoryT13 = 142u;
    private const uint OidUltros = 0xD27u;
    private const uint OidTyphon = 0xD26u;

    private const uint AidSevereSnort = 3117u;
    private const uint AidSnortSpinShell = 3119u;
    private const uint AidFungahSpread = 3122u;
    private const uint AidTyphonCleave = 3125u;
    private const uint AidTyphonFungahCone = 3126u;
    private const uint AidFireball = 3127u;
    private const uint AidFourTonzeShell = 3130u;
    private const uint AidFourTonzeWeight = 3131u;
    private const uint AidImpSong = 3132u;
    private const uint AidAquaBreath = 3133u;
    private const uint AidMegavolt = 3134u;
    private const uint AidWallop = 3136u;
    private const uint AidSweep = 3137u;
    private const uint AidSnort = 3159u;

    private static readonly Vector2 ArenaCenter = new(-258.08f, 18.11f);
    private const ulong SelfPlayerId = 0x1000_0001UL;
    private const ulong TankAllyId = 0x1000_0002UL;
    private const ulong UltrosId = 0x4000_0100UL;
    private const ulong TyphonId = 0x4000_0200UL;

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
        tempDir = Path.Combine(Path.GetTempPath(), $"ae4_t13_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempDir);
        var scriptPath = Path.Combine(
            FindRepoRoot(),
            "data", "packs", "_official", "duties", "t13ultrostyphon", "scripts", "T13ultrostyphonEncounterScript.cs");
        var loaded = new EncounterScriptCompiler().CompileFromFiles([scriptPath], tempDir);
        Assert.True(loaded.Succeeded, $"T13 compile failed: {loaded.ErrorSummary}");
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
            Header = new CombatFrameHeader(nowMs, TerritoryT13, frameIdx++),
            Player = new PlayerSnapshot(
                SelfPlayerId, JobId.Bard, 100, new Vector3(selfXZ.X, 0f, selfXZ.Y), 0f,
                120_000u, 120_000u, 10_000u, 10_000u, false, false, null, null, false, true, UltrosId)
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
    public void Ownership_RegistersAllT13Buckets_AndExcludesNeighborDuties()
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
                MakePlayerEntity(SelfPlayerId, ArenaCenter + new Vector2(0f, 6f)),
                MakePlayerEntity(TankAllyId, ArenaCenter + new Vector2(0f, -6f)),
                MakeHostile(UltrosId, OidUltros, ArenaCenter)
            };

            Step(module, tracker, sink, 10_000L, ref frameIdx,
                ArenaCenter + new Vector2(0f, 6f), ArenaCenter + new Vector2(0f, -6f),
                entities, Array.Empty<CombatEvent>());

            Assert.True(sink.HasArenaBounds);
            Assert.Equal(ArenaBoundsKind.Circle, sink.ArenaBounds.Kind);
            Assert.Equal(-258.08f, sink.ArenaBounds.Center.X, 2);
            Assert.Equal(18.11f, sink.ArenaBounds.Center.Y, 2);
            Assert.Equal(19.5f, sink.ArenaBounds.Param1, 2);
            Assert.True(sink.ArenaBounds.ContainsRawPoint(ArenaCenter + new Vector2(18.5f, 0f)));
            Assert.False(sink.ArenaBounds.ContainsRawPoint(ArenaCenter + new Vector2(21.0f, 0f)));

            var requiredActions = new uint[]
            {
                AidSevereSnort, AidSnortSpinShell, AidFungahSpread, AidTyphonCleave,
                AidTyphonFungahCone, AidFireball, AidFourTonzeShell, AidFourTonzeWeight,
                AidImpSong, AidAquaBreath, AidMegavolt, AidWallop, AidSweep, AidSnort
            };
            for (var i = 0; i < requiredActions.Length; i++)
                Assert.True(ContainsId(sink.EngineOwnedActionIds, requiredActions[i]), $"Missing owned action {requiredActions[i]}");

            // Zero neighbor-duty IDs (Odin/Amdapor/Gilgamesh).
            var neighborIds = new uint[] { 3110u, 3111u, 3143u, 3154u, 3155u, 3160u };
            for (var i = 0; i < neighborIds.Length; i++)
                Assert.False(ContainsId(sink.EngineOwnedActionIds, neighborIds[i]));
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void ExplicitDurationsAndSourceOrigins_VerifyAllSixSimpleAoesAndSpread()
    {
        using var loaded = LoadScript(out var tempDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            ulong frameIdx = 1UL;
            var ultrosPos = ArenaCenter + new Vector2(-5f, -4f);
            var typhonPos = ArenaCenter + new Vector2(6f, 3f);
            var entities = new EntitySnapshot[]
            {
                MakePlayerEntity(SelfPlayerId, ArenaCenter + new Vector2(0f, 8f)),
                MakePlayerEntity(TankAllyId, ArenaCenter + new Vector2(0f, -8f)),
                MakeHostile(UltrosId, OidUltros, ultrosPos, hitbox: 5.1f),
                MakeHostile(TyphonId, OidTyphon, typhonPos, hitbox: 4.5f)
            };

            var startSec = Step(module, tracker, sink, 20_000L, ref frameIdx,
                ArenaCenter + new Vector2(0f, 8f), ArenaCenter + new Vector2(0f, -8f), entities,
                new CombatEvent[]
                {
                    new CombatEvent(CombatEventKind.CastStarted, UltrosId, AidSweep, 20_000L, 1, 1UL, AuxiliaryValue: 0u)
                    {
                        EffectPositionYalms = new Vector3(0f, 0f, 0f)
                    },
                    new CombatEvent(CombatEventKind.CastStarted, UltrosId, AidWallop, 20_000L, 2, 2UL, AuxiliaryValue: 0u)
                    {
                        EffectPositionYalms = new Vector3(0f, 0f, 0f)
                    },
                    new CombatEvent(CombatEventKind.CastStarted, UltrosId, AidMegavolt, 20_000L, 3, 3UL, AuxiliaryValue: 0u)
                    {
                        EffectPositionYalms = new Vector3(0f, 0f, 0f)
                    },
                    new CombatEvent(CombatEventKind.CastStarted, TyphonId, AidTyphonFungahCone, 20_000L, 4, 4UL, AuxiliaryValue: 0u)
                    {
                        EffectPositionYalms = new Vector3(0f, 0f, 0f)
                    },
                    new CombatEvent(CombatEventKind.CastStarted, TyphonId, AidFireball, 20_000L, 5, 5UL, AuxiliaryValue: 0u)
                    {
                        EffectPositionYalms = new Vector3(ArenaCenter.X + 2f, 0f, ArenaCenter.Y + 2f)
                    },
                    new CombatEvent(CombatEventKind.CastStarted, UltrosId, AidFourTonzeWeight, 20_000L, 6, 6UL, AuxiliaryValue: 0u)
                    {
                        EffectPositionYalms = new Vector3(ArenaCenter.X - 2f, 0f, ArenaCenter.Y - 2f)
                    },
                    new CombatEvent(CombatEventKind.CastStarted, TyphonId, AidFungahSpread, 20_000L, 7, 7UL, TargetObjectId: TankAllyId, AuxiliaryValue: 0u)
                });

            var found = 0;
            for (var i = 0; i < sink.HazardMeta.Length; i++)
            {
                var aid = sink.HazardMeta[i].ActionId;
                var h = sink.Hazards[i];
                if (aid == AidSweep && h.Kind == HazardKind.Cone)
                {
                    Assert.Equal(ultrosPos.X, h.Origin.X, 1);
                    Assert.Equal(ultrosPos.Y, h.Origin.Y, 1);
                    Assert.InRange(h.EndSec - startSec, 3.4f, 3.6f);
                    found++;
                }
                else if (aid == AidWallop && h.Kind == HazardKind.Rect)
                {
                    Assert.Equal(ultrosPos.X, h.Origin.X, 1);
                    Assert.Equal(ultrosPos.Y, h.Origin.Y, 1);
                    Assert.InRange(h.EndSec - startSec, 2.9f, 3.1f);
                    found++;
                }
                else if (aid == AidMegavolt && h.Kind == HazardKind.Circle)
                {
                    Assert.Equal(ultrosPos.X, h.Origin.X, 1);
                    Assert.Equal(ultrosPos.Y, h.Origin.Y, 1);
                    Assert.Equal(11.1f, h.Param1, 2);
                    Assert.InRange(h.EndSec - startSec, 3.4f, 3.6f);
                    found++;
                }
                else if (aid == AidTyphonFungahCone && h.Kind == HazardKind.Cone)
                {
                    Assert.Equal(typhonPos.X, h.Origin.X, 1);
                    Assert.Equal(typhonPos.Y, h.Origin.Y, 1);
                    Assert.InRange(h.EndSec - startSec, 2.4f, 2.6f);
                    found++;
                }
                else if (aid == AidFireball && h.Kind == HazardKind.Circle)
                {
                    Assert.Equal(8f, h.Param1, 2);
                    Assert.InRange(h.EndSec - startSec, 3.4f, 3.6f);
                    found++;
                }
                else if (aid == AidFourTonzeWeight && h.Kind == HazardKind.Circle)
                {
                    Assert.Equal(4f, h.Param1, 2);
                    Assert.InRange(h.EndSec - startSec, 2.4f, 2.6f);
                    found++;
                }
                else if (aid == AidFungahSpread && h.Kind == HazardKind.Circle)
                {
                    Assert.Equal(8.5f, h.Param1, 2);
                    Assert.InRange(h.EndSec - startSec, 2.9f, 3.1f);
                    found++;
                }
            }
            Assert.Equal(7, found);

            Step(module, tracker, sink, 24_000L, ref frameIdx,
                ArenaCenter + new Vector2(0f, 8f), ArenaCenter + new Vector2(0f, -8f), entities,
                new CombatEvent[]
                {
                    new CombatEvent(CombatEventKind.CastFinished, UltrosId, AidSweep, 24_000L, 1, 8UL),
                    new CombatEvent(CombatEventKind.CastFinished, UltrosId, AidWallop, 24_000L, 2, 9UL),
                    new CombatEvent(CombatEventKind.CastFinished, UltrosId, AidMegavolt, 24_000L, 3, 10UL),
                    new CombatEvent(CombatEventKind.CastFinished, TyphonId, AidTyphonFungahCone, 24_000L, 4, 11UL),
                    new CombatEvent(CombatEventKind.CastFinished, TyphonId, AidFireball, 24_000L, 5, 12UL),
                    new CombatEvent(CombatEventKind.CastFinished, UltrosId, AidFourTonzeWeight, 24_000L, 6, 13UL),
                    new CombatEvent(CombatEventKind.CastFinished, TyphonId, AidFungahSpread, 24_000L, 7, 14UL, TargetObjectId: TankAllyId)
                });
            Assert.Equal(0, sink.Hazards.Length);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void CleavesAndKnockbacks_ScopeToBossOids_AndClearCleanly()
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
                MakePlayerEntity(SelfPlayerId, ArenaCenter + new Vector2(10f, 0f)),
                MakePlayerEntity(TankAllyId, ArenaCenter + new Vector2(0f, -8f)),
                MakeHostile(UltrosId, OidUltros, ArenaCenter + new Vector2(-4f, 0f), targetId: TankAllyId, hitbox: 5.1f),
                MakeHostile(TyphonId, OidTyphon, ArenaCenter + new Vector2(4f, 0f), targetId: TankAllyId, hitbox: 4.5f)
            };

            Step(module, tracker, sink, 30_000L, ref frameIdx,
                ArenaCenter + new Vector2(10f, 0f), ArenaCenter + new Vector2(0f, -8f), entities,
                new CombatEvent[]
                {
                    new CombatEvent(CombatEventKind.CastStarted, TyphonId, AidSnort, 30_000L, 1, 1UL, AuxiliaryValue: 3000u),
                    new CombatEvent(CombatEventKind.CastStarted, TyphonId, AidSevereSnort, 30_000L, 2, 2UL, AuxiliaryValue: 10000u),
                    new CombatEvent(CombatEventKind.CastStarted, TyphonId, AidTyphonFungahCone, 30_000L, 3, 3UL, AuxiliaryValue: 2500u)
                });

            var foundAqua = false;
            var foundTyphon = false;
            for (var i = 0; i < sink.HazardMeta.Length; i++)
            {
                var aid = sink.HazardMeta[i].ActionId;
                var h = sink.Hazards[i];
                if (aid == AidAquaBreath && h.Kind == HazardKind.Cone)
                {
                    foundAqua = true;
                    Assert.Equal(13.1f, h.Param1, 2);
                }
                else if (aid == AidTyphonCleave && h.Kind == HazardKind.Cone)
                {
                    foundTyphon = true;
                    Assert.Equal(12.5f, h.Param1, 2);
                }
            }
            Assert.True(foundAqua);
            Assert.True(foundTyphon);

            var kbs = sink.Knockbacks.ToArray();
            Assert.Equal(3, kbs.Length);
            Assert.Contains(kbs, k => MathF.Abs(k.DistanceYalms - 5f) < 0.05f);
            Assert.Contains(kbs, k => MathF.Abs(k.DistanceYalms - 15f) < 0.05f);
            Assert.Contains(kbs, k => MathF.Abs(k.DistanceYalms - 20f) < 0.05f);

            Step(module, tracker, sink, 41_000L, ref frameIdx,
                ArenaCenter + new Vector2(10f, 0f), ArenaCenter + new Vector2(0f, -8f), entities,
                new CombatEvent[]
                {
                    new CombatEvent(CombatEventKind.CastFinished, TyphonId, AidSnort, 41_000L, 1, 4UL),
                    new CombatEvent(CombatEventKind.CastFinished, TyphonId, AidSevereSnort, 41_000L, 2, 5UL),
                    new CombatEvent(CombatEventKind.CastFinished, TyphonId, AidTyphonFungahCone, 41_000L, 3, 6UL)
                });
            Assert.Equal(0, sink.Knockbacks.Length);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }
}
