using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.M12S.Astrologian;

public sealed class P03_P3Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p3");

        plan.AllowBurstWindow("p3", 34349, 54349);
        plan.AllowBurstWindow("p3", 154349, 174349);
        plan.AllowBurstWindow("p3", 274349, 294349);
        plan.AllowBurstWindow("p3", 394349, 414349);
        plan.AllowBurstWindow("p3", 514349, 534349);
        plan.AllowBurstWindow("p3", 634349, 654349);

        plan.OnMechanic("p3_46367_1", TimelineAnchor.Impact, leadMs: 0, windowMs: 2000)
            .Note("P3入场平砍死刑「攻击」(Physical/High)：落地即时对当前T施放擢升", "P3 Attack (Physical Tankbuster / High) - Exaltation (single-target mitigation) [post-retarget, tank swap, 3 hits]")
            .UseCommand("mit.ally.exaltation")
            .Confirm("exaltation", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_46376_1", TimelineAnchor.Impact, leadMs: 4500, windowMs: 2000)
            .Note("P3入场致死全屏「境中奇焰」(Magical/Lethal)：入场即开中间学派群盾", "P3 Arcadia Aflame (Magical Raidwide / Lethal) - Neutral Sect (party shield & healing boost)")
            .UseCommand("mit.party.neutral_sect")
            .Confirm("neutral-sect", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_46367_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("开场二连平砍死刑「攻击」(Physical/High)：天星交错护盾承伤", "P3 Attack (Physical Tankbuster / High) - Celestial Intersection (single-target shield) [opener, tank swap, 3 hits]")
            .UseCommand("mit.ally.celestial_intersection")
            .Confirm("celestial-intersection", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_46304_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P3首轮全屏AOE「强力魔法」(Magical/High)：命运之轮提供群减与HOT", "P3 Mighty Magic (Magical Raidwide / High) - Collective Unconscious (party mitigation & regen) [2 hits]")
            .UseCommand("mit.party.collective_unconscious")
            .Confirm("collective-unconscious", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_46367_5", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("强力魔法后平砍死刑「攻击」(Physical/High)：擢升覆盖单T高压", "P3 Attack (Physical Tankbuster / High) - Exaltation (single-target mitigation) [tank swap, 3 hits]")
            .UseCommand("mit.ally.exaltation")
            .Confirm("exaltation", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_46367_6", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P3前中段平砍「攻击」(Physical/Low)：天星交错维持坦克护盾", "P3 Attack (Physical Tankbuster / Low) - Celestial Intersection (single-target shield) [4 hits]")
            .UseCommand("mit.ally.celestial_intersection")
            .Confirm("celestial-intersection", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_46308_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("高伤魔法死刑「落火飞溅」(Magical/High)：天星交错护盾承伤", "P3 Firefall Splash (Magical Tankbuster / High) - Celestial Intersection (single-target shield)")
            .UseCommand("mit.ally.celestial_intersection")
            .Confirm("celestial-intersection", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_46311_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("连续多段分摊「魔力爆发」(Magical/High)：命运之轮开启群体减伤", "P3 Mana Burst (Magical Multi-Hit / High) - Collective Unconscious (party mitigation & regen) [3 hits]")
            .UseCommand("mit.party.collective_unconscious")
            .Confirm("collective-unconscious", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_46312_1", TimelineAnchor.Impact, leadMs: 1500, windowMs: 2000)
            .Note("魔力爆发后全屏「重猛击」(Magical/High)：中间学派铺设群盾覆盖后续重猛击", "P3 Heavy Slam (Magical Raidwide / High) - Neutral Sect (party shield & healing boost) [2 hits]")
            .UseCommand("mit.party.neutral_sect")
            .Confirm("neutral-sect", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_46367_11", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("重猛击后平砍死刑「攻击」(Physical/High)：擢升减伤回血", "P3 Attack (Physical Tankbuster / High) - Exaltation (single-target mitigation) [tank swap, 3 hits]")
            .UseCommand("mit.ally.exaltation")
            .Confirm("exaltation", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_46367_12", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P3中段平砍死刑「攻击」(Physical/High)：天星交错护盾承伤", "P3 Attack (Physical Tankbuster / High) - Celestial Intersection (single-target shield) [tank swap, 3 hits]")
            .UseCommand("mit.ally.celestial_intersection")
            .Confirm("celestial-intersection", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_46376_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("二轮致死全屏「境中奇焰」(Magical/Lethal)：命运之轮覆群体减伤", "P3 Arcadia Aflame (Magical Raidwide / Lethal) - Collective Unconscious (party mitigation & regen)")
            .UseCommand("mit.party.collective_unconscious")
            .Confirm("collective-unconscious", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_46369_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("致死级物理死刑「双重飞踢」(Physical/Lethal)：擢升覆盖高额死刑", "P3 Double Sobat (Physical Tankbuster / Lethal) - Exaltation (single-target mitigation) [tank swap]")
            .UseCommand("mit.ally.exaltation")
            .Confirm("exaltation", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_46374_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("致死级魔法死刑「魔力连击」(Magical/Lethal)：天星交错护盾承伤", "P3 Esoteric Finisher (Magical Tankbuster / Lethal) - Celestial Intersection (single-target shield) [tank swap, 2 hits]")
            .UseCommand("mit.ally.celestial_intersection")
            .Confirm("celestial-intersection", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_46345_1", TimelineAnchor.Impact, leadMs: 9000, windowMs: 2000)
            .Note("致死全屏大机制「境中奇梦」(Magical/Lethal)：中间学派铺设强效群盾", "P3 Idyllic Dream (Magical Raidwide / Lethal) - Neutral Sect (party shield & healing boost)")
            .UseCommand("mit.party.neutral_sect")
            .Confirm("neutral-sect", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_46367_21", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("境中奇梦后平砍「攻击」(Physical/Medium)：天星交错维持坦血", "P3 Attack (Physical Tankbuster / Medium) - Celestial Intersection (single-target shield) [3 hits]")
            .UseCommand("mit.ally.celestial_intersection")
            .Confirm("celestial-intersection", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_46367_23", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P3后段平砍「攻击」(Physical/Medium)：擢升缓回护坦", "P3 Attack (Physical Tankbuster / Medium) - Exaltation (single-target mitigation) [5 hits]")
            .UseCommand("mit.ally.exaltation")
            .Confirm("exaltation", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_46367_24", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("陨石前平砍「攻击」(Physical/Medium)：天星交错护盾稳血", "P3 Attack (Physical Tankbuster / Medium) - Celestial Intersection (single-target shield)")
            .UseCommand("mit.ally.celestial_intersection")
            .Confirm("celestial-intersection", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_46322_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("致死级全屏「林德布鲁姆陨石」(Magical/Lethal)：命运之轮开启群体减伤", "P3 Lindwurm's Meteor (Magical Raidwide / Lethal) - Collective Unconscious (party mitigation & regen)")
            .UseCommand("mit.party.collective_unconscious")
            .Confirm("collective-unconscious", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_46360_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("高伤魔法死刑「魔力爆发」(Magical/High)：擢升覆盖单T承伤", "P3 Mana Burst (Magical Tankbuster / High) - Exaltation (single-target mitigation) [2 hits]")
            .UseCommand("mit.ally.exaltation")
            .Confirm("exaltation", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_46367_29", TimelineAnchor.Impact, leadMs: 1000, windowMs: 2000)
            .Note("魔力爆发后平砍「攻击」(Physical/Medium)：天星交错护盾承伤", "P3 Attack (Physical Tankbuster / Medium) - Celestial Intersection (single-target shield) [3 hits]")
            .UseCommand("mit.ally.celestial_intersection")
            .Confirm("celestial-intersection", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_46361_2", TimelineAnchor.Impact, leadMs: 500, windowMs: 2000)
            .Note("全屏高伤「重猛击」(Magical/High)：中间学派提前刷盾覆盖", "P3 Heavy Slam (Magical Raidwide / High) - Neutral Sect (party shield & healing boost) [2 hits]")
            .UseCommand("mit.party.neutral_sect")
            .Confirm("neutral-sect", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_46328_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("高伤多段「林德布鲁姆闪耀」(Magical/High)：命运之轮开启群体减伤", "P3 Lindwurm's Glare (Magical Multi-Hit / High) - Collective Unconscious (party mitigation & regen) [4 hits]")
            .UseCommand("mit.party.collective_unconscious")
            .Confirm("collective-unconscious", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_46367_32", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("闪耀后平砍「攻击」(Physical/Medium)：天星交错维持坦克护盾", "P3 Attack (Physical Tankbuster / Medium) - Celestial Intersection (single-target shield) [3 hits]")
            .UseCommand("mit.ally.celestial_intersection")
            .Confirm("celestial-intersection", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_46367_36", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("二轮奇梦前平砍死刑「攻击」(Physical/High)：天星交错护盾承伤", "P3 Attack (Physical Tankbuster / High) - Celestial Intersection (single-target shield) [tank swap, 4 hits]")
            .UseCommand("mit.ally.celestial_intersection")
            .Confirm("celestial-intersection", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_46345_2", TimelineAnchor.Impact, leadMs: 1500, windowMs: 2000)
            .Note("二轮致死全屏「境中奇梦」(Magical/Lethal)：命运之轮开启群体减伤", "P3 Idyllic Dream (Magical Raidwide / Lethal) - Collective Unconscious (party mitigation & regen)")
            .UseCommand("mit.party.collective_unconscious")
            .Confirm("collective-unconscious", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_46374_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("末段致死死刑「魔力连击」(Magical/Lethal)：擢升覆盖高额死刑", "P3 Esoteric Finisher (Magical Tankbuster / Lethal) - Exaltation (single-target mitigation) [tank swap, 2 hits]")
            .UseCommand("mit.ally.exaltation")
            .Confirm("exaltation", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_46367_40", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("狂暴前致死死刑「攻击」(Physical/Lethal)：天星交错护盾收尾", "P3 Attack (Physical Tankbuster / Lethal) - Celestial Intersection (single-target shield) [finale, 4 hits]")
            .UseCommand("mit.ally.celestial_intersection")
            .Confirm("celestial-intersection", timeoutMs: 4000, phaseBound: true);
    }
}



