using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Mechanics;

/// <summary>
/// t_x6fe_1295（永远之暗歼灭战，Territory 1295）与相关通用组件回归测试：
/// 覆盖青之冲击（BlueShockwave）定向死刑扇形 AllyOwnedDynamic 归属、BaitAwayComponent 按形状分流、
/// 青之波动（Aetherblight）45166/45181/45182 同步与未来波次前瞻、拖入（Invitation）44545+Tether 102 归属、
/// 群体恐慌（MassMacabre）多塔槽位分配、监狱 4 岛屿有界场地与传送门交互、暗气流/大十字场界重同步、
/// 以及 KnownRaidwideActionIds 预期全屏承伤降噪与核内受击保底告警。
/// </summary>
public sealed class TX6fe1295EncounterScriptRegressionTests
{
    private const uint TerritoryT1295 = 1295u;
    private const uint TerritoryEx73 = 1296u;
    private const uint IconBlueShockwave = 615u;
    private const uint AidBlueShockwaveVisual = 44546u;
    private const uint AidBlueShockwave = 44547u;
    private const uint AidEx73BlueShockwaveVisual1 = 44592u;
    private const uint AidEx73BlueShockwave = 44593u;
    private const uint AidRelentlessReaping = 44531u;
    private const uint AidRelentlessAetherblight = 45166u;
    private const uint AidAetherblightCircle = 45181u;
    private const uint AidAetherblightDonut = 45182u;
    private const uint IconCircle = 604u;
    private const uint IconDonut = 605u;
    private const uint AidInvitationVisual = 44545u;
    private const uint AidInvitation = 44817u;
    private const uint TetherInvitation = 102u;
    private const uint AidColdGripVisual1 = 44524u;
    private const uint AidColdGrip = 44611u;
    private const uint AidExistentialDread = 44526u;
    private const uint AidGrandCrossArenaChange = 44603u;
    private const uint AidFearOfDeath = 44521u;
    private const uint AidGrandCrossProximity = 44535u;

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

    private static EncounterScriptLoadResult LoadScript(string relativePath, out string tempCacheDir)
    {
        tempCacheDir = Path.Combine(Path.GetTempPath(), $"ae4_t1295_test_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempCacheDir);
        var scriptPath = Path.Combine(FindRepoRoot(), relativePath);
        var compiler = new EncounterScriptCompiler();
        var loaded = compiler.CompileFromFiles([scriptPath], tempCacheDir);
        Assert.True(loaded.Succeeded, $"Encounter script compile failed ({relativePath}): {loaded.ErrorSummary}");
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
            // 忽略临时目录清理瞬态错误。
        }
    }

    private static bool SpanContains(ReadOnlySpan<uint> span, uint value)
    {
        for (var i = 0; i < span.Length; i++)
        {
            if (span[i] == value)
                return true;
        }
        return false;
    }

    private static CombatFrame BuildFrame(
        long sampledAtMs,
        uint territoryId,
        ulong playerId,
        Vector3 playerPos,
        EntitySnapshot[]? entities = null,
        PartyMemberSnapshot[]? party = null,
        CombatEvent[]? events = null) =>
        new()
        {
            Header = new CombatFrameHeader(sampledAtMs, territoryId, 1UL),
            Player = new PlayerSnapshot(playerId, JobId.BlackMage, 100, playerPos, 0f,
                160_000u, 160_000u, 10_000u, 10_000u, InCombat: true, IsDead: false),
            Entities = entities ?? [],
            Party = party ?? [],
            Events = new CombatEventBatch(Math.Max(0L, sampledAtMs - 20L), sampledAtMs, new EventLoss(EventLossKind.Complete, null), events ?? [])
        };

    [Fact]
    public void TX6fe1295BlueShockwave_EmitsAllyOwnedDynamicWithOwnerAndOwnsVisualCast()
    {
        using var loaded = LoadScript(Path.Combine("data", "packs", "_official", "duties", "t_x6fe_1295", "scripts", "TX6fe1295EncounterScript.cs"), out var cacheDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();

            const ulong playerId = 1001UL;
            const ulong tankId = 1002UL;
            const ulong bossId = 2001UL;

            var bossEntity = new EntitySnapshot(bossId, 18544u, CombatEntityCategory.Hostile, new Vector3(100f, 0f, 78f), 20f, 0f,
                false, true, AidBlueShockwaveVisual, 6_700L, true, true, false, true, 50_000_000u, 50_000_000u, 0u, 0u, tankId);
            var tankParty = new PartyMemberSnapshot(2, tankId, JobId.Paladin, 100, 200_000u, 200_000u, 10_000u, 10_000u, false)
            {
                Role = JobRole.Tank,
                PositionYalms = new Vector3(107f, 0f, 92f)
            };
            var frame = BuildFrame(
                10_000L, TerritoryT1295, playerId, new Vector3(106.6f, 0f, 96.3f),
                entities: [bossEntity],
                party: [tankParty],
                events:
                [
                    new CombatEvent(CombatEventKind.Headmarker, bossId, IconBlueShockwave, 10_000L, 1, 1, TargetObjectId: tankId),
                    new CombatEvent(CombatEventKind.CastStarted, bossId, AidBlueShockwaveVisual, 10_000L, 1, 2, TargetObjectId: bossId)
                ]);

            var world = tracker.ProcessFrame(in frame, module);
            var sink = new EncounterMechanicSink();
            sink.BeginFrame(world.NowSec);
            module.Update(in world);
            module.Emit(in world, sink);

            Assert.True(SpanContains(sink.EngineOwnedActionIds, AidBlueShockwaveVisual));
            Assert.True(SpanContains(sink.EngineOwnedActionIds, AidBlueShockwave));
            Assert.True(SpanContains(sink.EngineOwnedHeadmarkerIds, IconBlueShockwave));
            Assert.NotNull(sink.NextTankBusterInSec);

            Assert.Equal(1, sink.Hazards.Length);
            var cone = sink.Hazards[0];
            Assert.Equal(HazardKind.Cone, cone.Kind);
            Assert.Equal(HazardCertainty.AllyOwnedDynamic, cone.Certainty);
            Assert.Equal(tankId, cone.OwnerEntityId);
            Assert.Equal(AidBlueShockwave, sink.HazardMeta[0].ActionId);
            Assert.InRange(cone.EndSec - cone.StartSec, 0.34f, 0.36f);
        }
        finally
        {
            TryDeleteTempDir(cacheDir);
        }
    }

    [Fact]
    public void Ex73BlueShockwave_EmitsAllyOwnedDynamicWithOwnerAndDelayedStart()
    {
        using var loaded = LoadScript(Path.Combine("data", "packs", "_official", "duties", "ex73", "scripts", "Ex73EncounterScript.cs"), out var cacheDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();

            const ulong playerId = 1001UL;
            const ulong tankId = 1002UL;
            const ulong bossId = 2001UL;

            var bossEntity = new EntitySnapshot(bossId, 0x490Bu, CombatEntityCategory.Hostile, new Vector3(100f, 0f, 78f), 20f, 0f,
                false, true, AidEx73BlueShockwaveVisual1, 6_000L, true, true, false, true, 50_000_000u, 50_000_000u, 0u, 0u, tankId);
            var tankParty = new PartyMemberSnapshot(2, tankId, JobId.Warrior, 100, 200_000u, 200_000u, 10_000u, 10_000u, false)
            {
                Role = JobRole.Tank,
                PositionYalms = new Vector3(107f, 0f, 92f)
            };
            var frame = BuildFrame(
                10_000L, TerritoryEx73, playerId, new Vector3(106.5f, 0f, 96f),
                entities: [bossEntity],
                party: [tankParty],
                events:
                [
                    new CombatEvent(CombatEventKind.CastStarted, bossId, AidEx73BlueShockwaveVisual1, 10_000L, 1, 1, TargetObjectId: tankId)
                ]);

            var world = tracker.ProcessFrame(in frame, module);
            var sink = new EncounterMechanicSink();
            sink.BeginFrame(world.NowSec);
            module.Update(in world);
            module.Emit(in world, sink);

            Assert.Equal(1, sink.Hazards.Length);
            var cone = sink.Hazards[0];
            Assert.Equal(HazardKind.Cone, cone.Kind);
            Assert.Equal(HazardCertainty.AllyOwnedDynamic, cone.Certainty);
            Assert.Equal(tankId, cone.OwnerEntityId);
            Assert.Equal(AidEx73BlueShockwave, sink.HazardMeta[0].ActionId);
            // 6 秒读条结束后 1.2 秒结算，瞬时扇形仅在结算前 0.5 秒生效。
            Assert.Equal(world.NowSec + 6.7f, cone.StartSec, precision: 3);
            Assert.Equal(world.NowSec + 7.2f, cone.EndSec, precision: 3);
        }
        finally
        {
            TryDeleteTempDir(cacheDir);
        }
    }

    [Fact]
    public void BaitAwayComponent_KeepsTankCircleDeterministicStatic_ButRoutesTankConeAndRectThroughAllyOwnedDynamic()
    {
        var module = new DummyEncounterModule();
        var circleTb = new BaitAwayComponent(module, HazardShape.Circle, param1: 5f, actionId: 31001u, isTankBuster: true, defaultDurationSec: 5f);
        var coneTb = new BaitAwayComponent(module, HazardShape.Cone, param1: 40f, param2: 0.7f, actionId: 31002u, isTankBuster: true, defaultDurationSec: 6f);
        var rectTb = new BaitAwayComponent(module, HazardShape.Rect, param1: 40f, param2: 4f, actionId: 31003u, isTankBuster: true, defaultDurationSec: 6f);

        var boss = new EncounterActor { EntityId = 500UL, PositionYalms = new Vector3(100f, 0f, 78f), IsHostile = true };
        circleTb.OnCastStarted(in boss, new ActorCastInfo { ActionId = 31001u, TargetEntityId = 1002UL, EndSec = 15f }, nowSec: 10f);
        coneTb.OnCastStarted(in boss, new ActorCastInfo { ActionId = 31002u, TargetEntityId = 1002UL, EndSec = 16f }, nowSec: 10f);
        rectTb.OnCastStarted(in boss, new ActorCastInfo { ActionId = 31003u, TargetEntityId = 1002UL, EndSec = 16f }, nowSec: 10f);

        var tracker = new EncounterWorldTracker();
        var frame = BuildFrame(
            10_000L, TerritoryT1295, 1001UL, new Vector3(106f, 0f, 95f),
            entities:
            [
                new EntitySnapshot(500UL, 18544u, CombatEntityCategory.Hostile, new Vector3(100f, 0f, 78f), 20f, 0f,
                    false, false, null, null, true, true, false, true, 100_000u, 100_000u, 0u, 0u, 1002UL)
            ],
            party:
            [
                new PartyMemberSnapshot(2, 1002UL, JobId.Paladin, 100, 150_000u, 150_000u, 10_000u, 10_000u, false)
                {
                    Role = JobRole.Tank,
                    PositionYalms = new Vector3(107f, 0f, 90f)
                }
            ]);
        var world = tracker.ProcessFrame(in frame, module);

        var sinkCircle = new EncounterMechanicSink();
        sinkCircle.BeginFrame(world.NowSec);
        circleTb.Emit(in world, sinkCircle);
        Assert.Equal(HazardCertainty.DeterministicStatic, sinkCircle.Hazards[0].Certainty);
        Assert.Equal(1002UL, sinkCircle.Hazards[0].OwnerEntityId);

        var sinkCone = new EncounterMechanicSink();
        sinkCone.BeginFrame(world.NowSec);
        coneTb.Emit(in world, sinkCone);
        Assert.Equal(HazardCertainty.AllyOwnedDynamic, sinkCone.Hazards[0].Certainty);
        Assert.Equal(1002UL, sinkCone.Hazards[0].OwnerEntityId);
        Assert.Equal(31002u, sinkCone.HazardMeta[0].ActionId);

        var sinkRect = new EncounterMechanicSink();
        sinkRect.BeginFrame(world.NowSec);
        rectTb.Emit(in world, sinkRect);
        Assert.Equal(HazardCertainty.AllyOwnedDynamic, sinkRect.Hazards[0].Certainty);
        Assert.Equal(1002UL, sinkRect.Hazards[0].OwnerEntityId);
        Assert.Equal(31003u, sinkRect.HazardMeta[0].ActionId);
    }

    [Fact]
    public void TX6fe1295Aetherblight_ResyncsOn45166And45181_NeverExpiresMidCast_AndEmitsFutureLookahead()
    {
        using var loaded = LoadScript(Path.Combine("data", "packs", "_official", "duties", "t_x6fe_1295", "scripts", "TX6fe1295EncounterScript.cs"), out var cacheDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var boss = new EncounterActor { EntityId = 2001UL, DataId = 18544u, PositionYalms = new Vector3(100f, 0f, 78f), IsHostile = true };
            var helper = new EncounterActor { EntityId = 2002UL, DataId = 9020u, PositionYalms = new Vector3(100f, 0f, 78f), IsHostile = false };

            // Initialize tracker epoch at t=0.
            var f0 = BuildFrame(1_000L, TerritoryT1295, 1001UL, new Vector3(100f, 0f, 99f));
            tracker.ProcessFrame(in f0, module);

            // Relentless Reaping: Donut -> Circle -> Donut -> Circle.
            module.DispatchCastStarted(in boss, new ActorCastInfo { ActionId = AidRelentlessReaping, EndSec = 15f }, nowSec: 0f);
            module.DispatchEventIcon(in boss, IconDonut, boss.EntityId, nowSec: 1f);
            module.DispatchEventIcon(in boss, IconCircle, boss.EntityId, nowSec: 4f);
            module.DispatchEventIcon(in boss, IconDonut, boss.EntityId, nowSec: 7f);
            module.DispatchEventIcon(in boss, IconCircle, boss.EntityId, nowSec: 10f);
            module.DispatchActorModelStateChanged(in boss, 0, 21, nowSec: 20f); // rot=0 -> Donut first

            // 45166 cast starts at t=24s, ends at t=33.7s -> wave 0 expected at 34.9s, wave 1 at 37.72s.
            module.DispatchCastStarted(in boss, new ActorCastInfo { ActionId = AidRelentlessAetherblight, EndSec = 33.7f }, nowSec: 24f);

            // Actual wave 0 cast (Donut 45182) starts at t=34.0s and finishes at t=35.0s.
            module.DispatchCastStarted(in helper, new ActorCastInfo { ActionId = AidAetherblightDonut, EndSec = 35.0f }, nowSec: 34.0f);

            var fWave0 = BuildFrame(35_200L, TerritoryT1295, 1001UL, new Vector3(100f, 0f, 92f)); // world.NowSec = 34.2s
            var w0 = tracker.ProcessFrame(in fWave0, module);
            var sink0 = new EncounterMechanicSink();
            sink0.BeginFrame(w0.NowSec);
            module.Update(in w0);
            module.Emit(in w0, sink0);

            Assert.True(SpanContains(sink0.EngineOwnedActionIds, AidRelentlessAetherblight));
            Assert.True(SpanContains(sink0.EngineOwnedActionIds, AidRelentlessReaping));
            Assert.True(SpanContains(sink0.EngineOwnedActionIds, AidAetherblightCircle));
            Assert.True(SpanContains(sink0.EngineOwnedActionIds, AidAetherblightDonut));

            Assert.Equal(1, sink0.Hazards.Length);
            Assert.Equal(HazardKind.Donut, sink0.Hazards[0].Kind);
            Assert.Equal(AidAetherblightDonut, sink0.HazardMeta[0].ActionId);
            Assert.InRange(sink0.Hazards[0].EndSec, 34.99f, 35.01f);

            // Wave +1 (Circle) and +2 (Donut) must be emitted as future hazards for MaxCastTimeMs lookahead.
            Assert.Equal(2, sink0.FutureHazards.Length);
            Assert.Equal(HazardKind.Circle, sink0.FutureHazards[0].Kind);
            Assert.Equal(HazardKind.Donut, sink0.FutureHazards[1].Kind);
            Assert.True(sink0.FutureHazards[0].StartSec > sink0.Hazards[0].EndSec);

            // Even if network delay pushes nowSec slightly past predicted EndSec before OnCastFinished, wave 0 stays active.
            var fDelayed = BuildFrame(36_300L, TerritoryT1295, 1001UL, new Vector3(100f, 0f, 92f)); // world.NowSec = 35.3s (> 35.0s)
            var wDelayed = tracker.ProcessFrame(in fDelayed, module);
            var sinkDelayed = new EncounterMechanicSink();
            sinkDelayed.BeginFrame(wDelayed.NowSec);
            module.Update(in wDelayed);
            module.Emit(in wDelayed, sinkDelayed);
            Assert.Equal(1, sinkDelayed.Hazards.Length);
            Assert.True(sinkDelayed.Hazards[0].EndSec >= wDelayed.NowSec + 0.09f);
        }
        finally
        {
            TryDeleteTempDir(cacheDir);
        }
    }

    [Fact]
    public void TX6fe1295Invitation_OwnsVisual44545AndTether102_AndResyncsOn44817()
    {
        using var loaded = LoadScript(Path.Combine("data", "packs", "_official", "duties", "t_x6fe_1295", "scripts", "TX6fe1295EncounterScript.cs"), out var cacheDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var f0 = BuildFrame(1_000L, TerritoryT1295, 1001UL, new Vector3(100f, 0f, 102f));
            tracker.ProcessFrame(in f0, module);

            var specter = new EncounterActor { EntityId = 3001UL, DataId = 0x49DDu, PositionYalms = new Vector3(82f, 0f, 100f), FacingRad = MathF.PI * 0.5f };
            var helper = new EncounterActor { EntityId = 3002UL, DataId = 9020u, PositionYalms = new Vector3(82f, 0f, 100f), FacingRad = MathF.PI * 0.5f };

            module.DispatchTethered(in specter, new ActorTetherEvent { TetherId = TetherInvitation, TargetEntityId = 2001UL }, nowSec: 10f);
            module.DispatchCastStarted(in helper, new ActorCastInfo
            {
                ActionId = AidInvitation,
                HasLocation = true,
                LocationXZ = new Vector2(82f, 100f),
                RotationRad = MathF.PI * 0.5f,
                EndSec = 21.8f
            }, nowSec: 17.1f);

            var f1 = BuildFrame(18_500L, TerritoryT1295, 1001UL, new Vector3(100f, 0f, 102f));
            var world = tracker.ProcessFrame(in f1, module);
            var sink = new EncounterMechanicSink();
            sink.BeginFrame(world.NowSec);
            module.Update(in world);
            module.Emit(in world, sink);

            Assert.True(SpanContains(sink.EngineOwnedActionIds, AidInvitationVisual));
            Assert.True(SpanContains(sink.EngineOwnedActionIds, AidInvitation));
            Assert.True(SpanContains(sink.EngineOwnedTetherIds, TetherInvitation));
            Assert.Equal(1, sink.Hazards.Length);
            Assert.Equal(AidInvitation, sink.HazardMeta[0].ActionId);
            Assert.InRange(sink.Hazards[0].EndSec, 21.79f, 21.81f);
        }
        finally
        {
            TryDeleteTempDir(cacheDir);
        }
    }

    [Fact]
    public void TX6fe1295MassMacabre_EmitsMultiTowerSlotAssignmentInsteadOfOverwritingSingleGoal()
    {
        using var loaded = LoadScript(Path.Combine("data", "packs", "_official", "duties", "t_x6fe_1295", "scripts", "TX6fe1295EncounterScript.cs"), out var cacheDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();

            module.DispatchMapEffect(new MapEffectEvent { Index = 0x1A, State = 0x00020001u, ObservedAtSec = 10f });
            module.DispatchMapEffect(new MapEffectEvent { Index = 0x1B, State = 0x00020001u, ObservedAtSec = 10f });
            module.DispatchMapEffect(new MapEffectEvent { Index = 0x1C, State = 0x00020001u, ObservedAtSec = 10f });
            module.DispatchMapEffect(new MapEffectEvent { Index = 0x1D, State = 0x00020001u, ObservedAtSec = 10f });

            var f1 = BuildFrame(11_000L, TerritoryT1295, 1001UL, new Vector3(98f, 0f, 93f));
            var w1 = tracker.ProcessFrame(in f1, module);
            var sink1 = new EncounterMechanicSink();
            sink1.BeginFrame(w1.NowSec);
            module.Update(in w1);
            module.Emit(in w1, sink1);

            Assert.False(sink1.HasGoal);
            Assert.Equal(1, sink1.SlotAssignments.Length);
            Assert.Equal(SlotAssignmentMode.PriorityQueue, sink1.SlotAssignments[0].Mode);
            Assert.Equal(4, sink1.SlotAssignments[0].SlotCount);

            // Clearing one tower reduces active slots to 3 without flipping a single overwritten Goal.
            module.DispatchMapEffect(new MapEffectEvent { Index = 0x1A, State = 0x08000400u, ObservedAtSec = 12f });
            var sink2 = new EncounterMechanicSink();
            sink2.BeginFrame(w1.NowSec);
            module.Update(in w1);
            module.Emit(in w1, sink2);
            Assert.Equal(1, sink2.SlotAssignments.Length);
            Assert.Equal(3, sink2.SlotAssignments[0].SlotCount);
        }
        finally
        {
            TryDeleteTempDir(cacheDir);
        }
    }

    [Fact]
    public void TX6fe1295Prisons_EmitsActiveChamberCircleBoundsAndFourPlatformIslands()
    {
        using var loaded = LoadScript(Path.Combine("data", "packs", "_official", "duties", "t_x6fe_1295", "scripts", "TX6fe1295EncounterScript.cs"), out var cacheDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();

            module.DispatchMapEffect(new MapEffectEvent { Index = 0, State = 0x00020001u, ObservedAtSec = 5f });

            // Island 0 at (100, -100), R=9.5
            var f0 = BuildFrame(10_000L, TerritoryT1295, 1001UL, new Vector3(100f, -410f, -92.5f));
            var w0 = tracker.ProcessFrame(in f0, module);
            var sink0 = new EncounterMechanicSink();
            sink0.BeginFrame(w0.NowSec);
            module.Update(in w0);
            module.Emit(in w0, sink0);

            Assert.True(sink0.HasArenaBounds);
            Assert.Equal(ArenaBoundsKind.Circle, sink0.ArenaBounds.Kind);
            Assert.Equal(9.5f, sink0.ArenaBounds.Param1);
            Assert.Equal(4, sink0.PlatformIslands.Length);
            Assert.Equal(3, sink0.Affordances.Length);
            Assert.True(sink0.HasGoal);
            Assert.InRange(Vector2.Distance(sink0.Goal.TargetPosition, new Vector2(100f, -107.4f)), 0f, 0.05f);

            // Island 1 at (95, -121), R=4.5
            var f1 = BuildFrame(15_000L, TerritoryT1295, 1001UL, new Vector3(95f, -410f, -120f));
            var w1 = tracker.ProcessFrame(in f1, module);
            var sink1 = new EncounterMechanicSink();
            sink1.BeginFrame(w1.NowSec);
            module.Update(in w1);
            module.Emit(in w1, sink1);

            Assert.Equal(ArenaBoundsKind.Circle, sink1.ArenaBounds.Kind);
            Assert.Equal(4.5f, sink1.ArenaBounds.Param1);
            Assert.InRange(Vector2.Distance(sink1.Goal.TargetPosition, new Vector2(97.5f, -120f)), 0f, 0.05f);
        }
        finally
        {
            TryDeleteTempDir(cacheDir);
        }
    }

    [Fact]
    public void TX6fe1295ColdGripAndGrandCrossArenaChange_ResyncEndSecAndExtendGrace()
    {
        using var loaded = LoadScript(Path.Combine("data", "packs", "_official", "duties", "t_x6fe_1295", "scripts", "TX6fe1295EncounterScript.cs"), out var cacheDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var boss = new EncounterActor { EntityId = 2001UL, DataId = 18544u, PositionYalms = new Vector3(100f, 0f, 78f) };
            var helper = new EncounterActor { EntityId = 2002UL, DataId = 9020u, PositionYalms = new Vector3(106f, 0f, 85f) };

            var f0 = BuildFrame(1_000L, TerritoryT1295, 1001UL, new Vector3(94f, 0f, 98f));
            tracker.ProcessFrame(in f0, module);

            // ColdGrip visual + 2 side casts -> adds predicted ExistentialDread (EndSec = 7.6s), then real 44526 cast finishes at 8.2s.
            module.DispatchCastStarted(in boss, new ActorCastInfo { ActionId = AidColdGripVisual1, EndSec = 6.0f }, nowSec: 0f);
            module.DispatchCastStarted(in helper, new ActorCastInfo { ActionId = AidColdGrip, HasLocation = true, LocationXZ = new Vector2(88f, 85f), EndSec = 6.0f }, nowSec: 0f);
            module.DispatchCastStarted(in helper, new ActorCastInfo { ActionId = AidColdGrip, HasLocation = true, LocationXZ = new Vector2(112f, 85f), EndSec = 6.0f }, nowSec: 0f);
            module.DispatchCastFinished(in helper, new ActorCastInfo { ActionId = AidColdGrip, EndSec = 6.0f }, nowSec: 6.0f);
            module.DispatchCastFinished(in helper, new ActorCastInfo { ActionId = AidColdGrip, EndSec = 6.0f }, nowSec: 6.0f);
            module.DispatchCastStarted(in helper, new ActorCastInfo { ActionId = AidExistentialDread, HasLocation = true, LocationXZ = new Vector2(106f, 85f), EndSec = 8.2f }, nowSec: 7.2f);

            var fCold = BuildFrame(8_800L, TerritoryT1295, 1001UL, new Vector3(94f, 0f, 98f)); // NowSec = 7.8s (> predicted 7.6s, < synced 8.2s)
            var wCold = tracker.ProcessFrame(in fCold, module);
            var sinkCold = new EncounterMechanicSink();
            sinkCold.BeginFrame(wCold.NowSec);
            module.Update(in wCold);
            module.Emit(in wCold, sinkCold);

            Assert.True(SpanContains(sinkCold.EngineOwnedActionIds, AidColdGripVisual1));
            Assert.True(SpanContains(sinkCold.EngineOwnedActionIds, AidExistentialDread));
            Assert.True(SpanContains(sinkCold.EngineOwnedActionIds, AidGrandCrossArenaChange));
            Assert.Equal(1, sinkCold.Hazards.Length);
            Assert.Equal(AidExistentialDread, sinkCold.HazardMeta[0].ActionId);
            Assert.InRange(sinkCold.Hazards[0].EndSec, 8.19f, 8.21f);

            // GrandCrossArenaChange keeps Donut active +2.0s after cast end until DirectorUpdate flips to Circle(9).
            module.DispatchCastStarted(in helper, new ActorCastInfo { ActionId = AidGrandCrossArenaChange, EndSec = 20.0f }, nowSec: 13.0f);
            var fWarn = BuildFrame(22_500L, TerritoryT1295, 1001UL, new Vector3(105f, 0f, 96f)); // NowSec = 21.5s (> 20 + 1.1s, < 20 + 2.0s)
            var wWarn = tracker.ProcessFrame(in fWarn, module);
            var sinkWarn = new EncounterMechanicSink();
            sinkWarn.BeginFrame(wWarn.NowSec);
            module.Update(in wWarn);
            module.Emit(in wWarn, sinkWarn);

            var foundArenaDonut = false;
            for (var i = 0; i < sinkWarn.Hazards.Length; i++)
            {
                if (sinkWarn.HazardMeta[i].ActionId == AidGrandCrossArenaChange && sinkWarn.Hazards[i].Kind == HazardKind.Donut)
                {
                    foundArenaDonut = true;
                    Assert.InRange(sinkWarn.Hazards[i].EndSec, 21.99f, 22.01f);
                }
            }
            Assert.True(foundArenaDonut);
        }
        finally
        {
            TryDeleteTempDir(cacheDir);
        }
    }

    [Fact]
    public void KnownRaidwideTracker_SuppressesDeclaredRaidwidesOutsideCore_ButStillAlertsInsideCore()
    {
        var sink = new EncounterMechanicSink();
        sink.BeginFrame(10.0f);
        sink.SubmitCombatHint(new CombatHintSpec
        {
            Kind = CombatHintKind.Raidwide,
            ActionOrStatusId = AidFearOfDeath,
            TriggerAtSec = 12.0f,
            Severity = 3,
            HintCode = "raidwide"
        });
        sink.SubmitCombatHint(new CombatHintSpec
        {
            Kind = CombatHintKind.Raidwide,
            ActionOrStatusId = AidGrandCrossProximity,
            TriggerAtSec = 12.0f,
            Severity = 3,
            HintCode = "raidwide"
        });

        // Advance to resolution frame (t=12.1s) without re-submitting CombatHint (simulates OnCastFinished/OnEventCast clearing active hint before Emit).
        sink.BeginFrame(12.1f);
        Assert.True(SpanContains(sink.KnownRaidwideActionIds, AidFearOfDeath));
        Assert.True(SpanContains(sink.KnownRaidwideActionIds, AidGrandCrossProximity));

        var tracker = new MechanicsUnplannedHitTracker();
        const ulong playerId = 1001UL;
        const ulong bossId = 2001UL;

        // 1. Pure Raidwide 44521 -> suppressed.
        var fRaidwide = BuildFrame(
            12_100L, TerritoryT1295, playerId, new Vector3(106f, 0f, 106f),
            events: [new CombatEvent(CombatEventKind.ActionEffect, bossId, AidFearOfDeath, 12_100L, 1, 1, TargetObjectId: playerId, AuxiliaryValue: 60_000u)]);
        var ctxRaidwide = new UnplannedHitContext
        {
            NowSec = 12.1f,
            PlayerThoughtSafe = true,
            ControlMovement = true,
            Arena = ArenaBounds.CreateCircle(new Vector2(100f, 100f), 9f),
            EngineOwnedActionIds = [AidFearOfDeath, AidGrandCrossProximity],
            KnownRaidwideActionIds = sink.KnownRaidwideActionIds
        };
        tracker.ObserveFrame(in fRaidwide, in ctxRaidwide);
        Assert.Equal(0, tracker.TotalHitCount);

        // 2. Proximity Raidwide 44535 hit OUTSIDE its 5y cross core (player at x=106, z=106 -> sdf > 0) -> suppressed.
        var crossCore = HazardPrimitive.CreateRect(new Vector2(100f, 38f), 0f, 100f, 5f, 0f, 11.75f, 12.5f);
        ReadOnlySpan<HazardPrimitive> activeHazards = [crossCore];
        ReadOnlySpan<HazardMetadata> activeMeta = [new HazardMetadata(AidGrandCrossProximity, AidGrandCrossProximity, HazardSourceKind.Script)];

        var fOutsideCore = BuildFrame(
            12_200L, TerritoryT1295, playerId, new Vector3(106f, 0f, 106f),
            events: [new CombatEvent(CombatEventKind.ActionEffect, bossId, AidGrandCrossProximity, 12_200L, 1, 2, TargetObjectId: playerId, AuxiliaryValue: 31_000u)]);
        var ctxOutside = new UnplannedHitContext
        {
            NowSec = 12.2f,
            PlayerThoughtSafe = true,
            ControlMovement = true,
            Arena = ArenaBounds.CreateCircle(new Vector2(100f, 100f), 9f),
            ActiveHazards = activeHazards,
            ActiveHazardMeta = activeMeta,
            EngineOwnedActionIds = [AidGrandCrossProximity],
            KnownRaidwideActionIds = sink.KnownRaidwideActionIds
        };
        tracker.ObserveFrame(in fOutsideCore, in ctxOutside);
        Assert.Equal(0, tracker.TotalHitCount);

        // 3. Proximity Raidwide 44535 hit INSIDE its 5y cross core (player at x=100, z=100 -> sdf <= 0) -> MUST STILL ALERT!
        var fInsideCore = BuildFrame(
            12_300L, TerritoryT1295, playerId, new Vector3(100f, 0f, 100f),
            events: [new CombatEvent(CombatEventKind.ActionEffect, bossId, AidGrandCrossProximity, 12_300L, 1, 3, TargetObjectId: playerId, AuxiliaryValue: 180_000u)]);
        var ctxInside = new UnplannedHitContext
        {
            NowSec = 12.3f,
            PlayerThoughtSafe = false,
            ControlMovement = true,
            Arena = ArenaBounds.CreateCircle(new Vector2(100f, 100f), 9f),
            ActiveHazards = activeHazards,
            ActiveHazardMeta = activeMeta,
            EngineOwnedActionIds = [AidGrandCrossProximity],
            KnownRaidwideActionIds = sink.KnownRaidwideActionIds
        };
        tracker.ObserveFrame(in fInsideCore, in ctxInside);
        Assert.Equal(1, tracker.TotalHitCount);

        // 4. Undeclared avoidable AoE -> still alerts.
        var fAvoidable = BuildFrame(
            12_400L, TerritoryT1295, playerId, new Vector3(106f, 0f, 106f),
            events: [new CombatEvent(CombatEventKind.ActionEffect, bossId, 99999u, 12_400L, 1, 4, TargetObjectId: playerId, AuxiliaryValue: 50_000u)]);
        tracker.ObserveFrame(in fAvoidable, in ctxRaidwide);
        Assert.Equal(2, tracker.TotalHitCount);

        // 5. Clock/zone reset clears known raidwide cache.
        sink.BeginFrame(0f);
        Assert.Equal(0, sink.KnownRaidwideActionIds.Length);
    }

    private sealed class DummyEncounterModule : EncounterModule
    {
        public DummyEncounterModule()
            : base(ArenaBoundsSpec.Rect(new Vector2(100f, 100f), 18f, 15f))
        {
        }
    }
}
