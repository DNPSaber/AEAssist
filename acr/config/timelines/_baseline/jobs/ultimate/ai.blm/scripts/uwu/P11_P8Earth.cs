using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Uwu.BlackMage;

public sealed class P11_P8EarthScript : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p8-earth");

        plan.AllowBurstWindow("p8-earth", 0, 6782);

        plan.OnMechanic("p8-earth", "p8-earth_11152_1", TimelineAnchor.Start, leadMs: 3000, windowMs: 2000)
            .Note("P8 乱序土神·大地之怒（首轮交魔罩自保）", "P8 Earthen Fury (Magical Raidwide / Low) - First P8 Primal Roulette: Manaward")
            .Run(UseManawardOnFirstRoulettePrimal);
    }

    private static void UseManawardOnFirstRoulettePrimal(in CombatFrame frame, ITimelineJobContext ctx)
    {
        if (ctx.GetFlag("rouletteMitUsed"))
            return;

        ctx.SetFlag("rouletteMitUsed", true);
        ctx.InvokeCommand("mit.self.manaward");
        ctx.LogInfo("P8 Primal Roulette (round 1): using Manaward");
    }
}
