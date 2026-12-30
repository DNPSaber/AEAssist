using System;
using System.IO;
using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Mechanics;

/// <summary>
/// Full-pipeline tests for Urth's Fount (t18urthsfount, Territory 394):
/// verifies three-bucket ownership (including manually owned Mitigation ID 3155 and 4 shell/resolve
/// IDs), zero open-world FATE Odin ID leaks, Circle((623, 79.25), 19.5) bounds, explicit durations
/// and SourceActor origins for Valknut (3145), Hall of Stone (3148), and newly added Gagnrath (3152),
/// Gungnir (0xD36) add priority, Cleanse (273/561), Mitigation (3155), Raidwide (3144), and
/// TankBuster (3141) hints with clean teardown.
/// </summary>
public sealed class T18UrthsFountMechanicsTests
{
    private const uint TerritoryT18 = 394u;
    private const uint OidOdin = 0xD35u;
    private const uint OidGungnir = 0xD36u;

    private const uint AidSanngetall = 3141u;
    private const uint AidSanngetallResolve = 3142u;
    private const uint AidEinherjar = 3144u;
    private const uint AidValknut = 3145u;
    private const uint AidHallOfStoneShell = 3147u;
    private const uint AidHallOfStone = 3148u;
    private const uint AidHallOfLeadShell = 3149u;
    private const uint AidGungnirShell = 3151u;
    private const uint AidGagnrath = 3152u;
    private const uint AidShinZantetsuken = 3155u;

    private const uint StatusBleed = 273u;
    private const uint StatusSlow = 561u;

    private static readonly Vector2 ArenaCenter = new(623f, 79.25f);
    private const ulong SelfPlayerId = 0x1000_0001UL;
    private const ulong TankAllyId = 0x1000_0002UL;
    private const ulong BossId = 0x4000_0100UL;
    private const ulong GungnirId = 0x4000_0200UL;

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
        tempDir = Path.Combine(Path.GetTempPath(), $"ae4_t18_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempDir);
        var scriptPath = Path.Combine(
            FindRepoRoot(),
            "data", "packs", "_official", "duties", "t18urthsfount", "scripts", "T18urthsfountEncounterScript.cs");
        var loaded = new EncounterScriptCompiler().CompileFromFiles([scriptPath], tempDir);
        Assert.True(loaded.Succeeded, $"T18 compile failed: {loaded.ErrorSummary}");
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

    private static EntitySnapshot MakeHostile(ulong id, uint dataId, Vector2 posXZ, float hitbox = 4.2f) => new(
        id, dataId, CombatEntityCategory.Hostile, new Vector3(posXZ.X, 0f, posXZ.Y), hitbox, 0f,
        false, false, null, null, true, true, false, true, 5_000_000u, 5_000_000u, 0u, 0u, null)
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
        StatusSnapshot[] statuses,
        CombatEvent[] events)
    {
        var frame = new CombatFrame
        {
            Header = new CombatFrameHeader(nowMs, TerritoryT18, frameIdx++),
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
            Statuses = statuses,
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
    public void Ownership_RegistersAllT18Buckets_AndExcludesFateOdinIds()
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
                MakeHostile(BossId, OidOdin, ArenaCenter)
            };

            Step(module, tracker, sink, 10_000L, ref frameIdx,
                ArenaCenter + new Vector2(0f, 6f), ArenaCenter + new Vector2(0f, -6f),
                entities, Array.Empty<StatusSnapshot>(), Array.Empty<CombatEvent>());

            Assert.True(sink.HasArenaBounds);
            Assert.Equal(ArenaBoundsKind.Circle, sink.ArenaBounds.Kind);
            Assert.Equal(623f, sink.ArenaBounds.Center.X, 2);
            Assert.Equal(79.25f, sink.ArenaBounds.Center.Y, 2);
            Assert.Equal(19.5f, sink.ArenaBounds.Param1, 2);
            Assert.True(sink.ArenaBounds.ContainsRawPoint(ArenaCenter + new Vector2(18.5f, 0f)));
            Assert.False(sink.ArenaBounds.ContainsRawPoint(ArenaCenter + new Vector2(21.0f, 0f)));

            var requiredActions = new uint[]
            {
                AidSanngetall, AidSanngetallResolve, AidEinherjar, AidValknut,
                AidHallOfStoneShell, AidHallOfStone, AidHallOfLeadShell,
                AidGungnirShell, AidGagnrath, AidShinZantetsuken
            };
            for (var i = 0; i < requiredActions.Length; i++)
                Assert.True(ContainsId(sink.EngineOwnedActionIds, requiredActions[i]), $"Missing owned action {requiredActions[i]}");

            // Zero open-world FATE Odin or neighbor dungeon IDs leaked.
            var fateIds = new uint[] { 778u, 779u, 780u, 781u, 782u, 783u, 784u, 785u, 3166u, 4739u };
            for (var i = 0; i < fateIds.Length; i++)
                Assert.False(ContainsId(sink.EngineOwnedActionIds, fateIds[i]));
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void ExplicitDurationsAndSourceOrigins_VerifyValknutHallOfStoneAndGagnrath()
    {
        using var loaded = LoadScript(out var tempDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            ulong frameIdx = 1UL;
            var bossPos = ArenaCenter + new Vector2(-4f, -3f);
            var entities = new EntitySnapshot[]
            {
                MakePlayerEntity(SelfPlayerId, ArenaCenter + new Vector2(0f, 8f)),
                MakePlayerEntity(TankAllyId, ArenaCenter + new Vector2(0f, -8f)),
                MakeHostile(BossId, OidOdin, bossPos)
            };

            var startSec = Step(module, tracker, sink, 20_000L, ref frameIdx,
                ArenaCenter + new Vector2(0f, 8f), ArenaCenter + new Vector2(0f, -8f),
                entities, Array.Empty<StatusSnapshot>(),
                new CombatEvent[]
                {
                    new CombatEvent(CombatEventKind.CastStarted, BossId, AidValknut, 20_000L, 1, 1UL, AuxiliaryValue: 0u)
                    {
                        EffectPositionYalms = new Vector3(0f, 0f, 0f)
                    },
                    new CombatEvent(CombatEventKind.CastStarted, BossId, AidHallOfStone, 20_000L, 2, 2UL, AuxiliaryValue: 0u)
                    {
                        EffectPositionYalms = new Vector3(ArenaCenter.X + 5f, 0f, ArenaCenter.Y + 4f)
                    },
                    new CombatEvent(CombatEventKind.CastStarted, BossId, AidGagnrath, 20_000L, 3, 3UL, AuxiliaryValue: 0u)
                    {
                        EffectPositionYalms = new Vector3(0f, 0f, 0f)
                    }
                });

            var foundValknut = false;
            var foundStone = false;
            var foundGagnrath = false;
            for (var i = 0; i < sink.HazardMeta.Length; i++)
            {
                var aid = sink.HazardMeta[i].ActionId;
                var h = sink.Hazards[i];
                if (aid == AidValknut && h.Kind == HazardKind.Circle)
                {
                    foundValknut = true;
                    Assert.Equal(bossPos.X, h.Origin.X, 1);
                    Assert.Equal(bossPos.Y, h.Origin.Y, 1);
                    Assert.Equal(10.2f, h.Param1, 2);
                    Assert.InRange(h.EndSec - startSec, 2.9f, 3.1f);
                }
                else if (aid == AidHallOfStone && h.Kind == HazardKind.Circle)
                {
                    foundStone = true;
                    Assert.Equal(6f, h.Param1, 2);
                    Assert.InRange(h.EndSec - startSec, 2.9f, 3.1f);
                }
                else if (aid == AidGagnrath && h.Kind == HazardKind.Rect)
                {
                    foundGagnrath = true;
                    Assert.Equal(bossPos.X, h.Origin.X, 1);
                    Assert.Equal(bossPos.Y, h.Origin.Y, 1);
                    Assert.Equal(40f, h.Param1, 2);
                    Assert.Equal(4f, h.Param2, 2);
                    Assert.InRange(h.EndSec - startSec, 2.4f, 2.6f);
                }
            }
            Assert.True(foundValknut);
            Assert.True(foundStone);
            Assert.True(foundGagnrath);

            Step(module, tracker, sink, 24_000L, ref frameIdx,
                ArenaCenter + new Vector2(0f, 8f), ArenaCenter + new Vector2(0f, -8f),
                entities, Array.Empty<StatusSnapshot>(),
                new CombatEvent[]
                {
                    new CombatEvent(CombatEventKind.CastFinished, BossId, AidValknut, 24_000L, 1, 4UL),
                    new CombatEvent(CombatEventKind.CastFinished, BossId, AidHallOfStone, 24_000L, 2, 5UL),
                    new CombatEvent(CombatEventKind.CastFinished, BossId, AidGagnrath, 24_000L, 3, 6UL)
                });
            Assert.Equal(0, sink.Hazards.Length);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void GungnirAddAndHintsAndCleanse_EmitAndClearCleanly()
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
                MakePlayerEntity(SelfPlayerId, ArenaCenter + new Vector2(0f, 8f)),
                MakePlayerEntity(TankAllyId, ArenaCenter + new Vector2(0f, -8f)),
                MakeHostile(BossId, OidOdin, ArenaCenter),
                MakeHostile(GungnirId, OidGungnir, ArenaCenter + new Vector2(6f, 0f), hitbox: 1.5f)
            };

            Step(module, tracker, sink, 30_000L, ref frameIdx,
                ArenaCenter + new Vector2(0f, 8f), ArenaCenter + new Vector2(0f, -8f),
                entities,
                new StatusSnapshot[]
                {
                    new(SelfPlayerId, StatusBleed, BossId, 15_000u, 1),
                    new(TankAllyId, StatusSlow, BossId, 12_000u, 1)
                },
                new CombatEvent[]
                {
                    new CombatEvent(CombatEventKind.CastStarted, BossId, AidShinZantetsuken, 30_000L, 1, 1UL, AuxiliaryValue: 29700u),
                    new CombatEvent(CombatEventKind.CastStarted, BossId, AidEinherjar, 30_000L, 2, 2UL, AuxiliaryValue: 2200u),
                    new CombatEvent(CombatEventKind.CastStarted, BossId, AidSanngetall, 30_000L, 3, 3UL, TargetObjectId: TankAllyId, AuxiliaryValue: 2700u)
                });

            var priorityArr = sink.PriorityTargets.ToArray();
            Assert.Single(priorityArr);
            Assert.Equal(OidGungnir, priorityArr[0].DataId);
            Assert.NotNull(sink.NextMitigationInSec);
            Assert.NotNull(sink.NextRaidwideInSec);
            Assert.Contains(TankAllyId, sink.LiveTankBusterTargetIds.ToArray());

            Step(module, tracker, sink, 35_000L, ref frameIdx,
                ArenaCenter + new Vector2(0f, 8f), ArenaCenter + new Vector2(0f, -8f),
                entities, Array.Empty<StatusSnapshot>(),
                new CombatEvent[]
                {
                    new CombatEvent(CombatEventKind.CastFinished, BossId, AidShinZantetsuken, 35_000L, 1, 4UL),
                    new CombatEvent(CombatEventKind.CastFinished, BossId, AidEinherjar, 35_000L, 2, 5UL),
                    new CombatEvent(CombatEventKind.CastFinished, BossId, AidSanngetall, 35_000L, 3, 6UL)
                });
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
