using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Uwu.Scholar;

public sealed class P08_P7Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p7");

        plan.HoldBurstWindow("p7", 32840, 73112);
        plan.AllowBurstWindow("p7", 73112, 86330);

        plan.OnMechanic("p7", "p7_11083_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P7 三运寒风之歌（上天AOE交野战治疗阵）", "P7 Mistral Song (Magical Raidwide / High) - Sacred Soil (party 10% mitigation & regen) [2 hits]")
            .UseCommand("mit.party.sacred_soil")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p7", "p7_11101_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P7 三运烈焰碎击（连击AOE开炽天附体全队HoT+瞬发盾）", "P7 Flaming Crush (Magical Raidwide / High) - Seraphism (party instant shields & HoT)")
            .UseCommand("mit.party.seraphism")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p7", "p7_11075_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P7 三运羽枪（死刑交深谋远虑之策）", "P7 Featherlance (Magical Tankbuster / High) - Excogitation (single-target heal)")
            .UseCommand("mit.ally.excogitation")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p7", "p7_11147_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P7 三运究极（落地致命AOE交异想的幻光）", "P7 Ultima (Magical Raidwide / Lethal) - Fey Illumination (party magic mitigation & heal boost) [post-retarget]")
            .UseCommand("mit.party.fey_illumination")
            .RetryUntilWindowEnd()
            .Confirm("fey-illumination", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p7", "p7_11144_1", TimelineAnchor.Impact, leadMs: 3500, windowMs: 2000)
            .Note("P7 以太波动（击退前开沉稳咏唱防击退）", "P7 Aetheric Boom (Magical Knockback / Medium) - Surecast (knockback immunity)")
            .UseCommand("util.anti_kb")
            .Confirm("surecast", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p7", "p7_11145_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P7 以太炸弹（连续分摊撞球交野战治疗阵）", "P7 Aetheroplasm (Magical Multi-Hit / Lethal) - Sacred Soil (party 10% mitigation & regen) [4 hits]")
            .UseCommand("mit.party.sacred_soil")
            .RetryUntilWindowEnd();
    }
}
