using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Fru.Paladin;

public sealed class P05_P5Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p5");

        plan.AllowBurstWindow("p5", 0, 8217);
        plan.AllowBurstWindow("p5", 113217, 128217);
        plan.AllowBurstWindow("p5", 143552, 151552);
        plan.AllowBurstWindow("p5", 203552, 211552);
        plan.AllowBurstWindow("p5", 233217, 248217);
        plan.AllowBurstWindow("p5", 263552, 271552);
        plan.AllowBurstWindow("p5", 323552, 331552);
        plan.AllowBurstWindow("p5", 353217, 363552);

        plan.OnMechanic("p5_40306_1", TimelineAnchor.Impact, leadMs: 4500, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P5 光尘之剑（Physical/Raidwide/Lethal）· 挑衅 · 换T挑衅（shirkOptional，无敌轴可关 tank_swap）", "[MT] P5 Fulgent Blade (Physical Raidwide / Lethal) - Provoke - tank swap Provoke (shirkOptional; set tank_swap=off for invuln)")
            .Run(TrySwapProvoke);

        plan.OnMechanic("p5_40306_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P5 光尘之剑（Physical/Raidwide/Lethal）· 武装戍卫 · 120s群体减伤", "[MT] P5 Fulgent Blade (Physical Raidwide / Lethal) - Passage of Arms - 120s party mitigation")
            .UseCommand("mit.party.passage_of_arms")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p5_40306_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P5 光尘之剑（Physical/Raidwide/Lethal）· 雪仇 · 错峰雪仇", "[MT] P5 Fulgent Blade (Physical Raidwide / Lethal) - Reprisal - staggered Reprisal")
            .UseCommand("mit.party.reprisal")
            .RetryUntilWindowEnd()
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p5_40306_1", TimelineAnchor.Impact, leadMs: 1500, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P5 光尘之剑（Physical/Raidwide/Lethal）· 退避 · 换T退避（shirkOptional，无敌轴可关 tank_swap）", "[ST] P5 Fulgent Blade (Physical Raidwide / Lethal) - Shirk - tank swap Shirk (shirkOptional; set tank_swap=off for invuln)")
            .Run(TrySwapShirk);

        plan.OnMechanic("p5_40315_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P5 光与暗的孤翼（Physical/TankBuster/Lethal）· 铁壁 · 可选无敌处理", "[MT] P5 Wings Dark and Light (Physical TankBuster / Lethal) - Rampart - optional invuln")
            .UseCommand("mit.self.rampart")
            .RetryUntilWindowEnd()
            .Confirm("rampart", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p5_40315_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P5 光与暗的孤翼（Physical/TankBuster/Lethal）· 极端防御 · 可选无敌处理", "[MT] P5 Wings Dark and Light (Physical TankBuster / Lethal) - Guardian - optional invuln")
            .UseCommand("mit.self.sentinel")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p5_40315_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P5 光与暗的孤翼（Physical/TankBuster/Lethal）· 壁垒", "[MT] P5 Wings Dark and Light (Physical TankBuster / Lethal) - Bulwark")
            .UseCommand("mit.self.bulwark")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p5_40315_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P5 光与暗的孤翼（Physical/TankBuster/Lethal）· 圣盾阵 · 可选无敌处理", "[MT] P5 Wings Dark and Light (Physical TankBuster / Lethal) - Holy Sheltron - optional invuln")
            .UseCommand("mit.self.sheltron")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p5_40315_1", TimelineAnchor.Impact, leadMs: 500, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P5 光与暗的孤翼（Physical/TankBuster/Lethal）· 退避 · 换T退避（shirkOptional，无敌轴可关 tank_swap）", "[MT] P5 Wings Dark and Light (Physical TankBuster / Lethal) - Shirk - tank swap Shirk (shirkOptional; set tank_swap=off for invuln)")
            .Run(TrySwapShirk);

        plan.OnMechanic("p5_40315_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P5 光与暗的孤翼（Physical/TankBuster/Lethal）· 铁壁 · 可选无敌处理", "[ST] P5 Wings Dark and Light (Physical TankBuster / Lethal) - Rampart - optional invuln")
            .UseCommand("mit.self.rampart")
            .RetryUntilWindowEnd()
            .Confirm("rampart", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p5_40315_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P5 光与暗的孤翼（Physical/TankBuster/Lethal）· 挑衅 · 换T挑衅（shirkOptional，无敌轴可关 tank_swap）", "[ST] P5 Wings Dark and Light (Physical TankBuster / Lethal) - Provoke - tank swap Provoke (shirkOptional; set tank_swap=off for invuln)")
            .Run(TrySwapProvoke);

        plan.OnMechanic("p5_40315_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P5 光与暗的孤翼（Physical/TankBuster/Lethal）· 干预(COTANK) · 支援主T", "[ST] P5 Wings Dark and Light (Physical TankBuster / Lethal) - Intervention [target=cotank] - support MT")
            .UseCommand("mit.ally.intervention", "target", TimelineValue.FromUtf8String("cotank"))
            .RetryUntilWindowEnd();

        plan.OnMechanic("p5_40314_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P5 光与暗的孤翼（Physical/TankBuster/Lethal）· 壁垒", "[ST] P5 Wings Dark and Light (Physical TankBuster / Lethal) - Bulwark")
            .UseCommand("mit.self.bulwark")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p5_40326_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P5 潘多拉魔盒（Magical/Raidwide/Lethal）· 雪仇 · 错峰雪仇", "[MT] P5 Pandora's Box (Magical Raidwide / Lethal) - Reprisal - staggered Reprisal")
            .UseCommand("mit.party.reprisal")
            .RetryUntilWindowEnd()
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p5_40326_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P5 潘多拉魔盒（Magical/Raidwide/Lethal）· 圣光幕帘 · 错峰90s团减", "[ST] P5 Pandora's Box (Magical Raidwide / Lethal) - Divine Veil - staggered 90s party mit")
            .UseCommand("mit.party.divine_veil")
            .RetryUntilWindowEnd()
            .Confirm("divine-veil", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p5_40306_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P5 光尘之剑（Physical/Raidwide/Lethal）· 雪仇 · 错峰雪仇", "[ST] P5 Fulgent Blade (Physical Raidwide / Lethal) - Reprisal - staggered Reprisal")
            .UseCommand("mit.party.reprisal")
            .RetryUntilWindowEnd()
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p5_40311_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P5 死亡轮回（Magical/Raidwide/Lethal）· 圣光幕帘 · 错峰90s团减", "[MT] P5 Akh Morn (Magical Raidwide / Lethal) - Divine Veil - staggered 90s party mit")
            .UseCommand("mit.party.divine_veil")
            .RetryUntilWindowEnd()
            .Confirm("divine-veil", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p5_40312_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P5 死亡轮回（Magical/Raidwide/Lethal）· 武装戍卫 · 120s群体减伤", "[ST] P5 Akh Morn (Magical Raidwide / Lethal) - Passage of Arms - 120s party mitigation")
            .UseCommand("mit.party.passage_of_arms")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p5_40315_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P5 光与暗的孤翼（Physical/TankBuster/Lethal）· 铁壁 · 可选无敌处理", "[MT] P5 Wings Dark and Light (Physical TankBuster / Lethal) - Rampart - optional invuln")
            .UseCommand("mit.self.rampart")
            .RetryUntilWindowEnd()
            .Confirm("rampart", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p5_40315_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P5 光与暗的孤翼（Physical/TankBuster/Lethal）· 壁垒", "[MT] P5 Wings Dark and Light (Physical TankBuster / Lethal) - Bulwark")
            .UseCommand("mit.self.bulwark")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p5_40315_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P5 光与暗的孤翼（Physical/TankBuster/Lethal）· 挑衅 · 换T挑衅（shirkOptional，无敌轴可关 tank_swap）", "[MT] P5 Wings Dark and Light (Physical TankBuster / Lethal) - Provoke - tank swap Provoke (shirkOptional; set tank_swap=off for invuln)")
            .Run(TrySwapProvoke);

        plan.OnMechanic("p5_40315_2", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P5 光与暗的孤翼（Physical/TankBuster/Lethal）· 圣盾阵 · 可选无敌处理", "[MT] P5 Wings Dark and Light (Physical TankBuster / Lethal) - Holy Sheltron - optional invuln")
            .UseCommand("mit.self.sheltron")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p5_40315_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P5 光与暗的孤翼（Physical/TankBuster/Lethal）· 铁壁 · 可选无敌处理", "[ST] P5 Wings Dark and Light (Physical TankBuster / Lethal) - Rampart - optional invuln")
            .UseCommand("mit.self.rampart")
            .RetryUntilWindowEnd()
            .Confirm("rampart", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p5_40315_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P5 光与暗的孤翼（Physical/TankBuster/Lethal）· 极端防御 · 可选无敌处理", "[ST] P5 Wings Dark and Light (Physical TankBuster / Lethal) - Guardian - optional invuln")
            .UseCommand("mit.self.sentinel")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p5_40315_2", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P5 光与暗的孤翼（Physical/TankBuster/Lethal）· 干预(COTANK) · 支援主T", "[ST] P5 Wings Dark and Light (Physical TankBuster / Lethal) - Intervention [target=cotank] - support MT")
            .UseCommand("mit.ally.intervention", "target", TimelineValue.FromUtf8String("cotank"))
            .RetryUntilWindowEnd();

        plan.OnMechanic("p5_40315_2", TimelineAnchor.Impact, leadMs: 500, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P5 光与暗的孤翼（Physical/TankBuster/Lethal）· 退避 · 换T退避（shirkOptional，无敌轴可关 tank_swap）", "[ST] P5 Wings Dark and Light (Physical TankBuster / Lethal) - Shirk - tank swap Shirk (shirkOptional; set tank_swap=off for invuln)")
            .Run(TrySwapShirk);

        plan.OnMechanic("p5_40314_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P5 光与暗的孤翼（Physical/TankBuster/Lethal）· 壁垒", "[ST] P5 Wings Dark and Light (Physical TankBuster / Lethal) - Bulwark")
            .UseCommand("mit.self.bulwark")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p5_40306_3", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P5 光尘之剑（Physical/Raidwide/Lethal）· 武装戍卫 · 120s群体减伤", "[MT] P5 Fulgent Blade (Physical Raidwide / Lethal) - Passage of Arms - 120s party mitigation")
            .UseCommand("mit.party.passage_of_arms")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p5_40306_3", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P5 光尘之剑（Physical/Raidwide/Lethal）· 雪仇 · 错峰雪仇", "[MT] P5 Fulgent Blade (Physical Raidwide / Lethal) - Reprisal - staggered Reprisal")
            .UseCommand("mit.party.reprisal")
            .RetryUntilWindowEnd()
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p5_40311_3", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P5 死亡轮回（Magical/Raidwide/Lethal）· 圣光幕帘 · 错峰90s团减", "[MT] P5 Akh Morn (Magical Raidwide / Lethal) - Divine Veil - staggered 90s party mit")
            .UseCommand("mit.party.divine_veil")
            .RetryUntilWindowEnd()
            .Confirm("divine-veil", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p5_40311_3", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P5 死亡轮回（Magical/Raidwide/Lethal）· 雪仇 · 错峰雪仇", "[ST] P5 Akh Morn (Magical Raidwide / Lethal) - Reprisal - staggered Reprisal")
            .UseCommand("mit.party.reprisal")
            .RetryUntilWindowEnd()
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p5_40312_3", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P5 死亡轮回（Magical/Raidwide/Lethal）· 圣光幕帘 · 错峰90s团减", "[ST] P5 Akh Morn (Magical Raidwide / Lethal) - Divine Veil - staggered 90s party mit")
            .UseCommand("mit.party.divine_veil")
            .RetryUntilWindowEnd()
            .Confirm("divine-veil", timeoutMs: 4000, phaseBound: true);
    }

    private static void TrySwapProvoke(in CombatFrame frame, ITimelineJobContext ctx)
    {
        if (!ctx.GetOptionEquals("tank_swap", "on"))
            return;
        ctx.InvokeCommand("util.provoke");
    }

    private static void TrySwapShirk(in CombatFrame frame, ITimelineJobContext ctx)
    {
        if (!ctx.GetOptionEquals("tank_swap", "on"))
            return;
        ctx.InvokeCommand("ShirkOtherTank");
    }
}
