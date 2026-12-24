using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Top.Samurai;

public sealed class P08_P7Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p7");

        plan.HoldBurstWindow("p7", 0, 58_324);
        plan.AllowBurstWindow("p7", 58_324, 73_324);
        plan.AllowBurstWindow("p7", 92_403, 100_403);
        plan.AllowBurstWindow("p7", 152_403, 160_403);
        plan.AllowBurstWindow("p7", 178_324, 193_324);
        plan.AllowBurstWindow("p7", 212_403, 220_403);
        plan.AllowBurstWindow("p7", 272_403, 280_403);
        plan.AllowBurstWindow("p7", 298_324, 313_324);

        plan.OnMechanic("p7_31649_1", TimelineAnchor.Impact, leadMs: 0, windowMs: 2000)
            .Note("P7 宇宙记忆1（P6开场致命全团AOE交天眼通）", "P7 Cosmo Memory (Magical Raidwide / Lethal) - Tengentsu (personal mitigation) [opener]")
            .UseCommand("mit.self.tengentsu")
            .RetryUntilWindowEnd()
            .Confirm("third-eye", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p7_31656_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P7 宇宙龙炎1（致命全团AOE交天眼通）", "P7 Cosmo Dive (Magical Raidwide / Lethal) - Tengentsu (personal mitigation)")
            .UseCommand("mit.self.tengentsu")
            .RetryUntilWindowEnd()
            .Confirm("third-eye", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p7_31658_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P7 波动炮1（地火后致命分摊AOE交天眼通）", "P7 Wave Cannon (Magical Raidwide / Lethal) - Tengentsu (personal mitigation)")
            .UseCommand("mit.self.tengentsu")
            .RetryUntilWindowEnd()
            .Confirm("third-eye", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p7_31658_2", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P7 波动炮2（地火后致命分摊AOE交天眼通）", "P7 Wave Cannon (Magical Raidwide / Lethal) - Tengentsu (personal mitigation)")
            .UseCommand("mit.self.tengentsu")
            .RetryUntilWindowEnd()
            .Confirm("third-eye", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p7_31656_2", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P7 宇宙龙炎2（致命全团AOE交天眼通）", "P7 Cosmo Dive (Magical Raidwide / Lethal) - Tengentsu (personal mitigation)")
            .UseCommand("mit.self.tengentsu")
            .RetryUntilWindowEnd()
            .Confirm("third-eye", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p7_31667_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P7 宇宙流星（陨石高伤全团AOE交天眼通）", "P7 Cosmo Meteor (Magical Raidwide / High) - Tengentsu (personal mitigation)")
            .UseCommand("mit.self.tengentsu")
            .RetryUntilWindowEnd()
            .Confirm("third-eye", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p7_31670_2", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P7 魔数2（致命全团AOE交天眼通）", "P7 Magic Number (Magical Raidwide / Lethal) - Tengentsu (personal mitigation)")
            .UseCommand("mit.self.tengentsu")
            .RetryUntilWindowEnd()
            .Confirm("third-eye", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p7_31648_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P7 代码：＊能＊（狂暴咏唱致命全团交天眼通）", "P7 Run: ****mi* (Magical Tankbuster / Lethal) - Tengentsu (personal mitigation)")
            .UseCommand("mit.self.tengentsu")
            .RetryUntilWindowEnd()
            .Confirm("third-eye", timeoutMs: 4000, phaseBound: true);
    }
}
