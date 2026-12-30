using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Mechanics;

/// <summary>
/// Unit regression tests for <c>t_enuo_1361</c> (The Unmaking Normal, Territory 1361, CFC 1115):
/// verifies Circle(100,100,20) base arena, three-bucket ownership with zero EX75 overlap,
/// SourceActor origin anchoring and explicit Lumina durations for Void Impact (50667, 8s) and Void Wave (49958, 3s),
/// CastLocation origin and explicit Lumina durations for Meltdown Static (49963, 5s), Meltdown Spread (49964, 5s, HM 558),
/// Dark Holy Stack (49968, 5s, HM 161), and ResetRun cleanup.
/// </summary>
public sealed class TEnuo1361MechanicsTests
{
    private const uint TerritoryEnuoNormal = 1361u;
    private const uint OidEnuo = 19897u;

    private const uint AidAlmagest = 49928u;
    private const uint AidVoidExpansionBig = 49933u;
    private const uint AidVoidExpansionSmall = 49934u;
    private const uint AidChaseInstant = 49940u;
    private const uint AidTorrentArc3 = 49948u;
    private const uint AidVoidVortexHit = 49949u;
    private const uint AidChaosTorrentCone = 49953u;
    private const uint AidVoidWaveLine = 49958u;
    private const uint AidLightlessWorld = 49959u;
    private const uint AidMeltdownVisual = 49962u;
    private const uint AidMeltdownStatic = 49963u;
    private const uint AidMeltdownSpread = 49964u;
    private const uint AidDeepFreezeHit = 49966u;
    private const uint AidDarkHolyStack = 49968u;
    private const uint AidDimensionZeroHits = 49970u;
    private const uint AidMeteorain = 49971u;
    private const uint AidVoidBigImpact = 49981u;
    private const uint AidChaseCast = 48474u;
    private const uint AidVoidImpactCircle = 50667u;

    private const uint IconNaughtHuntTarget = 172u;
    private const uint IconDarkHolyStack = 161u;
    private const uint IconDeepFreezeFlare = 327u;
    private const uint IconMeltdownSpread = 558u;
    private const uint IconDimensionZeroTarget = 719u;

    private const uint TetherAdd1 = 284u;
    private const uint TetherExpansion1 = 391u;
    private const uint TetherExpansion2 = 392u;
    private const uint TetherNaughtHuntFirst = 404u;
    private const uint TetherNaughtHuntJump = 405u;
    private const uint TetherAdd2 = 425u;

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
        tempCacheDir = Path.Combine(Path.GetTempPath(), $"ae4_t_enuo_1361_test_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempCacheDir);
        var scriptPath = Path.Combine(
            FindRepoRoot(), "data", "packs", "_official", "duties", "t_enuo_1361", "scripts", "TEnuo1361EncounterScript.cs");
        var loaded = new EncounterScriptCompiler().CompileFromFiles([scriptPath], tempCacheDir);
        Assert.True(loaded.Succeeded, $"t_enuo_1361 script compile failed: {loaded.ErrorSummary}");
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
        CurrentHp: category == CombatEntityCategory.PartyMember ? 220_000u : 25_000_000u,
        MaxHp: category == CombatEntityCategory.PartyMember ? 220_000u : 25_000_000u,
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
            Header = new CombatFrameHeader(nowMs, TerritoryEnuoNormal, frameIdx++),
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
    public void BaseArenaOwnershipAndEx75IsolationAreExact()
    {
        var loaded = LoadScript(out var tempDir);
        try
        {
            var module = Assert.IsAssignableFrom<EcsEncounterModule>(loaded.Script);
            Assert.Equal("t_enuo_1361", module.DutyKey);
            Assert.Equal(TerritoryEnuoNormal, module.TerritoryId);

            var bounds = module.CurrentBounds.ToArenaBounds();
            Assert.Equal(ArenaBoundsKind.Circle, bounds.Kind);
            Assert.Equal(new Vector2(100f, 100f), bounds.Center);
            Assert.Equal(20f, bounds.Param1, precision: 2);
            Assert.True(bounds.ContainsRawPoint(new Vector2(100f, 119f)));
            Assert.False(bounds.ContainsRawPoint(new Vector2(100f, 121f)));

            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            ulong frameIdx = 1UL;
            var boss = MakeEntity(BossEntityId, OidEnuo, new Vector2(100f, 95f), castTargetId: AllyPlayerId);
            var ally = MakeEntity(AllyPlayerId, 0u, new Vector2(100f, 90f), category: CombatEntityCategory.PartyMember, isHostile: false);
            Step(module, tracker, sink, 10_000L, ref frameIdx, new Vector2(100f, 105f), new Vector2(100f, 90f), [boss, ally], []);

            foreach (var aid in new[]
                     {
                         AidAlmagest, AidVoidExpansionBig, AidVoidExpansionSmall, AidChaseInstant,
                         AidTorrentArc3, AidVoidVortexHit, AidChaosTorrentCone, AidVoidWaveLine,
                         AidLightlessWorld, AidMeltdownVisual, AidMeltdownStatic, AidMeltdownSpread,
                         AidDeepFreezeHit, AidDarkHolyStack, AidDimensionZeroHits, AidMeteorain,
                         AidVoidBigImpact, AidChaseCast, AidVoidImpactCircle
                     })
            {
                Assert.True(ContainsId(sink.EngineOwnedActionIds, aid), $"Missing owned actionId {aid}");
            }

            foreach (var icon in new[]
                     {
                         IconNaughtHuntTarget, IconDarkHolyStack, IconDeepFreezeFlare,
                         IconMeltdownSpread, IconDimensionZeroTarget
                     })
            {
                Assert.True(ContainsId(sink.EngineOwnedHeadmarkerIds, icon), $"Missing owned iconId {icon}");
            }

            foreach (var tid in new[]
                     {
                         TetherAdd1, TetherExpansion1, TetherExpansion2,
                         TetherNaughtHuntFirst, TetherNaughtHuntJump, TetherAdd2
                     })
            {
                Assert.True(ContainsId(sink.EngineOwnedTetherIds, tid), $"Missing owned tetherId {tid}");
            }

            // Strict EX75 isolation: zero 50000/50001 arc IDs leaked.
            Assert.False(ContainsId(sink.EngineOwnedActionIds, 50000u));
            Assert.False(ContainsId(sink.EngineOwnedActionIds, 50001u));
        }
        finally
        {
            loaded.Dispose();
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void VoidImpactAndVoidWaveAnchorToSourceActorWithExplicitLuminaDurations()
    {
        var loaded = LoadScript(out var tempDir);
        try
        {
            var module = Assert.IsAssignableFrom<EcsEncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            ulong frameIdx = 1UL;
            var sourcePos = new Vector2(88f, 92f);
            var staleCastLoc = new Vector3(118f, 0f, 118f);
            var ally = MakeEntity(AllyPlayerId, 0u, new Vector2(100f, 90f), category: CombatEntityCategory.PartyMember, isHostile: false);

            var boss = MakeEntity(BossEntityId, OidEnuo, sourcePos, castTargetId: AllyPlayerId);
            var t0 = Step(module, tracker, sink, 10_000L, ref frameIdx,
                new Vector2(100f, 105f), new Vector2(100f, 90f),
                [boss, ally],
                [
                    new CombatEvent(CombatEventKind.CastStarted, BossEntityId, AidVoidImpactCircle, 10_000L, 1, 1UL) { EffectPositionYalms = staleCastLoc },
                    new CombatEvent(CombatEventKind.CastStarted, BossEntityId, AidVoidWaveLine, 10_000L, 2, 2UL) { EffectPositionYalms = staleCastLoc }
                ]);

            var foundImpact = false;
            var foundWave = false;
            var hazards = sink.Hazards;
            var meta = sink.HazardMeta;
            for (var i = 0; i < hazards.Length; i++)
            {
                if (meta[i].ActionId == AidVoidImpactCircle)
                {
                    foundImpact = true;
                    Assert.Equal(HazardKind.Circle, hazards[i].Kind);
                    Assert.Equal(sourcePos, hazards[i].Origin);
                    Assert.Equal(10f, hazards[i].Param1, precision: 2);
                    Assert.Equal(t0 + 8f, hazards[i].EndSec, precision: 2);
                }
                else if (meta[i].ActionId == AidVoidWaveLine)
                {
                    foundWave = true;
                    Assert.Equal(HazardKind.Rect, hazards[i].Kind);
                    Assert.Equal(new Vector2(staleCastLoc.X, staleCastLoc.Z), hazards[i].Origin);
                    Assert.Equal(t0 + 3f, hazards[i].EndSec, precision: 2);
                }
            }
            Assert.True(foundImpact, "Void Impact (50667) must anchor to SourceActor with 8s fallback duration.");
            Assert.True(foundWave, "Void Wave (49958) must anchor to SourceActor with 3s fallback duration.");

            module.ResetRun();
            Step(module, tracker, sink, 11_000L, ref frameIdx, new Vector2(100f, 105f), new Vector2(100f, 90f), [boss, ally], []);
            Assert.Equal(0, sink.Hazards.Length);
        }
        finally
        {
            loaded.Dispose();
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void MeltdownAndDarkHolyUseExplicitFiveSecondDurationsAndHeadmarkers()
    {
        var loaded = LoadScript(out var tempDir);
        try
        {
            var module = Assert.IsAssignableFrom<EcsEncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            ulong frameIdx = 1UL;
            var boss = MakeEntity(BossEntityId, OidEnuo, new Vector2(100f, 95f), castTargetId: AllyPlayerId);
            var ally = MakeEntity(AllyPlayerId, 0u, new Vector2(106f, 96f), category: CombatEntityCategory.PartyMember, isHostile: false);
            var actors = new[] { boss, ally };

            var t0 = Step(module, tracker, sink, 20_000L, ref frameIdx,
                new Vector2(100f, 105f), new Vector2(106f, 96f), actors,
                [
                    new CombatEvent(CombatEventKind.CastStarted, BossEntityId, AidMeltdownStatic, 20_000L, 1, 1UL) { EffectPositionYalms = new Vector3(112f, 0f, 108f) },
                    new CombatEvent(CombatEventKind.CastStarted, BossEntityId, AidMeltdownSpread, 20_000L, 2, 2UL, TargetObjectId: AllyPlayerId),
                    new CombatEvent(CombatEventKind.Headmarker, AllyPlayerId, IconMeltdownSpread, 20_000L, 3, 3UL, TargetObjectId: AllyPlayerId),
                    new CombatEvent(CombatEventKind.CastStarted, BossEntityId, AidDarkHolyStack, 20_000L, 4, 4UL, TargetObjectId: AllyPlayerId),
                    new CombatEvent(CombatEventKind.Headmarker, AllyPlayerId, IconDarkHolyStack, 20_000L, 5, 5UL, TargetObjectId: AllyPlayerId)
                ]);

            var foundStatic = false;
            var foundSpread = false;
            var hazards = sink.Hazards;
            var meta = sink.HazardMeta;
            for (var i = 0; i < hazards.Length; i++)
            {
                if (meta[i].ActionId == AidMeltdownStatic)
                {
                    foundStatic = true;
                    Assert.Equal(new Vector2(112f, 108f), hazards[i].Origin);
                    Assert.Equal(5f, hazards[i].Param1, precision: 2);
                    Assert.Equal(t0 + 5f, hazards[i].EndSec, precision: 2);
                }
                else if (meta[i].ActionId == AidMeltdownSpread)
                {
                    foundSpread = true;
                    Assert.Equal(t0 + 5f, hazards[i].EndSec, precision: 2);
                }
            }
            Assert.True(foundStatic, "Meltdown Static (49963) must use CastLocation and 5s duration.");
            Assert.True(foundSpread, "Meltdown Spread (49964) must use 5s duration.");

            // Advance 250ms past stackConfirmationSec (0.2s) hysteresis.
            Step(module, tracker, sink, 20_250L, ref frameIdx,
                new Vector2(100f, 105f), new Vector2(106f, 96f), actors, []);
            Assert.True(sink.HasGoal, "Dark Holy (49968 + HM 161) must emit a StackOnAlly goal.");
            Assert.Equal(GoalHintKind.StackOnAlly, sink.LastGoalHintKind);
            Assert.True(MathF.Abs(sink.Goal.MaxRangeYalms - 4.8f) < 0.05f, $"Expected MaxRangeYalms=4.8, got {sink.Goal.MaxRangeYalms}");

            // Clean exit on resolve.
            Step(module, tracker, sink, 25_000L, ref frameIdx,
                new Vector2(100f, 105f), new Vector2(106f, 96f), actors,
                [
                    new CombatEvent(CombatEventKind.CastFinished, BossEntityId, AidMeltdownStatic, 25_000L, 6, 6UL),
                    new CombatEvent(CombatEventKind.CastFinished, BossEntityId, AidMeltdownSpread, 25_000L, 7, 7UL, TargetObjectId: AllyPlayerId),
                    new CombatEvent(CombatEventKind.ActionEffect, BossEntityId, AidDarkHolyStack, 25_000L, 8, 8UL, TargetObjectId: AllyPlayerId)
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
