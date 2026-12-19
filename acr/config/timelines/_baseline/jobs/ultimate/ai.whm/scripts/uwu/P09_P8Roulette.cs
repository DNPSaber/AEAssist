using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Uwu.WhiteMage;

public sealed class P09_P8RouletteScript : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p8-wind", "p8-fire", "p8-earth");

        plan.DeclareFlag("rouletteMitUsed", false);

        plan.AllowBurstWindow("p8-wind", 0, 1782);
        plan.AllowBurstWindow("p8-fire", 0, 1782);
        plan.AllowBurstWindow("p8-earth", 0, 1782);

        plan.OnMechanic("p8-wind", "p8-wind_11093_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P8 乱序风神·大气爆发（首轮交全大赦）", "P8 Aerial Blast (Magical Raidwide / Lethal) - First P8 Primal Roulette: Plenary Indulgence")
            .Run(UsePlenaryOnFirstRoulettePrimal);

        plan.OnMechanic("p8-fire", "p8-fire_11102_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P8 乱序火神·地狱之火炎（首轮交全大赦）", "P8 Hellfire (Magical Raidwide / Lethal) - First P8 Primal Roulette: Plenary Indulgence")
            .Run(UsePlenaryOnFirstRoulettePrimal);

        plan.OnMechanic("p8-earth", "p8-earth_11152_1", TimelineAnchor.Start, leadMs: 2500, windowMs: 2000)
            .Note("P8 乱序土神·大地之怒（首轮交全大赦）", "P8 Earthen Fury (Magical Raidwide / Low) - First P8 Primal Roulette: Plenary Indulgence")
            .Run(UsePlenaryOnFirstRoulettePrimal);
    }

    private static void UsePlenaryOnFirstRoulettePrimal(in CombatFrame frame, ITimelineJobContext ctx)
    {
        if (ctx.GetFlag("rouletteMitUsed"))
            return;

        ctx.SetFlag("rouletteMitUsed", true);
        ctx.InvokeCommand("mit.party.plenary");
        ctx.LogInfo("P8 Primal Roulette (round 1): using Plenary Indulgence");
    }
}
