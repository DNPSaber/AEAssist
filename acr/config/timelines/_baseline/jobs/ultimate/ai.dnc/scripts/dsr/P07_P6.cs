using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Dsr.Dancer;

public sealed class P07_P6Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p6");

        plan.AllowBurstWindow("p6", 31927, 51927);
        plan.AllowBurstWindow("p6", 116852, 124852);
        plan.AllowBurstWindow("p6", 151927, 158970);

        plan.OnMechanic("p6_27970_1", TimelineAnchor.Impact, leadMs: 500, windowMs: 2000)
            .Note("P6 无尽轮回 #1（冰火俯冲后致命AOE交治疗之华尔兹抬血）", "P6 Akh Afah (Magical Raidwide / Lethal) - Curing Waltz (party heal)")
            .UseCommand("mit.party.curing_waltz")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p6_27970_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P6 无尽轮回 #2（十字吐息后致命AOE交防守之桑巴）", "P6 Akh Afah (Magical Raidwide / Lethal) - Shield Samba (party mitigation)")
            .UseCommand("mit.party.shield_samba")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p6_27972_2", TimelineAnchor.Impact, leadMs: 500, windowMs: 2000)
            .Note("P6 无尽轮回 #2（连续致命AOE补治疗之华尔兹抬血）", "P6 Akh Afah (Magical Raidwide / Lethal) - Curing Waltz (party heal)")
            .UseCommand("mit.party.curing_waltz")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p6_26810_1", TimelineAnchor.Impact, leadMs: 500, windowMs: 2000)
            .Note("P6 苦闷怒嚎（俯冲后全屏AOE交治疗之华尔兹抬血）", "P6 Resentment (Magical Raidwide / High) - Curing Waltz (party heal)")
            .UseCommand("mit.party.curing_waltz")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p6_29752_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P6 异史终结（双龙转场致命AOE交防守之桑巴）", "P6 Alternative End (Magical Raidwide / Lethal) - Shield Samba (party mitigation) [intermission]")
            .UseCommand("mit.party.shield_samba")
            .RetryUntilWindowEnd();
    }
}
