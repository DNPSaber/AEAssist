using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Top.DarkKnight;

public sealed class P01_P1Script : ITimelineJobScript
{
    private static readonly ActionCatalogKey TbnKey = new("the-blackest-night");

    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p1", "p1-end");

        plan.AllowBurstWindow("p1", 5000, 20000);
        plan.AllowBurstWindow("p1", 65000, 73000);
        plan.HoldBurstWindow("p1-end", 0, 3384);
        plan.AllowBurstWindow("p1-end", 3384, 4586);

        plan.OnMechanic("p1_31498_1", TimelineAnchor.Impact, leadMs: 3500, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P1 冲击波（Magical/TankBuster/Lethal） · 铁壁", "[MT] P1 Blaster (Magical TankBuster / Lethal) - Rampart")
            .UseCommand("mit.self.rampart")
            .RetryUntilWindowEnd()
            .Confirm("rampart", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p1_31498_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P1 冲击波（Magical/TankBuster/Lethal） · 奉献", "[MT] P1 Blaster (Magical TankBuster / Lethal) - Oblation")
            .UseCommand("mit.self.oblation")
            .RetryUntilWindowEnd()
            .Confirm("oblation", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p1_31498_1", TimelineAnchor.Impact, leadMs: 1500, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P1 冲击波（Magical/TankBuster/Lethal） · 至黑之夜(MP>=3000)", "[MT] P1 Blaster (Magical TankBuster / Lethal) - The Blackest Night (MP>=3000)")
            .Poll(TryBlackestNight);

        plan.OnMechanic("p1_31498_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P1 冲击波（Magical/TankBuster/Lethal） · 弃明投暗(仅魔法)", "[MT] P1 Blaster (Magical TankBuster / Lethal) - Dark Mind (Magical only)")
            .UseCommand("mit.self.dark_mind")
            .RetryUntilWindowEnd()
            .Confirm("dark-mind", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p1_31498_2", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P1 冲击波（Magical/TankBuster/Lethal） · 至黑之夜(MP>=3000)", "[MT] P1 Blaster (Magical TankBuster / Lethal) - The Blackest Night (MP>=3000)")
            .Poll(TryBlackestNight);

        plan.OnMechanic("p1_31498_2", TimelineAnchor.Impact, leadMs: 3500, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P1 冲击波（Magical/TankBuster/Lethal） · 铁壁", "[ST] P1 Blaster (Magical TankBuster / Lethal) - Rampart")
            .UseCommand("mit.self.rampart")
            .RetryUntilWindowEnd()
            .Confirm("rampart", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p1_31498_2", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P1 冲击波（Magical/TankBuster/Lethal） · 奉献", "[ST] P1 Blaster (Magical TankBuster / Lethal) - Oblation")
            .UseCommand("mit.self.oblation")
            .RetryUntilWindowEnd()
            .Confirm("oblation", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p1_31498_2", TimelineAnchor.Impact, leadMs: 1500, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P1 冲击波（Magical/TankBuster/Lethal） · 至黑之夜(MP>=3000)", "[ST] P1 Blaster (Magical TankBuster / Lethal) - The Blackest Night (MP>=3000)")
            .Poll(TryBlackestNight);

        plan.OnMechanic("p1_31498_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P1 冲击波（Magical/TankBuster/Lethal） · 弃明投暗(仅魔法)", "[ST] P1 Blaster (Magical TankBuster / Lethal) - Dark Mind (Magical only)")
            .UseCommand("mit.self.dark_mind")
            .RetryUntilWindowEnd()
            .Confirm("dark-mind", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p1_31503_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P1 大功率波动炮P（Magical/Raidwide/High） · 雪仇 · 错峰雪仇", "[MT] P1 Condensed Wave Cannon Kyrios (Magical Raidwide / High) - Reprisal - staggered Reprisal")
            .UseCommand("mit.party.reprisal")
            .RetryUntilWindowEnd()
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p1_31503_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P1 大功率波动炮P（Magical/Raidwide/High） · 暗黑布道 · 错峰90s团减", "[ST] P1 Condensed Wave Cannon Kyrios (Magical Raidwide / High) - Dark Missionary - staggered 90s party mit")
            .UseCommand("mit.party.dark_missionary")
            .RetryUntilWindowEnd()
            .Confirm("dark-missionary", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p1_31503_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P1 大功率波动炮P（Magical/Raidwide/High） · 暗黑布道 · 错峰90s团减", "[MT] P1 Condensed Wave Cannon Kyrios (Magical Raidwide / High) - Dark Missionary - staggered 90s party mit")
            .UseCommand("mit.party.dark_missionary")
            .RetryUntilWindowEnd()
            .Confirm("dark-missionary", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p1_31503_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P1 大功率波动炮P（Magical/Raidwide/High） · 雪仇 · 错峰雪仇", "[ST] P1 Condensed Wave Cannon Kyrios (Magical Raidwide / High) - Reprisal - staggered Reprisal")
            .UseCommand("mit.party.reprisal")
            .RetryUntilWindowEnd()
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p1_31504_2", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P1 扩散波动炮P（Magical/TankBuster/Lethal） · 至黑之夜(MP>=3000) · 可选行尸走肉单吃", "[MT] P1 Diffuse Wave Cannon Kyrios (Magical TankBuster / Lethal) - The Blackest Night (MP>=3000) - optional Living Dead")
            .Poll(TryBlackestNight);

        plan.OnMechanic("p1_31504_2", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P1 扩散波动炮P（Magical/TankBuster/Lethal） · 至黑之夜(MP>=3000) · 可选行尸走肉单吃", "[ST] P1 Diffuse Wave Cannon Kyrios (Magical TankBuster / Lethal) - The Blackest Night (MP>=3000) - optional Living Dead")
            .Poll(TryBlackestNight);
    }

    private static bool TryBlackestNight(in CombatFrame frame, ITimelineJobContext ctx)
    {
        if (frame.Player.CurrentMp < 3000 || !FrameQuery.ActionReady(in frame, TbnKey))
            return false;
        ctx.InvokeCommand("mit.self.blackest_night");
        return true;
    }
}
