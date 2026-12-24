using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Top.BlackMage;

public sealed class P08_P7Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p7");

        plan.HoldBurstWindow("p7", 0, 58324);
        plan.AllowBurstWindow("p7", 58324, 78324);
        plan.AllowBurstWindow("p7", 178324, 198324);
        plan.AllowBurstWindow("p7", 298324, 318324);

        plan.OnMechanic("p7_31649_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P7 开场宇宙记忆（群体致命魔法AOE交昏乱）", "P7 Cosmo Memory (Magical Raidwide / Lethal) - Addle (party magic mitigation) [opener]")
            .UseCommand("mit.party.addle")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p7_31655_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P7 首次宇宙龙炎（高伤分摊开魔罩自保）", "P7 Cosmo Dive (Magical Tankbuster / Lethal) - Manaward (personal shield) [2 hits]")
            .UseCommand("mit.self.manaward")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p7_31658_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P7 第二次波动炮（群体致命魔法AOE交昏乱）", "P7 Wave Cannon (Magical Raidwide / Lethal) - Addle (party magic mitigation)")
            .UseCommand("mit.party.addle")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p7_31670_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P7 第二次魔数（群体致命魔法AOE交昏乱）", "P7 Magic Number (Magical Raidwide / Lethal) - Addle (party magic mitigation)")
            .UseCommand("mit.party.addle")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p7_31648_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P7 终盘代码：＊能＊（高伤伤害开魔罩自保）", "P7 Run: ****mi* (Magical Tankbuster / Lethal) - Manaward (personal shield) [finale]")
            .UseCommand("mit.self.manaward")
            .RetryUntilWindowEnd();
    }
}
