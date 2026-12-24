using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Uwu.WhiteMage;

public sealed class P07_P6Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p6");

        plan.OnMechanic("p6_11137_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P6 二运以太炸弹（高伤AOE交全大赦）", "P6 Aetheroplasm (Magical Raidwide / High) - Plenary Indulgence (party AoE heal boost)")
            .UseCommand("mit.party.plenary")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p6_11137_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P6 二运以太炸弹（高伤死刑交神祝祷）", "P6 Aetheroplasm (Magical Tankbuster / High) - Divine Benison (single-target shield)")
            .UseCommand("mit.ally.benison")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p6_11131_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P6 二运追踪射线（死刑前交神祝祷）", "P6 Homing Lasers (Magical Tankbuster / Low) - Divine Benison (single-target shield)")
            .UseCommand("mit.ally.benison")
            .RetryUntilWindowEnd();
    }
}
