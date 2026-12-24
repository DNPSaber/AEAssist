using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Dmad.Dancer;

public sealed class P03_P2Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p2");

        plan.AllowBurstWindow("p2", 46417, 66417);
        plan.AllowBurstWindow("p2", 106417, 114417);
        plan.AllowBurstWindow("p2", 166417, 168746);

        plan.OnMechanic("p2_47804_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P2 遗弃末世（双腕后致命全屏AOE交防守之桑巴）", "P2 Forsaken (Magical Raidwide / Lethal) - Shield Samba (party mitigation)")
            .UseCommand("mit.party.shield_samba")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p2_47832_1", TimelineAnchor.Impact, leadMs: 500, windowMs: 2000)
            .Note("P2 未来终结（咏唱危机中段高伤多段交治疗之华尔兹抬血）", "P2 Future's End (Magical Multi-Hit / High) - Curing Waltz (party heal) [5 hits]")
            .UseCommand("mit.party.curing_waltz")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p2_47805_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P2 制裁之光（双体尾段致命AOE交防守之桑巴）", "P2 Light of Judgment (Magical Raidwide / Lethal) - Shield Samba (party mitigation) [finale]")
            .UseCommand("mit.party.shield_samba")
            .RetryUntilWindowEnd();
    }
}
