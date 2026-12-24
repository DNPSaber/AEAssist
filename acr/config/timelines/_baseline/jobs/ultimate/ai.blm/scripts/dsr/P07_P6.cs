using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Dsr.BlackMage;

public sealed class P07_P6Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p6");

        plan.AllowBurstWindow("p6", 31927, 51927);
        plan.AllowBurstWindow("p6", 151927, 158970);

        plan.OnMechanic("p6_27965_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P6 交错吐息（双龙高伤点名开魔罩自保）", "P6 Staggering Breath (Magical Tankbuster / Lethal) - Manaward (personal shield)")
            .UseCommand("mit.self.manaward")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p6_27970_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P6 第二次无尽轮回（群体致命魔法AOE交昏乱）", "P6 Akh Afah (Magical Raidwide / Lethal) - Addle (party magic mitigation)")
            .UseCommand("mit.party.addle")
            .RetryUntilWindowEnd();
    }
}
