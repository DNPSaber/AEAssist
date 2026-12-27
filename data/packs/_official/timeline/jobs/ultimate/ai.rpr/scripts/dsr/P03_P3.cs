using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Dsr.Reaper;

public sealed class P03_P3Script : ITimelineJobScript
{
    private static readonly ActionCatalogKey ArcaneCrestKey = new("arcane-crest");

    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p3");

        plan.AllowBurstWindow("p3", 49_682, 57_682);
        plan.HoldBurstWindow("p3", 64_618, 84_311);

        plan.OnMechanic("p3_26815_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.D2)
            .Note("[D2] P3 耀星（Magical/MultiHit/High）· 神秘纹", "[D2] P3 Flare Star (Magical MultiHit / High) - Arcane Crest")
            .Run(TryArcaneCrest);

        plan.OnMechanic("p3_26820_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.D1)
            .Note("[D1] P3 幻象冲（Physical/TankBuster/High）· 牵制 · 错峰牵制(物理)", "[D1] P3 Mirage Dive (Physical TankBuster / High) - Feint - staggered Feint (Physical)")
            .UseCommand("mit.party.feint")
            .RetryUntilWindowEnd()
            .Confirm("feint", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p3_26820_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.D2)
            .Note("[D2] P3 幻象冲（Physical/TankBuster/High）· 牵制 · 错峰牵制(物理)", "[D2] P3 Mirage Dive (Physical TankBuster / High) - Feint - staggered Feint (Physical)")
            .UseCommand("mit.party.feint")
            .RetryUntilWindowEnd()
            .Confirm("feint", timeoutMs: 4000, phaseBound: true);
    }

    private static void TryArcaneCrest(in CombatFrame frame, ITimelineJobContext ctx)
    {
        if (FrameQuery.ActionReady(in frame, ArcaneCrestKey))
            ctx.InvokeCommand("mit.self.arcane_crest");
    }
}
