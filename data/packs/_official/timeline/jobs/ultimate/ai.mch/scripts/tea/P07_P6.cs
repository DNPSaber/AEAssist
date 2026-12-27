using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Tea.Machinist;

public sealed class P07_P6Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p6");

        plan.HoldBurstWindow("p6", 6_670, 77_913);
        plan.AllowBurstWindow("p6", 77913, 81785);
        plan.AllowBurstWindow("p6", 197_913, 212_913);
        plan.AllowBurstWindow("p6", 317_913, 332_913);

        plan.OnMechanic("p6_18573_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.D3)
            .Note("[D3] P6 群体断罪（Magical/MultiHit/Low）· 策动 · 远敏90s团减", "[D3] P6 Collective Reprobation (Magical MultiHit / Low) - Tactician - ranged 90s party mit")
            .UseCommand("mit.party.tactician")
            .RetryUntilWindowEnd()
            .Confirm("tactician", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p6_18530_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.D3)
            .Note("[D3] P6 连带神判（Magical/Raidwide/High）· 策动 · 远敏90s团减", "[D3] P6 Plaint of Solidarity (Magical Raidwide / High) - Tactician - ranged 90s party mit")
            .UseCommand("mit.party.tactician")
            .RetryUntilWindowEnd()
            .Confirm("tactician", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p6_18580_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.D3)
            .Note("[D3] P6 株连（Magical/Raidwide/Lethal）· 武装解除", "[D3] P6 Irresistible Grace (Magical Raidwide / Lethal) - Dismantle")
            .UseCommand("mit.party.dismantle")
            .RetryUntilWindowEnd()
            .Confirm("dismantle", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p6_18580_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.D3)
            .Note("[D3] P6 株连（Magical/Raidwide/Lethal）· 策动 · 远敏90s团减", "[D3] P6 Irresistible Grace (Magical Raidwide / Lethal) - Tactician - ranged 90s party mit")
            .UseCommand("mit.party.tactician")
            .RetryUntilWindowEnd()
            .Confirm("tactician", timeoutMs: 4000, phaseBound: true);
    }
}
