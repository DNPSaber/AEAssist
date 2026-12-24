using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Uwu.Dancer;

public sealed class P01_P1Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p1", "wind-end");

        plan.AllowBurstWindow("p1", 5000, 25000);
        plan.HoldBurstWindow("p1", 125000, 132344);
        plan.HoldBurstWindow("wind-end", 0, 6331);

        plan.OnMechanic("p1_11074_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P1 寒风之歌 #1（起手全屏AOE交防守之桑巴）", "P1 Mistral Song (Magical Raidwide / Lethal) - Shield Samba (party mitigation) [opener]")
            .UseCommand("mit.party.shield_samba")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p1_11093_1", TimelineAnchor.Impact, leadMs: 500, windowMs: 2000)
            .Note("P1 大气爆发（觉醒大AOE交治疗之华尔兹抬血）", "P1 Aerial Blast (Magical Raidwide / Lethal) - Curing Waltz (party heal)")
            .UseCommand("mit.party.curing_waltz")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p1_11083_1", TimelineAnchor.Impact, leadMs: 1500, windowMs: 2000)
            .Note("P1 寒风之歌 #2（转好后补防守之桑巴覆盖高伤AOE）", "P1 Mistral Song (Magical Raidwide / High) - Shield Samba (party mitigation) [2 hits]")
            .UseCommand("mit.party.shield_samba")
            .RetryUntilWindowEnd();
    }
}
