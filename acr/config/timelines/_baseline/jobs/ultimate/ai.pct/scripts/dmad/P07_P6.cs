using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Dmad.Pictomancer;

public sealed class P07_P6Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p6");

        plan.AllowBurstWindow("p6", 10607, 17636);
        plan.AllowBurstWindow("p6", 65472, 73472);
        plan.AllowBurstWindow("p6", 130607, 150607);
        plan.AllowBurstWindow("p6", 185472, 193472);
        plan.AllowBurstWindow("p6", 250607, 268472);

        plan.OnMechanic("p6_47937_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P6 究极连发 高伤多段AOE#1（交坦培拉扩散团盾）", "P6 _rsv_47937_-1_4_0_0_SE2DC5B04_EE2DC5B04 (Magical Multi-Hit / High) - Tempera Grassa (party shield) [4 hits]")
            .UseCommand("mit.party.tempera_grassa")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p6_47925_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P6 终末连打前 致命魔法AOE（交昏乱）", "P6 _rsv_47925_-1_4_0_0_SE2DC5B04_EE2DC5B04 (Magical Raidwide / Lethal) - Addle (party magic mitigation)")
            .UseCommand("mit.party.addle")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p6_47929_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P6 终末究极连打#1（全团致命AOE，交坦培拉扩散团盾）", "P6 _rsv_47929_-1_4_0_0_SE2DC5B04_EE2DC5B04 (Magical Raidwide / Lethal) - Tempera Grassa (party shield)")
            .UseCommand("mit.party.tempera_grassa")
            .RetryUntilWindowEnd();
    }
}
