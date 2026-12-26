using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.M10S.DarkKnight;

public sealed class P02_P2Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p2");

        plan.AllowBurstWindow("p2", 30386, 45386);
        plan.AllowBurstWindow("p2", 90386, 94889);

        plan.OnMechanic("p2", "p2_46521_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P2 斗志昂扬（Magical/Raidwide/Medium）· 雪仇团减", "[ST] P2 Divers' Dare (Magical Raidwide / Medium) - Reprisal (party mitigation)")
            .UseCommand("mit.party.reprisal")
            .RetryUntilWindowEnd()
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p2", "p2_47050_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P2 极限炫技（Magical/Raidwide/Lethal）· 暗黑布道魔法团减 [untargetable]", "[MT] P2 Xtreme Spectacular (Magical Raidwide / Lethal) - Dark Missionary (party magic mitigation) [untargetable]")
            .UseCommand("mit.party.dark_missionary")
            .RetryUntilWindowEnd()
            .Confirm("dark-missionary", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p2", "p2_47050_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P2 极限炫技（Magical/Raidwide/Lethal）· 暗黑布道魔法团减 [untargetable]", "[ST] P2 Xtreme Spectacular (Magical Raidwide / Lethal) - Dark Missionary (party magic mitigation) [untargetable]")
            .UseCommand("mit.party.dark_missionary")
            .RetryUntilWindowEnd()
            .Confirm("dark-missionary", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p2", "p2_46519_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 1500)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P2 深海冲击（Physical/Knockback/Medium）· 亲疏自行防击退", "[MT] P2 Deep Impact (Physical Knockback / Medium) - Arm's Length (knockback immunity)")
            .UseCommand("util.anti_kb");

        plan.OnMechanic("p2", "p2_46519_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 1500)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P2 深海冲击（Physical/Knockback/Medium）· 亲疏自行防击退", "[ST] P2 Deep Impact (Physical Knockback / Medium) - Arm's Length (knockback immunity)")
            .UseCommand("util.anti_kb");

        plan.OnMechanic("p2", "p2_44486_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P2 深海冲击（Physical/TankBuster/Lethal）· 至黑之夜支援ST", "[MT] P2 Deep Impact (Physical TankBuster / Lethal) - The Blackest Night (co-tank shield) [target=cotank]")
            .Run(TryTbnCoTank);

        plan.OnMechanic("p2", "p2_44486_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P2 深海冲击（Physical/TankBuster/Lethal）· 献奉支援ST", "[MT] P2 Deep Impact (Physical TankBuster / Lethal) - Oblation (co-tank 10% mitigation) [target=cotank]")
            .UseCommand("mit.ally.oblation", "target", TimelineValue.FromUtf8String("cotank"))
            .RetryUntilWindowEnd()
            .Confirm("oblation", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p2", "p2_44486_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P2 深海冲击（Physical/TankBuster/Lethal）· 铁壁20%减伤 [可选行尸走肉无敌单吃 / optional Living Dead invuln]", "[ST] P2 Deep Impact (Physical TankBuster / Lethal) - Rampart (20% personal mitigation) [可选行尸走肉无敌单吃 / optional Living Dead invuln]")
            .UseCommand("mit.self.rampart")
            .RetryUntilWindowEnd()
            .Confirm("rampart", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p2", "p2_44486_1", TimelineAnchor.Impact, leadMs: 1500, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P2 深海冲击（Physical/TankBuster/Lethal）· 至黑之夜", "[ST] P2 Deep Impact (Physical TankBuster / Lethal) - The Blackest Night (short shield)")
            .Run(TryTbnSelf);
    }

    private static void TryTbnSelf(in CombatFrame frame, ITimelineJobContext ctx)
    {
        if (frame.Player.CurrentMp >= 3000)
            ctx.InvokeCommand("mit.self.blackest_night");
    }

    private static void TryTbnCoTank(in CombatFrame frame, ITimelineJobContext ctx)
    {
        if (frame.Player.CurrentMp >= 3000)
            ctx.InvokeCommand("mit.ally.blackest_night", "target", TimelineValue.FromUtf8String("cotank"));
    }
}
