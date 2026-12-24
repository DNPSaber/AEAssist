using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Ucob.Gunbreaker;

public sealed class P06_P4Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p4");

        plan.AllowBurstWindow("p4", 62_442, 77_442);
        plan.AllowBurstWindow("p4", 182_442, 197_442);

        plan.OnMechanic("p4", "p4_9906_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 1500)
            .Note("P4 旋风冲/百万核爆（八重奏击退前开亲疏自行双覆盖）", "P4 Twisting Dive (Physical Knockback / Medium) - Arm's Length (knockback immunity)")
            .UseCommand("util.anti_kb");

        plan.OnMechanic("p4", "p4_9909_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P4 巴哈姆特之爪（双体落地死刑交极光）", "P4 Bahamut's Claw (Physical Tankbuster / Medium) - Aurora (regen) [post-retarget, 5 hits]")
            .UseCommand("mit.self.aurora")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p4", "p4_9896_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P4 垂直下落 #1（死刑交石之心）", "P4 Plummet (Physical Tankbuster / Medium) - Heart of Corundum (personal mitigation)")
            .UseCommand("mit.self.heart_of_corundum")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p4", "p4_9918_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P4 凶鸟冲 #1（死刑交石之心）", "P4 Raven Dive (Physical Tankbuster / Low) - Heart of Corundum (personal mitigation)")
            .UseCommand("mit.self.heart_of_corundum")
            .RetryUntilWindowEnd()
            .Confirm("heart-of-stone", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p4", "p4_9917_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P4 热离子光束（魔法全屏AOE交光之心）", "P4 Thermionic Beam (Magical Raidwide / High) - Heart of Light (party magic mitigation)")
            .UseCommand("mit.party.heart_of_light")
            .RetryUntilWindowEnd()
            .Confirm("heart-of-light", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p4", "p4_9914_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P4 百万核爆（致命全屏AOE交雪仇）", "P4 Megaflare (Magical Raidwide / Lethal) - Reprisal (party mitigation)")
            .UseCommand("mit.party.reprisal")
            .RetryUntilWindowEnd()
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p4", "p4_9897_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P4 死刑（双体物理死刑交伪装）", "P4 Death Sentence (Physical Tankbuster / Lethal) - Camouflage (personal mitigation & parry) [tank swap]")
            .UseCommand("mit.self.camouflage")
            .RetryUntilWindowEnd()
            .Confirm("camouflage", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p4", "p4_9910_1", TimelineAnchor.Impact, leadMs: 6000, windowMs: 2000)
            .Note("P4 凶鸟尖喙（双体致命死刑交星云）", "P4 Ravensbeak (Physical Tankbuster / Lethal) - Great Nebula (major personal mitigation) [tank swap]")
            .UseCommand("mit.self.nebula")
            .RetryUntilWindowEnd()
            .Confirm("nebula", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p4", "p4_9910_1", TimelineAnchor.Impact, leadMs: 4500, windowMs: 2000)
            .Note("P4 凶鸟尖喙（双体致命死刑叠铁壁）", "P4 Ravensbeak (Physical Tankbuster / Lethal) - Rampart (20% personal mitigation) [tank swap]")
            .UseCommand("mit.self.rampart")
            .RetryUntilWindowEnd()
            .Confirm("rampart", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p4", "p4_9897_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P4 死刑（双体致命死刑叠石之心）", "P4 Death Sentence (Physical Tankbuster / Lethal) - Heart of Corundum (personal mitigation) [tank swap]")
            .UseCommand("mit.self.heart_of_corundum")
            .RetryUntilWindowEnd()
            .Confirm("heart-of-stone", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p4", "p4_9901_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P4 液体地狱 #2（引导期间补极光自保）", "P4 Liquid Hell (Magical Tankbuster / Low) - Aurora (regen) [5 hits]")
            .UseCommand("mit.self.aurora")
            .RetryUntilWindowEnd()
            .Confirm("aurora", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p4", "p4_9918_2", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P4 凶鸟冲 #2（死刑交石之心）", "P4 Raven Dive (Physical Tankbuster / Low) - Heart of Corundum (personal mitigation)")
            .UseCommand("mit.self.heart_of_corundum")
            .RetryUntilWindowEnd()
            .Confirm("heart-of-stone", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p4", "p4_9961_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P4 万亿核爆（转场前致命AOE交雪仇）", "P4 Teraflare (Magical Raidwide / Lethal) - Reprisal (party mitigation) [pre-intermission]")
            .UseCommand("mit.party.reprisal")
            .RetryUntilWindowEnd()
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);
    }
}