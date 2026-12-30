using System;
using System.IO;
using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Mechanics;

/// <summary>
/// Full-pipeline tests for Alexander - The Eyes of the Creator (a9nrefurbisher0, Territory 580):
/// verifies three-bucket ownership (including manually owned Mitigation ID 6924, transition/spawn
/// helpers 6702/6837-6839, and headmarker 23), zero A9S-only ID leaks, Rect((0,-250), 19.5, 19.5)
/// bounds, Scrapline (6928) SourceActor origin and 5.0s default duration, Panzer Vor (7173) 5.0s
/// default duration, Scrap Burst (6926) LoS shelter 3.0s duration and teardown, Scrap (6925) and
/// Kaltstrahl (7174) OID-scoped cleaves, Scrap Drop headmarker (23) 5y/5s spread, and Stockpile
/// Mitigation / Double Scrapline Raidwide hints.
/// </summary>
public sealed class A9NRefurbisher0MechanicsTests
{
    private const uint TerritoryA9N = 580u;
    private const uint OidRefurbisher0 = 0x18CDu;
    private const uint OidScrapPile = 0x18D1u;
    private const uint OidFullMetalFaust = 0x18D2u;

    private const uint AidRightArmReassembly = 6702u;
    private const uint AidScrapSpawnDoll = 6837u;
    private const uint AidScrapSpawnVangob = 6838u;
    private const uint AidScrapSpawnGobtank = 6839u;
    private const uint AidStockpile = 6924u;
    private const uint AidScrapCleave = 6925u;
    private const uint AidScrapBurst = 6926u;
    private const uint AidScrapline = 6928u;
    private const uint AidDoubleScrapline = 6929u;
    private const uint AidPanzerVor = 7173u;
    private const uint AidKaltstrahl = 7174u;
    private const uint AidEnergyDischargeAuto = 6922u;
    private const uint AidPanzerschreckAuto = 7175u;

    private const uint IconScrapDrop = 23u;

    private const ulong SelfPlayerId = 0x1000_0001UL;
    private const ulong TankAllyId = 0x1000_0002UL;
    private const ulong BossId = 0x4000_0100UL;
    private const ulong ScrapPileId = 0x4000_0200UL;
    private const ulong FaustId = 0x4000_0300UL;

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
        tempDir = Path.Combine(Path.GetTempPath(), $"ae4_a9n_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempDir);
        var scriptPath = Path.Combine(
            FindRepoRoot(),
            "data", "packs", "_official", "duties", "a9nrefurbisher0", "scripts", "A9nrefurbisher0EncounterScript.cs");
        var loaded = new EncounterScriptCompiler().CompileFromFiles([scriptPath], tempDir);
        Assert.True(loaded.Succeeded, $"A9N compile failed: {loaded.ErrorSummary}");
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

    private static EntitySnapshot MakeHostile(ulong id, uint dataId, Vector2 posXZ, ulong targetId = 0UL, float hitbox = 2f) => new(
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
            Header = new CombatFrameHeader(nowMs, TerritoryA9N, frameIdx++),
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
    public void Ownership_RegistersAllVerifiedA9NBuckets_AndExcludesA9SIds()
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
                MakePlayerEntity(SelfPlayerId, new Vector2(0f, -240f)),
                MakePlayerEntity(TankAllyId, new Vector2(0f, -258f)),
                MakeHostile(BossId, OidRefurbisher0, new Vector2(0f, -250f), hitbox: 4f)
            };

            Step(module, tracker, sink, 10_000L, ref frameIdx,
                new Vector2(0f, -240f), new Vector2(0f, -258f), entities, Array.Empty<CombatEvent>());

            Assert.True(sink.HasArenaBounds);
            Assert.Equal(ArenaBoundsKind.Rect, sink.ArenaBounds.Kind);
            Assert.Equal(0f, sink.ArenaBounds.Center.X, 2);
            Assert.Equal(-250f, sink.ArenaBounds.Center.Y, 2);
            Assert.Equal(19.5f, sink.ArenaBounds.Param1, 2);
            Assert.Equal(19.5f, sink.ArenaBounds.Param2, 2);
            Assert.True(sink.ArenaBounds.ContainsRawPoint(new Vector2(19.4f, -230.6f)));
            Assert.False(sink.ArenaBounds.ContainsRawPoint(new Vector2(20.5f, -250f)));

            var requiredActions = new uint[]
            {
                AidRightArmReassembly, AidScrapSpawnDoll, AidScrapSpawnVangob, AidScrapSpawnGobtank,
                AidStockpile, AidScrapCleave, AidScrapBurst, AidScrapline,
                AidDoubleScrapline, AidPanzerVor, AidKaltstrahl
            };
            for (var i = 0; i < requiredActions.Length; i++)
                Assert.True(ContainsId(sink.EngineOwnedActionIds, requiredActions[i]), $"Missing owned action {requiredActions[i]}");

            Assert.True(ContainsId(sink.EngineOwnedHeadmarkerIds, IconScrapDrop));

            // Instant resolves deliberately left unowned.
            Assert.False(ContainsId(sink.EngineOwnedActionIds, AidEnergyDischargeAuto));
            Assert.False(ContainsId(sink.EngineOwnedActionIds, AidPanzerschreckAuto));

            // Zero A9S-exclusive IDs leaked.
            var a9sOnlyActions = new uint[] { 6713u, 6714u, 6716u, 6718u, 6719u, 7178u };
            for (var i = 0; i < a9sOnlyActions.Length; i++)
                Assert.False(ContainsId(sink.EngineOwnedActionIds, a9sOnlyActions[i]));
            Assert.False(ContainsId(sink.EngineOwnedHeadmarkerIds, 14u));
            Assert.False(ContainsId(sink.EngineOwnedHeadmarkerIds, 62u));
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void ScraplineAndPanzerVor_UseExplicit5sDurations_AndSourceActorOriginForScrapline()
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
                MakePlayerEntity(SelfPlayerId, new Vector2(0f, -240f)),
                MakePlayerEntity(TankAllyId, new Vector2(0f, -258f)),
                MakeHostile(BossId, OidRefurbisher0, new Vector2(0f, -250f), hitbox: 4f),
                MakeHostile(FaustId, OidFullMetalFaust, new Vector2(8f, -243f), hitbox: 2.5f)
            };

            var startSec = Step(module, tracker, sink, 20_000L, ref frameIdx,
                new Vector2(0f, -240f), new Vector2(0f, -258f), entities,
                new CombatEvent[]
                {
                    new CombatEvent(CombatEventKind.CastStarted, BossId, AidScrapline, 20_000L, 1, 1UL, AuxiliaryValue: 0u)
                    {
                        EffectPositionYalms = new Vector3(12f, 0f, -240f)
                    },
                    new CombatEvent(CombatEventKind.CastStarted, FaustId, AidPanzerVor, 20_000L, 2, 2UL, AuxiliaryValue: 0u)
                    {
                        EffectPositionYalms = new Vector3(8f, 0f, -243f)
                    }
                });

            var foundScrapline = false;
            var foundPanzerVor = false;
            for (var i = 0; i < sink.HazardMeta.Length; i++)
            {
                var aid = sink.HazardMeta[i].ActionId;
                var h = sink.Hazards[i];
                if (aid == AidScrapline && h.Kind == HazardKind.Cone)
                {
                    foundScrapline = true;
                    // Must anchor on SourceActor (0, -250), not spoofed EffectPositionYalms (12, -240).
                    Assert.Equal(0f, h.Origin.X, 1);
                    Assert.Equal(-250f, h.Origin.Y, 1);
                    Assert.Equal(30f, h.Param1, 2);
                    Assert.Equal(2.356f, h.Param2, 3);
                    Assert.InRange(h.EndSec - startSec, 4.9f, 5.1f);
                }
                else if (aid == AidPanzerVor && h.Kind == HazardKind.Circle)
                {
                    foundPanzerVor = true;
                    Assert.Equal(8f, h.Origin.X, 1);
                    Assert.Equal(-243f, h.Origin.Y, 1);
                    Assert.Equal(15f, h.Param1, 2);
                    Assert.InRange(h.EndSec - startSec, 4.9f, 5.1f);
                }
            }
            Assert.True(foundScrapline);
            Assert.True(foundPanzerVor);

            Step(module, tracker, sink, 25_000L, ref frameIdx,
                new Vector2(0f, -240f), new Vector2(0f, -258f), entities,
                new CombatEvent[]
                {
                    new CombatEvent(CombatEventKind.CastFinished, BossId, AidScrapline, 25_000L, 1, 3UL),
                    new CombatEvent(CombatEventKind.CastFinished, FaustId, AidPanzerVor, 25_000L, 2, 4UL)
                });
            Assert.Equal(0, sink.Hazards.Length);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void Cleaves_ScrapAndKaltstrahl_TrackTargetDirectionByOid()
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
                MakePlayerEntity(SelfPlayerId, new Vector2(10f, -240f)),
                MakePlayerEntity(TankAllyId, new Vector2(0f, -258f)),
                MakeHostile(BossId, OidRefurbisher0, new Vector2(0f, -250f), targetId: TankAllyId, hitbox: 4f),
                MakeHostile(FaustId, OidFullMetalFaust, new Vector2(8f, -243f), targetId: TankAllyId, hitbox: 2.5f)
            };

            Step(module, tracker, sink, 30_000L, ref frameIdx,
                new Vector2(10f, -240f), new Vector2(0f, -258f), entities, Array.Empty<CombatEvent>());

            var foundScrap = false;
            var foundKaltstrahl = false;
            for (var i = 0; i < sink.HazardMeta.Length; i++)
            {
                var aid = sink.HazardMeta[i].ActionId;
                var h = sink.Hazards[i];
                if (aid == AidScrapCleave && h.Kind == HazardKind.Rect)
                {
                    foundScrap = true;
                    Assert.Equal(30f, h.Param1, 2);
                    Assert.Equal(4f, h.Param2, 2);
                }
                else if (aid == AidKaltstrahl && h.Kind == HazardKind.Cone)
                {
                    foundKaltstrahl = true;
                    Assert.Equal(8.5f, h.Param1, 2);
                    Assert.Equal(0.785f, h.Param2, 3);
                }
            }
            Assert.True(foundScrap);
            Assert.True(foundKaltstrahl);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void ScrapBurstAndHeadmarker23_EmitAndClearCleanly()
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
                MakePlayerEntity(SelfPlayerId, new Vector2(0f, -240f)),
                MakePlayerEntity(TankAllyId, new Vector2(10f, -250f)),
                MakeHostile(BossId, OidRefurbisher0, new Vector2(0f, -250f), hitbox: 4f),
                MakeHostile(ScrapPileId, OidScrapPile, new Vector2(-8f, -250f), hitbox: 2f)
            };

            var startSec = Step(module, tracker, sink, 40_000L, ref frameIdx,
                new Vector2(0f, -240f), new Vector2(10f, -250f), entities,
                new CombatEvent[]
                {
                    new CombatEvent(CombatEventKind.CastStarted, BossId, AidScrapBurst, 40_000L, 1, 1UL, AuxiliaryValue: 0u),
                    new CombatEvent(CombatEventKind.Headmarker, TankAllyId, IconScrapDrop, 40_000L, 2, 2UL, TargetObjectId: TankAllyId),
                    new CombatEvent(CombatEventKind.CastStarted, BossId, AidStockpile, 40_000L, 3, 3UL, AuxiliaryValue: 4700u),
                    new CombatEvent(CombatEventKind.CastStarted, BossId, AidDoubleScrapline, 40_000L, 4, 4UL, AuxiliaryValue: 4700u)
                });

            Assert.NotNull(sink.NextMitigationInSec);
            Assert.NotNull(sink.NextRaidwideInSec);

            var foundLos = false;
            var foundMarker = false;
            for (var i = 0; i < sink.Hazards.Length; i++)
            {
                var h = sink.Hazards[i];
                if (h.Kind == HazardKind.LineOfSight)
                {
                    foundLos = true;
                    Assert.Equal(50f, h.Param1, 2);
                    Assert.Equal((byte)1, h.LoSBlockerCount);
                    Assert.InRange(h.EndSec - startSec, 2.9f, 3.1f);
                }
                else if (h.Kind == HazardKind.Circle && MathF.Abs(h.Param1 - 5f) < 0.05f)
                {
                    foundMarker = true;
                    Assert.InRange(h.EndSec - startSec, 4.9f, 5.1f);
                }
            }
            Assert.True(foundLos);
            Assert.True(foundMarker);

            Step(module, tracker, sink, 46_000L, ref frameIdx,
                new Vector2(0f, -240f), new Vector2(10f, -250f), entities,
                new CombatEvent[]
                {
                    new CombatEvent(CombatEventKind.CastFinished, BossId, AidScrapBurst, 46_000L, 1, 5UL),
                    new CombatEvent(CombatEventKind.CastFinished, BossId, AidStockpile, 46_000L, 2, 6UL),
                    new CombatEvent(CombatEventKind.CastFinished, BossId, AidDoubleScrapline, 46_000L, 3, 7UL)
                });
            Assert.Equal(0, sink.Hazards.Length);
            Assert.Null(sink.NextMitigationInSec);
            Assert.Null(sink.NextRaidwideInSec);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }
}
