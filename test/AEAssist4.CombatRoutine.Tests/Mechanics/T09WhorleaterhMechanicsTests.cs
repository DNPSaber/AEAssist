using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Mechanics;

/// <summary>
/// Behavior tests for The Whorleater (Hard, t09whorleaterh, Territory 281).
/// Covers confirmed barge arena bounds (Rect (0,0) 14.5x19.5), three-bucket ownership (24 T09W
/// ActionIds, auto-attack 1853 unowned, zero Extreme/duplicate 2083-2203 IDs), explicit Lumina
/// durations (Grand Fall 1873 = 3.0s, Aqua Orb 1864 = 2.5s / 5f, Dreadstorm 1865 = 3.0s / 6f),
/// paired voidzone persistence, and Dread Wash 1866 raidwide hint with reset cleanup.
/// </summary>
public sealed class T09WhorleaterhMechanicsTests
{
    private const uint TerritoryT09W = 281u;
    private const uint OidBoss = 0xA67u;
    private const uint EobjAquaOrbPuddle = 2003504u;
    private const uint EobjDreadstormPuddle = 2003505u;

    private const uint AidAutoAttack = 1853u;
    private const uint AidDrawIn = 1854u;
    private const uint AidAquaBreath = 1855u;
    private const uint AidTailWhip = 1856u;
    private const uint AidScaleDarts = 1857u;
    private const uint AidWaterspoutShell = 1858u;
    private const uint AidWaterspoutHit = 1859u;
    private const uint AidBodySlam = 1860u;
    private const uint AidSpinningDiveA = 1861u;
    private const uint AidBindShot = 1862u;
    private const uint AidBilgePuncture = 1863u;
    private const uint AidAquaOrb = 1864u;
    private const uint AidDreadstorm = 1865u;
    private const uint AidDreadWash = 1866u;
    private const uint AidTidalRoarShell = 1867u;
    private const uint AidTidalRoarHit = 1868u;
    private const uint AidSpinningDiveB = 1869u;
    private const uint AidDrainAether = 1870u;
    private const uint AidSplash = 1871u;
    private const uint AidTidalWave = 1872u;
    private const uint AidGrandFall = 1873u;
    private const uint AidDreadTideShell = 1876u;
    private const uint AidDreadTideA = 1877u;
    private const uint AidDreadTideB = 1878u;
    private const uint AidDreadTideC = 1879u;

    private const ulong SelfPlayerId = 0x10000001UL;
    private const ulong TankAllyId = 0x10000002UL;
    private const ulong BossEntityId = 0x40000100UL;
    private const ulong PuddleEntityId = 0x40000200UL;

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

    private static EncounterScriptLoadResult LoadT09wScript(out string tempCacheDir)
    {
        tempCacheDir = Path.Combine(Path.GetTempPath(), $"ae4_t09w_test_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempCacheDir);
        var scriptPath = Path.Combine(
            FindRepoRoot(), "data", "packs", "_official", "duties", "t09whorleaterh", "scripts", "T09whorleaterhEncounterScript.cs");
        var loaded = new EncounterScriptCompiler().CompileFromFiles([scriptPath], tempCacheDir);
        Assert.True(loaded.Succeeded, $"t09whorleaterh script compile failed: {loaded.ErrorSummary}");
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
        JobId: JobId.Monk,
        Level: 50,
        PositionYalms: new Vector3(posXZ.X, 0f, posXZ.Y),
        FacingRadians: 0f,
        CurrentHp: 8_000u,
        MaxHp: 8_000u,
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
        CombatEntityCategory category,
        bool isTargetable,
        bool isHostile,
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
        CurrentHp: 500_000u,
        MaxHp: 500_000u,
        CurrentMp: 0u,
        MaxMp: 0u,
        CurrentTargetObjectId: isHostile ? TankAllyId : null)
    {
        ObjectKind = category == CombatEntityCategory.PartyMember ? EntityObjectKind.Player : EntityObjectKind.BattleNpc
    };

    private static PartyMemberSnapshot[] MakeParty(Vector2 selfPos, Vector2 tankPos) =>
        new PartyMemberSnapshot[]
        {
            new(0, SelfPlayerId, JobId.Monk, 50, 8_000u, 8_000u, 10_000u, 10_000u, false)
            {
                Role = JobRole.MeleeDps,
                PositionYalms = new Vector3(selfPos.X, 0f, selfPos.Y)
            },
            new(1, TankAllyId, JobId.Paladin, 50, 12_000u, 12_000u, 10_000u, 10_000u, false)
            {
                Role = JobRole.Tank,
                PositionYalms = new Vector3(tankPos.X, 0f, tankPos.Y)
            }
        };

    private static EntitySnapshot[] MakeActors(
        bool bossCasting = false,
        uint? bossCastActionId = null,
        int? bossCastRemainingMs = null,
        uint puddleDataId = 0u,
        Vector2 puddlePos = default)
    {
        var list = new List<EntitySnapshot>(3)
        {
            MakeEntity(BossEntityId, OidBoss, new Vector3(0f, 0f, -15f),
                CombatEntityCategory.Hostile, isTargetable: true, isHostile: true,
                hitboxRadius: 4f, isCasting: bossCasting, castActionId: bossCastActionId, castRemainingMs: bossCastRemainingMs),
            MakeEntity(TankAllyId, 0u, new Vector3(0f, 0f, -10f),
                CombatEntityCategory.PartyMember, isTargetable: true, isHostile: false)
        };
        if (puddleDataId != 0u)
        {
            list.Add(MakeEntity(PuddleEntityId, puddleDataId, new Vector3(puddlePos.X, 0f, puddlePos.Y),
                CombatEntityCategory.Friendly, isTargetable: false, isHostile: false, hitboxRadius: 1f));
        }
        return list.ToArray();
    }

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
            Header = new CombatFrameHeader(nowMs, TerritoryT09W, frameIdx++),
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
    public void ArenaBounds_AndThreeBucketOwnership_ExcludeExtremeIds()
    {
        using var loaded = LoadT09wScript(out var tempDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            var frameIdx = 1UL;
            var selfPos = new Vector2(0f, 0f);
            var tankPos = new Vector2(0f, -10f);

            Step(module, tracker, sink, 1_000L, ref frameIdx, selfPos,
                MakeActors(), MakeParty(selfPos, tankPos), []);

            Assert.Equal(ArenaBoundsKind.Rect, sink.ArenaBounds.Kind);
            Assert.Equal(Vector2.Zero, sink.ArenaBounds.Center);
            Assert.Equal(14.5f, sink.ArenaBounds.Param1);
            Assert.Equal(19.5f, sink.ArenaBounds.Param2);
            Assert.True(sink.ArenaBounds.ContainsRawPoint(new Vector2(14.4f, 19.4f)));
            Assert.False(sink.ArenaBounds.ContainsRawPoint(new Vector2(15.0f, 0f)));
            Assert.False(sink.ArenaBounds.ContainsRawPoint(new Vector2(0f, 20.0f)));

            var ownedActions = sink.EngineOwnedActionIds.ToArray();
            uint[] expectedActions =
            [
                AidDrawIn, AidAquaBreath, AidTailWhip, AidScaleDarts, AidWaterspoutShell,
                AidWaterspoutHit, AidBodySlam, AidSpinningDiveA, AidBindShot, AidBilgePuncture,
                AidAquaOrb, AidDreadstorm, AidDreadWash, AidTidalRoarShell, AidTidalRoarHit,
                AidSpinningDiveB, AidDrainAether, AidSplash, AidTidalWave, AidGrandFall,
                AidDreadTideShell, AidDreadTideA, AidDreadTideB, AidDreadTideC
            ];
            for (var i = 0; i < expectedActions.Length; i++)
                Assert.Contains(expectedActions[i], ownedActions);

            Assert.Empty(sink.EngineOwnedHeadmarkerIds.ToArray());
            Assert.Empty(sink.EngineOwnedTetherIds.ToArray());

            // Auto-attack and unrelated neighboring Lumina rows remain unowned.
            uint[] unowned = [AidAutoAttack, 1850u, 1851u, 1852u, 1874u, 1875u];
            for (var i = 0; i < unowned.Length; i++)
                Assert.DoesNotContain(unowned[i], ownedActions);

            // Extreme / duplicate Leviathan IDs must never appear.
            uint[] exBlacklist =
            [
                2083u, 2084u, 2085u, 2090u, 2091u, 2092u, 2094u, 2095u, 2098u,
                2186u, 2187u, 2197u, 2198u, 2199u, 2201u, 2202u, 2203u
            ];
            for (var i = 0; i < exBlacklist.Length; i++)
                Assert.DoesNotContain(exBlacklist[i], ownedActions);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void GrandFall_AquaOrb_Dreadstorm_EmitTelegraphsCorrectRadiiAndVoidzones()
    {
        using var loaded = LoadT09wScript(out var tempDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            var frameIdx = 1UL;
            var selfPos = new Vector2(-8f, 8f);
            var tankPos = new Vector2(0f, -10f);
            var party = MakeParty(selfPos, tankPos);

            // Grand Fall (1873): 8f circle, 3.0s Lumina duration.
            var gfLoc = new Vector3(4f, 0f, 4f);
            var tGf = Step(module, tracker, sink, 10_000L, ref frameIdx, selfPos,
                MakeActors(bossCasting: true, bossCastActionId: AidGrandFall, bossCastRemainingMs: 3_000),
                party,
                [new CombatEvent(CombatEventKind.CastStarted, BossEntityId, AidGrandFall, 10_000L, 1, 1UL) { EffectPositionYalms = gfLoc }]);
            Assert.Equal(1, sink.Hazards.Length);
            Assert.Equal(HazardKind.Circle, sink.Hazards[0].Kind);
            Assert.Equal(8f, sink.Hazards[0].Param1);
            Assert.Equal(3.0f, sink.Hazards[0].EndSec - tGf, 1);
            Assert.Equal(AidGrandFall, sink.HazardMeta[0].ActionId);

            Step(module, tracker, sink, 13_000L, ref frameIdx, selfPos, MakeActors(), party,
                [new CombatEvent(CombatEventKind.CastFinished, BossEntityId, AidGrandFall, 13_000L, 2, 2UL)]);
            Assert.Equal(0, sink.Hazards.Length);

            // Aqua Orb (1864): 5f circle, 2.5s cast telegraph + EObj 2003504 persistent voidzone.
            var orbLoc = new Vector3(6f, 0f, -4f);
            var tOrb = Step(module, tracker, sink, 20_000L, ref frameIdx, selfPos,
                MakeActors(bossCasting: true, bossCastActionId: AidAquaOrb, bossCastRemainingMs: 2_500),
                party,
                [new CombatEvent(CombatEventKind.CastStarted, BossEntityId, AidAquaOrb, 20_000L, 3, 3UL) { EffectPositionYalms = orbLoc }]);
            Assert.Equal(1, sink.Hazards.Length);
            Assert.Equal(5f, sink.Hazards[0].Param1);
            Assert.Equal(2.5f, sink.Hazards[0].EndSec - tOrb, 1);
            Assert.Equal(AidAquaOrb, sink.HazardMeta[0].ActionId);

            var tOrbDrop = Step(module, tracker, sink, 22_500L, ref frameIdx, selfPos,
                MakeActors(puddleDataId: EobjAquaOrbPuddle, puddlePos: new Vector2(6f, -4f)),
                party,
                [
                    new CombatEvent(CombatEventKind.CastFinished, BossEntityId, AidAquaOrb, 22_500L, 4, 4UL) { EffectPositionYalms = orbLoc },
                    new CombatEvent(CombatEventKind.ActionEffect, BossEntityId, AidAquaOrb, 22_500L, 5, 5UL) { EffectPositionYalms = orbLoc }
                ]);
            Assert.True(sink.Hazards.Length >= 1);
            Assert.Equal(5f, sink.Hazards[0].Param1);
            Assert.Equal(tOrbDrop, sink.Hazards[0].StartSec, 3);

            module.ResetRun();
            tracker.Reset();
            sink.BeginFrame(0f);

            // Dreadstorm (1865): fixed 6f circle (Lumina ER=6), 3.0s cast telegraph + EObj 2003505 voidzone.
            var dsLoc = new Vector3(-4f, 0f, -2f);
            var tDs = Step(module, tracker, sink, 30_000L, ref frameIdx, selfPos,
                MakeActors(bossCasting: true, bossCastActionId: AidDreadstorm, bossCastRemainingMs: 3_000),
                party,
                [new CombatEvent(CombatEventKind.CastStarted, BossEntityId, AidDreadstorm, 30_000L, 6, 6UL) { EffectPositionYalms = dsLoc }]);
            Assert.Equal(1, sink.Hazards.Length);
            Assert.Equal(6f, sink.Hazards[0].Param1);
            Assert.Equal(3.0f, sink.Hazards[0].EndSec - tDs, 1);
            Assert.Equal(AidDreadstorm, sink.HazardMeta[0].ActionId);

            var tDsDrop = Step(module, tracker, sink, 33_000L, ref frameIdx, selfPos,
                MakeActors(puddleDataId: EobjDreadstormPuddle, puddlePos: new Vector2(-4f, -2f)),
                party,
                [
                    new CombatEvent(CombatEventKind.CastFinished, BossEntityId, AidDreadstorm, 33_000L, 7, 7UL) { EffectPositionYalms = dsLoc },
                    new CombatEvent(CombatEventKind.ActionEffect, BossEntityId, AidDreadstorm, 33_000L, 8, 8UL) { EffectPositionYalms = dsLoc }
                ]);
            Assert.True(sink.Hazards.Length >= 1);
            Assert.Equal(6f, sink.Hazards[0].Param1);
            Assert.Equal(tDsDrop, sink.Hazards[0].StartSec, 3);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void DreadWash_EmitsRaidwideHintAndClearsOnReset()
    {
        using var loaded = LoadT09wScript(out var tempDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            var frameIdx = 1UL;
            var selfPos = new Vector2(0f, 0f);
            var tankPos = new Vector2(0f, -10f);
            var party = MakeParty(selfPos, tankPos);

            Step(module, tracker, sink, 10_000L, ref frameIdx, selfPos,
                MakeActors(bossCasting: true, bossCastActionId: AidDreadWash, bossCastRemainingMs: 3_500),
                party,
                [new CombatEvent(CombatEventKind.CastStarted, BossEntityId, AidDreadWash, 10_000L, 1, 1UL)]);
            Assert.Contains(AidDreadWash, sink.KnownRaidwideActionIds.ToArray());

            module.ResetRun();
            tracker.Reset();
            sink.BeginFrame(0f);
            Step(module, tracker, sink, 15_000L, ref frameIdx, selfPos, MakeActors(), party, []);
            Assert.Empty(sink.KnownRaidwideActionIds.ToArray());
            Assert.Equal(0, sink.Hazards.Length);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }
}
