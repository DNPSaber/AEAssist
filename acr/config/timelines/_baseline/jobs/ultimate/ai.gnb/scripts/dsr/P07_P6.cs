using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Dsr.Gunbreaker;

public sealed class P07_P6Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p6");

        plan.AllowBurstWindow("p6", 31_927, 46_927);
        plan.AllowBurstWindow("p6", 116_852, 124_852);
        plan.AllowBurstWindow("p6", 151_927, 166_927);
        plan.AllowBurstWindow("p6", 176_852, 184_852);

        plan.OnMechanic("p6", "p6_27970_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P6 无尽轮回 #1（双龙致命魔法分摊交光之心）", "P6 Akh Afah (Magical Raidwide / Lethal) - Heart of Light (party magic mitigation)")
            .UseCommand("mit.party.heart_of_light")
            .Confirm("heart-of-light", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p6", "p6_27945_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P6 神圣之羽 #1（平A死刑交石之心）", "P6 Hallowed Plume (Magical Tankbuster / Low) - Heart of Corundum (personal mitigation)")
            .UseCommand("mit.self.heart_of_corundum")
            .Confirm("heart-of-stone", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p6", "p6_27953_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P6 灭杀的誓言 #1（传递前交星云）", "P6 Mortal Vow (Magical Tankbuster / Medium) - Great Nebula (major personal mitigation)")
            .UseCommand("mit.self.nebula")
            .Confirm("nebula", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p6", "p6_27965_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P6 交错吐息（双龙致命魔法死刑交极光抬血）", "P6 Staggering Breath (Magical Tankbuster / Lethal) - Aurora (regen)")
            .UseCommand("mit.self.aurora")
            .Confirm("aurora", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p6", "p6_27965_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P6 交错吐息（双龙致命魔法死刑叠石之心）", "P6 Staggering Breath (Magical Tankbuster / Lethal) - Heart of Corundum (personal mitigation)")
            .UseCommand("mit.self.heart_of_corundum")
            .Confirm("heart-of-stone", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p6", "p6_27970_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P6 无尽轮回 #2（致命分摊AOE交雪仇）", "P6 Akh Afah (Magical Raidwide / Lethal) - Reprisal (party mitigation)")
            .UseCommand("mit.party.reprisal")
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p6", "p6_27945_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P6 神圣之羽 #2（致命魔法死刑交铁壁）", "P6 Hallowed Plume (Magical Tankbuster / Lethal) - Rampart (20% personal mitigation) [2 hits]")
            .UseCommand("mit.self.rampart")
            .Confirm("rampart", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p6", "p6_27945_2", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P6 神圣之羽 #2（致命魔法死刑叠石之心）", "P6 Hallowed Plume (Magical Tankbuster / Lethal) - Heart of Corundum (personal mitigation) [2 hits]")
            .UseCommand("mit.self.heart_of_corundum")
            .Confirm("heart-of-stone", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p6", "p6_27946_4", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P6 真龙爪击 #4（平A高压交极光）", "P6 Wyrmclaw (Physical Tankbuster / Low) - Aurora (regen) [3 hits]")
            .UseCommand("mit.self.aurora")
            .Confirm("aurora", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p6", "p6_27967_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P6 圣力俯冲（双龙俯冲致命魔法AOE交光之心）", "P6 Cauterize (Magical Raidwide / Lethal) - Heart of Light (party magic mitigation)")
            .UseCommand("mit.party.heart_of_light");
    }
}
