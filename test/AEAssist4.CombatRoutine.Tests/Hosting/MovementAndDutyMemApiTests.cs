using System.Numerics;
using AEAssist4.CombatRoutine;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Framework.Di;
using AEAssist4.Framework.MemApi;
using AEAssist4.Framework.Modules;
using AEAssist4.Framework.Services;
using AEAssist4.Simulation;
using AEAssist4.Simulator.Mocks;
using Dalamud.Game.ClientState.Objects.Enums;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Hosting;

/// <summary>
/// 验证 Phase 1A 宿主底层 MemApi 接缝、Navex IPC 零异常降级、SimulatorEnvironment 账本装配、
/// WorldHintsProvider 合并语义及模拟战斗世界扩展。
/// </summary>
public sealed class MovementAndDutyMemApiTests
{
    [Fact]
    public void SimulatorEnvironmentLedgerAndContainerResolveAllNewMemApiServices()
    {
        var expectedServices = new[]
        {
            typeof(IMemApiMovement),
            typeof(IMemApiWorldInteraction),
            typeof(IMemApiDutyControl),
            typeof(IMemApiNpcRepair),
            typeof(IMemApiEventDialog),
            typeof(IMemApiReturn),
            typeof(IMemApiNavigation),
            typeof(IMemApiCollision)
        };

        foreach (var serviceType in expectedServices)
        {
            Assert.Contains(SimulatorEnvironment.Ledger, entry =>
                entry.Service == serviceType
                && entry.Verdict == AdapterVerdict.SubstitutedForSimulator
                && entry.Substitute is not null);
        }

        var world = new SimulatedCombatWorld();
        using var host = new MockDalamudHost(world);
        var services = new ServiceCollection();
        services.AddSingleton<IDalamudHost>(host);
        ServiceRegistrar.Register(services);
        SimulatorEnvironment.Apply(services, world);

        using var provider = services.BuildServiceProvider();
        Assert.IsType<MockMemApiMovement>(provider.GetRequiredService<IMemApiMovement>());
        Assert.IsType<MockMemApiWorldInteraction>(provider.GetRequiredService<IMemApiWorldInteraction>());
        Assert.IsType<MockMemApiDutyControl>(provider.GetRequiredService<IMemApiDutyControl>());
        Assert.IsType<MockMemApiNavigation>(provider.GetRequiredService<IMemApiNavigation>());
        var collision = Assert.IsType<MockMemApiCollision>(provider.GetRequiredService<IMemApiCollision>());
        Assert.False(collision.IsAvailable);

        var data = Assert.IsType<MockMemApiData>(provider.GetRequiredService<IMemApiData>());
        data.SetActionGeometry(12345, new ActionGeometryInfo(CastType: 2, EffectRange: 8, XAxisModifier: 0, Range: 25, TargetArea: true, OmenId: 1));
        Assert.True(data.TryGetActionGeometry(12345, out var geometry));
        Assert.Equal((byte)2, geometry.CastType);
        Assert.Equal((byte)8, geometry.EffectRange);
        Assert.True(geometry.TargetArea);
        Assert.False(data.TryGetActionGeometry(99999, out _));
    }

    [Fact]
    public void MockMemApiMovementIntegratesPositionStopsOnArrivalAndRespectsManualOverride()
    {
        var world = new SimulatedCombatWorld();
        world.SetPlayer(world.Player with { PositionYalms = Vector3.Zero, IsMoving = false });
        var movement = new MockMemApiMovement(world) { MovementSpeedYalmsPerSec = 6.0f };

        Assert.False(movement.IsOverrideActive);
        Assert.Equal(6.0f, movement.GetMovementSpeed());

        // 向 +X 方向 6y 目标移动：前进 500ms 应走 3y，再前进 600ms 应到达并自动停下。
        movement.MoveTowards(new Vector3(6f, 0f, 0f), arrivalToleranceYalms: 0.25f);
        Assert.True(movement.IsOverrideActive);

        world.Advance(500);
        Assert.InRange(world.Player.PositionYalms.X, 2.95f, 3.05f);
        Assert.True(world.Player.IsMoving);
        Assert.True(movement.IsOverrideActive);

        // 用户手动抢占期间不积分位移。
        movement.SimulatedUserManualOverride = true;
        Assert.True(movement.IsManualMovementActive());
        var posBeforeOverride = world.Player.PositionYalms;
        world.Advance(500);
        Assert.Equal(posBeforeOverride, world.Player.PositionYalms);

        // 释放手动抢占后继续走到终点并自动停止。
        movement.SimulatedUserManualOverride = false;
        world.Advance(600);
        Assert.InRange(world.Player.PositionYalms.X, 5.75f, 6.05f);
        Assert.False(movement.IsOverrideActive);
        Assert.False(world.Player.IsMoving);

        // 方向移动 + Stop + 跳跃计数。
        movement.MoveInDirection(new Vector3(0f, 0f, 1f));
        world.Advance(500);
        Assert.InRange(world.Player.PositionYalms.Z, 2.95f, 3.05f);
        movement.Stop();
        Assert.False(movement.IsOverrideActive);
        Assert.False(world.Player.IsMoving);

        Assert.True(movement.TryJump());
        Assert.Equal(1, movement.JumpCount);
        Assert.Equal(world.MonotonicTimeMs, movement.LastJumpAtMs);
    }

    [Fact]
    public void MockMemApiWorldInteractionEnumeratesAndConsumesTreasureChests()
    {
        var world = new SimulatedCombatWorld();
        world.SetPlayer(world.Player with { PositionYalms = new Vector3(0f, 0f, 0f) });
        world.AddTreasureChest(objectId: 5001, dataId: 2000101, new Vector3(2f, 0f, 0f), "Boss Coffer");
        world.AddEventObject(objectId: 5002, dataId: 2000202, new Vector3(12f, 0f, 0f), "Shortcut Exit", eventId: 0x000A0001u);

        var interaction = new MockMemApiWorldInteraction(world) { MaxInteractDistanceYalms = 4.0f };
        Span<WorldInteractableSnapshot> buffer = new WorldInteractableSnapshot[8];

        var count = interaction.CopyInteractables(buffer, maxDistanceYalms: 30f);
        Assert.Equal(2, count);
        Assert.Equal(WorldInteractableKind.Treasure, buffer[0].Kind);
        Assert.True(buffer[0].IsInteractable);
        Assert.Equal(WorldInteractableKind.EventObject, buffer[1].Kind);
        Assert.Equal(0x000A0001u, buffer[1].EventId);

        // 距离太远交互失败。
        Assert.False(interaction.TryInteract(5002));
        // 距离内开启宝箱成功并自动标记为不可再交互。
        Assert.True(interaction.TryInteract(5001));
        Assert.Equal(5001UL, Assert.Single(interaction.InteractedEntityIds));
        Assert.True(interaction.TryGetInteractable(5001, out var opened));
        Assert.False(opened.IsInteractable);
        Assert.False(interaction.TryInteract(5001));
    }

    [Fact]
    public void MockMemApiDutyControlHandlesQueueConfirmLootReviveCutsceneAndDurability()
    {
        var world = new SimulatedCombatWorld();
        var control = new MockMemApiDutyControl(world)
        {
            Durability = new EquipmentDurabilitySummary(12, 15, 2, false)
        };

        Assert.True(control.TryQueueTrustDuty(900, new byte[] { 1, 2, 3 }));
        Assert.Equal(900u, control.LastQueuedTrustConditionId);
        Assert.Equal(new byte[] { 1, 2, 3 }, control.LastQueuedTrustMembers.ToArray());

        Assert.True(control.TryQueueDutySupport(901));
        Assert.Equal(901u, control.LastQueuedDutySupportConditionId);

        var options = new DutyQueueOptions(UnrestrictedParty: true, LevelSync: false);
        Assert.True(control.TryQueueRegularDuty(902, in options));
        Assert.Equal(DutyQueueState.ConfirmReady, control.GetQueueState());
        Assert.True(control.IsDutyConfirmOpen());
        Assert.True(control.TryConfirmDuty());
        Assert.Equal(DutyState.InProgress, world.Encounter.DutyState);

        control.SetPendingLoot([new PendingLootItem(0, 40001, 7001, true, true, true, false)]);
        Span<PendingLootItem> lootBuf = new PendingLootItem[4];
        Assert.Equal(1, control.CopyPendingLoot(lootBuf));
        Assert.True(control.TryRollLoot(0, LootRollAction.Greed));
        Assert.False(control.TryRollLoot(0, LootRollAction.Pass));
        Assert.Single(control.LootRollHistory);

        control.InCutscene = true;
        Assert.True(control.IsInCutscene());
        Assert.True(control.TrySkipCutscene());
        Assert.False(control.IsInCutscene());

        world.SetPlayer(world.Player with { IsDead = true, CurrentHp = 0 });
        control.RevivePromptOpen = true;
        Assert.True(control.IsRevivePromptOpen());
        Assert.True(control.TryConfirmRevive());
        Assert.False(world.Player.IsDead);

        var durabilityBefore = control.ReadEquippedDurability(thresholdPercent: 20);
        Assert.Equal(15, durabilityBefore.LowestConditionPercent);
        Assert.True(durabilityBefore.ItemsBelowThresholdCount >= 1);
        Assert.True(control.TrySelfRepairEquipped());
        Assert.Equal(100, control.ReadEquippedDurability(thresholdPercent: 20).LowestConditionPercent);
        Assert.True(control.TryEquipRecommendedGear());
        Assert.Equal(1, control.EquipRecommendedGearCount);

        Assert.True(control.TryLeaveDuty());
        Assert.Equal(DutyState.None, world.Encounter.DutyState);
    }

    [Fact]
    public void MemApiNavigationDegradesWithoutExceptionsWhenNavexIsAbsentAndMockNavigationSupportsObstacles()
    {
        var world = new SimulatedCombatWorld();
        using var host = new MockDalamudHost(world);
        using var prodNav = new MemApiNavigation(host.PluginInterface);

        // 未装 Navex 时零异常降级。
        Assert.False(prodNav.IsAvailable);
        Assert.Equal(0L, prodNav.SessionEpoch);
        Assert.False(prodNav.IsGroundReady);
        Assert.False(prodNav.QueryGroundContains(Vector3.Zero));
        Assert.Null(prodNav.QueryGroundNearestPoint(Vector3.Zero, new Vector3(2f)));
        Assert.False(prodNav.QueryGroundIsConnected(Vector3.Zero, Vector3.UnitX));
        Assert.False(prodNav.QueryGroundHasLineOfSight(Vector3.Zero, Vector3.UnitX));
        Assert.Equal(0UL, prodNav.PlanCreate(Vector3.Zero, Vector3.UnitX));
        Assert.False(prodNav.PlanCancel(1));
        Assert.Null(prodNav.PlanGetInfo(1));
        prodNav.PlanRelease(1);

        // 模拟 Navex：可行走边界、障碍物、LOS、纯规划计划生命周期与 SessionEpoch。
        var mockNav = new MockMemApiNavigation(world)
        {
            WalkableMinXZ = new Vector2(-20f, -20f),
            WalkableMaxXZ = new Vector2(20f, 20f)
        };
        mockNav.AddObstacleCircle(new Vector3(5f, 0f, 0f), 2f);

        Assert.True(mockNav.QueryGroundContains(Vector3.Zero));
        Assert.False(mockNav.QueryGroundContains(new Vector3(5f, 0f, 0f)));
        Assert.False(mockNav.QueryGroundHasLineOfSight(Vector3.Zero, new Vector3(10f, 0f, 0f)));
        Assert.True(mockNav.QueryGroundHasLineOfSight(Vector3.Zero, new Vector3(0f, 0f, 10f)));

        var nearest = mockNav.QueryGroundNearestPoint(new Vector3(5f, 0f, 0f), new Vector3(5f, 2f, 5f));
        Assert.NotNull(nearest);
        Assert.True(mockNav.QueryGroundContains(nearest!.Value));

        var planId = mockNav.PlanCreate(Vector3.Zero, new Vector3(0f, 0f, 10f));
        Assert.NotEqual(0UL, planId);
        Assert.Equal(1, mockNav.ActivePlanCount);
        Assert.Equal(NavigationPlanState.Ready, mockNav.PlanGetInfo(planId)?.State);

        Assert.True(mockNav.PlanCancel(planId));
        Assert.Equal(NavigationPlanState.Canceled, mockNav.PlanGetInfo(planId)?.State);
        mockNav.PlanRelease(planId);
        Assert.Equal(0, mockNav.ActivePlanCount);
        Assert.Null(mockNav.PlanGetInfo(planId));

        var epochBefore = mockNav.SessionEpoch;
        Assert.Equal(epochBefore + 1, mockNav.BumpSessionEpoch());
    }

    [Fact]
    public void SimulatedWorldExposesNpcCastGeometryMechanicEventsAndIsNpcBuddy()
    {
        var world = new SimulatedCombatWorld();
        var boss = new EntitySnapshot(
            ObjectId: 77,
            DataId: 9001,
            Category: CombatEntityCategory.Hostile,
            PositionYalms: new Vector3(0f, 0f, 10f),
            HitboxRadiusYalms: 3f,
            FacingRadians: MathF.PI,
            IsMoving: false,
            IsCasting: false,
            CastActionId: null,
            CastRemainingMs: null,
            IsTargetable: true,
            IsHostile: true,
            IsDead: false,
            InCombat: true,
            CurrentHp: 100_000,
            MaxHp: 100_000,
            CurrentMp: 0,
            MaxMp: 0,
            CurrentTargetObjectId: world.Player.ObjectId);
        world.SetEntities([new SimEntity(boss, "Boss")]);
        world.SetParty(
        [
            new PartyMemberSnapshot(1, world.Player.ObjectId, world.Player.Job, world.Player.Level, 100, 100, 10_000, 10_000, false),
            new PartyMemberSnapshot(2, 88, JobId.Paladin, 90, 100, 100, 10_000, 10_000, false) { IsNpcBuddy = true }
        ]);

        var castLoc = new Vector3(3f, 0f, 4f);
        const float castRot = 1.25f;
        world.StartNpcCast(77, 30001, castMs: 3000, targetObjectId: world.Player.ObjectId, castLocation: castLoc, castRotation: castRot);
        world.EmitMapEffect(index: 5, s1: 0x0001, s2: 0x0002);
        world.EmitTether(77, world.Player.ObjectId, tetherId: 84);
        world.EmitHeadmarker(world.Player.ObjectId, headmarkerId: 161);

        Span<EntitySnapshot> entities = new EntitySnapshot[8];
        Assert.True(world.TryCopyEntities(entities, out var entityCount));
        Assert.Equal(1, entityCount);
        Assert.Equal(castLoc, entities[0].CastLocation);
        Assert.Equal(castRot, entities[0].CastRotation);

        Span<PartyMemberSnapshot> party = new PartyMemberSnapshot[4];
        Assert.True(world.TryCopyParty(party, out var partyCount));
        Assert.Equal(2, partyCount);
        Assert.False(party[0].IsNpcBuddy);
        Assert.True(party[1].IsNpcBuddy);

        Assert.True(WorldObjectReader.TryRead(world, 88, out var buddyFacts));
        Assert.Equal(ObjectKind.BattleNpc, buddyFacts.Kind);

        Span<CombatEvent> events = new CombatEvent[16];
        var evCount = world.CopyEvents(0, world.MonotonicTimeMs, events, out _);
        var slice = events[..evCount].ToArray();
        Assert.Contains(slice, e => e.Kind == CombatEventKind.MapEffect && e.AuxiliaryValue == 5 && e.ActionId == 0x00020001u);
        Assert.Contains(slice, e => e.Kind == CombatEventKind.Tether && e.ActorObjectId == 77 && e.TargetObjectId == world.Player.ObjectId && e.ActionId == 84);
        Assert.Contains(slice, e => e.Kind == CombatEventKind.Headmarker && e.TargetObjectId == world.Player.ObjectId && e.ActionId == 161);

        // 读条结束后 CastLocation / CastRotation 清空。
        world.Advance(3000);
        Assert.True(world.TryCopyEntities(entities, out _));
        Assert.Null(entities[0].CastLocation);
        Assert.Null(entities[0].CastRotation);
    }

    [Fact]
    public void SnapshotSourceTrustActiveSamplingBypassesIdleThrottling()
    {
        var world = new SimulatedCombatWorld();
        world.SetEncounter(world.Encounter with { InCombat = false });
        world.AddTreasureChest(6001, 2000101, new Vector3(1f, 0f, 0f), "Chest");

        using var host = new MockDalamudHost(world);
        var combat = new MockMemApiCombat(world);
        using var source = new MemApiCombatFrameSnapshotSource(
            host.ClientState,
            host.PlayerState,
            host.ObjectTable,
            host.PartyList,
            host.TargetManager,
            host.Condition,
            new MockMemApiJobGauge(world),
            new StubCountdown(),
            new MockMemApiDuty(world),
            world,
            combat,
            new MemApiTarget(host.TargetManager, host.ObjectTable, new MockTargetFacts(world), combat),
            new StubPotionResolver(),
            world.Clock,
            new MockMemApiData());

        source.SetIdleSampling(skipHeavy: true);
        Span<EntitySnapshot> buffer = new EntitySnapshot[16];

        // 脱战空闲降频开启时跳过实体采样。
        Assert.True(source.TryCopyEntities(buffer, out var idleCount));
        Assert.Equal(0, idleCount);

        // 启用 TrustActiveSampling 后抑制空闲降频，脱战期间仍能采到实体。
        source.SetTrustActiveSampling(true);
        Assert.True(source.TryCopyEntities(buffer, out var activeCount));
        Assert.True(activeCount > 0);
    }

    private sealed class StubCountdown : IMemApiCountdown
    {
        public bool IsActive() => false;
        public float TimeRemaining() => 0f;
        public float Timer() => 0f;
    }

    private sealed class StubPotionResolver : IPotionItemResolver
    {
        public uint? ResolveForJob(JobId? job) => null;
        public Config.PotionStat? StatForJob(JobId? job) => null;
    }

    [Fact]
    public void WorldHintsFrameOutputMergeHandlesExclusiveAndConservativeCombination()
    {
        var primary = new WorldHintsFrameOutput(
            WorldHints: new WorldHints
            {
                IsAvailable = true,
                MaxCastTimeMs = 1500,
                IsPositionSafe = true,
                IsDashSafe = false
            },
            HoldCasts: false,
            RaidwideAtMs: 4000,
            MaxCastTimeMs: 1500,
            ShouldCleanseMask: 0b01,
            IsExclusive: false);

        var secondary = new WorldHintsFrameOutput(
            WorldHints: new WorldHints
            {
                IsAvailable = true,
                MaxCastTimeMs = 1000,
                IsPositionSafe = false,
                IsDashSafe = true
            },
            HoldCasts: true,
            RaidwideAtMs: 3000,
            MaxCastTimeMs: 1000,
            ShouldCleanseMask: 0b10,
            IsExclusive: false);

        var merged = WorldHintsFrameOutput.Merge(in primary, in secondary);
        Assert.True(merged.HoldCasts);
        Assert.Equal(1000L, merged.MaxCastTimeMs);
        Assert.Equal(1000L, merged.WorldHints.MaxCastTimeMs);
        Assert.Equal(3000L, merged.RaidwideAtMs);
        Assert.Equal(0b11UL, merged.ShouldCleanseMask);
        Assert.Equal(false, merged.WorldHints.IsPositionSafe);
        Assert.Equal(false, merged.WorldHints.IsDashSafe);

        // 声明独占时完全屏蔽次级提供方，避免双重门控叠加。
        var exclusivePrimary = primary with { IsExclusive = true };
        var exclusiveMerged = WorldHintsFrameOutput.Merge(in exclusivePrimary, in secondary);
        Assert.Equal(exclusivePrimary, exclusiveMerged);
        Assert.False(exclusiveMerged.HoldCasts);
        Assert.Equal(1500L, exclusiveMerged.MaxCastTimeMs);
    }

    [Fact]
    public void WorldHintsFrameOutputMergePreservesGazeOnlyOutput()
    {
        var gazeOnly = new WorldHintsFrameOutput(default, ForbiddenDirectionsNextInMs: 1200);
        var empty = default(WorldHintsFrameOutput);

        var mergedPrimary = WorldHintsFrameOutput.Merge(in gazeOnly, in empty);
        Assert.Equal(1200L, mergedPrimary.ForbiddenDirectionsNextInMs);

        var mergedSecondary = WorldHintsFrameOutput.Merge(in empty, in gazeOnly);
        Assert.Equal(1200L, mergedSecondary.ForbiddenDirectionsNextInMs);
    }
}
