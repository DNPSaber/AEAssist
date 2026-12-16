using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Framework.MemApi;
using AEAssist4.Jobs;
using AEAssist4.Simulation;
using Xunit;
using MemApiActionKind = AEAssist4.Framework.MemApi.NativeActionKind;

namespace AEAssist4.CombatRoutine.Tests;

/// <summary>
/// 端到端业务行为测试：不修改宿主封闭枚举，仅通过自定义职业定义的 <see cref="IJobSimulationHooks"/>
/// 与自管量谱元数据驱动自定义施放条件、施放后效果、动态威力、动态复唱与自定义量谱越界校验。
/// </summary>
public sealed class JobSimulationHooksTests
{
    private const uint BuilderActionId = 90_001;
    private const uint FinisherActionId = 90_002;
    private const uint FastStrikeActionId = 90_003;
    private const uint CooldownAbilityId = 90_004;
    private const uint OverrideCheckActionId = 90_005;

    private const uint EmpowerStatusId = 80_001;
    private const uint TargetMarkStatusId = 80_002;
    private const uint RequiredMissingStatusId = 80_003;

    private const byte ChargeSlot = 0;
    private const byte ComboTierSlot = 1;
    private const byte UndeclaredSlot = 9;
    private const ulong TargetId = 7;

    [Fact]
    public void CustomJobHooksDriveConditionsEffectsPotencyRecastAndCustomGaugeEndToEnd()
    {
        var hooks = new CustomHookJobWorld();
        var world = new SimulatedCombatWorld(JobId.RedMage, hooks);
        world.SetPassiveMpRegen(false);
        world.SetPlayer(SimulatedPlayer.Default with { Job = JobId.RedMage, Level = 100, CurrentMp = 5_000, MaxMp = 10_000 });
        world.SetEntities([
            new SimEntity(new EntitySnapshot(1, 1, CombatEntityCategory.Friendly, Vector3.Zero, 0, 0, null, null, null, null, true, false, false, null, 100, 100, 5_000, 10_000, null), "Player"),
            new SimEntity(new EntitySnapshot(TargetId, 100, CombatEntityCategory.Hostile, new Vector3(0, 0, 3), 1, 0, null, null, null, null, true, true, false, null, 100, 100, 0, 0, null), "Boss"),
            new SimEntity(new EntitySnapshot(8, 101, CombatEntityCategory.Hostile, new Vector3(2, 0, 3), 1, 0, null, null, null, null, true, true, false, null, 100, 100, 0, 0, null), "Add")
        ]);
        world.SetCurrentTarget(TargetId);
        world.DeclareRange(hooks.Actions);

        var target = ResolvedActionTarget.ForObjectId(TargetId);

        // 1. 自定义量谱元数据越界与未声明槽位校验：越界和未声明槽位拒绝写入且不改变状态。
        Assert.True(world.TryReadCustomGaugeField(ChargeSlot, out var initialCharges));
        Assert.Equal(0, initialCharges);
        Assert.False(world.TryWriteCustomGaugeField(ChargeSlot, -1));
        Assert.False(world.TryWriteCustomGaugeField(ChargeSlot, 4));
        Assert.False(world.TryWriteCustomGaugeField(UndeclaredSlot, 1));
        Assert.True(world.TryReadCustomGaugeField(ChargeSlot, out var afterInvalidWrites));
        Assert.Equal(0, afterInvalidWrites);

        // 2. 自定义施放条件：终结技要求自定义槽位 ChargeSlot >= 2，此时不可用且 TryUseAction 被拒。
        Assert.False(world.IsReady(FinisherActionId));
        var rejectedFinisher = world.TryUseAction(FinisherActionId, MemApiActionKind.Action, target);
        Assert.False(rejectedFinisher.Succeeded);

        // 先放一次冷却 30s 的能力技，用于后续验证 ApplyAfterAction 推进复唱。
        Assert.True(world.TryUseAction(CooldownAbilityId, MemApiActionKind.Action, target).Succeeded);
        Assert.Equal(30_000f, world.GetCooldownMs(CooldownAbilityId));

        // 3. 施放蓄力技两次：ApplyAfterAction 递增自定义量谱槽位、挂自身与目标状态、回蓝、缩短 CooldownAbility 5s。
        world.Advance(1_000);
        Assert.True(world.TryUseAction(BuilderActionId, MemApiActionKind.Action, target).Succeeded);
        Assert.True(world.TryReadCustomGaugeField(ChargeSlot, out var chargesAfterFirst));
        Assert.Equal(1, chargesAfterFirst);
        Assert.Equal(5_500u, world.Player.CurrentMp);
        // 30_000 - 1_000(Advance) - 5_000(hook advance) = 24_000
        Assert.Equal(24_000f, world.GetCooldownMs(CooldownAbilityId));
        Assert.False(world.IsReady(FinisherActionId));

        world.Advance(2_500);
        Assert.True(world.TryUseAction(BuilderActionId, MemApiActionKind.Action, target).Succeeded);
        Assert.True(world.TryReadCustomGaugeField(ChargeSlot, out var chargesAfterSecond));
        Assert.Equal(2, chargesAfterSecond);
        Assert.Equal(6_000u, world.Player.CurrentMp);
        // 刚打完 BuilderAction 仍在 GCD/动画锁中，等待 GCD 转完后 Finisher 才就绪。
        world.Advance(2_500);
        Assert.True(world.IsReady(FinisherActionId));

        // 4. 动态复唱缩减：存在自身增益 EmpowerStatus 时，FastStrike 复唱从 2500ms 缩至 1500ms。
        Assert.Equal(TimeSpan.FromMilliseconds(1_500), world.GetRecastTime(FastStrikeActionId));
        Assert.True(world.TryUseAction(FastStrikeActionId, MemApiActionKind.Action, target).Succeeded);
        Assert.Equal(1_500f, world.GetGCDDurationMs());

        // 5. 动态威力修正：终结技基础威力 300，钩子按自定义量谱(2) * 100 + 目标标记(+50) + 目标数(2) * 25 = 600。
        world.Advance(1_500);
        var potencyBeforeFinisher = world.TotalPotency;
        Assert.True(world.TryUseAction(FinisherActionId, MemApiActionKind.Action, target).Succeeded);
        Assert.Equal(600d, world.TotalPotency - potencyBeforeFinisher);

        // ApplyAfterAction 消耗自定义槽位与自身增益及目标标记。
        Assert.True(world.TryReadCustomGaugeField(ChargeSlot, out var chargesAfterFinisher));
        Assert.Equal(0, chargesAfterFinisher);
        Assert.Equal(TimeSpan.FromMilliseconds(2_500), world.GetRecastTime(FastStrikeActionId));

        // 6. EvaluateCondition 返回 true 可覆写通用前提（OverrideCheckAction 声明了不存在的状态前提，但槽位 ComboTierSlot == 1 时钩子放行）。
        world.Advance(2_500);
        Assert.False(world.IsReady(OverrideCheckActionId));
        Assert.True(world.TryWriteCustomGaugeField(ComboTierSlot, 1));
        Assert.True(world.IsReady(OverrideCheckActionId));
        Assert.True(world.TryUseAction(OverrideCheckActionId, MemApiActionKind.Action, target).Succeeded);
    }

    // 纯测试用自定义世界声明与钩子挂接点。
    private sealed class CustomHookJobWorld : IJobWorld
    {
        private static readonly CustomGaugeFieldMetadata[] Metadata =
        [
            new(ChargeSlot, "custom-charge", 0, 3),
            new(ComboTierSlot, "custom-tier", 0, 2)
        ];

        private static readonly SimulatedActionSpec[] ActionList =
        [
            SimulatedActionSpec.Gcd(BuilderActionId, recastMs: 2_500, rangeYalms: 25f) with { Level = 1, Potency = 200 },
            SimulatedActionSpec.Gcd(FinisherActionId, recastMs: 2_500, rangeYalms: 25f) with { Level = 1, Potency = 300 },
            SimulatedActionSpec.Gcd(FastStrikeActionId, recastMs: 2_500, rangeYalms: 25f) with { Level = 1, Potency = 250 },
            SimulatedActionSpec.Ogcd(CooldownAbilityId, recastMs: 30_000, rangeYalms: 25f) with { Level = 1, Potency = 150 },
            SimulatedActionSpec.Gcd(OverrideCheckActionId, recastMs: 2_500, rangeYalms: 25f) with
            {
                Level = 1,
                Potency = 180,
                Preconditions = [SimulatedActionCondition.OwnsStatus(RequiredMissingStatusId)]
            }
        ];

        public IReadOnlyList<SimulatedActionSpec> Actions => ActionList;
        public SimulatedActionSpec? Potion => null;
        public JobWorldTiming Timing { get; } = new();
        public IReadOnlyList<SimulatedGaugeRule> GaugeRules => [];
        public IReadOnlyList<SimulatedDamageModifier> DamageModifiers => [];
        public IReadOnlyList<SimulatedRateModifier> RateModifiers => [];
        public IReadOnlyList<SimulatedPotencyScaling> PotencyScalings => [];
        public IReadOnlyList<SimulatedLinearPotencyScaling> LinearPotencyScalings => [];
        public IReadOnlyList<SimulatedHitScaling> HitScalings => [];
        public IReadOnlyList<CustomGaugeFieldMetadata> CustomGaugeFields => Metadata;
        public IJobSimulationHooks SimulationHooks { get; } = new CustomSimulationHooks();

        public JobGaugeModel CreateGaugeModel() => new CustomHookGaugeModel(Metadata);
        public bool TryReadGaugeField(in JobGaugePayload gauge, SimulatedGaugeFieldId field, out int value) { value = 0; return false; }
        public IReadOnlyList<SimulatedActionSpec> ActionsForLevel(byte level) => ActionList;
        public bool TryGetActionId(string catalogKey, out uint? actionId) { actionId = null; return false; }
    }

    // 自管自定义槽位读写的测试量谱模型。
    private sealed class CustomHookGaugeModel(IReadOnlyList<CustomGaugeFieldMetadata> metadata) : JobGaugeModel
    {
        private readonly int[] _slots = new int[2];

        public override JobGaugeKind Kind => JobGaugeKind.RedMage;
        public override IReadOnlyList<CustomGaugeFieldMetadata> CustomGaugeFields => metadata;

        public override void SetPayload(in JobGaugePayload payload)
        {
        }

        public override JobGaugePayload GetPayload() => new(Kind, 1, null) { RedMage = default(RedMageGauge) };
        public override void Apply(in SimulatedGaugeEffect effect)
        {
        }

        public override bool TryReadField(SimulatedGaugeFieldId field, out int value)
        {
            value = 0;
            return false;
        }

        public override bool TryReadCustomField(byte slot, out int value)
        {
            if (slot < _slots.Length)
            {
                value = _slots[slot];
                return true;
            }

            value = 0;
            return false;
        }

        public override bool TryWriteCustomField(byte slot, int value)
        {
            if (slot >= _slots.Length)
                return false;
            _slots[slot] = value;
            return true;
        }

        public override JobGaugeModel Clone()
        {
            var copy = new CustomHookGaugeModel(metadata);
            Array.Copy(_slots, copy._slots, _slots.Length);
            return copy;
        }
    }

    // 测试用职业模拟钩子实现。
    private sealed class CustomSimulationHooks : IJobSimulationHooks
    {
        public bool? EvaluateCondition(uint actionId, ISimulatedWorldView world)
        {
            if (actionId == FinisherActionId)
                return world.TryReadCustomGaugeField(ChargeSlot, out var charges) && charges >= 2;

            if (actionId == OverrideCheckActionId)
                return world.TryReadCustomGaugeField(ComboTierSlot, out var tier) && tier >= 1 ? true : null;

            return null;
        }

        public void ApplyAfterAction(uint actionId, ISimulatedWorldView world, ISimulatedWorldMutator mutator)
        {
            if (actionId == BuilderActionId)
            {
                world.TryReadCustomGaugeField(ChargeSlot, out var charges);
                mutator.TryWriteCustomGaugeField(ChargeSlot, charges + 1);
                mutator.ApplyPlayerStatus(EmpowerStatusId, 15_000, stacks: (byte)(charges + 1));
                mutator.ApplyTargetStatus(TargetMarkStatusId, 15_000);
                mutator.ModifyMp(500);
                mutator.AdvanceActionRecastMs(CooldownAbilityId, 5_000);
            }
            else if (actionId == FinisherActionId)
            {
                mutator.TryWriteCustomGaugeField(ChargeSlot, 0);
                mutator.RemovePlayerStatus(EmpowerStatusId);
                mutator.RemoveTargetStatus(TargetMarkStatusId);
            }
        }

        public int? AdjustPotency(uint actionId, int basePotency, ISimulatedWorldView world)
        {
            if (actionId != FinisherActionId)
                return null;

            world.TryReadCustomGaugeField(ChargeSlot, out var charges);
            var bonus = charges * 100;
            if (world.HasTargetStatus(TargetMarkStatusId) && world.TargetStatusRemainingMs(TargetMarkStatusId) > 0)
                bonus += 50;
            bonus += world.TargetCount * 25;
            return basePotency + bonus;
        }

        public int? AdjustRecastMs(uint actionId, int baseRecastMs, ISimulatedWorldView world)
        {
            if (actionId == FastStrikeActionId && world.HasPlayerStatus(EmpowerStatusId))
                return 1_500;
            return null;
        }
    }
}
