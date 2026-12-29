using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Dmad.Machinist;

public sealed class P06_P5Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p5", "p5-end");

        plan.HoldBurstWindow("p5", 7_974, 17_605);
        plan.AllowBurstWindow("p5", 17_605, 32_605);

        plan.OnMechanic("p5_49738_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.D3)
            .Note("[D3] P5 扑腾腾究极（Magical/Raidwide/Lethal）· 武装解除", "[D3] P5 Ultima Upsurge (Magical Raidwide / Lethal) - Dismantle")
            .UseCommand("mit.party.dismantle")
            .RetryUntilWindowEnd()
            .Confirm("dismantle", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p5_49738_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.D3)
            .Note("[D3] P5 扑腾腾究极（Magical/Raidwide/Lethal）· 策动 · 90s团减", "[D3] P5 Ultima Upsurge (Magical Raidwide / Lethal) - Tactician - 90s party mit")
            .UseCommand("mit.party.tactician")
            .RetryUntilWindowEnd()
            .Confirm("tactician", timeoutMs: 4000, phaseBound: true);
    }
}
