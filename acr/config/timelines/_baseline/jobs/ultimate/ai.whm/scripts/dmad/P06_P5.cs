using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Dmad.WhiteMage;

public sealed class P06_P5Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p5", "p5-end");

        plan.HoldBurstWindow("p5", 7974, 17605);
        plan.AllowBurstWindow("p5", 17605, 32605);

        plan.OnMechanic("p5_47905_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P5 双体连发全屏AOE（致命伤害交全大赦）", "P5 _rsv_47905_-1_4_0_0_SE2DC5B04_EE2DC5B04 (Magical Raidwide / Lethal) - Plenary Indulgence (party AoE heal boost)")
            .UseCommand("mit.party.plenary")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p5_49738_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P5 扑腾腾究极1（致命AOE交节制）", "P5 Ultima Upsurge (Magical Raidwide / Lethal) - Temperance (party mitigation & healing boost)")
            .UseCommand("mit.party.temperance")
            .RetryUntilWindowEnd()
            .Confirm("temperance", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p5_49738_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P5 扑腾腾究极2（转P6致命AOE交全大赦）", "P5 Ultima Upsurge (Magical Raidwide / Lethal) - Plenary Indulgence (party AoE heal boost)")
            .UseCommand("mit.party.plenary")
            .RetryUntilWindowEnd();
    }
}
