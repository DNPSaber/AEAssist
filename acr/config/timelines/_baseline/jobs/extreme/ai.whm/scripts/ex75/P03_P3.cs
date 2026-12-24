using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Ex75.WhiteMage;

public sealed class P03_P3Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p3");

        plan.AllowBurstWindow("p3", 0, 8125);
        plan.AllowBurstWindow("p3", 113125, 128125);

        plan.OnMechanic("p3_49972_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("至高无上高伤全屏：全大赦减伤接群抬", "P3 Almagest (Magical Raidwide / High) - Plenary Indulgence (party AoE heal boost)")
            .UseCommand("mit.party.plenary")
            .RetryUntilWindowEnd()
            .Confirm("plenary-indulgence", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_50046_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("暗影神圣二连高伤全屏：节制全队减伤与增疗", "P3 Shrouded Holy (Magical Raidwide / High) - Temperance (party mitigation & healing boost) [2 hits]")
            .UseCommand("mit.party.temperance")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p3_49984_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("回归重波动致命全屏：全大赦减伤接群抬", "P3 Great Return to Nothing (Magical Raidwide / Lethal) - Plenary Indulgence (party AoE heal boost)")
            .UseCommand("mit.party.plenary")
            .RetryUntilWindowEnd()
            .Confirm("plenary-indulgence", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_50007_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("强爆炸死刑：神赐之息预铺护盾", "P3 Violent Burst (Magical Tankbuster / Medium) - Divine Benison (single-target shield)")
            .UseCommand("mit.ally.benison")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p3_49972_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("至高无上高伤全屏：全大赦减伤接群抬", "P3 Almagest (Magical Raidwide / High) - Plenary Indulgence (party AoE heal boost)")
            .UseCommand("mit.party.plenary")
            .RetryUntilWindowEnd()
            .Confirm("plenary-indulgence", timeoutMs: 4000, phaseBound: true);
    }
}
