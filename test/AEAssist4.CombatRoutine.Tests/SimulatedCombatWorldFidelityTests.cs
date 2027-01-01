using System.Numerics;
using AEAssist4.CombatRoutine;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.CombatRoutine.Ui;
using AEAssist4.Config;
using AEAssist4.Framework.Di;
using AEAssist4.Framework.MemApi;
using AEAssist4.Jobs;
using AEAssist4.Jobs.BlackMage;
using AEAssist4.Jobs.Dancer;
using AEAssist4.Simulation;
using AEAssist4.Simulator.Mocks;
using Microsoft.Extensions.DependencyInjection;
using Xunit;
using ContractActionKind = AEAssist4.CombatRoutine.Contracts.ActionKind;

namespace AEAssist4.CombatRoutine.Tests;

// 模拟世界与宿主保真一致性回归（覆盖 SIM-1 至 SIM-6：单槽预排队、读条完成结算与滑步打断、碰撞箱边缘射程、死亡清理、单人小队兜底与咏唱速度 DoT 快照）。
public sealed class SimulatedCombatWorldFidelityTests
{
    private const ulong PlayerId = 1;
    private const ulong TargetId = 7;

    [Theory]
    [InlineData(false, 1.0)]
    [InlineData(true, 1.118 * 1.05)]
    public void StarfallDanceConvertsDevilmentAndPanelDirectHitOnBothTargets(bool devilment, double rateMultiplier)
    {
        var world = new SimulatedCombatWorld();
        var job = JobCatalog.For(JobId.Dancer)!;
        world.SetPlayer(SimulatedPlayer.Default with { Job = JobId.Dancer, Level = 100 });
        world.DeclareRange(job.World.ActionsForLevel(100));
        world.DeclareRateModifiers([.. job.World.RateModifiers]);
        world.SetCombatStats(new(3112, 2234, 2559));
        world.SetEntities([
            HostileEntity(TargetId, new Vector3(0, 0, 4)),
            HostileEntity(8, new Vector3(0, 0, 6)),
        ]);
        world.SetCurrentTarget(TargetId);
        world.SetStatuses(devilment
            ? [new(PlayerId, DancerJobFacts.FlourishingStarfallStatus, PlayerId, 1000, 1),
               new(PlayerId, DancerJobFacts.DevilmentStatus, PlayerId, 1000, 1)]
            : [new(PlayerId, DancerJobFacts.FlourishingStarfallStatus, PlayerId, 1000, 1)]);

        Assert.True(world.TryUseAction(DancerJobFacts.StarfallDanceId, NativeActionKind.Action,
            ResolvedActionTarget.ForObjectId(TargetId)).Succeeded);

        var damagePerPotency = 1.197 * 1.593 * 1.25 * rateMultiplier;
        Assert.Equal(2, world.DamageEvents);
        Assert.Equal(750d, world.TotalPotency);
        Assert.Equal(750d, world.TotalWeightedPotency);
        Assert.Equal((long)Math.Round(600 * damagePerPotency) + (long)Math.Round(150 * damagePerPotency),
            world.TotalDamageDealt);
        Assert.Equal(750 * damagePerPotency, world.TotalExpectedDamage, 8);
        Assert.Equal(750 * damagePerPotency / 1.106, world.TotalRatedPotency, 8);
        Assert.Equal(750 * damagePerPotency / 1.106, world.TotalAdjustedPotency, 8);
    }

    [Fact]
    public void GuaranteedHitSumsBuffRatesBeforeRoundingDespiteCappedOrdinaryRates()
    {
        const uint buff = 9001;
        var world = new SimulatedCombatWorld();
        world.SetHitRates(new(0.95, 1.593, 0.95, 1.25));
        world.SetEntities([HostileEntity(TargetId, Vector3.Zero)]);
        world.Declare(SimulatedActionSpec.Gcd(101) with { Potency = 100, GuaranteedCriticalDirectHit = true });
        world.DeclareRateModifiers(
            new(SimulatedActionCondition.OwnsStatus(buff), 0.034, 0.034),
            new(SimulatedActionCondition.OwnsStatus(buff), 0.034, 0.034));
        world.SetStatuses([new(PlayerId, buff, PlayerId, 1000, 1)]);

        Assert.True(world.TryUseAction(101, NativeActionKind.Action, ResolvedActionTarget.ForObjectId(TargetId)).Succeeded);

        Assert.Equal(100 * 1.593 * 1.040 * 1.25 * 1.017, world.TotalExpectedDamage, 8);
    }

    [Fact]
    public void GuaranteedCriticalHitConvertsOnlyTheCriticalRateBonus()
    {
        const uint buff = 9001;
        var world = new SimulatedCombatWorld();
        world.SetCombatStats(new(3112, 2234, 2559));
        world.SetEntities([HostileEntity(TargetId, Vector3.Zero)]);
        world.Declare(SimulatedActionSpec.Gcd(101, animationLockMs: 0) with { Potency = 100, GuaranteedCriticalHit = true });
        world.DeclareRateModifiers(new SimulatedRateModifier(SimulatedActionCondition.OwnsStatus(buff), 0.20, 0.20));
        world.SetStatuses([new(PlayerId, buff, PlayerId, 10_000, 1)]);
        var target = ResolvedActionTarget.ForObjectId(TargetId);
        var criticalMultiplier = 1.593 * 1.118;
        var expectedPotency = 100 * criticalMultiplier * (1 + (0.358 + 0.20) * 0.25);

        Assert.True(world.TryUseAction(101, NativeActionKind.Action, target).Succeeded);
        Assert.True(world.LastDamageWasCritical);
        Assert.False(world.LastDamageWasDirectHit);
        Assert.Equal((long)Math.Round(100 * criticalMultiplier * 1.106), world.LastDamageAmount);

        world.Advance(2500);
        Assert.True(world.TryUseAction(101, NativeActionKind.Action, target).Succeeded);
        Assert.True(world.LastDamageWasCritical);
        Assert.True(world.LastDamageWasDirectHit);
        Assert.Equal((long)Math.Round(100 * criticalMultiplier * 1.106 * 1.25), world.LastDamageAmount);
        Assert.Equal(2 * expectedPotency, world.TotalRatedPotency, 8);
        Assert.Equal(2 * expectedPotency * 1.106, world.TotalExpectedDamage, 8);
    }

    [Theory]
    [InlineData(0, 0)]
    [InlineData(-0.20, -0.20)]
    public void NonpositiveRateBonusesDoNotReduceGuaranteedHitDamage(double criticalBonus, double directBonus)
    {
        const uint buff = 9001;
        var world = new SimulatedCombatWorld();
        world.SetHitRates(new(0.5, 1.5, 0.5, 1.25));
        world.SetEntities([HostileEntity(TargetId, Vector3.Zero)]);
        world.Declare(SimulatedActionSpec.Gcd(101) with { Potency = 100, GuaranteedCriticalDirectHit = true });
        world.DeclareRateModifiers(new SimulatedRateModifier(SimulatedActionCondition.OwnsStatus(buff), criticalBonus, directBonus));
        world.SetStatuses([new(PlayerId, buff, PlayerId, 1000, 1)]);

        Assert.True(world.TryUseAction(101, NativeActionKind.Action, ResolvedActionTarget.ForObjectId(TargetId)).Succeeded);

        Assert.Equal(188L, world.LastDamageAmount);
        Assert.Equal(187.5, world.TotalExpectedDamage, 8);
    }

    [Theory]
    [InlineData(true, true, 1.5 * 1.10 * 1.25 * 1.05)]
    [InlineData(true, false, 1.5 * 1.25)]
    [InlineData(false, true, 1.10 * 1.05)]
    [InlineData(false, false, 1.0)]
    public void DelayedAreaDamageUsesRateBonusesAtSubmission(bool guaranteed, bool buffAtSubmission, double expectedMultiplier)
    {
        const uint buff = 9001;
        var world = new SimulatedCombatWorld { EffectLandDelayMs = 500 };
        world.SetHitRates(new(0, 1.5, 0, 1.25));
        world.SetEntities([
            HostileEntity(TargetId, new Vector3(0, 0, 4)),
            HostileEntity(8, new Vector3(0, 0, 6)),
        ]);
        world.Declare(SimulatedActionSpec.Gcd(101, rangeYalms: 25) with
        {
            Potency = 100,
            AoeRadiusYalms = 5,
            AoeSecondaryPotencyMultiplier = 0.5f,
            GuaranteedCriticalDirectHit = guaranteed,
        });
        // 同一增益也决定出手时的段数，以便验证主、副目标的每一段沿用相同的双率。
        world.DeclareHitScalings(new SimulatedHitScaling(101, [new(SimulatedActionCondition.OwnsStatus(buff), 2)]));
        world.DeclareRateModifiers(new SimulatedRateModifier(SimulatedActionCondition.OwnsStatus(buff), 0.20, 0.20));
        if (buffAtSubmission)
            world.SetStatuses([new(PlayerId, buff, PlayerId, 250, 1)]);

        Assert.True(world.TryUseAction(101, NativeActionKind.Action, ResolvedActionTarget.ForObjectId(TargetId)).Succeeded);
        world.Advance(300);
        Assert.Equal(0, world.DamageEvents);
        if (!buffAtSubmission)
            world.SetStatuses([new(PlayerId, buff, PlayerId, 1000, 1)]);
        world.Advance(200);

        var hitsPerTarget = buffAtSubmission ? 2 : 1;
        Assert.Equal(2 * hitsPerTarget, world.DamageEvents);
        Assert.Equal(150d * hitsPerTarget, world.TotalPotency);
        Assert.Equal(150 * expectedMultiplier * hitsPerTarget, world.TotalExpectedDamage, 8);
        Assert.Equal(150 * expectedMultiplier * hitsPerTarget, world.TotalRatedPotency, 8);
        var actualMultiplier = guaranteed ? expectedMultiplier : 1;
        Assert.Equal(hitsPerTarget * ((long)Math.Round(100 * actualMultiplier) + (long)Math.Round(50 * actualMultiplier)),
            world.TotalDamageDealt);
    }

    [Fact]
    public void DelayedGuaranteedHitPreservesOrdinaryCadenceAndCritOnlyStillRollsDirectHit()
    {
        const uint proc = 9001;
        var world = new SimulatedCombatWorld { EffectLandDelayMs = 500 };
        world.SetCombatStats(new(3112, 2234, 2559));
        world.SetHitRates(new(0.5, 1.5, 0.5, 1.25));
        world.SetEntities([HostileEntity(TargetId, Vector3.Zero)]);
        world.DeclareRange([
            SimulatedActionSpec.Gcd(101) with { Potency = 100 },
            SimulatedActionSpec.Gcd(102) with
            {
                Potency = 100,
                GuaranteedCriticalDirectHit = true,
                GuaranteedCriticalDirectHitStatus = proc,
                ConsumedStatuses = [proc],
            },
            SimulatedActionSpec.Gcd(103) with { Potency = 100, GuaranteedCriticalHit = true },
        ]);
        world.SetStatuses([new(PlayerId, proc, PlayerId, 3000, 1)]);
        var target = ResolvedActionTarget.ForObjectId(TargetId);

        Assert.True(world.TryUseAction(101, NativeActionKind.Action, target).Succeeded);
        world.Advance(2500);
        Assert.False(world.LastDamageWasCritical);
        Assert.False(world.LastDamageWasDirectHit);

        Assert.True(world.TryUseAction(102, NativeActionKind.Action, target).Succeeded);
        world.Advance(2500);
        Assert.True(world.LastDamageWasCritical);
        Assert.True(world.LastDamageWasDirectHit);
        Assert.Equal(188L, world.LastDamageAmount);

        Assert.True(world.TryUseAction(102, NativeActionKind.Action, target).Succeeded);
        world.Advance(2500);
        Assert.True(world.LastDamageWasCritical);
        Assert.True(world.LastDamageWasDirectHit);
        Assert.Equal(100 * 1.25 * 1.125 * 2 + 100 * 1.5 * 1.25, world.TotalExpectedDamage, 8);

        Assert.True(world.TryUseAction(103, NativeActionKind.Action, target).Succeeded);
        world.Advance(2500);
        Assert.True(world.LastDamageWasCritical);
        Assert.False(world.LastDamageWasDirectHit);
    }

    [Fact]
    public void GcdQueueWindowExposesCanQueueGcdReadActionQueueSuppressCombatActionsAndSingleQueueSlot()
    {
        var world = new SimulatedCombatWorld();
        world.SetPlayer(SimulatedPlayer.Default with { Job = JobId.Pugilist, Level = 100 });
        world.DeclareRange([
            SimulatedActionSpec.Gcd(101, animationLockMs: 0) with { Potency = 100 },
            SimulatedActionSpec.Gcd(102, animationLockMs: 0) with { Potency = 100 },
            SimulatedActionSpec.Ogcd(201, recastMs: 10_000, animationLockMs: 400),
        ]);
        world.SetEntities([HostileEntity(TargetId, Vector3.Zero)]);
        world.SetCurrentTarget(TargetId);

        var target = ResolvedActionTarget.ForObjectId(TargetId);
        Assert.True(world.TryUseAction(101, NativeActionKind.Action, target).Succeeded);

        // 剩余 2100ms（队列窗外）：不可预入队，帧快照 IsUsable 为 false。
        world.Advance(400);
        Assert.False(world.CanQueueGcd(101, world.GetCooldownMs(101), TargetId));
        var entries = new[]
        {
            new ActionSamplerEntry(new("gcd.hostile"), 101, (byte)ContractActionKind.Gcd, (byte)ActionTargetCompatibility.Hostile, false),
            new ActionSamplerEntry(new("gcd.ground"), 102, (byte)ContractActionKind.Gcd, (byte)ActionTargetCompatibility.Ground, false),
        };
        var states = new ActionStateSnapshot[2];
        Assert.True(world.TryCopyActionStates(entries, states, out _));
        Assert.False(states[0].IsUsable);

        // 推进至剩余 400ms（500ms 队列窗内）：目标型 GCD 的 IsUsable 为 true，地面型 GCD 仍为 false。
        world.Advance(1_700);
        Assert.True(world.CanQueueGcd(101, world.GetCooldownMs(101), TargetId));
        Assert.True(world.TryCopyActionStates(entries, states, out _));
        Assert.True(states[0].IsUsable);
        Assert.False(states[1].IsUsable);

        // 单一原生队列槽：排入第一发后，ReadActionQueue 可见，第二发（无论 GCD 或 oGCD）被拒绝且 CanQueueGcd 变回 false。
        var seqBefore = world.ReadActionQueue()!.Value.Sequence;
        Assert.True(world.TryUseAction(101, NativeActionKind.Action, target).Succeeded);
        Assert.Equal(new ActionQueueRead(101, TargetId, seqBefore), world.ReadActionQueue());
        Assert.False(world.CanQueueGcd(102, world.GetCooldownMs(102), TargetId));
        Assert.False(world.TryUseAction(102, NativeActionKind.Action, target).Succeeded);

        // SuppressCombatActions 对匹配玩家清空队列，对不匹配玩家保持不变。
        world.SuppressCombatActions(expectedPlayerId: 999);
        Assert.True(world.HasQueuedAction);
        world.SuppressCombatActions(expectedPlayerId: PlayerId);
        Assert.False(world.HasQueuedAction);
        Assert.Equal(new ActionQueueRead(0, 0, seqBefore), world.ReadActionQueue());
    }

    [Fact]
    public void HardcastDefersSettlementAppliesPostCastTaxAndHonorsMovementSlidecastRules()
    {
        const uint castSpellId = 301;
        const uint buffId = 9001;
        var world = new SimulatedCombatWorld();
        world.SetPlayer(SimulatedPlayer.Default with { Job = JobId.Thaumaturge, Level = 100, CurrentMp = 10_000, MaxMp = 10_000 });
        world.SetHitRates(SimulatedHitRates.None);
        world.Declare(SimulatedActionSpec.Gcd(castSpellId, castMs: 2_000) with
        {
            ResourceCost = 800,
            Potency = 300,
            ComboDurationMs = 30_000,
            AppliedStatuses = [new SimulatedAppliedStatus(buffId, 15_000, Side: SimulatedStatusSide.Self)],
        });
        world.SetEntities([HostileEntity(TargetId, Vector3.Zero)]);
        world.SetCurrentTarget(TargetId);
        var target = ResolvedActionTarget.ForObjectId(TargetId);

        // 移动中禁止发起非瞬发读条。
        world.SetPlayer(world.Player with { IsMoving = true });
        Assert.False(world.IsReady(castSpellId));
        Assert.False(world.TryUseAction(castSpellId, NativeActionKind.Action, target).Succeeded);

        // 站立发起读条：起读时刻不扣 MP、不造成伤害、不推进动作序号；滑步窗外（剩余 1200ms > 500ms）移动会打断并退回 GCD 复唱。
        world.SetPlayer(world.Player with { IsMoving = false });
        var initialSeq = world.ReadActionSequence();
        Assert.True(world.TryUseAction(castSpellId, NativeActionKind.Action, target).Succeeded);
        Assert.Equal(10_000u, world.Player.CurrentMp);
        Assert.Equal(0d, world.TotalPotency);
        Assert.False(world.ReadActionSequence().Advanced);

        world.Advance(800);
        world.SetPlayer(world.Player with { IsMoving = true });
        Assert.Equal(0u, world.CurrentCastingActionId());
        Assert.Equal(10_000u, world.Player.CurrentMp);
        Assert.Equal(0d, world.TotalPotency);
        Assert.Equal(0f, world.GetRemainingGCDMs());

        // 重新站立读条，在最后 400ms 滑步窗内移动不打断，于 t + 2000ms 结算并附加 100ms 读条税，状态再经 +300ms 落地。
        world.SetPlayer(world.Player with { IsMoving = false });
        Assert.True(world.TryUseAction(castSpellId, NativeActionKind.Action, target).Succeeded);
        world.Advance(1_600);
        world.SetPlayer(world.Player with { IsMoving = true });
        Assert.Equal(castSpellId, world.CurrentCastingActionId());

        world.Advance(400);
        Assert.Equal(0u, world.CurrentCastingActionId());
        Assert.Equal(9_200u, world.Player.CurrentMp);
        Assert.Equal(300d, world.TotalPotency);
        Assert.Equal(100f, world.AnimationLock);
        Assert.True(world.ReadActionSequence().Advanced);
        Assert.NotEqual(initialSeq.Sequence, world.ReadActionSequence().Sequence);
        Assert.Equal(castSpellId, world.ReadCombo()!.Value.LastActionId);

        var statuses = new StatusSnapshot[4];
        Assert.True(world.TryCopyStatuses(statuses, out var countAtCastEnd));
        Assert.Equal(0, countAtCastEnd);

        world.Advance(SimulatedCombatWorld.StatusLandDelayMs);
        Assert.True(world.TryCopyStatuses(statuses, out var countAfterLand));
        Assert.Equal(1, countAfterLand);
        Assert.Equal(buffId, statuses[0].StatusId);
    }

    [Fact]
    public void CheckActionRangeAndPlayerSnapshotUseXzHitboxEdgeDistance()
    {
        const uint meleeId = 401;
        var world = new SimulatedCombatWorld();
        world.Declare(SimulatedActionSpec.Gcd(meleeId, rangeYalms: 3f));

        var playerSnap = Assert.IsType<PlayerSnapshot>(world.ReadPlayer());
        Assert.Equal(0.5f, playerSnap.HitboxRadiusYalms);

        // 5.0y 巨型 Boss 位于中心距 7.0y（含 Y 轴高差 10y）：XZ 边缘距离 = 7.0 - 0.5 - 5.0 = 1.5y <= 3y。
        var raidBoss = HostileEntity(TargetId, new Vector3(7.0f, 10.0f, 0f), hitboxRadius: 5.0f);
        var tooFarBoss = HostileEntity(8, new Vector3(8.6f, 0f, 0f), hitboxRadius: 5.0f);
        world.SetEntities([raidBoss, tooFarBoss]);

        Assert.Equal(ActionRangeCheck.Ok, world.CheckActionRange(meleeId, ResolvedActionTarget.ForObjectId(TargetId)));
        Assert.Equal(ActionRangeCheck.OutOfRange, world.CheckActionRange(meleeId, ResolvedActionTarget.ForObjectId(8)));
    }

    [Fact]
    public void PlayerDeathBlocksActionsCancelsInFlightStatusAndDeadNonTimelineEntityPurgesDots()
    {
        const uint dotSpellId = 501;
        const uint selfBuffId = 502;
        const uint dotStatusId = 9501;
        const uint buffStatusId = 9502;

        var world = new SimulatedCombatWorld();
        world.SetPlayer(SimulatedPlayer.Default with { Job = JobId.Pugilist, Level = 100, CurrentHp = 1_000, MaxHp = 1_000 });
        world.SetHitRates(SimulatedHitRates.None);
        world.DeclareRange([
            SimulatedActionSpec.Gcd(dotSpellId, animationLockMs: 0) with
            {
                AppliedStatuses = [new SimulatedAppliedStatus(dotStatusId, 30_000, Potency: 50f)],
            },
            SimulatedActionSpec.Ogcd(selfBuffId, recastMs: 30_000, animationLockMs: 0) with
            {
                AppliedStatuses = [new SimulatedAppliedStatus(buffStatusId, 20_000, Side: SimulatedStatusSide.Self)],
            },
        ]);
        world.SetEntities([HostileEntity(TargetId, Vector3.Zero, hp: 500)]);
        world.SetCurrentTarget(TargetId);

        Assert.True(world.TryUseAction(dotSpellId, NativeActionKind.Action, ResolvedActionTarget.ForObjectId(TargetId)).Succeeded);
        world.Advance(SimulatedCombatWorld.StatusLandDelayMs);

        // 非时间轴敌人阵亡：身上的 DoT 立即清理，后续 3s 网格不再产出幽灵跳伤。
        Assert.True(world.ApplyDamage(TargetId, 500));
        world.Advance(6_000);
        Assert.Equal(0d, world.DotPotency);

        // 玩家释放自身增益后在 300ms 飞行期内阵亡：锁行动生效且尸体上不落地任何迟到增益。
        Assert.True(world.TryUseAction(selfBuffId, NativeActionKind.Action, ResolvedActionTarget.ForObjectId(PlayerId)).Succeeded);
        world.Advance(100);
        Assert.True(world.ApplyDamage(PlayerId, 1_000));
        Assert.True(world.IsPlayerActionLocked);
        Assert.False(world.IsReady(dotSpellId));

        world.Advance(500);
        var statuses = new StatusSnapshot[4];
        Assert.True(world.TryCopyStatuses(statuses, out var statusCount));
        Assert.Equal(0, statusCount);
    }

    [Fact]
    public void SoloPartySynthesizesSlotOneWorldBattleCharaExposesCastProgressAndSimulatorEnvironmentIsBossSucceeds()
    {
        const uint castId = 601;
        var world = new SimulatedCombatWorld();
        world.SetPlayer(SimulatedPlayer.Default with { Job = JobId.WhiteMage, Level = 100, CurrentMp = 10_000, MaxMp = 10_000 });
        world.Declare(SimulatedActionSpec.Gcd(castId, castMs: 2_000) with { ResourceCost = 400 });

        var bossEntity = new SimEntity(
            new EntitySnapshot(
                TargetId,
                DataId: 12345,
                CombatEntityCategory.Hostile,
                Vector3.Zero,
                HitboxRadiusYalms: 2f,
                FacingRadians: 0f,
                IsMoving: null,
                IsCasting: true,
                CastActionId: 7777,
                CastRemainingMs: 1_500,
                IsTargetable: true,
                IsHostile: true,
                IsDead: false,
                InCombat: true,
                CurrentHp: 5_000_000,
                MaxHp: 5_000_000,
                CurrentMp: null,
                MaxMp: null,
                CurrentTargetObjectId: PlayerId,
                IsDummy: false)
            {
                IsBoss = true,
                IsCastInterruptible = true,
                CastTargetObjectId = PlayerId,
            },
            "Raid Boss");
        world.SetEntities([bossEntity]);
        world.SetCurrentTarget(TargetId);

        // 单人未调用 SetParty 时，TryCopyParty 合成 1 号槽本地玩家，保证 PartySlot(1) 可解析。
        var soloParty = new PartyMemberSnapshot[4];
        Assert.True(world.TryCopyParty(soloParty, out var soloCount));
        Assert.Equal(1, soloCount);
        Assert.Equal((byte)1, soloParty[0].Slot);
        Assert.Equal(PlayerId, soloParty[0].ObjectId);

        // 玩家起读后切换当前选中目标，WorldBattleChara 仍报锁定的读条目标、已过时长与总时长。
        Assert.True(world.TryUseAction(castId, NativeActionKind.Action, ResolvedActionTarget.ForObjectId(TargetId)).Succeeded);
        world.SetCurrentTarget(null);
        world.Advance(500);

        var playerChara = new WorldBattleChara(world, PlayerId);
        Assert.True(playerChara.IsCasting);
        Assert.Equal(TargetId, playerChara.CastTargetObjectId);
        Assert.Equal(0.5f, playerChara.CurrentCastTime, 3);
        Assert.Equal(2.0f, playerChara.TotalCastTime, 3);

        var enemyChara = new WorldBattleChara(world, TargetId);
        Assert.True(enemyChara.IsCasting);
        Assert.True(enemyChara.IsCastInterruptible);
        Assert.Equal(PlayerId, enemyChara.CastTargetObjectId);
        Assert.Equal(1.5f, enemyChara.TotalCastTime, 3);

        using var host = new MockDalamudHost(world);
        var services = new ServiceCollection();
        services.AddSingleton<IDalamudHost>(host);
        ServiceRegistrar.Register(services);
        SimulatorEnvironment.Apply(services, world);
        using var provider = services.BuildServiceProvider();
        var combat = provider.GetRequiredService<IMemApiCombat>();
        Assert.True(combat.IsBoss(enemyChara));
        Assert.False(combat.IsDummy(enemyChara));
    }

    [Fact]
    public void SetSpellSpeedScalesCasterBaseGcdAndDotSpeedAndSnapshotsExpiringBuffAtPreparationInstant()
    {
        const uint dotId = 701;
        const uint dotStatusId = 9701;
        const uint buffStatusId = 9702;

        var world = new SimulatedCombatWorld();
        world.SetPlayer(SimulatedPlayer.Default with { Job = JobId.WhiteMage, Level = 100 });
        world.SetHitRates(SimulatedHitRates.None);
        world.SetSkillSpeed(null);
        world.SetSpellSpeed(1_162);

        Assert.Equal(2_415f, world.GetGCDDurationMs());

        world.Declare(SimulatedActionSpec.Gcd(dotId, animationLockMs: 0) with
        {
            UsesSpellSpeed = true,
            AppliedStatuses = [new SimulatedAppliedStatus(dotStatusId, 30_000, Potency: 100f)],
        });
        world.DeclareDamageModifiers(new SimulatedDamageModifier(buffStatusId, SimulatedDamageSide.Player, 1.20f));
        world.SetEntities([HostileEntity(TargetId, Vector3.Zero)]);
        world.SetCurrentTarget(TargetId);

        // 自身增伤仅剩 150ms（早于 StatusLand 的 300ms 到期）：DoT 必须在动作结算当下（t=0）锁住 1.20 倍快照。
        world.SetStatuses([new StatusSnapshot(PlayerId, buffStatusId, PlayerId, RemainingMs: 150, Stacks: 1)]);
        Assert.True(world.TryUseAction(dotId, NativeActionKind.Action, ResolvedActionTarget.ForObjectId(TargetId)).Succeeded);

        world.Advance(3_000);
        // 100 * 1.20 * 1.034 (1162 咏速 DoT 倍率) = 124.08 -> 四舍五入 124。
        Assert.True(world.TryGetStatusSnapshotMultiplier(dotStatusId, (uint)TargetId, out var snapMult));
        Assert.Equal(1.20, snapMult, 4);
        Assert.Equal(124L, world.TotalDamageDealt);
    }

    [Fact]
    public void CanQueueGcdMatchesHostLeadWindowAndDoesNotQueueSpecialGcdWhenGlobalGcdIsZero()
    {
        const uint specialGcdId = 801;
        var world = new SimulatedCombatWorld();
        world.SetPlayer(SimulatedPlayer.Default with { Job = JobId.BlueMage, Level = 80, CurrentMp = 10_000, MaxMp = 10_000 });
        world.DeclareRange([
            SimulatedActionSpec.Gcd(101, animationLockMs: 0) with { Potency = 100 },
            SimulatedActionSpec.Gcd(specialGcdId, recastMs: 60_000, recastGroup: 5, castMs: 0, animationLockMs: 0) with
            {
                UsesAdditionalGlobalCooldown = true,
                Potency = 0,
            },
        ]);
        world.SetEntities([HostileEntity(TargetId, Vector3.Zero)]);
        world.SetCurrentTarget(TargetId);

        var target = ResolvedActionTarget.ForObjectId(TargetId);
        // 先打出 specialGcd，再等待 59_700ms（全局 GCD 已归零，但该技能独立复唱还剩 300ms）：
        // 由于全局 GCD 不在队列窗内，CanQueueGcd 必须返回 false，且超过 450ms 的普通 GCD 同样不可预排队。
        Assert.True(world.TryUseAction(specialGcdId, NativeActionKind.Action, target).Succeeded);
        world.Advance(59_700);
        Assert.Equal(0f, world.GetRemainingGCDMs());
        Assert.Equal(300f, world.GetCooldownMs(specialGcdId));
        Assert.False(world.CanQueueGcd(specialGcdId, world.GetCooldownMs(specialGcdId), TargetId));

        world.Advance(300);
        Assert.True(world.TryUseAction(101, NativeActionKind.Action, target).Succeeded);
        world.Advance(2_020);
        Assert.Equal(480f, world.GetRemainingGCDMs());
        Assert.False(world.CanQueueGcd(101, world.GetCooldownMs(101), TargetId));

        world.Advance(40);
        Assert.Equal(440f, world.GetRemainingGCDMs());
        Assert.True(world.CanQueueGcd(101, world.GetCooldownMs(101), TargetId));
    }

    [Fact]
    public async Task LocallyDroppedPreQueuedGcdCancelsWithoutTimeoutWhileUnconfirmedSubmitStillTimesOut()
    {
        const uint meleeId = 802;
        const uint unconfirmedId = 803;
        var world = new SimulatedCombatWorld();
        world.SetPlayer(SimulatedPlayer.Default with { Job = JobId.Monk, Level = 100, Role = JobRole.MeleeDps, CurrentMp = 10_000, MaxMp = 10_000 });
        world.DeclareRange([
            SimulatedActionSpec.Gcd(meleeId, rangeYalms: 3f, animationLockMs: 0) with { Potency = 200 },
            SimulatedActionSpec.Gcd(unconfirmedId, rangeYalms: 3f, animationLockMs: 0) with { Potency = 200 },
        ]);
        world.SetEncounter(world.Encounter with { InCombat = true, CombatElapsedMs = 0, DutyState = DutyState.InProgress });
        Assert.True(world.TryReadLiveEntity(world.Player.ObjectId, out var playerEntity));
        world.SetEntities([new(playerEntity, "SimPlayer"), HostileEntity(TargetId, new Vector3(0f, 0f, 2f))]);
        world.SetCurrentTarget(TargetId);
        world.SetUserTargetObservation(TargetObservationOrigin.User, TargetId, CombatEntityCategory.Hostile);

        using var directory = new TemporaryDirectory();
        var config = new Configuration { Probe = new ProbeSettings { Enabled = false } };
        config.TargetSelector.Enabled = false;
        var auras = CombatRoutineServiceStubs.Aura();
        using var combat = CombatRoutineTestHost.Create(
            world,
            auras,
            CombatRoutineServiceStubs.Client(),
            world,
            config,
            CombatRoutineServiceStubs.PluginInterface(),
            new EncounterTimelineLoader(),
            null,
            new WorldProbe(config, world, auras));

        var ui = new RotationUiService();
        var catalog = new ActionCatalog([
            new ActionCatalogEntry(new("melee"), ContractActionKind.Gcd, meleeId, ActionTargetCompatibility.Hostile, RequiresReplacementResolution: false),
        ]);
        var step = 0;
        var rotation = new FidelityRotation(catalog, _ => step++ == 0
            ? ResolverResult.Execute(new ActionIntent(new("melee"), ContractActionKind.Gcd, ActionLane.Gcd, ActionTarget.ForObjectId(TargetId), Source: "test"))
            : ResolverResult.NoDecision);
        var identity = new RotationIdentity(new("test"), new("fidelity"));
        await using var session = ui.CreateSession(identity, rotation.SessionKey, directory.Path, new RotationUi([], [], []), new HashSet<string>());
        ((ICombatRoutineHost)combat).SetCurrentRotation(new("test", "test.dll", rotation, session, identity, rotation.SessionKey));
        combat.IsEnabled = true;

        var dispatcher = new RecordingDispatcher();
        var hotkeys = new CombatRoutineHotkeys(ui, dispatcher, new RecordingInput
        {
            State = new(IsFocused: true, IsTyping: false, IsPaused: false, InCombat: true,
                PressedKeys: new HashSet<int>(), Control: false, Shift: false, Alt: false),
        }, new HotkeyCapture());
        var timeline = new TimelineInterpreter();

        // 先触发 1 发立即命中的 GCD 以进入 2500ms 复唱，推进至 400ms 队列窗，提交第 2 发并排入本地队列。
        Assert.True(world.TryUseAction(meleeId, NativeActionKind.Action, ResolvedActionTarget.ForObjectId(TargetId)).Succeeded);
        world.Advance(2_100);
        combat.ProcessFrame(hotkeys, timeline, dispatcher);
        Assert.True(world.HasQueuedGcd);
        Assert.Single(combat.Snapshot.Attempts);
        Assert.Equal(ActionAttemptState.Submitted, combat.Snapshot.Attempts[0].State);

        // 目标瞬移出近战射程：到点释放失败，本地队列归零且序号未变；下一帧宿主必须取消该 attempt 而非等成 TimedOut。
        world.SetEntities([new(playerEntity, "SimPlayer"), HostileEntity(TargetId, new Vector3(0f, 0f, 10f))]);
        world.Advance(400);
        Assert.False(world.HasQueuedGcd);
        combat.ProcessFrame(hotkeys, timeline, dispatcher);
        Assert.Equal(ActionAttemptState.Cancelled, combat.Snapshot.Attempts[0].State);

        // 非预排队但从未收到确认事件的 attempt 仍必须严格进入 TimedOut。
        var rawAttempt = new ActionAttempt(
            new AttemptId(1, 99),
            PlayerId,
            new("raw"),
            ContractActionKind.Gcd,
            unconfirmedId,
            ActionLane.Gcd,
            TargetId,
            0,
            1_000,
            ActionAttemptState.Submitted,
            1,
            "test")
        {
            SubmittedAtMs = 100,
        };
        var ledger = new AttemptLedger(64, 64);
        ledger.Add(rawAttempt);
        ledger.Expire(1_000, (_, _, _) => { });
        Assert.Equal(ActionAttemptState.TimedOut, ledger.Attempts[0].State);
    }

    [Fact]
    public void RaiseSucceedsOnHpKilledPartyMemberBecauseTargetabilityRemainsTrue()
    {
        const uint raiseId = 601;
        const ulong allyId = 20;
        var world = new SimulatedCombatWorld();
        world.SetPlayer(SimulatedPlayer.Default with { Job = JobId.WhiteMage, Level = 100 });
        world.Declare(SimulatedActionSpec.Gcd(raiseId, castMs: 0, rangeYalms: 30f) with
        {
            RequiresDeadPartyMember = true,
            ResourceCost = 2_400,
        });
        world.SetParty([
            new PartyMemberSnapshot(2, allyId, JobId.Bard, 100, 50_000, 50_000, 10_000, 10_000, false)
            {
                IsTargetable = true,
                PositionYalms = new Vector3(5f, 0f, 0f),
            }
        ]);

        Assert.True(world.ApplyDamage(allyId, 50_000));
        var ally = Assert.Single(world.Party.ToArray(), m => m.ObjectId == allyId);
        Assert.True(ally.IsDead);
        Assert.True(ally.IsTargetable);
        Assert.True(world.TryUseAction(raiseId, NativeActionKind.Action, ResolvedActionTarget.ForObjectId(allyId)).Succeeded);
    }

    [Fact]
    public void WindowTransitionDoesNotResurrectPlayerKilledByZeroHp()
    {
        var world = new SimulatedCombatWorld();
        world.SetPlayer(SimulatedPlayer.Default with { Job = JobId.Monk, Level = 100, CurrentHp = 50_000, MaxHp = 50_000 });
        Assert.True(world.ApplyDamage(PlayerId, 50_000));
        Assert.True(world.Player.IsDead);

        world.SetSchedule(new FightSchedule([
            new FightSegment(0, 1_000, FightWindow.Untargetable),
        ]));
        world.Advance(500);
        Assert.True(world.Player.IsDead);
        world.Advance(600);
        Assert.True(world.Player.IsDead);
    }

    [Fact]
    public void SetPlayerJobChangeReResolvesTimingAndGaugeModelEvenWhenPlayerIsDead()
    {
        var world = new SimulatedCombatWorld();
        world.SetPlayer(SimulatedPlayer.Default with { Job = JobId.Bard, Level = 100, IsDead = false });
        Assert.True(world.TryReadGauge(out var bardGauge));
        Assert.Equal(JobGaugeKind.Bard, bardGauge.Kind);

        world.SetPlayer(SimulatedPlayer.Default with { Job = JobId.Samurai, Level = 100, IsDead = true });
        Assert.True(world.TryReadGauge(out var samGauge));
        Assert.Equal(JobGaugeKind.Samurai, samGauge.Kind);
        Assert.Equal(JobId.Samurai, world.Player.Job);
    }

    [Fact]
    public void PassiveMpRegenFollowsThreeSecondGridWithChunkingInvarianceAndBlackMageSuppression()
    {
        // 1. 战斗中每 3s 回复 200 MP，且不向事件队列额外插入永续事件。
        var combatWhole = new SimulatedCombatWorld();
        combatWhole.SetPlayer(SimulatedPlayer.Default with { Job = JobId.Astrologian, Level = 100, CurrentMp = 5_000, MaxMp = 10_000 });
        combatWhole.Advance(9_000);
        Assert.Equal(5_600u, combatWhole.Player.CurrentMp);
        Assert.Equal(0, combatWhole.PendingEvents);
        Assert.Equal(-1L, combatWhole.NextEventAtMs);

        // 2. 分段推进不变式：Advance(9_000) == 90 × Advance(100) 且事件切分落在 3000ms 整点时不漏跳、不重跳。
        var combatChunked = new SimulatedCombatWorld();
        combatChunked.SetPlayer(SimulatedPlayer.Default with { Job = JobId.Astrologian, Level = 100, CurrentMp = 5_000, MaxMp = 10_000 });
        for (var i = 0; i < 90; i++)
            combatChunked.Advance(100);
        Assert.Equal(combatWhole.Player.CurrentMp, combatChunked.Player.CurrentMp);

        var boundarySplit = new SimulatedCombatWorld();
        boundarySplit.SetPlayer(SimulatedPlayer.Default with { Job = JobId.Astrologian, Level = 100, CurrentMp = 5_000, MaxMp = 10_000 });
        boundarySplit.Advance(700);
        Assert.Equal(5_000u, boundarySplit.Player.CurrentMp);
        boundarySplit.Advance(2_300);
        Assert.Equal(5_200u, boundarySplit.Player.CurrentMp);
        boundarySplit.Advance(1_000);
        Assert.Equal(5_200u, boundarySplit.Player.CurrentMp);

        // 3. 脱战每 3s 回复 600 MP；死亡状态下不回复 MP。
        combatWhole.SetEncounter(combatWhole.Encounter with { InCombat = false });
        combatWhole.Advance(3_000);
        Assert.Equal(6_200u, combatWhole.Player.CurrentMp);
        combatWhole.SetPlayer(combatWhole.Player with { IsDead = true });
        combatWhole.Advance(3_000);
        Assert.Equal(6_200u, combatWhole.Player.CurrentMp);

        // 4. 黑魔法师在星极火/灵极冰下抑制自然回蓝，无属性状态下恢复自然回蓝。
        var blm = new SimulatedCombatWorld();
        blm.SetPlayer(SimulatedPlayer.Default with { Job = JobId.BlackMage, Level = 100, CurrentMp = 4_000, MaxMp = 10_000 });
        Assert.True(blm.TryWriteCustomGaugeField(2, 3)); // AstralFire = 3 (slot 2)
        blm.Advance(6_000);
        Assert.Equal(4_000u, blm.Player.CurrentMp);
        Assert.True(blm.TryWriteCustomGaugeField(2, 0));
        Assert.True(blm.TryWriteCustomGaugeField(1, 3)); // UmbralIce = 3 (slot 1)
        blm.Advance(6_000);
        Assert.Equal(4_000u, blm.Player.CurrentMp);
        Assert.True(blm.TryWriteCustomGaugeField(1, 0)); // 无属性
        blm.Advance(6_000);
        Assert.Equal(4_400u, blm.Player.CurrentMp);
    }

    [Theory]
    // 木人实测。2382 × 34% = 809.88，实剩 809，仍可接第二发。
    [InlineData(10_000u, 3, 3_400u)]
    [InlineData(3_772u, 3, 1_282u)]
    [InlineData(2_500u, 3, 850u)]
    [InlineData(2_400u, 2, 816u)]
    [InlineData(2_382u, 2, 809u)]
    [InlineData(800u, 1, 272u)]
    // 按实测模型推算的边界，以及不同灵极心数量的对照。
    [InlineData(2_399u, 3, 815u)]
    [InlineData(2_353u, 3, 800u)]
    [InlineData(2_352u, 3, 799u)]
    [InlineData(2_500u, 1, 850u)]
    [InlineData(800u, 3, 272u)]
    [InlineData(2_500u, 0, 0u)]
    [InlineData(800u, 0, 0u)]
    public void BlackMageFlareConsumesHeartsAndScalesWithAvailableMp(uint mp, byte hearts, uint remaining)
    {
        var world = BlackMageInFire(mp, hearts);
        var flare = BlackMageActions.Flare.CanonicalId;
        Assert.True(world.TryUseAction(flare, NativeActionKind.Action, ResolvedActionTarget.ForObjectId(TargetId)).Succeeded);
        world.Advance(3_000);

        Assert.Equal(remaining, world.Player.CurrentMp);
        Assert.True(world.TryReadGauge(out var gauge));
        Assert.True(gauge.BlackMage is { UmbralHearts: 0, AstralSoulStacks: 3 });
        Assert.Equal(remaining >= BlackMageJobFacts.FlareMinMp, world.IsReady(flare));
        if (remaining < BlackMageJobFacts.FlareMinMp)
            return;

        Assert.True(world.TryUseAction(flare, NativeActionKind.Action, ResolvedActionTarget.ForObjectId(TargetId)).Succeeded);
        world.Advance(3_000);
        Assert.Equal(0u, world.Player.CurrentMp);
        Assert.True(world.TryReadGauge(out gauge));
        Assert.True(gauge.BlackMage is { UmbralHearts: 0, AstralSoulStacks: 6 });
    }

    [Fact]
    public void BlackMageFlareStillRequiresMinimumMpWithHearts()
    {
        var world = BlackMageInFire(799, 3);
        var flare = BlackMageActions.Flare.CanonicalId;
        Assert.False(world.IsReady(flare));
        Assert.False(world.TryUseAction(flare, NativeActionKind.Action, ResolvedActionTarget.ForObjectId(TargetId)).Succeeded);
        Assert.Equal(799u, world.Player.CurrentMp);
        Assert.True(world.TryReadGauge(out var gauge));
        Assert.True(gauge.BlackMage is { UmbralHearts: 3, AstralSoulStacks: 0 });
    }

    [Fact]
    public void BlackMageFreezeInOneStackOfIceFundsTwoFlaresAndFlareStar()
    {
        var world = BlackMageInFire(0, 0);

        void Use(ActionCatalogEntry spell, ulong target = TargetId)
        {
            Assert.True(world.TryUseAction(spell.CanonicalId, NativeActionKind.Action,
                ResolvedActionTarget.ForObjectId(target)).Succeeded);
            world.Advance(3_000);
        }

        Use(BlackMageActions.Transpose, PlayerId);
        Use(BlackMageActions.Freeze);
        Assert.Equal(2_500u, world.Player.CurrentMp);
        Use(BlackMageActions.Transpose, PlayerId);
        Use(BlackMageActions.Flare);
        Assert.Equal(850u, world.Player.CurrentMp);
        Use(BlackMageActions.Flare);
        Assert.Equal(0u, world.Player.CurrentMp);
        Assert.True(world.TryReadGauge(out var gauge));
        Assert.True(gauge.BlackMage is { AstralSoulStacks: 6 });
        Use(BlackMageActions.FlareStar);
    }

    private static SimulatedCombatWorld BlackMageInFire(uint mp, byte hearts)
    {
        var world = new SimulatedCombatWorld();
        world.SetPlayer(SimulatedPlayer.Default with { Job = JobId.BlackMage, Level = 100, CurrentMp = mp });
        world.DeclareRange(JobCatalog.For(JobId.BlackMage)!.World.ActionsForLevel(100));
        world.SetEntities([HostileEntity(TargetId, new Vector3(0, 0, 4))]);
        world.SetCurrentTarget(TargetId);
        world.SetGauge(new JobGaugePayload(JobGaugeKind.BlackMage, 1, null)
        {
            BlackMage = new BlackMageGauge { AstralFireStacks = 3, UmbralHearts = hearts, InAstralFire = true, IsEnochianActive = true }
        });
        return world;
    }

    private sealed class FidelityRotation(ActionCatalog catalog, Func<ICombatFrame, ResolverResult> resolve) : IRotationCallbackHost
    {
        public string Name => "fidelity";
        public string Author => "test";
        public IReadOnlyList<JobId> SupportedJobs => [JobId.Monk];
        public IReadOnlyList<ResolverRegistration> ResolverRegistrations { get; } = [new("gcd", ResolverLane.Gcd)];
        public PackageSessionKey SessionKey { get; } = PackageSessionKey.Create("fidelity");
        public ActionCatalog ActionCatalog => catalog;
        public IReadOnlyDictionary<string, SettingValue>? SettingsValues { get; set; }
        public ResolverResult Resolve(ICombatFrame frame, string resolverKey, long epoch) => resolve(frame);
        public void Dispose() { }
    }

    private static SimEntity HostileEntity(ulong objectId, Vector3 position, float hitboxRadius = 0.5f, uint hp = 100_000) =>
        new(
            new EntitySnapshot(
                objectId,
                DataId: 1,
                CombatEntityCategory.Hostile,
                position,
                hitboxRadius,
                FacingRadians: 0f,
                IsMoving: null,
                IsCasting: false,
                CastActionId: null,
                CastRemainingMs: null,
                IsTargetable: true,
                IsHostile: true,
                IsDead: false,
                InCombat: true,
                CurrentHp: hp,
                MaxHp: hp,
                CurrentMp: null,
                MaxMp: null,
                CurrentTargetObjectId: null),
            "Target");
}
