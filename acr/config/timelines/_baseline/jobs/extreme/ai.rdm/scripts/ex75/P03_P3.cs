using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Ex75.RedMage;

public sealed class P03_P3Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p3");

        plan.AllowBurstWindow("p3", 0, 13125);
        plan.AllowBurstWindow("p3", 53125, 61125);
        plan.AllowBurstWindow("p3", 113125, 133125);
        plan.AllowBurstWindow("p3", 173125, 181125);

        plan.OnMechanic("p3_49972_1", TimelineAnchor.Impact, leadMs: 5000, windowMs: 2000)
            .Note("至高无上 (魔法全屏AOE/高伤 · 抗魔振奋)", "P3 Almagest (Magical Raidwide / High) - Magick Barrier (party magic mitigation & heal boost)")
            .UseCommand("mit.party.magick_barrier")
            .RetryUntilWindowEnd()
            .Confirm("magick-barrier", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_49984_1", TimelineAnchor.Impact, leadMs: 5000, windowMs: 2000)
            .Note("回归重波动 (魔法全屏AOE/致命 · 昏乱减伤)", "P3 Great Return to Nothing (Magical Raidwide / Lethal) - Addle (party magic mitigation)")
            .UseCommand("mit.party.addle")
            .RetryUntilWindowEnd()
            .Confirm("addle", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_50006_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("爆炸 (魔法连续多段/高伤 · 抗魔振奋覆盖双爆炸)", "P3 Burst (Magical Multi-Hit / High) - Magick Barrier (party magic mitigation & heal boost) [3 hits]")
            .UseCommand("mit.party.magick_barrier")
            .RetryUntilWindowEnd()
            .Confirm("magick-barrier", timeoutMs: 4000, phaseBound: true);
    }
}
