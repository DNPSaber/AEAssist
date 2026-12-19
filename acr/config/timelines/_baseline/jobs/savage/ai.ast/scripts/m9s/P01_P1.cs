using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.M9S.Astrologian;

public sealed class P01_P1Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p1");

        plan.AllowBurstWindow("p1", 4500, 24500);

        plan.OnMechanic("p1_48039_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("开场平砍死刑「攻击」(Physical/High)：对当前T施放天星交错减伤护盾", "P1 Attack (Physical Tankbuster / High) - Celestial Intersection (single-target shield) [opener, tank swap]")
            .UseCommand("mit.ally.celestial_intersection")
            .Confirm("celestial-intersection", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1_45956_1", TimelineAnchor.Impact, leadMs: 5000, windowMs: 2000)
            .Note("开场全屏AOE「魅亡之音」(Magical/High)：中间学派提前铺设长效减伤与护盾", "P1 Killer Voice (Magical Raidwide / High) - Neutral Sect (party shield & healing boost) [opener]")
            .UseCommand("mit.party.neutral_sect")
            .Confirm("neutral-sect", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1_45951_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("两段魔法死刑「硬核之声」(Magical/Lethal)：对目标T施放擢升减伤与延迟回血", "P1 Hardcore (Magical Tankbuster / Lethal) - Exaltation (single-target mitigation) [2 hits]")
            .UseCommand("mit.ally.exaltation")
            .Confirm("exaltation", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1_48039_5", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P1后段平砍「攻击」(Physical/Low)：补天星交错稳住坦克血线", "P1 Attack (Physical Tankbuster / Low) - Celestial Intersection (single-target shield) [3 hits]")
            .UseCommand("mit.ally.celestial_intersection")
            .Confirm("celestial-intersection", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1_45926_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("转阶段前全屏AOE「施虐的尖啸」(Magical/High)：命运之轮覆盖全队减伤与HOT", "P1 Sadistic Screech (Magical Raidwide / High) - Collective Unconscious (party mitigation & regen)")
            .UseCommand("mit.party.collective_unconscious")
            .Confirm("collective-unconscious", timeoutMs: 4000, phaseBound: true);
    }
}
