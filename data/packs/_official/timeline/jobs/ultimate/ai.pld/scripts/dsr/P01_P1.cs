using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Dsr.Paladin;

public sealed class P01_P1Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p1-door", "p1");

        plan.DeclareOption("tank_swap", "自动换T (挑衅/退避)", "on", "on", "off");

        plan.AllowBurstWindow("p1-door", 5000, 20000);
        plan.AllowBurstWindow("p1-door", 65000, 73000);
        plan.AllowBurstWindow("p1-door", 125000, 140000);
        plan.AllowBurstWindow("p1", 5000, 20000);
        plan.AllowBurstWindow("p1", 65000, 73000);
        plan.HoldBurstWindow("p1", 101891, 152528);
        plan.AllowBurstWindow("p1", 152528, 167528);
        plan.AllowBurstWindow("p1", 185000, 193000);

        plan.OnMechanic("p1-door_25300_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P1-DOOR 至圣（Magical/Raidwide/High）· 雪仇 · 错峰雪仇", "[MT] P1-DOOR Holiest of Holy (Magical Raidwide / High) - Reprisal - staggered Reprisal")
            .UseCommand("mit.party.reprisal")
            .RetryUntilWindowEnd()
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p1-door_25308_1", TimelineAnchor.Impact, leadMs: 2400, windowMs: 1500)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P1-DOOR 坚定信仰（Physical/Knockback/Medium）· 防击退 · 机制防击退", "[MT] P1-DOOR Faith Unmoving (Physical Knockback / Medium) - Anti-KB - anti-KB mechanic immunity")
            .UseCommand("util.anti_kb");

        plan.OnMechanic("p1-door_25308_1", TimelineAnchor.Impact, leadMs: 2400, windowMs: 1500)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P1-DOOR 坚定信仰（Physical/Knockback/Medium）· 防击退 · 机制防击退", "[ST] P1-DOOR Faith Unmoving (Physical Knockback / Medium) - Anti-KB - anti-KB mechanic immunity")
            .UseCommand("util.anti_kb");

        plan.OnMechanic("p1-door_25300_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P1-DOOR 至圣（Magical/Raidwide/High）· 神圣幕帘 · 错峰90s团减", "[MT] P1-DOOR Holiest of Holy (Magical Raidwide / High) - Divine Veil - staggered 90s party mit")
            .UseCommand("mit.party.divine_veil")
            .RetryUntilWindowEnd()
            .Confirm("divine-veil", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p1-door_25300_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P1-DOOR 至圣（Magical/Raidwide/High）· 雪仇 · 错峰雪仇", "[ST] P1-DOOR Holiest of Holy (Magical Raidwide / High) - Reprisal - staggered Reprisal")
            .UseCommand("mit.party.reprisal")
            .RetryUntilWindowEnd()
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p1-door_25310_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P1-DOOR 天火（Magical/Raidwide/High）· 神圣幕帘 · 错峰90s团减", "[ST] P1-DOOR Heavensflame (Magical Raidwide / High) - Divine Veil - staggered 90s party mit")
            .UseCommand("mit.party.divine_veil")
            .RetryUntilWindowEnd()
            .Confirm("divine-veil", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p1-door_25300_3", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P1-DOOR 至圣（Magical/Raidwide/High）· 雪仇 · 错峰雪仇", "[MT] P1-DOOR Holiest of Holy (Magical Raidwide / High) - Reprisal - staggered Reprisal")
            .UseCommand("mit.party.reprisal")
            .RetryUntilWindowEnd()
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p1_25541_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P1 阿斯卡隆之威（Physical/TankBuster/High）· 铁壁 · 可选无敌单吃/防死", "[MT] P1 Ascalon's Might (Physical TankBuster / High) - Rampart - optional invuln")
            .UseCommand("mit.self.rampart")
            .RetryUntilWindowEnd()
            .Confirm("rampart", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p1_25541_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P1 阿斯卡隆之威（Physical/TankBuster/High）· 干预(COTANK) · 支援主T", "[ST] P1 Ascalon's Might (Physical TankBuster / High) - Intervention [target=cotank] - support co-tank")
            .UseCommand("mit.ally.intervention", "target", TimelineValue.FromUtf8String("cotank"))
            .RetryUntilWindowEnd();

        plan.OnMechanic("p1_25541_1", TimelineAnchor.Impact, leadMs: 1500, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P1 阿斯卡隆之威（Physical/TankBuster/High）· 圣盾阵 · 可选无敌单吃/防死", "[MT] P1 Ascalon's Might (Physical TankBuster / High) - Holy Sheltron - optional invuln")
            .UseCommand("mit.self.sheltron")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p1_25565_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P1 穿天（Magical/MultiHit/Lethal）· 神圣幕帘 · 错峰90s团减", "[MT] P1 Skyward Leap (Magical MultiHit / Lethal) - Divine Veil - staggered 90s party mit")
            .UseCommand("mit.party.divine_veil")
            .RetryUntilWindowEnd()
            .Confirm("divine-veil", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p1_25551_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P1 邪龙魔炎（Magical/Raidwide/Lethal）· 神圣幕帘 · 错峰90s团减", "[ST] P1 the Dragon's Rage (Magical Raidwide / Lethal) - Divine Veil - staggered 90s party mit")
            .UseCommand("mit.party.divine_veil")
            .RetryUntilWindowEnd()
            .Confirm("divine-veil", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p1_25299_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P1 圣光剑舞（Physical/TankBuster/High）· 警戒(Lv90同步无Lv92强化)", "[MT] P1 Holy Bladedance (Physical TankBuster / High) - Sentinel (no Lv92 Guardian trait synced Lv90)")
            .UseCommand("mit.self.sentinel")
            .RetryUntilWindowEnd()
            .Confirm("sentinel", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p1_25299_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P1 圣光剑舞（Physical/TankBuster/High）· 警戒(Lv90同步无Lv92强化)", "[ST] P1 Holy Bladedance (Physical TankBuster / High) - Sentinel (no Lv92 Guardian trait synced Lv90)")
            .UseCommand("mit.self.sentinel")
            .RetryUntilWindowEnd()
            .Confirm("sentinel", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p1_25299_1", TimelineAnchor.Impact, leadMs: 1500, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P1 圣光剑舞（Physical/TankBuster/High）· 圣盾阵", "[MT] P1 Holy Bladedance (Physical TankBuster / High) - Holy Sheltron")
            .UseCommand("mit.self.sheltron")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p1_25299_1", TimelineAnchor.Impact, leadMs: 1500, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P1 圣光剑舞（Physical/TankBuster/High）· 圣盾阵", "[ST] P1 Holy Bladedance (Physical TankBuster / High) - Holy Sheltron")
            .UseCommand("mit.self.sheltron")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p1_25542_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P1 古代爆震（Magical/Raidwide/Lethal）· 雪仇 · 错峰雪仇", "[MT] P1 Ancient Quaga (Magical Raidwide / Lethal) - Reprisal - staggered Reprisal")
            .UseCommand("mit.party.reprisal")
            .RetryUntilWindowEnd()
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p1_25543_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P1 天踵（Physical/TankBuster/Lethal）· 壁垒", "[MT] P1 Heavenly Heel (Physical TankBuster / Lethal) - Bulwark")
            .UseCommand("mit.self.bulwark")
            .RetryUntilWindowEnd()
            .Confirm("bulwark", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p1_25543_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P1 天踵（Physical/TankBuster/Lethal）· 干预(COTANK) · 支援主T", "[ST] P1 Heavenly Heel (Physical TankBuster / Lethal) - Intervention [target=cotank] - support co-tank")
            .UseCommand("mit.ally.intervention", "target", TimelineValue.FromUtf8String("cotank"))
            .RetryUntilWindowEnd();

        plan.OnMechanic("p1_25543_1", TimelineAnchor.Impact, leadMs: 1500, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P1 天踵（Physical/TankBuster/Lethal）· 圣盾阵 · 可选无敌单吃/防死", "[MT] P1 Heavenly Heel (Physical TankBuster / Lethal) - Holy Sheltron - optional invuln")
            .UseCommand("mit.self.sheltron")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p1_25541_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P1 阿斯卡隆之威（Physical/TankBuster/High）· 铁壁", "[ST] P1 Ascalon's Might (Physical TankBuster / High) - Rampart")
            .UseCommand("mit.self.rampart")
            .RetryUntilWindowEnd()
            .Confirm("rampart", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p1_25541_2", TimelineAnchor.Impact, leadMs: 1500, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P1 阿斯卡隆之威（Physical/TankBuster/High）· 圣盾阵", "[ST] P1 Ascalon's Might (Physical TankBuster / High) - Holy Sheltron")
            .UseCommand("mit.self.sheltron")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p1_25541_2", TimelineAnchor.Impact, leadMs: 1500, windowMs: 1000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P1 阿斯卡隆之威（Physical/TankBuster/High）· 挑衅 · 换T挑衅（受 tank_swap 控制）", "[ST] P1 Ascalon's Might (Physical TankBuster / High) - Provoke - tank swap Provoke (gated by tank_swap)")
            .Run(TrySwapProvoke);

        plan.OnMechanic("p1_25541_2", TimelineAnchor.Impact, leadMs: 500, windowMs: 1000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P1 阿斯卡隆之威（Physical/TankBuster/High）· 退避 · 换T退避（受 tank_swap 控制）", "[MT] P1 Ascalon's Might (Physical TankBuster / High) - Shirk - tank swap Shirk (gated by tank_swap)")
            .Run(TrySwapShirk);

        plan.OnMechanic("p1_25553_1", TimelineAnchor.Impact, leadMs: 1500, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P1 龙眼之邪（Magical/TankBuster/Low）· 圣盾阵", "[MT] P1 the Dragon's Gaze (Magical TankBuster / Low) - Holy Sheltron")
            .UseCommand("mit.self.sheltron")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p1_25554_1", TimelineAnchor.Impact, leadMs: 1500, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P1 邪龙目光（Magical/TankBuster/Low）· 圣盾阵", "[ST] P1 the Dragon's Glory (Magical TankBuster / Low) - Holy Sheltron")
            .UseCommand("mit.self.sheltron")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p1_25308_1", TimelineAnchor.Start, leadMs: 0, windowMs: 6500)
            .Note("P1 圣杖·坚定信仰（远离骑士时防击退）", "P1 Faith Unmoving (prevent knockback away from the knight)")
            .Poll(TryPreventFaithUnmovingKnockback);

        plan.OnMechanic("p1_25534_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P1 万物终结（Magical/Raidwide/Lethal）· 神圣幕帘 · 错峰90s团减", "[MT] P1 Ultimate End (Magical Raidwide / Lethal) - Divine Veil - staggered 90s party mit")
            .UseCommand("mit.party.divine_veil")
            .RetryUntilWindowEnd()
            .Confirm("divine-veil", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p1_25534_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P1 万物终结（Magical/Raidwide/Lethal）· 雪仇 · 错峰雪仇", "[ST] P1 Ultimate End (Magical Raidwide / Lethal) - Reprisal - staggered Reprisal")
            .UseCommand("mit.party.reprisal")
            .RetryUntilWindowEnd()
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p1_26377_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P1 灭绝之诗（Magical/Raidwide/Lethal）· 雪仇 · 错峰雪仇", "[MT] P1 Final Chorus (Magical Raidwide / Lethal) - Reprisal - staggered Reprisal")
            .UseCommand("mit.party.reprisal")
            .RetryUntilWindowEnd()
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p1_26377_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P1 灭绝之诗（Magical/Raidwide/Lethal）· 神圣幕帘 · 错峰90s团减", "[ST] P1 Final Chorus (Magical Raidwide / Lethal) - Divine Veil - staggered 90s party mit")
            .UseCommand("mit.party.divine_veil")
            .RetryUntilWindowEnd()
            .Confirm("divine-veil", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p1_26377_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P1 灭绝之诗（Magical/Raidwide/Lethal）· 武装戍卫", "[ST] P1 Final Chorus (Magical Raidwide / Lethal) - Passage of Arms")
            .UseCommand("mit.party.passage_of_arms")
            .RetryUntilWindowEnd()
            .Confirm("passage-of-arms", timeoutMs: 4000, phaseBound: true);
    }

    private static bool TryPreventFaithUnmovingKnockback(in CombatFrame frame, ITimelineJobContext ctx)
    {
        if (frame.GetDistantCastRemainingMs(12602, 25308, 4f) is not (> 650 and <= 3000))
            return false;

        ctx.InvokeCommand("util.anti_kb");
        return true;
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
