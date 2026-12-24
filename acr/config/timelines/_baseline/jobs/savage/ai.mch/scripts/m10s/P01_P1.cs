using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.M10S.Machinist;

public sealed class P01_P1Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p1");

        plan.AllowBurstWindow("p1", 5_000, 20_000);

        plan.OnMechanic("p1_46518_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P1 炽焰冲击 — 致命物理死刑，提前 3s 武装解除降伤", "P1 Hot Impact (Physical Tankbuster / Lethal) - Dismantle (party mitigation)")
            .UseCommand("mit.party.dismantle")
            .RetryUntilWindowEnd()
            .Confirm("dismantle", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p1_46538_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P1 火浪回切 — 全团魔法高伤，提前 3s 策动减伤", "P1 Cutback Blaze (Magical Raidwide / High) - Tactician (party mitigation)")
            .UseCommand("mit.party.tactician")
            .RetryUntilWindowEnd()
            .Confirm("tactician", timeoutMs: 4000, phaseBound: true);
    }
}
