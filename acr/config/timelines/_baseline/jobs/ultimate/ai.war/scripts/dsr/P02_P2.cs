using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Dsr.Warrior;

public sealed class P02_P2Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p2");

        plan.AllowBurstWindow("p2", 46317, 54317);
        plan.AllowBurstWindow("p2", 73845, 88845);
        plan.AllowBurstWindow("p2", 106317, 114317);

        plan.OnMechanic("p2_26382_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P2 黑暗高跳（麻将阶段坦克死刑开复仇）", "P2 Dark High Jump (Physical Tankbuster / Medium) - Damnation (major personal mitigation)")
            .UseCommand("mit.self.vengeance")
            .RetryUntilWindowEnd()
            .Confirm("vengeance", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p2_26383_2", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P2 黑暗破碎冲（二轮麻将给搭档原初的闪光）", "P2 Dark Spineshatter Dive (Physical Tankbuster / Medium) - Nascent Flash (co-tank mitigation)")
            .UseCommand("mit.ally.nascent_flash")
            .RetryUntilWindowEnd()
            .Confirm("nascent-flash", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p2_26388_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P2 暴君之瞳（麻将收尾致命AOE交雪仇）", "P2 Eye of the Tyrant (Magical Raidwide / Lethal) - Reprisal (party mitigation) [finale]")
            .UseCommand("mit.party.reprisal")
            .RetryUntilWindowEnd()
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p2_26396_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P2 追魂炮（致命双T分摊死刑开铁壁）", "P2 Soul Tether (Magical Tankbuster / Lethal) - Rampart (20% personal mitigation) [2 hits]")
            .UseCommand("mit.self.rampart")
            .RetryUntilWindowEnd()
            .Confirm("rampart", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p2_26396_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P2 追魂炮（致命双T分摊死刑补原初的血气）", "P2 Soul Tether (Magical Tankbuster / Lethal) - Bloodwhetting (personal mitigation & heal) [2 hits]")
            .UseCommand("mit.self.bloodwhetting")
            .RetryUntilWindowEnd()
            .Confirm("raw-intuition", timeoutMs: 4000, phaseBound: true);
    }
}
