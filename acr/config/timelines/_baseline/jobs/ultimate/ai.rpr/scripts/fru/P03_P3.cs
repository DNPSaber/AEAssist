using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Fru.Reaper;

public sealed class P03_P3Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p3", "p3-end");

        plan.AllowBurstWindow("p3", 53_172, 73_172);
        plan.AllowBurstWindow("p3", 105_432, 113_432);

        plan.OnMechanic("p3", "p3_40277_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P3 黑暗神圣 #1（一运高伤分摊交神秘纹）", "P3 Unholy Darkness (Magical Raidwide / High) - Arcane Crest (personal shield)")
            .UseCommand("mit.self.arcane_crest")
            .RetryUntilWindowEnd()
            .Confirm("arcane-crest", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p3", "p3_40282_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P3 脉冲星震波 #1（致命全屏AOE交神秘纹）", "P3 Shockwave Pulsar (Magical Raidwide / Lethal) - Arcane Crest (personal shield)")
            .UseCommand("mit.self.arcane_crest")
            .RetryUntilWindowEnd()
            .Confirm("arcane-crest", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p3", "p3_40290_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P3 黑色光环（致命物理死刑交牵制）", "P3 Black Halo (Physical Tankbuster / Lethal) - Feint (party physical mitigation)")
            .UseCommand("mit.party.feint")
            .RetryUntilWindowEnd()
            .Confirm("feint", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p3", "p3_40282_2", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P3 脉冲星震波 #2（二运尾段致命全屏AOE交神秘纹）", "P3 Shockwave Pulsar (Magical Raidwide / Lethal) - Arcane Crest (personal shield) [finale]")
            .UseCommand("mit.self.arcane_crest")
            .RetryUntilWindowEnd()
            .Confirm("arcane-crest", timeoutMs: 4000, phaseBound: true);
    }
}
