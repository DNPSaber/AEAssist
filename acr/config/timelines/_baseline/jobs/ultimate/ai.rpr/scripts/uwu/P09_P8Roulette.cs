using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Uwu.Reaper;

public sealed class P09_P8RouletteScript : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p8-wind", "p8-fire", "p8-earth");

        plan.DeclareFlag("rouletteCrestUsed", false);

        plan.AllowBurstWindow("p8-wind", 0, 6_782);
        plan.AllowBurstWindow("p8-fire", 0, 6_782);
        plan.AllowBurstWindow("p8-earth", 0, 6_782);

        plan.OnMechanic("p8-wind", "p8-wind_11093_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P8 乱序风神·大气爆发（首轮交神秘纹）", "P8 Aerial Blast (Magical Raidwide / Lethal) - First P8 Primal Roulette: Arcane Crest")
            .Run(UseCrestOnFirstRoulettePrimal);

        plan.OnMechanic("p8-fire", "p8-fire_11102_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P8 乱序火神·地狱之火炎（首轮交神秘纹）", "P8 Hellfire (Magical Raidwide / Lethal) - First P8 Primal Roulette: Arcane Crest")
            .Run(UseCrestOnFirstRoulettePrimal);

        plan.OnMechanic("p8-earth", "p8-earth_11152_1", TimelineAnchor.Start, leadMs: 2000, windowMs: 2000)
            .Note("P8 乱序土神·大地之怒（首轮交神秘纹）", "P8 Earthen Fury (Magical Raidwide / Low) - First P8 Primal Roulette: Arcane Crest")
            .Run(UseCrestOnFirstRoulettePrimal);
    }

    private static void UseCrestOnFirstRoulettePrimal(in CombatFrame frame, ITimelineJobContext ctx)
    {
        if (ctx.GetFlag("rouletteCrestUsed"))
            return;

        ctx.SetFlag("rouletteCrestUsed", true);
        ctx.InvokeCommand("mit.self.arcane_crest");
        ctx.LogInfo("P8 Primal Roulette (round 1): using Arcane Crest");
    }
}
