using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Uwu.Reaper;

public sealed class P01_P1Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p1", "wind-end");

        plan.AllowBurstWindow("p1", 5_000, 25_000);
        plan.HoldBurstWindow("p1", 125_000, 132_344);
        plan.HoldBurstWindow("wind-end", 0, 6_331);

        plan.OnMechanic("p1", "p1_11074_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P1 寒风之歌（起手致命AOE交神秘纹）", "P1 Mistral Song (Magical Raidwide / Lethal) - Arcane Crest (personal shield) [opener]")
            .UseCommand("mit.self.arcane_crest")
            .RetryUntilWindowEnd()
            .Confirm("arcane-crest", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p1", "p1_11088_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P1 下行突风 #1（物理顺劈死刑交牵制）", "P1 Downburst (Physical Tankbuster / Medium) - Feint (party physical mitigation)")
            .UseCommand("mit.party.feint")
            .RetryUntilWindowEnd()
            .Confirm("feint", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p1", "p1_11080_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P1 烈风刃 #1（高伤全屏交神秘纹）", "P1 Friction (Magical Raidwide / High) - Arcane Crest (personal shield)")
            .UseCommand("mit.self.arcane_crest")
            .RetryUntilWindowEnd()
            .Confirm("arcane-crest", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p1", "p1_11083_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P1 寒风之歌 #2（高伤全屏交神秘纹）", "P1 Mistral Song (Magical Raidwide / High) - Arcane Crest (personal shield) [2 hits]")
            .UseCommand("mit.self.arcane_crest")
            .RetryUntilWindowEnd()
            .Confirm("arcane-crest", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p1", "p1_11088_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P1 下行突风 #2（慢速路径物理死刑交牵制）", "P1 Downburst (Physical Tankbuster / High) - Feint (party physical mitigation)")
            .UseCommand("mit.party.feint")
            .RetryUntilWindowEnd()
            .Confirm("feint", timeoutMs: 4000, phaseBound: true);
    }
}
