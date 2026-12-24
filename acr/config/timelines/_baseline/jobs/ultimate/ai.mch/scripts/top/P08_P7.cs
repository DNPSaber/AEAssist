using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Top.Machinist;

public sealed class P08_P7Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p7");

        plan.HoldBurstWindow("p7", 0, 58_324);
        plan.AllowBurstWindow("p7", 58_324, 73_324);
        plan.AllowBurstWindow("p7", 178_324, 193_324);
        plan.AllowBurstWindow("p7", 298_324, 313_324);

        plan.OnMechanic("p7", "p7_31649_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P7 宇宙记忆（P6开场致命全屏AOE交策动）", "P7 Cosmo Memory (Magical Raidwide / Lethal) - Tactician (party mitigation) [opener]")
            .UseCommand("mit.party.tactician")
            .RetryUntilWindowEnd()
            .Confirm("tactician", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p7", "p7_31655_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P7 宇宙龙炎 #1（高伤机制前交武装解除）", "P7 Cosmo Dive (Magical Tankbuster / Lethal) - Dismantle (party mitigation) [2 hits]")
            .UseCommand("mit.party.dismantle")
            .RetryUntilWindowEnd()
            .Confirm("dismantle", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p7", "p7_31658_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P7 波动炮 #2（二轮波动炮致命AOE交策动）", "P7 Wave Cannon (Magical Raidwide / Lethal) - Tactician (party mitigation)")
            .UseCommand("mit.party.tactician")
            .RetryUntilWindowEnd()
            .Confirm("tactician", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p7", "p7_31670_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P7 魔数 #2（末段死刑级分摊机制交策动）", "P7 Magic Number (Magical Raidwide / Lethal) - Tactician (party mitigation)")
            .UseCommand("mit.party.tactician")
            .RetryUntilWindowEnd()
            .Confirm("tactician", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p7", "p7_31648_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P7 代码：＊能＊（狂暴前最终死刑交武装解除）", "P7 Run: ****mi* (Magical Tankbuster / Lethal) - Dismantle (party mitigation)")
            .UseCommand("mit.party.dismantle")
            .RetryUntilWindowEnd()
            .Confirm("dismantle", timeoutMs: 4000, phaseBound: true);
    }
}
