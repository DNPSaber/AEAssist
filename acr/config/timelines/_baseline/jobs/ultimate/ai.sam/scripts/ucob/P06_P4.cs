using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Ucob.Samurai;

public sealed class P06_P4Script : ITimelineJobScript
{
    private static readonly ActionCatalogKey ThirdEyeKey = new("third-eye");

    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p4");

        plan.AllowBurstWindow("p4", 62_442, 77_442);
        plan.AllowBurstWindow("p4", 182_442, 197_442);

        plan.OnMechanic("p4", "p4_9906_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 1500)
            .Note("P4 旋风冲（Physical/Knockback/Medium）· 防击退（FFLogs 78%）", "P4 Twisting Dive (Physical Knockback / Medium) - knockback immunity (FFLogs 78%)")
            .UseCommand("util.anti_kb");

        plan.OnMechanic("p4", "p4_9897_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.D1)
            .Note("[D1] P4 死刑（物理）· 牵制错峰", "[D1] P4 Death Sentence (Physical) - Feint (staggered)")
            .UseCommand("mit.party.feint")
            .RetryUntilWindowEnd()
            .Confirm("feint", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p4", "p4_9910_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.D2)
            .Note("[D2] P4 凶鸟尖喙（物理）· 牵制错峰", "[D2] P4 Ravensbeak (Physical) - Feint (staggered)")
            .UseCommand("mit.party.feint")
            .RetryUntilWindowEnd()
            .Confirm("feint", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p4", "p4_9950_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.D1)
            .Note("[D1] P4 百万核爆（AOE自保）· 心眼/天眼通（70级同步）", "[D1] P4 Megaflare (AoE personal) - Third Eye / Tengentsu (Lv70 synced)")
            .Run(TryTengentsuIfReady);

        plan.OnMechanic("p4", "p4_9950_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.D2)
            .Note("[D2] P4 百万核爆（AOE自保）· 心眼/天眼通（70级同步）", "[D2] P4 Megaflare (AoE personal) - Third Eye / Tengentsu (Lv70 synced)")
            .Run(TryTengentsuIfReady);

        plan.OnMechanic("p4", "p4_9914_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.D1)
            .Note("[D1] P4 百万核爆（AOE自保）· 心眼/天眼通（70级同步）", "[D1] P4 Megaflare (AoE personal) - Third Eye / Tengentsu (Lv70 synced)")
            .Run(TryTengentsuIfReady);

        plan.OnMechanic("p4", "p4_9914_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.D2)
            .Note("[D2] P4 百万核爆（AOE自保）· 心眼/天眼通（70级同步）", "[D2] P4 Megaflare (AoE personal) - Third Eye / Tengentsu (Lv70 synced)")
            .Run(TryTengentsuIfReady);

        plan.OnMechanic("p4", "p4_9961_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.D1)
            .Note("[D1] P4 万亿核爆（AOE自保）· 心眼/天眼通（70级同步）", "[D1] P4 Teraflare (AoE personal) - Third Eye / Tengentsu (Lv70 synced)")
            .Run(TryTengentsuIfReady);

        plan.OnMechanic("p4", "p4_9961_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.D2)
            .Note("[D2] P4 万亿核爆（AOE自保）· 心眼/天眼通（70级同步）", "[D2] P4 Teraflare (AoE personal) - Third Eye / Tengentsu (Lv70 synced)")
            .Run(TryTengentsuIfReady);
    }

    private static void TryTengentsuIfReady(in CombatFrame frame, ITimelineJobContext ctx)
    {
        if (FrameQuery.Action(in frame, ThirdEyeKey) is { Availability: Availability.Available, IsUnlocked: true, IsOffCooldown: true })
            ctx.InvokeCommand("mit.self.tengentsu");
    }
}
