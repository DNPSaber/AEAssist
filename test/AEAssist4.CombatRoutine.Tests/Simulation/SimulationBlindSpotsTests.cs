using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Framework.MemApi;
using AEAssist4.Jobs;
using AEAssist4.Simulation;
using AEAssist4.Simulator.Mocks;
using Xunit;
using ActionKind = AEAssist4.CombatRoutine.Contracts.ActionKind;

namespace AEAssist4.CombatRoutine.Tests.Simulation;

/// <summary>
/// SIM-028 回归测试：覆盖 <c>AoeFromSelf</c> 主目标状态施加（SIM-001）、
/// 超过 32,768 次延迟战果结算的槽位回收（SIM-002）、内建冲刺快照一致性（SIM-004）、
/// NPC <c>CastTotalMs</c> 读条总时长（SIM-005），以及 <see cref="SimulatorEnvironment.Ledger"/> 28 项一致性（SIM-007）。
/// </summary>
public sealed class SimulationBlindSpotsTests
{
    [Fact]
    public void AoeFromSelfWithAoeAppliesTargetStatusesHitsMainTarget()
    {
        const uint aoeId = 9901u;
        const uint debuffId = 8801u;
        var world = new SimulatedCombatWorld();
        world.Declare(SimulatedActionSpec.Ogcd(aoeId, recastMs: 1_000f, rangeYalms: 10f) with
        {
            AoeRadiusYalms = 8f,
            AoeFromSelf = true,
            AoeAppliesTargetStatuses = true,
            AppliedStatuses = [new SimulatedAppliedStatus(debuffId, 10_000L, Side: SimulatedStatusSide.Target)]
        });

        const ulong mainId = 0x2001UL;
        const ulong sideId = 0x2002UL;
        var mainEnemy = CombatRoutineServiceFixture.Enemy(mainId, 100) with { InCombat = true, PositionYalms = new Vector3(3f, 0f, 0f) };
        var sideEnemy = CombatRoutineServiceFixture.Enemy(sideId, 101) with { InCombat = true, PositionYalms = new Vector3(0f, 0f, 4f) };
        world.SetEntities([new SimEntity(mainEnemy, "Main"), new SimEntity(sideEnemy, "Side")]);

        var res = world.TryUseAction(aoeId, NativeActionKind.Action, ResolvedActionTarget.ForObjectId(mainId));
        Assert.True(res.Succeeded, res.FailureReason);

        world.Advance(SimulatedCombatWorld.StatusLandDelayMs);
        var statuses = new StatusSnapshot[8];
        Assert.True(world.TryCopyStatuses(statuses, out var count));
        var active = statuses.AsSpan(0, count).ToArray();
        Assert.Contains(active, s => s.TargetObjectId == mainId && s.StatusId == debuffId);
        Assert.Contains(active, s => s.TargetObjectId == sideId && s.StatusId == debuffId);
    }

    [Fact]
    public void EffectLandingsRecycleSlotsBeyondThirtyTwoThousandSevenHundredSixtyEight()
    {
        const uint pingId = 9902u;
        var world = new SimulatedCombatWorld
        {
            EffectLandDelayMs = 1L,
            RecordDiagnostics = false
        };
        world.Declare(SimulatedActionSpec.Ogcd(pingId, recastMs: 0f, rangeYalms: 25f, animationLockMs: 0f));

        const ulong bossId = 0x2001UL;
        var boss = CombatRoutineServiceFixture.Enemy(bossId, 100) with { InCombat = true, PositionYalms = new Vector3(1f, 0f, 0f) };
        world.SetEntities([new SimEntity(boss, "Boss")]);
        var target = ResolvedActionTarget.ForObjectId(bossId);

        for (var i = 0; i < 33_000; i++)
        {
            var res = world.TryUseAction(pingId, NativeActionKind.Action, target);
            Assert.True(res.Succeeded, $"Iteration {i} failed: {res.FailureReason}");
            world.Advance(1L);
            if ((i & 0xFF) == 0xFF)
                world.OnPublished();
        }
    }

    [Fact]
    public void BuiltInSprintAppearsInUsedActionsAndActionStateSnapshot()
    {
        var world = new SimulatedCombatWorld();
        var useRes = world.TryUseAction(
            SharedCombatFacts.SprintActionId,
            NativeActionKind.Action,
            ResolvedActionTarget.ForObjectId(world.Player.ObjectId));
        Assert.True(useRes.Succeeded, useRes.FailureReason);

        var used = new uint[8];
        var usedCount = world.CopyUsedActions(used);
        Assert.Contains(SharedCombatFacts.SprintActionId, used.AsSpan(0, usedCount).ToArray());

        ReadOnlySpan<ActionSamplerEntry> entries =
        [
            new(new ActionCatalogKey("sprint"), SharedCombatFacts.SprintActionId, (byte)ActionKind.Ogcd, 0, false)
        ];
        var states = new ActionStateSnapshot[1];
        Assert.True(world.TryCopyActionStates(entries, states, out var stateCount));
        Assert.Equal(1, stateCount);
        Assert.Equal(Availability.Available, states[0].Availability);
        Assert.True(states[0].CooldownRemainingMs > 0);
    }

    [Fact]
    public void NpcCastSetsAndClearsCastTotalMsAcrossCastLifecycle()
    {
        const ulong bossId = 0x2001UL;
        const uint castActionId = 40123u;
        var world = new SimulatedCombatWorld();
        var boss = CombatRoutineServiceFixture.Enemy(bossId, 100) with { InCombat = true, PositionYalms = new Vector3(2f, 0f, 0f) };
        world.SetEntities([new SimEntity(boss, "Boss")]);

        world.StartNpcCast(bossId, castActionId, castMs: 3_000L, targetObjectId: world.Player.ObjectId);
        Assert.True(world.TryReadLiveEntity(bossId, out var casting));
        Assert.True(casting.IsCasting);
        Assert.Equal(3_000L, casting.CastTotalMs);
        Assert.Equal(3_000L, casting.CastRemainingMs);

        world.Advance(1_200L);
        Assert.True(world.TryReadLiveEntity(bossId, out var midCast));
        Assert.Equal(3_000L, midCast.CastTotalMs);
        Assert.Equal(1_800L, midCast.CastRemainingMs);

        world.Advance(1_800L);
        Assert.True(world.TryReadLiveEntity(bossId, out var finished));
        Assert.False(finished.IsCasting);
        Assert.Null(finished.CastTotalMs);
    }

    [Fact]
    public void SimulatorEnvironmentLedgerCoversAllTwentySevenAdaptersIncludingManualActions()
    {
        Assert.Equal(28, SimulatorEnvironment.Ledger.Length);
        Assert.Equal(
            SimulatorEnvironment.Ledger.Length,
            SimulatorEnvironment.Ledger.Select(e => e.Service).Distinct().Count());
        var manualEntry = Assert.Single(SimulatorEnvironment.Ledger, e => e.Service == typeof(IMemApiManualActions));
        Assert.Equal(AdapterVerdict.SubstitutedForSimulator, manualEntry.Verdict);
        Assert.NotNull(manualEntry.Substitute);
        var collisionEntry = Assert.Single(SimulatorEnvironment.Ledger, e => e.Service == typeof(IMemApiCollision));
        Assert.Equal(AdapterVerdict.SubstitutedForSimulator, collisionEntry.Verdict);
        Assert.NotNull(collisionEntry.Substitute);
    }

    [Fact]
    public void ComboFinishersClearComboImmediatelyWhileGrantingHookRewards()
    {
        const ulong bossId = 0x3001UL;
        static SimulatedCombatWorld CreateJobWorld(JobId job, byte level, uint mp = 10_000)
        {
            var world = new SimulatedCombatWorld { EffectLandDelayMs = 0L };
            world.SetPassiveMpRegen(false);
            world.SetPlayer(world.Player with { Job = job, Level = level, CurrentMp = mp, MaxMp = 10_000 });
            var def = JobCatalog.For(job)!;
            foreach (var spec in def.World.ActionsForLevel(level))
                world.Declare(spec);
            world.SetEntities([new SimEntity(CombatRoutineServiceFixture.Enemy(bossId, 100) with { InCombat = true, PositionYalms = new Vector3(2f, 0f, 0f) }, "Boss")]);
            return world;
        }

        var target = ResolvedActionTarget.ForObjectId(bossId);

        // GNB: KeenEdge -> BrutalShell -> SolidBarrel (BreaksCombo = true, still grants cartridge).
        var gnb = CreateJobWorld(JobId.Gunbreaker, level: 100);
        Assert.True(gnb.TryUseAction(16137u, NativeActionKind.Action, target).Succeeded); // KeenEdge
        gnb.Advance(2_500L);
        Assert.True(gnb.TryUseAction(16139u, NativeActionKind.Action, target).Succeeded); // BrutalShell
        gnb.Advance(2_500L);
        Assert.True(gnb.TryUseAction(16145u, NativeActionKind.Action, target).Succeeded); // SolidBarrel
        Assert.Equal(0u, gnb.ReadCombo()!.Value.LastActionId);
        Assert.Equal(0L, gnb.ReadCombo()!.Value.RemainingMs);
        Assert.True(gnb.TryReadCustomGaugeField(0, out var ammo) && ammo == 1);

        // DRK: Unleash -> StalwartSoul (BreaksCombo = true, still grants MP & Blood).
        var drk = CreateJobWorld(JobId.DarkKnight, level: 100, mp: 5_000);
        Assert.True(drk.TryUseAction(3621u, NativeActionKind.Action, ResolvedActionTarget.ForObjectId(drk.Player.ObjectId)).Succeeded); // Unleash
        drk.Advance(2_500L);
        Assert.True(drk.TryUseAction(16468u, NativeActionKind.Action, ResolvedActionTarget.ForObjectId(drk.Player.ObjectId)).Succeeded); // StalwartSoul
        Assert.Equal(0u, drk.ReadCombo()!.Value.LastActionId);
        Assert.Equal(0L, drk.ReadCombo()!.Value.RemainingMs);
        Assert.Equal(5_600u, drk.Player.CurrentMp);
        Assert.True(drk.TryReadCustomGaugeField(0, out var blood) && blood == 20);

        // SAM: Gyofu -> Yukikaze (BreaksCombo = true, still grants Setsu).
        var sam = CreateJobWorld(JobId.Samurai, level: 100);
        Assert.True(sam.TryUseAction(36963u, NativeActionKind.Action, target).Succeeded); // Gyofu
        sam.Advance(2_500L);
        Assert.True(sam.TryUseAction(7480u, NativeActionKind.Action, target).Succeeded); // Yukikaze
        Assert.Equal(0u, sam.ReadCombo()!.Value.LastActionId);
        Assert.Equal(0L, sam.ReadCombo()!.Value.RemainingMs);
        Assert.True(sam.TryReadGaugeField(SimulatedGaugeFieldId.Sen, out var sen) && sen != 0);

        // BST: Battlehorn1 -> Smash -> Bite -> ShieldSplitter (BreaksCombo = true, still grants Kinship).
        var bst = CreateJobWorld(JobId.Beastmaster, level: 50);
        Assert.True(bst.TryUseAction(44881u, NativeActionKind.Action, ResolvedActionTarget.ForObjectId(bst.Player.ObjectId)).Succeeded); // Battlehorn1
        bst.Advance(2_500L);
        Assert.True(bst.TryUseAction(44879u, NativeActionKind.Action, target).Succeeded); // Smash
        bst.Advance(2_500L);
        Assert.True(bst.TryUseAction(44883u, NativeActionKind.Action, target).Succeeded); // Bite
        bst.Advance(2_500L);
        Assert.True(bst.TryUseAction(44885u, NativeActionKind.Action, target).Succeeded); // ShieldSplitter
        Assert.Equal(0u, bst.ReadCombo()!.Value.LastActionId);
        Assert.Equal(0L, bst.ReadCombo()!.Value.RemainingMs);
        var bstStatuses = new StatusSnapshot[8];
        Assert.True(bst.TryCopyStatuses(bstStatuses, out var bstCount));
        Assert.Contains(bstStatuses.AsSpan(0, bstCount).ToArray(), s => s.StatusId == 4601u); // KinshipStatus
    }
}
