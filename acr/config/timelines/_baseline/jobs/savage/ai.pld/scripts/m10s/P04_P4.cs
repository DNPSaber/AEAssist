using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.M10S.Paladin;

public sealed class P04_P4Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p4");

        plan.AllowBurstWindow("p4", 22397, 37397);
        plan.AllowBurstWindow("p4", 82397, 90397);
        plan.AllowBurstWindow("p4", 142397, 157397);

        plan.OnMechanic("p4", "p4_46545_4", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P4 极限浪波（Magical/Raidwide/Medium）· 雪仇团减", "[MT] P4 Xtreme Wave (Magical Raidwide / Medium) - Reprisal (party mitigation)")
            .UseCommand("mit.party.reprisal")
            .RetryUntilWindowEnd()
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p4", "p4_46520_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P4 斗志昂扬（Magical/Raidwide/Medium）· 雪仇团减", "[ST] P4 Divers' Dare (Magical Raidwide / Medium) - Reprisal (party mitigation)")
            .UseCommand("mit.party.reprisal")
            .RetryUntilWindowEnd()
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p4", "p4_46510_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P4 极限火蛇夺浪（Magical/Raidwide/Lethal）· 雪仇团减", "[MT] P4 Xtreme Firesnaking (Magical Raidwide / Lethal) - Reprisal (party mitigation)")
            .UseCommand("mit.party.reprisal")
            .RetryUntilWindowEnd()
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p4", "p4_46581_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P4 炽红返场（Magical/Raidwide/Medium）· 雪仇团减 [finale]", "[ST] P4 Re-entry Blast (Magical Raidwide / Medium) - Reprisal (party mitigation) [finale]")
            .UseCommand("mit.party.reprisal")
            .RetryUntilWindowEnd()
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p4", "p4_46529_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P4 空中旋火（Magical/MultiHit/Medium）· 神圣幕帘群盾", "[MT] P4 Alley-oop Inferno (Magical MultiHit / Medium) - Divine Veil (party shield)")
            .UseCommand("mit.party.divine_veil")
            .RetryUntilWindowEnd()
            .Confirm("divine-veil", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p4", "p4_46510_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P4 极限火蛇夺浪（Magical/Raidwide/Lethal）· 神圣幕帘群盾", "[ST] P4 Xtreme Firesnaking (Magical Raidwide / Lethal) - Divine Veil (party shield)")
            .UseCommand("mit.party.divine_veil")
            .RetryUntilWindowEnd()
            .Confirm("divine-veil", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p4", "p4_46510_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P4 极限火蛇夺浪（Magical/Raidwide/Lethal）· 武装戍卫团减", "[MT] P4 Xtreme Firesnaking (Magical Raidwide / Lethal) - Passage of Arms (party mitigation)")
            .UseCommand("mit.party.passage_of_arms")
            .RetryUntilWindowEnd()
            .Confirm("passage-of-arms", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p4", "p4_46510_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P4 极限火蛇夺浪（Magical/Raidwide/Lethal）· 武装戍卫团减", "[ST] P4 Xtreme Firesnaking (Magical Raidwide / Lethal) - Passage of Arms (party mitigation)")
            .UseCommand("mit.party.passage_of_arms")
            .RetryUntilWindowEnd()
            .Confirm("passage-of-arms", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p4", "p4_46545_1", TimelineAnchor.Impact, leadMs: 1500, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P4 极限浪波（Magical/TankBuster/Low）· 圣盾阵", "[MT] P4 Xtreme Wave (Magical TankBuster / Low) - Holy Sheltron (short mitigation)")
            .UseCommand("mit.self.sheltron")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p4", "p4_46546_1", TimelineAnchor.Impact, leadMs: 1500, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P4 极限浪波（Magical/TankBuster/Low）· 圣盾阵", "[ST] P4 Xtreme Wave (Magical TankBuster / Low) - Holy Sheltron (short mitigation)")
            .UseCommand("mit.self.sheltron")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p4", "p4_46546_5", TimelineAnchor.Impact, leadMs: 1500, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P4 极限浪波（Magical/TankBuster/Medium）· 圣盾阵", "[MT] P4 Xtreme Wave (Magical TankBuster / Medium) - Holy Sheltron (short mitigation)")
            .UseCommand("mit.self.sheltron")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p4", "p4_46546_5", TimelineAnchor.Impact, leadMs: 1500, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P4 极限浪波（Magical/TankBuster/Medium）· 圣盾阵", "[ST] P4 Xtreme Wave (Magical TankBuster / Medium) - Holy Sheltron (short mitigation)")
            .UseCommand("mit.self.sheltron")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p4", "p4_46520_1", TimelineAnchor.Start, leadMs: 1300, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P4 斗志昂扬（Magical/Raidwide/Medium）· 极限浪波后重新接仇挑衅（受 tank_swap 控制）", "[MT] P4 Divers' Dare (Magical Raidwide / Medium) - Post-Xtreme-Wave boss re-engagement Provoke (gated by tank_swap; shirk optional)")
            .Run(TrySwapProvoke);

        plan.OnMechanic("p4", "p4_46540_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 1500)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P4 惊涛骇浪（Magical/Knockback/Medium）· 亲疏自行防击退", "[MT] P4 Sick Swell (Magical Knockback / Medium) - Arm's Length (knockback immunity)")
            .UseCommand("util.anti_kb");

        plan.OnMechanic("p4", "p4_46540_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 1500)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P4 惊涛骇浪（Magical/Knockback/Medium）· 亲疏自行防击退", "[ST] P4 Sick Swell (Magical Knockback / Medium) - Arm's Length (knockback immunity)")
            .UseCommand("util.anti_kb");

        plan.OnMechanic("p4", "p4_46585_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P4 立式火浪（Magical/TankBuster/High）· 守护者 [finale]", "[MT] P4 Vertical Blast (Magical TankBuster / High) - Guardian (major mitigation) [finale]")
            .UseCommand("mit.self.sentinel")
            .RetryUntilWindowEnd()
            .Confirm("sentinel", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p4", "p4_46585_1", TimelineAnchor.Impact, leadMs: 1500, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P4 立式火浪（Magical/TankBuster/High）· 圣盾阵 [finale]", "[MT] P4 Vertical Blast (Magical TankBuster / High) - Holy Sheltron (short mitigation) [finale]")
            .UseCommand("mit.self.sheltron")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p4", "p4_46586_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P4 立式水浪（Magical/TankBuster/Lethal）· 守护者 [finale]", "[ST] P4 Vertical Plunge (Magical TankBuster / Lethal) - Guardian (major mitigation) [finale]")
            .UseCommand("mit.self.sentinel")
            .RetryUntilWindowEnd()
            .Confirm("sentinel", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p4", "p4_46586_1", TimelineAnchor.Impact, leadMs: 1500, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P4 立式水浪（Magical/TankBuster/Lethal）· 圣盾阵 [finale]", "[ST] P4 Vertical Plunge (Magical TankBuster / Lethal) - Holy Sheltron (short mitigation) [finale]")
            .UseCommand("mit.self.sheltron")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p4", "p4_46577_2", TimelineAnchor.Impact, leadMs: 1500, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P4 火浪急转（Magical/TankBuster/Medium）· 圣盾阵 [finale]", "[MT] P4 Blasting Snap (Magical TankBuster / Medium) - Holy Sheltron (short mitigation) [finale]")
            .UseCommand("mit.self.sheltron")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p4", "p4_46577_2", TimelineAnchor.Impact, leadMs: 1500, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P4 火浪急转（Magical/TankBuster/Medium）· 圣盾阵 [finale]", "[ST] P4 Blasting Snap (Magical TankBuster / Medium) - Holy Sheltron (short mitigation) [finale]")
            .UseCommand("mit.self.sheltron")
            .RetryUntilWindowEnd();
    }

    private static void TrySwapProvoke(in CombatFrame frame, ITimelineJobContext ctx)
    {
        if (!ctx.GetOptionEquals("tank_swap", "on"))
            return;
        ctx.InvokeCommand("util.provoke");
    }
}
