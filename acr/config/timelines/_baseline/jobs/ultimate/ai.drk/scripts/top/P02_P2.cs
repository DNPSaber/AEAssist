using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Top.DarkKnight;

public sealed class P02_P2Script : ITimelineJobScript
{
    private static readonly ActionCatalogKey TbnKey = new("the-blackest-night");

    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p2");

        plan.HoldBurstWindow("p2", 0, 3384);
        plan.AllowBurstWindow("p2", 3384, 18384);
        plan.AllowBurstWindow("p2", 123384, 138384);

        plan.OnMechanic("p2_32362_1", TimelineAnchor.Impact, leadMs: 3500, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P2 太阳射线（Magical/TankBuster/Lethal） · 暗影墙(Lv100为暗影卫)", "[MT] P2 Solar Ray (Magical TankBuster / Lethal) - Shadow Wall (Lv100: Shadowed Vigil)")
            .UseCommand("mit.self.shadow_wall")
            .RetryUntilWindowEnd()
            .Confirm("shadow-wall", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p2_32362_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P2 太阳射线（Magical/TankBuster/Lethal） · 奉献", "[MT] P2 Solar Ray (Magical TankBuster / Lethal) - Oblation")
            .UseCommand("mit.self.oblation")
            .RetryUntilWindowEnd()
            .Confirm("oblation", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p2_32362_1", TimelineAnchor.Impact, leadMs: 1500, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P2 太阳射线（Magical/TankBuster/Lethal） · 至黑之夜(MP>=3000)", "[MT] P2 Solar Ray (Magical TankBuster / Lethal) - The Blackest Night (MP>=3000)")
            .Poll(TryBlackestNight);

        plan.OnMechanic("p2_32362_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P2 太阳射线（Magical/TankBuster/Lethal） · 弃明投暗(仅魔法)", "[MT] P2 Solar Ray (Magical TankBuster / Lethal) - Dark Mind (Magical only)")
            .UseCommand("mit.self.dark_mind")
            .RetryUntilWindowEnd()
            .Confirm("dark-mind", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p2_32363_1", TimelineAnchor.Impact, leadMs: 3500, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P2 太阳射线（Magical/TankBuster/Lethal） · 暗影墙(Lv100为暗影卫)", "[ST] P2 Solar Ray (Magical TankBuster / Lethal) - Shadow Wall (Lv100: Shadowed Vigil)")
            .UseCommand("mit.self.shadow_wall")
            .RetryUntilWindowEnd()
            .Confirm("shadow-wall", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p2_32363_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P2 太阳射线（Magical/TankBuster/Lethal） · 奉献", "[ST] P2 Solar Ray (Magical TankBuster / Lethal) - Oblation")
            .UseCommand("mit.self.oblation")
            .RetryUntilWindowEnd()
            .Confirm("oblation", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p2_32363_1", TimelineAnchor.Impact, leadMs: 1500, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P2 太阳射线（Magical/TankBuster/Lethal） · 至黑之夜(MP>=3000)", "[ST] P2 Solar Ray (Magical TankBuster / Lethal) - The Blackest Night (MP>=3000)")
            .Poll(TryBlackestNight);

        plan.OnMechanic("p2_32363_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P2 太阳射线（Magical/TankBuster/Lethal） · 弃明投暗(仅魔法)", "[ST] P2 Solar Ray (Magical TankBuster / Lethal) - Dark Mind (Magical only)")
            .UseCommand("mit.self.dark_mind")
            .RetryUntilWindowEnd()
            .Confirm("dark-mind", timeoutMs: 4000, phaseBound: true);

        plan.AtPhaseTime("p2", 49048, windowMs: 1500)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P2 能量放出 · 防击退(可选)", "[MT] P2 Discharger - Anti-KB (optional)")
            .UseCommand("util.anti_kb");

        plan.AtPhaseTime("p2", 49048, windowMs: 1500)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P2 能量放出 · 防击退(可选)", "[ST] P2 Discharger - Anti-KB (optional)")
            .UseCommand("util.anti_kb");

        plan.OnMechanic("p2_31528_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P2 盾连击S（Physical/TankBuster/Low） · 奉献", "[MT] P2 Beyond Defense (Physical TankBuster / Low) - Oblation")
            .UseCommand("mit.self.oblation")
            .RetryUntilWindowEnd()
            .Confirm("oblation", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p2_31528_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P2 盾连击S（Physical/TankBuster/Low） · 奉献", "[ST] P2 Beyond Defense (Physical TankBuster / Low) - Oblation")
            .UseCommand("mit.self.oblation")
            .RetryUntilWindowEnd()
            .Confirm("oblation", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p2_31538_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P2 欧米茄陨石流星（Magical/MultiHit/Lethal） · 雪仇 · 错峰雪仇", "[MT] P2 Optimized Meteor (Magical MultiHit / Lethal) - Reprisal - staggered Reprisal")
            .UseCommand("mit.party.reprisal")
            .RetryUntilWindowEnd()
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p2_31538_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P2 欧米茄陨石流星（Magical/MultiHit/Lethal） · 暗黑布道 · 错峰90s团减", "[ST] P2 Optimized Meteor (Magical MultiHit / Lethal) - Dark Missionary - staggered 90s party mit")
            .UseCommand("mit.party.dark_missionary")
            .RetryUntilWindowEnd()
            .Confirm("dark-missionary", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p2_31524_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P2 宇宙记忆（Magical/Raidwide/Lethal） · 雪仇 · 错峰雪仇", "[ST] P2 Cosmo Memory (Magical Raidwide / Lethal) - Reprisal - staggered Reprisal")
            .UseCommand("mit.party.reprisal")
            .RetryUntilWindowEnd()
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);
    }

    private static bool TryBlackestNight(in CombatFrame frame, ITimelineJobContext ctx)
    {
        if (frame.Player.CurrentMp < 3000 || !FrameQuery.ActionReady(in frame, TbnKey))
            return false;
        ctx.InvokeCommand("mit.self.blackest_night");
        return true;
    }
}
