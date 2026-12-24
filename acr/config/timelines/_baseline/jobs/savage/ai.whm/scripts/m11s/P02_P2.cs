using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.M11S.WhiteMage;

public sealed class P02_P2Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p2");

        plan.AllowBurstWindow("p2", 48497, 63497);

        plan.OnMechanic("p2_46086_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("天顶的主宰 (全场AOE/物理·致命) · 若礼仪之铃就绪则离体群抬保命", "P2 Crown of Arcadia (Physical Raidwide / Lethal) - Liturgy of the Bell fallback if ready")
            .Run(TryCastLiturgy);
        plan.OnMechanic("p2_46116_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("霸王飓风/统治的战舞 (多段+全场AOE/高伤) · 全大赦 10% 减伤并联动群疗", "P2 Eye of the Hurricane (Magical Multi-Hit / High) - Plenary Indulgence (party AoE heal boost) [4 hits]")
            .UseCommand("mit.party.plenary")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p2_46107_3", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("重打击 (全场AOE/物理·高伤) · 全大赦 10% 减伤并联动群疗", "P2 Heavy Weight (Physical Raidwide / High) - Plenary Indulgence (party AoE heal boost)")
            .UseCommand("mit.party.plenary")
            .RetryUntilWindowEnd();
    }

    private static void TryCastLiturgy(in CombatFrame frame, ITimelineJobContext ctx)
    {
        ctx.InvokeCommand("mit.party.liturgy");
    }
}
