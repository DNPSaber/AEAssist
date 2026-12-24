using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Dmad.Dancer;

public sealed class P07_P6Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p6");

        plan.AllowBurstWindow("p6", 10607, 17636);
        plan.AllowBurstWindow("p6", 65472, 73472);
        plan.AllowBurstWindow("p6", 130607, 150607);
        plan.AllowBurstWindow("p6", 185472, 193472);
        plan.AllowBurstWindow("p6", 250607, 268472);

        plan.OnMechanic("p6_47937_1", TimelineAnchor.Impact, leadMs: 500, windowMs: 2000)
            .Note("P6 究极连发高伤多段 #1（开场高伤交治疗之华尔兹抬血）", "P6 _rsv_47937_-1_4_0_0_SE2DC5B04_EE2DC5B04 (Magical Multi-Hit / High) - Curing Waltz (party heal) [opener, 4 hits]")
            .UseCommand("mit.party.curing_waltz")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p6_47937_2", TimelineAnchor.Impact, leadMs: 500, windowMs: 2000)
            .Note("P6 究极连发高伤多段 #2（中段高伤交治疗之华尔兹抬血）", "P6 _rsv_47937_-1_4_0_0_SE2DC5B04_EE2DC5B04 (Magical Multi-Hit / High) - Curing Waltz (party heal) [4 hits]")
            .UseCommand("mit.party.curing_waltz")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p6_47925_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P6 终末致命AOE #1（狂暴前连发阶段交防守之桑巴）", "P6 _rsv_47925_-1_4_0_0_SE2DC5B04_EE2DC5B04 (Magical Raidwide / Lethal) - Shield Samba (party mitigation)")
            .UseCommand("mit.party.shield_samba")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p6_47926_1", TimelineAnchor.Impact, leadMs: 500, windowMs: 2000)
            .Note("P6 终末连续致命AOE #2（连发期间交治疗之华尔兹抬血）", "P6 _rsv_47926_-1_4_0_0_SE2DC5B04_EE2DC5B04 (Magical Raidwide / Lethal) - Curing Waltz (party heal)")
            .UseCommand("mit.party.curing_waltz")
            .RetryUntilWindowEnd();
    }
}
