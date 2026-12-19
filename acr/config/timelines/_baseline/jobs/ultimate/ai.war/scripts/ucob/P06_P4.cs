using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Ucob.Warrior;

public sealed class P06_P4Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p4");

        plan.AllowBurstWindow("p4", 62442, 77442);
        plan.AllowBurstWindow("p4", 182442, 197442);

        plan.OnMechanic("p4_9906_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P4 八重奏旋风冲（击退前开亲疏自行防击退）", "P4 Twisting Dive (Physical Knockback / Medium) - Arm's Length (knockback immunity)")
            .UseCommand("util.anti_kb");
        plan.OnMechanic("p4_9896_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P4 垂直下落（双体落地死刑开原初的直觉）", "P4 Plummet (Physical Tankbuster / Medium) - Bloodwhetting (personal mitigation & heal) [post-retarget]")
            .UseCommand("mit.self.bloodwhetting");
        plan.OnMechanic("p4_9914_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P4 百万核爆（双体致命全团AOE交雪仇）", "P4 Megaflare (Magical Raidwide / Lethal) - Reprisal (party mitigation)")
            .UseCommand("mit.party.reprisal")
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p4_9897_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P4 死刑（双体联动致命死刑开铁壁）", "P4 Death Sentence (Physical Tankbuster / Lethal) - Rampart (20% personal mitigation) [tank swap]")
            .UseCommand("mit.self.rampart")
            .Confirm("rampart", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p4_9897_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P4 死刑（双体联动致命死刑补原初的直觉）", "P4 Death Sentence (Physical Tankbuster / Lethal) - Bloodwhetting (personal mitigation & heal) [tank swap]")
            .UseCommand("mit.self.bloodwhetting")
            .Confirm("raw-intuition", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p4_9910_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P4 凶鸟尖喙（同步致命死刑开死斗硬吃）", "P4 Ravensbeak (Physical Tankbuster / Lethal) - Holmgang (invuln) [tank swap]")
            .UseCommand("mit.self.holmgang");
        plan.OnMechanic("p4_9918_2", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P4 凶鸟冲（二轮换T开原初的直觉）", "P4 Raven Dive (Physical Tankbuster / Low) - Bloodwhetting (personal mitigation & heal) [tank swap]")
            .UseCommand("mit.self.bloodwhetting")
            .Confirm("raw-intuition", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p4_9961_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P4 万亿核爆（P5前致命AOE交雪仇）", "P4 Teraflare (Magical Raidwide / Lethal) - Reprisal (party mitigation)")
            .UseCommand("mit.party.reprisal")
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);
    }
}
