using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Top.Samurai;

public sealed class P02_P2Script : ITimelineJobScript
{
    private static readonly ActionCatalogKey TengentsuKey = new("third-eye");

    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p2");

        plan.HoldBurstWindow("p2", 0, 3_384);
        plan.AllowBurstWindow("p2", 3_384, 18_384);
        plan.AllowBurstWindow("p2", 123_384, 138_384);

        plan.OnMechanic("p2_31528_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.D1)
            .Note("[D1] P2 盾连击S（Physical/TankBuster/Low） · 牵制(物理) · 错峰牵制", "[D1] P2 Beyond Defense (Physical TankBuster / Low) - Feint (Physical) - staggered Feint")
            .UseCommand("mit.party.feint")
            .RetryUntilWindowEnd()
            .Confirm("feint", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p2_31538_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.D1)
            .Note("[D1] P2 欧米茄陨石流星（Magical/MultiHit/Lethal） · 心眼(Lv90)", "[D1] P2 Optimized Meteor (Magical MultiHit / Lethal) - Third Eye (Lv90)")
            .Poll(TryTengentsu);

        plan.OnMechanic("p2_31538_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.D2)
            .Note("[D2] P2 欧米茄陨石流星（Magical/MultiHit/Lethal） · 心眼(Lv90)", "[D2] P2 Optimized Meteor (Magical MultiHit / Lethal) - Third Eye (Lv90)")
            .Poll(TryTengentsu);
    }

    private static bool TryTengentsu(in CombatFrame frame, ITimelineJobContext ctx)
    {
        if (FrameQuery.ActionOffCooldown(in frame, TengentsuKey) != true)
            return false;
        ctx.InvokeCommand("mit.self.tengentsu");
        return true;
    }
}
