using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Dmad.WhiteMage;

public sealed class P07_P6Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p6");

        plan.AllowBurstWindow("p6", 10607, 17636);
        plan.AllowBurstWindow("p6", 130607, 145607);
        plan.AllowBurstWindow("p6", 250607, 265607);

        plan.OnMechanic("p6_50771_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P6 魔击1（致命死刑交水流幕）", "P6 Fell Forces (Magical Tankbuster / Lethal) - Aquaveil (single-target mitigation)")
            .UseCommand("mit.ally.aquaveil")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p6_47954_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P6 终结死刑1（致命伤害交神祝祷）", "P6 _rsv_47954_-1_4_0_0_SE2DC5B04_EE2DC5B04 (Magical Tankbuster / Lethal) - Divine Benison (single-target shield) [tank swap, 2 hits]")
            .UseCommand("mit.ally.benison")
            .RetryUntilWindowEnd()
            .Confirm("divine-benison", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p6_47941_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P6 连续高伤点名死刑（坦克保护交神祝祷）", "P6 _rsv_47941_-1_4_0_0_SE2DC5B04_EE2DC5B04 (Magical Tankbuster / High) - Divine Benison (single-target shield)")
            .UseCommand("mit.ally.benison")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p6_47937_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P6 连续多段AOE2（高伤分摊交全大赦）", "P6 _rsv_47937_-1_4_0_0_SE2DC5B04_EE2DC5B04 (Magical Multi-Hit / High) - Plenary Indulgence (party AoE heal boost) [4 hits]")
            .UseCommand("mit.party.plenary")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p6_50771_3", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P6 魔击3（致命死刑交水流幕）", "P6 Fell Forces (Magical Tankbuster / Lethal) - Aquaveil (single-target mitigation)")
            .UseCommand("mit.ally.aquaveil")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p6_47955_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P6 终结死刑2（致命伤害交神祝祷）", "P6 _rsv_47955_-1_4_0_0_SE2DC5B04_EE2DC5B04 (Magical Tankbuster / Lethal) - Divine Benison (single-target shield) [tank swap]")
            .UseCommand("mit.ally.benison")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p6_47925_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P6 末段究极连发1（致命全屏AOE交节制）", "P6 _rsv_47925_-1_4_0_0_SE2DC5B04_EE2DC5B04 (Magical Raidwide / Lethal) - Temperance (party mitigation & healing boost)")
            .UseCommand("mit.party.temperance")
            .RetryUntilWindowEnd()
            .Confirm("temperance", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p6_47926_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P6 末段究极连发2（致命全屏AOE交全大赦）", "P6 _rsv_47926_-1_4_0_0_SE2DC5B04_EE2DC5B04 (Magical Raidwide / Lethal) - Plenary Indulgence (party AoE heal boost)")
            .UseCommand("mit.party.plenary")
            .RetryUntilWindowEnd();
    }
}
