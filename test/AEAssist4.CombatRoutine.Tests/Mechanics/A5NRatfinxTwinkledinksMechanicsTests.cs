using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Mechanics;

/// <summary>
/// Behavior tests for Alexander - The Fist of the Son (Normal, a5nratfinxtwinkledinks, Territory 520).
/// Covers verified square arena bounds (Rect (0,-190) 19.5x19.5), three-bucket ownership (strictly
/// excluding A5S Savage IDs 5794-5809 and leaving unverified tether 16 untouched), Glupgloop HM 23
/// (+8.1s) / cast (3.0s) / EObj 2004363 voidzone lifecycle, Gobstraight 40x2 instant line cleave,
/// and Boost (5522->5523) / Shock Therapy (5532->5533) raidwide hints with reset cleanup.
/// </summary>
public sealed class A5NRatfinxTwinkledinksMechanicsTests
{
    private const uint TerritoryA5N = 520u;
    private const uint OidBoss = 0x14E9u;
    private const uint EobjGlupgloopPuddle = 2004363u;

    private const uint AidSteelScales = 5517u;
    private const uint AidBombsAway = 5520u;
    private const uint AidBigBurst = 5521u;
    private const uint AidBoost = 5522u;
    private const uint AidShockwaveToss = 5523u;
    private const uint AidFlameBreath = 5524u;
    private const uint AidGobjab = 5525u;
    private const uint AidGobstraight = 5526u;
    private const uint AidAutoAttackA = 5527u;
    private const uint AidGoblixer = 5528u;
    private const uint AidHelper1599 = 5529u;
    private const uint AidAutoAttackB = 5530u;
    private const uint AidWearOff = 5531u;
    private const uint AidShockTherapyCast = 5532u;
    private const uint AidShockTherapyResolve = 5533u;
    private const uint AidGlupgloop = 5534u;
    private const uint AidHelper1687 = 5767u;

    private const uint IconGlupgloop = 23u;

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

    private static EncounterScriptLoadResult LoadA5nScript(out string tempCacheDir)
    {
        tempCacheDir = Path.Combine(Path.GetTempPath(), $"ae4_a5n_test_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempCacheDir);
        var scriptPath = Path.Combine(
            FindRepoRoot(), "data", "packs", "_official", "duties", "a5nratfinxtwinkledinks", "scripts", "A5nratfinxtwinkledinksEncounterScript.cs");
        var loaded = new EncounterScriptCompiler().CompileFromFiles([scriptPath], tempCacheDir);
        Assert.True(loaded.Succeeded, $"a5nratfinxtwinkledinks script compile failed: {loaded.ErrorSummary}");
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
        CurrentHp: 500_000u,
        MaxHp: 500_000u,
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
        ulong? bossTargetId = null,
        bool bossCasting = false,
        uint? bossCastActionId = null,
        int? bossCastRemainingMs = null,
        bool includePuddle = false,
        Vector2 puddlePos = default)
    {
        var list = new List<EntitySnapshot>(4)
        {
            MakeEntity(
                BossEntityId,
                OidBoss,
                new Vector3(bossPos.X, 0f, bossPos.Y),
                CombatEntityCategory.Hostile,
                isTargetable: true,
                isHostile: true,
                targetObjectId: bossTargetId ?? TankAllyId,
                hitboxRadius: 3.5f,
                isCasting: bossCasting,
                castActionId: bossCastActionId,
                castRemainingMs: bossCastRemainingMs),
            MakeEntity(TankAllyId, 0u, new Vector3(tankPos.X, 0f, tankPos.Y), CombatEntityCategory.PartyMember, isTargetable: true, isHostile: false),
            MakeEntity(DpsAllyId, 0u, new Vector3(dpsPos.X, 0f, dpsPos.Y), CombatEntityCategory.PartyMember, isTargetable: true, isHostile: false)
        };
        if (includePuddle)
        {
            list.Add(MakeEntity(
                PuddleEntityId,
                EobjGlupgloopPuddle,
                new Vector3(puddlePos.X, 0f, puddlePos.Y),
                CombatEntityCategory.Friendly,
                isTargetable: false,
                isHostile: false,
                hitboxRadius: 1f));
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
            Header = new CombatFrameHeader(nowMs, TerritoryA5N, frameIdx++),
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
    public void ArenaBounds_MatchesVerifiedPlanmapAndFflogsBounds()
    {
        using var loaded = LoadA5nScript(out var tempDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            var frameIdx = 1UL;
            var bossPos = new Vector2(0f, -190f);
            var selfPos = new Vector2(0f, -184f);
            var tankPos = new Vector2(0f, -196f);
            var dpsPos = new Vector2(8f, -190f);

            Step(module, tracker, sink, 1_000L, ref frameIdx, selfPos,
                MakeActors(bossPos, tankPos, dpsPos), MakeParty(selfPos, tankPos, dpsPos), []);

            Assert.Equal(ArenaBoundsKind.Rect, sink.ArenaBounds.Kind);
            Assert.Equal(new Vector2(0f, -190f), sink.ArenaBounds.Center);
            Assert.Equal(19.5f, sink.ArenaBounds.Param1);
            Assert.Equal(19.5f, sink.ArenaBounds.Param2);

            // FFLogs-observed extremes previously clipped by old BMR Rect((0,-195.5), 18.5, 14.5).
            Assert.True(sink.ArenaBounds.ContainsRawPoint(new Vector2(19.4f, -190f)));
            Assert.True(sink.ArenaBounds.ContainsRawPoint(new Vector2(-19.4f, -190f)));
            Assert.True(sink.ArenaBounds.ContainsRawPoint(new Vector2(0f, -173.3f)));
            Assert.True(sink.ArenaBounds.ContainsRawPoint(new Vector2(0f, -209.4f)));

            // Outside the 19.5y playable square bounds.
            Assert.False(sink.ArenaBounds.ContainsRawPoint(new Vector2(20.1f, -190f)));
            Assert.False(sink.ArenaBounds.ContainsRawPoint(new Vector2(-20.1f, -190f)));
            Assert.False(sink.ArenaBounds.ContainsRawPoint(new Vector2(0f, -210.1f)));
            Assert.False(sink.ArenaBounds.ContainsRawPoint(new Vector2(0f, -169.9f)));
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void ThreeBucketOwnership_CoversVerifiedA5nIdsAndExcludesA5sSavageIds()
    {
        using var loaded = LoadA5nScript(out var tempDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            var frameIdx = 1UL;
            var bossPos = new Vector2(0f, -190f);
            var selfPos = new Vector2(0f, -184f);
            var tankPos = new Vector2(0f, -196f);
            var dpsPos = new Vector2(8f, -190f);

            Step(module, tracker, sink, 1_000L, ref frameIdx, selfPos,
                MakeActors(bossPos, tankPos, dpsPos), MakeParty(selfPos, tankPos, dpsPos), []);

            var ownedActions = sink.EngineOwnedActionIds.ToArray();
            var ownedIcons = sink.EngineOwnedHeadmarkerIds.ToArray();

            uint[] expectedA5nActions =
            [
                AidSteelScales, AidBombsAway, AidBigBurst, AidBoost, AidShockwaveToss,
                AidFlameBreath, AidGobjab, AidGobstraight, AidGoblixer, AidHelper1599,
                AidWearOff, AidShockTherapyCast, AidShockTherapyResolve, AidGlupgloop, AidHelper1687
            ];
            for (var i = 0; i < expectedA5nActions.Length; i++)
                Assert.Contains(expectedA5nActions[i], ownedActions);

            Assert.Contains(IconGlupgloop, ownedIcons);
            Assert.Empty(sink.EngineOwnedTetherIds.ToArray());

            // Auto-attacks, player transforms, and unverified Lumina rows stay unowned.
            uint[] unowned = [AidAutoAttackA, AidAutoAttackB, 5475u, 5476u, 5477u, 5518u, 5519u, 5535u, 5536u];
            for (var i = 0; i < unowned.Length; i++)
                Assert.DoesNotContain(unowned[i], ownedActions);

            // A5S Savage action IDs must never appear.
            uint[] a5sSavageBlacklist = [5794u, 5795u, 5796u, 5797u, 5798u, 5799u, 5801u, 5802u, 5805u, 5806u, 5807u, 5809u];
            for (var i = 0; i < a5sSavageBlacklist.Length; i++)
                Assert.DoesNotContain(a5sSavageBlacklist[i], ownedActions);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void Glupgloop_HeadmarkerDurationCastLocationAndVoidzoneLifecycle()
    {
        using var loaded = LoadA5nScript(out var tempDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            var frameIdx = 1UL;
            var bossPos = new Vector2(0f, -190f);
            var selfPos = new Vector2(-10f, -190f);
            var tankPos = new Vector2(0f, -196f);
            var dpsPos = new Vector2(5f, -192f);
            var party = MakeParty(selfPos, tankPos, dpsPos);

            // Headmarker 23 fires on DPS ally (8.1s until 5534 cast resolves).
            var tHm = Step(module, tracker, sink, 38_200L, ref frameIdx, selfPos,
                MakeActors(bossPos, tankPos, dpsPos, bossCasting: true, bossCastActionId: AidBombsAway),
                party,
                [new CombatEvent(CombatEventKind.Headmarker, BossEntityId, IconGlupgloop, 38_200L, 1, 1UL, TargetObjectId: DpsAllyId)]);

            var hmFound = false;
            for (var i = 0; i < sink.Hazards.Length; i++)
            {
                if (sink.HazardMeta[i].ActionId == AidGlupgloop && sink.Hazards[i].Kind == HazardKind.Circle)
                {
                    hmFound = true;
                    Assert.Equal(8f, sink.Hazards[i].Param1);
                    Assert.Equal(8.1f, sink.Hazards[i].EndSec - tHm, 1);
                    Assert.True(sink.Hazards[i].StartSec >= sink.Hazards[i].EndSec - 0.5f);
                }
            }
            Assert.True(hmFound, "Expected Glupgloop bait circle from Headmarker 23.");

            // 5.1s later, 5534 starts casting (3.0s, TargetArea=true) at (5, -192).
            var castPos = new Vector3(5f, 0f, -192f);
            var tCast = Step(module, tracker, sink, 43_300L, ref frameIdx, selfPos,
                MakeActors(bossPos, tankPos, dpsPos, bossCasting: true, bossCastActionId: AidGlupgloop, bossCastRemainingMs: 3_000),
                party,
                [new CombatEvent(CombatEventKind.CastStarted, BossEntityId, AidGlupgloop, 43_300L, 2, 2UL) { EffectPositionYalms = castPos }]);

            var castFound = false;
            for (var i = 0; i < sink.Hazards.Length; i++)
            {
                if (sink.HazardMeta[i].ActionId == AidGlupgloop
                    && sink.Hazards[i].Kind == HazardKind.Circle
                    && Vector2.Distance(sink.Hazards[i].Origin, new Vector2(5f, -192f)) < 0.01f
                    && MathF.Abs((sink.Hazards[i].EndSec - tCast) - 3.0f) < 0.2f)
                {
                    castFound = true;
                    Assert.Equal(8f, sink.Hazards[i].Param1);
                }
            }
            Assert.True(castFound, "Expected Glupgloop locked ground circle with 3.0s Lumina duration.");

            // Cast finishes -> transient bait/cast circles clear.
            Step(module, tracker, sink, 46_300L, ref frameIdx, selfPos,
                MakeActors(bossPos, tankPos, dpsPos, bossCasting: true, bossCastActionId: AidBombsAway),
                party,
                [
                    new CombatEvent(CombatEventKind.CastFinished, BossEntityId, AidGlupgloop, 46_300L, 3, 3UL) { EffectPositionYalms = castPos },
                    new CombatEvent(CombatEventKind.ActionEffect, BossEntityId, AidGlupgloop, 46_300L, 4, 4UL) { EffectPositionYalms = castPos }
                ]);
            Assert.Equal(0, sink.Hazards.Length);

            // Acid puddle EObj 2004363 spawns -> persistent obstacle StartSec == nowSec.
            var tPuddle = Step(module, tracker, sink, 46_500L, ref frameIdx, selfPos,
                MakeActors(bossPos, tankPos, dpsPos, bossCasting: true, bossCastActionId: AidBombsAway, includePuddle: true, puddlePos: new Vector2(5f, -192f)),
                party,
                []);
            Assert.Equal(1, sink.Hazards.Length);
            Assert.Equal(HazardKind.Circle, sink.Hazards[0].Kind);
            Assert.Equal(8f, sink.Hazards[0].Param1);
            Assert.Equal(tPuddle, sink.Hazards[0].StartSec, 3);

            // ResetRun clears persistent puddle cleanly.
            module.ResetRun();
            tracker.Reset();
            sink.BeginFrame(0f);
            Step(module, tracker, sink, 47_000L, ref frameIdx, selfPos,
                MakeActors(bossPos, tankPos, dpsPos, bossCasting: true, bossCastActionId: AidBombsAway),
                party,
                []);
            Assert.Equal(0, sink.Hazards.Length);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void Gobstraight_AndRaidwideHints_EmitSuppressDuringCastAndReset()
    {
        using var loaded = LoadA5nScript(out var tempDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            var frameIdx = 1UL;
            var bossPos = new Vector2(0f, -190f);
            var selfPos = new Vector2(0f, -184f);
            var tankPos = new Vector2(0f, -196f);
            var dpsPos = new Vector2(8f, -190f);
            var party = MakeParty(selfPos, tankPos, dpsPos);

            // Boss targeting TankAllyId (not self) and not casting -> Gobstraight 40x2 line cleave emits.
            Step(module, tracker, sink, 10_000L, ref frameIdx, selfPos,
                MakeActors(bossPos, tankPos, dpsPos, bossTargetId: TankAllyId, bossCasting: false),
                party,
                []);
            Assert.Equal(1, sink.Hazards.Length);
            Assert.Equal(HazardKind.Rect, sink.Hazards[0].Kind);
            Assert.Equal(40f, sink.Hazards[0].Param1);
            Assert.Equal(2f, sink.Hazards[0].Param2);
            Assert.Equal(AidGobstraight, sink.HazardMeta[0].ActionId);

            // Boss casts Boost (5522, 6.0s) -> suppresses Gobstraight, emits raidwide hints for 5522 and resolve 5523.
            Step(module, tracker, sink, 20_000L, ref frameIdx, selfPos,
                MakeActors(bossPos, tankPos, dpsPos, bossTargetId: TankAllyId, bossCasting: true, bossCastActionId: AidBoost, bossCastRemainingMs: 6_000),
                party,
                [new CombatEvent(CombatEventKind.CastStarted, BossEntityId, AidBoost, 20_000L, 1, 1UL)]);
            Assert.Equal(0, sink.Hazards.Length);
            var rwBoost = sink.KnownRaidwideActionIds.ToArray();
            Assert.Contains(AidBoost, rwBoost);
            Assert.Contains(AidShockwaveToss, rwBoost);

            // Finish Boost, cast Shock Therapy (5532, 3.0s) -> emits raidwide hints for 5532 and resolve 5533.
            Step(module, tracker, sink, 26_000L, ref frameIdx, selfPos,
                MakeActors(bossPos, tankPos, dpsPos, bossTargetId: TankAllyId, bossCasting: false),
                party,
                [new CombatEvent(CombatEventKind.CastFinished, BossEntityId, AidBoost, 26_000L, 2, 2UL)]);
            Step(module, tracker, sink, 30_000L, ref frameIdx, selfPos,
                MakeActors(bossPos, tankPos, dpsPos, bossTargetId: TankAllyId, bossCasting: true, bossCastActionId: AidShockTherapyCast, bossCastRemainingMs: 3_000),
                party,
                [new CombatEvent(CombatEventKind.CastStarted, BossEntityId, AidShockTherapyCast, 30_000L, 3, 3UL)]);
            var rwShock = sink.KnownRaidwideActionIds.ToArray();
            Assert.Contains(AidShockTherapyCast, rwShock);
            Assert.Contains(AidShockTherapyResolve, rwShock);

            // Reset clears active hints cleanly.
            module.ResetRun();
            tracker.Reset();
            sink.BeginFrame(0f);
            Step(module, tracker, sink, 35_000L, ref frameIdx, selfPos,
                MakeActors(bossPos, tankPos, dpsPos, bossTargetId: TankAllyId, bossCasting: true, bossCastActionId: AidBombsAway),
                party,
                []);
            Assert.Empty(sink.KnownRaidwideActionIds.ToArray());
            Assert.Equal(0, sink.Hazards.Length);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }
}
