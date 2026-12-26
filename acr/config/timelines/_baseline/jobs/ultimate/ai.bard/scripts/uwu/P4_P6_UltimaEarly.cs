using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Uwu.Bard;

public sealed class P4_P6_UltimaEarlyScript : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p4", "p5", "p6");

        plan.AtPhaseTime("p4", 33_357, windowMs: 2000) .Note("P4 究极转场不可选中，暂缓爆发至一运开场", "P4 Ultima intermission untargetable — hold burst for P5 Predation opener") .HoldBurst(maxDurationMs: 49_841, phaseBound: true);

        plan.AllowBurstWindow("p5", 74_000, 94_000);
        plan.AllowBurstWindow("p6", 38_000, 44_000);

        plan.OnMechanic("p4", "p4_11147_1", TimelineAnchor.Impact, leadMs: 11000, windowMs: 2000)
            .ForPositions(PartyPosition.D3)
            .Note("[D3] 究极 · 行吟", "[D3] Ultima - mit.party.troubadour")
            .UseCommand("mit.party.troubadour")
            .RetryUntilWindowEnd()
            .Confirm("troubadour", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p5", "p5_11092_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.D3)
            .Note("[D3] 寒风之啸 · 行吟", "[D3] Mistral Shriek - mit.party.troubadour")
            .UseCommand("mit.party.troubadour")
            .RetryUntilWindowEnd()
            .Confirm("troubadour", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p5", "p5_11143_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.D3)
            .Note("[D3] 魔导核爆 · 大地神", "[D3] Tank Purge - mit.party.natures_minne")
            .UseCommand("mit.party.natures_minne")
            .RetryUntilWindowEnd()
            .Confirm("natures-minne", timeoutMs: 4000, phaseBound: true);
    }
}
