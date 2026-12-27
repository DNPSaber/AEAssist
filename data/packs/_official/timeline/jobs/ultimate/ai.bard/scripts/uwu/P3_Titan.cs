using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Uwu.Bard;

public sealed class P3_TitanScript : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p3", "earth-end");

        plan.AllowBurstWindow("p3", 44_500, 64_500);

        plan.OnMechanic("p3", "p3_11288_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.D3)
            .Note("[D3] 怒震 · 行吟", "[D3] Tumult - mit.party.troubadour")
            .UseCommand("mit.party.troubadour")
            .RetryUntilWindowEnd()
            .Confirm("troubadour", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3", "p3_11152_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.D3)
            .Note("[D3] 大地之怒 · 大地神", "[D3] Earthen Fury - mit.party.natures_minne")
            .UseCommand("mit.party.natures_minne")
            .RetryUntilWindowEnd()
            .Confirm("natures-minne", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3", "p3_11288_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.D3)
            .Note("[D3] 怒震 · 队伍半血补抬血", "[D3] Tumult - Conditional party heal boost if injured")
            .Run(MitigateLateTumultIfInjured);
    }

    private static void MitigateLateTumultIfInjured(in CombatFrame frame, ITimelineJobContext ctx)
    {
        var injured = frame.CountInjuredParty(0.80, out var hpSpread);
        if (injured >= 2 || hpSpread >= 0.25)
        {
            ctx.InvokeCommand("mit.party.natures_minne");
            ctx.LogInfo("P3 late Tumult: multiple party members injured, using Nature's Minne");
        }
    }
}
