using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.M9S.Ninja;

public sealed class P03_P3Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p3");

        plan.AllowBurstWindow("p3", 37091, 45091);
        plan.AllowBurstWindow("p3", 97091, 112091);

        plan.OnMechanic("p3", "p3_45938_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.D1)
            .Note("[D1] 贪欲无厌 (魔法全屏/高伤) · 残影个人护盾", "[D1] P3 Insatiable Thirst (Magical Raidwide/High) - Shade Shift")
            .UseCommand("mit.self.shade_shift")
            .RetryUntilWindowEnd()
            .Confirm("shade-shift", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3", "p3_45938_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.D2)
            .Note("[D2] 贪欲无厌 (魔法全屏/高伤) · 残影个人护盾", "[D2] P3 Insatiable Thirst (Magical Raidwide/High) - Shade Shift")
            .UseCommand("mit.self.shade_shift")
            .RetryUntilWindowEnd()
            .Confirm("shade-shift", timeoutMs: 4000, phaseBound: true);
    }
}
