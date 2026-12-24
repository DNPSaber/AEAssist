using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Uwu.Machinist;

public sealed class P06_P5Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p5");

        plan.AllowBurstWindow("p5", 82_235, 97_235);

        plan.OnMechanic("p5", "p5_11131_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P5 追踪射线（一运后致命死刑交武装解除）", "P5 Homing Lasers (Magical Tankbuster / Lethal) - Dismantle (party mitigation)")
            .UseCommand("mit.party.dismantle")
            .RetryUntilWindowEnd()
            .Confirm("dismantle", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p5", "p5_11092_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P5 寒风之啸（一运尾段致命AOE交策动）", "P5 Mistral Shriek (Magical Raidwide / Lethal) - Tactician (party mitigation) [finale]")
            .UseCommand("mit.party.tactician")
            .RetryUntilWindowEnd()
            .Confirm("tactician", timeoutMs: 4000, phaseBound: true);
    }
}
