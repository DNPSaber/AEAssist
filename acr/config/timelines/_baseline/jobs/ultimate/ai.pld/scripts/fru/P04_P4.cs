using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Fru.Paladin;

public sealed class P04_P4Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p4", "p4-end");

        plan.AllowBurstWindow("p4", 11808, 26808);
        plan.AllowBurstWindow("p4", 64068, 72068);
        plan.HoldBurstWindow("p4", 104891, 153733);
        plan.AllowBurstWindow("p4", 153733, 160516);

        plan.OnMechanic("p4_40284_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P4 真夜舞蹈（Physical/TankBuster/Lethal）· 铁壁 · 可选无敌处理", "[MT] P4 Somber Dance (Physical TankBuster / Lethal) - Rampart - optional invuln")
            .UseCommand("mit.self.rampart")
            .RetryUntilWindowEnd()
            .Confirm("rampart", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p4_40284_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P4 真夜舞蹈（Physical/TankBuster/Lethal）· 壁垒", "[MT] P4 Somber Dance (Physical TankBuster / Lethal) - Bulwark")
            .UseCommand("mit.self.bulwark")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p4_40284_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P4 真夜舞蹈（Physical/TankBuster/Lethal）· 圣盾阵 · 可选无敌处理", "[MT] P4 Somber Dance (Physical TankBuster / Lethal) - Holy Sheltron - optional invuln")
            .UseCommand("mit.self.sheltron")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p4_40284_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P4 真夜舞蹈（Physical/TankBuster/Lethal）· 极端防御 · 可选无敌处理", "[ST] P4 Somber Dance (Physical TankBuster / Lethal) - Guardian - optional invuln")
            .UseCommand("mit.self.sentinel")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p4_40284_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P4 真夜舞蹈（Physical/TankBuster/Lethal）· 干预(COTANK) · 支援主T", "[ST] P4 Somber Dance (Physical TankBuster / Lethal) - Intervention [target=cotank] - support MT")
            .UseCommand("mit.ally.intervention", "target", TimelineValue.FromUtf8String("cotank"))
            .RetryUntilWindowEnd();

        plan.OnMechanic("p4_40285_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P4 真夜舞蹈（Physical/TankBuster/Lethal）· 铁壁 · 可选无敌处理", "[ST] P4 Somber Dance (Physical TankBuster / Lethal) - Rampart - optional invuln")
            .UseCommand("mit.self.rampart")
            .RetryUntilWindowEnd()
            .Confirm("rampart", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p4_40285_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P4 真夜舞蹈（Physical/TankBuster/Lethal）· 壁垒", "[ST] P4 Somber Dance (Physical TankBuster / Lethal) - Bulwark")
            .UseCommand("mit.self.bulwark")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p4_40250_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P4 无尽顿悟（Magical/Raidwide/Lethal）· 雪仇 · 错峰雪仇", "[ST] P4 Morn Afah (Magical Raidwide / Lethal) - Reprisal - staggered Reprisal")
            .UseCommand("mit.party.reprisal")
            .RetryUntilWindowEnd()
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p4_40298_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P4 时间结晶（Magical/Raidwide/Lethal）· 雪仇 · 错峰雪仇", "[MT] P4 Crystallize Time (Magical Raidwide / Lethal) - Reprisal - staggered Reprisal")
            .UseCommand("mit.party.reprisal")
            .RetryUntilWindowEnd()
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p4_40280_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P4 黑暗暴风（Magical/Raidwide/Lethal）· 圣光幕帘 · 错峰90s团减", "[MT] P4 Dark Blizzard III (Magical Raidwide / Lethal) - Divine Veil - staggered 90s party mit")
            .UseCommand("mit.party.divine_veil")
            .RetryUntilWindowEnd()
            .Confirm("divine-veil", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p4_40229_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 1500)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P4 神圣之翼（Magical/Raidwide/Medium）· 防击退 · 时间结晶风击退可选防击退（按团队L形/正攻时机微调）", "[MT] P4 Hallowed Wings (Magical Raidwide / Medium) - Anti-KB - Optional CT wind knockback immunity (adjust per strat timing)")
            .Run(TryAntiKb);

        plan.OnMechanic("p4_40229_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 1500)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P4 神圣之翼（Magical/Raidwide/Medium）· 防击退 · 时间结晶风击退可选防击退（按团队L形/正攻时机微调）", "[ST] P4 Hallowed Wings (Magical Raidwide / Medium) - Anti-KB - Optional CT wind knockback immunity (adjust per strat timing)")
            .Run(TryAntiKb);

        plan.OnMechanic("p4_40332_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P4 神圣之翼（Magical/Raidwide/Lethal）· 圣光幕帘 · 错峰90s团减", "[ST] P4 Hallowed Wings (Magical Raidwide / Lethal) - Divine Veil - staggered 90s party mit")
            .UseCommand("mit.party.divine_veil")
            .RetryUntilWindowEnd()
            .Confirm("divine-veil", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p4_40332_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P4 神圣之翼（Magical/Raidwide/Lethal）· 武装戍卫 · 120s群体减伤", "[ST] P4 Hallowed Wings (Magical Raidwide / Lethal) - Passage of Arms - 120s party mitigation")
            .UseCommand("mit.party.passage_of_arms")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p4_40250_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P4 无尽顿悟（Magical/Raidwide/Lethal）· 雪仇 · 错峰雪仇", "[ST] P4 Morn Afah (Magical Raidwide / Lethal) - Reprisal - staggered Reprisal")
            .UseCommand("mit.party.reprisal")
            .RetryUntilWindowEnd()
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);
    }

    private static void TryAntiKb(in CombatFrame frame, ITimelineJobContext ctx)
    {
        ctx.InvokeCommand("util.anti_kb");
    }
}
