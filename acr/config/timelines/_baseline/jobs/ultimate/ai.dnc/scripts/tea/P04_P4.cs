using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Tea.Dancer;

public sealed class P04_P4Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p4");

        plan.HoldBurstWindow("p4", 8833, 68430);
        plan.AllowBurstWindow("p4", 68430, 88430);

        plan.OnMechanic("p4_18539_1", TimelineAnchor.Impact, leadMs: 500, windowMs: 2000)
            .Note("P4 阿尔法之剑（潜行后高伤多段交治疗之华尔兹抬血）", "P4 Alpha Sword (Physical Multi-Hit / High) - Curing Waltz (party heal) [3 hits]")
            .UseCommand("mit.party.curing_waltz");
        plan.OnMechanic("p4_18517_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P4 激光战轮（断绝击退前开亲疏自行）", "P4 Eye of the Chakram (Physical Knockback / Medium) - Arm's Length (knockback immunity)")
            .UseCommand("util.anti_kb");
        plan.OnMechanic("p4_19075_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P4 百万神圣 #1（致命全屏AOE交防守之桑巴）", "P4 Mega Holy (Magical Raidwide / Lethal) - Shield Samba (party mitigation)")
            .UseCommand("mit.party.shield_samba");
        plan.OnMechanic("p4_19075_2", TimelineAnchor.Impact, leadMs: 500, windowMs: 2000)
            .Note("P4 百万神圣 #2（二连致命全屏交治疗之华尔兹抬血）", "P4 Mega Holy (Magical Raidwide / Lethal) - Curing Waltz (party heal)")
            .UseCommand("mit.party.curing_waltz");
    }
}
