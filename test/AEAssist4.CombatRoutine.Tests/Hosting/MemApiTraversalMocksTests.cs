using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Framework.Di;
using AEAssist4.Framework.MemApi;
using AEAssist4.Simulation;
using AEAssist4.Simulator.Mocks;
using Dalamud.Game.ClientState.Conditions;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Hosting;

/// <summary>
/// 验证副本特殊动作槽位感知、战斗内 BattleNpc 交互体 64 位寻址、玩家位移/跨区/占用标志，
/// 以及离线模拟器替身（含 RTT 延迟生效与跳板抛物线飞行）的端到端行为。
/// </summary>
public sealed class MemApiTraversalMocksTests
{
    [Fact]
    public void ReadDutyActionsReadsSlotsIndependentlyWhenSlotZeroIsInactiveAndSupportsRttDelay()
    {
        const uint inactiveActionId = 99001;
        const uint levitateActionId = 99002;
        const uint levitateAdjustedId = 99012;
        const uint levitateStatusId = 4401;

        var world = new SimulatedCombatWorld();
        var mockActions = new MockMemApiAction(world)
        {
            SimulatedActionEffectDelayMs = 200
        };

        // 0 号槽未激活，1 号槽激活：验证 0 号槽不会遮蔽 1 号槽。
        mockActions.SetDutyActionSlot(0, new DutyActionSlotSnapshot(
            ActionId: inactiveActionId,
            AdjustedActionId: inactiveActionId,
            IsActive: false,
            CurrentCharges: 0,
            MaxCharges: 1,
            CooldownRemainingMs: 0f,
            CastTimeMs: 0f,
            IsGcd: false,
            IsTargetArea: false,
            RangeYalms: 0f));

        mockActions.SetDutyActionSlot(
            slotIndex: 1,
            snapshot: new DutyActionSlotSnapshot(
                ActionId: levitateActionId,
                AdjustedActionId: levitateAdjustedId,
                IsActive: true,
                CurrentCharges: 2,
                MaxCharges: 2,
                CooldownRemainingMs: 0f,
                CastTimeMs: 0f,
                IsGcd: false,
                IsTargetArea: false,
                RangeYalms: 0f),
            recastDurationMs: 5_000f,
            onEffectApplied: static (w, _, _) => w.ApplyPlayerStatus(levitateStatusId, 30_000));

        Span<DutyActionSlotSnapshot> slots = new DutyActionSlotSnapshot[5];
        var count = mockActions.ReadDutyActions(slots);
        Assert.Equal(2, count);
        Assert.False(slots[0].IsActive);
        Assert.Equal(inactiveActionId, slots[0].ActionId);
        Assert.True(slots[1].IsActive);
        Assert.Equal(levitateActionId, slots[1].ActionId);
        Assert.Equal(levitateAdjustedId, slots[1].AdjustedActionId);
        Assert.Equal((byte)2, slots[1].CurrentCharges);
        Assert.Equal((byte)2, slots[1].MaxCharges);

        // 首次观测动作序号以完成基线播种。
        _ = mockActions.ReadActionSequence();

        var useResult = mockActions.TryUseAction(
            levitateActionId,
            NativeActionKind.Action,
            ResolvedActionTarget.ForObjectId(world.Player.ObjectId));
        Assert.True(useResult.Succeeded);
        Assert.Single(mockActions.DutyActionUseHistory);
        Assert.Equal(1, mockActions.PendingEffectCount);

        // 在 200ms RTT 窗口内：冷却、充能与状态尚未落地，用于复现防连按/双切竞态窗口。
        world.Advance(100);
        Assert.True(mockActions.IsActionOffCooldown(levitateActionId));
        Assert.Equal(2u, mockActions.CurrentCharges(levitateActionId));
        Assert.False(world.HasPlayerStatus(levitateStatusId));
        Assert.Equal(1, mockActions.PendingEffectCount);

        // 跨过 200ms RTT 后：效果落地，状态施加、充能扣减、冷却开始且动作序号推进。
        world.Advance(100);
        Assert.Equal(0, mockActions.PendingEffectCount);
        Assert.True(world.HasPlayerStatus(levitateStatusId));
        Assert.Equal(1u, mockActions.CurrentCharges(levitateActionId));
        Assert.InRange(mockActions.GetCooldownMs(levitateActionId), 4_950f, 5_000f);

        var seq = mockActions.ReadActionSequence();
        Assert.True(seq.Available);
        Assert.True(seq.Advanced);
        Assert.Equal(levitateAdjustedId, seq.ActionId);

        // 推进 2 秒后，ReadDutyActions 应读出实时递减后的剩余冷却。
        world.Advance(2_000);
        Assert.Equal(2, mockActions.ReadDutyActions(slots));
        Assert.InRange(slots[1].CooldownRemainingMs, 2_950f, 3_050f);
    }

    [Fact]
    public void ProdMemApiActionReadDutyActionsDegradesCleanlyOutsideGameProcess()
    {
        var world = new SimulatedCombatWorld();
        using var host = new MockDalamudHost(world);
        var prodActions = new MemApiAction(host.DataManager, host.ObjectTable, host.PlayerState, world.Clock);

        Span<DutyActionSlotSnapshot> buffer = new DutyActionSlotSnapshot[5];
        Assert.Equal(0, prodActions.ReadDutyActions(buffer));
    }

    [Fact]
    public void WorldInteractionDistinguishesIncludeBattleNpcsAndMatchesNearestBy64BitId()
    {
        const uint switchDataId = 2012345;
        const ulong eventObjId = 0x2000_0000_0000_0101UL;
        const ulong untargetableHelperId = 0x4000_0000_0000_0201UL;
        const ulong nearSwitchId = 0x4000_0000_0000_0202UL;
        const ulong farSwitchId = 0x4000_0000_0000_0203UL;
        const uint interactedBuffStatusId = 4402;

        var world = new SimulatedCombatWorld();
        world.SetPlayer(world.Player with { PositionYalms = Vector3.Zero });

        var eventObj = new SimEntity(
            CreateEntitySnapshot(eventObjId, dataId: 2000900, new Vector3(3f, 0f, 0f), isTargetable: true),
            "Portal Switch")
        {
            ObjectKind = SimObjectKind.EventObj,
            IsInteractable = true
        };

        var untargetableHelper = new SimEntity(
            CreateEntitySnapshot(untargetableHelperId, dataId: switchDataId, new Vector3(1f, 0f, 0f), isTargetable: false),
            "Hidden Helper")
        {
            ObjectKind = SimObjectKind.BattleNpc,
            IsInteractable = false
        };

        var nearSwitch = new SimEntity(
            CreateEntitySnapshot(nearSwitchId, dataId: switchDataId, new Vector3(2.5f, 0f, 0f), isTargetable: true),
            "Aether Bubble Near")
        {
            ObjectKind = SimObjectKind.BattleNpc,
            IsInteractable = true
        };

        var farSwitch = new SimEntity(
            CreateEntitySnapshot(farSwitchId, dataId: switchDataId, new Vector3(10f, 0f, 0f), isTargetable: true),
            "Aether Bubble Far")
        {
            ObjectKind = SimObjectKind.BattleNpc,
            IsInteractable = true
        };

        world.SetEntities([eventObj, untargetableHelper, nearSwitch, farSwitch]);

        var interaction = new MockMemApiWorldInteraction(world)
        {
            SimulateTargetSwitchOnInteract = true,
            OnInteractEffect = static (w, snap) =>
            {
                if (snap.EntityId == nearSwitchId)
                    w.ApplyPlayerStatus(interactedBuffStatusId, 15_000);
            }
        };

        Span<WorldInteractableSnapshot> buffer = new WorldInteractableSnapshot[8];

        // 默认与 includeBattleNpcs=false 均不枚举 BattleNpc，保持 DutyFlow 既有语义不变。
        Assert.Equal(1, interaction.CopyInteractables(buffer));
        Assert.Equal(eventObjId, buffer[0].EntityId);
        Assert.Equal(1, interaction.CopyInteractables(buffer, includeBattleNpcs: false));

        // includeBattleNpcs=true 仅包含可选中且可见的 BattleNpc，过滤不可选中辅助体。
        var allCount = interaction.CopyInteractables(buffer, includeBattleNpcs: true);
        Assert.Equal(3, allCount);
        Assert.Contains(buffer[..allCount].ToArray(), item => item.EntityId == nearSwitchId && item.Kind == WorldInteractableKind.BattleNpc);
        Assert.Contains(buffer[..allCount].ToArray(), item => item.EntityId == farSwitchId && item.Kind == WorldInteractableKind.BattleNpc);
        Assert.DoesNotContain(buffer[..allCount].ToArray(), item => item.EntityId == untargetableHelperId);

        // TryFindNearestInteractable：未包含 BattleNpc 时查不到；包含时跳过更近的不可选中辅助体并命中 64 位近端开关。
        Assert.False(interaction.TryFindNearestInteractable(switchDataId, Vector3.Zero, 15f, includeBattleNpcs: false, out _));
        Assert.True(interaction.TryFindNearestInteractable(switchDataId, Vector3.Zero, 15f, includeBattleNpcs: true, out var nearest));
        Assert.Equal(nearSwitchId, nearest.EntityId);
        Assert.Equal(WorldInteractableKind.BattleNpc, nearest.Kind);

        // 超出半径返回 false。
        Assert.False(interaction.TryFindNearestInteractable(switchDataId, Vector3.Zero, 1.5f, includeBattleNpcs: true, out _));

        // 对命中的 64 位 BattleNpc 执行交互，验证状态副作用与模拟切目标。
        Assert.True(interaction.TryInteract(nearest.EntityId));
        Assert.True(world.HasPlayerStatus(interactedBuffStatusId));
        Assert.Equal(nearSwitchId, world.CurrentTargetObjectId);

        // 同步验证真实 MemApiWorldInteraction 在 MockObjectTable 下的 includeBattleNpcs 与 64 位查找逻辑。
        using var host = new MockDalamudHost(world);
        var prodInteraction = new MemApiWorldInteraction(host.ObjectTable, host.Condition);
        Assert.Equal(1, prodInteraction.CopyInteractables(buffer, includeBattleNpcs: false));
        Assert.Equal(3, prodInteraction.CopyInteractables(buffer, includeBattleNpcs: true));
        Assert.True(prodInteraction.TryFindNearestInteractable(switchDataId, Vector3.Zero, 15f, includeBattleNpcs: true, out var prodNearest));
        Assert.Equal(nearSwitchId, prodNearest.EntityId);
        Assert.Equal(WorldInteractableKind.BattleNpc, prodNearest.Kind);
    }

    [Fact]
    public void ReadLocomotionFlagsAndSimulateJumpPadFlightProgressDeterministicallyThroughSimulatorEnvironment()
    {
        var world = new SimulatedCombatWorld();
        world.SetPlayer(world.Player with { PositionYalms = new Vector3(0f, 0f, 0f), IsMoving = false });

        using var host = new MockDalamudHost(world);
        var services = new ServiceCollection();
        services.AddSingleton<IDalamudHost>(host);
        ServiceRegistrar.Register(services);
        SimulatorEnvironment.Apply(services, world);

        using var provider = services.BuildServiceProvider();
        var auras = provider.GetRequiredService<IMemApiAura>();
        var movement = Assert.IsType<MockMemApiMovement>(provider.GetRequiredService<IMemApiMovement>());
        var actions = Assert.IsType<MockMemApiAction>(provider.GetRequiredService<IMemApiAction>());
        _ = Assert.IsType<MockMemApiWorldInteraction>(provider.GetRequiredService<IMemApiWorldInteraction>());

        // 初始无标志。
        Assert.Equal(PlayerLocomotionFlags.None, auras.ReadLocomotionFlags());

        // 逐项验证 Jumping61 / BetweenAreas51 / Occupied / Mounted 条件组合。
        host.MockCondition.IsJumping61 = true;
        Assert.Equal(PlayerLocomotionFlags.IsJumping, auras.ReadLocomotionFlags());
        host.MockCondition.IsJumping61 = false;

        host.MockCondition.IsBetweenAreas51 = true;
        var between51Flags = auras.ReadLocomotionFlags();
        Assert.True(between51Flags.HasFlag(PlayerLocomotionFlags.IsBetweenAreas));
        Assert.True(between51Flags.HasFlag(PlayerLocomotionFlags.IsOccupied));
        host.MockCondition.IsBetweenAreas51 = false;

        host.MockCondition.IsOccupied = true;
        Assert.Equal(PlayerLocomotionFlags.IsOccupied, auras.ReadLocomotionFlags());
        host.MockCondition.IsOccupied = false;

        host.MockCondition.SetFlag(ConditionFlag.Mounted, true);
        Assert.Equal(PlayerLocomotionFlags.IsOccupied, auras.ReadLocomotionFlags());
        host.MockCondition.ClearOverrides();
        Assert.Equal(PlayerLocomotionFlags.None, auras.ReadLocomotionFlags());

        // 模拟跳板抛物线飞行：起点 (0, 0, 0) -> 终点 (20, 10, 0)，历时 1.0 秒，抛物线顶点抬升 8y。
        var destination = new Vector3(20f, 10f, 0f);
        movement.SimulateJumpPadFlight(destination, durationSec: 1.0f, arcHeightYalms: 8f);
        Assert.True(movement.IsJumpPadFlightActive);
        Assert.True(auras.ReadLocomotionFlags().HasFlag(PlayerLocomotionFlags.IsJumping));

        // 验证 SimulatorEnvironment 已将 MockMemApiAction 的延迟结算挂接到世界推进步进。
        actions.SimulatedActionEffectDelayMs = 250;
        var effectFired = false;
        actions.SetDutyActionSlot(0, new DutyActionSlotSnapshot(99100, 99100, true, 1, 1, 0f, 0f, false, false, 0f),
            onEffectApplied: (_, _, _) => effectFired = true);
        Assert.True(actions.TryUseAction(99100, NativeActionKind.Action, ResolvedActionTarget.ForObjectId(world.Player.ObjectId)).Succeeded);
        Assert.False(effectFired);

        // 推进 500ms 至抛物线中点：水平位于 (10, _, 0)，高度为线性中点 5y + 顶点 8y = 13y；延迟副本动作也已落地。
        world.Advance(500);
        Assert.True(effectFired);
        Assert.True(movement.IsJumpPadFlightActive);
        Assert.True(auras.ReadLocomotionFlags().HasFlag(PlayerLocomotionFlags.IsJumping));
        Assert.True(world.Player.IsMoving);
        Assert.InRange(world.Player.PositionYalms.X, 9.95f, 10.05f);
        Assert.InRange(world.Player.PositionYalms.Y, 12.95f, 13.05f);
        Assert.Equal(0, movement.MidFlightOverrideAttemptCount);

        // 推进最后 500ms 完成落地：精确落在终点坐标，清空腾空态与移动态。
        world.Advance(500);
        Assert.False(movement.IsJumpPadFlightActive);
        Assert.False(auras.ReadLocomotionFlags().HasFlag(PlayerLocomotionFlags.IsJumping));
        Assert.False(world.Player.IsMoving);
        Assert.Equal(destination, world.Player.PositionYalms);
    }

    private static EntitySnapshot CreateEntitySnapshot(ulong objectId, uint dataId, Vector3 position, bool isTargetable) =>
        new(
            ObjectId: objectId,
            DataId: dataId,
            Category: CombatEntityCategory.Friendly,
            PositionYalms: position,
            HitboxRadiusYalms: 0.5f,
            FacingRadians: 0f,
            IsMoving: false,
            IsCasting: false,
            CastActionId: null,
            CastRemainingMs: null,
            IsTargetable: isTargetable,
            IsHostile: false,
            IsDead: false,
            InCombat: true,
            CurrentHp: 1000,
            MaxHp: 1000,
            CurrentMp: null,
            MaxMp: null,
            CurrentTargetObjectId: null);
}
