using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Mechanics;

/// <summary>
/// Regression and behavior tests for Emanation Normal (t02lakshmi, Territory 719).
/// Covers verified ArenaBounds Circle(0,0,20f), three-bucket ownership (incl. CT=1 shells and Raidwide 9373u),
/// strict isolation from Ex2 Lakshmi (T720) exclusive IDs, Inner Demons Gaze + 4.0s Circle (9613u),
/// Pall of Light Stack (9361u, 5.0s, 7y -> 5.6f), Divine Denial knockback (9349u, 6.5y),
/// Voidzone tracking (2008940u), TankBuster/Raidwide hints, and ResetRun cleanup.
/// </summary>
public sealed class T02LakshmiMechanicsTests
{
    private const uint TerritoryT02 = 719u;
    private const uint OidBoss = 0x1E20u;
    private const uint OidAddKshatriya = 0x1E22u;
    private const uint OidCrossVoidzone = 2008940u;

    private const uint AidStotramA = 9347u;
    private const uint AidDivineDenialKb = 9349u;
    private const uint AidPallOfLightStack = 9361u;
    private const uint AidPullOfLightA = 9362u;
    private const uint AidPullOfLightB = 9363u;
    private const uint AidStotramSlow = 9373u;
    private const uint AidStotramB = 9374u;
    private const uint AidJagannath = 9026u;
    private const uint AidTailSlap = 9612u;
    private const uint AidInnerDemons = 9613u;

    // Ex2 Lakshmi (T720) exclusive blacklist IDs.
    private const uint AidEx2DivineDenial = 8521u;
    private const uint AidEx2PallOfLight = 8540u;
    private const uint AidEx2PullOfLight = 8542u;

    private const ulong LocalPlayerId = 0x10000001UL;
    private const ulong AllyId = 0x10000002UL;
    private const ulong BossEntityId = 0x40000100UL;
    private const ulong AddEntityId = 0x40000201UL;
    private const ulong VoidzoneEntityId = 0x40000301UL;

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
        tempCacheDir = Path.Combine(Path.GetTempPath(), $"ae4_t02l_test_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempCacheDir);
        var scriptPath = Path.Combine(
            FindRepoRoot(), "data", "packs", "_official", "duties", "t02lakshmi", "scripts", "T02lakshmiEncounterScript.cs");
        var loaded = new EncounterScriptCompiler().CompileFromFiles([scriptPath], tempCacheDir);
        Assert.True(loaded.Succeeded, $"t02lakshmi script compile failed: {loaded.ErrorSummary}");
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
        JobId: JobId.WhiteMage,
        Level: 67,
        PositionYalms: new Vector3(posXZ.X, 0f, posXZ.Y),
        FacingRadians: 0f,
        CurrentHp: 40_000u,
        MaxHp: 40_000u,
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
        Role = JobRole.Healer
    };

    private static EntitySnapshot MakeNpc(
        ulong objectId,
        uint dataId,
        Vector3 pos,
        CombatEntityCategory category = CombatEntityCategory.Hostile,
        bool isTargetable = true,
        bool isHostile = true,
        float hitboxRadius = 2.5f,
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
        ObjectKind = EntityObjectKind.BattleNpc,
        CastLocation = castLocation,
        CastTotalMs = isCasting ? castTotalMs : null
    };

    private static float Step(
        EncounterModule module,
        EncounterWorldTracker tracker,
        EncounterMechanicSink sink,
        long nowMs,
        ref ulong frameIdx,
        Vector2 playerXZ,
        EntitySnapshot[] entities,
        CombatEvent[] events,
        Vector2? allyPosXZ = null)
    {
        var allyPos = allyPosXZ ?? new Vector2(6f, 0f);
        var frame = new CombatFrame
        {
            Header = new CombatFrameHeader(nowMs, TerritoryT02, frameIdx++),
            Player = MakePlayer(playerXZ),
            Entities = entities,
            Party = new PartyMemberSnapshot[]
            {
                new(0, LocalPlayerId, JobId.WhiteMage, 67, 40_000u, 40_000u, 10_000u, 10_000u, false)
                {
                    Role = JobRole.Healer,
                    PositionYalms = new Vector3(playerXZ.X, 0f, playerXZ.Y)
                },
                new(1, AllyId, JobId.Paladin, 67, 65_000u, 65_000u, 10_000u, 10_000u, false)
                {
                    Role = JobRole.Tank,
                    PositionYalms = new Vector3(allyPos.X, 0f, allyPos.Y)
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
    public void RegisterOwnedIds_CoversT02BucketsAndExcludesEx2()
    {
        using var loaded = LoadT02Script(out var tempDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            var frameIdx = 1UL;

            Step(module, tracker, sink, 1_000L, ref frameIdx, new Vector2(0f, 8f),
                [MakeNpc(BossEntityId, OidBoss, Vector3.Zero, hitboxRadius: 4f)], []);

            Assert.Equal(ArenaBoundsKind.Circle, sink.ArenaBounds.Kind);
            Assert.Equal(Vector2.Zero, sink.ArenaBounds.Center);
            Assert.Equal(20f, sink.ArenaBounds.Param1);

            var owned = sink.EngineOwnedActionIds.ToArray();

            Assert.Contains(AidStotramA, owned);
            Assert.Contains(AidDivineDenialKb, owned);
            Assert.Contains(AidPallOfLightStack, owned);
            Assert.Contains(AidPullOfLightA, owned);
            Assert.Contains(AidPullOfLightB, owned);
            Assert.Contains(AidStotramSlow, owned);
            Assert.Contains(AidStotramB, owned);
            Assert.Contains(AidJagannath, owned);
            Assert.Contains(AidTailSlap, owned);
            Assert.Contains(AidInnerDemons, owned);
            Assert.Contains(9345u, owned);
            Assert.Contains(9348u, owned);
            Assert.Contains(9350u, owned);
            Assert.Contains(9351u, owned);
            Assert.Contains(9352u, owned);

            Assert.Equal(0, sink.EngineOwnedHeadmarkerIds.Length);
            Assert.Equal(0, sink.EngineOwnedTetherIds.Length);

            // Ex2 Lakshmi exclusive IDs must never appear.
            Assert.DoesNotContain(AidEx2DivineDenial, owned);
            Assert.DoesNotContain(AidEx2PallOfLight, owned);
            Assert.DoesNotContain(AidEx2PullOfLight, owned);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void InnerDemons_EmitsBothGazeAndCircle7_AndClearsOnCastFinished()
    {
        using var loaded = LoadT02Script(out var tempDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            var frameIdx = 1UL;

            var entities = new EntitySnapshot[]
            {
                MakeNpc(AddEntityId, OidAddKshatriya, new Vector3(0f, 0f, -5f), hitboxRadius: 1.5f,
                    isCasting: true, castActionId: AidInnerDemons, castRemainingMs: 4_000L, castTotalMs: 4_000L,
                    castLocation: new Vector3(0f, 0f, -5f))
            };
            var nowSec = Step(module, tracker, sink, 10_000L, ref frameIdx, new Vector2(0f, 8f), entities,
                [new CombatEvent(CombatEventKind.CastStarted, AddEntityId, AidInnerDemons, 10_000L, 3, 1UL)]);

            Assert.Equal(1, sink.Gazes.Length);
            Assert.Equal(0, sink.Gazes[0].ExtraParam);
            Assert.True(sink.Hazards.Length >= 1);
            var foundCircle = false;
            for (var i = 0; i < sink.Hazards.Length; i++)
            {
                if (sink.HazardMeta[i].ActionId == AidInnerDemons && sink.Hazards[i].Kind == HazardKind.Circle)
                {
                    Assert.Equal(7f, sink.Hazards[i].Param1);
                    Assert.InRange(sink.Hazards[i].EndSec - nowSec, 3.8f, 4.2f);
                    foundCircle = true;
                }
            }
            Assert.True(foundCircle);

            Step(module, tracker, sink, 14_500L, ref frameIdx, new Vector2(0f, 8f),
                [MakeNpc(AddEntityId, OidAddKshatriya, new Vector3(0f, 0f, -5f), hitboxRadius: 1.5f)],
                [new CombatEvent(CombatEventKind.CastFinished, AddEntityId, AidInnerDemons, 14_000L, 3, 2UL)]);
            // Gaze retains PostCastGraceSec (0.25s) anchored at CastFinished frame time before Update clears it.
            Step(module, tracker, sink, 14_900L, ref frameIdx, new Vector2(0f, 8f),
                [MakeNpc(AddEntityId, OidAddKshatriya, new Vector3(0f, 0f, -5f), hitboxRadius: 1.5f)], []);
            Assert.Equal(0, sink.Gazes.Length);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void PallOfLightStack_DivineDenialKnockback_AndVoidzone_WorkAndReset()
    {
        using var loaded = LoadT02Script(out var tempDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            var frameIdx = 1UL;

            var entities = new EntitySnapshot[]
            {
                MakeNpc(BossEntityId, OidBoss, Vector3.Zero, hitboxRadius: 4f,
                    isCasting: true, castActionId: AidPallOfLightStack, castRemainingMs: 5_000L, castTotalMs: 5_000L)
            };

            // Stack 9361u (7y * 0.8 = 5.6f, 5.0s; clears on ActionEffect).
            Step(module, tracker, sink, 10_000L, ref frameIdx, new Vector2(0f, 8f), entities,
                [new CombatEvent(CombatEventKind.CastStarted, BossEntityId, AidPallOfLightStack, 10_000L, 3, 1UL, TargetObjectId: AllyId)]);
            Assert.True(sink.HasGoal);
            Assert.InRange(sink.Goal.MaxRangeYalms, 5.5f, 5.7f);

            Step(module, tracker, sink, 15_000L, ref frameIdx, new Vector2(0f, 8f),
                [MakeNpc(BossEntityId, OidBoss, Vector3.Zero, hitboxRadius: 4f)],
                [new CombatEvent(CombatEventKind.ActionEffect, BossEntityId, AidPallOfLightStack, 15_000L, 3, 2UL, TargetObjectId: AllyId)]);
            Assert.False(sink.HasGoal);

            // Divine Denial knockback (9349u, 6.5y radial) + persistent voidzone (2008940u).
            Step(module, tracker, sink, 20_000L, ref frameIdx, new Vector2(0f, 8f),
                [
                    MakeNpc(BossEntityId, OidBoss, Vector3.Zero, hitboxRadius: 4f,
                        isCasting: true, castActionId: AidDivineDenialKb, castRemainingMs: 8_000L, castTotalMs: 8_000L),
                    MakeNpc(VoidzoneEntityId, OidCrossVoidzone, new Vector3(10f, 0f, 10f), CombatEntityCategory.Friendly, isTargetable: false, isHostile: false)
                ],
                [new CombatEvent(CombatEventKind.CastStarted, BossEntityId, AidDivineDenialKb, 20_000L, 3, 3UL)]);
            Assert.Equal(1, sink.Knockbacks.Length);
            Assert.Equal(6.5f, sink.Knockbacks[0].DistanceYalms);
            Assert.Equal(1, sink.Hazards.Length);
            Assert.Equal(HazardKind.Circle, sink.Hazards[0].Kind);
            Assert.Equal(10f, sink.Hazards[0].Param1);

            module.ResetRun();
            tracker.Reset();
            Step(module, tracker, sink, 20_500L, ref frameIdx, new Vector2(0f, 8f),
                [MakeNpc(BossEntityId, OidBoss, Vector3.Zero, hitboxRadius: 4f)], []);
            Assert.Equal(0, sink.Knockbacks.Length);
            Assert.Equal(0, sink.Hazards.Length);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void Hints_FireForStotramSlow9373AndPullOfLight()
    {
        using var loaded = LoadT02Script(out var tempDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            var frameIdx = 1UL;

            Step(module, tracker, sink, 10_000L, ref frameIdx, new Vector2(0f, 8f),
                [MakeNpc(BossEntityId, OidBoss, Vector3.Zero, hitboxRadius: 4f,
                    isCasting: true, castActionId: AidStotramSlow, castRemainingMs: 5_000L, castTotalMs: 5_000L)],
                [new CombatEvent(CombatEventKind.CastStarted, BossEntityId, AidStotramSlow, 10_000L, 3, 1UL)]);
            Assert.NotNull(sink.NextRaidwideInSec);
            Assert.True(float.IsFinite(sink.NextRaidwideInSec.Value));
            Assert.Contains(AidStotramSlow, sink.KnownRaidwideActionIds.ToArray());

            Step(module, tracker, sink, 20_000L, ref frameIdx, new Vector2(0f, 8f),
                [MakeNpc(BossEntityId, OidBoss, Vector3.Zero, hitboxRadius: 4f,
                    isCasting: true, castActionId: AidPullOfLightA, castRemainingMs: 5_000L, castTotalMs: 5_000L)],
                [
                    new CombatEvent(CombatEventKind.CastFinished, BossEntityId, AidStotramSlow, 15_000L, 3, 2UL),
                    new CombatEvent(CombatEventKind.CastStarted, BossEntityId, AidPullOfLightA, 20_000L, 3, 3UL, TargetObjectId: AllyId)
                ]);
            Assert.NotNull(sink.NextTankBusterInSec);
            Assert.True(float.IsFinite(sink.NextTankBusterInSec.Value));
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }
}
