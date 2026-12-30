using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Mechanics;

/// <summary>
/// Unit regression tests for <c>e08shiva</c> (Eden's Verse: Refulgence / E8N, Territory 905, CFC 728):
/// verifies three-bucket ownership (including manual Mitigation 19991, HM 23/87/96/197/214, TH 84/112),
/// zero E8S ID contamination, clean Omen actions left unowned for AutoHazardSensor,
/// Path of Light (HM 23 -> anonymous helper 19979 6.2s cone bait), Frigid Water (HM 87 -> 19976 5.5s spread),
/// Heavenly Strike 12y radial knockback (19928), explicit Lumina durations, and ResetRun cleanup.
/// </summary>
public sealed class E08ShivaMechanicsTests
{
    private const uint TerritoryE8N = 905u;
    private const uint OidBoss = 0x2D73u;
    private const uint OidHelper = 0x9999u;

    private const uint AidAbsoluteZero = 19927u;
    private const uint AidHeavenlyStrike = 19928u;
    private const uint AidPathOfLightShell = 19929u;
    private const uint AidDoubleSlap = 19930u;
    private const uint AidBitingFrost = 19931u;
    private const uint AidDrivingFrost = 19932u;
    private const uint AidTwinStillnessAuto = 19933u;
    private const uint AidDiamondFrost = 19937u;
    private const uint AidAxeKick = 19938u;
    private const uint AidScytheKick = 19939u;
    private const uint AidLightRampant = 19944u;
    private const uint AidAkhMornShatter = 19945u;
    private const uint AidHolyProximity = 19948u;
    private const uint AidHolyAuto = 19949u;
    private const uint AidStoneskin = 19951u;
    private const uint AidMirrorAuto = 19955u;
    private const uint AidReflectedBitingFrost = 19966u;
    private const uint AidReflectedDrivingFrost = 19967u;
    private const uint AidReflectedAxeKick = 19968u;
    private const uint AidReflectedScytheAuto = 19969u;
    private const uint AidFrigidWater = 19976u;
    private const uint AidFrigidEruption = 19977u;
    private const uint AidIcicleImpact = 19978u;
    private const uint AidPathOfLightHit = 19979u;
    private const uint AidEndlessIceAge = 19991u;
    private const uint AidFreezeFloor = 19992u;

    private const uint IconPathOfLight = 23u;
    private const uint IconFrigidWater = 87u;
    private const uint IconDiamondFrostOther = 96u;
    private const uint IconDiamondFrostSecond = 197u;
    private const uint IconRedressBoss = 214u;

    private const uint TetherAether = 84u;
    private const uint TetherGaia = 112u;

    private const ulong SelfPlayerId = 0x1000_0001UL;
    private const ulong Ally1Id = 0x1000_0002UL;
    private const ulong BossEntityId = 0x4000_0100UL;
    private const ulong HelperEntityId = 0x4000_0999UL;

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

    private static EncounterScriptLoadResult LoadScript(out string tempCacheDir)
    {
        tempCacheDir = Path.Combine(Path.GetTempPath(), $"ae4_e08shiva_test_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempCacheDir);
        var scriptPath = Path.Combine(
            FindRepoRoot(), "data", "packs", "_official", "duties", "e08shiva", "scripts", "E08shivaEncounterScript.cs");
        var compiler = new EncounterScriptCompiler();
        var loaded = compiler.CompileFromFiles([scriptPath], tempCacheDir);
        Assert.True(loaded.Succeeded, $"e08shiva script compile failed: {loaded.ErrorSummary}");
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

    private static EntitySnapshot MakeBoss(
        Vector2 posXZ,
        bool isCasting = false,
        uint? castActionId = null,
        long? castRemainingMs = null) => new(
        ObjectId: BossEntityId,
        DataId: OidBoss,
        Category: CombatEntityCategory.Hostile,
        PositionYalms: new Vector3(posXZ.X, 0f, posXZ.Y),
        HitboxRadiusYalms: 4f,
        FacingRadians: 0f,
        IsMoving: false,
        IsCasting: isCasting,
        CastActionId: castActionId,
        CastRemainingMs: castRemainingMs,
        IsTargetable: true,
        IsHostile: true,
        IsDead: false,
        InCombat: true,
        CurrentHp: 15_000_000u,
        MaxHp: 15_000_000u,
        CurrentMp: 0u,
        MaxMp: 0u,
        CurrentTargetObjectId: SelfPlayerId)
    {
        ObjectKind = EntityObjectKind.BattleNpc
    };

    private static EntitySnapshot MakeHelper() => new(
        ObjectId: HelperEntityId,
        DataId: OidHelper,
        Category: CombatEntityCategory.Friendly,
        PositionYalms: new Vector3(100f, 0f, 100f),
        HitboxRadiusYalms: 1f,
        FacingRadians: 0f,
        IsMoving: false,
        IsCasting: false,
        CastActionId: null,
        CastRemainingMs: null,
        IsTargetable: false,
        IsHostile: false,
        IsDead: false,
        InCombat: true,
        CurrentHp: 1u,
        MaxHp: 1u,
        CurrentMp: 0u,
        MaxMp: 0u,
        CurrentTargetObjectId: null)
    {
        ObjectKind = EntityObjectKind.BattleNpc
    };

    private static float Step(
        EncounterModule module,
        EncounterWorldTracker tracker,
        EncounterMechanicSink sink,
        long nowMs,
        ref ulong frameIdx,
        Vector2 playerXZ,
        Vector2 allyXZ,
        EntitySnapshot[] entities,
        CombatEvent[] events)
    {
        var frame = new CombatFrame
        {
            Header = new CombatFrameHeader(nowMs, TerritoryE8N, frameIdx++),
            Player = new PlayerSnapshot(
                ObjectId: SelfPlayerId,
                JobId: JobId.Paladin,
                Level: 100,
                PositionYalms: new Vector3(playerXZ.X, 0f, playerXZ.Y),
                FacingRadians: 0f,
                CurrentHp: 150_000u,
                MaxHp: 150_000u,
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
            },
            Entities = entities,
            Party = new PartyMemberSnapshot[]
            {
                new(0, SelfPlayerId, JobId.Paladin, 100, 150_000u, 150_000u, 10_000u, 10_000u, false)
                {
                    Role = JobRole.Tank,
                    PositionYalms = new Vector3(playerXZ.X, 0f, playerXZ.Y)
                },
                new(1, Ally1Id, JobId.BlackMage, 100, 120_000u, 120_000u, 10_000u, 10_000u, false)
                {
                    Role = JobRole.MagicDps,
                    PositionYalms = new Vector3(allyXZ.X, 0f, allyXZ.Y)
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
    public void OwnedIds_IncludeAllVerifiedE8N_ManualMitigation_AndExcludeSavageAndAutoSensed()
    {
        var loaded = LoadScript(out var tempDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            ulong frameIdx = 1UL;

            Step(module, tracker, sink, 1_000L, ref frameIdx, new Vector2(100f, 106f), new Vector2(108f, 100f),
                new EntitySnapshot[] { MakeBoss(new Vector2(100f, 100f)) }, Array.Empty<CombatEvent>());

            var bounds = module.CurrentBounds.ToArenaBounds();
            Assert.Equal(ArenaBoundsKind.Circle, bounds.Kind);
            Assert.Equal(new Vector2(100f, 100f), bounds.Center);
            Assert.Equal(20f, bounds.Param1, 2);

            uint[] expectedActions =
            [
                AidAbsoluteZero, AidHeavenlyStrike, AidPathOfLightShell, AidDoubleSlap,
                AidBitingFrost, AidDrivingFrost, AidDiamondFrost, AidAxeKick, AidScytheKick,
                AidLightRampant, AidAkhMornShatter, AidHolyProximity, AidStoneskin,
                AidReflectedBitingFrost, AidReflectedDrivingFrost, AidReflectedAxeKick,
                AidFrigidWater, AidFrigidEruption, AidIcicleImpact, AidPathOfLightHit,
                AidEndlessIceAge, AidFreezeFloor, 19924u, 20302u, 20303u, 20424u, 20425u
            ];
            for (var i = 0; i < expectedActions.Length; i++)
                Assert.True(ContainsId(sink.EngineOwnedActionIds, expectedActions[i]), $"Missing owned ActionId {expectedActions[i]}");

            // Clean Omen actions intentionally left to AutoHazardSensor.
            Assert.False(ContainsId(sink.EngineOwnedActionIds, AidTwinStillnessAuto));
            Assert.False(ContainsId(sink.EngineOwnedActionIds, AidHolyAuto));
            Assert.False(ContainsId(sink.EngineOwnedActionIds, AidMirrorAuto));
            Assert.False(ContainsId(sink.EngineOwnedActionIds, AidReflectedScytheAuto));

            // All 5 headmarkers and both tethers must be registered.
            uint[] expectedIcons = [IconPathOfLight, IconFrigidWater, IconDiamondFrostOther, IconDiamondFrostSecond, IconRedressBoss];
            for (var i = 0; i < expectedIcons.Length; i++)
                Assert.True(ContainsId(sink.EngineOwnedHeadmarkerIds, expectedIcons[i]), $"Missing owned HeadmarkerId {expectedIcons[i]}");
            Assert.True(ContainsId(sink.EngineOwnedTetherIds, TetherAether));
            Assert.True(ContainsId(sink.EngineOwnedTetherIds, TetherGaia));

            // Strictly zero E8S Savage ID contamination.
            uint[] savageIds = [19940u, 19941u, 19942u, 19943u, 19946u, 19947u, 19954u, 19956u, 19957u, 19958u, 19960u, 19963u, 19970u, 19974u, 19982u, 19983u, 19988u, 19989u, 19990u];
            for (var i = 0; i < savageIds.Length; i++)
                Assert.False(ContainsId(sink.EngineOwnedActionIds, savageIds[i]), $"E8S ID {savageIds[i]} leaked into E8N script");
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void PathOfLight_Icon23_CoversSixSecondWindow_AndClearsOnAnonymousHelper19979()
    {
        var loaded = LoadScript(out var tempDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            ulong frameIdx = 1UL;
            ulong seq = 1UL;
            var bossPos = new Vector2(100f, 100f);
            var allyPos = new Vector2(110f, 100f);

            Step(module, tracker, sink, 320_000L, ref frameIdx, new Vector2(100f, 108f), allyPos,
                new EntitySnapshot[] { MakeBoss(bossPos), MakeHelper() }, Array.Empty<CombatEvent>());

            Step(module, tracker, sink, 325_190L, ref frameIdx, new Vector2(100f, 108f), allyPos,
                new EntitySnapshot[] { MakeBoss(bossPos), MakeHelper() },
                [
                    new CombatEvent(CombatEventKind.Headmarker, BossEntityId, IconPathOfLight, 325_190L, 0, seq++, TargetObjectId: Ally1Id)
                ]);

            // At +5.90s (would have expired under default 5.0s!), cone bait must still be active.
            var now = Step(module, tracker, sink, 331_090L, ref frameIdx, new Vector2(100f, 108f), allyPos,
                new EntitySnapshot[] { MakeBoss(bossPos), MakeHelper() }, Array.Empty<CombatEvent>());
            Assert.Equal(1, sink.Hazards.Length);
            Assert.Equal(HazardKind.Cone, sink.Hazards[0].Kind);
            Assert.Equal(40f, sink.Hazards[0].Param1, 2);
            Assert.Equal(AidPathOfLightHit, sink.HazardMeta[0].ActionId);
            Assert.True(sink.Hazards[0].EndSec - now <= 0.5f);

            // Anonymous helper (2000015 / non-boss entity) casting 19979 clears the bait cleanly.
            Step(module, tracker, sink, 331_150L, ref frameIdx, new Vector2(100f, 108f), allyPos,
                new EntitySnapshot[] { MakeBoss(bossPos), MakeHelper() },
                [
                    new CombatEvent(CombatEventKind.ActionEffect, HelperEntityId, AidPathOfLightHit, 331_150L, 0, seq++, TargetObjectId: Ally1Id)
                ]);
            Assert.Equal(0, sink.Hazards.Length);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void FrigidWaterSpread_AndHeavenlyStrikeKnockback_WorkAndClearCleanly()
    {
        var loaded = LoadScript(out var tempDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            ulong frameIdx = 1UL;
            ulong seq = 1UL;
            var bossPos = new Vector2(100f, 100f);

            Step(module, tracker, sink, 90_000L, ref frameIdx, new Vector2(100f, 106f), new Vector2(110f, 100f),
                new EntitySnapshot[] { MakeBoss(bossPos) }, Array.Empty<CombatEvent>());

            // HM 87 on Ally1 stays active past 5.2s (observed delta 5.13s, duration raised to 5.5s).
            Step(module, tracker, sink, 95_680L, ref frameIdx, new Vector2(100f, 106f), new Vector2(110f, 100f),
                new EntitySnapshot[] { MakeBoss(bossPos) },
                [
                    new CombatEvent(CombatEventKind.Headmarker, BossEntityId, IconFrigidWater, 95_680L, 0, seq++, TargetObjectId: Ally1Id)
                ]);
            Step(module, tracker, sink, 100_980L, ref frameIdx, new Vector2(100f, 106f), new Vector2(110f, 100f),
                new EntitySnapshot[] { MakeBoss(bossPos) }, Array.Empty<CombatEvent>());
            Assert.Equal(1, sink.Hazards.Length);
            Assert.Equal(HazardKind.Circle, sink.Hazards[0].Kind);
            Assert.Equal(15f, sink.Hazards[0].Param1, 2);
            Assert.Equal(AidFrigidWater, sink.HazardMeta[0].ActionId);

            Step(module, tracker, sink, 101_020L, ref frameIdx, new Vector2(100f, 106f), new Vector2(110f, 100f),
                new EntitySnapshot[] { MakeBoss(bossPos) },
                [
                    new CombatEvent(CombatEventKind.ActionEffect, BossEntityId, AidFrigidWater, 101_020L, 0, seq++, TargetObjectId: Ally1Id)
                ]);
            Assert.Equal(0, sink.Hazards.Length);

            // Heavenly Strike 19928 radial 12y knockback.
            Step(module, tracker, sink, 115_800L, ref frameIdx, new Vector2(100f, 106f), new Vector2(110f, 100f),
                new EntitySnapshot[] { MakeBoss(bossPos, isCasting: true, castActionId: AidHeavenlyStrike, castRemainingMs: 5_000L) },
                [
                    new CombatEvent(CombatEventKind.CastStarted, BossEntityId, AidHeavenlyStrike, 115_800L, 0, seq++, TargetObjectId: BossEntityId)
                ]);
            Assert.Equal(1, sink.Knockbacks.Length);
            Assert.Equal(AidHeavenlyStrike, sink.Knockbacks[0].ActionId);
            Assert.Equal(12f, sink.Knockbacks[0].DistanceYalms, 2);
            Assert.True(sink.Knockbacks[0].IsRadial);

            Step(module, tracker, sink, 120_800L, ref frameIdx, new Vector2(100f, 106f), new Vector2(110f, 100f),
                new EntitySnapshot[] { MakeBoss(bossPos) },
                [
                    new CombatEvent(CombatEventKind.CastFinished, BossEntityId, AidHeavenlyStrike, 120_800L, 0, seq++, TargetObjectId: BossEntityId)
                ]);
            Assert.Equal(0, sink.Knockbacks.Length);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void ExplicitCastDurations_Hints_AndResetRun_MatchLumina()
    {
        var loaded = LoadScript(out var tempDir);
        try
        {
            var module = Assert.IsAssignableFrom<EcsEncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            ulong frameIdx = 1UL;
            ulong seq = 1UL;
            var bossPos = new Vector2(100f, 100f);

            var actions = module.Blueprint.Actions;
            AssertActionDuration(actions, AidHolyProximity, 15f, 8.0f);
            AssertActionDuration(actions, AidAxeKick, 16f, 5.0f);
            AssertActionDuration(actions, AidReflectedAxeKick, 16f, 5.0f);
            AssertActionDuration(actions, AidBitingFrost, 30f, 5.0f);
            AssertActionDuration(actions, AidReflectedBitingFrost, 30f, 5.0f);
            AssertActionDuration(actions, AidFrigidEruption, 5f, 2.0f);
            AssertActionDuration(actions, AidIcicleImpact, 10f, 8.0f);
            AssertActionDuration(actions, AidDrivingFrost, 40f, 5.0f);
            AssertActionDuration(actions, AidReflectedDrivingFrost, 40f, 5.0f);
            AssertActionDuration(actions, AidScytheKick, 20f, 5.0f);

            Step(module, tracker, sink, 50_000L, ref frameIdx, new Vector2(100f, 106f), new Vector2(110f, 100f),
                new EntitySnapshot[] { MakeBoss(bossPos) }, Array.Empty<CombatEvent>());

            Step(module, tracker, sink, 53_190L, ref frameIdx, new Vector2(100f, 106f), new Vector2(110f, 100f),
                new EntitySnapshot[] { MakeBoss(bossPos, isCasting: true, castActionId: AidFreezeFloor, castRemainingMs: 5_000L) },
                [
                    new CombatEvent(CombatEventKind.CastStarted, BossEntityId, AidFreezeFloor, 53_190L, 0, seq++, TargetObjectId: BossEntityId)
                ]);
            Assert.NotNull(sink.NextRaidwideInSec);
            Assert.True(float.IsFinite(sink.NextRaidwideInSec.Value));
            Assert.Contains(AidFreezeFloor, sink.KnownRaidwideActionIds.ToArray());

            Step(module, tracker, sink, 61_210L, ref frameIdx, new Vector2(100f, 106f), new Vector2(110f, 100f),
                new EntitySnapshot[] { MakeBoss(bossPos, isCasting: true, castActionId: AidBitingFrost, castRemainingMs: 5_000L) },
                [
                    new CombatEvent(CombatEventKind.CastStarted, BossEntityId, AidBitingFrost, 61_210L, 0, seq++, TargetObjectId: BossEntityId)
                ]);
            Assert.Equal(1, sink.Hazards.Length);
            Assert.Equal(HazardKind.Cone, sink.Hazards[0].Kind);
            Assert.Equal(AidBitingFrost, sink.HazardMeta[0].ActionId);

            module.ResetRun();
            Step(module, tracker, sink, 61_300L, ref frameIdx, new Vector2(100f, 106f), new Vector2(110f, 100f),
                new EntitySnapshot[] { MakeBoss(bossPos) }, Array.Empty<CombatEvent>());
            Assert.Equal(0, sink.Hazards.Length);
            Assert.Equal(0, sink.Knockbacks.Length);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    private static void AssertActionDuration(IReadOnlyList<ActionFact> actions, uint actionId, float expectedParam1, float expectedDurationSec)
    {
        for (var i = 0; i < actions.Count; i++)
        {
            if (actions[i].ActionId != actionId)
                continue;
            Assert.Equal(expectedParam1, actions[i].Param1, 2);
            Assert.Equal(expectedDurationSec, actions[i].DefaultDurationSec, 2);
            return;
        }
        Assert.Fail($"ActionId {actionId} missing from blueprint.");
    }
}
