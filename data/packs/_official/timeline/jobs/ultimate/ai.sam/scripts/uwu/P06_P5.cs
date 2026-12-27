using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Uwu.Samurai;

public sealed class P06_P5Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p5");

        plan.AllowBurstWindow("p5", 82_235, 97_235);

        plan.OnMechanic("p5_11092_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("[D1/D2] 寒风之啸 · 天眼通/心眼（就绪兜底, AOE自保）(Lv82+)", "[D1/D2] Mistral Shriek - Tengentsu fallback if ready (AoE only, Lv82+)")
            .Run(TryTengentsuFallback);
    }

    private static void TryTengentsuFallback(in CombatFrame frame, ITimelineJobContext ctx)
    {
        ctx.InvokeCommand("mit.self.tengentsu");
    }
}
