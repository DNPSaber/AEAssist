using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Ucob.Machinist;

public sealed class P07_P5Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p5");

        plan.AllowBurstWindow("p5", 90_776, 105_776);
        plan.AllowBurstWindow("p5", 210_776, 225_776);

        plan.OnMechanic("p5", "p5_9964_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.D3)
            .Note("[D3] P5 无尽顿悟（Magical/Raidwide/Lethal）· 策动团减（Lv56）", "[D3] P5 Morn Afah (Magical Raidwide / Lethal) - Tactician (party mit, Lv56)")
            .UseCommand("mit.party.tactician")
            .RetryUntilWindowEnd()
            .Confirm("tactician", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p5", "p5_9964_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.D3)
            .Note("[D3] P5 无尽顿悟 · 武装解除（Lv62）", "[D3] P5 Morn Afah - Dismantle (Lv62)")
            .UseCommand("mit.party.dismantle")
            .RetryUntilWindowEnd()
            .Confirm("dismantle", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p5", "p5_9964_4", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.D3)
            .Note("[D3] P5 无尽顿悟 · 武装解除（Lv62）", "[D3] P5 Morn Afah - Dismantle (Lv62)")
            .UseCommand("mit.party.dismantle")
            .RetryUntilWindowEnd()
            .Confirm("dismantle", timeoutMs: 4000, phaseBound: true);
    }
}
