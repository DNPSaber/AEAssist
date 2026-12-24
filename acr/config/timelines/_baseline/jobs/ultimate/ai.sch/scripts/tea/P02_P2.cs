using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Tea.Scholar;

public sealed class P02_P2Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p2");

        plan.AllowBurstWindow("p2", 92805, 107805);

        plan.OnMechanic("p2", "p2_18882_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P2 龙卷风 #1（开场全屏AOE召唤炽天铺慰藉盾）", "P2 Whirlwind (Magical Raidwide / High) - Summon Seraph (party Consolation shields) [opener]")
            .UseCommand("mit.party.seraph")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p2", "p2_18487_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P2 光子炮（致命多段魔法伤害交异想的幻光）", "P2 Photon (Magical Multi-Hit / Lethal) - Fey Illumination (party magic mitigation & heal boost) [8 hits]")
            .UseCommand("mit.party.fey_illumination")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p2", "p2_18514_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P2 地雷爆炸（高伤魔法死刑交深谋远虑之策）", "P2 Hidden Mine (Magical Tankbuster / High) - Excogitation (single-target heal) [2 hits]")
            .UseCommand("mit.ally.excogitation")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p2", "p2_18497_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P2 冲击雷 #2（死刑交生命回生法）", "P2 Crashing Thunder (Magical Tankbuster / High) - Protraction (max HP & healing boost)")
            .UseCommand("mit.ally.protraction")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p2", "p2_18496_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P2 冲击波 #2（全屏AOE交野战治疗阵）", "P2 Crashing Wave (Magical Raidwide / High) - Sacred Soil (party 10% mitigation & regen)")
            .UseCommand("mit.party.sacred_soil")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p2", "p2_18882_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P2 龙卷风 #2（开炽天附体全队HoT+瞬发盾）", "P2 Whirlwind (Magical Raidwide / High) - Seraphism (party instant shields & HoT)")
            .UseCommand("mit.party.seraphism")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p2", "p2_18496_3", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P2 冲击波 #3（后段跑位+全屏AOE开疾风怒涛之计）", "P2 Crashing Wave (Magical Raidwide / High) - Expedient (party mitigation & sprint)")
            .UseCommand("mit.party.expedient")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p2", "p2_18503_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P2 双重火箭飞拳（致命死刑交深谋远虑之策）", "P2 Double Rocket Punch (Physical Tankbuster / Lethal) - Excogitation (single-target heal)")
            .UseCommand("mit.ally.excogitation")
            .RetryUntilWindowEnd();
    }
}
