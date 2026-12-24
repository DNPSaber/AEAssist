using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Ex75.WhiteMage;

public sealed class P01_P1Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p1");

        plan.AllowBurstWindow("p1", 5000, 20000);
        plan.AllowBurstWindow("p1", 125000, 140000);

        plan.OnMechanic("p1_49984_1", TimelineAnchor.Impact, leadMs: 5500, windowMs: 2000)
            .Note("回归重波动致命全屏：提前放置礼仪之铃", "P1 Great Return to Nothing (Magical Raidwide / Lethal) - Liturgy of the Bell (party reactive heal)")
            .UseCommand("mit.party.liturgy")
            .RetryUntilWindowEnd()
            .Confirm("liturgy-of-the-bell", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1_50042_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("核心熔毁八连高伤：全大赦减伤接群抬", "P1 Meltdown (Magical Multi-Hit / High) - Plenary Indulgence (party AoE heal boost) [8 hits]")
            .UseCommand("mit.party.plenary")
            .RetryUntilWindowEnd()
            .Confirm("plenary-indulgence", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1_50007_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("强爆炸第一轮死刑：神祝祷单保", "P1 Violent Burst (Magical Tankbuster / High) - Aquaveil (single-target mitigation)")
            .UseCommand("mit.ally.aquaveil")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p1_50007_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("强爆炸第二轮死刑：神赐之息预铺护盾", "P1 Violent Burst (Magical Tankbuster / High) - Divine Benison (single-target shield)")
            .UseCommand("mit.ally.benison")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p1_50044_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("深度冻结致命全屏：节制长窗口覆盖全屏连招", "P1 Deep Freeze (Magical Raidwide / Lethal) - Temperance (party mitigation & healing boost) [2 hits]")
            .UseCommand("mit.party.temperance")
            .RetryUntilWindowEnd()
            .Confirm("temperance", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1_50049_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("流星雨致命全屏：全大赦减伤接群抬", "P1 Meteorain (Magical Raidwide / Lethal) - Plenary Indulgence (party AoE heal boost)")
            .UseCommand("mit.party.plenary")
            .RetryUntilWindowEnd()
            .Confirm("plenary-indulgence", timeoutMs: 4000, phaseBound: true);
    }
}
