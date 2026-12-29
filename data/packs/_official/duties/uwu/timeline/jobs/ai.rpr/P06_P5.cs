using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Uwu.Reaper;

public sealed class P06_P5Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p5");

        plan.AllowBurstWindow("p5", 82_235, 99_023);

        plan.OnMechanic("p5_11092_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("[D1/D2] 寒风之啸 · 神秘纹（就绪兜底, AOE自保）", "[D1/D2] Mistral Shriek - Arcane Crest fallback if ready (AoE only)")
            .Run(TryArcaneCrestFallback);
    }

    private static void TryArcaneCrestFallback(in CombatFrame frame, ITimelineJobContext ctx)
    {
        ctx.InvokeCommand("mit.self.arcane_crest");
    }
}
