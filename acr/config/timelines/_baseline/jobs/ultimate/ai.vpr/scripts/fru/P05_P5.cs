using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Fru.Viper;

public sealed class P05_P5Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p5");

        plan.AllowBurstWindow("p5", 0, 10_605);
        plan.AllowBurstWindow("p5", 113_217, 133_217);
        plan.AllowBurstWindow("p5", 143_552, 151_552);
        plan.AllowBurstWindow("p5", 203_552, 211_552);
        plan.AllowBurstWindow("p5", 233_217, 253_217);
        plan.AllowBurstWindow("p5", 263_552, 271_552);
        plan.AllowBurstWindow("p5", 323_552, 331_552);
        plan.AllowBurstWindow("p5", 353_217, 363_552);

        plan.OnMechanic("p5_40306_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P5 潘多拉·第一轮光尘之剑（致命物理AOE交牵制）", "P5 Fulgent Blade (Physical Raidwide / Lethal) - Feint (party physical mitigation)")
            .UseCommand("mit.party.feint")
            .RetryUntilWindowEnd()
            .Confirm("feint", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p5_40306_2", TimelineAnchor.Impact, leadMs: 4000, windowMs: 2000)
            .Note("P5 潘多拉·第二轮光尘之剑（致命物理AOE提前交牵制为第三轮留足CD）", "P5 Fulgent Blade (Physical Raidwide / Lethal) - Feint (party physical mitigation)")
            .UseCommand("mit.party.feint")
            .RetryUntilWindowEnd()
            .Confirm("feint", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p5_40306_3", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P5 潘多拉·第三轮光尘之剑（致命物理AOE交牵制）", "P5 Fulgent Blade (Physical Raidwide / Lethal) - Feint (party physical mitigation)")
            .UseCommand("mit.party.feint")
            .RetryUntilWindowEnd()
            .Confirm("feint", timeoutMs: 4000, phaseBound: true);
    }
}
