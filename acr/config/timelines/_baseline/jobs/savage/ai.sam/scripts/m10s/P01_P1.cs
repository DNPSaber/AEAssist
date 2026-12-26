using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.M10S.Samurai;

public sealed class P01_P1Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p1");

        plan.AllowBurstWindow("p1", 5000, 20000);
        plan.AllowBurstWindow("p1", 65000, 73000);

        plan.OnMechanic("p1", "p1_46518_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.D1)
            .Note("[D1] P1 炽焰冲击（Physical/TankBuster/Lethal）· 牵制物理减伤", "[D1] P1 Hot Impact (Physical TankBuster / Lethal) - Feint (party physical mitigation)")
            .UseCommand("mit.party.feint")
            .RetryUntilWindowEnd()
            .Confirm("feint", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p1", "p1_46529_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.D1)
            .Note("[D1] P1 空中旋火（Magical/MultiHit/Medium）· 天眼通减伤（就绪时）", "[D1] P1 Alley-oop Inferno (Magical MultiHit / Medium) - Tengentsu if ready (personal mitigation)")
            .Run(TryTengentsuIfReady);

        plan.OnMechanic("p1", "p1_46531_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.D1)
            .Note("[D1] P1 旋绕巨火（Magical/MultiHit/Medium）· 天眼通减伤（就绪时）", "[D1] P1 Pyrotation (Magical MultiHit / Medium) - Tengentsu if ready (personal mitigation)")
            .Run(TryTengentsuIfReady);

        plan.OnMechanic("p1", "p1_46529_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.D2)
            .Note("[D2] P1 空中旋火（Magical/MultiHit/Medium）· 天眼通减伤（就绪时）", "[D2] P1 Alley-oop Inferno (Magical MultiHit / Medium) - Tengentsu if ready (personal mitigation)")
            .Run(TryTengentsuIfReady);

        plan.OnMechanic("p1", "p1_46531_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.D2)
            .Note("[D2] P1 旋绕巨火（Magical/MultiHit/Medium）· 天眼通减伤（就绪时）", "[D2] P1 Pyrotation (Magical MultiHit / Medium) - Tengentsu if ready (personal mitigation)")
            .Run(TryTengentsuIfReady);
    }

    private static void TryTengentsuIfReady(in CombatFrame frame, ITimelineJobContext ctx)
    {
        if (FrameQuery.Action(in frame, ThirdEyeKey) is { Availability: Availability.Available, IsUnlocked: true, IsOffCooldown: true })
            ctx.InvokeCommand("mit.self.tengentsu");
    }

    private static readonly ActionCatalogKey ThirdEyeKey = new("third-eye");
}
