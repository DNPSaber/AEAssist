using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Uwu.Bard;

public sealed class P7_P9_UltimaFinaleScript : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p7", "p8-wind", "p8-fire", "p8-earth", "p9-enrage");

        plan.DeclareFlag("rouletteMinneUsed", false);

        plan.AtPhaseTime("p7", 7_456, windowMs: 2000)
            .Note("P7 三运上天不可选中，暂缓爆发至落地", "P7 Suppression untargetable — hold burst until boss lands")
            .HoldBurst(maxDurationMs: 40_272, phaseBound: true);

        plan.AllowBurstWindow("p7", 74_000, 86_000);

        plan.OnMechanic("p7", "p7_11147_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P7 三运究极（落地致命AOE交行吟）", "P7 Ultima (Magical Raidwide / Lethal) - Troubadour (party mitigation) [post-retarget]")
            .UseCommand("mit.party.troubadour")
            .RetryUntilWindowEnd()
            .Confirm("troubadour", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p7", "p7_11144_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P7 以太波动（击退前开亲疏自行）", "P7 Aetheric Boom (Magical Knockback / Medium) - Arm's Length (knockback immunity)")
            .UseCommand("util.anti_kb")
            .Confirm("arms-length", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p8-wind", "p8-wind_11093_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P8 乱序风神·大气爆发（首轮交大地神）", "P8 Aerial Blast (Magical Raidwide / Lethal) - First P8 Primal Roulette: Nature's Minne")
            .Run(UseMinneOnFirstRoulettePrimal);

        plan.OnMechanic("p8-fire", "p8-fire_11102_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P8 乱序火神·地狱之火炎（首轮交大地神）", "P8 Hellfire (Magical Raidwide / Lethal) - First P8 Primal Roulette: Nature's Minne")
            .Run(UseMinneOnFirstRoulettePrimal);

        plan.OnMechanic("p8-earth", "p8-earth_11152_1", TimelineAnchor.Start, leadMs: 3000, windowMs: 2000)
            .Note("P8 乱序土神·大地之怒（首轮交大地神）", "P8 Earthen Fury (Magical Raidwide / Low) - First P8 Primal Roulette: Nature's Minne")
            .Run(UseMinneOnFirstRoulettePrimal);
    }

    private static void UseMinneOnFirstRoulettePrimal(in CombatFrame frame, ITimelineJobContext ctx)
    {
        if (ctx.GetFlag("rouletteMinneUsed"))
            return;

        ctx.SetFlag("rouletteMinneUsed", true);
        ctx.InvokeCommand("mit.party.natures_minne");
        ctx.LogInfo("P8 Primal Roulette (round 1): using Nature's Minne");
    }
}
