using System.Numerics;
using AEAssist4.CombatRoutine;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Config;
using AEAssist4.Jobs;
using AEAssist4.Simulation;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests;

public sealed class LivingDeadGuardTests
{
    private const ulong DrkId = 20;
    private const uint BenedictionId = 140;

    private static PartyMemberSnapshot Drk(uint hp) =>
        new(2, DrkId, JobId.DarkKnight, 100, hp, 100_000, 0, 0, false)
        {
            Role = JobRole.Tank,
            PositionYalms = new Vector3(2, 0, 0),
            IsTargetable = true
        };

    private static void AssertDrkHp(in CombatFrame frame, uint expected)
    {
        Assert.Equal(expected, frame.Party.Span[0].CurrentHp);
        var found = false;
        foreach (ref readonly var entity in frame.Entities.Span)
        {
            if (entity.ObjectId != DrkId)
                continue;
            Assert.Equal(expected, entity.CurrentHp);
            found = true;
        }
        Assert.True(found);
    }

    [Fact]
    public void PublisherLeavesTwentyPercentHeadroomOnlyForHealerFramesWithPendingLivingDead()
    {
        var world = new SimulatedCombatWorld();
        world.SetPlayer(world.Player with { Job = JobId.WhiteMage, Role = JobRole.Healer, Level = 100 });
        world.SetParty([Drk(60_000)]);
        Assert.True(world.TryReadLiveEntity(world.Player.ObjectId, out var self));
        world.SetEntities([
            new(self, "Player"),
            new(CombatRoutineServiceFixture.Member(DrkId, (uint)JobId.DarkKnight) with
            {
                CurrentHp = 60_000,
                MaxHp = 100_000,
                PositionYalms = new Vector3(2, 0, 0)
            }, "DRK")
        ]);
        world.SetStatuses([new StatusSnapshot(DrkId, LivingDeadGuard.LivingDeadStatusId, DrkId, 6_000, 1)]);
        world.SetEncounter(SimulatedCombatWorld.DefaultEncounter with { InCombat = true, IsPvp = false, DutyState = DutyState.InProgress });
        var settings = new CombatRoutineSettings { LivingDeadGuard = true };
        var publisher = new CombatFramePublisher(world, new TargetMemory(), settings: settings);

        Assert.True(publisher.TryPublish(frame => AssertDrkHp(in frame, 80_000u)));

        world.SetEncounter(SimulatedCombatWorld.DefaultEncounter with { InCombat = false, IsPvp = false, DutyState = DutyState.InProgress });
        Assert.True(publisher.TryPublish(frame => AssertDrkHp(in frame, 60_000u)));
        world.SetEncounter(SimulatedCombatWorld.DefaultEncounter with { InCombat = true, IsPvp = false, DutyState = DutyState.InProgress });

        world.SetStatuses([new StatusSnapshot(DrkId, LivingDeadGuard.WalkingDeadStatusId, DrkId, 6_000, 1)]);
        Assert.True(publisher.TryPublish(frame => AssertDrkHp(in frame, 60_000u)));

        world.SetStatuses([new StatusSnapshot(DrkId, LivingDeadGuard.LivingDeadStatusId, DrkId, 6_000, 1)]);
        settings.LivingDeadGuard = false;
        Assert.True(publisher.TryPublish(frame => AssertDrkHp(in frame, 60_000u)));

        settings.LivingDeadGuard = true;
        world.SetPlayer(world.Player with { Job = JobId.Bard, Role = JobRole.RangedDps });
        Assert.True(publisher.TryPublish(frame => AssertDrkHp(in frame, 60_000u)));

        world.SetPlayer(world.Player with { Job = JobId.WhiteMage, Role = JobRole.Healer });
        world.SetEncounter(SimulatedCombatWorld.DefaultEncounter with { InCombat = true, IsPvp = true, DutyState = DutyState.InProgress });
        Assert.True(publisher.TryPublish(frame => AssertDrkHp(in frame, 60_000u)));
        world.SetEncounter(SimulatedCombatWorld.DefaultEncounter with { InCombat = true, IsPvp = false, DutyState = DutyState.InProgress });
        world.SetPlayer(world.Player with { Job = JobId.WhiteMage, Role = null });
        Assert.True(publisher.TryPublish(frame => AssertDrkHp(in frame, 80_000u)));
        world.SetPlayer(world.Player with { Job = JobId.WhiteMage, Role = JobRole.Healer });
        Assert.True(publisher.TryPublish(frame => AssertDrkHp(in frame, 80_000u)));
    }

    [Fact]
    public void DirectHealClassificationOnlyCoversHealingActionsAndPendingLivingDead()
    {
        var world = new SimulatedCombatWorld();
        world.SetPlayer(world.Player with { Job = JobId.WhiteMage, Role = JobRole.Healer, Level = 100 });
        world.SetParty([Drk(60_000)]);
        world.SetStatuses([new StatusSnapshot(DrkId, LivingDeadGuard.LivingDeadStatusId, DrkId, 6_000, 1)]);
        world.SetEncounter(SimulatedCombatWorld.DefaultEncounter with { InCombat = true, IsPvp = false, DutyState = DutyState.InProgress });
        var publisher = new CombatFramePublisher(world, new TargetMemory());

        Assert.True(publisher.TryPublish(frame =>
        {
            Assert.True(LivingDeadGuard.ShouldBlockDirectHeal(in frame, BenedictionId, DrkId));
            Assert.True(LivingDeadGuard.ShouldBlockDirectHeal(in frame, 16531u, DrkId)); // 安慰之心
            Assert.True(LivingDeadGuard.ShouldBlockDirectHeal(in frame, 185u, DrkId)); // 鼓舞激励之策
            Assert.True(LivingDeadGuard.ShouldBlockDirectHeal(in frame, 24291u, DrkId)); // 均衡诊断
            Assert.True(LivingDeadGuard.ShouldBlockDirectHeal(in frame, 25867u, DrkId)); // 生命回生法
            Assert.False(LivingDeadGuard.ShouldBlockDirectHeal(in frame, 29729u, DrkId)); // 多变治疗（非普通打本四奶）
            Assert.False(LivingDeadGuard.ShouldBlockDirectHeal(in frame, 3612u, DrkId)); // 星位合图（附带治疗）
            Assert.False(LivingDeadGuard.ShouldBlockDirectHeal(in frame, 24285u, DrkId)); // 心关（附带治疗）
            Assert.False(LivingDeadGuard.ShouldBlockDirectHeal(in frame, 7514u, DrkId)); // 赤治疗（非奶妈）
            Assert.False(LivingDeadGuard.ShouldBlockDirectHeal(in frame, 18303u, DrkId)); // 白魔法（非奶妈）
            Assert.False(LivingDeadGuard.ShouldBlockDirectHeal(in frame, 7568u, DrkId)); // 康复
            Assert.False(LivingDeadGuard.ShouldBlockDirectHeal(in frame, 7432u, DrkId)); // 神祝祷（纯护盾）
            Assert.False(LivingDeadGuard.ShouldBlockDirectHeal(in frame, 25861u, DrkId)); // 水流幕（纯减伤）
            Assert.False(LivingDeadGuard.ShouldBlockDirectHeal(in frame, BenedictionId, DrkId + 1));
        }));

        world.SetStatuses([new StatusSnapshot(DrkId, LivingDeadGuard.WalkingDeadStatusId, DrkId, 6_000, 1)]);
        Assert.True(publisher.TryPublish(frame => Assert.False(LivingDeadGuard.ShouldBlockDirectHeal(in frame, BenedictionId, DrkId))));

        world.SetStatuses([new StatusSnapshot(DrkId, LivingDeadGuard.LivingDeadStatusId, DrkId, 6_000, 1)]);
        world.SetPlayer(world.Player with { Job = JobId.Bard, Role = JobRole.RangedDps });
        Assert.True(publisher.TryPublish(frame => Assert.False(LivingDeadGuard.ShouldBlockDirectHeal(in frame, BenedictionId, DrkId))));

        world.SetPlayer(world.Player with { Job = JobId.WhiteMage, Role = JobRole.Healer });
        world.SetEncounter(SimulatedCombatWorld.DefaultEncounter with { InCombat = false, IsPvp = false, DutyState = DutyState.InProgress });
        Assert.True(publisher.TryPublish(frame => Assert.False(LivingDeadGuard.ShouldBlockDirectHeal(in frame, BenedictionId, DrkId))));
    }

    [Fact]
    public void GuardIsOptInByDefault()
    {
        Assert.False(new CombatRoutineSettings().LivingDeadGuard);
    }
}
