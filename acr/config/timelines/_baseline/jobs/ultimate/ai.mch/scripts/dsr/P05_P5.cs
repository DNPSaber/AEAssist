using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Dsr.Machinist;

public sealed class P05_P5Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p5");

        plan.AllowBurstWindow("p5", 82_362, 92_170);

        plan.OnMechanic("p5_25316_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.D3)
            .Note("[D3] P5 纯洁心灵（Magical/Raidwide/Lethal）· 武装解除", "[D3] P5 Pure of Heart (Magical Raidwide / Lethal) - Dismantle")
            .UseCommand("mit.party.dismantle")
            .RetryUntilWindowEnd()
            .Confirm("dismantle", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p5_25542_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.D3)
            .Note("[D3] P5 古代爆震（Magical/Raidwide/Lethal）· 策动 · 远敏90s团减", "[D3] P5 Ancient Quaga (Magical Raidwide / Lethal) - Tactician - ranged 90s party mit")
            .UseCommand("mit.party.tactician")
            .RetryUntilWindowEnd()
            .Confirm("tactician", timeoutMs: 4000, phaseBound: true);
    }
}
