using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Uwu.Summoner;

public sealed class P09_P8RouletteScript : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p8-wind", "p8-fire", "p8-earth");

        plan.DeclareFlag("rouletteMitUsed", false);

        plan.AllowBurstWindow("p8-wind", 0, 4782);
        plan.AllowBurstWindow("p8-fire", 0, 4782);
        plan.AllowBurstWindow("p8-earth", 0, 4782);

        plan.OnMechanic("p8-wind_11093_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P8 乱序风神·大气爆发（首轮交守护之光）", "P8 Aerial Blast (Magical Raidwide / Lethal) - First P8 Primal Roulette: Radiant Aegis")
            .Run(UseAegisOnFirstRoulettePrimal);

        plan.OnMechanic("p8-fire_11102_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P8 乱序火神·地狱之火炎（首轮交守护之光）", "P8 Hellfire (Magical Raidwide / Lethal) - First P8 Primal Roulette: Radiant Aegis")
            .Run(UseAegisOnFirstRoulettePrimal);

        plan.OnMechanic("p8-earth_11152_1", TimelineAnchor.Start, leadMs: 2500, windowMs: 2000)
            .Note("P8 乱序土神·大地之怒（首轮交守护之光）", "P8 Earthen Fury (Magical Raidwide / Low) - First P8 Primal Roulette: Radiant Aegis")
            .Run(UseAegisOnFirstRoulettePrimal);
    }

    private static void UseAegisOnFirstRoulettePrimal(in CombatFrame frame, ITimelineJobContext ctx)
    {
        if (ctx.GetFlag("rouletteMitUsed"))
            return;

        ctx.SetFlag("rouletteMitUsed", true);
        ctx.InvokeCommand("mit.self.radiant_aegis");
        ctx.LogInfo("P8 Primal Roulette (round 1): using Radiant Aegis");
    }
}
