using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.M9S.Ninja;

public sealed class P01_P1Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p1");

        plan.AllowBurstWindow("p1", 5000, 20000);

        plan.OnMechanic("p1", "p1_45956_1", TimelineAnchor.Impact, leadMs: 7500, windowMs: 2000)
            .ForPositions(PartyPosition.D1)
            .Note("[D1] 魅亡之音 (魔法全屏/高伤) · 残影个人护盾", "[D1] P1 Killer Voice (Magical Raidwide/High) - Shade Shift")
            .UseCommand("mit.self.shade_shift")
            .RetryUntilWindowEnd()
            .Confirm("shade-shift", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1", "p1_45956_1", TimelineAnchor.Impact, leadMs: 7500, windowMs: 2000)
            .ForPositions(PartyPosition.D2)
            .Note("[D2] 魅亡之音 (魔法全屏/高伤) · 残影个人护盾", "[D2] P1 Killer Voice (Magical Raidwide/High) - Shade Shift")
            .UseCommand("mit.self.shade_shift")
            .RetryUntilWindowEnd()
            .Confirm("shade-shift", timeoutMs: 4000, phaseBound: true);
    }
}
