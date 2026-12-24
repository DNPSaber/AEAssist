using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Ucob.WhiteMage;

public sealed class P06_P4Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p4");

        plan.AllowBurstWindow("p4", 62442, 77442);
        plan.AllowBurstWindow("p4", 182442, 197442);

        plan.OnMechanic("p4_9906_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 1500)
            .Note("P4 八重奏旋风冲（击退前开沉稳咏唱）", "P4 Twisting Dive (Physical Knockback / Medium) - Surecast (knockback immunity)")
            .UseCommand("util.anti_kb");
        plan.OnMechanic("p4_9896_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P4 双体落地垂直下落（坦克死刑交神祝祷）", "P4 Plummet (Physical Tankbuster / Medium) - Divine Benison (single-target shield) [post-retarget]")
            .UseCommand("mit.ally.benison")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p4_9917_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P4 双体热离子光束（高伤AOE交全大赦）", "P4 Thermionic Beam (Magical Raidwide / High) - Plenary Indulgence (party AoE heal boost)")
            .UseCommand("mit.party.plenary")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p4_9914_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P4 双体百万核爆（致命AOE交节制）", "P4 Megaflare (Magical Raidwide / Lethal) - Temperance (party mitigation & healing boost)")
            .UseCommand("mit.party.temperance")
            .RetryUntilWindowEnd()
            .Confirm("temperance", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p4_9897_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P4 双体死刑（致命换T死刑交水流幕）", "P4 Death Sentence (Physical Tankbuster / Lethal) - Aquaveil (single-target mitigation) [tank swap]")
            .UseCommand("mit.ally.aquaveil")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p4_9910_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P4 双体凶鸟尖喙（致命死刑交神祝祷）", "P4 Ravensbeak (Physical Tankbuster / Lethal) - Divine Benison (single-target shield) [tank swap]")
            .UseCommand("mit.ally.benison")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p4_9918_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P4 双体凶鸟冲（死刑交神祝祷）", "P4 Raven Dive (Physical Tankbuster / Low) - Divine Benison (single-target shield)")
            .UseCommand("mit.ally.benison")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p4_9961_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P4 万亿核爆（转场致命AOE交全大赦）", "P4 Teraflare (Magical Raidwide / Lethal) - Plenary Indulgence (party AoE heal boost) [intermission]")
            .UseCommand("mit.party.plenary")
            .RetryUntilWindowEnd();
    }
}
