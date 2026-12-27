using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.M10S.Paladin;

public sealed class P03_P3Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p3");

        plan.DeclareOption("tank_swap", "自动换T (挑衅/退避)", "on", "on", "off");

        plan.AllowBurstWindow("p3", 0, 3497);
        plan.AllowBurstWindow("p3", 55497, 70497);
        plan.AllowBurstWindow("p3", 115497, 123497);

        plan.OnMechanic("p3", "p3_46521_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P3 斗志昂扬（Magical/Raidwide/High）· 雪仇团减", "[MT] P3 Divers' Dare (Magical Raidwide / High) - Reprisal (party mitigation)")
            .UseCommand("mit.party.reprisal")
            .RetryUntilWindowEnd()
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p3", "p3_45953_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P3 火蛇夺浪（Magical/Raidwide/High）· 雪仇团减", "[ST] P3 Firesnaking (Magical Raidwide / High) - Reprisal (party mitigation)")
            .UseCommand("mit.party.reprisal")
            .RetryUntilWindowEnd()
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p3", "p3_46538_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P3 火浪回切（Magical/Raidwide/High）· 雪仇团减", "[MT] P3 Cutback Blaze (Magical Raidwide / High) - Reprisal (party mitigation)")
            .UseCommand("mit.party.reprisal")
            .RetryUntilWindowEnd()
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p3", "p3_46520_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P3 斗志昂扬（Magical/Raidwide/Medium）· 雪仇团减", "[ST] P3 Divers' Dare (Magical Raidwide / Medium) - Reprisal (party mitigation)")
            .UseCommand("mit.party.reprisal")
            .RetryUntilWindowEnd()
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p3", "p3_46529_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P3 空中旋火（Magical/MultiHit/Medium）· 神圣幕帘群盾", "[MT] P3 Alley-oop Inferno (Magical MultiHit / Medium) - Divine Veil (party shield)")
            .UseCommand("mit.party.divine_veil")
            .RetryUntilWindowEnd()
            .Confirm("divine-veil", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p3", "p3_46538_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P3 火浪回切（Magical/Raidwide/High）· 神圣幕帘群盾", "[ST] P3 Cutback Blaze (Magical Raidwide / High) - Divine Veil (party shield)")
            .UseCommand("mit.party.divine_veil")
            .RetryUntilWindowEnd()
            .Confirm("divine-veil", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p3", "p3_45953_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P3 火蛇夺浪（Magical/Raidwide/High）· 武装戍卫团减", "[MT] P3 Firesnaking (Magical Raidwide / High) - Passage of Arms (party mitigation)")
            .UseCommand("mit.party.passage_of_arms")
            .RetryUntilWindowEnd()
            .Confirm("passage-of-arms", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p3", "p3_45953_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P3 火蛇夺浪（Magical/Raidwide/High）· 武装戍卫团减", "[ST] P3 Firesnaking (Magical Raidwide / High) - Passage of Arms (party mitigation)")
            .UseCommand("mit.party.passage_of_arms")
            .RetryUntilWindowEnd()
            .Confirm("passage-of-arms", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p3", "p3_46585_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P3 立式火浪（Magical/TankBuster/High）· 铁壁20%减伤", "[MT] P3 Vertical Blast (Magical TankBuster / High) - Rampart (20% personal mitigation)")
            .UseCommand("mit.self.rampart")
            .RetryUntilWindowEnd()
            .Confirm("rampart", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p3", "p3_46585_1", TimelineAnchor.Impact, leadMs: 1500, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P3 立式火浪（Magical/TankBuster/High）· 圣盾阵", "[MT] P3 Vertical Blast (Magical TankBuster / High) - Holy Sheltron (short mitigation)")
            .UseCommand("mit.self.sheltron")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p3", "p3_46586_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P3 立式水浪（Magical/TankBuster/Lethal）· 守护者", "[ST] P3 Vertical Plunge (Magical TankBuster / Lethal) - Guardian (major mitigation)")
            .UseCommand("mit.self.sentinel")
            .RetryUntilWindowEnd()
            .Confirm("sentinel", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p3", "p3_46586_1", TimelineAnchor.Impact, leadMs: 1500, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P3 立式水浪（Magical/TankBuster/Lethal）· 圣盾阵", "[ST] P3 Vertical Plunge (Magical TankBuster / Lethal) - Holy Sheltron (short mitigation)")
            .UseCommand("mit.self.sheltron")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p3", "p3_45953_1", TimelineAnchor.Impact, leadMs: 1000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P3 火蛇夺浪（Magical/Raidwide/High）· 水蛇/火蛇换T挑衅（双Boss按debuff换位；受 tank_swap 控制）", "[ST] P3 Firesnaking (Magical Raidwide / High) - Dual-boss Firesnaking/Watersnaking swap Provoke (gated by tank_swap; shirk optional)")
            .Run(TrySwapProvoke);

        plan.OnMechanic("p3", "p3_46464_1", TimelineAnchor.Impact, leadMs: 1500, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P3 炽焰冲击（Physical/TankBuster/Low）· 圣盾阵 [可选神圣领域无敌单吃 / optional Hallowed Ground invuln]", "[MT] P3 Hot Impact (Physical TankBuster / Low) - Holy Sheltron (short mitigation) [可选神圣领域无敌单吃 / optional Hallowed Ground invuln]")
            .UseCommand("mit.self.sheltron")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p3", "p3_46464_1", TimelineAnchor.Impact, leadMs: 1500, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P3 炽焰冲击（Physical/TankBuster/Low）· 圣盾阵 [可选神圣领域无敌单吃 / optional Hallowed Ground invuln]", "[ST] P3 Hot Impact (Physical TankBuster / Low) - Holy Sheltron (short mitigation) [可选神圣领域无敌单吃 / optional Hallowed Ground invuln]")
            .UseCommand("mit.self.sheltron")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p3", "p3_47390_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P3 腾火踏浪（Magical/TankBuster/High）· 守护者", "[MT] P3 Hot Aerial (Magical TankBuster / High) - Guardian (major mitigation)")
            .UseCommand("mit.self.sentinel")
            .RetryUntilWindowEnd()
            .Confirm("sentinel", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p3", "p3_47390_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P3 腾火踏浪（Magical/TankBuster/High）· 干预支援MT", "[ST] P3 Hot Aerial (Magical TankBuster / High) - Intervention (co-tank mitigation) [target=cotank]")
            .UseCommand("mit.ally.intervention", "target", TimelineValue.FromUtf8String("cotank"))
            .RetryUntilWindowEnd();

        plan.OnMechanic("p3", "p3_46519_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 1500)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P3 深海冲击（Physical/Knockback/Medium）· 亲疏自行防击退", "[MT] P3 Deep Impact (Physical Knockback / Medium) - Arm's Length (knockback immunity)")
            .UseCommand("util.anti_kb");

        plan.OnMechanic("p3", "p3_46519_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 1500)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P3 深海冲击（Physical/Knockback/Medium）· 亲疏自行防击退", "[ST] P3 Deep Impact (Physical Knockback / Medium) - Arm's Length (knockback immunity)")
            .UseCommand("util.anti_kb");

        plan.OnMechanic("p3", "p3_44486_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P3 深海冲击（Physical/TankBuster/Lethal）· 干预支援ST", "[MT] P3 Deep Impact (Physical TankBuster / Lethal) - Intervention (co-tank mitigation) [target=cotank]")
            .UseCommand("mit.ally.intervention", "target", TimelineValue.FromUtf8String("cotank"))
            .RetryUntilWindowEnd();

        plan.OnMechanic("p3", "p3_44486_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P3 深海冲击（Physical/TankBuster/Lethal）· 铁壁20%减伤 [可选神圣领域无敌单吃 / optional Hallowed Ground invuln]", "[ST] P3 Deep Impact (Physical TankBuster / Lethal) - Rampart (20% personal mitigation) [可选神圣领域无敌单吃 / optional Hallowed Ground invuln]")
            .UseCommand("mit.self.rampart")
            .RetryUntilWindowEnd()
            .Confirm("rampart", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p3", "p3_44486_1", TimelineAnchor.Impact, leadMs: 1500, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P3 深海冲击（Physical/TankBuster/Lethal）· 圣盾阵", "[ST] P3 Deep Impact (Physical TankBuster / Lethal) - Holy Sheltron (short mitigation)")
            .UseCommand("mit.self.sheltron")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p3", "p3_44486_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P3 深海冲击（Physical/TankBuster/Lethal）· 壁垒", "[ST] P3 Deep Impact (Physical TankBuster / Lethal) - Bulwark (physical parry)")
            .UseCommand("mit.self.bulwark")
            .RetryUntilWindowEnd()
            .Confirm("bulwark", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p3", "p3_46520_2", TimelineAnchor.Impact, leadMs: 1500, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P3 斗志昂扬（Magical/Raidwide/Medium）· 深海冲击后换T接仇挑衅（受 tank_swap 控制）", "[MT] P3 Divers' Dare (Magical Raidwide / Medium) - Post-Deep-Impact swap Provoke (gated by tank_swap)")
            .Run(TrySwapProvoke);

        plan.OnMechanic("p3", "p3_46520_2", TimelineAnchor.Impact, leadMs: 500, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P3 斗志昂扬（Magical/Raidwide/Medium）· 深海冲击后退避给MT（受 tank_swap 控制）", "[ST] P3 Divers' Dare (Magical Raidwide / Medium) - Post-Deep-Impact swap Shirk to MT (gated by tank_swap)")
            .Run(TrySwapShirk);

        plan.OnMechanic("p3", "p3_46564_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P3 腾水踏浪（Magical/TankBuster/Medium）· 铁壁20%减伤", "[MT] P3 Deep Aerial (Magical TankBuster / Medium) - Rampart (20% personal mitigation)")
            .UseCommand("mit.self.rampart")
            .RetryUntilWindowEnd()
            .Confirm("rampart", timeoutMs: 4000, phaseBound: true);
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
