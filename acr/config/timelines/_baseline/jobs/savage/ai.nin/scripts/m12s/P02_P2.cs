using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.M12S.Ninja;

public sealed class P02_P2Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p2");

        plan.AllowBurstWindow("p2", 34849, 49849);
        plan.AllowBurstWindow("p2", 94849, 102849);
        plan.AllowBurstWindow("p2", 154849, 169849);

        plan.OnMechanic("p2_46295_1", TimelineAnchor.Impact, leadMs: 4000, windowMs: 2000)
            .Note("补天之手 (全场AOE · 魔法/致命) — 残影自保", "P2 The Fixer (Magical Raidwide / Lethal) - Shade Shift (personal shield)")
            .UseCommand("mit.self.shade_shift")
            .RetryUntilWindowEnd()
            .Confirm("shade-shift", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p2_44489_2", TimelineAnchor.Impact, leadMs: 13000, windowMs: 2000)
            .Note("喋血 (全场AOE · 魔法/致命) — 提前残影自保", "P2 Slaughtershed (Magical Raidwide / Lethal) - Shade Shift (personal shield)")
            .UseCommand("mit.self.shade_shift")
            .RetryUntilWindowEnd()
            .Confirm("shade-shift", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p2_47559_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("追猎重击 (击退 · 物理/中伤) — 亲疏自行防击退", "P2 Raptor Knuckles (Physical Knockback / Medium) - Arm's Length (knockback immunity)")
            .UseCommand("util.anti_kb");
    }
}
