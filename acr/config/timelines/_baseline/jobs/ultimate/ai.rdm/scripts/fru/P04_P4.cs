using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Fru.RedMage;

public sealed class P04_P4Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p4", "p4-end");

        plan.AllowBurstWindow("p4", 11808, 31808);
        plan.AllowBurstWindow("p4", 64068, 72068);
        plan.HoldBurstWindow("p4", 104891, 153733);
        plan.AllowBurstWindow("p4", 153733, 160516);

        plan.OnMechanic("p4_40239_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P4 光与暗的龙诗（双体开幕致命AOE交抗魔振奋）", "P4 Darklit Dragonsong (Magical Raidwide / Lethal) - Magick Barrier (party magic mitigation & heal boost)")
            .UseCommand("mit.party.magick_barrier")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p4_40250_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P4 首次无尽顿悟（死亡轮回后致命AOE交昏乱）", "P4 Morn Afah (Magical Raidwide / Lethal) - Addle (party magic mitigation)")
            .UseCommand("mit.party.addle")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p4_40250_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P4 二次无尽顿悟（狂暴前致命AOE交抗魔振奋）", "P4 Morn Afah (Magical Raidwide / Lethal) - Magick Barrier (party magic mitigation & heal boost)")
            .UseCommand("mit.party.magick_barrier")
            .RetryUntilWindowEnd();
    }
}
