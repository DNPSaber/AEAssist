using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Uwu.Bard;

public sealed class P7_P9_UltimaFinaleScript : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p7", "p8-wind", "p8-fire", "p8-earth", "p9-enrage");

        plan.AtPhaseTime("p7", 7_456, windowMs: 2000) .Note("P7 三运上天不可选中，暂缓爆发至落地", "P7 Suppression untargetable — hold burst until boss lands") .HoldBurst(maxDurationMs: 40_272, phaseBound: true);

        plan.AllowBurstWindow("p7", 74_000, 86_000);

        plan.OnMechanic("p7", "p7_11145_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.D3)
            .Note("[D3] 以太炸弹 · 行吟", "[D3] Aetheroplasm - mit.party.troubadour")
            .UseCommand("mit.party.troubadour")
            .RetryUntilWindowEnd()
            .Confirm("troubadour", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p7", "p7_11147_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.D3)
            .Note("[D3] 究极 · 大地神", "[D3] Ultima - mit.party.natures_minne")
            .UseCommand("mit.party.natures_minne")
            .RetryUntilWindowEnd()
            .Confirm("natures-minne", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p7", "p7_11144_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.D3)
            .Note("[D3] 以太波动 · 亲疏自行防击退", "[D3] Aetheric Boom - Arm's Length (anti-KB)")
            .UseCommand("util.anti_kb")
            .Confirm("arms-length", timeoutMs: 4000, phaseBound: true);
    }
}
