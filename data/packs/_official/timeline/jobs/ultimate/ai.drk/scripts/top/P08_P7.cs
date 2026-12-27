using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Top.DarkKnight;

public sealed class P08_P7Script : ITimelineJobScript
{
    private static readonly ActionCatalogKey TbnKey = new("the-blackest-night");

    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p7");

        plan.HoldBurstWindow("p7", 0, 58324);
        plan.AllowBurstWindow("p7", 58324, 73324);
        plan.AllowBurstWindow("p7", 92403, 100403);
        plan.AllowBurstWindow("p7", 152403, 160403);
        plan.AllowBurstWindow("p7", 178324, 193324);
        plan.AllowBurstWindow("p7", 212403, 220403);
        plan.AllowBurstWindow("p7", 272403, 280403);
        plan.AllowBurstWindow("p7", 298324, 313324);

        plan.OnMechanic("p7_31649_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P6 宇宙记忆（Magical/Raidwide/Lethal） · 雪仇 · P6开场 · ST关盾姿远离诱导闪光风", "[MT] P6 Cosmo Memory (Magical Raidwide / Lethal) - Reprisal - P6 opener - OT drop stance and bait farthest Flash Gale")
            .UseCommand("mit.party.reprisal")
            .RetryUntilWindowEnd()
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p7_31649_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P6 宇宙记忆（Magical/Raidwide/Lethal） · 暗黑布道 · 错峰90s团减", "[MT] P6 Cosmo Memory (Magical Raidwide / Lethal) - Dark Missionary - staggered 90s party mit")
            .UseCommand("mit.party.dark_missionary")
            .RetryUntilWindowEnd()
            .Confirm("dark-missionary", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p7_31655_1", TimelineAnchor.Impact, leadMs: 3500, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P6 宇宙龙炎（Magical/TankBuster/Lethal） · 铁壁 · 双T最近吃龙炎", "[MT] P6 Cosmo Dive (Magical TankBuster / Lethal) - Rampart - closest tankbuster")
            .UseCommand("mit.self.rampart")
            .RetryUntilWindowEnd()
            .Confirm("rampart", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p7_31655_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P6 宇宙龙炎（Magical/TankBuster/Lethal） · 奉献 · 双T最近吃龙炎", "[MT] P6 Cosmo Dive (Magical TankBuster / Lethal) - Oblation - closest tankbuster")
            .UseCommand("mit.self.oblation")
            .RetryUntilWindowEnd()
            .Confirm("oblation", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p7_31655_1", TimelineAnchor.Impact, leadMs: 1500, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P6 宇宙龙炎（Magical/TankBuster/Lethal） · 至黑之夜(MP>=3000) · 双T最近吃龙炎", "[MT] P6 Cosmo Dive (Magical TankBuster / Lethal) - The Blackest Night (MP>=3000) - closest tankbuster")
            .Poll(TryBlackestNight);

        plan.OnMechanic("p7_31655_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P6 宇宙龙炎（Magical/TankBuster/Lethal） · 弃明投暗(仅魔法)", "[MT] P6 Cosmo Dive (Magical TankBuster / Lethal) - Dark Mind (Magical only)")
            .UseCommand("mit.self.dark_mind")
            .RetryUntilWindowEnd()
            .Confirm("dark-mind", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p7_31655_1", TimelineAnchor.Impact, leadMs: 3500, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P6 宇宙龙炎（Magical/TankBuster/Lethal） · 铁壁 · 双T最近吃龙炎", "[ST] P6 Cosmo Dive (Magical TankBuster / Lethal) - Rampart - closest tankbuster")
            .UseCommand("mit.self.rampart")
            .RetryUntilWindowEnd()
            .Confirm("rampart", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p7_31655_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P6 宇宙龙炎（Magical/TankBuster/Lethal） · 奉献 · 双T最近吃龙炎", "[ST] P6 Cosmo Dive (Magical TankBuster / Lethal) - Oblation - closest tankbuster")
            .UseCommand("mit.self.oblation")
            .RetryUntilWindowEnd()
            .Confirm("oblation", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p7_31655_1", TimelineAnchor.Impact, leadMs: 1500, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P6 宇宙龙炎（Magical/TankBuster/Lethal） · 至黑之夜(MP>=3000) · 双T最近吃龙炎", "[ST] P6 Cosmo Dive (Magical TankBuster / Lethal) - The Blackest Night (MP>=3000) - closest tankbuster")
            .Poll(TryBlackestNight);

        plan.OnMechanic("p7_31655_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P6 宇宙龙炎（Magical/TankBuster/Lethal） · 弃明投暗(仅魔法)", "[ST] P6 Cosmo Dive (Magical TankBuster / Lethal) - Dark Mind (Magical only)")
            .UseCommand("mit.self.dark_mind")
            .RetryUntilWindowEnd()
            .Confirm("dark-mind", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p7_31656_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P6 宇宙龙炎（Magical/Raidwide/Lethal） · 雪仇 · 宇宙龙炎#1分摊", "[ST] P6 Cosmo Dive (Magical Raidwide / Lethal) - Reprisal - Cosmo Dive #1 stack")
            .UseCommand("mit.party.reprisal")
            .RetryUntilWindowEnd()
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p7_31656_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P6 宇宙龙炎（Magical/Raidwide/Lethal） · 暗黑布道 · 错峰90s团减", "[ST] P6 Cosmo Dive (Magical Raidwide / Lethal) - Dark Missionary - staggered 90s party mit")
            .UseCommand("mit.party.dark_missionary")
            .RetryUntilWindowEnd()
            .Confirm("dark-missionary", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p7_31658_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P6 波动炮（Magical/Raidwide/Lethal） · 雪仇 · 波动炮#1 · 可选行尸走肉", "[MT] P6 Wave Cannon (Magical Raidwide / Lethal) - Reprisal - Wave Cannon #1 - optional Living Dead")
            .UseCommand("mit.party.reprisal")
            .RetryUntilWindowEnd()
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p7_31658_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P6 波动炮（Magical/Raidwide/Lethal） · 雪仇 · 波动炮#2 · 可选行尸走肉", "[ST] P6 Wave Cannon (Magical Raidwide / Lethal) - Reprisal - Wave Cannon #2 - optional Living Dead")
            .UseCommand("mit.party.reprisal")
            .RetryUntilWindowEnd()
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p7_31658_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P6 波动炮（Magical/Raidwide/Lethal） · 暗黑布道 · 错峰90s团减", "[MT] P6 Wave Cannon (Magical Raidwide / Lethal) - Dark Missionary - staggered 90s party mit")
            .UseCommand("mit.party.dark_missionary")
            .RetryUntilWindowEnd()
            .Confirm("dark-missionary", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p7_31656_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P6 宇宙龙炎（Magical/Raidwide/Lethal） · 雪仇 · 错峰雪仇", "[MT] P6 Cosmo Dive (Magical Raidwide / Lethal) - Reprisal - staggered Reprisal")
            .UseCommand("mit.party.reprisal")
            .RetryUntilWindowEnd()
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p7_31656_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P6 宇宙龙炎（Magical/Raidwide/Lethal） · 暗黑布道 · 错峰90s团减", "[ST] P6 Cosmo Dive (Magical Raidwide / Lethal) - Dark Missionary - staggered 90s party mit")
            .UseCommand("mit.party.dark_missionary")
            .RetryUntilWindowEnd()
            .Confirm("dark-missionary", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p7_31667_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P6 宇宙流星（Magical/Raidwide/High） · 雪仇 · 错峰雪仇", "[ST] P6 Cosmo Meteor (Magical Raidwide / High) - Reprisal - staggered Reprisal")
            .UseCommand("mit.party.reprisal")
            .RetryUntilWindowEnd()
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p7_31670_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P6 魔数（Magical/Raidwide/Lethal） · 雪仇 · 错峰雪仇", "[MT] P6 Magic Number (Magical Raidwide / Lethal) - Reprisal - staggered Reprisal")
            .UseCommand("mit.party.reprisal")
            .RetryUntilWindowEnd()
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p7_31670_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P6 魔数（Magical/Raidwide/Lethal） · 暗黑布道 · 错峰90s团减", "[MT] P6 Magic Number (Magical Raidwide / Lethal) - Dark Missionary - staggered 90s party mit")
            .UseCommand("mit.party.dark_missionary")
            .RetryUntilWindowEnd()
            .Confirm("dark-missionary", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p7_31648_1", TimelineAnchor.Impact, leadMs: 3500, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P6 代码：＊能＊（Magical/TankBuster/Lethal） · 暗影墙(Lv100为暗影卫)", "[MT] P6 Run: ****mi* (Magical TankBuster / Lethal) - Shadow Wall (Lv100: Shadowed Vigil)")
            .UseCommand("mit.self.shadow_wall")
            .RetryUntilWindowEnd()
            .Confirm("shadow-wall", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p7_31648_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P6 代码：＊能＊（Magical/TankBuster/Lethal） · 奉献", "[MT] P6 Run: ****mi* (Magical TankBuster / Lethal) - Oblation")
            .UseCommand("mit.self.oblation")
            .RetryUntilWindowEnd()
            .Confirm("oblation", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p7_31648_1", TimelineAnchor.Impact, leadMs: 1500, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P6 代码：＊能＊（Magical/TankBuster/Lethal） · 至黑之夜(MP>=3000)", "[MT] P6 Run: ****mi* (Magical TankBuster / Lethal) - The Blackest Night (MP>=3000)")
            .Poll(TryBlackestNight);

        plan.OnMechanic("p7_31648_1", TimelineAnchor.Impact, leadMs: 3500, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P6 代码：＊能＊（Magical/TankBuster/Lethal） · 暗影墙(Lv100为暗影卫)", "[ST] P6 Run: ****mi* (Magical TankBuster / Lethal) - Shadow Wall (Lv100: Shadowed Vigil)")
            .UseCommand("mit.self.shadow_wall")
            .RetryUntilWindowEnd()
            .Confirm("shadow-wall", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p7_31648_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P6 代码：＊能＊（Magical/TankBuster/Lethal） · 奉献", "[ST] P6 Run: ****mi* (Magical TankBuster / Lethal) - Oblation")
            .UseCommand("mit.self.oblation")
            .RetryUntilWindowEnd()
            .Confirm("oblation", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p7_31648_1", TimelineAnchor.Impact, leadMs: 1500, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P6 代码：＊能＊（Magical/TankBuster/Lethal） · 至黑之夜(MP>=3000)", "[ST] P6 Run: ****mi* (Magical TankBuster / Lethal) - The Blackest Night (MP>=3000)")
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
