using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.M12S.Ninja;

public sealed class P03_P3Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p3");

        plan.AllowBurstWindow("p3", 34849, 49849);
        plan.AllowBurstWindow("p3", 94849, 102849);
        plan.AllowBurstWindow("p3", 154849, 169849);
        plan.AllowBurstWindow("p3", 214849, 222849);
        plan.AllowBurstWindow("p3", 274849, 289849);
        plan.AllowBurstWindow("p3", 334849, 342849);
        plan.AllowBurstWindow("p3", 394849, 409849);
        plan.AllowBurstWindow("p3", 454849, 462849);
        plan.AllowBurstWindow("p3", 514849, 529849);
        plan.AllowBurstWindow("p3", 574849, 582849);
        plan.AllowBurstWindow("p3", 634849, 649849);
        plan.AllowBurstWindow("p3", 694849, 700849);



        plan.OnMechanic("p3_46312_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("重猛击 (全场AOE · 魔法/高伤) — 残影自保", "P3 Heavy Slam (Magical Raidwide / High) - Shade Shift (personal shield) [2 hits]")
            .UseCommand("mit.self.shade_shift")
            .RetryUntilWindowEnd()
            .Confirm("shade-shift", timeoutMs: 4000, phaseBound: true);


        plan.OnMechanic("p3_46345_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("境中奇梦 (全场AOE · 魔法/致命) — 残影自保", "P3 Idyllic Dream (Magical Raidwide / Lethal) - Shade Shift (personal shield)")
            .UseCommand("mit.self.shade_shift")
            .RetryUntilWindowEnd()
            .Confirm("shade-shift", timeoutMs: 4000, phaseBound: true);


        plan.OnMechanic("p3_46345_2", TimelineAnchor.Impact, leadMs: 17500, windowMs: 2000)
            .Note("境中奇梦 (全场AOE · 魔法/致命) — 提前残影自保", "P3 Idyllic Dream (Magical Raidwide / Lethal) - Shade Shift (personal shield)")
            .UseCommand("mit.self.shade_shift")
            .RetryUntilWindowEnd()
            .Confirm("shade-shift", timeoutMs: 4000, phaseBound: true);

    }
}
