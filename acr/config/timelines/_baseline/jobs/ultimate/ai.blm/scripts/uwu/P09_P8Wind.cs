using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Uwu.BlackMage;

public sealed class P09_P8WindScript : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p8-wind");

        plan.DeclareFlag("rouletteMitUsed", false);

        plan.AllowBurstWindow("p8-wind", 0, 6782);

        plan.OnMechanic("p8-wind_11093_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.D4)
            .Note("[D4] 大气爆发 · 首轮昏乱（魔法）", "[D4] Aerial Blast - First P8 Roulette: Addle (Magical)")
            .Run(UseAddleOnFirstRoulettePrimal);
    }

    private static void UseAddleOnFirstRoulettePrimal(in CombatFrame frame, ITimelineJobContext ctx)
    {
        if (ctx.GetFlag("rouletteMitUsed"))
            return;

        ctx.SetFlag("rouletteMitUsed", true);
        ctx.InvokeCommand("mit.party.addle");
        ctx.LogInfo("P8 Primal Roulette (round 1): using Addle");
    }
}
