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

    private static EntitySnapshot MakeEventObj(
        ulong entityId,
        uint dataId,
        Vector2 posXZ,
        byte eventState = 0) => new(
        ObjectId: entityId,
        DataId: dataId,
        Category: CombatEntityCategory.Friendly,
        PositionYalms: new Vector3(posXZ.X, 0f, posXZ.Y),
        HitboxRadiusYalms: 2f,
        FacingRadians: 0f,
        IsMoving: false,
        IsCasting: false,
        CastActionId: null,
        CastRemainingMs: null,
        IsTargetable: false,
        IsHostile: false,
        IsDead: false,
        InCombat: true,
        CurrentHp: null,
        MaxHp: null,
        CurrentMp: null,
        MaxMp: null,
        CurrentTargetObjectId: null)
    {
        ObjectKind = EntityObjectKind.EventObj,
        EventState = eventState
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
        CombatEvent[] events,
        StatusSnapshot[]? statuses = null)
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
            Statuses = statuses ?? Array.Empty<StatusSnapshot>(),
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

    private const uint AidPurge = 7712u;
    private const ulong PlatformEEntityId = 0x5000_0001UL;
    private const ulong PlatformNEntityId = 0x5000_0002UL;
    private const ulong PlatformWEntityId = 0x5000_0003UL;

    private static int CountHazardsForAction(EncounterMechanicSink sink, uint actionId)
    {
        var count = 0;
        for (var i = 0; i < sink.Hazards.Length; i++)
        {
            if (sink.HazardMeta[i].ActionId == actionId)
                count++;
        }
        return count;
    }

    private static HazardPrimitive FindSingleHazardForAction(EncounterMechanicSink sink, uint actionId)
    {
        HazardPrimitive found = default;
        var count = 0;
        for (var i = 0; i < sink.Hazards.Length; i++)
        {
            if (sink.HazardMeta[i].ActionId != actionId)
                continue;
            found = sink.Hazards[i];
            count++;
        }
        Assert.Equal(1, count);
        return found;
    }

    [Fact]
    public void Platforms_CrackCollapseAndEStateRestore_EmitSectorCones_GateP1Cleave_AndResetCleanly()
    {
        using var loaded = LoadScript(out var tempDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            ulong frameIdx = 1UL;
            ulong seq = 1UL;

            var entities = new[]
            {
                MakeNpc(BossEntityId, OidZurvan, Vector2.Zero, currentTargetObjectId: Ally1Id),
                MakeEventObj(PlatformEEntityId, 2007690u, new Vector2(-12.141f, 4.715f)),
                MakeEventObj(PlatformNEntityId, 2007691u, new Vector2(5.404f, -14.763f)),
                MakeEventObj(PlatformWEntityId, 2007692u, new Vector2(14.97f, -2.525f))
            };

            // Initial state: boss P1 cleave cone emitted (boss targets ally MT), no platform cones.
            Step(module, tracker, sink, 10_000L, ref frameIdx, new Vector2(-0.63f, 14.49f), new Vector2(5.8f, 2.3f), entities, Array.Empty<CombatEvent>());
            Assert.Equal(1, CountHazardsForAction(sink, AidMetalCutter));
            Assert.Equal(0, CountHazardsForAction(sink, AidPurge));

            // Platform E crack EAnim (state 0x00040008 -> p1=4, p2=8): delayed-snapshot 90-degree cone (+90 deg = +X) lasting 5s.
            var nowSec = Step(module, tracker, sink, 10_500L, ref frameIdx, new Vector2(-0.63f, 14.49f), new Vector2(5.8f, 2.3f), entities,
                [new CombatEvent(CombatEventKind.EventObjectAnimation, PlatformEEntityId, 0x00040008u, 10_500L, 0, seq++)]);
            Assert.Equal(1, CountHazardsForAction(sink, AidPurge));
            var warn = FindSingleHazardForAction(sink, AidPurge);
            Assert.Equal(HazardKind.Cone, warn.Kind);
            Assert.Equal(MathF.PI * 0.5f, warn.FacingRadians, 2);
            Assert.Equal(20f, warn.Param1, 2);
            Assert.Equal(MathF.PI * 0.25f, warn.Param2, 2);
            Assert.Equal(nowSec + 5f, warn.EndSec, 2);
            Assert.True(warn.StartSec > nowSec + 4f, $"Warning must not be an instant snapshot at now, got start={warn.StartSec}, now={nowSec}.");

            // Collapse EAnim (0x00100020 -> p1=16, p2=32): persistent broken cone in degraded tile voidzone ID band.
            Step(module, tracker, sink, 15_550L, ref frameIdx, new Vector2(-0.63f, 14.49f), new Vector2(5.8f, 2.3f), entities,
                [new CombatEvent(CombatEventKind.EventObjectAnimation, PlatformEEntityId, 0x00100020u, 15_550L, 0, seq++)]);
            Assert.Equal(1, CountHazardsForAction(sink, AidPurge));
            var brokenE = FindSingleHazardForAction(sink, AidPurge);
            Assert.True(brokenE.EndSec - brokenE.StartSec >= 3000f);
            Assert.InRange(brokenE.Id, 0x7100_0000u, 0x7100_001Fu);
            Assert.True(brokenE.BlocksKnockbackTransit);

            // Crack W (third collapsing platform in BMR sequence) disables stale P1 Metal Cutter cone.
            Step(module, tracker, sink, 30_630L, ref frameIdx, new Vector2(-1.2f, -10.6f), new Vector2(5.3f, 6.7f), entities,
                [new CombatEvent(CombatEventKind.EventObjectAnimation, PlatformWEntityId, 0x00040008u, 30_630L, 0, seq++)]);
            Assert.Equal(2, CountHazardsForAction(sink, AidPurge));
            Assert.Equal(0, CountHazardsForAction(sink, AidMetalCutter));

            // EState restore on E clears E's broken sector only.
            Step(module, tracker, sink, 31_000L, ref frameIdx, new Vector2(-1.2f, -10.6f), new Vector2(5.3f, 6.7f), entities,
                [new CombatEvent(CombatEventKind.EventObjectState, PlatformEEntityId, 16u, 31_000L, 0, seq++)]);
            Assert.Equal(1, CountHazardsForAction(sink, AidPurge));

            // Lost collapse EAnim fallback: timed-out crack warning on N is promoted to broken hazard automatically.
            Step(module, tracker, sink, 40_000L, ref frameIdx, new Vector2(-7.3f, 1.6f), new Vector2(5.3f, 6.7f), entities,
                [new CombatEvent(CombatEventKind.EventObjectAnimation, PlatformNEntityId, 0x00040008u, 40_000L, 0, seq++)]);
            Step(module, tracker, sink, 45_200L, ref frameIdx, new Vector2(-7.3f, 1.6f), new Vector2(5.3f, 6.7f), entities, Array.Empty<CombatEvent>());
            for (var i = 0; i < sink.Hazards.Length; i++)
            {
                if (sink.HazardMeta[i].ActionId == AidPurge)
                    Assert.True(sink.Hazards[i].EndSec - sink.Hazards[i].StartSec >= 3000f, "Expired warning must promote to long broken hazard.");
            }

            // ResetRun restores clean platform state and re-enables P1 Metal Cutter.
            module.ResetRun();
            Step(module, tracker, sink, 46_000L, ref frameIdx, new Vector2(-7.3f, 1.6f), new Vector2(5.3f, 6.7f), entities, Array.Empty<CombatEvent>());
            Assert.Equal(0, CountHazardsForAction(sink, AidPurge));
            Assert.Equal(1, CountHazardsForAction(sink, AidMetalCutter));
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void FlareStarDodge_WithBrokenNorthPlatform_SolverTargetAvoidsCollapsedSector()
    {
        using var loaded = LoadScript(out var tempDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            ulong frameIdx = 1UL;
            ulong seq = 1UL;

            var entities = new[]
            {
                MakeNpc(BossEntityId, OidZurvan, Vector2.Zero, currentTargetObjectId: Ally1Id),
                MakeEventObj(PlatformNEntityId, 2007691u, new Vector2(5.404f, -14.763f))
            };

            // Round 2 Flare Star puddles at real log positions + already-collapsed north platform (broke at 25.43s).
            Vector3[] circlePos =
            [
                new(-5.115f, 0f, -3.296f),
                new(-7.626f, 0f, 1.575f),
                new(-12.6f, 0f, 4.459f),
                new(5.35f, 0f, 6.695f)
            ];
            var events = new CombatEvent[5];
            events[0] = new CombatEvent(CombatEventKind.EventObjectAnimation, PlatformNEntityId, 0x00100020u, 30_790L, 0, seq++);
            for (var i = 0; i < circlePos.Length; i++)
            {
                events[i + 1] = new CombatEvent(CombatEventKind.CastStarted, 0x4000_0200UL + (ulong)i, AidFlareStar, 30_790L, 0, seq++)
                {
                    EffectPositionYalms = circlePos[i]
                };
            }

            var nowSec = Step(module, tracker, sink, 30_790L, ref frameIdx, new Vector2(-7.3f, 1.6f), new Vector2(5.3f, 6.7f), entities, events);

            HazardPrimitive brokenNorth = default;
            var foundBroken = false;
            for (var i = 0; i < sink.Hazards.Length; i++)
            {
                if (sink.HazardMeta[i].ActionId == AidPurge && sink.Hazards[i].Kind == HazardKind.Cone)
                {
                    brokenNorth = sink.Hazards[i];
                    foundBroken = true;
                    break;
                }
            }
            Assert.True(foundBroken, "Expected broken north platform cone hazard.");

            var domain = WalkableDomain.FromArena(ArenaBounds.CreateCircle(Vector2.Zero, 20f));
            var playerState = new SolverPlayerState { Position = new Vector2(-7.3f, 1.6f), MoveSpeedYalmsPerSec = 6.0f };
            var cfg = SolverConfig.Default;
            var res = new HybridAvoidanceSolver().Solve(
                new SolverWorkspace(), in domain, sink.Hazards, GoalSpec.None(), in playerState, nowSec, in cfg);

            Assert.True(domain.Arena.ContainsPlayer(res.TargetPoint));
            Assert.True(brokenNorth.SignedDistance(res.TargetPoint) >= 0f,
                $"Solver target ({res.TargetPoint.X:F2},{res.TargetPoint.Y:F2}) entered collapsed north platform hole!");
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void BrokenSeal_SigilStatusesGuideToMatchingTower_AndSolverMovesPlayerThereUntilCleansed()
    {
        using var loaded = LoadScript(out var tempDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            ulong frameIdx = 1UL;

            var entities = new[]
            {
                MakeEventObj(0x6000_0001UL, 2007720u, new Vector2(-8.7f, 5f)), // IceTower (North Star)
                MakeEventObj(0x6000_0002UL, 2007720u, new Vector2(-3.5f, 4.2f), eventState: 7), // Pooled/inactive nearer decoy must be ignored
                MakeEventObj(0x6000_0003UL, 2007719u, new Vector2(0f, -10f)),   // FireTower (South Star)
                MakeEventObj(0x6000_0004UL, 2007719u, new Vector2(8.7f, 5f))    // FireTower (South Star)
            };

            // 1. Ice sigil (1144) with 14s remaining (matches real ~14s star window): goal deadline uses RemainingSec, not fixed +3s.
            var iceStatuses = new[] { new StatusSnapshot(SelfPlayerId, 1144u, null, 14_000L, 1) };
            var nowSec = Step(module, tracker, sink, 250_000L, ref frameIdx, new Vector2(-3.05f, 4.21f), new Vector2(5f, 0f), entities, Array.Empty<CombatEvent>(), iceStatuses);
            Assert.True(sink.HasGoal);
            Assert.True(sink.GoalIsMandatory);
            Assert.Equal(GoalKind.SoakDisk, sink.Goal.Kind);
            Assert.Equal(-8.7f, sink.Goal.TargetPosition.X, 2);
            Assert.Equal(5f, sink.Goal.TargetPosition.Y, 2);
            Assert.InRange(sink.Goal.MaxRangeYalms, 0.5f, 1.9f);
            Assert.InRange(sink.GoalDeadlineSec, nowSec + 13.8f, nowSec + 14.2f);
            Assert.InRange(sink.Goal.DeadlineSec, nowSec + 13.8f, nowSec + 14.2f);

            var domain = WalkableDomain.FromArena(ArenaBounds.CreateCircle(Vector2.Zero, 20f));
            var playerState = new SolverPlayerState { Position = new Vector2(-3.05f, 4.21f), MoveSpeedYalmsPerSec = 6.0f };
            var hardConstraints = HardConstraintBuffer.FromGoal(sink.Goal, HardConstraintPriority.Critical, id: 1u);
            var cfg = SolverConfig.Default;
            var combatValue = CombatValueField.None;
            var res = new HybridAvoidanceSolver().Solve(
                new SolverWorkspace(), in domain, ReadOnlySpan<HazardPrimitive>.Empty, in hardConstraints, in combatValue, in playerState, nowSec, in cfg);
            Assert.True(Vector2.Distance(res.TargetPoint, new Vector2(-8.7f, 5f)) <= sink.Goal.MaxRangeYalms + 0.25f,
                $"Expected solver target to reach IceTower circle, got ({res.TargetPoint.X:F2},{res.TargetPoint.Y:F2}).");

            // 2. Fire sigil (1143) with invalid/zero RemainingSec: picks nearest FireTower (8.7, 5) and falls back to GoalHorizonSec (+3s).
            var fireStatuses = new[] { new StatusSnapshot(SelfPlayerId, 1143u, null, 0L, 1) };
            nowSec = Step(module, tracker, sink, 251_000L, ref frameIdx, new Vector2(7f, 5.5f), new Vector2(5f, 0f), entities, Array.Empty<CombatEvent>(), fireStatuses);
            Assert.True(sink.HasGoal);
            Assert.Equal(8.7f, sink.Goal.TargetPosition.X, 2);
            Assert.Equal(5f, sink.Goal.TargetPosition.Y, 2);
            Assert.InRange(sink.GoalDeadlineSec, nowSec + 2.9f, nowSec + 3.1f);

            // 3. Status cleansed (279.30s in real log): goal must disappear immediately.
            Step(module, tracker, sink, 252_000L, ref frameIdx, new Vector2(8.2f, 5.2f), new Vector2(5f, 0f), entities, Array.Empty<CombatEvent>(), Array.Empty<StatusSnapshot>());
            Assert.False(sink.HasGoal);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void Platforms_WCollapseWithoutCrackOrDirectAidPurge_DisableP1Cleave_AndResetRestores()
    {
        using var loaded = LoadScript(out var tempDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            ulong frameIdx = 1UL;
            ulong seq = 1UL;

            var entities = new[]
            {
                MakeNpc(BossEntityId, OidZurvan, Vector2.Zero, currentTargetObjectId: Ally1Id),
                MakeEventObj(PlatformWEntityId, 2007692u, new Vector2(14.97f, -2.525f))
            };

            // A. Platform W collapses directly without a preceding crack EAnim: P1 Metal Cutter must still be disabled.
            Step(module, tracker, sink, 10_000L, ref frameIdx, new Vector2(-1.2f, -10.6f), new Vector2(5.8f, 2.3f), entities, Array.Empty<CombatEvent>());
            Assert.Equal(1, CountHazardsForAction(sink, AidMetalCutter));

            Step(module, tracker, sink, 11_000L, ref frameIdx, new Vector2(-1.2f, -10.6f), new Vector2(5.8f, 2.3f), entities,
                [new CombatEvent(CombatEventKind.EventObjectAnimation, PlatformWEntityId, 0x00100020u, 11_000L, 0, seq++)]);
            Assert.Equal(0, CountHazardsForAction(sink, AidMetalCutter));
            Assert.Equal(1, CountHazardsForAction(sink, AidPurge));

            module.ResetRun();
            Step(module, tracker, sink, 12_000L, ref frameIdx, new Vector2(-1.2f, -10.6f), new Vector2(5.8f, 2.3f), entities, Array.Empty<CombatEvent>());
            Assert.Equal(1, CountHazardsForAction(sink, AidMetalCutter));
            Assert.Equal(0, CountHazardsForAction(sink, AidPurge));

            // B. Phase-skip / packet-loss transition straight to AidPurge (7712) ActionEffect (castSec=0 -> OnEventCast): disables P1 cleave.
            var purgeNowSec = Step(module, tracker, sink, 13_000L, ref frameIdx, new Vector2(-1.2f, -10.6f), new Vector2(5.8f, 2.3f), entities,
                [new CombatEvent(CombatEventKind.ActionEffect, BossEntityId, AidPurge, 13_000L, 0, seq++) { TargetObjectId = Ally1Id }]);
            Assert.True(purgeNowSec > 0f);
            Assert.Equal(0, CountHazardsForAction(sink, AidMetalCutter));

            module.ResetRun();
            Step(module, tracker, sink, 14_000L, ref frameIdx, new Vector2(-1.2f, -10.6f), new Vector2(5.8f, 2.3f), entities, Array.Empty<CombatEvent>());
            Assert.Equal(1, CountHazardsForAction(sink, AidMetalCutter));
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }
}
