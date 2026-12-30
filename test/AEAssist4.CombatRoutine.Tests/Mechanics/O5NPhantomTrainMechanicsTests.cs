using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Mechanics;

/// <summary>
/// Regression and behavior tests for Sigmascape V1.0 Normal (o5nphantomtrain, Territory 748).
/// Covers train-car arena bounds, three-bucket ownership (incl. HM 1/70, TH 1, 13 shell/resolve actions),
/// Saintly Beam spread (HM 1 -> 10410, 11.2s), Ghost voidzone (8511), Doom Strike tankbuster (10403),
/// Acid Rain resolve link (10427->10411), proximity raidwides (10415/10426), and strict O5S / auto-sensed 10414 exclusions.
/// </summary>
public sealed class O5NPhantomTrainMechanicsTests
{
    private const uint TerritoryO5N = 748u;
    private const uint OidBoss = 0x213Eu;  // 8510 Phantom Train
    private const uint OidGhost = 0x213Fu; // 8511 Ghost

    private const uint AidDoomStrike = 10403u;
    private const uint AidSaintlyBeam = 10410u;
    private const uint AidAcidRainResolve = 10411u;
    private const uint AidEncirclingGhostOmen = 10414u;
    private const uint AidHeadOnProximity = 10415u;
    private const uint AidDiabolicLight = 10426u;
    private const uint AidAcidRain = 10427u;

    private const uint IconSaintlyBeam = 1u;
    private const uint IconGhostPrey = 70u;
    private const uint TetherGhostGrab = 1u;

    private const ulong LocalPlayerId = 268541932UL;
    private const ulong AllyId = 268541933UL;
    private const ulong BossEntityId = 1073753235UL;
    private const ulong HelperId = 1073753255UL;
    private const ulong GhostEntityId = 1073753299UL;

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

    private static EncounterScriptLoadResult LoadO5NScript(out string tempCacheDir)
    {
        tempCacheDir = Path.Combine(Path.GetTempPath(), $"ae4_o5n_test_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempCacheDir);
        var scriptPath = Path.Combine(
            FindRepoRoot(), "data", "packs", "_official", "duties", "o5nphantomtrain", "scripts", "O5nphantomtrainEncounterScript.cs");
        var compiler = new EncounterScriptCompiler();
        var loaded = compiler.CompileFromFiles([scriptPath], tempCacheDir);
        Assert.True(loaded.Succeeded, $"o5nphantomtrain script compile failed: {loaded.ErrorSummary}");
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
        Role = JobRole.Tank
    };

    private static EntitySnapshot MakeNpc(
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
            Header = new CombatFrameHeader(nowMs, TerritoryO5N, frameIndex++),
            Player = MakePlayer(playerXZ),
            Entities = entities,
            Party = party ?? new PartyMemberSnapshot[]
            {
                new(0, LocalPlayerId, JobId.Paladin, 70, 60_000u, 60_000u, 10_000u, 10_000u, false)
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
    public void RegisterOwnedIds_CoversAllThreeBucketsAndExcludesO5SAndAutoSensedOmen()
    {
        using var loaded = LoadO5NScript(out var tempDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            var frameIdx = 1UL;

            var entities = new EntitySnapshot[]
            {
                MakeNpc(BossEntityId, OidBoss, new Vector3(0f, 0f, -15f), CombatEntityCategory.Hostile, isTargetable: true, isHostile: true, hitboxRadius: 6f)
            };
            Step(module, tracker, sink, 1_000L, ref frameIdx, new Vector2(0f, 4f), entities, []);

            Assert.Equal(ArenaBoundsKind.Rect, sink.ArenaBounds.Kind);
            Assert.Equal(new Vector2(0f, 4f), sink.ArenaBounds.Center);
            Assert.Equal(10f, sink.ArenaBounds.Param1);
            Assert.Equal(20f, sink.ArenaBounds.Param2);

            var ownedActions = sink.EngineOwnedActionIds.ToArray();
            var ownedIcons = sink.EngineOwnedHeadmarkerIds.ToArray();
            var ownedTethers = sink.EngineOwnedTetherIds.ToArray();

            uint[] expectedActions =
            [
                AidDoomStrike, AidSaintlyBeam, AidHeadOnProximity, AidDiabolicLight, AidAcidRain,
                10404u, 10405u, 10406u, 10407u, 10408u, 10409u, 10412u, 10416u, 10425u, 10431u, 10836u, 10837u, 10989u
            ];
            foreach (var aid in expectedActions)
                Assert.Contains(aid, ownedActions);

            // Clean Omen action 10414 and resolve-only ID 10411 remain outside OwnedActionIds.
            Assert.DoesNotContain(AidEncirclingGhostOmen, ownedActions);
            Assert.DoesNotContain(AidAcidRainResolve, ownedActions);

            // O5S savage-only IDs must never leak into O5N.
            uint[] savageOnly = [10413u, 10417u, 10418u, 10419u, 10420u, 10421u, 10422u, 10423u, 10424u, 10428u, 10429u, 10430u];
            foreach (var aid in savageOnly)
                Assert.DoesNotContain(aid, ownedActions);

            Assert.Contains(IconSaintlyBeam, ownedIcons);
            Assert.Contains(IconGhostPrey, ownedIcons);
            Assert.Contains(TetherGhostGrab, ownedTethers);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void SaintlyBeamSpread_TracksFullElevenSecondWindowAndClearsOn10410()
    {
        using var loaded = LoadO5NScript(out var tempDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            var frameIdx = 1UL;
            var bossPos = new Vector3(0f, 0f, -15f);
            var allyPos = new Vector3(6f, 0f, 8f);
            var playerPos = new Vector2(-4f, 4f);

            var entities = new EntitySnapshot[]
            {
                MakeNpc(BossEntityId, OidBoss, bossPos, CombatEntityCategory.Hostile, isTargetable: true, isHostile: true, hitboxRadius: 6f),
                MakeNpc(AllyId, 0u, allyPos, CombatEntityCategory.PartyMember, isTargetable: true)
            };
            var party = new PartyMemberSnapshot[]
            {
                new(0, LocalPlayerId, JobId.Paladin, 70, 60_000u, 60_000u, 10_000u, 10_000u, false) { Role = JobRole.Tank, PositionYalms = new Vector3(playerPos.X, 0f, playerPos.Y) },
                new(1, AllyId, JobId.Scholar, 70, 45_000u, 45_000u, 10_000u, 10_000u, false) { Role = JobRole.Healer, PositionYalms = allyPos }
            };

            Step(module, tracker, sink, 46_980L, ref frameIdx, playerPos, entities,
                [new CombatEvent(CombatEventKind.Headmarker, AllyId, IconSaintlyBeam, 46_980L, 4, 1UL, TargetObjectId: AllyId)],
                party: party);

            Assert.Equal(1, sink.Hazards.Length);
            Assert.Equal(HazardKind.Circle, sink.Hazards[0].Kind);
            Assert.Equal(6f, sink.Hazards[0].Param1);
            Assert.Equal(AidSaintlyBeam, sink.HazardMeta[0].ActionId);

            // Still alive at +10.5s (live log shows +11.17s delay).
            Step(module, tracker, sink, 57_480L, ref frameIdx, playerPos, entities, [], party: party);
            Assert.Equal(1, sink.Hazards.Length);

            // Clears cleanly on O5N resolve action 10410.
            Step(module, tracker, sink, 58_150L, ref frameIdx, playerPos, entities,
                [new CombatEvent(CombatEventKind.ActionEffect, HelperId, AidSaintlyBeam, 58_150L, 3, 2UL, TargetObjectId: AllyId)],
                party: party);
            Assert.Equal(0, sink.Hazards.Length);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void GhostVoidzone_ClearsOnResetRun_AndHintsCoverTbAndAcidRainResolve()
    {
        using var loaded = LoadO5NScript(out var tempDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            var frameIdx = 1UL;
            var bossPos = new Vector3(0f, 0f, -15f);
            var ghostPos = new Vector3(5f, 0f, 6f);
            var playerPos = new Vector2(-4f, 4f);

            var withGhost = new EntitySnapshot[]
            {
                MakeNpc(BossEntityId, OidBoss, bossPos, CombatEntityCategory.Hostile, isTargetable: true, isHostile: true, hitboxRadius: 6f),
                MakeNpc(GhostEntityId, OidGhost, ghostPos)
            };
            var vzNow = Step(module, tracker, sink, 81_480L, ref frameIdx, playerPos, withGhost, []);
            Assert.Equal(1, sink.Hazards.Length);
            Assert.Equal(HazardKind.Circle, sink.Hazards[0].Kind);
            Assert.Equal(4f, sink.Hazards[0].Param1);
            Assert.Equal(vzNow, sink.Hazards[0].StartSec, precision: 3);

            module.ResetRun();
            tracker.Reset();
            var idle = new EntitySnapshot[]
            {
                MakeNpc(BossEntityId, OidBoss, bossPos, CombatEntityCategory.Hostile, isTargetable: true, isHostile: true, hitboxRadius: 6f)
            };
            Step(module, tracker, sink, 82_000L, ref frameIdx, playerPos, idle, []);
            Assert.Equal(0, sink.Hazards.Length);

            // Doom Strike TB (10403) and Acid Rain (10427 -> resolve 10411) + proximity raidwides (10415, 10426).
            Step(module, tracker, sink, 100_990L, ref frameIdx, playerPos, idle,
            [
                new CombatEvent(CombatEventKind.CastStarted, BossEntityId, AidDoomStrike, 100_990L, 3, 1UL, TargetObjectId: LocalPlayerId),
                new CombatEvent(CombatEventKind.CastStarted, BossEntityId, AidAcidRain, 100_990L, 3, 2UL),
                new CombatEvent(CombatEventKind.CastStarted, HelperId, AidHeadOnProximity, 100_990L, 3, 3UL),
                new CombatEvent(CombatEventKind.CastStarted, HelperId, AidDiabolicLight, 100_990L, 3, 4UL)
            ]);
            Assert.NotNull(sink.NextTankBusterInSec);
            Assert.True(float.IsFinite(sink.NextTankBusterInSec.Value));
            Assert.NotNull(sink.NextRaidwideInSec);
            Assert.True(float.IsFinite(sink.NextRaidwideInSec.Value));

            var knownRaidwides = sink.KnownRaidwideActionIds.ToArray();
            Assert.Contains(AidAcidRain, knownRaidwides);
            Assert.Contains(AidAcidRainResolve, knownRaidwides);
            Assert.Contains(AidHeadOnProximity, knownRaidwides);
            Assert.Contains(AidDiabolicLight, knownRaidwides);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }
}
