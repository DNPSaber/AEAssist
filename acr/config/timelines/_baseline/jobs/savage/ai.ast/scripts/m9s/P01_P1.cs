using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.M9S.Astrologian;

public sealed class P01_P1Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p1");

        plan.AllowBurstWindow("p1", 4500, 24500);

        plan.OnMechanic("p1_45956_1", TimelineAnchor.Impact, leadMs: 5000, windowMs: 2000)
            .Note("开场全屏AOE「魅亡之音」(Magical/High)：中间学派提前铺设长效减伤与护盾", "P1 Killer Voice (Magical Raidwide / High) - Neutral Sect (party shield & healing boost) [opener]")
            .UseCommand("mit.party.neutral_sect")
            .RetryUntilWindowEnd()
            .Confirm("neutral-sect", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1_45951_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("两段魔法死刑「硬核之声」(Magical/Lethal)：对目标T施放擢升减伤与延迟回血", "P1 Hardcore (Magical Tankbuster / Lethal) - Exaltation (single-target mitigation) [2 hits]")
            .UseCommand("mit.ally.exaltation")
            .RetryUntilWindowEnd()
            .Confirm("exaltation", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1_45926_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("转阶段前全屏AOE「施虐的尖啸」(Magical/High)：命运之轮覆盖全队减伤与HOT", "P1 Sadistic Screech (Magical Raidwide / High) - Collective Unconscious (party mitigation & regen)")
            .UseCommand("mit.party.collective_unconscious")
            .RetryUntilWindowEnd()
            .Confirm("collective-unconscious", timeoutMs: 4000, phaseBound: true);
    }
}
