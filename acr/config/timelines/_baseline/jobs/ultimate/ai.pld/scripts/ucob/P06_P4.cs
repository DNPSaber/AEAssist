using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Ucob.Paladin;

public sealed class P06_P4Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p4");

        plan.AllowBurstWindow("p4", 62442, 77442);
        plan.AllowBurstWindow("p4", 182442, 197442);

        plan.OnMechanic("p4_9906_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P4 旋风冲（八重奏击退前开亲疏自行，兼顾百万核爆击退）", "P4 Twisting Dive (Physical Knockback / Medium) - Arm's Length (knockback immunity)")
            .UseCommand("util.anti_kb");
        plan.OnMechanic("p4_9951_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P4 百万核爆（八重奏分摊连击开武装戍卫）", "P4 Megaflare (Magical Multi-Hit / Medium) - Passage of Arms (party mitigation) [4 hits]")
            .UseCommand("mit.party.passage_of_arms");
        plan.OnMechanic("p4_9917_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P4 热离子光束（高伤全团分摊开神圣幕帘）", "P4 Thermionic Beam (Magical Raidwide / High) - Divine Veil (party shield)")
            .UseCommand("mit.party.divine_veil")
            .Confirm("divine-veil", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p4_9914_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P4 百万核爆（全屏致命AOE交雪仇）", "P4 Megaflare (Magical Raidwide / Lethal) - Reprisal (party mitigation)")
            .UseCommand("mit.party.reprisal")
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p4_9897_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P4 死刑（双体致命物理死刑开警戒）", "P4 Death Sentence (Physical Tankbuster / Lethal) - Guardian (major personal mitigation) [tank swap]")
            .UseCommand("mit.self.sentinel")
            .Confirm("sentinel", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p4_9897_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P4 死刑（双体致命物理死刑叠圣盾阵）", "P4 Death Sentence (Physical Tankbuster / Lethal) - Holy Sheltron (personal mitigation) [tank swap]")
            .UseCommand("mit.self.sheltron")
            .Confirm("sheltron", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p4_9910_1", TimelineAnchor.Impact, leadMs: 5000, windowMs: 2000)
            .Note("P4 凶鸟尖喙（双体致命物理死刑提前开壁垒）", "P4 Ravensbeak (Physical Tankbuster / Lethal) - Bulwark (guaranteed block) [tank swap]")
            .UseCommand("mit.self.bulwark")
            .Confirm("bulwark", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p4_9910_1", TimelineAnchor.Impact, leadMs: 5000, windowMs: 2000)
            .Note("P4 凶鸟尖喙（双体致命物理死刑提前开铁壁）", "P4 Ravensbeak (Physical Tankbuster / Lethal) - Rampart (20% personal mitigation) [tank swap]")
            .UseCommand("mit.self.rampart")
            .Confirm("rampart", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p4_9961_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P4 万亿核爆（转P5致命AOE交雪仇）", "P4 Teraflare (Magical Raidwide / Lethal) - Reprisal (party mitigation)")
            .UseCommand("mit.party.reprisal")
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);
    }
}
