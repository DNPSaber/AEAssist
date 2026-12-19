using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.M9S.Scholar;

public sealed class P02_P2Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p2");

        plan.AllowBurstWindow("p2", 60866, 75866);

        plan.OnMechanic("p2_47048_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("棺材匠后平A (单体魔法) - 豆子就绪时挂深谋远虑之策", "P2 Attack (Magical Tankbuster / Low) - Excogitation if Aetherflow ready [3 hits]")
            .Run(TryExcogitationIfAetherflow);
        plan.OnMechanic("p2_45926_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("施虐的尖啸 (全场AOE/高伤魔法) - 预铺野战治疗阵", "P2 Sadistic Screech (Magical Raidwide / High) - Sacred Soil (party 10% mitigation & regen)")
            .UseCommand("mit.party.sacred_soil");
    }

    private static void TryExcogitationIfAetherflow(in CombatFrame frame, ITimelineJobContext ctx)
    {
        if (frame.JobGauge?.Scholar is { Aetherflow: > 0 })
        {
            ctx.InvokeCommand("mit.ally.excogitation");
        }
    }
}
