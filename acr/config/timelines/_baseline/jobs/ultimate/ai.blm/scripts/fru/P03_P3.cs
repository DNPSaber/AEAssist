using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Fru.BlackMage;

public sealed class P03_P3Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p3", "p3-end");

        plan.AllowBurstWindow("p3", 53172, 73172);

        plan.OnMechanic("p3_40276_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P3 时间压缩·绝黑暗爆炎（点名分散前开魔罩自保）", "P3 Dark Fire III (Magical Tankbuster / Lethal) - Manaward (personal shield) [2 hits]")
            .UseCommand("mit.self.manaward");
        plan.OnMechanic("p3_40282_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P3 二运后脉冲星震波（群体致命魔法AOE交昏乱）", "P3 Shockwave Pulsar (Magical Raidwide / Lethal) - Addle (party magic mitigation)")
            .UseCommand("mit.party.addle");
    }
}
