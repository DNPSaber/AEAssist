using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Ucob.Samurai;

public sealed class P03_P2Script : ITimelineJobScript
{
    private static readonly ActionCatalogKey ThirdEyeKey = new("third-eye");

    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p2");

        plan.AllowBurstWindow("p2", 0, 4_355);
        plan.AllowBurstWindow("p2", 49_355, 57_355);
        plan.AllowBurstWindow("p2", 109_355, 124_355);

        plan.OnMechanic("p2", "p2_9910_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.D1)
            .Note("[D1] P2 凶鸟尖喙（物理）· 牵制错峰", "[D1] P2 Ravensbeak (Physical) - Feint (staggered)")
            .UseCommand("mit.party.feint")
            .RetryUntilWindowEnd()
            .Confirm("feint", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p2", "p2_9909_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.D2)
            .Note("[D2] P2 巴哈姆特之爪（物理）· 牵制错峰", "[D2] P2 Bahamut's Claw (Physical) - Feint (staggered)")
            .UseCommand("mit.party.feint")
            .RetryUntilWindowEnd()
            .Confirm("feint", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p2", "p2_9917_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.D1)
            .Note("[D1] P2 热离子光束（AOE自保）· 心眼/天眼通（70级同步）", "[D1] P2 Thermionic Beam (AoE personal) - Third Eye / Tengentsu (Lv70 synced)")
            .Run(TryTengentsuIfReady);

        plan.OnMechanic("p2", "p2_9917_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.D2)
            .Note("[D2] P2 热离子光束（AOE自保）· 心眼/天眼通（70级同步）", "[D2] P2 Thermionic Beam (AoE personal) - Third Eye / Tengentsu (Lv70 synced)")
            .Run(TryTengentsuIfReady);
    }

    private static void TryTengentsuIfReady(in CombatFrame frame, ITimelineJobContext ctx)
    {
        if (FrameQuery.Action(in frame, ThirdEyeKey) is { Availability: Availability.Available, IsUnlocked: true, IsOffCooldown: true })
            ctx.InvokeCommand("mit.self.tengentsu");
    }
}
