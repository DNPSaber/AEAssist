using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Mechanics;

/// <summary>
/// Unit regression tests for <c>m06nsugarriot</c> (AAC Cruiserweight M2 Normal, Territory 1258, CFC 1021):
/// verifies bounded Rect(100,100,20,20) arena, three-bucket ownership (excluding AutoHazardSensor AoEs,
/// NPC-to-boss visual tethers, and all M6S Savage IDs), explicit Lumina cast timings for Lightning Bolt (3s)
/// and Spray Pain (7s, SourceActor, 15 overlapping casts), Pudding Party multi-hit stack (Icon 305 + 42606),
/// dual Color Riot tankbusters (42609/42610 + Icon 342), Taste of Fire/Thunder &amp; Mousse Touch-Up headmarkers,
/// Mousse Mural raidwide hint, and ResetRun cleanup.
/// </summary>
public sealed class M06NSugarRiotMechanicsTests
{
    private const uint TerritoryM06N = 1258u;
    private const uint OidBoss = 0x4799u;
    private const uint OidHelper = 0x479Du;

    private const uint AidBurstPaint = 42581u;
    private const uint AidBurstHeaven = 42583u;
    private const uint AidRushSweetShot = 42585u;
    private const uint AidTasteOfFire = 42588u;
    private const uint AidTasteOfThunder = 42590u;
    private const uint AidLightningBolt = 42597u;
    private const uint AidSprayPain = 42603u;
    private const uint AidPuddingParty = 42606u;
    private const uint AidMousseMural = 42607u;
    private const uint AidWarmBomb = 42609u;
    private const uint AidCoolBomb = 42610u;
    private const uint AidMousseTouchUp = 42613u;

    private const uint IconMousseTouchUp = 139u;
    private const uint IconPuddingParty = 305u;
    private const uint IconColorRiotTankBuster = 342u;
    private const uint IconTasteOfFire = 588u;
    private const uint IconTasteOfThunder = 589u;

    private const uint TetherDoubleStyle1 = 319u;
    private const uint TetherDoubleStyle2 = 320u;
    private const uint TetherSingleStyle = 324u;
    private const uint TetherSugarscape = 337u;

    private const ulong SelfPlayerId = 0x1000_0001UL;
    private const ulong AllyPlayerId = 0x1000_0002UL;
    private const ulong BossEntityId = 0x4000_0100UL;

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
        tempCacheDir = Path.Combine(Path.GetTempPath(), $"ae4_m06nsugarriot_test_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempCacheDir);
        var scriptPath = Path.Combine(
            FindRepoRoot(), "data", "packs", "_official", "duties", "m06nsugarriot", "scripts", "M06nsugarriotEncounterScript.cs");
        var loaded = new EncounterScriptCompiler().CompileFromFiles([scriptPath], tempCacheDir);
        Assert.True(loaded.Succeeded, $"m06nsugarriot script compile failed: {loaded.ErrorSummary}");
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

    private static EntitySnapshot MakeEntity(
        ulong objectId,
        uint dataId,
        Vector2 posXZ,
        CombatEntityCategory category = CombatEntityCategory.Hostile,
        bool isTargetable = true,
        bool isHostile = true,
        bool isCasting = false,
        uint castActionId = 0u,
        long castRemainingMs = 0L,
        long castTotalMs = 0L,
        Vector3? castLocation = null,
        ulong? castTargetId = null,
        float facingRad = 0f) => new(
        ObjectId: objectId,
        DataId: dataId,
        Category: category,
        PositionYalms: new Vector3(posXZ.X, 0f, posXZ.Y),
        HitboxRadiusYalms: category == CombatEntityCategory.PartyMember ? 0.5f : 4f,
        FacingRadians: facingRad,
        IsMoving: false,
        IsCasting: isCasting,
        CastActionId: isCasting ? castActionId : null,
        CastRemainingMs: isCasting ? castRemainingMs : null,
        IsTargetable: isTargetable,
        IsHostile: isHostile,
        IsDead: false,
        InCombat: true,
        CurrentHp: category == CombatEntityCategory.PartyMember ? 220_000u : 10_000_000u,
        MaxHp: category == CombatEntityCategory.PartyMember ? 220_000u : 10_000_000u,
        CurrentMp: 0u,
        MaxMp: 0u,
        CurrentTargetObjectId: castTargetId)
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
        ref ulong frameIdx,
        Vector2 playerXZ,
        Vector2 allyXZ,
        EntitySnapshot[] entities,
        CombatEvent[] events)
    {
        var frame = new CombatFrame
        {
            Header = new CombatFrameHeader(nowMs, TerritoryM06N, frameIdx++),
            Player = new PlayerSnapshot(
                SelfPlayerId,
                JobId.Viper,
                100,
                new Vector3(playerXZ.X, 0f, playerXZ.Y),
                0f,
                150_000u,
                150_000u,
                10_000u,
                10_000u,
                false,
                false,
                null,
                null,
                false,
                true,
                BossEntityId)
            {
                Role = JobRole.MeleeDps
            },
            Entities = entities,
            Party = new PartyMemberSnapshot[]
            {
                new(0, SelfPlayerId, JobId.Viper, 100, 150_000u, 150_000u, 10_000u, 10_000u, false)
                {
                    Role = JobRole.MeleeDps,
                    PositionYalms = new Vector3(playerXZ.X, 0f, playerXZ.Y)
                },
                new(1, AllyPlayerId, JobId.Paladin, 100, 220_000u, 220_000u, 10_000u, 10_000u, false)
                {
                    Role = JobRole.Tank,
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
    public void BaseArenaIsBoundedRectAndOwnershipExcludesAutoSensedAndSavageIds()
    {
        var loaded = LoadScript(out var tempDir);
        try
        {
            var module = Assert.IsAssignableFrom<EcsEncounterModule>(loaded.Script);
            Assert.Equal("m06nsugarriot", module.DutyKey);
            Assert.Equal(TerritoryM06N, module.TerritoryId);

            // Base arena must be Rect(100, 100, 20, 20), never Unbounded.
            var bounds = module.CurrentBounds.ToArenaBounds();
            Assert.Equal(ArenaBoundsKind.Rect, bounds.Kind);
            Assert.Equal(new Vector2(100f, 100f), bounds.Center);
            Assert.Equal(20f, bounds.Param1, precision: 2);
            Assert.Equal(20f, bounds.Param2, precision: 2);
            Assert.True(bounds.ContainsRawPoint(new Vector2(100f, 100f)));
            Assert.True(bounds.ContainsRawPoint(new Vector2(81f, 119f)));
            Assert.False(bounds.ContainsRawPoint(new Vector2(79f, 100f)));
            Assert.False(bounds.ContainsRawPoint(new Vector2(121f, 100f)));

            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            ulong frameIdx = 1UL;
            var boss = MakeEntity(BossEntityId, OidBoss, new Vector2(100f, 95f), castTargetId: AllyPlayerId);
            var ally = MakeEntity(AllyPlayerId, 0u, new Vector2(100f, 90f), category: CombatEntityCategory.PartyMember, isHostile: false);
            Step(module, tracker, sink, 10_000L, ref frameIdx, new Vector2(100f, 105f), new Vector2(100f, 90f), [boss, ally], []);

            foreach (var aid in new[]
                     {
                         AidTasteOfFire, AidTasteOfThunder, AidLightningBolt, AidSprayPain,
                         AidPuddingParty, AidMousseMural, AidWarmBomb, AidCoolBomb, AidMousseTouchUp
                     })
            {
                Assert.True(ContainsId(sink.EngineOwnedActionIds, aid), $"Missing owned actionId {aid}");
            }

            foreach (var icon in new[]
                     {
                         IconMousseTouchUp, IconPuddingParty, IconColorRiotTankBuster,
                         IconTasteOfFire, IconTasteOfThunder
                     })
            {
                Assert.True(ContainsId(sink.EngineOwnedHeadmarkerIds, icon), $"Missing owned iconId {icon}");
            }

            // Auto-sensed AoEs with valid Omen stay out of owned buckets.
            Assert.False(ContainsId(sink.EngineOwnedActionIds, AidBurstPaint));
            Assert.False(ContainsId(sink.EngineOwnedActionIds, AidBurstHeaven));
            Assert.False(ContainsId(sink.EngineOwnedActionIds, AidRushSweetShot));

            // Visual NPC-to-boss tethers stay out of owned tether buckets.
            foreach (var tid in new[] { TetherDoubleStyle1, TetherDoubleStyle2, TetherSingleStyle, TetherSugarscape })
                Assert.False(ContainsId(sink.EngineOwnedTetherIds, tid), $"Unexpected owned tetherId {tid}");

            // Strict M6S Savage isolation: zero IDs in 42614..42690.
            var ownedActions = sink.EngineOwnedActionIds;
            for (var i = 0; i < ownedActions.Length; i++)
            {
                var owned = ownedActions[i];
                Assert.False(owned is >= 42614u and <= 42690u, $"Savage actionId leaked: {owned}");
                Assert.NotEqual(39468u, owned);
                Assert.NotEqual(39469u, owned);
            }
        }
        finally
        {
            loaded.Dispose();
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void LightningBoltAndSprayPainUseExplicitTimingsAndSourceActorOrigin()
    {
        var loaded = LoadScript(out var tempDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            ulong frameIdx = 1UL;
            var boss = MakeEntity(BossEntityId, OidBoss, new Vector2(100f, 95f), castTargetId: AllyPlayerId);
            var ally = MakeEntity(AllyPlayerId, 0u, new Vector2(100f, 90f), category: CombatEntityCategory.PartyMember, isHostile: false);

            ushort seq = 1;
            var evId = 1UL;
            var entities = new List<EntitySnapshot> { boss, ally };
            var events = new List<CombatEvent>
            {
                new(CombatEventKind.CastStarted, BossEntityId, AidLightningBolt, 10_000L, seq++, evId++)
                {
                    EffectPositionYalms = new Vector3(110f, 0f, 110f)
                }
            };

            // 15 concurrent Spray Pain (42603, ta=false, castSec=7s) casts must all survive without dropping wave 3.
            for (var i = 0; i < 15; i++)
            {
                var helperId = 0x4000_0300UL + (ulong)i;
                var pos = new Vector2(86f + (i % 5) * 6f, 92f + (i / 5) * 6f);
                entities.Add(MakeEntity(
                    helperId, OidHelper, pos, isTargetable: false,
                    isCasting: true, castActionId: AidSprayPain, castRemainingMs: 7_000L, castTotalMs: 7_000L,
                    castLocation: new Vector3(100f, 0f, 100f)));
                events.Add(new CombatEvent(CombatEventKind.CastStarted, helperId, AidSprayPain, 10_000L, seq++, evId++)
                {
                    EffectPositionYalms = new Vector3(100f, 0f, 100f)
                });
            }

            var t0 = Step(module, tracker, sink, 10_000L, ref frameIdx,
                new Vector2(100f, 105f), new Vector2(100f, 90f), entities.ToArray(), events.ToArray());

            var boltCount = 0;
            var sprayCount = 0;
            var foundFirstSprayAtSource = false;
            var hazards = sink.Hazards;
            var meta = sink.HazardMeta;
            for (var i = 0; i < hazards.Length; i++)
            {
                var aid = meta[i].ActionId;
                ref readonly var prim = ref hazards[i];
                if (aid == AidLightningBolt)
                {
                    boltCount++;
                    Assert.Equal(HazardKind.Circle, prim.Kind);
                    Assert.Equal(new Vector2(110f, 110f), prim.Origin);
                    Assert.Equal(4f, prim.Param1, precision: 2);
                    Assert.Equal(t0 + 3f, prim.EndSec, precision: 2);
                }
                else if (aid == AidSprayPain)
                {
                    sprayCount++;
                    Assert.Equal(HazardKind.Circle, prim.Kind);
                    Assert.Equal(10f, prim.Param1, precision: 2);
                    Assert.Equal(t0 + 7f, prim.EndSec, precision: 2);
                    if (prim.Origin == new Vector2(86f, 92f))
                        foundFirstSprayAtSource = true;
                }
            }

            Assert.Equal(1, boltCount);
            Assert.Equal(15, sprayCount);
            Assert.True(foundFirstSprayAtSource, "Spray Pain (ta=false) must anchor to SourceActor, not CastLocation.");

            // ResetRun clears all active hazards and restores bounded arena.
            module.ResetRun();
            Step(module, tracker, sink, 11_000L, ref frameIdx, new Vector2(100f, 105f), new Vector2(100f, 90f), [boss, ally], []);
            Assert.Equal(0, sink.Hazards.Length);
            Assert.Equal(ArenaBoundsKind.Rect, module.CurrentBounds.ToArenaBounds().Kind);
        }
        finally
        {
            loaded.Dispose();
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void PuddingPartyStackAndDualColorRiotTankbustersAndRaidwideEmitAndClear()
    {
        var loaded = LoadScript(out var tempDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            ulong frameIdx = 1UL;
            var boss = MakeEntity(BossEntityId, OidBoss, new Vector2(100f, 95f), castTargetId: AllyPlayerId);
            var ally = MakeEntity(AllyPlayerId, 0u, new Vector2(104f, 100f), category: CombatEntityCategory.PartyMember, isHostile: false);
            var actors = new[] { boss, ally };

            // 1. Mousse Mural raidwide hint + Pudding Party Icon 305 stack on ally.
            var t0 = Step(module, tracker, sink, 20_000L, ref frameIdx,
                new Vector2(100f, 105f), new Vector2(104f, 100f), actors,
                [
                    new CombatEvent(CombatEventKind.CastStarted, BossEntityId, AidMousseMural, 20_000L, 1, 1UL),
                    new CombatEvent(CombatEventKind.Headmarker, AllyPlayerId, IconPuddingParty, 20_000L, 2, 2UL, TargetObjectId: AllyPlayerId)
                ]);
            Assert.True(ContainsId(sink.KnownRaidwideActionIds, AidMousseMural));

            // Advance 250ms past stackConfirmationSec (0.2s) hysteresis.
            Step(module, tracker, sink, 20_250L, ref frameIdx,
                new Vector2(100f, 105f), new Vector2(104f, 100f), actors, []);
            Assert.True(sink.HasGoal, "Pudding Party Icon 305 must emit a StackOnAlly goal.");
            Assert.Equal(GoalHintKind.StackOnAlly, sink.LastGoalHintKind);
            Assert.Equal(new Vector2(104f, 100f), sink.Goal.TargetPosition);
            Assert.True(MathF.Abs(sink.Goal.MaxRangeYalms - 4.8f) < 0.05f, $"Expected MaxRangeYalms=4.8, got {sink.Goal.MaxRangeYalms}");

            // Resolve all 6 hits of Pudding Party (42606) and confirm stack clears cleanly.
            for (var hit = 1; hit <= 6; hit++)
            {
                var hitMs = 25_000L + hit * 1_000L;
                Step(module, tracker, sink, hitMs, ref frameIdx,
                    new Vector2(100f, 105f), new Vector2(104f, 100f), actors,
                    [new CombatEvent(CombatEventKind.ActionEffect, BossEntityId, AidPuddingParty, hitMs, (ushort)(10 + hit), 10UL + (ulong)hit, TargetObjectId: AllyPlayerId)]);
            }
            Assert.False(sink.HasGoal, "Pudding Party stack goal must clear after 6th resolve hit.");

            // 2. Dual Color Riot tankbusters: BOTH 42609 (Warm Bomb) and 42610 (Cool Bomb) must emit 4y/5s TB hazards.
            var tbMs = 35_000L;
            var tTb = Step(module, tracker, sink, tbMs, ref frameIdx,
                new Vector2(100f, 105f), new Vector2(108f, 92f),
                [boss, MakeEntity(AllyPlayerId, 0u, new Vector2(108f, 92f), category: CombatEntityCategory.PartyMember, isHostile: false)],
                [
                    new CombatEvent(CombatEventKind.CastStarted, BossEntityId, AidWarmBomb, tbMs, 20, 20UL, TargetObjectId: AllyPlayerId),
                    new CombatEvent(CombatEventKind.CastStarted, BossEntityId, AidCoolBomb, tbMs, 21, 21UL, TargetObjectId: AllyPlayerId),
                    new CombatEvent(CombatEventKind.Headmarker, AllyPlayerId, IconColorRiotTankBuster, tbMs, 22, 22UL, TargetObjectId: AllyPlayerId)
                ]);

            var hasWarm = false;
            var hasCool = false;
            var tbHazards = sink.Hazards;
            var tbMeta = sink.HazardMeta;
            for (var i = 0; i < tbHazards.Length; i++)
            {
                var aid = tbMeta[i].ActionId;
                if (aid == AidWarmBomb)
                {
                    hasWarm = true;
                    Assert.Equal(4f, tbHazards[i].Param1, precision: 2);
                    Assert.Equal(tTb + 5f, tbHazards[i].EndSec, precision: 2);
                }
                else if (aid == AidCoolBomb)
                {
                    hasCool = true;
                    Assert.Equal(4f, tbHazards[i].Param1, precision: 2);
                    Assert.Equal(tTb + 5f, tbHazards[i].EndSec, precision: 2);
                }
            }
            Assert.True(hasWarm, "Warm Bomb (42609) tankbuster hazard missing.");
            Assert.True(hasCool, "Cool Bomb (42610) tankbuster hazard missing.");

            Step(module, tracker, sink, tbMs + 5_000L, ref frameIdx,
                new Vector2(100f, 105f), new Vector2(108f, 92f),
                [boss, MakeEntity(AllyPlayerId, 0u, new Vector2(108f, 92f), category: CombatEntityCategory.PartyMember, isHostile: false)],
                [
                    new CombatEvent(CombatEventKind.CastFinished, BossEntityId, AidWarmBomb, tbMs + 5_000L, 23, 23UL, TargetObjectId: AllyPlayerId),
                    new CombatEvent(CombatEventKind.CastFinished, BossEntityId, AidCoolBomb, tbMs + 5_000L, 24, 24UL, TargetObjectId: AllyPlayerId)
                ]);
            Assert.Equal(0, sink.Hazards.Length);
            Assert.True(t0 >= 0f);
        }
        finally
        {
            loaded.Dispose();
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void SpreadAndStackCastComponentsUseExplicitDurationsAndSuppressHeadmarkers()
    {
        var loaded = LoadScript(out var tempDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            ulong frameIdx = 1UL;
            var boss = MakeEntity(BossEntityId, OidBoss, new Vector2(100f, 95f), castTargetId: AllyPlayerId);
            var ally = MakeEntity(AllyPlayerId, 0u, new Vector2(106f, 96f), category: CombatEntityCategory.PartyMember, isHostile: false);
            var actors = new[] { boss, ally };

            var t0 = Step(module, tracker, sink, 40_000L, ref frameIdx,
                new Vector2(100f, 105f), new Vector2(106f, 96f), actors,
                [
                    new CombatEvent(CombatEventKind.CastStarted, BossEntityId, AidTasteOfThunder, 40_000L, 1, 1UL, TargetObjectId: AllyPlayerId),
                    new CombatEvent(CombatEventKind.Headmarker, AllyPlayerId, IconTasteOfThunder, 40_000L, 2, 2UL, TargetObjectId: AllyPlayerId),
                    new CombatEvent(CombatEventKind.CastStarted, BossEntityId, AidMousseTouchUp, 40_000L, 3, 3UL, TargetObjectId: AllyPlayerId),
                    new CombatEvent(CombatEventKind.Headmarker, AllyPlayerId, IconMousseTouchUp, 40_000L, 4, 4UL, TargetObjectId: AllyPlayerId),
                    new CombatEvent(CombatEventKind.CastStarted, BossEntityId, AidTasteOfFire, 40_000L, 5, 5UL, TargetObjectId: AllyPlayerId),
                    new CombatEvent(CombatEventKind.Headmarker, AllyPlayerId, IconTasteOfFire, 40_000L, 6, 6UL, TargetObjectId: AllyPlayerId)
                ]);

            var foundThunder = false;
            var foundTouchUp = false;
            var hazards = sink.Hazards;
            var meta = sink.HazardMeta;
            for (var i = 0; i < hazards.Length; i++)
            {
                var aid = meta[i].ActionId;
                if (aid == AidTasteOfThunder)
                {
                    foundThunder = true;
                    Assert.Equal(t0 + 6f, hazards[i].EndSec, precision: 2);
                }
                else if (aid == AidMousseTouchUp)
                {
                    foundTouchUp = true;
                    Assert.Equal(t0 + 5f, hazards[i].EndSec, precision: 2);
                }
            }
            Assert.True(foundThunder, "Taste of Thunder (42590) spread hazard missing.");
            Assert.True(foundTouchUp, "Mousse Touch-Up (42613) spread hazard missing.");

            // Advance 250ms past EncounterMechanicSink stackConfirmationSec (0.2s) hysteresis.
            Step(module, tracker, sink, 40_250L, ref frameIdx,
                new Vector2(100f, 105f), new Vector2(106f, 96f), actors, []);
            Assert.True(sink.HasGoal, "Taste of Fire (42588) stack goal missing.");
            Assert.Equal(GoalHintKind.StackOnAlly, sink.LastGoalHintKind);
            Assert.True(MathF.Abs(sink.Goal.MaxRangeYalms - 4.8f) < 0.05f, $"Expected MaxRangeYalms=4.8, got {sink.Goal.MaxRangeYalms}");

            Step(module, tracker, sink, 46_000L, ref frameIdx,
                new Vector2(100f, 105f), new Vector2(106f, 96f), actors,
                [
                    new CombatEvent(CombatEventKind.CastFinished, BossEntityId, AidTasteOfThunder, 46_000L, 7, 7UL, TargetObjectId: AllyPlayerId),
                    new CombatEvent(CombatEventKind.CastFinished, BossEntityId, AidMousseTouchUp, 46_000L, 8, 8UL, TargetObjectId: AllyPlayerId),
                    new CombatEvent(CombatEventKind.ActionEffect, BossEntityId, AidTasteOfFire, 46_000L, 9, 9UL, TargetObjectId: AllyPlayerId)
                ]);
            Assert.Equal(0, sink.Hazards.Length);
            Assert.False(sink.HasGoal);
        }
        finally
        {
            loaded.Dispose();
            TryDeleteTempDir(tempDir);
        }
    }
}
