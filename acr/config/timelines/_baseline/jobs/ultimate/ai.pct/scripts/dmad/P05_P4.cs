using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Dmad.Pictomancer;

public sealed class P05_P4Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p4");

        plan.AllowBurstWindow("p4", 73898, 93898);
        plan.AllowBurstWindow("p4", 133898, 141898);
        plan.AllowBurstWindow("p4", 193898, 213898);
        plan.AllowBurstWindow("p4", 253898, 261898);

        plan.OnMechanic("p4_47864_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P4 连续致命魔法多段AOE#1（交昏乱）", "P4 _rsv_47864_-1_4_0_0_SE2DC5B04_EE2DC5B04 (Magical Multi-Hit / Lethal) - Addle (party magic mitigation) [8 hits]")
            .UseCommand("mit.party.addle")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p4_47850_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P4 中段致命AOE（交坦培拉扩散团盾）", "P4 _rsv_47850_-1_4_0_0_SE2DC5B04_EE2DC5B04 (Magical Raidwide / Lethal) - Tempera Grassa (party shield)")
            .UseCommand("mit.party.tempera_grassa")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p4_47868_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P4 连续致命魔法多段AOE#2（交昏乱）", "P4 _rsv_47868_-1_4_0_0_SE2DC5B04_EE2DC5B04 (Magical Multi-Hit / Lethal) - Addle (party magic mitigation) [3 hits]")
            .UseCommand("mit.party.addle")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p4_47875_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P4 末段连续致命AOE（交坦培拉扩散团盾覆盖后续连击）", "P4 _rsv_47875_-1_4_0_0_SE2DC5B04_EE2DC5B04 (Magical Raidwide / Lethal) - Tempera Grassa (party shield)")
            .UseCommand("mit.party.tempera_grassa")
            .RetryUntilWindowEnd();
    }
}
