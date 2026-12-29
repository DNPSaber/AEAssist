using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.M10S.Warrior;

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
            .Note("[MT] P3 空中旋火（Magical/MultiHit/Medium）· 摆脱群盾", "[MT] P3 Alley-oop Inferno (Magical MultiHit / Medium) - Shake It Off (party shield)")
            .UseCommand("mit.party.shake_it_off")
            .RetryUntilWindowEnd()
            .Confirm("shake-it-off", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p3", "p3_46538_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P3 火浪回切（Magical/Raidwide/High）· 摆脱群盾", "[ST] P3 Cutback Blaze (Magical Raidwide / High) - Shake It Off (party shield)")
            .UseCommand("mit.party.shake_it_off")
            .RetryUntilWindowEnd()
            .Confirm("shake-it-off", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p3", "p3_46585_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P3 立式火浪（Magical/TankBuster/High）· 铁壁20%减伤", "[MT] P3 Vertical Blast (Magical TankBuster / High) - Rampart (20% personal mitigation)")
            .UseCommand("mit.self.rampart")
            .RetryUntilWindowEnd()
            .Confirm("rampart", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p3", "p3_46585_1", TimelineAnchor.Impact, leadMs: 1500, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P3 立式火浪（Magical/TankBuster/High）· 原初的血气", "[MT] P3 Vertical Blast (Magical TankBuster / High) - Bloodwhetting (short mitigation & heal)")
            .UseCommand("mit.self.bloodwhetting")
            .RetryUntilWindowEnd()
            .Confirm("raw-intuition", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p3", "p3_46585_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P3 立式火浪（Magical/TankBuster/High）· 战栗", "[MT] P3 Vertical Blast (Magical TankBuster / High) - Thrill of Battle (max HP & heal boost)")
            .UseCommand("mit.self.thrill")
            .RetryUntilWindowEnd()
            .Confirm("thrill-of-battle", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p3", "p3_46586_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P3 立式水浪（Magical/TankBuster/Lethal）· 复仇", "[ST] P3 Vertical Plunge (Magical TankBuster / Lethal) - Damnation (major mitigation)")
            .UseCommand("mit.self.vengeance")
            .RetryUntilWindowEnd()
            .Confirm("vengeance", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p3", "p3_46586_1", TimelineAnchor.Impact, leadMs: 1500, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P3 立式水浪（Magical/TankBuster/Lethal）· 原初的血气", "[ST] P3 Vertical Plunge (Magical TankBuster / Lethal) - Bloodwhetting (short mitigation & heal)")
            .UseCommand("mit.self.bloodwhetting")
            .RetryUntilWindowEnd()
            .Confirm("raw-intuition", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p3", "p3_45953_1", TimelineAnchor.Impact, leadMs: 1000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P3 火蛇夺浪（Magical/Raidwide/High）· 水蛇/火蛇换T挑衅（双Boss按debuff换位；受 tank_swap 控制）", "[ST] P3 Firesnaking (Magical Raidwide / High) - Dual-boss Firesnaking/Watersnaking swap Provoke (gated by tank_swap; shirk optional)")
            .Run(TrySwapProvoke);

        plan.OnMechanic("p3", "p3_46464_1", TimelineAnchor.Impact, leadMs: 1500, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P3 炽焰冲击（Physical/TankBuster/Low）· 原初的血气 [可选死斗无敌单吃 / optional Holmgang invuln]", "[MT] P3 Hot Impact (Physical TankBuster / Low) - Bloodwhetting (short mitigation & heal) [可选死斗无敌单吃 / optional Holmgang invuln]")
            .UseCommand("mit.self.bloodwhetting")
            .RetryUntilWindowEnd()
            .Confirm("raw-intuition", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p3", "p3_46464_1", TimelineAnchor.Impact, leadMs: 1500, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P3 炽焰冲击（Physical/TankBuster/Low）· 原初的血气 [可选死斗无敌单吃 / optional Holmgang invuln]", "[ST] P3 Hot Impact (Physical TankBuster / Low) - Bloodwhetting (short mitigation & heal) [可选死斗无敌单吃 / optional Holmgang invuln]")
            .UseCommand("mit.self.bloodwhetting")
            .RetryUntilWindowEnd()
            .Confirm("raw-intuition", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p3", "p3_47390_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P3 腾火踏浪（Magical/TankBuster/High）· 复仇", "[MT] P3 Hot Aerial (Magical TankBuster / High) - Damnation (major mitigation)")
            .UseCommand("mit.self.vengeance")
            .RetryUntilWindowEnd()
            .Confirm("vengeance", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p3", "p3_47390_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P3 腾火踏浪（Magical/TankBuster/High）· 战栗抬血容错", "[ST] P3 Hot Aerial (Magical TankBuster / High) - Thrill of Battle (max HP buffer)")
            .UseCommand("mit.self.thrill")
            .RetryUntilWindowEnd()
            .Confirm("thrill-of-battle", timeoutMs: 4000, phaseBound: true);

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
            .Note("[MT] P3 深海冲击（Physical/TankBuster/Lethal）· 原初的勇猛支援ST", "[MT] P3 Deep Impact (Physical TankBuster / Lethal) - Nascent Flash (co-tank mitigation & heal) [target=cotank]")
            .UseCommand("mit.ally.nascent_flash", "target", TimelineValue.FromUtf8String("cotank"))
            .RetryUntilWindowEnd()
            .Confirm("nascent-flash", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p3", "p3_44486_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P3 深海冲击（Physical/TankBuster/Lethal）· 铁壁20%减伤 [可选死斗无敌单吃 / optional Holmgang invuln]", "[ST] P3 Deep Impact (Physical TankBuster / Lethal) - Rampart (20% personal mitigation) [可选死斗无敌单吃 / optional Holmgang invuln]")
            .UseCommand("mit.self.rampart")
            .RetryUntilWindowEnd()
            .Confirm("rampart", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p3", "p3_44486_1", TimelineAnchor.Impact, leadMs: 1500, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P3 深海冲击（Physical/TankBuster/Lethal）· 原初的血气", "[ST] P3 Deep Impact (Physical TankBuster / Lethal) - Bloodwhetting (short mitigation & heal)")
            .UseCommand("mit.self.bloodwhetting")
            .RetryUntilWindowEnd()
            .Confirm("raw-intuition", timeoutMs: 4000, phaseBound: true);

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
