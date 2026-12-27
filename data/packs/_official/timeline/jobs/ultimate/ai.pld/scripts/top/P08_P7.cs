using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Top.Paladin;

public sealed class P08_P7Script : ITimelineJobScript
{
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
            .Note("[MT] P6 宇宙记忆（Magical/Raidwide/Lethal） · 圣光幕帘 · 错峰90s团减", "[MT] P6 Cosmo Memory (Magical Raidwide / Lethal) - Divine Veil - staggered 90s party mit")
            .UseCommand("mit.party.divine_veil")
            .RetryUntilWindowEnd()
            .Confirm("divine-veil", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p7_31655_1", TimelineAnchor.Impact, leadMs: 3500, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P6 宇宙龙炎（Magical/TankBuster/Lethal） · 铁壁 · 双T最近吃龙炎", "[MT] P6 Cosmo Dive (Magical TankBuster / Lethal) - Rampart - closest tankbuster")
            .UseCommand("mit.self.rampart")
            .RetryUntilWindowEnd()
            .Confirm("rampart", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p7_31655_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P6 宇宙龙炎（Magical/TankBuster/Lethal） · 圣盾阵 · 双T最近吃龙炎", "[MT] P6 Cosmo Dive (Magical TankBuster / Lethal) - Holy Sheltron - closest tankbuster")
            .UseCommand("mit.self.sheltron")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p7_31655_1", TimelineAnchor.Impact, leadMs: 3500, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P6 宇宙龙炎（Magical/TankBuster/Lethal） · 铁壁 · 双T最近吃龙炎", "[ST] P6 Cosmo Dive (Magical TankBuster / Lethal) - Rampart - closest tankbuster")
            .UseCommand("mit.self.rampart")
            .RetryUntilWindowEnd()
            .Confirm("rampart", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p7_31655_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P6 宇宙龙炎（Magical/TankBuster/Lethal） · 圣盾阵 · 双T最近吃龙炎", "[ST] P6 Cosmo Dive (Magical TankBuster / Lethal) - Holy Sheltron - closest tankbuster")
            .UseCommand("mit.self.sheltron")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p7_31656_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P6 宇宙龙炎（Magical/Raidwide/Lethal） · 雪仇 · 宇宙龙炎#1分摊", "[ST] P6 Cosmo Dive (Magical Raidwide / Lethal) - Reprisal - Cosmo Dive #1 stack")
            .UseCommand("mit.party.reprisal")
            .RetryUntilWindowEnd()
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p7_31656_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P6 宇宙龙炎（Magical/Raidwide/Lethal） · 圣光幕帘 · 错峰90s团减", "[ST] P6 Cosmo Dive (Magical Raidwide / Lethal) - Divine Veil - staggered 90s party mit")
            .UseCommand("mit.party.divine_veil")
            .RetryUntilWindowEnd()
            .Confirm("divine-veil", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p7_31658_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P6 波动炮（Magical/Raidwide/Lethal） · 雪仇 · 波动炮#1 · 可选神圣领域", "[MT] P6 Wave Cannon (Magical Raidwide / Lethal) - Reprisal - Wave Cannon #1 - optional Hallowed Ground")
            .UseCommand("mit.party.reprisal")
            .RetryUntilWindowEnd()
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p7_31658_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P6 波动炮（Magical/Raidwide/Lethal） · 雪仇 · 波动炮#2 · 可选神圣领域", "[ST] P6 Wave Cannon (Magical Raidwide / Lethal) - Reprisal - Wave Cannon #2 - optional Hallowed Ground")
            .UseCommand("mit.party.reprisal")
            .RetryUntilWindowEnd()
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p7_31658_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P6 波动炮（Magical/Raidwide/Lethal） · 圣光幕帘 · 错峰90s团减", "[MT] P6 Wave Cannon (Magical Raidwide / Lethal) - Divine Veil - staggered 90s party mit")
            .UseCommand("mit.party.divine_veil")
            .RetryUntilWindowEnd()
            .Confirm("divine-veil", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p7_31658_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P6 波动炮（Magical/Raidwide/Lethal） · 武装戍卫 · 额外团减", "[ST] P6 Wave Cannon (Magical Raidwide / Lethal) - Passage of Arms - extra party mit")
            .UseCommand("mit.party.passage_of_arms")
            .RetryUntilWindowEnd()
            .Confirm("passage-of-arms", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p7_31656_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P6 宇宙龙炎（Magical/Raidwide/Lethal） · 雪仇 · 错峰雪仇", "[MT] P6 Cosmo Dive (Magical Raidwide / Lethal) - Reprisal - staggered Reprisal")
            .UseCommand("mit.party.reprisal")
            .RetryUntilWindowEnd()
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p7_31656_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P6 宇宙龙炎（Magical/Raidwide/Lethal） · 圣光幕帘 · 错峰90s团减", "[ST] P6 Cosmo Dive (Magical Raidwide / Lethal) - Divine Veil - staggered 90s party mit")
            .UseCommand("mit.party.divine_veil")
            .RetryUntilWindowEnd()
            .Confirm("divine-veil", timeoutMs: 4000, phaseBound: true);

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
            .Note("[MT] P6 魔数（Magical/Raidwide/Lethal） · 圣光幕帘 · 错峰90s团减", "[MT] P6 Magic Number (Magical Raidwide / Lethal) - Divine Veil - staggered 90s party mit")
            .UseCommand("mit.party.divine_veil")
            .RetryUntilWindowEnd()
            .Confirm("divine-veil", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p7_31648_1", TimelineAnchor.Impact, leadMs: 3500, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P6 代码：＊能＊（Magical/TankBuster/Lethal） · 预警(Lv100为极端防御)", "[MT] P6 Run: ****mi* (Magical TankBuster / Lethal) - Sentinel (Lv100: Guardian)")
            .UseCommand("mit.self.sentinel")
            .RetryUntilWindowEnd()
            .Confirm("sentinel", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p7_31648_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P6 代码：＊能＊（Magical/TankBuster/Lethal） · 圣盾阵", "[MT] P6 Run: ****mi* (Magical TankBuster / Lethal) - Holy Sheltron")
            .UseCommand("mit.self.sheltron")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p7_31648_1", TimelineAnchor.Impact, leadMs: 3500, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P6 代码：＊能＊（Magical/TankBuster/Lethal） · 预警(Lv100为极端防御)", "[ST] P6 Run: ****mi* (Magical TankBuster / Lethal) - Sentinel (Lv100: Guardian)")
            .UseCommand("mit.self.sentinel")
            .RetryUntilWindowEnd()
            .Confirm("sentinel", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p7_31648_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P6 代码：＊能＊（Magical/TankBuster/Lethal） · 圣盾阵", "[ST] P6 Run: ****mi* (Magical TankBuster / Lethal) - Holy Sheltron")
            .UseCommand("mit.self.sheltron")
            .RetryUntilWindowEnd();
    }
}
