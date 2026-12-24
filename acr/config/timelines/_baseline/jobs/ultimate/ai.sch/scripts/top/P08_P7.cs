using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Top.Scholar;

public sealed class P08_P7Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p7");

        plan.HoldBurstWindow("p7", 0, 58324);
        plan.AllowBurstWindow("p7", 58324, 73324);
        plan.AllowBurstWindow("p7", 178324, 193324);
        plan.AllowBurstWindow("p7", 298324, 313324);

        plan.OnMechanic("p7", "p7_31649_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P6 宇宙记忆（开场致命AOE交野战治疗阵）", "P6 Cosmo Memory (Magical Raidwide / Lethal) - Sacred Soil (party 10% mitigation & regen) [opener]")
            .UseCommand("mit.party.sacred_soil")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p7", "p7_31655_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P6 宇宙龙炎 #1（死刑交深谋远虑之策）", "P6 Cosmo Dive (Magical Tankbuster / Lethal) - Excogitation (single-target heal) [2 hits]")
            .UseCommand("mit.ally.excogitation")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p7", "p7_31656_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P6 宇宙龙炎 #1（分摊AOE交野战治疗阵）", "P6 Cosmo Dive (Magical Raidwide / Lethal) - Sacred Soil (party 10% mitigation & regen)")
            .UseCommand("mit.party.sacred_soil")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p7", "p7_31656_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P6 宇宙龙炎 #1（叠加异想的幻光减魔伤+增疗）", "P6 Cosmo Dive (Magical Raidwide / Lethal) - Fey Illumination (party magic mitigation & heal boost)")
            .UseCommand("mit.party.fey_illumination")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p7", "p7_31658_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P6 波动炮 #1（致命分摊AOE交野战治疗阵）", "P6 Wave Cannon (Magical Raidwide / Lethal) - Sacred Soil (party 10% mitigation & regen)")
            .UseCommand("mit.party.sacred_soil")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p7", "p7_31658_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P6 波动炮 #1（跑位分散开疾风怒涛之计）", "P6 Wave Cannon (Magical Raidwide / Lethal) - Expedient (party mitigation & sprint)")
            .UseCommand("mit.party.expedient")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p7", "p7_31658_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P6 波动炮 #2（致命分摊AOE交野战治疗阵）", "P6 Wave Cannon (Magical Raidwide / Lethal) - Sacred Soil (party 10% mitigation & regen)")
            .UseCommand("mit.party.sacred_soil")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p7", "p7_31656_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P6 宇宙龙炎 #2（分摊AOE交野战治疗阵）", "P6 Cosmo Dive (Magical Raidwide / Lethal) - Sacred Soil (party 10% mitigation & regen)")
            .UseCommand("mit.party.sacred_soil")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p7", "p7_31656_2", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P6 宇宙龙炎 #2（开启炽天附体全队HoT+瞬发盾）", "P6 Cosmo Dive (Magical Raidwide / Lethal) - Seraphism (party instant shields & HoT)")
            .UseCommand("mit.party.seraphism")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p7", "p7_31667_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P6 宇宙流星（连踩塔AOE前召唤炽天铺慰藉盾）", "P6 Cosmo Meteor (Magical Raidwide / High) - Summon Seraph (party Consolation shields)")
            .UseCommand("mit.party.seraph")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p7", "p7_31670_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P6 魔数 #1（致命全屏魔法AOE交异想的幻光）", "P6 Magic Number (Magical Raidwide / Lethal) - Fey Illumination (party magic mitigation & heal boost)")
            .UseCommand("mit.party.fey_illumination")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p7", "p7_31670_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P6 魔数 #2（致命全屏AOE交野战治疗阵）", "P6 Magic Number (Magical Raidwide / Lethal) - Sacred Soil (party 10% mitigation & regen)")
            .UseCommand("mit.party.sacred_soil")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p7", "p7_31670_2", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P6 魔数 #2（末段大AOE开疾风怒涛之计）", "P6 Magic Number (Magical Raidwide / Lethal) - Expedient (party mitigation & sprint)")
            .UseCommand("mit.party.expedient")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p7", "p7_31648_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P6 狂暴前代码（死刑兜底交深谋远虑之策）", "P6 Run: ****mi* (Magical Tankbuster / Lethal) - Excogitation (single-target heal)")
            .UseCommand("mit.ally.excogitation")
            .RetryUntilWindowEnd();
    }
}
