using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Top.Pictomancer;

public sealed class P08_P7Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p7");

        plan.HoldBurstWindow("p7", 0, 58324);
        plan.AllowBurstWindow("p7", 58324, 78324);
        plan.AllowBurstWindow("p7", 92403, 100403);
        plan.AllowBurstWindow("p7", 152403, 160403);
        plan.AllowBurstWindow("p7", 178324, 198324);
        plan.AllowBurstWindow("p7", 212403, 220403);
        plan.AllowBurstWindow("p7", 272403, 280403);
        plan.AllowBurstWindow("p7", 298324, 318324);

        plan.OnMechanic("p7_31649_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P6 宇宙记忆（开场致命魔法AOE，交昏乱）", "P6 Cosmo Memory (Magical Raidwide / Lethal) - Addle (party magic mitigation) [opener]")
            .UseCommand("mit.party.addle")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p7_31658_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P6 波动炮#1（全团致命AOE，交坦培拉扩散团盾）", "P6 Wave Cannon (Magical Raidwide / Lethal) - Tempera Grassa (party shield)")
            .UseCommand("mit.party.tempera_grassa")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p7_31658_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P6 波动炮#2（全团致命魔法AOE，交昏乱）", "P6 Wave Cannon (Magical Raidwide / Lethal) - Addle (party magic mitigation)")
            .UseCommand("mit.party.addle")
            .RetryUntilWindowEnd()
            .Confirm("addle", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p7_31670_1", TimelineAnchor.Impact, leadMs: 1000, windowMs: 2000)
            .Note("P6 魔数#1（全团致命AOE，交坦培拉扩散团盾）", "P6 Magic Number (Magical Raidwide / Lethal) - Tempera Grassa (party shield)")
            .UseCommand("mit.party.tempera_grassa")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p7_31670_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P6 魔数#2（全团致命魔法AOE，交昏乱）", "P6 Magic Number (Magical Raidwide / Lethal) - Addle (party magic mitigation)")
            .UseCommand("mit.party.addle")
            .RetryUntilWindowEnd();
    }
}
