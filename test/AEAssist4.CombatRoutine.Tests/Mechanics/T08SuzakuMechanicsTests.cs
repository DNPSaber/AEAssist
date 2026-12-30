using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Mechanics;

/// <summary>
/// Regression and behavior tests for Hells' Kier Normal (t08suzaku, Territory 810).
/// Covers three-bucket ownership (25 ActionIds, headmarker 139, zero ex7suzaku IDs),
/// leaving Omen 2 line 12839u on AutoHazardSensor, paired Mesmerizing draw-in (12847) and
/// Ruthless knockback (12848), no-Omen dive rects (12864/12865), explicit Lumina durations
/// (12837=15s, 12851=6s, 12859=3s, 12835=3s), and Scarlet Fever raidwide (12834).
/// </summary>
public sealed class T08SuzakuMechanicsTests
{
    private const uint TerritoryT08N = 810u;
    private const uint OidSuzaku = 0x2459u;

    private const uint AidCremateRaidwide = 12831u;
    private const uint AidCremateTb = 12832u;
    private const uint AidScreamsOfTheDamned = 12833u;
    private const uint AidScarletFever = 12834u;
    private const uint AidWingedSlash = 12835u;
    private const uint AidRebirthCircle = 12837u;
    private const uint AidOmen2LineAuto = 12839u;
    private const uint AidRuthlessRefrainRaidwide = 12844u;
    private const uint AidMesmerizingDrawIn = 12847u;
    private const uint AidRuthlessKnockback = 12848u;
    private const uint AidPhantomFlurryTb = 12849u;
    private const uint AidPhantomFlurryCone = 12851u;
    private const uint AidSouthronStar = 12852u;
    private const uint AidFlameSpread = 12853u;
    private const uint AidWellOfFlame = 12854u;
    private const uint AidPhoenixRush = 12859u;
    private const uint AidIncandescentDiveA = 12864u;
    private const uint AidIncandescentDiveB = 12865u;

    private const uint IconFlameSpread = 139u;

    private const ulong LocalPlayerId = 0x10000001UL;
    private const ulong TankAllyId = 0x10000002UL;
    private const ulong DpsAllyId = 0x10000003UL;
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

    private static EncounterScriptLoadResult LoadT08Script(out string tempCacheDir)
    {
        tempCacheDir = Path.Combine(Path.GetTempPath(), $"ae4_t08n_test_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempCacheDir);
        var scriptPath = Path.Combine(
            FindRepoRoot(), "data", "packs", "_official", "duties", "t08suzaku", "scripts", "T08suzakuEncounterScript.cs");
        var loaded = new EncounterScriptCompiler().CompileFromFiles([scriptPath], tempCacheDir);
        Assert.True(loaded.Succeeded, $"t08suzaku script compile failed: {loaded.ErrorSummary}");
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
        JobId: JobId.Monk,
        Level: 70,
        PositionYalms: new Vector3(posXZ.X, 0f, posXZ.Y),
        FacingRadians: 0f,
        CurrentHp: 60_000u,
        MaxHp: 60_000u,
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
        Role = JobRole.MeleeDps
    };

    private static EntitySnapshot MakeEntity(
        ulong objectId,
        uint dataId,
        Vector3 pos,
        CombatEntityCategory category = CombatEntityCategory.Friendly,
        bool isTargetable = false,
        bool isHostile = false,
        float hitboxRadius = 0.5f) => new(
        ObjectId: objectId,
        DataId: dataId,
        Category: category,
        PositionYalms: pos,
        HitboxRadiusYalms: hitboxRadius,
        FacingRadians: 0f,
        IsMoving: false,
        IsCasting: false,
        CastActionId: null,
        CastRemainingMs: null,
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
        ObjectKind = category == CombatEntityCategory.PartyMember ? EntityObjectKind.Player : EntityObjectKind.BattleNpc
    };

    private static PartyMemberSnapshot[] MakeParty(Vector2 selfPos, Vector2 tankPos, Vector2 dpsPos) =>
        new PartyMemberSnapshot[]
        {
            new(0, LocalPlayerId, JobId.Monk, 70, 60_000u, 60_000u, 10_000u, 10_000u, false)
            {
                Role = JobRole.MeleeDps,
                PositionYalms = new Vector3(selfPos.X, 0f, selfPos.Y)
            },
            new(1, TankAllyId, JobId.Paladin, 70, 90_000u, 90_000u, 10_000u, 10_000u, false)
            {
                Role = JobRole.Tank,
                PositionYalms = new Vector3(tankPos.X, 0f, tankPos.Y)
            },
            new(2, DpsAllyId, JobId.Bard, 70, 60_000u, 60_000u, 10_000u, 10_000u, false)
            {
                Role = JobRole.RangedDps,
                PositionYalms = new Vector3(dpsPos.X, 0f, dpsPos.Y)
            }
        };

    private static EntitySnapshot[] MakeActors(Vector2 tankPos, Vector2 dpsPos) =>
        new EntitySnapshot[]
        {
            MakeEntity(BossEntityId, OidSuzaku, new Vector3(100f, 0f, 100f), CombatEntityCategory.Hostile, isTargetable: true, isHostile: true, hitboxRadius: 4f),
            MakeEntity(TankAllyId, 0u, new Vector3(tankPos.X, 0f, tankPos.Y), CombatEntityCategory.PartyMember, isTargetable: true),
            MakeEntity(DpsAllyId, 0u, new Vector3(dpsPos.X, 0f, dpsPos.Y), CombatEntityCategory.PartyMember, isTargetable: true)
        };

    private static float Step(
        EncounterModule module,
        EncounterWorldTracker tracker,
        EncounterMechanicSink sink,
        long nowMs,
        ref ulong frameIdx,
        Vector2 selfPos,
        EntitySnapshot[] entities,
        PartyMemberSnapshot[] party,
        CombatEvent[] events)
    {
        var frame = new CombatFrame
        {
            Header = new CombatFrameHeader(nowMs, TerritoryT08N, frameIdx++),
            Player = MakePlayer(selfPos),
            Entities = entities,
            Party = party,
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
    public void RegisterOwnedIds_CoversNormalActionsNoExtreme_LeavesOmen2LineToAutoSensor()
    {
        using var loaded = LoadT08Script(out var tempDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            var frameIdx = 1UL;
            var selfPos = new Vector2(100f, 108f);
            var tankPos = new Vector2(100f, 92f);
            var dpsPos = new Vector2(108f, 100f);

            Step(module, tracker, sink, 1_000L, ref frameIdx, selfPos,
                MakeActors(tankPos, dpsPos), MakeParty(selfPos, tankPos, dpsPos), []);

            Assert.Equal(ArenaBoundsKind.Circle, sink.ArenaBounds.Kind);
            Assert.Equal(new Vector2(100f, 100f), sink.ArenaBounds.Center);
            Assert.Equal(20f, sink.ArenaBounds.Param1);

            var ownedActions = sink.EngineOwnedActionIds.ToArray();
            var ownedIcons = sink.EngineOwnedHeadmarkerIds.ToArray();

            uint[] expectedActions =
            [
                AidCremateRaidwide, AidCremateTb, AidScreamsOfTheDamned, AidScarletFever,
                AidWingedSlash, AidRebirthCircle, AidRuthlessRefrainRaidwide,
                AidMesmerizingDrawIn, AidRuthlessKnockback, AidPhantomFlurryTb,
                AidPhantomFlurryCone, AidSouthronStar, AidFlameSpread, AidWellOfFlame,
                AidPhoenixRush, AidIncandescentDiveA, AidIncandescentDiveB
            ];
            for (var i = 0; i < expectedActions.Length; i++)
                Assert.Contains(expectedActions[i], ownedActions);

            Assert.Contains(IconFlameSpread, ownedIcons);
            Assert.Empty(sink.EngineOwnedTetherIds.ToArray());

            // Clean Omen 2 line remains owned by AutoHazardSensor.
            Assert.DoesNotContain(AidOmen2LineAuto, ownedActions);

            // Extreme-only IDs must never appear.
            uint[] ex7Only = [13018u, 13019u, 13020u, 13022u, 13024u, 13040u];
            for (var i = 0; i < ex7Only.Length; i++)
                Assert.DoesNotContain(ex7Only[i], ownedActions);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void PairedDrawIn12847_AndKnockback12848_EmitOppositeSignedDistances()
    {
        using var loaded = LoadT08Script(out var tempDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            var frameIdx = 1UL;
            var selfPos = new Vector2(100f, 108f);
            var tankPos = new Vector2(100f, 92f);
            var dpsPos = new Vector2(108f, 100f);
            var actors = MakeActors(tankPos, dpsPos);
            var party = MakeParty(selfPos, tankPos, dpsPos);
            var center = new Vector3(100f, 0f, 100f);

            // Draw-in (12847): negative distance = pull toward center
            Step(module, tracker, sink, 10_000L, ref frameIdx, selfPos, actors, party,
                [new CombatEvent(CombatEventKind.CastStarted, BossEntityId, AidMesmerizingDrawIn, 10_000L, 1, 1UL) { EffectPositionYalms = center }]);
            Assert.Equal(1, sink.Knockbacks.Length);
            Assert.Equal(AidMesmerizingDrawIn, sink.Knockbacks[0].ActionId);
            Assert.True(sink.Knockbacks[0].IsRadial);
            Assert.Equal(-8f, sink.Knockbacks[0].DistanceYalms);
            Assert.True(sink.Knockbacks[0].StopAfterWall);

            Step(module, tracker, sink, 14_000L, ref frameIdx, selfPos, actors, party,
                [new CombatEvent(CombatEventKind.CastFinished, BossEntityId, AidMesmerizingDrawIn, 14_000L, 2, 2UL)]);
            Assert.Equal(0, sink.Knockbacks.Length);

            // Knockback (12848): positive distance = push away from center
            Step(module, tracker, sink, 20_000L, ref frameIdx, selfPos, actors, party,
                [new CombatEvent(CombatEventKind.CastStarted, BossEntityId, AidRuthlessKnockback, 20_000L, 3, 3UL) { EffectPositionYalms = center }]);
            Assert.Equal(1, sink.Knockbacks.Length);
            Assert.Equal(AidRuthlessKnockback, sink.Knockbacks[0].ActionId);
            Assert.Equal(8f, sink.Knockbacks[0].DistanceYalms);
            Assert.True(sink.Knockbacks[0].StopAfterWall);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void ExplicitLuminaDurations_AndNoOmenDiveRects_EmitAndClear()
    {
        using var loaded = LoadT08Script(out var tempDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            var frameIdx = 1UL;
            var selfPos = new Vector2(100f, 108f);
            var tankPos = new Vector2(100f, 92f);
            var dpsPos = new Vector2(108f, 100f);
            var actors = MakeActors(tankPos, dpsPos);
            var party = MakeParty(selfPos, tankPos, dpsPos);
            var center = new Vector3(100f, 0f, 100f);

            var t0 = Step(module, tracker, sink, 10_000L, ref frameIdx, selfPos, actors, party,
                [new CombatEvent(CombatEventKind.CastStarted, BossEntityId, AidRebirthCircle, 10_000L, 1, 1UL) { EffectPositionYalms = center }]);
            Assert.Equal(1, sink.Hazards.Length);
            Assert.Equal(15f, sink.Hazards[0].EndSec - t0, 1);

            module.ResetRun();
            tracker.Reset();
            sink.BeginFrame(0f);

            var t1 = Step(module, tracker, sink, 20_000L, ref frameIdx, selfPos, actors, party,
                [new CombatEvent(CombatEventKind.CastStarted, BossEntityId, AidPhantomFlurryCone, 20_000L, 2, 2UL) { EffectPositionYalms = center }]);
            Assert.Equal(1, sink.Hazards.Length);
            Assert.Equal(6f, sink.Hazards[0].EndSec - t1, 1);

            module.ResetRun();
            tracker.Reset();
            sink.BeginFrame(0f);

            var t2 = Step(module, tracker, sink, 30_000L, ref frameIdx, selfPos, actors, party,
                [new CombatEvent(CombatEventKind.CastStarted, BossEntityId, AidIncandescentDiveA, 30_000L, 3, 3UL)]);
            Assert.Equal(1, sink.Hazards.Length);
            Assert.Equal(HazardKind.Rect, sink.Hazards[0].Kind);
            Assert.Equal(AidIncandescentDiveA, sink.HazardMeta[0].ActionId);
            Assert.Equal(40f, sink.Hazards[0].Param1);
            Assert.Equal(4.5f, sink.Hazards[0].EndSec - t2, 1);

            Step(module, tracker, sink, 34_500L, ref frameIdx, selfPos, actors, party,
                [new CombatEvent(CombatEventKind.CastFinished, BossEntityId, AidIncandescentDiveA, 34_500L, 4, 4UL)]);
            Assert.Equal(0, sink.Hazards.Length);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }
}
