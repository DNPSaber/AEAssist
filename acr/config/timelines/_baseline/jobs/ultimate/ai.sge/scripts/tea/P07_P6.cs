using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Tea.Sage;

public sealed class P07_P6Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p6");

        plan.HoldBurstWindow("p6", 6670, 77913);
        plan.AllowBurstWindow("p6", 77913, 81785);
            plan.AllowBurstWindow("p6", 95967, 97913);
        plan.AllowBurstWindow("p6", 197913, 217913);
        plan.AllowBurstWindow("p6", 317913, 337913);

        plan.OnMechanic("p6_18528_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P6 污名神判（未来观测α结束后大圈死刑交输血）", "P6 Plaint of Obloquy (Magical Tankbuster / High) - Haima (multi-stack single-target shield)")
            .UseCommand("mit.ally.haima")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p6_18530_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P6 连带神判（未来观测α分摊AOE交坚角清汁）", "P6 Plaint of Solidarity (Magical Raidwide / High) - Kerachole (party 10% mitigation & regen)")
            .UseCommand("mit.party.kerachole")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p6_18579_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P6 加重诛罚（第1次双段致命死刑交白牛清汁覆盖诛罚）", "P6 Ordained Capital Punishment (Magical Tankbuster / High) - Taurochole (single-target heal & 10% mitigation) [tank swap, 3 hits]")
            .UseCommand("mit.ally.taurochole")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p6_18530_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P6 连带神判（未来观测β分摊AOE交坚角清汁）", "P6 Plaint of Solidarity (Magical Raidwide / High) - Kerachole (party 10% mitigation & regen)")
            .UseCommand("mit.party.kerachole")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p6_18565_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P6 正义之跃（未来观测β高伤跳跃连击交泛输血）", "P6 J Jump (Physical Multi-Hit / High) - Panhaima (party multi-stack shield) [3 hits]")
            .UseCommand("mit.party.panhaima")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p6_18579_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P6 加重诛罚（第2次双段致命死刑交白牛清汁）", "P6 Ordained Capital Punishment (Magical Tankbuster / Lethal) - Taurochole (single-target heal & 10% mitigation) [tank swap, 3 hits]")
            .UseCommand("mit.ally.taurochole")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p6_18577_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P6 诛罚（第2次二段死刑交输血）", "P6 Ordained Punishment (Magical Tankbuster / Lethal) - Haima (multi-stack single-target shield) [tank swap]")
            .UseCommand("mit.ally.haima")
            .RetryUntilWindowEnd()
            .Confirm("haima", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p6_18580_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P6 株连（第1次圣泉制礼致命AOE交坚角清汁）", "P6 Irresistible Grace (Magical Raidwide / Lethal) - Kerachole (party 10% mitigation & regen)")
            .UseCommand("mit.party.kerachole")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p6_18579_3", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P6 加重诛罚（第3次双段致命死刑交白牛清汁）", "P6 Ordained Capital Punishment (Magical Tankbuster / Lethal) - Taurochole (single-target heal & 10% mitigation) [tank swap, 3 hits]")
            .UseCommand("mit.ally.taurochole")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p6_18580_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P6 株连（第2次圣泉制礼致命AOE交坚角清汁）", "P6 Irresistible Grace (Magical Raidwide / Lethal) - Kerachole (party 10% mitigation & regen)")
            .UseCommand("mit.party.kerachole")
            .RetryUntilWindowEnd();
    }
}
