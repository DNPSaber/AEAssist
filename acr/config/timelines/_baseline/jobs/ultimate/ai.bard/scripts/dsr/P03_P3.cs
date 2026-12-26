using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Dsr.Bard;

public sealed class P03_P3Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p3");

        plan.HoldBurstWindow("p3", 64_618, 84_311);

        plan.OnMechanic("p3_26817_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.D3)
            .Note("[D3] P3 核爆灾祸（Magical/MultiHit/High）· 大地神的抒情恋歌", "[D3] P3 Flare Nova (Magical MultiHit / High) - Nature's Minne")
            .UseCommand("mit.party.natures_minne")
            .RetryUntilWindowEnd()
            .Confirm("natures-minne", timeoutMs: 4000, phaseBound: true);
    }
}
