using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Ucob.Scholar;

public sealed class P06_P4Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p4");

        plan.AllowBurstWindow("p4", 62442, 77442);
        plan.AllowBurstWindow("p4", 182442, 197442);

        plan.OnMechanic("p4", "p4_9906_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 1500)
            .Note("P4 旋风冲（八重奏击退前开沉稳咏唱）", "P4 Twisting Dive (Physical Knockback / Medium) - Surecast (knockback immunity)")
            .UseCommand("util.anti_kb");

        plan.OnMechanic("p4", "p4_9951_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P4 百万核爆（多段分摊交野战治疗阵）", "P4 Megaflare (Magical Multi-Hit / Medium) - Sacred Soil (party 10% mitigation & regen) [4 hits]")
            .UseCommand("mit.party.sacred_soil")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p4", "p4_9896_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P4 垂直下落（双体落地死刑交深谋远虑之策）", "P4 Plummet (Physical Tankbuster / Medium) - Excogitation (single-target heal) [post-retarget]")
            .UseCommand("mit.ally.excogitation")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p4", "p4_9917_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P4 热离子光束（全屏魔法AOE交异想的幻光）", "P4 Thermionic Beam (Magical Raidwide / High) - Fey Illumination (party magic mitigation & heal boost)")
            .UseCommand("mit.party.fey_illumination")
            .RetryUntilWindowEnd()
            .Confirm("fey-illumination", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p4", "p4_9914_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P4 百万核爆（致命AOE交野战治疗阵）", "P4 Megaflare (Magical Raidwide / Lethal) - Sacred Soil (party 10% mitigation & regen)")
            .UseCommand("mit.party.sacred_soil")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p4", "p4_9897_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P4 死刑（双体联合死刑交深谋远虑之策）", "P4 Death Sentence (Physical Tankbuster / Lethal) - Excogitation (single-target heal) [tank swap]")
            .UseCommand("mit.ally.excogitation")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p4", "p4_9910_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P4 凶鸟尖喙（双体联合死刑交生命回生法）", "P4 Ravensbeak (Physical Tankbuster / Lethal) - Protraction (max HP & healing boost) [tank swap]")
            .UseCommand("mit.ally.protraction")
            .RetryUntilWindowEnd()
            .Confirm("protraction", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p4", "p4_9961_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P4 万亿核爆（进P5转场致命AOE交野战治疗阵）", "P4 Teraflare (Magical Raidwide / Lethal) - Sacred Soil (party 10% mitigation & regen) [intermission]")
            .UseCommand("mit.party.sacred_soil")
            .RetryUntilWindowEnd();
    }
}
