using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Mechanics;

/// <summary>
/// Regression and behavior tests for Eden's Gate: Resurrection Normal (e01edenprime, Territory 849).
/// Covers three-bucket ownership, explicit Lumina durations (incl. Pure Light 10.5s, Pure Beam 3.0s, Paradise Lost 3.0s),
/// Vice of Vanity tethered tankbuster (17639/HM 172/TH 17), Vice of Apathy &amp; Eden's Fire III spreads (HM 28/96),
/// Guardian cleave (15782), voidzone tracking (2010656), raidwide hints (incl. Eternal Breath 15781), and strict E1S isolation.
/// </summary>
public sealed class E01EdenPrimeMechanicsTests
{
    private const uint TerritoryE1N = 849u;
    private const uint OidBoss = 0x2499u;          // 9369 Eden Prime
    private const uint OidGuardian = 0x249Au;      // 9370 Guardian of Paradise
    private const uint OidViceVoidzone = 2010656u; // Vice of Apathy puddle

    private const uint AidEdensGravity = 15764u;
    private const uint AidEdensFlare = 15767u;
    private const uint AidDimensionalShift = 15772u;
    private const uint AidPureBeam = 15774u;
    private const uint AidParadiseLost = 15776u;
    private const uint AidSpearOfParadise = 15777u;
    private const uint AidHeavensunder = 15778u;
    private const uint AidPureLight = 15779u;
    private const uint AidFragorMaximus = 15780u;
    private const uint AidEternalBreath = 15781u;
    private const uint AidManaSlice = 15782u;
    private const uint AidManaBurst = 15783u;
    private const uint AidParadisalDive = 15785u;
    private const uint AidViceOfVanity = 17639u;
    private const uint AidViceOfApathy = 17640u;
    private const uint AidEdensFireIII = 17643u;
    private const uint AidEdensBlizzardIII = 17644u;
    private const uint AidEdensThunderIII = 17645u;

    private const uint IconViceOfApathy = 28u;
    private const uint IconEdensFireIII = 96u;
    private const uint IconViceOfVanity = 172u;
    private const uint TetherViceOfVanity = 17u;

    private const ulong LocalPlayerId = 268541932UL;
    private const ulong TankAllyId = 268541933UL;
    private const ulong BossEntityId = 1073753235UL;
    private const ulong HelperId = 1073753255UL;
    private const ulong GuardianEntityId = 1073753260UL;
    private const ulong VoidzoneEntityId = 1073753299UL;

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

    private static EncounterScriptLoadResult LoadE1NScript(out string tempCacheDir)
    {
        tempCacheDir = Path.Combine(Path.GetTempPath(), $"ae4_e1n_test_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempCacheDir);
        var scriptPath = Path.Combine(
            FindRepoRoot(), "data", "packs", "_official", "duties", "e01edenprime", "scripts", "E01edenprimeEncounterScript.cs");
        var compiler = new EncounterScriptCompiler();
        var loaded = compiler.CompileFromFiles([scriptPath], tempCacheDir);
        Assert.True(loaded.Succeeded, $"e01edenprime script compile failed: {loaded.ErrorSummary}");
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
        JobId: JobId.Bard,
        Level: 80,
        PositionYalms: new Vector3(posXZ.X, 0f, posXZ.Y),
        FacingRadians: 0f,
        CurrentHp: 110_000u,
        MaxHp: 110_000u,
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
        Role = JobRole.RangedDps
    };

    private static EntitySnapshot MakeNpc(
        ulong objectId,
        uint dataId,
        Vector3 pos,
        CombatEntityCategory category = CombatEntityCategory.Friendly,
        bool isTargetable = false,
        bool isHostile = false,
        float hitboxRadius = 0.5f,
        bool isCasting = false,
        uint castActionId = 0u,
        long castRemainingMs = 0L,
        long castTotalMs = 0L,
        Vector3? castLocation = null,
        ulong? targetObjectId = null) => new(
        ObjectId: objectId,
        DataId: dataId,
        Category: category,
        PositionYalms: pos,
        HitboxRadiusYalms: hitboxRadius,
        FacingRadians: 0f,
        IsMoving: false,
        IsCasting: isCasting,
        CastActionId: isCasting ? castActionId : null,
        CastRemainingMs: isCasting ? castRemainingMs : null,
        IsTargetable: isTargetable,
        IsHostile: isHostile,
        IsDead: false,
        InCombat: isHostile,
        CurrentHp: 1_000_000u,
        MaxHp: 1_000_000u,
        CurrentMp: 0u,
        MaxMp: 0u,
        CurrentTargetObjectId: targetObjectId)
    {
        ObjectKind = category == CombatEntityCategory.PartyMember ? EntityObjectKind.Player : EntityObjectKind.BattleNpc,
        CastLocation = castLocation,
        CastTotalMs = isCasting ? castTotalMs : null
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
            Header = new CombatFrameHeader(nowMs, TerritoryE1N, frameIndex++),
            Player = MakePlayer(playerXZ),
            Entities = entities,
            Party = party ?? new PartyMemberSnapshot[]
            {
                new(0, LocalPlayerId, JobId.Bard, 80, 110_000u, 110_000u, 10_000u, 10_000u, false)
                {
                    Role = JobRole.RangedDps,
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
    public void RegisterOwnedIds_CoversAllThreeBucketsAndExcludesE1S()
    {
        using var loaded = LoadE1NScript(out var tempDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            var frameIdx = 1UL;

            var entities = new EntitySnapshot[]
            {
                MakeNpc(BossEntityId, OidBoss, new Vector3(100f, 0f, 100f), CombatEntityCategory.Hostile, isTargetable: true, isHostile: true, hitboxRadius: 4f)
            };
            Step(module, tracker, sink, 1_000L, ref frameIdx, new Vector2(100f, 108f), entities, []);

            Assert.Equal(ArenaBoundsKind.Rect, sink.ArenaBounds.Kind);
            Assert.Equal(new Vector2(100f, 100f), sink.ArenaBounds.Center);
            Assert.Equal(19.5f, sink.ArenaBounds.Param1);
            Assert.Equal(19.5f, sink.ArenaBounds.Param2);

            var ownedActions = sink.EngineOwnedActionIds.ToArray();
            var ownedIcons = sink.EngineOwnedHeadmarkerIds.ToArray();
            var ownedTethers = sink.EngineOwnedTetherIds.ToArray();

            uint[] expectedActions =
            [
                AidEdensGravity, AidEdensFlare, AidDimensionalShift, AidPureBeam, AidParadiseLost,
                AidSpearOfParadise, AidHeavensunder, AidPureLight, AidFragorMaximus, AidEternalBreath,
                AidManaSlice, AidManaBurst, AidParadisalDive, AidViceOfVanity, AidViceOfApathy,
                AidEdensFireIII, AidEdensBlizzardIII, AidEdensThunderIII,
                15773u, 15775u, 15930u, 17636u, 17637u, 17642u, 17663u, 18051u
            ];
            foreach (var aid in expectedActions)
                Assert.Contains(aid, ownedActions);

            // E1S savage-only IDs must never be owned by E1N.
            uint[] savageOnly =
            [
                15750u, 15751u, 15752u, 15753u, 15754u, 15755u, 15756u, 15757u, 15758u, 15759u, 15760u, 15761u,
                17646u, 17647u, 17648u, 17649u, 17650u, 17651u, 17652u, 17653u, 17654u, 17655u, 17656u, 17657u, 17658u, 17659u, 17660u
            ];
            foreach (var aid in savageOnly)
                Assert.DoesNotContain(aid, ownedActions);

            Assert.Contains(IconViceOfApathy, ownedIcons);
            Assert.Contains(IconEdensFireIII, ownedIcons);
            Assert.Contains(IconViceOfVanity, ownedIcons);
            Assert.Contains(TetherViceOfVanity, ownedTethers);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void SimpleAoeDurations_UseExplicitLuminaValuesAndClearOnCastFinished()
    {
        using var loaded = LoadE1NScript(out var tempDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            var frameIdx = 1UL;
            var center = new Vector3(100f, 0f, 100f);

            // Pure Light (15779, 10.5s, Rect 60x30, Omen=0) must NOT truncate to 4.0s.
            var pureLightPos = new Vector3(113f, 0f, 87f);
            var pureLightEntities = new EntitySnapshot[]
            {
                MakeNpc(BossEntityId, OidBoss, center, CombatEntityCategory.Hostile, isTargetable: true, isHostile: true, hitboxRadius: 4f,
                    isCasting: true, castActionId: AidPureLight, castRemainingMs: 10_200L, castTotalMs: 10_200L, castLocation: pureLightPos)
            };
            var nowLight = Step(module, tracker, sink, 75_260L, ref frameIdx, new Vector2(100f, 108f), pureLightEntities,
                [new CombatEvent(CombatEventKind.CastStarted, BossEntityId, AidPureLight, 75_260L, 3, 1UL)]);

            Assert.Equal(1, sink.Hazards.Length);
            Assert.Equal(HazardKind.Rect, sink.Hazards[0].Kind);
            Assert.Equal(60f, sink.Hazards[0].Param1);
            Assert.Equal(30f, sink.Hazards[0].Param2);
            Assert.Equal(AidPureLight, sink.HazardMeta[0].ActionId);
            Assert.True(sink.Hazards[0].EndSec - nowLight >= 10.0f);
            Assert.True(sink.Hazards[0].StartSec >= sink.Hazards[0].EndSec - 0.4f);

            Step(module, tracker, sink, 85_720L, ref frameIdx, new Vector2(100f, 108f), pureLightEntities,
                [new CombatEvent(CombatEventKind.CastFinished, BossEntityId, AidPureLight, 85_720L, 3, 2UL)]);
            Assert.Equal(0, sink.Hazards.Length);

            // Pure Beam (15774, 3.0s, Rect 60x2), Paradise Lost (15776, 3.0s, Circle 6), and Thunder III (17645, 5.0s, Rect 40x5).
            module.ResetRun();
            tracker.Reset();
            var beamEntities = new EntitySnapshot[]
            {
                MakeNpc(BossEntityId, OidBoss, center, CombatEntityCategory.Hostile, isTargetable: true, isHostile: true, hitboxRadius: 4f),
                MakeNpc(HelperId, OidBoss, center, isCasting: true, castActionId: AidPureBeam, castRemainingMs: 2_700L, castTotalMs: 2_700L, castLocation: center),
                MakeNpc(HelperId + 1UL, OidBoss, new Vector3(106f, 0f, 106f), isCasting: true, castActionId: AidParadiseLost, castRemainingMs: 2_700L, castTotalMs: 2_700L, castLocation: new Vector3(106f, 0f, 106f)),
                MakeNpc(HelperId + 2UL, OidBoss, center, isCasting: true, castActionId: AidEdensThunderIII, castRemainingMs: 4_700L, castTotalMs: 4_700L, castLocation: center)
            };
            var nowMulti = Step(module, tracker, sink, 124_720L, ref frameIdx, new Vector2(92f, 100f), beamEntities,
            [
                new CombatEvent(CombatEventKind.CastStarted, HelperId, AidPureBeam, 124_720L, 3, 3UL),
                new CombatEvent(CombatEventKind.CastStarted, HelperId + 1UL, AidParadiseLost, 124_720L, 3, 4UL),
                new CombatEvent(CombatEventKind.CastStarted, HelperId + 2UL, AidEdensThunderIII, 124_720L, 3, 5UL)
            ]);

            Assert.Equal(3, sink.Hazards.Length);
            var seenBeam = false;
            var seenLost = false;
            var seenThunder = false;
            for (var i = 0; i < sink.Hazards.Length; i++)
            {
                var aid = sink.HazardMeta[i].ActionId;
                Assert.True(sink.Hazards[i].StartSec >= sink.Hazards[i].EndSec - 0.4f);
                if (aid == AidPureBeam)
                {
                    seenBeam = true;
                    Assert.Equal(HazardKind.Rect, sink.Hazards[i].Kind);
                    Assert.Equal(60f, sink.Hazards[i].Param1);
                    Assert.Equal(2f, sink.Hazards[i].Param2);
                    Assert.True(sink.Hazards[i].EndSec - nowMulti <= 3.1f);
                }
                else if (aid == AidParadiseLost)
                {
                    seenLost = true;
                    Assert.Equal(HazardKind.Circle, sink.Hazards[i].Kind);
                    Assert.Equal(6f, sink.Hazards[i].Param1);
                    Assert.True(sink.Hazards[i].EndSec - nowMulti <= 3.1f);
                }
                else if (aid == AidEdensThunderIII)
                {
                    seenThunder = true;
                    Assert.Equal(HazardKind.Rect, sink.Hazards[i].Kind);
                    Assert.Equal(40f, sink.Hazards[i].Param1);
                    Assert.Equal(5f, sink.Hazards[i].Param2);
                    Assert.True(sink.Hazards[i].EndSec - nowMulti >= 4.5f);
                }
            }
            Assert.True(seenBeam && seenLost && seenThunder);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void ViceOfVanityAndSpreads_EmitAndRespectVerifiedDurations()
    {
        using var loaded = LoadE1NScript(out var tempDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            var frameIdx = 1UL;
            var center = new Vector3(100f, 0f, 100f);
            var tankPos = new Vector3(100f, 0f, 92f);
            var playerPos = new Vector2(108f, 108f);

            var entities = new EntitySnapshot[]
            {
                MakeNpc(BossEntityId, OidBoss, center, CombatEntityCategory.Hostile, isTargetable: true, isHostile: true, hitboxRadius: 4f),
                MakeNpc(TankAllyId, 0u, tankPos, CombatEntityCategory.PartyMember, isTargetable: true)
            };
            var party = new PartyMemberSnapshot[]
            {
                new(0, LocalPlayerId, JobId.Bard, 80, 110_000u, 110_000u, 10_000u, 10_000u, false) { Role = JobRole.RangedDps, PositionYalms = new Vector3(playerPos.X, 0f, playerPos.Y) },
                new(1, TankAllyId, JobId.Warrior, 80, 145_000u, 145_000u, 10_000u, 10_000u, false) { Role = JobRole.Tank, PositionYalms = tankPos }
            };

            // Vice of Vanity (HM 172 + TH 17 -> 17639, Rect 100x3, 8.5s default, TankBuster).
            Step(module, tracker, sink, 49_610L, ref frameIdx, playerPos, entities,
            [
                new CombatEvent(CombatEventKind.Headmarker, TankAllyId, IconViceOfVanity, 49_610L, 4, 1UL, TargetObjectId: TankAllyId),
                new CombatEvent(CombatEventKind.Tether, TankAllyId, TetherViceOfVanity, 49_610L, 4, 2UL, TargetObjectId: BossEntityId)
            ], party: party);

            Assert.Equal(1, sink.Hazards.Length);
            Assert.Equal(HazardKind.Rect, sink.Hazards[0].Kind);
            Assert.Equal(100f, sink.Hazards[0].Param1);
            Assert.Equal(3f, sink.Hazards[0].Param2);
            Assert.Equal(AidViceOfVanity, sink.HazardMeta[0].ActionId);
            Assert.Contains(TankAllyId, sink.LiveTankBusterTargetIds.ToArray());

            // Still alive at +6.89s (matching RaidArenaTests contract).
            Step(module, tracker, sink, 56_500L, ref frameIdx, playerPos, entities, [], party: party);
            Assert.Equal(1, sink.Hazards.Length);

            // Vice of Apathy (HM 28 -> 17640, 6.5s) stays alive at +6.17s and clears cleanly on ActionEffect with zero (0,0) ghost.
            module.ResetRun();
            tracker.Reset();
            Step(module, tracker, sink, 27_580L, ref frameIdx, playerPos, entities,
                [new CombatEvent(CombatEventKind.Headmarker, TankAllyId, IconViceOfApathy, 27_580L, 4, 3UL, TargetObjectId: TankAllyId)],
                party: party);
            Assert.Equal(1, sink.Hazards.Length);
            Assert.Equal(AidViceOfApathy, sink.HazardMeta[0].ActionId);

            Step(module, tracker, sink, 33_700L, ref frameIdx, playerPos, entities, [], party: party);
            Assert.Equal(1, sink.Hazards.Length);

            Step(module, tracker, sink, 33_760L, ref frameIdx, playerPos, entities,
                [new CombatEvent(CombatEventKind.ActionEffect, BossEntityId, AidViceOfApathy, 33_760L, 3, 4UL, TargetObjectId: TankAllyId) { EffectPositionYalms = Vector3.Zero }],
                party: party);
            Assert.Equal(0, sink.Hazards.Length);

            // Eden's Fire III (HM 96 -> 17643, 5.0s) emits spread on ally and clears on ActionEffect.
            module.ResetRun();
            tracker.Reset();
            Step(module, tracker, sink, 96_230L, ref frameIdx, playerPos, entities,
                [new CombatEvent(CombatEventKind.Headmarker, TankAllyId, IconEdensFireIII, 96_230L, 4, 5UL, TargetObjectId: TankAllyId)],
                party: party);
            Assert.Equal(1, sink.Hazards.Length);
            Assert.Equal(AidEdensFireIII, sink.HazardMeta[0].ActionId);

            Step(module, tracker, sink, 101_190L, ref frameIdx, playerPos, entities,
                [new CombatEvent(CombatEventKind.ActionEffect, BossEntityId, AidEdensFireIII, 101_190L, 3, 6UL, TargetObjectId: TankAllyId)],
                party: party);
            Assert.Equal(0, sink.Hazards.Length);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void GuardianCleave_Voidzone_AndEternalBreathRaidwideHint()
    {
        using var loaded = LoadE1NScript(out var tempDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            var frameIdx = 1UL;
            var center = new Vector3(100f, 0f, 100f);
            var tankPos = new Vector3(100f, 0f, 94f);
            var playerPos = new Vector2(100f, 110f);

            var party = new PartyMemberSnapshot[]
            {
                new(0, LocalPlayerId, JobId.Bard, 80, 110_000u, 110_000u, 10_000u, 10_000u, false) { Role = JobRole.RangedDps, PositionYalms = new Vector3(playerPos.X, 0f, playerPos.Y) },
                new(1, TankAllyId, JobId.Warrior, 80, 145_000u, 145_000u, 10_000u, 10_000u, false) { Role = JobRole.Tank, PositionYalms = tankPos }
            };

            // Guardian of Paradise (0x249A) emits Mana Slice cleave (15782) even without CastStarted.
            var addEntities = new EntitySnapshot[]
            {
                MakeNpc(BossEntityId, OidBoss, center, CombatEntityCategory.Hostile, isTargetable: true, isHostile: true, hitboxRadius: 4f),
                MakeNpc(TankAllyId, 0u, tankPos, CombatEntityCategory.PartyMember, isTargetable: true),
                MakeNpc(GuardianEntityId, OidGuardian, new Vector3(113f, 0f, 100f), CombatEntityCategory.Hostile, isTargetable: true, isHostile: true, hitboxRadius: 2f, targetObjectId: TankAllyId)
            };
            Step(module, tracker, sink, 185_000L, ref frameIdx, playerPos, addEntities, [], party: party);

            var hasCleave = false;
            for (var i = 0; i < sink.Hazards.Length; i++)
            {
                if (sink.HazardMeta[i].ActionId == AidManaSlice)
                {
                    hasCleave = true;
                    Assert.Equal(HazardKind.Cone, sink.Hazards[i].Kind);
                    Assert.Equal(15f, sink.Hazards[i].Param1);
                }
            }
            Assert.True(hasCleave);

            // Vice of Apathy voidzone (2010656) emits persistent 5y circle (StartSec == nowSec) and clears on ResetRun.
            module.ResetRun();
            tracker.Reset();
            var puddlePos = new Vector3(110f, 0f, 100f);
            var vzEntities = new EntitySnapshot[]
            {
                MakeNpc(BossEntityId, OidBoss, center, CombatEntityCategory.Hostile, isTargetable: true, isHostile: true, hitboxRadius: 4f),
                MakeNpc(VoidzoneEntityId, OidViceVoidzone, puddlePos)
            };
            var vzNow = Step(module, tracker, sink, 40_000L, ref frameIdx, playerPos, vzEntities, []);
            Assert.Equal(1, sink.Hazards.Length);
            Assert.Equal(HazardKind.Circle, sink.Hazards[0].Kind);
            Assert.Equal(5f, sink.Hazards[0].Param1);
            Assert.Equal(vzNow, sink.Hazards[0].StartSec, precision: 3);

            module.ResetRun();
            tracker.Reset();
            var idle = new EntitySnapshot[]
            {
                MakeNpc(BossEntityId, OidBoss, center, CombatEntityCategory.Hostile, isTargetable: true, isHostile: true, hitboxRadius: 4f)
            };
            Step(module, tracker, sink, 41_000L, ref frameIdx, playerPos, idle, []);
            Assert.Equal(0, sink.Hazards.Length);

            // Eternal Breath (15781) registers in KnownRaidwideActionIds when triggered.
            Step(module, tracker, sink, 256_310L, ref frameIdx, playerPos, idle,
                [new CombatEvent(CombatEventKind.CastStarted, HelperId, AidEternalBreath, 256_310L, 3, 1UL)]);
            Assert.Contains(AidEternalBreath, sink.KnownRaidwideActionIds.ToArray());
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }
}
