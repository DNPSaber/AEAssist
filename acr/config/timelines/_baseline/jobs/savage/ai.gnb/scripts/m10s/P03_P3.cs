using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.M10S.Gunbreaker;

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
            .Note("[MT] P3 空中旋火（Magical/MultiHit/Medium）· 光之心魔法团减", "[MT] P3 Alley-oop Inferno (Magical MultiHit / Medium) - Heart of Light (party magic mitigation)")
            .UseCommand("mit.party.heart_of_light")
            .RetryUntilWindowEnd()
            .Confirm("heart-of-light", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p3", "p3_46538_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P3 火浪回切（Magical/Raidwide/High）· 光之心魔法团减", "[ST] P3 Cutback Blaze (Magical Raidwide / High) - Heart of Light (party magic mitigation)")
            .UseCommand("mit.party.heart_of_light")
            .RetryUntilWindowEnd()
            .Confirm("heart-of-light", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p3", "p3_46585_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P3 立式火浪（Magical/TankBuster/High）· 铁壁20%减伤", "[MT] P3 Vertical Blast (Magical TankBuster / High) - Rampart (20% personal mitigation)")
            .UseCommand("mit.self.rampart")
            .RetryUntilWindowEnd()
            .Confirm("rampart", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p3", "p3_46585_1", TimelineAnchor.Impact, leadMs: 1500, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P3 立式火浪（Magical/TankBuster/High）· 刚玉之心", "[MT] P3 Vertical Blast (Magical TankBuster / High) - Heart of Corundum (short mitigation)")
            .UseCommand("mit.self.heart_of_corundum")
            .RetryUntilWindowEnd()
            .Confirm("heart-of-stone", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p3", "p3_46586_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P3 立式水浪（Magical/TankBuster/Lethal）· 大星云", "[ST] P3 Vertical Plunge (Magical TankBuster / Lethal) - Great Nebula (major mitigation)")
            .UseCommand("mit.self.nebula")
            .RetryUntilWindowEnd()
            .Confirm("nebula", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p3", "p3_46586_1", TimelineAnchor.Impact, leadMs: 1500, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P3 立式水浪（Magical/TankBuster/Lethal）· 刚玉之心", "[ST] P3 Vertical Plunge (Magical TankBuster / Lethal) - Heart of Corundum (short mitigation)")
            .UseCommand("mit.self.heart_of_corundum")
            .RetryUntilWindowEnd()
            .Confirm("heart-of-stone", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p3", "p3_46586_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P3 立式水浪（Magical/TankBuster/Lethal）· 极光", "[ST] P3 Vertical Plunge (Magical TankBuster / Lethal) - Aurora (regen)")
            .UseCommand("mit.self.aurora")
            .RetryUntilWindowEnd()
            .Confirm("aurora", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p3", "p3_45953_1", TimelineAnchor.Impact, leadMs: 1000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P3 火蛇夺浪（Magical/Raidwide/High）· 水蛇/火蛇换T挑衅（双Boss按debuff换位；受 tank_swap 控制）", "[ST] P3 Firesnaking (Magical Raidwide / High) - Dual-boss Firesnaking/Watersnaking swap Provoke (gated by tank_swap; shirk optional)")
            .Run(TrySwapProvoke);

        plan.OnMechanic("p3", "p3_46464_1", TimelineAnchor.Impact, leadMs: 1500, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P3 炽焰冲击（Physical/TankBuster/Low）· 刚玉之心 [可选超火流星无敌单吃 / optional Superbolide invuln]", "[MT] P3 Hot Impact (Physical TankBuster / Low) - Heart of Corundum (short mitigation) [可选超火流星无敌单吃 / optional Superbolide invuln]")
            .UseCommand("mit.self.heart_of_corundum")
            .RetryUntilWindowEnd()
            .Confirm("heart-of-stone", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p3", "p3_46464_1", TimelineAnchor.Impact, leadMs: 1500, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P3 炽焰冲击（Physical/TankBuster/Low）· 刚玉之心 [可选超火流星无敌单吃 / optional Superbolide invuln]", "[ST] P3 Hot Impact (Physical TankBuster / Low) - Heart of Corundum (short mitigation) [可选超火流星无敌单吃 / optional Superbolide invuln]")
            .UseCommand("mit.self.heart_of_corundum")
            .RetryUntilWindowEnd()
            .Confirm("heart-of-stone", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p3", "p3_47390_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P3 腾火踏浪（Magical/TankBuster/High）· 大星云", "[MT] P3 Hot Aerial (Magical TankBuster / High) - Great Nebula (major mitigation)")
            .UseCommand("mit.self.nebula")
            .RetryUntilWindowEnd()
            .Confirm("nebula", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p3", "p3_47390_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P3 腾火踏浪（Magical/TankBuster/High）· 极光", "[MT] P3 Hot Aerial (Magical TankBuster / High) - Aurora (regen)")
            .UseCommand("mit.self.aurora")
            .RetryUntilWindowEnd()
            .Confirm("aurora", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p3", "p3_47390_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P3 腾火踏浪（Magical/TankBuster/High）· 极光支援MT", "[ST] P3 Hot Aerial (Magical TankBuster / High) - Aurora (co-tank regen) [target=cotank]")
            .UseCommand("mit.ally.aurora", "target", TimelineValue.FromUtf8String("cotank"))
            .RetryUntilWindowEnd()
            .Confirm("aurora", timeoutMs: 4000, phaseBound: true);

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
            .Note("[MT] P3 深海冲击（Physical/TankBuster/Lethal）· 刚玉之心支援ST", "[MT] P3 Deep Impact (Physical TankBuster / Lethal) - Heart of Corundum (co-tank mitigation) [target=cotank]")
            .UseCommand("mit.ally.heart_of_corundum", "target", TimelineValue.FromUtf8String("cotank"))
            .RetryUntilWindowEnd()
            .Confirm("heart-of-stone", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p3", "p3_44486_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P3 深海冲击（Physical/TankBuster/Lethal）· 铁壁20%减伤 [可选超火流星无敌单吃 / optional Superbolide invuln]", "[ST] P3 Deep Impact (Physical TankBuster / Lethal) - Rampart (20% personal mitigation) [可选超火流星无敌单吃 / optional Superbolide invuln]")
            .UseCommand("mit.self.rampart")
            .RetryUntilWindowEnd()
            .Confirm("rampart", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p3", "p3_44486_1", TimelineAnchor.Impact, leadMs: 1500, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P3 深海冲击（Physical/TankBuster/Lethal）· 刚玉之心", "[ST] P3 Deep Impact (Physical TankBuster / Lethal) - Heart of Corundum (short mitigation)")
            .UseCommand("mit.self.heart_of_corundum")
            .RetryUntilWindowEnd()
            .Confirm("heart-of-stone", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p3", "p3_44486_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P3 深海冲击（Physical/TankBuster/Lethal）· 伪装", "[ST] P3 Deep Impact (Physical TankBuster / Lethal) - Camouflage (physical mitigation & parry)")
            .UseCommand("mit.self.camouflage")
            .RetryUntilWindowEnd()
            .Confirm("camouflage", timeoutMs: 4000, phaseBound: true);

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
