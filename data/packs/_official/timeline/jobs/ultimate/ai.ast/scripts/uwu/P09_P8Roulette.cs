using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Uwu.Astrologian;

public sealed class P09_P8RouletteScript : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p8-wind", "p8-fire", "p8-earth");

        plan.DeclareFlag("rouletteMitUsed", false);

        plan.AllowBurstWindow("p8-wind", 0, 6782);
        plan.AllowBurstWindow("p8-fire", 0, 6782);
        plan.AllowBurstWindow("p8-earth", 0, 6782);

        plan.OnMechanic("p8-wind", "p8-wind_11093_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] 大气爆发 · 命运之轮", "[H1] Aerial Blast - Collective Unconscious")
            .UseCommand("mit.party.collective_unconscious")
            .RetryUntilWindowEnd()
            .Confirm("collective-unconscious", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p8-wind", "p8-wind_11093_1", TimelineAnchor.Impact, leadMs: 4000, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] 大气爆发 · 首轮大宇宙 (Lv90+)", "[H1] Aerial Blast - First P8 Roulette: Macrocosmos (Lv90+)")
            .Run(UseMacrocosmosOnFirstRoulettePrimal);
        plan.OnMechanic("p8-wind", "p8-wind_11093_1", TimelineAnchor.Impact, leadMs: 4000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] 大气爆发 · 首轮大宇宙 (Lv90+)", "[H2] Aerial Blast - First P8 Roulette: Macrocosmos (Lv90+)")
            .Run(UseMacrocosmosOnFirstRoulettePrimal);
        plan.OnMechanic("p8-fire", "p8-fire_11102_1", TimelineAnchor.Impact, leadMs: 4000, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] 地狱之火炎 · 首轮大宇宙 (Lv90+)", "[H1] Hellfire - First P8 Roulette: Macrocosmos (Lv90+)")
            .Run(UseMacrocosmosOnFirstRoulettePrimal);
        plan.OnMechanic("p8-fire", "p8-fire_11102_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] 地狱之火炎 · 命运之轮", "[H2] Hellfire - Collective Unconscious")
            .UseCommand("mit.party.collective_unconscious")
            .RetryUntilWindowEnd()
            .Confirm("collective-unconscious", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p8-fire", "p8-fire_11102_1", TimelineAnchor.Impact, leadMs: 4000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] 地狱之火炎 · 首轮大宇宙 (Lv90+)", "[H2] Hellfire - First P8 Roulette: Macrocosmos (Lv90+)")
            .Run(UseMacrocosmosOnFirstRoulettePrimal);
        plan.OnMechanic("p8-earth", "p8-earth_11152_1", TimelineAnchor.Start, leadMs: 4000, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] 大地之怒 · 首轮大宇宙 (Lv90+)", "[H1] Earthen Fury - First P8 Roulette: Macrocosmos (Lv90+)")
            .Run(UseMacrocosmosOnFirstRoulettePrimal);
        plan.OnMechanic("p8-earth", "p8-earth_11152_1", TimelineAnchor.Start, leadMs: 4000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] 大地之怒 · 首轮大宇宙 (Lv90+)", "[H2] Earthen Fury - First P8 Roulette: Macrocosmos (Lv90+)")
            .Run(UseMacrocosmosOnFirstRoulettePrimal);
    }

    private static void UseMacrocosmosOnFirstRoulettePrimal(in CombatFrame frame, ITimelineJobContext ctx)
    {
        if (ctx.GetFlag("rouletteMitUsed"))
            return;

        ctx.SetFlag("rouletteMitUsed", true);
        ctx.InvokeCommand("mit.party.macrocosmos");
        ctx.LogInfo("P8 Primal Roulette (round 1): using Macrocosmos");
    }
}
