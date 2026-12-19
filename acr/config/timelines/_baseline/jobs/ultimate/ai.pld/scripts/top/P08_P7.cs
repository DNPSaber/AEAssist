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
            .Note("P7 宇宙记忆（P6开场致命全屏AOE交雪仇）", "P7 Cosmo Memory (Magical Raidwide / Lethal) - Reprisal (party mitigation) [opener]")
            .UseCommand("mit.party.reprisal")
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p7_31655_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P7 宇宙龙炎（第一轮双T死刑开警戒）", "P7 Cosmo Dive (Magical Tankbuster / Lethal) - Guardian (major personal mitigation) [2 hits]")
            .UseCommand("mit.self.sentinel")
            .Confirm("sentinel", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p7_31655_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P7 宇宙龙炎（第一轮双T死刑叠圣盾阵）", "P7 Cosmo Dive (Magical Tankbuster / Lethal) - Holy Sheltron (personal mitigation) [2 hits]")
            .UseCommand("mit.self.sheltron");
        plan.OnMechanic("p7_31656_1", TimelineAnchor.Impact, leadMs: 5000, windowMs: 2000)
            .Note("P7 宇宙龙炎（第一轮分摊致命AOE开神圣幕帘）", "P7 Cosmo Dive (Magical Raidwide / Lethal) - Divine Veil (party shield)")
            .UseCommand("mit.party.divine_veil")
            .Confirm("divine-veil", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p7_31658_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P7 波动炮（一轮全团致命AOE交雪仇）", "P7 Wave Cannon (Magical Raidwide / Lethal) - Reprisal (party mitigation)")
            .UseCommand("mit.party.reprisal")
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p7_32223_3", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P7 闪光风（死刑点名交圣盾阵）", "P7 Flash Gale (Magical Tankbuster / Medium) - Holy Sheltron (personal mitigation) [2 hits]")
            .UseCommand("mit.self.sheltron");
        plan.OnMechanic("p7_31658_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P7 波动炮（二轮全团致命AOE开武装戍卫）", "P7 Wave Cannon (Magical Raidwide / Lethal) - Passage of Arms (party mitigation)")
            .UseCommand("mit.party.passage_of_arms")
            .Confirm("passage-of-arms", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p7_32223_4", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P7 闪光风（死刑点名交圣盾阵）", "P7 Flash Gale (Magical Tankbuster / Medium) - Holy Sheltron (personal mitigation) [2 hits]")
            .UseCommand("mit.self.sheltron");
        plan.OnMechanic("p7_31656_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P7 宇宙龙炎（第二轮分摊致命AOE交雪仇）", "P7 Cosmo Dive (Magical Raidwide / Lethal) - Reprisal (party mitigation)")
            .UseCommand("mit.party.reprisal")
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p7_32223_5", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P7 闪光风（宇宙流星前平A交圣盾阵）", "P7 Flash Gale (Magical Tankbuster / Medium) - Holy Sheltron (personal mitigation) [2 hits]")
            .UseCommand("mit.self.sheltron");
        plan.OnMechanic("p7_31670_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P7 魔数（第一发全屏致命AOE开神圣幕帘）", "P7 Magic Number (Magical Raidwide / Lethal) - Divine Veil (party shield)")
            .UseCommand("mit.party.divine_veil")
            .Confirm("divine-veil", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p7_31670_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P7 魔数（第二发全屏致命AOE交雪仇）", "P7 Magic Number (Magical Raidwide / Lethal) - Reprisal (party mitigation)")
            .UseCommand("mit.party.reprisal")
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p7_31648_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P7 代码：＊能＊（狂暴前死刑开警戒）", "P7 Run: ****mi* (Magical Tankbuster / Lethal) - Guardian (major personal mitigation)")
            .UseCommand("mit.self.sentinel")
            .Confirm("sentinel", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p7_31648_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P7 代码：＊能＊（狂暴前死刑叠圣盾阵）", "P7 Run: ****mi* (Magical Tankbuster / Lethal) - Holy Sheltron (personal mitigation)")
            .UseCommand("mit.self.sheltron");
    }
}
