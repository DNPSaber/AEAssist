using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Mechanics;

/// <summary>
/// Behavior tests for The Final Steps of Faith (Normal, t05nidhogg, Territory 559).
/// Covers confirmed origin-centered arena bounds (Rect (0,0) 21x21 inside +/-22y bg.lgb walls),
/// three-bucket ownership (23 T05N ActionIds, HM 76, zero EX5 Nidhogg IDs), explicit Lumina
/// durations (6318=9.0s, 6317=10.5s, 6312=3.0s, 6300/6302/6307=3.5s, 6303/6304=4.0s),
/// Eye of the Tyrant (6310) and Akh Morn (6315/6316) stacks, HM 76 spread, and Ala Morn TB (6313).
/// </summary>
public sealed class T05NidhoggMechanicsTests
{
    private const uint TerritoryT05N = 559u;
    private const uint OidBoss = 0x16DFu;
    private const uint EobjFirePuddle = 2007132u;

    private const uint AidScarletWhisper = 6298u;
    private const uint AidDeafeningBellow = 6299u;
    private const uint AidCauterize = 6300u;
    private const uint AidTouchdown = 6301u;
    private const uint AidHorridRoar = 6302u;
    private const uint AidHotWing = 6303u;
    private const uint AidHotTail = 6304u;
    private const uint AidElectricBreath = 6305u;
    private const uint AidRipperSnake = 6306u;
    private const uint AidRipperClaw = 6307u;
    private const uint AidFinalChorus = 6308u;
    private const uint AidStardust = 6309u;
    private const uint AidEyeOfTheTyrant = 6310u;
    private const uint AidHighJump = 6311u;
    private const uint AidGeirskogul = 6312u;
    private const uint AidAlaMornTb = 6313u;
    private const uint AidDrachenlance = 6314u;
    private const uint AidAkhMorn = 6315u;
    private const uint AidAkhMornRepeat = 6316u;
    private const uint AidFlameBlast = 6317u;
    private const uint AidSuperJump = 6318u;
    private const uint AidTransitionMist = 6319u;
    private const uint AidEnrageChant = 6320u;

    private const uint IconHighJump = 76u;

    private const ulong SelfPlayerId = 0x10000001UL;
    private const ulong TankAllyId = 0x10000002UL;
    private const ulong DpsAllyId = 0x10000003UL;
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

    private static EncounterScriptLoadResult LoadT05nScript(out string tempCacheDir)
    {
        tempCacheDir = Path.Combine(Path.GetTempPath(), $"ae4_t05n_test_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempCacheDir);
        var scriptPath = Path.Combine(
            FindRepoRoot(), "data", "packs", "_official", "duties", "t05nidhogg", "scripts", "T05nidhoggEncounterScript.cs");
        var loaded = new EncounterScriptCompiler().CompileFromFiles([scriptPath], tempCacheDir);
        Assert.True(loaded.Succeeded, $"t05nidhogg script compile failed: {loaded.ErrorSummary}");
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
        Level: 60,
        PositionYalms: new Vector3(posXZ.X, 0f, posXZ.Y),
        FacingRadians: 0f,
        CurrentHp: 25_000u,
        MaxHp: 25_000u,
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
        CurrentHp: 1_000_000u,
        MaxHp: 1_000_000u,
        CurrentMp: 0u,
        MaxMp: 0u,
        CurrentTargetObjectId: targetObjectId)
    {
        ObjectKind = category == CombatEntityCategory.PartyMember ? EntityObjectKind.Player : EntityObjectKind.BattleNpc
    };

    private static PartyMemberSnapshot[] MakeParty(Vector2 selfPos, Vector2 tankPos, Vector2 dpsPos) =>
        new PartyMemberSnapshot[]
        {
            new(0, SelfPlayerId, JobId.Monk, 60, 25_000u, 25_000u, 10_000u, 10_000u, false)
            {
                Role = JobRole.MeleeDps,
                PositionYalms = new Vector3(selfPos.X, 0f, selfPos.Y)
            },
            new(1, TankAllyId, JobId.Paladin, 60, 35_000u, 35_000u, 10_000u, 10_000u, false)
            {
                Role = JobRole.Tank,
                PositionYalms = new Vector3(tankPos.X, 0f, tankPos.Y)
            },
            new(2, DpsAllyId, JobId.Bard, 60, 25_000u, 25_000u, 10_000u, 10_000u, false)
            {
                Role = JobRole.RangedDps,
                PositionYalms = new Vector3(dpsPos.X, 0f, dpsPos.Y)
            }
        };

    private static EntitySnapshot[] MakeActors(
        Vector2 bossPos,
        Vector2 tankPos,
        Vector2 dpsPos,
        bool bossCasting = false,
        uint? bossCastActionId = null,
        int? bossCastRemainingMs = null,
        bool includePuddle = false,
        Vector2 puddlePos = default)
    {
        var list = new List<EntitySnapshot>(4)
        {
            MakeEntity(BossEntityId, OidBoss, new Vector3(bossPos.X, 0f, bossPos.Y),
                CombatEntityCategory.Hostile, isTargetable: true, isHostile: true, targetObjectId: TankAllyId,
                hitboxRadius: 5f, isCasting: bossCasting, castActionId: bossCastActionId, castRemainingMs: bossCastRemainingMs),
            MakeEntity(TankAllyId, 0u, new Vector3(tankPos.X, 0f, tankPos.Y),
                CombatEntityCategory.PartyMember, isTargetable: true, isHostile: false),
            MakeEntity(DpsAllyId, 0u, new Vector3(dpsPos.X, 0f, dpsPos.Y),
                CombatEntityCategory.PartyMember, isTargetable: true, isHostile: false)
        };
        if (includePuddle)
        {
            list.Add(MakeEntity(PuddleEntityId, EobjFirePuddle, new Vector3(puddlePos.X, 0f, puddlePos.Y),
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
            Header = new CombatFrameHeader(nowMs, TerritoryT05N, frameIdx++),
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
    public void ArenaBounds_AndThreeBucketOwnership_ExcludeEx5NidhoggIds()
    {
        using var loaded = LoadT05nScript(out var tempDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            var frameIdx = 1UL;
            var bossPos = Vector2.Zero;
            var selfPos = new Vector2(0f, 10f);
            var tankPos = new Vector2(0f, -10f);
            var dpsPos = new Vector2(10f, 0f);

            Step(module, tracker, sink, 1_000L, ref frameIdx, selfPos,
                MakeActors(bossPos, tankPos, dpsPos), MakeParty(selfPos, tankPos, dpsPos), []);

            Assert.Equal(ArenaBoundsKind.Rect, sink.ArenaBounds.Kind);
            Assert.Equal(Vector2.Zero, sink.ArenaBounds.Center);
            Assert.Equal(21f, sink.ArenaBounds.Param1);
            Assert.Equal(21f, sink.ArenaBounds.Param2);
            Assert.True(sink.ArenaBounds.ContainsRawPoint(new Vector2(20.9f, 20.9f)));
            Assert.False(sink.ArenaBounds.ContainsRawPoint(new Vector2(21.5f, 0f)));

            var ownedActions = sink.EngineOwnedActionIds.ToArray();
            uint[] expectedActions =
            [
                AidScarletWhisper, AidDeafeningBellow, AidCauterize, AidTouchdown, AidHorridRoar,
                AidHotWing, AidHotTail, AidElectricBreath, AidRipperSnake, AidRipperClaw,
                AidFinalChorus, AidStardust, AidEyeOfTheTyrant, AidHighJump, AidGeirskogul,
                AidAlaMornTb, AidDrachenlance, AidAkhMorn, AidAkhMornRepeat, AidFlameBlast,
                AidSuperJump, AidTransitionMist, AidEnrageChant
            ];
            for (var i = 0; i < expectedActions.Length; i++)
                Assert.Contains(expectedActions[i], ownedActions);

            Assert.Contains(IconHighJump, sink.EngineOwnedHeadmarkerIds.ToArray());
            Assert.Empty(sink.EngineOwnedTetherIds.ToArray());

            // Unrelated neighboring Lumina rows stay unowned.
            uint[] unrelated = [6290u, 6291u, 6292u, 6321u, 6322u, 6325u];
            for (var i = 0; i < unrelated.Length; i++)
                Assert.DoesNotContain(unrelated[i], ownedActions);

            // EX5 Nidhogg Extreme IDs must never appear.
            uint[] ex5Blacklist =
            [
                6037u, 6042u, 6043u, 6045u, 6047u, 6048u, 6051u, 6053u, 6054u,
                6061u, 6062u, 6064u, 6066u, 6068u, 6069u, 6072u, 6077u
            ];
            for (var i = 0; i < ex5Blacklist.Length; i++)
                Assert.DoesNotContain(ex5Blacklist[i], ownedActions);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void ExplicitLuminaDurations_FlameBlastSuperJumpGeirskogulAndCauterize()
    {
        using var loaded = LoadT05nScript(out var tempDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            var frameIdx = 1UL;
            var bossPos = Vector2.Zero;
            var selfPos = new Vector2(0f, 10f);
            var tankPos = new Vector2(0f, -10f);
            var dpsPos = new Vector2(10f, 0f);
            var party = MakeParty(selfPos, tankPos, dpsPos);

            (uint Aid, HazardKind Kind, float P1, float P2, float Dur)[] cases =
            [
                (AidFlameBlast, HazardKind.Rect, 50.5f, 8.5f, 10.5f),
                (AidSuperJump, HazardKind.Circle, 15f, 0f, 9.0f),
                (AidGeirskogul, HazardKind.Rect, 64.7f, 4f, 3.0f),
                (AidCauterize, HazardKind.Rect, 92f, 11f, 3.5f),
                (AidHorridRoar, HazardKind.Circle, 6f, 0f, 3.5f),
                (AidRipperClaw, HazardKind.Cone, 8.4f, 0.785f, 3.5f),
                (AidHotWing, HazardKind.Rect, 28.5f, 31f, 4.0f),
                (AidHotTail, HazardKind.Rect, 62.5f, 8f, 4.0f)
            ];

            for (var c = 0; c < cases.Length; c++)
            {
                var tc = cases[c];
                module.ResetRun();
                tracker.Reset();
                sink.BeginFrame(0f);

                var nowMs = (c + 1) * 20_000L;
                var tStart = Step(module, tracker, sink, nowMs, ref frameIdx, selfPos,
                    MakeActors(bossPos, tankPos, dpsPos, bossCasting: true, bossCastActionId: tc.Aid, bossCastRemainingMs: (int)(tc.Dur * 1000f)),
                    party,
                    [new CombatEvent(CombatEventKind.CastStarted, BossEntityId, tc.Aid, nowMs, (ushort)(c * 2 + 1), (ulong)(c * 2 + 1)) { EffectPositionYalms = Vector3.Zero }]);

                var found = false;
                for (var i = 0; i < sink.Hazards.Length; i++)
                {
                    if (sink.HazardMeta[i].ActionId == tc.Aid)
                    {
                        found = true;
                        Assert.Equal(tc.Kind, sink.Hazards[i].Kind);
                        Assert.Equal(tc.P1, sink.Hazards[i].Param1, 2);
                        if (tc.P2 > 0f)
                            Assert.Equal(tc.P2, sink.Hazards[i].Param2, 2);
                        Assert.Equal(tc.Dur, sink.Hazards[i].EndSec - tStart, 1);
                    }
                }
                Assert.True(found, $"Expected hazard for action {tc.Aid}.");

                Step(module, tracker, sink, nowMs + (long)(tc.Dur * 1000f), ref frameIdx, selfPos,
                    MakeActors(bossPos, tankPos, dpsPos, bossCasting: true, bossCastActionId: AidAlaMornTb),
                    party,
                    [new CombatEvent(CombatEventKind.CastFinished, BossEntityId, tc.Aid, nowMs + (long)(tc.Dur * 1000f), (ushort)(c * 2 + 2), (ulong)(c * 2 + 2))]);
                var stillPresent = false;
                for (var i = 0; i < sink.Hazards.Length; i++)
                {
                    if (sink.HazardMeta[i].ActionId == tc.Aid)
                        stillPresent = true;
                }
                Assert.False(stillPresent, $"Expected action {tc.Aid} to clear on CastFinished.");
            }
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void EyeOfTheTyrant_AkhMorn_HighJumpSpread_AlaMornTb_AndReset()
    {
        using var loaded = LoadT05nScript(out var tempDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            var frameIdx = 1UL;
            var bossPos = Vector2.Zero;
            var selfPos = new Vector2(-6f, 6f);
            var tankPos = new Vector2(0f, -10f);
            var dpsPos = new Vector2(8f, 2f);
            var party = MakeParty(selfPos, tankPos, dpsPos);

            // Eye of the Tyrant (6310) stack -> goal on DPS ally with radius 6 * 0.8 = 4.8f, cleared by EventCast 6310.
            Step(module, tracker, sink, 10_000L, ref frameIdx, selfPos,
                MakeActors(bossPos, tankPos, dpsPos, bossCasting: true, bossCastActionId: AidEyeOfTheTyrant, bossCastRemainingMs: 5_000),
                party,
                [new CombatEvent(CombatEventKind.CastStarted, BossEntityId, AidEyeOfTheTyrant, 10_000L, 1, 1UL, TargetObjectId: DpsAllyId)]);
            Assert.True(sink.HasGoal);
            Assert.Equal(dpsPos, sink.Goal.TargetPosition);
            Assert.Equal(4.8f, sink.Goal.MaxRangeYalms, 2);

            Step(module, tracker, sink, 15_000L, ref frameIdx, selfPos,
                MakeActors(bossPos, tankPos, dpsPos), party,
                [new CombatEvent(CombatEventKind.ActionEffect, BossEntityId, AidEyeOfTheTyrant, 15_000L, 2, 2UL, TargetObjectId: DpsAllyId)]);
            Assert.False(sink.HasGoal);

            // Akh Morn (6315 + repeat 6316) stack -> clears on repeat EventCast 6316.
            Step(module, tracker, sink, 20_000L, ref frameIdx, selfPos,
                MakeActors(bossPos, tankPos, dpsPos, bossCasting: true, bossCastActionId: AidAkhMorn, bossCastRemainingMs: 5_000),
                party,
                [new CombatEvent(CombatEventKind.CastStarted, BossEntityId, AidAkhMorn, 20_000L, 3, 3UL, TargetObjectId: DpsAllyId)]);
            Assert.True(sink.HasGoal);
            Assert.Equal(4.8f, sink.Goal.MaxRangeYalms, 2);

            Step(module, tracker, sink, 25_000L, ref frameIdx, selfPos,
                MakeActors(bossPos, tankPos, dpsPos), party,
                [new CombatEvent(CombatEventKind.ActionEffect, BossEntityId, AidAkhMornRepeat, 25_000L, 4, 4UL, TargetObjectId: DpsAllyId)]);
            Assert.False(sink.HasGoal);

            // High Jump HM 76 spread (8f, 5.1s) cleared by 6311 + fire puddle EObj 2007132.
            var tHj = Step(module, tracker, sink, 30_000L, ref frameIdx, selfPos,
                MakeActors(bossPos, tankPos, dpsPos, includePuddle: true, puddlePos: dpsPos),
                party,
                [new CombatEvent(CombatEventKind.Headmarker, BossEntityId, IconHighJump, 30_000L, 5, 5UL, TargetObjectId: DpsAllyId)]);
            var hjFound = false;
            var puddleFound = false;
            for (var i = 0; i < sink.Hazards.Length; i++)
            {
                if (sink.HazardMeta[i].ActionId == AidHighJump && sink.Hazards[i].Kind == HazardKind.Circle)
                {
                    hjFound = true;
                    Assert.Equal(8f, sink.Hazards[i].Param1);
                    Assert.Equal(5.1f, sink.Hazards[i].EndSec - tHj, 1);
                }
                else if (sink.Hazards[i].Kind == HazardKind.Circle && MathF.Abs(sink.Hazards[i].StartSec - tHj) < 0.01f)
                {
                    puddleFound = true;
                }
            }
            Assert.True(hjFound, "Expected High Jump spread circle from HM 76.");
            Assert.True(puddleFound, "Expected persistent fire puddle voidzone EObj 2007132.");

            Step(module, tracker, sink, 35_000L, ref frameIdx, selfPos,
                MakeActors(bossPos, tankPos, dpsPos), party,
                [new CombatEvent(CombatEventKind.ActionEffect, BossEntityId, AidHighJump, 35_000L, 6, 6UL, TargetObjectId: DpsAllyId)]);

            // Ala Morn 6313 TankBuster hint on tank ally.
            Step(module, tracker, sink, 40_000L, ref frameIdx, selfPos,
                MakeActors(bossPos, tankPos, dpsPos, bossCasting: true, bossCastActionId: AidAlaMornTb, bossCastRemainingMs: 4_000),
                party,
                [new CombatEvent(CombatEventKind.CastStarted, BossEntityId, AidAlaMornTb, 40_000L, 7, 7UL, TargetObjectId: TankAllyId)]);
            Assert.Contains(TankAllyId, sink.LiveTankBusterTargetIds.ToArray());

            module.ResetRun();
            tracker.Reset();
            sink.BeginFrame(0f);
            Step(module, tracker, sink, 45_000L, ref frameIdx, selfPos,
                MakeActors(bossPos, tankPos, dpsPos), party, []);
            Assert.False(sink.HasGoal);
            Assert.Empty(sink.LiveTankBusterTargetIds.ToArray());
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }
}
