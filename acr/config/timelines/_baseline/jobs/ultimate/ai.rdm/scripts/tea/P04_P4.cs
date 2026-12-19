using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Tea.RedMage;

public sealed class P04_P4Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p4");

        plan.HoldBurstWindow("p4", 8833, 68430);
        plan.AllowBurstWindow("p4", 68430, 88430);

        plan.OnMechanic("p4_18524_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P4 一次运动会·审判结晶（上天AOE交抗魔振奋）", "P4 Judgment Crystal (Magical Multi-Hit / Medium) - Magick Barrier (party magic mitigation & heal boost) [4 hits]")
            .UseCommand("mit.party.magick_barrier");

        plan.OnMechanic("p4_18517_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P4 次元断绝·激光战轮（击退开沉稳咏唱防飞）", "P4 Eye of the Chakram (Physical Knockback / Medium) - Surecast (knockback immunity)")
            .UseCommand("util.anti_kb");

        plan.OnMechanic("p4_19075_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P4 首次百万神圣（狂暴连发致命AOE交抗魔振奋）", "P4 Mega Holy (Magical Raidwide / Lethal) - Magick Barrier (party magic mitigation & heal boost)")
            .UseCommand("mit.party.magick_barrier");

        plan.OnMechanic("p4_19075_2", TimelineAnchor.Impact, leadMs: 0, windowMs: 2000)
            .Note("P4 二次百万神圣（狂暴连发致命AOE补昏乱）", "P4 Mega Holy (Magical Raidwide / Lethal) - Addle (party magic mitigation)")
            .UseCommand("mit.party.addle");
    }
}
