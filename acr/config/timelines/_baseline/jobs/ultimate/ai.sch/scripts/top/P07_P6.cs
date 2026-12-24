using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Top.Scholar;

public sealed class P07_P6Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p6");

        plan.AllowBurstWindow("p6", 160381, 175381);
        plan.HoldBurstWindow("p6", 241126, 245884);

        plan.OnMechanic("p6", "p6_32788_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P5 西格玛（开场致命AOE交野战治疗阵）", "P5 Run: ****mi* (Sigma Version) (Magical Raidwide / Lethal) - Sacred Soil (party 10% mitigation & regen) [opener]")
            .UseCommand("mit.party.sacred_soil")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p6", "p6_32788_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P5 西格玛（召唤炽天铺慰藉盾）", "P5 Run: ****mi* (Sigma Version) (Magical Raidwide / Lethal) - Summon Seraph (party Consolation shields)")
            .UseCommand("mit.party.seraph")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p6", "p6_31493_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P5 西格玛清除记忆（落地前铺野战治疗阵）", "P5 Storage Violation (Magical Raidwide / Medium) - Sacred Soil (party 10% mitigation & regen) [post-retarget, 2 hits]")
            .UseCommand("mit.party.sacred_soil")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p6", "p6_33197_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P5 西格玛后太阳射线（死刑交深谋远虑之策）", "P5 Solar Ray (Magical Tankbuster / Lethal) - Excogitation (single-target heal) [tank swap]")
            .UseCommand("mit.ally.excogitation")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p6", "p6_31490_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P5 西格玛后太阳射线（双T死刑交生命回生法）", "P5 Solar Ray (Magical Tankbuster / Lethal) - Protraction (max HP & healing boost) [tank swap]")
            .UseCommand("mit.ally.protraction")
            .RetryUntilWindowEnd()
            .Confirm("protraction", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p6", "p6_32789_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P5 欧米茄（致命全屏AOE交野战治疗阵）", "P5 Run: ****mi* (Omega Version) (Magical Raidwide / Lethal) - Sacred Soil (party 10% mitigation & regen)")
            .UseCommand("mit.party.sacred_soil")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p6", "p6_32789_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P5 欧米茄（叠加异想的幻光减魔伤+增疗）", "P5 Run: ****mi* (Omega Version) (Magical Raidwide / Lethal) - Fey Illumination (party magic mitigation & heal boost)")
            .UseCommand("mit.party.fey_illumination")
            .RetryUntilWindowEnd()
            .Confirm("fey-illumination", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p6", "p6_33197_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P5 欧米茄后太阳射线（死刑交深谋远虑之策）", "P5 Solar Ray (Magical Tankbuster / Lethal) - Excogitation (single-target heal) [tank swap]")
            .UseCommand("mit.ally.excogitation")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p6", "p6_31490_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P5 欧米茄后太阳射线（双T死刑交生命回生法）", "P5 Solar Ray (Magical Tankbuster / Lethal) - Protraction (max HP & healing boost) [tank swap]")
            .UseCommand("mit.ally.protraction")
            .RetryUntilWindowEnd()
            .Confirm("protraction", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p6", "p6_32626_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P5 盲信（转P6前全屏AOE交野战治疗阵）", "P5 Blind Faith (Magical Raidwide / High) - Sacred Soil (party 10% mitigation & regen)")
            .UseCommand("mit.party.sacred_soil")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p6", "p6_32626_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P5 盲信（开启炽天附体全队HoT+瞬发盾）", "P5 Blind Faith (Magical Raidwide / High) - Seraphism (party instant shields & HoT)")
            .UseCommand("mit.party.seraphism")
            .RetryUntilWindowEnd();
    }
}
