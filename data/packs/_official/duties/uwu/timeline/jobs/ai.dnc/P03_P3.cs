using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Uwu.Dancer;

public sealed class P03_P3Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p3");

        plan.HoldBurstWindow("p3", 31699, 44024);
        plan.AllowBurstWindow("p3", 44024, 64024);
        plan.AllowBurstWindow("p3", 70830, 78830);
        plan.AllowBurstWindow("p3", 130830, 138492);

        plan.OnMechanic("p3", "p3_11288_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.D3)
            .Note("[D3] 怒震 · 防守之桑巴", "[D3] Tumult - mit.party.shield_samba")
            .UseCommand("mit.party.shield_samba")
            .RetryUntilWindowEnd()
            .Confirm("shield-samba", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3", "p3_11152_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.D3)
            .Note("[D3] 大地之怒 · 即兴表演 (Lv80+)", "[D3] Earthen Fury - mit.party.improvisation (Lv80+)")
            .UseCommand("mit.party.improvisation")
            .RetryUntilWindowEnd()
            .Confirm("improvisation", timeoutMs: 4000, phaseBound: true);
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
            ctx.InvokeCommand("mit.party.curing_waltz");
            ctx.LogInfo("P3 late Tumult: multiple party members injured, using Curing Waltz");
        }
    }
}
