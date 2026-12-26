using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Ex74.WhiteMage;

public sealed class P01_P1Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p1");

        plan.AllowBurstWindow("p1", 5000, 20000);

        plan.OnMechanic("p1", "p1_45677_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 1500)
            .Note("[All] P1 超增压抽雾 (物理击退/中伤) · 沉稳咏唱防击退", "[All] P1 Dead Man's Windpipe (Physical Knockback/Medium) - Surecast (anti-knockback)")
            .UseCommand("util.anti_kb")
            .Confirm("surecast", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1", "p1_45680_1", TimelineAnchor.Impact, leadMs: 5500, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P1 无控急行 (物理全屏/致命) · 礼仪之铃离体群抬", "[H1] P1 Unlimited Express (Physical Raidwide/Lethal) - Liturgy of the Bell")
            .UseCommand("mit.party.liturgy")
            .RetryUntilWindowEnd()
            .Confirm("liturgy-of-the-bell", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1", "p1_45680_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P1 无控急行 (物理全屏/致命) · 节制10%团减+20%增疗", "[H2] P1 Unlimited Express (Physical Raidwide/Lethal) - Temperance")
            .UseCommand("mit.party.temperance")
            .RetryUntilWindowEnd()
            .Confirm("temperance", timeoutMs: 4000, phaseBound: true);
    }
}
