using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Ex75.Sage;

public sealed class P02_P2Script : ITimelineJobScript
{
    private static readonly ActionCatalogKey KrasisKey = new("krasis");

    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p2");

        plan.AllowBurstWindow("p2", 75395, 82270);

        plan.OnMechanic("p2_50023_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("恶魔之瞳（TankBuster/Low）：使用白牛清汁单减与回血", "P2 Demon Eye (Magical Tankbuster / Low) - Taurochole (single-target heal & 10% mitigation)")
            .UseCommand("mit.ally.taurochole")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p2_49982_1", TimelineAnchor.Impact, leadMs: 3500, windowMs: 1500)
            .Note("虚无大冲击 (Knockback/Medium) · 沉稳咏唱防击退", "P2 Looming Emptiness (Magical Knockback / Medium) - Surecast (knockback immunity)")
            .UseCommand("util.anti_kb");
    }

    private static void InvokeKrasisIfReady(in CombatFrame frame, ITimelineJobContext ctx)
    {
        if (FrameQuery.ActionReadyForExplicitTarget(in frame, KrasisKey))
            ctx.InvokeCommand("mit.ally.krasis");
    }
}
