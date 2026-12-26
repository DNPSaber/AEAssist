using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Ucob.Bard;

public sealed class P03_P2Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p2");

        plan.AllowBurstWindow("p2", 0, 9_355);
        plan.AllowBurstWindow("p2", 109_355, 129_355);

        plan.OnMechanic("p2", "p2_9925_4", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.D3)
            .Note("[D3] P2 烈火球 · 大地神增疗（Lv66）", "[D3] P2 Fireball - Nature's Minne (Lv66)")
            .UseCommand("mit.party.natures_minne")
            .RetryUntilWindowEnd()
            .Confirm("natures-minne", timeoutMs: 4000, phaseBound: true);
    }
}
