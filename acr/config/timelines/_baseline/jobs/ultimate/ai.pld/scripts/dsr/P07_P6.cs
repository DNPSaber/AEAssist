using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Dsr.Paladin;

public sealed class P07_P6Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p6");

        plan.AllowBurstWindow("p6", 31927, 46927);
        plan.AllowBurstWindow("p6", 116852, 124852);
        plan.AllowBurstWindow("p6", 151927, 166927);
        plan.AllowBurstWindow("p6", 176852, 184852);

        plan.OnMechanic("p6_27938_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P6 真龙爪击（双龙起手物理平A开壁垒）", "P6 Wyrmclaw (Physical Tankbuster / Low) - Bulwark (guaranteed block) [opener, 2 hits]")
            .UseCommand("mit.self.bulwark")
            .Confirm("bulwark", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p6_27970_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P6 无尽轮回（第一轮冰火线致命AOE开神圣幕帘）", "P6 Akh Afah (Magical Raidwide / Lethal) - Divine Veil (party shield)")
            .UseCommand("mit.party.divine_veil")
            .Confirm("divine-veil", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p6_27972_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P6 无尽轮回（第一轮冰火线致命AOE开武装戍卫）", "P6 Akh Afah (Magical Raidwide / Lethal) - Passage of Arms (party mitigation)")
            .UseCommand("mit.party.passage_of_arms")
            .Confirm("passage-of-arms", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p6_27953_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P6 灭杀的誓言（传毒期点名伤害交圣盾阵）", "P6 Mortal Vow (Magical Tankbuster / Medium) - Holy Sheltron (personal mitigation)")
            .UseCommand("mit.self.sheltron");
        plan.OnMechanic("p6_27965_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P6 交错吐息（致命双龙吐息死刑开警戒）", "P6 Staggering Breath (Magical Tankbuster / Lethal) - Guardian (major personal mitigation)")
            .UseCommand("mit.self.sentinel")
            .Confirm("sentinel", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p6_27965_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P6 交错吐息（致命双龙吐息死刑叠圣盾阵）", "P6 Staggering Breath (Magical Tankbuster / Lethal) - Holy Sheltron (personal mitigation)")
            .UseCommand("mit.self.sheltron");
        plan.OnMechanic("p6_27970_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P6 无尽轮回（第二轮冰火线致命AOE交雪仇）", "P6 Akh Afah (Magical Raidwide / Lethal) - Reprisal (party mitigation)")
            .UseCommand("mit.party.reprisal")
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p6_27945_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P6 神圣之羽（致命魔法死刑开铁壁）", "P6 Hallowed Plume (Magical Tankbuster / Lethal) - Rampart (20% personal mitigation) [2 hits]")
            .UseCommand("mit.self.rampart")
            .Confirm("rampart", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p6_27945_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P6 神圣之羽（致命魔法死刑叠圣盾阵）", "P6 Hallowed Plume (Magical Tankbuster / Lethal) - Holy Sheltron (personal mitigation) [2 hits]")
            .UseCommand("mit.self.sheltron");
        plan.OnMechanic("p6_27946_4", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P6 真龙爪击（物理平A开壁垒）", "P6 Wyrmclaw (Physical Tankbuster / Low) - Bulwark (guaranteed block) [3 hits]")
            .UseCommand("mit.self.bulwark")
            .Confirm("bulwark", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p6_27946_5", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P6 真龙爪击（物理平A交圣盾阵）", "P6 Wyrmclaw (Physical Tankbuster / Low) - Holy Sheltron (personal mitigation)")
            .UseCommand("mit.self.sheltron");
        plan.OnMechanic("p6_27967_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P6 圣力俯冲（双龙俯冲致命AOE开神圣幕帘）", "P6 Cauterize (Magical Raidwide / Lethal) - Divine Veil (party shield)")
            .UseCommand("mit.party.divine_veil")
            .Confirm("divine-veil", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p6_29752_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P6 异史终结（转P7致命全屏AOE开武装戍卫）", "P6 Alternative End (Magical Raidwide / Lethal) - Passage of Arms (party mitigation)")
            .UseCommand("mit.party.passage_of_arms");
    }
}
