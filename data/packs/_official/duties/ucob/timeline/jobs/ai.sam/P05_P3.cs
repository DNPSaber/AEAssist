using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Ucob.Samurai;

public sealed class P05_P3Script : ITimelineJobScript
{
    private static readonly ActionCatalogKey ThirdEyeKey = new("third-eye");

    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p3");

        plan.AllowBurstWindow("p3", 32_347, 40_347);
        plan.AllowBurstWindow("p3", 92_347, 100_976);
        plan.AllowBurstWindow("p3", 212347, 218923);

        plan.OnMechanic("p3", "p3_9941_3", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.D1)
            .Note("[D1] P3 夷为平地（物理）· 牵制错峰", "[D1] P3 Flatten (Physical) - Feint (staggered)")
            .UseCommand("mit.party.feint")
            .RetryUntilWindowEnd()
            .Confirm("feint", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p3", "p3_9941_4", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.D1)
            .Note("[D1] P3 夷为平地（物理）· 牵制错峰", "[D1] P3 Flatten (Physical) - Feint (staggered)")
            .UseCommand("mit.party.feint")
            .RetryUntilWindowEnd()
            .Confirm("feint", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p3", "p3_9941_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.D2)
            .Note("[D2] P3 夷为平地（物理）· 牵制错峰", "[D2] P3 Flatten (Physical) - Feint (staggered)")
            .UseCommand("mit.party.feint")
            .RetryUntilWindowEnd()
            .Confirm("feint", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p3", "p3_9946_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.D2)
            .Note("[D2] P3 大地摇动（物理）· 牵制错峰", "[D2] P3 Earth Shaker (Physical) - Feint (staggered)")
            .UseCommand("mit.party.feint")
            .RetryUntilWindowEnd()
            .Confirm("feint", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p3", "p3_9942_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.D1)
            .Note("[D1] P3 十亿核爆（AOE自保）· 心眼/天眼通（70级同步）", "[D1] P3 Gigaflare (AoE personal) - Third Eye / Tengentsu (Lv70 synced)")
            .Run(TryTengentsuIfReady);

        plan.OnMechanic("p3", "p3_9942_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.D2)
            .Note("[D2] P3 十亿核爆（AOE自保）· 心眼/天眼通（70级同步）", "[D2] P3 Gigaflare (AoE personal) - Third Eye / Tengentsu (Lv70 synced)")
            .Run(TryTengentsuIfReady);

        plan.OnMechanic("p3", "p3_9942_2", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.D1)
            .Note("[D1] P3 十亿核爆（AOE自保）· 心眼/天眼通（70级同步）", "[D1] P3 Gigaflare (AoE personal) - Third Eye / Tengentsu (Lv70 synced)")
            .Run(TryTengentsuIfReady);

        plan.OnMechanic("p3", "p3_9942_2", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.D2)
            .Note("[D2] P3 十亿核爆（AOE自保）· 心眼/天眼通（70级同步）", "[D2] P3 Gigaflare (AoE personal) - Third Eye / Tengentsu (Lv70 synced)")
            .Run(TryTengentsuIfReady);

        plan.OnMechanic("p3", "p3_9912_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.D1)
            .Note("[D1] P3 天崩地裂（AOE自保）· 心眼/天眼通（70级同步）", "[D1] P3 Heavensfall (AoE personal) - Third Eye / Tengentsu (Lv70 synced)")
            .Run(TryTengentsuIfReady);

        plan.OnMechanic("p3", "p3_9912_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.D2)
            .Note("[D2] P3 天崩地裂（AOE自保）· 心眼/天眼通（70级同步）", "[D2] P3 Heavensfall (AoE personal) - Third Eye / Tengentsu (Lv70 synced)")
            .Run(TryTengentsuIfReady);

        plan.OnMechanic("p3", "p3_9942_3", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.D1)
            .Note("[D1] P3 十亿核爆（AOE自保）· 心眼/天眼通（70级同步）", "[D1] P3 Gigaflare (AoE personal) - Third Eye / Tengentsu (Lv70 synced)")
            .Run(TryTengentsuIfReady);

        plan.OnMechanic("p3", "p3_9942_3", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.D2)
            .Note("[D2] P3 十亿核爆（AOE自保）· 心眼/天眼通（70级同步）", "[D2] P3 Gigaflare (AoE personal) - Third Eye / Tengentsu (Lv70 synced)")
            .Run(TryTengentsuIfReady);

        plan.OnMechanic("p3", "p3_9942_4", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.D1)
            .Note("[D1] P3 十亿核爆（AOE自保）· 心眼/天眼通（70级同步）", "[D1] P3 Gigaflare (AoE personal) - Third Eye / Tengentsu (Lv70 synced)")
            .Run(TryTengentsuIfReady);

        plan.OnMechanic("p3", "p3_9942_4", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.D2)
            .Note("[D2] P3 十亿核爆（AOE自保）· 心眼/天眼通（70级同步）", "[D2] P3 Gigaflare (AoE personal) - Third Eye / Tengentsu (Lv70 synced)")
            .Run(TryTengentsuIfReady);
    }

    private static void TryTengentsuIfReady(in CombatFrame frame, ITimelineJobContext ctx)
    {
        if (FrameQuery.Action(in frame, ThirdEyeKey) is { Availability: Availability.Available, IsUnlocked: true, IsOffCooldown: true })
            ctx.InvokeCommand("mit.self.tengentsu");
    }
}
