using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Tea.WhiteMage;

public sealed class P01_P1Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p1");

        plan.AllowBurstWindow("p1", 5000, 20000);
        plan.AllowBurstWindow("p1", 125000, 140000);

        plan.OnMechanic("p1_18864_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P1 流体摆动（顺劈死刑交神祝祷）", "P1 Fluid Swing (Physical Tankbuster / High) - Divine Benison (single-target shield)")
            .UseCommand("mit.ally.benison")
            .RetryUntilWindowEnd()
            .Confirm("divine-benison", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1_18470_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P1 倾泻1（全屏AOE交全大赦）", "P1 Cascade (Magical Raidwide / High) - Plenary Indulgence (party AoE heal boost)")
            .UseCommand("mit.party.plenary")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p1_18870_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P1 万变水波（致命多段诱导AOE交节制）", "P1 Protean Wave (Magical Multi-Hit / Lethal) - Temperance (party mitigation & healing boost) [3 hits]")
            .UseCommand("mit.party.temperance")
            .RetryUntilWindowEnd()
            .Confirm("temperance", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1_18471_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P1 排水（传毒前高伤死刑交水流幕）", "P1 Drainage (Magical Tankbuster / High) - Aquaveil (single-target mitigation) [3 hits]")
            .UseCommand("mit.ally.aquaveil")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p1_18470_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P1 倾泻2（致命AOE交全大赦）", "P1 Cascade (Magical Raidwide / Lethal) - Plenary Indulgence (party AoE heal boost)")
            .UseCommand("mit.party.plenary")
            .RetryUntilWindowEnd();
    }
}
