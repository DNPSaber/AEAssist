using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.M10S.Samurai;

public sealed class P02_P2Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p2");

        plan.AllowBurstWindow("p2", 30386, 45386);
        plan.AllowBurstWindow("p2", 90386, 94889);

        plan.OnMechanic("p2", "p2_44486_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.D2)
            .Note("[D2] P2 深海冲击（Physical/TankBuster/Lethal）· 牵制物理减伤", "[D2] P2 Deep Impact (Physical TankBuster / Lethal) - Feint (party physical mitigation)")
            .UseCommand("mit.party.feint")
            .RetryUntilWindowEnd()
            .Confirm("feint", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p2", "p2_46540_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 1500)
            .ForPositions(PartyPosition.D1)
            .Note("[D1] P2 惊涛骇浪（Magical/Knockback/Medium）· 亲疏自行防击退", "[D1] P2 Sick Swell (Magical Knockback / Medium) - Arm's Length (knockback immunity)")
            .UseCommand("util.anti_kb");

        plan.OnMechanic("p2", "p2_46540_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 1500)
            .ForPositions(PartyPosition.D2)
            .Note("[D2] P2 惊涛骇浪（Magical/Knockback/Medium）· 亲疏自行防击退", "[D2] P2 Sick Swell (Magical Knockback / Medium) - Arm's Length (knockback immunity)")
            .UseCommand("util.anti_kb");

        plan.OnMechanic("p2", "p2_46521_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.D1)
            .Note("[D1] P2 斗志昂扬（Magical/Raidwide/Medium）· 天眼通减伤（就绪时）", "[D1] P2 Divers' Dare (Magical Raidwide / Medium) - Tengentsu if ready (personal mitigation)")
            .Run(TryTengentsuIfReady);

        plan.OnMechanic("p2", "p2_47050_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.D1)
            .Note("[D1] P2 极限炫技（Magical/Raidwide/Lethal）· 天眼通减伤（就绪时）", "[D1] P2 Xtreme Spectacular (Magical Raidwide / Lethal) - Tengentsu if ready (personal mitigation)")
            .Run(TryTengentsuIfReady);

        plan.OnMechanic("p2", "p2_46521_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.D2)
            .Note("[D2] P2 斗志昂扬（Magical/Raidwide/Medium）· 天眼通减伤（就绪时）", "[D2] P2 Divers' Dare (Magical Raidwide / Medium) - Tengentsu if ready (personal mitigation)")
            .Run(TryTengentsuIfReady);

        plan.OnMechanic("p2", "p2_47050_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.D2)
            .Note("[D2] P2 极限炫技（Magical/Raidwide/Lethal）· 天眼通减伤（就绪时）", "[D2] P2 Xtreme Spectacular (Magical Raidwide / Lethal) - Tengentsu if ready (personal mitigation)")
            .Run(TryTengentsuIfReady);
    }

    private static void TryTengentsuIfReady(in CombatFrame frame, ITimelineJobContext ctx)
    {
        if (FrameQuery.Action(in frame, ThirdEyeKey) is { Availability: Availability.Available, IsUnlocked: true, IsOffCooldown: true })
            ctx.InvokeCommand("mit.self.tengentsu");
    }

    private static readonly ActionCatalogKey ThirdEyeKey = new("third-eye");
}
