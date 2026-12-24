using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Tea.Warrior;

public sealed class P02_P2Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p2");

        plan.AllowBurstWindow("p2", 32805, 40805);
        plan.AllowBurstWindow("p2", 92805, 107805);

        plan.OnMechanic("p2_18487_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P2 光子炮（致命分摊激光交雪仇）", "P2 Photon (Magical Multi-Hit / Lethal) - Reprisal (party mitigation) [8 hits]")
            .UseCommand("mit.party.reprisal")
            .RetryUntilWindowEnd()
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p2_18497_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P2 冲击雷（首轮水雷死刑开原初的勇猛）", "P2 Crashing Thunder (Magical Tankbuster / High) - Bloodwhetting (personal mitigation & heal)")
            .UseCommand("mit.self.bloodwhetting")
            .RetryUntilWindowEnd()
            .Confirm("raw-intuition", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p2_18514_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P2 地雷爆炸（踩雷死刑开复仇）", "P2 Hidden Mine (Magical Tankbuster / High) - Damnation (major personal mitigation) [2 hits]")
            .UseCommand("mit.self.vengeance")
            .RetryUntilWindowEnd()
            .Confirm("vengeance", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p2_18497_2", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P2 冲击雷（二轮死刑给搭档原初的闪光）", "P2 Crashing Thunder (Magical Tankbuster / High) - Nascent Flash (co-tank mitigation)")
            .UseCommand("mit.ally.nascent_flash")
            .RetryUntilWindowEnd()
            .Confirm("nascent-flash", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p2_18882_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P2 龙卷风（高伤全团AOE交雪仇）", "P2 Whirlwind (Magical Raidwide / High) - Reprisal (party mitigation)")
            .UseCommand("mit.party.reprisal")
            .RetryUntilWindowEnd()
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p2_18497_3", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P2 冲击雷（三轮水雷死刑开原初的勇猛）", "P2 Crashing Thunder (Magical Tankbuster / High) - Bloodwhetting (personal mitigation & heal)")
            .UseCommand("mit.self.bloodwhetting")
            .RetryUntilWindowEnd()
            .Confirm("raw-intuition", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p2_18503_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P2 双重火箭飞拳（致命死刑开铁壁）", "P2 Double Rocket Punch (Physical Tankbuster / Lethal) - Rampart (20% personal mitigation)")
            .UseCommand("mit.self.rampart")
            .RetryUntilWindowEnd()
            .Confirm("rampart", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p2_18503_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P2 双重火箭飞拳（致命死刑补原初的勇猛）", "P2 Double Rocket Punch (Physical Tankbuster / Lethal) - Bloodwhetting (personal mitigation & heal)")
            .UseCommand("mit.self.bloodwhetting")
            .RetryUntilWindowEnd()
            .Confirm("raw-intuition", timeoutMs: 4000, phaseBound: true);
    }
}
