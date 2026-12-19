using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Uwu.BlackMage;

public sealed class P10_P8FireScript : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p8-fire");

        plan.AllowBurstWindow("p8-fire", 0, 6782);

        plan.OnMechanic("p8-fire", "p8-fire_11102_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P8 乱序火神·地狱之火炎（首轮交魔罩自保）", "P8 Hellfire (Magical Raidwide / Lethal) - First P8 Primal Roulette: Manaward")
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
