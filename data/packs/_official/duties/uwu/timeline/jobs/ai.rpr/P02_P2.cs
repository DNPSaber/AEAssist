using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Uwu.Reaper;

public sealed class P02_P2Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p2", "fire-end");

        plan.HoldBurstWindow("p2", 0, 13_525);
        plan.AllowBurstWindow("p2", 13_525, 33_525);
        plan.AllowBurstWindow("p2", 52_656, 60_656);

        plan.OnMechanic("p2_11102_2", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("[D1/D2] 地狱之火炎 · 神秘纹（就绪兜底, AOE自保）", "[D1/D2] Hellfire - Arcane Crest fallback if ready (AoE only)")
            .Run(TryArcaneCrestFallback);
        plan.OnMechanic("p2_11095_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("[D1/D2] 火神爆裂 · 亲疏自行防击退", "[D1/D2] Vulcan Burst - Arm's Length (anti-KB)")
            .UseCommand("util.anti_kb")
            .Confirm("arms-length", timeoutMs: 4000, phaseBound: true);
    }

    private static void TryArcaneCrestFallback(in CombatFrame frame, ITimelineJobContext ctx)
    {
        ctx.InvokeCommand("mit.self.arcane_crest");
    }
}
