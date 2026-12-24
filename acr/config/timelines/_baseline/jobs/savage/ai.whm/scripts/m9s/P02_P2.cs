using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.M9S.WhiteMage;

public sealed class P02_P2Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p2");

        plan.AllowBurstWindow("p2", 60866, 75866);

        plan.OnMechanic("p2_45926_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("施虐的尖啸 (全场AOE/魔法·高伤) · 全大赦 10% 减伤并联动群疗", "P2 Sadistic Screech (Magical Raidwide / High) - Plenary Indulgence (party AoE heal boost)")
            .UseCommand("mit.party.plenary")
            .RetryUntilWindowEnd();
    }
}
