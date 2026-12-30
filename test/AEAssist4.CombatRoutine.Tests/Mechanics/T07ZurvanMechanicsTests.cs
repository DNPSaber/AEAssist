using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Mechanics;

/// <summary>
/// Unit regression tests for <c>t07zurvan</c> (Containment Bay Z1T9, Territory 637, CFC 223):
/// verifies real origin-centered Circle(0,0,20) bounds, three-bucket ownership (including manually owned
/// Mitigation 7731u, clean Omen/Gaze actions left to AutoHazardSensor, zero EX7 IDs),
/// explicit Lumina SimpleAoe durations (7741/7723 5.0s, 7711 3.6s, 7725 3.0s, 7732 2.0s),
/// boss-scoped Metal Cutter 7744u, HM 44u/62u components, and ResetRun cleanup.
/// </summary>
public sealed class T07ZurvanMechanicsTests
{
    private const uint TerritoryZurvan = 637u;
    private const uint OidZurvan = 0x1996u;
    private const uint OidWitAdd = 0x1997u;

    private const uint AidFlareStar = 7711u;
    private const uint AidSoarCharge1 = 7714u;
    private const uint AidSoarCharge2 = 7715u;
    private const uint AidFlameHalberd = 7716u;
    private const uint AidDemonicDive = 7717u;
    private const uint AidCiclicleDonut = 7723u;
    private const uint AidSouthernCross = 7725u;
    private const uint AidMeracydianMeteor = 7731u;
    private const uint AidComet = 7732u;
    private const uint AidTyrfing = 7735u;
    private const uint AidAddFlare = 7737u;
    private const uint AidAddMetalCutter = 7738u;
    private const uint AidWaveCannonNoOmen = 7741u;
    private const uint AidMetalCutter = 7744u;

    private const uint IconFlameHalberd = 44u;
    private const uint IconDemonicDiveStack = 62u;

    private const ulong SelfPlayerId = 0x1000_0001UL;
    private const ulong Ally1Id = 0x1000_0002UL;
    private const ulong BossEntityId = 0x4000_0100UL;
    private const ulong AddEntityId = 0x4000_0200UL;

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
        tempCacheDir = Path.Combine(Path.GetTempPath(), $"ae4_t07zurvan_test_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempCacheDir);
        var scriptPath = Path.Combine(
            FindRepoRoot(), "data", "packs", "_official", "duties", "t07zurvan", "scripts", "T07zurvanEncounterScript.cs");
        var compiler = new EncounterScriptCompiler();
        var loaded = compiler.CompileFromFiles([scriptPath], tempCacheDir);
        Assert.True(loaded.Succeeded, $"t07zurvan script compile failed: {loaded.ErrorSummary}");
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

    private static EntitySnapshot MakeNpc(
        ulong entityId,
        uint dataId,
        Vector2 posXZ,
        float facingRad = 0f,
        ulong? currentTargetObjectId = null) => new(
        ObjectId: entityId,
        DataId: dataId,
        Category: CombatEntityCategory.Hostile,
        PositionYalms: new Vector3(posXZ.X, 0f, posXZ.Y),
        HitboxRadiusYalms: 3f,
        FacingRadians: facingRad,
        IsMoving: false,
        IsCasting: false,
        CastActionId: null,
        CastRemainingMs: null,
        IsTargetable: true,
        IsHostile: true,
        IsDead: false,
        InCombat: true,
        CurrentHp: 2_000_000u,
        MaxHp: 2_000_000u,
        CurrentMp: 0u,
        MaxMp: 0u,
        CurrentTargetObjectId: currentTargetObjectId ?? SelfPlayerId)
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
            Header = new CombatFrameHeader(nowMs, TerritoryZurvan, frameIdx++),
            Player = new PlayerSnapshot(
                ObjectId: SelfPlayerId,
                JobId: JobId.Paladin,
                Level: 60,
                PositionYalms: new Vector3(playerXZ.X, 0f, playerXZ.Y),
                FacingRadians: 0f,
                CurrentHp: 24_000u,
                MaxHp: 24_000u,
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
                new(0, SelfPlayerId, JobId.Paladin, 60, 24_000u, 24_000u, 10_000u, 10_000u, false)
                {
                    Role = JobRole.Tank,
                    PositionYalms = new Vector3(playerXZ.X, 0f, playerXZ.Y)
                },
                new(1, Ally1Id, JobId.WhiteMage, 60, 17_000u, 17_000u, 10_000u, 10_000u, false)
                {
                    Role = JobRole.Healer,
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
    public void OwnedIds_AndBounds_LeaveOmenGazeUnowned_ExcludeEx7Ids()
    {
        using var loaded = LoadScript(out var tempDir);
        try
        {
            var module = Assert.IsAssignableFrom<EcsEncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            ulong frameIdx = 1UL;

            Step(module, tracker, sink, 1_000L, ref frameIdx,
                new Vector2(0f, 6f), new Vector2(8f, 0f),
                new EntitySnapshot[] { MakeNpc(BossEntityId, OidZurvan, new Vector2(0f, 0f)) },
                Array.Empty<CombatEvent>());

            var bounds = sink.ArenaBounds;
            Assert.Equal(ArenaBoundsKind.Circle, bounds.Kind);
            Assert.Equal(new Vector2(0f, 0f), bounds.Center);
            Assert.Equal(20f, bounds.Param1, 2);
            Assert.True(bounds.ContainsRawPoint(new Vector2(19f, 0f)));
            Assert.False(bounds.ContainsRawPoint(new Vector2(21f, 0f)));

            uint[] expectedOwned =
            [
                AidFlareStar, AidSoarCharge1, AidSoarCharge2, AidFlameHalberd, AidDemonicDive,
                AidCiclicleDonut, AidSouthernCross, AidMeracydianMeteor, AidComet, AidTyrfing,
                AidAddFlare, AidAddMetalCutter, AidWaveCannonNoOmen, AidMetalCutter,
                7710u, 7712u, 7713u, 7718u, 7719u, 7720u, 7724u, 7726u, 7727u, 7728u, 7729u, 7730u, 7736u, 7739u
            ];
            for (var i = 0; i < expectedOwned.Length; i++)
                Assert.True(ContainsId(sink.EngineOwnedActionIds, expectedOwned[i]), $"Missing owned ActionId {expectedOwned[i]}");

            // Clean Omen/Gaze actions and auto-attack 7742u intentionally left unowned.
            uint[] unownedIds = [7721u, 7722u, 7734u, 7740u, 7742u];
            for (var i = 0; i < unownedIds.Length; i++)
                Assert.False(ContainsId(sink.EngineOwnedActionIds, unownedIds[i]), $"ActionId {unownedIds[i]} should stay unowned");

            // EX7-only IDs must never leak into Normal script.
            uint[] ex7Ids = [7247u, 7257u, 7258u, 7259u, 7261u, 7268u, 7279u, 7280u, 7282u, 7283u, 7743u];
            for (var i = 0; i < ex7Ids.Length; i++)
                Assert.False(ContainsId(sink.EngineOwnedActionIds, ex7Ids[i]), $"EX7 ID {ex7Ids[i]} leaked");

            Assert.True(ContainsId(sink.EngineOwnedHeadmarkerIds, IconFlameHalberd));
            Assert.True(ContainsId(sink.EngineOwnedHeadmarkerIds, IconDemonicDiveStack));
            Assert.Equal(0, sink.EngineOwnedTetherIds.Length);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void SimpleAoe_UsesVerifiedLuminaDurations_AndClearsOnCastFinished()
    {
        using var loaded = LoadScript(out var tempDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            ulong frameIdx = 1UL;
            ulong seq = 1UL;

            var nowSec = Step(module, tracker, sink, 10_000L, ref frameIdx,
                new Vector2(0f, 6f), new Vector2(8f, 0f),
                new EntitySnapshot[] { MakeNpc(BossEntityId, OidZurvan, new Vector2(0f, 0f)) },
                [
                    new CombatEvent(CombatEventKind.CastStarted, BossEntityId, AidWaveCannonNoOmen, 10_000L, 0, seq++, TargetObjectId: BossEntityId)
                    {
                        EffectPositionYalms = new Vector3(0f, 0f, 0f)
                    },
                    new CombatEvent(CombatEventKind.CastStarted, BossEntityId, AidCiclicleDonut, 10_000L, 0, seq++, TargetObjectId: BossEntityId)
                    {
                        EffectPositionYalms = new Vector3(0f, 0f, 0f)
                    },
                    new CombatEvent(CombatEventKind.CastStarted, BossEntityId, AidFlareStar, 10_000L, 0, seq++, TargetObjectId: Ally1Id)
                    {
                        EffectPositionYalms = new Vector3(5f, 0f, 2f)
                    },
                    new CombatEvent(CombatEventKind.CastStarted, BossEntityId, AidSouthernCross, 10_000L, 0, seq++, TargetObjectId: Ally1Id)
                    {
                        EffectPositionYalms = new Vector3(-4f, 0f, -2f)
                    },
                    new CombatEvent(CombatEventKind.CastStarted, BossEntityId, AidComet, 10_000L, 0, seq++, TargetObjectId: Ally1Id)
                    {
                        EffectPositionYalms = new Vector3(2f, 0f, -6f)
                    }
                ]);

            var matched = 0;
            for (var i = 0; i < sink.Hazards.Length; i++)
            {
                var h = sink.Hazards[i];
                var dur = h.EndSec - nowSec;
                switch (sink.HazardMeta[i].ActionId)
                {
                    case AidWaveCannonNoOmen:
                        Assert.Equal(HazardKind.Rect, h.Kind);
                        Assert.Equal(5.0f, dur, 2);
                        matched++;
                        break;
                    case AidCiclicleDonut:
                        Assert.Equal(HazardKind.Donut, h.Kind);
                        Assert.Equal(20f, h.Param1, 2);
                        Assert.Equal(10f, h.Param2, 2);
                        Assert.Equal(5.0f, dur, 2);
                        matched++;
                        break;
                    case AidFlareStar:
                        Assert.Equal(3.6f, dur, 2);
                        matched++;
                        break;
                    case AidSouthernCross:
                        Assert.Equal(3.0f, dur, 2);
                        matched++;
                        break;
                    case AidComet:
                        Assert.Equal(2.0f, dur, 2);
                        matched++;
                        break;
                }
            }
            Assert.Equal(5, matched);

            Step(module, tracker, sink, 15_000L, ref frameIdx,
                new Vector2(0f, 6f), new Vector2(8f, 0f),
                new EntitySnapshot[] { MakeNpc(BossEntityId, OidZurvan, new Vector2(0f, 0f)) },
                [
                    new CombatEvent(CombatEventKind.CastFinished, BossEntityId, AidWaveCannonNoOmen, 15_000L, 0, seq++, TargetObjectId: BossEntityId),
                    new CombatEvent(CombatEventKind.CastFinished, BossEntityId, AidCiclicleDonut, 15_000L, 0, seq++, TargetObjectId: BossEntityId),
                    new CombatEvent(CombatEventKind.CastFinished, BossEntityId, AidFlareStar, 15_000L, 0, seq++, TargetObjectId: Ally1Id),
                    new CombatEvent(CombatEventKind.CastFinished, BossEntityId, AidSouthernCross, 15_000L, 0, seq++, TargetObjectId: Ally1Id),
                    new CombatEvent(CombatEventKind.CastFinished, BossEntityId, AidComet, 15_000L, 0, seq++, TargetObjectId: Ally1Id)
                ]);

            Assert.Equal(0, sink.Hazards.Length);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void MetalCutter_IsBossScoped_AndIconsResetCleanly()
    {
        using var loaded = LoadScript(out var tempDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            ulong frameIdx = 1UL;
            ulong seq = 1UL;

            // Add targeting ally emits add cleaves (7737/7738) but NOT boss 7744u.
            Step(module, tracker, sink, 20_000L, ref frameIdx,
                new Vector2(-5f, 5f), new Vector2(8f, 0f),
                new EntitySnapshot[] { MakeNpc(AddEntityId, OidWitAdd, new Vector2(2f, 0f), currentTargetObjectId: Ally1Id) },
                Array.Empty<CombatEvent>());

            var hasAddCutter = false;
            for (var i = 0; i < sink.Hazards.Length; i++)
            {
                Assert.NotEqual(AidMetalCutter, sink.HazardMeta[i].ActionId);
                if (sink.HazardMeta[i].ActionId == AidAddMetalCutter)
                    hasAddCutter = true;
            }
            Assert.True(hasAddCutter, "Expected OidWitAdd to emit 7738u.");

            // Boss targeting ally emits 7744u; icons 44u and 62u produce spread + stack goal.
            Step(module, tracker, sink, 21_000L, ref frameIdx,
                new Vector2(-5f, 5f), new Vector2(8f, 0f),
                new EntitySnapshot[] { MakeNpc(BossEntityId, OidZurvan, new Vector2(0f, 0f), currentTargetObjectId: Ally1Id) },
                [
                    new CombatEvent(CombatEventKind.Headmarker, BossEntityId, IconFlameHalberd, 21_000L, 0, seq++, TargetObjectId: Ally1Id),
                    new CombatEvent(CombatEventKind.Headmarker, BossEntityId, IconDemonicDiveStack, 21_000L, 0, seq++, TargetObjectId: Ally1Id)
                ]);

            var hasBossCutter = false;
            var hasSpread = false;
            for (var i = 0; i < sink.Hazards.Length; i++)
            {
                if (sink.HazardMeta[i].ActionId == AidMetalCutter)
                    hasBossCutter = true;
                else if (sink.HazardMeta[i].ActionId == AidFlameHalberd)
                    hasSpread = true;
            }
            Assert.True(hasBossCutter, "Expected OidZurvan to emit 7744u.");
            Assert.True(hasSpread, "Expected HM 44u spread hazard (7716u).");
            Assert.True(sink.HasGoal);
            Assert.Equal(5.6f, sink.Goal.MaxRangeYalms, 2);

            module.ResetRun();
            Step(module, tracker, sink, 22_000L, ref frameIdx,
                new Vector2(-5f, 5f), new Vector2(8f, 0f),
                new EntitySnapshot[] { MakeNpc(BossEntityId, OidZurvan, new Vector2(0f, 0f)) },
                Array.Empty<CombatEvent>());

            Assert.False(sink.HasGoal);
            Assert.Equal(0, sink.Hazards.Length);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }
}
