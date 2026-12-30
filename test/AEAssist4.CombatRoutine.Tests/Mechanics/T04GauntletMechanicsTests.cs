using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Mechanics;

/// <summary>
/// Behavior tests for The Binding Coil of Bahamut - Turn 4 (t04gauntlet, Territory 244).
/// Covers confirmed elevator platform bounds (Circle (0,0) r=25 inside +/-26.35y bumper posts),
/// three-bucket ownership (1231/1233/1236/1237/1238/1258, strictly excluding T1/T2/T5 Coil IDs),
/// explicit 0.5s Lumina durations on 1231/1233, Dreadnought-scoped Rotoswipe cleave (1238),
/// Spinner-rook Gravity Thrust/Pox half-plane avoidance (1236/1237), and Emergency Override (1258)
/// soft-enrage raidwide hint with reset cleanup.
/// </summary>
public sealed class T04GauntletMechanicsTests
{
    private const uint TerritoryT04G = 244u;
    private const uint OidSoldier = 0x7E1u;
    private const uint OidRook = 0x7E3u;
    private const uint OidDreadnaught = 0x7E4u;

    private const uint AidSpinSwipeA = 1231u;
    private const uint AidSpinSwipeB = 1233u;
    private const uint AidGravityThrust = 1236u;
    private const uint AidPox = 1237u;
    private const uint AidRotoswipe = 1238u;
    private const uint AidEmergencyOverride = 1258u;

    private const ulong SelfPlayerId = 0x10000001UL;
    private const ulong TankAllyId = 0x10000002UL;
    private const ulong DreadEntityId = 0x40000100UL;
    private const ulong SoldierEntityId = 0x40000110UL;
    private const ulong RookEntityId = 0x40000120UL;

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

    private static EncounterScriptLoadResult LoadT04gScript(out string tempCacheDir)
    {
        tempCacheDir = Path.Combine(Path.GetTempPath(), $"ae4_t04g_test_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempCacheDir);
        var scriptPath = Path.Combine(
            FindRepoRoot(), "data", "packs", "_official", "duties", "t04gauntlet", "scripts", "T04gauntletEncounterScript.cs");
        var loaded = new EncounterScriptCompiler().CompileFromFiles([scriptPath], tempCacheDir);
        Assert.True(loaded.Succeeded, $"t04gauntlet script compile failed: {loaded.ErrorSummary}");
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
        ObjectId: SelfPlayerId,
        JobId: JobId.Paladin,
        Level: 50,
        PositionYalms: new Vector3(posXZ.X, 0f, posXZ.Y),
        FacingRadians: 0f,
        CurrentHp: 10_000u,
        MaxHp: 10_000u,
        CurrentMp: 10_000u,
        MaxMp: 10_000u,
        IsMoving: false,
        IsCasting: false,
        CastActionId: null,
        CastRemainingMs: null,
        IsDead: false,
        InCombat: true,
        CurrentTargetObjectId: DreadEntityId)
    {
        Role = JobRole.Tank
    };

    private static EntitySnapshot MakeEntity(
        ulong objectId,
        uint dataId,
        Vector3 pos,
        CombatEntityCategory category,
        bool isTargetable,
        bool isHostile,
        ulong? targetObjectId = null,
        float hitboxRadius = 0.5f,
        bool isCasting = false,
        uint? castActionId = null,
        int? castRemainingMs = null) => new(
        ObjectId: objectId,
        DataId: dataId,
        Category: category,
        PositionYalms: pos,
        HitboxRadiusYalms: hitboxRadius,
        FacingRadians: 0f,
        IsMoving: false,
        IsCasting: isCasting,
        CastActionId: castActionId,
        CastRemainingMs: castRemainingMs,
        IsTargetable: isTargetable,
        IsHostile: isHostile,
        IsDead: false,
        InCombat: isHostile,
        CurrentHp: 200_000u,
        MaxHp: 200_000u,
        CurrentMp: 0u,
        MaxMp: 0u,
        CurrentTargetObjectId: targetObjectId)
    {
        ObjectKind = category == CombatEntityCategory.PartyMember ? EntityObjectKind.Player : EntityObjectKind.BattleNpc,
        CastTargetObjectId = isCasting ? targetObjectId : null
    };

    private static PartyMemberSnapshot[] MakeParty(Vector2 selfPos, Vector2 tankPos) =>
        new PartyMemberSnapshot[]
        {
            new(0, SelfPlayerId, JobId.Paladin, 50, 10_000u, 10_000u, 10_000u, 10_000u, false)
            {
                Role = JobRole.Tank,
                PositionYalms = new Vector3(selfPos.X, 0f, selfPos.Y)
            },
            new(1, TankAllyId, JobId.Warrior, 50, 10_000u, 10_000u, 10_000u, 10_000u, false)
            {
                Role = JobRole.Tank,
                PositionYalms = new Vector3(tankPos.X, 0f, tankPos.Y)
            }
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
            Header = new CombatFrameHeader(nowMs, TerritoryT04G, frameIdx++),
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
    public void ArenaBounds_AndThreeBucketOwnership_ExcludeT1T2T5CoilIds()
    {
        using var loaded = LoadT04gScript(out var tempDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            var frameIdx = 1UL;
            var selfPos = new Vector2(0f, 8f);
            var tankPos = new Vector2(0f, -8f);
            EntitySnapshot[] entities =
            [
                MakeEntity(DreadEntityId, OidDreadnaught, Vector3.Zero, CombatEntityCategory.Hostile, true, true, TankAllyId, 3f),
                MakeEntity(TankAllyId, 0u, new Vector3(tankPos.X, 0f, tankPos.Y), CombatEntityCategory.PartyMember, true, false)
            ];

            Step(module, tracker, sink, 1_000L, ref frameIdx, selfPos, entities, MakeParty(selfPos, tankPos), []);

            Assert.Equal(ArenaBoundsKind.Circle, sink.ArenaBounds.Kind);
            Assert.Equal(Vector2.Zero, sink.ArenaBounds.Center);
            Assert.Equal(25f, sink.ArenaBounds.Param1);
            Assert.True(sink.ArenaBounds.ContainsRawPoint(new Vector2(24.5f, 0f)));
            Assert.False(sink.ArenaBounds.ContainsRawPoint(new Vector2(25.5f, 0f)));

            var ownedActions = sink.EngineOwnedActionIds.ToArray();
            uint[] expectedActions = [AidSpinSwipeA, AidSpinSwipeB, AidGravityThrust, AidPox, AidRotoswipe, AidEmergencyOverride];
            for (var i = 0; i < expectedActions.Length; i++)
                Assert.Contains(expectedActions[i], ownedActions);

            Assert.Empty(sink.EngineOwnedHeadmarkerIds.ToArray());
            Assert.Empty(sink.EngineOwnedTetherIds.ToArray());

            // T1/T2/T5 Coil action IDs must never appear.
            uint[] otherTurnsBlacklist = [1220u, 1222u, 1223u, 1227u, 1240u, 1241u, 1242u, 1243u, 1246u, 1247u, 1248u, 1249u, 1250u, 1251u, 1256u];
            for (var i = 0; i < otherTurnsBlacklist.Length; i++)
                Assert.DoesNotContain(otherTurnsBlacklist[i], ownedActions);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void SpinSwipes_UseHalfSecondDuration_AndRotoswipeScopesToDreadnaught()
    {
        using var loaded = LoadT04gScript(out var tempDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            var frameIdx = 1UL;
            var selfPos = new Vector2(0f, 8f);
            var tankPos = new Vector2(0f, -8f);
            var party = MakeParty(selfPos, tankPos);

            // Only a Soldier (0x7E1u) alive targeting ally -> Dreadnought Rotoswipe (1238) must NOT emit.
            EntitySnapshot[] soldierOnly =
            [
                MakeEntity(SoldierEntityId, OidSoldier, Vector3.Zero, CombatEntityCategory.Hostile, true, true, TankAllyId, 1.5f),
                MakeEntity(TankAllyId, 0u, new Vector3(tankPos.X, 0f, tankPos.Y), CombatEntityCategory.PartyMember, true, false)
            ];
            Step(module, tracker, sink, 10_000L, ref frameIdx, selfPos, soldierOnly, party, []);
            Assert.Equal(0, sink.Hazards.Length);

            // Dreadnought (0x7E4u) alive targeting ally -> Rotoswipe 11y cone emits.
            EntitySnapshot[] withDread =
            [
                MakeEntity(DreadEntityId, OidDreadnaught, Vector3.Zero, CombatEntityCategory.Hostile, true, true, TankAllyId, 3f),
                MakeEntity(TankAllyId, 0u, new Vector3(tankPos.X, 0f, tankPos.Y), CombatEntityCategory.PartyMember, true, false)
            ];
            Step(module, tracker, sink, 11_000L, ref frameIdx, selfPos, withDread, party, []);
            Assert.Equal(1, sink.Hazards.Length);
            Assert.Equal(HazardKind.Cone, sink.Hazards[0].Kind);
            Assert.Equal(11f, sink.Hazards[0].Param1, 2);
            Assert.Equal(AidRotoswipe, sink.HazardMeta[0].ActionId);

            // Spinning swipe 1231 and 1233 both use explicit 0.5s Lumina duration.
            uint[] swipes = [AidSpinSwipeA, AidSpinSwipeB];
            for (var s = 0; s < swipes.Length; s++)
            {
                var aid = swipes[s];
                var nowMs = 20_000L + s * 5_000L;
                EntitySnapshot[] casting =
                [
                    MakeEntity(SoldierEntityId, OidSoldier, Vector3.Zero, CombatEntityCategory.Hostile, true, true, TankAllyId, 1.5f,
                        isCasting: true, castActionId: aid, castRemainingMs: 500),
                    MakeEntity(TankAllyId, 0u, new Vector3(tankPos.X, 0f, tankPos.Y), CombatEntityCategory.PartyMember, true, false)
                ];
                var tStart = Step(module, tracker, sink, nowMs, ref frameIdx, selfPos, casting, party,
                    [new CombatEvent(CombatEventKind.CastStarted, SoldierEntityId, aid, nowMs, (ushort)(s + 1), (ulong)(s + 1))]);
                var found = false;
                for (var i = 0; i < sink.Hazards.Length; i++)
                {
                    if (sink.HazardMeta[i].ActionId == aid)
                    {
                        found = true;
                        Assert.Equal(HazardKind.Circle, sink.Hazards[i].Kind);
                        Assert.Equal(5.4f, sink.Hazards[i].Param1, 2);
                        Assert.Equal(0.5f, sink.Hazards[i].EndSec - tStart, 1);
                    }
                }
                Assert.True(found, $"Expected hazard for swipe action {aid}.");

                Step(module, tracker, sink, nowMs + 500L, ref frameIdx, selfPos, soldierOnly, party,
                    [new CombatEvent(CombatEventKind.CastFinished, SoldierEntityId, aid, nowMs + 500L, (ushort)(s + 10), (ulong)(s + 10))]);
                Assert.Equal(0, sink.Hazards.Length);
            }
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void GravityThrustAndPox_EmitRectOnSelfTarget_AndEmergencyOverrideHintsReset()
    {
        using var loaded = LoadT04gScript(out var tempDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            var frameIdx = 1UL;
            var selfPos = new Vector2(0f, 8f);
            var tankPos = new Vector2(0f, -8f);
            var party = MakeParty(selfPos, tankPos);

            // Rook casting Pox (1237) on self -> emits 50x50 forward rect so player moves behind rook.
            EntitySnapshot[] rookCast =
            [
                MakeEntity(RookEntityId, OidRook, new Vector3(4f, 0f, 0f), CombatEntityCategory.Hostile, true, true,
                    targetObjectId: SelfPlayerId, hitboxRadius: 1.5f, isCasting: true, castActionId: AidPox, castRemainingMs: 3_000),
                MakeEntity(TankAllyId, 0u, new Vector3(tankPos.X, 0f, tankPos.Y), CombatEntityCategory.PartyMember, true, false)
            ];
            Step(module, tracker, sink, 10_000L, ref frameIdx, selfPos, rookCast, party,
                [new CombatEvent(CombatEventKind.CastStarted, RookEntityId, AidPox, 10_000L, 1, 1UL, TargetObjectId: SelfPlayerId)]);
            Assert.Equal(1, sink.Hazards.Length);
            Assert.Equal(HazardKind.Rect, sink.Hazards[0].Kind);
            Assert.Equal(50f, sink.Hazards[0].Param1);
            Assert.Equal(50f, sink.Hazards[0].Param2);
            Assert.Equal(AidPox, sink.HazardMeta[0].ActionId);

            // Emergency Override (1258) -> soft-enrage raidwide hint recorded in KnownRaidwideActionIds.
            Step(module, tracker, sink, 20_000L, ref frameIdx, selfPos,
                [MakeEntity(DreadEntityId, OidDreadnaught, Vector3.Zero, CombatEntityCategory.Hostile, true, true, TankAllyId, 3f),
                 MakeEntity(TankAllyId, 0u, new Vector3(tankPos.X, 0f, tankPos.Y), CombatEntityCategory.PartyMember, true, false)],
                party,
                [new CombatEvent(CombatEventKind.ActionEffect, DreadEntityId, AidEmergencyOverride, 20_000L, 2, 2UL)]);
            Assert.Contains(AidEmergencyOverride, sink.KnownRaidwideActionIds.ToArray());

            module.ResetRun();
            tracker.Reset();
            sink.BeginFrame(0f);
            Step(module, tracker, sink, 25_000L, ref frameIdx, selfPos,
                [MakeEntity(TankAllyId, 0u, new Vector3(tankPos.X, 0f, tankPos.Y), CombatEntityCategory.PartyMember, true, false)],
                party, []);
            Assert.Empty(sink.KnownRaidwideActionIds.ToArray());
            Assert.Equal(0, sink.Hazards.Length);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }
}
