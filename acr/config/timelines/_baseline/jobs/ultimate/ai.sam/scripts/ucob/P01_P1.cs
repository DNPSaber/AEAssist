using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Ucob.Samurai;

public sealed class P01_P1Script : ITimelineJobScript
{
    private static readonly ActionCatalogKey ThirdEyeKey = new("third-eye");

    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p1");

        plan.AllowBurstWindow("p1", 5_000, 20_000);
        plan.AllowBurstWindow("p1", 65_000, 73_000);
        plan.AllowBurstWindow("p1", 125_000, 135_645);

        plan.OnMechanic("p1", "p1_9896_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.D1)
            .Note("[D1] P1 垂直下落（物理）· 牵制错峰", "[D1] P1 Plummet (Physical) - Feint (staggered)")
            .UseCommand("mit.party.feint")
            .RetryUntilWindowEnd()
            .Confirm("feint", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p1", "p1_9897_3", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.D1)
            .Note("[D1] P1 死刑（物理）· 牵制错峰", "[D1] P1 Death Sentence (Physical) - Feint (staggered)")
            .UseCommand("mit.party.feint")
            .RetryUntilWindowEnd()
            .Confirm("feint", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p1", "p1_9897_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.D2)
            .Note("[D2] P1 死刑（物理）· 牵制错峰", "[D2] P1 Death Sentence (Physical) - Feint (staggered)")
            .UseCommand("mit.party.feint")
            .RetryUntilWindowEnd()
            .Confirm("feint", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p1", "p1_9900_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.D1)
            .Note("[D1] P1 火球（AOE自保）· 心眼/天眼通（70级同步）", "[D1] P1 Fireball (AoE personal) - Third Eye / Tengentsu (Lv70 synced)")
            .Run(TryTengentsuIfReady);

        plan.OnMechanic("p1", "p1_9900_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.D2)
            .Note("[D2] P1 火球（AOE自保）· 心眼/天眼通（70级同步）", "[D2] P1 Fireball (AoE personal) - Third Eye / Tengentsu (Lv70 synced)")
            .Run(TryTengentsuIfReady);

        plan.OnMechanic("p1", "p1_9900_2", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.D1)
            .Note("[D1] P1 火球（AOE自保）· 心眼/天眼通（70级同步）", "[D1] P1 Fireball (AoE personal) - Third Eye / Tengentsu (Lv70 synced)")
            .Run(TryTengentsuIfReady);

        plan.OnMechanic("p1", "p1_9900_2", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.D2)
            .Note("[D2] P1 火球（AOE自保）· 心眼/天眼通（70级同步）", "[D2] P1 Fireball (AoE personal) - Third Eye / Tengentsu (Lv70 synced)")
            .Run(TryTengentsuIfReady);
    }

    private static void TryTengentsuIfReady(in CombatFrame frame, ITimelineJobContext ctx)
    {
        if (FrameQuery.Action(in frame, ThirdEyeKey) is { Availability: Availability.Available, IsUnlocked: true, IsOffCooldown: true })
            ctx.InvokeCommand("mit.self.tengentsu");
    }
}
