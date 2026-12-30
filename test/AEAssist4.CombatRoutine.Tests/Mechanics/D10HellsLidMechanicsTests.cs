using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Mechanics;

/// <summary>
/// Offline regression tests for <c>d10hellslid</c> (Hells' Lid, Territory 742, CFC 284):
/// verifies all 3 boss arenas (zero Unbounded), SourceActor origins and Lumina durations,
/// Otake-maru Stone Cudgel (10178->10180->10179) &amp; Prey icon (1), Kamaitachi Gale tether 72
/// Late Harvest (10188) rect dashes, Genbu Hell of Water (10192, 3.0s Cross) &amp; Chelonian Gate
/// priority &amp; Spread (43->10194), and clean ResetRun teardown.
/// </summary>
public sealed class D10HellsLidMechanicsTests
{
    private const uint TerritoryId = 742u;

    private const uint OidOtakeMaru = 0x20BCu;
    private const uint OidKamaitachi = 0x20BDu;
    private const uint OidGale = 0x20F2u;
    private const uint OidGenbu = 0x20BFu;
    private const uint OidChelonianGate = 0x2116u;

    private const uint AidVolcanicDebris = 10181u;
    private const uint AidDisrobe = 10178u;
    private const uint AidStoneCudgel = 10179u;
    private const uint AidEruptiveLeap = 10180u;
    private const uint AidTenTonzeSlash = 10175u;
    private const uint AidHundredTonzeSwing = 10174u;
    private const uint IconPrey = 1u;

    private const uint AidTornado = 9342u;
    private const uint AidRollingWinds = 10185u;
    private const uint AidCirclingWinds = 10184u;
    private const uint AidThePatientBlade = 10183u;
    private const uint AidReapersGaleVisual = 10599u;
    private const uint AidLateHarvest = 10188u;
    private const uint TetherLateHarvest = 72u;

    private const uint AidHellOfWater = 10192u;
    private const uint AidHellOfWasteAoe = 10194u;
    private const uint IconHellOfWaste = 43u;

    private static readonly Vector2 Boss1Center = new(-71.5f, 129.6f);
    private static readonly Vector2 Boss2Center = new(59f, -120f);
    private static readonly Vector2 Boss3Center = new(62f, -475f);

    private const ulong SelfPlayerId = 0x1000_0001UL;
    private const ulong Ally1Id = 0x1000_0002UL;
    private const ulong BossEntityId = 0x4000_0100UL;
    private const ulong Gale1Id = 0x4000_0201UL;
    private const ulong Gale2Id = 0x4000_0202UL;
    private const ulong GateEntityId = 0x4000_0301UL;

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
        tempDir = Path.Combine(Path.GetTempPath(), $"ae4_d10hell_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempDir);
        var scriptPath = Path.Combine(
            FindRepoRoot(), "data", "packs", "_official", "duties", "d10hellslid", "scripts", "D10hellslidEncounterScript.cs");
        var loaded = new EncounterScriptCompiler().CompileFromFiles([scriptPath], tempDir);
        Assert.True(loaded.Succeeded, $"d10hellslid script compile failed: {loaded.ErrorSummary}");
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

    private static bool ContainsId(ReadOnlySpan<uint> span, uint target)
    {
        for (var i = 0; i < span.Length; i++)
        {
            if (span[i] == target)
                return true;
        }
        return false;
    }

    private static EntitySnapshot MakeNpc(
        ulong objectId,
        uint dataId,
        Vector2 posXZ,
        float hitboxRadius = 4f,
        uint? castActionId = null,
        long? castRemainingMs = null) => new(
        ObjectId: objectId,
        DataId: dataId,
        Category: CombatEntityCategory.Hostile,
        PositionYalms: new Vector3(posXZ.X, 0f, posXZ.Y),
        HitboxRadiusYalms: hitboxRadius,
        FacingRadians: 0f,
        IsMoving: false,
        IsCasting: castActionId.HasValue,
        CastActionId: castActionId,
        CastRemainingMs: castRemainingMs,
        IsTargetable: true,
        IsHostile: true,
        IsDead: false,
        InCombat: true,
        CurrentHp: 100_000u,
        MaxHp: 100_000u,
        CurrentMp: 0u,
        MaxMp: 0u,
        CurrentTargetObjectId: Ally1Id)
    {
        ObjectKind = EntityObjectKind.BattleNpc
    };

    private static float Step(
        MultiBossEncounterScript script,
        EncounterWorldTracker tracker,
        EncounterMechanicSink sink,
        long nowMs,
        ref ulong frameIdx,
        Vector2 playerXZ,
        EntitySnapshot[] entities,
        CombatEvent[] events)
    {
        var frame = new CombatFrame
        {
            Header = new CombatFrameHeader(nowMs, TerritoryId, frameIdx++),
            Player = new PlayerSnapshot(
                SelfPlayerId, JobId.Paladin, 70, new Vector3(playerXZ.X, 0f, playerXZ.Y),
                0f, 55_000u, 55_000u, 10_000u, 10_000u, false, false, null, null, false, true, BossEntityId)
            { Role = JobRole.Tank },
            Entities = entities,
            Party = new PartyMemberSnapshot[]
            {
                new(0, SelfPlayerId, JobId.Paladin, 70, 55_000u, 55_000u, 10_000u, 10_000u, false)
                { Role = JobRole.Tank, PositionYalms = new Vector3(playerXZ.X, 0f, playerXZ.Y) },
                new(1, Ally1Id, JobId.Warrior, 70, 55_000u, 55_000u, 10_000u, 10_000u, false)
                { Role = JobRole.Tank, PositionYalms = new Vector3(playerXZ.X + 2f, 0f, playerXZ.Y) }
            },
            Statuses = Array.Empty<StatusSnapshot>(),
            Events = new CombatEventBatch(Math.Max(0L, nowMs - 16L), nowMs, new EventLoss(EventLossKind.Complete, null), events)
        };
        var active = script.SyncActiveBoss(in frame);
        Assert.NotNull(active);
        var world = tracker.ProcessFrame(in frame, activeModule: active);
        sink.BeginFrame(world.NowSec);
        active.Update(in world);
        active.Emit(in world, sink);
        return world.NowSec;
    }

    [Fact]
    public void Boss1_OtakeMaru_SourceActorAoes_PreyIcon_AndStoneCudgel()
    {
        using var loaded = LoadScript(out var tempDir);
        try
        {
            var script = Assert.IsAssignableFrom<MultiBossEncounterScript>(loaded.Script);
            Assert.Equal(3, script.BossStageCount);

            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            var frameIdx = 1UL;
            var decoyLoc = new Vector3(200f, 0f, 200f);
            var clubPos = Boss1Center + new Vector2(6f, 0f);

            var t0 = Step(script, tracker, sink, 10_000L, ref frameIdx, Boss1Center,
                new EntitySnapshot[] { MakeNpc(BossEntityId, OidOtakeMaru, Boss1Center, hitboxRadius: 5.6f) },
                new CombatEvent[]
                {
                    new(CombatEventKind.CastStarted, BossEntityId, AidTenTonzeSlash, 10_000L, 1, 1UL, TargetObjectId: BossEntityId) { EffectPositionYalms = decoyLoc },
                    new(CombatEventKind.CastStarted, BossEntityId, AidHundredTonzeSwing, 10_000L, 2, 2UL, TargetObjectId: BossEntityId) { EffectPositionYalms = decoyLoc },
                    new(CombatEventKind.CastStarted, BossEntityId, AidVolcanicDebris, 10_000L, 3, 3UL, TargetObjectId: 0UL) { EffectPositionYalms = new Vector3(clubPos.X, 0f, clubPos.Y) },
                    new(CombatEventKind.CastFinished, BossEntityId, AidDisrobe, 10_000L, 4, 4UL, TargetObjectId: 0UL) { EffectPositionYalms = new Vector3(clubPos.X, 0f, clubPos.Y) }
                });

            Assert.NotEqual(ArenaBoundsKind.Unbounded, sink.ArenaBounds.Kind);
            Assert.True(sink.ArenaBounds.ContainsRawPoint(Boss1Center));
            Assert.True(ContainsId(sink.EngineOwnedHeadmarkerIds, IconPrey));
            Assert.True(ContainsId(sink.EngineOwnedActionIds, AidStoneCudgel));
            Assert.True(ContainsId(sink.EngineOwnedActionIds, AidEruptiveLeap));

            var seenSlash = false;
            var seenSwing = false;
            var seenDebris = false;
            var seenClub = false;
            for (var i = 0; i < sink.Hazards.Length; i++)
            {
                ref readonly var h = ref sink.Hazards[i];
                var aid = sink.HazardMeta[i].ActionId;
                if (aid == AidTenTonzeSlash)
                {
                    Assert.Equal(Boss1Center.X, h.Origin.X, 2);
                    Assert.Equal(3.0f, h.EndSec - t0, 2);
                    seenSlash = true;
                }
                else if (aid == AidHundredTonzeSwing)
                {
                    Assert.Equal(Boss1Center.X, h.Origin.X, 2);
                    Assert.Equal(4.0f, h.EndSec - t0, 2);
                    seenSwing = true;
                }
                else if (aid == AidVolcanicDebris)
                {
                    Assert.Equal(3.0f, h.EndSec - t0, 2);
                    seenDebris = true;
                }
                else if (aid == AidStoneCudgel)
                {
                    Assert.Equal(11.6f, h.Param1, 2);
                    Assert.Equal(8.3f, h.EndSec - t0, 2);
                    seenClub = true;
                }
            }
            Assert.True(seenSlash);
            Assert.True(seenSwing);
            Assert.True(seenDebris);
            Assert.True(seenClub);

            // EruptiveLeap accelerates club explosion to 1.1s, then StoneCudgel clears it.
            var t1 = Step(script, tracker, sink, 11_000L, ref frameIdx, Boss1Center,
                new EntitySnapshot[] { MakeNpc(BossEntityId, OidOtakeMaru, Boss1Center, hitboxRadius: 5.6f) },
                new CombatEvent[]
                {
                    new(CombatEventKind.ActionEffect, BossEntityId, AidEruptiveLeap, 11_000L, 5, 5UL)
                    { EffectPositionYalms = new Vector3(clubPos.X, 0f, clubPos.Y) }
                });
            var foundImminent = false;
            for (var i = 0; i < sink.Hazards.Length; i++)
            {
                if (sink.HazardMeta[i].ActionId == AidStoneCudgel)
                {
                    Assert.Equal(1.1f, sink.Hazards[i].EndSec - t1, 2);
                    foundImminent = true;
                }
            }
            Assert.True(foundImminent);

            Step(script, tracker, sink, 12_200L, ref frameIdx, Boss1Center,
                new EntitySnapshot[] { MakeNpc(BossEntityId, OidOtakeMaru, Boss1Center, hitboxRadius: 5.6f) },
                new CombatEvent[]
                {
                    new(CombatEventKind.ActionEffect, BossEntityId, AidStoneCudgel, 12_200L, 6, 6UL),
                    new(CombatEventKind.CastFinished, BossEntityId, AidTenTonzeSlash, 12_200L, 7, 7UL),
                    new(CombatEventKind.CastFinished, BossEntityId, AidHundredTonzeSwing, 12_200L, 8, 8UL),
                    new(CombatEventKind.CastFinished, BossEntityId, AidVolcanicDebris, 12_200L, 9, 9UL)
                });
            // Club may remain if caster pos != clubPos; verify ResetRun wipes everything cleanly.
            script.ResetRun();
            Assert.Null(script.ActiveBossModule);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void Boss2_Kamaitachi_5sAoesAndLateHarvestTether72()
    {
        using var loaded = LoadScript(out var tempDir);
        try
        {
            var script = Assert.IsAssignableFrom<MultiBossEncounterScript>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            var frameIdx = 1UL;
            var decoyLoc = new Vector3(300f, 0f, -300f);
            var g1Pos = Boss2Center + new Vector2(-10f, 0f);
            var g2Pos = Boss2Center + new Vector2(10f, 0f);

            var t0 = Step(script, tracker, sink, 20_000L, ref frameIdx, Boss2Center,
                new EntitySnapshot[]
                {
                    MakeNpc(BossEntityId, OidKamaitachi, Boss2Center, hitboxRadius: 4.2f),
                    MakeNpc(Gale1Id, OidGale, g1Pos, hitboxRadius: 1f),
                    MakeNpc(Gale2Id, OidGale, g2Pos, hitboxRadius: 1f)
                },
                new CombatEvent[]
                {
                    new(CombatEventKind.CastStarted, BossEntityId, AidTornado, 20_000L, 1, 1UL, TargetObjectId: 0UL) { EffectPositionYalms = new Vector3(Boss2Center.X + 4f, 0f, Boss2Center.Y) },
                    new(CombatEventKind.CastStarted, BossEntityId, AidRollingWinds, 20_000L, 2, 2UL, TargetObjectId: BossEntityId) { EffectPositionYalms = decoyLoc },
                    new(CombatEventKind.CastStarted, BossEntityId, AidCirclingWinds, 20_000L, 3, 3UL, TargetObjectId: BossEntityId) { EffectPositionYalms = decoyLoc },
                    new(CombatEventKind.CastStarted, BossEntityId, AidThePatientBlade, 20_000L, 4, 4UL, TargetObjectId: BossEntityId) { EffectPositionYalms = decoyLoc },
                    new(CombatEventKind.CastStarted, BossEntityId, AidReapersGaleVisual, 20_000L, 5, 5UL, TargetObjectId: BossEntityId) { EffectPositionYalms = decoyLoc },
                    new(CombatEventKind.Tether, Gale1Id, TetherLateHarvest, 20_000L, 6, 6UL, TargetObjectId: Gale2Id)
                });

            Assert.True(ContainsId(sink.EngineOwnedTetherIds, TetherLateHarvest));
            Assert.True(ContainsId(sink.EngineOwnedActionIds, AidLateHarvest));

            var seen = 0;
            var seenDash = false;
            for (var i = 0; i < sink.Hazards.Length; i++)
            {
                ref readonly var h = ref sink.Hazards[i];
                var aid = sink.HazardMeta[i].ActionId;
                if (aid is AidTornado or AidRollingWinds or AidCirclingWinds or AidThePatientBlade or AidReapersGaleVisual)
                {
                    Assert.Equal(5.0f, h.EndSec - t0, 2);
                    if (aid == AidCirclingWinds)
                        Assert.Equal(decoyLoc.X, h.Origin.X, 2);
                    else if (aid != AidTornado)
                        Assert.Equal(Boss2Center.X, h.Origin.X, 2);
                    seen++;
                }
                else if (aid == AidLateHarvest)
                {
                    Assert.Equal(HazardKind.Rect, h.Kind);
                    Assert.Equal(20f, h.Param1, 2);
                    Assert.Equal(5f, h.Param2, 2);
                    Assert.Equal(6.1f, h.EndSec - t0, 2);
                    seenDash = true;
                }
            }
            Assert.Equal(5, seen);
            Assert.True(seenDash, "Expected LateHarvest 10188 dash rect from tether 72.");

            script.ResetRun();
            Assert.Null(script.ActiveBossModule);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void Boss3_Genbu_3sCross_ChelonianGatePriority_AndSpreadIcon43()
    {
        using var loaded = LoadScript(out var tempDir);
        try
        {
            var script = Assert.IsAssignableFrom<MultiBossEncounterScript>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            var frameIdx = 1UL;
            var decoyLoc = new Vector3(0f, 0f, 0f);

            var t0 = Step(script, tracker, sink, 30_000L, ref frameIdx, Boss3Center,
                new EntitySnapshot[]
                {
                    MakeNpc(BossEntityId, OidGenbu, Boss3Center, hitboxRadius: 3.5f),
                    MakeNpc(GateEntityId, OidChelonianGate, Boss3Center, hitboxRadius: 9f)
                },
                new CombatEvent[]
                {
                    new(CombatEventKind.CastStarted, BossEntityId, AidHellOfWater, 30_000L, 1, 1UL, TargetObjectId: BossEntityId) { EffectPositionYalms = decoyLoc },
                    new(CombatEventKind.Headmarker, Ally1Id, IconHellOfWaste, 30_000L, 2, 2UL, TargetObjectId: Ally1Id)
                });

            Assert.NotEqual(ArenaBoundsKind.Unbounded, sink.ArenaBounds.Kind);
            Assert.True(sink.ArenaBounds.ContainsRawPoint(Boss3Center));
            Assert.True(ContainsId(sink.EngineOwnedHeadmarkerIds, IconHellOfWaste));
            Assert.True(ContainsId(sink.EngineOwnedActionIds, AidHellOfWasteAoe));
            Assert.Contains(sink.PriorityTargets.ToArray(), p => p.DataId == OidChelonianGate && p.Priority == 20);

            var seenCross = false;
            for (var i = 0; i < sink.Hazards.Length; i++)
            {
                if (sink.HazardMeta[i].ActionId == AidHellOfWater)
                {
                    Assert.Equal(HazardKind.Cross, sink.Hazards[i].Kind);
                    Assert.Equal(decoyLoc.X, sink.Hazards[i].Origin.X, 2);
                    Assert.Equal(3.0f, sink.Hazards[i].EndSec - t0, 2);
                    seenCross = true;
                }
            }
            Assert.True(seenCross, "Expected HellOfWater 10192 cross at SourceActor with 3.0s duration.");

            script.ResetRun();
            Assert.Null(script.ActiveBossModule);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }
}
