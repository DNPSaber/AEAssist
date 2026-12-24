using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Uwu.Paladin;

public sealed class P07_P6Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p6");

        plan.AllowBurstWindow("p6", 50029, 57928);

        plan.OnMechanic("p6_11137_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P6 以太炸弹（二运撞球全团高伤开神圣幕帘）", "P6 Aetheroplasm (Magical Raidwide / High) - Divine Veil (party shield)")
            .UseCommand("mit.party.divine_veil")
            .RetryUntilWindowEnd()
            .Confirm("divine-veil", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p6_11081_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P6 中高压（点名死刑交圣盾阵）", "P6 Mesohigh (Magical Tankbuster / Low) - Holy Sheltron (personal mitigation)")
            .UseCommand("mit.self.sheltron")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p6_11099_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P6 灼热咆哮（支援搭档交干预）", "P6 Inferno Howl (Magical Tankbuster / Low) - Intervention (co-tank mitigation)")
            .UseCommand("mit.ally.intervention")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p6_11137_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P6 以太炸弹（二运撞球死刑交圣盾阵）", "P6 Aetheroplasm (Magical Tankbuster / High) - Holy Sheltron (personal mitigation)")
            .UseCommand("mit.self.sheltron")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p6_11137_3", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P6 以太炸弹（二运三连球死刑交圣盾阵）", "P6 Aetheroplasm (Magical Tankbuster / High) - Holy Sheltron (personal mitigation) [2 hits]")
            .UseCommand("mit.self.sheltron")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p6_11081_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P6 中高压（死刑开警戒）", "P6 Mesohigh (Magical Tankbuster / Medium) - Guardian (major personal mitigation)")
            .UseCommand("mit.self.sentinel")
            .RetryUntilWindowEnd()
            .Confirm("sentinel", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p6_11137_4", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P6 以太炸弹（支援搭档交干预）", "P6 Aetheroplasm (Magical Tankbuster / Low) - Intervention (co-tank mitigation)")
            .UseCommand("mit.ally.intervention")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p6_11131_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P6 追踪射线（二运收尾死刑交圣盾阵）", "P6 Homing Lasers (Magical Tankbuster / Low) - Holy Sheltron (personal mitigation) [finale]")
            .UseCommand("mit.self.sheltron")
            .RetryUntilWindowEnd();
    }
}
