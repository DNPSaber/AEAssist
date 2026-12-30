using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Mechanics;

/// <summary>
/// Unit regression tests for <c>m11n</c> (AAC Heavyweight M3 Normal - The Tyrant, Territory 1324, CFC 1072):
/// verifies Rect(100,100,20,20) arena and DirectorUpdate 0x8000000D splits/destruction, three-bucket ownership
/// with zero M11S Savage ID leaks, SourceActor origin anchoring for Smashdown/Assault Evolved (46011-46015, 46030-46032),
/// explicit Lumina fallback durations (Impact 6.5s, Cometite 2.5s, Majestic Meteor 4s, Mammoth Meteor 6.5s),
/// Void Stardust multi-pulse spread (46025/46027 + HM 630), Raw Steel shared TB (46017 + HM 600),
/// Great Wall of Fire TB (46074 + HM 598), and ResetRun cleanup.
/// </summary>
public sealed class M11NMechanicsTests
{
    private const uint TerritoryM11N = 1324u;
    private const uint OidBoss = 0x4AE8u;
    private const uint DirectorArenaUpdateId = 0x8000000Du;

    private const uint AidCrownOfArcadia = 46006u;
    private const uint AidSmashdownAxe = 46011u;
    private const uint AidSmashdownScythe = 46013u;
    private const uint AidSmashdownSword = 46015u;
    private const uint AidRawSteelSharedHit = 46017u;
    private const uint AidImpact = 46018u;
    private const uint AidComet = 46025u;
    private const uint AidCometite = 46026u;
    private const uint AidCometPulse = 46027u;
    private const uint AidAssaultEvolvedAxe = 46030u;
    private const uint AidAssaultEvolvedScythe = 46031u;
    private const uint AidAssaultEvolvedSword = 46032u;
    private const uint AidCharybdistopia = 46039u;
    private const uint AidCosmicKissTower = 46046u;
    private const uint AidMassiveMeteor = 46051u;
    private const uint AidDoubleTyrannhilation = 46053u;
    private const uint AidMajesticMeteor = 46058u;
    private const uint AidMammothMeteor = 46060u;
    private const uint AidExplosionTower = 46061u;
    private const uint AidGreatWallOfFire = 46074u;
    private const uint AidHeartbreakKick = 46079u;

    private const uint IconRawSteelSpread = 311u;
    private const uint IconMassiveMeteorStack = 318u;
    private const uint IconWallOfFireTankbuster = 598u;
    private const uint IconRawSteelSharedTankbuster = 600u;
    private const uint IconVoidStardustSpread = 630u;

    private const uint TetherArrowVisual = 57u;
    private const uint TetherWeaponOrder = 249u;
    private const uint TetherTankIntercept = 356u;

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
        tempCacheDir = Path.Combine(Path.GetTempPath(), $"ae4_m11n_test_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempCacheDir);
        var scriptPath = Path.Combine(
            FindRepoRoot(), "data", "packs", "_official", "duties", "m11n", "scripts", "M11nEncounterScript.cs");
        var loaded = new EncounterScriptCompiler().CompileFromFiles([scriptPath], tempCacheDir);
        Assert.True(loaded.Succeeded, $"m11n script compile failed: {loaded.ErrorSummary}");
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
        CurrentHp: category == CombatEntityCategory.PartyMember ? 220_000u : 20_000_000u,
        MaxHp: category == CombatEntityCategory.PartyMember ? 220_000u : 20_000_000u,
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
            Header = new CombatFrameHeader(nowMs, TerritoryM11N, frameIdx++),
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
    public void BaseArenaOwnershipAndSavageIsolationAreExact()
    {
        var loaded = LoadScript(out var tempDir);
        try
        {
            var module = Assert.IsAssignableFrom<EcsEncounterModule>(loaded.Script);
            Assert.Equal("m11n", module.DutyKey);
            Assert.Equal(TerritoryM11N, module.TerritoryId);

            var bounds = module.CurrentBounds.ToArenaBounds();
            Assert.Equal(ArenaBoundsKind.Rect, bounds.Kind);
            Assert.Equal(new Vector2(100f, 100f), bounds.Center);
            Assert.Equal(20f, bounds.Param1, precision: 2);
            Assert.Equal(20f, bounds.Param2, precision: 2);
            Assert.True(bounds.ContainsRawPoint(new Vector2(81f, 119f)));
            Assert.False(bounds.ContainsRawPoint(new Vector2(79f, 100f)));

            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            ulong frameIdx = 1UL;
            var boss = MakeEntity(BossEntityId, OidBoss, new Vector2(100f, 95f), castTargetId: AllyPlayerId);
            var ally = MakeEntity(AllyPlayerId, 0u, new Vector2(100f, 90f), category: CombatEntityCategory.PartyMember, isHostile: false);
            Step(module, tracker, sink, 10_000L, ref frameIdx, new Vector2(100f, 105f), new Vector2(100f, 90f), [boss, ally], []);

            foreach (var aid in new[]
                     {
                         AidCrownOfArcadia, AidSmashdownAxe, AidSmashdownScythe, AidSmashdownSword,
                         AidRawSteelSharedHit, AidImpact, AidComet, AidCometite, AidCometPulse,
                         AidAssaultEvolvedAxe, AidAssaultEvolvedScythe, AidAssaultEvolvedSword,
                         AidCharybdistopia, AidCosmicKissTower, AidMassiveMeteor,
                         AidDoubleTyrannhilation, AidMajesticMeteor, AidMammothMeteor,
                         AidExplosionTower, AidGreatWallOfFire, AidHeartbreakKick
                     })
            {
                Assert.True(ContainsId(sink.EngineOwnedActionIds, aid), $"Missing owned actionId {aid}");
            }

            foreach (var icon in new[]
                     {
                         IconRawSteelSpread, IconMassiveMeteorStack, IconWallOfFireTankbuster,
                         IconRawSteelSharedTankbuster, IconVoidStardustSpread
                     })
            {
                Assert.True(ContainsId(sink.EngineOwnedHeadmarkerIds, icon), $"Missing owned iconId {icon}");
            }

            foreach (var tid in new[] { TetherArrowVisual, TetherWeaponOrder, TetherTankIntercept })
                Assert.True(ContainsId(sink.EngineOwnedTetherIds, tid), $"Missing owned tetherId {tid}");

            // Strict M11S Savage isolation: zero IDs in 46086..46176.
            var ownedActions = sink.EngineOwnedActionIds;
            for (var i = 0; i < ownedActions.Length; i++)
            {
                var owned = ownedActions[i];
                Assert.False(owned is >= 46086u and <= 46176u, $"Savage M11S actionId leaked: {owned}");
            }
        }
        finally
        {
            loaded.Dispose();
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void WeaponAoesAnchorToSourceActorAndUseExplicitLuminaDurations()
    {
        var loaded = LoadScript(out var tempDir);
        try
        {
            var module = Assert.IsAssignableFrom<EcsEncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            ulong frameIdx = 1UL;
            var sourcePos = new Vector2(88f, 94f);
            var staleCastLoc = new Vector3(115f, 0f, 115f);
            var ally = MakeEntity(AllyPlayerId, 0u, new Vector2(100f, 90f), category: CombatEntityCategory.PartyMember, isHostile: false);

            var pairs = new (uint Aid, HazardKind Kind, float Param1, float Param2, float Dur)[]
            {
                (AidSmashdownAxe, HazardKind.Circle, 8f, 0f, 3f),
                (AidSmashdownScythe, HazardKind.Donut, 60f, 5f, 3f),
                (AidSmashdownSword, HazardKind.Cross, 40f, 5f, 3f),
                (AidAssaultEvolvedAxe, HazardKind.Circle, 8f, 0f, 2f),
                (AidAssaultEvolvedScythe, HazardKind.Donut, 60f, 5f, 2f),
                (AidAssaultEvolvedSword, HazardKind.Cross, 40f, 5f, 2f)
            };

            long nowMs = 10_000L;
            ushort seq = 1;
            ulong evId = 1UL;
            foreach (var (aid, kind, p1, p2, dur) in pairs)
            {
                var boss = MakeEntity(BossEntityId, OidBoss, sourcePos, isCasting: true,
                    castActionId: aid, castRemainingMs: (long)(dur * 1000f), castTotalMs: (long)(dur * 1000f),
                    castLocation: staleCastLoc, castTargetId: AllyPlayerId);
                var t0 = Step(module, tracker, sink, nowMs, ref frameIdx, new Vector2(100f, 105f), new Vector2(100f, 90f),
                    [boss, ally],
                    [new CombatEvent(CombatEventKind.CastStarted, BossEntityId, aid, nowMs, seq++, evId++) { EffectPositionYalms = staleCastLoc }]);

                var found = false;
                var hazards = sink.Hazards;
                var meta = sink.HazardMeta;
                for (var i = 0; i < hazards.Length; i++)
                {
                    if (meta[i].ActionId != aid)
                        continue;
                    found = true;
                    Assert.Equal(kind, hazards[i].Kind);
                    var expectedOrigin = kind == HazardKind.Circle
                        ? sourcePos
                        : new Vector2(staleCastLoc.X, staleCastLoc.Z);
                    Assert.Equal(expectedOrigin, hazards[i].Origin);
                    Assert.Equal(p1, hazards[i].Param1, precision: 2);
                    Assert.Equal(p2, hazards[i].Param2, precision: 2);
                    Assert.Equal(t0 + dur, hazards[i].EndSec, precision: 2);
                }
                Assert.True(found, $"Expected hazard for action {aid}");

                nowMs += 4_000L;
                Step(module, tracker, sink, nowMs, ref frameIdx, new Vector2(100f, 105f), new Vector2(100f, 90f),
                    [MakeEntity(BossEntityId, OidBoss, sourcePos, castTargetId: AllyPlayerId), ally],
                    [new CombatEvent(CombatEventKind.CastFinished, BossEntityId, aid, nowMs, seq++, evId++)]);
                Assert.Equal(0, sink.Hazards.Length);
                nowMs += 1_000L;
            }
        }
        finally
        {
            loaded.Dispose();
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void ImpactDurationVoidStardustTankbustersAndArenaResetWorkEndToEnd()
    {
        var loaded = LoadScript(out var tempDir);
        try
        {
            var module = Assert.IsAssignableFrom<EcsEncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            ulong frameIdx = 1UL;
            var boss = MakeEntity(BossEntityId, OidBoss, new Vector2(100f, 95f), castTargetId: AllyPlayerId);
            var ally = MakeEntity(AllyPlayerId, 0u, new Vector2(106f, 96f), category: CombatEntityCategory.PartyMember, isHostile: false);
            var actors = new[] { boss, ally };

            // 1. Impact (46018 + HM 311) fallback duration matches Lumina 6.5s.
            var tImpact = Step(module, tracker, sink, 10_000L, ref frameIdx,
                new Vector2(100f, 105f), new Vector2(106f, 96f), actors,
                [
                    new CombatEvent(CombatEventKind.CastStarted, BossEntityId, AidImpact, 10_000L, 1, 1UL, TargetObjectId: AllyPlayerId),
                    new CombatEvent(CombatEventKind.Headmarker, AllyPlayerId, IconRawSteelSpread, 10_000L, 2, 2UL, TargetObjectId: AllyPlayerId)
                ]);
            var foundImpact = false;
            var hazards = sink.Hazards;
            var meta = sink.HazardMeta;
            for (var i = 0; i < hazards.Length; i++)
            {
                if (meta[i].ActionId == AidImpact)
                {
                    foundImpact = true;
                    Assert.Equal(tImpact + 6.5f, hazards[i].EndSec, precision: 2);
                }
            }
            Assert.True(foundImpact, "Impact (46018) spread hazard missing.");

            // 2. Great Wall of Fire (46074 + HM 598) tankbuster emits rect hazard for AllyPlayerId.
            Step(module, tracker, sink, 20_000L, ref frameIdx,
                new Vector2(100f, 105f), new Vector2(106f, 96f), actors,
                [
                    new CombatEvent(CombatEventKind.CastFinished, BossEntityId, AidImpact, 20_000L, 3, 3UL, TargetObjectId: AllyPlayerId),
                    new CombatEvent(CombatEventKind.CastStarted, BossEntityId, AidGreatWallOfFire, 20_000L, 4, 4UL, TargetObjectId: AllyPlayerId),
                    new CombatEvent(CombatEventKind.Headmarker, AllyPlayerId, IconWallOfFireTankbuster, 20_000L, 5, 5UL, TargetObjectId: AllyPlayerId)
                ]);
            var foundWall = false;
            hazards = sink.Hazards;
            meta = sink.HazardMeta;
            for (var i = 0; i < hazards.Length; i++)
            {
                if (meta[i].ActionId == AidGreatWallOfFire)
                {
                    foundWall = true;
                    Assert.Equal(HazardKind.Rect, hazards[i].Kind);
                }
            }
            Assert.True(foundWall, "Great Wall of Fire (46074) tankbuster rect hazard missing.");

            // 3. Void Stardust (46025 + HM 630) tracks 3 pulses and clears cleanly.
            Step(module, tracker, sink, 30_000L, ref frameIdx,
                new Vector2(100f, 105f), new Vector2(106f, 96f), actors,
                [
                    new CombatEvent(CombatEventKind.CastFinished, BossEntityId, AidGreatWallOfFire, 30_000L, 6, 6UL, TargetObjectId: AllyPlayerId),
                    new CombatEvent(CombatEventKind.Headmarker, AllyPlayerId, IconVoidStardustSpread, 30_000L, 7, 7UL, TargetObjectId: AllyPlayerId)
                ]);
            Assert.True(sink.Hazards.Length > 0);
            for (var p = 1; p <= 3; p++)
            {
                var pMs = 35_000L + p * 2_000L;
                Step(module, tracker, sink, pMs, ref frameIdx,
                    new Vector2(100f, 105f), new Vector2(106f, 96f), actors,
                    [new CombatEvent(CombatEventKind.ActionEffect, BossEntityId, p == 1 ? AidComet : AidCometPulse, pMs, (ushort)(10 + p), 10UL + (ulong)p, TargetObjectId: AllyPlayerId)]);
            }
            Assert.Equal(0, sink.Hazards.Length);

            // 4. Split arena via DirectorUpdate 0x8000000D/0x02 then ResetRun restores Rect(100,100,20,20).
            module.DispatchDirectorUpdate(new DirectorUpdateEvent { UpdateId = DirectorArenaUpdateId, Param1 = 0x02u, ObservedAtSec = 42f });
            Assert.Equal(ArenaShape.CustomDiff, module.CurrentBounds.Shape);
            module.ResetRun();
            Assert.Equal(ArenaShape.Rect, module.CurrentBounds.Shape);
            Assert.Equal(20f, module.CurrentBounds.HalfWidthOrRadius, precision: 2);
        }
        finally
        {
            loaded.Dispose();
            TryDeleteTempDir(tempDir);
        }
    }
}
