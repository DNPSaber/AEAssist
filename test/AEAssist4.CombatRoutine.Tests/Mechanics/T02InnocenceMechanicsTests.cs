using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Mechanics;

/// <summary>
/// Regression and behavior tests for The Crown of the Immaculate Normal (t02innocence, Territory 846).
/// Covers removal of leaked Extreme raidwide 16106u in favor of Normal 16067u, manual registration
/// of Mitigation action 18065u, leaving clean Omen AoEs (16029/16058/18064) on AutoHazardSensor,
/// explicit Lumina fallback durations (Beatific Vision 5s, God Ray 4.5/3.5s, Soul and Body 3s),
/// Drop of Light bait (16069 + HM 138), and Righteous Bolt tankbuster (16035).
/// </summary>
public sealed class T02InnocenceMechanicsTests
{
    private const uint TerritoryT02N = 846u;
    private const uint OidInnocence = 0x28FBu;

    private const uint AidReprobationGaze = 16025u;
    private const uint AidShadowreaverShell = 16026u;
    private const uint AidDaybreakAuto = 16029u;
    private const uint AidScoldsBridle = 16030u;
    private const uint AidRighteousBoltHint = 16031u;
    private const uint AidRighteousBoltTb = 16035u;
    private const uint AidSoulAndBody = 16049u;
    private const uint AidHolyTrinity = 16051u;
    private const uint AidWingedReprobationShort = 16056u;
    private const uint AidCrossAuto = 16058u;
    private const uint AidGodRayInner = 16062u;
    private const uint AidGodRayMid = 16063u;
    private const uint AidGodRayOuter = 16064u;
    private const uint AidShadowreaverNormal = 16067u;
    private const uint AidDropOfLight = 16069u;
    private const uint AidLightPillarStack = 16070u;
    private const uint AidLightPillarAux = 14588u;
    private const uint AidBeatificVision = 16071u;
    private const uint AidWingedReprobationLong = 16075u;
    private const uint AidShacklesAuto = 18064u;
    private const uint AidFlamingRetributionMitigation = 18065u;
    private const uint AidFlamingRetributionResolve = 18066u;
    private const uint AidEx2ShadowreaverLeaked = 16106u;

    private const uint IconDropOfLight = 138u;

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

    private static EncounterScriptLoadResult LoadT02Script(out string tempCacheDir)
    {
        tempCacheDir = Path.Combine(Path.GetTempPath(), $"ae4_t02n_test_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempCacheDir);
        var scriptPath = Path.Combine(
            FindRepoRoot(), "data", "packs", "_official", "duties", "t02innocence", "scripts", "T02innocenceEncounterScript.cs");
        var loaded = new EncounterScriptCompiler().CompileFromFiles([scriptPath], tempCacheDir);
        Assert.True(loaded.Succeeded, $"t02innocence script compile failed: {loaded.ErrorSummary}");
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
        Level: 79,
        PositionYalms: new Vector3(posXZ.X, 0f, posXZ.Y),
        FacingRadians: 0f,
        CurrentHp: 90_000u,
        MaxHp: 90_000u,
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
            new(0, LocalPlayerId, JobId.Monk, 79, 90_000u, 90_000u, 10_000u, 10_000u, false)
            {
                Role = JobRole.MeleeDps,
                PositionYalms = new Vector3(selfPos.X, 0f, selfPos.Y)
            },
            new(1, TankAllyId, JobId.Paladin, 79, 130_000u, 130_000u, 10_000u, 10_000u, false)
            {
                Role = JobRole.Tank,
                PositionYalms = new Vector3(tankPos.X, 0f, tankPos.Y)
            },
            new(2, DpsAllyId, JobId.RedMage, 79, 90_000u, 90_000u, 10_000u, 10_000u, false)
            {
                Role = JobRole.MagicDps,
                PositionYalms = new Vector3(dpsPos.X, 0f, dpsPos.Y)
            }
        };

    private static EntitySnapshot[] MakeActors(Vector2 tankPos, Vector2 dpsPos) =>
        new EntitySnapshot[]
        {
            MakeEntity(BossEntityId, OidInnocence, new Vector3(100f, 0f, 100f), CombatEntityCategory.Hostile, isTargetable: true, isHostile: true, hitboxRadius: 4f),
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
            Header = new CombatFrameHeader(nowMs, TerritoryT02N, frameIdx++),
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
    public void RegisterOwnedIds_RemovesExtreme16106_OwnsMitigation18065_LeavesOmenAoesToAutoSensor()
    {
        using var loaded = LoadT02Script(out var tempDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            var frameIdx = 1UL;
            var selfPos = new Vector2(100f, 106f);
            var tankPos = new Vector2(100f, 94f);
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
                AidReprobationGaze, AidShadowreaverShell, AidScoldsBridle, AidRighteousBoltHint,
                AidRighteousBoltTb, AidSoulAndBody, AidHolyTrinity, AidWingedReprobationShort,
                AidGodRayInner, AidGodRayMid, AidGodRayOuter, AidShadowreaverNormal,
                AidDropOfLight, AidLightPillarStack, AidLightPillarAux, AidBeatificVision,
                AidWingedReprobationLong, AidFlamingRetributionMitigation, AidFlamingRetributionResolve
            ];
            for (var i = 0; i < expectedActions.Length; i++)
                Assert.Contains(expectedActions[i], ownedActions);

            Assert.Contains(IconDropOfLight, ownedIcons);
            Assert.Empty(sink.EngineOwnedTetherIds.ToArray());

            // Extreme 16106u must NOT be present in Normal t02innocence.
            Assert.DoesNotContain(AidEx2ShadowreaverLeaked, ownedActions);

            // Clean Omen AoEs remain owned by AutoHazardSensor.
            Assert.DoesNotContain(AidDaybreakAuto, ownedActions);
            Assert.DoesNotContain(AidCrossAuto, ownedActions);
            Assert.DoesNotContain(AidShacklesAuto, ownedActions);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void ExplicitLuminaDurations_BeatificVision5s_GodRayWaves_SoulAndBody3s()
    {
        using var loaded = LoadT02Script(out var tempDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            var frameIdx = 1UL;
            var selfPos = new Vector2(100f, 106f);
            var tankPos = new Vector2(100f, 94f);
            var dpsPos = new Vector2(108f, 100f);
            var actors = MakeActors(tankPos, dpsPos);
            var party = MakeParty(selfPos, tankPos, dpsPos);
            var center = new Vector3(100f, 0f, 100f);

            var t0 = Step(module, tracker, sink, 10_000L, ref frameIdx, selfPos, actors, party,
                [new CombatEvent(CombatEventKind.CastStarted, BossEntityId, AidBeatificVision, 10_000L, 1, 1UL) { EffectPositionYalms = center }]);
            Assert.Equal(1, sink.Hazards.Length);
            Assert.Equal(HazardKind.Rect, sink.Hazards[0].Kind);
            Assert.Equal(AidBeatificVision, sink.HazardMeta[0].ActionId);
            Assert.Equal(5f, sink.Hazards[0].EndSec - t0, 1);

            module.ResetRun();
            tracker.Reset();
            sink.BeginFrame(0f);

            var t1 = Step(module, tracker, sink, 20_000L, ref frameIdx, selfPos, actors, party,
                [new CombatEvent(CombatEventKind.CastStarted, BossEntityId, AidGodRayInner, 20_000L, 2, 2UL) { EffectPositionYalms = center }]);
            Assert.Equal(1, sink.Hazards.Length);
            Assert.Equal(AidGodRayInner, sink.HazardMeta[0].ActionId);
            Assert.Equal(4.5f, sink.Hazards[0].EndSec - t1, 1);

            module.ResetRun();
            tracker.Reset();
            sink.BeginFrame(0f);

            var t2 = Step(module, tracker, sink, 30_000L, ref frameIdx, selfPos, actors, party,
                [new CombatEvent(CombatEventKind.CastStarted, BossEntityId, AidGodRayMid, 30_000L, 3, 3UL) { EffectPositionYalms = center }]);
            Assert.Equal(1, sink.Hazards.Length);
            Assert.Equal(AidGodRayMid, sink.HazardMeta[0].ActionId);
            Assert.Equal(3.5f, sink.Hazards[0].EndSec - t2, 1);

            module.ResetRun();
            tracker.Reset();
            sink.BeginFrame(0f);

            var t3 = Step(module, tracker, sink, 40_000L, ref frameIdx, selfPos, actors, party,
                [new CombatEvent(CombatEventKind.CastStarted, BossEntityId, AidSoulAndBody, 40_000L, 4, 4UL) { EffectPositionYalms = center }]);
            Assert.Equal(1, sink.Hazards.Length);
            Assert.Equal(HazardKind.DonutSector, sink.Hazards[0].Kind);
            Assert.Equal(AidSoulAndBody, sink.HazardMeta[0].ActionId);
            Assert.Equal(3f, sink.Hazards[0].EndSec - t3, 1);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void DropOfLightIcon138_AndRighteousBoltTb_EmitAndClear()
    {
        using var loaded = LoadT02Script(out var tempDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            var frameIdx = 1UL;
            var selfPos = new Vector2(100f, 106f);
            var tankPos = new Vector2(100f, 94f);
            var dpsPos = new Vector2(110f, 100f);
            var actors = MakeActors(tankPos, dpsPos);
            var party = MakeParty(selfPos, tankPos, dpsPos);

            Step(module, tracker, sink, 50_000L, ref frameIdx, selfPos, actors, party,
                [new CombatEvent(CombatEventKind.Headmarker, DpsAllyId, IconDropOfLight, 50_000L, 1, 1UL, TargetObjectId: DpsAllyId)]);
            Assert.Equal(1, sink.Hazards.Length);
            Assert.Equal(HazardKind.Circle, sink.Hazards[0].Kind);
            Assert.Equal(10f, sink.Hazards[0].Param1);
            Assert.Equal(dpsPos, sink.Hazards[0].Origin);
            Assert.True(sink.Hazards[0].StartSec >= sink.Hazards[0].EndSec - 0.5f);

            Step(module, tracker, sink, 54_800L, ref frameIdx, selfPos, actors, party,
                [new CombatEvent(CombatEventKind.ActionEffect, BossEntityId, AidDropOfLight, 54_800L, 2, 2UL, TargetObjectId: DpsAllyId)]);
            Assert.Equal(0, sink.Hazards.Length);

            Step(module, tracker, sink, 60_000L, ref frameIdx, selfPos, actors, party,
                [new CombatEvent(CombatEventKind.CastStarted, BossEntityId, AidRighteousBoltTb, 60_000L, 3, 3UL, TargetObjectId: TankAllyId)]);
            Assert.Contains(TankAllyId, sink.LiveTankBusterTargetIds.ToArray());

            Step(module, tracker, sink, 65_000L, ref frameIdx, selfPos, actors, party,
                [new CombatEvent(CombatEventKind.CastFinished, BossEntityId, AidRighteousBoltTb, 65_000L, 4, 4UL, TargetObjectId: TankAllyId)]);
            Assert.Empty(sink.LiveTankBusterTargetIds.ToArray());
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void ShadowreaverNormal16067_EmitsRaidwideHint_AndGaze16025_EmitsGaze()
    {
        using var loaded = LoadT02Script(out var tempDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            var frameIdx = 1UL;
            var selfPos = new Vector2(100f, 106f);
            var tankPos = new Vector2(100f, 94f);
            var dpsPos = new Vector2(108f, 100f);
            var actors = MakeActors(tankPos, dpsPos);
            var party = MakeParty(selfPos, tankPos, dpsPos);

            Step(module, tracker, sink, 70_000L, ref frameIdx, selfPos, actors, party,
                [new CombatEvent(CombatEventKind.CastStarted, BossEntityId, AidShadowreaverNormal, 70_000L, 1, 1UL)]);
            Assert.NotNull(sink.NextRaidwideInSec);
            Assert.True(float.IsFinite(sink.NextRaidwideInSec.Value));
            Assert.Contains(AidShadowreaverNormal, sink.KnownRaidwideActionIds.ToArray());

            Step(module, tracker, sink, 75_000L, ref frameIdx, selfPos, actors, party,
                [new CombatEvent(CombatEventKind.CastFinished, BossEntityId, AidShadowreaverNormal, 75_000L, 2, 2UL)]);

            Step(module, tracker, sink, 80_000L, ref frameIdx, selfPos, actors, party,
                [new CombatEvent(CombatEventKind.CastStarted, BossEntityId, AidReprobationGaze, 80_000L, 3, 3UL)]);
            Assert.Equal(1, sink.Gazes.Length);
            Assert.Equal(AidReprobationGaze, sink.Gazes[0].ActionId);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }
}
