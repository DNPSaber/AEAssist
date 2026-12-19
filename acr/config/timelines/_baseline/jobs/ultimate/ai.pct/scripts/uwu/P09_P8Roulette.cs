using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Uwu.Pictomancer;

public sealed class P09_P8RouletteScript : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p8-wind", "p8-fire", "p8-earth");

        plan.DeclareFlag("rouletteGrassaUsed", false);

        plan.AllowBurstWindow("p8-wind", 0, 6782);
        plan.AllowBurstWindow("p8-fire", 0, 6782);
        plan.AllowBurstWindow("p8-earth", 0, 6782);

        plan.OnMechanic("p8-wind", "p8-wind_11093_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P8 乱序风神·大气爆发（首轮交坦培拉扩散团盾）", "P8 Aerial Blast (Magical Raidwide / Lethal) - First P8 Primal Roulette: Tempera Grassa")
            .Run(UseGrassaOnFirstRoulettePrimal);

        plan.OnMechanic("p8-fire", "p8-fire_11102_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P8 乱序火神·地狱之火炎（首轮交坦培拉扩散团盾）", "P8 Hellfire (Magical Raidwide / Lethal) - First P8 Primal Roulette: Tempera Grassa")
            .Run(UseGrassaOnFirstRoulettePrimal);

        plan.OnMechanic("p8-earth", "p8-earth_11152_1", TimelineAnchor.Start, leadMs: 3000, windowMs: 2000)
            .Note("P8 乱序土神·大地之怒（首轮交坦培拉扩散团盾）", "P8 Earthen Fury (Magical Raidwide / Low) - First P8 Primal Roulette: Tempera Grassa")
            .Run(UseGrassaOnFirstRoulettePrimal);
    }

    private static void UseGrassaOnFirstRoulettePrimal(in CombatFrame frame, ITimelineJobContext ctx)
    {
        if (ctx.GetFlag("rouletteGrassaUsed"))
            return;

        ctx.SetFlag("rouletteGrassaUsed", true);
        ctx.InvokeCommand("mit.party.tempera_grassa");
        ctx.LogInfo("P8 Primal Roulette (round 1): using Tempera Grassa");
    }
}
