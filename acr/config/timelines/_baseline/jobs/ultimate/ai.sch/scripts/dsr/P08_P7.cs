using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Dsr.Scholar;

public sealed class P08_P7Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p7");

        plan.HoldBurstWindow("p7", 29754, 84086);
        plan.AllowBurstWindow("p7", 84086, 99086);
        plan.AllowBurstWindow("p7", 204086, 219086);

        plan.OnMechanic("p7", "p7_28063_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P7 三剑一体 #1（双T死刑交深谋远虑之策）", "P7 Trinity (Magical Tankbuster / High) - Excogitation (single-target heal) [tank swap]")
            .UseCommand("mit.ally.excogitation")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p7", "p7_28064_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P7 三剑一体 #1（双T死刑交生命回生法）", "P7 Trinity (Magical Tankbuster / High) - Protraction (max HP & healing boost) [tank swap]")
            .UseCommand("mit.ally.protraction")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p7", "p7_29453_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P7 死亡轮回剑 #1（全屏分摊开疾风怒涛之计）", "P7 Akh Morn's Edge (Magical Raidwide / High) - Expedient (party mitigation & sprint)")
            .UseCommand("mit.party.expedient")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p7", "p7_28058_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P7 十亿核爆剑 #1（致命AOE交野战治疗阵）", "P7 Gigaflare's Edge (Magical Raidwide / Lethal) - Sacred Soil (party 10% mitigation & regen)")
            .UseCommand("mit.party.sacred_soil")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p7", "p7_28114_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P7 十亿核爆剑 #1（召唤炽天铺慰藉盾）", "P7 Gigaflare's Edge (Magical Raidwide / Lethal) - Summon Seraph (party Consolation shields)")
            .UseCommand("mit.party.seraph")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p7", "p7_28063_5", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P7 三剑一体 #5（死刑交深谋远虑之策）", "P7 Trinity (Magical Tankbuster / High) - Excogitation (single-target heal) [tank swap]")
            .UseCommand("mit.ally.excogitation")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p7", "p7_28063_6", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P7 三剑一体 #6（死刑交生命回生法）", "P7 Trinity (Magical Tankbuster / High) - Protraction (max HP & healing boost) [tank swap]")
            .UseCommand("mit.ally.protraction")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p7", "p7_28115_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P7 十亿核爆剑 #1尾段（魔法AOE交异想的幻光）", "P7 Gigaflare's Edge (Magical Raidwide / Lethal) - Fey Illumination (party magic mitigation & heal boost) [finale]")
            .UseCommand("mit.party.fey_illumination")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p7", "p7_28063_9", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P7 三剑一体 #9（死刑交深谋远虑之策）", "P7 Trinity (Magical Tankbuster / High) - Excogitation (single-target heal) [tank swap]")
            .UseCommand("mit.ally.excogitation")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p7", "p7_28058_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P7 十亿核爆剑 #2（致命AOE交野战治疗阵）", "P7 Gigaflare's Edge (Magical Raidwide / Lethal) - Sacred Soil (party 10% mitigation & regen)")
            .UseCommand("mit.party.sacred_soil")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p7", "p7_28115_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P7 十亿核爆剑 #2尾段（开炽天附体全队HoT+瞬发盾）", "P7 Gigaflare's Edge (Magical Raidwide / High) - Seraphism (party instant shields & HoT) [finale]")
            .UseCommand("mit.party.seraphism")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p7", "p7_29453_3", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P7 死亡轮回剑 #3（高压分摊交野战治疗阵）", "P7 Akh Morn's Edge (Magical Raidwide / Medium) - Sacred Soil (party 10% mitigation & regen)")
            .UseCommand("mit.party.sacred_soil")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p7", "p7_29453_3", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P7 死亡轮回剑 #3（开疾风怒涛之计减伤）", "P7 Akh Morn's Edge (Magical Raidwide / Medium) - Expedient (party mitigation & sprint)")
            .UseCommand("mit.party.expedient")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p7", "p7_29453_3", TimelineAnchor.Impact, leadMs: 1000, windowMs: 2000)
            .Note("P7 死亡轮回剑 #3（召唤炽天铺慰藉盾）", "P7 Akh Morn's Edge (Magical Raidwide / Medium) - Summon Seraph (party Consolation shields)")
            .UseCommand("mit.party.seraph")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p7", "p7_28055_3", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P7 死亡轮回剑 #3（死刑交深谋远虑之策）", "P7 Akh Morn's Edge (Magical Tankbuster / Lethal) - Excogitation (single-target heal) [tank swap, 6 hits]")
            .UseCommand("mit.ally.excogitation")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p7", "p7_28064_15", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P7 三剑一体 #15（死刑交生命回生法）", "P7 Trinity (Magical Tankbuster / Lethal) - Protraction (max HP & healing boost)")
            .UseCommand("mit.ally.protraction")
            .RetryUntilWindowEnd();
    }
}
