using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Mechanics;

/// <summary>
/// Offline regression tests for <c>d21halatalihard</c> (Halatali Hard, Territory 360, CFC 21):
/// verifies all 3 boss arenas (zero Unbounded), SourceActor origins and Lumina durations
/// (2141=0.7s, 2081=1.0s, 2077=2.3s, 2079=2.5s, 2102=2.5s, 2131/2132=2.0s, 2128=12.0s),
/// Thousand Tonze Swing (2075) + Microwall (2074) bubble goal, manual Mitigation ownership (2127),
/// strict isolation from 7.1 normal Halatali (d_w1d2_1245), and clean ResetRun teardown.
/// </summary>
public sealed class D21HalataliHardMechanicsTests
{
    private const uint TerritoryId = 360u;

    private const uint OidPyracmon = 0xAC5u;
    private const uint OidMammetAdmirer = 0xAC8u;
    private const uint OidCatoblepas = 0xAC9u;
    private const uint OidMumuepo = 0xAA4u;

    private const uint AidMicrowall = 2074u;
    private const uint AidThousandTonzeSwing = 2075u;
    private const uint AidPiercingGlower = 2077u;
    private const uint AidHundredTonzeSwipe = 2079u;
    private const uint AidEyeOfTheBeholder = 2081u;
    private const uint AidIronBall = 2141u;
    private const uint SidManawall = 169u;

    private const uint AidColdStare = 2102u;
    private const uint AidJettatura = 2104u;

    private const uint AidStandstill = 2127u;
    private const uint AidThalsFury = 2128u;
    private const uint AidFireball = 2130u;
    private const uint AidHeatBreath = 2131u;
    private const uint AidTailSmash = 2132u;
    private const uint AidWildCharge = 2134u;
    private const uint AidFireII = 2175u;

    private static readonly Vector2 Boss1Center = new(-68f, -103f);
    private static readonly Vector2 Boss2Center = new(149f, 225f);
    private static readonly Vector2 Boss3Center = new(-257f, 15f);

    private const ulong SelfPlayerId = 0x1000_0001UL;
    private const ulong Ally1Id = 0x1000_0002UL;
    private const ulong BossEntityId = 0x4000_0100UL;
    private const ulong MammetEntityId = 0x4000_0101UL;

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
        tempDir = Path.Combine(Path.GetTempPath(), $"ae4_d21hala_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempDir);
        var scriptPath = Path.Combine(
            FindRepoRoot(), "data", "packs", "_official", "duties", "d21halatalihard", "scripts", "D21halatalihardEncounterScript.cs");
        var loaded = new EncounterScriptCompiler().CompileFromFiles([scriptPath], tempDir);
        Assert.True(loaded.Succeeded, $"d21halatalihard script compile failed: {loaded.ErrorSummary}");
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
        CurrentHp: 50_000u,
        MaxHp: 50_000u,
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
        StatusSnapshot[] statuses,
        CombatEvent[] events)
    {
        var frame = new CombatFrame
        {
            Header = new CombatFrameHeader(nowMs, TerritoryId, frameIdx++),
            Player = new PlayerSnapshot(
                SelfPlayerId, JobId.Paladin, 50, new Vector3(playerXZ.X, 0f, playerXZ.Y),
                0f, 15_000u, 15_000u, 10_000u, 10_000u, false, false, null, null, false, true, BossEntityId)
            { Role = JobRole.Tank },
            Entities = entities,
            Party = new PartyMemberSnapshot[]
            {
                new(0, SelfPlayerId, JobId.Paladin, 50, 15_000u, 15_000u, 10_000u, 10_000u, false)
                { Role = JobRole.Tank, PositionYalms = new Vector3(playerXZ.X, 0f, playerXZ.Y) },
                new(1, Ally1Id, JobId.Warrior, 50, 15_000u, 15_000u, 10_000u, 10_000u, false)
                { Role = JobRole.Tank, PositionYalms = new Vector3(playerXZ.X + 2f, 0f, playerXZ.Y) }
            },
            Statuses = statuses,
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
    public void Boss1_Pyracmon_TightDurations_SourceActor_SwingBubble_AndNoNormalIds()
    {
        using var loaded = LoadScript(out var tempDir);
        try
        {
            var script = Assert.IsAssignableFrom<MultiBossEncounterScript>(loaded.Script);
            Assert.Equal(3, script.BossStageCount);

            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            var frameIdx = 1UL;
            var decoyLoc = new Vector3(400f, 0f, 400f);
            var bubblePos = Boss1Center + new Vector2(8f, 0f);

            var t0 = Step(script, tracker, sink, 10_000L, ref frameIdx, Boss1Center,
                new EntitySnapshot[]
                {
                    MakeNpc(BossEntityId, OidPyracmon, Boss1Center, hitboxRadius: 4f),
                    MakeNpc(MammetEntityId, OidMammetAdmirer, bubblePos, hitboxRadius: 0.5f)
                },
                Array.Empty<StatusSnapshot>(),
                new CombatEvent[]
                {
                    new(CombatEventKind.CastStarted, BossEntityId, AidIronBall, 10_000L, 1, 1UL, TargetObjectId: BossEntityId) { EffectPositionYalms = decoyLoc },
                    new(CombatEventKind.CastStarted, BossEntityId, AidEyeOfTheBeholder, 10_000L, 2, 2UL, TargetObjectId: BossEntityId) { EffectPositionYalms = decoyLoc },
                    new(CombatEventKind.CastStarted, BossEntityId, AidPiercingGlower, 10_000L, 3, 3UL, TargetObjectId: BossEntityId) { EffectPositionYalms = decoyLoc },
                    new(CombatEventKind.CastStarted, BossEntityId, AidHundredTonzeSwipe, 10_000L, 4, 4UL, TargetObjectId: BossEntityId) { EffectPositionYalms = decoyLoc },
                    new(CombatEventKind.CastStarted, BossEntityId, AidThousandTonzeSwing, 10_000L, 5, 5UL, TargetObjectId: BossEntityId)
                });

            Assert.NotEqual(ArenaBoundsKind.Unbounded, sink.ArenaBounds.Kind);
            Assert.True(sink.ArenaBounds.ContainsRawPoint(Boss1Center));
            foreach (var normalId in new[] { 40588u, 40589u, 40591u, 40592u, 40595u, 41123u })
                Assert.False(ContainsId(sink.EngineOwnedActionIds, normalId), $"Unexpected normal Halatali ActionId {normalId}");

            var seen = 0;
            var seenSwing = false;
            for (var i = 0; i < sink.Hazards.Length; i++)
            {
                ref readonly var h = ref sink.Hazards[i];
                var aid = sink.HazardMeta[i].ActionId;
                if (aid == AidIronBall)
                {
                    Assert.Equal(Boss1Center.X, h.Origin.X, 2);
                    Assert.Equal(0.7f, h.EndSec - t0, 2);
                    seen++;
                }
                else if (aid == AidEyeOfTheBeholder)
                {
                    Assert.Equal(Boss1Center.X, h.Origin.X, 2);
                    Assert.Equal(1.0f, h.EndSec - t0, 2);
                    seen++;
                }
                else if (aid == AidPiercingGlower)
                {
                    Assert.Equal(Boss1Center.X, h.Origin.X, 2);
                    Assert.Equal(2.3f, h.EndSec - t0, 2);
                    seen++;
                }
                else if (aid == AidHundredTonzeSwipe)
                {
                    Assert.Equal(Boss1Center.X, h.Origin.X, 2);
                    Assert.Equal(2.5f, h.EndSec - t0, 2);
                    seen++;
                }
                else if (aid == AidThousandTonzeSwing)
                {
                    Assert.Equal(24f, h.Param1, 2);
                    Assert.Equal(16.0f, h.EndSec - t0, 2);
                    seenSwing = true;
                }
            }
            Assert.Equal(4, seen);
            Assert.True(seenSwing);

            // When Microwall (2074) is casting, guide player into the safe bubble.
            Step(script, tracker, sink, 11_000L, ref frameIdx, Boss1Center,
                new EntitySnapshot[]
                {
                    MakeNpc(BossEntityId, OidPyracmon, Boss1Center, hitboxRadius: 4f),
                    MakeNpc(MammetEntityId, OidMammetAdmirer, bubblePos, hitboxRadius: 0.5f)
                },
                Array.Empty<StatusSnapshot>(),
                new CombatEvent[]
                {
                    new(CombatEventKind.CastStarted, MammetEntityId, AidMicrowall, 11_000L, 6, 6UL, TargetObjectId: MammetEntityId)
                });
            Assert.True(sink.HasGoal);
            Assert.Equal(bubblePos, sink.Goal.TargetPosition);

            // With Manawall (169), swing hazard and bubble goal are suppressed.
            Step(script, tracker, sink, 11_500L, ref frameIdx, Boss1Center,
                new EntitySnapshot[]
                {
                    MakeNpc(BossEntityId, OidPyracmon, Boss1Center, hitboxRadius: 4f),
                    MakeNpc(MammetEntityId, OidMammetAdmirer, bubblePos, hitboxRadius: 0.5f)
                },
                new StatusSnapshot[] { new(SelfPlayerId, SidManawall, MammetEntityId, 5_000L, null) },
                Array.Empty<CombatEvent>());
            Assert.False(sink.HasGoal);

            script.ResetRun();
            Assert.Null(script.ActiveBossModule);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void Boss2AndBoss3_SourceActorOrigins_12sThalsFury_AndStandstillOwnership()
    {
        using var loaded = LoadScript(out var tempDir);
        try
        {
            var script = Assert.IsAssignableFrom<MultiBossEncounterScript>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            var frameIdx = 1UL;
            var decoyLoc = new Vector3(400f, 0f, -400f);

            // Boss 2: Catoblepas Cold Stare (2.5s SA) and Jettatura (4.0s CL).
            var t1 = Step(script, tracker, sink, 20_000L, ref frameIdx, Boss2Center,
                new EntitySnapshot[] { MakeNpc(BossEntityId, OidCatoblepas, Boss2Center, hitboxRadius: 4.6f) },
                Array.Empty<StatusSnapshot>(),
                new CombatEvent[]
                {
                    new(CombatEventKind.CastStarted, BossEntityId, AidColdStare, 20_000L, 1, 1UL, TargetObjectId: BossEntityId) { EffectPositionYalms = decoyLoc },
                    new(CombatEventKind.CastStarted, BossEntityId, AidJettatura, 20_000L, 2, 2UL, TargetObjectId: 0UL) { EffectPositionYalms = new Vector3(Boss2Center.X + 4f, 0f, Boss2Center.Y) }
                });
            Assert.NotEqual(ArenaBoundsKind.Unbounded, sink.ArenaBounds.Kind);
            var seenB2 = 0;
            for (var i = 0; i < sink.Hazards.Length; i++)
            {
                var aid = sink.HazardMeta[i].ActionId;
                if (aid == AidColdStare)
                {
                    Assert.Equal(Boss2Center.X, sink.Hazards[i].Origin.X, 2);
                    Assert.Equal(2.5f, sink.Hazards[i].EndSec - t1, 2);
                    seenB2++;
                }
                else if (aid == AidJettatura)
                {
                    Assert.Equal(4.0f, sink.Hazards[i].EndSec - t1, 2);
                    seenB2++;
                }
            }
            Assert.Equal(2, seenB2);

            // Boss 3: Mumuepo 12s ThalsFury, 2.0s HeatBreath/TailSmash (SA), 2.5s Fireball/FireII, manual 2127/2134 ownership.
            var t2 = Step(script, tracker, sink, 30_000L, ref frameIdx, Boss3Center,
                new EntitySnapshot[] { MakeNpc(BossEntityId, OidMumuepo, Boss3Center, hitboxRadius: 0.5f) },
                Array.Empty<StatusSnapshot>(),
                new CombatEvent[]
                {
                    new(CombatEventKind.CastStarted, BossEntityId, AidThalsFury, 30_000L, 3, 3UL, TargetObjectId: 0UL) { EffectPositionYalms = new Vector3(Boss3Center.X, 0f, Boss3Center.Y) },
                    new(CombatEventKind.CastStarted, BossEntityId, AidHeatBreath, 30_000L, 4, 4UL, TargetObjectId: BossEntityId) { EffectPositionYalms = decoyLoc },
                    new(CombatEventKind.CastStarted, BossEntityId, AidTailSmash, 30_000L, 5, 5UL, TargetObjectId: BossEntityId) { EffectPositionYalms = decoyLoc },
                    new(CombatEventKind.CastStarted, BossEntityId, AidFireball, 30_000L, 6, 6UL, TargetObjectId: 0UL) { EffectPositionYalms = new Vector3(Boss3Center.X + 3f, 0f, Boss3Center.Y) },
                    new(CombatEventKind.CastStarted, BossEntityId, AidFireII, 30_000L, 7, 7UL, TargetObjectId: 0UL) { EffectPositionYalms = new Vector3(Boss3Center.X - 3f, 0f, Boss3Center.Y) }
                });
            Assert.NotEqual(ArenaBoundsKind.Unbounded, sink.ArenaBounds.Kind);
            Assert.True(ContainsId(sink.EngineOwnedActionIds, AidStandstill));
            Assert.True(ContainsId(sink.EngineOwnedActionIds, AidWildCharge));

            var seenB3 = 0;
            for (var i = 0; i < sink.Hazards.Length; i++)
            {
                var aid = sink.HazardMeta[i].ActionId;
                if (aid == AidThalsFury)
                {
                    Assert.Equal(12.0f, sink.Hazards[i].EndSec - t2, 2);
                    seenB3++;
                }
                else if (aid is AidHeatBreath or AidTailSmash)
                {
                    Assert.Equal(Boss3Center.X, sink.Hazards[i].Origin.X, 2);
                    Assert.Equal(2.0f, sink.Hazards[i].EndSec - t2, 2);
                    seenB3++;
                }
                else if (aid is AidFireball or AidFireII)
                {
                    Assert.Equal(2.5f, sink.Hazards[i].EndSec - t2, 2);
                    seenB3++;
                }
            }
            Assert.Equal(5, seenB3);

            script.ResetRun();
            Assert.Null(script.ActiveBossModule);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }
}
