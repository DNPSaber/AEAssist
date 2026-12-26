using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Uwu.BlackMage;

public sealed class P10_P8FireScript : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p8-fire");

        plan.AllowBurstWindow("p8-fire", 0, 6782);

        plan.OnMechanic("p8-fire_11102_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.D4)
            .Note("[D4] 地狱之火炎 · 首轮昏乱（魔法）", "[D4] Hellfire - First P8 Roulette: Addle (Magical)")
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
