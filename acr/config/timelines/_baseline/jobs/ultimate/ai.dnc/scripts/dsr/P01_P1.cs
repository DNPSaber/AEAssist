using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Dsr.Dancer;

public sealed class P01_P1Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p1");

        plan.AllowBurstWindow("p1", 5000, 25000);
        plan.AllowBurstWindow("p1", 65000, 73000);
        plan.HoldBurstWindow("p1", 101891, 152528);
        plan.AllowBurstWindow("p1", 152528, 172528);
        plan.AllowBurstWindow("p1", 185000, 193000);

        plan.OnMechanic("p1_25565_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P1 穿天（雷枪全屏多段交防守之桑巴）", "P1 Skyward Leap (Magical Multi-Hit / Lethal) - Shield Samba (party mitigation) [3 hits]")
            .UseCommand("mit.party.shield_samba");
        plan.OnMechanic("p1_25542_1", TimelineAnchor.Impact, leadMs: 500, windowMs: 2000)
            .Note("P1 古代爆震（全屏致命AOE交治疗之华尔兹抬血）", "P1 Ancient Quaga (Magical Raidwide / Lethal) - Curing Waltz (party heal)")
            .UseCommand("mit.party.curing_waltz");
        plan.OnMechanic("p1_25577_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P1 神圣彗星（圣杖陨石击退前开亲疏自行）", "P1 Holy Comet (Magical Knockback / Medium) - Arm's Length (knockback immunity)")
            .UseCommand("util.anti_kb");
        plan.OnMechanic("p1_25534_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P1 万物终结（托尔丹终结AOE交防守之桑巴）", "P1 Ultimate End (Magical Raidwide / Lethal) - Shield Samba (party mitigation)")
            .UseCommand("mit.party.shield_samba");
        plan.OnMechanic("p1_26377_1", TimelineAnchor.Impact, leadMs: 500, windowMs: 2000)
            .Note("P1 灭绝之诗（尼德霍格转场AOE交治疗之华尔兹抬血）", "P1 Final Chorus (Magical Raidwide / Lethal) - Curing Waltz (party heal) [intermission]")
            .UseCommand("mit.party.curing_waltz");
    }
}
