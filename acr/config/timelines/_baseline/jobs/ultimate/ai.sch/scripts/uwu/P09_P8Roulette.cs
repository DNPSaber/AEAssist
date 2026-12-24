using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Uwu.Scholar;

public sealed class P09_P8RouletteScript : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p8-wind", "p8-fire", "p8-earth");

        plan.DeclareFlag("rouletteMitUsed", false);

        plan.AllowBurstWindow("p8-wind", 0, 1782);
        plan.AllowBurstWindow("p8-fire", 0, 1782);
        plan.AllowBurstWindow("p8-earth", 0, 1782);

        plan.OnMechanic("p8-wind", "p8-wind_11130_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P8 乱序风神·引爆吸附式炸弹（首轮开疾风怒涛之计）", "P8 Viscous Aetheroplasm (Magical Raidwide / Medium) - First P8 Primal Roulette: Expedient")
            .Run(UseExpedientOnFirstRoulettePrimal);

        plan.OnMechanic("p8-wind", "p8-wind_11093_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P8 乱序风神·大气爆发（致命全屏AOE交野战治疗阵）", "P8 Aerial Blast (Magical Raidwide / Lethal) - Sacred Soil (party 10% mitigation & regen)")
            .UseCommand("mit.party.sacred_soil")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p8-fire", "p8-fire_11130_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P8 乱序火神·引爆吸附式炸弹（首轮开疾风怒涛之计）", "P8 Viscous Aetheroplasm (Magical Raidwide / Medium) - First P8 Primal Roulette: Expedient")
            .Run(UseExpedientOnFirstRoulettePrimal);

        plan.OnMechanic("p8-fire", "p8-fire_11102_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P8 乱序火神·地狱之火炎（致命AOE召唤炽天铺慰藉盾）", "P8 Hellfire (Magical Raidwide / Lethal) - Summon Seraph (party Consolation shields)")
            .UseCommand("mit.party.seraph")
            .RetryUntilWindowEnd()
            .Confirm("summon-seraph", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p8-earth", "p8-earth_11130_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P8 乱序土神·引爆吸附式炸弹（首轮开疾风怒涛之计）", "P8 Viscous Aetheroplasm (Magical Raidwide / Medium) - First P8 Primal Roulette: Expedient")
            .Run(UseExpedientOnFirstRoulettePrimal);
    }

    private static void UseExpedientOnFirstRoulettePrimal(in CombatFrame frame, ITimelineJobContext ctx)
    {
        if (ctx.GetFlag("rouletteMitUsed"))
            return;

        ctx.SetFlag("rouletteMitUsed", true);
        ctx.InvokeCommand("mit.party.expedient");
        ctx.LogInfo("P8 Primal Roulette (round 1): using Expedient");
    }
}
