using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Dsr.Samurai;

public sealed class P08_P7Script : ITimelineJobScript
{
    private static readonly ActionCatalogKey TengentsuKey = new("tengentsu");

    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p7");

        plan.HoldBurstWindow("p7", 29_754, 84_086);
        plan.AllowBurstWindow("p7", 84_086, 99_086);
        plan.AllowBurstWindow("p7", 143_550, 151_550);
        plan.AllowBurstWindow("p7", 204_086, 219_086);
        plan.AllowBurstWindow("p7", 263_550, 271_550);

        plan.OnMechanic("p7_28065_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.D1)
            .Note("[D1] P7 三剑一体（Physical/TankBuster/Medium）· 牵制 · 错峰牵制(物理)", "[D1] P7 Trinity (Physical TankBuster / Medium) - Feint - staggered Feint (Physical)")
            .UseCommand("mit.party.feint")
            .RetryUntilWindowEnd()
            .Confirm("feint", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p7_28065_9", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.D2)
            .Note("[D2] P7 三剑一体（Physical/TankBuster/High）· 牵制 · 错峰牵制(物理)", "[D2] P7 Trinity (Physical TankBuster / High) - Feint - staggered Feint (Physical)")
            .UseCommand("mit.party.feint")
            .RetryUntilWindowEnd()
            .Confirm("feint", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p7_28058_2", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.D1)
            .Note("[D1] P7 十亿核爆剑（Magical/Raidwide/Lethal）· 心眼/天眼通", "[D1] P7 Gigaflare's Edge (Magical Raidwide / Lethal) - Tengentsu")
            .Run(TryTengentsu);
    }

    private static void TryTengentsu(in CombatFrame frame, ITimelineJobContext ctx)
    {
        if (FrameQuery.ActionReady(in frame, TengentsuKey))
            ctx.InvokeCommand("mit.self.tengentsu");
    }
}
