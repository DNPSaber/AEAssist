using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Ucob.Dancer;

public sealed class P01_P1Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p1");

        plan.AllowBurstWindow("p1", 5000, 25000);
        plan.AllowBurstWindow("p1", 65000, 73000);
        plan.AllowBurstWindow("p1", 125000, 135645);

        plan.OnMechanic("p1_9900_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P1 火球 #1（起手全屏AOE交防守之桑巴）", "P1 Fireball (Magical Raidwide / Lethal) - Shield Samba (party mitigation) [opener]")
            .UseCommand("mit.party.shield_samba")
            .RetryUntilWindowEnd()
            .Confirm("shield-samba", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1_9900_2", TimelineAnchor.Impact, leadMs: 500, windowMs: 2000)
            .Note("P1 火球 #2（致命全屏AOE交治疗之华尔兹抬血）", "P1 Fireball (Magical Raidwide / Lethal) - Curing Waltz (party heal)")
            .UseCommand("mit.party.curing_waltz")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p1_9900_3", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P1 火球 #3（慢杀全屏AOE交防守之桑巴）", "P1 Fireball (Magical Raidwide / High) - Shield Samba (party mitigation) [slow-kill branch]")
            .UseCommand("mit.party.shield_samba")
            .RetryUntilWindowEnd();
    }
}
