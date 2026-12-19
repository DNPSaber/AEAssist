using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.M10S.Pictomancer;

public sealed class P03_P3Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p3");

        plan.AllowBurstWindow("p3", 0, 3497);
        plan.AllowBurstWindow("p3", 55497, 75497);
        plan.AllowBurstWindow("p3", 115497, 123497);

        plan.OnMechanic("p3_46521_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("斗志昂扬：高伤害魔法全屏，开启昏乱", "P3 Divers' Dare (Magical Raidwide / High) - Addle (party magic mitigation)")
            .UseCommand("mit.party.addle");
        plan.OnMechanic("p3_48639_8", TimelineAnchor.Impact, leadMs: 3500, windowMs: 2000)
            .Note("攻击：强力击退，开启沉稳咏唱防击退", "P3 Attack (Physical Knockback / Medium) - Surecast (knockback immunity) [2 hits]")
            .UseCommand("util.anti_kb");
        plan.OnMechanic("p3_46538_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("火浪回切：高伤害魔法全屏，开启守护之涂鸦", "P3 Cutback Blaze (Magical Raidwide / High) - Tempera Grassa (party shield)")
            .UseCommand("mit.party.tempera_grassa");
        plan.OnMechanic("p3_46520_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("斗志昂扬：中盘魔法全屏，开启昏乱", "P3 Divers' Dare (Magical Raidwide / Medium) - Addle (party magic mitigation)")
            .UseCommand("mit.party.addle");
    }
}
