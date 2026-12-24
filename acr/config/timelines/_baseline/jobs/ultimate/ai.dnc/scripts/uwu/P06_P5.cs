using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Uwu.Dancer;

public sealed class P06_P5Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p5");

        plan.AllowBurstWindow("p5", 82235, 99023);

        plan.OnMechanic("p5_11143_1", TimelineAnchor.Impact, leadMs: 500, windowMs: 2000)
            .Note("P5 魔导核爆（一运开场高伤AOE交治疗之华尔兹抬血）", "P5 Tank Purge (Magical Raidwide / High) - Curing Waltz (party heal) [opener]")
            .UseCommand("mit.party.curing_waltz")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p5_11092_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P5 一运尾段寒风之啸（致命AOE交防守之桑巴）", "P5 Mistral Shriek (Magical Raidwide / Lethal) - Shield Samba (party mitigation) [finale]")
            .UseCommand("mit.party.shield_samba")
            .RetryUntilWindowEnd();
    }
}
