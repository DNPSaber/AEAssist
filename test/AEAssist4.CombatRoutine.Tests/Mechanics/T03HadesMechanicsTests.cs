using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Mechanics;

/// <summary>
/// Regression and behavior tests for The Dying Gasp Normal (t03hades, Territory 847).
/// Covers three-bucket ownership, explicit Lumina cast durations (incl. Echo of the Lost 7.0s, Shadow Spread 3.0s),
/// Wail of the Lost radial knockback (16743, 15y), Voice of the Underworld / Ravenous Assault tankbusters (16751/16728),
/// Ancient Water stack (17812), Nether Blast tether (16755/TH 17), Dark Erosion resolve hint (16759->16761),
/// and strict EX3 Hades isolation.
/// </summary>
public sealed class T03HadesMechanicsTests
{
    private const uint TerritoryHadesNormal = 847u;
    private const uint OidBoss = 0x2949u;

    private const uint AidBadFaithA = 16715u;
    private const uint AidBadFaithB = 16716u;
    private const uint AidBrokenFaith = 16718u;
    private const uint AidDarkEruptionCircle = 16722u;
    private const uint AidDarkEruptionSpread = 16723u;
    private const uint AidShadowSpreadA = 16726u;
    private const uint AidShadowSpreadB = 16727u;
    private const uint AidRavenousAssault = 16728u;
    private const uint AidCauldronOfDarkness = 16730u;
    private const uint AidShadowStream = 16732u;
    private const uint AidShadowSpreadOmen = 16734u;
    private const uint AidDualStrike = 16738u;
    private const uint AidEchoOfTheLostA = 16739u;
    private const uint AidEchoOfTheLostB = 16740u;
    private const uint AidWailOfTheLostLeft = 16741u;
    private const uint AidWailOfTheLostOmen = 16742u;
    private const uint AidWailOfTheLostKb = 16743u;
    private const uint AidCaptivity = 16745u;
    private const uint AidChorusOfTheLost = 16748u;
    private const uint AidVoiceOfUnderworld = 16751u;
    private const uint AidPolyominoidSigmaB = 16753u;
    private const uint AidPolyominoidSigmaA = 16754u;
    private const uint AidNetherBlast = 16755u;
    private const uint AidCaptiveLife = 16757u;
    private const uint AidDarkErosion = 16759u;
    private const uint AidDarkErosionResolve = 16761u;
    private const uint AidTitanomachy = 16768u;
    private const uint AidAncientDarkness = 17811u;
    private const uint AidAncientWater = 17812u;
    private const uint AidAncientAero = 17813u;
    private const uint AidAncientDark = 17815u;

    private const uint IconCaptivity = 120u;
    private const uint IconDarkEruption = 139u;
    private const uint TetherNetherBlast = 17u;

    private const ulong LocalPlayerId = 268541932UL;
    private const ulong TankAllyId = 268541933UL;
    private const ulong BossEntityId = 1073753235UL;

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

    private static EncounterScriptLoadResult LoadHadesScript(out string tempCacheDir)
    {
        tempCacheDir = Path.Combine(Path.GetTempPath(), $"ae4_t03hades_test_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempCacheDir);
        var scriptPath = Path.Combine(
            FindRepoRoot(), "data", "packs", "_official", "duties", "t03hades", "scripts", "T03hadesEncounterScript.cs");
        var compiler = new EncounterScriptCompiler();
        var loaded = compiler.CompileFromFiles([scriptPath], tempCacheDir);
        Assert.True(loaded.Succeeded, $"t03hades script compile failed: {loaded.ErrorSummary}");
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
        Vector3? castLocation = null) => new(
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
        CurrentTargetObjectId: null)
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
            Header = new CombatFrameHeader(nowMs, TerritoryHadesNormal, frameIndex++),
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
    public void RegisterOwnedIds_CoversAllThreeBucketsAndExcludesEx3AndAutoSensedOmen()
    {
        using var loaded = LoadHadesScript(out var tempDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            var frameIdx = 1UL;

            var entities = new EntitySnapshot[]
            {
                MakeNpc(BossEntityId, OidBoss, new Vector3(100f, 0f, 100f), CombatEntityCategory.Hostile, isTargetable: true, isHostile: true, hitboxRadius: 6f)
            };
            Step(module, tracker, sink, 1_000L, ref frameIdx, new Vector2(100f, 108f), entities, []);

            Assert.Equal(ArenaBoundsKind.Circle, sink.ArenaBounds.Kind);
            Assert.Equal(new Vector2(100f, 100f), sink.ArenaBounds.Center);
            Assert.Equal(20f, sink.ArenaBounds.Param1);

            var ownedActions = sink.EngineOwnedActionIds.ToArray();
            var ownedIcons = sink.EngineOwnedHeadmarkerIds.ToArray();
            var ownedTethers = sink.EngineOwnedTetherIds.ToArray();

            uint[] expectedActions =
            [
                AidBadFaithA, AidBadFaithB, AidBrokenFaith, AidDarkEruptionCircle, AidDarkEruptionSpread,
                AidShadowSpreadA, AidShadowSpreadB, AidRavenousAssault, AidCauldronOfDarkness, AidShadowStream,
                AidDualStrike, AidEchoOfTheLostA, AidEchoOfTheLostB, AidWailOfTheLostLeft, AidWailOfTheLostKb,
                AidCaptivity, AidChorusOfTheLost, AidVoiceOfUnderworld, AidPolyominoidSigmaB, AidPolyominoidSigmaA,
                AidNetherBlast, AidCaptiveLife, AidDarkErosion, AidTitanomachy,
                AidAncientDarkness, AidAncientWater, AidAncientAero, AidAncientDark,
                16713u, 16714u, 16717u, 16719u, 16720u, 16721u, 16724u, 16725u, 16729u,
                16733u, 16737u, 16744u, 16750u, 16752u, 16758u, 16760u, 17814u
            ];
            foreach (var aid in expectedActions)
                Assert.Contains(aid, ownedActions);

            // Clean Omen actions and resolve-only ID remain outside OwnedActionIds.
            Assert.DoesNotContain(AidShadowSpreadOmen, ownedActions);
            Assert.DoesNotContain(AidWailOfTheLostOmen, ownedActions);
            Assert.DoesNotContain(AidDarkErosionResolve, ownedActions);

            // EX3 Hades IDs and tethers must never leak into T03 normal.
            uint[] ex3Only =
            [
                18342u, 18346u, 18349u, 18350u, 18351u, 18352u, 18359u, 18360u, 18362u, 18363u, 18364u,
                18370u, 18371u, 18373u, 18375u, 18385u, 18387u, 18391u, 18401u, 18404u, 18410u, 18412u, 18413u, 18422u, 18760u
            ];
            foreach (var aid in ex3Only)
                Assert.DoesNotContain(aid, ownedActions);

            Assert.Contains(IconCaptivity, ownedIcons);
            Assert.Contains(IconDarkEruption, ownedIcons);
            Assert.Contains(TetherNetherBlast, ownedTethers);
            Assert.DoesNotContain(96u, ownedTethers);
            Assert.DoesNotContain(97u, ownedTethers);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void SimpleAoeDurations_UseExplicitLuminaValuesAndClearOnCastFinished()
    {
        using var loaded = LoadHadesScript(out var tempDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            var frameIdx = 1UL;
            var center = new Vector3(100f, 0f, 100f);

            // Echo of the Lost (16739, 7.0s, Cone 100/0.785, Omen=0) must NOT truncate to 4.0s.
            var echoEntities = new EntitySnapshot[]
            {
                MakeNpc(BossEntityId, OidBoss, center, CombatEntityCategory.Hostile, isTargetable: true, isHostile: true, hitboxRadius: 6f,
                    isCasting: true, castActionId: AidEchoOfTheLostA, castRemainingMs: 6_700L, castTotalMs: 6_700L, castLocation: center)
            };
            var echoNow = Step(module, tracker, sink, 10_000L, ref frameIdx, new Vector2(100f, 110f), echoEntities,
                [new CombatEvent(CombatEventKind.CastStarted, BossEntityId, AidEchoOfTheLostA, 10_000L, 3, 1UL)]);

            Assert.Equal(1, sink.Hazards.Length);
            Assert.Equal(HazardKind.Cone, sink.Hazards[0].Kind);
            Assert.Equal(100f, sink.Hazards[0].Param1);
            Assert.Equal(0.785f, sink.Hazards[0].Param2, precision: 3);
            Assert.Equal(AidEchoOfTheLostA, sink.HazardMeta[0].ActionId);
            Assert.True(sink.Hazards[0].EndSec - echoNow >= 6.5f);
            Assert.True(sink.Hazards[0].StartSec >= sink.Hazards[0].EndSec - 0.4f);

            Step(module, tracker, sink, 17_000L, ref frameIdx, new Vector2(100f, 110f), echoEntities,
                [new CombatEvent(CombatEventKind.CastFinished, BossEntityId, AidEchoOfTheLostA, 17_000L, 3, 2UL)]);
            Assert.Equal(0, sink.Hazards.Length);

            // Shadow Spread (16726, 3.0s, Cone 40/0.262) and Shadow Stream (16732, 5.0s, Rect 100x8).
            module.ResetRun();
            tracker.Reset();
            var comboEntities = new EntitySnapshot[]
            {
                MakeNpc(BossEntityId, OidBoss, center, CombatEntityCategory.Hostile, isTargetable: true, isHostile: true, hitboxRadius: 6f)
            };
            var comboNow = Step(module, tracker, sink, 20_000L, ref frameIdx, new Vector2(100f, 110f), comboEntities,
            [
                new CombatEvent(CombatEventKind.CastStarted, BossEntityId, AidShadowSpreadA, 20_000L, 3, 3UL),
                new CombatEvent(CombatEventKind.CastStarted, BossEntityId, AidShadowStream, 20_000L, 3, 4UL)
            ]);

            Assert.Equal(2, sink.Hazards.Length);
            var seenSpread = false;
            var seenStream = false;
            for (var i = 0; i < sink.Hazards.Length; i++)
            {
                var aid = sink.HazardMeta[i].ActionId;
                Assert.True(sink.Hazards[i].StartSec >= sink.Hazards[i].EndSec - 0.4f);
                if (aid == AidShadowSpreadA)
                {
                    seenSpread = true;
                    Assert.Equal(HazardKind.Cone, sink.Hazards[i].Kind);
                    Assert.True(sink.Hazards[i].EndSec - comboNow <= 3.1f);
                }
                else if (aid == AidShadowStream)
                {
                    seenStream = true;
                    Assert.Equal(HazardKind.Rect, sink.Hazards[i].Kind);
                    Assert.Equal(100f, sink.Hazards[i].Param1);
                    Assert.Equal(8f, sink.Hazards[i].Param2);
                    Assert.True(sink.Hazards[i].EndSec - comboNow >= 4.9f);
                }
            }
            Assert.True(seenSpread && seenStream);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void WailOfTheLostKnockback_AndTankBusters_EmitAndClearCleanly()
    {
        using var loaded = LoadHadesScript(out var tempDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            var frameIdx = 1UL;
            var center = new Vector3(100f, 0f, 100f);
            var tankPos = new Vector3(100f, 0f, 92f);
            var playerPos = new Vector2(106f, 108f);

            var party = new PartyMemberSnapshot[]
            {
                new(0, LocalPlayerId, JobId.Bard, 80, 110_000u, 110_000u, 10_000u, 10_000u, false) { Role = JobRole.RangedDps, PositionYalms = new Vector3(playerPos.X, 0f, playerPos.Y) },
                new(1, TankAllyId, JobId.Paladin, 80, 145_000u, 145_000u, 10_000u, 10_000u, false) { Role = JobRole.Tank, PositionYalms = tankPos }
            };
            var kbEntities = new EntitySnapshot[]
            {
                MakeNpc(BossEntityId, OidBoss, center, CombatEntityCategory.Hostile, isTargetable: true, isHostile: true, hitboxRadius: 6f,
                    isCasting: true, castActionId: AidWailOfTheLostKb, castRemainingMs: 3_700L, castTotalMs: 3_700L, castLocation: center),
                MakeNpc(TankAllyId, 0u, tankPos, CombatEntityCategory.PartyMember, isTargetable: true)
            };

            Step(module, tracker, sink, 40_000L, ref frameIdx, playerPos, kbEntities,
                [new CombatEvent(CombatEventKind.CastStarted, BossEntityId, AidWailOfTheLostKb, 40_000L, 3, 1UL)],
                party: party);
            Assert.Equal(1, sink.Knockbacks.Length);
            Assert.True(sink.Knockbacks[0].IsRadial);
            Assert.Equal(15f, sink.Knockbacks[0].DistanceYalms);

            var idle = new EntitySnapshot[]
            {
                MakeNpc(BossEntityId, OidBoss, center, CombatEntityCategory.Hostile, isTargetable: true, isHostile: true, hitboxRadius: 6f),
                MakeNpc(TankAllyId, 0u, tankPos, CombatEntityCategory.PartyMember, isTargetable: true)
            };
            Step(module, tracker, sink, 44_000L, ref frameIdx, playerPos, idle,
            [
                new CombatEvent(CombatEventKind.CastFinished, BossEntityId, AidWailOfTheLostKb, 44_000L, 3, 2UL),
                new CombatEvent(CombatEventKind.ActionEffect, BossEntityId, AidWailOfTheLostKb, 44_010L, 3, 3UL)
            ], party: party);
            Assert.Equal(0, sink.Knockbacks.Length);

            // Voice of the Underworld (16751, 4.0s default, Cone 100/0.524, TankBuster).
            module.ResetRun();
            tracker.Reset();
            var tbNow = Step(module, tracker, sink, 60_000L, ref frameIdx, playerPos, idle,
                [new CombatEvent(CombatEventKind.CastStarted, BossEntityId, AidVoiceOfUnderworld, 60_000L, 3, 4UL, TargetObjectId: TankAllyId)],
                party: party);
            Assert.Equal(1, sink.Hazards.Length);
            Assert.Equal(HazardKind.Cone, sink.Hazards[0].Kind);
            Assert.Equal(AidVoiceOfUnderworld, sink.HazardMeta[0].ActionId);
            Assert.True(sink.Hazards[0].EndSec - tbNow <= 4.1f);
            Assert.Contains(TankAllyId, sink.LiveTankBusterTargetIds.ToArray());

            Step(module, tracker, sink, 64_000L, ref frameIdx, playerPos, idle,
                [new CombatEvent(CombatEventKind.CastFinished, BossEntityId, AidVoiceOfUnderworld, 64_000L, 3, 5UL, TargetObjectId: TankAllyId)],
                party: party);
            Assert.Equal(0, sink.Hazards.Length);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void AncientWaterStack_NetherBlastTether_AndDarkErosionResolveHint()
    {
        using var loaded = LoadHadesScript(out var tempDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            var frameIdx = 1UL;
            var center = new Vector3(100f, 0f, 100f);
            var allyPos = new Vector3(108f, 0f, 100f);
            var playerPos = new Vector2(100f, 108f);

            var entities = new EntitySnapshot[]
            {
                MakeNpc(BossEntityId, OidBoss, center, CombatEntityCategory.Hostile, isTargetable: true, isHostile: true, hitboxRadius: 6f),
                MakeNpc(TankAllyId, 0u, allyPos, CombatEntityCategory.PartyMember, isTargetable: true)
            };
            var party = new PartyMemberSnapshot[]
            {
                new(0, LocalPlayerId, JobId.Bard, 80, 110_000u, 110_000u, 10_000u, 10_000u, false) { Role = JobRole.RangedDps, PositionYalms = new Vector3(playerPos.X, 0f, playerPos.Y) },
                new(1, TankAllyId, JobId.Paladin, 80, 145_000u, 145_000u, 10_000u, 10_000u, false) { Role = JobRole.Tank, PositionYalms = allyPos }
            };

            // Ancient Water stack (17812, 6f -> goal radius 4.8f), clears on ActionEffect.
            Step(module, tracker, sink, 80_000L, ref frameIdx, playerPos, entities,
                [new CombatEvent(CombatEventKind.CastStarted, BossEntityId, AidAncientWater, 80_000L, 3, 1UL, TargetObjectId: TankAllyId)],
                party: party);
            Assert.True(sink.HasGoal);
            Assert.Equal(GoalHintKind.StackOnAlly, sink.LastGoalHintKind);
            Assert.Equal(4.8f, sink.Goal.MaxRangeYalms, precision: 3);

            Step(module, tracker, sink, 85_000L, ref frameIdx, playerPos, entities,
                [new CombatEvent(CombatEventKind.ActionEffect, BossEntityId, AidAncientWater, 85_000L, 3, 2UL, TargetObjectId: TankAllyId)],
                party: party);
            Assert.False(sink.HasGoal);

            // Nether Blast tether (TH 17 -> 16755, Circle 6f) clears on TetherBroken.
            module.ResetRun();
            tracker.Reset();
            Step(module, tracker, sink, 90_000L, ref frameIdx, playerPos, entities,
                [new CombatEvent(CombatEventKind.Tether, BossEntityId, TetherNetherBlast, 90_000L, 4, 3UL, TargetObjectId: TankAllyId)],
                party: party);
            Assert.Equal(1, sink.Hazards.Length);
            Assert.Equal(HazardKind.Circle, sink.Hazards[0].Kind);
            Assert.Equal(6f, sink.Hazards[0].Param1);
            Assert.Equal(AidNetherBlast, sink.HazardMeta[0].ActionId);

            Step(module, tracker, sink, 92_000L, ref frameIdx, playerPos, entities,
                [new CombatEvent(CombatEventKind.TetherBroken, BossEntityId, TetherNetherBlast, 92_000L, 4, 4UL, TargetObjectId: TankAllyId)],
                party: party);
            Assert.Equal(0, sink.Hazards.Length);

            // Dark Erosion (16759) links instant resolve ID (16761) into KnownRaidwideActionIds.
            module.ResetRun();
            tracker.Reset();
            Step(module, tracker, sink, 100_000L, ref frameIdx, playerPos, entities,
                [new CombatEvent(CombatEventKind.CastStarted, BossEntityId, AidDarkErosion, 100_000L, 3, 5UL)],
                party: party);
            var known = sink.KnownRaidwideActionIds.ToArray();
            Assert.Contains(AidDarkErosion, known);
            Assert.Contains(AidDarkErosionResolve, known);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }
}
