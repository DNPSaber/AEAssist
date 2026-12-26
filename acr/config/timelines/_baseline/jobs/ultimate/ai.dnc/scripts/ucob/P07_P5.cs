using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Ucob.Dancer;

public sealed class P07_P5Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p5");

        plan.AllowBurstWindow("p5", 10606, 18606);
        plan.AllowBurstWindow("p5", 70606, 78606);
        plan.AllowBurstWindow("p5", 90776, 110776);
        plan.AllowBurstWindow("p5", 130606, 138606);
        plan.AllowBurstWindow("p5", 190606, 198606);
        plan.AllowBurstWindow("p5", 210776, 230776);
        plan.AllowBurstWindow("p5", 250606, 258606);

        plan.OnMechanic("p5", "p5_9964_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.D3)
            .Note("[D3] P5 无尽顿悟（Magical/Raidwide/Lethal）· 防守之桑巴团减（Lv56）", "[D3] P5 Morn Afah (Magical Raidwide / Lethal) - Shield Samba (party mit, Lv56)")
            .UseCommand("mit.party.shield_samba")
            .RetryUntilWindowEnd()
            .Confirm("shield-samba", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p5", "p5_9964_2", TimelineAnchor.Impact, leadMs: 500, windowMs: 1500)
            .ForPositions(PartyPosition.D3)
            .Note("[D3] P5 无尽顿悟 · 治疗之华尔兹（Lv52）", "[D3] P5 Morn Afah - Curing Waltz (Lv52)")
            .UseCommand("mit.party.curing_waltz")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p5", "p5_9964_4", TimelineAnchor.Impact, leadMs: 500, windowMs: 1500)
            .ForPositions(PartyPosition.D3)
            .Note("[D3] P5 无尽顿悟 · 治疗之华尔兹（Lv52）", "[D3] P5 Morn Afah - Curing Waltz (Lv52)")
            .UseCommand("mit.party.curing_waltz")
            .RetryUntilWindowEnd();
    }
}
