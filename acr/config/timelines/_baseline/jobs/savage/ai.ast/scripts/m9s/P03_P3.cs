using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.M9S.Astrologian;

public sealed class P03_P3Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p3");

        plan.AllowBurstWindow("p3", 96591, 116591);

        plan.OnMechanic("p3_45935_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("致死级全屏AOE「致命的闭幕曲」(Magical/Lethal)：命运之轮开启群体减伤与HOT", "P3 Finale Fatale (Magical Raidwide / Lethal) - Collective Unconscious (party mitigation & regen)")
            .UseCommand("mit.party.collective_unconscious")
            .Confirm("collective-unconscious", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_45970_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("点名死刑「以太流失」(Magical/High)：对受击坦克施放天星交错", "P3 Aetherletting (Magical Tankbuster / High) - Celestial Intersection (single-target shield) [2 hits]")
            .UseCommand("mit.ally.celestial_intersection")
            .Confirm("celestial-intersection", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_45951_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("两段魔法死刑「硬核之声」(Magical/Lethal)：对目标T施放擢升覆盖减伤", "P3 Hardcore (Magical Tankbuster / Lethal) - Exaltation (single-target mitigation) [2 hits]")
            .UseCommand("mit.ally.exaltation")
            .Confirm("exaltation", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_48039_3", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P3中段平砍「攻击」(Physical/Low)：天星交错维持坦克护盾", "P3 Attack (Physical Tankbuster / Low) - Celestial Intersection (single-target shield) [3 hits]")
            .UseCommand("mit.ally.celestial_intersection")
            .Confirm("celestial-intersection", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_45938_1", TimelineAnchor.Impact, leadMs: 8000, windowMs: 2000)
            .Note("P3大伤害「贪欲无厌」(Magical/High)：提前开中间学派并覆盖后续AOE", "P3 Insatiable Thirst (Magical Raidwide / High) - Neutral Sect (party shield & healing boost)")
            .UseCommand("mit.party.neutral_sect")
            .Confirm("neutral-sect", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_48039_5", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P3后段平砍「攻击」(Physical/Low)：天星交错护盾兜底", "P3 Attack (Physical Tankbuster / Low) - Celestial Intersection (single-target shield)")
            .UseCommand("mit.ally.celestial_intersection")
            .Confirm("celestial-intersection", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_45926_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P3末尾全屏AOE「施虐的尖啸」(Magical/High)：命运之轮覆盖减伤", "P3 Sadistic Screech (Magical Raidwide / High) - Collective Unconscious (party mitigation & regen)")
            .UseCommand("mit.party.collective_unconscious")
            .Confirm("collective-unconscious", timeoutMs: 4000, phaseBound: true);
    }
}
